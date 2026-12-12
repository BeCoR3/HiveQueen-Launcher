// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json.Serialization;
using HiveQueen.Services;

namespace HiveQueen.Models;

/// <summary>
/// A user-submitted 5-star rating across 4 criteria for a specific GTA VI port build.
/// </summary>
public sealed class BuildRatingSubmission
{
    public string Id { get; set; } = "";
    public string PortSlug { get; set; } = "";
    public string CreatorMode { get; set; } = "anonymous"; // "anonymous" | "x" | "github"
    public string CreatorHandle { get; set; } = "";
    public int FpsStars { get; set; } = 5;
    public int StabilityStars { get; set; } = 5;
    public int VisualStars { get; set; } = 5;
    public int InputStars { get; set; } = 5;
    public string Comment { get; set; } = ""; // max 180 chars
    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public double WeightedScore => Math.Round(
        0.30 * FpsStars + 0.30 * StabilityStars + 0.25 * VisualStars + 0.15 * InputStars, 2);
}

/// <summary>
/// Aggregated Bayesian-weighted star rating summary for a port build.
/// </summary>
public sealed class BuildRatingSummary
{
    public string PortSlug { get; set; } = "";
    public int VoteCount { get; set; }
    public double AvgFps { get; set; }
    public double AvgStability { get; set; }
    public double AvgVisual { get; set; }
    public double AvgInput { get; set; }
    public double RawAverage { get; set; }
    public double BayesianScore { get; set; }
    public bool HasUserLocalVote { get; set; }

    public static double ComputeBayesianScore(int voteCount, double rawAverage) =>
        voteCount <= 0 ? 0.0 : Math.Round((voteCount * rawAverage + 3.0 * 3.80) / (voteCount + 3.0), 2);

    [JsonIgnore]
    public string StarBadgeText => VoteCount > 0 ? $"★ {BayesianScore:0.0}" : "★ —";

    [JsonIgnore]
    public string VoteCountText => VoteCount > 0 ? $"({VoteCount})" : "";

    [JsonIgnore]
    public string FullRatingLine => VoteCount > 0
        ? $"★ {BayesianScore:0.0} / 5.0 ({VoteCount})"
        : Localizer.T("No ratings yet");
}

/// <summary>
/// Hardware specification summary returned exclusively on explicit user opt-in.
/// Contains zero serial numbers, MAC addresses, disk IDs, or Windows usernames.
/// </summary>
public sealed class HardwareRigInfo
{
    public string CpuModel { get; set; } = "";
    public string GpuModel { get; set; } = "";
    public string GpuVendor { get; set; } = "Unknown"; // "NVIDIA" | "AMD" | "Intel" | "Unknown"
    public int VramGb { get; set; }
    public int RamGb { get; set; }
    public string SummaryLine { get; set; } = "";
}

/// <summary>
/// Community or Hive Lab verified graphics/hardware preset entry for a specific port build.
/// </summary>
public sealed class HardwarePresetEntry
{
    public string Id { get; set; } = "";
    public string PortSlug { get; set; } = "";
    public string PortDisplayName { get; set; } = "";
    public string Title { get; set; } = "";
    public string CpuModel { get; set; } = "";
    public string GpuModel { get; set; } = "";
    public string GpuVendor { get; set; } = "Unknown"; // "NVIDIA" | "AMD" | "Intel" | "Unknown"
    public int VramGb { get; set; }
    public int RamGb { get; set; }
    public string ConsoleMode { get; set; } = "series-x"; // "series-x" | "series-s"
    public string Resolution { get; set; } = "2560x1440"; // "3840x2160"|"2560x1440"|"1920x1080"|"1664x936"|"1280x720"
    public string UpscalerSummary { get; set; } = "";
    public int FpsNative { get; set; }
    public int FpsUpscaled { get; set; }
    public double StarScore { get; set; }
    public int VoteCount { get; set; }
    public int UsedCount { get; set; }
    public string CreatorMode { get; set; } = "anonymous"; // "anonymous" | "x" | "github" | "hivelab"
    public string CreatorHandle { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsVerifiedBaseline { get; set; }
    public Dictionary<string, string> IniSettings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string ConsoleBadge => string.Equals(ConsoleMode, "series-s", StringComparison.OrdinalIgnoreCase)
        ? "Xbox Series S"
        : "Xbox Series X";

    [JsonIgnore]
    public string CreatorBadge => CreatorMode == "hivelab"
        ? "Hive Lab Baseline"
        : (string.IsNullOrWhiteSpace(CreatorHandle) || CreatorMode == "anonymous"
            ? Localizer.T("Anonymous")
            : CreatorHandle);

    [JsonIgnore]
    public string FpsBadgeNative => $"{FpsNative} FPS ({Localizer.T("Native")})";

    [JsonIgnore]
    public string FpsBadgeUpscaled => $"{FpsUpscaled} FPS ({UpscalerSummary})";

    [JsonIgnore]
    public string StarDisplay => $"★ {StarScore:0.0} ({VoteCount})";

    [JsonIgnore]
    public string UsedDisplay => $"{UsedCount} {Localizer.T("uses")}";

    [JsonIgnore]
    public string HardwareHeadline => $"{CpuModel} + {GpuModel}";

    [JsonIgnore]
    public string SpecsSubline => $"{VramGb} GB VRAM · {RamGb} GB RAM · {Resolution}";
}

/// <summary>
/// Canonical schema for community-hub.json / community-hub.seed.json / community-hub.cache.json.
/// </summary>
public sealed class CommunityHubDatabase
{
    public int SchemaVersion { get; set; } = 1;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<BuildRatingSummary> Ratings { get; set; } = new();
    public List<HardwarePresetEntry> Presets { get; set; } = new();
}
