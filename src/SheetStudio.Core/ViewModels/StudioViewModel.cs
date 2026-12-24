using System.Windows.Input;
using SheetStudio.Core.Changes;
using SheetStudio.Core.Diagnostics;
using SheetStudio.Core.Layers;
using SheetStudio.Core.Model;
using SheetStudio.Core.Naming;
using SheetStudio.Core.Numbering;
using SheetStudio.Core.Preferences;
using SheetStudio.Core.Profiles;

namespace SheetStudio.Core.ViewModels;

public enum ReloadReason { Tampil, ModelBerubah, GantiDokumen, SetelahBuat, Segarkan }

/// <summary>
/// Root view model of the Sheet Studio pane. Holds the snapshot, the staged ChangeSet with panel undo,
/// and derives rows/numbers after every change. Nothing reaches Revit until <see cref="ApplyAsync"/>.
/// </summary>
public sealed class StudioViewModel : ObservableObject
{
    private readonly IStudioGateway _gateway;
    private readonly UndoStack _undo = new();
    private string _status = "";
    private bool _busy;
    private readonly Dictionary<string, string> _baseVersi = [];

    public StudioViewModel(IStudioGateway gateway)
    {
        _gateway = gateway;
        Layers = new LayersViewModel(this);
        Inspector = new InspectorViewModel(this);
        Undo = new RelayCommand(() => Restore(_undo.Undo()), () => _undo.CanUndo);
        Redo = new RelayCommand(() => Restore(_undo.Redo()), () => _undo.CanRedo);
        Apply = new AsyncRelayCommand(() => ApplyAsync(), () => !Current.IsEmpty && !_busy && !HasBlockingErrors, ReportError);
        Discard = new RelayCommand(DiscardAll, () => !Current.IsEmpty);
        Refresh = new AsyncRelayCommand(SafeLoadAsync, null, ReportError);
        NewSheet = new RelayCommand(() => CreateRequested?.Invoke(NewCreateSheet()));
        Batch = new RelayCommand(() => BatchRequested?.Invoke(NewBatch()));
        NormalizeNumbers = new RelayCommand(() => Push(Current with { NormalizeAll = true }, "All numbers renumbered in order (not applied yet)"));
        OpenPreferences = new RelayCommand(() => PreferencesRequested?.Invoke(NewPreferences()));
        _gateway.ModelChanged += async () =>
        {
            try { await OnModelChangedAsync(); }
            catch (Exception ex) { ReportError(ex); }
        };
    }

    public LayersViewModel Layers { get; }
    public InspectorViewModel Inspector { get; }

    public StudioSnapshot Snapshot { get; private set; } =
        new("", [], ProjectState.Empty, Prefs.Default, [], [], []);

    public NamingProfile Profile { get; private set; } = ProfileLoader.LoadBuiltIn("pupr");
    public NumberingOptions Numbering => Snapshot.Prefs.Numbering;
    public ChangeSet Current { get; private set; } = ChangeSet.Start(ProjectState.Empty);
    public SequenceOutcome Outcome { get; private set; } = new([], []);
    public IReadOnlyList<SheetSnapshot> Sheets => Snapshot.Sheets;
    public HashSet<string> NewSheetIds { get; } = [];

    public ICommand Undo { get; }
    public ICommand Redo { get; }
    public ICommand Apply { get; }
    public ICommand Discard { get; }
    public ICommand Refresh { get; }
    public ICommand NewSheet { get; }
    public ICommand Batch { get; }
    public ICommand OpenPreferences { get; }

    /// <summary>"Rapikan semua nomor": renumber every group from the panel order, not only touched groups.</summary>
    public ICommand NormalizeNumbers { get; }

    public event Action<CreateSheetViewModel>? CreateRequested;
    public event Action<BatchViewModel>? BatchRequested;
    public event Action<PreferencesViewModel>? PreferencesRequested;

    /// <summary>Shown before Apply when the preference asks for confirmation; false cancels.</summary>
    public Func<ApplyPlan, Task<bool>>? ConfirmApply { get; set; }

    public int PendingCount => Current.PendingCount;
    public string PendingText => PendingCount == 1 ? "1 pending change" : $"{PendingCount} pending changes";

    /// <summary>Sequencer errors (full range, taken manual number) or a title Revit would reject: Apply stays disabled.</summary>
    public bool HasBlockingErrors { get; private set; }

    public void ReportError(Exception ex) => Status = "Error: " + ex.Message;

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public bool IsStrategyUrut
    {
        get => Snapshot.Prefs.Strategy == Strategy.Urut;
        set => _ = SaveStrategyAsync(value ? Strategy.Urut : Strategy.Rentang);
    }

    private async Task SaveStrategyAsync(Strategy strategy)
    {
        try { await SavePrefsAsync(Snapshot.Prefs with { Strategy = strategy }, userLevel: false); }
        catch (Exception ex)
        {
            ReportError(ex);
            Raise(nameof(IsStrategyUrut));
        }
    }

    public IStudioGateway Gateway => _gateway;

    /// <summary>Judul lembar tersimpan milik pengguna; App menggantinya dengan versi berkas.</summary>
    public Naming.TitleLibrary Titles { get; set; } = new(null);

    public async Task LoadAsync()
    {
        IsStale = false; // before the await: a change arriving during the load must stay stale
        Layers.ResetThumbnailRequests();
        try { ApplyFresh(await _gateway.LoadAsync()); }
        catch { IsStale = true; throw; }
    }

    private void ApplyFresh(StudioSnapshot fresh)
    {
        TakeSnapshot(fresh);
        _otherDocumentActive = false;
        Current = ChangeSet.Start(Snapshot.State);
        _undo.Reset(Current);
        _baseVersi.Clear();
        Recompute();
        Raise(nameof(Snapshot), nameof(Profile), nameof(IsStrategyUrut));
    }

    private bool _otherDocumentActive;

    private void TakeSnapshot(StudioSnapshot snapshot)
    {
        Snapshot = snapshot;
        var id = ProfileLoader.BuiltInIds.Contains(snapshot.Prefs.ProfileId) ? snapshot.Prefs.ProfileId : "pupr";
        if (Profile.Id != id) Profile = ProfileLoader.LoadBuiltIn(id);
    }

    /// <summary>Refresh for UI triggers: keeps staged work; a missing document or Revit error becomes a status line.</summary>
    public async Task SafeLoadAsync()
    {
        try { await ReloadAsync(ReloadReason.Segarkan); }
        catch (Exception ex) { Status = ex.Message; }
    }

    /// <summary>Applies a staged operation result: pushes it on the undo stack and refreshes everything.</summary>
    public void Push(OpResult r) => Push(r.Next, r.Pesan);

    public void Push(ChangeSet next, string? pesan = null)
    {
        var rejected = Edit.BulkEdit.TakeRejected();
        if (!ReferenceEquals(next, Current)) next = next.WithoutNoOps(Sheets);
        if (!next.SameAs(Current))
        {
            Current = next;
            _undo.Push(next);
            RememberBaseVersions();
            Recompute();
        }
        Status = rejected.Count > 0 ? string.Join("; ", rejected) : pesan ?? StatusFromOutcome();
    }

    /// <summary>The version a sheet had when the user first staged something on it; Apply skips it if Revit's copy
    /// changed since then, even after a refresh replaced the snapshot.</summary>
    private void RememberBaseVersions()
    {
        var byId = Sheets.ToDictionary(s => s.UniqueId, s => s.Versi);
        foreach (var id in Current.Changes.Keys.Concat(Current.Touched).Concat(Current.Relocked))
            if (!_baseVersi.ContainsKey(id) && byId.TryGetValue(id, out var v)) _baseVersi[id] = v;
    }

    public async Task<bool> ApplyAsync()
    {
        if (Current.IsEmpty || _busy) return false;
        var plan = BuildPlan();
        if (Snapshot.Prefs.KonfirmasiTerapkan && ConfirmApply is not null && !await ConfirmApply(plan))
        {
            Status = "Apply cancelled";
            return false;
        }
        _busy = true;
        try
        {
            var report = await _gateway.ApplyAsync(plan);
            if (report.Aborted)
            {
                await ReloadAsync(ReloadReason.Segarkan);
                Status = "Nothing was applied; your changes are still here: " + string.Join("; ", report.Skipped.Select(s => s.Pesan).Distinct());
                return false;
            }
            await LoadAsync();
            Status = report.Skipped.Count == 0
                ? $"{report.Applied} change{(report.Applied == 1 ? "" : "s")} applied"
                : $"{report.Applied} applied, {report.Skipped.Count} skipped: " + string.Join("; ", report.Skipped.Select(s => s.Pesan).Distinct());
            return true;
        }
        finally { _busy = false; }
    }

    public ApplyPlan BuildPlan()
    {
        var byId = Sheets.ToDictionary(s => s.UniqueId);
        var renumber = TwoPhasePlan.Build(Outcome.Results);
        var edits = Current.Changes.Values
            .Where(c => !c.Delete && (c.NewTitle is not null || c.InSheetList is not null || c.NewTitleBlockType is not null || c.NewParams is { Count: > 0 }))
            .ToList();
        var deletes = Current.Changes.Values.Where(c => c.Delete).Select(c => c.UniqueId).ToList();
        var deleteSet = deletes.ToHashSet();
        var ids = renumber.Select(r => r.UniqueId).Concat(edits.Select(e => e.UniqueId)).Concat(deletes).Distinct();
        var expected = ids.Where(byId.ContainsKey).ToDictionary(id => id, id => _baseVersi.GetValueOrDefault(id, byId[id].Versi));

        // Persist the full panel order under the final group keys.
        var display = LayerListBuilder.OrderedSheets(DisplaySheets(), Current.State, Profile);
        var order = display.Where(s => !deleteSet.Contains(s.UniqueId))
            .GroupBy(s => LayerListBuilder.GroupOf(s.Number, Profile).Type)
            .Where(g => g.Key != LayerListBuilder.UnknownType)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(s => s.UniqueId).ToList());
        var state = Current.State with
        {
            OrderPerGroup = order,
            Locked = Current.State.Locked.Where(id => !deleteSet.Contains(id)).ToHashSet(),
        };
        return new ApplyPlan(Snapshot.DocumentKey, renumber, edits, deletes, expected, state);
    }

    public Task OnModelChangedAsync() => ReloadAsync(ReloadReason.ModelBerubah);

    /// <summary>Pane shown: first load, or reload when the model changed while hidden. Errors become <see cref="Status"/>.</summary>
    public async Task OnShownAsync()
    {
        try { await ReloadAsync(ReloadReason.Tampil); }
        catch (Exception ex) { Status = ex.Message; }
    }

    /// <summary>False while the dockable pane is hidden: model changes only mark <see cref="IsStale"/> instead of loading.</summary>
    public bool IsPaneVisible { get; set; } = true;

    /// <summary>The model changed while the pane was hidden; the next show reloads.</summary>
    public bool IsStale { get; private set; }

    private bool _reloading;
    private bool _again;
    private string? _againStatus;
    private TaskCompletionSource? _againDone;

    /// <summary>
    /// Single entry point for every reload. One round runs at a time; triggers arriving meanwhile coalesce into
    /// exactly one follow-up round, and their tasks complete when that round does.
    /// </summary>
    public Task ReloadAsync(ReloadReason reason, string? statusIfOk = null)
    {
        if (reason is ReloadReason.ModelBerubah or ReloadReason.GantiDokumen && !IsPaneVisible)
        {
            IsStale = true;
            StudioLog.Write("reload", $"{reason} dilewati (pane tersembunyi)");
            return Task.CompletedTask;
        }
        if (reason == ReloadReason.Tampil && Snapshot.DocumentKey.Length > 0 && !IsStale)
        {
            StudioLog.Write("reload", "Tampil dilewati (data masih baru)");
            return Task.CompletedTask;
        }
        if (_reloading)
        {
            _again = true;
            _againStatus = statusIfOk ?? _againStatus;
            _againDone ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            StudioLog.Write("reload", $"{reason} digabung ke putaran berikutnya");
            return _againDone.Task;
        }
        StudioLog.Write("reload", reason.ToString());
        return RunReloadLoopAsync(statusIfOk);
    }

    private async Task RunReloadLoopAsync(string? statusIfOk)
    {
        _reloading = true;
        Exception? first = null;
        try
        {
            try { await ReloadRoundAsync(statusIfOk); }
            catch (Exception ex) { first = ex; }
            while (_again)
            {
                var status = _againStatus;
                var done = _againDone;
                _again = false;
                _againStatus = null;
                _againDone = null;
                try
                {
                    await ReloadRoundAsync(status);
                    done?.TrySetResult();
                }
                catch (Exception ex)
                {
                    done?.TrySetException(ex);
                    first ??= ex;
                }
            }
        }
        finally { _reloading = false; }
        if (first is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
    }

    /// <summary>One reload round: read the model first, only then take the staged work and rebase it onto the fresh snapshot
    /// (edits made while the load was in flight are kept). A different active document resets everything.</summary>
    private async Task ReloadRoundAsync(string? statusIfOk)
    {
        IsStale = false; // before the await: a change arriving during the load must stay stale
        Layers.ResetThumbnailRequests();
        StudioSnapshot fresh;
        try { fresh = await _gateway.LoadAsync(); }
        catch { IsStale = true; throw; }
        var pending = Current.IsEmpty && fresh.DocumentKey == Snapshot.DocumentKey ? ChangeSet.Start(fresh.State) : Current;
        if (Snapshot.DocumentKey.Length == 0)
        {
            ApplyFresh(fresh);
            return;
        }
        // Same project identity under a new path = Save As of the same document: treat as an ordinary reload.
        // Copies of a file share the id, so only adopt when the old document is no longer open.
        var sameDocument = fresh.DocumentId.Length > 0 && fresh.DocumentId == Snapshot.DocumentId
            && !fresh.OpenDocumentKeys.Contains(Snapshot.DocumentKey);
        if (fresh.DocumentKey != Snapshot.DocumentKey && !sameDocument)
        {
            if (pending.PendingCount > 0)
            {
                _otherDocumentActive = true;
                // Keep the staged work for its own document; Apply is refused elsewhere (Revit-side document check).
                Status = $"{pending.PendingCount} pending change{(pending.PendingCount == 1 ? " belongs" : "s belong")} to another document — return to that document to apply, or Discard";
                return;
            }
            ApplyFresh(fresh);
            Status = "Active document changed";
            return;
        }
        _otherDocumentActive = false;
        TakeSnapshot(fresh);
        var (next, dropped) = Rebase.Onto(pending, Snapshot.Sheets, Profile);
        Current = next;
        foreach (var id in dropped) _baseVersi.Remove(id);
        _undo.Reset(Current);
        Recompute();
        Status = dropped.Count > 0 ? $"{dropped.Count} change{(dropped.Count == 1 ? "" : "s")} discarded because the sheet was deleted in the model" : statusIfOk ?? Status;
        Raise(nameof(Snapshot), nameof(Profile));
    }

    /// <summary>Runs a create/duplicate operation and always reloads afterwards, so sheets made before a failure still show.</summary>
    public async Task<CreateReport> CreateThenReloadAsync(Func<Task<CreateReport>> run)
    {
        CreateReport report;
        try { report = await run(); }
        catch
        {
            try { await ReloadAsync(ReloadReason.SetelahBuat); }
            catch (Exception ex) { StudioLog.Write("reload", "gagal setelah buat gagal: " + ex.Message); }
            throw;
        }
        try { await AfterCreateAsync(report); }
        catch (Exception ex)
        {
            // The sheets exist; losing the report would leave the dialog open and invite a duplicate create.
            ReportError(ex);
            StudioLog.Write("reload-gagal", ex.Message);
        }
        return report;
    }

    public CreateSheetViewModel NewCreateSheet() => new(this);
    public BatchViewModel NewBatch() => new(this);
    public PreferencesViewModel NewPreferences() => new(this, Snapshot.Prefs);

    public async Task AfterCreateAsync(CreateReport report)
    {
        foreach (var r in report.Rows) if (r.UniqueId is not null) NewSheetIds.Add(r.UniqueId);
        var ok = report.Rows.Count(r => r.Ok);
        await ReloadAsync(ReloadReason.SetelahBuat, report.Dibatalkan ? "Creation cancelled; model restored" : $"{ok} sheet{(ok == 1 ? "" : "s")} created" +
            (report.Rows.Count > ok ? $", {report.Rows.Count - ok} failed: " + string.Join("; ", report.Rows.Where(r => !r.Ok).Select(r => r.Pesan).Distinct().Take(3)) : ""));
        Layers.Reveal(report.Rows.Where(r => r.Ok && r.UniqueId is not null).Select(r => r.UniqueId!).ToList());
    }

    public async Task SavePrefsAsync(Prefs prefs, bool userLevel)
    {
        await _gateway.SaveAsync(prefs, null, userLevel);
        TakeSnapshot(Snapshot with { Prefs = prefs });
        Recompute();
        Raise(nameof(Snapshot), nameof(Profile), nameof(IsStrategyUrut));
    }

    /// <summary>Snapshots as the panel shows them: new numbers, staged titles and visibility.</summary>
    public IReadOnlyList<SheetSnapshot> DisplaySheets() => _display ??= ComputeDisplay();

    private IReadOnlyList<SheetSnapshot>? _display;

    private IReadOnlyList<SheetSnapshot> ComputeDisplay()
    {
        var numbers = Outcome.Results.ToDictionary(r => r.UniqueId, r => r.NewNumber);
        return Current.EffectiveSheets(Sheets, Profile).Select(s =>
        {
            Current.Changes.TryGetValue(s.UniqueId, out var c);
            return s with
            {
                Number = numbers.TryGetValue(s.UniqueId, out var n) ? n : s.Number,
                Title = c?.NewTitle ?? s.Title,
                InSheetList = c?.InSheetList ?? s.InSheetList,
            };
        }).ToList();
    }

    public IReadOnlyList<SheetSnapshot> SelectedSheets()
    {
        var ids = Layers.SelectedSheetIds().ToHashSet();
        return Sheets.Where(s => ids.Contains(s.UniqueId)).ToList();
    }

    private void Recompute()
    {
        Outcome = Sequencer.Compute(Sheets, Current, Profile, Numbering);
        _display = ComputeDisplay();
        HasBlockingErrors = Outcome.Errors.Count > 0 ||
            DisplaySheets().Any(s => Current.Changes.ContainsKey(s.UniqueId) && TitleRules.Check(s.Title, Profile).Severity == Severity.Galat);
        Layers.Rebuild();
        Inspector.Refresh();
        Raise(nameof(PendingCount), nameof(PendingText), nameof(Current), nameof(Outcome), nameof(HasBlockingErrors));
        foreach (var c in new[] { Undo, Redo, Discard }.OfType<RelayCommand>()) c.RaiseCanExecuteChanged();
        (Apply as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void Restore(ChangeSet? state)
    {
        if (state is null) return;
        Current = state;
        Recompute();
        Status = StatusFromOutcome();
    }

    private void DiscardAll()
    {
        Current = ChangeSet.Start(Snapshot.State);
        _undo.Reset(Current);
        _baseVersi.Clear();
        Recompute();
        Status = "Changes discarded";
        if (_otherDocumentActive) _ = SafeLoadAsync();
    }

    private string StatusFromOutcome() => Outcome.Errors.Count > 0 ? string.Join("; ", Outcome.Errors) : "";

    internal string? WarningFor(SheetSnapshot display)
    {
        if (!SheetId.Parse(display.Number, Profile).Ok) return "Number is not UDS standard";
        var check = TitleRules.Check(display.Title, Profile);
        return check.Severity == Severity.Ok ? null : check.Pesan + (check.Hints.Count > 0 ? ": " + string.Join(", ", check.Hints.Select(h => h.Found)) : "");
    }
}
