namespace Clarity.Core;

/// <summary>
/// Resolves all Clarity storage paths strictly inside the project root folder.
/// Never reads or writes to %APPDATA% or %LOCALAPPDATA%.
/// </summary>
public sealed class ClarityPaths
{
    public string ProjectRoot { get; }
    public string ModelsBaseDir => Path.Combine(ProjectRoot, "models", "base");
    public string DeepFilterDllPath => Path.Combine(ModelsBaseDir, "deepfilternet3", "deep_filter_ladspa-0.5.6-x86_64-pc-windows-msvc.dll");
    public string UserDataDir => Path.Combine(ProjectRoot, "user-data");
    public string SettingsPath => Path.Combine(UserDataDir, "settings.json");
    public string LogsDir => Path.Combine(UserDataDir, "logs");
    public string TempDir => Path.Combine(ProjectRoot, ".tmp");

    public ClarityPaths(string? explicitRoot = null)
    {
        ProjectRoot = ResolveProjectRoot(explicitRoot);
    }

    public void EnsureUserDirectories()
    {
        Directory.CreateDirectory(UserDataDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(TempDir);
    }

    public static string ResolveProjectRoot(string? explicitRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            return Path.GetFullPath(explicitRoot);
        }

        string? envRoot = Environment.GetEnvironmentVariable("CLARITY_ROOT");
        if (!string.IsNullOrWhiteSpace(envRoot) && Directory.Exists(envRoot))
        {
            return Path.GetFullPath(envRoot);
        }

        // Walk upward from current binary location to find ARCHITECTURE.md or src/Clarity.sln
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "ARCHITECTURE.md")) ||
                Directory.Exists(Path.Combine(dir, "models", "base")))
            {
                return Path.GetFullPath(dir);
            }

            DirectoryInfo? parent = Directory.GetParent(dir);
            dir = parent?.FullName;
        }

        // Fallback to current working directory
        return Path.GetFullPath(Directory.GetCurrentDirectory());
    }
}
