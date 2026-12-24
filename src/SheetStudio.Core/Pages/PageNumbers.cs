using System.Text.Json.Serialization;
using SheetStudio.Core.Model;

namespace SheetStudio.Core.Pages;

/// <summary>"12 / 247", "12 dari 247" or "12 of 247".</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PageFormat { Garis, Dari, Of }

/// <summary>Page of every counted sheet; a sheet that is not a page is absent.</summary>
public sealed record PageMap(IReadOnlyDictionary<string, int> PageOf, int Total)
{
    public static PageMap Empty { get; } = new(new Dictionary<string, int>(), 0);
}

public static class PageNumbers
{
    /// <summary>Counts sheets in panel order. Hidden from the sheet list or marked for deletion = not a page.</summary>
    public static PageMap Compute(IReadOnlyList<SheetSnapshot> ordered, Func<string, bool> isDeleted)
    {
        var pages = new Dictionary<string, int>();
        foreach (var s in ordered)
            if (s.InSheetList && !isDeleted(s.UniqueId)) pages[s.UniqueId] = pages.Count + 1;
        return new PageMap(pages, pages.Count);
    }

    public static string Format(PageFormat format, int page, int total) => format switch
    {
        PageFormat.Dari => $"{page} dari {total}",
        PageFormat.Of => $"{page} of {total}",
        _ => $"{page} / {total}",
    };
}
