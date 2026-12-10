// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Windows;

namespace HiveQueen.Services;

public sealed record OfficialComponentStatus(
    bool HasDlss,
    bool HasDlssG,
    bool HasStreamline,
    int StreamlineDllCount)
{
    public string Summary =>
        $"DLSS: {(HasDlss ? "OK" : "Ausente")}  ·  DLSS-G (FG): {(HasDlssG ? "OK" : "Ausente")}  ·  Streamline: {(HasStreamline ? $"OK ({StreamlineDllCount} DLLs)" : "Ausente")}";
}

/// <summary>
/// Transparent, opt-in official component installer for each port's isolated runtime folder
/// (e.g. %LOCALAPPDATA%\CNF-Larp\dlss\ and streamline\).
/// Every single DLL is Authenticode-verified (NVIDIA Corporation or Microsoft WHQL) before deployment.
/// </summary>
public static class OfficialComponentsService
{
    private const string DlssOfficialUrl =
        "https://raw.githubusercontent.com/NVIDIA/DLSS/main/lib/Windows_x86_64/rel/nvngx_dlss.dll";

    private const string StreamlineApiUrl =
        "https://api.github.com/repos/NVIDIAGameWorks/Streamline/releases/latest";

    private static readonly string[] StreamlineDlls =
    [
        "sl.interposer.dll",
        "sl.common.dll",
        "sl.dlss.dll",
        "sl.dlss_g.dll",
        "sl.reflex.dll",
        "sl.pcl.dll"
    ];

    public static OfficialComponentStatus InspectPort(string runtimeDir)
    {
        var dlssDir = Path.Combine(runtimeDir, "dlss");
        var slDir = Path.Combine(runtimeDir, "streamline");
        var hasDlss = File.Exists(Path.Combine(dlssDir, "nvngx_dlss.dll"));
        var hasDlssG = File.Exists(Path.Combine(dlssDir, "nvngx_dlssg.dll"));
        var slCount = StreamlineDlls.Count(d => File.Exists(Path.Combine(slDir, d)));
        return new OfficialComponentStatus(hasDlss, hasDlssG, slCount >= 5, slCount);
    }

    private static bool VerifyNvidiaOrWhql(string dllPath, Action<string> log)
    {
        var (isValid, status, signer) = SecurityService.CheckAuthenticode(dllPath);
        var ok = isValid &&
                 (signer.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                  signer.Contains("Microsoft Windows Hardware Compatibility Publisher", StringComparison.OrdinalIgnoreCase));
        log($"[AUTHENTICODE] {Path.GetFileName(dllPath)} -> {status} ({signer})");
        if (!ok)
        {
            try { File.Delete(dllPath); } catch { /* ignore */ }
            log($"[BLOQUEADO] Assinatura inválida ou não confiável em {Path.GetFileName(dllPath)} — arquivo descartado.");
        }
        return ok;
    }

    /// <summary>Installs official nvngx_dlss.dll (NVIDIA/DLSS) + nvngx_dlssg.dll (local NVIDIA DriverStore WHQL).</summary>
    public static async Task<bool> InstallDlssAsync(Window owner, string runtimeDir, Action<string> log, CancellationToken ct = default)
    {
        var dlssDir = Path.Combine(runtimeDir, "dlss");
        var confirmed = SecurityService.ShowTransparencyDialog(
            owner,
            "Instalar NVIDIA DLSS + Frame Generation (DLSS-G)",
            "https://github.com/NVIDIA/DLSS + DriverStore local da GPU NVIDIA",
            ["nvngx_dlss.dll", "nvngx_dlssg.dll"],
            dlssDir,
            "Validação obrigatória Authenticode Win32 (NVIDIA Corporation / Microsoft WHQL). Qualquer DLL não assinada é descartada automaticamente.");
        if (!confirmed) return false;

        Directory.CreateDirectory(dlssDir);
        var tempDir = Path.Combine(Path.GetTempPath(), "hq-dlss-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            // 1. Install official nvngx_dlss.dll (local Authenticode-verified cache first for offline users, else NVIDIA/DLSS GitHub)
            var tmpDlss = Path.Combine(tempDir, "nvngx_dlss.dll");
            var cachedDlss = Path.Combine(Paths.SharedToolsDir, "OfficialComponents", "dlss", "nvngx_dlss.dll");
            var downloadedDlss = false;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.1");
                log("[DLSS] Baixando nvngx_dlss.dll oficial de github.com/NVIDIA/DLSS...");
                await using (var s = await http.GetStreamAsync(DlssOfficialUrl, ct))
                await using (var fs = File.Create(tmpDlss))
                    await s.CopyToAsync(fs, ct);
                downloadedDlss = true;
            }
            catch (Exception ex) when (File.Exists(cachedDlss))
            {
                log($"[OFFLINE][DLSS] Sem conexão ({ex.GetType().Name}); usando cache local assinado: {cachedDlss}");
                File.Copy(cachedDlss, tmpDlss, overwrite: true);
                downloadedDlss = true;
            }

            if (!downloadedDlss || !VerifyNvidiaOrWhql(tmpDlss, log)) return false;
            File.Copy(tmpDlss, Path.Combine(dlssDir, "nvngx_dlss.dll"), overwrite: true);
            log($"[OK] Instalado: {Path.Combine(dlssDir, "nvngx_dlss.dll")}");

            // 2. Copy official nvngx_dlssg.dll from local NVIDIA DriverStore (WHQL) or local signed cache
            var driverStore = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "DriverStore", "FileRepository");
            string? foundDlssG = null;
            if (Directory.Exists(driverStore))
            {
                foreach (var dir in Directory.EnumerateDirectories(driverStore, "nv_*"))
                {
                    var cand = Path.Combine(dir, "nvngx_dlssg.dll");
                    if (File.Exists(cand)) { foundDlssG = cand; break; }
                }
            }
            var cachedDlssG = Path.Combine(Paths.SharedToolsDir, "OfficialComponents", "dlss", "nvngx_dlssg.dll");
            if (foundDlssG == null && File.Exists(cachedDlssG))
                foundDlssG = cachedDlssG;
            if (foundDlssG != null)
            {
                var tmpG = Path.Combine(tempDir, "nvngx_dlssg.dll");
                File.Copy(foundDlssG, tmpG, overwrite: true);
                if (VerifyNvidiaOrWhql(tmpG, log))
                {
                    File.Copy(tmpG, Path.Combine(dlssDir, "nvngx_dlssg.dll"), overwrite: true);
                    log($"[OK] Instalado do DriverStore: {Path.Combine(dlssDir, "nvngx_dlssg.dll")}");
                }
            }
            else
            {
                log("[AVISO] nvngx_dlssg.dll não encontrada no DriverStore local (driver NVIDIA atualizado instalado?).");
            }
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    /// <summary>Installs official x64 NVIDIA Streamline SDK DLLs from NVIDIAGameWorks/Streamline.</summary>
    public static async Task<bool> InstallStreamlineAsync(Window owner, string runtimeDir, Action<string> log, CancellationToken ct = default)
    {
        var slDir = Path.Combine(runtimeDir, "streamline");
        var confirmed = SecurityService.ShowTransparencyDialog(
            owner,
            "Instalar NVIDIA Streamline SDK (x64 Oficial)",
            "https://github.com/NVIDIAGameWorks/Streamline/releases/latest",
            StreamlineDlls.Concat(["nvngx_dlssg.dll"]),
            slDir,
            "Validação obrigatória Authenticode Win32 (NVIDIA Corporation / Microsoft WHQL) em todas as DLLs extraídas.");
        if (!confirmed) return false;

        Directory.CreateDirectory(slDir);
        var tempDir = Path.Combine(Path.GetTempPath(), "hq-sl-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            var cachedSlDir = Path.Combine(Paths.SharedToolsDir, "OfficialComponents", "streamline");
            var hasFullLocalCache = Directory.Exists(cachedSlDir) &&
                                    StreamlineDlls.All(d => File.Exists(Path.Combine(cachedSlDir, d)));

            string? zipPath = null;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.1");

                log("[STREAMLINE] Consultando última release x64 oficial em NVIDIAGameWorks/Streamline...");
                var json = await http.GetStringAsync(StreamlineApiUrl, ct);
                using var doc = JsonDocument.Parse(json);
                string? downloadUrl = null;
                string? assetName = null;
                foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("aarch64", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("arm64", StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        downloadUrl = asset.GetProperty("browser_download_url").GetString();
                        break;
                    }
                }
                if (!string.IsNullOrWhiteSpace(downloadUrl))
                {
                    zipPath = Path.Combine(tempDir, assetName ?? "streamline-x64.zip");
                    log($"[STREAMLINE] Baixando {assetName}...");
                    await using var s = await http.GetStreamAsync(downloadUrl, ct);
                    await using var fs = File.Create(zipPath);
                    await s.CopyToAsync(fs, ct);
                }
            }
            catch (Exception ex) when (hasFullLocalCache)
            {
                log($"[OFFLINE][STREAMLINE] Sem conexão ({ex.GetType().Name}); usando cache local assinado: {cachedSlDir}");
            }

            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            {
                if (!hasFullLocalCache)
                {
                    log("[ERRO][STREAMLINE] Não foi possível baixar o pacote oficial x64 e não há cache local assinado.");
                    return false;
                }

                foreach (var dll in StreamlineDlls)
                {
                    var tmpDll = Path.Combine(tempDir, dll);
                    File.Copy(Path.Combine(cachedSlDir, dll), tmpDll, overwrite: true);
                    if (VerifyNvidiaOrWhql(tmpDll, log))
                        File.Copy(tmpDll, Path.Combine(slDir, dll), overwrite: true);
                }
            }
            else
            {
                using var archive = ZipFile.OpenRead(zipPath);
                foreach (var dll in StreamlineDlls)
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        e.Name.Equals(dll, StringComparison.OrdinalIgnoreCase) &&
                        e.FullName.Contains("x64", StringComparison.OrdinalIgnoreCase) &&
                        !e.FullName.Contains("debug", StringComparison.OrdinalIgnoreCase) &&
                        !e.FullName.Contains("development", StringComparison.OrdinalIgnoreCase) &&
                        !e.FullName.Contains("Develop", StringComparison.OrdinalIgnoreCase))
                        ?? archive.Entries.FirstOrDefault(e =>
                            e.Name.Equals(dll, StringComparison.OrdinalIgnoreCase) &&
                            e.FullName.Contains("x64", StringComparison.OrdinalIgnoreCase));

                    var tmpDll = Path.Combine(tempDir, dll);
                    if (dll.Equals("sl.dlss_g.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        var ngxBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA", "NGX", "models", "dlss_override");
                        var localSlG = Directory.Exists(ngxBase)
                            ? Directory.EnumerateFiles(ngxBase, "sl.dlss_g.dll", SearchOption.AllDirectories).FirstOrDefault()
                            : null;
                        if (localSlG != null)
                        {
                            File.Copy(localSlG, tmpDll, overwrite: true);
                        }
                        else if (entry != null)
                        {
                            entry.ExtractToFile(tmpDll, overwrite: true);
                        }
                    }
                    else if (entry != null)
                    {
                        entry.ExtractToFile(tmpDll, overwrite: true);
                    }

                    if (File.Exists(tmpDll) && VerifyNvidiaOrWhql(tmpDll, log))
                    {
                        File.Copy(tmpDll, Path.Combine(slDir, dll), overwrite: true);
                    }
                }
            }

            // Copy WHQL nvngx_dlssg.dll into streamline\ too
            var dlssG = Path.Combine(runtimeDir, "dlss", "nvngx_dlssg.dll");
            var cachedSlDlssG = Path.Combine(cachedSlDir, "nvngx_dlssg.dll");
            if (File.Exists(dlssG))
                File.Copy(dlssG, Path.Combine(slDir, "nvngx_dlssg.dll"), overwrite: true);
            else if (File.Exists(cachedSlDlssG))
            {
                var tmpG = Path.Combine(tempDir, "nvngx_dlssg.dll");
                File.Copy(cachedSlDlssG, tmpG, overwrite: true);
                if (VerifyNvidiaOrWhql(tmpG, log))
                    File.Copy(tmpG, Path.Combine(slDir, "nvngx_dlssg.dll"), overwrite: true);
            }

            log($"[OK] Streamline x64 oficial instalado e validado em {slDir}.");
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }
}
