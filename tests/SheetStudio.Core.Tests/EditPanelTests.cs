using SheetStudio.Core.Changes;
using SheetStudio.Core.ViewModels;
using static SheetStudio.Core.Tests.Fx;

namespace SheetStudio.Core.Tests;

public class EditPanelTests
{
    private static async Task<(StudioViewModel Vm, FakeGateway Gw)> Loaded()
    {
        var gw = new FakeGateway
        {
            Sheets =
            [
                S("L1", "A-110", "DENAH LANTAI 1") with { Params = new Dictionary<string, string> { ["Drawn By"] = "BUDI" } },
                S("L2", "A-111", "DENAH LANTAI 2") with { Params = new Dictionary<string, string> { ["Drawn By"] = "ANI" } },
                S("X1", "IR-001", "RENDER"),
            ],
        };
        var vm = new StudioViewModel(gw);
        await vm.LoadAsync();
        return (vm, gw);
    }

    [Fact]
    public async Task Header_ShowsNumberAndTitle_OrCount()
    {
        var (vm, _) = await Loaded();
        Assert.Equal("No sheet selected", vm.Inspector.HeaderNumber);
        vm.Layers.Click("L1");
        Assert.Equal(("A-110", "DENAH LANTAI 1"), (vm.Inspector.HeaderNumber, vm.Inspector.HeaderTitle));
        vm.Layers.CtrlClick("L2");
        Assert.Equal(("2 sheets selected", "Edits apply to all of them"), (vm.Inspector.HeaderNumber, vm.Inspector.HeaderTitle));
    }

    [Fact]
    public async Task ChangedFields_ShowPreviousValue()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        Assert.Null(vm.Inspector.TitleWas);
        vm.Inspector.Title = "DENAH BARU";
        vm.Inspector.CommitDrafts();
        Assert.Equal("was DENAH LANTAI 1", vm.Inspector.TitleWas);
        vm.Inspector.SheetType = 2;
        Assert.Equal("was A-110", vm.Inspector.NumberWas);
        vm.Inspector.Params[0].Value = "CICI";
        vm.Inspector.CommitDrafts();
        Assert.Equal("was BUDI", vm.Inspector.Params[0].Was);
        Assert.Equal("Sheet parameters (1 changed)", vm.Inspector.ParamsHeader);
        vm.Layers.CtrlClick("L2");
        Assert.Equal("changed on 1 of 2 sheets", vm.Inspector.TitleWas);
    }

    [Fact]
    public async Task TypedTitleAndParam_GoToTheSheetTheyWereTypedFor()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.Title = "DENAH BARU";
        vm.Inspector.Params[0].Value = "CICI";
        vm.Layers.Click("L2");
        Assert.Equal("DENAH BARU", vm.Current.Changes["L1"].NewTitle);
        Assert.Equal("CICI", vm.Current.Changes["L1"].NewParams!["Drawn By"]);
        Assert.False(vm.Current.Changes.ContainsKey("L2"));
        Assert.Equal("DENAH LANTAI 2", vm.Inspector.Title);
    }

    [Fact]
    public async Task TypedTitle_SurvivesReload_AndEscapeRestoresIt()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.Title = "SETENGAH JAL";
        await vm.SafeLoadAsync();
        Assert.Equal("SETENGAH JAL", vm.Inspector.Title);
        vm.Inspector.RevertDrafts();
        Assert.Equal("DENAH LANTAI 1", vm.Inspector.Title);
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact]
    public async Task ParamFields_KeepTheirObjects_SoTabbingKeepsFocus()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        var field = vm.Inspector.Params[0];
        field.Value = "CICI";
        vm.Inspector.CommitDrafts();
        Assert.Same(field, vm.Inspector.Params[0]);
        Assert.Equal(("CICI", "was BUDI"), (field.Value, field.Was));
    }

    [Fact]
    public async Task BlankTitle_IsRefused_WithMessage()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.Title = "  ";
        vm.Inspector.CommitDrafts();
        Assert.Equal("DENAH LANTAI 1", vm.Inspector.Title);
        Assert.Equal("A title cannot be empty", vm.Status);
    }

    [Theory]
    [InlineData("25", 1, "A-125")]
    [InlineData("abc", 0, "A-110")]
    [InlineData("120", 0, "A-110")]
    public async Task SequenceText_CommitsOrExplains(string typed, int pending, string number)
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.SeqText = typed;
        vm.Inspector.CommitDrafts();
        Assert.Equal(pending, vm.PendingCount);
        Assert.Equal(number, vm.Inspector.HeaderNumber);
        if (pending == 0) Assert.Equal("The sequence must be a number from 0 to 99", vm.Status);
    }

    [Fact]
    public async Task NumberFields_ExplainWhyTheyAreOff()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("X1");
        Assert.False(vm.Inspector.CanEditNumber);
        Assert.Contains("naming standard", vm.Inspector.NumberNote);
        vm.Layers.ToggleLock("L1");
        vm.Layers.Click("L1");
        Assert.False(vm.Inspector.CanEditNumber);
        Assert.Contains("Locked", vm.Inspector.NumberNote);
        vm.Layers.Click("L2");
        Assert.True(vm.Inspector.CanEditNumber);
        Assert.Null(vm.Inspector.NumberNote);
    }

    [Fact]
    public async Task ArrowKeys_MoveSelection_ThroughVisibleRows()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Layers.SelectNeighbour(+1);
        Assert.Equal(["L2"], vm.Layers.SelectedSheetIds());
        vm.Layers.SelectNeighbour(-1);
        Assert.Equal(["L1"], vm.Layers.SelectedSheetIds());
    }

    [Fact]
    public async Task Preview_ListsOneLinePerValue()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Click("L1");
        vm.Inspector.Title = "DENAH BARU";
        vm.Inspector.Params[0].Value = "CICI";
        vm.Inspector.InSheetList = false;
        vm.Inspector.SeqText = "25";
        vm.Inspector.CommitDrafts();
        vm.Layers.Click("X1");
        vm.Layers.MarkDelete();
        var plan = vm.BuildPlan();
        Assert.Equal(
        [
            new PlanLine("A-110", "Number", "A-110", "A-125"),
            new PlanLine("A-110", "Title", "DENAH LANTAI 1", "DENAH BARU"),
            new PlanLine("A-110", "Show in sheet list", "Yes", "No"),
            new PlanLine("A-110", "Drawn By", "BUDI", "CICI"),
            new PlanLine("IR-001", "Delete sheet", "RENDER", "(deleted)"),
        ], PlanPreview.Lines(vm.Sheets, plan).Where(l => l.Sheet != "A-111"));
        Assert.Contains("1 sheet deleted", PlanPreview.Summary(plan));
    }
}
