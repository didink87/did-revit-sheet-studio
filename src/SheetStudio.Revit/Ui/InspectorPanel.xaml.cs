using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Revit.Ui;

/// <summary>Edits the selected sheet(s). All edits are staged; the pane's APPLY writes them.</summary>
public partial class InspectorPanel : UserControl
{
    public static readonly IValueConverter NotVis = new BoolToVisibility { Invert = true };
    public static readonly IValueConverter NullVis = new NullIsVisible();

    public InspectorPanel()
    {
        InitializeComponent();
    }

    private InspectorViewModel? Vm => DataContext as InspectorViewModel;

    /// <summary>Keys meant for a field must not reach the pane shortcuts (Enter opens the sheet, Delete marks it).</summary>
    private void OnPanelKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape or Key.Delete)) return;
        e.Handled = true;
        if (e.Key == Key.Escape) Vm?.RevertDrafts();
        else if (e.Key == Key.Enter && (ReferenceEquals(e.OriginalSource, PrefixBox) || ReferenceEquals(e.OriginalSource, SuffixBox))) Vm?.ApplyPrefixSuffix.Execute(null);
        else if (e.Key == Key.Enter) Vm?.CommitDrafts();
    }

    private void OnFieldLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Vm?.CommitDrafts();

    private void OnDuplicateMenu(object sender, RoutedEventArgs e)
    {
        if (DuplicateButton.ContextMenu is { } menu)
        {
            menu.DataContext = DataContext;
            menu.PlacementTarget = DuplicateButton;
            menu.IsOpen = true;
        }
    }

    private sealed class NullIsVisible : IValueConverter
    {
        public object Convert(object value, Type t, object p, System.Globalization.CultureInfo c) => value is null ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type t, object p, System.Globalization.CultureInfo c) => Binding.DoNothing;
    }
}
