// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using HiveQueen.Models;
using Microsoft.Win32;

namespace HiveQueen.Services;

/// <summary>
/// Strictly opt-in local hardware detector for matching community presets.
/// NEVER runs silently on startup or in background; executes ONLY when
/// <see cref="DetectLocalHardwareOptIn"/> is explicitly invoked by the user.
/// Collects zero serial numbers, MAC addresses, disk IDs, or Windows usernames.
/// </summary>
public static partial class HardwareProbeService
{
    private const string CpuRegistryPath = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const string GpuClassRegistryPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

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

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"\b(\d{3,4})\b")]
    private static partial Regex GpuModelNumberRegex();

    [GeneratedRegex(@"\b(ryzen\s*[3579]|core\s*(?:ultra\s*[3579]|i[3579]))\b", RegexOptions.IgnoreCase)]
    private static partial Regex CpuFamilyRegex();

    /// <summary>
    /// Reads CPU name, total physical RAM, and primary GPU model/VRAM only when explicitly requested by the user.
    /// </summary>
    public static HardwareRigInfo DetectLocalHardwareOptIn()
    {
        var cpu = ReadCpuName();
        var ramGb = ReadTotalRamGb();
        var (gpuModel, gpuVendor, vramGb) = ReadPrimaryGpu();

        var vramPart = vramGb > 0 ? $" ({vramGb} GB VRAM)" : "";
        var summary = $"{cpu} · {gpuModel}{vramPart} · {ramGb} GB RAM";

        return new HardwareRigInfo
        {
            CpuModel = cpu,
            GpuModel = gpuModel,
            GpuVendor = gpuVendor,
            VramGb = vramGb,
            RamGb = ramGb,
            SummaryLine = summary
        };
    }

    /// <summary>
    /// Computes a 0..100 compatibility score between the user's rig and a community preset:
    /// +55 GPU model token match (e.g. 5060/4070/7800), +15 same GPU vendor,
    /// +15 VRAM within +-4 GB, +15 CPU family/X3D match.
    /// </summary>
    public static int ComputeRigSimilarityScore(HardwareRigInfo? userRig, HardwarePresetEntry? preset)
    {
        if (userRig == null || preset == null) return 0;

        var score = 0;

        // 1. GPU model number token match (+55)
        var userGpuTokens = ExtractGpuModelNumbers(userRig.GpuModel);
        var presetGpuTokens = ExtractGpuModelNumbers(preset.GpuModel);
        if (userGpuTokens.Count > 0 && presetGpuTokens.Count > 0 &&
            userGpuTokens.Any(t => presetGpuTokens.Contains(t, StringComparer.OrdinalIgnoreCase)))
        {
            score += 55;
        }

        // 2. Same GPU vendor (+15)
        if (!string.IsNullOrWhiteSpace(userRig.GpuVendor) &&
            !string.Equals(userRig.GpuVendor, "Unknown", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(userRig.GpuVendor, preset.GpuVendor, StringComparison.OrdinalIgnoreCase))
        {
            score += 15;
        }

        // 3. VRAM within +-4 GB (+15)
        if (userRig.VramGb > 0 && preset.VramGb > 0 && Math.Abs(userRig.VramGb - preset.VramGb) <= 4)
        {
            score += 15;
        }

        // 4. CPU family / X3D match (+15)
        score += ComputeCpuMatchPoints(userRig.CpuModel, preset.CpuModel);

        return Math.Clamp(score, 0, 100);
    }

    private static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(CpuRegistryPath);
            var raw = key?.GetValue("ProcessorNameString") as string;
            if (!string.IsNullOrWhiteSpace(raw))
                return MultiSpaceRegex().Replace(raw.Trim(), " ");
        }
        catch { /* registry read restricted or unavailable */ }

        return "Unknown CPU";
    }

    private static int ReadTotalRamGb()
    {
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
            {
                var gb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                return (int)Math.Max(1, Math.Round(gb));
            }
        }
        catch { /* ignore */ }

        return 16;
    }

    private static (string Model, string Vendor, int VramGb) ReadPrimaryGpu()
    {
        var candidates = new List<(string Model, string Vendor, int VramGb, int Priority)>();

        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(GpuClassRegistryPath);
            if (classKey != null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    if (subName.Length == 0 || !char.IsDigit(subName[0])) continue;
                    try
                    {
                        using var sub = classKey.OpenSubKey(subName);
                        if (sub == null) continue;

                        var desc = (sub.GetValue("DriverDesc") as string
                                    ?? sub.GetValue("HardwareInformation.AdapterString") as string
                                    ?? "").Trim();
                        if (string.IsNullOrWhiteSpace(desc)) continue;

                        desc = MultiSpaceRegex().Replace(desc, " ");
                        var vendor = DetectGpuVendor(desc);
                        var vramBytes = ReadVramBytes(sub);
                        var vramGb = vramBytes > 0
                            ? (int)Math.Max(1, Math.Round(vramBytes / (1024.0 * 1024.0 * 1024.0)))
                            : 0;

                        var isSoftwareOrVirtual =
                            desc.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Remote Display", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Parsec", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Citrix", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("VMware", StringComparison.OrdinalIgnoreCase);

                        var priority = isSoftwareOrVirtual
                            ? 0
                            : vendor switch
                            {
                                "NVIDIA" => vramGb >= 4 ? 220 + vramGb : 140 + vramGb,
                                "AMD" => vramGb >= 4 ? 210 + vramGb : 110 + vramGb,
                                "Intel" => vramGb >= 4 ? 170 + vramGb : 70 + vramGb,
                                _ => 40 + vramGb
                            };

                        candidates.Add((desc, vendor, vramGb, priority));
                    }
                    catch { /* skip inaccessible adapter subkey */ }
                }
            }
        }
        catch { /* ignore */ }

        var best = candidates.OrderByDescending(c => c.Priority).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(best.Model))
            return (best.Model, best.Vendor, best.VramGb);

        return ("Unknown GPU", "Unknown", 0);
    }

    private static ulong ReadVramBytes(RegistryKey sub)
    {
        if (TryReadRegistryUInt64(sub.GetValue("HardwareInformation.qwMemorySize"), out var qw) && qw > 0)
            return qw;

        if (TryReadRegistryUInt64(sub.GetValue("HardwareInformation.MemorySize"), out var dw) && dw > 0)
            return dw;

        return 0;
    }

    private static bool TryReadRegistryUInt64(object? raw, out ulong value)
    {
        value = 0;
        switch (raw)
        {
            case long l when l > 0:
                value = (ulong)l;
                return true;
            case ulong ul when ul > 0:
                value = ul;
                return true;
            case int i when i != 0:
                value = unchecked((uint)i);
                return true;
            case uint ui when ui > 0:
                value = ui;
                return true;
            case byte[] bytes when bytes.Length >= 8:
                value = BitConverter.ToUInt64(bytes, 0);
                return value > 0;
            case byte[] bytes when bytes.Length == 4:
                value = BitConverter.ToUInt32(bytes, 0);
                return value > 0;
            default:
                return false;
        }
    }

    public static string DetectGpuVendor(string? gpuModel)
    {
        if (string.IsNullOrWhiteSpace(gpuModel)) return "Unknown";
        if (gpuModel.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("Quadro", StringComparison.OrdinalIgnoreCase))
            return "NVIDIA";

        if (gpuModel.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("RX ", StringComparison.OrdinalIgnoreCase))
            return "AMD";

        if (gpuModel.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("Arc", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("UHD", StringComparison.OrdinalIgnoreCase) ||
            gpuModel.Contains("Iris", StringComparison.OrdinalIgnoreCase))
            return "Intel";

        return "Unknown";
    }

    private static List<string> ExtractGpuModelNumbers(string? gpuModel)
    {
        if (string.IsNullOrWhiteSpace(gpuModel)) return [];
        var list = new List<string>();
        foreach (Match m in GpuModelNumberRegex().Matches(gpuModel))
        {
            var token = m.Groups[1].Value;
            // Filter out year-like or GB numbers if any, keep 3-4 digit GPU SKU numbers
            if (!list.Contains(token, StringComparer.OrdinalIgnoreCase))
                list.Add(token);
        }
        return list;
    }

    private static int ComputeCpuMatchPoints(string? userCpu, string? presetCpu)
    {
        if (string.IsNullOrWhiteSpace(userCpu) || string.IsNullOrWhiteSpace(presetCpu)) return 0;

        var userX3d = userCpu.Contains("X3D", StringComparison.OrdinalIgnoreCase);
        var presetX3d = presetCpu.Contains("X3D", StringComparison.OrdinalIgnoreCase);
        if (userX3d && presetX3d) return 15;

        var uFam = CpuFamilyRegex().Match(userCpu);
        var pFam = CpuFamilyRegex().Match(presetCpu);
        if (uFam.Success && pFam.Success &&
            string.Equals(
                MultiSpaceRegex().Replace(uFam.Groups[1].Value, " "),
                MultiSpaceRegex().Replace(pFam.Groups[1].Value, " "),
                StringComparison.OrdinalIgnoreCase))
        {
            return 15;
        }

        var userIsAmd = userCpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                        userCpu.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);
        var presetIsAmd = presetCpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                          presetCpu.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);
        if (userIsAmd && presetIsAmd) return 10;

        var userIsIntel = userCpu.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
                          userCpu.Contains("Core", StringComparison.OrdinalIgnoreCase);
        var presetIsIntel = presetCpu.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
                            presetCpu.Contains("Core", StringComparison.OrdinalIgnoreCase);
        if (userIsIntel && presetIsIntel) return 10;

        return 0;
    }
}
