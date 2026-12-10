// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using HiveQueen.Models;

namespace HiveQueen.Services;

public enum SaveSyncMode
{
    AutoSync,
    Junction,
    Isolated
}

public sealed record PortSaveStatus(
    string PortSlug,
    string PortName,
    string? PortSaveDir,
    bool ExistsOnDisk,
    bool IsJunctionToVault,
    int FileCount,
    DateTime? LastWriteUtc,
    string StatusText);

public sealed record SaveSyncResult(
    bool Success,
    string PortSlug,
    string ModeUsed,
    int CopiedToVault,
    int CopiedToPort,
    int BackedUpFiles,
    string? BackupDir,
    string Message);

public sealed record VaultStats(
    string VaultPath,
    string BackupsPath,
    int FileCount,
    long TotalBytes,
    DateTime? LastWriteUtc);

/// <summary>
/// Central Shared Save Vault (%LOCALAPPDATA%\HiveQueen\SharedSaves).
/// Supports BOTH:
/// 1. NTFS Directory Junction linking (mklink /J) when a port supports a shared single save path.
/// 2. Safe bidirectional timestamp-preserving replication (SyncPortSaves) with automatic
///    timestamped backups in %LOCALAPPDATA%\HiveQueen\SharedSavesBackups before any overwrite.
/// </summary>
public static class SharedSaveService
{
    public static string VaultDir => Paths.SharedSavesDir;
    public static string BackupsDir => Paths.SharedSavesBackupsDir;

    /// <summary>Tolerance for filesystem timestamp comparisons (2 seconds).</summary>
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromSeconds(2);

    public static void EnsureVaultExists()
    {
        Directory.CreateDirectory(VaultDir);
        Directory.CreateDirectory(BackupsDir);

        // One-time read-only seed: if this user's isolated SharedSaves vault is completely empty
        // and C:\GTA 6 ORIGIN\SharedSaves exists (read-only), import initial saves into this user's vault.
        try
        {
            if (!Directory.EnumerateFiles(VaultDir, "*", SearchOption.AllDirectories).Any() &&
                Directory.Exists(Paths.ReadOnlySeedSavesDir))
            {
                foreach (var srcFile in Directory.EnumerateFiles(Paths.ReadOnlySeedSavesDir, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(Paths.ReadOnlySeedSavesDir, srcFile);
                    var dst = Path.Combine(VaultDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    File.Copy(srcFile, dst, overwrite: false);
                }
            }
        }
        catch { /* ignore seed errors if inaccessible */ }
    }

    public static SaveSyncMode ParseMode(string? mode) => (mode ?? "").Trim().ToLowerInvariant() switch
    {
        "junction" => SaveSyncMode.Junction,
        "isolated" => SaveSyncMode.Isolated,
        _ => SaveSyncMode.AutoSync
    };

    public static SaveSyncMode GetEffectiveMode(string portSlug, AppConfig config)
    {
        if (config.PortSaveModes != null &&
            config.PortSaveModes.TryGetValue(portSlug, out var perPort) &&
            !string.IsNullOrWhiteSpace(perPort) &&
            !string.Equals(perPort, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return ParseMode(perPort);
        }
        return ParseMode(config.SharedSaveMode);
    }

    /// <summary>Returns summary stats of the central Shared Save Vault.</summary>
    public static VaultStats GetVaultStats()
    {
        EnsureVaultExists();
        var count = 0;
        long bytes = 0;
        DateTime? latest = null;
        try
        {
            foreach (var f in Directory.EnumerateFiles(VaultDir, "*", SearchOption.AllDirectories))
            {
                var fi = new FileInfo(f);
                count++;
                bytes += fi.Length;
                if (latest == null || fi.LastWriteTimeUtc > latest.Value)
                    latest = fi.LastWriteTimeUtc;
            }
        }
        catch { /* ignore inaccessible files */ }
        return new VaultStats(VaultDir, BackupsDir, count, bytes, latest);
    }

    /// <summary>
    /// Discovers the active save directory on disk for a given port slug and install directory.
    /// Searches standard Xbox/Scarlett data\&lt;TITLE_ID&gt;\saves layouts as well as direct saves\ folders.
    /// Returns null if the port has not created a save folder yet.
    /// </summary>
    public static string? DiscoverPortSaveDir(string portSlug, string? installDir = null)
    {
        var safeSlug = Paths.SanitizeSlug(portSlug);
        var effectiveInstall = !string.IsNullOrWhiteSpace(installDir)
            ? installDir
            : Paths.GetPortInstallDir(safeSlug);

        var candidateRoots = new List<string> { effectiveInstall };

        // Also check common AppData roots some upstream ports create on first launch.
        if (string.Equals(safeSlug, Paths.HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
        {
            candidateRoots.Add(Paths.HiveQueenLarpDir);
        }
        else
        {
            candidateRoots.Add(Path.Combine(Paths.LocalAppData, safeSlug));
            if (safeSlug.Contains("larp", StringComparison.OrdinalIgnoreCase))
                candidateRoots.Add(Path.Combine(Paths.LocalAppData, "larp"));
            if (safeSlug.Contains("victory", StringComparison.OrdinalIgnoreCase))
                candidateRoots.Add(Path.Combine(Paths.LocalAppData, "victory"));
        }

        foreach (var root in candidateRoots.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // Layout 1: <root>\data\<TITLE_ID>\saves
            var dataDir = Path.Combine(root, "data");
            if (Directory.Exists(dataDir))
            {
                try
                {
                    foreach (var titleDir in Directory.EnumerateDirectories(dataDir))
                    {
                        var savesDir = Path.Combine(titleDir, "saves");
                        if (Directory.Exists(savesDir))
                            return savesDir;
                    }
                    // Layout 2: <root>\data\saves
                    var directDataSaves = Path.Combine(dataDir, "saves");
                    if (Directory.Exists(directDataSaves))
                        return directDataSaves;
                }
                catch { /* skip inaccessible */ }
            }

            // Layout 3: <root>\saves
            var directSaves = Path.Combine(root, "saves");
            if (Directory.Exists(directSaves))
                return directSaves;

            // Layout 4: <root>\userdata\saves or <root>\save
            var userDataSaves = Path.Combine(root, "userdata", "saves");
            if (Directory.Exists(userDataSaves))
                return userDataSaves;
        }

        return null;
    }

    /// <summary>
    /// Resolves the matching vault directory for a given port save directory.
    /// If <paramref name="portSaveDir"/> follows the Xbox layout ...\data\&lt;TITLE_ID&gt;\saves,
    /// maps cleanly to %LOCALAPPDATA%\HiveQueen\SharedSaves\&lt;TITLE_ID&gt;\saves so existing
    /// per-TitleID vault saves (e.g. SharedSaves\7952987A\saves) sync directly without nesting.
    /// </summary>
    public static string ResolveVaultTargetDir(string? portSaveDir)
    {
        EnsureVaultExists();
        if (!string.IsNullOrWhiteSpace(portSaveDir))
        {
            var norm = portSaveDir.TrimEnd('\\', '/');
            var leaf = Path.GetFileName(norm);
            var parent = Path.GetDirectoryName(norm);
            var parentName = string.IsNullOrWhiteSpace(parent) ? "" : Path.GetFileName(parent);
            if (string.Equals(leaf, "saves", StringComparison.OrdinalIgnoreCase) &&
                LooksLikeTitleId(parentName))
            {
                var target = Path.Combine(VaultDir, parentName, "saves");
                Directory.CreateDirectory(target);
                return target;
            }
        }
        return VaultDir;
    }

    private static bool LooksLikeTitleId(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length == 8 &&
        name.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

    /// <summary>Returns true if <paramref name="dirPath"/> is an NTFS Junction pointing inside VaultDir.</summary>
    public static bool IsJunctionToVault(string? dirPath)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return false;
        try
        {
            var di = new DirectoryInfo(dirPath);
            if (!di.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            var target = di.LinkTarget;
            if (string.IsNullOrWhiteSpace(target)) return false;
            var normalizedTarget = Path.GetFullPath(target).TrimEnd('\\');
            var normalizedVault = Path.GetFullPath(VaultDir).TrimEnd('\\');
            return string.Equals(normalizedTarget, normalizedVault, StringComparison.OrdinalIgnoreCase) ||
                   normalizedTarget.StartsWith(normalizedVault + "\\", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Links a port's save directory directly to %LOCALAPPDATA%\HiveQueen\SharedSaves using an NTFS
    /// Directory Junction (mklink /J). Safely backs up and merges any existing files into the vault first.
    /// </summary>
    public static SaveSyncResult LinkPortToVaultJunction(string portSlug, string portSaveDir, Action<string>? log = null)
    {
        EnsureVaultExists();
        var safeSlug = Paths.SanitizeSlug(portSlug);

        if (string.IsNullOrWhiteSpace(portSaveDir))
            return new SaveSyncResult(false, safeSlug, "junction", 0, 0, 0, null, "Port save directory is not specified.");

        var vaultTarget = ResolveVaultTargetDir(portSaveDir);

        if (IsJunctionToVault(portSaveDir))
        {
            log?.Invoke($"[SAVES][{safeSlug}] Already linked via NTFS Junction -> {vaultTarget}");
            return new SaveSyncResult(true, safeSlug, "junction", 0, 0, 0, null, Localizer.T("Linked to Vault"));
        }

        var copiedToVault = 0;
        var backedUp = 0;
        string? backupDir = null;

        try
        {
            if (Directory.Exists(portSaveDir))
            {
                var di = new DirectoryInfo(portSaveDir);
                if (di.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    // Remove stale junction pointing elsewhere (does not delete target files).
                    Directory.Delete(portSaveDir, recursive: false);
                }
                else
                {
                    // Merge newer files into the vault and back up the existing folder before replacing with a junction.
                    backupDir = CreateBackupFolder(safeSlug);
                    CopyDirectoryAll(portSaveDir, backupDir);
                    backedUp = CountFiles(backupDir);
                    copiedToVault = CopyNewerFiles(portSaveDir, vaultTarget, safeSlug, ref backupDir, ref backedUp, log);
                    Directory.Delete(portSaveDir, recursive: true);
                }
            }
            else
            {
                var parent = Path.GetDirectoryName(portSaveDir);
                if (!string.IsNullOrWhiteSpace(parent))
                    Directory.CreateDirectory(parent);
            }

            // Create NTFS Directory Junction (works without admin elevation on Windows NTFS).
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{portSaveDir}\" \"{vaultTarget}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc == null)
                return new SaveSyncResult(false, safeSlug, "junction", copiedToVault, 0, backedUp, backupDir, "Failed to start mklink.");

            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(10_000);

            if (proc.ExitCode != 0 || !IsJunctionToVault(portSaveDir))
            {
                // Restore from backup if junction creation failed!
                if (!string.IsNullOrWhiteSpace(backupDir) && Directory.Exists(backupDir) && !Directory.Exists(portSaveDir))
                    CopyDirectoryAll(backupDir, portSaveDir);
                var err = string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim();
                log?.Invoke($"[SAVES][{safeSlug}] mklink /J failed: {err}");
                return new SaveSyncResult(false, safeSlug, "junction", copiedToVault, 0, backedUp, backupDir, $"Junction failed: {err}");
            }

            log?.Invoke($"[SAVES][{safeSlug}] Linked via NTFS Junction -> {VaultDir}");
            return new SaveSyncResult(true, safeSlug, "junction", copiedToVault, 0, backedUp, backupDir, Localizer.T("Linked to Vault"));
        }
        catch (Exception ex)
        {
            log?.Invoke($"[SAVES][{safeSlug}] Junction error: {ex.Message}");
            return new SaveSyncResult(false, safeSlug, "junction", copiedToVault, 0, backedUp, backupDir, ex.Message);
        }
    }

    /// <summary>
    /// Safely synchronizes saves between %LOCALAPPDATA%\HiveQueen\SharedSaves and a port's save directory.
    /// - If <paramref name="preferJunction"/> is true, attempts NTFS Junction linking first, falling back to bidirectional copy.
    /// - Never overwrites newer save files with older ones.
    /// - Automatically creates a timestamped backup in %LOCALAPPDATA%\HiveQueen\SharedSavesBackups before overwriting any file.
    /// </summary>
    public static SaveSyncResult SyncPortSaves(
        string portSlug,
        string? portSaveDir = null,
        string? installDir = null,
        bool preferJunction = false,
        Action<string>? log = null)
    {
        EnsureVaultExists();
        var safeSlug = Paths.SanitizeSlug(portSlug);
        var resolvedDir = !string.IsNullOrWhiteSpace(portSaveDir)
            ? portSaveDir
            : DiscoverPortSaveDir(safeSlug, installDir);

        if (string.IsNullOrWhiteSpace(resolvedDir))
        {
            return new SaveSyncResult(
                true,
                safeSlug,
                "pending",
                0,
                0,
                0,
                null,
                Localizer.T("Not run yet"));
        }

        if (IsJunctionToVault(resolvedDir))
        {
            return new SaveSyncResult(
                true,
                safeSlug,
                "junction",
                0,
                0,
                0,
                null,
                Localizer.T("Linked to Vault"));
        }

        if (preferJunction)
        {
            var jRes = LinkPortToVaultJunction(safeSlug, resolvedDir, log);
            if (jRes.Success) return jRes;
            log?.Invoke($"[SAVES][{safeSlug}] Falling back to safe bidirectional auto-sync...");
        }

        try
        {
            Directory.CreateDirectory(resolvedDir);
            var vaultTarget = ResolveVaultTargetDir(resolvedDir);
            string? backupDir = null;
            var backedUp = 0;

            var toVault = CopyNewerFiles(resolvedDir, vaultTarget, safeSlug, ref backupDir, ref backedUp, log);
            var toPort = CopyNewerFiles(vaultTarget, resolvedDir, safeSlug, ref backupDir, ref backedUp, log);

            var msg = (toVault == 0 && toPort == 0)
                ? Localizer.T("Synced")
                : string.Format(Localizer.T("Saves synchronized ({n0} to vault, {n1} to port)."), toVault, toPort);

            log?.Invoke($"[SAVES][{safeSlug}] Sync complete: {toVault} -> vault, {toPort} -> port, {backedUp} backed up.");
            return new SaveSyncResult(true, safeSlug, "auto-sync", toVault, toPort, backedUp, backupDir, msg);
        }
        catch (Exception ex)
        {
            log?.Invoke($"[SAVES][{safeSlug}] Sync error: {ex.Message}");
            return new SaveSyncResult(false, safeSlug, "auto-sync", 0, 0, 0, null, ex.Message);
        }
    }

    /// <summary>Syncs HiveQueen-Larp plus every PortWatch port whose save folder exists on disk.</summary>
    public static IReadOnlyList<SaveSyncResult> SyncAllPorts(
        IEnumerable<PortWatchEntry> ports,
        bool preferJunction = false,
        Action<string>? log = null)
    {
        EnsureVaultExists();
        var results = new List<SaveSyncResult>();
        var seenSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Always include featured HiveQueen-Larp first.
        seenSlugs.Add(Paths.HiveQueenLarpSlug);
        results.Add(SyncPortSaves(Paths.HiveQueenLarpSlug, null, Paths.HiveQueenLarpDir, preferJunction, log));

        foreach (var port in ports)
        {
            if (!seenSlugs.Add(port.Slug)) continue;
            results.Add(SyncPortSaves(port.Slug, null, port.IsolatedInstallDir, preferJunction, log));
        }
        return results;
    }

    /// <summary>Returns the current save status for HiveQueen-Larp and all PortWatch ports for display in SaveView.</summary>
    public static IReadOnlyList<PortSaveStatus> GetAllPortSaveStatuses(IEnumerable<PortWatchEntry> ports)
    {
        EnsureVaultExists();
        var list = new List<PortSaveStatus>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddStatus(string slug, string name, string installDir)
        {
            if (!seen.Add(slug)) return;
            var saveDir = DiscoverPortSaveDir(slug, installDir);
            if (string.IsNullOrWhiteSpace(saveDir) || !Directory.Exists(saveDir))
            {
                list.Add(new PortSaveStatus(slug, name, null, false, false, 0, null, Localizer.T("Not run yet")));
                return;
            }
            var isJunction = IsJunctionToVault(saveDir);
            var (count, latest) = InspectDir(saveDir);
            var statusText = isJunction
                ? Localizer.T("Linked to Vault")
                : Localizer.T("Synced");
            list.Add(new PortSaveStatus(slug, name, saveDir, true, isJunction, count, latest, statusText));
        }

        AddStatus(Paths.HiveQueenLarpSlug, "HiveQueen-Larp", Paths.HiveQueenLarpDir);
        foreach (var port in ports)
            AddStatus(port.Slug, port.Name, port.IsolatedInstallDir);

        return list;
    }

    /// <summary>Safe async helper to call right before launching any port.</summary>
    public static Task<SaveSyncResult> PreLaunchSyncAsync(
        string portSlug,
        string? installDir,
        AppConfig config,
        Action<string>? log = null)
    {
        var mode = GetEffectiveMode(portSlug, config);
        if (!config.AutoSyncSavesOnLaunch || mode == SaveSyncMode.Isolated)
            return Task.FromResult(new SaveSyncResult(true, portSlug, "isolated", 0, 0, 0, null, "Auto-sync disabled."));

        return Task.Run(() => SyncPortSaves(portSlug, null, installDir, preferJunction: mode == SaveSyncMode.Junction, log));
    }

    /// <summary>Safe async helper to call right after any port exits so newly written saves enter the vault.</summary>
    public static Task<SaveSyncResult> PostLaunchSyncAsync(
        string portSlug,
        string? installDir,
        AppConfig config,
        Action<string>? log = null)
    {
        var mode = GetEffectiveMode(portSlug, config);
        if (!config.AutoSyncSavesOnLaunch || mode == SaveSyncMode.Isolated)
            return Task.FromResult(new SaveSyncResult(true, portSlug, "isolated", 0, 0, 0, null, "Auto-sync disabled."));

        return Task.Run(() => SyncPortSaves(portSlug, null, installDir, preferJunction: mode == SaveSyncMode.Junction, log));
    }

    // ---------------------------------------------------------------- internal helpers

    private static string CreateBackupFolder(string safeSlug)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var dir = Path.Combine(BackupsDir, $"{safeSlug}_{stamp}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static int CopyNewerFiles(
        string srcRoot,
        string dstRoot,
        string safeSlug,
        ref string? backupDir,
        ref int backedUpCount,
        Action<string>? log)
    {
        if (!Directory.Exists(srcRoot)) return 0;
        var copied = 0;

        foreach (var srcFile in Directory.EnumerateFiles(srcRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(srcRoot, srcFile);
            var dstFile = Path.Combine(dstRoot, rel);
            var srcInfo = new FileInfo(srcFile);

            if (File.Exists(dstFile))
            {
                var dstInfo = new FileInfo(dstFile);
                // Only overwrite if source is strictly newer (beyond tolerance).
                if (srcInfo.LastWriteTimeUtc <= dstInfo.LastWriteTimeUtc + TimestampTolerance)
                    continue;

                // Always back up the file being overwritten!
                backupDir ??= CreateBackupFolder(safeSlug);
                var backupTarget = Path.Combine(backupDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(backupTarget)!);
                File.Copy(dstFile, backupTarget, overwrite: true);
                backedUpCount++;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(dstFile)!);
            File.Copy(srcFile, dstFile, overwrite: true);
            File.SetLastWriteTimeUtc(dstFile, srcInfo.LastWriteTimeUtc);
            copied++;
        }

        if (backedUpCount > 0 && backupDir != null)
            log?.Invoke($"[SAVES][{safeSlug}] Safety backup saved to: {backupDir}");

        return copied;
    }

    private static void CopyDirectoryAll(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var file in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(srcDir, file);
            var target = Path.Combine(dstDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static int CountFiles(string dir) =>
        Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count() : 0;

    private static (int Count, DateTime? LatestUtc) InspectDir(string dir)
    {
        var count = 0;
        DateTime? latest = null;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                count++;
                var wt = File.GetLastWriteTimeUtc(f);
                if (latest == null || wt > latest.Value) latest = wt;
            }
        }
        catch { /* ignore */ }
        return (count, latest);
    }
}
