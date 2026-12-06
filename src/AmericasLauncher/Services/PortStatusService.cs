// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Services;

public sealed record RaceEntry(
    int Rank,
    string Name,
    bool HasRepo,
    string RepoUrl,
    string ScoreText,
    double Score,
    string Reached,
    string FpsText,
    string RenderText,
    string MemoryText,
    string RtText,
    string PlatformText,
    string GpuText,
    string Status,
    string ReportUrl);

public sealed record PortStatusReport(string UpdatedAt, RaceEntry? Leader, double Top3Average, IReadOnlyList<RaceEntry> Race);

/// <summary>
/// Offline-hardened Port Status stub. All remote fetches to external telemetry/status feeds are disabled.
/// </summary>
public sealed class PortStatusService
{
    public Task<PortStatusReport> FetchAsync(CancellationToken ct = default) =>
        Task.FromResult(new PortStatusReport(
            "OFFLINE BLINDADO (consultas remotas desativadas)",
            null,
            0.0,
            Array.Empty<RaceEntry>()));
}
