using SheetStudio.Core.Create;
using SheetStudio.Core.Model;
using SheetStudio.Core.Pages;
using SheetStudio.Core.Preferences;
using SheetStudio.Core.ViewModels;
using static SheetStudio.Core.Tests.Fx;

namespace SheetStudio.Core.Tests;

public class PageNumbersTests
{
    private static async Task<(StudioViewModel Vm, FakeGateway Gw)> Loaded(bool ready = true, params SheetSnapshot[] extra)
    {
        var gw = new FakeGateway
        {
            PagesReady = ready,
            Sheets = [S("T1", "A-201", "TAMPAK DEPAN"), S("L1", "A-110", "DENAH LANTAI 1"), S("L2", "A-111", "DENAH LANTAI 2"), .. extra],
        };
        var vm = new StudioViewModel(gw);
        await vm.LoadAsync();
        return (vm, gw);
    }

    [Theory]
    [InlineData(PageFormat.Garis, "12 / 247")]
    [InlineData(PageFormat.Dari, "12 dari 247")]
    [InlineData(PageFormat.Of, "12 of 247")]
    public void Format_Styles(PageFormat f, string expected) => Assert.Equal(expected, PageNumbers.Format(f, 12, 247));

    [Fact]
    public async Task Counter_TotalSingleMultipleAndGroup()
    {
        var (vm, _) = await Loaded();
        Assert.Equal("3 pages", vm.PageStatus);
        vm.Layers.Click("L2");
        Assert.Equal("Page 2 of 3", vm.PageStatus);
        vm.Layers.Click("A|1");
        Assert.Equal("2 of 3 selected", vm.PageStatus);
        vm.Layers.ClearSelection.Execute(null);
        Assert.Equal("3 pages", vm.PageStatus);
    }

    [Fact]
    public async Task Counter_FollowsStagedOrder_AndIgnoresFilter()
    {
        var (vm, _) = await Loaded();
        vm.Layers.Filter = "TAMPAK";
        vm.Layers.Click("T1");
        Assert.Equal("Page 3 of 3", vm.PageStatus);
        vm.Layers.Filter = "";
        vm.Layers.Drop(["L2"], "L1", DropPosition.Sebelum);
        vm.Layers.Click("L2");
        Assert.Equal("Page 1 of 3", vm.PageStatus);
    }

    [Fact]
    public async Task HiddenAndDeletedSheets_AreNotPages()
    {
        var (vm, _) = await Loaded();
        vm.Layers.ToggleEye("L1");
        vm.Layers.Click("L1");
        Assert.Equal("Not counted (hidden from sheet list)", vm.PageStatus);
        vm.Layers.Click("L2");
        Assert.Equal("Page 1 of 2", vm.PageStatus);
        vm.Layers.MarkDelete();
        Assert.Equal("Not counted (marked for deletion)", vm.PageStatus);
    }

    [Fact]
    public async Task NotSetUp_CounterWorks_NothingToWrite()
    {
        var (vm, _) = await Loaded(ready: false);
        Assert.Equal("3 pages", vm.PageStatus);
        Assert.Empty(vm.PageUpdates);
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact]
    public async Task SetUp_PageOnlyApply_IsEnabled_AndSettles()
    {
        var (vm, gw) = await Loaded();
        Assert.Equal(1, vm.PendingCount);
        Assert.True(vm.Apply.CanExecute(null));
        Assert.True(await vm.ApplyAsync());
        Assert.Equal("2 / 3", gw.Applied[0].Pages["L2"]);
        Assert.Equal(0, vm.PendingCount);
        Assert.Contains("3 sheets", vm.Status);
    }

    [Fact]
    public async Task SheetDeletedOutside_OnlyStaleTextsPending()
    {
        var (vm, gw) = await Loaded();
        await vm.ApplyAsync();
        gw.Sheets.RemoveAll(s => s.UniqueId == "T1");
        await vm.SafeLoadAsync();
        Assert.Equal("1 / 2", vm.PageUpdates["L1"]);
        Assert.Equal(1, vm.PendingCount);
    }

    [Fact]
    public async Task BorrowedSheet_CountsAsPage_ButNeverPending()
    {
        var (vm, _) = await Loaded(true, S("L3", "A-112", "DENAH LANTAI 3", editable: false));
        Assert.Equal("4 pages", vm.PageStatus);
        Assert.DoesNotContain("L3", vm.PageUpdates.Keys);
    }

    [Fact]
    public async Task HiddenSheet_TextIsCleared()
    {
        var (vm, _) = await Loaded(true, S("L3", "A-112", "DENAH LANTAI 3") with { PageText = "9 / 9", InSheetList = false });
        Assert.Equal("", vm.PageUpdates["L3"]);
    }

    [Fact]
    public async Task AfterCreate_WritesPages_OnlyWhenNothingStaged()
    {
        var (vm, gw) = await Loaded();
        gw.Sheets.Add(S("L3", "A-112", "DENAH LANTAI 3"));
        await vm.AfterCreateAsync(new CreateReport([("DENAH LANTAI 3", true, null, "L3")], false));
        Assert.Equal(1, gw.PageWrites);
        Assert.Equal(0, vm.PendingCount);
        Assert.Contains("1 sheet created", vm.Status);

        vm.Layers.RenameInline("L1", "JUDUL BARU");
        gw.Sheets.Add(S("L4", "A-113", "DENAH LANTAI 4"));
        await vm.AfterCreateAsync(new CreateReport([("DENAH LANTAI 4", true, null, "L4")], false));
        Assert.Equal(1, gw.PageWrites);
        Assert.Equal(2, vm.PendingCount);
    }

    [Fact]
    public async Task FormatChange_MakesTextsPending()
    {
        var (vm, _) = await Loaded();
        await vm.ApplyAsync();
        await vm.SavePrefsAsync(vm.Snapshot.Prefs with { PageFormat = PageFormat.Dari }, userLevel: false);
        Assert.Equal("1 dari 3", vm.PageUpdates["L1"]);
    }

    [Fact]
    public void PageFormat_SurvivesMerge_AndDefaultsForOldFiles()
    {
        var json = PreferencesStore.Serialize(Prefs.Default with { PageFormat = PageFormat.Of });
        Assert.Equal(PageFormat.Of, PreferencesStore.Merge(Prefs.Default, null, json).PageFormat);
        Assert.Equal(PageFormat.Garis, PreferencesStore.Merge(Prefs.Default, "{\"Mulai\":1}", null).PageFormat);
    }

    [Fact]
    public async Task SetUpPages_OpensChosenTitleBlock_WithNumbersWritten()
    {
        var (vm, gw) = await Loaded(ready: false);
        vm.PickTitleBlock = c => c[1];
        await ((AsyncRelayCommand)vm.SetUpPages).ExecuteAsync(null);
        Assert.Equal(["F2"], gw.PageLabelsOpened);
        Assert.True(vm.PagesReady);
        Assert.Equal("2 / 3", vm.Sheets.Single(s => s.UniqueId == "L2").PageText);
        Assert.Equal(0, vm.PendingCount);
        Assert.Contains("KOP_A3", vm.Status);
    }

    [Fact]
    public async Task SetUpPages_Cancelled_ChangesNothing()
    {
        var (vm, gw) = await Loaded(ready: false);
        vm.PickTitleBlock = _ => null;
        await ((AsyncRelayCommand)vm.SetUpPages).ExecuteAsync(null);
        Assert.Empty(gw.PageLabelsOpened);
        Assert.False(gw.PagesReady);
        Assert.Equal(0, gw.PageWrites);
    }

    [Fact]
    public async Task SetUpPages_WithStagedEdits_KeepsThem_AndWritesNoNumbers()
    {
        var (vm, gw) = await Loaded();
        vm.PickTitleBlock = c => c[0];
        vm.Layers.RenameInline("L1", "JUDUL BARU");
        await ((AsyncRelayCommand)vm.SetUpPages).ExecuteAsync(null);
        Assert.Equal(["F1"], gw.PageLabelsOpened);
        Assert.Equal(0, gw.PageWrites);
        Assert.Equal("JUDUL BARU", vm.Current.Changes["L1"].NewTitle);
    }

    [Fact]
    public async Task Drag_AfterApply_MakesBothSheetsPending_WithTotal()
    {
        var (vm, gw) = await Loaded();
        await vm.ApplyAsync();
        vm.Layers.Drop(["L2"], "L1", DropPosition.Sebelum);
        Assert.Equal(("1 / 3", "2 / 3"), (vm.PageUpdates["L2"], vm.PageUpdates["L1"]));
        Assert.True(await vm.ApplyAsync());
        Assert.Equal("1 / 3", vm.Sheets.Single(s => s.UniqueId == "L2").PageText);
        Assert.Empty(vm.PageUpdates);
    }
}
