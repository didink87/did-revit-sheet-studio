using System.Windows;
using System.Windows.Input;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Revit.Ui;

public partial class PreferencesWindow : Window
{
    private readonly ICommand? _pageSetup;

    public PreferencesWindow(PreferencesViewModel vm, ICommand? pageSetup = null)
    {
        _pageSetup = pageSetup;
        InitializeComponent();
        Theme.Apply(this);
        DataContext = vm;
    }

    private void OnPageSetup(object sender, RoutedEventArgs e)
    {
        Close();
        if (_pageSetup?.CanExecute(null) == true) _pageSetup.Execute(null);
    }

    private void OnSaved(object sender, RoutedEventArgs e) => Close();
}
