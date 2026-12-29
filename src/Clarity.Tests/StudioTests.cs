using System.Diagnostics;
using System.Runtime.InteropServices;
using Clarity.Core;
using Clarity.Speech;
using Xunit;
using Xunit.Abstractions;

namespace Clarity.Tests;

public class StudioTests(ITestOutputHelper output)
{
    // Use the installed Windows voices offline. No user's voice is needed or saved for testing.
    private static float[] Speech(int voice, string text)
    {
        dynamic synth = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)!)!;
        dynamic stream = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpMemoryStream", true)!)!;
        dynamic format = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpAudioFormat", true)!)!;
        format.Type = 38; // 48 kHz mono signed PCM16
        stream.Format = format;
        synth.Voice = synth.GetVoices().Item(voice);
        synth.AllowAudioOutputFormatChangesOnNextSet = false;
        synth.AudioOutputStream = stream;
        synth.Speak(text, 0);
        byte[] bytes = stream.GetData();
        var pcm = MemoryMarshal.Cast<byte, short>(bytes);
        var audio = new float[48000 + pcm.Length];
        for (int i = 0; i < pcm.Length; i++) audio[24000 + i] = pcm[i] / 65536f;
        return audio;
    }

    [Fact]
    public void RejectsSilenceNoiseClippingAndCutEdges()
    {
        using var qa = new StudioAnalyzer(new ClarityPaths());
        Assert.False(qa.Check([], null).Accepted);
        Assert.False(qa.Check(new float[96000], null).Accepted);
        var rng = new Random(1);
        float[] sound = Enumerable.Range(0, 96000).Select(_ => rng.NextSingle() * .1f - .05f).ToArray();
        Assert.Contains("noise", qa.Check(sound, null).Problem);
        sound[100] = 1;
        Assert.Contains("distorted", qa.Check(sound, null).Problem);
        Array.Clear(sound, 0, 72000);
        Assert.Contains("cut off", qa.Check(sound, null).Problem);
    }

    [Fact]
    public void GuideCoversAllCombinationsAndRevisitsGaps()
    {
        var takes = new List<Take>();
        for (int i = 0; i < 12; i++)
        {
            var next = StudioGuide.Suggest(takes);
            Assert.DoesNotContain(takes, t => t.Prompt.Language == next.Language && t.Prompt.Voice == next.Voice);
            takes.Add(new Take(i, Guid.NewGuid(), DateTimeOffset.Now, next, new Measures(5, 4, 30, -22, 140, 0, 3)));
        }
        var missing = takes[6].Prompt;
        takes.RemoveAt(6);
        Assert.Equal(missing, StudioGuide.Suggest(takes));
        var goals = StudioGuide.Goals(takes);
        Assert.Equal(44d / 60, goals[0].Value);
        Assert.Equal(0, goals[1].Value);
        Assert.Equal(0, goals[2].Value);
        Assert.Equal(3, goals[3].Value);
    }

    [Theory]
    [InlineData(110)]
    [InlineData(223)]
    [InlineData(420)]
    public void ReferencePitchAndLevel(int hz)
    {
        var tone = Enumerable.Range(0, 16000).Select(i => (float)(.1 * Math.Sin(2 * Math.PI * hz * i / 16000))).ToArray();
        Assert.InRange(StudioAnalyzer.Pitch(tone), hz - 3, hz + 3);
        var level = Enumerable.Range(0, 48000).Select(i => (float)(.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000))).ToArray();
        Assert.InRange(StudioAnalyzer.Loudness(level), -24, -22);
    }

    [Fact]
    public void RealModelsEncryptedLibraryAndTenSecondBenchmark()
    {
        var paths = new ClarityPaths();
        var root = Path.Combine(paths.TempDir, "studio-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var qa = new StudioAnalyzer(paths);
            var prompt = new Reading("English", "Normal", "Our team meets every Monday to discuss the new schedule for the week.");
            var first = Speech(0, prompt.Text);
            var a = qa.Check(first, null);
            Assert.True(a.Accepted, a.Problem);
            var soft = qa.Check(first.Select(x => x * .15f).ToArray(), a.Embedding);
            Assert.True(soft.Accepted, soft.Problem);
            Assert.InRange(a.Levels!.Lufs - soft.Levels!.Lufs, 15.4, 17.5);
            var random = new Random(19);
            var noisy = first.Select(x => x + .12f * (random.NextSingle() - .5f)).ToArray();
            Assert.Contains("noise", qa.Check(noisy, a.Embedding).Problem);
            var other = qa.Check(Speech(1, prompt.Text), a.Embedding);

            var same = qa.Check(Speech(0, "We should check the calendar together before the next meeting."), a.Embedding);
            Assert.True(same.Accepted, same.Problem);
            Assert.Contains("different", other.Problem);
            var session = Guid.NewGuid();
            var testPaths = new ClarityPaths(root);
            long id;
            using (var db = new StudioStore(testPaths))
            {
                db.Save(session, prompt, a, first);
                id = Assert.Single(db.List()).Id;
                Assert.Equal(a.Embedding, db.Enrollment());
                Assert.Throws<InvalidOperationException>(() => db.Save(session, prompt, a, first, 999));
                Assert.Equal(id, Assert.Single(db.List()).Id);
                Assert.Throws<InvalidOperationException>(() => db.Save(session, prompt, other, first, id));
            }
            var raw = File.ReadAllBytes(Directory.GetFiles(testPaths.UserDataDir, "*.db", SearchOption.AllDirectories).Single());
            using var reopened = new StudioStore(testPaths);
            var pcm = reopened.Playback(id);
            Assert.Equal(first.Length * 2, pcm.Length);
            var restored = MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
            for (int i = 0; i < first.Length; i++) Assert.Equal((short)Math.Round(first[i] * 32767), restored[i]);
            Assert.Equal(-1, raw.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(prompt.Text)));
            Assert.Equal(-1, raw.AsSpan().IndexOf(MemoryMarshal.AsBytes(a.Embedding.AsSpan())));
            Assert.Equal(-1, raw.AsSpan().IndexOf(pcm.AsSpan(90000, 1024)));
            var clip = new float[480000];
            first.CopyTo(clip, 0);
            first.AsSpan(24000, Math.Min(first.Length - 48000, clip.Length - first.Length - 24000)).CopyTo(clip.AsSpan(first.Length));
            for (int i = 0; i < 3; i++)
            {
                var sw = Stopwatch.StartNew();
                var b = qa.Check(clip, reopened.Enrollment());
                Assert.True(b.Accepted, b.Problem);
                double analyzed = sw.Elapsed.TotalMilliseconds;
                reopened.Save(session, prompt, b, clip, id);
                double saved = sw.Elapsed.TotalMilliseconds;
                id = Assert.Single(reopened.List()).Id;
                output.WriteLine($"10s clip, QA {analyzed:F1} ms, save {saved - analyzed:F1} ms, total incl. reload: {sw.Elapsed.TotalMilliseconds:F1} ms");
            }
            reopened.Delete(id);
            Assert.Empty(reopened.List());
            Assert.Null(reopened.Enrollment());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
