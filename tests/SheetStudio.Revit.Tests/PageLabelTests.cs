using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using NUnit.Framework;
using SheetStudio.Revit.Revit;
using static SheetStudio.Revit.Tests.Fixtures;

namespace SheetStudio.Revit.Tests;

[TestFixture]
public class PageLabelTests
{
    private const string Library = @"C:\ProgramData\Autodesk\RVT 2026\Libraries\English\US\Titleblocks\";
    private static readonly string Shots = Path.Combine(Path.GetTempPath(), "SheetStudioLabel");

    private sealed class Overwrite : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) => overwriteParameterValues = true;
        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            return overwriteParameterValues = true;
        }
    }

    private static double Mm(double feet) => UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);

    [Test]
    public void Choices_MostUsedFirst(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            LoadTitleBlock(app, doc, "A3");
            Sheet(doc, "A-110", "DENAH", LoadTitleBlock(app, doc, "A1"));
            var choices = PageLabel.Choices(doc);
            Assert.That((choices[0].Name, choices[0].Usage), Is.EqualTo(("PUPR_KOP_A1", "1 sheet")));
            Assert.That(choices.Single(c => c.Name == "PUPR_KOP_A3").Usage, Is.EqualTo("not used"));
        }
        finally { doc.Close(false); }
    }

    [Test]
    public void Prepare_EmptyTitleBlock_LabelInTheMiddle_WideEnough(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            var path = PageLabel.Prepare(doc, LoadTitleBlock(app, doc, "A1").Family.UniqueId);
            Assert.That(Path.GetFileName(path), Is.EqualTo("PUPR_KOP_A1.rfa"));
            var family = app.OpenDocumentFile(path);
            var label = PageLabel.Find(family)!;
            var sheet = new FilteredElementCollector(family).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().First();
            var box = label.get_BoundingBox(sheet);
            var lines = new FilteredElementCollector(family, sheet.Id).OfClass(typeof(CurveElement)).Select(e => e.get_BoundingBox(sheet)).ToList();
            Assert.That(Mm(box.Min.X + box.Max.X), Is.EqualTo(Mm(lines.Min(b => b.Min.X) + lines.Max(b => b.Max.X))).Within(2));
            Assert.That(Mm(box.Min.Y + box.Max.Y), Is.EqualTo(Mm(lines.Min(b => b.Min.Y) + lines.Max(b => b.Max.Y))).Within(2));
            Assert.That(label.Width, Is.GreaterThan(10 * label.Symbol.get_Parameter(BuiltInParameter.TEXT_SIZE).AsDouble()));
            Assert.That(SharedParameterElement.Lookup(family, ProjectParams.PageGuid), Is.Not.Null);
            family.Close(false);
        }
        finally { doc.Close(false); }
    }

    [Test]
    public void OpensInFamilyEditor_LabelSelected_AndReopensTheSameCopy(UIApplication ui)
    {
        var file = Path.Combine(NewTempDir(), "project.rvt");
        var created = NewDoc(ui.Application);
        LoadTitleBlock(ui.Application, created, "A2");
        created.SaveAs(file);
        created.Close(false);
        var project = ui.OpenAndActivateDocument(file).Document;
        var uid = PageLabel.Choices(project).Single(c => c.Name == "PUPR_KOP_A2").UniqueId;

        var path = PageLabel.Prepare(project, uid);
        App.OpenPageLabel(ui, path);
        var active = ui.ActiveUIDocument;
        Assert.That(active.Document.PathName, Is.EqualTo(path));
        Assert.That(active.Selection.GetElementIds(), Is.EqualTo(new[] { PageLabel.Find(active.Document)!.Id }));
        Assert.That(() => ActiveDocumentRunner.ActiveDoc(ui), Throws.InvalidOperationException);

        Assert.That(PageLabel.Prepare(project, uid), Is.EqualTo(path));
        App.OpenPageLabel(ui, path);
        Assert.That(ui.ActiveUIDocument.Document.PathName, Is.EqualTo(path));
        Assert.That(active.Document.LoadFamily(project, new Overwrite()).Name, Is.EqualTo("PUPR_KOP_A2"));
    }

    [Test]
    public void LoadedBack_PrintsPageAndTotal_AndASecondRunAddsNoSecondLabel(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            FamilySymbol? symbol = null;
            Tx(doc, () =>
            {
                doc.LoadFamily(Library + "A3 metric.rfa", out var f);
                symbol = (FamilySymbol)doc.GetElement(f.GetFamilySymbolIds().First());
                symbol.Activate();
            });
            var sheet = Sheet(doc, "A-110", "DENAH", symbol);
            Tx(doc, () => ProjectParams.EnsurePage(doc));
            var path = PageLabel.Prepare(doc, symbol!.Family.UniqueId);
            Family? loaded = null;
            Tx(doc, () =>
            {
                doc.LoadFamily(path, new Overwrite(), out loaded);
                sheet.get_Parameter(ProjectParams.PageGuid).Set("247 / 247");
            });
            Assert.That(sheet.GetParameters("SS_Halaman").Count, Is.EqualTo(1));
            Assert.That(ProjectParams.PageBound(doc), Is.True);

            if (Directory.Exists(Shots)) Directory.Delete(Shots, true);
            Directory.CreateDirectory(Shots);
            var export = new ImageExportOptions { ExportRange = ExportRange.SetOfViews, FilePath = Path.Combine(Shots, "sheet"), PixelSize = 2000, HLRandWFViewsFileType = ImageFileType.PNG };
            export.SetViewsAndSheets([sheet.Id]);
            doc.ExportImage(export);

            var again = app.OpenDocumentFile(PageLabel.Prepare(doc, new FilteredElementCollector(doc).OfClass(typeof(Family)).Single(f => f.Name == symbol.FamilyName).UniqueId));
            Assert.That(new FilteredElementCollector(again).OfClass(typeof(TextElement)).Cast<TextElement>().Count(t => t.Text.Trim() == "SS_Halaman"), Is.EqualTo(1));
            again.Close(false);
        }
        finally { doc.Close(false); }
    }
}
