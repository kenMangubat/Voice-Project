using System.Runtime.InteropServices;

namespace Clarity.Audio;

/// <summary>
/// Registers the audio processing thread with Windows MMCSS ("Pro Audio")
/// so Windows schedules it ahead of background browser/UI threads.
/// </summary>
public sealed class MmcssThreadScope : IDisposable
{
    private IntPtr _handle;

    [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr AvSetMmThreadCharacteristicsW(string taskName, out uint taskIndex);

    [DllImport("avrt.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr avrtHandle);

    public bool IsElevated => _handle != IntPtr.Zero;

    public MmcssThreadScope(string taskName = "Pro Audio")
    {
        try
        {
            _handle = AvSetMmThreadCharacteristicsW(taskName, out _);
        }
        catch
        {
            _handle = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            try
            {
                AvRevertMmThreadCharacteristics(_handle);
            }
            catch
            {
                // Ignore revert errors on thread exit
            }
            _handle = IntPtr.Zero;
        }
    }
}
