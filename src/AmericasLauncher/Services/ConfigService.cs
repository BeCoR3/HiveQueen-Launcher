// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.Json;
using AmericasLauncher.Models;

namespace AmericasLauncher.Services;

public static class Paths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HiveQueen");

    public static string ConfigFile => Path.Combine(Root, "config.json");

    public static string LegacyAmericasConfigFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher", "config.json");

    public const string OriginRoot = @"C:\GTA 6 ORIGIN";

    /// <summary>
    /// Prefers C:\GTA 6 ORIGIN\&lt;folderName&gt;, gracefully falling back to C:\&lt;folderName&gt;
    /// if the folder has not been moved into C:\GTA 6 ORIGIN yet.
    /// </summary>
    public static string ResolveOriginPath(string folderName)
    {
        var preferred = Path.Combine(OriginRoot, folderName);
        if (Directory.Exists(preferred)) return preferred;
        var legacy = Path.Combine(@"C:\", folderName);
        return Directory.Exists(legacy) ? legacy : preferred;
    }

    /// <summary>
    /// If a configured path still points to C:\&lt;folderName&gt; and that folder was moved to
    /// C:\GTA 6 ORIGIN\&lt;folderName&gt;, returns the moved path.
    /// </summary>
    public static string MigrateLegacyRootPath(string? current, string folderName)
    {
        if (string.IsNullOrWhiteSpace(current)) return ResolveOriginPath(folderName);
        var legacy = Path.Combine(@"C:\", folderName);
        var preferred = Path.Combine(OriginRoot, folderName);
        if (string.Equals(current.TrimEnd('\\'), legacy, StringComparison.OrdinalIgnoreCase) &&
            !Directory.Exists(legacy) && Directory.Exists(preferred))
        {
            return preferred;
        }
        return current;
    }
}

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AppConfig Load()
    {
        AppConfig config;
        var firstRun = !File.Exists(Paths.ConfigFile);
        try
        {
            if (!firstRun)
            {
                config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Paths.ConfigFile)) ?? new AppConfig();
            }
            else
            {
                config = new AppConfig();
                // First run: read-only import of basic game/runner paths from AmericasLauncher if present.
                if (File.Exists(Paths.LegacyAmericasConfigFile))
                {
                    var legacy = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Paths.LegacyAmericasConfigFile));
                    if (legacy != null)
                    {
                        if (!string.IsNullOrWhiteSpace(legacy.GameFolder)) config.GameFolder = legacy.GameFolder;
                        if (!string.IsNullOrWhiteSpace(legacy.GameExe)) config.GameExe = legacy.GameExe;
                        if (!string.IsNullOrWhiteSpace(legacy.NvidiaFolder)) config.NvidiaFolder = legacy.NvidiaFolder;
                        if (!string.IsNullOrWhiteSpace(legacy.Language)) config.Language = legacy.Language;
                        config.UseRecommended = legacy.UseRecommended;
                    }
                }
            }
        }
        catch (JsonException)
        {
            config = new AppConfig();
        }

        // Security policy: AutoUpdate is permanently locked OFF.
        config.AutoUpdate = false;

        config.DarnerSourceDir = Paths.MigrateLegacyRootPath(config.DarnerSourceDir, "Darner-HiveQueen");
        config.CnfSourceDir = Paths.MigrateLegacyRootPath(config.CnfSourceDir, "CNF-Larp");
        var hardenedForkDir = Paths.ResolveOriginPath("HiveQueen-CNF-Fork");
        if ((string.IsNullOrWhiteSpace(config.CnfSourceDir) || !Directory.Exists(config.CnfSourceDir)) &&
            Directory.Exists(hardenedForkDir))
        {
            config.CnfSourceDir = hardenedForkDir;
        }
        config.NvidiaFolder = Paths.MigrateLegacyRootPath(config.NvidiaFolder, "GTA6.Xbox.v1.0.2.1-CYBERLEEK");
        config.GameFolder = Paths.MigrateLegacyRootPath(config.GameFolder, "GTA6.Xbox.v1.0.2.1-CYBERLEEK");

        var legacyExe = @"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK\game_scarlett_master.exe";
        var preferredExe = Path.Combine(Paths.OriginRoot, "GTA6.Xbox.v1.0.2.1-CYBERLEEK", "game_scarlett_master.exe");
        if (string.IsNullOrWhiteSpace(config.GameExe) ||
            (string.Equals(config.GameExe, legacyExe, StringComparison.OrdinalIgnoreCase) && !File.Exists(legacyExe) && File.Exists(preferredExe)))
        {
            var gameDir = Paths.ResolveOriginPath("GTA6.Xbox.v1.0.2.1-CYBERLEEK");
            var candidateExe = Path.Combine(gameDir, "game_scarlett_master.exe");
            if (File.Exists(candidateExe)) config.GameExe = candidateExe;
            else if (string.IsNullOrWhiteSpace(config.GameExe)) config.GameExe = preferredExe;
        }

        if (firstRun) Save(config);
        return config;
    }

    public void Save(AppConfig config)
    {
        config.AutoUpdate = false;
        Directory.CreateDirectory(Paths.Root);
        File.WriteAllText(Paths.ConfigFile, JsonSerializer.Serialize(config, Options));
    }

    public static List<RunnerProfile> LoadProfiles()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "runners.json");
        return JsonSerializer.Deserialize<List<RunnerProfile>>(File.ReadAllText(path)) ?? new();
    }
}
