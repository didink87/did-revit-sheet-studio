using SheetStudio.Core.Changes;
using SheetStudio.Core.Create;
using SheetStudio.Core.Model;
using SheetStudio.Core.Numbering;
using SheetStudio.Core.Preferences;

namespace SheetStudio.Core.ViewModels;

public sealed record ViewInfo(string UniqueId, string Name, string Jenis, bool OnSheet);

/// <param name="DocumentKey">Identity of the document the snapshot came from (path or title); Apply refuses another document.</param>
public sealed record StudioSnapshot(
    string DocumentKey,
    IReadOnlyList<SheetSnapshot> Sheets,
    ProjectState State,
    Prefs Prefs,
    IReadOnlyList<(string Name, double Elevation)> Levels,
    IReadOnlyList<string> TitleBlockTypes,
    IReadOnlyList<ViewInfo> Views)
{
    /// <summary>Stable identity of the document (survives Save As, unlike <see cref="DocumentKey"/>); empty when unknown.</summary>
    public string DocumentId { get; init; } = "";

    /// <summary>The page parameter is bound to sheets in this project; until then no page text is written.</summary>
    public bool PagesReady { get; init; }

    /// <summary>Keys of every document currently open; a Save As is only adopted when the old key is no longer among them.</summary>
    public IReadOnlySet<string> OpenDocumentKeys { get; init; } = new HashSet<string>();
}

public sealed record ApplyPlan(
    string DocumentKey,
    IReadOnlyList<RenumberStep> Renumber,
    IReadOnlyList<SheetChange> Edits,
    IReadOnlyList<string> Deletes,
    IReadOnlyDictionary<string, string> ExpectedVersi,
    ProjectState NewState)
{
    /// <summary>Page text to write per sheet id; only sheets whose text differs.</summary>
    public IReadOnlyDictionary<string, string> Pages { get; init; } = new Dictionary<string, string>();
}

public sealed record ApplyReport(int Applied, IReadOnlyList<(string UniqueId, string Pesan)> Skipped)
{
    /// <summary>Nothing reached the model; the panel keeps its staged changes.</summary>
    public bool Aborted { get; init; }

    public int PagesWritten { get; init; }
}

public enum DuplicateMode { LembarSaja, DenganView, DenganViewDetailing }

/// <param name="CreatedViews">UniqueIds of views made for the new sheets, so a cancelled batch can remove them too.</param>
public sealed record CreateReport(IReadOnlyList<(string Title, bool Ok, string? Pesan, string? UniqueId)> Rows, bool Dibatalkan,
    IReadOnlyList<string>? CreatedViews = null);

public sealed record TitleBlockChoice(string UniqueId, string Name, int Sheets)
{
    public string Usage => Sheets switch { 0 => "not used", 1 => "1 sheet", _ => $"{Sheets} sheets" };
}

/// <summary>Everything the view models need from Revit. Implemented in SheetStudio.Revit via ExternalEvent.</summary>
public interface IStudioGateway
{
    Task<StudioSnapshot> LoadAsync();
    Task<ApplyReport> ApplyAsync(ApplyPlan plan);
    Task<CreateReport> CreateAsync(IReadOnlyList<CreateRequest> reqs, IProgress<(int Done, int Total, string Title)> progress, CancellationToken ct);
    Task<CreateReport> DuplicateAsync(IReadOnlyList<string> ids, DuplicateMode mode);
    Task OpenSheetAsync(string uniqueId);
    Task<byte[]?> ThumbnailAsync(string uniqueId);
    Task SaveAsync(Prefs? prefs, ProjectState? state, bool userLevel);
    Task WritePagesAsync(string documentKey, IReadOnlyDictionary<string, string> pages);

    /// <summary>Title block families of the project, most used first.</summary>
    Task<IReadOnlyList<TitleBlockChoice>> TitleBlocksAsync();

    /// <summary>Binds the page parameter to sheets.</summary>
    Task SetUpPagesAsync();

    /// <summary>Opens the title block in the Family Editor with the page number label in it.</summary>
    Task OpenPageLabelAsync(string familyUniqueId);
    event Action? ModelChanged;
}
