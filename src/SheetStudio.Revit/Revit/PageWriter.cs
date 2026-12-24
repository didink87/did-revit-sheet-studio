using Autodesk.Revit.DB;

namespace SheetStudio.Revit.Revit;

/// <summary>Writes the page text of each sheet. The label in the title block shows it.</summary>
internal static class PageWriter
{
    public const string TransactionName = "Sheet Studio: Page numbers";

    /// <summary>Must run inside an open transaction. Sheets that cannot be written land in <paramref name="skipped"/>.</summary>
    public static int Write(Document doc, IReadOnlyDictionary<string, string> pages, List<(string UniqueId, string Pesan)> skipped)
    {
        var written = 0;
        foreach (var (uid, text) in pages)
        {
            if (doc.GetElement(uid) is not ViewSheet s) continue;
            var (editable, owner) = SnapshotReader.Ownership(doc, s.Id);
            if (!editable) { skipped.Add((uid, $"Page number of sheet {s.SheetNumber}: borrowed by {owner}")); continue; }
            if (s.get_Parameter(ProjectParams.PageGuid) is { IsReadOnly: false } p && p.Set(text)) written++;
            else skipped.Add((uid, $"Page number of sheet {s.SheetNumber} cannot be set"));
        }
        return written;
    }
}
