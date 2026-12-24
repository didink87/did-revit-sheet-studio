using System.Collections.ObjectModel;
using System.Windows.Input;
using SheetStudio.Core.Changes;
using SheetStudio.Core.Edit;
using SheetStudio.Core.Model;
using SheetStudio.Core.Naming;

namespace SheetStudio.Core.ViewModels;

public sealed class ParamField : ObservableObject
{
    private string _original;
    private string _value;

    public ParamField(string name, string value, bool isMixed, string? was = null)
    {
        Was = was;
        _original = value;
        Name = name;
        _value = value;
        IsMixed = isMixed;
    }

    public string Name { get; }
    public bool IsMixed { get; private set; }

    /// <summary>Model value while a different one is staged.</summary>
    public string? Was { get; private set; }

    /// <summary>Typed but not staged yet.</summary>
    public bool IsDirty => _value != _original;

    /// <summary>Refills the field in place; a new object would drop the keyboard focus from its box.</summary>
    internal void Update(ParamField from, string? draft)
    {
        _original = from._original;
        IsMixed = from.IsMixed;
        Was = from.Was;
        Value = draft ?? _original;
        Raise(nameof(IsMixed), nameof(Was));
    }

    internal void Reset() => Value = _original;

    public string Value
    {
        get => _value;
        set => Set(ref _value, value ?? "");
    }
}

/// <summary>Edits the selected sheet(s). Mixed values show as <see cref="MixedText"/>; setting a value applies to all.</summary>
public sealed class InspectorViewModel : ObservableObject
{
    public const string MixedText = "<mixed>";

    private readonly StudioViewModel _studio;
    private IReadOnlyList<SheetSnapshot> _sel = [];
    private IReadOnlyList<SheetSnapshot> _display = [];
    private string? _title;
    private string? _titleShown;
    private string _seqText = "", _seqShown = "";
    private string _find = "", _replace = "", _prefix = "", _suffix = "";
    private bool _wholeWord = true;
    private bool _refreshing;

    internal InspectorViewModel(StudioViewModel studio)
    {
        _studio = studio;
        ApplyTitle = new RelayCommand(() => { if (!string.IsNullOrWhiteSpace(_title)) Push(BulkEdit.SetTitle(_studio.Current, _sel, _title!)); }, HasSelection);
        ApplyFindReplace = new RelayCommand(() => Push(BulkEdit.FindReplace(_studio.Current, _sel, _find, _replace, _wholeWord)), HasSelection);
        ApplyPrefixSuffix = new RelayCommand(() => Push(BulkEdit.PrefixSuffix(_studio.Current, _sel, _prefix, _suffix)), HasSelection);
        Uppercase = new RelayCommand(() => Push(BulkEdit.Uppercase(_studio.Current, _sel)), HasSelection);
        AcceptSuggestions = new RelayCommand(() => Push(BulkEdit.ApplySuggestions(_studio.Current, _sel, _studio.Profile)), HasSelection);
        ApplyParam = new RelayCommand(o => { if (o is ParamField f) Push(BulkEdit.SetParam(_studio.Current, _sel, f.Name, f.Value)); });
        Duplicate = new AsyncRelayCommand(o => DuplicateAsync(o is DuplicateMode m ? m : DuplicateMode.LembarSaja), _ => HasSelection(), _studio.ReportError);
        Delete = new RelayCommand(() => _studio.Layers.MarkDeleteKeys(_sel.Select(s => s.UniqueId).ToList()), HasSelection);
        EditNumber = new RelayCommand(() =>
        {
            if (_sel.Count != 1) return;
            var picker = new NamePickerViewModel(_studio.Profile, _studio.Sheets, _studio.Current, _studio.Numbering,
                _studio.Snapshot.Levels.OrderBy(l => l.Elevation).Select(l => l.Name).ToList(), _sel[0].UniqueId, _studio.Titles);
            EditNumberRequested?.Invoke(picker);
        }, () => _sel.Count == 1 && CanEditNumber);
    }

    public int SelectedCount => _sel.Count;
    public bool HasSelectionValue => _sel.Count > 0;
    public bool IsSeqEnabled => _sel.Count == 1 && CanEditNumber;

    public string? Discipline
    {
        get => Common(s => Parse(s)?.Discipline);
        set
        {
            if (_refreshing || value is null || value == Discipline) return;
            Push(BulkEdit.SetDisciplineType(_studio.Current, _sel, value, null, _studio.Profile));
        }
    }

    public int? SheetType
    {
        get => Common(s => Parse(s)?.Type);
        set
        {
            if (_refreshing || value is null || value == SheetType) return;
            Push(BulkEdit.SetDisciplineType(_studio.Current, _sel, null, value, _studio.Profile));
        }
    }

    public int? ManualSeq
    {
        get => _display.Count == 1 ? Parse(_display[0])?.Seq : null;
        set
        {
            if (_refreshing || value is null || _sel.Count != 1 || value == ManualSeq) return;
            _studio.Push(_studio.Current.Upsert(new SheetChange(_sel[0].UniqueId, ManualSeq: value)));
        }
    }

    public string HeaderNumber => _sel.Count switch
    {
        0 => "No sheet selected",
        1 => _display.FirstOrDefault()?.Number ?? _sel[0].Number,
        _ => $"{_sel.Count} sheets selected",
    };

    public string HeaderTitle => _sel.Count switch
    {
        0 => "Click a sheet in the list. Hold Ctrl or Shift to select several.",
        1 => _display.FirstOrDefault()?.Title ?? _sel[0].Title,
        _ => "Edits apply to all of them",
    };

    public string? NumberWas => Was(s => s.Number, s => _display.FirstOrDefault(d => d.UniqueId == s.UniqueId)?.Number ?? s.Number);
    public string? TitleWas => Was(s => s.Title, s => BulkEdit.EffectiveTitle(_studio.Current, s));
    public string? TitleBlockWas => Was(s => s.TitleBlockType, EffectiveTitleBlock);

    public string DeleteLabel => _sel.Count > 0 && _sel.All(s => _studio.Current.Changes.TryGetValue(s.UniqueId, out var c) && c.Delete)
        ? "Keep sheet" : "Mark for deletion";

    public string ParamsHeader => Params.Count(p => p.Was is not null) is > 0 and var n ? $"Sheet parameters ({n} changed)" : "Sheet parameters";

    /// <summary>Why the number fields are off, or null when they work.</summary>
    public string? NumberNote
    {
        get
        {
            if (_sel.Count == 0) return null;
            if (_sel.All(s => !s.Editable)) return $"Borrowed by {_sel[0].BorrowedBy}: the number cannot change";
            if (_sel.All(s => _studio.Current.State.Locked.Contains(s.UniqueId))) return "Locked: unlock the sheet to change its number";
            if (_display.All(s => Parse(s) is null)) return "This number does not follow the naming standard, so it stays as it is";
            return null;
        }
    }

    public bool CanEditNumber => _sel.Count > 0 && NumberNote is null;

    public string SeqText
    {
        get => _seqText;
        set => Set(ref _seqText, value ?? "");
    }

    private bool HasDrafts => _title != _titleShown || _seqText != _seqShown || Params.Any(p => p.IsDirty);

    /// <summary>Stages everything typed in the panel, as one undo step, for the sheets it was typed for.</summary>
    public void CommitDrafts()
    {
        if (!HasDrafts) return;
        var title = _title != _titleShown ? _title ?? "" : null;
        var seq = _seqText != _seqShown ? _seqText.Trim() : null;
        var edits = Params.Where(p => p.IsDirty).Select(p => (p.Name, p.Value)).ToList();
        ClearDrafts();

        // After a document switch the old selection no longer exists.
        var known = _studio.Sheets.Select(s => s.UniqueId).ToHashSet();
        var sel = _sel.Where(s => known.Contains(s.UniqueId)).ToList();
        var next = edits.Aggregate(_studio.Current, (cs, f) => BulkEdit.SetParam(cs, sel, f.Name, f.Value));
        string? why = null;
        if (seq is not null)
        {
            if (int.TryParse(seq, out var n) && n is >= 0 and <= 99)
            {
                if (sel.Count == 1 && n != ManualSeq) next = next.Upsert(new SheetChange(sel[0].UniqueId, ManualSeq: n)).Next;
            }
            else why = "The sequence must be a number from 0 to 99";
        }
        if (title is not null)
        {
            if (string.IsNullOrWhiteSpace(title)) why = "A title cannot be empty";
            else next = BulkEdit.SetTitle(next, sel, title);
        }
        Push(next);
        Refresh();
        if (why is not null) _studio.Status = why;
    }

    /// <summary>Escape: puts the staged values back in the boxes.</summary>
    public void RevertDrafts()
    {
        ClearDrafts();
        Refresh();
    }

    private void ClearDrafts()
    {
        _title = _titleShown;
        _seqText = _seqShown;
        foreach (var p in Params) p.Reset();
    }

    private string? Was(Func<SheetSnapshot, string> before, Func<SheetSnapshot, string> after)
    {
        var changed = _sel.Where(s => before(s) != after(s)).ToList();
        if (changed.Count == 0) return null;
        if (_sel.Count > 1) return $"changed on {changed.Count} of {_sel.Count} sheets";
        return "was " + (before(changed[0]) is { Length: > 0 } old ? old : "(empty)");
    }

    public bool TitleIsMixed => _display.Select(s => s.Title).Distinct().Count() > 1;
    public string TitleDisplay => TitleIsMixed ? MixedText : _title ?? "";

    public string? Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    public string Find { get => _find; set => Set(ref _find, value ?? ""); }
    public string Replace { get => _replace; set => Set(ref _replace, value ?? ""); }
    public string Prefix { get => _prefix; set => Set(ref _prefix, value ?? ""); }
    public string Suffix { get => _suffix; set => Set(ref _suffix, value ?? ""); }
    public bool WholeWord { get => _wholeWord; set => Set(ref _wholeWord, value); }

    public ObservableCollection<ParamField> Params { get; } = [];

    public string? TitleBlockType
    {
        get => Common(s => EffectiveTitleBlock(s));
        set
        {
            if (_refreshing || value is null || value == TitleBlockType) return;
            Push(BulkEdit.SetTitleBlock(_studio.Current, _sel, value));
        }
    }

    public IReadOnlyList<string> TitleBlockTypes => _studio.Snapshot.TitleBlockTypes;

    public bool? InSheetList
    {
        get => _display.Count == 0 ? null : Common(s => (bool?)s.InSheetList);
        set
        {
            if (_refreshing || value is null) return;
            _studio.Push(_studio.Current.SetInSheetList(_sel.Select(s => s.UniqueId).ToList(), value.Value));
        }
    }

    public IReadOnlyList<string> DisciplineCodes => _studio.Profile.Disiplin.OrderBy(d => d.Order).Select(d => d.Code).ToList();

    public ICommand ApplyTitle { get; }
    public ICommand ApplyFindReplace { get; }
    public ICommand ApplyPrefixSuffix { get; }
    public ICommand Uppercase { get; }
    public ICommand AcceptSuggestions { get; }
    public ICommand ApplyParam { get; }
    public ICommand Duplicate { get; }
    public ICommand Delete { get; }

    /// <summary>Raised by <see cref="EditNumber"/>: the view shows a NamePicker in edit mode and calls <see cref="ApplyName"/> on OK.</summary>
    public event Action<NamePickerViewModel>? EditNumberRequested;

    public ICommand EditNumber { get; }

    /// <summary>Profile disciplines, plus the two-letter code of the selection (EP, AD) so the box is never blank.</summary>
    public IReadOnlyList<Profiles.DisciplineDef> DisciplineDefs
    {
        get
        {
            var defs = _studio.Profile.Disiplin.OrderBy(d => d.Order).ToList();
            if (Discipline is { } code && defs.All(d => d.Code != code))
            {
                var parent = defs.FirstOrDefault(d => code.StartsWith(d.Code, StringComparison.Ordinal));
                defs.Insert(0, new Profiles.DisciplineDef(code, code, parent?.DisplayName ?? code, "", 0, false, []));
            }
            return defs;
        }
    }

    public IReadOnlyList<Profiles.SheetTypeDef> SheetTypes => _studio.Profile.Tipe;

    /// <summary>Stages discipline, type, sequence and title of the single selected sheet from the picker result.</summary>
    public void ApplyName(CreateName name)
    {
        if (_sel.Count != 1) return;
        var s = _sel[0];
        var cs = BulkEdit.SetDisciplineType(_studio.Current, [s], name.Id.Discipline, name.Id.Type, _studio.Profile);
        cs = cs.Upsert(new SheetChange(s.UniqueId, ManualSeq: name.Id.Seq)).Next;
        cs = BulkEdit.SetTitle(cs, [s], name.Title);
        Push(cs);
    }

    internal void Refresh()
    {
        if (HasDrafts && !_studio.SelectedSheets().Select(s => s.UniqueId).SequenceEqual(_sel.Select(s => s.UniqueId)))
        {
            CommitDrafts();
            return;
        }
        var draftTitle = _title != _titleShown ? _title : null;
        var draftSeq = _seqText != _seqShown ? _seqText : null;
        var draftParams = Params.Where(p => p.IsDirty).ToDictionary(p => p.Name, p => p.Value);
        _refreshing = true;
        try
        {
            _sel = _studio.SelectedSheets();
            var ids = _sel.Select(s => s.UniqueId).ToHashSet();
            _display = _studio.DisplaySheets().Where(s => ids.Contains(s.UniqueId)).ToList();
            _titleShown = TitleIsMixed ? null : _display.FirstOrDefault()?.Title;
            _title = draftTitle ?? _titleShown;
            _seqShown = ManualSeq?.ToString("00") ?? "";
            _seqText = draftSeq ?? _seqShown;

            var fields = new List<ParamField>();
            foreach (var name in _sel.SelectMany(s => s.Params.Keys).Distinct().OrderBy(n => n))
            {
                var values = _sel.Select(s => EffectiveParam(s, name)).Distinct().ToList();
                fields.Add(new ParamField(name, values.Count == 1 ? values[0] : "", values.Count > 1,
                    Was(s => s.Params.GetValueOrDefault(name, ""), s => EffectiveParam(s, name))));
            }
            if (!Params.Select(p => p.Name).SequenceEqual(fields.Select(p => p.Name)))
            {
                Params.Clear();
                foreach (var f in fields) Params.Add(f);
            }
            for (var i = 0; i < fields.Count; i++) Params[i].Update(fields[i], draftParams.GetValueOrDefault(fields[i].Name));
            Raise(nameof(HeaderNumber), nameof(HeaderTitle), nameof(NumberWas), nameof(TitleWas), nameof(TitleBlockWas), nameof(DeleteLabel), nameof(ParamsHeader),
                nameof(NumberNote), nameof(CanEditNumber), nameof(SeqText), nameof(DisciplineDefs), nameof(SheetTypes));
            Raise(nameof(SelectedCount), nameof(HasSelectionValue), nameof(IsSeqEnabled), nameof(Discipline), nameof(SheetType),
                nameof(ManualSeq), nameof(TitleIsMixed), nameof(TitleDisplay), nameof(Title), nameof(TitleBlockType),
                nameof(TitleBlockTypes), nameof(InSheetList), nameof(DisciplineCodes));
            foreach (var c in new[] { ApplyTitle, ApplyFindReplace, ApplyPrefixSuffix, Uppercase, AcceptSuggestions, Delete, EditNumber }.OfType<RelayCommand>())
                c.RaiseCanExecuteChanged();
            (Duplicate as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
        finally { _refreshing = false; }
    }

    private bool HasSelection() => _sel.Count > 0;

    private void Push(ChangeSet next) => _studio.Push(next);

    private async Task DuplicateAsync(DuplicateMode mode)
    {
        var ids = _sel.Select(s => s.UniqueId).ToList();
        await _studio.CreateThenReloadAsync(() => _studio.Gateway.DuplicateAsync(ids, mode));
    }

    private SheetId? Parse(SheetSnapshot s) => SheetId.Parse(s.Number, _studio.Profile) is { Ok: true } r ? r.Id : null;

    private T? Common<T>(Func<SheetSnapshot, T?> pick)
    {
        if (_display.Count == 0) return default;
        var values = _display.Select(pick).Distinct().ToList();
        return values.Count == 1 ? values[0] : default;
    }

    private string EffectiveTitleBlock(SheetSnapshot s) =>
        _studio.Current.Changes.TryGetValue(s.UniqueId, out var c) && c.NewTitleBlockType is not null ? c.NewTitleBlockType : s.TitleBlockType;

    private string EffectiveParam(SheetSnapshot s, string name) =>
        _studio.Current.Changes.TryGetValue(s.UniqueId, out var c) && c.NewParams?.TryGetValue(name, out var v) == true
            ? v : s.Params.GetValueOrDefault(name, "");
}
