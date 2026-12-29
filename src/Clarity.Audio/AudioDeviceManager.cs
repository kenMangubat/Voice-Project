using Clarity.Core;
using NAudio.CoreAudioApi;

namespace Clarity.Audio;

public static class AudioDeviceManager
{
    public static IReadOnlyList<AudioDeviceInfo> ListInputDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = TryGetDefaultId(enumerator, DataFlow.Capture);
        var list = new List<AudioDeviceInfo>();

        foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (dev)
            {
                string name = dev.FriendlyName;
                list.Add(new AudioDeviceInfo(
                    dev.ID,
                    name,
                    string.Equals(dev.ID, defaultId, StringComparison.OrdinalIgnoreCase),
                    IsVirtualCableName(name)));
            }
        }

        return list;
    }

    public static IReadOnlyList<AudioDeviceInfo> ListOutputDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = TryGetDefaultId(enumerator, DataFlow.Render);
        var list = new List<AudioDeviceInfo>();

        foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (dev)
            {
                string name = dev.FriendlyName;
                list.Add(new AudioDeviceInfo(
                    dev.ID,
                    name,
                    string.Equals(dev.ID, defaultId, StringComparison.OrdinalIgnoreCase),
                    IsVirtualCableName(name)));
            }
        }

        return list;
    }

    public static MMDevice? ResolveInputDevice(MMDeviceEnumerator enumerator, string? deviceId)
    {
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            try
            {
                MMDevice saved = enumerator.GetDevice(deviceId);
                if (saved.State == DeviceState.Active && !IsVirtualCableName(saved.FriendlyName))
                {
                    return saved;
                }
                saved.Dispose();
            }
            catch
            {
                // Fallback below
            }
        }

        // Prefer system default microphone unless it is VB-CABLE itself (avoid feedback loop)
        try
        {
            MMDevice def = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            if (!IsVirtualCableName(def.FriendlyName))
            {
                return def;
            }
            def.Dispose();
        }
        catch
        {
            // Continue searching
        }

        foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            if (!IsVirtualCableName(dev.FriendlyName))
            {
                return dev;
            }
            dev.Dispose();
        }

        return null;
    }

    public static MMDevice? ResolveVirtualCableOutput(MMDeviceEnumerator enumerator, string? deviceId)
    {
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            try
            {
                MMDevice saved = enumerator.GetDevice(deviceId);
                if (saved.State == DeviceState.Active)
                {
                    return saved;
                }
                saved.Dispose();
            }
            catch
            {
                // Fallback below
            }
        }

        MMDevice? fallback16ch = null;
        foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            // Strongly prefer standard 2-channel "CABLE Input" over "CABLE In 16ch"
            if (dev.FriendlyName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
            {
                fallback16ch?.Dispose();
                return dev;
            }

            if (fallback16ch is null && IsVirtualCableRenderName(dev.FriendlyName))
            {
                fallback16ch = dev;
            }
            else
            {
                dev.Dispose();
            }
        }

        return fallback16ch;
    }

    public static MMDevice? FindVirtualCableCapture(MMDeviceEnumerator enumerator)
    {
        foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            if (IsVirtualCableCaptureName(dev.FriendlyName))
            {
                return dev;
            }
            dev.Dispose();
        }

        return null;
    }

    public static bool IsVirtualCableName(string name) =>
        name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Clarity Microphone", StringComparison.OrdinalIgnoreCase);

    public static bool IsVirtualCableRenderName(string name) =>
        name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase);

    public static bool IsVirtualCableCaptureName(string name) =>
        name.Contains("Clarity Microphone", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase);

    private static string? TryGetDefaultId(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try
        {
            using MMDevice d = enumerator.GetDefaultAudioEndpoint(flow, Role.Communications);
            return d.ID;
        }
        catch
        {
            try
            {
                using MMDevice d = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                return d.ID;
            }
            catch
            {
                return null;
            }
        }
    }
}
