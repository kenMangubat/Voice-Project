using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Clarity.Audio;
using Clarity.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Clarity.App;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ClarityPaths _paths = new();
    private CleanDspSettings _settings;
    private bool _polling;
    private Task _sendingSettings = Task.CompletedTask;
    private bool _settingsPending;
    private string? _lastError;
    private readonly AudioHostClient _client = new();
    private readonly DispatcherTimer _pollTimer;
    private bool _suppressApply;
    private bool _disposed;

    public ObservableCollection<AudioDeviceInfo> InputDevices { get; } = [];
    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = [];

    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [ObservableProperty] private AudioDeviceInfo? _selectedInputDevice;
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [ObservableProperty] private AudioDeviceInfo? _selectedOutputDevice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand), nameof(ToggleBypassCommand), nameof(MeasureLatencyCommand))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand), nameof(ToggleBypassCommand), nameof(MeasureLatencyCommand), nameof(RefreshDevicesCommand))]
    private bool _isBusy = true;

    public bool CanEditSettings => IsConnected && !IsBusy;
    private bool CanStart() => CanEditSettings && !IsEngineRunning && SelectedInputDevice != null && SelectedOutputDevice != null;
    private bool CanStop() => CanEditSettings && IsEngineRunning;
    private bool CanRefresh() => !IsBusy;
    private bool CanUseAudio() => CanEditSettings;

    [ObservableProperty] private string _microphoneName = "No microphone selected";
    [ObservableProperty] private bool _hasStatusMessage;
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand))]
    [ObservableProperty] private bool _isEngineRunning;
    [ObservableProperty] private bool _isBypassed;
    [ObservableProperty] private bool _isDeepFilterLoaded;
    [ObservableProperty] private bool _keepAudioHostAliveOnClose = true;

    // Clean DSP controls
    [ObservableProperty] private bool _highPassEnabled = true;
    [ObservableProperty] private bool _denoiseEnabled = true;
    [ObservableProperty] private double _denoiseAttenuationLimitDb = 40.0;
    [ObservableProperty] private bool _clarityEqEnabled = true;
    [ObservableProperty] private double _presenceBoostDb = 2.5;
    [ObservableProperty] private bool _quietLiftEnabled = true;
    [ObservableProperty] private double _quietLiftMaxBoostDb = 9.0;
    [ObservableProperty] private bool _peakLimiterEnabled = true;
    [ObservableProperty] private double _outputGainDb = 0.0;

    // Live meters & diagnostics
    [ObservableProperty] private double _inputMeterPercent;
    [ObservableProperty] private double _outputMeterPercent;
    [ObservableProperty] private string _inputDbText = "-∞ dBFS";
    [ObservableProperty] private string _outputDbText = "-∞ dBFS";
    [ObservableProperty] private string _lufsText = "-∞ LUFS";
    [ObservableProperty] private string _projectionZoneText = "Silent";
    [ObservableProperty] private Brush _projectionZoneBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
    [ObservableProperty] private double _quietLiftGainDb;
    [ObservableProperty] private double _limiterReductionDb;
    [ObservableProperty] private string _statusBannerText = "Connecting…";
    [ObservableProperty] private Brush _statusBannerBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
    [ObservableProperty] private string _engineDetailText = "Starting Clarity.AudioHost...";
    [ObservableProperty] private string _denoiseComputeText = "-- ms / 10 ms frame";
    [ObservableProperty] private string _latencySummaryText = "No test yet.";
    [ObservableProperty] private string _latencyDetailText = "";
    [ObservableProperty] private string _countersText = "Frames: 0 | Overruns: 0 | Underruns: 0";
    [ObservableProperty] private string _hotkeyHintText = "Checking Ctrl+Alt+B…";

    public MainViewModel()
    {
        _settings = new SettingsStore(_paths).Load();
        LoadSettingsIntoView(_settings);

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50) // 20 Hz UI meters
        };
        _pollTimer.Tick += async (_, _) => await PollTelemetryAsync();
    }

    public Task InitializeAsync() => RefreshDevicesAsync();

    public void UpdateHotkeyStatus(bool registered)
    {
        HotkeyHintText = registered
            ? "Ctrl+Alt+B turns bypass on or off while the Clarity window is open."
            : "Ctrl+Alt+B is unavailable. Use the bypass switch above.";
    }

    partial void OnSelectedInputDeviceChanged(AudioDeviceInfo? value)
    {
        if (_suppressApply || value is null) return;
        _settings = _settings with { InputDeviceId = value.Id };
        _ = PushSettingsIfReadyAsync();
    }

    partial void OnSelectedOutputDeviceChanged(AudioDeviceInfo? value)
    {
        if (_suppressApply || value is null) return;
        _settings = _settings with { OutputDeviceId = value.Id };
        _ = PushSettingsIfReadyAsync();
    }

    partial void OnHighPassEnabledChanged(bool value) => _ = PushSettingsIfReadyAsync();
    partial void OnDenoiseEnabledChanged(bool value) => _ = PushSettingsIfReadyAsync();
    partial void OnDenoiseAttenuationLimitDbChanged(double value) => _ = PushSettingsIfReadyAsync();
    partial void OnClarityEqEnabledChanged(bool value) => _ = PushSettingsIfReadyAsync();
    partial void OnPresenceBoostDbChanged(double value) => _ = PushSettingsIfReadyAsync();
    partial void OnQuietLiftEnabledChanged(bool value) => _ = PushSettingsIfReadyAsync();
    partial void OnQuietLiftMaxBoostDbChanged(double value) => _ = PushSettingsIfReadyAsync();
    partial void OnPeakLimiterEnabledChanged(bool value) => _ = PushSettingsIfReadyAsync();
    partial void OnOutputGainDbChanged(double value) => _ = PushSettingsIfReadyAsync();

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshDevicesAsync()
    {
        IsBusy = true;
        try
        {
            await _sendingSettings;
            if (!IsConnected && !await AudioHostProcessManager.EnsureRunningAsync(_client, _paths))
            {
                Disconnected("Could not start Clarity.AudioHost.");
                return;
            }
            if (_disposed) return;
            AudioHostResponse resp = await _client.ListDevicesAsync();
            if (!resp.Ok || resp.Telemetry is null)
            {
                Disconnected(resp.Error ?? "Could not load devices.");
                return;
            }

            IsConnected = true;
            LoadDevices(resp);
            _lastError = null;
            ApplyTelemetry(resp.Telemetry);
            if (!_disposed) _pollTimer.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Disconnected(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void LoadDevices(AudioHostResponse resp)
    {
        if (resp.Settings is not null)
        {
            _settings = resp.Settings;
            LoadSettingsIntoView(_settings);
        }

        _suppressApply = true;
        try
        {
            InputDevices.Clear();
            if (resp.InputDevices is not null)
            {
                foreach (AudioDeviceInfo d in resp.InputDevices)
                {
                    if (!d.IsVirtualCable) InputDevices.Add(d);
                }
            }

            OutputDevices.Clear();
            if (resp.OutputDevices is not null)
            {
                foreach (AudioDeviceInfo d in resp.OutputDevices)
                {
                    OutputDevices.Add(d);
                }
            }

            string? savedInId = resp.Settings?.InputDeviceId;
            string? savedOutId = resp.Settings?.OutputDeviceId;

            SelectedInputDevice = InputDevices.FirstOrDefault(d => string.Equals(d.Id, savedInId, StringComparison.OrdinalIgnoreCase))
                ?? InputDevices.FirstOrDefault(d => d.IsDefault)
                ?? InputDevices.FirstOrDefault();

            SelectedOutputDevice = OutputDevices.FirstOrDefault(d => string.Equals(d.Id, savedOutId, StringComparison.OrdinalIgnoreCase))
                ?? OutputDevices.FirstOrDefault(d => d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
                ?? OutputDevices.FirstOrDefault(d => d.IsVirtualCable);
        }
        finally
        {
            _suppressApply = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => RunAudioCommandAsync(() => _client.StartEngineAsync());

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync() => RunAudioCommandAsync(() => _client.StopEngineAsync());

    [RelayCommand(CanExecute = nameof(CanUseAudio))]
    public Task ToggleBypassAsync() => RunAudioCommandAsync(() => _client.SetBypassAsync(!IsBypassed));

    private async Task RunAudioCommandAsync(Func<Task<AudioHostResponse>> send)
    {
        if (!CanEditSettings) return;
        IsBusy = true;
        try
        {
            await _sendingSettings;
            HandleResponse(await send());
            OnPropertyChanged(nameof(IsBypassed));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ResetVoiceAsync()
    {
        LoadSettingsIntoView(new CleanDspSettings { BypassEnabled = IsBypassed });
        await PushSettingsIfReadyAsync();
    }

    [RelayCommand(CanExecute = nameof(CanUseAudio))]
    private async Task MeasureLatencyAsync()
    {
        IsBusy = true;
        try
        {
            await _sendingSettings;
            LatencySummaryText = "Testing audio delay…";
            InputMeterPercent = OutputMeterPercent = 0;
            SetStatus("Testing audio delay…", Brushes.LightSkyBlue, true);
            AudioHostResponse resp = await _client.MeasureLatencyAsync();
            if (resp.LatencyResult is { Success: true } r)
            {
                LatencySummaryText = $"Audio delay is {r.TotalEndToEndMs:F1} ms. Aim for {r.RecommendedRealisticLimitMs:F0} ms or less.";
                LatencyDetailText =
                    $"Bypass: {r.BypassBaselineMs:F1} ms  |  DeepFilterNet3: +{r.DeepFilterAddedMs:F1} ms " +
                    $"({r.DenoiseComputeMsPer10msFrame:F2} ms CPU/frame)  |  Clean DSP: +{r.CleanDspAddedMs:F1} ms  |  Stretch target: 45 ms";
            }
            else
            {
                LatencySummaryText = "Test failed. Check both devices and try again.";
                LatencyDetailText = resp.Error ?? resp.LatencyResult?.Message ?? "";
            }
            if (resp.Telemetry is not null) ApplyTelemetry(resp.Telemetry);
            else Disconnected(resp.Error ?? "No delay test result.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void StopAllAndExit()
    {
        KeepAudioHostAliveOnClose = false;
        Application.Current.MainWindow.Close();
    }

    // While a slider moves, send the latest values after each response, in order.
    private Task PushSettingsIfReadyAsync()
    {
        if (_suppressApply || !IsConnected || _disposed) return Task.CompletedTask;
        _settingsPending = true;
        if (_sendingSettings.IsCompleted) _sendingSettings = SendSettingsAsync();
        return _sendingSettings;
    }

    private async Task SendSettingsAsync()
    {
        while (_settingsPending && !_disposed && IsConnected)
        {
            _settingsPending = false;
            HandleResponse(await _client.UpdateSettingsAsync(BuildSettingsFromView()));
        }
    }

    private void HandleResponse(AudioHostResponse resp)
    {
        if (resp.Telemetry is null)
        {
            Disconnected(resp.Error ?? "No response from Clarity.AudioHost.");
            return;
        }

        _lastError = resp.Ok ? null : resp.Error;
        ApplyTelemetry(resp.Telemetry);
    }

    private void Disconnected(string detail)
    {
        IsConnected = false;
        InputMeterPercent = OutputMeterPercent = 0;
        EngineDetailText = detail;
        SetStatus("Audio disconnected. Open Settings → Devices and refresh.", Brushes.Salmon, true);
    }

    private async Task PollTelemetryAsync()
    {
        if (_disposed || IsBusy || _polling || !_sendingSettings.IsCompleted) return;

        _polling = true;
        try
        {
            AudioHostResponse resp = await _client.GetStatusAsync();
            if (_disposed || IsBusy || !_sendingSettings.IsCompleted) return;
            if (!resp.Ok || resp.Telemetry is null)
            {
                Disconnected(resp.Error ?? "AudioHost unreachable.");
                return;
            }
            if (!IsConnected)
            {
                await RefreshDevicesAsync();
                return;
            }
            ApplyTelemetry(resp.Telemetry);
        }
        finally
        {
            _polling = false;
        }
    }

    private void ApplyTelemetry(AudioTelemetry t)
    {
        IsEngineRunning = t.IsRunning;
        IsBypassed = t.IsBypassed;
        IsDeepFilterLoaded = t.IsDeepFilterLoaded;

        InputMeterPercent = DbToPercent(t.InputRmsDb);
        OutputMeterPercent = DbToPercent(t.OutputRmsDb);
        InputDbText = FormatDb(t.InputRmsDb, "dBFS");
        OutputDbText = FormatDb(t.OutputRmsDb, "dBFS");
        LufsText = t.ShortTermLufs <= -70.0 ? "-∞ LUFS" : $"{t.ShortTermLufs:F1} LUFS";

        QuietLiftGainDb = Math.Round(t.QuietLiftGainDb, 1);
        LimiterReductionDb = Math.Round(t.LimiterReductionDb, 1);
        DenoiseComputeText = t.IsDeepFilterLoaded
            ? $"{t.DenoiseFrameMs:F2} ms / 10 ms frame (Total DSP: {t.TotalFrameMs:F2} ms)"
            : "DeepFilterNet3 not loaded";

        CountersText = $"Frames: {t.TotalFramesProcessed:N0}  |  Overruns: {t.BufferOverruns}  |  Underruns: {t.BufferUnderruns}  |  Est. Delay: ~{t.EstimatedPipelineLatencyMs:F0} ms";

        (ProjectionZoneText, ProjectionZoneBrush) = t.ProjectionZone switch
        {
            VocalProjectionZone.Silent => ("Silent", Brushes.LightSlateGray),
            VocalProjectionZone.QuietShy => ("Quiet", Brushes.LightSkyBlue),
            VocalProjectionZone.ClearConfident => ("Clear and confident", Brushes.LightGreen),
            VocalProjectionZone.LoudIntense => ("Loud", Brushes.Gold),
            VocalProjectionZone.PeakLimited => ("Peak protected", Brushes.Salmon),
            _ => ("Unknown", Brushes.LightSlateGray)
        };

        MicrophoneName = t.IsRunning ? t.ActiveInputDeviceName : SelectedInputDevice?.Name ?? "No microphone selected";
        EngineDetailText = $"{t.StatusMessage}  |  In: {t.ActiveInputDeviceName}  →  Out: {t.ActiveOutputDeviceName}";
        if (_lastError is not null && _lastError != t.StatusMessage)
            EngineDetailText += $"  |  {_lastError}";

        string message = _lastError ?? t.StatusMessage;
        if (t.StatusMessage.StartsWith("Microphone interrupted", StringComparison.Ordinal))
            SetStatus("Mic disconnected. Reconnecting…", Brushes.Gold, true);
        else if (!t.IsRunning && SelectedInputDevice is null)
            SetStatus("No mic found. Connect one and refresh Devices.", Brushes.Salmon, true);
        else if (!t.IsRunning && SelectedOutputDevice is null)
            SetStatus("No output found. Choose a cable in Settings → Devices.", Brushes.Salmon, true);
        else if (message.Contains("0x80070005", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("access is denied", StringComparison.OrdinalIgnoreCase))
            SetStatus("Mic blocked. Allow desktop apps to use the mic in Windows privacy settings.", Brushes.Salmon, true);
        else if (message.Contains("feedback loop", StringComparison.OrdinalIgnoreCase))
            SetStatus("Choose a physical microphone in Settings → Devices.", Brushes.Salmon, true);
        else if (_lastError is not null || (!t.IsRunning && message != "Stopped"))
            SetStatus("Audio problem. Refresh Devices in Settings and try again.", Brushes.Salmon, true);
        else if (!t.IsRunning)
            SetStatus("Ready", Brushes.LightSkyBlue);
        else if (t.IsBypassed)
            SetStatus("Bypass is on", Brushes.Gold);
        else if (DenoiseEnabled && !t.IsDeepFilterLoaded)
            SetStatus("Noise removal unavailable. Stop and start the mic to retry.", Brushes.Gold, true);
        else
            SetStatus("Mic is on", Brushes.LightGreen);
    }

    private void SetStatus(string text, Brush brush, bool hasMessage = false)
    {
        StatusBannerText = text;
        StatusBannerBrush = brush;
        HasStatusMessage = hasMessage;
    }

    private void LoadSettingsIntoView(CleanDspSettings s)
    {
        _suppressApply = true;
        try
        {
            IsBypassed = s.BypassEnabled;
            HighPassEnabled = s.HighPassEnabled;
            DenoiseEnabled = s.DenoiseEnabled;
            DenoiseAttenuationLimitDb = s.DenoiseAttenuationLimitDb;
            ClarityEqEnabled = s.ClarityEqEnabled;
            PresenceBoostDb = s.PresenceBoostDb;
            QuietLiftEnabled = s.QuietLiftEnabled;
            QuietLiftMaxBoostDb = s.QuietLiftMaxBoostDb;
            PeakLimiterEnabled = s.PeakLimiterEnabled;
            OutputGainDb = s.OutputGainDb;
        }
        finally
        {
            _suppressApply = false;
        }
    }

    private CleanDspSettings BuildSettingsFromView() => (_settings with
    {
        CleanModeEnabled = true,
        BypassEnabled = IsBypassed,
        LiveRepairEnabled = false, // Hard-enforced OFF in Week 1 and default OFF on startup
        HighPassEnabled = HighPassEnabled,
        DenoiseEnabled = DenoiseEnabled,
        DenoiseAttenuationLimitDb = (float)DenoiseAttenuationLimitDb,
        ClarityEqEnabled = ClarityEqEnabled,
        PresenceBoostDb = (float)PresenceBoostDb,
        QuietLiftEnabled = QuietLiftEnabled,
        QuietLiftMaxBoostDb = (float)QuietLiftMaxBoostDb,
        PeakLimiterEnabled = PeakLimiterEnabled,
        OutputGainDb = (float)OutputGainDb
    }).Sanitized();

    private static double DbToPercent(double db) => Math.Clamp(((db + 60.0) / 60.0) * 100.0, 0.0, 100.0);

    private static string FormatDb(double db, string unit) =>
        db <= -70.0 ? $"-∞ {unit}" : $"{db:F1} {unit}";

    public async Task ShutdownHostAsync()
    {
        // The host handles one request at a time. A delay test can outlast the shutdown timeout.
        if (MeasureLatencyCommand.ExecutionTask is { IsCompleted: false } test) await test;
        await _client.ShutdownAsync();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer.Stop();
    }
}
