using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Clarity.App;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        App.FitWorkArea(this);
    }

    private void LayoutCategories(object sender, SizeChangedEventArgs e) =>
        ((TabControl)sender).TabStripPlacement = e.NewSize.Width < 630 ? Dock.Top : Dock.Left;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && !e.Handled) Close();
    }
}
