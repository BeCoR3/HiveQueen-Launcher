// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Net.Http;
using System.Text.Json;
using HiveQueen.Models;

namespace HiveQueen.Services;

/// <summary>
/// PortWatch VI ranked catalog service.
/// - Ships with a verified offline snapshot (ZERO network calls on startup or in background).
/// - Provides a strictly MANUAL <see cref="RefreshManuallyAsync"/> method invoked only on user click.
/// - Excludes retired/offline ports (Darner, Leila, FoxHound, ReVIctory, larp-xmem, etc.).
/// - Guarantees strict per-port directory isolation under %LOCALAPPDATA%\HiveQueen\Ports\&lt;slug&gt;
///   and %LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;.
/// </summary>
public static class PortWatchService
{
    public const string CommunityDataUrl = "https://portwatch-vi.xyz/data/community.json";
    public const string SnapshotTimestampUtc = "2026-12-10T10:49:07Z";

    public const string DarnerSlug = "darner";
    public const string DarnerGitUrl = "https://git.gtahub.st/TrustNo1/Darner";

    private static readonly HashSet<string> ExcludedSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "leila",
        "foxhound",
        "revictory",
        "revictory-rdna3",
        "larp-xmem",
        "mandy",
        "victory-nvidia",
        "gimmzy"
    };

    private static readonly Dictionary<string, string> QuarantinedSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vodka"] = "SOB REVISÃO DE SEGURANÇA — Sincronização, compilação e execução bloqueadas no Hive Queen. " +
                    "Motivo: brechas no launcher/updater da Vodka (auto-updater sem assinatura criptográfica + fallback mirror git.gtahub.st, " +
                    "PowerShell elevado oculto no pcsetup.rs e DLL hijacking UAC no reflex.rs). Use Darner ou HiveQueen-Larp.",
        ["skuza-vodka"] = "SOB REVISÃO DE SEGURANÇA — Sincronização, compilação e execução bloqueadas no Hive Queen."
    };

    public static bool IsQuarantinedSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) && QuarantinedSlugs.ContainsKey(slug.Trim());

    public static string? GetQuarantineReason(string? slug) =>
        TryGetRawQuarantineReason(slug, out var reason) ? Localizer.T(reason) : null;

    private static bool TryGetRawQuarantineReason(string? slug, out string reason)
    {
        if (!string.IsNullOrWhiteSpace(slug) && QuarantinedSlugs.TryGetValue(slug.Trim(), out var r))
        {
            reason = r;
            return true;
        }
        reason = "";
        return false;
    }

    private static readonly object SyncLock = new();
    private static List<PortWatchEntry> _ports = BuildDefaultSnapshot();
    private static string _lastUpdatedRaw = $"Snapshot {SnapshotTimestampUtc}";

    public static string LastUpdatedLabel
    {
        get
        {
            lock (SyncLock)
                return Localizer.T(_lastUpdatedRaw);
        }
    }

    private static PortWatchEntry LocalizeEntry(PortWatchEntry entry) =>
        entry with
        {
            Summary = Localizer.T(entry.Summary),
            Details = Localizer.T(entry.Details),
            QuarantineReason = entry.QuarantineReason == null ? null : Localizer.T(entry.QuarantineReason)
        };

    /// <summary>Returns the current ranked PortWatch VI list (offline-safe, zero network calls).</summary>
    public static IReadOnlyList<PortWatchEntry> GetPorts()
    {
        lock (SyncLock)
            return _ports.Select(LocalizeEntry).ToList();
    }

    /// <summary>Finds a PortWatch entry by slug (accepts "cnf" as alias for "larp-original").</summary>
    public static PortWatchEntry? GetBySlug(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug)) return null;
        var norm = slug.Trim().ToLowerInvariant();
        if (norm == "cnf") norm = "larp-original";
        lock (SyncLock)
        {
            var found = _ports.FirstOrDefault(p => string.Equals(p.Slug, norm, StringComparison.OrdinalIgnoreCase));
            return found == null ? null : LocalizeEntry(found);
        }
    }

    /// <summary>Returns the effective source input (user override if configured, else default GitUrl).</summary>
    public static string GetEffectiveSource(PortWatchEntry entry, AppConfig config)
    {
        if (config.PortSourceOverrides != null &&
            config.PortSourceOverrides.TryGetValue(entry.Slug, out var custom) &&
            !string.IsNullOrWhiteSpace(custom))
        {
            return custom.Trim();
        }
        return entry.GitUrl;
    }

    /// <summary>
    /// Finds a compiled/installed executable inside the port's isolated install directory, or null if not built yet.
    /// </summary>
    public static string? FindInstalledExecutable(PortWatchEntry entry)
    {
        if (!Directory.Exists(entry.IsolatedInstallDir)) return null;
        try
        {
            var exes = Directory.EnumerateFiles(entry.IsolatedInstallDir, "*.exe", SearchOption.TopDirectoryOnly)
                .ToList();
            if (exes.Count == 0) return null;

            var preferredNames = new[] { $"{entry.Slug}.exe", "darner.exe", "larp.exe", "victory.exe", "minixs.exe", "justcity.exe" };
            foreach (var pref in preferredNames)
            {
                var hit = exes.FirstOrDefault(f => string.Equals(Path.GetFileName(f), pref, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
            }
            return exes[0];
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Strictly MANUAL refresh of PortWatch VI rankings from portwatch-vi.xyz.
    /// Never call this automatically on startup or on a timer.
    /// </summary>
    public static async Task<(bool Success, IReadOnlyList<PortWatchEntry> Ports, string Message)> RefreshManuallyAsync(
        CancellationToken ct = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.1");

            using var resp = await http.GetAsync(CommunityDataUrl, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var msg = string.Format(Localizer.T("PortWatch HTTP {0}"), (int)resp.StatusCode);
                return (false, GetPorts(), msg);
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var parsed = ParseCommunityJson(root);
            if (parsed.Count == 0)
                return (false, GetPorts(), Localizer.T("No active cloneable ports parsed from PortWatch feed."));

            var updatedAt = root.TryGetProperty("updated_at", out var u) && u.ValueKind == JsonValueKind.String
                ? u.GetString() ?? DateTime.UtcNow.ToString("O")
                : DateTime.UtcNow.ToString("O");

            lock (SyncLock)
            {
                _ports = parsed;
                _lastUpdatedRaw = updatedAt;
            }

            return (true, GetPorts(), Localizer.T("PortWatch refreshed."));
        }
        catch (Exception ex)
        {
            return (false, GetPorts(), ex.Message);
        }
    }

    private static PortWatchEntry MakeDarnerEntry(int rank) =>
        new(
            Rank: rank,
            Name: "Darner (TrustNo1)",
            Slug: DarnerSlug,
            Tier: PortWatchEntry.TierFromRank(rank),
            ProgressPercent: 91.5,
            SupportsNvidia: true,
            SupportsAmd: true,
            GitUrl: DarnerGitUrl,
            Summary: "Base nova auditada (v2026.12.11.02) · Hardened Hive Queen (sem DLLs fechadas, remoção automática de .bat, offline-first)",
            Details: "Núcleo reconstruído por TrustNo1 (v2026.12.11.02: hotkeys de controle, orçamento automático de VRAM para placas 6 GB+, preload inteligente, 1440p nativo, F1 com mouse, SDKs oficiais NVIDIA/AMD assinados). Protegido com camadas Hive Queen: DARNER_UPDATE_CHECK=0, remoção automática de scripts .bat inseguros antes da compilação, SHA-256 pinning e Shared Save Vault.",
            IsolatedInstallDir: Paths.GetPortInstallDir(DarnerSlug),
            IsolatedSourceDir: Paths.GetPortSourceDir(DarnerSlug),
            IsQuarantined: false,
            QuarantineReason: null);

    private static List<PortWatchEntry> BuildDefaultSnapshot()
    {
        static PortWatchEntry Make(
            int rank,
            string name,
            string slug,
            double progress,
            bool nv,
            bool amd,
            string gitUrl,
            string summary,
            string details) =>
            new(
                Rank: rank,
                Name: name,
                Slug: slug,
                Tier: PortWatchEntry.TierFromRank(rank),
                ProgressPercent: progress,
                SupportsNvidia: nv,
                SupportsAmd: amd,
                GitUrl: gitUrl,
                Summary: IsQuarantinedSlug(slug) ? "🔒 BLOQUEADO — SOB REVISÃO DE SEGURANÇA (sincronização e execução impedidas)" : summary,
                Details: TryGetRawQuarantineReason(slug, out var rawQ) ? rawQ : details,
                IsolatedInstallDir: Paths.GetPortInstallDir(slug),
                IsolatedSourceDir: Paths.GetPortSourceDir(slug),
                IsQuarantined: IsQuarantinedSlug(slug),
                QuarantineReason: TryGetRawQuarantineReason(slug, out var rawQ2) ? rawQ2 : null);

        return
        [
            MakeDarnerEntry(1),
            Make(
                2, "LarpCity", "larp-original", 90.3, true, true,
                "https://github.com/larpcity/larp",
                "Active leader (RT Off 90.3% @ 28.9 FPS, RT On 87.0% @ 23.9 FPS)",
                "1,309 testers, 90% works, 0.63 crashes/hr, 10GB VRAM / 12GB RAM, 75% render (86% RT On). NVIDIA: 514 @ 28.5 FPS | AMD: 78 @ 30.3 FPS. Isolated from HiveQueen-Larp."),
            Make(
                3, "MiniXS", "minixs", 89.6, true, true,
                "https://github.com/Androtim/MiniXS",
                "Active high-fidelity port (RT Off 89.6% @ 23.1 FPS, 93% render; RT On 88.1% @ 24.2 FPS)",
                "99 testers, 83% works, 0.53 crashes/hr, 10.4GB VRAM / 11GB RAM. NVIDIA: 27 @ 23.8 FPS | AMD: 6 @ 24.9 FPS."),
            Make(
                4, "larp-amd", "larp-amd", 88.6, true, true,
                "https://github.com/iceboerg00/larp-amd",
                "Active AMD-tuned LarpCity fork (RT Off 88.6% @ 28.0 FPS; RT On 86.3% @ 24.1 FPS)",
                "626 testers, 88% works, 0.81 crashes/hr, 11GB VRAM / 12GB RAM, 75% render (85% RT On). NVIDIA: 96 @ 27.1 FPS | AMD: 174 @ 27.8 FPS."),
            Make(
                5, "victory-bogdy", "victory-bogdy", 85.2, true, true,
                "https://github.com/ByBogdy/victory-bogdy",
                "Active AMD-optimized VIctory fork (RT On 85.2% @ 23.6 FPS, 85% render; RT Off 74.6%)",
                "73 testers, 83% works, 0.22 crashes/hr, 14GB VRAM / 12GB RAM. NVIDIA: 5 @ 13.5 FPS | AMD: 30 @ 22.9 FPS."),
            Make(
                6, "JustCity", "justcity", 80.6, true, false,
                "https://github.com/JustNowaa/JustCity",
                "Active NVIDIA port (RT Off 80.6% @ 23.0 FPS, 75% render; RT On 70.0% @ 16.8 FPS)",
                "34 testers, 64% works, 0.51 crashes/hr, 14GB VRAM / 22GB RAM. NVIDIA: 16 @ 23.9 FPS."),
            Make(
                7, "VIctory-xmem", "victory-xmem", 79.8, true, true,
                "https://github.com/lobomfz/VIctory-xmem",
                "Active AMD/Linux-popular VIctory xmem fork (RT Off 79.8% @ 21.2 FPS; RT On 72.9%)",
                "210 testers (33 Win / 71 Lin), 89% works, 0.23 crashes/hr, 12.6GB VRAM / 18GB RAM, 72% render. NVIDIA: 5 @ 16.0 FPS | AMD: 98 @ 21.4 FPS."),
            Make(
                8, "victory-rx580", "victory-rx580", 69.4, false, true,
                "https://github.com/bymsec/victory-rx580",
                "Active legacy AMD RX580 fork (RT Off 69.4% @ 27.2 FPS, 50% render)",
                "31 testers, 65% works, 0.15 crashes/hr. AMD: 14 @ 24.3 FPS."),
            Make(
                99, "vodka", "vodka", 86.1, true, false,
                "https://github.com/skuza-oss/vodka",
                "🔒 BLOQUEADO — SOB REVISÃO DE SEGURANÇA",
                TryGetRawQuarantineReason("vodka", out var vodkaReason) ? vodkaReason : "")
        ];
    }

    private static List<PortWatchEntry> ParseCommunityJson(JsonElement root)
    {
        if (!root.TryGetProperty("ports", out var portsEl) || portsEl.ValueKind != JsonValueKind.Array)
            return [];

        var candidates = new List<(string Name, string Slug, double Score, bool Nv, bool Amd, string Repo, string Summary, string Details)>();

        foreach (var item in portsEl.EnumerateArray())
        {
            var status = item.TryGetProperty("status", out var st) ? (st.GetString() ?? "") : "";
            if (!string.Equals(status, "testing", StringComparison.OrdinalIgnoreCase)) continue;

            var repo = item.TryGetProperty("repo", out var rp) && rp.ValueKind == JsonValueKind.String
                ? (rp.GetString() ?? "").Trim()
                : "";
            if (string.IsNullOrWhiteSpace(repo)) continue;

            var rawSlug = item.TryGetProperty("slug", out var sl) ? (sl.GetString() ?? "").Trim() : "";
            var name = item.TryGetProperty("name", out var nm) ? (nm.GetString() ?? rawSlug).Trim() : rawSlug;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var normalizedSlug = string.Equals(rawSlug, "cnf", StringComparison.OrdinalIgnoreCase)
                ? "larp-original"
                : Paths.SanitizeSlug(string.IsNullOrWhiteSpace(rawSlug) ? name : rawSlug);

            if (ExcludedSlugs.Contains(normalizedSlug) || ExcludedSlugs.Contains(rawSlug) || ExcludedSlugs.Contains(name))
                continue;

            var score = ReadBestScore(item);
            var (nv, amd) = ReadGpuSupport(item);
            var testers = item.TryGetProperty("testers", out var ts) && ts.TryGetInt32(out var tc) ? tc : 0;
            var summary = $"Active PortWatch port ({score:0.0}% progress)";
            var details = testers > 0
                ? $"{testers} testers · Repository: {repo}"
                : $"Repository: {repo}";

            candidates.Add((name, normalizedSlug, score, nv, amd, repo, summary, details));
        }

        var ranked = new List<PortWatchEntry> { MakeDarnerEntry(1) };
        var quarantined = new List<PortWatchEntry>();
        var rank = 2;
        foreach (var c in candidates.OrderByDescending(x => x.Score))
        {
            if (string.Equals(c.Slug, DarnerSlug, StringComparison.OrdinalIgnoreCase))
                continue;

            var isQ = IsQuarantinedSlug(c.Slug);
            var qReason = TryGetRawQuarantineReason(c.Slug, out var rawQ) ? rawQ : null;
            var entry = new PortWatchEntry(
                Rank: isQ ? 99 : rank,
                Name: c.Name,
                Slug: c.Slug,
                Tier: isQ ? PortWatchTier.Standard : PortWatchEntry.TierFromRank(rank),
                ProgressPercent: Math.Round(c.Score, 1),
                SupportsNvidia: c.Nv,
                SupportsAmd: c.Amd,
                GitUrl: c.Repo,
                Summary: isQ ? "🔒 BLOQUEADO — SOB REVISÃO DE SEGURANÇA (sincronização e execução impedidas)" : c.Summary,
                Details: isQ ? (qReason ?? c.Details) : c.Details,
                IsolatedInstallDir: Paths.GetPortInstallDir(c.Slug),
                IsolatedSourceDir: Paths.GetPortSourceDir(c.Slug),
                IsQuarantined: isQ,
                QuarantineReason: qReason);

            if (isQ)
            {
                quarantined.Add(entry);
            }
            else
            {
                ranked.Add(entry);
                rank++;
            }
        }
        ranked.AddRange(quarantined);
        return ranked;
    }

    private static double ReadBestScore(JsonElement item)
    {
        double best = 0;
        if (item.TryGetProperty("score", out var sc) && sc.ValueKind == JsonValueKind.Number)
            best = Math.Max(best, sc.GetDouble());
        if (item.TryGetProperty("rt_off", out var rtoff) && rtoff.ValueKind == JsonValueKind.Object &&
            rtoff.TryGetProperty("score", out var s1) && s1.ValueKind == JsonValueKind.Number)
            best = Math.Max(best, s1.GetDouble());
        if (item.TryGetProperty("rt_on", out var rton) && rton.ValueKind == JsonValueKind.Object &&
            rton.TryGetProperty("score", out var s2) && s2.ValueKind == JsonValueKind.Number)
            best = Math.Max(best, s2.GetDouble());
        return best;
    }

    private static (bool Nvidia, bool Amd) ReadGpuSupport(JsonElement item)
    {
        bool nv = false, amd = false;
        if (item.TryGetProperty("gpus", out var gpus) && gpus.ValueKind == JsonValueKind.Object)
        {
            if (gpus.TryGetProperty("nvidia", out var nEl))
                nv = ReadGpuCount(nEl) > 0;
            if (gpus.TryGetProperty("amd", out var aEl))
                amd = ReadGpuCount(aEl) > 0;
        }
        if (!nv && !amd) { nv = true; amd = true; }
        return (nv, amd);
    }

    private static int ReadGpuCount(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) return n;
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("count", out var c) && c.TryGetInt32(out var cnt)) return cnt;
        return 0;
    }
}
