using Autodesk.Revit.DB;

namespace SheetStudio.Revit.Revit;

/// <summary>Creates the hidden-in-plain-sight sheet parameters SS_JenisGambar and SS_Subjek (text, Identity Data).</summary>
internal static class ProjectParams
{
    private static readonly (string Name, Guid Guid)[] Defs =
    [
        (SnapshotReader.KindParam, new Guid("0E8C6F2A-5B47-4D3E-9A1C-7F2B8D4E6A01")),
        (SnapshotReader.SubjectParam, new Guid("0E8C6F2A-5B47-4D3E-9A1C-7F2B8D4E6A02")),
    ];

    public const string PageParam = "SS_Halaman";
    public static readonly Guid PageGuid = new("0E8C6F2A-5B47-4D3E-9A1C-7F2B8D4E6A03");

    /// <summary>Must run inside an open transaction.</summary>
    public static void Ensure(Document doc)
    {
        var missing = Defs.Where(d => SharedParameterElement.Lookup(doc, d.Guid) is null).ToList();
        if (missing.Count > 0) Bind(doc, missing, null);
    }

    /// <summary>Binds the page parameter and writes <paramref name="familyFile"/>, the shared parameter file for the
    /// family editor. Must run inside an open transaction.</summary>
    public static void EnsurePage(Document doc, string familyFile) => Bind(doc, [(PageParam, PageGuid)], familyFile);

    /// <summary>A title block that carries the label brings the parameter in unbound, so look at the binding.</summary>
    public static bool PageBound(Document doc) =>
        SharedParameterElement.Lookup(doc, PageGuid) is { } e &&
        doc.ParameterBindings.get_Item(e.GetDefinition()) is ElementBinding b &&
        b.Categories.Contains(Category.GetCategory(doc, BuiltInCategory.OST_Sheets));

    private static void Bind(Document doc, List<(string Name, Guid Guid)> missing, string? copyTo)
    {

        var app = doc.Application;
        var original = app.SharedParametersFilename;
        var temp = Path.Combine(Path.GetTempPath(), $"SheetStudio_{Guid.NewGuid():N}.txt");
        File.WriteAllText(temp, "");
        try
        {
            app.SharedParametersFilename = temp;
            var group = app.OpenSharedParameterFile().Groups.Create("SheetStudio");
            var cats = app.Create.NewCategorySet();
            cats.Insert(Category.GetCategory(doc, BuiltInCategory.OST_Sheets));
            foreach (var (name, guid) in missing)
            {
                var def = group.Definitions.Create(new ExternalDefinitionCreationOptions(name, SpecTypeId.String.Text) { GUID = guid });
                if (guid == PageGuid && PageBound(doc)) continue;
                doc.ParameterBindings.Insert(def, app.Create.NewInstanceBinding(cats), GroupTypeId.IdentityData);
            }
            if (copyTo is null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(copyTo)!);
            File.Copy(temp, copyTo, overwrite: true);
        }
        finally
        {
            try { app.SharedParametersFilename = original ?? ""; } catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            File.Delete(temp);
        }
    }
}
