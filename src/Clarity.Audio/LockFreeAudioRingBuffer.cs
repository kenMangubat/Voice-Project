namespace Clarity.Audio;

/// <summary>
/// Single-producer, single-consumer lock-free ring buffer for real-time audio floats.
/// Zero heap allocations after construction.
/// </summary>
public sealed class LockFreeAudioRingBuffer
{
    private readonly float[] _buffer;
    private readonly int _mask;
    private long _writePos;
    private long _readPos;
    private long _overruns;
    private long _underruns;

    public int Capacity => _buffer.Length;
    public long Overruns => Volatile.Read(ref _overruns);
    public long Underruns => Volatile.Read(ref _underruns);

    public LockFreeAudioRingBuffer(int minCapacitySamples)
    {
        if (minCapacitySamples <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minCapacitySamples));
        }

        int size = 1;
        while (size < minCapacitySamples)
        {
            size <<= 1;
        }

        _buffer = new float[size];
        _mask = size - 1;
    }

    public int AvailableToRead
    {
        get
        {
            long w = Volatile.Read(ref _writePos);
            long r = Volatile.Read(ref _readPos);
            long diff = w - r;
            return diff <= 0 ? 0 : (int)Math.Min(diff, _buffer.Length);
        }
    }

    public int AvailableToWrite => _buffer.Length - AvailableToRead;

    public void Clear()
    {
        long w = Volatile.Read(ref _writePos);
        Volatile.Write(ref _readPos, w);
    }

    public void ResetCounters()
    {
        Volatile.Write(ref _overruns, 0);
        Volatile.Write(ref _underruns, 0);
    }

    /// <summary>
    /// Writes samples. If buffer is full, drops oldest space / records overrun instead of blocking.
    /// </summary>
    public int Write(ReadOnlySpan<float> source)
    {
        long w = Volatile.Read(ref _writePos);
        long r = Volatile.Read(ref _readPos);
        int free = _buffer.Length - (int)(w - r);

        if (free < source.Length)
        {
            Interlocked.Increment(ref _overruns);
            if (free <= 0)
            {
                return 0;
            }
            source = source[..free];
        }

        int count = source.Length;
        int start = (int)(w & _mask);
        int firstPart = Math.Min(count, _buffer.Length - start);
        source[..firstPart].CopyTo(_buffer.AsSpan(start, firstPart));

        int remaining = count - firstPart;
        if (remaining > 0)
        {
            source.Slice(firstPart, remaining).CopyTo(_buffer.AsSpan(0, remaining));
        }

        Volatile.Write(ref _writePos, w + count);
        return count;
    }

    /// <summary>
    /// Reads up to destination.Length samples. Pads remainder with silence and increments Underruns if insufficient data.
    /// </summary>
    public int Read(Span<float> destination, bool padSilenceOnUnderrun = true)
    {
        long w = Volatile.Read(ref _writePos);
        long r = Volatile.Read(ref _readPos);
        int available = (int)(w - r);

        if (available < destination.Length)
        {
            Interlocked.Increment(ref _underruns);
            if (available <= 0)
            {
                if (padSilenceOnUnderrun)
                {
                    destination.Clear();
                }
                return 0;
            }
        }

        int count = Math.Min(destination.Length, available);
        int start = (int)(r & _mask);
        int firstPart = Math.Min(count, _buffer.Length - start);
        _buffer.AsSpan(start, firstPart).CopyTo(destination[..firstPart]);

        int remaining = count - firstPart;
        if (remaining > 0)
        {
            _buffer.AsSpan(0, remaining).CopyTo(destination.Slice(firstPart, remaining));
        }

        if (count < destination.Length && padSilenceOnUnderrun)
        {
            destination[count..].Clear();
        }

        Volatile.Write(ref _readPos, r + count);
        return count;
    }
}
