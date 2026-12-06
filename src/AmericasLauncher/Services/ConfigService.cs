// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.Json;
using AmericasLauncher.Models;

namespace AmericasLauncher.Services;

public static class Paths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher");

    public static string ConfigFile => Path.Combine(Root, "config.json");
}

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AppConfig Load()
    {
        AppConfig config;
        try
        {
            config = File.Exists(Paths.ConfigFile)
                ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Paths.ConfigFile)) ?? new AppConfig()
                : new AppConfig();
        }
        catch (JsonException)
        {
            config = new AppConfig();
        }

        // Security policy: AutoUpdate is permanently locked OFF.
        config.AutoUpdate = false;
        if (string.IsNullOrWhiteSpace(config.DarnerSourceDir)) config.DarnerSourceDir = @"C:\Darner-HiveQueen";
        if (string.IsNullOrWhiteSpace(config.CnfSourceDir)) config.CnfSourceDir = @"C:\CNF-Larp";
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
