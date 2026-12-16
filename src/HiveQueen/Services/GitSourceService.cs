// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using HiveQueen.Models;

namespace HiveQueen.Services;

/// <summary>
/// Resolves a hybrid source input — either a local folder path (C:\...) OR a Git/GitHub URL
/// (https://... / http://... / git@...) — and safely fetches/clones into an isolated per-port
/// source directory (%LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;) using OpenSSL TLS and --no-tags.
/// </summary>
public static class GitSourceService
{
    public static bool IsGitUrl(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return false;
        var s = input.Trim();
        return s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("git@", StringComparison.OrdinalIgnoreCase)
            || s.EndsWith(".git", StringComparison.OrdinalIgnoreCase);
    }

    public static string? FindGitExe()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MinGit", "cmd", "git.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "cmd", "git.exe"),
            Path.Combine(Paths.OriginRoot, "Tools", "MinGit", "cmd", "git.exe"),
            Path.Combine(Paths.OriginRoot, "Tools", "Git", "cmd", "git.exe"),
            Path.Combine(AppContext.BaseDirectory, "Tools", "MinGit", "cmd", "git.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "cmd", "git.exe")
        };
        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }
        return DependencyService.ResolveOnPath("git.exe");
    }

    /// <summary>
    /// Builds safe Git TLS arguments (-c http.sslBackend=openssl plus explicit ca-bundle.crt path when running
    /// from portable/shared MinGit across different Windows user accounts).
    /// </summary>
    public static string BuildGitSslArgs(string gitExePath)
    {
        try
        {
            var cmdDir = Path.GetDirectoryName(gitExePath);
            var gitRoot = cmdDir != null ? Directory.GetParent(cmdDir)?.FullName : null;
            if (!string.IsNullOrWhiteSpace(gitRoot))
            {
                string[] caBundles =
                [
                    Path.Combine(gitRoot, "mingw64", "etc", "ssl", "certs", "ca-bundle.crt"),
                    Path.Combine(gitRoot, "mingw64", "ssl", "certs", "ca-bundle.crt"),
                    Path.Combine(gitRoot, "usr", "ssl", "certs", "ca-bundle.crt")
                ];
                foreach (var ca in caBundles)
                {
                    if (File.Exists(ca))
                        return $"-c http.sslBackend=openssl -c \"http.sslCAInfo={ca.Replace('\\', '/')}\"";
                }
            }
        }
        catch { /* fall back to default openssl flag */ }
        return "-c http.sslBackend=openssl";
    }

    /// <summary>
    /// Isolated Git source clone directory for a port: %LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;.
    /// </summary>
    public static string ManagedSourceDir(string portSlug) =>
        Paths.GetPortSourceDir(portSlug);

    /// <summary>
    /// Normalizes a Git URL to a browsable web URL (strips trailing .git, converts git@github.com:org/repo.git).
    /// </summary>
    public static string ToBrowserUrl(string? gitUrl)
    {
        if (string.IsNullOrWhiteSpace(gitUrl)) return "";
        var s = gitUrl.Trim();
        if (s.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase))
            s = "https://github.com/" + s["git@github.com:".Length..];
        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            s = s[..^4];
        return s;
    }

    /// <summary>
    /// Opens a port's Git repository URL in the user's default web browser (strictly on user click).
    /// </summary>
    public static bool OpenGitUrlInBrowser(string? gitUrl, out string? error)
    {
        error = null;
        var url = ToBrowserUrl(gitUrl);
        if (string.IsNullOrWhiteSpace(url) ||
            (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
             !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            error = Localizer.T("No Git repository URL is configured for this port.");
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Resolves the effective source input for a PortWatch port (user override if configured, else default Git URL)
    /// and clones/fetches it into %LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;.
    /// </summary>
    public static Task<string?> ResolveOrSyncPortAsync(
        string portSlug,
        string defaultGitUrl,
        AppConfig config,
        bool fetchUpdates,
        Action<string> log,
        CancellationToken ct = default)
    {
        var sourceInput = config.PortSourceOverrides.TryGetValue(portSlug, out var custom) && !string.IsNullOrWhiteSpace(custom)
            ? custom
            : defaultGitUrl;
        return ResolveOrSyncAsync(sourceInput, portSlug, fetchUpdates, log, ct);
    }

    /// <summary>
    /// Returns the short HEAD commit hash of a local Git repository, or null if unavailable.
    /// </summary>
    public static async Task<string?> GetHeadRevisionAsync(string repoDir)
    {
        if (string.IsNullOrWhiteSpace(repoDir) || !Directory.Exists(Path.Combine(repoDir, ".git")))
            return null;
        try
        {
            var git = FindGitExe();
            if (git == null) return null;
            var rev = (await ProcessRunner.RunAndCaptureAsync(git, "rev-parse --short HEAD", repoDir)).Trim();
            return rev.Length >= 7 && rev.Length <= 40 ? rev : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves a hybrid input (local path OR http(s) Git URL) into a local repository directory.
    /// If <paramref name="hybridInput"/> is a Git URL, clones or fetches into %LOCALAPPDATA%\HiveQueen\Sources\&lt;portSlug&gt;
    /// always using -c http.sslBackend=openssl and --no-tags.
    /// If it is a local folder and <paramref name="fetchUpdates"/> is true, runs a non-destructive git fetch.
    /// </summary>
    public static async Task<string?> ResolveOrSyncAsync(
        string hybridInput,
        string portKey,
        bool fetchUpdates,
        Action<string> log,
        CancellationToken ct = default)
    {
        var input = (hybridInput ?? "").Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(input))
        {
            log("[ERROR] Provide a local folder path (C:\\...) or Git URL (https://... / http://...).");
            return null;
        }

        var git = FindGitExe();

        if (IsGitUrl(input))
        {
            if (git == null)
            {
                log("[ERRO][GIT] Git não encontrado neste usuário/sistema. Instale Git for Windows ou use uma pasta local.");
                return null;
            }
            var sslArgs = BuildGitSslArgs(git);
            var targetDir = ManagedSourceDir(portKey);
            Directory.CreateDirectory(Path.GetDirectoryName(targetDir)!);

            if (!Directory.Exists(Path.Combine(targetDir, ".git")))
            {
                if (Directory.Exists(targetDir))
                    Directory.Delete(targetDir, recursive: true);
                log($"[GIT] Cloning {input} -> {targetDir}...");
                var rc = await ProcessRunner.RunAsync(
                    git,
                    $"{sslArgs} clone --no-tags --depth 50 \"{input}\" \"{targetDir}\"",
                    Path.GetDirectoryName(targetDir)!,
                    log,
                    ct);
                if (rc != 0)
                {
                    if (string.Equals(portKey, Paths.HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
                    {
                        var localFallback = Paths.ResolveOriginPath("HiveQueen-CNF-Fork");
                        if (File.Exists(Path.Combine(localFallback, "Cargo.toml")))
                        {
                            log($"[FALLBACK][LOCAL] Repositório remoto indisponível (DMCA/offline); usando fork local blindado: {localFallback}");
                            MirrorRepoWithoutTarget(localFallback, targetDir);
                            return targetDir;
                        }
                    }
                    if (string.Equals(portKey, Paths.HiveQueenVictorySlug, StringComparison.OrdinalIgnoreCase))
                    {
                        var localFallback = Paths.HiveQueenVictorySourceDir;
                        if (File.Exists(Path.Combine(localFallback, "Cargo.toml")))
                        {
                            log($"[FALLBACK][LOCAL] Repositório Codeberg indisponível/offline; usando fonte local blindada: {localFallback}");
                            MirrorRepoWithoutTarget(localFallback, targetDir);
                            return targetDir;
                        }
                    }
                    log($"[ERROR][GIT] git clone failed (exit code {rc}). Check internet connection and URL.");
                    return null;
                }
                log("[OK][GIT] Repository cloned into isolated source directory.");
                return targetDir;
            }
            else
            {
                log($"[GIT] Updating isolated source in {targetDir}...");
                await ProcessRunner.RunAsync(git, $"{sslArgs} remote set-url origin \"{input}\"", targetDir, log, ct);
                var rc = await ProcessRunner.RunAsync(git, $"{sslArgs} fetch origin --no-tags", targetDir, log, ct);
                if (rc != 0)
                {
                    log($"[WARN][GIT] git fetch returned exit code {rc} (continuing with existing local copy).");
                }
                else
                {
                    var resetRc = await ProcessRunner.RunAsync(git, "reset --hard FETCH_HEAD", targetDir, log, ct);
                    if (resetRc == 0)
                        log("[OK][GIT] Repository synchronized to latest upstream commit.");
                    else
                        log($"[WARN][GIT] git reset --hard FETCH_HEAD returned exit code {resetRc}.");
                }
                return targetDir;
            }
        }

        // Local directory mode
        if (!Directory.Exists(input))
        {
            log($"[ERROR] Local folder not found: {input}");
            return null;
        }

        if (fetchUpdates && Directory.Exists(Path.Combine(input, ".git")))
        {
            if (git == null)
            {
                log("[AVISO][GIT] Git não encontrado neste usuário; usando código-fonte local existente sem fetch.");
                return input;
            }

            // If the local source directory is read-only for this user (e.g. standard sandbox user reading C:\GTA 6 ORIGIN\HiveQueen-CNF-Fork),
            // mirror it into this user's isolated %LOCALAPPDATA%\HiveQueen\Sources\<portKey> before running git fetch!
            var fetchDir = input;
            if (!Paths.IsDirectoryWritable(input) || !Paths.IsDirectoryWritable(Path.Combine(input, ".git")))
            {
                var isolatedCopy = ManagedSourceDir(portKey);
                log($"[SANDBOX][GIT] Origem base ({input}) é somente leitura para contenção entre usuários. Sincronizando cópia isolada em {isolatedCopy}...");
                MirrorRepoWithoutTarget(input, isolatedCopy);
                fetchDir = isolatedCopy;
            }

            var sslArgs = BuildGitSslArgs(git);
            log($"[GIT] Fetching remote updates (git fetch --all --no-tags) in {fetchDir}...");
            var rc = await ProcessRunner.RunAsync(git, $"{sslArgs} fetch --all --no-tags", fetchDir, log, ct);
            if (rc == 0)
                log("[OK][GIT] Fetch completed (local changes preserved; review before merging/rebasing).");
            else
                log($"[WARN][GIT] git fetch returned exit code {rc} (offline or no remote).");
            return fetchDir;
        }

        return input;
    }

    private static void MirrorRepoWithoutTarget(string sourceRepo, string destRepo)
    {
        Directory.CreateDirectory(destRepo);
        foreach (var dir in Directory.EnumerateDirectories(sourceRepo, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceRepo, dir);
            var firstSeg = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (string.Equals(firstSeg, "target", StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.Combine(destRepo, rel));
        }
        foreach (var file in Directory.EnumerateFiles(sourceRepo, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceRepo, file);
            var firstSeg = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (string.Equals(firstSeg, "target", StringComparison.OrdinalIgnoreCase)) continue;
            var dst = Path.Combine(destRepo, rel);
            if (!File.Exists(dst) || File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(dst))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(file, dst, overwrite: true);
            }
        }
    }
}
