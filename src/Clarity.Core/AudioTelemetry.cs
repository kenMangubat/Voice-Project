namespace Clarity.Core;

public sealed record AudioDeviceInfo(
    string Id,
    string Name,
    bool IsDefault,
    bool IsVirtualCable);

public sealed record AudioTelemetry(
    bool IsRunning,
    bool IsBypassed,
    bool IsCleanActive,
    bool IsLiveRepairEnabled,
    bool IsDeepFilterLoaded,
    double InputRmsDb,
    double OutputRmsDb,
    double InputPeakDb,
    double OutputPeakDb,
    double ShortTermLufs,
    double QuietLiftGainDb,
    double LimiterReductionDb,
    double DenoiseFrameMs,
    double TotalFrameMs,
    double EstimatedPipelineLatencyMs,
    double? LastMeasuredLoopbackLatencyMs,
    long TotalFramesProcessed,
    long BufferOverruns,
    long BufferUnderruns,
    VocalProjectionZone ProjectionZone,
    string ActiveInputDeviceName,
    string ActiveOutputDeviceName,
    string StatusMessage);

public sealed record LatencyMeasurementResult(
    bool Success,
    string Message,
    double TotalEndToEndMs,
    double BypassBaselineMs,
    double DeepFilterAddedMs,
    double CleanDspAddedMs,
    double DenoiseComputeMsPer10msFrame,
    double PeakCorrelation,
    double RecommendedRealisticLimitMs,
    string OutputDeviceName,
    string LoopbackCaptureDeviceName);
