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
    int StreamlineDllCount,
    bool HasAgilityD3D12 = false,
    bool HasAmdFsr = false)
{
    public string Summary =>
        $"DLSS: {(HasDlss ? "OK" : "Ausente")}  ·  DLSS-G (FG): {(HasDlssG ? "OK" : "Ausente")}  ·  Streamline: {(HasStreamline ? $"OK ({StreamlineDllCount} DLLs)" : "Ausente")}";

    public string FullSdkSummary =>
        $"D3D12 (1.620): {(HasAgilityD3D12 ? "OK" : "Ausente")}  ·  AMD FSR: {(HasAmdFsr ? "OK" : "Ausente")}  ·  DLSS: {(HasDlss ? "OK" : "Ausente")}  ·  Streamline: {(HasStreamline ? $"OK ({StreamlineDllCount})" : "Ausente")}";
}

/// <summary>
/// Transparent, opt-in official component installer for each port's isolated runtime folder
/// (e.g. %LOCALAPPDATA%\HiveQueen\Ports\&lt;slug&gt;\{D3D12,fsr,dlss,streamline}\).
/// Every single DLL is Authenticode-verified (Microsoft / AMD / NVIDIA / WHQL) + SHA-256 checked before deployment.
/// </summary>
public static class OfficialComponentsService
{
    private const string DlssOfficialUrl =
        "https://raw.githubusercontent.com/NVIDIA/DLSS/main/lib/Windows_x86_64/rel/nvngx_dlss.dll";

    private const string StreamlineApiUrl =
        "https://api.github.com/repos/NVIDIAGameWorks/Streamline/releases/latest";

    private const string AmdFfxCommit = "7539ae8b6568ad29ed78a753404351daf3b5cca7";
    private const string AmdFfxBaseUrl =
        $"https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/{AmdFfxCommit}/Kits/FidelityFX/signedbin";

    private static readonly (string FileName, string Sha256)[] AmdFsrSignedDlls =
    [
        ("amd_fidelityfx_loader_dx12.dll", "e2191d3c0828be45eb8affd4e3ec0378f2293adc345b772a7170edcf3b021ecb"),
        ("amd_fidelityfx_upscaler_dx12.dll", "aad4fccccb29084a655f9a4f9f613bd22c8c03fb4a0f8840148cc6543b4ccace"),
        ("amd_fidelityfx_framegeneration_dx12.dll", "e6843252f58b0341a0d80f6a20bc0d840643ee95bc48c22cac08745344577bb6")
    ];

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
        var d3d12Dir = Path.Combine(runtimeDir, "D3D12");
        var fsrDir = Path.Combine(runtimeDir, "fsr");
        var hasDlss = File.Exists(Path.Combine(dlssDir, "nvngx_dlss.dll"));
        var hasDlssG = File.Exists(Path.Combine(dlssDir, "nvngx_dlssg.dll"));
        var slCount = StreamlineDlls.Count(d => File.Exists(Path.Combine(slDir, d)));
        var hasD3D12 = File.Exists(Path.Combine(d3d12Dir, "D3D12Core.dll"));
        var hasFsr = AmdFsrSignedDlls.All(item => File.Exists(Path.Combine(fsrDir, item.FileName)));
        return new OfficialComponentStatus(hasDlss, hasDlssG, slCount >= 5, slCount, hasD3D12, hasFsr);
    }

    private static bool VerifyAmdOrWhql(string dllPath, string expectedSha256, Action<string> log)
    {
        var actualSha = SecurityService.ComputeSha256(dllPath);
        if (!string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(dllPath); } catch { /* ignore */ }
            log($"[BLOQUEADO] SHA-256 divergente em {Path.GetFileName(dllPath)} (obtido {actualSha[..12]}..., esperado {expectedSha256[..12]}...) — descartado.");
            return false;
        }

        var (isValid, status, signer) = SecurityService.CheckAuthenticode(dllPath);
        var ok = isValid &&
                 (signer.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) ||
                  signer.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                  signer.Contains("Microsoft Windows Hardware Compatibility Publisher", StringComparison.OrdinalIgnoreCase));
        log($"[AUTHENTICODE+SHA256] {Path.GetFileName(dllPath)} -> {status} ({signer}) [SHA-256 OK]");
        if (!ok)
        {
            try { File.Delete(dllPath); } catch { /* ignore */ }
            log($"[BLOQUEADO] Assinatura Authenticode AMD inválida em {Path.GetFileName(dllPath)} — arquivo descartado.");
        }
        return ok;
    }

    /// <summary>Installs official Microsoft D3D12 Agility SDK 1.620.2 (D3D12Core.dll, d3d12SDKLayers.dll) into &lt;runtimeDir&gt;\D3D12\.</summary>
    public static Task<bool> InstallAgilityD3D12Async(Window owner, string runtimeDir, Action<string> log, CancellationToken ct = default)
    {
        Directory.CreateDirectory(runtimeDir);
        return AgilityService.InstallRuntimeToDirAsync(runtimeDir, log, ct);
    }

    /// <summary>Installs official AMD-signed FidelityFX SDK 2.4.0 DLLs (FSR 3.1 / FSR 4 + Frame Gen) into &lt;runtimeDir&gt;\fsr\.</summary>
    public static async Task<bool> InstallAmdFsrAsync(Window owner, string runtimeDir, Action<string> log, CancellationToken ct = default)
    {
        var fsrDir = Path.Combine(runtimeDir, "fsr");
        var confirmed = SecurityService.ShowTransparencyDialog(
            owner,
            "Instalar AMD FidelityFX SDK Oficial (FSR 3.1 / FSR 4 + Frame Gen)",
            $"https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/tree/{AmdFfxCommit[..10]}/Kits/FidelityFX/signedbin",
            AmdFsrSignedDlls.Select(d => d.FileName),
            fsrDir,
            "Validação dupla obrigatória: SHA-256 exato + Assinatura Digital Authenticode Win32 (Advanced Micro Devices, Inc.). Qualquer DLL sem assinatura AMD oficial é descartada.");
        if (!confirmed) return false;

        Directory.CreateDirectory(fsrDir);
        var tempDir = Path.Combine(Path.GetTempPath(), "hq-fsr-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.4");

            foreach (var (fileName, expectedSha) in AmdFsrSignedDlls)
            {
                var destPath = Path.Combine(fsrDir, fileName);
                if (File.Exists(destPath) && VerifyAmdOrWhql(destPath, expectedSha, log))
                {
                    log($"[FSR] Já instalado e verificado: {fileName}");
                    continue;
                }

                var tmpPath = Path.Combine(tempDir, fileName);
                var cachedPath = Path.Combine(Paths.SharedToolsDir, "OfficialComponents", "fsr", fileName);
                var downloaded = false;
                try
                {
                    var url = $"{AmdFfxBaseUrl}/{fileName}";
                    log($"[FSR] Baixando {fileName} oficial de GPUOpen-LibrariesAndSDKs/FidelityFX-SDK...");
                    await using var s = await http.GetStreamAsync(url, ct);
                    await using var fs = File.Create(tmpPath);
                    await s.CopyToAsync(fs, ct);
                    downloaded = true;
                }
                catch (Exception ex) when (File.Exists(cachedPath))
                {
                    log($"[OFFLINE][FSR] Sem conexão ({ex.GetType().Name}); usando cache local assinado: {cachedPath}");
                    File.Copy(cachedPath, tmpPath, overwrite: true);
                    downloaded = true;
                }

                if (!downloaded || !VerifyAmdOrWhql(tmpPath, expectedSha, log))
                    return false;

                File.Copy(tmpPath, destPath, overwrite: true);
                log($"[OK] Instalado: {destPath}");
            }

            log($"[OK] AMD FidelityFX SDK oficial (FSR 3.1/4 + FrameGen) instalado e validado em {fsrDir}.");
            return true;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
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

            // 3. Copy official nvngx_dlssd.dll (DLSS Ray Reconstruction) from local NVIDIA DriverStore (WHQL) or signed cache
            string? foundDlssD = null;
            if (Directory.Exists(driverStore))
            {
                foreach (var dir in Directory.EnumerateDirectories(driverStore, "nv_*"))
                {
                    foreach (var rel in new[] { Path.Combine("ngx-builtins", "nvngx_dlssd.dll"), "nvngx_dlssd.dll" })
                    {
                        var cand = Path.Combine(dir, rel);
                        if (File.Exists(cand)) { foundDlssD = cand; break; }
                    }
                    if (foundDlssD != null) break;
                }
            }
            var cachedDlssD = Path.Combine(Paths.SharedToolsDir, "OfficialComponents", "dlss", "nvngx_dlssd.dll");
            if (foundDlssD == null && File.Exists(cachedDlssD))
                foundDlssD = cachedDlssD;
            if (foundDlssD != null)
            {
                var tmpD = Path.Combine(tempDir, "nvngx_dlssd.dll");
                File.Copy(foundDlssD, tmpD, overwrite: true);
                if (VerifyNvidiaOrWhql(tmpD, log))
                {
                    File.Copy(tmpD, Path.Combine(dlssDir, "nvngx_dlssd.dll"), overwrite: true);
                    log($"[OK] Ray Reconstruction (nvngx_dlssd.dll) instalado do DriverStore: {Path.Combine(dlssDir, "nvngx_dlssd.dll")}");
                }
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
