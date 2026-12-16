// SPDX-License-Identifier: GPL-2.0-only
namespace HiveQueen.Models;

public sealed class AppConfig
{
    /// <summary>Darner page: the folder darner.exe was downloaded to (next to the game files and exe).</summary>
    public string NvidiaFolder { get; set; } = "";

    /// <summary>FoxHound page: the release tag of the FoxHound zip that was unpacked.</summary>
    public string FoxHoundTag { get; set; } = "";
    public string ReVIctoryTag { get; set; } = "";
    public string CnfTag { get; set; } = "";
    /// <summary>The community fix (gamingwithhomie/larp) applied to CNF's larp.exe; empty when none. Cleared when the normal runner is installed.</summary>
    public string CnfFixTag { get; set; } = "";
    public string ReVIctoryFolder { get; set; } = "";

    /// <summary>Darner page: the release tag of the darner.exe that was downloaded.</summary>
    public string NvidiaTag { get; set; } = "";

    /// <summary>Leila page-less runner: the folder its leila.exe was downloaded to.</summary>
    public string LeilaFolder { get; set; } = "";

    /// <summary>Leila: the release tag of the leila.exe that was downloaded.</summary>
    public string LeilaTag { get; set; } = "";

    /// <summary>Custom Runner id -> the name the user gave it (Launch page, pencil on the card).</summary>
    public Dictionary<string, string> CustomRunnerNames { get; set; } = new();

    /// <summary>Home > Quick Play: the runner of the finished setup ("" = no setup).</summary>
    public string OneClickRunnerId { get; set; } = "";

    public string GameFolder { get; set; } = "";
    public string GameExe { get; set; } = "";
    public string SelectedRunnerId { get; set; } = "hivequeen-larp";
    /// <summary>Apply each runner's recommended settings when it starts (your own Launch Options win over them).</summary>
    public bool UseRecommended { get; set; } = true;
    public bool AutoUpdate { get; set; } = false;

    /// <summary>Local hardened source repository for Darner (legacy config compatibility).</summary>
    public string DarnerSourceDir { get; set; } = @"C:\GTA 6 ORIGIN\Darner-HiveQueen";

    /// <summary>Local hardened source repository or Git URL for HiveQueen-Larp.</summary>
    public string CnfSourceDir { get; set; } = @"C:\GTA 6 ORIGIN\HiveQueen-CNF-Fork";

    /// <summary>Per-port source override (slug -> local folder path or Git URL).</summary>
    public Dictionary<string, string> PortSourceOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port installed Git revision / short commit hash (slug -> revision).</summary>
    public Dictionary<string, string> PortInstalledRevisions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port installed release tag or version label (slug -> tag).</summary>
    public Dictionary<string, string> PortInstalledTags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Shared Save Vault mode: "auto-sync" (safe backup + bidirectional copy) or "junction" (NTFS directory junction).</summary>
    public string SharedSaveMode { get; set; } = "auto-sync";

    /// <summary>Optional per-port save mode override (slug -> "auto", "auto-sync", "junction", or "isolated").</summary>
    public Dictionary<string, string> PortSaveModes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Automatically sync saves with %LOCALAPPDATA%\HiveQueen\SharedSaves before and after launching any port.</summary>
    public bool AutoSyncSavesOnLaunch { get; set; } = true;

    /// <summary>Transparent opt-in MFG Unlocker (legacy RTX 20/30 GPUs). Off by default.</summary>
    public bool CnfMfgOptInEnabled { get; set; } = false;

    /// <summary>Absolute path to user-selected, audited MFG DLL (only used when CnfMfgOptInEnabled is true).</summary>
    public string CnfMfgDllPath { get; set; } = "";

    /// <summary>Pinned 64-char lowercase SHA-256 of CnfMfgDllPath verified by both HiveQueen and larp.exe.</summary>
    public string CnfMfgDllSha256 { get; set; } = "";

    /// <summary>Enable HDR10 presentation (LARP_HDR=1, requires Windows HDR ON).</summary>
    public bool CnfHdrEnabled { get; set; } = false;

    /// <summary>HDR10 SDR UI paper white brightness in nits (80-500, default 150).</summary>
    public string CnfHdrPaperWhite { get; set; } = "150";

    /// <summary>Optional HDR10 peak luminance override in nits (empty = display EDID).</summary>
    public string CnfHdrMaxNits { get; set; } = "";

    /// <summary>Frame Generation backend: "auto", "ngx" (Larp native), or "streamline".</summary>
    public string CnfFgBackend { get; set; } = "auto";

    /// <summary>Per-port HDR mode (slug -> "auto", "on", "off").</summary>
    public Dictionary<string, string> PortHdrModes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port HDR Paper White nits (slug -> "150").</summary>
    public Dictionary<string, string> PortHdrPaperWhite { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port HDR Max Nits override (slug -> "" or numeric nits).</summary>
    public Dictionary<string, string> PortHdrMaxNits { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port Upscaler choice (slug -> "default", "dlss", "fsr", "xess", "off").</summary>
    public Dictionary<string, string> PortUpscalers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port Frame Generation multiplier (slug -> "default", "off", "2x", "3x", "4x").</summary>
    public Dictionary<string, string> PortFgMultipliers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Per-port Frame Generation backend (slug -> "default", "dlss", "fsr", "xess").</summary>
    public Dictionary<string, string> PortFgBackends { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True once the first-run C:\GTA 6 ORIGIN base installation / Desktop shortcut prompt has been shown.</summary>
    public bool OriginBaseSetupPrompted { get; set; } = false;

    /// <summary>Launcher language code: "en" (English) or "pt" (Português BR).</summary>
    public string Language { get; set; } = "en";

    /// <summary>
    /// On (default): "Update Source" only downloads and "Build" only builds, so new runner code can be checked in between.
    /// Off: one "Install / Update" button downloads and builds a runner.
    /// </summary>
    public bool ReviewBeforeBuild { get; set; } = true;
    public string? PendingUpdateNotes { get; set; }
    public string? PendingUpdateVersion { get; set; }
    public string CustomRunnersDir { get; set; } = "";
    public string CustomCacheDir { get; set; } = "";
    public string CustomRunnerGitUrl { get; set; } = "";
    public string CustomRunner2GitUrl { get; set; } = "";
    public string CustomRunner3GitUrl { get; set; } = "";

    /// <summary>Runner id -> true when Xbox Series S is chosen (legacy, migrated to ConsoleMode).</summary>
    public Dictionary<string, bool> SeriesS { get; set; } = new();

    /// <summary>Runner id -> "x", "s", or "off" (default "x").</summary>
    public Dictionary<string, string> ConsoleMode { get; set; } = new();

    /// <summary>Runner id -> "amd", "nvidia", or "off": the graphics card whose recommended settings are used.</summary>
    public Dictionary<string, string> RunnerGpu { get; set; } = new();

    /// <summary>Runner id -> installed source revision (short git hash).</summary>
    public Dictionary<string, string> InstalledVersions { get; set; } = new();

    /// <summary>Auto Save: runner label ("Darner" or "VIctory") -> the name of the save installed there.</summary>
    public Dictionary<string, string> AutoSaveInstalled { get; set; } = new();

    /// <summary>ViceX-Darner: runner key (Darner or VIctory) to the release tag installed for it.</summary>
    public Dictionary<string, string> ViceXInstalled { get; set; } = new();
    /// <summary>World Smith Trainer VI: runner key ("Darner" or "VIctory") -> installed release tag.</summary>
    public Dictionary<string, string> WorldSmithInstalled { get; set; } = new();

    /// <summary>Community Hub attribution mode: "anonymous", "x", or "github".</summary>
    public string CommunityCreatorMode { get; set; } = "anonymous";

    /// <summary>Optional @handle for Community Hub ratings and hardware presets.</summary>
    public string CommunityCreatorHandle { get; set; } = "";

    /// <summary>When true, disables Cyber-Queen Bee ambient flights and UI transition animations.</summary>
    public bool ReduceAnimations { get; set; } = false;

    /// <summary>Opt-in in-game FPS/telemetry overlay preference applied via PortSettingsService.</summary>
    public bool ShowInGameFpsOverlay { get; set; } = false;
}
