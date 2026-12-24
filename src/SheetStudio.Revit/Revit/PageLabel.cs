using Autodesk.Revit.DB;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Revit.Revit;

/// <summary>Puts the SS_Halaman label into a title block family. The Revit API cannot create a label, but it can copy one
/// between title block families, so a ready-made label ships as Resources/PageLabel.rfa.</summary>
internal static class PageLabel
{
    private const string Resource = "SheetStudio.Revit.Resources.PageLabel.rfa";
    private static readonly string WorkDir = Path.Combine(Path.GetTempPath(), "SheetStudio", "TitleBlocks");

    public static IReadOnlyList<TitleBlockChoice> Choices(Document doc)
    {
        var used = TitleBlocks.ByOwner(doc).Values.GroupBy(fi => fi.Symbol.Family.Id).ToDictionary(g => g.Key, g => g.Count());
        return new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
            .Where(f => f.IsEditable && f.FamilyCategory?.BuiltInCategory == BuiltInCategory.OST_TitleBlocks)
            .Select(f => new TitleBlockChoice(f.UniqueId, f.Name, used.GetValueOrDefault(f.Id)))
            .OrderByDescending(c => c.Sheets).ThenBy(c => c.Name)
            .ToList();
    }

    /// <summary>Returns the path of an editable copy of the family that holds the label. Must run outside a transaction.</summary>
    public static string Prepare(Document doc, string familyUniqueId)
    {
        if (doc.GetElement(familyUniqueId) is not Family family)
            throw new InvalidOperationException("That title block is no longer in the project");
        foreach (Document open in doc.Application.Documents)
        {
            if (!open.IsFamilyDocument || Path.GetFileNameWithoutExtension(open.Title) != family.Name) continue;
            if (!open.PathName.StartsWith(WorkDir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{family.Name} is already open in the Family Editor. Close it, then try again.");
            if (Find(open) is null) Add(open);
            return open.PathName;
        }

        // Load into Project matches by family name, so the file must carry exactly that name.
        if (family.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException($"Rename the title block {family.Name} first: Windows does not allow that name for a file");
        var dir = Path.Combine(WorkDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, family.Name + ".rfa");
        var copy = doc.EditFamily(family);
        try
        {
            if (Find(copy) is null) Add(copy);
            copy.SaveAs(path);
        }
        finally { copy.Close(false); }
        return path;
    }

    /// <summary>The API hides a label's parameter; its sample text is the parameter name unless the user changed it.</summary>
    public static TextElement? Find(Document family) => Labels(family).FirstOrDefault(l => l.Text.Trim() == ProjectParams.PageParam);

    private static IEnumerable<TextElement> Labels(Document family) =>
        new FilteredElementCollector(family).OfClass(typeof(TextElement)).Cast<TextElement>().Where(t => t is not TextNote);

    private static void Add(Document family)
    {
        var file = Path.Combine(Path.GetTempPath(), $"SheetStudio_{Guid.NewGuid():N}.rfa");
        using (var from = typeof(PageLabel).Assembly.GetManifestResourceStream(Resource)!)
        using (var to = File.Create(file)) from.CopyTo(to);
        var source = family.Application.OpenDocumentFile(file);
        try
        {
            var usualType = Labels(family).GroupBy(l => l.GetTypeId()).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            var sheet = Sheet(family);
            using var t = new Transaction(family, "Sheet Studio: Add page number label");
            t.Start();
            var options = new CopyPasteOptions();
            options.SetDuplicateTypeNamesHandler(new KeepFamilyTypes());
            var ids = ElementTransformUtils.CopyElements(Sheet(source), [Find(source)!.Id], sheet, Transform.Identity, options);
            var label = ids.Select(family.GetElement).OfType<TextElement>().First();
            if (usualType is not null) label.ChangeTypeId(usualType);
            label.HorizontalAlignment = HorizontalTextAlignment.Center;
            // A narrow box wraps "247 / 247" and hides the total below the first line.
            var textSize = label.Symbol.get_Parameter(BuiltInParameter.TEXT_SIZE).AsDouble();
            label.Width = Math.Clamp(textSize * 14, label.GetMinimumAllowedWidth(), label.GetMaximumAllowedWidth());
            family.Regenerate();
            var box = label.get_BoundingBox(sheet);
            var move = Center(family, sheet) - (box.Min + box.Max) / 2;
            ElementTransformUtils.MoveElement(family, label.Id, new XYZ(move.X, move.Y, 0));
            t.Commit();
        }
        finally
        {
            source.Close(false);
            File.Delete(file);
        }
    }

    /// <summary>Without a handler Revit asks about same-named text types in a dialog.</summary>
    private sealed class KeepFamilyTypes : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args) => DuplicateTypeAction.UseDestinationTypes;
    }

    private static ViewSheet Sheet(Document family) => new FilteredElementCollector(family).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().First();

    private static XYZ Center(Document family, ViewSheet sheet)
    {
        var boxes = new FilteredElementCollector(family, sheet.Id).OfClass(typeof(CurveElement))
            .Select(e => e.get_BoundingBox(sheet)).Where(b => b is not null).ToList();
        if (boxes.Count == 0) return XYZ.Zero;
        return new XYZ((boxes.Min(b => b.Min.X) + boxes.Max(b => b.Max.X)) / 2, (boxes.Min(b => b.Min.Y) + boxes.Max(b => b.Max.Y)) / 2, 0);
    }
}
