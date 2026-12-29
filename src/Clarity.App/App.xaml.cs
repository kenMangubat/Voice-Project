using System.Windows;
using System.Windows.Input;

namespace Clarity.App;

public partial class App : Application
{
    public App()
    {
        BindCaption(SystemCommands.MinimizeWindowCommand, SystemCommands.MinimizeWindow);
        BindCaption(SystemCommands.MaximizeWindowCommand, SystemCommands.MaximizeWindow);
        BindCaption(SystemCommands.RestoreWindowCommand, SystemCommands.RestoreWindow);
        BindCaption(SystemCommands.CloseWindowCommand, SystemCommands.CloseWindow);
    }

    private static void BindCaption(RoutedCommand command, Action<Window> action) =>
        CommandManager.RegisterClassCommandBinding(typeof(Window),
            new CommandBinding(command, (sender, _) => action((Window)sender)));

    internal static void FitWorkArea(Window window)
    {
        Rect area = SystemParameters.WorkArea;
        window.Width = Math.Min(area.Width, window.Width);
        window.Height = Math.Min(area.Height, window.Height);
    }
}
