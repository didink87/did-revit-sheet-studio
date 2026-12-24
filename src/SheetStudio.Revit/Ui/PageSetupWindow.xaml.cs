using System.Runtime.InteropServices;
using System.Windows;

namespace SheetStudio.Revit.Ui;

/// <summary>Steps for placing the page label in a title block; the Revit API cannot create labels.</summary>
public partial class PageSetupWindow : Window
{
    public PageSetupWindow(string parameterFile)
    {
        InitializeComponent();
        Theme.Apply(this);
        PathBox.Text = parameterFile;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(PathBox.Text);
            CopyButton.Content = "Copied";
        }
        catch (ExternalException)
        {
            // Another program can hold the clipboard; leave the path selected for Ctrl+C.
            PathBox.Focus();
            PathBox.SelectAll();
        }
    }
}
