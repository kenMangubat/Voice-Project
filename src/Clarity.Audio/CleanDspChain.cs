using System.Diagnostics;
using Clarity.Core;

namespace Clarity.Audio;

/// <summary>
/// Full Week 1 Clean Mode audio chain (48 kHz mono):
/// High-Pass (80 Hz) -> DeepFilterNet3 Neural Denoise -> Clarity EQ -> Quiet/Shy Voice Lift + Peak Limiter.
/// Smoothly crossfades on Bypass toggles to guarantee click-free transitions.
/// Zero heap allocations in ProcessFrame480.
/// </summary>
public sealed class CleanDspChain : IDisposable
{
    public const int SampleRate = AudioHostIpcConstants.SampleRate;
    public const int FrameSamples = AudioHostIpcConstants.FrameSamples;

    private readonly BiquadFilter _highPass = new();
    private readonly BiquadFilter _mudCutEq = new();
    private readonly BiquadFilter _presenceEq = new();
    private readonly QuietLiftAndLimiter _dynamics = new(SampleRate, lookaheadMs: 2.0);
    private DeepFilterNet3Denoiser? _denoiser;

    // Pre-allocated scratch buffers for zero-allocation 480-sample processing
    private readonly float[] _workBuf = new float[FrameSamples];
    private readonly float[] _denoiseOutBuf = new float[FrameSamples];

    // Sliding 400 ms loudness window (40 frames x 10 ms)
    private readonly double[] _frameMeanSqWindow = new double[40];
    private int _windowIndex;
    private int _windowCount;
    private double _windowSumSq;

    private CleanDspSettings _settings;
    private float _appliedHighPassHz;
    private float _appliedMudCutDb;
    private float _appliedPresenceDb;
    private float _appliedAttenLimitDb;
    private float _bypassMix; // 0.0 = Clean, 1.0 = Bypassed (dry)

    public bool IsDeepFilterLoaded => _denoiser is not null;
    public string? DeepFilterLoadError { get; }
    public IReadOnlyList<string> DeepFilterPorts => _denoiser?.DiscoveredPorts ?? [];
    public double LimiterLookaheadMs => _dynamics.LookaheadMs;

    // Last-frame telemetry
    public double LastInputRmsDb { get; private set; } = -120.0;
    public double LastOutputRmsDb { get; private set; } = -120.0;
    public double LastInputPeakDb { get; private set; } = -120.0;
    public double LastOutputPeakDb { get; private set; } = -120.0;
    public double LastShortTermLufs { get; private set; } = -120.0;
    public double LastQuietLiftGainDb => _dynamics.LastQuietLiftGainDb;
    public double LastLimiterReductionDb => _dynamics.LastLimiterReductionDb;
    public double LastDenoiseFrameMs { get; private set; }
    public double LastTotalFrameMs { get; private set; }
    public VocalProjectionZone LastProjectionZone { get; private set; } = VocalProjectionZone.Silent;

    public CleanDspChain(string? deepFilterDllPath, CleanDspSettings? initialSettings = null)
    {
        _settings = (initialSettings ?? new CleanDspSettings()).Sanitized();
        _bypassMix = (_settings.BypassEnabled || !_settings.CleanModeEnabled) ? 1f : 0f;
        ApplyFilterParameters(_settings, force: true);

        if (!string.IsNullOrWhiteSpace(deepFilterDllPath) && File.Exists(deepFilterDllPath))
        {
            try
            {
                _denoiser = new DeepFilterNet3Denoiser(deepFilterDllPath, SampleRate, _settings.DenoiseAttenuationLimitDb);
                _appliedAttenLimitDb = _settings.DenoiseAttenuationLimitDb;
            }
            catch (Exception ex)
            {
                DeepFilterLoadError = ex.Message;
                _denoiser = null;
            }
        }
        else
        {
            DeepFilterLoadError = string.IsNullOrWhiteSpace(deepFilterDllPath)
                ? "DeepFilterNet3 DLL path not configured."
                : $"DeepFilterNet3 DLL not found at '{deepFilterDllPath}'.";
        }
    }

    public void UpdateSettings(CleanDspSettings settings)
    {
        CleanDspSettings safe = settings.Sanitized() with { LiveRepairEnabled = false };
        Volatile.Write(ref _settings, safe);
    }

    public void Reset()
    {
        _highPass.Reset();
        _mudCutEq.Reset();
        _presenceEq.Reset();
        _dynamics.Reset();
        Array.Clear(_frameMeanSqWindow);
        _windowIndex = 0;
        _windowCount = 0;
        _windowSumSq = 0.0;
    }

    /// <summary>
    /// Processes exactly 480 samples (10 ms at 48 kHz) with zero heap allocations.
    /// </summary>
    public void ProcessFrame480(ReadOnlySpan<float> input480, Span<float> output480)
    {
        if (input480.Length != FrameSamples || output480.Length != FrameSamples)
        {
            throw new ArgumentException($"Expected exactly {FrameSamples} samples.");
        }

        long t0 = Stopwatch.GetTimestamp();
        CleanDspSettings s = Volatile.Read(ref _settings);
        ApplyFilterParameters(s, force: false);

        // Input level metering
        MeasureLevels(input480, out double inRmsDb, out double inPeakDb);
        LastInputRmsDb = inRmsDb;
        LastInputPeakDb = inPeakDb;

        bool targetBypass = s.BypassEnabled || !s.CleanModeEnabled;
        float targetMix = targetBypass ? 1f : 0f;

        // Copy input into working buffer
        input480.CopyTo(_workBuf);

        // Only skip heavy processing if fully bypassed and crossfade has finished
        bool runWetChain = !targetBypass || _bypassMix < 0.999f;
        double denoiseMs = 0.0;

        if (runWetChain)
        {
            if (s.HighPassEnabled)
            {
                _highPass.ProcessInPlace(_workBuf);
            }

            if (s.DenoiseEnabled && _denoiser is not null)
            {
                _denoiser.ProcessFrame480(_workBuf, _denoiseOutBuf);
                denoiseMs = _denoiser.LastFrameComputeMs;
                _denoiseOutBuf.AsSpan().CopyTo(_workBuf);
            }

            if (s.ClarityEqEnabled)
            {
                _mudCutEq.ProcessInPlace(_workBuf);
                _presenceEq.ProcessInPlace(_workBuf);
            }

            _dynamics.ProcessInPlace(_workBuf, s);
        }

        LastDenoiseFrameMs = denoiseMs;

        // Click-free 10 ms crossfade when switching Clean <-> Bypass
        if (Math.Abs(_bypassMix - targetMix) < 1e-4f)
        {
            _bypassMix = targetMix;
            if (targetBypass)
            {
                input480.CopyTo(output480);
            }
            else
            {
                _workBuf.AsSpan().CopyTo(output480);
            }
        }
        else
        {
            float startMix = _bypassMix;
            float step = (targetMix - startMix) / FrameSamples;
            for (int i = 0; i < FrameSamples; i++)
            {
                float mix = Math.Clamp(startMix + step * i, 0f, 1f);
                float sample = (_workBuf[i] * (1f - mix)) + (input480[i] * mix);
                output480[i] = float.IsFinite(sample) ? Math.Clamp(sample, -1f, 1f) : 0f;
            }
            _bypassMix = targetMix;
        }

        // Output level metering & short-term LUFS approximation
        MeasureLevels(output480, out double outRmsDb, out double outPeakDb, out double outMeanSq);
        LastOutputRmsDb = outRmsDb;
        LastOutputPeakDb = outPeakDb;

        _windowSumSq -= _frameMeanSqWindow[_windowIndex];
        _frameMeanSqWindow[_windowIndex] = outMeanSq;
        _windowSumSq += outMeanSq;
        _windowIndex = (_windowIndex + 1) % _frameMeanSqWindow.Length;
        if (_windowCount < _frameMeanSqWindow.Length)
        {
            _windowCount++;
        }

        double avgMeanSq = Math.Max(_windowSumSq / Math.Max(1, _windowCount), 1e-12);
        // ITU-R BS.1770 reference offset (-0.691 dB for full-scale sine approximation)
        LastShortTermLufs = (10.0 * Math.Log10(avgMeanSq)) - 0.691;
        LastProjectionZone = ClassifyProjectionZone(LastShortTermLufs, LastLimiterReductionDb, targetBypass);
        LastTotalFrameMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    private void ApplyFilterParameters(CleanDspSettings s, bool force)
    {
        if (force || Math.Abs(s.HighPassHz - _appliedHighPassHz) > 0.1f)
        {
            _highPass.ConfigureHighPass(SampleRate, s.HighPassHz, 0.70710678);
            _appliedHighPassHz = s.HighPassHz;
        }

        if (force || Math.Abs(s.MudCutDb - _appliedMudCutDb) > 0.05f)
        {
            _mudCutEq.ConfigurePeakingEq(SampleRate, 280.0, 1.2, s.MudCutDb);
            _appliedMudCutDb = s.MudCutDb;
        }

        if (force || Math.Abs(s.PresenceBoostDb - _appliedPresenceDb) > 0.05f)
        {
            _presenceEq.ConfigurePeakingEq(SampleRate, 3200.0, 1.0, s.PresenceBoostDb);
            _appliedPresenceDb = s.PresenceBoostDb;
        }

        if (_denoiser is not null && (force || Math.Abs(s.DenoiseAttenuationLimitDb - _appliedAttenLimitDb) > 0.1f))
        {
            _denoiser.SetAttenuationLimitDb(s.DenoiseAttenuationLimitDb);
            _appliedAttenLimitDb = s.DenoiseAttenuationLimitDb;
        }
    }

    private static VocalProjectionZone ClassifyProjectionZone(double lufs, double limiterRedDb, bool isBypassed)
    {
        if (!isBypassed && limiterRedDb >= 2.5)
        {
            return VocalProjectionZone.PeakLimited;
        }

        if (lufs < -48.0) return VocalProjectionZone.Silent;
        if (lufs < -28.0) return VocalProjectionZone.QuietShy;
        if (lufs <= -14.0) return VocalProjectionZone.ClearConfident;
        return VocalProjectionZone.LoudIntense;
    }

    private static void MeasureLevels(ReadOnlySpan<float> samples, out double rmsDb, out double peakDb) =>
        MeasureLevels(samples, out rmsDb, out peakDb, out _);

    private static void MeasureLevels(ReadOnlySpan<float> samples, out double rmsDb, out double peakDb, out double meanSq)
    {
        double sumSq = 0.0;
        double peak = 0.0;
        for (int i = 0; i < samples.Length; i++)
        {
            double v = samples[i];
            if (!double.IsFinite(v)) continue;
            double a = Math.Abs(v);
            if (a > peak) peak = a;
            sumSq += v * v;
        }

        meanSq = samples.Length > 0 ? sumSq / samples.Length : 0.0;
        rmsDb = QuietLiftAndLimiter.LinearToDb(Math.Sqrt(meanSq));
        peakDb = QuietLiftAndLimiter.LinearToDb(peak);
    }

    public void Dispose()
    {
        _denoiser?.Dispose();
        _denoiser = null;
    }
}
