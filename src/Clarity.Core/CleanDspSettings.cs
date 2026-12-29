namespace Clarity.Core;

public enum VocalProjectionZone
{
    Silent = 0,
    QuietShy = 1,
    ClearConfident = 2,
    LoudIntense = 3,
    PeakLimited = 4
}

/// <summary>
/// Configuration for Week 1 Clean Mode DSP, audio routing, and live safety flags.
/// LiveRepairEnabled ALWAYS resets to false on startup per Clarity's safety invariant.
/// </summary>
public sealed record CleanDspSettings
{
    public bool CleanModeEnabled { get; init; } = true;
    public bool BypassEnabled { get; init; } = false;

    /// <summary>
    /// Experimental Live Repair flag (Week 4). Always false on startup.
    /// </summary>
    public bool LiveRepairEnabled { get; init; } = false;

    // 1. Sub-vocal rumble high-pass filter (preserves low chest register)
    public bool HighPassEnabled { get; init; } = true;
    public float HighPassHz { get; init; } = 80f;

    // 2. DeepFilterNet3 neural noise suppression
    public bool DenoiseEnabled { get; init; } = true;
    public float DenoiseAttenuationLimitDb { get; init; } = 40f;

    // 3. Subtle voice clarity EQ (de-mud + presence)
    public bool ClarityEqEnabled { get; init; } = true;
    public float MudCutDb { get; init; } = -2.0f;
    public float PresenceBoostDb { get; init; } = 2.5f;

    // 4. Quiet/Shy Voice Lift (gentle upward compression without amplifying room noise)
    public bool QuietLiftEnabled { get; init; } = true;
    public float QuietLiftThresholdDb { get; init; } = -26.0f;
    public float QuietLiftNoiseFloorDb { get; init; } = -52.0f;
    public float QuietLiftMaxBoostDb { get; init; } = 9.0f;
    public float QuietLiftRatio { get; init; } = 2.2f;

    // 5. Loud/Angry Peak Protection (transparent downward compression + brickwall ceiling)
    public bool PeakLimiterEnabled { get; init; } = true;
    public float LimiterCeilingDb { get; init; } = -1.0f;
    public float DownwardCompThresholdDb { get; init; } = -14.0f;
    public float DownwardCompRatio { get; init; } = 3.0f;

    // Output trim
    public float OutputGainDb { get; init; } = 0.0f;

    // Routing
    public string? InputDeviceId { get; init; }
    public string? OutputDeviceId { get; init; }
    public int WasapiBufferMs { get; init; } = 10;

    public CleanDspSettings Sanitized() => this with
    {
        HighPassHz = Math.Clamp(HighPassHz, 40f, 160f),
        DenoiseAttenuationLimitDb = Math.Clamp(DenoiseAttenuationLimitDb, 6f, 100f),
        MudCutDb = Math.Clamp(MudCutDb, -6f, 0f),
        PresenceBoostDb = Math.Clamp(PresenceBoostDb, 0f, 6f),
        QuietLiftThresholdDb = Math.Clamp(QuietLiftThresholdDb, -40f, -14f),
        QuietLiftNoiseFloorDb = Math.Clamp(QuietLiftNoiseFloorDb, -70f, -35f),
        QuietLiftMaxBoostDb = Math.Clamp(QuietLiftMaxBoostDb, 0f, 15f),
        QuietLiftRatio = Math.Clamp(QuietLiftRatio, 1.1f, 4.0f),
        LimiterCeilingDb = Math.Clamp(LimiterCeilingDb, -6f, -0.3f),
        DownwardCompThresholdDb = Math.Clamp(DownwardCompThresholdDb, -24f, -4f),
        DownwardCompRatio = Math.Clamp(DownwardCompRatio, 1.5f, 8.0f),
        OutputGainDb = Math.Clamp(OutputGainDb, -12f, 12f),
        WasapiBufferMs = Math.Clamp(WasapiBufferMs, 10, 40)
    };
}
