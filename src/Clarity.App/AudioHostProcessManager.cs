using System.Diagnostics;
using System.IO;
using Clarity.Audio;
using Clarity.Core;

namespace Clarity.App;

/// <summary>
/// Locates and ensures the standalone Clarity.AudioHost process is running.
/// </summary>
public static class AudioHostProcessManager
{
    public static async Task<bool> EnsureRunningAsync(AudioHostClient client, ClarityPaths paths, CancellationToken ct = default)
    {
        AudioHostResponse ping = await client.GetStatusAsync(ct);
        if (ping.Ok)
        {
            return true;
        }

        string? hostExe = FindAudioHostExecutable(paths);
        if (hostExe is null)
        {
            return false;
        }

        var psi = new ProcessStartInfo
        {
            FileName = hostExe,
            WorkingDirectory = Path.GetDirectoryName(hostExe) ?? paths.ProjectRoot,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.Environment["CLARITY_ROOT"] = paths.ProjectRoot;
        string portableDotnet = Path.Combine(paths.ProjectRoot, "tools", "dotnet");
        if (Directory.Exists(portableDotnet))
        {
            psi.Environment["DOTNET_ROOT"] = portableDotnet;
            psi.Environment["DOTNET_ROOT_X64"] = portableDotnet;
        }

        Process.Start(psi);

        // Wait up to 4 seconds for Named Pipe server readiness
        for (int attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(200, ct);
            AudioHostResponse check = await client.GetStatusAsync(ct);
            if (check.Ok)
            {
                return true;
            }
        }

        return false;
    }

    public static string? FindAudioHostExecutable(ClarityPaths paths)
    {
        string baseDir = AppContext.BaseDirectory;
        string sibling = Path.Combine(baseDir, "Clarity.AudioHost.exe");
        if (File.Exists(sibling))
        {
            return sibling;
        }

        // Standard multi-project build output layout (Debug or Release)
        string[] candidates =
        [
            Path.Combine(paths.ProjectRoot, "src", "Clarity.AudioHost", "bin", "Debug", "net10.0-windows", "Clarity.AudioHost.exe"),
            Path.Combine(paths.ProjectRoot, "src", "Clarity.AudioHost", "bin", "Release", "net10.0-windows", "Clarity.AudioHost.exe")
        ];

        foreach (string c in candidates)
        {
            if (File.Exists(c))
            {
                return c;
            }
        }

        return null;
    }
}
