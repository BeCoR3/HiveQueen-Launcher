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

namespace AmericasLauncher.Services;

public sealed record PinnedBinaryEntry(
    string Key,
    string Path,
    string Sha256,
    string Source,
    string RecordedUtc);

public sealed record BinaryAuditItem(
    string Label,
    string Path,
    bool Exists,
    string Sha256,
    string AuthenticodeStatus,
    string Signer,
    string ManifestStatus);

public sealed record SourceFinding(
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
        "mfgunlocker.dll"
    ];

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

    public static string RegisterBinary(string key, string exePath, string source)
    {
        var full = Path.GetFullPath(exePath);
        var sha = ComputeSha256(full);
        var manifest = LoadManifest();
        manifest[key] = new PinnedBinaryEntry(key, full, sha, source, DateTime.UtcNow.ToString("O"));
        SaveManifest(manifest);
        return sha;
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

        log($"[OK][SHA-256] {Path.GetFileName(full)} verificado ({actual[..16]}...).");
        return true;
    }

    private static void ShowBlockedHashDialog(Window owner, string key, string path, string expected, string actual, string recordedUtc)
    {
        var win = CreateSecurityDialog(owner, $"BLOQUEIO DE SEGURANÇA — SHA-256 INVÁLIDO ({key})", 660, 400, "#DC2626");
        var content = new StackPanel();
        content.Children.Add(MakeText(
            "O lançamento foi BLOQUEADO porque o executável no disco não corresponde ao hash SHA-256 confiável registrado no manifesto local.",
            13.5, "#FCA5A5", FontWeights.Bold));
        content.Children.Add(MakeMonoBox(
            $"Chave:      {key}\n" +
            $"Arquivo:    {path}\n" +
            $"Esperado:   {expected}\n" +
            $"Atual:      {actual}\n" +
            $"Registrado: {recordedUtc}\n\n" +
            $"Manifesto:  {ManifestPath}"));
        content.Children.Add(MakeText(
            "Ação recomendada: inspecione o repositório na aba 'Inspeção & Mudanças' e recompile localmente usando 'Compilar Localmente & Registrar SHA-256' antes de executar.",
            12.5, "#CBD5E1", FontWeights.Normal));

        var ok = MakeButton("Entendido (Cancelar Lançamento)", "#DC2626", "#EF4444", () => win.Close());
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

        var modDirs = new[]
        {
            Path.Combine(localApp, "darner", "mods"),
            Path.Combine(localApp, "darner", "mfg-unlocker"),
            Path.Combine(localApp, "victory", "mods"),
            Path.Combine(localApp, "CNF-Larp", "mods")
        };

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

        var win = CreateSecurityDialog(owner, "AVISO DE SEGURANÇA — DLLs / ASIs DE TERCEIROS DETECTADAS", 720, 480, "#F59E0B");
        var proceed = false;

        var content = new StackPanel();
        content.Children.Add(MakeText(
            "Foram detectados binários de terceiros ou modificações não oficiais (.dll / .asi) no disco. Verifique antes de iniciar:",
            13.5, "#FCD34D", FontWeights.Bold));

        var sb = new StringBuilder();
        foreach (var (sev, path, detail) in findings)
            sb.AppendLine($"[{sev}] {path}").AppendLine($"    {detail}").AppendLine();

        content.Children.Add(MakeMonoBox(sb.ToString().TrimEnd(), 230));
        content.Children.Add(MakeText(
            "AVISO: Arquivos como vicex.dll, worldsmith.dll ou MFGUnlocker.dll são carregados no espaço de memória do processo. Só prossiga se você auditou e confia nesses binários.",
            12, "#E2E8F0", FontWeights.Normal));

        var cancelBtn = MakeButton("Cancelar Lançamento", "#DC2626", "#EF4444", () => { proceed = false; win.Close(); });
        cancelBtn.IsDefault = true;
        cancelBtn.IsCancel = true;
        var continueBtn = MakeButton("Assumir Risco e Prosseguir", "#232B3B", "#F59E0B", () => { proceed = true; win.Close(); });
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
        var win = CreateSecurityDialog(owner, "CONFIRMAÇÃO DE TRANSPARÊNCIA — SDK OFICIAL", 660, 460, "#F59E0B");
        var confirmed = false;

        var content = new StackPanel();
        content.Children.Add(MakeText(actionTitle, 14, "#F8FAFC", FontWeights.Bold));
        content.Children.Add(MakeText("Revise os detalhes exatos antes de autorizar esta operação:", 12.5, "#CBD5E1", FontWeights.Normal));

        var dllList = string.Join(", ", exactDlls);
        content.Children.Add(MakeMonoBox(
            $"URL Oficial do Fornecedor:\n  {officialVendorUrl}\n\n" +
            $"DLLs Exatas:\n  {dllList}\n\n" +
            $"Pasta de Destino:\n  {destinationDir}\n\n" +
            $"Verificação Obrigatória:\n  {integrityChecks}", 220));

        var cancelBtn = MakeButton("Cancelar", "#232B3B", "#475569", () => { confirmed = false; win.Close(); });
        cancelBtn.IsCancel = true;
        var okBtn = MakeButton("Confirmar e Executar", "#DC2626", "#EF4444", () => { confirmed = true; win.Close(); });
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
            var darnerExe = !string.IsNullOrWhiteSpace(configuredDarnerExe) ? configuredDarnerExe : Path.Combine(gameDir, "darner.exe");
            var cnfRoot = Path.Combine(localApp, "CNF-Larp");
            var larpExe = File.Exists(Path.Combine(cnfRoot, "larp.exe"))
                ? Path.Combine(cnfRoot, "larp.exe")
                : Path.Combine(cnfRoot, "bin", "larp.exe");

            AddBinary("HiveQueen.exe", Environment.ProcessPath, "hivequeen");
            AddBinary("darner.exe", darnerExe, "darner");
            AddBinary("larp.exe", larpExe, "cnf-larp");
            AddBinary("MFGUnlocker.dll (darner)", Path.Combine(localApp, "darner", "mfg-unlocker", "MFGUnlocker.dll"));
            AddBinary("vicex.dll (darner mods)", Path.Combine(localApp, "darner", "mods", "vicex.dll"));
            AddBinary("worldsmith.dll (darner mods)", Path.Combine(localApp, "darner", "mods", "worldsmith.dll"));

            var dllSearchDirs = new[]
            {
                gameDir,
                Path.GetDirectoryName(darnerExe),
                Path.Combine(gameDir, "D3D12"),
                cnfRoot,
                Path.Combine(cnfRoot, "D3D12"),
                Path.Combine(localApp, "darner", "nvidia-sdk"),
                Path.Combine(localApp, "darner", "mods"),
                Path.Combine(localApp, "victory", "mods"),
                Path.Combine(cnfRoot, "mods")
            }.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in dllSearchDirs)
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

    private static List<SourceFinding> ScanRepoSource(string repoPath, CancellationToken ct)
    {
        var list = new List<SourceFinding>();
        if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath)) return list;

        var skipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "target", "bin", "obj", "node_modules", ".vs" };
        var allowedExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".rs", ".ps1", ".cmd", ".bat", ".xaml", ".toml", ".json" };

        var urlRx = new Regex(@"https?://[^\s""'<>`]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var loadLibRx = new Regex(@"\bLoadLibrary(?:Ex)?[AW]?\b", RegexOptions.Compiled);
        var shellRx = new Regex(@"\b(?:powershell(?:\.exe)?|cmd(?:\.exe)?|curl(?:\.exe)?)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var regRx = new Regex(@"\b(?:Registry\.|RegSetValue|HKEY_LOCAL_MACHINE|HKEY_CURRENT_USER|CurrentVersion\\Run)\b", RegexOptions.Compiled);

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
                    if (!allowedExt.Contains(Path.GetExtension(file))) continue;
                    var fi = new FileInfo(file);
                    if (fi.Length > 2 * 1024 * 1024) continue;

                    var rel = Path.GetRelativePath(repoPath, file);
                    var lines = File.ReadAllLines(file);
                    for (var i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        var lineNo = i + 1;
                        if (HasHiddenBidiOrZeroWidth(line, i == 0))
                            list.Add(new SourceFinding("Hidden Unicode / Bidi", rel, lineNo, "(control/bidi/zero-width char detected)"));
                        if (urlRx.Match(line) is { Success: true } um)
                            list.Add(new SourceFinding("URL", rel, lineNo, um.Value));
                        if (loadLibRx.Match(line) is { Success: true } lm)
                            list.Add(new SourceFinding("LoadLibrary", rel, lineNo, TrimSnippet(line)));
                        if (shellRx.Match(line) is { Success: true })
                            list.Add(new SourceFinding("Shell/Curl", rel, lineNo, TrimSnippet(line)));
                        if (regRx.Match(line) is { Success: true })
                            list.Add(new SourceFinding("Registry", rel, lineNo, TrimSnippet(line)));
                    }
                }
            }
            catch { /* ignore unreadable dirs */ }
        }
        return list;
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
        Background = BrushFrom("#090A0F"),
        Foreground = BrushFrom("#F8FAFC"),
        BorderBrush = BrushFrom(borderHex),
        BorderThickness = new Thickness(1),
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
        Foreground = BrushFrom("#E2E8F0"),
        Background = BrushFrom("#11141D"),
        BorderBrush = BrushFrom("#2A3244"),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(12, 10, 12, 10),
        Margin = new Thickness(0, 0, 0, 10),
        MaxHeight = maxHeight
    };

    private static Button MakeButton(string text, string bgHex, string borderHex, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Background = BrushFrom(bgHex),
            Foreground = Brushes.White,
            BorderBrush = BrushFrom(borderHex),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 8, 16, 8),
            FontWeight = FontWeights.SemiBold,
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
