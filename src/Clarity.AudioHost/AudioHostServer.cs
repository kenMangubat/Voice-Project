using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Clarity.Audio;
using Clarity.Core;

namespace Clarity.AudioHost;

/// <summary>
/// Named Pipe JSON control server inside Clarity.AudioHost.
/// Keeps real-time audio completely independent of Clarity.App UI crashes or restarts.
/// </summary>
public sealed class AudioHostServer : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ClarityPaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly RealtimeAudioEngine _engine;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();

    public AudioHostServer(
        ClarityPaths paths,
        SettingsStore settingsStore,
        RealtimeAudioEngine engine,
        string pipeName = AudioHostIpcConstants.ControlPipeName)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _engine = engine;
        _pipeName = pipeName;
    }

    public async Task RunAsync(CancellationToken externalCt = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, externalCt);
        CancellationToken ct = linked.Token;

        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await pipe.WaitForConnectionAsync(ct);

                // Handle connection inline or lightweight task (requests are fast JSON RPCs)
                await HandleClientAsync(pipe, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[AudioHost] Pipe error: {ex.Message}");
                await Task.Delay(100, CancellationToken.None);
            }
            finally
            {
                if (pipe is not null)
                {
                    await pipe.DisposeAsync();
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

        string? line = await reader.ReadLineAsync(ct);
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        AudioHostRequest? req;
        try
        {
            req = JsonSerializer.Deserialize<AudioHostRequest>(line, JsonOptions);
        }
        catch (Exception ex)
        {
            await WriteResponseAsync(writer, new AudioHostResponse(false, $"Invalid JSON: {ex.Message}"), ct);
            return;
        }

        if (req is null)
        {
            await WriteResponseAsync(writer, new AudioHostResponse(false, "Null request."), ct);
            return;
        }

        AudioHostResponse response = ProcessRequest(req);
        await WriteResponseAsync(writer, response, ct);

        if (string.Equals(req.Command, "Shutdown", StringComparison.OrdinalIgnoreCase))
        {
            _cts.Cancel();
        }
    }

    private AudioHostResponse ProcessRequest(AudioHostRequest req)
    {
        try
        {
            switch (req.Command)
            {
                case "GetStatus":
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings);

                case "ListDevices":
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings,
                        InputDevices: AudioDeviceManager.ListInputDevices(),
                        OutputDevices: AudioDeviceManager.ListOutputDevices());

                case "UpdateSettings":
                    if (req.Settings is null)
                    {
                        return new AudioHostResponse(false, "Settings payload missing.");
                    }
                    _engine.UpdateSettings(req.Settings);
                    _settingsStore.Save(_engine.CurrentSettings);
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings);

                case "SetBypass":
                    _engine.SetBypass(req.BoolValue ?? false);
                    _settingsStore.Save(_engine.CurrentSettings);
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings);

                case "StartEngine":
                    _engine.Start();
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings);

                case "StopEngine":
                    _engine.Stop();
                    return new AudioHostResponse(
                        Ok: true,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings);

                case "MeasureLatency":
                {
                    bool wasRunning = _engine.IsRunning;
                    if (wasRunning)
                    {
                        _engine.Stop();
                    }

                    LatencyMeasurementResult result;
                    try
                    {
                        result = LatencyMeasurer.MeasureEndToEndWithVbCable(_paths, _engine.CurrentSettings);
                        if (result.Success)
                        {
                            _engine.RecordMeasuredLatency(result.TotalEndToEndMs);
                        }
                    }
                    finally
                    {
                        if (wasRunning)
                        {
                            try { _engine.Start(); } catch { }
                        }
                    }

                    return new AudioHostResponse(
                        Ok: result.Success,
                        Error: result.Success ? null : result.Message,
                        Telemetry: _engine.GetTelemetry(),
                        Settings: _engine.CurrentSettings,
                        LatencyResult: result);
                }

                case "Shutdown":
                    _engine.Stop();
                    return new AudioHostResponse(Ok: true, Telemetry: _engine.GetTelemetry());

                default:
                    return new AudioHostResponse(false, $"Unknown command '{req.Command}'.");
            }
        }
        catch (Exception ex)
        {
            return new AudioHostResponse(
                Ok: false,
                Error: ex.Message,
                Telemetry: _engine.GetTelemetry(),
                Settings: _engine.CurrentSettings);
        }
    }

    private static async Task WriteResponseAsync(StreamWriter writer, AudioHostResponse response, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(response, JsonOptions);
        await writer.WriteLineAsync(json.AsMemory(), ct);
    }

    public void Stop() => _cts.Cancel();

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
