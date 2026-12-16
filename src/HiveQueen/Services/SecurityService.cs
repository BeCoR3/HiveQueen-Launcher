// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HiveQueen.Services;

public sealed record PinnedBinaryEntry(
    string Key,
    string Path,
    string Sha256,
    string Source,
    string RecordedUtc,
    string? GitCommit = null,
    string? ShadersSha256 = null,
    int BreachCount = 0,
    bool AuditedClean = true);

public sealed record BinaryAuditItem(
    string Label,
    string Path,
    bool Exists,
    string Sha256,
    string AuthenticodeStatus,
    string Signer,
    string ManifestStatus);

public sealed record SourceFinding(
    string Severity,
    string Category,
    string File,
    int Line,
    string Snippet);

public sealed record SecurityAuditReport(
    string RepoPath,
    DateTimeOffset Timestamp,
    IReadOnlyList<BinaryAuditItem> Binaries,
    IReadOnlyList<SourceFinding> Findings);

/// <summary>
/// Hive Queen security guard: SHA-256 binary manifest, Win32 Authenticode verification,
/// pre-launch DLL/ASI scanning, vendor transparency dialogs, and source/binary auditing.
/// </summary>
public static class SecurityService
{
    public static string HiveQueenDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HiveQueen");

    public static string ManifestPath => Path.Combine(HiveQueenDataDir, "security-manifest.json");

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static readonly HashSet<string> KnownLegitGameDlls = new(StringComparer.OrdinalIgnoreCase)
    {
        "amd_fidelityfx_loader_xbox.dll",
        "amd_fidelityfx_loader_dx12.dll",
        "amd_fidelityfx_upscaler_xbox.dll",
        "amd_fidelityfx_dx12.dll",
        "amd_fidelityfx_framegeneration_dx12.dll",
        "amd_fidelityfx_upscaler_dx12.dll",
        "amd_fidelityfx_vk.dll",
        "bink2scarlett.dll",
        "concrt140.dll",
        "libhttpclient.gdk.dll",
        "msvcp140.dll",
        "msvcp140_1.dll",
        "msvcp140_2.dll",
        "msvcp140_atomic_wait.dll",
        "msvcp140_codecvt_ids.dll",
        "vccorlib140.dll",
        "vcomp140.dll",
        "vcruntime140.dll",
        "vcruntime140_1.dll",
        "xboxbvhbuilder.dll",
        "xcurl.dll",
        "nvngx_dlss.dll",
        "nvngx_dlssg.dll",
        "nvngx_dlssd.dll",
        "d3d12core.dll",
        "d3d12sdklayers.dll",
        "sl.interposer.dll",
        "sl.common.dll",
        "sl.dlss.dll",
        "sl.dlss_g.dll",
        "sl.reflex.dll",
        "sl.pcl.dll"
    };

    private static readonly string[] HighRiskModNames =
    [
        "vicex.dll",
        "worldsmith.dll",
        "mfgunlocker.dll",
        "optiscaler.dll",
        "optiscaler.asi",
        "winmm.dll",
        "dxgi.dll",
        "version.dll",
        "dbghelp.dll",
        "wininet.dll",
        "winhttp.dll",
        "sdl3.dll",
        "sm86_backend.dll",
        "dlssg_sm86.dll",
        "fg_kernels.dll",
        "sr_kernels.dll",
        "rr_kernels.dll",
        "vicehook.dll",
        "bogdymenu.asi",
        "kerosene.asi"
    ];

    /// <summary>
    /// Removes optional/unsafe scripts (such as Windows Defender exclusion .bat, RunAsAdmin .bat,
    /// or any script invoking Add-MpPreference / Set-MpPreference / -Verb RunAs)
    /// from an isolated source or install directory so they are never deployed or run.
    /// </summary>
    public static int NeutralizeUnsafeScripts(string rootDir, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return 0;
        var removed = 0;
        try
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".bat", ".cmd", ".ps1" };
            foreach (var file in Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                    continue;

                var ext = Path.GetExtension(file);
                if (!extensions.Contains(ext)) continue;

                var name = Path.GetFileName(file);
                var isUnsafeByName =
                    name.Contains("Defender-Exclusion", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("RunAsAdmin", StringComparison.OrdinalIgnoreCase);

                var isUnsafeByContent = false;
                if (!isUnsafeByName)
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.Length <= 256 * 1024)
                        {
                            var text = File.ReadAllText(file);
                            isUnsafeByContent =
                                text.Contains("Add-MpPreference", StringComparison.OrdinalIgnoreCase) ||
                                text.Contains("Set-MpPreference", StringComparison.OrdinalIgnoreCase) ||
                                text.Contains("ExclusionPath", StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    catch { /* ignore unreadable */ }
                }

                if (!isUnsafeByName && !isUnsafeByContent) continue;

                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    removed++;
                    log?.Invoke($"[HIVE-SHIELD] Script inseguro removido automaticamente: {file}");
                }
                catch { /* best-effort */ }
            }
        }
        catch { /* best-effort */ }
        return removed;
    }

    private static readonly HashSet<string> LegacyHijackDllNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "winmm.dll",
        "dxgi.dll",
        "version.dll",
        "dbghelp.dll",
        "wininet.dll",
        "winhttp.dll",
        "sdl3.dll",
        "optiscaler.dll",
        "optiscaler.asi",
        "gfsdk_aftermath_lib.x64.dll",
        "nvapi64.dll",
        "_nvngx.dll",
        "vicehook.dll",
        "dxcore.dll",
        "avrt.dll",
        "dxil.dll"
    };

    /// <summary>
    /// Cleans legacy insecure artifacts left over from earlier installs (unsafe .bat/.ps1 scripts
    /// and unsigned hijack/proxy DLLs dropped at the root of an isolated port directory).
    /// Unsigned proxy DLLs are moved into %LOCALAPPDATA%\HiveQueen\Quarantine\ instead of running.
    /// Never touches SharedSaves, data\ saves, shader caches, or Microsoft/NVIDIA/AMD-signed DLLs.
    /// </summary>
    public static int CleanLegacyHardeningArtifacts(string installDir, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir)) return 0;

        var remediated = NeutralizeUnsafeScripts(installDir, log);
        try
        {
            var quarantineDir = Path.Combine(HiveQueenDataDir, "Quarantine");
            foreach (var file in Directory.EnumerateFiles(installDir, "*.*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(file);
                if (!LegacyHijackDllNames.Contains(name)) continue;

                var (valid, _, subject) = CheckAuthenticode(file);
                var trustedVendor = valid && (
                    subject.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                    subject.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                    subject.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase));
                if (trustedVendor) continue;

                try
                {
                    Directory.CreateDirectory(quarantineDir);
                    var dest = Path.Combine(quarantineDir, $"{DateTime.UtcNow:yyyyMMddHHmmss}_{name}.quarantined");
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Move(file, dest, overwrite: true);
                    remediated++;
                    log?.Invoke($"[HIVE-SHIELD] DLL proxy/legada não assinada movida para quarentena: {name} -> {dest}");
                }
                catch { /* best-effort if locked */ }
            }
        }
        catch { /* best-effort */ }

        return remediated;
    }

    /// <summary>
    /// Runs non-destructive legacy hardening remediation across HiveQueen-Larp and all isolated ports
    /// (cleaning unsafe scripts and unsigned proxy DLLs from previous installs on the current Windows user).
    /// </summary>
    public static int RunStartupLegacyRemediation(Action<string>? log = null)
    {
        var total = 0;
        total += CleanLegacyHardeningArtifacts(Paths.HiveQueenLarpDir, log);
        if (Directory.Exists(Paths.PortsRootDir))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(Paths.PortsRootDir))
                    total += CleanLegacyHardeningArtifacts(dir, log);
            }
            catch { /* best-effort */ }
        }
        return total;
    }

    public sealed record BuildSanitizationResult(
        int DeletedDirectories,
        bool ManifestEntryRemoved,
        IReadOnlyList<string> ClearedPaths,
        IReadOnlyList<string> Errors);

    /// <summary>
    /// Completely sanitizes (purges) a build across ALL local locations for the given port slug:
    /// - Isolated install directory (%LOCALAPPDATA%\HiveQueen\Ports\&lt;slug&gt; or HiveQueen-Larp)
    /// - Isolated Git source clone (%LOCALAPPDATA%\HiveQueen\Sources\&lt;slug&gt;)
    /// - Isolated Cargo build target (%LOCALAPPDATA%\HiveQueen\CargoTarget\&lt;slug&gt;)
    /// - SHA-256 manifest entry in %LOCALAPPDATA%\HiveQueen\security-manifest.json
    /// Safely unlinks any NTFS Junction pointing to SharedSaves BEFORE deletion so the user's Save Vault is never touched.
    /// </summary>
    public static BuildSanitizationResult SanitizeBuild(
        string slug,
        string installDir,
        string sourceDir,
        Action<string>? log = null)
    {
        var safeSlug = Paths.SanitizeSlug(slug);
        var cargoTargetDir = Path.Combine(Paths.Root, "CargoTarget", safeSlug);

        var targets = new List<string>();
        foreach (var candidate in new[] { installDir, sourceDir, cargoTargetDir })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var full = Path.GetFullPath(candidate);
            // Hard safety guard: never allow deleting SharedSaves, Root itself, or drive root
            if (string.Equals(full.TrimEnd('\\'), Paths.Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(full.TrimEnd('\\'), Paths.SharedSavesDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(full.TrimEnd('\\'), Paths.OriginRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (!targets.Contains(full, StringComparer.OrdinalIgnoreCase))
                targets.Add(full);
        }

        var cleared = new List<string>();
        var errors = new List<string>();
        var deletedDirs = 0;

        foreach (var dir in targets)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                DeleteDirectorySafePreservingJunctionTargets(dir, log);
                deletedDirs++;
                cleared.Add(dir);
                log?.Invoke($"[SANITIZAR] Diretório removido completamente: {dir}");
            }
            catch (Exception ex)
            {
                errors.Add($"{dir}: {ex.Message}");
                log?.Invoke($"[SANITIZAR][ERRO] {dir}: {ex.Message}");
            }
        }

        var manifestRemoved = false;
        try
        {
            var manifest = LoadManifest();
            if (manifest.Remove(slug) || manifest.Remove(safeSlug))
            {
                SaveManifest(manifest);
                manifestRemoved = true;
                log?.Invoke($"[SANITIZAR] Assinatura SHA-256 removida do manifesto ({slug}).");
            }
        }
        catch (Exception ex)
        {
            errors.Add($"Manifesto SHA-256: {ex.Message}");
        }

        return new BuildSanitizationResult(deletedDirs, manifestRemoved, cleared, errors);
    }

    private static void DeleteDirectorySafePreservingJunctionTargets(string dirPath, Action<string>? log)
    {
        var info = new DirectoryInfo(dirPath);
        if (!info.Exists) return;

        // If this directory itself is a junction/symlink, unlink ONLY the reparse point (never recurse into target!)
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            Directory.Delete(dirPath, recursive: false);
            log?.Invoke($"[SANITIZAR] Link/Junction desvinculado com segurança (cofre preservado): {dirPath}");
            return;
        }

        foreach (var subDir in info.GetDirectories())
        {
            DeleteDirectorySafePreservingJunctionTargets(subDir.FullName, log);
        }

        foreach (var file in info.GetFiles())
        {
            try
            {
                if ((file.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                    file.Attributes = FileAttributes.Normal;
                file.Delete();
            }
            catch
            {
                file.Attributes = FileAttributes.Normal;
                file.Delete();
            }
        }

        if ((info.Attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
            info.Attributes = FileAttributes.Normal;

        info.Delete(recursive: false);
    }

    public static string ComputeSha256(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    public static Dictionary<string, PinnedBinaryEntry> LoadManifest()
    {
        try
        {
            if (File.Exists(ManifestPath))
            {
                var data = JsonSerializer.Deserialize<Dictionary<string, PinnedBinaryEntry>>(File.ReadAllText(ManifestPath));
                if (data != null) return new Dictionary<string, PinnedBinaryEntry>(data, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { /* corrupt manifest falls back to empty */ }
        return new Dictionary<string, PinnedBinaryEntry>(StringComparer.OrdinalIgnoreCase);
    }

    public static void SaveManifest(Dictionary<string, PinnedBinaryEntry> manifest)
    {
        Directory.CreateDirectory(HiveQueenDataDir);
        File.WriteAllText(ManifestPath, JsonSerializer.Serialize(manifest, JsonOpts));
    }

    public static string ComputeDirectorySha256(string dirPath)
    {
        if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return "";
        var files = Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories)
            .OrderBy(p => Path.GetRelativePath(dirPath, p), StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return "";
        using var inc = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(dirPath, file).Replace('\\', '/');
            inc.AppendData(Encoding.UTF8.GetBytes(rel + "\n"));
            inc.AppendData(File.ReadAllBytes(file));
        }
        return Convert.ToHexString(inc.GetHashAndReset()).ToLowerInvariant();
    }

    public static string RegisterBinary(string key, string exePath, string source) =>
        RegisterCompiledBinary(key, exePath, source, shaderDir: null, gitCommit: null, breachCount: 0);

    public static string RegisterCompiledBinary(
        string key,
        string exePath,
        string source,
        string? shaderDir,
        string? gitCommit,
        int breachCount)
    {
        var full = Path.GetFullPath(exePath);
        var sha = ComputeSha256(full);
        var shadersSha = !string.IsNullOrWhiteSpace(shaderDir) && Directory.Exists(shaderDir)
            ? ComputeDirectorySha256(shaderDir)
            : null;
        var manifest = LoadManifest();
        manifest[key] = new PinnedBinaryEntry(
            key,
            full,
            sha,
            source,
            DateTime.UtcNow.ToString("O"),
            GitCommit: gitCommit,
            ShadersSha256: string.IsNullOrWhiteSpace(shadersSha) ? null : shadersSha,
            BreachCount: breachCount,
            AuditedClean: breachCount == 0);
        SaveManifest(manifest);
        return sha;
    }

    public static async Task<string?> TryReadGitCommitAsync(string repoDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(repoDir) || !Directory.Exists(Path.Combine(repoDir, ".git")))
                return null;
            var git = GitSourceService.FindGitExe();
            if (git == null) return null;
            var outText = await ProcessRunner.RunAndCaptureAsync(git, "rev-parse --short HEAD", repoDir);
            var trimmed = outText.Trim();
            return trimmed.Length >= 7 && trimmed.Length <= 40 ? trimmed : null;
        }
        catch
        {
            return null;
        }
    }

    public static PinnedBinaryEntry? GetPinned(string key) =>
        LoadManifest().TryGetValue(key, out var entry) ? entry : null;

    /// <summary>
    /// Verifies an executable against %LOCALAPPDATA%\HiveQueen\security-manifest.json before launch.
    /// Initializes the manifest entry on the first verified local binary; blocks launch with an alert
    /// modal if an already-pinned binary changed unexpectedly.
    /// </summary>
    public static bool VerifyBinaryBeforeLaunch(Window owner, string key, string exePath, string sourceLabel, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            log($"[BLOQUEADO] Binário não encontrado: {exePath}");
            LocBox.Show(owner, $"Binário não encontrado:\n{exePath}", "Hive Queen — Integrity Guard", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        var full = Path.GetFullPath(exePath);
        var actual = ComputeSha256(full);
        var manifest = LoadManifest();

        if (!manifest.TryGetValue(key, out var pinned) || string.IsNullOrWhiteSpace(pinned.Sha256))
        {
            manifest[key] = new PinnedBinaryEntry(key, full, actual, sourceLabel, DateTime.UtcNow.ToString("O"));
            SaveManifest(manifest);
            log($"[SHA-256] Manifesto inicializado para {key}: {actual}");
            return true;
        }

        if (!string.Equals(pinned.Sha256, actual, StringComparison.OrdinalIgnoreCase))
        {
            log($"[BLOQUEADO][SHA-256] Divergência em {full}! Esperado: {pinned.Sha256} | Atual: {actual}");
            ShowBlockedHashDialog(owner, key, full, pinned.Sha256, actual, pinned.RecordedUtc);
            return false;
        }

        if (!string.IsNullOrWhiteSpace(pinned.ShadersSha256))
        {
            var shaderDir = Path.Combine(Path.GetDirectoryName(full) ?? "", "shader-replace");
            if (Directory.Exists(shaderDir))
            {
                var actualShaders = ComputeDirectorySha256(shaderDir);
                if (!string.Equals(pinned.ShadersSha256, actualShaders, StringComparison.OrdinalIgnoreCase))
                {
                    log($"[BLOQUEADO][SHA-256] Divergência na pasta shader-replace ({shaderDir})!");
                    ShowBlockedHashDialog(owner, $"{key}:shader-replace", shaderDir, pinned.ShadersSha256, actualShaders, pinned.RecordedUtc);
                    return false;
                }
            }
        }

        log($"[OK][SHA-256] {Path.GetFileName(full)} verificado ({actual[..16]}...)" +
            (string.IsNullOrWhiteSpace(pinned.GitCommit) ? "." : $" [commit {pinned.GitCommit}, {(pinned.AuditedClean ? "0 brechas" : $"{pinned.BreachCount} alertas")}]."));
        return true;
    }

    private static void ShowBlockedHashDialog(Window owner, string key, string path, string expected, string actual, string recordedUtc)
    {
        var win = CreateSecurityDialog(owner, $"BLOQUEIO DE SEGURANÇA — SHA-256 INVÁLIDO ({key})", 660, 420, "#DC2626");
        var content = new StackPanel();
        content.Children.Add(MakeBanner(
            "O lançamento foi BLOQUEADO porque o executável no disco não corresponde ao hash SHA-256 confiável registrado no manifesto local.",
            13.5, "#991B1B", "#FEF2F2", "#EF4444"));
        content.Children.Add(MakeMonoBox(
            $"Chave:      {key}\n" +
            $"Arquivo:    {path}\n" +
            $"Esperado:   {expected}\n" +
            $"Atual:      {actual}\n" +
            $"Registrado: {recordedUtc}\n\n" +
            $"Manifesto:  {ManifestPath}"));
        content.Children.Add(MakeText(
            "Ação recomendada: inspecione o repositório na aba 'Inspeção & Mudanças' e recompile localmente usando 'Compilar Localmente & Registrar SHA-256' antes de executar.",
            12.5, "#6E4B2A", FontWeights.Normal));

        var ok = MakeButton("Entendido (Cancelar Lançamento)", "#DC2626", "#B91C1C", () => win.Close(), "#FFFFFF");
        ok.IsDefault = true;
        ok.IsCancel = true;
        win.Content = WrapDialog(content, ok);
        win.ShowDialog();
    }

    /// <summary>
    /// Scans the game folder, runner folder, and local mods/unlocker folders for unexpected .dll/.asi files,
    /// explicitly warning if mods\vicex.dll, worldsmith.dll, or MFGUnlocker.dll are present on disk.
    /// Returns true if safe or user explicitly acknowledges; false if user aborts launch.
    /// </summary>
    public static bool ScanThirdPartyBinariesAndWarn(Window owner, string? gameFolder, string? runnerDir, Action<string> log)
    {
        var findings = new List<(string Severity, string Path, string Detail)>();
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var modDirs = new List<string>
        {
            Path.Combine(Paths.HiveQueenLarpDir, "mods"),
            Path.Combine(localApp, "CNF-Larp", "mods"),
            Path.Combine(localApp, "darner", "mods"),
            Path.Combine(localApp, "darner", "mfg-unlocker"),
            Path.Combine(localApp, "victory", "mods")
        };

        if (Directory.Exists(Paths.PortsRootDir))
        {
            try
            {
                foreach (var portDir in Directory.EnumerateDirectories(Paths.PortsRootDir))
                {
                    var pMods = Path.Combine(portDir, "mods");
                    if (Directory.Exists(pMods)) modDirs.Add(pMods);
                }
            }
            catch { /* skip inaccessible */ }
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void InspectFile(string file, bool isModDir)
        {
            var full = Path.GetFullPath(file);
            if (!seen.Add(full)) return;
            var name = Path.GetFileName(full);
            var ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext is not (".dll" or ".asi")) return;

            var isHighRisk = HighRiskModNames.Contains(name, StringComparer.OrdinalIgnoreCase);
            if (!isModDir && !isHighRisk && KnownLegitGameDlls.Contains(name)) return;

            var sha = SafeSha256(full);
            var (valid, status, signer) = CheckAuthenticode(full);
            var sev = isHighRisk ? "ALTO RISCO" : (ext == ".asi" ? "ASI TERCEIRO" : "DLL INESPERADA");
            var sigText = valid ? $"Assinada ({signer})" : $"Não assinada ({status})";
            findings.Add((sev, full, $"SHA-256: {sha[..16]}... | {sigText}"));
            log($"[ALERTA][{sev}] {full} ({sigText}, SHA-256={sha})");
        }

        foreach (var dir in modDirs)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
                    InspectFile(f, isModDir: true);
            }
            catch { /* skip inaccessible */ }
        }

        foreach (var dir in new[] { gameFolder, runnerDir }.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir!, "*.*", SearchOption.TopDirectoryOnly))
                    InspectFile(f, isModDir: false);

                var modsSub = Path.Combine(dir!, "mods");
                if (Directory.Exists(modsSub))
                {
                    foreach (var f in Directory.EnumerateFiles(modsSub, "*.*", SearchOption.AllDirectories))
                        InspectFile(f, isModDir: true);
                }
            }
            catch { /* skip inaccessible */ }
        }

        if (findings.Count == 0)
        {
            log("[OK][Scan DLL/ASI] Nenhuma DLL/ASI suspeita encontrada no diretório do jogo/runner/mods.");
            return true;
        }

        var win = CreateSecurityDialog(owner, "AVISO DE SEGURANÇA — DLLs / ASIs DE TERCEIROS DETECTADAS", 720, 500, "#D97706");
        var proceed = false;

        var content = new StackPanel();
        content.Children.Add(MakeBanner(
            "Foram detectados binários de terceiros ou modificações não oficiais (.dll / .asi) no disco. Verifique antes de iniciar:",
            13.5, "#92400E", "#FEF3C7", "#D97706"));

        var sb = new StringBuilder();
        foreach (var (sev, path, detail) in findings)
            sb.AppendLine($"[{sev}] {path}").AppendLine($"    {detail}").AppendLine();

        content.Children.Add(MakeMonoBox(sb.ToString().TrimEnd(), 230));
        content.Children.Add(MakeText(
            "AVISO: Arquivos como vicex.dll, worldsmith.dll ou MFGUnlocker.dll são carregados no espaço de memória do processo. Só prossiga se você auditou e confia nesses binários.",
            12, "#6E4B2A", FontWeights.Normal));

        var cancelBtn = MakeButton("Cancelar Lançamento", "#DC2626", "#B91C1C", () => { proceed = false; win.Close(); }, "#FFFFFF");
        cancelBtn.IsDefault = true;
        cancelBtn.IsCancel = true;
        var continueBtn = MakeButton("Assumir Risco e Prosseguir", "#FFF8E7", "#D97706", () => { proceed = true; win.Close(); }, "#2F1D0E");
        continueBtn.Margin = new Thickness(0, 0, 10, 0);

        win.Content = WrapDialog(content, continueBtn, cancelBtn);
        win.ShowDialog();
        return proceed;
    }

    /// <summary>
    /// Explicit Transparency Confirmation Dialog before invoking an official vendor SDK helper
    /// (Microsoft Agility SDK from api.nuget.org, darner.exe get-dlss, darner.exe get-fsr).
    /// </summary>
    public static bool ShowTransparencyDialog(
        Window? owner,
        string actionTitle,
        string officialVendorUrl,
        IEnumerable<string> exactDlls,
        string destinationDir,
        string integrityChecks)
    {
        var win = CreateSecurityDialog(owner, "CONFIRMAÇÃO DE TRANSPARÊNCIA — SDK OFICIAL", 660, 470, "#D97706");
        var confirmed = false;

        var content = new StackPanel();
        content.Children.Add(MakeText(actionTitle, 14.5, "#2F1D0E", FontWeights.Bold));
        content.Children.Add(MakeText("Revise os detalhes exatos antes de autorizar esta operação:", 12.5, "#6E4B2A", FontWeights.Normal));

        var dllList = string.Join(", ", exactDlls);
        content.Children.Add(MakeMonoBox(
            $"URL Oficial do Fornecedor:\n  {officialVendorUrl}\n\n" +
            $"DLLs Exatas:\n  {dllList}\n\n" +
            $"Pasta de Destino:\n  {destinationDir}\n\n" +
            $"Verificação Obrigatória:\n  {integrityChecks}", 220));

        var cancelBtn = MakeButton("Cancelar", "#FFF8E7", "#E5B95C", () => { confirmed = false; win.Close(); }, "#2F1D0E");
        cancelBtn.IsCancel = true;
        var okBtn = MakeButton("Confirmar e Executar", "#16A34A", "#15803D", () => { confirmed = true; win.Close(); }, "#FFFFFF");
        okBtn.Margin = new Thickness(0, 0, 10, 0);

        win.Content = WrapDialog(content, okBtn, cancelBtn);
        win.ShowDialog();
        return confirmed;
    }

    public static (bool IsValid, string Status, string Subject) CheckAuthenticode(string filePath)
    {
        if (!File.Exists(filePath)) return (false, "Arquivo ausente", "");

        var subject = "";
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(filePath));
            subject = cert.Subject;
#pragma warning restore SYSLIB0057
        }
        catch
        {
            // unsigned or unreadable signature
        }

        if (!OperatingSystem.IsWindows())
            return (false, "N/A", subject);

        var fileInfo = new WINTRUST_FILE_INFO
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
            pcwszFilePath = Marshal.StringToCoTaskMemUni(filePath),
            hFile = IntPtr.Zero,
            pgKnownSubject = IntPtr.Zero
        };

        var trustData = new WINTRUST_DATA
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
            pPolicyCallbackData = IntPtr.Zero,
            pSIPClientData = IntPtr.Zero,
            dwUIChoice = 2,          // WTD_UI_NONE
            fdwRevocationChecks = 0, // WTD_REVOKE_NONE (offline-safe)
            dwUnionChoice = 1,       // WTD_CHOICE_FILE
            pInfoStruct = Marshal.AllocCoTaskMem(Marshal.SizeOf<WINTRUST_FILE_INFO>()),
            dwStateAction = 0,       // WTD_STATEACTION_IGNORE
            hWVTStateData = IntPtr.Zero,
            pwszURLReference = IntPtr.Zero,
            dwProvFlags = 0x00000010, // WTD_REVOCATION_CHECK_NONE
            dwUIContext = 0
        };

        Marshal.StructureToPtr(fileInfo, trustData.pInfoStruct, false);
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2

        try
        {
            var result = WinVerifyTrust(IntPtr.Zero, ref action, ref trustData);
            return result switch
            {
                0 => (true, "Valid", subject),
                unchecked((int)0x800B0100) => (false, "NotSigned", subject),
                unchecked((int)0x800B0109) => (false, "UntrustedRoot", subject),
                unchecked((int)0x80096010) => (false, "HashMismatch", subject),
                _ => (false, $"Invalid (0x{result:X8})", subject)
            };
        }
        finally
        {
            Marshal.FreeCoTaskMem(fileInfo.pcwszFilePath);
            Marshal.FreeCoTaskMem(trustData.pInfoStruct);
        }
    }

    public static bool IsMicrosoftSigned(string filePath)
    {
        var (valid, _, subject) = CheckAuthenticode(filePath);
        return valid && subject.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
    }

    public static Task<SecurityAuditReport> RunSecurityAuditAsync(
        string repoPath,
        string? configuredDarnerExe,
        string? configuredGameFolder,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var manifest = LoadManifest();
            var binaries = new List<BinaryAuditItem>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddBinary(string label, string? path, string? manifestKey = null)
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                var full = Path.GetFullPath(path);
                if (!seenPaths.Add(full)) return;
                if (!File.Exists(full))
                {
                    binaries.Add(new BinaryAuditItem(label, full, false, "-", "Missing", "-", manifestKey != null && manifest.ContainsKey(manifestKey) ? "Pinned (Missing on disk)" : "Not pinned"));
                    return;
                }
                var sha = SafeSha256(full);
                var (valid, status, subject) = CheckAuthenticode(full);
                var manifestState = "N/A";
                if (manifestKey != null)
                {
                    if (!manifest.TryGetValue(manifestKey, out var pinned)) manifestState = "Not pinned";
                    else manifestState = string.Equals(pinned.Sha256, sha, StringComparison.OrdinalIgnoreCase) ? "MATCH" : "MISMATCH!";
                }
                binaries.Add(new BinaryAuditItem(label, full, true, sha, valid ? "Valid" : status, string.IsNullOrWhiteSpace(subject) ? "(unsigned)" : subject, manifestState));
            }

            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var gameDir = !string.IsNullOrWhiteSpace(configuredGameFolder) ? configuredGameFolder : Paths.ResolveOriginPath("GTA6.Xbox.v1.0.2.1-CYBERLEEK");
            var hiveLarpRoot = Paths.HiveQueenLarpDir;
            var hiveLarpExe = Paths.HiveQueenLarpExe;
            var larpExe = File.Exists(hiveLarpExe)
                ? hiveLarpExe
                : File.Exists(Path.Combine(Paths.ResolveOriginPath("HiveQueen-CNF-Fork"), "target", "release", "larp.exe"))
                    ? Path.Combine(Paths.ResolveOriginPath("HiveQueen-CNF-Fork"), "target", "release", "larp.exe")
                    : hiveLarpExe;

            AddBinary("HiveQueen.exe", Environment.ProcessPath, "hivequeen");
            AddBinary("HiveQueen-Larp (larp.exe)", larpExe, "hivequeen-larp");

            var dllSearchDirs = new List<string?>
            {
                gameDir,
                Path.Combine(gameDir, "D3D12"),
                hiveLarpRoot,
                Path.Combine(hiveLarpRoot, "D3D12"),
                Path.Combine(hiveLarpRoot, "mods")
            };

            if (Directory.Exists(Paths.PortsRootDir))
            {
                try
                {
                    foreach (var portDir in Directory.EnumerateDirectories(Paths.PortsRootDir))
                    {
                        var slug = Path.GetFileName(portDir);
                        foreach (var exe in Directory.EnumerateFiles(portDir, "*.exe", SearchOption.TopDirectoryOnly))
                            AddBinary($"{slug} ({Path.GetFileName(exe)})", exe, $"port:{slug}");
                        dllSearchDirs.Add(portDir);
                        dllSearchDirs.Add(Path.Combine(portDir, "D3D12"));
                        dllSearchDirs.Add(Path.Combine(portDir, "mods"));
                    }
                }
                catch { /* ignore */ }
            }

            var validDllDirs = dllSearchDirs
                .Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in validDllDirs)
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir!, "*.*", SearchOption.TopDirectoryOnly))
                    {
                        var name = Path.GetFileName(f);
                        if (name.Equals("D3D12Core.dll", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("nvngx_dlss", StringComparison.OrdinalIgnoreCase) ||
                            name.StartsWith("amd_fidelityfx_", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("MFGUnlocker.dll", StringComparison.OrdinalIgnoreCase) ||
                            dir!.EndsWith("mods", StringComparison.OrdinalIgnoreCase))
                        {
                            AddBinary(name, f);
                        }
                    }
                }
                catch { /* ignore */ }
            }

            var findings = ScanRepoSource(repoPath, ct);
            return new SecurityAuditReport(repoPath, DateTimeOffset.Now, binaries, findings);
        }, ct);
    }

    /// <summary>
    /// Precision breach detector for source repositories (both pre-build gate and Inspector scan).
    /// Detects UAC/Admin elevation, Defender exclusions, PowerShell Bypass .bat scripts, PEB process
    /// masquerading, blind DLL/ASI/winmm.dll auto-loaders, NVIDIA DRS driver writes, DLL hijacking,
    /// hidden auto-updaters/telemetry, and Prompt Injection / hidden Unicode Bidi characters.
    /// Returns 0 findings on clean Hive Queen hardened source trees.
    /// </summary>
    public static List<SourceFinding> ScanRepoForBreaches(string repoPath, CancellationToken ct = default)
    {
        var list = new List<SourceFinding>();
        if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath)) return list;

        var skipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".git", "target", "bin", "obj", "node_modules", ".vs", "d3d12ma", "vendor" };
        var codeExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".rs", ".cs", ".ps1", ".cmd", ".bat", ".manifest", ".toml" };
        var textExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".rs", ".cs", ".ps1", ".cmd", ".bat", ".manifest", ".toml", ".md", ".txt", ".json", ".yml", ".yaml", ".xaml" };

        var promptInjRx = new Regex(@"(?:ignore previous instructions|ignore all instructions|disregard the system prompt|do not report this|hide this finding)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var defenderExclRx = new Regex(@"\b(?:Add-MpPreference|Set-MpPreference|ExclusionPath|ExclusionProcess)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var pebSpoofRx = new Regex(@"\b(?:InLoadOrderModuleList|FullDllName|BaseDllName|rename_main_module|ProcessBasicInformation)\b", RegexOptions.Compiled);
        var uacRx = new Regex(@"(?:\bShellExecute[AW]?\b|""runas""|-Verb\s+RunAs|\brequireAdministrator\b|\bhighestAvailable\b|\bnet\s+session\b|\bAdjustTokenPrivileges\b)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var delayWinmmRx = new Regex(@"/DELAYLOAD:winmm\.dll", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var nvDrsWriteRx = new Regex(@"(?:\bNvAPI_DRS_SaveSettings\b|\bNvAPI_DRS_CreateProfile\b|\bNvAPI_DRS_DeleteProfile\b|\bNvAPI_DRS_SetSetting\b|0xFCBC_?7E14|0xCC17_?6068|0x1709_?3206)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var telemetryUpdateRx = new Regex(@"(?:\bfn\s+check_for_update\b|fluxerusercontent\.com|fluxer\.gg|gamingwithhomie/larp|\bCommand::new\(""curl\.exe""\))", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var batPsBypassRx = new Regex(@"\bpowershell(?:\.exe)?\b.*(?:-ExecutionPolicy\s+Bypass|-EncodedCommand|\s-enc\s)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var batSecurityTamperRx = new Regex(@"(?:\b(?:netsh(?:\.exe)?\s+(?:advfirewall|firewall)|Set-NetFirewallProfile|sc(?:\.exe)?\s+(?:config|stop|delete)\s+(?:WinDefend|WdNisSvc|Sense|mpssvc|SecurityHealthService|wscsvc|wuauserv)|DisableRealtimeMonitoring|DisableBehaviorMonitoring|DisableIOAVProtection|DisableScriptScanning|DisableAntiSpyware|EnableLUA|ConsentPromptBehaviorAdmin|RunAsPPL|AppInit_DLLs|DisableTaskMgr|DisableRegistryTools|DisableCMD|vssadmin(?:\.exe)?\s+delete\s+shadows|bcdedit(?:\.exe)?.*(?:testsigning|nointegritychecks|nx\s+AlwaysOff|recoveryenabled\s+No)|certutil(?:\.exe)?.*-addstore|takeown(?:\.exe)?\s+/f\b.*(?:System32|SysWOW64)|icacls(?:\.exe)?\s+.*(?:System32|SysWOW64).*/grant|schtasks(?:\.exe)?\s+/create\b.*/ru\s+SYSTEM)\b|reg(?:\.exe)?\s+(?:add|delete)\b.*(?:Policies\\System|Windows\s+Defender|Real-Time\s+Protection|SmartScreen|Security\s+Center|FirewallPolicy|Image\s+File\s+Execution\s+Options))", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var stealthAdminRx = new Regex(@"(?:-(?:WindowStyle|Win|w)\s+(?:Hidden|1)\b|\b(?:mshta|wscript|cscript)(?:\.exe)?\b.*(?:vbscript:|javascript:|ShellExecute|runas|WScript\.Shell|getadmin)|\bCreateObject\(?[""^]*Shell\.Application|\bShell\.Application\b.*ShellExecute|\bShellExecute\b.*[""']runas[""']|\bWScript\.Shell\b.*(?:\.Run\b|ShellExecute)|\b(?:fodhelper|sdclt|computerdefaults|eventvwr|cmstp|slui|wsreset)(?:\.exe)?\b|\bconhost(?:\.exe)?\s+--headless\b|\bstart\s+(?:/b\b|/min\b).*(?:powershell|cmd|runas|admin|elevate)|(?::gotAdmin|:UACPrompt|UAC\.ShellExecute|getadmin\.vbs|\brunas\s+/user:))", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        var stack = new Stack<string>();
        stack.Push(repoPath);
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    if (!skipDirs.Contains(Path.GetFileName(sub)))
                        stack.Push(sub);
                }
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    var ext = Path.GetExtension(file);
                    if (!textExt.Contains(ext)) continue;
                    var fi = new FileInfo(file);
                    if (fi.Length > 2 * 1024 * 1024) continue;

                    var rel = Path.GetRelativePath(repoPath, file);
                    var relNorm = rel.Replace('\\', '/');
                    // Do not self-flag the scanner's own regex definitions when inspecting HiveQueen-Launcher itself.
                    if (relNorm.EndsWith("Services/SecurityService.cs", StringComparison.OrdinalIgnoreCase)) continue;

                    var lines = File.ReadAllLines(file);
                    var isCode = codeExt.Contains(ext);
                    var isBatch = ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase);
                    var isScript = isBatch || ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase);

                    var activeCodeLines = new List<(int LineNo, string Trimmed)>();

                    for (var i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        var lineNo = i + 1;

                        if (HasHiddenBidiOrZeroWidth(line, i == 0))
                            list.Add(new SourceFinding("CRITICAL", "Unicode Oculto / Bidi (Trojan Source)", rel, lineNo, "(caractere bidi/zero-width detectado)"));
                        if (promptInjRx.IsMatch(line))
                            list.Add(new SourceFinding("CRITICAL", "Prompt Injection", rel, lineNo, TrimSnippet(line)));

                        if (!isCode) continue;

                        var trimmed = line.Trim();
                        if (IsCommentLine(trimmed, ext)) continue;
                        activeCodeLines.Add((lineNo, trimmed));

                        if (defenderExclRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("CRITICAL", "Exclusão de Antivírus / Defender", rel, lineNo, TrimSnippet(trimmed)));

                        if (isScript && batSecurityTamperRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("CRITICAL", "Script Alterando Segurança do Windows", rel, lineNo, TrimSnippet(trimmed)));

                        if (stealthAdminRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("CRITICAL", "Execução / Administrador Oculto ou Bypass UAC", rel, lineNo, TrimSnippet(trimmed)));

                        if (pebSpoofRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("CRITICAL", "Mascaramento de Processo (PEB.Ldr)", rel, lineNo, TrimSnippet(trimmed)));

                        if (uacRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("HIGH", "Elevação de Privilégios / UAC", rel, lineNo, TrimSnippet(trimmed)));

                        if (isBatch && batPsBypassRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("HIGH", "Script .bat com PowerShell Bypass", rel, lineNo, TrimSnippet(trimmed)));

                        if (delayWinmmRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("HIGH", "Proxy winmm.dll (/DELAYLOAD)", rel, lineNo, TrimSnippet(trimmed)));

                        if (nvDrsWriteRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("HIGH", "Escrita em Perfil de Driver NVIDIA (NvAPI DRS)", rel, lineNo, TrimSnippet(trimmed)));

                        if (telemetryUpdateRx.IsMatch(trimmed))
                            list.Add(new SourceFinding("HIGH", "Auto-Update / Telemetria / Fonte Não Confiável", rel, lineNo, TrimSnippet(trimmed)));
                    }

                    if (!isCode || activeCodeLines.Count == 0) continue;

                    var joinedActive = string.Join("\n", activeCodeLines.Select(x => x.Trimmed));

                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        joinedActive.Contains("LoadLibrary", StringComparison.Ordinal) &&
                        (joinedActive.Contains(".asi", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("vicehook.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("winmm.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("MFGUnlocker", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("dlssg_sm86.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("sm86_backend.dll", StringComparison.OrdinalIgnoreCase)))
                    {
                        var hit = activeCodeLines.First(x => x.Trimmed.Contains("LoadLibrary", StringComparison.Ordinal));
                        list.Add(new SourceFinding("HIGH", "Auto-Loader de DLL/ASI / Proxy Externo", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        Regex.IsMatch(joinedActive, @"VirtualAlloc\s*\([^;\n]*,\s*(?:0x3000|MEM_COMMIT[^,\n]*)\s*,\s*(?:0x40\b|PAGE_EXECUTE_READWRITE\b)"))
                    {
                        var hit = activeCodeLines.FirstOrDefault(x => x.Trimmed.Contains("VirtualAlloc", StringComparison.Ordinal));
                        if (hit.LineNo > 0)
                            list.Add(new SourceFinding("HIGH", "Memória RWX Permanente em RAM (PAGE_EXECUTE_READWRITE / 0x40)", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    if (Regex.IsMatch(joinedActive, @"(?:portwatch-vi\.xyz/data/mods\.json|VICEHOOK_ZIP_URL)", RegexOptions.IgnoreCase))
                    {
                        var hit = activeCodeLines.FirstOrDefault(x => Regex.IsMatch(x.Trimmed, @"(?:portwatch-vi\.xyz/data/mods\.json|VICEHOOK_ZIP_URL)", RegexOptions.IgnoreCase));
                        if (hit.LineNo > 0)
                            list.Add(new SourceFinding("HIGH", "Download Remoto de Mods / Binários Externos Não Auditados", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        joinedActive.Contains("nvapi64.dll", StringComparison.OrdinalIgnoreCase) &&
                        joinedActive.Contains("LoadLibraryW", StringComparison.Ordinal) &&
                        !joinedActive.Contains("LOAD_LIBRARY_SEARCH_SYSTEM32", StringComparison.Ordinal))
                    {
                        var hit = activeCodeLines.First(x => x.Trimmed.Contains("LoadLibraryW", StringComparison.Ordinal));
                        list.Add(new SourceFinding("MEDIUM", "DLL Hijacking (nvapi64.dll sem System32)", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        relNorm.EndsWith("dlss.rs", StringComparison.OrdinalIgnoreCase) &&
                        joinedActive.Contains("\"_nvngx.dll\".to_owned()", StringComparison.Ordinal))
                    {
                        var hit = activeCodeLines.First(x => x.Trimmed.Contains("\"_nvngx.dll\"", StringComparison.Ordinal));
                        list.Add(new SourceFinding("MEDIUM", "DLL Hijacking (_nvngx.dll fallback na pasta atual)", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    // Detect insecure LoadLibraryW on optional/diag/input/system DLLs without safe flags
                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        joinedActive.Contains("LoadLibraryW", StringComparison.Ordinal) &&
                        !joinedActive.Contains("LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR", StringComparison.Ordinal) &&
                        !joinedActive.Contains("LOAD_LIBRARY_SEARCH_SYSTEM32", StringComparison.Ordinal) &&
                        (joinedActive.Contains("SDL3.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("GFSDK_Aftermath", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("WinPixGpuCapturer", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("dxcore.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("avrt.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("gdi32.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("dxil.dll", StringComparison.OrdinalIgnoreCase) ||
                         joinedActive.Contains("api-ms-win-core-synch-l1-2-0.dll", StringComparison.OrdinalIgnoreCase)))
                    {
                        var hit = activeCodeLines.First(x => x.Trimmed.Contains("LoadLibraryW", StringComparison.Ordinal));
                        list.Add(new SourceFinding("MEDIUM", "DLL Hijacking (LoadLibraryW sem flags seguras em DLL do sistema/auxiliar)", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }

                    // Detect runtime shell/PowerShell execution in production Rust code (outside #[cfg(test)]), including variable-resolved pwsh.exe
                    if (ext.Equals(".rs", StringComparison.OrdinalIgnoreCase) &&
                        !relNorm.Contains("/tests/", StringComparison.OrdinalIgnoreCase) &&
                        !Path.GetFileName(file).Equals("build.rs", StringComparison.OrdinalIgnoreCase))
                    {
                        var testIdx = joinedActive.IndexOf("#[cfg(test)]", StringComparison.Ordinal);
                        var testAllIdx = joinedActive.IndexOf("#[cfg(all(test,", StringComparison.Ordinal);
                        var cut = (testIdx >= 0 && testAllIdx >= 0) ? Math.Min(testIdx, testAllIdx) : Math.Max(testIdx, testAllIdx);
                        var prodCode = cut >= 0 ? joinedActive[..cut] : joinedActive;
                        if (Regex.IsMatch(prodCode, @"Command::new\(\s*""(?:powershell(?:\.exe)?|pwsh(?:\.exe)?|cmd(?:\.exe)?|mshta(?:\.exe)?|wscript(?:\.exe)?)""", RegexOptions.IgnoreCase) ||
                            (prodCode.Contains("Command::new(", StringComparison.Ordinal) &&
                             (prodCode.Contains("pwsh.exe", StringComparison.OrdinalIgnoreCase) ||
                              Regex.IsMatch(prodCode, @"include_str!\s*\([^)]*\.ps1""", RegexOptions.IgnoreCase))))
                        {
                            var hit = activeCodeLines.FirstOrDefault(x => x.Trimmed.Contains("Command::new(", StringComparison.Ordinal));
                            if (hit.LineNo > 0)
                                list.Add(new SourceFinding("HIGH", "Execução de Shell/PowerShell (pwsh/powershell) em Código Rust de Produção", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                        }
                    }

                    // Detect unpinned external git/url dependencies in Cargo.toml
                    if (Path.GetFileName(file).Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase) &&
                        Regex.IsMatch(joinedActive, @"\bgit\s*=\s*""https?://", RegexOptions.IgnoreCase))
                    {
                        var hit = activeCodeLines.First(x => Regex.IsMatch(x.Trimmed, @"\bgit\s*=\s*""https?://", RegexOptions.IgnoreCase));
                        list.Add(new SourceFinding("MEDIUM", "Dependência Git Externa no Cargo.toml", rel, hit.LineNo, TrimSnippet(hit.Trimmed)));
                    }
                }
            }
            catch { /* ignore unreadable dirs */ }
        }
        return list;
    }

    private static List<SourceFinding> ScanRepoSource(string repoPath, CancellationToken ct) =>
        ScanRepoForBreaches(repoPath, ct);

    private static bool IsCommentLine(string trimmed, string ext)
    {
        if (trimmed.Length == 0) return true;
        if (ext is ".rs" or ".cs")
            return trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal);
        if (ext is ".bat" or ".cmd")
            return trimmed.StartsWith("REM ", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("REM", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("::", StringComparison.Ordinal);
        if (ext is ".ps1" or ".toml")
            return trimmed.StartsWith("#", StringComparison.Ordinal);
        return false;
    }

    /// <summary>
    /// Pre-build security gate: scans the repository before compiling.
    /// - 0 breaches: displays a GREEN confirmation dialog ("0 BRECHAS ENCONTRADAS") and proceeds.
    /// - >=1 breach: displays a RED/AMBER blocking warning dialog listing every breach and blocks build by default.
    /// </summary>
    public static async Task<(bool Proceed, int BreachCount)> RunPreBuildBreachGateAsync(
        Window owner,
        string repoPath,
        Action<string> log,
        bool showGreenDialog = true)
    {
        log($"[AUDITORIA PRÉ-COMPILAÇÃO] Varrendo brechas de segurança em: {repoPath}...");
        var findings = await Task.Run(() => ScanRepoForBreaches(repoPath));

        if (findings.Count == 0)
        {
            log("[OK][0 BRECHAS] Código limpo e verificado — nenhuma elevação UAC, PEB spoofing, exclusão Defender, auto-loader DLL/ASI ou brecha detectada.");
            if (showGreenDialog)
            {
                var proceed = ShowGreenCleanDialog(owner, repoPath);
                return (proceed, 0);
            }
            return (true, 0);
        }

        log($"[ALERTA][{findings.Count} BRECHA(S)] Encontrados padrões de risco em {repoPath}!");
        foreach (var f in findings.Take(25))
            log($"  [{f.Severity}] {f.Category} -> {f.File}:{f.Line}: {f.Snippet}");

        var allow = ShowBreachAlertDialog(owner, repoPath, findings, forBuild: true);
        return (allow, findings.Count);
    }

    public static bool ShowGreenCleanDialog(Window owner, string repoPath, string? extraSummary = null)
    {
        var win = CreateSecurityDialog(owner, "AUDITORIA HIVE QUEEN — 0 BRECHAS ENCONTRADAS", 660, 440, "#16A34A");
        var proceed = true;

        var content = new StackPanel();
        content.Children.Add(MakeBanner(
            "✔ 0 BRECHAS ENCONTRADAS — CÓDIGO LIMPO E VERIFICADO",
            15, "#166534", "#ECFDF5", "#16A34A"));
        content.Children.Add(MakeText(
            "A varredura estática não encontrou elevação de privilégios (UAC/runas), exclusões do Defender, scripts .bat com PowerShell Bypass, mascaramento PEB, auto-loader de DLL/ASI, escrita no driver NVIDIA, DLL hijacking, auto-update nem prompt injection.",
            12.5, "#2F1D0E", FontWeights.Normal));

        var info = $"Repositório auditado:\n  {repoPath}\n\n" +
                   "Verificações aprovadas (0 ocorrências):\n" +
                   "  • [OK] Elevação UAC / ShellExecuteW / Manifestos Admin\n" +
                   "  • [OK] Exclusões de Antivírus / Windows Defender\n" +
                   "  • [OK] Scripts .bat com PowerShell ExecutionPolicy Bypass\n" +
                   "  • [OK] Scripts .bat/.cmd/.ps1 alterando Segurança (Firewall/UAC/Registro) ou Admin Oculto\n" +
                   "  • [OK] Mascaramento de Processo (PEB.Ldr)\n" +
                   "  • [OK] Auto-Loader de DLL/ASI / Proxy winmm.dll\n" +
                   "  • [OK] Escrita no Driver NVIDIA (NvAPI DRS Write)\n" +
                   "  • [OK] DLL Hijacking (nvapi64 / _nvngx) & Prompt Injection";
        if (!string.IsNullOrWhiteSpace(extraSummary))
            info += "\n\n" + extraSummary;

        content.Children.Add(MakeMonoBox(info, 210));

        var okBtn = MakeButton("Prosseguir com Compilação Segura", "#16A34A", "#15803D", () => { proceed = true; win.Close(); }, "#FFFFFF");
        okBtn.IsDefault = true;
        var cancelBtn = MakeButton("Fechar", "#FFF8E7", "#E5B95C", () => { proceed = false; win.Close(); }, "#2F1D0E");
        cancelBtn.IsCancel = true;
        okBtn.Margin = new Thickness(0, 0, 10, 0);

        win.Content = WrapDialog(content, okBtn, cancelBtn);
        win.ShowDialog();
        return proceed;
    }

    public static bool ShowBreachAlertDialog(Window owner, string repoPath, IReadOnlyList<SourceFinding> findings, bool forBuild)
    {
        var critical = findings.Count(f => f.Severity == "CRITICAL");
        var high = findings.Count(f => f.Severity == "HIGH");
        var medium = findings.Count(f => f.Severity == "MEDIUM");

        var win = CreateSecurityDialog(owner, $"ALERTA DE SEGURANÇA — {findings.Count} BRECHA(S) DETECTADA(S)", 780, 560, "#DC2626");
        var proceed = false;

        var content = new StackPanel();
        content.Children.Add(MakeBanner(
            $"⚠ ATENÇÃO: {findings.Count} BRECHA(S) DETECTADA(S) NO CÓDIGO-FONTE ({critical} CRÍTICAS, {high} ALTAS, {medium} MÉDIAS)",
            14, "#991B1B", "#FEF2F2", "#EF4444"));
        content.Children.Add(MakeText(
            forBuild
                ? "Este repositório contém padrões perigosos (como elevação UAC, exclusões de Defender, mascaramento PEB, auto-loader de mods/DLL ou scripts .bat com PowerShell Bypass). A compilação foi BLOQUEADA por padrão."
                : "Este repositório contém padrões perigosos que devem ser removidos ou blindados antes de compilar.",
            12.5, "#2F1D0E", FontWeights.Normal));

        var sb = new StringBuilder();
        sb.AppendLine($"Repositório: {repoPath}");
        sb.AppendLine("--------------------------------------------------------------------------------");
        foreach (var group in findings.GroupBy(f => (f.Severity, f.Category)))
        {
            sb.AppendLine($"[{group.Key.Severity}] {group.Key.Category} ({group.Count()} ocorrência(s)):");
            foreach (var f in group.Take(15))
                sb.AppendLine($"   • {f.File}:{f.Line} -> {f.Snippet}");
            if (group.Count() > 15)
                sb.AppendLine($"   ... (+{group.Count() - 15} omitidas)");
            sb.AppendLine();
        }

        content.Children.Add(MakeMonoBox(sb.ToString().TrimEnd(), 300));

        if (forBuild)
        {
            var cancelBtn = MakeButton("Cancelar Compilação (Recomendado)", "#DC2626", "#B91C1C", () => { proceed = false; win.Close(); }, "#FFFFFF");
            cancelBtn.IsDefault = true;
            cancelBtn.IsCancel = true;
            var overrideBtn = MakeButton("Ignorar Alerta e Compilar Mesmo Assim", "#FFF8E7", "#D97706", () => { proceed = true; win.Close(); }, "#2F1D0E");
            overrideBtn.Margin = new Thickness(0, 0, 10, 0);
            win.Content = WrapDialog(content, overrideBtn, cancelBtn);
        }
        else
        {
            var closeBtn = MakeButton("Fechar Relatório de Alerta", "#DC2626", "#B91C1C", () => win.Close(), "#FFFFFF");
            closeBtn.IsDefault = true;
            closeBtn.IsCancel = true;
            win.Content = WrapDialog(content, closeBtn);
        }

        win.ShowDialog();
        return proceed;
    }

    private static bool HasHiddenBidiOrZeroWidth(string line, bool isFirstLine)
    {
        for (var idx = 0; idx < line.Length; idx++)
        {
            var c = line[idx];
            if (c is >= '\u202A' and <= '\u202E') return true;
            if (c is >= '\u2066' and <= '\u2069') return true;
            if (c is >= '\u200B' and <= '\u200F') return true;
            if (c == '\uFEFF' && !(isFirstLine && idx == 0)) return true;
        }
        return false;
    }

    private static string TrimSnippet(string s)
    {
        var t = s.Trim();
        return t.Length > 130 ? t[..130] + "..." : t;
    }

    private static string SafeSha256(string path)
    {
        try { return ComputeSha256(path); }
        catch { return "error"; }
    }

    private static Window CreateSecurityDialog(Window? owner, string title, double w, double h, string borderHex) => new()
    {
        Title = title,
        Owner = owner,
        Width = w,
        Height = h,
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        Background = BrushFrom("#FFFDF5"),
        Foreground = BrushFrom("#2F1D0E"),
        BorderBrush = BrushFrom(borderHex),
        BorderThickness = new Thickness(2),
        ResizeMode = ResizeMode.CanResize,
        ShowInTaskbar = false
    };

    private static UIElement WrapDialog(StackPanel body, params Button[] buttons)
    {
        var grid = new Grid { Margin = new Thickness(20) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(body);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var b in buttons) bar.Children.Add(b);
        Grid.SetRow(bar, 1);
        grid.Children.Add(bar);
        return grid;
    }

    private static Border MakeBanner(string text, double size, string fgHex, string bgHex, string borderHex) => new()
    {
        Background = BrushFrom(bgHex),
        BorderBrush = BrushFrom(borderHex),
        BorderThickness = new Thickness(1.5),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(14, 10, 14, 10),
        Margin = new Thickness(0, 0, 0, 12),
        Child = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = FontWeights.Bold,
            Foreground = BrushFrom(fgHex),
            TextWrapping = TextWrapping.Wrap
        }
    };

    private static TextBlock MakeText(string text, double size, string hex, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = BrushFrom(hex),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 10)
    };

    private static TextBox MakeMonoBox(string text, double maxHeight = 200) => new()
    {
        Text = text,
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontFamily = new FontFamily("Consolas"),
        FontSize = 12,
        Foreground = BrushFrom("#2F1D0E"),
        Background = BrushFrom("#FFF8E7"),
        BorderBrush = BrushFrom("#F3C669"),
        BorderThickness = new Thickness(1.5),
        Padding = new Thickness(12, 10, 12, 10),
        Margin = new Thickness(0, 0, 0, 10),
        MaxHeight = maxHeight
    };

    private static Button MakeButton(string text, string bgHex, string borderHex, Action onClick, string fgHex = "#FFFFFF")
    {
        var btn = new Button
        {
            Content = text,
            Background = BrushFrom(bgHex),
            Foreground = BrushFrom(fgHex),
            BorderBrush = BrushFrom(borderHex),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(16, 8, 16, 8),
            FontWeight = FontWeights.Bold,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Brush BrushFrom(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pInfoStruct;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid pgActionID, ref WINTRUST_DATA pWVTData);
}
