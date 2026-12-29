using System.Text.Json;

namespace Clarity.Core;

/// <summary>
/// Saves and loads Clarity settings strictly inside user-data/settings.json.
/// Always enforces LiveRepairEnabled = false on load.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ClarityPaths _paths;

    public SettingsStore(ClarityPaths paths)
    {
        _paths = paths;
    }

    public CleanDspSettings Load()
    {
        try
        {
            if (!File.Exists(_paths.SettingsPath))
            {
                return new CleanDspSettings { LiveRepairEnabled = false };
            }

            string json = File.ReadAllText(_paths.SettingsPath);
            CleanDspSettings? loaded = JsonSerializer.Deserialize<CleanDspSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new CleanDspSettings { LiveRepairEnabled = false };
            }

            // Safety invariant: Experimental Live Repair is NEVER enabled automatically at startup.
            return loaded.Sanitized() with { LiveRepairEnabled = false };
        }
        catch
        {
            return new CleanDspSettings { LiveRepairEnabled = false };
        }
    }

    public void Save(CleanDspSettings settings)
    {
        _paths.EnsureUserDirectories();

        // Never persist LiveRepairEnabled = true to disk.
        CleanDspSettings safe = settings.Sanitized() with { LiveRepairEnabled = false };
        string json = JsonSerializer.Serialize(safe, JsonOptions);
        string tmpPath = Path.Combine(_paths.TempDir, $"settings.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, _paths.SettingsPath, overwrite: true);
    }
}
