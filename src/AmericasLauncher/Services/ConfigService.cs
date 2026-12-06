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
        if (string.IsNullOrWhiteSpace(config.DarnerSourceDir)) config.DarnerSourceDir = @"C:\Darner-HiveQueen";
        if (string.IsNullOrWhiteSpace(config.CnfSourceDir)) config.CnfSourceDir = @"C:\CNF-Larp";
        if (string.IsNullOrWhiteSpace(config.NvidiaFolder) && Directory.Exists(@"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK"))
            config.NvidiaFolder = @"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK";
        if (string.IsNullOrWhiteSpace(config.GameFolder) && Directory.Exists(@"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK"))
            config.GameFolder = @"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK";
        if (string.IsNullOrWhiteSpace(config.GameExe) && File.Exists(@"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK\game_scarlett_master.exe"))
            config.GameExe = @"C:\GTA6.Xbox.v1.0.2.1-CYBERLEEK\game_scarlett_master.exe";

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
