// SPDX-License-Identifier: GPL-2.0-only
using HiveQueen.Services;

namespace HiveQueen.Models;

/// <summary>
/// PortWatch VI visual rank tier:
/// #1 Platinum, #2 Gold, #3 Silver, #4 Bronze, #5 Iron, #6+ Standard.
/// </summary>
public enum PortWatchTier
{
    Platinum = 1,
    Gold = 2,
    Silver = 3,
    Bronze = 4,
    Iron = 5,
    Standard = 6
}

/// <summary>
/// Ranked PortWatch VI port entry with strictly isolated install and Git source directories.
/// </summary>
public sealed record PortWatchEntry(
    int Rank,
    string Name,
    string Slug,
    PortWatchTier Tier,
    double ProgressPercent,
    bool SupportsNvidia,
    bool SupportsAmd,
    string GitUrl,
    string Summary,
    string Details,
    string IsolatedInstallDir,
    string IsolatedSourceDir,
    bool IsQuarantined = false,
    string? QuarantineReason = null)
{
    /// <summary>True when a valid Git/GitHub URL is known for this port.</summary>
    public bool HasGitUrl => !string.IsNullOrWhiteSpace(GitUrl);

    /// <summary>Short rank label such as "#1" or "BLOQ." when quarantined.</summary>
    public string RankLabel => IsQuarantined ? "BLOQ." : $"#{Rank}";

    /// <summary>English tier name (translated via Localizer.T for PT-BR).</summary>
    public string TierLabel => Tier switch
    {
        PortWatchTier.Platinum => "Platinum",
        PortWatchTier.Gold => "Gold",
        PortWatchTier.Silver => "Silver",
        PortWatchTier.Bronze => "Bronze",
        PortWatchTier.Iron => "Iron",
        _ => "Standard"
    };

    /// <summary>Localized tier name (EN or PT-BR).</summary>
    public string LocalizedTierLabel => Localizer.T(TierLabel);

    /// <summary>Formatted progress percentage text (e.g. "78%").</summary>
    public string ProgressText => $"{Math.Round(ProgressPercent):0}%";

    /// <summary>Resolves the tier enum for any 1-based rank.</summary>
    public static PortWatchTier TierFromRank(int rank) => rank switch
    {
        1 => PortWatchTier.Platinum,
        2 => PortWatchTier.Gold,
        3 => PortWatchTier.Silver,
        4 => PortWatchTier.Bronze,
        5 => PortWatchTier.Iron,
        _ => PortWatchTier.Standard
    };
}
