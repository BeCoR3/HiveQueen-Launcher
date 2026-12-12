// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;

namespace HiveQueen.Services;

/// <summary>
/// Manages the canonical base directory (C:\GTA 6 ORIGIN\HiveQueen) and Desktop shortcut creation.
/// Uses 100% pure .NET System.IO file operations and official Win32 Shell COM (IShellLinkW / IPersistFile)
/// with explicit user consent — ZERO cmd.exe / powershell.exe / wscript.exe scripts — avoiding false-positive
/// antivirus / SmartScreen heuristic detections.
/// </summary>
public static class OriginSetupService
{
    public const string CanonicalOriginRoot = @"C:\GTA 6 ORIGIN";
    public static string CanonicalLauncherDir => Path.Combine(CanonicalOriginRoot, "HiveQueen");
    public static string CanonicalLauncherExe => Path.Combine(CanonicalLauncherDir, "HiveQueen.exe");

    public static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Hive Queen Launcher.lnk");

    /// <summary>True when the currently running HiveQueen.exe is already inside C:\GTA 6 ORIGIN\HiveQueen.</summary>
    public static bool IsRunningFromCanonicalDir()
    {
        var currentDir = NormalizeDir(LauncherUpdateService.InstallDir);
        var canonical = NormalizeDir(CanonicalLauncherDir);
        return string.Equals(currentDir, canonical, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Deletes leftover *.old files from a previous manual in-place update, and if running as a Single-File
    /// HiveQueen.exe, removes any orphaned HiveQueen.dll / .deps.json / .runtimeconfig.json left over from
    /// older multi-file builds so Windows/.NET can never load a stale DLL version.
    /// </summary>
    public static void CleanupOldUpdateFiles()
    {
        try
        {
            var dir = LauncherUpdateService.InstallDir;
            if (!Directory.Exists(dir)) return;
            foreach (var oldFile in Directory.EnumerateFiles(dir, "*.old", SearchOption.TopDirectoryOnly))
            {
                try { File.Delete(oldFile); } catch { /* still in use, ignore */ }
            }

            var exePath = Path.Combine(dir, "HiveQueen.exe");
            if (File.Exists(exePath) && new FileInfo(exePath).Length > 512 * 1024)
            {
                RemoveOrphanedMultiFileArtifacts(dir);
            }
        }
        catch { /* read-only sandbox user, ignore */ }
    }

    public static void RemoveOrphanedMultiFileArtifacts(string targetDir)
    {
        foreach (var staleName in new[] { "HiveQueen.dll", "HiveQueen.deps.json", "HiveQueen.runtimeconfig.json" })
        {
            var stalePath = Path.Combine(targetDir, staleName);
            if (!File.Exists(stalePath)) continue;
            try
            {
                File.Delete(stalePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                try { File.Move(stalePath, $"{stalePath}.{Guid.NewGuid():N}.old", overwrite: true); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>
    /// Ensures C:\GTA 6 ORIGIN base structure exists when writable, and if the user launched HiveQueen.exe
    /// from an extracted .zip folder (e.g. Downloads) or build output folder, offers 1-click installation
    /// into C:\GTA 6 ORIGIN\HiveQueen + Desktop shortcut.
    /// </summary>
    public static void PromptFirstRunSetupIfNeeded(Window owner, Models.AppConfig config, ConfigService configService)
    {
        CleanupOldUpdateFiles();

        // If already running from C:\GTA 6 ORIGIN\HiveQueen, just ensure base subdirectories exist (if writable).
        if (IsRunningFromCanonicalDir())
        {
            TryEnsureOriginSubfolders();
            if (!config.OriginBaseSetupPrompted)
            {
                config.OriginBaseSetupPrompted = true;
                configService.Save(config);
                if (!File.Exists(DesktopShortcutPath))
                {
                    var askShortcut = LocBox.Show(
                        owner,
                        "O Hive Queen Launcher já está instalado na base oficial (C:\\GTA 6 ORIGIN\\HiveQueen).\n\n" +
                        "Deseja enviar um atalho para a Área de Trabalho?",
                        "Hive Queen — Atalho na Área de Trabalho",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (askShortcut == MessageBoxResult.Yes)
                    {
                        CreateDesktopShortcut(CanonicalLauncherExe, out _);
                    }
                }
            }
            return;
        }

        // If running from Visual Studio / dotnet build output while C:\GTA 6 ORIGIN\HiveQueen\HiveQueen.exe already exists,
        // do not nag on every dev launch once prompted.
        if (config.OriginBaseSetupPrompted && File.Exists(CanonicalLauncherExe))
            return;

        // If C:\GTA 6 ORIGIN\HiveQueen already exists and is read-only (e.g. standard sandbox user Kirito),
        // mark prompted and optionally offer Desktop shortcut pointing to the read-only canonical exe.
        if (File.Exists(CanonicalLauncherExe) && !CanWriteToOriginLauncherDir())
        {
            config.OriginBaseSetupPrompted = true;
            configService.Save(config);
            return;
        }

        config.OriginBaseSetupPrompted = true;
        configService.Save(config);

        var currentExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "HiveQueen.exe");
        var msg =
            $"Você abriu o Hive Queen Launcher fora da pasta-base padrão:\n" +
            $"• Local atual: {Path.GetDirectoryName(currentExe)}\n" +
            $"• Base oficial recomendada: {CanonicalLauncherDir}\n\n" +
            $"Deseja criar automaticamente a estrutura base em C:\\GTA 6 ORIGIN, instalar o Launcher lá e criar um atalho na Área de Trabalho?\n\n" +
            $"(Usa apenas cópia nativa do Windows/.NET e atalho COM oficial — zero scripts ocultos.)";

        var choice = LocBox.Show(
            owner,
            msg,
            "Instalação Base — C:\\GTA 6 ORIGIN",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (choice != MessageBoxResult.Yes)
            return;

        if (InstallToCanonicalOrigin(createShortcut: true, out var error))
        {
            var launchNow = LocBox.Show(
                owner,
                $"Base criada com sucesso em:\n{CanonicalLauncherDir}\n\n" +
                $"Atalho criado na Área de Trabalho: Hive Queen Launcher\n\n" +
                $"Deseja abrir agora a versão instalada em C:\\GTA 6 ORIGIN\\HiveQueen?",
                "Instalação Concluída — Hive Queen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (launchNow == MessageBoxResult.Yes && File.Exists(CanonicalLauncherExe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(CanonicalLauncherExe)
                    {
                        WorkingDirectory = CanonicalLauncherDir,
                        UseShellExecute = true
                    });
                    Application.Current.Shutdown();
                }
                catch { /* keep current window open */ }
            }
        }
        else if (!string.IsNullOrWhiteSpace(error))
        {
            LocBox.Show(
                owner,
                $"Não foi possível instalar em {CanonicalLauncherDir}:\n{error}\n\n" +
                $"Se estiver em uma conta padrão sem permissão na raiz C:\\, execute uma vez na conta Administrador para criar C:\\GTA 6 ORIGIN.",
                "Instalação Base — Hive Queen",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// Copies the currently running Launcher distribution into C:\GTA 6 ORIGIN\HiveQueen, creates base subfolders,
    /// and optionally creates the Desktop shortcut.
    /// </summary>
    public static bool InstallToCanonicalOrigin(bool createShortcut, out string? error)
    {
        error = null;
        try
        {
            var sourceDir = LauncherUpdateService.InstallDir;
            Directory.CreateDirectory(CanonicalOriginRoot);
            Directory.CreateDirectory(CanonicalLauncherDir);
            TryEnsureOriginSubfolders();

            if (!IsRunningFromCanonicalDir())
            {
                CopyLauncherDirectory(sourceDir, CanonicalLauncherDir);
            }

            if (createShortcut)
            {
                var targetExe = File.Exists(CanonicalLauncherExe)
                    ? CanonicalLauncherExe
                    : (Environment.ProcessPath ?? CanonicalLauncherExe);
                if (!CreateDesktopShortcut(targetExe, out var shortcutErr))
                    error = shortcutErr;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void TryEnsureOriginSubfolders()
    {
        try
        {
            if (Directory.Exists(CanonicalOriginRoot) && !Paths.IsDirectoryWritable(CanonicalOriginRoot))
                return;
            Directory.CreateDirectory(CanonicalOriginRoot);
            Directory.CreateDirectory(Path.Combine(CanonicalOriginRoot, "SharedSaves"));
            Directory.CreateDirectory(Path.Combine(CanonicalOriginRoot, "Tools"));
        }
        catch { /* read-only for sandboxed standard user */ }
    }

    private static bool CanWriteToOriginLauncherDir()
    {
        try
        {
            if (Directory.Exists(CanonicalLauncherDir))
                return Paths.IsDirectoryWritable(CanonicalLauncherDir);
            if (Directory.Exists(CanonicalOriginRoot))
                return Paths.IsDirectoryWritable(CanonicalOriginRoot);
            return Paths.IsDirectoryWritable(@"C:\");
        }
        catch
        {
            return false;
        }
    }

    public static void CopyLauncherDirectory(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);

        var sourceIsSingleFile = File.Exists(Path.Combine(sourceDir, "HiveQueen.exe")) &&
                                 !File.Exists(Path.Combine(sourceDir, "HiveQueen.dll"));

        foreach (var dir in Directory.EnumerateDirectories(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, dir);
            Directory.CreateDirectory(Path.Combine(targetDir, rel));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".old", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                continue;

            var rel = Path.GetRelativePath(sourceDir, file);
            var dest = Path.Combine(targetDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

            // If replacing an existing locked file in targetDir, rename old -> unique .old first (with retry)
            if (File.Exists(dest))
            {
                var copied = false;
                for (var attempt = 0; attempt < 3 && !copied; attempt++)
                {
                    try
                    {
                        File.Copy(file, dest, overwrite: true);
                        copied = true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        try
                        {
                            var uniqueBackup = $"{dest}.{Guid.NewGuid():N}.old";
                            File.Move(dest, uniqueBackup, overwrite: true);
                            File.Copy(file, dest, overwrite: true);
                            copied = true;
                        }
                        catch when (attempt < 2)
                        {
                            Thread.Sleep(250);
                        }
                    }
                }
                if (copied) continue;
            }

            File.Copy(file, dest, overwrite: true);
        }

        // If deploying a Single-File build, purge any stale HiveQueen.dll/.deps.json/.runtimeconfig.json
        // left over from an older multi-file build so .NET can never load mismatched versions.
        if (sourceIsSingleFile)
        {
            RemoveOrphanedMultiFileArtifacts(targetDir);
        }
    }

    /// <summary>
    /// Creates a Windows Desktop shortcut (.lnk) using pure Win32 Shell COM (IShellLinkW + IPersistFile).
    /// Zero external scripting engines (no PowerShell, no WScript/VBScript, no cmd.exe).
    /// </summary>
    public static bool CreateDesktopShortcut(string? targetExePath, out string? error)
    {
        error = null;
        try
        {
            var exe = !string.IsNullOrWhiteSpace(targetExePath) && File.Exists(targetExePath)
                ? targetExePath
                : (File.Exists(CanonicalLauncherExe) ? CanonicalLauncherExe : Environment.ProcessPath);

            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                error = "Executável do Hive Queen não encontrado para criar o atalho.";
                return false;
            }

            var workDir = Path.GetDirectoryName(exe) ?? CanonicalLauncherDir;
            var link = (IShellLinkW)new ShellLinkComObject();
            link.SetPath(exe);
            link.SetWorkingDirectory(workDir);
            link.SetDescription("Hive Queen Launcher — Cyber-Hive Security Launcher");
            link.SetIconLocation(exe, 0);

            var persistFile = (IPersistFile)link;
            persistFile.Save(DesktopShortcutPath, fRemember: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string NormalizeDir(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkComObject
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
