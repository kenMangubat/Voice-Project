using Clarity.Audio;
using Clarity.AudioHost;
using Clarity.Core;
using Xunit;

namespace Clarity.Tests;

public sealed class PrivacyAndIpcTests
{
    [Fact]
    public void SettingsStore_StaysInsideProjectFolder_AndEnforcesLiveRepairOffOnLoad()
    {
        var paths = new ClarityPaths();
        string tempRoot = Path.Combine(paths.TempDir, $"test-root-{Guid.NewGuid():N}");
        try
        {
            var testPaths = new ClarityPaths(tempRoot);
            var store = new SettingsStore(testPaths);

            Assert.StartsWith(Path.GetFullPath(paths.ProjectRoot), testPaths.SettingsPath, StringComparison.OrdinalIgnoreCase);

            // Attempt to save with LiveRepairEnabled = true -> must NOT persist as true
            store.Save(new CleanDspSettings { LiveRepairEnabled = true, PresenceBoostDb = 3.5f });
            CleanDspSettings loaded = store.Load();
            Assert.False(loaded.LiveRepairEnabled);
            Assert.Equal(3.5f, loaded.PresenceBoostDb);

            // Simulate manually tampering settings.json to set liveRepairEnabled = true -> Load MUST override to false
            string tampered = File.ReadAllText(testPaths.SettingsPath).Replace("false", "true");
            File.WriteAllText(testPaths.SettingsPath, tampered);
            CleanDspSettings reloaded = store.Load();
            Assert.False(reloaded.LiveRepairEnabled);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void FolderIsolation_NoClarityDataWrittenToAppData()
    {
        var paths = new ClarityPaths();
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        Assert.False(Directory.Exists(Path.Combine(appData, "Clarity")), "Clarity must not create a folder in %APPDATA%.");
        Assert.False(Directory.Exists(Path.Combine(localAppData, "Clarity")), "Clarity must not create a folder in %LOCALAPPDATA%.");

        string? nugetPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (!string.IsNullOrWhiteSpace(nugetPackages))
        {
            Assert.StartsWith(Path.GetFullPath(paths.ProjectRoot), Path.GetFullPath(nugetPackages), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AudioHostIpc_NamedPipe_HandlesStatusBypassSettingsAndShutdown()
    {
        var paths = new ClarityPaths();
        string tempRoot = Path.Combine(paths.TempDir, $"ipc-test-{Guid.NewGuid():N}");
        string pipeName = $"Clarity.Test.Pipe.{Guid.NewGuid():N}";

        try
        {
            var testPaths = new ClarityPaths(tempRoot);
            var store = new SettingsStore(testPaths);
            using var engine = new RealtimeAudioEngine(testPaths, store.Load());
            using var server = new AudioHostServer(testPaths, store, engine, pipeName);

            Task serverTask = server.RunAsync();
            var client = new AudioHostClient(pipeName);

            // 1. GetStatus
            AudioHostResponse status = await client.GetStatusAsync();
            Assert.True(status.Ok, status.Error);
            Assert.NotNull(status.Telemetry);
            Assert.False(status.Telemetry!.IsLiveRepairEnabled);
            Assert.False(status.Telemetry.IsBypassed);

            // 2. Toggle Bypass ON & OFF
            AudioHostResponse bypassOn = await client.SetBypassAsync(true);
            Assert.True(bypassOn.Ok, bypassOn.Error);
            Assert.True(bypassOn.Telemetry!.IsBypassed);

            AudioHostResponse bypassOff = await client.SetBypassAsync(false);
            Assert.True(bypassOff.Ok, bypassOff.Error);
            Assert.False(bypassOff.Telemetry!.IsBypassed);

            // 3. UpdateSettings enforces LiveRepairEnabled = false
            AudioHostResponse updated = await client.UpdateSettingsAsync(new CleanDspSettings
            {
                LiveRepairEnabled = true,
                DenoiseAttenuationLimitDb = 30f
            });
            Assert.True(updated.Ok, updated.Error);
            Assert.False(updated.Settings!.LiveRepairEnabled);
            Assert.Equal(30f, updated.Settings.DenoiseAttenuationLimitDb);

            // 4. Clean Shutdown
            AudioHostResponse shutdown = await client.ShutdownAsync();
            Assert.True(shutdown.Ok, shutdown.Error);
            await serverTask.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
