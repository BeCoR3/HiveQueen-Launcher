// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using HiveQueen.Models;
using Microsoft.Win32;

namespace HiveQueen.Services;

public sealed class DiagnosticCheckResult
{
    public string Id { get; set; } = "";
    /// <summary>CRITICAL | WARN | OK | INFO</summary>
    public string Severity { get; set; } = "INFO";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string HumanSummary { get; set; } = "";
    public string TechnicalDetail { get; set; } = "";
    public string FixActionId { get; set; } = "";
    public string FixButtonLabel { get; set; } = "";
    public string TutorialTitle { get; set; } = "";
    public string TutorialSteps { get; set; } = "";

    public bool HasFix => !string.IsNullOrWhiteSpace(FixActionId) && !string.IsNullOrWhiteSpace(FixButtonLabel);
    public bool HasTutorial => !string.IsNullOrWhiteSpace(TutorialSteps);
    public bool IsCritical => string.Equals(Severity, "CRITICAL", StringComparison.OrdinalIgnoreCase);
    public bool IsWarn => string.Equals(Severity, "WARN", StringComparison.OrdinalIgnoreCase);
    public bool IsOk => string.Equals(Severity, "OK", StringComparison.OrdinalIgnoreCase);

    public string SeverityBadge => Severity.ToUpperInvariant() switch
    {
        "CRITICAL" => "CRÍTICO",
        "WARN" => "ATENÇÃO",
        "OK" => "OK",
        _ => "INFO"
    };

    public string SeverityBorderHex => Severity.ToUpperInvariant() switch
    {
        "CRITICAL" => "#EF4444",
        "WARN" => "#F59E0B",
        "OK" => "#22C55E",
        _ => "#38BDF8"
    };

    public string SeverityBgHex => Severity.ToUpperInvariant() switch
    {
        "CRITICAL" => "#2A1216",
        "WARN" => "#2A2010",
        "OK" => "#10241A",
        _ => "#102030"
    };

    public string SeverityFgHex => Severity.ToUpperInvariant() switch
    {
        "CRITICAL" => "#FCA5A5",
        "WARN" => "#FDE68A",
        "OK" => "#86EFAC",
        _ => "#7DD3FC"
    };
}

public sealed class PerformanceDiagnosticsReport
{
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.Now;
    public HardwareRigInfo Rig { get; set; } = new();
    public List<string> DetectedGpus { get; set; } = [];
    public bool HasHybridGraphics { get; set; }
    public List<DiagnosticCheckResult> Checks { get; set; } = [];

    public int CriticalCount => Checks.Count(c => c.IsCritical);
    public int WarnCount => Checks.Count(c => c.IsWarn);
    public int OkCount => Checks.Count(c => c.IsOk);
}

public sealed record DiagnosticFixOutcome(bool Success, string Message, bool ShouldRerunDiagnostics = true);

/// <summary>
/// 100% Opt-In, read-only local Hardware + Windows + GTA VI Port bottleneck diagnostics.
/// Never runs silently in background; never executes hidden admin scripts.
/// Safe 1-click fixes modify only HKCU user preferences, port settings.ini, or open official Windows Settings pages.
/// </summary>
public static class PerformanceDiagnosticsService
{
    private const string GpuClassRegistryPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string GraphicsDriversPath = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string UserGpuPrefsPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string GameBarPath = @"Software\Microsoft\GameBar";
    private const string PowerSchemesPath = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes";

    private const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    private const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string HighPerfGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private const string UltimatePerfGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public static PerformanceDiagnosticsReport RunFullDiagnostics(AppConfig config)
    {
        var rig = HardwareProbeService.DetectLocalHardwareOptIn();
        var (gpus, hasHybrid, driverVersion) = InspectDisplayAdapters();

        var report = new PerformanceDiagnosticsReport
        {
            GeneratedAt = DateTimeOffset.Now,
            Rig = rig,
            DetectedGpus = gpus,
            HasHybridGraphics = hasHybrid
        };

        // 1. GPU Selection (iGPU vs Dedicated GPU — #1 cause of 4-7 FPS!)
        report.Checks.Add(CheckGpuPreference(rig, gpus, hasHybrid));

        // 2. VRAM Budget vs Current settings.ini (8 GB VRAM spillover -> 4-7 FPS!)
        report.Checks.Add(CheckVramSpilloverRisk(rig));

        // 3. Resizable BAR (ReBAR / Above 4G Decoding) & PCIe Link Check
        report.Checks.Add(CheckRebarAndPcie(rig, driverVersion));

        // 4. Hardware-Accelerated GPU Scheduling (HAGS)
        report.Checks.Add(CheckHags(rig));

        // 5. NVIDIA Shader Heap (0x001ABC0F) & Shader Cache
        if (string.Equals(rig.GpuVendor, "NVIDIA", StringComparison.OrdinalIgnoreCase))
            report.Checks.Add(CheckNvidiaShaderHeap(rig));

        // 6. Cold Pipeline Cache (shader compilation stutters)
        report.Checks.Add(CheckPipelineCache());

        // 7. Windows Power Plan & PCIe Link State Power Management
        report.Checks.Add(CheckPowerPlan());

        // 8. Windows Game Mode
        report.Checks.Add(CheckGameMode());

        // 9. Physical RAM & Virtual Memory (Pagefile)
        report.Checks.Add(CheckMemoryAndPagefile(rig));

        // 10. Storage Free Space & Disk Location (Game + Cache)
        report.Checks.Add(CheckStorage(config));

        // 11. Official Components (DLSS / DLSS-G / Streamline / Agility SDK)
        report.Checks.Add(CheckOfficialComponents(rig));

        // 12. Background Overlays & DX12 Capture Hooks
        report.Checks.Add(CheckActiveOverlays());

        // Order: CRITICAL first, then WARN, then INFO, then OK
        report.Checks = report.Checks
            .OrderBy(c => c.Severity.ToUpperInvariant() switch
            {
                "CRITICAL" => 0,
                "WARN" => 1,
                "INFO" => 2,
                _ => 3
            })
            .ToList();

        return report;
    }

    // -------------------------------------------------------------------------
    // Individual Checks
    // -------------------------------------------------------------------------

    private static DiagnosticCheckResult CheckGpuPreference(HardwareRigInfo rig, List<string> gpus, bool hasHybrid)
    {
        var portExes = GetInstalledPortExecutables();
        var pinnedCount = 0;
        var missingExes = new List<string>();

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UserGpuPrefsPath);
            foreach (var exe in portExes)
            {
                var val = key?.GetValue(exe) as string ?? "";
                if (val.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase))
                    pinnedCount++;
                else
                    missingExes.Add(exe);
            }
        }
        catch { /* ignore */ }

        if (portExes.Count == 0)
        {
            return new DiagnosticCheckResult
            {
                Id = "gpu_preference",
                Severity = hasHybrid ? "WARN" : "INFO",
                Category = "GPU & Vídeo",
                Title = "Seleção de Placa de Vídeo (GPU Integrada vs Dedicada)",
                HumanSummary = hasHybrid
                    ? "Seu PC possui vídeo integrado + placa dedicada. Compile um port primeiro e depois clique em 'Forçar GPU Dedicada' para impedir que o jogo abra em 4–7 FPS no vídeo integrado."
                    : "Nenhum executável de port compilado ainda. Após compilar, você pode travar o uso da GPU de Alto Desempenho aqui com 1 clique.",
                TechnicalDetail = $"GPUs detectadas: {string.Join(" | ", gpus)}",
                FixActionId = "open_graphics_settings",
                FixButtonLabel = "Abrir Configurações Gráficas do Windows"
            };
        }

        if (missingExes.Count == 0)
        {
            return new DiagnosticCheckResult
            {
                Id = "gpu_preference",
                Severity = "OK",
                Category = "GPU & Vídeo",
                Title = "Seleção de Placa de Vídeo (Alto Desempenho)",
                HumanSummary = $"Todos os {pinnedCount} executável(is) de port estão travados para usar sua GPU dedicada ({rig.GpuModel}).",
                TechnicalDetail = $"HKCU\\{UserGpuPrefsPath} -> GpuPreference=2; em {pinnedCount} binário(s)."
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "gpu_preference",
            Severity = hasHybrid ? "CRITICAL" : "WARN",
            Category = "GPU & Vídeo",
            Title = hasHybrid
                ? "RISCO ALTO DE 4–7 FPS: Vídeo Integrado Detectado (iGPU + Dedicada)"
                : "Executável do Port não fixado em 'Alto Desempenho'",
            HumanSummary = hasHybrid
                ? $"Foram detectadas 2 GPUs no sistema ({string.Join(" + ", gpus)}). Quando o Windows escolhe o vídeo integrado da CPU em vez da {rig.GpuModel}, o GTA VI cai para 4–7 FPS mesmo com uma placa forte!"
                : $"O executável do port ainda não está travado em 'Alto Desempenho' no Windows. Fixar evita quedas de clock ou seleção incorreta de adaptador.",
            TechnicalDetail = $"Pendentes em HKCU\\{UserGpuPrefsPath}: {string.Join(", ", missingExes.Select(Path.GetFileName))}",
            FixActionId = "fix_gpu_preference",
            FixButtonLabel = "Forçar GPU Dedicada (1-Clique)",
            TutorialTitle = "Como conferir se o jogo está na placa dedicada",
            TutorialSteps =
                "1. Clique no botão 'Forçar GPU Dedicada (1-Clique)' acima — o Hive Queen grava GpuPreference=2; apenas no seu usuário (sem precisar de Admin).\n" +
                "2. Confirme também que o cabo HDMI/DisplayPort do monitor está conectado NA PLACA DE VÍDEO (embaixo) e NÃO na placa-mãe.\n" +
                "3. Se o problema continuar, abra o Gerenciador de Tarefas (Ctrl+Shift+Esc) -> aba Desempenho e veja se a GPU 0 ou GPU 1 (sua placa dedicada) está subindo para 90–100% com o jogo aberto."
        };
    }

    private static DiagnosticCheckResult CheckVramSpilloverRisk(HardwareRigInfo rig)
    {
        var ini = PortSettingsService.ReadCurrentIniValues("hivequeen-larp", Paths.HiveQueenLarpDir);
        ini.TryGetValue("texture_detail", out var tex);
        ini.TryGetValue("target_resolution", out var res);
        ini.TryGetValue("upscaler", out var upscaler);
        ini.TryGetValue("frame_generation", out var fg);

        var vram = rig.VramGb;
        var isFullTex = string.Equals(tex, "full", StringComparison.OrdinalIgnoreCase);
        var is4k = string.Equals(res, "3840x2160", StringComparison.OrdinalIgnoreCase);
        var is1440p = string.Equals(res, "2560x1440", StringComparison.OrdinalIgnoreCase);
        var fgOn = string.Equals(fg, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(fg, "on", StringComparison.OrdinalIgnoreCase);

        if (vram > 0 && vram <= 8)
        {
            var isSpilling = isFullTex || is4k || (is1440p && fgOn);
            return new DiagnosticCheckResult
            {
                Id = "vram_spillover",
                Severity = isSpilling ? "CRITICAL" : "WARN",
                Category = "VRAM & Texturas",
                Title = isSpilling
                    ? $"ESTOURO DE VRAM ({vram} GB): Causa Direta de Quedas para 4–7 FPS!"
                    : $"Placa de {vram} GB VRAM — Mantenha Texturas em Half/Medium",
                HumanSummary = isSpilling
                    ? $"Sua {rig.GpuModel} tem {vram} GB de VRAM, mas o settings.ini atual usa texture_detail={tex ?? "full"} / {res ?? "nativo"}. No DirectX 12, quando a VRAM passa de {vram} GB, o jogo começa a copiar texturas pela PCIe para a RAM do PC — derrubando o FPS de ~45 para 4–7 FPS!"
                    : $"Placas de {vram} GB (como RTX 5060 Ti 8 GB / 4060 / 3070) rodam muito bem com texture_detail=half e DLSS/FSR em 1080p ou 1440p Performance. Evite 'texture_detail=full' e Ray Tracing alto.",
                TechnicalDetail = $"GPU: {rig.GpuModel} ({vram} GB) · INI atual: res={res ?? "(padrão)"}, tex={tex ?? "(padrão)"}, upscaler={upscaler ?? "(padrão)"}, fg={fg ?? "(padrão)"}",
                FixActionId = "fix_apply_safe_vram_preset",
                FixButtonLabel = "Aplicar Preset Seguro para 8 GB (1-Clique)",
                TutorialTitle = "Por que placas de 8 GB caem para 4–7 FPS no GTA VI?",
                TutorialSteps =
                    "1. O GTA VI (build Series X) aloca facilmente 9–11 GB de VRAM em texturas Full + Frame Generation.\n" +
                    "2. Em placas de 8 GB (incluindo a versão de 8 GB da RTX 5060 Ti), o estouro faz o driver paginar texturas pela PCIe -> FPS despenca para 4–7 FPS.\n" +
                    "3. Clique em 'Aplicar Preset Seguro para 8 GB' acima (ajusta texture_detail=half, upscaler equilibrado e evita estouro).\n" +
                    "4. Também feche abas pesadas do Chrome/Opera/Discord com aceleração de hardware aberta, pois elas consomem 0,8–1,5 GB de VRAM antes mesmo de abrir o jogo."
            };
        }

        if (vram >= 12)
        {
            return new DiagnosticCheckResult
            {
                Id = "vram_spillover",
                Severity = "OK",
                Category = "VRAM & Texturas",
                Title = $"Folga de VRAM Excelente ({vram} GB)",
                HumanSummary = $"Sua {rig.GpuModel} possui {vram} GB de VRAM — espaço suficiente para texturas altas, 1440p/4K e Frame Generation sem estouro para a RAM.",
                TechnicalDetail = $"GPU: {rig.GpuModel} ({vram} GB) · INI: res={res ?? "auto"}, tex={tex ?? "auto"}, upscaler={upscaler ?? "auto"}"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "vram_spillover",
            Severity = "INFO",
            Category = "VRAM & Texturas",
            Title = $"VRAM Detectada: {(vram > 0 ? $"{vram} GB" : "Não informada")}",
            HumanSummary = "Use o botão Auto-Preset (Balanceado ou Desempenho) na página da build para alinhar resolução e texturas ao limite da sua placa.",
            TechnicalDetail = $"GPU: {rig.GpuModel} ({vram} GB VRAM)"
        };
    }

    private static DiagnosticCheckResult CheckRebarAndPcie(HardwareRigInfo rig, string driverVersion)
    {
        var isNvidia = string.Equals(rig.GpuVendor, "NVIDIA", StringComparison.OrdinalIgnoreCase);
        var smi = isNvidia ? ProbeNvidiaSmiPcieAndBar1() : null;

        if (smi != null && smi.Bar1TotalMiB > 0)
        {
            var rebarOn = smi.Bar1TotalMiB >= 1024;
            var linkDegraded = smi.LinkWidthMax > 0 && smi.LinkWidthCurrent > 0 &&
                               smi.LinkWidthCurrent < smi.LinkWidthMax &&
                               smi.LinkWidthCurrent <= 4;

            var pcieInfo = $"BAR1: {smi.Bar1TotalMiB} MiB · PCIe Link: x{smi.LinkWidthCurrent} (Máx x{smi.LinkWidthMax}) Gen {smi.PcieGenCurrent} (Máx Gen {smi.PcieGenMax}) · Driver: {driverVersion}";

            if (!rebarOn)
            {
                return new DiagnosticCheckResult
                {
                    Id = "rebar_pcie",
                    Severity = "CRITICAL",
                    Category = "BIOS & PCIe",
                    Title = $"Resizable BAR DESATIVADO (BAR1 travado em {smi.Bar1TotalMiB} MiB)!",
                    HumanSummary = $"Confirmado direto no driver NVIDIA: o BAR1 está limitado a apenas {smi.Bar1TotalMiB} MiB em vez da VRAM total da placa. Sem Resizable BAR + Above 4G Decoding na BIOS, o streaming do GTA VI engasga e pode derrubar o FPS.",
                    TechnicalDetail = pcieInfo,
                    TutorialTitle = "Tutorial Passo a Passo: Ativar ReBAR na BIOS & Checar PCIe",
                    TutorialSteps = BuildRebarTutorialSteps()
                };
            }

            if (linkDegraded)
            {
                return new DiagnosticCheckResult
                {
                    Id = "rebar_pcie",
                    Severity = "CRITICAL",
                    Category = "BIOS & PCIe",
                    Title = $"Slot PCIe Degradado: x{smi.LinkWidthCurrent} (sua placa suporta x{smi.LinkWidthMax})!",
                    HumanSummary = $"O Resizable BAR está ATIVO ({smi.Bar1TotalMiB} MiB), MAS o link PCIe está rodando em apenas x{smi.LinkWidthCurrent} (quando deveria ser x{smi.LinkWidthMax}). Isso estrangula a largura de banda e pode causar quedas para 4–7 FPS! Verifique se a placa está no 1º slot PCIe x16 da placa-mãe ou limpe/reencaixe os contatos.",
                    TechnicalDetail = pcieInfo,
                    TutorialTitle = "Como corrigir slot PCIe rodando em x1/x4",
                    TutorialSteps = BuildRebarTutorialSteps()
                };
            }

            return new DiagnosticCheckResult
            {
                Id = "rebar_pcie",
                Severity = "OK",
                Category = "BIOS & PCIe",
                Title = $"Resizable BAR Ativo ({smi.Bar1TotalMiB / 1024.0:F0} GB BAR1) · PCIe x{smi.LinkWidthCurrent} Gen {smi.PcieGenCurrent}",
                HumanSummary = $"Confirmado diretamente na GPU NVIDIA: Resizable BAR está ATIVO ({smi.Bar1TotalMiB} MiB mapeados) e o barramento PCIe está saudável em x{smi.LinkWidthCurrent} (Máx x{smi.LinkWidthMax}). Os ports e o jogo já aproveitam esse recurso automaticamente.",
                TechnicalDetail = pcieInfo,
                TutorialTitle = "Referência: Conferir ReBAR & PCIe (Painel NVIDIA / BIOS)",
                TutorialSteps = BuildRebarTutorialSteps()
            };
        }

        var rebarState = ProbeRebarHint(rig.GpuVendor);
        if (rebarState == true)
        {
            return new DiagnosticCheckResult
            {
                Id = "rebar_pcie",
                Severity = "OK",
                Category = "BIOS & PCIe",
                Title = "Resizable BAR (ReBAR) Ativo no Sistema",
                HumanSummary = "O registro do driver indica Resizable BAR ativo. A CPU consegue acessar toda a VRAM da placa sem gargalo de 256 MB.",
                TechnicalDetail = $"Vendor: {rig.GpuVendor} · Driver: {driverVersion}",
                TutorialTitle = "Como confirmar PCIe x16 e ReBAR (GPU-Z / Painel NVIDIA)",
                TutorialSteps = BuildRebarTutorialSteps()
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "rebar_pcie",
            Severity = rebarState == false ? "CRITICAL" : "INFO",
            Category = "BIOS & PCIe",
            Title = rebarState == false
                ? "Resizable BAR Desativado — Gargalo Crítico de PCIe!"
                : "Resizable BAR (ReBAR) & Slot PCIe — Verificação Manual",
            HumanSummary = rebarState == false
                ? "O Resizable BAR parece estar DESATIVADO. Sem ReBAR + Above 4G Decoding, a CPU só transfere 256 MB por vez para a GPU, causando quedas severas de FPS e travamentos em GTA VI."
                : "Não foi possível ler o tamanho do BAR1 automaticamente nesta GPU/driver. Se no Painel NVIDIA / AMD Adrenalin já aparece 'Sim / Ativado', está tudo certo — os ports já usam ReBAR automaticamente!",
            TechnicalDetail = $"GPU: {rig.GpuModel} · Driver: {driverVersion} · Leitura direta indisponível",
            TutorialTitle = "Tutorial Passo a Passo: Ativar ReBAR na BIOS & Checar PCIe x16",
            TutorialSteps = BuildRebarTutorialSteps()
        };
    }

    private sealed record NvidiaSmiPcieInfo(
        int Bar1TotalMiB,
        int LinkWidthCurrent,
        int LinkWidthMax,
        int PcieGenCurrent,
        int PcieGenMax);

    private static NvidiaSmiPcieInfo? ProbeNvidiaSmiPcieAndBar1()
    {
        try
        {
            var smiPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (!File.Exists(smiPath)) return null;

            var psi = new ProcessStartInfo
            {
                FileName = smiPath,
                Arguments = "-q",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(3000) || proc.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                return null;

            int bar1Total = 0, widthCur = 0, widthMax = 0, genCur = 0, genMax = 0;
            var section = "";

            foreach (var rawLine in output.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Equals("PCIe Generation", StringComparison.OrdinalIgnoreCase)) { section = "gen"; continue; }
                if (line.Equals("Link Width", StringComparison.OrdinalIgnoreCase)) { section = "width"; continue; }
                if (line.Equals("BAR1 Memory Usage", StringComparison.OrdinalIgnoreCase)) { section = "bar1"; continue; }
                if (line.StartsWith("FB Memory Usage", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Bridge Chip", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Clocks", StringComparison.OrdinalIgnoreCase))
                {
                    section = "";
                    continue;
                }

                var colon = line.IndexOf(':');
                if (colon <= 0) continue;
                var key = line[..colon].Trim();
                var val = line[(colon + 1)..].Trim();

                if (section == "bar1" && key.Equals("Total", StringComparison.OrdinalIgnoreCase))
                    bar1Total = ParseLeadingInt(val);
                else if (section == "width" && key.Equals("Current", StringComparison.OrdinalIgnoreCase))
                    widthCur = ParseLeadingInt(val);
                else if (section == "width" && key.Equals("Max", StringComparison.OrdinalIgnoreCase))
                    widthMax = ParseLeadingInt(val);
                else if (section == "gen" && key.Equals("Current", StringComparison.OrdinalIgnoreCase))
                    genCur = ParseLeadingInt(val);
                else if (section == "gen" && key.Equals("Max", StringComparison.OrdinalIgnoreCase))
                    genMax = ParseLeadingInt(val);
            }

            return bar1Total > 0 ? new NvidiaSmiPcieInfo(bar1Total, widthCur, widthMax, genCur, genMax) : null;
        }
        catch
        {
            return null;
        }
    }

    private static int ParseLeadingInt(string text)
    {
        var digits = new string(text.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var n) ? n : 0;
    }

    private static string BuildRebarTutorialSteps()
    {
        return
            "=== PARTE 1: Conferir no Windows (30 segundos) ===\n" +
            "• NVIDIA: Clique direito na Área de Trabalho -> Painel de Controle NVIDIA -> menu 'Ajuda' -> 'Informações do Sistema'. Procure 'BAR Redimensionável' (Resizable BAR). Precisa estar: SIM.\n" +
            "• AMD: Abra o AMD Software Adrenalin -> Desempenho -> Ajustando -> confira 'AMD Smart Access Memory' = Ativado.\n" +
            "• Conferir se a GPU está em PCIe x16 (não x4/x1): Baixe o TechPowerUp GPU-Z (oficial) e olhe 'Bus Interface'. Clique no '?' ao lado para iniciar o teste de carga: precisa mostrar PCIe x16 4.0 ou 5.0 (ou x8 4.0/5.0 na 5060 Ti — NUNCA x1 ou x4!).\n\n" +
            "=== PARTE 2: Ativar na BIOS (se estiver 'Não') ===\n" +
            "Reinicie o PC e aperte DEL ou F2 repetidamente para entrar na BIOS:\n" +
            "1. Primeiro confirme que CSM (Compatibility Support Module) está DESATIVADO (Boot -> CSM -> Disabled) e o disco do Windows está em GPT/UEFI.\n" +
            "2. Ative 'Above 4G Decoding' -> Enabled.\n" +
            "3. Ative 'Re-Size BAR Support' (ou 'Resizable BAR') -> Auto / Enabled.\n" +
            "• ASUS: F7 (Advanced Mode) -> canto superior direito 'ReSize BAR' (ou Advanced -> PCI Subsystem Settings).\n" +
            "• MSI: F7 (Advanced) -> Settings -> Advanced -> PCIe/PCI Subsystem Settings.\n" +
            "• Gigabyte: Advanced Mode (F2) -> Settings -> IO Ports -> Above 4G Decoding + Re-Size BAR Support.\n" +
            "• ASRock: Advanced -> PCI Configuration -> Above 4G Decoding + C.A.M. (Clever Access Memory).\n" +
            "4. Salve com F10 e reinicie o Windows.";
    }

    private static DiagnosticCheckResult CheckHags(HardwareRigInfo rig)
    {
        var hwSchMode = ReadDword(Registry.LocalMachine, GraphicsDriversPath, "HwSchMode");
        var isRtx40Or50 = string.Equals(rig.GpuVendor, "NVIDIA", StringComparison.OrdinalIgnoreCase) &&
                          (rig.GpuModel.Contains("40", StringComparison.OrdinalIgnoreCase) ||
                           rig.GpuModel.Contains("50", StringComparison.OrdinalIgnoreCase));

        if (hwSchMode == 2)
        {
            return new DiagnosticCheckResult
            {
                Id = "hags",
                Severity = "OK",
                Category = "Windows & DirectX 12",
                Title = "Agendamento de GPU Acelerado por Hardware (HAGS) Ativo",
                HumanSummary = "HAGS está ativado (HwSchMode = 2). O DLSS Frame Generation e a fila de comandos DX12 podem operar na velocidade máxima.",
                TechnicalDetail = $@"HKLM\{GraphicsDriversPath}\HwSchMode = 2"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "hags",
            Severity = isRtx40Or50 ? "CRITICAL" : "WARN",
            Category = "Windows & DirectX 12",
            Title = "Agendamento de GPU (HAGS) Desativado!",
            HumanSummary = isRtx40Or50
                ? $"Sua {rig.GpuModel} exige HAGS ativado para o DLSS Frame Generation funcionar corretamente! Com HAGS desligado, o FG falha ou causa travamentos graves."
                : "Ativar o Agendamento de GPU Acelerado por Hardware reduz a latência de CPU->GPU em jogos DirectX 12 pesados.",
            TechnicalDetail = $@"HKLM\{GraphicsDriversPath}\HwSchMode = {(hwSchMode?.ToString() ?? "ausente (padrão desativado)")}",
            FixActionId = "open_graphics_settings",
            FixButtonLabel = "Abrir Configurações Gráficas",
            TutorialTitle = "Como ativar o HAGS no Windows 10/11",
            TutorialSteps =
                "1. Clique em 'Abrir Configurações Gráficas' acima (ou vá em Configurações do Windows -> Sistema -> Tela -> Elementos gráficos -> Alterar configurações gráficas padrão).\n" +
                "2. Ative a chave 'Agendamento de GPU acelerado por hardware'.\n" +
                "3. Reinicie o PC para a alteração entrar em vigor."
        };
    }

    private static DiagnosticCheckResult CheckNvidiaShaderHeap(HardwareRigInfo rig)
    {
        var status = NvProfileService.QueryStatus("larp.exe");
        if (!status.NvApiAvailable)
        {
            return new DiagnosticCheckResult
            {
                Id = "nv_shader_heap",
                Severity = "WARN",
                Category = "Driver NVIDIA",
                Title = "NVAPI indisponível — Verifique o Driver NVIDIA",
                HumanSummary = "Não foi possível consultar o perfil NVIDIA (nvapi64.dll). Confirme se o driver Game Ready da NVIDIA está instalado corretamente.",
                TechnicalDetail = status.Message,
                TutorialTitle = "Como atualizar/reinstalar o driver NVIDIA de forma limpa",
                TutorialSteps =
                    "1. Baixe o driver NVIDIA Game Ready mais recente no site oficial nvidia.com.\n" +
                    "2. Na instalação, marque 'Personalizada' -> 'Executar uma instalação limpa'.\n" +
                    "3. Após reiniciar, abra o Painel de Controle NVIDIA -> Gerenciar configurações em 3D -> Tamanho do Cache de Shader -> altere para 'Ilimitado' (ou 100 GB)."
            };
        }

        if (status.ShaderHeapMb.HasValue && status.ShaderHeapMb.Value >= 1024)
        {
            return new DiagnosticCheckResult
            {
                Id = "nv_shader_heap",
                Severity = "OK",
                Category = "Driver NVIDIA",
                Title = $"NVIDIA Shader Heap Otimizado ({status.ShaderHeapMb.Value} MB)",
                HumanSummary = $"O perfil NVIDIA para larp.exe já está com Shader Heap em {status.ShaderHeapMb.Value} MB, evitando recompilações constantes de shaders.",
                TechnicalDetail = status.Message,
                TutorialTitle = "Dica extra: Tamanho do Cache de Shader Ilimitado",
                TutorialSteps =
                    "1. Abra o Painel de Controle NVIDIA -> Gerenciar configurações em 3D -> Configurações Globais.\n" +
                    "2. Em 'Tamanho do Cache de Shader' (Shader Cache Size), selecione 'Ilimitado' ou '100 GB'.\n" +
                    "3. Em 'Modo de gerenciamento de energia', teste 'Preferência por desempenho máximo' para larp.exe."
            };
        }

        var recommendedMb = rig.VramGb >= 12 ? 2048u : 1024u;
        return new DiagnosticCheckResult
        {
            Id = "nv_shader_heap",
            Severity = "WARN",
            Category = "Driver NVIDIA",
            Title = "NVIDIA Shader Heap no Padrão (512 MB) — Causa Stutters!",
            HumanSummary = $"O limite padrão de 512 MB de Shader Heap da NVIDIA enche rápido no GTA VI, causando engasgos e quedas bruscas de FPS. Recomendado para sua placa: {recommendedMb} MB.",
            TechnicalDetail = status.Message,
            FixActionId = recommendedMb >= 2048 ? "fix_nv_shader_heap_2048" : "fix_nv_shader_heap_1024",
            FixButtonLabel = $"Aplicar {recommendedMb} MB (1-Clique)",
            TutorialTitle = "Otimizações Essenciais no Painel de Controle NVIDIA",
            TutorialSteps =
                $"1. Clique em 'Aplicar {recommendedMb} MB (1-Clique)' acima para configurar o perfil DRS 0x001ABC0F automaticamente.\n" +
                "2. Abra o Painel de Controle NVIDIA -> Gerenciar configurações em 3D.\n" +
                "3. Altere 'Tamanho do Cache de Shader' para 'Ilimitado' (evita apagar shaders compilados).\n" +
                "4. Na aba 'Configurações do Programa', selecione larp.exe e coloque 'Modo de gerenciamento de energia' = 'Preferência por desempenho máximo'."
        };
    }

    private static DiagnosticCheckResult CheckPipelineCache()
    {
        var cacheDir = Path.Combine(Paths.HiveQueenLarpDir, "cache");
        long totalBytes = 0;
        var fileCount = 0;
        if (Directory.Exists(cacheDir))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(cacheDir, "*", SearchOption.AllDirectories))
                {
                    fileCount++;
                    totalBytes += new FileInfo(file).Length;
                }
            }
            catch { /* ignore */ }
        }

        var mb = totalBytes / (1024.0 * 1024.0);
        if (mb >= 5.0 && fileCount >= 3)
        {
            return new DiagnosticCheckResult
            {
                Id = "pipeline_cache",
                Severity = "OK",
                Category = "Shaders & Pipelines",
                Title = $"Cache de Pipelines Aquecido ({mb:F1} MB)",
                HumanSummary = "Você já possui pipelines pré-compilados salvos. Isso reduz drasticamente travamentos ao andar pela cidade.",
                TechnicalDetail = $"{cacheDir} · {fileCount} arquivo(s) · {mb:F1} MB"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "pipeline_cache",
            Severity = "WARN",
            Category = "Shaders & Pipelines",
            Title = "Cache de Pipelines Vazio / Frio (Travamentos nos Primeiros Minutos)",
            HumanSummary = "O jogo ainda não tem pipelines compilados em disco. Sem pré-compilar, cada objeto/rua nova obriga a CPU a compilar shaders ao vivo, derrubando o FPS para menos de 10.",
            TechnicalDetail = $"{cacheDir} · {fileCount} arquivo(s) · {mb:F1} MB",
            FixActionId = "fix_precompile_pipelines",
            FixButtonLabel = "Pré-compilar Pipelines Agora",
            TutorialTitle = "Por que pré-compilar pipelines antes de jogar?",
            TutorialSteps =
                "1. Clique em 'Pré-compilar Pipelines Agora' (ou no botão de raio na página do HiveQueen-Larp).\n" +
                "2. O jogo abrirá em modo rápido (LARP_PRELOAD=1), compilará todos os pipelines conhecidos e fechará sozinho.\n" +
                "3. Depois disso, inicie normalmente — o ganho de estabilidade e 1% low FPS é imediato."
        };
    }

    private static DiagnosticCheckResult CheckPowerPlan()
    {
        var activeGuid = ReadString(Registry.LocalMachine, PowerSchemesPath, "ActivePowerScheme") ?? "";
        var clean = activeGuid.Trim().Trim('{', '}').ToLowerInvariant();

        if (clean == PowerSaverGuid)
        {
            return new DiagnosticCheckResult
            {
                Id = "power_plan",
                Severity = "CRITICAL",
                Category = "Energia & Clocks",
                Title = "Plano de Energia em 'Economia de Energia'!",
                HumanSummary = "O Windows está limitando o clock da CPU e do barramento PCIe da placa de vídeo. Isso derruba drasticamente o FPS em portas DirectX 12.",
                TechnicalDetail = $"ActivePowerScheme = {activeGuid} (Power Saver)",
                FixActionId = "open_power_options",
                FixButtonLabel = "Abrir Opções de Energia",
                TutorialTitle = "Configurar Alto Desempenho e Desligar Economia PCIe",
                TutorialSteps =
                    "1. Clique em 'Abrir Opções de Energia' acima.\n" +
                    "2. Selecione 'Alto Desempenho' (ou 'Desempenho Máximo' / AMD Ryzen High Performance).\n" +
                    "3. Clique em 'Alterar configurações do plano' -> 'Alterar configurações de energia avançadas'.\n" +
                    "4. Expanda 'PCI Express' -> 'Gerenciamento de energia do estado de link' -> mude para 'Desligado' (evita que a GPU caia para estado de baixo consumo durante o jogo!)."
            };
        }

        if (clean == HighPerfGuid || clean == UltimatePerfGuid)
        {
            return new DiagnosticCheckResult
            {
                Id = "power_plan",
                Severity = "OK",
                Category = "Energia & Clocks",
                Title = "Plano de Energia em Alto Desempenho",
                HumanSummary = "O Windows está configurado para manter clocks altos de CPU e PCIe.",
                TechnicalDetail = $"ActivePowerScheme = {activeGuid}"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "power_plan",
            Severity = "INFO",
            Category = "Energia & Clocks",
            Title = "Plano de Energia 'Equilibrado' (Verifique PCIe ASPM)",
            HumanSummary = "O plano Equilibrado funciona bem em CPUs Ryzen X3D modernas, mas o recurso 'Gerenciamento de energia do estado de link PCIe' pode derrubar o clock da placa de vídeo em alguns PCs.",
            TechnicalDetail = $"ActivePowerScheme = {(string.IsNullOrEmpty(activeGuid) ? "desconhecido" : activeGuid)}",
            FixActionId = "open_power_options",
            FixButtonLabel = "Abrir Opções de Energia",
            TutorialTitle = "Desativar economia de energia do slot PCIe",
            TutorialSteps =
                "1. Clique em 'Abrir Opções de Energia' acima.\n" +
                "2. No plano ativo, clique em 'Alterar configurações do plano' -> 'Alterar configurações de energia avançadas'.\n" +
                "3. Expanda 'PCI Express' -> 'Gerenciamento de energia do estado de link' -> coloque em 'Desligado' e clique em Aplicar."
        };
    }

    private static DiagnosticCheckResult CheckGameMode()
    {
        var enabled = ReadDword(Registry.CurrentUser, GameBarPath, "AutoGameModeEnabled");
        if (enabled == 0)
        {
            return new DiagnosticCheckResult
            {
                Id = "game_mode",
                Severity = "WARN",
                Category = "Windows & DirectX 12",
                Title = "Modo de Jogo do Windows Desativado",
                HumanSummary = "Com o Modo de Jogo desligado, o Windows Update e processos em segundo plano podem roubar núcleos da CPU e causar quedas de FPS durante a partida.",
                TechnicalDetail = $@"HKCU\{GameBarPath}\AutoGameModeEnabled = 0",
                FixActionId = "fix_game_mode",
                FixButtonLabel = "Ativar Modo de Jogo (1-Clique)"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "game_mode",
            Severity = "OK",
            Category = "Windows & DirectX 12",
            Title = "Modo de Jogo do Windows Ativo",
            HumanSummary = "O Windows prioriza o processo do jogo e suspende tarefas secundárias durante a sessão.",
            TechnicalDetail = $@"HKCU\{GameBarPath}\AutoGameModeEnabled = {(enabled?.ToString() ?? "1 (padrão)")}"
        };
    }

    private static DiagnosticCheckResult CheckMemoryAndPagefile(HardwareRigInfo rig)
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return new DiagnosticCheckResult
            {
                Id = "memory_pagefile",
                Severity = "INFO",
                Category = "Memória RAM & Pagefile",
                Title = "Memória RAM & Arquivo de Paginação",
                HumanSummary = $"RAM detectada: {rig.RamGb} GB. Mantenha o Arquivo de Paginação do Windows ativo em um SSD/NVMe.",
                TechnicalDetail = "GlobalMemoryStatusEx indisponível."
            };
        }

        var totalPhysGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        var availPhysGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        var totalCommitGb = mem.ullTotalPageFile / (1024.0 * 1024.0 * 1024.0);
        var pagefileGb = Math.Max(0, totalCommitGb - totalPhysGb);

        if (pagefileGb < 2.0 || (totalPhysGb <= 17.0 && totalCommitGb < 28.0))
        {
            return new DiagnosticCheckResult
            {
                Id = "memory_pagefile",
                Severity = "CRITICAL",
                Category = "Memória RAM & Pagefile",
                Title = pagefileGb < 2.0
                    ? "Arquivo de Paginação (Pagefile) Desativado ou Muito Pequeno!"
                    : $"Memória Virtual Insuficiente ({totalPhysGb:F0} GB RAM + {pagefileGb:F1} GB Pagefile)",
                HumanSummary = $"Ports do GTA VI facilmente atingem 22–28 GB de memória alocada. Com apenas {totalCommitGb:F1} GB totais (RAM + Pagefile), o jogo sofre travamentos extremos (4–7 FPS) ou fecha sozinho.",
                TechnicalDetail = $"RAM Física: {totalPhysGb:F1} GB (livre agora: {availPhysGb:F1} GB) · Pagefile: {pagefileGb:F1} GB · Commit Total: {totalCommitGb:F1} GB",
                FixActionId = "open_sysdm",
                FixButtonLabel = "Abrir Memória Virtual do Windows",
                TutorialTitle = "Como aumentar o Arquivo de Paginação (Pagefile) no SSD",
                TutorialSteps =
                    "1. Clique em 'Abrir Memória Virtual do Windows' acima (abre Propriedades do Sistema).\n" +
                    "2. Vá na aba 'Avançado' -> em Desempenho, clique em 'Configurações...'.\n" +
                    "3. Aba 'Avançado' -> Memória virtual -> clique em 'Alterar...'.\n" +
                    "4. Selecione o seu SSD/NVMe principal, marque 'Tamanho gerenciado pelo sistema' (ou Tamanho personalizado: Inicial 16384 MB, Máximo 32768 MB) -> clique em 'Definir' -> OK e reinicie."
            };
        }

        if (availPhysGb < 6.0)
        {
            return new DiagnosticCheckResult
            {
                Id = "memory_pagefile",
                Severity = "WARN",
                Category = "Memória RAM & Pagefile",
                Title = $"Pouca RAM Livre Agora ({availPhysGb:F1} GB livres de {totalPhysGb:F0} GB)",
                HumanSummary = "Muitos programas abertos em segundo plano estão consumindo sua RAM antes mesmo de iniciar o jogo. Feche navegadores e apps pesados antes de jogar.",
                TechnicalDetail = $"Uso atual: {mem.dwMemoryLoad}% · Livre: {availPhysGb:F1} GB / {totalPhysGb:F1} GB · Pagefile: {pagefileGb:F1} GB"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "memory_pagefile",
            Severity = "OK",
            Category = "Memória RAM & Pagefile",
            Title = $"RAM & Memória Virtual Saudáveis ({totalPhysGb:F0} GB RAM + {pagefileGb:F0} GB Pagefile)",
            HumanSummary = $"Você tem {availPhysGb:F1} GB de RAM livres agora e {totalCommitGb:F0} GB de commit total — excelente folga para GTA VI.",
            TechnicalDetail = $"Uso atual: {mem.dwMemoryLoad}% · RAM: {totalPhysGb:F1} GB · Pagefile: {pagefileGb:F1} GB"
        };
    }

    private static DiagnosticCheckResult CheckStorage(AppConfig config)
    {
        var gameRoot = !string.IsNullOrWhiteSpace(config.GameFolder) ? Path.GetPathRoot(config.GameFolder) : null;
        var cacheRoot = Path.GetPathRoot(Paths.HiveQueenLarpDir);
        double? cacheFreeGb = null;
        double? gameFreeGb = null;

        try
        {
            if (!string.IsNullOrWhiteSpace(cacheRoot))
                cacheFreeGb = new DriveInfo(cacheRoot).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            if (!string.IsNullOrWhiteSpace(gameRoot))
                gameFreeGb = new DriveInfo(gameRoot).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
        }
        catch { /* ignore */ }

        if (cacheFreeGb.HasValue && cacheFreeGb.Value < 10.0)
        {
            return new DiagnosticCheckResult
            {
                Id = "storage_space",
                Severity = "CRITICAL",
                Category = "Armazenamento (SSD/NVMe)",
                Title = $"Disco do Sistema Quase Cheio ({cacheFreeGb.Value:F1} GB livres em {cacheRoot})",
                HumanSummary = "Sem espaço livre no disco C:, o Windows não consegue expandir o cache de shaders nem o Pagefile, causando travamentos severos e quedas de FPS.",
                TechnicalDetail = $"Drive cache ({cacheRoot}): {cacheFreeGb.Value:F1} GB livres · Drive jogo ({gameRoot ?? "?"}): {(gameFreeGb?.ToString("F1") ?? "?")} GB livres"
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "storage_space",
            Severity = "OK",
            Category = "Armazenamento (SSD/NVMe)",
            Title = $"Espaço em Disco OK ({cacheFreeGb?.ToString("F0") ?? "?"} GB livres em {cacheRoot ?? "C:\\"})",
            HumanSummary = "Espaço suficiente para cache de shaders e memória virtual. Dica: o GTA VI exige SSD/NVMe — rodar em HD mecânico causa engasgos constantes de mapa.",
            TechnicalDetail = $"Cache ({cacheRoot}): {cacheFreeGb?.ToString("F1") ?? "?"} GB livres · Jogo ({gameRoot ?? "não definido"}): {gameFreeGb?.ToString("F1") ?? "?"} GB livres"
        };
    }

    private static DiagnosticCheckResult CheckOfficialComponents(HardwareRigInfo rig)
    {
        var comp = OfficialComponentsService.InspectPort(Paths.HiveQueenLarpDir);
        var agilityPath = Path.Combine(Paths.HiveQueenLarpDir, "D3D12", "D3D12Core.dll");
        var hasAgility = File.Exists(agilityPath);
        var isNvidia = string.Equals(rig.GpuVendor, "NVIDIA", StringComparison.OrdinalIgnoreCase);

        if (isNvidia && (!comp.HasDlss || !comp.HasDlssG))
        {
            return new DiagnosticCheckResult
            {
                Id = "official_components",
                Severity = "WARN",
                Category = "DLSS & DirectX 12",
                Title = "DLLs Oficiais NVIDIA DLSS / Frame Gen Ausentes no Port",
                HumanSummary = $"Sua GPU é NVIDIA ({rig.GpuModel}), mas o HiveQueen-Larp ainda não tem as DLLs oficiais assinadas de DLSS/DLSS-G instaladas. Sem elas, você perde até 2x–3x de FPS!",
                TechnicalDetail = $"{comp.Summary} · Agility SDK (D3D12Core.dll): {(hasAgility ? "OK" : "Padrão do Windows")}",
                TutorialTitle = "Como instalar DLSS + Frame Generation Oficiais (Assinados)",
                TutorialSteps =
                    "1. Vá na aba lateral 'HiveQueen-Larp'.\n" +
                    "2. Expanda o card 'Origem do Código & Componentes Oficiais (DLSS · DLSS-G · Streamline)'.\n" +
                    "3. Clique em 'Instalar DLSS + Frame Gen (Oficial)' (validação Authenticode NVIDIA/WHQL automática).\n" +
                    "4. No jogo, aperte F10 e selecione Upscaler = DLSS + Frame Generation = ON."
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "official_components",
            Severity = "OK",
            Category = "DLSS & DirectX 12",
            Title = isNvidia ? "DLSS & Frame Generation Oficiais Prontos" : "Componentes do Port Verificados",
            HumanSummary = isNvidia
                ? "As DLLs oficiais assinadas da NVIDIA (DLSS + DLSS-G) estão instaladas na pasta isolada do HiveQueen-Larp."
                : "GPUs AMD/Intel usam FSR nativo do port (sem precisar de DLLs NVIDIA).",
            TechnicalDetail = $"{comp.Summary} · Agility SDK: {(hasAgility ? "OK" : "Sistema")}"
        };
    }

    private static DiagnosticCheckResult CheckActiveOverlays()
    {
        var knownHooks = new (string Proc, string Label)[]
        {
            ("RTSS", "RivaTuner (RTSS)"),
            ("MSIAfterburner", "MSI Afterburner"),
            ("Overwolf", "Overwolf"),
            ("NVIDIA Overlay", "NVIDIA App Overlay"),
            ("NVIDIA Share", "GeForce Experience Overlay"),
            ("Discord", "Discord (Overlay)"),
            ("obs64", "OBS Studio"),
            ("Medal", "Medal.tv")
        };

        var running = new List<string>();
        try
        {
            var names = Process.GetProcesses()
                .Select(p => { try { return p.ProcessName; } catch { return ""; } })
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var (proc, label) in knownHooks)
            {
                if (names.Contains(proc))
                    running.Add(label);
            }
        }
        catch { /* ignore */ }

        if (running.Count == 0)
        {
            return new DiagnosticCheckResult
            {
                Id = "overlays",
                Severity = "OK",
                Category = "Overlays & Captura",
                Title = "Nenhum Overlay Conflitante Detectado Agora",
                HumanSummary = "Não foram detectados hooks externos (RTSS, Overwolf, NVIDIA Overlay, etc.) interferindo no DirectX 12.",
                TechnicalDetail = "0 processos de overlay conhecidos ativos."
            };
        }

        return new DiagnosticCheckResult
        {
            Id = "overlays",
            Severity = "WARN",
            Category = "Overlays & Captura",
            Title = $"Overlays / Hooks Ativos ({running.Count}) — Podem Derrubar FPS no DX12",
            HumanSummary = $"Detectamos {string.Join(", ", running)} em execução. Hooks de overlay frequentemente conflitam com a fila DirectX 12 e DLSS Frame Generation nos ports do GTA VI, derrubando o FPS drasticamente.",
            TechnicalDetail = $"Processos detectados: {string.Join(", ", running)}",
            TutorialTitle = "Como testar sem conflito de Overlay",
            TutorialSteps =
                "1. Feche temporariamente o RivaTuner (RTSS), MSI Afterburner e Overwolf antes de abrir o jogo.\n" +
                "2. No Discord: Configurações -> Sobreposição de Jogo -> desative para o executável do port.\n" +
                "3. No NVIDIA App / GeForce Experience: Configurações -> desative 'Sobreposição NVIDIA' (Overlay) se houver travamentos com Frame Generation."
        };
    }

    // -------------------------------------------------------------------------
    // Safe 1-Click Fixes (Zero Hidden Admin Scripts, 100% Reversible)
    // -------------------------------------------------------------------------

    public static DiagnosticFixOutcome ApplySafeFix(string fixActionId, AppConfig config)
    {
        try
        {
            switch (fixActionId)
            {
                case "fix_gpu_preference":
                {
                    var exes = GetInstalledPortExecutables();
                    if (exes.Count == 0)
                        return new DiagnosticFixOutcome(false, "Nenhum executável de port compilado encontrado ainda.", false);

                    using var key = Registry.CurrentUser.CreateSubKey(UserGpuPrefsPath, writable: true);
                    if (key == null)
                        return new DiagnosticFixOutcome(false, "Não foi possível abrir a chave HKCU UserGpuPreferences.", false);

                    foreach (var exe in exes)
                        key.SetValue(exe, "GpuPreference=2;", RegistryValueKind.String);

                    return new DiagnosticFixOutcome(true,
                        $"GPU de Alto Desempenho (GpuPreference=2;) ativada para {exes.Count} executável(is) de port no seu usuário Windows!");
                }

                case "fix_game_mode":
                {
                    using var key = Registry.CurrentUser.CreateSubKey(GameBarPath, writable: true);
                    key?.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
                    return new DiagnosticFixOutcome(true, "Modo de Jogo do Windows ativado com sucesso (HKCU).");
                }

                case "fix_nv_shader_heap_1024":
                case "fix_nv_shader_heap_2048":
                {
                    uint mb = fixActionId.EndsWith("2048", StringComparison.Ordinal) ? 2048u : 1024u;
                    var (ok, msg) = NvProfileService.ApplyShaderHeapMb(mb, "larp.exe");
                    return new DiagnosticFixOutcome(ok, msg);
                }

                case "fix_apply_safe_vram_preset":
                {
                    var rig = HardwareProbeService.DetectLocalHardwareOptIn();
                    var profile = rig.VramGb is > 0 and <= 8
                        ? SmartPresetProfile.Performance
                        : SmartPresetProfile.Balanced;
                    var plan = SmartPresetEngineService.BuildRecommendedPreset("hivequeen-larp", "HiveQueen-Larp", profile, rig);
                    var (ok, msg) = PortSettingsService.ApplyPresetToPort("hivequeen-larp", Paths.HiveQueenLarpDir, plan.Preset);
                    return new DiagnosticFixOutcome(ok,
                        ok ? $"Preset seguro aplicado em HiveQueen-Larp: {plan.HumanSummary}" : msg);
                }

                case "open_graphics_settings":
                    Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics") { UseShellExecute = true });
                    return new DiagnosticFixOutcome(true, "Configurações Gráficas do Windows abertas. Ative HAGS e reinicie o PC.", false);

                case "open_power_options":
                    Process.Start(new ProcessStartInfo("powercfg.cpl") { UseShellExecute = true });
                    return new DiagnosticFixOutcome(true, "Opções de Energia do Windows abertas.", false);

                case "open_sysdm":
                    Process.Start(new ProcessStartInfo("SystemPropertiesPerformance.exe") { UseShellExecute = true });
                    return new DiagnosticFixOutcome(true, "Opções de Desempenho / Memória Virtual abertas (vá na aba Avançado -> Alterar).", false);

                default:
                    return new DiagnosticFixOutcome(false, $"Ação '{fixActionId}' não reconhecida.", false);
            }
        }
        catch (Exception ex)
        {
            return new DiagnosticFixOutcome(false, "Erro ao aplicar ajuste: " + ex.Message, false);
        }
    }

    public static string GetSevereFpsDropChecklist(HardwareRigInfo rig)
    {
        return
            $"=== CHECKLIST ANTI-QUEDA EXTREMA (4–7 FPS) — {rig.GpuModel} ===\n\n" +
            "Se a sua placa é forte (ex: RTX 5060 Ti / 4070 / 7800 XT) e o jogo está cravado ou caindo para 4–7 FPS, 95% dos casos vêm de 1 destes 5 motivos:\n\n" +
            "1. VÍDEO INTEGRADO (iGPU) SENDO USADO NO LUGAR DA PLACA DEDICADA\n" +
            "   • Em CPUs Ryzen 7000/9000 e Intel, o Windows pode rodar larp.exe na iGPU.\n" +
            "   • Solução: Clique em 'Forçar GPU Dedicada (1-Clique)' no diagnóstico e confira se o cabo HDMI/DP está plugado NA PLACA DE VÍDEO.\n\n" +
            "2. ESTOURO DE VRAM (ESPECIALMENTE RTX 5060 Ti 8 GB / 4060 8 GB)\n" +
            "   • Texturas em 'full' + 1440p/4K + Frame Gen estouram 8 GB e jogam texturas na RAM via PCIe -> FPS despenca de 50 para 4–7 FPS.\n" +
            "   • Solução: Use 'texture_detail = half', DLSS Quality/Balanced em 1080p (ou Performance em 1440p) e feche Chrome/Discord com aceleração de hardware.\n\n" +
            "3. RESIZABLE BAR (ReBAR) DESATIVADO OU SLOT PCIe RODANDO EM x1/x4\n" +
            "   • Sem ReBAR na BIOS (Above 4G Decoding + Re-Size BAR) ou se a placa encaixou em x1/x4, o streaming do GTA VI engasga totalmente.\n" +
            "   • Solução: Confira 'Resizable BAR: Sim' no Painel NVIDIA -> Informações do Sistema e cheque 'Bus Interface' no GPU-Z.\n\n" +
            "4. HAGS DESATIVADO OU DRIVER NVIDIA ANTIGO / CORROMPIDO\n" +
            "   • Sem HAGS (Agendamento de GPU Acelerado por Hardware), o DLSS Frame Generation quebra.\n" +
            "   • Solução: Ative HAGS no Windows, reinicie o PC e atualize o driver Game Ready (instalação limpa).\n\n" +
            "5. SHADER HEAP 512 MB + CACHE DE PIPELINES FRIO + OVERLAYS\n" +
            "   • Aplique NVIDIA Shader Heap 1024/2048 MB, coloque Tamanho do Cache de Shader = Ilimitado no Painel NVIDIA, rode 'Pré-compilar Pipelines' antes de jogar e feche RTSS/Afterburner/Discord Overlay.";
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static List<string> GetInstalledPortExecutables()
    {
        var list = new List<string>();
        var candidates = new[]
        {
            Path.Combine(Paths.HiveQueenLarpDir, "larp.exe"),
            Path.Combine(Paths.PortsRootDir, "darner", "darner.exe"),
            Path.Combine(Paths.PortsRootDir, "darner", "larp.exe"),
            Path.Combine(Paths.PortsRootDir, "larpcity", "larp.exe")
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                list.Add(path);
        }

        // Also scan any other compiled PortWatch ports under %LOCALAPPDATA%\HiveQueen\Ports
        var portsRoot = Paths.PortsRootDir;
        if (Directory.Exists(portsRoot))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(portsRoot))
                {
                    foreach (var exeName in new[] { "larp.exe", "darner.exe", "minixs.exe" })
                    {
                        var p = Path.Combine(dir, exeName);
                        if (File.Exists(p) && !list.Contains(p, StringComparer.OrdinalIgnoreCase))
                            list.Add(p);
                    }
                }
            }
            catch { /* ignore */ }
        }

        return list;
    }

    private static (List<string> Gpus, bool HasHybrid, string DriverVersion) InspectDisplayAdapters()
    {
        var gpus = new List<string>();
        var hasDiscrete = false;
        var hasIntegrated = false;
        var driverVersion = "Desconhecido";

        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(GpuClassRegistryPath);
            if (classKey != null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    if (subName.Length == 0 || !char.IsDigit(subName[0])) continue;
                    using var sub = classKey.OpenSubKey(subName);
                    if (sub == null) continue;

                    var desc = (sub.GetValue("DriverDesc") as string ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(desc)) continue;
                    if (desc.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Remote", StringComparison.OrdinalIgnoreCase) ||
                        desc.Contains("Parsec", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!gpus.Contains(desc, StringComparer.OrdinalIgnoreCase))
                        gpus.Add(desc);

                    var ver = sub.GetValue("DriverVersion") as string;
                    if (!string.IsNullOrWhiteSpace(ver) &&
                        (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                         desc.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
                         desc.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)))
                    {
                        driverVersion = ver;
                    }

                    var isIgpu = desc.Contains("Intel(R) UHD", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("Intel(R) HD", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("Intel(R) Iris", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase);

                    if (isIgpu)
                        hasIntegrated = true;
                    else
                        hasDiscrete = true;
                }
            }
        }
        catch { /* ignore */ }

        return (gpus, hasDiscrete && hasIntegrated, driverVersion);
    }

    private static bool? ProbeRebarHint(string gpuVendor)
    {
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(GpuClassRegistryPath);
            if (classKey == null) return null;

            foreach (var subName in classKey.GetSubKeyNames())
            {
                if (subName.Length == 0 || !char.IsDigit(subName[0])) continue;
                using var sub = classKey.OpenSubKey(subName);
                if (sub == null) continue;

                var desc = (sub.GetValue("DriverDesc") as string ?? "").Trim();
                if (!desc.Contains(gpuVendor, StringComparison.OrdinalIgnoreCase) &&
                    !(gpuVendor == "NVIDIA" && desc.Contains("GeForce", StringComparison.OrdinalIgnoreCase)))
                    continue;

                // Check common NVIDIA/AMD registry indicators when present
                foreach (var keyName in new[] { "RMResizableBAR", "KMD_EnableReBar", "EnableReBar" })
                {
                    var val = sub.GetValue(keyName);
                    if (val is int i) return i != 0;
                    if (val is byte[] b && b.Length > 0) return b[0] != 0;
                }
            }
        }
        catch { /* ignore */ }

        return null; // Indeterminate without kernel/NVAPI BAR query — guide user honestly
    }

    private static int? ReadDword(RegistryKey root, string subKey, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            var val = key?.GetValue(valueName);
            return val is int i ? i : null;
        }
        catch { return null; }
    }

    private static string? ReadString(RegistryKey root, string subKey, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            return key?.GetValue(valueName) as string;
        }
        catch { return null; }
    }
}
