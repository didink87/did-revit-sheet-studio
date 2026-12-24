using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Revit.Ui;

/// <summary>Asks which title block family receives the page number label.</summary>
public partial class TitleBlockWindow : Window
{
    public TitleBlockWindow(IReadOnlyList<TitleBlockChoice> choices)
    {
        InitializeComponent();
        Theme.Apply(this);
        List.ItemsSource = choices;
        List.SelectedIndex = 0;
        if (choices.Count > 0)
        {
            Loaded += (_, _) => (List.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            return;
        }
        Heading.Text = "This project has no title block";
        Hint.Text = "Load one with Insert > Load Family, then press Set up page numbers again.";
        List.Visibility = OpenButton.Visibility = Visibility.Collapsed;
        CancelButton.Content = "Close";
    }

    public TitleBlockChoice? Choice => List.SelectedItem as TitleBlockChoice;

    private void OnOpen(object sender, RoutedEventArgs e) => DialogResult = Choice is not null;

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListBoxItem) DialogResult = true;
    }
}
