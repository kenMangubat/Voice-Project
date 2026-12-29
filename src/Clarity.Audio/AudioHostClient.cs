using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Clarity.Core;

namespace Clarity.Audio;

/// <summary>
/// Named Pipe JSON client used by Clarity.App (and automated tests) to talk to Clarity.AudioHost.
/// </summary>
public sealed class AudioHostClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _pipeName;

    public AudioHostClient(string pipeName = AudioHostIpcConstants.ControlPipeName)
    {
        _pipeName = pipeName;
    }

    public async Task<AudioHostResponse> SendAsync(AudioHostRequest request, int timeoutMs = 3000, CancellationToken ct = default)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectCts.CancelAfter(timeoutMs);
            await pipe.ConnectAsync(connectCts.Token);

            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);

            string payload = JsonSerializer.Serialize(request, JsonOptions);
            await writer.WriteLineAsync(payload.AsMemory(), ct);

            string? responseLine = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(responseLine))
            {
                return new AudioHostResponse(false, "Empty response from Clarity.AudioHost.");
            }

            return JsonSerializer.Deserialize<AudioHostResponse>(responseLine, JsonOptions)
                ?? new AudioHostResponse(false, "Failed to deserialize response from Clarity.AudioHost.");
        }
        catch (TimeoutException)
        {
            return new AudioHostResponse(false, "Timed out connecting to Clarity.AudioHost.");
        }
        catch (OperationCanceledException)
        {
            return new AudioHostResponse(false, "Timed out connecting to Clarity.AudioHost.");
        }
        catch (Exception ex)
        {
            return new AudioHostResponse(false, ex.Message);
        }
    }

    public Task<AudioHostResponse> GetStatusAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("GetStatus"), 1500, ct);

    public Task<AudioHostResponse> ListDevicesAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("ListDevices"), 2500, ct);

    public Task<AudioHostResponse> UpdateSettingsAsync(CleanDspSettings settings, CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("UpdateSettings", Settings: settings), 3000, ct);

    public Task<AudioHostResponse> SetBypassAsync(bool bypassed, CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("SetBypass", BoolValue: bypassed), 1500, ct);

    public Task<AudioHostResponse> StartEngineAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("StartEngine"), 5000, ct);

    public Task<AudioHostResponse> StopEngineAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("StopEngine"), 3000, ct);

    public Task<AudioHostResponse> MeasureLatencyAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("MeasureLatency"), 15000, ct);

    public Task<AudioHostResponse> ShutdownAsync(CancellationToken ct = default) =>
        SendAsync(new AudioHostRequest("Shutdown"), 2000, ct);
}
