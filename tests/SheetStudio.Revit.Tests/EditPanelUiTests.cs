using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NUnit.Framework;
using Rect = System.Windows.Rect;
using SheetStudio.Core.Pages;
using SheetStudio.Core.ViewModels;
using SheetStudio.Revit.Ui;

namespace SheetStudio.Revit.Tests;

/// <summary>Drives the real controls in a hosted window, and saves pictures of every screen in both themes.</summary>
[TestFixture]
public class EditPanelUiTests
{
    private static readonly string Shots = Path.Combine(Path.GetTempPath(), "SheetStudio.Screens");

    private static void Pump(FrameworkElement e)
    {
        e.UpdateLayout();
        e.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
    }

    private static async Task<(StudioViewModel Vm, UiSmokeTests.Fake Gw, StudioPane Pane, Window Host)> Open(double width = 900, bool pages = false)
    {
        var gw = new UiSmokeTests.Fake { PagesReady = pages };
        var vm = new StudioViewModel(gw);
        await vm.LoadAsync();
        var pane = new StudioPane(vm);
        var host = new Window { Content = pane, Width = width, Height = 760, Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false };
        host.Show();
        Pump(pane);
        return (vm, gw, pane, host);
    }

    private static void Press(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target)!;
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent };
        target.RaiseEvent(args);
    }

    private static InspectorPanel Panel(StudioPane pane) => (InspectorPanel)pane.InspectorHost.Content;

    [Test]
    public async Task Counter_FollowsSelection()
    {
        var (vm, _, pane, host) = await Open();
        try
        {
            Assert.That(pane.PageCounter.Text, Is.EqualTo("3 pages"));
            vm.Layers.Click("L2");
            Pump(pane);
            Assert.That(pane.PageCounter.Text, Is.EqualTo("Page 2 of 3"));
            Assert.That(pane.PageSetupButton.Visibility, Is.EqualTo(Visibility.Visible));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task Counter_WhenSetUp_KeepsButton_ShowsPendingNote()
    {
        var (_, _, pane, host) = await Open(pages: true);
        try
        {
            Assert.That(pane.PageSetupButton.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(pane.PageNote.Text, Does.Contain("out of date on 3 sheets"));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task SequenceBox_Enter_Commits_AndDoesNotOpenTheSheet()
    {
        var (vm, gw, pane, host) = await Open();
        try
        {
            vm.Layers.Click("L1");
            Pump(pane);
            var panel = Panel(pane);
            panel.SeqBox.Text = "25";
            Press(panel.SeqBox, Key.Enter);
            Pump(pane);
            Assert.That(gw.Opened, Is.Empty);
            Assert.That(panel.HeaderNumber.Text, Is.EqualTo("A-125"));
            Assert.That(panel.NumberWas.Text, Is.EqualTo("was A-110"));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task TitleBox_Enter_Commits_Escape_Restores_KeepsSelection()
    {
        var (vm, _, pane, host) = await Open();
        try
        {
            vm.Layers.Click("L1");
            Pump(pane);
            var panel = Panel(pane);
            panel.TitleBox.Text = "SALAH";
            Press(panel.TitleBox, Key.Escape);
            Pump(pane);
            Assert.That(panel.TitleBox.Text, Is.EqualTo("DENAH LANTAI 1"));
            Assert.That(vm.Layers.SelectedSheetIds(), Is.EqualTo(new[] { "L1" }));
            panel.TitleBox.Text = "DENAH BARU";
            Press(panel.TitleBox, Key.Enter);
            Pump(pane);
            Assert.That(vm.Current.Changes["L1"].NewTitle, Is.EqualTo("DENAH BARU"));
            Assert.That(panel.TitleWas.Text, Is.EqualTo("was DENAH LANTAI 1"));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task NarrowPane_ApplyStaysInside()
    {
        var (vm, _, pane, host) = await Open(260);
        try
        {
            vm.Layers.ToggleEye("L1");
            Pump(pane);
            var right = pane.ApplyButton.TranslatePoint(new Point(pane.ApplyButton.ActualWidth, 0), pane).X;
            Assert.That(right, Is.LessThanOrEqualTo(pane.ActualWidth));
            Assert.That(VisualTreeHelper.GetDescendantBounds(pane.ApplyButton).Width, Is.GreaterThan(40));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task TypeBox_AndCheckBox_AndDelete_StageChanges()
    {
        var (vm, _, pane, host) = await Open();
        try
        {
            vm.Layers.Click("L1");
            Pump(pane);
            var panel = Panel(pane);
            Assert.That(panel.TypeBox.SelectedValue, Is.EqualTo(1));
            panel.TypeBox.SelectedValue = 3;
            panel.InListBox.IsChecked = false;
            panel.DeleteButton.Command.Execute(null);
            Pump(pane);
            var c = vm.Current.Changes["L1"];
            Assert.That((c.NewType, c.InSheetList, c.Delete), Is.EqualTo(((int?)3, (bool?)false, true)));
            Assert.That(panel.DeleteButton.Content, Is.EqualTo("Keep sheet"));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task Search_Enter_DoesNotOpen_Escape_ClearsText()
    {
        var (vm, gw, pane, host) = await Open();
        try
        {
            vm.Layers.Click("L1");
            pane.Search.Text = "LANTAI 1";
            Press(pane.Search, Key.Enter);
            Assert.That(gw.Opened, Is.Empty);
            Press(pane.Search, Key.Escape);
            Assert.That((pane.Search.Text, vm.Layers.SelectedSheetIds().Count), Is.EqualTo(("", 1)));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task LayerList_DownArrow_MovesSelection()
    {
        var (vm, _, pane, host) = await Open();
        try
        {
            vm.Layers.Click("L1");
            var source = PresentationSource.FromVisual(pane.LayersView.LayerList)!;
            pane.LayersView.LayerList.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Down) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert.That(vm.Layers.SelectedSheetIds(), Is.EqualTo(new[] { "L2" }));
        }
        finally { host.Close(); }
    }

    [Test]
    public async Task Preferences_PageFormat_IsSelectable()
    {
        var vm = new StudioViewModel(new UiSmokeTests.Fake());
        await vm.LoadAsync();
        var prefs = vm.NewPreferences();
        var w = new PreferencesWindow(prefs) { Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show();
        try
        {
            Pump(w);
            Assert.That(w.PageFormatBox.Text, Is.EqualTo("12 / 247"));
            w.PageFormatBox.SelectedValue = PageFormat.Dari;
            Assert.That(prefs.PageFormat, Is.EqualTo(PageFormat.Dari));
        }
        finally { w.Close(); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Screens_RenderInTheme(bool dark)
    {
        Directory.CreateDirectory(Shots);
        var tag = dark ? "dark" : "light";
        foreach (var width in new[] { 900.0, 300.0 })
        {
            var (vm, _, pane, host) = await Open(width, pages: width > 500);
            Theme.Apply(pane, dark);
            Shoot(host, $"pane-{width}-empty-{tag}");
            vm.Layers.Click("L1");
            vm.Inspector.Title = "DENAH LANTAI DASAR";
            vm.Inspector.Params[0].Value = "BUDI";
            vm.Inspector.SheetType = 2;
            Panel(pane).ParamsSection.IsExpanded = true;
            Panel(pane).TitleTools.IsExpanded = true;
            vm.Layers.MarkDeleteKeys(["T1"]);
            Shoot(host, $"pane-{width}-edit-{tag}");
            vm.Layers.CtrlClick("L2");
            Shoot(host, $"pane-{width}-multi-{tag}");
            if (width > 500)
            {
                vm.Layers.Click("L1");
                var create = vm.NewCreateSheet();
                var batch = vm.NewBatch();
                batch.LoadPreset("DENAH SEMUA LANTAI");
                batch.Preview();
                foreach (var (name, w) in new (string, Window)[]
                         {
                             ("preview", new PreviewWindow(vm, vm.BuildPlan(), confirm: true)), ("setup", new TitleBlockWindow([new("F1", "KOP_PROYEK_A1", 74), new("F2", "KOP_PROYEK_A3", 1), new("F3", "A1 metric", 0)])), ("setup-empty", new TitleBlockWindow([])),
                             ("prefs", new PreferencesWindow(vm.NewPreferences())), ("create", new CreateSheetWindow(create)), ("batch", new BatchWindow(batch)),
                         })
                {
                    Theme.Apply(w, dark);
                    w.WindowStartupLocation = WindowStartupLocation.Manual;
                    w.Left = -5000;
                    w.Show();
                    Shoot(w, $"{name}-{tag}");
                    w.Close();
                }
            }
            host.Close();
        }
        Assert.That(Directory.GetFiles(Shots, $"*-{tag}.png"), Has.Length.EqualTo(12));
    }

    private static void Shoot(Window w, string name)
    {
        Pump(w);
        var root = (FrameworkElement)w.Content;
        var size = new Size(root.ActualWidth + root.Margin.Left + root.Margin.Right, root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(w.Background, null, new Rect(size));
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(root.Margin.Left, root.Margin.Top, root.ActualWidth, root.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bmp) } };
        using var f = File.Create(Path.Combine(Shots, name + ".png"));
        png.Save(f);
    }
}
