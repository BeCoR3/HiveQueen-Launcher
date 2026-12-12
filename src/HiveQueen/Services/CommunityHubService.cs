// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using HiveQueen.Models;

namespace HiveQueen.Services;

/// <summary>
/// Offline-first Community Hub service:
/// - Zero background network calls; loads cached GitHub snapshot or bundled seed JSON immediately.
/// - Manual HTTPS sync from GitHub raw DB (<see cref="RefreshFromGitHubAsync"/>) with 12s timeout, 2 MB cap, and strict validation.
/// - Local Bayesian star ratings, hardware presets, INI allowlisting, and compact pre-filled GitHub Issue URL generation.
/// </summary>
public static partial class CommunityHubService
{
    public const string CommunityDbUrl = "https://raw.githubusercontent.com/BeCoR3/HiveQueen-Launcher/main/data/community-hub.json";
    public const string GitHubNewIssueBaseUrl = "https://github.com/BeCoR3/HiveQueen-Launcher/issues/new";
    private const int MaxDownloadBytes = 2 * 1024 * 1024;
    private const int MaxImportFileBytes = 512 * 1024;
    private const int MaxIssueUrlLength = 7000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private static readonly object SyncLock = new();
    private static CommunityHubDatabase? _cachedDb;

    public static string CacheFilePath => Path.Combine(Paths.Root, "community-hub.cache.json");
    public static string SubmissionsFilePath => Path.Combine(Paths.Root, "my-submissions.json");
    public static string SeedFilePath => Path.Combine(AppContext.BaseDirectory, "Data", "community-hub.seed.json");

    public static string LastSyncedLabel { get; private set; } = Localizer.T("Offline Seed");

    [GeneratedRegex(@"^@?[A-Za-z0-9_-]{1,24}$")]
    private static partial Regex HandleRegex();

    [GeneratedRegex(@"https?://\S+|www\.\S+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlStripRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private sealed class LocalSubmissionsStore
    {
        public List<BuildRatingSubmission> Ratings { get; set; } = new();
        public List<HardwarePresetEntry> Presets { get; set; } = new();
        public Dictionary<string, int> AppliedPresetCounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly Lazy<HashSet<string>> AllowlistedIniKeys = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in CnfSettings.Picture) set.Add(s.Key);
        foreach (var s in CnfSettings.Untested) set.Add(s.Key);
        foreach (var s in NvOtherSettings.All) set.Add(s.Key);

        string[] extraAllowed =
        [
            // HiveQueen-Larp / larp settings.ini & menu_style.ini keys
            "language", "hud_placement", "hud_scale", "exposure", "nvapi_cvv", "first_person",
            "perf_overlay", "panel_corner", "panel_scale", "panel_opacity", "panel_color",
            "display_mode", "stretch", "stream_budget", "card_budget", "keep_graphics_pipelines",
            "object_detail_distance", "texture_distance_all", "texture_distance_high_mat",
            "texture_distance_medium_mat", "texture_distance_low_mat", "texture_distance_buildings",
            "texture_distance_objects", "texture_distance_hd_models", "texture_distance_lone_hd",
            "texture_distance_distant", "texture_distance_far_1", "texture_distance_far_2",
            "texture_distance_far_3", "texture_distance_far_4", "texture_upgrades_a_frame",
            "decoration_texture_shift", "texture_level_bias", "people_texture_limit",
            "people_props_texture_limit", "vehicle_texture_limit", "weapon_texture_limit",
            // Darner F1 settings keys
            "DARNER_DLSS", "DARNER_DLSS_MODE", "DARNER_DLSS_MODEL", "DARNER_FG",
            "DARNER_FRAME_GEN", "DARNER_FRAME_GEN_TYPE", "DARNER_FPS_CAP", "DARNER_FPS",
            "DARNER_CONSOLE", "DARNER_SERIES_X_PICTURE", "DARNER_SERIES_S_PICTURE",
            "DARNER_FPS_TOP", "DARNER_HUD", "DARNER_STATS", "DARNER_FULLSCREEN",
            "DARNER_MOUSE_CAPTURE", "DARNER_MNK", "DARNER_RESOLUTION", "DARNER_RT",
            "DARNER_REFLEX", "DARNER_TEXTURE_DETAIL", "DARNER_MFG", "DARNER_OVERLAY"
        ];
        foreach (var k in extraAllowed) set.Add(k);
        return set;
    });

    public static bool IsAllowlistedIniKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && AllowlistedIniKeys.Value.Contains(key.Trim());

    public static string NormalizePortSlug(string? portSlug)
    {
        if (string.IsNullOrWhiteSpace(portSlug)) return "";
        var clean = portSlug.Trim().ToLowerInvariant();
        return clean switch
        {
            "cnf" or "hivequeen-larp" or "hivequeen_larp" => Paths.HiveQueenLarpSlug,
            _ => Paths.SanitizeSlug(clean)
        };
    }

    public static CommunityHubDatabase LoadCachedOrSeed()
    {
        lock (SyncLock)
        {
            var baseDb = LoadBaseDatabaseLocked();
            var local = LoadLocalSubmissionsLocked();
            var merged = MergeDatabase(baseDb, local);
            _cachedDb = merged;
            return CloneDatabase(merged);
        }
    }

    public static async Task<(bool Ok, string Message, CommunityHubDatabase Data)> RefreshFromGitHubAsync(
        CancellationToken ct = default)
    {
        try
        {
            if (!Uri.TryCreate(CommunityDbUrl, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return (false, Localizer.T("Refused non-HTTPS Community Hub URL."), LoadCachedOrSeed());
            }

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.4");

            using var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"GitHub HTTP {(int)resp.StatusCode}", LoadCachedOrSeed());
            }

            if (resp.Content.Headers.ContentLength is > MaxDownloadBytes)
            {
                return (false, Localizer.T("Community Hub payload exceeded 2 MB safety limit."), LoadCachedOrSeed());
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buffer = new byte[16384];
            var total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer, ct);
                if (read == 0) break;
                total += read;
                if (total > MaxDownloadBytes)
                {
                    return (false, Localizer.T("Community Hub payload exceeded 2 MB safety limit."), LoadCachedOrSeed());
                }
                ms.Write(buffer, 0, read);
            }

            ms.Position = 0;
            var parsed = await JsonSerializer.DeserializeAsync<CommunityHubDatabase>(ms, JsonOptions, ct);
            if (parsed == null || parsed.SchemaVersion != 1 || parsed.Ratings == null || parsed.Presets == null)
            {
                return (false, Localizer.T("Invalid Community Hub JSON schema."), LoadCachedOrSeed());
            }

            var sanitized = SanitizeDatabase(parsed);

            lock (SyncLock)
            {
                Directory.CreateDirectory(Paths.Root);
                var tmp = CacheFilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(sanitized, JsonOptions));
                File.Move(tmp, CacheFilePath, overwrite: true);

                LastSyncedLabel = $"GitHub ({DateTime.Now:yyyy-MM-dd HH:mm})";
                var local = LoadLocalSubmissionsLocked();
                var merged = MergeDatabase(sanitized, local);
                _cachedDb = merged;
                return (true, Localizer.T("Community Hub synced from GitHub."), CloneDatabase(merged));
            }
        }
        catch (OperationCanceledException)
        {
            return (false, Localizer.T("Sync cancelled or timed out."), LoadCachedOrSeed());
        }
        catch (Exception ex)
        {
            return (false, ex.Message, LoadCachedOrSeed());
        }
    }

    public static BuildRatingSummary GetRatingForPort(string portSlug)
    {
        if (PortWatchService.IsQuarantinedSlug(portSlug))
        {
            return new BuildRatingSummary
            {
                PortSlug = "vodka",
                VoteCount = 0,
                BayesianScore = 0.0
            };
        }

        var norm = NormalizePortSlug(portSlug);
        var db = GetSnapshot();

        var hit = db.Ratings.FirstOrDefault(r => string.Equals(r.PortSlug, norm, StringComparison.OrdinalIgnoreCase));
        if (hit == null && string.Equals(norm, "larp-original", StringComparison.OrdinalIgnoreCase))
        {
            hit = db.Ratings.FirstOrDefault(r => string.Equals(r.PortSlug, "larp", StringComparison.OrdinalIgnoreCase));
        }

        if (hit != null) return hit;

        return new BuildRatingSummary
        {
            PortSlug = norm,
            VoteCount = 0,
            BayesianScore = 0.0
        };
    }

    public static IReadOnlyList<HardwarePresetEntry> QueryPresets(
        string? searchQuery = null,
        string? portSlug = null,
        string? consoleMode = null,
        string? resolution = null,
        string? gpuVendor = null,
        HardwareRigInfo? matchRig = null,
        string sortBy = "stars")
    {
        var db = GetSnapshot();
        IEnumerable<HardwarePresetEntry> query = db.Presets
            .Where(p => !PortWatchService.IsQuarantinedSlug(p.PortSlug));

        if (!string.IsNullOrWhiteSpace(portSlug) && !IsAllFilter(portSlug))
        {
            var normPort = NormalizePortSlug(portSlug);
            query = query.Where(p =>
                string.Equals(NormalizePortSlug(p.PortSlug), normPort, StringComparison.OrdinalIgnoreCase) ||
                (normPort == "larp-original" && string.Equals(p.PortSlug, "larp", StringComparison.OrdinalIgnoreCase)) ||
                (normPort == "larp" && string.Equals(p.PortSlug, "larp-original", StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrWhiteSpace(consoleMode) && !IsAllFilter(consoleMode))
        {
            var normConsole = consoleMode.Contains("series-s", StringComparison.OrdinalIgnoreCase) ||
                              consoleMode.Contains("Series S", StringComparison.OrdinalIgnoreCase)
                ? "series-s"
                : "series-x";
            query = query.Where(p => string.Equals(p.ConsoleMode, normConsole, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(resolution) && !IsAllFilter(resolution))
        {
            var res = resolution.Trim();
            query = query.Where(p => string.Equals(p.Resolution, res, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(gpuVendor) && !IsAllFilter(gpuVendor))
        {
            var vendor = gpuVendor.Trim();
            query = query.Where(p => string.Equals(p.GpuVendor, vendor, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var terms = searchQuery.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            query = query.Where(p => terms.All(term =>
                p.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.PortDisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.PortSlug.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.CpuModel.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.GpuModel.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.UpscalerSummary.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.CreatorHandle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Notes.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "used" => query
                .OrderByDescending(p => p.UsedCount)
                .ThenByDescending(p => p.StarScore)
                .ToList(),
            "fps" => query
                .OrderByDescending(p => p.FpsUpscaled)
                .ThenByDescending(p => p.FpsNative)
                .ThenByDescending(p => p.StarScore)
                .ToList(),
            "match" when matchRig != null => query
                .OrderByDescending(p => HardwareProbeService.ComputeRigSimilarityScore(matchRig, p))
                .ThenByDescending(p => p.StarScore)
                .ThenByDescending(p => p.UsedCount)
                .ToList(),
            _ => query
                .OrderByDescending(p => p.StarScore)
                .ThenByDescending(p => p.VoteCount)
                .ThenByDescending(p => p.UsedCount)
                .ToList()
        };
    }

    public static (bool Ok, string Message, string? IssueUrl) SubmitRating(
        BuildRatingSubmission submission,
        bool prepareGitHubIssue)
    {
        if (submission == null)
            return (false, Localizer.T("Rating payload is empty."), null);

        if (PortWatchService.IsQuarantinedSlug(submission.PortSlug))
            return (false, Localizer.T("Quarantined builds cannot be rated."), null);

        var normPort = NormalizePortSlug(submission.PortSlug);
        if (string.IsNullOrWhiteSpace(normPort))
            return (false, Localizer.T("Select a build to rate."), null);

        var (modeOk, cleanMode, cleanHandle, handleError) = ValidateCreator(submission.CreatorMode, submission.CreatorHandle);
        if (!modeOk)
            return (false, handleError, null);

        var cleanSubmission = new BuildRatingSubmission
        {
            Id = string.IsNullOrWhiteSpace(submission.Id) ? $"rate-{Guid.NewGuid():N}"[..16] : submission.Id.Trim(),
            PortSlug = normPort,
            CreatorMode = cleanMode,
            CreatorHandle = cleanHandle,
            FpsStars = Math.Clamp(submission.FpsStars, 1, 5),
            StabilityStars = Math.Clamp(submission.StabilityStars, 1, 5),
            VisualStars = Math.Clamp(submission.VisualStars, 1, 5),
            InputStars = Math.Clamp(submission.InputStars, 1, 5),
            Comment = SanitizeText(submission.Comment, 180),
            SubmittedAtUtc = DateTime.UtcNow
        };

        lock (SyncLock)
        {
            var local = LoadLocalSubmissionsLocked();
            local.Ratings.RemoveAll(r => string.Equals(NormalizePortSlug(r.PortSlug), normPort, StringComparison.OrdinalIgnoreCase));
            local.Ratings.Add(cleanSubmission);
            SaveLocalSubmissionsLocked(local);

            var baseDb = LoadBaseDatabaseLocked();
            _cachedDb = MergeDatabase(baseDb, local);
        }

        string? issueUrl = null;
        if (prepareGitHubIssue)
        {
            issueUrl = BuildRatingIssueUrl(cleanSubmission);
        }

        return (true, Localizer.T("Rating saved locally."), issueUrl);
    }

    public static (bool Ok, string Message, string? IssueUrl) SubmitPreset(
        HardwarePresetEntry preset,
        BuildRatingSubmission? optionalRating,
        bool prepareGitHubIssue)
    {
        if (preset == null)
            return (false, Localizer.T("Preset payload is empty."), null);

        if (PortWatchService.IsQuarantinedSlug(preset.PortSlug) ||
            (optionalRating != null && PortWatchService.IsQuarantinedSlug(optionalRating.PortSlug)))
        {
            return (false, Localizer.T("Quarantined builds cannot receive community presets."), null);
        }

        var normPort = NormalizePortSlug(preset.PortSlug);
        if (string.IsNullOrWhiteSpace(normPort))
            return (false, Localizer.T("Select a target build for this preset."), null);

        var (modeOk, cleanMode, cleanHandle, handleError) = ValidateCreator(preset.CreatorMode, preset.CreatorHandle);
        if (!modeOk)
            return (false, handleError, null);

        var cleanIni = SanitizeIniDictionary(preset.IniSettings);
        if (cleanIni.Count == 0)
            return (false, Localizer.T("Preset must contain at least one allowlisted graphics/config setting."), null);

        var cleanPreset = new HardwarePresetEntry
        {
            Id = string.IsNullOrWhiteSpace(preset.Id) ? $"usr-{normPort}-{Guid.NewGuid().ToString("N")[..8]}" : SanitizeSlugId(preset.Id),
            PortSlug = normPort,
            PortDisplayName = string.IsNullOrWhiteSpace(preset.PortDisplayName) ? ResolvePortDisplayName(normPort) : SanitizeText(preset.PortDisplayName, 48),
            Title = string.IsNullOrWhiteSpace(preset.Title) ? $"{SanitizeText(preset.GpuModel, 40)} Preset" : SanitizeText(preset.Title, 80),
            CpuModel = SanitizeText(preset.CpuModel, 64),
            GpuModel = SanitizeText(preset.GpuModel, 64),
            GpuVendor = NormalizeVendor(preset.GpuVendor, preset.GpuModel),
            VramGb = Math.Clamp(preset.VramGb, 1, 128),
            RamGb = Math.Clamp(preset.RamGb, 4, 512),
            ConsoleMode = string.Equals(preset.ConsoleMode, "series-s", StringComparison.OrdinalIgnoreCase) ? "series-s" : "series-x",
            Resolution = NormalizeResolution(preset.Resolution),
            UpscalerSummary = SanitizeText(preset.UpscalerSummary, 48),
            FpsNative = Math.Clamp(preset.FpsNative, 0, 500),
            FpsUpscaled = Math.Clamp(preset.FpsUpscaled, 0, 500),
            StarScore = optionalRating != null ? optionalRating.WeightedScore : (preset.StarScore > 0 ? Math.Round(preset.StarScore, 2) : 5.0),
            VoteCount = Math.Max(1, preset.VoteCount),
            UsedCount = Math.Max(1, preset.UsedCount),
            CreatorMode = cleanMode,
            CreatorHandle = cleanHandle,
            Notes = SanitizeText(preset.Notes, 240),
            IsVerifiedBaseline = false,
            IniSettings = cleanIni,
            UpdatedAtUtc = DateTime.UtcNow
        };

        BuildRatingSubmission? cleanRating = null;
        if (optionalRating != null)
        {
            cleanRating = new BuildRatingSubmission
            {
                Id = string.IsNullOrWhiteSpace(optionalRating.Id) ? $"rate-{Guid.NewGuid():N}"[..16] : optionalRating.Id.Trim(),
                PortSlug = normPort,
                CreatorMode = cleanMode,
                CreatorHandle = cleanHandle,
                FpsStars = Math.Clamp(optionalRating.FpsStars, 1, 5),
                StabilityStars = Math.Clamp(optionalRating.StabilityStars, 1, 5),
                VisualStars = Math.Clamp(optionalRating.VisualStars, 1, 5),
                InputStars = Math.Clamp(optionalRating.InputStars, 1, 5),
                Comment = SanitizeText(optionalRating.Comment, 180),
                SubmittedAtUtc = DateTime.UtcNow
            };
        }

        lock (SyncLock)
        {
            var local = LoadLocalSubmissionsLocked();
            local.Presets.RemoveAll(p => string.Equals(p.Id, cleanPreset.Id, StringComparison.OrdinalIgnoreCase));
            local.Presets.Add(cleanPreset);
            if (cleanRating != null)
            {
                local.Ratings.RemoveAll(r => string.Equals(NormalizePortSlug(r.PortSlug), normPort, StringComparison.OrdinalIgnoreCase));
                local.Ratings.Add(cleanRating);
            }
            SaveLocalSubmissionsLocked(local);

            var baseDb = LoadBaseDatabaseLocked();
            _cachedDb = MergeDatabase(baseDb, local);
        }

        string? issueUrl = null;
        if (prepareGitHubIssue)
        {
            issueUrl = BuildPresetIssueUrl(cleanPreset, cleanRating);
        }

        return (true, Localizer.T("Preset saved locally."), issueUrl);
    }

    public static void RecordPresetApplied(string presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId)) return;
        lock (SyncLock)
        {
            var local = LoadLocalSubmissionsLocked();
            local.AppliedPresetCounts[presetId] = local.AppliedPresetCounts.TryGetValue(presetId, out var c) ? c + 1 : 1;
            SaveLocalSubmissionsLocked(local);

            if (_cachedDb != null)
            {
                var hit = _cachedDb.Presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
                if (hit != null) hit.UsedCount++;
            }
        }
    }

    public static (bool Ok, string Message) ExportPresetFile(HardwarePresetEntry preset, string filePath)
    {
        try
        {
            if (preset == null || string.IsNullOrWhiteSpace(filePath))
                return (false, Localizer.T("Invalid export path."));
            if (PortWatchService.IsQuarantinedSlug(preset.PortSlug))
                return (false, Localizer.T("Quarantined builds cannot be exported."));

            var clean = SanitizePreset(preset);
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, JsonSerializer.Serialize(clean, JsonOptions));
            return (true, Localizer.T("Preset exported."));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static (bool Ok, string Message, HardwarePresetEntry? Preset) ImportPresetFile(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return (false, Localizer.T("Preset file not found."), null);

            var info = new FileInfo(filePath);
            if (info.Length > MaxImportFileBytes)
                return (false, Localizer.T("Preset file exceeds 512 KB safety limit."), null);

            var parsed = JsonSerializer.Deserialize<HardwarePresetEntry>(File.ReadAllText(filePath), JsonOptions);
            if (parsed == null)
                return (false, Localizer.T("Invalid preset JSON file."), null);

            if (PortWatchService.IsQuarantinedSlug(parsed.PortSlug))
                return (false, Localizer.T("Blocked: this preset targets a quarantined build."), null);

            var clean = SanitizePreset(parsed);
            if (clean.IniSettings.Count == 0)
                return (false, Localizer.T("Preset has no allowlisted settings."), null);

            return (true, Localizer.T("Preset imported."), clean);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }

    public static Dictionary<string, string> SanitizeIniDictionary(IDictionary<string, string>? raw)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (raw == null) return result;
        foreach (var (k, v) in raw)
        {
            if (!IsAllowlistedIniKey(k)) continue;
            var cleanKey = k.Trim();
            var cleanVal = SanitizeIniValue(v);
            if (cleanVal == null) continue;
            result[cleanKey] = cleanVal;
        }
        return result;
    }

    private static string? SanitizeIniValue(string? value)
    {
        if (value == null) return null;
        var clean = value.Replace("\r", "").Replace("\n", "").Trim();
        if (clean.Length == 0 || clean.Length > 64) return null;
        if (clean.IndexOfAny(['=', '[', ']', '<', '>', ';', '#']) >= 0) return null;
        if (clean.Contains("http://", StringComparison.OrdinalIgnoreCase) ||
            clean.Contains("https://", StringComparison.OrdinalIgnoreCase))
            return null;
        return clean;
    }

    private static CommunityHubDatabase GetSnapshot()
    {
        lock (SyncLock)
        {
            if (_cachedDb == null)
            {
                var baseDb = LoadBaseDatabaseLocked();
                var local = LoadLocalSubmissionsLocked();
                _cachedDb = MergeDatabase(baseDb, local);
            }
            return _cachedDb;
        }
    }

    private static CommunityHubDatabase LoadBaseDatabaseLocked()
    {
        if (File.Exists(CacheFilePath))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<CommunityHubDatabase>(File.ReadAllText(CacheFilePath), JsonOptions);
                if (cached is { SchemaVersion: 1, Ratings: not null, Presets: not null })
                {
                    var ts = cached.UpdatedAtUtc == default ? File.GetLastWriteTimeUtc(CacheFilePath) : cached.UpdatedAtUtc;
                    LastSyncedLabel = $"Cache ({ts:yyyy-MM-dd HH:mm} UTC)";
                    return SanitizeDatabase(cached);
                }
            }
            catch { /* fall back to seed */ }
        }

        if (File.Exists(SeedFilePath))
        {
            try
            {
                var seed = JsonSerializer.Deserialize<CommunityHubDatabase>(File.ReadAllText(SeedFilePath), JsonOptions);
                if (seed is { SchemaVersion: 1, Ratings: not null, Presets: not null })
                {
                    LastSyncedLabel = $"{Localizer.T("Offline Seed")} ({seed.UpdatedAtUtc:yyyy-MM-dd})";
                    return SanitizeDatabase(seed);
                }
            }
            catch { /* fall back to empty */ }
        }

        LastSyncedLabel = Localizer.T("Offline Seed");
        return new CommunityHubDatabase();
    }

    private static LocalSubmissionsStore LoadLocalSubmissionsLocked()
    {
        if (!File.Exists(SubmissionsFilePath)) return new LocalSubmissionsStore();
        try
        {
            var store = JsonSerializer.Deserialize<LocalSubmissionsStore>(File.ReadAllText(SubmissionsFilePath), JsonOptions)
                        ?? new LocalSubmissionsStore();
            store.Ratings ??= new List<BuildRatingSubmission>();
            store.Presets ??= new List<HardwarePresetEntry>();
            store.AppliedPresetCounts = new Dictionary<string, int>(
                store.AppliedPresetCounts ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
            return store;
        }
        catch
        {
            return new LocalSubmissionsStore();
        }
    }

    private static void SaveLocalSubmissionsLocked(LocalSubmissionsStore store)
    {
        Directory.CreateDirectory(Paths.Root);
        var tmp = SubmissionsFilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(store, JsonOptions));
        File.Move(tmp, SubmissionsFilePath, overwrite: true);
    }

    private static CommunityHubDatabase MergeDatabase(CommunityHubDatabase baseDb, LocalSubmissionsStore local)
    {
        var merged = CloneDatabase(baseDb);

        // Merge local ratings into summaries
        foreach (var sub in local.Ratings)
        {
            if (PortWatchService.IsQuarantinedSlug(sub.PortSlug)) continue;
            var slug = NormalizePortSlug(sub.PortSlug);
            var existing = merged.Ratings.FirstOrDefault(r => string.Equals(r.PortSlug, slug, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                var raw = sub.WeightedScore;
                merged.Ratings.Add(new BuildRatingSummary
                {
                    PortSlug = slug,
                    VoteCount = 1,
                    AvgFps = sub.FpsStars,
                    AvgStability = sub.StabilityStars,
                    AvgVisual = sub.VisualStars,
                    AvgInput = sub.InputStars,
                    RawAverage = raw,
                    BayesianScore = BuildRatingSummary.ComputeBayesianScore(1, raw),
                    HasUserLocalVote = true
                });
            }
            else
            {
                var n = existing.VoteCount;
                var newN = n + 1;
                existing.AvgFps = Math.Round((existing.AvgFps * n + sub.FpsStars) / newN, 2);
                existing.AvgStability = Math.Round((existing.AvgStability * n + sub.StabilityStars) / newN, 2);
                existing.AvgVisual = Math.Round((existing.AvgVisual * n + sub.VisualStars) / newN, 2);
                existing.AvgInput = Math.Round((existing.AvgInput * n + sub.InputStars) / newN, 2);
                existing.RawAverage = Math.Round((existing.RawAverage * n + sub.WeightedScore) / newN, 2);
                existing.VoteCount = newN;
                existing.BayesianScore = BuildRatingSummary.ComputeBayesianScore(newN, existing.RawAverage);
                existing.HasUserLocalVote = true;
            }
        }

        // Merge local user presets
        foreach (var preset in local.Presets)
        {
            if (PortWatchService.IsQuarantinedSlug(preset.PortSlug)) continue;
            var idx = merged.Presets.FindIndex(p => string.Equals(p.Id, preset.Id, StringComparison.OrdinalIgnoreCase));
            var clean = SanitizePreset(preset);
            if (idx >= 0) merged.Presets[idx] = clean;
            else merged.Presets.Insert(0, clean);
        }

        // Apply local usage increments
        foreach (var preset in merged.Presets)
        {
            if (local.AppliedPresetCounts.TryGetValue(preset.Id, out var delta) && delta > 0)
                preset.UsedCount += delta;
        }

        return merged;
    }

    private static CommunityHubDatabase SanitizeDatabase(CommunityHubDatabase db)
    {
        var clean = new CommunityHubDatabase
        {
            SchemaVersion = db.SchemaVersion,
            UpdatedAtUtc = db.UpdatedAtUtc == default ? DateTime.UtcNow : db.UpdatedAtUtc
        };

        foreach (var r in db.Ratings)
        {
            if (r == null || PortWatchService.IsQuarantinedSlug(r.PortSlug)) continue;
            var slug = NormalizePortSlug(r.PortSlug);
            if (string.IsNullOrWhiteSpace(slug)) continue;

            var voteCount = Math.Max(0, r.VoteCount);
            var rawAvg = Math.Clamp(r.RawAverage, 0.0, 5.0);
            clean.Ratings.Add(new BuildRatingSummary
            {
                PortSlug = slug,
                VoteCount = voteCount,
                AvgFps = Math.Clamp(r.AvgFps, 0.0, 5.0),
                AvgStability = Math.Clamp(r.AvgStability, 0.0, 5.0),
                AvgVisual = Math.Clamp(r.AvgVisual, 0.0, 5.0),
                AvgInput = Math.Clamp(r.AvgInput, 0.0, 5.0),
                RawAverage = rawAvg,
                BayesianScore = BuildRatingSummary.ComputeBayesianScore(voteCount, rawAvg),
                HasUserLocalVote = r.HasUserLocalVote
            });
        }

        foreach (var p in db.Presets)
        {
            if (p == null || PortWatchService.IsQuarantinedSlug(p.PortSlug)) continue;
            var cp = SanitizePreset(p);
            if (!string.IsNullOrWhiteSpace(cp.Id) && !string.IsNullOrWhiteSpace(cp.PortSlug))
                clean.Presets.Add(cp);
        }

        return clean;
    }

    private static HardwarePresetEntry SanitizePreset(HardwarePresetEntry p)
    {
        var normPort = NormalizePortSlug(p.PortSlug);
        var mode = p.CreatorMode?.Trim().ToLowerInvariant() switch
        {
            "x" => "x",
            "github" => "github",
            "hivelab" => "hivelab",
            _ => "anonymous"
        };

        var handle = mode == "anonymous"
            ? ""
            : (mode == "hivelab" ? "Hive Lab" : SanitizeHandleOrEmpty(p.CreatorHandle));

        return new HardwarePresetEntry
        {
            Id = string.IsNullOrWhiteSpace(p.Id) ? $"preset-{Guid.NewGuid().ToString("N")[..8]}" : SanitizeSlugId(p.Id),
            PortSlug = normPort,
            PortDisplayName = string.IsNullOrWhiteSpace(p.PortDisplayName) ? ResolvePortDisplayName(normPort) : SanitizeText(p.PortDisplayName, 48),
            Title = SanitizeText(p.Title, 80),
            CpuModel = SanitizeText(p.CpuModel, 64),
            GpuModel = SanitizeText(p.GpuModel, 64),
            GpuVendor = NormalizeVendor(p.GpuVendor, p.GpuModel),
            VramGb = Math.Clamp(p.VramGb, 0, 128),
            RamGb = Math.Clamp(p.RamGb, 0, 512),
            ConsoleMode = string.Equals(p.ConsoleMode, "series-s", StringComparison.OrdinalIgnoreCase) ? "series-s" : "series-x",
            Resolution = NormalizeResolution(p.Resolution),
            UpscalerSummary = SanitizeText(p.UpscalerSummary, 48),
            FpsNative = Math.Clamp(p.FpsNative, 0, 500),
            FpsUpscaled = Math.Clamp(p.FpsUpscaled, 0, 500),
            StarScore = Math.Clamp(Math.Round(p.StarScore, 2), 0.0, 5.0),
            VoteCount = Math.Max(0, p.VoteCount),
            UsedCount = Math.Max(0, p.UsedCount),
            CreatorMode = mode,
            CreatorHandle = handle,
            Notes = SanitizeText(p.Notes, 240),
            IsVerifiedBaseline = p.IsVerifiedBaseline,
            IniSettings = SanitizeIniDictionary(p.IniSettings),
            UpdatedAtUtc = p.UpdatedAtUtc == default ? DateTime.UtcNow : p.UpdatedAtUtc
        };
    }

    private static CommunityHubDatabase CloneDatabase(CommunityHubDatabase src) =>
        new()
        {
            SchemaVersion = src.SchemaVersion,
            UpdatedAtUtc = src.UpdatedAtUtc,
            Ratings = src.Ratings.Select(r => new BuildRatingSummary
            {
                PortSlug = r.PortSlug,
                VoteCount = r.VoteCount,
                AvgFps = r.AvgFps,
                AvgStability = r.AvgStability,
                AvgVisual = r.AvgVisual,
                AvgInput = r.AvgInput,
                RawAverage = r.RawAverage,
                BayesianScore = r.BayesianScore,
                HasUserLocalVote = r.HasUserLocalVote
            }).ToList(),
            Presets = src.Presets.Select(p => new HardwarePresetEntry
            {
                Id = p.Id,
                PortSlug = p.PortSlug,
                PortDisplayName = p.PortDisplayName,
                Title = p.Title,
                CpuModel = p.CpuModel,
                GpuModel = p.GpuModel,
                GpuVendor = p.GpuVendor,
                VramGb = p.VramGb,
                RamGb = p.RamGb,
                ConsoleMode = p.ConsoleMode,
                Resolution = p.Resolution,
                UpscalerSummary = p.UpscalerSummary,
                FpsNative = p.FpsNative,
                FpsUpscaled = p.FpsUpscaled,
                StarScore = p.StarScore,
                VoteCount = p.VoteCount,
                UsedCount = p.UsedCount,
                CreatorMode = p.CreatorMode,
                CreatorHandle = p.CreatorHandle,
                Notes = p.Notes,
                IsVerifiedBaseline = p.IsVerifiedBaseline,
                IniSettings = new Dictionary<string, string>(p.IniSettings, StringComparer.OrdinalIgnoreCase),
                UpdatedAtUtc = p.UpdatedAtUtc
            }).ToList()
        };

    private static (bool Ok, string Mode, string Handle, string Error) ValidateCreator(string? rawMode, string? rawHandle)
    {
        var mode = rawMode?.Trim().ToLowerInvariant() switch
        {
            "x" => "x",
            "github" => "github",
            _ => "anonymous"
        };

        if (mode == "anonymous")
            return (true, "anonymous", "", "");

        var h = (rawHandle ?? "").Trim();
        if (string.IsNullOrWhiteSpace(h) || !HandleRegex().IsMatch(h))
        {
            return (false, mode, "", Localizer.T("Handle must be 1-24 characters (letters, numbers, _ or -)."));
        }

        if (mode == "x" && !h.StartsWith('@'))
            h = "@" + h;
        else if (mode == "github" && h.StartsWith('@'))
            h = h.TrimStart('@');

        return (true, mode, h, "");
    }

    private static string SanitizeHandleOrEmpty(string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle)) return "";
        var trimmed = handle.Trim();
        return HandleRegex().IsMatch(trimmed) ? trimmed : "";
    }

    private static string SanitizeText(string? input, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var noHtml = HtmlTagRegex().Replace(input, " ");
        var noUrls = UrlStripRegex().Replace(noHtml, "");
        var clean = WhitespaceRegex().Replace(noUrls.Replace("\r", " ").Replace("\n", " "), " ").Trim();
        return clean.Length <= maxLen ? clean : clean[..maxLen].TrimEnd();
    }

    private static string SanitizeSlugId(string id)
    {
        var cleaned = new string(id.Trim().ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')
            .ToArray());
        return cleaned.Length > 48 ? cleaned[..48] : cleaned;
    }

    private static string NormalizeVendor(string? vendor, string? gpuModel)
    {
        if (string.Equals(vendor, "NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
        if (string.Equals(vendor, "AMD", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (string.Equals(vendor, "Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        return HardwareProbeService.DetectGpuVendor(gpuModel);
    }

    private static string NormalizeResolution(string? res)
    {
        var r = (res ?? "").Trim().ToLowerInvariant();
        return r switch
        {
            "3840x2160" or "2560x1440" or "1920x1080" or "1664x936" or "1280x720" => r,
            _ => "2560x1440"
        };
    }

    private static string ResolvePortDisplayName(string slug) => slug switch
    {
        "hivequeen-larp" => "HiveQueen-Larp",
        "darner" => "Darner (TrustNo1)",
        "larp" or "larp-original" => "LarpCity",
        "larp-amd" => "larp-amd",
        "minixs" => "MiniXS",
        _ => slug
    };

    private static bool IsAllFilter(string value)
    {
        var v = value.Trim();
        return v.Equals("all", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("todos", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("todas", StringComparison.OrdinalIgnoreCase) ||
               v.StartsWith("All", StringComparison.OrdinalIgnoreCase) ||
               v.StartsWith("Todos", StringComparison.OrdinalIgnoreCase) ||
               v.StartsWith("Todas", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildRatingIssueUrl(BuildRatingSubmission sub)
    {
        var title = $"[HQ-COMMUNITY] Rating: {sub.PortSlug} ({sub.WeightedScore:0.0}★)";
        var payload = new
        {
            type = "rating",
            portSlug = sub.PortSlug,
            creatorMode = sub.CreatorMode,
            creatorHandle = sub.CreatorHandle,
            fpsStars = sub.FpsStars,
            stabilityStars = sub.StabilityStars,
            visualStars = sub.VisualStars,
            inputStars = sub.InputStars,
            comment = sub.Comment,
            submittedAtUtc = sub.SubmittedAtUtc
        };
        var json = JsonSerializer.Serialize(payload, CompactJsonOptions);
        var url = ComposeIssueUrl(title, json);
        if (url.Length > MaxIssueUrlLength)
        {
            var shortPayload = new
            {
                type = "rating",
                portSlug = sub.PortSlug,
                creatorMode = sub.CreatorMode,
                creatorHandle = sub.CreatorHandle,
                fpsStars = sub.FpsStars,
                stabilityStars = sub.StabilityStars,
                visualStars = sub.VisualStars,
                inputStars = sub.InputStars,
                comment = sub.Comment.Length > 60 ? sub.Comment[..60] : sub.Comment
            };
            url = ComposeIssueUrl(title, JsonSerializer.Serialize(shortPayload, CompactJsonOptions));
        }
        return url;
    }

    private static string BuildPresetIssueUrl(HardwarePresetEntry preset, BuildRatingSubmission? rating)
    {
        var title = $"[HQ-COMMUNITY] Preset: {preset.PortSlug} - {preset.GpuModel} ({preset.FpsUpscaled} FPS)";
        object payload = rating != null
            ? new
            {
                type = "preset",
                preset = new
                {
                    id = preset.Id,
                    portSlug = preset.PortSlug,
                    portDisplayName = preset.PortDisplayName,
                    title = preset.Title,
                    cpuModel = preset.CpuModel,
                    gpuModel = preset.GpuModel,
                    gpuVendor = preset.GpuVendor,
                    vramGb = preset.VramGb,
                    ramGb = preset.RamGb,
                    consoleMode = preset.ConsoleMode,
                    resolution = preset.Resolution,
                    upscalerSummary = preset.UpscalerSummary,
                    fpsNative = preset.FpsNative,
                    fpsUpscaled = preset.FpsUpscaled,
                    creatorMode = preset.CreatorMode,
                    creatorHandle = preset.CreatorHandle,
                    notes = preset.Notes,
                    iniSettings = preset.IniSettings
                },
                rating = new
                {
                    fpsStars = rating.FpsStars,
                    stabilityStars = rating.StabilityStars,
                    visualStars = rating.VisualStars,
                    inputStars = rating.InputStars,
                    comment = rating.Comment
                }
            }
            : new
            {
                type = "preset",
                preset = new
                {
                    id = preset.Id,
                    portSlug = preset.PortSlug,
                    portDisplayName = preset.PortDisplayName,
                    title = preset.Title,
                    cpuModel = preset.CpuModel,
                    gpuModel = preset.GpuModel,
                    gpuVendor = preset.GpuVendor,
                    vramGb = preset.VramGb,
                    ramGb = preset.RamGb,
                    consoleMode = preset.ConsoleMode,
                    resolution = preset.Resolution,
                    upscalerSummary = preset.UpscalerSummary,
                    fpsNative = preset.FpsNative,
                    fpsUpscaled = preset.FpsUpscaled,
                    creatorMode = preset.CreatorMode,
                    creatorHandle = preset.CreatorHandle,
                    notes = preset.Notes,
                    iniSettings = preset.IniSettings
                }
            };

        var json = JsonSerializer.Serialize(payload, CompactJsonOptions);
        var url = ComposeIssueUrl(title, json);
        if (url.Length > MaxIssueUrlLength)
        {
            var compactIni = preset.IniSettings.Take(16).ToDictionary(kv => kv.Key, kv => kv.Value);
            var compactPayload = new
            {
                type = "preset",
                preset = new
                {
                    id = preset.Id,
                    portSlug = preset.PortSlug,
                    title = preset.Title,
                    cpuModel = preset.CpuModel,
                    gpuModel = preset.GpuModel,
                    gpuVendor = preset.GpuVendor,
                    vramGb = preset.VramGb,
                    ramGb = preset.RamGb,
                    consoleMode = preset.ConsoleMode,
                    resolution = preset.Resolution,
                    upscalerSummary = preset.UpscalerSummary,
                    fpsNative = preset.FpsNative,
                    fpsUpscaled = preset.FpsUpscaled,
                    creatorMode = preset.CreatorMode,
                    creatorHandle = preset.CreatorHandle,
                    notes = preset.Notes.Length > 80 ? preset.Notes[..80] : preset.Notes,
                    iniSettings = compactIni
                }
            };
            url = ComposeIssueUrl(title, JsonSerializer.Serialize(compactPayload, CompactJsonOptions));
        }
        return url;
    }

    private static string ComposeIssueUrl(string title, string jsonPayload)
    {
        var body = $"### Hive Queen Community Submission\n\n```json\n{jsonPayload}\n```\n";
        return $"{GitHubNewIssueBaseUrl}?labels=community-submission&title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
    }
}
