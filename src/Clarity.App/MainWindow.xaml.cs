using System.ComponentModel;
using System.Windows;
using System.Windows.Input;

namespace Clarity.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly GlobalHotkeyManager _hotkeys = new();
    private SettingsWindow? _settings;
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        App.FitWorkArea(this);
        DataContext = _vm;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hotkeys.Attach(this);
        _hotkeys.BypassHotkeyPressed += () => Dispatcher.InvokeAsync(() => _vm.ToggleBypassCommand.Execute(null));
        _vm.UpdateHotkeyStatus(_hotkeys.IsBypassHotkeyRegistered);

        await _vm.InitializeAsync();
    }

    private void OpenSettings(object sender, ExecutedRoutedEventArgs e)
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow { Owner = this, DataContext = _vm };
            _settings.Closed += (_, _) => _settings = null;
            _settings.Show();
        }
        if (_settings.WindowState == WindowState.Minimized)
            _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closing)
        {
            e.Cancel = true;
            return;
        }
        _hotkeys.Dispose();
        _vm.Dispose();
        if (_vm.KeepAudioHostAliveOnClose) return;

        // Let the dispatcher finish the close event while the host shuts down.
        _closing = true;
        e.Cancel = true;
        IsEnabled = false;
        _settings?.Close();
        await Task.Yield();
        await _vm.ShutdownHostAsync();
        Closing -= OnClosing;
        Close();
    }
}
