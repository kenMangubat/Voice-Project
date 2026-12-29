namespace Clarity.Core;

public static class AudioHostIpcConstants
{
    public const string ControlPipeName = "Clarity.AudioHost.Control.v1";
    public const string SharedAudioBufferName = "Clarity.AudioHost.PcmTap.v1";
    public const int SampleRate = 48000;
    public const int FrameSamples = 480; // 10 ms at 48 kHz
}

public sealed record AudioHostRequest(
    string Command,
    CleanDspSettings? Settings = null,
    bool? BoolValue = null);

public sealed record AudioHostResponse(
    bool Ok,
    string? Error = null,
    AudioTelemetry? Telemetry = null,
    CleanDspSettings? Settings = null,
    IReadOnlyList<AudioDeviceInfo>? InputDevices = null,
    IReadOnlyList<AudioDeviceInfo>? OutputDevices = null,
    LatencyMeasurementResult? LatencyResult = null);
