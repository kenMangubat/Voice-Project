using Clarity.Audio;
using Clarity.Core;
using Xunit;
using Xunit.Abstractions;

namespace Clarity.Tests;

public sealed class DeepFilterNet3IntegrationTests
{
    private readonly ITestOutputHelper _output;

    public DeepFilterNet3IntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void DeepFilterNet3_LoadsOfficialDll_SuppressesNoise_AndRunsFasterThanRealTime()
    {
        var paths = new ClarityPaths();
        Assert.True(File.Exists(paths.DeepFilterDllPath), $"DeepFilterNet3 DLL missing at {paths.DeepFilterDllPath}");

        using var denoiser = new DeepFilterNet3Denoiser(paths.DeepFilterDllPath, sampleRate: 48000, attenuationLimitDb: 45f);
        _output.WriteLine($"Loaded LADSPA plugin: {denoiser.PluginName} ({denoiser.PluginLabel})");
        foreach (string p in denoiser.DiscoveredPorts)
        {
            _output.WriteLine($"  Port: {p}");
        }

        const int sr = 48000;
        const int frameSamples = 480;
        int totalFrames = 250; // 2.5 seconds
        float[] input = new float[totalFrames * frameSamples];
        float[] output = new float[totalFrames * frameSamples];

        // Deterministic speech-like pitch-modulated harmonic phrase (0.5-1.5s) + steady background fan noise throughout.
        // Unlike a stationary buzz/hum (which DeepFilterNet3 rightly suppresses), speech has dynamic F0 inflection & formant motion.
        var rng = new Random(42);
        double phase1 = 0.0;
        for (int i = 0; i < input.Length; i++)
        {
            double t = (double)i / sr;
            double noise = ((rng.NextDouble() * 2.0) - 1.0) * 0.06; // ~ -29 dBFS broadband noise
            double speech = 0.0;
            if (t >= 0.45 && t <= 1.55)
            {
                double localT = t - 0.45;
                // Natural pitch contour sweeping 135 Hz -> 215 Hz -> 145 Hz with 3 syllable amplitude peaks
                double f0 = 155.0 + 45.0 * Math.Sin(2.0 * Math.PI * 1.3 * localT) + 15.0 * Math.Sin(2.0 * Math.PI * 4.2 * localT);
                phase1 += 2.0 * Math.PI * f0 / sr;
                double syllabicEnv = Math.Pow(Math.Max(0.0, Math.Sin(Math.PI * localT / 1.1 * 3.0)), 0.7);
                speech = syllabicEnv * (
                    0.26 * Math.Sin(phase1) +
                    0.20 * Math.Sin(2.0 * phase1) +
                    0.14 * Math.Sin(3.0 * phase1) +
                    0.09 * Math.Sin(5.0 * phase1) +
                    0.05 * Math.Sin(7.0 * phase1));
            }

            input[i] = (float)(speech + noise);
        }

        double totalComputeMs = 0.0;
        long startTick = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int f = 0; f < totalFrames; f++)
        {
            int off = f * frameSamples;
            denoiser.ProcessFrame480(input.AsSpan(off, frameSamples), output.AsSpan(off, frameSamples));
            totalComputeMs += denoiser.LastFrameComputeMs;

            // Real-time 10 ms pacing matching live WASAPI audio callbacks
            double targetMs = (f + 1) * 10.0;
            int waitMs = (int)(targetMs - System.Diagnostics.Stopwatch.GetElapsedTime(startTick).TotalMilliseconds);
            if (waitMs >= 1)
            {
                Thread.Sleep(waitMs);
            }
        }

        // Verify zero NaN/Inf
        for (int i = 0; i < output.Length; i++)
        {
            Assert.True(float.IsFinite(output[i]), $"Non-finite sample from DeepFilterNet3 at index {i}");
        }

        // Measure noise suppression during pure-noise tail (1.8s - 2.4s)
        double noiseInRms = Rms(input.AsSpan((int)(1.8 * sr), (int)(0.6 * sr)));
        double noiseOutRms = Rms(output.AsSpan((int)(1.8 * sr), (int)(0.6 * sr)));
        double noiseReductionDb = 20.0 * Math.Log10(Math.Max(noiseInRms, 1e-9) / Math.Max(noiseOutRms, 1e-9));

        // Verify speech segment (0.7s - 1.3s) is preserved
        double speechOutRms = Rms(output.AsSpan((int)(0.7 * sr), (int)(0.6 * sr)));
        double avgFrameMs = totalComputeMs / totalFrames;

        _output.WriteLine($"Noise reduction in pause: {noiseReductionDb:F2} dB (in={noiseInRms:F4}, out={noiseOutRms:F5})");
        _output.WriteLine($"Speech segment RMS preserved: {speechOutRms:F4}");
        _output.WriteLine($"Average DeepFilterNet3 compute: {avgFrameMs:F3} ms per 10 ms frame");

        Assert.True(noiseReductionDb >= 10.0, $"Expected >= 10 dB noise suppression, measured {noiseReductionDb:F2} dB");
        Assert.True(speechOutRms >= 0.05, $"Expected speech energy preserved, got RMS={speechOutRms:F4}");
        Assert.True(avgFrameMs < 8.0, $"Expected real-time compute (< 8 ms per 10 ms frame), got {avgFrameMs:F3} ms");
    }

    [Fact]
    public void LatencyMeasurer_DspChainDelay_MeasuresRealAlgorithmicDelay()
    {
        var paths = new ClarityPaths();
        var (dfnDelayMs, fullCleanDelayMs, avgDenoiseMs, corr) =
            LatencyMeasurer.MeasureDspChainDelay(paths.DeepFilterDllPath, new CleanDspSettings());

        _output.WriteLine($"DeepFilterNet3 algorithmic delay: {dfnDelayMs:F2} ms");
        _output.WriteLine($"Full CleanDspChain algorithmic delay: {fullCleanDelayMs:F2} ms");
        _output.WriteLine($"Average DeepFilterNet3 compute/frame: {avgDenoiseMs:F3} ms");
        _output.WriteLine($"Probe cross-correlation: {corr:F4}");

        Assert.True(dfnDelayMs >= 15.0 && dfnDelayMs <= 60.0, $"Unexpected DeepFilterNet3 delay: {dfnDelayMs:F2} ms");
        Assert.True(fullCleanDelayMs >= dfnDelayMs - 1.0 && fullCleanDelayMs <= 65.0, $"Unexpected Full CleanDspChain delay: {fullCleanDelayMs:F2} ms (DFN={dfnDelayMs:F2} ms)");
        Assert.True(corr >= 0.50, $"Expected strong speech-probe correlation >= 0.50, got {corr:F4}");
    }

    private static double Rms(ReadOnlySpan<float> s)
    {
        double sum = 0.0;
        for (int i = 0; i < s.Length; i++) sum += (double)s[i] * s[i];
        return Math.Sqrt(sum / Math.Max(1, s.Length));
    }
}
