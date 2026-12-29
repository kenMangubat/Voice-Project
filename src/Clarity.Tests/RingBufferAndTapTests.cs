using Clarity.Audio;
using Xunit;

namespace Clarity.Tests;

public sealed class RingBufferAndTapTests
{
    [Fact]
    public void RingBuffer_Wraparound_PreservesExactSamples()
    {
        var ring = new LockFreeAudioRingBuffer(512);
        float[] writeBuf = new float[300];
        float[] readBuf = new float[300];

        // 20 iterations force multiple full wraparounds across the 512-sample boundary
        for (int iter = 0; iter < 20; iter++)
        {
            for (int i = 0; i < writeBuf.Length; i++)
            {
                writeBuf[i] = (iter * 1000) + i;
            }

            int written = ring.Write(writeBuf);
            Assert.Equal(300, written);

            int read = ring.Read(readBuf);
            Assert.Equal(300, read);

            for (int i = 0; i < readBuf.Length; i++)
            {
                Assert.Equal(writeBuf[i], readBuf[i]);
            }
        }

        Assert.Equal(0, ring.Overruns);
        Assert.Equal(0, ring.Underruns);
    }

    [Fact]
    public void RingBuffer_OverrunAndUnderrun_AreCountedWithoutBlocking()
    {
        var ring = new LockFreeAudioRingBuffer(256);
        float[] chunk = new float[200];
        Array.Fill(chunk, 0.5f);

        Assert.Equal(200, ring.Write(chunk));
        int secondWrite = ring.Write(chunk); // Only 56 free
        Assert.Equal(56, secondWrite);
        Assert.Equal(1, ring.Overruns);

        float[] outBuf = new float[300];
        int read = ring.Read(outBuf, padSilenceOnUnderrun: true);
        Assert.Equal(256, read);
        Assert.Equal(1, ring.Underruns);

        // Remainder must be padded with silence (0f)
        for (int i = 256; i < 300; i++)
        {
            Assert.Equal(0f, outBuf[i]);
        }
    }

    [Fact]
    public void RingBuffer_ReadWrite_AllocatesZeroBytes()
    {
        var ring = new LockFreeAudioRingBuffer(2048);
        float[] src = new float[480];
        float[] dst = new float[480];

        // Warm up JIT
        ring.Write(src);
        ring.Read(dst);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            ring.Write(src);
            ring.Read(dst);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void SharedMemoryAudioTap_RoundTripsPcmSamples()
    {
        string uniqueMap = $"Clarity.Test.PcmTap.{Guid.NewGuid():N}";
        using var tap = new SharedMemoryAudioTap(uniqueMap, durationSeconds: 1);

        float[] input = new float[480];
        for (int i = 0; i < input.Length; i++)
        {
            input[i] = MathF.Sin(2f * MathF.PI * 440f * i / 48000f);
        }

        tap.WriteSamples(input);

        float[] readOut = new float[480];
        long cursor = 0;
        long count = tap.ReadLatest(readOut, ref cursor);

        Assert.Equal(480, count);
        for (int i = 0; i < 480; i++)
        {
            Assert.Equal(input[i], readOut[i], precision: 5);
        }
    }

    [Fact]
    public void RingBufferWaveProvider_48kTo44100_HasZeroUnderrunsAndZeroDriftOverFiveSeconds()
    {
        var ring = new LockFreeAudioRingBuffer(16384);
        var outFmt = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        var provider = new RealtimeAudioEngine.RingBufferWaveProvider(ring, 48000, outFmt);

        // Pre-load 30 ms (3 x 480 samples) then stream 5 seconds (500 x 10 ms ticks)
        float[] src480 = new float[480];
        byte[] dst441Stereo = new byte[441 * 2 * sizeof(float)];
        int sampleIndex = 0;

        void PushFrame()
        {
            for (int i = 0; i < 480; i++)
            {
                src480[i] = MathF.Sin(2f * MathF.PI * 440f * sampleIndex++ / 48000f);
            }
            ring.Write(src480);
        }

        PushFrame();
        PushFrame();
        PushFrame();

        for (int tick = 0; tick < 500; tick++)
        {
            PushFrame();
            int bytes = provider.Read(dst441Stereo);
            Assert.Equal(dst441Stereo.Length, bytes);
        }

        Assert.Equal(0, ring.Underruns);
        Assert.Equal(0, ring.Overruns);
    }
}
