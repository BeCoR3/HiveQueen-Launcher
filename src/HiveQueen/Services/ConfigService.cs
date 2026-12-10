// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.Json;
using HiveQueen.Models;

namespace HiveQueen.Services;

public static class Paths
{
    public static readonly string LocalAppData =
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static readonly string Root = Path.Combine(LocalAppData, "HiveQueen");

    public static string ConfigFile => Path.Combine(Root, "config.json");

    public const string OriginRoot = @"C:\GTA 6 ORIGIN";

    /// <summary>Default official Git URL for HiveQueen-Larp (BeCoR3 hardened fork).</summary>
    public const string DefaultHiveQueenLarpGitUrl = "https://github.com/BeCoR3/HiveQueen-Larp.git";

    /// <summary>Slug identifier for the featured HiveQueen-Larp port.</summary>
    public const string HiveQueenLarpSlug = "hivequeen-larp";

    /// <summary>
    /// Isolated install/runtime directory for HiveQueen-Larp (%LOCALAPPDATA%\HiveQueen-Larp).
    /// Strictly separate from upstream larpcity/larp (%LOCALAPPDATA%\HiveQueen\Ports\larp-original).
    /// </summary>
    public static readonly string HiveQueenLarpDir = Path.Combine(LocalAppData, "HiveQueen-Larp");

    /// <summary>Full path to the compiled HiveQueen-Larp executable.</summary>
    public static string HiveQueenLarpExe => Path.Combine(HiveQueenLarpDir, "larp.exe");

    /// <summary>Root directory for all isolated PortWatch port installations (%LOCALAPPDATA%\HiveQueen\Ports).</summary>
    public static string PortsRootDir => Path.Combine(Root, "Ports");

    /// <summary>Root directory for all isolated PortWatch Git source clones (%LOCALAPPDATA%\HiveQueen\Sources).</summary>
    public static string SourcesRootDir => Path.Combine(Root, "Sources");

    /// <summary>Central Shared Save Vault (%LOCALAPPDATA%\HiveQueen\SharedSaves).</summary>
    public static string SharedSavesDir => Path.Combine(Root, "SharedSaves");

    /// <summary>Timestamped safety backups created before overwriting save files (%LOCALAPPDATA%\HiveQueen\SharedSavesBackups).</summary>
    public static string SharedSavesBackupsDir => Path.Combine(Root, "SharedSavesBackups");

    /// <summary>Sanitizes a port slug for safe filesystem directory names.</summary>
    public static string SanitizeSlug(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug)) return "custom";
        var cleaned = new string(slug.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-')
            .ToArray())
            .Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? "custom" : cleaned;
    }

    /// <summary>
    /// Returns the strictly isolated install directory for any port:
    /// - "hivequeen-larp" -> %LOCALAPPDATA%\HiveQueen-Larp
    /// - Any other PortWatch port -> %LOCALAPPDATA%\HiveQueen\Ports\&lt;slug&gt;
    /// </summary>
    public static string GetPortInstallDir(string slug)
    {
        var safe = SanitizeSlug(slug);
        if (string.Equals(safe, HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
            return HiveQueenLarpDir;
        return Path.Combine(PortsRootDir, safe);
    }

    /// <summary>
    /// Returns the strictly isolated Git clone directory for any port:
    /// %LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;
    /// </summary>
    public static string GetPortSourceDir(string slug) =>
        Path.Combine(SourcesRootDir, SanitizeSlug(slug));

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
            }
        }
        catch (JsonException)
        {
            config = new AppConfig();
        }

        // Security policy: AutoUpdate is permanently locked OFF.
        config.AutoUpdate = false;

        // Enforce EN / PT-BR only localization.
        config.Language = Localizer.NormalizeLanguage(config.Language);

        // Ensure dictionaries are initialized with case-insensitive keys.
        config.PortSourceOverrides = new Dictionary<string, string>(
            config.PortSourceOverrides ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        config.PortInstalledRevisions = new Dictionary<string, string>(
            config.PortInstalledRevisions ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        config.PortInstalledTags = new Dictionary<string, string>(
            config.PortInstalledTags ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        config.PortSaveModes = new Dictionary<string, string>(
            config.PortSaveModes ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(config.SharedSaveMode))
            config.SharedSaveMode = "auto-sync";

        config.DarnerSourceDir = Paths.MigrateLegacyRootPath(config.DarnerSourceDir, "Darner-HiveQueen");

        // Resolve HiveQueen-Larp default source: local HiveQueen-CNF-Fork if present, else official BeCoR3 Git URL.
        var hardenedForkDir = Paths.ResolveOriginPath("HiveQueen-CNF-Fork");
        if (string.IsNullOrWhiteSpace(config.CnfSourceDir))
        {
            config.CnfSourceDir = Directory.Exists(hardenedForkDir)
                ? hardenedForkDir
                : Paths.DefaultHiveQueenLarpGitUrl;
        }
        else if (!GitSourceService.IsGitUrl(config.CnfSourceDir))
        {
            config.CnfSourceDir = Paths.MigrateLegacyRootPath(config.CnfSourceDir, "HiveQueen-CNF-Fork");
            if (!Directory.Exists(config.CnfSourceDir))
            {
                config.CnfSourceDir = Directory.Exists(hardenedForkDir)
                    ? hardenedForkDir
                    : Paths.DefaultHiveQueenLarpGitUrl;
            }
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
        config.Language = Localizer.NormalizeLanguage(config.Language);
        Directory.CreateDirectory(Paths.Root);
        File.WriteAllText(Paths.ConfigFile, JsonSerializer.Serialize(config, Options));
    }

    public static List<RunnerProfile> LoadProfiles()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "runners.json");
        return JsonSerializer.Deserialize<List<RunnerProfile>>(File.ReadAllText(path)) ?? new();
    }
}
