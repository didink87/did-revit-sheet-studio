using System.Windows;
using SheetStudio.Core.Changes;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Revit.Ui;

/// <summary>Everything APPLY will write, one value per line.</summary>
public partial class PreviewWindow : Window
{
    public PreviewWindow(StudioViewModel vm, ApplyPlan plan, bool confirm)
    {
        InitializeComponent();
        Theme.Apply(this);
        Rows = PlanPreview.Lines(vm.Sheets, plan);
        Grid.ItemsSource = Rows;
        Grid.Visibility = Rows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        Header.Text = PlanPreview.Summary(plan);
        OkButton.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Content = confirm ? "Cancel" : "Close";
    }

    public IReadOnlyList<PlanLine> Rows { get; }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
