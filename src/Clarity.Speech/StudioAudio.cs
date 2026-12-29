using System.Runtime.InteropServices;
using Clarity.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Clarity.Speech;

// Separate shared-mode capture keeps the training signal independent of the call filters.
#pragma warning disable CS0618
public sealed class StudioRecorder : IDisposable
{
    private readonly MMDevice _device;
    private readonly WasapiCapture _capture;
    private readonly float[] _samples = new float[48000 * 30];
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;
    private volatile float _peak;
    public float Peak => _peak;
    public double Seconds => Volatile.Read(ref _count) / 48000d;
    public bool Ended => _ended.Task.IsCompleted;

    public StudioRecorder(string id)
    {
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDevice(id);
        try
        {
            if (_device.State != DeviceState.Active || AudioDeviceManager.IsVirtualCableName(_device.FriendlyName))
                throw new InvalidOperationException("Choose a connected physical mic.");
            _capture = new WasapiCapture(_device, true, 40) { WaveFormat = new WaveFormat(48000, 16, 1) };
            _capture.DataAvailable += Data;
            _capture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null) _ended.TrySetException(e.Exception);
                else _ended.TrySetResult();
            };
            _capture.StartRecording();
        }
        catch { _capture?.Dispose(); _device.Dispose(); throw; }
    }

    private void Data(object? sender, WaveInEventArgs e)
    {
        var samples = MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, e.BytesRecorded));
        int pos = _count;
        float peak = 0;
        foreach (short value in samples)
        {
            if (pos == _samples.Length) break;
            float x = value / 32768f;
            _samples[pos++] = x;
            peak = Math.Max(peak, Math.Abs(x));
        }
        _peak = peak;
        Volatile.Write(ref _count, pos);
    }

    public async Task<float[]> FinishAsync()
    {
        _capture.StopRecording();
        await _ended.Task.WaitAsync(TimeSpan.FromSeconds(3));
        return _samples[.._count];
    }

    public void Dispose()
    {
        _capture.DataAvailable -= Data;
        _capture.Dispose();
        _device.Dispose();
        Array.Clear(_samples);
    }
}

public static class StudioPlayer
{
    public static async Task PlayAsync(byte[] pcm, CancellationToken token)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var output = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (AudioDeviceManager.IsVirtualCableName(output.FriendlyName))
                throw new InvalidOperationException("Choose headphones or speakers in Windows first.");
            using var data = new RawSourceWaveStream(new MemoryStream(pcm, false), new WaveFormat(48000, 16, 1));
            using var player = new WasapiOut(output, AudioClientShareMode.Shared, true, 80);
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            player.PlaybackStopped += (_, e) =>
            {
                if (e.Exception != null) done.TrySetException(e.Exception);
                else done.TrySetResult();
            };
            player.Init(data);
            token.ThrowIfCancellationRequested();
            player.Play();
            using var stop = token.Register(player.Stop);
            await done.Task.WaitAsync(TimeSpan.FromSeconds(35));
        }
        finally { Array.Clear(pcm); }
    }
}
#pragma warning restore CS0618
