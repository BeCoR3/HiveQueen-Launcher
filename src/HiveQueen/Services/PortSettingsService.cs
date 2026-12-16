// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.Json;
using HiveQueen.Models;

namespace HiveQueen.Services;

/// <summary>
/// Inspects and safely modifies per-port configuration files (settings.ini / menu_style.ini for Larp-family,
/// darner-settings.txt for Darner), with automatic .hq.bak backups, staged preset support before 1st run,
/// and quarantine enforcement.
/// </summary>
public static class PortSettingsService
{
    public sealed record PortConfigStatus(
        bool HasFirstRunConfig,
        string ConfigFilePath,
        string Format,
        string InGameShortcutsLabel,
        bool FpsOverlayEnabled,
        bool HasStagedPreset);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<HashSet<string>> CnfPictureKeys = new(() =>
        new HashSet<string>(CnfSettings.Picture.Select(s => s.Key), StringComparer.OrdinalIgnoreCase));

    public static string StagedPresetsDir => Path.Combine(Paths.Root, "StagedPresets");

    public static string GetStagedPresetPath(string portSlug) =>
        Path.Combine(StagedPresetsDir, $"{CommunityHubService.NormalizePortSlug(portSlug)}.json");

    public static PortConfigStatus InspectPortConfig(string portSlug, string installDir, AppConfig config)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        var isDarner = IsDarnerSlug(normSlug);
        var effectiveDir = ResolveInstallDir(normSlug, installDir);

        if (PortWatchService.IsQuarantinedSlug(normSlug))
        {
            return new PortConfigStatus(
                HasFirstRunConfig: false,
                ConfigFilePath: "",
                Format: "blocked",
                InGameShortcutsLabel: Localizer.T("Blocked under security review"),
                FpsOverlayEnabled: false,
                HasStagedPreset: false);
        }

        var (hasFirstRun, configPath) = ResolveConfigFile(normSlug, effectiveDir, isDarner);
        var format = isDarner ? "darner-settings.txt" : "settings.ini";
        var shortcuts = isDarner
            ? Localizer.T("F1: DLSS/Config Menu · F2: FPS Advisor · F3: Stats Panel")
            : Localizer.T("F9: FPS/VRAM Panel · F10: Graphics Menu");

        var hasStaged = File.Exists(GetStagedPresetPath(normSlug));
        var overlayEnabled = DetectFpsOverlayEnabled(isDarner, hasFirstRun, configPath, config);

        return new PortConfigStatus(hasFirstRun, configPath, format, shortcuts, overlayEnabled, hasStaged);
    }

    public static Dictionary<string, string> ReadCurrentIniValues(string portSlug, string installDir)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        if (PortWatchService.IsQuarantinedSlug(normSlug))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var isDarner = IsDarnerSlug(normSlug);
        var effectiveDir = ResolveInstallDir(normSlug, installDir);
        var (_, configPath) = ResolveConfigFile(normSlug, effectiveDir, isDarner);

        if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            return ParseIniValues(File.ReadAllText(configPath));
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Writes live F10 settings keys directly into the port's settings.ini (preserving comments and
    /// sections) so pre-launch edits take effect immediately without locking F10 via env vars.
    /// Returns true if settings.ini existed and was updated on disk.
    /// </summary>
    public static bool TrySyncKeysToIni(
        string portSlug,
        string installDir,
        IReadOnlyDictionary<string, string> updates)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        if (PortWatchService.IsQuarantinedSlug(normSlug) || updates.Count == 0)
            return false;

        var isDarner = IsDarnerSlug(normSlug);
        if (isDarner) return false;

        var effectiveDir = ResolveInstallDir(normSlug, installDir);
        var (hasFirstRun, configPath) = ResolveConfigFile(normSlug, effectiveDir, isDarner: false);
        if (!hasFirstRun || string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
            return false;

        try
        {
            var updated = File.ReadAllText(configPath);
            foreach (var (key, value) in updates)
            {
                updated = SetSectionIniValue(updated, "picture", key, value);
            }
            var tmp = configPath + ".tmp";
            File.WriteAllText(tmp, updated);
            File.Move(tmp, configPath, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static (bool Ok, string Message) ApplyPresetToPort(
        string portSlug,
        string installDir,
        HardwarePresetEntry preset)
    {
        if (preset == null)
            return (false, Localizer.T("Preset is empty."));

        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        if (PortWatchService.IsQuarantinedSlug(normSlug) || PortWatchService.IsQuarantinedSlug(preset.PortSlug))
            return (false, Localizer.T("Blocked: cannot apply presets to a quarantined build."));

        var sanitizedIni = CommunityHubService.SanitizeIniDictionary(preset.IniSettings);
        if (sanitizedIni.Count == 0)
            return (false, Localizer.T("Preset contains no allowlisted INI settings."));

        var isDarner = IsDarnerSlug(normSlug);
        var effectiveDir = ResolveInstallDir(normSlug, installDir);
        var (hasFirstRun, configPath) = ResolveConfigFile(normSlug, effectiveDir, isDarner);

        if (!hasFirstRun)
        {
            try
            {
                Directory.CreateDirectory(StagedPresetsDir);
                var stagedPath = GetStagedPresetPath(normSlug);
                var stagedPayload = new HardwarePresetEntry
                {
                    Id = preset.Id,
                    PortSlug = normSlug,
                    PortDisplayName = preset.PortDisplayName,
                    Title = preset.Title,
                    CpuModel = preset.CpuModel,
                    GpuModel = preset.GpuModel,
                    GpuVendor = preset.GpuVendor,
                    VramGb = preset.VramGb,
                    RamGb = preset.RamGb,
                    ConsoleMode = preset.ConsoleMode,
                    Resolution = preset.Resolution,
                    UpscalerSummary = preset.UpscalerSummary,
                    FpsNative = preset.FpsNative,
                    FpsUpscaled = preset.FpsUpscaled,
                    StarScore = preset.StarScore,
                    VoteCount = preset.VoteCount,
                    UsedCount = preset.UsedCount,
                    CreatorMode = preset.CreatorMode,
                    CreatorHandle = preset.CreatorHandle,
                    Notes = preset.Notes,
                    IsVerifiedBaseline = preset.IsVerifiedBaseline,
                    IniSettings = sanitizedIni,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                var tmp = stagedPath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(stagedPayload, JsonOptions));
                File.Move(tmp, stagedPath, overwrite: true);

                CommunityHubService.RecordPresetApplied(preset.Id);
                return (true, string.Format(
                    Localizer.T("First-run data\\<TITLE_ID> folder not found yet. Preset '{0}' was staged and will be applied automatically after the first launch."),
                    preset.Title));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        try
        {
            var dir = Path.GetDirectoryName(configPath)!;
            Directory.CreateDirectory(dir);

            var existingText = "";
            if (File.Exists(configPath))
            {
                existingText = File.ReadAllText(configPath);
                File.Copy(configPath, configPath + ".hq.bak", overwrite: true);
            }

            var updated = existingText;
            foreach (var (key, value) in sanitizedIni)
            {
                if (isDarner)
                {
                    updated = SetFlatIniValue(updated, key, value);
                }
                else
                {
                    var section = CnfPictureKeys.Value.Contains(key) ? "picture" : "untested";
                    updated = SetSectionIniValue(updated, section, key, value);
                }
            }

            var tmp = configPath + ".tmp";
            File.WriteAllText(tmp, updated);
            File.Move(tmp, configPath, overwrite: true);

            // Clear any staged preset now that it has been written to disk
            var staged = GetStagedPresetPath(normSlug);
            if (File.Exists(staged))
            {
                try { File.Delete(staged); } catch { /* ignore */ }
            }

            CommunityHubService.RecordPresetApplied(preset.Id);
            return (true, string.Format(
                Localizer.T("Preset '{0}' applied to {1} ({2} settings, backup saved as .hq.bak)."),
                preset.Title,
                Path.GetFileName(configPath),
                sanitizedIni.Count));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static void TryApplyStagedPresetIfReady(string portSlug, string installDir)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        if (PortWatchService.IsQuarantinedSlug(normSlug)) return;

        var stagedPath = GetStagedPresetPath(normSlug);
        if (!File.Exists(stagedPath)) return;

        var isDarner = IsDarnerSlug(normSlug);
        var effectiveDir = ResolveInstallDir(normSlug, installDir);
        var (hasFirstRun, _) = ResolveConfigFile(normSlug, effectiveDir, isDarner);
        if (!hasFirstRun) return;

        try
        {
            var preset = JsonSerializer.Deserialize<HardwarePresetEntry>(File.ReadAllText(stagedPath), JsonOptions);
            if (preset == null) return;
            ApplyPresetToPort(normSlug, effectiveDir, preset);
        }
        catch
        {
            // Keep staged file untouched if unreadable
        }
    }

    public static (bool Ok, string Message) SetInGameFpsOverlay(
        string portSlug,
        string installDir,
        AppConfig config,
        bool enabled)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        if (PortWatchService.IsQuarantinedSlug(normSlug))
            return (false, Localizer.T("Blocked: quarantined build."));

        config.ShowInGameFpsOverlay = enabled;
        try { new ConfigService().Save(config); } catch { /* best-effort persistence */ }

        var isDarner = IsDarnerSlug(normSlug);
        var effectiveDir = ResolveInstallDir(normSlug, installDir);
        var (hasFirstRun, configPath) = ResolveConfigFile(normSlug, effectiveDir, isDarner);

        if (!hasFirstRun)
        {
            return (true, enabled
                ? Localizer.T("FPS overlay preference saved. Start the build once (or press F9 / F3 in-game) to toggle.")
                : Localizer.T("FPS overlay preference turned off."));
        }

        try
        {
            if (isDarner)
            {
                var existing = File.Exists(configPath) ? File.ReadAllText(configPath) : "";
                if (File.Exists(configPath))
                    File.Copy(configPath, configPath + ".hq.bak", overwrite: true);

                var updated = SetFlatIniValue(existing, "DARNER_ADVISOR", enabled ? "1" : "0");
                if (enabled && !ParseIniValues(updated).ContainsKey("DARNER_HUD_SIDE"))
                    updated = SetFlatIniValue(updated, "DARNER_HUD_SIDE", "left");

                var tmp = configPath + ".tmp";
                File.WriteAllText(tmp, updated);
                File.Move(tmp, configPath, overwrite: true);
            }
            else
            {
                var menuStylePath = Path.Combine(Path.GetDirectoryName(configPath)!, "menu_style.ini");
                var existing = File.Exists(menuStylePath) ? File.ReadAllText(menuStylePath) : "";
                var updated = SetFlatIniValue(existing, "perf_overlay", enabled ? "mini" : "0");

                var tmp = menuStylePath + ".tmp";
                File.WriteAllText(tmp, updated);
                File.Move(tmp, menuStylePath, overwrite: true);
            }

            return (true, enabled
                ? Localizer.T("In-game FPS overlay enabled (F9 / F3 in-game).")
                : Localizer.T("In-game FPS overlay disabled."));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool IsDarnerSlug(string normSlug) =>
        string.Equals(normSlug, "darner", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(normSlug, "nvidia", StringComparison.OrdinalIgnoreCase);

    private static string ResolveInstallDir(string normSlug, string? installDir)
    {
        if (!string.IsNullOrWhiteSpace(installDir)) return installDir;
        return Paths.GetPortInstallDir(normSlug);
    }

    private static (bool HasFirstRun, string ConfigPath) ResolveConfigFile(
        string normSlug,
        string installDir,
        bool isDarner)
    {
        if (isDarner)
        {
            var direct = Path.Combine(installDir, "darner-settings.txt");
            if (File.Exists(direct)) return (true, direct);

            var dataTxt = Path.Combine(installDir, "data", "darner-settings.txt");
            if (File.Exists(dataTxt)) return (true, dataTxt);

            var titleFolder = FindTitleFolder(Path.Combine(installDir, "data"));
            if (titleFolder != null)
            {
                var nested = Path.Combine(titleFolder, "darner-settings.txt");
                if (File.Exists(nested)) return (true, nested);
            }

            return (false, direct);
        }

        var dataDir = Path.Combine(installDir, "data");
        var foundTitle = FindTitleFolder(dataDir);
        if (foundTitle == null && !string.Equals(normSlug, Paths.HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
        {
            // Also check LaunchService fallback data dir if present
            var altData = Path.Combine(Paths.Root, "larp-runners", normSlug, "data");
            foundTitle = FindTitleFolder(altData);
        }

        if (foundTitle != null)
            return (true, Path.Combine(foundTitle, "settings.ini"));

        return (false, Path.Combine(dataDir, "7952987A", "settings.ini"));
    }

    private static string? FindTitleFolder(string dataDir)
    {
        if (!Directory.Exists(dataDir)) return null;
        try
        {
            var dirs = Directory.EnumerateDirectories(dataDir).ToList();
            // 1. Prefer folder with settings.ini
            var withIni = dirs.FirstOrDefault(d => File.Exists(Path.Combine(d, "settings.ini")));
            if (withIni != null) return withIni;

            // 2. Folder with saves\ or 8-char hex TITLE_ID
            var withSaves = dirs.FirstOrDefault(d => Directory.Exists(Path.Combine(d, "saves")));
            if (withSaves != null) return withSaves;

            var hexDir = dirs.FirstOrDefault(d => LooksLikeTitleId(Path.GetFileName(d)));
            return hexDir;
        }
        catch
        {
            return null;
        }
    }

    private static bool LooksLikeTitleId(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length == 8 &&
        name.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

    private static bool DetectFpsOverlayEnabled(bool isDarner, bool hasFirstRun, string configPath, AppConfig config)
    {
        if (hasFirstRun && !string.IsNullOrWhiteSpace(configPath))
        {
            try
            {
                if (isDarner && File.Exists(configPath))
                {
                    var vals = ParseIniValues(File.ReadAllText(configPath));
                    if (vals.TryGetValue("DARNER_ADVISOR", out var adv))
                        return adv == "1" || string.Equals(adv, "true", StringComparison.OrdinalIgnoreCase);
                }
                else if (!isDarner)
                {
                    var menuStylePath = Path.Combine(Path.GetDirectoryName(configPath)!, "menu_style.ini");
                    if (File.Exists(menuStylePath))
                    {
                        var vals = ParseIniValues(File.ReadAllText(menuStylePath));
                        if (vals.TryGetValue("perf_overlay", out var ov))
                            return !string.Equals(ov, "0", StringComparison.OrdinalIgnoreCase) &&
                                   !string.Equals(ov, "off", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { /* fallback to config flag */ }
        }
        return config.ShowInGameFpsOverlay;
    }

    private static Dictionary<string, string> ParseIniValues(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var t = raw.Trim();
            if (t.Length == 0 || t[0] is ';' or '#' or '[') continue;
            var eq = t.IndexOf('=');
            if (eq <= 0) continue;
            var key = t[..eq].Trim();
            var value = t[(eq + 1)..].Split(';', '#')[0].Trim();
            if (key.Length > 0) values[key] = value;
        }
        return values;
    }

    private static string SetFlatIniValue(string text, string key, string value)
    {
        var lines = string.IsNullOrEmpty(text)
            ? new List<string>()
            : text.Replace("\r\n", "\n").Split('\n').ToList();
        var line = $"{key} = {value}";

        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.Length == 0 || t[0] is ';' or '#' or '[') continue;
            var eq = t.IndexOf('=');
            if (eq > 0 && string.Equals(t[..eq].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = line;
                return string.Join("\n", lines);
            }
        }

        if (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
            lines[^1] = line;
        else
            lines.Add(line);

        return string.Join("\n", lines) + "\n";
    }

    private static string SetSectionIniValue(string text, string section, string key, string value)
    {
        var lines = string.IsNullOrEmpty(text)
            ? new List<string>()
            : text.Replace("\r\n", "\n").Split('\n').ToList();
        var line = $"{key} = {value}";

        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.Length == 0 || t[0] is ';' or '#' or '[') continue;
            var eq = t.IndexOf('=');
            if (eq > 0 && string.Equals(t[..eq].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = line;
                return string.Join("\n", lines);
            }
        }

        var header = "[" + section + "]";
        var h = lines.FindIndex(l => string.Equals(l.Trim(), header, StringComparison.OrdinalIgnoreCase));
        if (h < 0)
        {
            if (lines.Count > 0 && lines[^1].Length > 0) lines.Add("");
            lines.Add(header);
            lines.Add(line);
        }
        else
        {
            var next = h + 1;
            while (next < lines.Count && !lines[next].Trim().StartsWith('[')) next++;
            var at = next;
            while (at > h + 1 && lines[at - 1].Trim().Length == 0) at--;
            lines.Insert(at, line);
        }

        return string.Join("\n", lines);
    }
}
