using System.Runtime.InteropServices;
using Clarity.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Clarity.Audio;

/// <summary>
/// Measures real end-to-end latency across DeepFilterNet3, Clean DSP, Windows WASAPI, and VB-CABLE
/// using a speech-band harmonic chirp probe and normalized cross-correlation (zero faked numbers).
/// </summary>
public static class LatencyMeasurer
{
    private const int SampleRate = AudioHostIpcConstants.SampleRate;
    private const int FrameSamples = AudioHostIpcConstants.FrameSamples;

    /// <summary>
    /// Measures in-memory algorithmic delay and CPU compute time of CleanDspChain (including DeepFilterNet3).
    /// </summary>
    public static (double DeepFilterDelayMs, double FullCleanDelayMs, double AvgDenoiseComputeMs, double PeakCorrelation)
        MeasureDspChainDelay(string deepFilterDllPath, CleanDspSettings settings)
    {
        float[] probe = GenerateSpeechBandProbe(out int probeOffsetSamples, out int probeLenSamples);

        // 1. DeepFilterNet3 only
        CleanDspSettings dfnOnly = settings with
        {
            CleanModeEnabled = true,
            BypassEnabled = false,
            HighPassEnabled = false,
            DenoiseEnabled = true,
            ClarityEqEnabled = false,
            QuietLiftEnabled = false,
            PeakLimiterEnabled = false
        };

        float[] dfnOut = RunChainOffline(deepFilterDllPath, dfnOnly, probe, out double avgDenoiseMs);
        (int dfnLag, double dfnCorr) = CrossCorrelateLag(
            probe.AsSpan(probeOffsetSamples, probeLenSamples),
            dfnOut,
            probeOffsetSamples,
            maxSearchLagSamples: SampleRate / 5); // search up to 200 ms

        // 2. Full Clean Mode chain (HPF + DeepFilterNet3 + EQ + QuietLift + Limiter)
        CleanDspSettings fullClean = settings with
        {
            CleanModeEnabled = true,
            BypassEnabled = false,
            DenoiseEnabled = true
        };

        float[] fullOut = RunChainOffline(deepFilterDllPath, fullClean, probe, out double fullDenoiseMs);
        (int fullLag, double fullCorr) = CrossCorrelateLag(
            probe.AsSpan(probeOffsetSamples, probeLenSamples),
            fullOut,
            probeOffsetSamples,
            maxSearchLagSamples: SampleRate / 5);

        return (
            DeepFilterDelayMs: dfnLag * 1000.0 / SampleRate,
            FullCleanDelayMs: fullLag * 1000.0 / SampleRate,
            AvgDenoiseComputeMs: fullDenoiseMs > 0 ? fullDenoiseMs : avgDenoiseMs,
            PeakCorrelation: Math.Min(dfnCorr, fullCorr));
    }

    /// <summary>
    /// Measures real end-to-end delay through Windows WASAPI + VB-CABLE + DeepFilterNet3 + Clean DSP.
    /// Note: Caller should temporarily pause RealtimeAudioEngine while running this so the VB-CABLE stream is clean.
    /// </summary>
    public static LatencyMeasurementResult MeasureEndToEndWithVbCable(ClarityPaths paths, CleanDspSettings settings)
    {
        using var enumerator = new MMDeviceEnumerator();
        using MMDevice? cableOutRender = AudioDeviceManager.ResolveVirtualCableOutput(enumerator, settings.OutputDeviceId);
        using MMDevice? cableInCapture = AudioDeviceManager.FindVirtualCableCapture(enumerator);

        if (cableOutRender is null || cableInCapture is null)
        {
            return new LatencyMeasurementResult(
                Success: false,
                Message: "VB-CABLE endpoints ('CABLE Input' and 'Clarity Microphone'/'CABLE Output') were not both found.",
                TotalEndToEndMs: 0,
                BypassBaselineMs: 0,
                DeepFilterAddedMs: 0,
                CleanDspAddedMs: 0,
                DenoiseComputeMsPer10msFrame: 0,
                PeakCorrelation: 0,
                RecommendedRealisticLimitMs: 0,
                OutputDeviceName: cableOutRender?.FriendlyName ?? "(Missing)",
                LoopbackCaptureDeviceName: cableInCapture?.FriendlyName ?? "(Missing)");
        }

        // Physical mic WASAPI period (adds to real-world live mic->Meet latency)
        double micPeriodMs = 10.0;
        using MMDevice? physMic = AudioDeviceManager.ResolveInputDevice(enumerator, settings.InputDeviceId);
        if (physMic is not null)
        {
            try
            {
                using AudioClient micClient = physMic.CreateAudioClient();
                micPeriodMs = Math.Max(5.0, micClient.DefaultDevicePeriod / 10000.0);
            }
            catch
            {
                micPeriodMs = 10.0;
            }
        }

        // 1. Measure isolated DSP / DeepFilterNet3 algorithmic delay & compute
        var (dfnDelayMs, fullCleanDspMs, avgDenoiseComputeMs, _) = MeasureDspChainDelay(paths.DeepFilterDllPath, settings);

        // 2. Measure real WASAPI Render -> VB-CABLE -> WASAPI Capture loopback in Bypass
        float[] probe = GenerateSpeechBandProbe(out int probeOffset, out int probeLen);
        int bufferMs = Math.Clamp(settings.WasapiBufferMs, 10, 40);

        (bool okBypass, double bypassRoundTripMs, double bypassCorr, string bypassErr) =
            MeasureVbCableLoopbackOnce(cableOutRender, cableInCapture, probe, probeOffset, probeLen, bufferMs, paths.DeepFilterDllPath, null);

        if (!okBypass)
        {
            return new LatencyMeasurementResult(
                Success: false,
                Message: $"Bypass VB-CABLE loopback failed: {bypassErr}",
                TotalEndToEndMs: 0,
                BypassBaselineMs: 0,
                DeepFilterAddedMs: dfnDelayMs,
                CleanDspAddedMs: Math.Max(0, fullCleanDspMs - dfnDelayMs),
                DenoiseComputeMsPer10msFrame: avgDenoiseComputeMs,
                PeakCorrelation: bypassCorr,
                RecommendedRealisticLimitMs: 0,
                OutputDeviceName: cableOutRender.FriendlyName,
                LoopbackCaptureDeviceName: cableInCapture.FriendlyName);
        }

        // 3. Measure real WASAPI Render (streaming live through CleanDspChain + DeepFilterNet3) -> VB-CABLE -> WASAPI Capture
        CleanDspSettings cleanSettings = settings.Sanitized() with { CleanModeEnabled = true, BypassEnabled = false };
        (bool okClean, double cleanRoundTripMs, double cleanCorr, string cleanErr) =
            MeasureVbCableLoopbackOnce(cableOutRender, cableInCapture, probe, probeOffset, probeLen, bufferMs, paths.DeepFilterDllPath, cleanSettings);

        if (!okClean)
        {
            return new LatencyMeasurementResult(
                Success: false,
                Message: $"Clean Mode VB-CABLE loopback failed: {cleanErr}",
                TotalEndToEndMs: 0,
                BypassBaselineMs: bypassRoundTripMs,
                DeepFilterAddedMs: dfnDelayMs,
                CleanDspAddedMs: Math.Max(0, fullCleanDspMs - dfnDelayMs),
                DenoiseComputeMsPer10msFrame: avgDenoiseComputeMs,
                PeakCorrelation: cleanCorr,
                RecommendedRealisticLimitMs: 0,
                OutputDeviceName: cableOutRender.FriendlyName,
                LoopbackCaptureDeviceName: cableInCapture.FriendlyName);
        }

        // Real end-to-end Mic -> Clarity -> VB-CABLE -> Meet capture:
        // cleanRoundTripMs includes: live CleanDspChain (DeepFilterNet3 + EQ + QuietLift + Limiter) + WASAPI Render + VB-CABLE + receiver WASAPI Capture.
        // Adding physical mic capture period (micPeriodMs) gives true end-to-end delay.
        double totalEndToEndMs = cleanRoundTripMs + micPeriodMs;
        double liveCleanAddedMs = Math.Max(0.0, cleanRoundTripMs - bypassRoundTripMs);
        double cleanDspOverDfnMs = Math.Max(0.0, fullCleanDspMs - dfnDelayMs);
        double recommendedLimitMs = Math.Ceiling((totalEndToEndMs * 1.25) / 5.0) * 5.0;

        string summary =
            $"Measured real end-to-end delay: {totalEndToEndMs:F1} ms " +
            $"(Mic WASAPI ~{micPeriodMs:F1} ms + Bypass VB-CABLE loopback {bypassRoundTripMs:F1} ms + " +
            $"Live Clean+DeepFilterNet3 delta +{liveCleanAddedMs:F1} ms [offline DFN3={dfnDelayMs:F1} ms, DSP=+{cleanDspOverDfnMs:F1} ms]; " +
            $"corr={cleanCorr:F3}). Stretch target: 45 ms. Recommended realistic limit: <= {recommendedLimitMs:F0} ms.";

        return new LatencyMeasurementResult(
            Success: true,
            Message: summary,
            TotalEndToEndMs: Math.Round(totalEndToEndMs, 2),
            BypassBaselineMs: Math.Round(bypassRoundTripMs + micPeriodMs, 2),
            DeepFilterAddedMs: Math.Round(dfnDelayMs, 2),
            CleanDspAddedMs: Math.Round(cleanDspOverDfnMs, 2),
            DenoiseComputeMsPer10msFrame: Math.Round(avgDenoiseComputeMs, 3),
            PeakCorrelation: Math.Round(cleanCorr, 4),
            RecommendedRealisticLimitMs: recommendedLimitMs,
            OutputDeviceName: cableOutRender.FriendlyName,
            LoopbackCaptureDeviceName: cableInCapture.FriendlyName);
    }

    private static (bool Success, double LatencyMs, double PeakCorr, string Error) MeasureVbCableLoopbackOnce(
        MMDevice cableRender,
        MMDevice cableCapture,
        float[] probe48k,
        int probeOffsetSamples,
        int probeLenSamples,
        int bufferMs,
        string deepFilterDllPath,
        CleanDspSettings? cleanSettings)
    {
        try
        {
#pragma warning disable CS0618 // WasapiCapture/WasapiOut retained for deterministic shared-mode loopback
            using var capture = new WasapiCapture(cableCapture, useEventSync: true, audioBufferMillisecondsLength: bufferMs);
            WaveFormat capFmt = capture.WaveFormat;
            WaveFormat renFmt;
            using (AudioClient renClient = cableRender.CreateAudioClient())
            {
                renFmt = renClient.MixFormat;
            }

            var capturedSamples = new List<float>(SampleRate * 3);
            long captureStartTimestamp = 0;
            long renderStartTimestamp = 0;
            object capLock = new();

            capture.DataAvailable += (_, e) =>
            {
                if (e.BytesRecorded <= 0) return;
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                int ch = Math.Max(1, capFmt.Channels);
                int bps = Math.Max(2, capFmt.BitsPerSample / 8);
                int frames = e.BytesRecorded / (ch * bps);
                if (frames <= 0) return;

                lock (capLock)
                {
                    if (captureStartTimestamp == 0)
                    {
                        captureStartTimestamp = now - (long)(frames * (double)System.Diagnostics.Stopwatch.Frequency / capFmt.SampleRate);
                    }

                    if (capFmt.Encoding == WaveFormatEncoding.IeeeFloat || (capFmt.Encoding == WaveFormatEncoding.Extensible && capFmt.BitsPerSample == 32))
                    {
                        ReadOnlySpan<float> fsrc = MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, frames * ch * 4));
                        for (int i = 0; i < frames; i++)
                        {
                            capturedSamples.Add(fsrc[i * ch]);
                        }
                    }
                    else
                    {
                        ReadOnlySpan<short> ssrc = MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, frames * ch * 2));
                        for (int i = 0; i < frames; i++)
                        {
                            capturedSamples.Add(ssrc[i * ch] / 32768f);
                        }
                    }
                }
            };

            using CleanDspChain? liveChain = cleanSettings is not null
                ? new CleanDspChain(deepFilterDllPath, cleanSettings)
                : null;

            var provider = new ProbeWaveProvider(probe48k, renFmt, liveChain, () =>
            {
                if (renderStartTimestamp == 0)
                {
                    renderStartTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
                }
            });

            using var render = new WasapiOut(cableRender, AudioClientShareMode.Shared, useEventSync: true, latency: bufferMs);
#pragma warning restore CS0618
            render.Init(provider);

            capture.StartRecording();
            Thread.Sleep(120); // Let capture stream stabilize cleanly
            render.Play();

            // Wait for probe duration + 500 ms tail
            int waitMs = (int)((probe48k.Length * 1000.0 / SampleRate) + 550);
            Thread.Sleep(waitMs);

            render.Stop();
            capture.StopRecording();

            float[] recordedRaw;
            long capStart;
            long renStart;
            lock (capLock)
            {
                recordedRaw = capturedSamples.ToArray();
                capStart = captureStartTimestamp;
                renStart = renderStartTimestamp;
            }

            if (recordedRaw.Length < SampleRate / 2 || capStart == 0 || renStart == 0)
            {
                return (false, 0, 0, $"Insufficient captured audio ({recordedRaw.Length} samples). Verify VB-CABLE is not muted.");
            }

            // Resample captured audio to 48 kHz if VB-CABLE capture is configured to another rate
            float[] recorded48k = capFmt.SampleRate == SampleRate
                ? recordedRaw
                : LinearResample(recordedRaw, capFmt.SampleRate, SampleRate);

            // Compute expected sample offset of renderStart relative to captureStart
            double startDeltaSec = (double)(renStart - capStart) / System.Diagnostics.Stopwatch.Frequency;
            int expectedProbeStartInCapture = (int)Math.Round(startDeltaSec * SampleRate) + probeOffsetSamples;

            int searchStart = Math.Max(0, expectedProbeStartInCapture - (SampleRate / 10));
            int searchEnd = Math.Min(recorded48k.Length - probeLenSamples - 1, expectedProbeStartInCapture + (SampleRate / 2));

            if (searchEnd <= searchStart)
            {
                return (false, 0, 0, "Captured window did not overlap rendered probe.");
            }

            ReadOnlySpan<float> template = probe48k.AsSpan(probeOffsetSamples, probeLenSamples);
            double bestCorr = -1.0;
            int bestIndex = searchStart;

            // Coarse search (step 4 samples), then fine sample-accurate refinement
            for (int pos = searchStart; pos <= searchEnd; pos += 4)
            {
                double c = NormalizedCorrelation(template, recorded48k.AsSpan(pos, probeLenSamples));
                if (c > bestCorr)
                {
                    bestCorr = c;
                    bestIndex = pos;
                }
            }

            int fineStart = Math.Max(searchStart, bestIndex - 8);
            int fineEnd = Math.Min(searchEnd, bestIndex + 8);
            for (int pos = fineStart; pos <= fineEnd; pos++)
            {
                double c = NormalizedCorrelation(template, recorded48k.AsSpan(pos, probeLenSamples));
                if (c > bestCorr)
                {
                    bestCorr = c;
                    bestIndex = pos;
                }
            }

            if (bestCorr < 0.25)
            {
                return (false, 0, bestCorr, $"Low probe correlation ({bestCorr:F3}); VB-CABLE signal may be muted or distorted.");
            }

            double latencyMs = (bestIndex - expectedProbeStartInCapture) * 1000.0 / SampleRate;
            return (true, Math.Max(0.0, latencyMs), bestCorr, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, 0, 0, RealtimeAudioEngine.FormatAudioError("WASAPI loopback", ex));
        }
    }

    /// <summary>
    /// Generates a speech-band harmonic chirp (220-2400 Hz with fundamental + 2nd/3rd harmonics)
    /// preceded by 400 ms of voiced vowel-like warm-up so DeepFilterNet3 tracks it as real speech.
    /// </summary>
    public static float[] GenerateSpeechBandProbe(out int probeOffsetSamples, out int probeLenSamples)
    {
        int warmupLen = (int)(SampleRate * 0.40); // 400 ms speech warm-up
        int gapLen = (int)(SampleRate * 0.15);    // 150 ms short pause
        probeLenSamples = (int)(SampleRate * 0.14); // 140 ms chirp probe
        int tailLen = (int)(SampleRate * 0.45);   // 450 ms tail

        probeOffsetSamples = warmupLen + gapLen;
        int totalLen = probeOffsetSamples + probeLenSamples + tailLen;
        // Pad to multiple of 480 samples
        totalLen = ((totalLen + FrameSamples - 1) / FrameSamples) * FrameSamples;

        float[] signal = new float[totalLen];

        // Warm-up voiced tone (150 Hz + harmonics, -18 dBFS) so DeepFilterNet3 GRU & VAD recognize active voice
        for (int i = 0; i < warmupLen; i++)
        {
            double t = (double)i / SampleRate;
            double env = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / warmupLen));
            double s = 0.55 * Math.Sin(2.0 * Math.PI * 150.0 * t)
                     + 0.30 * Math.Sin(2.0 * Math.PI * 300.0 * t)
                     + 0.15 * Math.Sin(2.0 * Math.PI * 450.0 * t);
            signal[i] = (float)(0.16 * env * s);
        }

        // Speech-band log-chirp probe (220 Hz -> 2200 Hz, -14 dBFS) with crisp cross-correlation peak
        double f0 = 220.0;
        double f1 = 2200.0;
        double dur = (double)probeLenSamples / SampleRate;
        double k = Math.Pow(f1 / f0, 1.0 / dur);
        double lnK = Math.Log(k);

        for (int i = 0; i < probeLenSamples; i++)
        {
            double t = (double)i / SampleRate;
            double phase = 2.0 * Math.PI * f0 * (Math.Pow(k, t) - 1.0) / lnK;
            double window = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (probeLenSamples - 1)));
            double s = 0.70 * Math.Sin(phase) + 0.30 * Math.Sin(2.0 * phase);
            signal[probeOffsetSamples + i] = (float)(0.22 * window * s);
        }

        return signal;
    }

    private static float[] RunChainOffline(string dllPath, CleanDspSettings settings, float[] input, out double avgDenoiseMs)
    {
        using var chain = new CleanDspChain(dllPath, settings);
        float[] output = new float[input.Length];
        double sumDenoiseMs = 0.0;
        int frames = input.Length / FrameSamples;

        // Pace offline measurement near real-time (10 ms/frame) because deep_filter_ladspa uses an
        // internal real-time worker thread and adds +10 ms underrun buffers if blasted faster than real time.
        long startTick = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int f = 0; f < frames; f++)
        {
            int off = f * FrameSamples;
            chain.ProcessFrame480(input.AsSpan(off, FrameSamples), output.AsSpan(off, FrameSamples));
            sumDenoiseMs += chain.LastDenoiseFrameMs;

            double targetElapsedMs = (f + 1) * 10.0;
            double actualElapsedMs = System.Diagnostics.Stopwatch.GetElapsedTime(startTick).TotalMilliseconds;
            int sleepMs = (int)(targetElapsedMs - actualElapsedMs);
            if (sleepMs >= 1)
            {
                Thread.Sleep(sleepMs);
            }
        }

        avgDenoiseMs = frames > 0 ? sumDenoiseMs / frames : 0.0;
        return output;
    }

    private static (int LagSamples, double PeakCorr) CrossCorrelateLag(
        ReadOnlySpan<float> template,
        float[] target,
        int expectedZeroLagIndex,
        int maxSearchLagSamples)
    {
        int bestLag = 0;
        double bestCorr = -1.0;

        int maxLag = Math.Min(maxSearchLagSamples, target.Length - expectedZeroLagIndex - template.Length);
        for (int lag = 0; lag <= maxLag; lag++)
        {
            double c = NormalizedCorrelation(template, target.AsSpan(expectedZeroLagIndex + lag, template.Length));
            if (c > bestCorr)
            {
                bestCorr = c;
                bestLag = lag;
            }
        }

        return (bestLag, bestCorr);
    }

    private static double NormalizedCorrelation(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0.0;
        double normA = 0.0;
        double normB = 0.0;
        for (int i = 0; i < a.Length; i++)
        {
            double va = a[i];
            double vb = b[i];
            dot += va * vb;
            normA += va * va;
            normB += vb * vb;
        }

        double denom = Math.Sqrt(normA * normB);
        return denom > 1e-12 ? dot / denom : 0.0;
    }

    private static float[] LinearResample(float[] src, int srcRate, int dstRate)
    {
        int dstLen = (int)Math.Round(src.Length * (double)dstRate / srcRate);
        float[] dst = new float[dstLen];
        double step = (double)srcRate / dstRate;
        for (int i = 0; i < dstLen; i++)
        {
            double pos = i * step;
            int idx = Math.Clamp((int)pos, 0, src.Length - 1);
            int idx2 = Math.Min(idx + 1, src.Length - 1);
            double frac = pos - idx;
            dst[i] = (float)(src[idx] + (src[idx2] - src[idx]) * frac);
        }
        return dst;
    }

    private sealed class ProbeWaveProvider : IWaveProvider
    {
        private readonly float[] _probe48k;
        private readonly WaveFormat _fmt;
        private readonly CleanDspChain? _liveChain;
        private readonly Action _onFirstRead;
        private readonly float[] _processedFrame = new float[FrameSamples];
        private int _pendingOffset = FrameSamples;
        private int _pos48k;
        private bool _started;

        public WaveFormat WaveFormat => _fmt;

        public ProbeWaveProvider(float[] probe48k, WaveFormat fmt, CleanDspChain? liveChain, Action onFirstRead)
        {
            _probe48k = probe48k;
            _fmt = fmt;
            _liveChain = liveChain;
            _onFirstRead = onFirstRead;
        }

        public int Read(Span<byte> buffer)
        {
            if (!_started)
            {
                _started = true;
                _onFirstRead();
            }

            int ch = Math.Max(1, _fmt.Channels);
            int bps = Math.Max(2, _fmt.BitsPerSample / 8);
            int frameBytes = ch * bps;
            int outFrames = buffer.Length / frameBytes;

            int needed48k = _fmt.SampleRate == SampleRate
                ? outFrames
                : (int)Math.Ceiling(outFrames * (double)SampleRate / _fmt.SampleRate) + 1;

            float[] mono48k = new float[needed48k];
            Span<float> src480 = stackalloc float[FrameSamples];
            int filled = 0;
            while (filled < needed48k)
            {
                int remaining = needed48k - filled;
                if (_liveChain is not null)
                {
                    if (_pendingOffset >= FrameSamples)
                    {
                        src480.Clear();
                        int avail = Math.Clamp(_probe48k.Length - _pos48k, 0, FrameSamples);
                        if (avail > 0)
                        {
                            _probe48k.AsSpan(_pos48k, avail).CopyTo(src480);
                        }
                        _pos48k += FrameSamples;
                        _liveChain.ProcessFrame480(src480, _processedFrame);
                        _pendingOffset = 0;
                    }

                    int take = Math.Min(remaining, FrameSamples - _pendingOffset);
                    _processedFrame.AsSpan(_pendingOffset, take).CopyTo(mono48k.AsSpan(filled, take));
                    _pendingOffset += take;
                    filled += take;
                }
                else
                {
                    int avail = Math.Clamp(_probe48k.Length - _pos48k, 0, remaining);
                    if (avail > 0)
                    {
                        _probe48k.AsSpan(_pos48k, avail).CopyTo(mono48k.AsSpan(filled, avail));
                        _pos48k += avail;
                    }
                    filled = needed48k;
                }
            }

            float[] monoOut = _fmt.SampleRate == SampleRate
                ? mono48k
                : LinearResample(mono48k, SampleRate, _fmt.SampleRate);

            int writeFrames = Math.Min(outFrames, monoOut.Length);
            bool isFloat = _fmt.Encoding == WaveFormatEncoding.IeeeFloat || (_fmt.Encoding == WaveFormatEncoding.Extensible && _fmt.BitsPerSample == 32);
            if (isFloat)
            {
                Span<float> dst = MemoryMarshal.Cast<byte, float>(buffer[..(outFrames * ch * 4)]);
                dst.Clear();
                for (int i = 0; i < writeFrames; i++)
                {
                    for (int c = 0; c < ch; c++) dst[(i * ch) + c] = monoOut[i];
                }
            }
            else
            {
                Span<short> dst = MemoryMarshal.Cast<byte, short>(buffer[..(outFrames * ch * 2)]);
                dst.Clear();
                for (int i = 0; i < writeFrames; i++)
                {
                    short s = (short)Math.Clamp(monoOut[i] * 32767f, short.MinValue, short.MaxValue);
                    for (int c = 0; c < ch; c++) dst[(i * ch) + c] = s;
                }
            }

            return outFrames * frameBytes;
        }
    }
}
