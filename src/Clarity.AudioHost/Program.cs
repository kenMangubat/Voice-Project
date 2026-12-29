using System.Text.Json;
using Clarity.Audio;
using Clarity.Core;

namespace Clarity.AudioHost;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string pipeName = AudioHostIpcConstants.ControlPipeName;
        bool autoStart = true;
        bool cliMeasureLatency = false;
        bool cliListDevices = false;
        bool cliQueryStatus = false;
        bool cliShutdown = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--pipe" when i + 1 < args.Length:
                    pipeName = args[++i];
                    break;
                case "--no-autostart":
                    autoStart = false;
                    break;
                case "--measure-latency":
                    cliMeasureLatency = true;
                    break;
                case "--list-devices":
                    cliListDevices = true;
                    break;
                case "--query-status":
                    cliQueryStatus = true;
                    break;
                case "--shutdown":
                    cliShutdown = true;
                    break;
            }
        }

        if (cliQueryStatus || cliShutdown)
        {
            var client = new AudioHostClient(pipeName);
            AudioHostResponse resp = cliShutdown
                ? await client.ShutdownAsync()
                : await client.GetStatusAsync();
            Console.WriteLine(JsonSerializer.Serialize(resp, new JsonSerializerOptions { WriteIndented = true }));
            return resp.Ok ? 0 : 1;
        }

        var paths = new ClarityPaths();
        paths.EnsureUserDirectories();
        var settingsStore = new SettingsStore(paths);
        CleanDspSettings settings = settingsStore.Load();

        if (cliListDevices)
        {
            Console.WriteLine("=== Input Devices (Capture) ===");
            foreach (AudioDeviceInfo d in AudioDeviceManager.ListInputDevices())
            {
                Console.WriteLine($"  [{(d.IsDefault ? "DEFAULT" : "       ")}]{(d.IsVirtualCable ? " [VB-CABLE]" : "")} {d.Name}");
            }

            Console.WriteLine("=== Output Devices (Render) ===");
            foreach (AudioDeviceInfo d in AudioDeviceManager.ListOutputDevices())
            {
                Console.WriteLine($"  [{(d.IsDefault ? "DEFAULT" : "       ")}]{(d.IsVirtualCable ? " [VB-CABLE]" : "")} {d.Name}");
            }

            return 0;
        }

        if (cliMeasureLatency)
        {
            LatencyMeasurementResult result = LatencyMeasurer.MeasureEndToEndWithVbCable(paths, settings);
            Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            return result.Success ? 0 : 1;
        }

        // Single-instance mutex per pipe name so Clarity.App never launches duplicate AudioHosts
        using var mutex = new Mutex(initiallyOwned: true, name: $"Local\\{pipeName}.Mutex", out bool createdNew);
        if (!createdNew)
        {
            Console.WriteLine($"[AudioHost] Another instance is already serving '{pipeName}'. Exiting cleanly.");
            return 0;
        }

        using var engine = new RealtimeAudioEngine(paths, settings);
        using var server = new AudioHostServer(paths, settingsStore, engine, pipeName);

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        if (autoStart)
        {
            try
            {
                engine.Start();
                Console.WriteLine($"[AudioHost] Started: {engine.GetTelemetry().StatusMessage}");
            }
            catch (Exception ex)
            {
                // Keep AudioHost running so Clarity.App can display the error and let user pick devices
                Console.Error.WriteLine($"[AudioHost] Autostart deferred: {ex.Message}");
            }
        }

        Console.WriteLine($"[AudioHost] Serving control pipe '{pipeName}'...");
        await server.RunAsync(cts.Token);
        engine.Stop();
        Console.WriteLine("[AudioHost] Shutdown complete.");
        return 0;
    }
}
