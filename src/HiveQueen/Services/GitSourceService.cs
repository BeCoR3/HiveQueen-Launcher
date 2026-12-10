// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace HiveQueen.Services;

/// <summary>
/// Resolves a hybrid source input — either a local folder path (C:\...) OR a Git/GitHub URL
/// (https://... / http://... / git@...) — and safely fetches/clones using OpenSSL TLS before
/// handing the local directory to SecurityService.RunPreBuildBreachGateAsync and Cargo.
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
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "cmd", "git.exe"),
            "git.exe"
        };
        foreach (var c in candidates)
        {
            if (c == "git.exe") return c;
            if (File.Exists(c)) return c;
        }
        return "git.exe";
    }

    public static string ManagedSourceDir(string portKey)
    {
        var safe = new string(portKey.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_').ToArray());
        if (string.IsNullOrWhiteSpace(safe)) safe = "custom";
        return Path.Combine(SecurityService.HiveQueenDataDir, "sources", safe);
    }

    /// <summary>
    /// Resolves a hybrid input (local path OR http(s) Git URL) into a local repository directory.
    /// If <paramref name="hybridInput"/> is a Git URL, clones or fetches into %LOCALAPPDATA%\HiveQueen\sources\<portKey>.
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
            log("[ERRO] Informe uma pasta local (C:\\...) ou URL Git (https://... / http://...).");
            return null;
        }

        var git = FindGitExe() ?? "git.exe";

        if (IsGitUrl(input))
        {
            var targetDir = ManagedSourceDir(portKey);
            Directory.CreateDirectory(Path.GetDirectoryName(targetDir)!);

            if (!Directory.Exists(Path.Combine(targetDir, ".git")))
            {
                if (Directory.Exists(targetDir))
                    Directory.Delete(targetDir, recursive: true);
                log($"[GIT] Clonando repositório {input} -> {targetDir}...");
                var rc = await ProcessRunner.RunAsync(
                    git,
                    $"-c http.sslBackend=openssl clone --depth 50 \"{input}\" \"{targetDir}\"",
                    Path.GetDirectoryName(targetDir)!,
                    log,
                    ct);
                if (rc != 0)
                {
                    log($"[ERRO][GIT] git clone falhou (código {rc}). Verifique se o Git está instalado e a URL está correta.");
                    return null;
                }
                log("[OK][GIT] Repositório clonado com sucesso.");
                return targetDir;
            }
            else
            {
                log($"[GIT] Atualizando repositório em {targetDir}...");
                await ProcessRunner.RunAsync(git, $"-c http.sslBackend=openssl remote set-url origin \"{input}\"", targetDir, log, ct);
                var rc = await ProcessRunner.RunAsync(git, "-c http.sslBackend=openssl fetch origin --no-tags", targetDir, log, ct);
                if (rc != 0)
                {
                    log($"[AVISO][GIT] git fetch retornou código {rc} (continuando com a cópia local existente).");
                }
                else
                {
                    await ProcessRunner.RunAsync(git, "merge --ff-only FETCH_HEAD", targetDir, log, ct);
                    log("[OK][GIT] Repositório sincronizado.");
                }
                return targetDir;
            }
        }

        // Local directory mode
        if (!Directory.Exists(input))
        {
            log($"[ERRO] Pasta local não encontrada: {input}");
            return null;
        }

        if (fetchUpdates && Directory.Exists(Path.Combine(input, ".git")))
        {
            log($"[GIT] Buscando atualizações remotas (git fetch --all --no-tags) em {input}...");
            var rc = await ProcessRunner.RunAsync(git, "-c http.sslBackend=openssl fetch --all --no-tags", input, log, ct);
            if (rc == 0)
                log("[OK][GIT] Fetch concluído (suas alterações locais foram preservadas; revise antes de fazer merge/rebase).");
            else
                log($"[AVISO][GIT] git fetch retornou código {rc} (offline ou sem remote).");
        }

        return input;
    }
}
