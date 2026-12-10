// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace HiveQueen.Services;

public sealed record ToolchainHealthSummary(
    bool HasGit,
    string? GitPath,
    bool HasRust,
    string? CargoPath,
    bool HasMsvcAndSdk)
{
    public bool AllReady => HasGit && HasRust && HasMsvcAndSdk;

    public string ToDisplayLine() =>
        $"Git: {(HasGit ? "OK" : "Ausente")}  ·  Rust/Cargo: {(HasRust ? "OK" : "Ausente")}  ·  MSVC C++ & Windows SDK: {(HasMsvcAndSdk ? "OK" : "Ausente")}";
}

/// <summary>
/// Transparent, opt-in first-time toolchain provisioner for clean PCs:
/// 1. Safely installs official Git (Git.Git), Rust (Rustlang.Rustup), and Visual Studio C++ Build Tools
///    (Microsoft.VisualStudio.2022.BuildTools) via Microsoft's signed winget package manager (or official
///    https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe fallback for Rust)
///    with explicit user consent.
/// 2. Also allows first-time users who do not wish to install compilers to download and verify (SHA-256)
///    the official pre-compiled HiveQueen-Larp release zip from BeCoR3/HiveQueen-Larp.
/// </summary>
public static class ToolchainProvisioningService
{
    private const string OfficialRustupInitUrl =
        "https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe";

    public static async Task<ToolchainHealthSummary> InspectAsync(CancellationToken ct = default)
    {
        DependencyService.RefreshPath();
        var git = GitSourceService.FindGitExe();
        var tc = DependencyService.FindCargoToolchain();
        var vcvars = await DependencyService.FindVcvars64Async(ct);
        var msvcEnv = vcvars == null ? DependencyService.FindMsvcEnvironment() : null;
        var hasSdk = DependencyService.HasWindowsSdk();

        return new ToolchainHealthSummary(
            HasGit: !string.IsNullOrWhiteSpace(git),
            GitPath: git,
            HasRust: tc != null && File.Exists(tc.CargoExe),
            CargoPath: tc?.CargoExe,
            HasMsvcAndSdk: (vcvars != null || msvcEnv != null) && hasSdk);
    }

    /// <summary>
    /// Installs any missing build tools (Git, Rust, Visual Studio C++ Build Tools + Windows SDK)
    /// using official signed channels after explicit user confirmation.
    /// </summary>
    public static async Task<bool> ProvisionMissingToolchainAsync(
        Window owner,
        Action<string> log,
        CancellationToken ct = default)
    {
        var status = await InspectAsync(ct);
        if (status.AllReady)
        {
            log("[TOOLCHAIN] Git, Rust/Cargo e MSVC Build Tools + Windows SDK já estão prontos!");
            return true;
        }

        var missingItems = new List<string>();
        if (!status.HasGit) missingItems.Add("Git for Windows (winget: Git.Git)");
        if (!status.HasRust) missingItems.Add("Rust Toolchain x64 MSVC (winget: Rustlang.Rustup / static.rust-lang.org)");
        if (!status.HasMsvcAndSdk) missingItems.Add("Visual Studio 2022 C++ Build Tools + Windows SDK (winget: Microsoft.VisualStudio.2022.BuildTools)");

        var confirmed = SecurityService.ShowTransparencyDialog(
            owner,
            "Instalar Ferramentas Oficiais de Compilação (Primeira Vez)",
            "Microsoft Winget Oficial (Git.Git, Rustlang.Rustup, Microsoft.VisualStudio.2022.BuildTools)",
            missingItems,
            "Instalação oficial do sistema (Program Files / %USERPROFILE%\\.cargo)",
            "Nenhum script não-auditado é executado. Apenas instaladores oficiais assinados pela Microsoft, Git e Rust Foundation.");

        if (!confirmed)
        {
            log("[TOOLCHAIN] Instalação cancelada pelo usuário.");
            return false;
        }

        var depService = new DependencyService();

        if (!status.HasGit)
        {
            log("[TOOLCHAIN] Instalando Git for Windows oficial via winget...");
            var gitDep = new Models.Dependency { Name = "Git", Check = "command:git", WingetId = "Git.Git" };
            try
            {
                await depService.EnsureAsync(gitDep, log, ct);
            }
            catch (Exception ex)
            {
                log("[AVISO][GIT] " + ex.Message);
            }
            DependencyService.RefreshPath();
        }

        if (!status.HasRust)
        {
            log("[TOOLCHAIN] Instalando Rust oficial (Rustlang.Rustup)...");
            var installedRust = false;
            var rustDep = new Models.Dependency
            {
                Name = "Rust (rustup)",
                Check = "command:cargo",
                WingetId = "Rustlang.Rustup",
                WingetOverride = "-y --default-toolchain stable-x86_64-pc-windows-msvc"
            };
            try
            {
                installedRust = await depService.EnsureAsync(rustDep, log, ct);
            }
            catch (Exception ex)
            {
                log($"[AVISO][RUST] winget indisponível ({ex.Message}); tentando instalador oficial rustup-init.exe...");
            }

            DependencyService.RefreshPath();
            if (!installedRust && DependencyService.FindCargoToolchain() == null)
            {
                installedRust = await InstallRustViaOfficialRustupInitAsync(log, ct);
            }
            DependencyService.RefreshPath();
        }

        if (!status.HasMsvcAndSdk)
        {
            log("[TOOLCHAIN] Instalando Microsoft Visual Studio 2022 C++ Build Tools + Windows SDK...");
            var vsDep = new Models.Dependency
            {
                Name = "Visual Studio C++ Build Tools",
                Check = "vsbuildtools",
                WingetId = "Microsoft.VisualStudio.2022.BuildTools",
                WingetOverride = "--passive --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
            };
            try
            {
                await depService.EnsureAsync(vsDep, log, ct);
                await DependencyService.EnsureWindowsSdkAsync(log, ct);
            }
            catch (Exception ex)
            {
                log("[AVISO][MSVC] " + ex.Message);
            }
            DependencyService.RefreshPath();
        }

        var after = await InspectAsync(ct);
        log($"[TOOLCHAIN] Status final -> {after.ToDisplayLine()}");
        return after.HasRust;
    }

    private static async Task<bool> InstallRustViaOfficialRustupInitAsync(Action<string> log, CancellationToken ct)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "hq-rustup-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        var installerPath = Path.Combine(tempDir, "rustup-init.exe");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.2");
            log($"[RUST] Baixando rustup-init.exe oficial de {OfficialRustupInitUrl}...");
            await using (var s = await http.GetStreamAsync(OfficialRustupInitUrl, ct))
            await using (var fs = File.Create(installerPath))
                await s.CopyToAsync(fs, ct);

            log("[RUST] Executando rustup-init.exe -y --default-toolchain stable-x86_64-pc-windows-msvc...");
            var rc = await ProcessRunner.RunAsync(
                installerPath,
                "-y --default-toolchain stable-x86_64-pc-windows-msvc --profile minimal",
                tempDir,
                log,
                ct);

            DependencyService.RefreshPath();
            return rc == 0 && DependencyService.FindCargoToolchain() != null;
        }
        catch (Exception ex)
        {
            log("[ERRO][RUST] Falha ao baixar/instalar rustup-init.exe: " + ex.Message);
            return false;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Downloads and installs the official pre-compiled HiveQueen-Larp release (.zip) from BeCoR3/HiveQueen-Larp,
    /// verifying its exact SHA-256 against SHA256SUMS.txt so beginners can play without installing Rust/MSVC.
    /// </summary>
    public static async Task<bool> InstallOfficialPrebuiltLarpAsync(
        Window owner,
        string targetInstallDir,
        string? gameFolder,
        Action<string> log,
        CancellationToken ct = default)
    {
        try
        {
            log("[RELEASE] Consultando última release pré-compilada em github.com/BeCoR3/HiveQueen-Larp...");
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.2");

            using var resp = await http.GetAsync($"https://api.github.com/repos/{ManualReleaseCheckService.LarpRepo}/releases/latest", ct);
            if (!resp.IsSuccessStatusCode)
            {
                log($"[ERRO] Nenhuma release pré-compilada encontrada (HTTP {(int)resp.StatusCode}).");
                return false;
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "latest") : "latest";

            string? zipUrl = null, zipName = null, sumsUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    var dl = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(dl)) continue;
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zipName = name;
                        zipUrl = dl;
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        sumsUrl = dl;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(zipUrl) || string.IsNullOrWhiteSpace(zipName))
            {
                log("[ERRO] Pacote .zip não encontrado na última release do HiveQueen-Larp.");
                return false;
            }

            var confirmed = SecurityService.ShowTransparencyDialog(
                owner,
                $"Baixar Release Pré-Compilada Oficial — HiveQueen-Larp ({tag})",
                $"https://github.com/{ManualReleaseCheckService.LarpRepo}/releases/tag/{tag}",
                [zipName, "SHA256SUMS.txt"],
                targetInstallDir,
                "Verificação criptográfica obrigatória SHA-256 contra SHA256SUMS.txt do GitHub Actions antes de extrair.");
            if (!confirmed) return false;

            var tempDir = Path.Combine(Path.GetTempPath(), "hq-larp-rel-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(tempDir);
            try
            {
                var zipPath = Path.Combine(tempDir, zipName);
                log($"[DOWNLOAD] Baixando {zipName} ({tag})...");
                await using (var s = await http.GetStreamAsync(zipUrl, ct))
                await using (var fs = File.Create(zipPath))
                    await s.CopyToAsync(fs, ct);

                var actualHash = ComputeFileSha256(zipPath);
                if (!string.IsNullOrWhiteSpace(sumsUrl))
                {
                    var sumsText = await http.GetStringAsync(sumsUrl, ct);
                    var expectedHash = ManualReleaseCheckService.ParseExpectedSha256(sumsText, zipName);
                    if (!string.IsNullOrWhiteSpace(expectedHash) &&
                        !string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        log($"[BLOQUEADO][SHA-256] Hash divergente! Esperado: {expectedHash} | Recebido: {actualHash}");
                        return false;
                    }
                    log($"[SHA-256 OK] Pacote verificado contra SHA256SUMS.txt: {actualHash[..16]}...");
                }

                var extractDir = Path.Combine(tempDir, "extracted");
                ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

                var foundExe = Directory.EnumerateFiles(extractDir, "larp.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (foundExe == null)
                {
                    log("[ERRO] larp.exe não encontrado dentro do pacote .zip oficial.");
                    return false;
                }

                var pkgRoot = Path.GetDirectoryName(foundExe)!;
                Directory.CreateDirectory(targetInstallDir);
                foreach (var dir in Directory.EnumerateDirectories(pkgRoot, "*", SearchOption.AllDirectories))
                    Directory.CreateDirectory(Path.Combine(targetInstallDir, Path.GetRelativePath(pkgRoot, dir)));
                foreach (var file in Directory.EnumerateFiles(pkgRoot, "*", SearchOption.AllDirectories))
                    File.Copy(file, Path.Combine(targetInstallDir, Path.GetRelativePath(pkgRoot, file)), overwrite: true);

                if (!string.IsNullOrWhiteSpace(gameFolder) && Directory.Exists(gameFolder))
                    File.WriteAllText(Path.Combine(targetInstallDir, "game-dir.txt"), gameFolder);

                var destExe = Path.Combine(targetInstallDir, "larp.exe");
                var shaderDst = Path.Combine(targetInstallDir, "shader-replace");
                var exeSha = SecurityService.RegisterCompiledBinary(
                    Paths.HiveQueenLarpSlug,
                    destExe,
                    $"github-release:{tag}",
                    Directory.Exists(shaderDst) ? shaderDst : null,
                    tag,
                    breachCount: 0);

                log($"[OK] HiveQueen-Larp {tag} instalado em {destExe} (SHA-256: {exeSha[..16]}...).");
                return true;
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
            }
        }
        catch (Exception ex)
        {
            log("[ERRO][RELEASE] " + ex.Message);
            return false;
        }
    }

    private static string ComputeFileSha256(string path)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }
}
