using SheetStudio.Core.Create;
using SheetStudio.Core.Layers;
using SheetStudio.Core.ViewModels;
using static SheetStudio.Core.Tests.Fx;

namespace SheetStudio.Core.Tests;

/// <summary>Staged work survives refresh and refusal, and only real differences count as pending.</summary>
public class StagedWorkTests
{
    private static async Task<(StudioViewModel Vm, FakeGateway Gw)> Loaded()
    {
        var gw = new FakeGateway
        {
            Sheets =
            [
                S("L1", "A-110", "DENAH LANTAI 1") with { Params = new Dictionary<string, string> { ["Drawn By"] = "BUDI" } },
                S("L2", "A-111", "DENAH LANTAI 2"),
            ],
        };
        var vm = new StudioViewModel(gw);
        await vm.LoadAsync();
        return (vm, gw);
    }

    [Fact]
    public async Task Refresh_KeepsStagedChanges()
    {
        var (vm, gw) = await Loaded();
        vm.Layers.RenameInline("L1", "JUDUL BARU");
        gw.Sheets.Add(S("L3", "A-112", "DENAH LANTAI 3"));
        await vm.SafeLoadAsync();
        Assert.Equal(1, vm.PendingCount);
        Assert.Contains(vm.Layers.Rows, r => r.Key == "L3");
    }

    [Fact]
    public async Task Refresh_WithNothingStaged_TakesOrderFromModel()
    {
        var (vm, gw) = await Loaded();
        gw.State = State(new() { ["A|1"] = ["L2", "L1"] });
        await vm.SafeLoadAsync();
        Assert.Equal(["L2", "L1"], vm.Layers.Rows.Where(r => r.Kind == RowKind.Lembar).Select(r => r.Key));
    }

    [Fact]
    public async Task Refresh_OtherDocument_KeepsStaged_ThenDiscardShowsIt()
    {
        var (vm, gw) = await Loaded();
        vm.Layers.RenameInline("L1", "JUDUL BARU");
        gw.DocumentKey = "doc2";
        gw.Sheets = [S("X1", "S-101", "DENAH PONDASI")];
        await vm.SafeLoadAsync();
        Assert.Equal(1, vm.PendingCount);
        Assert.Equal("doc1", vm.Snapshot.DocumentKey);
        vm.Discard.Execute(null);
        Assert.Equal("doc2", vm.Snapshot.DocumentKey);
    }

    [Fact]
    public async Task Apply_Aborted_KeepsStagedChanges()
    {
        var (vm, gw) = await Loaded();
        vm.Layers.RenameInline("L1", "JUDUL BARU");
        gw.ApplyResult = new ApplyReport(0, [("L1", "Revit cancelled the transaction")]) { Aborted = true };
        Assert.False(await vm.ApplyAsync());
        Assert.Equal(1, vm.PendingCount);
        Assert.Contains("Revit cancelled the transaction", vm.Status);
    }

    [Fact]
    public async Task EyeOffAndOn_IsNoChange()
    {
        var (vm, _) = await Loaded();
        vm.Layers.ToggleEye("L1");
        Assert.Equal(1, vm.PendingCount);
        vm.Layers.ToggleEye("L1");
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact]
    public async Task ParamBoxLeftUntouched_IsNoChange_AndNoUndoStep()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.ApplyParam.Execute(vm.Inspector.Params[0]);
        Assert.Equal(0, vm.PendingCount);
        Assert.False(vm.Undo.CanExecute(null));
    }

    [Fact]
    public async Task ParamAppliedTwice_IsOneUndoStep()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        var f = vm.Inspector.Params[0];
        f.Value = "ANI";
        vm.Inspector.ApplyParam.Execute(f);
        vm.Inspector.ApplyParam.Execute(f);
        vm.Undo.Execute(null);
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact]
    public async Task TitleBlockChangedBack_IsNoChange()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.TitleBlockType = "PUPR_KOP_A2";
        vm.Inspector.TitleBlockType = "PUPR_KOP_A3";
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact]
    public async Task GroupEye_FollowsItsSheets()
    {
        var (vm, _) = await Loaded();
        LayerRowViewModel Group() => vm.Layers.Rows.First(r => r.Key == "A|1");
        Assert.True(Group().InSheetList);
        vm.Layers.ToggleEye("L1");
        Assert.False(Group().InSheetList);
    }

    [Fact]
    public async Task ProfileChange_TakesEffectAtOnce()
    {
        var (vm, _) = await Loaded();
        await vm.SavePrefsAsync(vm.Snapshot.Prefs with { ProfileId = "uds" }, userLevel: false);
        Assert.Equal("uds", vm.Profile.Id);
    }

    [Fact]
    public async Task BatchRowEditedAfterPreview_CreatesTheEditedTitle()
    {
        var (vm, gw) = await Loaded();
        var b = vm.NewBatch();
        b.ImportCsv("KIND;SUBJECT;LEVEL;NUMBER;TITLE;SCALE;PAPER;CREATE VIEW\n;;;A-701;JUDUL LAMA;;A3;NO");
        b.Preview();
        b.Rows[0].Judul = "JUDUL DIKOREKSI";
        Assert.Equal("JUDUL DIKOREKSI", b.Rows[0].PlannedTitle);
        await b.RunAsync();
        Assert.Equal("JUDUL DIKOREKSI", gw.Created[0][0].Name.Title);
    }

    [Fact]
    public async Task SingleCreateFailure_ShowsReason_AndKeepsDialogOpen()
    {
        var (vm, gw) = await Loaded();
        gw.CreateResult = new CreateReport([("DENAH", false, "A-701: number is already in use", null)], false);
        var c = vm.NewCreateSheet();
        c.Picker.FreeTitle = "DENAH KHUSUS";
        c.Kertas = Kertas.A3;
        c.TitleBlockType = "PUPR_KOP_A3";
        string? why = null;
        var closed = false;
        c.CreateFailed += m => why = m;
        c.Closed += () => closed = true;
        await c.CreateAsync();
        Assert.Contains("already in use", why);
        Assert.False(closed);
    }
}
