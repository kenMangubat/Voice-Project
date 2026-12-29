using System.Security.Cryptography;
using Clarity.Core;
using SherpaOnnx;

namespace Clarity.Speech;

public record Analysis(string? Problem, Measures? Levels = null, float[]? Vector = null)
{
    public bool Accepted => Problem is null && Levels != null && Vector is { Length: > 0 };
    public float[] Embedding => Vector ?? [];
}

public sealed class StudioAnalyzer : IDisposable
{
    private readonly VoiceActivityDetector _vad;
    private readonly SpeakerEmbeddingExtractor _speaker;
    private const int Rate = 48000;

    public StudioAnalyzer(ClarityPaths paths)
    {
        string Model(string sub, string name, string digest)
        {
            string path = Path.Combine(paths.ModelsBaseDir, sub, name);
            using var file = File.OpenRead(path);
            if (Convert.ToHexString(SHA256.HashData(file)) != digest) throw new InvalidDataException(name);
            return path;
        }
        string vad = Model("silero-vad", "silero_vad.onnx", "1A153A22F4509E292A94E67D6F9B85E8DEB25B4988682B7E174C65279D8788E3");
        string speaker = Model("speaker-id", "campplus.onnx", "E6AF4D4C444F3DAB01D991BB9B7D5AF98EB979E329F6C8880A19D5553561ED25");
        _vad = new VoiceActivityDetector(new VadModelConfig
        {
            SampleRate = 16000,
            NumThreads = 1,
            Provider = "cpu",
            SileroVad = new SileroVadModelConfig
            {
                Model = vad,
                WindowSize = 512,
                Threshold = .45f,
                MinSpeechDuration = .2f,
                MinSilenceDuration = .25f,
                MaxSpeechDuration = 30
            }
        }, 35);
        _speaker = new SpeakerEmbeddingExtractor(new SpeakerEmbeddingExtractorConfig
        {
            Model = speaker,
            NumThreads = 2,
            Provider = "cpu"
        });
    }

    public Analysis Check(float[] audio, float[]? reference)
    {
        if (audio.Length < Rate || audio.All(x => Math.Abs(x) < .0001f))
            return new("No speech heard. Check your mic and read the whole line.");
        if (audio.Any(x => !float.IsFinite(x) || Math.Abs(x) >= .999f))
            return new("The sound distorted. Step back a little or lower your mic volume.");

        // 20 ms frame powers. Require a quiet lead-in and tail to estimate room noise.
        var power = new double[audio.Length / 960];
        for (int i = 0; i < power.Length; i++)
            for (int j = 0; j < 960; j++)
            {
                float x = audio[960 * i + j];
                power[i] += x * x / 960d;
            }
        var sorted = power.Order().ToArray();
        double floor = Math.Max(1e-12, sorted[sorted.Length / 10]);
        double signal = sorted[sorted.Length * 9 / 10];
        double snr = 10 * Math.Log10(Math.Max(signal - floor, 1e-12) / floor);
        if (snr < 12) return new("Too much background noise. Find a quieter spot and move closer to the mic.");
        double edge = Math.Max(signal * .025, floor * 5);
        if (power.Take(4).Any(p => p > edge) || power.TakeLast(4).Any(p => p > edge))
            return new("The beginning or end may be cut off. Pause half a second before and after speaking.");

        var mono = Downsample(audio);
        // Normalize only the analysis copy. Keep the saved take and range measurements unchanged.
        float gain = (float)Math.Clamp(.1 / Math.Sqrt(signal), .25, 100);
        for (int i = 0; i < mono.Length; i++) mono[i] = Math.Clamp(mono[i] * gain, -1, 1);
        _vad.Reset();
        _vad.Clear();
        var block = new float[512];
        for (int i = 0; i < mono.Length; i += 512)
        {
            Array.Clear(block);
            Array.Copy(mono, i, block, 0, Math.Min(512, mono.Length - i));
            _vad.AcceptWaveform(block);
        }
        _vad.Flush();
        var speech = new List<float>();
        while (!_vad.IsEmpty())
        {
            speech.AddRange(_vad.Front().Samples);
            _vad.Pop();
        }
        if (speech.Count < (reference == null ? 24000 : 12800))
            return new("Too little clear speech. Read a longer sentence, a little closer to the mic.");
        using var stream = _speaker.CreateStream();
        stream.AcceptWaveform(16000, speech.ToArray());
        stream.InputFinished();
        if (!_speaker.IsReady(stream)) return new("Please read a longer sentence so I can check your voice.");
        // The range measurements and speaker inference use independent buffers.
        var range = Task.Run(() => (Level: Loudness(audio), Hz: Pitch(mono), Tilt: SpectralTilt(mono)));
        float[] embedding;
        try { embedding = _speaker.Compute(stream); }
        finally { range.GetAwaiter().GetResult(); }
        if (embedding is not { Length: > 0 } || !Matches(reference ?? embedding, embedding))
            return new("This sounds different from your saved voice. Speak alone and keep the mic in the same position.");

        double seconds = Math.Min(audio.Length / (double)Rate, speech.Count / 16000d);
        int peaks = 0, last = -6;
        for (int i = 2; i < power.Length - 2; i++)
            if (i - last >= 5 && power[i] > edge && power[i] >= power[i - 1] && power[i] > power[i + 1])
            { peaks++; last = i; }
        var measured = range.Result;
        return new(null, new Measures(audio.Length / (double)Rate, seconds, snr, measured.Level,
            measured.Hz, measured.Tilt, peaks / seconds), embedding);
    }

    public static bool Matches(float[] a, float[] b)
    {
        if (a.Length != b.Length) return false;
        double dot = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { dot += a[i] * b[i]; aa += a[i] * a[i]; bb += b[i] * b[i]; }
        // Provisional same-speaker threshold. Validate across the user's languages and range.
        return aa * bb > 0 && dot / Math.Sqrt(aa * bb) >= .50;
    }

    private static float[] Downsample(float[] audio)
    {
        // Windowed sinc low-pass before 3:1 decimation.
        var kernel = new float[31];
        for (int i = -15; i <= 15; i++)
            kernel[i + 15] = (float)((i == 0 ? .30 : Math.Sin(.30 * Math.PI * i) / (Math.PI * i)) * (.54 + .46 * Math.Cos(Math.PI * i / 15)));
        var output = new float[audio.Length / 3];
        for (int i = 5; i < output.Length - 5; i++)
        {
            float sum = 0;
            for (int k = 0; k < 31; k++) sum += audio[3 * i - 15 + k] * kernel[k];
            output[i] = sum;
        }
        return output;
    }

    // Approximate spectral balance below and above 1 kHz, in dB.
    private static double SpectralTilt(float[] samples)
    {
        double low = 0, high = 0, filtered = 0;
        foreach (float x in samples)
        {
            filtered += .325 * (x - filtered);
            low += filtered * filtered;
            high += (x - filtered) * (x - filtered);
        }
        return 10 * Math.Log10((high + 1e-12) / (low + 1e-12));
    }

    // Normalized correlation over 40 ms windows at 16 kHz.
    public static double Pitch(float[] mono)
    {
        List<double> hz = [];
        Span<double> corr = stackalloc double[270];
        for (int start = 0; start + 640 <= mono.Length; start += 640)
        {
            double e = 0;
            for (int i = 0; i < 360; i++) e += mono[start + i] * mono[start + i];
            if (e < .001) continue;
            double best = 0;
            for (int lag = 29; lag < 270; lag++)
            {
                double xy = 0, yy = 0;
                for (int j = start; j < start + 360; j++)
                {
                    float y = mono[j + lag];
                    xy += mono[j] * y; yy += y * y;
                }
                corr[lag] = xy / Math.Sqrt(e * yy + 1e-20);
                best = Math.Max(best, corr[lag]);
            }
            for (int k = 30; k < 269; k++)
            {
                if (corr[k] < Math.Max(.6, best * .93) || corr[k] <= corr[k - 1] || corr[k] < corr[k + 1]) continue;
                double shift = .5 * (corr[k - 1] - corr[k + 1]) / (corr[k - 1] - 2 * corr[k] + corr[k + 1]);
                hz.Add(16000 / (k + shift));
                break;
            }
        }
        hz.Sort();
        return hz.Count == 0 ? 0 : hz[hz.Count / 2];
    }

    // BS.1770 mono K-weighting at 48 kHz with absolute and relative gating.
    public static double Loudness(float[] samples)
    {
        var blocks = new List<double>();
        double s1 = 0, s2 = 0, h1 = 0, h2 = 0;
        Span<double> sums = stackalloc double[4];
        sums.Clear();
        for (int i = 0; i < samples.Length; i++)
        {
            double x = samples[i], y = 1.53512485958697 * x + s1;
            s1 = -2.69169618940638 * x + 1.69065929318241 * y + s2;
            s2 = 1.19839281085285 * x - .73248077421585 * y;
            double z = y + h1;
            h1 = -2 * y + 1.99004745483398 * z + h2;
            h2 = y - .99007225036621 * z;
            int slot = (i / 4800) % 4;
            if (i % 4800 == 0) sums[slot] = 0;
            sums[slot] += z * z;
            if (i >= 19199 && i % 4800 == 4799)
            {
                double mean = (sums[0] + sums[1] + sums[2] + sums[3]) / 19200;
                if (mean > 1.1725e-7) blocks.Add(mean);
            }
        }
        if (blocks.Count == 0) return -100;
        double gate = blocks.Average() * .1;
        return -.691 + 10 * Math.Log10(blocks.Where(b => b >= gate).Average());
    }

    public void Dispose() { _speaker.Dispose(); _vad.Dispose(); }
}
