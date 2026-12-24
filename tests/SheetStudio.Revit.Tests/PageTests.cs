using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using NUnit.Framework;
using SheetStudio.Core.Changes;
using SheetStudio.Core.Model;
using SheetStudio.Core.Preferences;
using SheetStudio.Core.ViewModels;
using SheetStudio.Revit.Revit;
using static SheetStudio.Revit.Tests.Fixtures;

namespace SheetStudio.Revit.Tests;

[TestFixture]
public class PageTests
{
    private static string SetUp(Document doc)
    {
        var file = Path.Combine(NewTempDir(), "params.txt");
        Tx(doc, () => ProjectParams.EnsurePage(doc, file));
        return file;
    }

    private static StudioSnapshot Read(Document doc) => SnapshotReader.Read(doc, Prefs.Default, ProjectState.Empty);

    private static ApplyPlan PagePlan(Document doc, Dictionary<string, string> pages) =>
        new(SnapshotReader.DocumentKey(doc), [], [], [], new Dictionary<string, string>(), ProjectState.Empty) { Pages = pages };

    [Test]
    public void EnsurePage_BindsToSheets_Once_AndWritesFamilyFile(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            var original = app.SharedParametersFilename;
            var a = Sheet(doc, "A-110", "DENAH");
            Assert.That(Read(doc).PagesReady, Is.False);
            var file = SetUp(doc);
            SetUp(doc);
            Assert.That(Read(doc).PagesReady, Is.True);
            Assert.That(a.GetParameters("SS_Halaman").Count, Is.EqualTo(1));
            Assert.That(File.ReadAllText(file), Does.Contain("SS_Halaman").And.Contain(ProjectParams.PageGuid.ToString()));
            Assert.That(app.SharedParametersFilename, Is.EqualTo(original));
        }
        finally { doc.Close(false); }
    }

    [Test]
    public void EnsurePage_ParameterAlreadyLoadedByAFamily_IsStillBound(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            var a = Sheet(doc, "A-110", "DENAH");
            var previous = app.SharedParametersFilename;
            var file = SetUp(doc);
            Tx(doc, () => doc.ParameterBindings.Remove(SharedParameterElement.Lookup(doc, ProjectParams.PageGuid).GetDefinition()));
            if (SharedParameterElement.Lookup(doc, ProjectParams.PageGuid) is null)
                Tx(doc, () =>
                {
                    app.SharedParametersFilename = file;
                    SharedParameterElement.Create(doc, (ExternalDefinition)app.OpenSharedParameterFile().Groups.get_Item("SheetStudio").Definitions.get_Item("SS_Halaman"));
                    app.SharedParametersFilename = previous;
                });
            Assert.That(SharedParameterElement.Lookup(doc, ProjectParams.PageGuid), Is.Not.Null);
            Assert.That(Read(doc).PagesReady, Is.False);
            SetUp(doc);
            Assert.That(a.get_Parameter(ProjectParams.PageGuid), Is.Not.Null);
        }
        finally { doc.Close(false); }
    }

    [Test]
    public void Apply_WritesPages_OneUndoGroup_AndSnapshotReadsThem(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            var a = Sheet(doc, "A-110", "DENAH");
            var b = Sheet(doc, "A-111", "DENAH 2");
            SetUp(doc);
            var report = ApplyExecutor.Apply(doc, PagePlan(doc, new() { [a.UniqueId] = "1 / 2", [b.UniqueId] = "2 / 2" }));
            Assert.That((report.PagesWritten, report.Skipped.Count, report.Aborted), Is.EqualTo((2, 0, false)));
            Assert.That(Read(doc).Sheets.Single(s => s.UniqueId == b.UniqueId).PageText, Is.EqualTo("2 / 2"));
        }
        finally { doc.Close(false); }
    }

    [Test]
    public void Apply_NumberClash_IsAborted_AndWritesNoPages(Application app)
    {
        var doc = NewDoc(app);
        try
        {
            var a = Sheet(doc, "A-110", "DENAH");
            Sheet(doc, "A-130", "LAIN");
            SetUp(doc);
            var plan = PagePlan(doc, new() { [a.UniqueId] = "1 / 2" }) with
            {
                Renumber = [new(a.UniqueId, "SSTMP-TEST00-001", "A-130")],
                ExpectedVersi = new Dictionary<string, string> { [a.UniqueId] = SheetSnapshot.MakeVersi("A-110", "DENAH") },
            };
            var report = ApplyExecutor.Apply(doc, plan);
            Assert.That((report.Aborted, report.PagesWritten), Is.EqualTo((true, 0)));
            Assert.That((a.SheetNumber, a.get_Parameter(ProjectParams.PageGuid).AsString() ?? ""), Is.EqualTo(("A-110", "")));
        }
        finally { doc.Close(false); }
    }
}
