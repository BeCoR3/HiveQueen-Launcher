// SPDX-License-Identifier: GPL-2.0-only
using System.Text.RegularExpressions;
using HiveQueen.Models;

namespace HiveQueen.Services;

public enum SmartPresetProfile
{
    Performance,
    Balanced,
    Quality
}

public sealed record SmartPresetPlan(
    HardwareRigInfo Rig,
    string PortSlug,
    string EngineFamily,
    SmartPresetProfile Profile,
    string GpuTierLabel,
    string HumanSummary,
    HardwarePresetEntry Preset);

/// <summary>
/// Generates hardware-aware, engine-specific 1-click graphics presets (Performance / Balanced / Quality)
/// tailored to the user's detected GPU generation, VRAM budget, system RAM, and the target port's engine
/// (Larp-family F10 settings.ini, Darner F1 settings, or VIctory-family).
/// 100% local &amp; opt-in (only invoked when the user clicks a preset button).
/// </summary>
public static class SmartPresetEngineService
{
    private enum GpuClass
    {
        NvidiaRtx50,
        NvidiaRtx40,
        NvidiaRtx2030,
        NvidiaGtx,
        AmdRdna4,
        AmdModern,
        AmdLegacy,
        IntelOrOther
    }

    public static SmartPresetPlan BuildRecommendedPreset(
        string portSlug,
        string portDisplayName,
        SmartPresetProfile profile,
        HardwareRigInfo? preDetectedRig = null)
    {
        var normSlug = CommunityHubService.NormalizePortSlug(portSlug);
        var rig = preDetectedRig ?? HardwareProbeService.DetectLocalHardwareOptIn();
        var gpuClass = ClassifyGpu(rig.GpuModel, rig.GpuVendor);
        var vram = Math.Max(4, rig.VramGb);
        var ram = Math.Max(8, rig.RamGb);
        var engine = ResolveEngineFamily(normSlug);

        // Determine VRAM tier (1: <=6GB, 2: 7-9GB, 3: 10-14GB, 4: >=15GB)
        var vramTier = vram <= 6 ? 1 : (vram <= 9 ? 2 : (vram <= 14 ? 3 : 4));
        var isHighEndGpu = gpuClass is GpuClass.NvidiaRtx50 or GpuClass.NvidiaRtx40 or GpuClass.AmdRdna4
                           || Regex.IsMatch(rig.GpuModel ?? "", @"\b(3080|3090|6800|6900|6950|7800|7900)\b", RegexOptions.IgnoreCase);

        // Upscaler & Frame Generator matched to GPU architecture + engine
        var forceFsrEngine = normSlug.Contains("amd", StringComparison.OrdinalIgnoreCase);
        var canUseDlss = !forceFsrEngine && gpuClass is GpuClass.NvidiaRtx50 or GpuClass.NvidiaRtx40 or GpuClass.NvidiaRtx2030;
        var canUseDlssFg = !forceFsrEngine && gpuClass is GpuClass.NvidiaRtx50 or GpuClass.NvidiaRtx40;

        var upscaler = canUseDlss ? "dlss" : "fsr";
        var frameGenerator = canUseDlssFg ? "dlss" : "fsr";

        // Console profile, Resolution, Upscaler Mode, Frame Gen, Texture Detail
        string consoleMode;
        string resolution;
        string upscalerMode;
        string frameGen;
        string textureDetail;
        string frameRateCap;
        string reflex = rig.GpuVendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase)
            ? (profile == SmartPresetProfile.Performance ? "boost" : "on")
            : "off";

        switch (profile)
        {
            case SmartPresetProfile.Performance:
                consoleMode = vramTier == 1 ? "series-s" : "series-x";
                resolution = vramTier switch
                {
                    1 => "1280x720",
                    2 => "1920x1080",
                    3 => "1920x1080",
                    _ => "2560x1440"
                };
                upscalerMode = vramTier <= 2 ? "performance" : "balanced";
                frameGen = (gpuClass == GpuClass.AmdLegacy && vramTier == 1) ? "off" : "2x";
                textureDetail = vramTier switch
                {
                    1 => "2 levels down",
                    2 => "1 level down",
                    _ => "full"
                };
                frameRateCap = "60";
                break;

            case SmartPresetProfile.Quality:
                consoleMode = "series-x";
                resolution = vramTier switch
                {
                    1 => "1920x1080",
                    2 => isHighEndGpu ? "2560x1440" : "1920x1080",
                    3 => "2560x1440",
                    _ => isHighEndGpu ? "3840x2160" : "2560x1440"
                };
                upscalerMode = "quality";
                frameGen = vramTier >= 2 ? "2x" : "off";
                textureDetail = vramTier switch
                {
                    1 => "2 levels down",
                    2 => resolution == "2560x1440" ? "1 level down" : "full",
                    _ => "full"
                };
                frameRateCap = "60";
                break;

            default: // Balanced (Recommended)
                consoleMode = vramTier == 1 ? "series-s" : "series-x";
                resolution = vramTier switch
                {
                    1 => "1664x936",
                    2 => "1920x1080",
                    3 => "2560x1440",
                    _ => "2560x1440"
                };
                upscalerMode = vramTier <= 2 ? "balanced" : "quality";
                frameGen = vramTier >= 2 ? "2x" : "off";
                textureDetail = vramTier switch
                {
                    1 => "2 levels down",
                    2 => "1 level down",
                    _ => "full"
                };
                frameRateCap = "60";
                break;
        }

        // Extra VRAM protection if system RAM <= 16 GB on 8 GB GPU
        if (ram <= 16 && vramTier == 2 && textureDetail == "full")
            textureDetail = "1 level down";

        var ini = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["resolution"] = resolution,
            ["frame_rate"] = frameRateCap,
            ["upscaler"] = upscaler,
            ["upscaler_mode"] = upscalerMode,
            ["upscaler_sharpening"] = profile == SmartPresetProfile.Performance ? "0.4" : "0.3",
            ["frame_generation"] = frameGen,
            ["frame_generator"] = frameGenerator,
            ["reflex"] = reflex,
            ["texture_detail"] = textureDetail,
            ["motion_blur"] = profile == SmartPresetProfile.Quality ? "on" : "off",
            ["taa"] = "1"
        };

        // Engine-specific extended tuning
        if (engine == "Larp-Family")
        {
            var shadowQ = profile switch
            {
                SmartPresetProfile.Performance => "low",
                SmartPresetProfile.Balanced => vramTier <= 2 ? "medium" : "high",
                _ => vramTier >= 3 ? "high" : "medium"
            };
            var giQ = profile switch
            {
                SmartPresetProfile.Performance => "low",
                SmartPresetProfile.Balanced => vramTier <= 2 ? "medium" : "high",
                _ => vramTier >= 4 ? "ultra" : "high"
            };
            var volQ = profile switch
            {
                SmartPresetProfile.Performance => "low",
                SmartPresetProfile.Balanced => "medium",
                _ => vramTier >= 3 ? "high" : "medium"
            };
            var waterQ = profile switch
            {
                SmartPresetProfile.Performance => "low",
                SmartPresetProfile.Balanced => "medium",
                _ => "high"
            };
            var rtQ = profile switch
            {
                SmartPresetProfile.Performance => "low",
                SmartPresetProfile.Balanced => vramTier <= 2 ? "low" : "medium",
                _ => vramTier >= 4 ? "high" : "medium"
            };

            ini["directional_shadow_quality"] = shadowQ;
            ini["local_shadow_quality"] = shadowQ;
            ini["shadow_soft_shadows"] = shadowQ;
            ini["global_illumination_quality"] = giQ;
            ini["reflection_quality"] = profile == SmartPresetProfile.Performance ? "low" : (vramTier >= 3 ? "high" : "medium");
            ini["volumetrics_quality"] = volQ;
            ini["water_quality"] = waterQ;
            ini["rt_directional_shadows"] = rtQ;
            ini["rt_local_shadows"] = rtQ;
            ini["rt_dynamic_shadows"] = (profile == SmartPresetProfile.Quality && vramTier >= 3) ? "on" : "off";
            ini["rt_lod_light_shadows"] = (profile == SmartPresetProfile.Quality && vramTier >= 4) ? "on" : "off";
            ini["vrs_enabled"] = profile == SmartPresetProfile.Quality ? "off" : "on";
            ini["async_compute_enabled"] = "on";
            ini["grass_lod"] = profile == SmartPresetProfile.Performance ? "0.75" : (profile == SmartPresetProfile.Balanced ? "1" : "1.5");
            ini["lod_scale"] = profile == SmartPresetProfile.Performance ? "0.75" : "1";
            ini["max_tex_upgrades_per_frame"] = vramTier <= 2 ? "5" : "10";
        }
        else if (engine == "Darner")
        {
            ini["sync_interval"] = "1";
        }

        var profileName = profile switch
        {
            SmartPresetProfile.Performance => Localizer.T("Performance (Max FPS)"),
            SmartPresetProfile.Quality => Localizer.T("Quality (Visual)"),
            _ => Localizer.T("Balanced (Recommended)")
        };

        var upscalerLabel = $"{upscaler.ToUpperInvariant()} {upscalerMode}" +
                            (frameGen != "off" ? $" + FG {frameGen} ({frameGenerator.ToUpperInvariant()})" : "");

        var tierLabel = vramTier switch
        {
            1 => $"Tier 1 (≤6 GB VRAM · {gpuClass})",
            2 => $"Tier 2 (8 GB VRAM · {gpuClass})",
            3 => $"Tier 3 (10–12 GB VRAM · {gpuClass})",
            _ => $"Tier 4 (16+ GB VRAM · {gpuClass})"
        };

        var vramNote = vramTier <= 2
            ? Localizer.T("Texture detail lowered to prevent 6–8 GB VRAM spillover stutters/FPS drops.")
            : Localizer.T("Full texture streaming enabled for high-VRAM GPU.");

        var summary =
            $"{rig.GpuModel} ({vram} GB VRAM · {ram} GB RAM)\n" +
            $"{Localizer.T("Engine")}: {engine} ({portDisplayName}) · {Localizer.T("Profile")}: {profileName}\n" +
            $"• {Localizer.T("Resolution")}: {resolution} ({(consoleMode == "series-s" ? "Series S" : "Series X")})\n" +
            $"• {Localizer.T("Upscaler")}: {upscalerLabel} | Reflex: {reflex}\n" +
            $"• {Localizer.T("Texture detail")}: {textureDetail} — {vramNote}";

        var preset = new HardwarePresetEntry
        {
            Id = $"smart-{normSlug}-{profile.ToString().ToLowerInvariant()}",
            PortSlug = normSlug,
            PortDisplayName = portDisplayName,
            Title = $"{profileName} · {rig.GpuModel} ({resolution})",
            CpuModel = rig.CpuModel ?? "CPU",
            GpuModel = rig.GpuModel ?? "GPU",
            GpuVendor = rig.GpuVendor ?? "Unknown",
            VramGb = vram,
            RamGb = ram,
            ConsoleMode = consoleMode,
            Resolution = resolution,
            UpscalerSummary = upscalerLabel,
            FpsNative = profile == SmartPresetProfile.Performance ? 40 : 30,
            FpsUpscaled = frameGen != "off" ? 60 : 45,
            StarScore = 5.0,
            VoteCount = 1,
            UsedCount = 1,
            CreatorMode = "hivelab",
            CreatorHandle = "Hive Smart Auto-Tuner",
            Notes = summary,
            IsVerifiedBaseline = true,
            IniSettings = ini,
            UpdatedAtUtc = DateTime.UtcNow
        };

        return new SmartPresetPlan(rig, normSlug, engine, profile, tierLabel, summary, preset);
    }

    private static string ResolveEngineFamily(string normSlug)
    {
        if (normSlug.Contains("darner", StringComparison.OrdinalIgnoreCase)) return "Darner";
        if (normSlug.Contains("victory", StringComparison.OrdinalIgnoreCase) ||
            normSlug.Contains("justcity", StringComparison.OrdinalIgnoreCase)) return "VIctory-Family";
        return "Larp-Family";
    }

    private static GpuClass ClassifyGpu(string? model, string? vendor)
    {
        var m = model ?? "";
        var v = vendor ?? "";
        if (v.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase) || m.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || m.Contains("RTX", StringComparison.OrdinalIgnoreCase) || m.Contains("GTX", StringComparison.OrdinalIgnoreCase))
        {
            if (Regex.IsMatch(m, @"\bRTX\s*50\d\d", RegexOptions.IgnoreCase)) return GpuClass.NvidiaRtx50;
            if (Regex.IsMatch(m, @"\bRTX\s*40\d\d", RegexOptions.IgnoreCase)) return GpuClass.NvidiaRtx40;
            if (Regex.IsMatch(m, @"\bRTX\s*[23]0\d\d", RegexOptions.IgnoreCase)) return GpuClass.NvidiaRtx2030;
            return GpuClass.NvidiaGtx;
        }
        if (v.Equals("AMD", StringComparison.OrdinalIgnoreCase) || m.Contains("Radeon", StringComparison.OrdinalIgnoreCase) || m.Contains("RX ", StringComparison.OrdinalIgnoreCase))
        {
            if (Regex.IsMatch(m, @"\bRX\s*90\d\d", RegexOptions.IgnoreCase)) return GpuClass.AmdRdna4;
            if (Regex.IsMatch(m, @"\bRX\s*[67]\d\d\d", RegexOptions.IgnoreCase)) return GpuClass.AmdModern;
            return GpuClass.AmdLegacy;
        }
        return GpuClass.IntelOrOther;
    }
}
