using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using Clarity.Core;

namespace Clarity.Audio;

/// <summary>
/// Lock-free shared-memory circular PCM buffer written by Clarity.AudioHost
/// and readable by Clarity.App (for Week 2 Training Studio, Week 3 Practice, and Week 4 analysis).
/// Zero allocations on the write path.
/// </summary>
public sealed unsafe class SharedMemoryAudioTap : IDisposable
{
    private const int HeaderBytes = 32;
    private const int Magic = 0x434C5231; // "CLR1"
    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _accessor;
    private readonly byte* _basePtr;
    private readonly int _capacitySamples;
    private long _writeCursor;
    private bool _disposed;

    public int CapacitySamples => _capacitySamples;
    public int SampleRate => AudioHostIpcConstants.SampleRate;

    public SharedMemoryAudioTap(string mapName = AudioHostIpcConstants.SharedAudioBufferName, int durationSeconds = 4)
    {
        _capacitySamples = AudioHostIpcConstants.SampleRate * Math.Clamp(durationSeconds, 1, 16);
        long totalBytes = HeaderBytes + ((long)_capacitySamples * sizeof(float));

        _mmf = MemoryMappedFile.CreateOrOpen(mapName, totalBytes, MemoryMappedFileAccess.ReadWrite);
        _accessor = _mmf.CreateViewAccessor(0, totalBytes, MemoryMappedFileAccess.ReadWrite);

        byte* ptr = null;
        _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
        _basePtr = ptr;

        // Write header metadata
        *(int*)(_basePtr + 0) = Magic;
        *(int*)(_basePtr + 4) = SampleRate;
        *(int*)(_basePtr + 8) = _capacitySamples;
        Volatile.Write(ref *(long*)(_basePtr + 16), 0);
    }

    public void WriteSamples(ReadOnlySpan<float> samples)
    {
        if (_disposed || samples.IsEmpty)
        {
            return;
        }

        float* ring = (float*)(_basePtr + HeaderBytes);
        long cursor = _writeCursor;
        int remaining = samples.Length;
        int srcOffset = 0;

        while (remaining > 0)
        {
            int idx = (int)(cursor % _capacitySamples);
            int chunk = Math.Min(remaining, _capacitySamples - idx);
            fixed (float* src = &MemoryMarshal.GetReference(samples))
            {
                Buffer.MemoryCopy(
                    src + srcOffset,
                    ring + idx,
                    (long)chunk * sizeof(float),
                    (long)chunk * sizeof(float));
            }

            cursor += chunk;
            srcOffset += chunk;
            remaining -= chunk;
        }

        _writeCursor = cursor;
        Volatile.Write(ref *(long*)(_basePtr + 16), cursor);
    }

    public long ReadLatest(Span<float> destination, ref long lastReadCursor)
    {
        if (_disposed || destination.IsEmpty)
        {
            return 0;
        }

        long writeCursor = Volatile.Read(ref *(long*)(_basePtr + 16));
        if (lastReadCursor <= 0 || writeCursor - lastReadCursor > _capacitySamples)
        {
            lastReadCursor = Math.Max(0, writeCursor - destination.Length);
        }

        long available = writeCursor - lastReadCursor;
        int toRead = (int)Math.Min(available, destination.Length);
        if (toRead <= 0)
        {
            return 0;
        }

        float* ring = (float*)(_basePtr + HeaderBytes);
        int copied = 0;
        long cursor = lastReadCursor;
        while (copied < toRead)
        {
            int idx = (int)(cursor % _capacitySamples);
            int chunk = Math.Min(toRead - copied, _capacitySamples - idx);
            new ReadOnlySpan<float>(ring + idx, chunk).CopyTo(destination.Slice(copied, chunk));
            cursor += chunk;
            copied += chunk;
        }

        lastReadCursor = cursor;
        return copied;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _accessor.SafeMemoryMappedViewHandle.ReleasePointer();
        _accessor.Dispose();
        _mmf.Dispose();
    }
}
