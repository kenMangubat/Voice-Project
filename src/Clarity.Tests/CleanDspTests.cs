using Clarity.Audio;
using Clarity.Core;
using Xunit;

namespace Clarity.Tests;

public sealed class CleanDspTests
{
    private const int SampleRate = 48000;
    private const int FrameSamples = 480;

    [Fact]
    public void HighPassFilter_Attenuates30HzRumble_Preserves1000HzVoice()
    {
        var hpf = new BiquadFilter();
        hpf.ConfigureHighPass(SampleRate, 80.0);

        float[] rumble = GenerateSine(30.0, 0.5, SampleRate / 2);
        double rumbleInRms = ComputeRms(rumble.AsSpan(SampleRate / 4));
        hpf.ProcessInPlace(rumble);
        double rumbleOutRms = ComputeRms(rumble.AsSpan(SampleRate / 4));

        hpf.Reset();
        float[] voice = GenerateSine(1000.0, 0.5, SampleRate / 2);
        double voiceInRms = ComputeRms(voice.AsSpan(SampleRate / 4));
        hpf.ProcessInPlace(voice);
        double voiceOutRms = ComputeRms(voice.AsSpan(SampleRate / 4));

        double rumbleAttenDb = 20.0 * Math.Log10(rumbleOutRms / rumbleInRms);
        double voiceDiffDb = Math.Abs(20.0 * Math.Log10(voiceOutRms / voiceInRms));

        Assert.True(rumbleAttenDb < -14.0, $"Expected strong 30 Hz attenuation, got {rumbleAttenDb:F2} dB");
        Assert.True(voiceDiffDb < 0.5, $"Expected 1000 Hz voice preserved, got {voiceDiffDb:F2} dB delta");
    }

    [Fact]
    public void QuietLift_BoostsQuiet36dBfsTone_DoesNotBoostLoud16dBfsTone_DoesNotBoostSilence()
    {
        var settings = new CleanDspSettings
        {
            QuietLiftEnabled = true,
            PeakLimiterEnabled = true,
            QuietLiftThresholdDb = -26f,
            QuietLiftNoiseFloorDb = -52f,
            QuietLiftMaxBoostDb = 9f,
            QuietLiftRatio = 2.2f
        };

        // 1. Quiet/shy speech tone at -36 dBFS RMS -> MUST be boosted
        var dynQuiet = new QuietLiftAndLimiter(SampleRate);
        double quietAmp = QuietLiftAndLimiter.DbToLinear(-36.0) * Math.Sqrt(2.0);
        float[] quietTone = GenerateSine(400.0, quietAmp, SampleRate); // 1 second
        double quietInDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(quietTone.AsSpan(SampleRate / 2)));
        dynQuiet.ProcessInPlace(quietTone, settings);
        double quietOutDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(quietTone.AsSpan(SampleRate / 2)));
        double quietBoostDb = quietOutDb - quietInDb;

        Assert.True(quietBoostDb >= 3.0, $"Expected >= +3 dB Quiet/Shy lift on -36 dBFS tone, got {quietBoostDb:F2} dB");

        // 2. Normal/loud speech tone at -16 dBFS RMS -> MUST NOT receive upward lift
        var dynLoud = new QuietLiftAndLimiter(SampleRate);
        double loudAmp = QuietLiftAndLimiter.DbToLinear(-16.0) * Math.Sqrt(2.0);
        float[] loudTone = GenerateSine(400.0, loudAmp, SampleRate);
        double loudInDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(loudTone.AsSpan(SampleRate / 2)));
        dynLoud.ProcessInPlace(loudTone, settings);
        double loudOutDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(loudTone.AsSpan(SampleRate / 2)));
        double loudDeltaDb = loudOutDb - loudInDb;

        Assert.True(loudDeltaDb <= 0.3, $"Expected no upward boost on -16 dBFS tone, got {loudDeltaDb:F2} dB");

        // 3. Very quiet room noise at -62 dBFS RMS -> MUST NOT be boosted
        var dynNoise = new QuietLiftAndLimiter(SampleRate);
        double noiseAmp = QuietLiftAndLimiter.DbToLinear(-62.0) * Math.Sqrt(2.0);
        float[] noiseTone = GenerateSine(400.0, noiseAmp, SampleRate);
        double noiseInDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(noiseTone.AsSpan(SampleRate / 2)));
        dynNoise.ProcessInPlace(noiseTone, settings);
        double noiseOutDb = QuietLiftAndLimiter.LinearToDb(ComputeRms(noiseTone.AsSpan(SampleRate / 2)));
        double noiseBoostDb = noiseOutDb - noiseInDb;

        Assert.True(noiseBoostDb <= 0.2, $"Expected no boost below noise floor (-62 dBFS), got {noiseBoostDb:F2} dB");
    }

    [Fact]
    public void BrickwallLimiter_CapsPlus6dBfsBurst_BelowMinus1dBfs_WithZeroNaN()
    {
        var settings = new CleanDspSettings
        {
            QuietLiftEnabled = true,
            PeakLimiterEnabled = true,
            LimiterCeilingDb = -1.0f
        };

        var dyn = new QuietLiftAndLimiter(SampleRate);
        double burstAmp = QuietLiftAndLimiter.DbToLinear(6.0); // ~2.0 linear (+6 dBFS overload)
        float[] burst = GenerateSine(800.0, burstAmp, SampleRate / 2);

        dyn.ProcessInPlace(burst, settings);

        double ceilingLinear = QuietLiftAndLimiter.DbToLinear(-1.0) + 1e-4;
        double maxPeak = 0.0;
        for (int i = 0; i < burst.Length; i++)
        {
            Assert.True(float.IsFinite(burst[i]), $"Non-finite sample at index {i}");
            maxPeak = Math.Max(maxPeak, Math.Abs(burst[i]));
        }

        Assert.True(maxPeak <= ceilingLinear, $"Limiter allowed overshoot: peak={maxPeak:F5} > ceiling={ceilingLinear:F5}");
        Assert.True(dyn.LastLimiterReductionDb > 5.0, $"Expected significant limiter gain reduction, got {dyn.LastLimiterReductionDb:F2} dB");
    }

    [Fact]
    public void CleanDspChain_ZeroAllocations_InSteadyState_AndClickFreeBypassCrossfade()
    {
        var settings = new CleanDspSettings
        {
            DenoiseEnabled = false, // Test pure C# chain allocation & crossfade deterministically
            BypassEnabled = false
        };

        using var chain = new CleanDspChain(deepFilterDllPath: null, initialSettings: settings);
        float[] input = GenerateSine(440.0, 0.25, FrameSamples);
        float[] output = new float[FrameSamples];

        // Warm up JIT & state
        for (int i = 0; i < 10; i++)
        {
            chain.ProcessFrame480(input, output);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            chain.ProcessFrame480(input, output);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);

        // Toggle bypass mid-signal and ensure output has no hard discontinuity jump
        float lastCleanSample = output[^1];
        chain.UpdateSettings(settings with { BypassEnabled = true });
        chain.ProcessFrame480(input, output);

        float maxStep = Math.Abs(output[0] - lastCleanSample);
        for (int i = 1; i < output.Length; i++)
        {
            Assert.True(float.IsFinite(output[i]));
            maxStep = Math.Max(maxStep, Math.Abs(output[i] - output[i - 1]));
        }

        Assert.True(maxStep < 0.15f, $"Unexpected discontinuity during Bypass crossfade: maxStep={maxStep:F4}");
    }

    private static float[] GenerateSine(double freqHz, double amplitude, int length)
    {
        float[] buf = new float[length];
        for (int i = 0; i < length; i++)
        {
            buf[i] = (float)(amplitude * Math.Sin(2.0 * Math.PI * freqHz * i / SampleRate));
        }
        return buf;
    }

    private static double ComputeRms(ReadOnlySpan<float> samples)
    {
        double sum = 0.0;
        for (int i = 0; i < samples.Length; i++)
        {
            sum += (double)samples[i] * samples[i];
        }
        return Math.Sqrt(sum / Math.Max(1, samples.Length));
    }
}
