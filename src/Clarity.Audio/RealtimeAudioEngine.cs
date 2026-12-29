using System.Runtime.InteropServices;
using Clarity.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Clarity.Audio;

/// <summary>
/// Real-time WASAPI capture -> CleanDspChain (DeepFilterNet3 + EQ + Quiet Lift + Limiter) -> VB-CABLE output.
/// Runs processing on a dedicated MMCSS "Pro Audio" thread isolated from UI and ML inference.
/// </summary>
public sealed class RealtimeAudioEngine : IDisposable
{
    private readonly ClarityPaths _paths;
    private readonly object _lifecycleLock = new();

    private CleanDspSettings _settings;
    private CleanDspChain? _dspChain;
    private SharedMemoryAudioTap? _sharedTap;

    private MMDevice? _inputDevice;
    private MMDevice? _outputDevice;
#pragma warning disable CS0618
    private WasapiCapture? _capture;
    private WasapiOut? _render;
#pragma warning restore CS0618
    private RingBufferWaveProvider? _renderProvider;

    private LockFreeAudioRingBuffer? _captureRing;
    private LockFreeAudioRingBuffer? _renderRing;
    private AutoResetEvent? _frameReadyEvent;
    private Thread? _dspThread;
    private volatile bool _running;

    // Pre-allocated capture conversion scratch buffer (resized only if format chunk exceeds capacity)
    private float[] _captureConvertScratch = new float[4096];
    private double _resamplePhase;
    private float _resamplePrevSample;
    private int _recoveryInProgress;

    // Telemetry state
    private long _totalFramesProcessed;
    private double? _lastMeasuredLoopbackLatencyMs;
    private double _captureDevicePeriodMs = 10.0;
    private string _activeInputName = "(None)";
    private string _activeOutputName = "(None)";
    private string _statusMessage = "Stopped";

    public CleanDspSettings CurrentSettings => Volatile.Read(ref _settings);
    public bool IsRunning => _running;

    public RealtimeAudioEngine(ClarityPaths paths, CleanDspSettings initialSettings)
    {
        _paths = paths;
        _settings = initialSettings.Sanitized() with { LiveRepairEnabled = false };
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_running)
            {
                return;
            }

            StopInternal();

            using var enumerator = new MMDeviceEnumerator();
            MMDevice? input = AudioDeviceManager.ResolveInputDevice(enumerator, _settings.InputDeviceId);
            MMDevice? output = AudioDeviceManager.ResolveVirtualCableOutput(enumerator, _settings.OutputDeviceId);

            if (input is null)
            {
                _statusMessage = "No physical microphone found.";
                output?.Dispose();
                throw new InvalidOperationException(_statusMessage);
            }

            if (output is null)
            {
                _statusMessage = "VB-CABLE ('CABLE Input') not found. Please install VB-CABLE first.";
                input.Dispose();
                throw new InvalidOperationException(_statusMessage);
            }

            // Safety guard: never route VB-CABLE Output back into VB-CABLE Input!
            if (AudioDeviceManager.IsVirtualCableCaptureName(input.FriendlyName) &&
                AudioDeviceManager.IsVirtualCableRenderName(output.FriendlyName))
            {
                _statusMessage = "Blocked feedback loop: cannot select Clarity Microphone / CABLE Output as both input and VB-CABLE output.";
                input.Dispose();
                output.Dispose();
                throw new InvalidOperationException(_statusMessage);
            }

            _inputDevice = input;
            _outputDevice = output;
            _activeInputName = input.FriendlyName;
            _activeOutputName = output.FriendlyName;

            try
            {
                using AudioClient inClient = input.CreateAudioClient();
                _captureDevicePeriodMs = Math.Max(5.0, inClient.DefaultDevicePeriod / 10000.0);
            }
            catch
            {
                _captureDevicePeriodMs = 10.0;
            }

            try
            {
                _dspChain = new CleanDspChain(_paths.DeepFilterDllPath, _settings);
                _sharedTap = new SharedMemoryAudioTap();

                // 200 ms capacity rings (power-of-two = 16384 floats at 48 kHz)
                _captureRing = new LockFreeAudioRingBuffer(AudioHostIpcConstants.SampleRate / 5);
                _renderRing = new LockFreeAudioRingBuffer(AudioHostIpcConstants.SampleRate / 5);
                _frameReadyEvent = new AutoResetEvent(false);

                _resamplePhase = 0.0;
                _resamplePrevSample = 0f;
                Interlocked.Exchange(ref _totalFramesProcessed, 0);

                int bufferMs = Math.Clamp(_settings.WasapiBufferMs, 10, 40);

#pragma warning disable CS0618
                _capture = new WasapiCapture(input, useEventSync: true, audioBufferMillisecondsLength: bufferMs);
                _capture.DataAvailable += OnCaptureDataAvailable;
                _capture.RecordingStopped += OnCaptureStopped;

                WaveFormat renderFormat;
                using (AudioClient outClient = output.CreateAudioClient())
                {
                    renderFormat = outClient.MixFormat;
                }

                _renderProvider = new RingBufferWaveProvider(_renderRing, AudioHostIpcConstants.SampleRate, renderFormat);
                _render = new WasapiOut(output, AudioClientShareMode.Shared, useEventSync: true, latency: bufferMs);
#pragma warning restore CS0618
                _render.Init(_renderProvider);

                _running = true;
                _dspThread = new Thread(DspProcessingLoop)
                {
                    Name = "Clarity.AudioHost.DspThread",
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal
                };
                _dspThread.Start();

                // Start capture first so 20 ms jitter-absorption pre-fill accumulates before render drains the ring
                _capture.StartRecording();
                _render.Play();

                _statusMessage = _dspChain.IsDeepFilterLoaded
                    ? $"Running (Clean Mode + DeepFilterNet3) [{_capture.WaveFormat.SampleRate}Hz -> 48kHz -> {renderFormat.SampleRate}Hz]"
                    : $"Running (DSP only — DeepFilterNet3 unavailable: {_dspChain.DeepFilterLoadError})";
            }
            catch (Exception ex)
            {
                StopInternal();
                _statusMessage = FormatAudioError("Failed to start audio", ex);
                throw new InvalidOperationException(_statusMessage, ex);
            }
        }
    }

    public void Stop()
    {
        lock (_lifecycleLock)
        {
            StopInternal();
            _statusMessage = "Stopped";
        }
    }

    public void UpdateSettings(CleanDspSettings newSettings)
    {
        CleanDspSettings safe = newSettings.Sanitized() with { LiveRepairEnabled = false };
        CleanDspSettings old = Volatile.Read(ref _settings);
        bool routingChanged =
            !string.Equals(old.InputDeviceId, safe.InputDeviceId, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(old.OutputDeviceId, safe.OutputDeviceId, StringComparison.OrdinalIgnoreCase) ||
            old.WasapiBufferMs != safe.WasapiBufferMs;

        Volatile.Write(ref _settings, safe);
        _dspChain?.UpdateSettings(safe);

        if (_running && routingChanged)
        {
            Stop();
            Start();
        }
    }

    public void SetBypass(bool bypassed)
    {
        CleanDspSettings updated = Volatile.Read(ref _settings) with { BypassEnabled = bypassed };
        Volatile.Write(ref _settings, updated);
        _dspChain?.UpdateSettings(updated);
    }

    public void RecordMeasuredLatency(double measuredMs)
    {
        _lastMeasuredLoopbackLatencyMs = measuredMs;
    }

    public AudioTelemetry GetTelemetry()
    {
        CleanDspSettings s = Volatile.Read(ref _settings);
        CleanDspChain? dsp = _dspChain;
        LockFreeAudioRingBuffer? inRing = _captureRing;
        LockFreeAudioRingBuffer? outRing = _renderRing;

        bool isBypassed = s.BypassEnabled || !s.CleanModeEnabled;
        // Honest estimate before live loopback measurement:
        // mic capture period (~10 ms) + DeepFilterNet3 LL (~20 ms) + limiter (2 ms) + Windows WASAPI/VB-CABLE default (~70 ms)
        double dfnAlgoMs = (!isBypassed && s.DenoiseEnabled && (dsp?.IsDeepFilterLoaded ?? false)) ? 20.0 : 0.0;
        double limiterMs = (!isBypassed && s.PeakLimiterEnabled) ? (dsp?.LimiterLookaheadMs ?? 2.0) : 0.0;
        double estimatedMs = _lastMeasuredLoopbackLatencyMs
            ?? (_captureDevicePeriodMs + dfnAlgoMs + limiterMs + s.WasapiBufferMs + 60.0);

        return new AudioTelemetry(
            IsRunning: _running,
            IsBypassed: isBypassed,
            IsCleanActive: _running && !isBypassed,
            IsLiveRepairEnabled: false, // Always OFF in Week 1 and default OFF on startup
            IsDeepFilterLoaded: dsp?.IsDeepFilterLoaded ?? false,
            InputRmsDb: dsp?.LastInputRmsDb ?? -120.0,
            OutputRmsDb: dsp?.LastOutputRmsDb ?? -120.0,
            InputPeakDb: dsp?.LastInputPeakDb ?? -120.0,
            OutputPeakDb: dsp?.LastOutputPeakDb ?? -120.0,
            ShortTermLufs: dsp?.LastShortTermLufs ?? -120.0,
            QuietLiftGainDb: dsp?.LastQuietLiftGainDb ?? 0.0,
            LimiterReductionDb: dsp?.LastLimiterReductionDb ?? 0.0,
            DenoiseFrameMs: dsp?.LastDenoiseFrameMs ?? 0.0,
            TotalFrameMs: dsp?.LastTotalFrameMs ?? 0.0,
            EstimatedPipelineLatencyMs: estimatedMs,
            LastMeasuredLoopbackLatencyMs: _lastMeasuredLoopbackLatencyMs,
            TotalFramesProcessed: Interlocked.Read(ref _totalFramesProcessed),
            BufferOverruns: (inRing?.Overruns ?? 0) + (outRing?.Overruns ?? 0),
            BufferUnderruns: (inRing?.Underruns ?? 0) + (outRing?.Underruns ?? 0),
            ProjectionZone: dsp?.LastProjectionZone ?? VocalProjectionZone.Silent,
            ActiveInputDeviceName: _activeInputName,
            ActiveOutputDeviceName: _activeOutputName,
            StatusMessage: _statusMessage);
    }

    private void OnCaptureDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_running || e.BytesRecorded <= 0 || _capture is null || _captureRing is null)
        {
            return;
        }

        WaveFormat fmt = _capture.WaveFormat;
        int channels = Math.Max(1, fmt.Channels);
        int bytesPerSample = Math.Max(2, fmt.BitsPerSample / 8);
        int frameBytes = channels * bytesPerSample;
        int inFrames = e.BytesRecorded / frameBytes;
        if (inFrames <= 0)
        {
            return;
        }

        if (_captureConvertScratch.Length < inFrames)
        {
            _captureConvertScratch = new float[inFrames * 2];
        }

        // Convert to mono float [-1, 1]
        if (fmt.Encoding == WaveFormatEncoding.IeeeFloat || (fmt.Encoding == WaveFormatEncoding.Extensible && fmt.BitsPerSample == 32))
        {
            ReadOnlySpan<float> floatSrc = MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, inFrames * frameBytes));
            for (int f = 0; f < inFrames; f++)
            {
                float sum = 0f;
                int baseIdx = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    sum += floatSrc[baseIdx + c];
                }
                _captureConvertScratch[f] = sum / channels;
            }
        }
        else if (fmt.BitsPerSample == 16)
        {
            ReadOnlySpan<short> pcm16 = MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, inFrames * frameBytes));
            for (int f = 0; f < inFrames; f++)
            {
                float sum = 0f;
                int baseIdx = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    sum += pcm16[baseIdx + c] / 32768f;
                }
                _captureConvertScratch[f] = sum / channels;
            }
        }
        else
        {
            return;
        }

        ReadOnlySpan<float> monoSpan = _captureConvertScratch.AsSpan(0, inFrames);

        if (fmt.SampleRate == AudioHostIpcConstants.SampleRate)
        {
            _captureRing.Write(monoSpan);
        }
        else
        {
            // Linear resampling to 48 kHz for 44.1 kHz or 16 kHz USB mics
            double step = (double)fmt.SampleRate / AudioHostIpcConstants.SampleRate;
            Span<float> outChunk = stackalloc float[512];
            int outPos = 0;
            double phase = _resamplePhase;

            while (phase < inFrames)
            {
                int i0 = (int)Math.Floor(phase);
                double frac = phase - i0;
                float s0 = i0 < 0 ? _resamplePrevSample : monoSpan[i0];
                float s1 = (i0 + 1) < inFrames ? monoSpan[i0 + 1] : monoSpan[inFrames - 1];
                outChunk[outPos++] = (float)(s0 + (s1 - s0) * frac);

                if (outPos == outChunk.Length)
                {
                    _captureRing.Write(outChunk);
                    outPos = 0;
                }

                phase += step;
            }

            if (outPos > 0)
            {
                _captureRing.Write(outChunk[..outPos]);
            }

            _resamplePrevSample = monoSpan[inFrames - 1];
            _resamplePhase = phase - inFrames;
        }

        if (_captureRing.AvailableToRead >= AudioHostIpcConstants.FrameSamples)
        {
            _frameReadyEvent?.Set();
        }
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        if (!_running)
        {
            return;
        }

        if (e.Exception is not null)
        {
            _statusMessage = $"Microphone interrupted ({e.Exception.Message}) — auto-recovering...";
            if (Interlocked.Exchange(ref _recoveryInProgress, 1) == 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(500);
                        if (!_running) return;

                        // Retry restarting with current selection; if that device vanished, fall back to active default mic
                        try
                        {
                            Stop();
                            Start();
                        }
                        catch
                        {
                            CleanDspSettings fallback = Volatile.Read(ref _settings) with { InputDeviceId = null };
                            Volatile.Write(ref _settings, fallback);
                            Stop();
                            Start();
                        }
                    }
                    catch (Exception ex)
                    {
                        _statusMessage = $"Audio recovery failed: {ex.Message}";
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _recoveryInProgress, 0);
                    }
                });
            }
        }
    }

    private void DspProcessingLoop()
    {
        using var mmcss = new MmcssThreadScope("Pro Audio");

        float[] inFrame = new float[AudioHostIpcConstants.FrameSamples];
        float[] outFrame = new float[AudioHostIpcConstants.FrameSamples];

        while (_running)
        {
            LockFreeAudioRingBuffer? capRing = _captureRing;
            LockFreeAudioRingBuffer? renRing = _renderRing;
            CleanDspChain? dsp = _dspChain;

            if (capRing is null || renRing is null || dsp is null)
            {
                break;
            }

            while (_running && capRing.AvailableToRead >= AudioHostIpcConstants.FrameSamples)
            {
                // Keep capture backlog bounded (< 40 ms) so latency never drifts upward
                if (capRing.AvailableToRead > AudioHostIpcConstants.FrameSamples * 4)
                {
                    int skipFrames = (capRing.AvailableToRead / AudioHostIpcConstants.FrameSamples) - 1;
                    for (int s = 0; s < skipFrames; s++)
                    {
                        capRing.Read(inFrame, padSilenceOnUnderrun: false);
                    }
                }

                capRing.Read(inFrame, padSilenceOnUnderrun: true);
                dsp.ProcessFrame480(inFrame, outFrame);
                renRing.Write(outFrame);
                _sharedTap?.WriteSamples(outFrame);
                Interlocked.Increment(ref _totalFramesProcessed);
            }

            _frameReadyEvent?.WaitOne(15);
        }
    }

    private void StopInternal()
    {
        _running = false;
        _frameReadyEvent?.Set();

        try
        {
            _capture?.StopRecording();
        }
        catch { }

        try
        {
            _render?.Stop();
        }
        catch { }

        if (_dspThread is not null && _dspThread.IsAlive)
        {
            _dspThread.Join(1000);
        }
        _dspThread = null;

        if (_capture is not null)
        {
            _capture.DataAvailable -= OnCaptureDataAvailable;
            _capture.RecordingStopped -= OnCaptureStopped;
            _capture.Dispose();
            _capture = null;
        }

        _render?.Dispose();
        _render = null;
        _renderProvider = null;

        _dspChain?.Dispose();
        _dspChain = null;

        _sharedTap?.Dispose();
        _sharedTap = null;

        _frameReadyEvent?.Dispose();
        _frameReadyEvent = null;

        _inputDevice?.Dispose();
        _inputDevice = null;

        _outputDevice?.Dispose();
        _outputDevice = null;
    }

    public void Dispose()
    {
        Stop();
    }

    internal static string FormatAudioError(string context, Exception ex)
    {
        if (ex is UnauthorizedAccessException ||
            ex.HResult == unchecked((int)0x80070005) ||
            ex.Message.Contains("0x80070005", StringComparison.OrdinalIgnoreCase))
        {
            return $"{context}: Windows blocked microphone access (0x80070005). " +
                   "Turn ON Settings → Privacy & security → Microphone → 'Microphone access' and 'Let desktop apps access your microphone' (or check your laptop's mic-mute key).";
        }

        return $"{context}: {ex.Message}";
    }

    /// <summary>
    /// Zero-allocation, drift-free NAudio IWaveProvider reading 48 kHz mono floats from the render ring buffer
    /// and writing into VB-CABLE's shared-mode mix format (48 kHz, 44.1 kHz, 96 kHz; float32 or pcm16).
    /// Waits for a 20 ms jitter-absorption pre-fill before draining to eliminate clock-phase underruns.
    /// </summary>
    public sealed class RingBufferWaveProvider : IWaveProvider
    {
        private readonly LockFreeAudioRingBuffer _ring;
        private readonly int _sourceSampleRate;
        private readonly WaveFormat _outputFormat;
        private readonly float[] _monoScratch = new float[4096];
        private readonly int _prefillSamples;
        private readonly int _maxBacklogSamples;
        private bool _primed;

        // Exact phase-continuous linear resampler state (zero sample-drop drift!)
        private double _fracPos; // fractional position in [0, 1) between _s0 and _s1
        private float _s0;
        private float _s1;
        private bool _resamplerInitialized;

        public WaveFormat WaveFormat => _outputFormat;

        public RingBufferWaveProvider(LockFreeAudioRingBuffer ring, int sourceSampleRate, WaveFormat outputFormat)
        {
            _ring = ring;
            _sourceSampleRate = sourceSampleRate;
            _outputFormat = outputFormat;
            _prefillSamples = AudioHostIpcConstants.FrameSamples * 2; // 20 ms jitter absorption
            _maxBacklogSamples = AudioHostIpcConstants.FrameSamples * 6; // 60 ms max backlog cap
        }

        public int Read(Span<byte> buffer)
        {
            int channels = Math.Max(1, _outputFormat.Channels);
            int bytesPerSample = Math.Max(2, _outputFormat.BitsPerSample / 8);
            int frameBytes = channels * bytesPerSample;
            int outFrames = buffer.Length / frameBytes;
            if (outFrames <= 0)
            {
                return 0;
            }

            // Wait for 20 ms pre-fill on initial startup so asynchronous capture/render clocks start cleanly
            if (!_primed)
            {
                if (_ring.AvailableToRead < _prefillSamples)
                {
                    buffer[..(outFrames * frameBytes)].Clear();
                    return outFrames * frameBytes;
                }
                _primed = true;
            }

            // Cap output ring backlog to <= 60 ms to prevent gradual clock-drift latency creep
            if (_ring.AvailableToRead > _maxBacklogSamples)
            {
                int excess = _ring.AvailableToRead - _prefillSamples;
                while (excess > 0)
                {
                    int drop = Math.Min(excess, _monoScratch.Length);
                    _ring.Read(_monoScratch.AsSpan(0, drop), padSilenceOnUnderrun: false);
                    excess -= drop;
                }
            }

            bool isFloat32 = _outputFormat.Encoding == WaveFormatEncoding.IeeeFloat ||
                             (_outputFormat.Encoding == WaveFormatEncoding.Extensible && _outputFormat.BitsPerSample == 32);

            if (_outputFormat.SampleRate == _sourceSampleRate)
            {
                int processed = 0;
                while (processed < outFrames)
                {
                    int chunk = Math.Min(outFrames - processed, _monoScratch.Length);
                    _ring.Read(_monoScratch.AsSpan(0, chunk), padSilenceOnUnderrun: true);
                    WriteOutputSamples(buffer.Slice(processed * frameBytes, chunk * frameBytes), _monoScratch.AsSpan(0, chunk), channels, isFloat32);
                    processed += chunk;
                }
            }
            else
            {
                // Exact phase-continuous resampling (e.g. 48000 Hz -> 44100 Hz) consuming the exact sample count needed
                double step = (double)_sourceSampleRate / _outputFormat.SampleRate;
                Span<float> singleSample = stackalloc float[1];
                if (!_resamplerInitialized)
                {
                    _ring.Read(singleSample, padSilenceOnUnderrun: true);
                    _s0 = singleSample[0];
                    _ring.Read(singleSample, padSilenceOnUnderrun: true);
                    _s1 = singleSample[0];
                    _fracPos = 0.0;
                    _resamplerInitialized = true;
                }

                // Compute exact integer advances required for outFrames
                double totalAdvance = _fracPos + (outFrames * step);
                int samplesToPull = (int)Math.Floor(totalAdvance);

                Span<float> outMono = stackalloc float[Math.Min(outFrames, 1024)];
                int outWritten = 0;

                // Pull in one or two contiguous reads from ring buffer into _monoScratch
                if (samplesToPull > _monoScratch.Length)
                {
                    samplesToPull = _monoScratch.Length;
                }

                if (samplesToPull > 0)
                {
                    _ring.Read(_monoScratch.AsSpan(0, samplesToPull), padSilenceOnUnderrun: true);
                }

                int pulledIdx = 0;
                while (outWritten < outFrames)
                {
                    int batch = Math.Min(outFrames - outWritten, outMono.Length);
                    for (int i = 0; i < batch; i++)
                    {
                        outMono[i] = (float)(_s0 + (_s1 - _s0) * _fracPos);
                        _fracPos += step;
                        while (_fracPos >= 1.0)
                        {
                            _fracPos -= 1.0;
                            _s0 = _s1;
                            if (pulledIdx < samplesToPull)
                            {
                                _s1 = _monoScratch[pulledIdx++];
                            }
                            else
                            {
                                _ring.Read(singleSample, padSilenceOnUnderrun: true);
                                _s1 = singleSample[0];
                            }
                        }
                    }

                    WriteOutputSamples(buffer.Slice(outWritten * frameBytes, batch * frameBytes), outMono[..batch], channels, isFloat32);
                    outWritten += batch;
                }
            }

            return outFrames * frameBytes;
        }

        private static void WriteOutputSamples(Span<byte> destBytes, ReadOnlySpan<float> mono, int channels, bool isFloat32)
        {
            if (isFloat32)
            {
                Span<float> dst = MemoryMarshal.Cast<byte, float>(destBytes);
                for (int i = 0; i < mono.Length; i++)
                {
                    float v = mono[i];
                    int baseIdx = i * channels;
                    for (int c = 0; c < channels; c++)
                    {
                        dst[baseIdx + c] = v;
                    }
                }
            }
            else
            {
                Span<short> dst = MemoryMarshal.Cast<byte, short>(destBytes);
                for (int i = 0; i < mono.Length; i++)
                {
                    short v = (short)Math.Clamp(mono[i] * 32767f, short.MinValue, short.MaxValue);
                    int baseIdx = i * channels;
                    for (int c = 0; c < channels; c++)
                    {
                        dst[baseIdx + c] = v;
                    }
                }
            }
        }
    }
}
