using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Clarity.Audio;

/// <summary>
/// Native C# LADSPA host for the official Rikorose/DeepFilterNet3 Windows x64 DLL
/// (deep_filter_ladspa-0.5.6-x86_64-pc-windows-msvc.dll, MIT OR Apache-2.0).
/// Runs full-band 48 kHz real-time neural noise suppression with zero heap allocations per audio frame.
/// </summary>
public sealed unsafe class DeepFilterNet3Denoiser : IDisposable
{
    private const int LadspaPortInput = 0x1;
    private const int LadspaPortOutput = 0x2;
    private const int LadspaPortControl = 0x4;
    private const int LadspaPortAudio = 0x8;

    private const int FrameSamples = 480; // 10 ms at 48 kHz

    // Exact LADSPA_Descriptor binary layout for x86_64-pc-windows-msvc (LLP64: unsigned long = 32-bit uint).
    [StructLayout(LayoutKind.Sequential)]
    private struct LadspaDescriptor
    {
        public uint UniqueId;
        public byte* Label;
        public int Properties;
        public byte* Name;
        public byte* Maker;
        public byte* Copyright;
        public uint PortCount;
        public int* PortDescriptors;
        public byte** PortNames;
        public IntPtr PortRangeHints;
        public IntPtr ImplementationData;
        public delegate* unmanaged[Cdecl]<LadspaDescriptor*, uint, IntPtr> Instantiate;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, float*, void> ConnectPort;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Activate;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, void> Run;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, void> RunAdding;
        public delegate* unmanaged[Cdecl]<IntPtr, float, void> SetRunAddingGain;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Deactivate;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Cleanup;
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    // Keep loaded native Rust LADSPA DLLs mapped for process lifetime so Rust's global logger/threads never execute unmapped pages.
    private static readonly object LibraryCacheLock = new();
    private static readonly Dictionary<string, IntPtr> LoadedLibraries = new(StringComparer.OrdinalIgnoreCase);

    private readonly IntPtr _libraryHandle;
    private readonly LadspaDescriptor* _descriptor;
    private readonly IntPtr _instanceHandle;
    private readonly float* _inputBuf;
    private readonly float* _outputBuf;
    private readonly float* _controlValues;
    private readonly int _controlPortCount;
    private readonly int _attenLimitControlIdx = -1;
    private readonly List<string> _discoveredPorts = [];
    private bool _timerPeriodSet;
    private bool _disposed;

    public string PluginLabel { get; }
    public string PluginName { get; }
    public IReadOnlyList<string> DiscoveredPorts => _discoveredPorts;
    public double LastFrameComputeMs { get; private set; }

    public DeepFilterNet3Denoiser(string dllPath, int sampleRate = 48000, float attenuationLimitDb = 40f)
    {
        if (sampleRate != 48000)
        {
            throw new ArgumentException("DeepFilterNet3 LADSPA plugin requires 48000 Hz audio.", nameof(sampleRate));
        }

        if (!File.Exists(dllPath))
        {
            throw new FileNotFoundException("DeepFilterNet3 native DLL not found.", dllPath);
        }

        string fullDllPath = Path.GetFullPath(dllPath);
        lock (LibraryCacheLock)
        {
            if (!LoadedLibraries.TryGetValue(fullDllPath, out _libraryHandle))
            {
                _libraryHandle = NativeLibrary.Load(fullDllPath);
                LoadedLibraries[fullDllPath] = _libraryHandle;
            }
        }

        if (timeBeginPeriod(1) == 0)
        {
            _timerPeriodSet = true;
        }

        try
        {
            IntPtr fnPtr = NativeLibrary.GetExport(_libraryHandle, "ladspa_descriptor");
            var getDescriptor = (delegate* unmanaged[Cdecl]<uint, LadspaDescriptor*>)fnPtr;

            // Search exported LADSPA plugins for mono DeepFilterNet (label contains "mono" or 1 audio in + 1 audio out)
            LadspaDescriptor* selected = null;
            for (uint idx = 0; idx < 16; idx++)
            {
                LadspaDescriptor* desc = getDescriptor(idx);
                if (desc == null)
                {
                    break;
                }

                string label = Marshal.PtrToStringUTF8((IntPtr)desc->Label) ?? string.Empty;
                if (label.Contains("mono", StringComparison.OrdinalIgnoreCase))
                {
                    selected = desc;
                    break;
                }

                if (selected == null)
                {
                    selected = desc;
                }
            }

            if (selected == null)
            {
                throw new InvalidOperationException("No LADSPA descriptor exported by DeepFilterNet DLL.");
            }

            _descriptor = selected;
            PluginLabel = Marshal.PtrToStringUTF8((IntPtr)_descriptor->Label) ?? "unknown";
            PluginName = Marshal.PtrToStringUTF8((IntPtr)_descriptor->Name) ?? "DeepFilterNet3";

            _instanceHandle = _descriptor->Instantiate(_descriptor, (uint)sampleRate);
            if (_instanceHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException($"Failed to instantiate DeepFilterNet plugin '{PluginLabel}'.");
            }

            _inputBuf = (float*)NativeMemory.AllocZeroed(FrameSamples, sizeof(float));
            _outputBuf = (float*)NativeMemory.AllocZeroed(FrameSamples, sizeof(float));

            uint portCount = _descriptor->PortCount;
            _controlValues = (float*)NativeMemory.AllocZeroed(Math.Max(1u, portCount), sizeof(float));
            int ctrlIdx = 0;
            bool audioInConnected = false;
            bool audioOutConnected = false;

            for (uint p = 0; p < portCount; p++)
            {
                int pd = _descriptor->PortDescriptors[p];
                string pname = Marshal.PtrToStringUTF8((IntPtr)_descriptor->PortNames[p]) ?? $"port_{p}";
                bool isAudio = (pd & LadspaPortAudio) != 0;
                bool isControl = (pd & LadspaPortControl) != 0;
                bool isInput = (pd & LadspaPortInput) != 0;
                bool isOutput = (pd & LadspaPortOutput) != 0;

                _discoveredPorts.Add($"[{p}] {pname} (audio={isAudio}, ctrl={isControl}, in={isInput}, out={isOutput})");

                if (isAudio && isInput && !audioInConnected)
                {
                    _descriptor->ConnectPort(_instanceHandle, p, _inputBuf);
                    audioInConnected = true;
                }
                else if (isAudio && isOutput && !audioOutConnected)
                {
                    _descriptor->ConnectPort(_instanceHandle, p, _outputBuf);
                    audioOutConnected = true;
                }
                else if (isControl)
                {
                    float defaultVal = ResolveSafeControlDefault(pname, attenuationLimitDb);
                    _controlValues[ctrlIdx] = defaultVal;
                    if (pname.Contains("Attenuation", StringComparison.OrdinalIgnoreCase))
                    {
                        _attenLimitControlIdx = ctrlIdx;
                    }

                    _descriptor->ConnectPort(_instanceHandle, p, &_controlValues[ctrlIdx]);
                    ctrlIdx++;
                }
            }

            _controlPortCount = ctrlIdx;

            if (!audioInConnected || !audioOutConnected)
            {
                throw new InvalidOperationException(
                    $"DeepFilterNet plugin '{PluginLabel}' did not expose mono audio in/out ports. Ports: {string.Join("; ", _discoveredPorts)}");
            }

            if (_descriptor->Activate != null)
            {
                _descriptor->Activate(_instanceHandle);
            }

            // Gentle real-time-paced warm-up (3 frames @ 10 ms) so Rust's internal worker thread
            // settles at its 20 ms low-latency baseline without triggering an underrun buffer bump.
            for (int w = 0; w < 3; w++)
            {
                _descriptor->Run(_instanceHandle, FrameSamples);
                Thread.Sleep(10);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void SetAttenuationLimitDb(float attenuationLimitDb)
    {
        if (_disposed || _attenLimitControlIdx < 0 || _attenLimitControlIdx >= _controlPortCount)
        {
            return;
        }

        _controlValues[_attenLimitControlIdx] = Math.Clamp(attenuationLimitDb, 6f, 100f);
    }

    /// <summary>
    /// Processes exactly one 10 ms (480-sample) 48 kHz mono frame in real time with zero heap allocations.
    /// </summary>
    public void ProcessFrame480(ReadOnlySpan<float> input480, Span<float> output480)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (input480.Length != FrameSamples || output480.Length != FrameSamples)
        {
            throw new ArgumentException($"Expected exactly {FrameSamples} samples (10 ms at 48 kHz).");
        }

        long t0 = Stopwatch.GetTimestamp();

        for (int i = 0; i < FrameSamples; i++)
        {
            float v = input480[i];
            _inputBuf[i] = float.IsFinite(v) ? v : 0f;
        }

        _descriptor->Run(_instanceHandle, FrameSamples);

        for (int i = 0; i < FrameSamples; i++)
        {
            float v = _outputBuf[i];
            output480[i] = float.IsFinite(v) ? v : 0f;
        }

        LastFrameComputeMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    private static float ResolveSafeControlDefault(string portName, float attenuationLimitDb)
    {
        if (portName.Contains("Attenuation", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Clamp(attenuationLimitDb, 6f, 100f);
        }

        if (portName.Contains("Min processing threshold", StringComparison.OrdinalIgnoreCase))
        {
            return -15f; // DeepFilterNet3 LADSPA recommended default (-15 dB)
        }

        if (portName.Contains("Max ERB processing threshold", StringComparison.OrdinalIgnoreCase))
        {
            return 35f; // DeepFilterNet3 LADSPA recommended default (35 dB)
        }

        if (portName.Contains("Max DF processing threshold", StringComparison.OrdinalIgnoreCase))
        {
            return 35f; // DeepFilterNet3 LADSPA recommended default (35 dB)
        }

        if (portName.Contains("Min processing buffer", StringComparison.OrdinalIgnoreCase))
        {
            return 0f; // 0 frames extra buffer for lowest latency
        }

        if (portName.Contains("Post Filter", StringComparison.OrdinalIgnoreCase))
        {
            return 0.0f; // Off by default to avoid metallic distortion on quiet/shy voice
        }

        return 0f;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_descriptor != null && _instanceHandle != IntPtr.Zero)
        {
            try
            {
                if (_descriptor->Deactivate != null)
                {
                    _descriptor->Deactivate(_instanceHandle);
                }
                if (_descriptor->Cleanup != null)
                {
                    _descriptor->Cleanup(_instanceHandle);
                }
            }
            catch
            {
                // Ignore native cleanup errors during shutdown
            }
        }

        if (_inputBuf != null) NativeMemory.Free(_inputBuf);
        if (_outputBuf != null) NativeMemory.Free(_outputBuf);
        if (_controlValues != null) NativeMemory.Free(_controlValues);

        if (_timerPeriodSet)
        {
            timeEndPeriod(1);
            _timerPeriodSet = false;
        }
        // Intentionally do NOT NativeLibrary.Free(_libraryHandle): Rust LADSPA DLLs may hold global logger/worker state.
    }
}
