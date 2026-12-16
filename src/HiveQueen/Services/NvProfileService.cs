// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HiveQueen.Services;

public sealed record NvProfileStatus(
    bool NvApiAvailable,
    bool ProfileFound,
    string ProfileName,
    uint? ShaderHeapMb,
    string Message);

/// <summary>
/// Transparent, opt-in NVIDIA DRS Shader Heap (0x001ABC0F) manager.
/// Loads nvapi64.dll EXCLUSIVELY from System32 (LOAD_LIBRARY_SEARCH_SYSTEM32)
/// so larp.exe itself can remain 100% read-only with zero NVAPI write symbols.
/// </summary>
public static class NvProfileService
{
    public const uint ShaderHeapSettingId = 0x001ABC0F;
    private const string DefaultProfileName = "HiveQueen Larp";
    private const uint LoadLibrarySearchSystem32 = 0x00000800;

    private const int NvApiOk = 0;
    private const int NvApiSettingNotFound = -160;
    private const int NvApiExecutableNotFound = -166;
    private const int UnicodeLen = 2048;

    private const uint IdInitialize = 0x0150E828;
    private const uint IdCreateSession = 0x0694D52E;
    private const uint IdDestroySession = 0xDAD9CFF8;
    private const uint IdLoadSettings = 0x375DBD6B;
    private const uint IdSaveSettings = 0xFCBC7E14;
    private const uint IdCreateProfile = 0xCC176068;
    private const uint IdDeleteProfile = 0x17093206;
    private const uint IdFindProfileByName = 0x7E4A9A0B;
    private const uint IdCreateApplication = 0x4347A9DE;
    private const uint IdFindApplicationByName = 0xEEE566B2;
    private const uint IdGetSetting = 0x73BF8338;
    private const uint IdSetSetting = 0x577DD202;
    private const uint IdGetProfileInfo = 0x61CD6FD6;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string lpLibFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreateSessionDelegate(out IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SessionOnlyDelegate(IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreateProfileDelegate(IntPtr session, IntPtr profileBuf, out IntPtr profileHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DeleteProfileDelegate(IntPtr session, IntPtr profileHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FindProfileByNameDelegate(IntPtr session, IntPtr nameUnicode2048, out IntPtr profileHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CreateApplicationDelegate(IntPtr session, IntPtr profileHandle, IntPtr appBuf);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FindApplicationByNameDelegate(IntPtr session, IntPtr appNameUnicode2048, out IntPtr profileHandle, IntPtr appBuf);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetSettingDelegate(IntPtr session, IntPtr profileHandle, uint settingId, IntPtr settingBuf);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SetSettingDelegate(IntPtr session, IntPtr profileHandle, IntPtr settingBuf);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetProfileInfoDelegate(IntPtr session, IntPtr profileHandle, IntPtr profileBuf);

    // Exact ABI struct sizes (matching NVAPI v1/v4 definitions):
    // NVDRS_PROFILE_V1:      version(4) + profileName(4096) + gpuSupport(4) + isPredefined(4) + numApps(4) + numSettings(4) = 4116
    // NVDRS_APPLICATION_V1:  version(4) + isPredefined(4) + appName(4096) + friendlyName(4096) + launcher(4096) = 12296
    // NVDRS_SETTING_V1:      version(4) + settingName(4096) + settingId(4) + settingType(4) + settingLocation(4) +
    //                        isCurrentPredefined(4) + isPredefinedValid(4) + predefined(4100) + current(4100) = 12320
    private const int ProfileSize = 4116;
    private const int ApplicationSize = 12296;
    private const int SettingSize = 12320;

    private static uint StructVersion(int size, uint ver) => (uint)size | (ver << 16);

    private static void WriteUnicode(IntPtr basePtr, int byteOffset, string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text);
        var maxBytes = (UnicodeLen - 1) * 2;
        var len = Math.Min(bytes.Length, maxBytes);
        Marshal.Copy(bytes, 0, basePtr + byteOffset, len);
        Marshal.WriteInt16(basePtr + byteOffset + len, 0);
    }

    private static string ReadUnicode(IntPtr basePtr, int byteOffset)
    {
        var chars = new char[UnicodeLen];
        var count = 0;
        for (var i = 0; i < UnicodeLen; i++)
        {
            var c = (char)Marshal.ReadInt16(basePtr + byteOffset + i * 2);
            if (c == '\0') break;
            chars[count++] = c;
        }
        return new string(chars, 0, count);
    }

    private sealed class NvApiHandle : IDisposable
    {
        private readonly IntPtr _module;
        private readonly QueryInterfaceDelegate _query;

        private NvApiHandle(IntPtr module, QueryInterfaceDelegate query)
        {
            _module = module;
            _query = query;
        }

        public static NvApiHandle? TryOpen(out string error)
        {
            var mod = LoadLibraryExW("nvapi64.dll", IntPtr.Zero, LoadLibrarySearchSystem32);
            if (mod == IntPtr.Zero)
            {
                error = "nvapi64.dll não encontrada em System32 (GPU NVIDIA não detectada).";
                return null;
            }
            var qiPtr = GetProcAddress(mod, "nvapi_QueryInterface");
            if (qiPtr == IntPtr.Zero)
            {
                FreeLibrary(mod);
                error = "nvapi_QueryInterface não encontrada em nvapi64.dll.";
                return null;
            }
            var qi = Marshal.GetDelegateForFunctionPointer<QueryInterfaceDelegate>(qiPtr);
            var initPtr = qi(IdInitialize);
            if (initPtr == IntPtr.Zero)
            {
                FreeLibrary(mod);
                error = "NvAPI_Initialize não encontrada em nvapi64.dll.";
                return null;
            }
            var initRc = Marshal.GetDelegateForFunctionPointer<InitializeDelegate>(initPtr)();
            if (initRc != NvApiOk)
            {
                FreeLibrary(mod);
                error = $"NvAPI_Initialize falhou (código {initRc}). Driver NVIDIA ativo?";
                return null;
            }
            error = "";
            return new NvApiHandle(mod, qi);
        }

        public T Get<T>(uint id) where T : Delegate
        {
            var ptr = _query(id);
            if (ptr == IntPtr.Zero)
                throw new InvalidOperationException($"Símbolo NVAPI 0x{id:X8} indisponível neste driver.");
            return Marshal.GetDelegateForFunctionPointer<T>(ptr);
        }

        public void Dispose()
        {
            if (_module != IntPtr.Zero) FreeLibrary(_module);
        }
    }

    /// <summary>Strictly read-only query of the current NVIDIA Shader Heap setting for <paramref name="exeName"/>.</summary>
    public static NvProfileStatus QueryStatus(string exeName = "larp.exe")
    {
        using var api = NvApiHandle.TryOpen(out var openErr);
        if (api == null)
            return new NvProfileStatus(false, false, "", null, openErr);

        IntPtr session = IntPtr.Zero;
        IntPtr appBuf = IntPtr.Zero;
        IntPtr profBuf = IntPtr.Zero;
        IntPtr setBuf = IntPtr.Zero;
        try
        {
            var createSession = api.Get<CreateSessionDelegate>(IdCreateSession);
            var destroySession = api.Get<SessionOnlyDelegate>(IdDestroySession);
            var loadSettings = api.Get<SessionOnlyDelegate>(IdLoadSettings);
            var findApp = api.Get<FindApplicationByNameDelegate>(IdFindApplicationByName);
            var getProfileInfo = api.Get<GetProfileInfoDelegate>(IdGetProfileInfo);
            var getSetting = api.Get<GetSettingDelegate>(IdGetSetting);

            var rc = createSession(out session);
            if (rc != NvApiOk) return new NvProfileStatus(true, false, "", null, $"Falha ao criar sessão NVAPI (código {rc}).");

            rc = loadSettings(session);
            if (rc != NvApiOk) return new NvProfileStatus(true, false, "", null, $"Falha ao ler perfis NVAPI (código {rc}).");

            appBuf = Marshal.AllocHGlobal(ApplicationSize);
            ZeroMemory(appBuf, ApplicationSize);
            Marshal.WriteInt32(appBuf, 0, (int)StructVersion(ApplicationSize, 1));

            var exeBuf = AllocUnicode2048(exeName);
            try { rc = findApp(session, exeBuf, out var profileHandle, appBuf); }
            finally { Marshal.FreeHGlobal(exeBuf); }
            if (rc == NvApiExecutableNotFound)
                return new NvProfileStatus(true, false, "", null, $"Nenhum perfil customizado encontrado para {exeName} (usando padrão do driver).");
            if (rc != NvApiOk)
                return new NvProfileStatus(true, false, "", null, $"Erro ao consultar aplicativo {exeName} (código {rc}).");

            var foundHandle = IntPtr.Zero;
            var exeBuf2 = AllocUnicode2048(exeName);
            try { findApp(session, exeBuf2, out foundHandle, appBuf); }
            finally { Marshal.FreeHGlobal(exeBuf2); }

            profBuf = Marshal.AllocHGlobal(ProfileSize);
            ZeroMemory(profBuf, ProfileSize);
            Marshal.WriteInt32(profBuf, 0, (int)StructVersion(ProfileSize, 1));
            var profileName = getProfileInfo(session, foundHandle, profBuf) == NvApiOk
                ? ReadUnicode(profBuf, 4)
                : "(perfil NVIDIA)";

            setBuf = Marshal.AllocHGlobal(SettingSize);
            ZeroMemory(setBuf, SettingSize);
            Marshal.WriteInt32(setBuf, 0, (int)StructVersion(SettingSize, 1));
            rc = getSetting(session, foundHandle, ShaderHeapSettingId, setBuf);
            if (rc == NvApiSettingNotFound)
                return new NvProfileStatus(true, true, profileName, null, $"Perfil \"{profileName}\" existe para {exeName}, mas Shader Heap (0x001ABC0F) está no padrão do driver.");
            if (rc != NvApiOk)
                return new NvProfileStatus(true, true, profileName, null, $"Perfil \"{profileName}\" encontrado, mas erro ao ler 0x001ABC0F (código {rc}).");

            // current DWORD value sits at offset: 4 + 4096 + 4 + 4 + 4 + 4 + 4 + 4100 = 8220
            var bytesVal = (uint)Marshal.ReadInt32(setBuf, 8220);
            var mb = bytesVal >> 20;
            return new NvProfileStatus(true, true, profileName, mb, $"Ativo para {exeName}: {mb} MB (Perfil: \"{profileName}\", ID 0x001ABC0F).");
        }
        catch (Exception ex)
        {
            return new NvProfileStatus(true, false, "", null, "Erro ao consultar NVAPI: " + ex.Message);
        }
        finally
        {
            if (setBuf != IntPtr.Zero) Marshal.FreeHGlobal(setBuf);
            if (profBuf != IntPtr.Zero) Marshal.FreeHGlobal(profBuf);
            if (appBuf != IntPtr.Zero) Marshal.FreeHGlobal(appBuf);
            if (session != IntPtr.Zero)
            {
                try { api.Get<SessionOnlyDelegate>(IdDestroySession)(session); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>Explicitly writes Shader Heap (0x001ABC0F) for <paramref name="exeName"/> after user consent.</summary>
    public static (bool Ok, string Message) ApplyShaderHeapMb(uint megabytes, string exeName = "larp.exe", string? customProfileName = null)
    {
        if (megabytes < 256 || megabytes > 4096)
            return (false, "Valor inválido: escolha entre 256 MB e 4096 MB.");
        var targetProfileName = string.IsNullOrWhiteSpace(customProfileName)
            ? (exeName.StartsWith("bogdy", StringComparison.OrdinalIgnoreCase) ? "HiveQueen Victory" : DefaultProfileName)
            : customProfileName;

        using var api = NvApiHandle.TryOpen(out var openErr);
        if (api == null) return (false, openErr);

        IntPtr session = IntPtr.Zero;
        IntPtr appBuf = IntPtr.Zero;
        IntPtr profBuf = IntPtr.Zero;
        IntPtr setBuf = IntPtr.Zero;
        try
        {
            var createSession = api.Get<CreateSessionDelegate>(IdCreateSession);
            var loadSettings = api.Get<SessionOnlyDelegate>(IdLoadSettings);
            var saveSettings = api.Get<SessionOnlyDelegate>(IdSaveSettings);
            var findApp = api.Get<FindApplicationByNameDelegate>(IdFindApplicationByName);
            var findProfile = api.Get<FindProfileByNameDelegate>(IdFindProfileByName);
            var createProfile = api.Get<CreateProfileDelegate>(IdCreateProfile);
            var createApp = api.Get<CreateApplicationDelegate>(IdCreateApplication);
            var setSetting = api.Get<SetSettingDelegate>(IdSetSetting);

            var rc = createSession(out session);
            if (rc != NvApiOk) return (false, $"Falha ao criar sessão NVAPI (código {rc}).");
            rc = loadSettings(session);
            if (rc != NvApiOk) return (false, $"Falha ao carregar perfis NVAPI (código {rc}).");

            appBuf = Marshal.AllocHGlobal(ApplicationSize);
            ZeroMemory(appBuf, ApplicationSize);
            Marshal.WriteInt32(appBuf, 0, (int)StructVersion(ApplicationSize, 1));

            IntPtr profileHandle;
            var exeBuf = AllocUnicode2048(exeName);
            try { rc = findApp(session, exeBuf, out profileHandle, appBuf); }
            finally { Marshal.FreeHGlobal(exeBuf); }
            if (rc == NvApiExecutableNotFound)
            {
                int findProfRc;
                var profNameBuf = AllocUnicode2048(targetProfileName);
                try { findProfRc = findProfile(session, profNameBuf, out profileHandle); }
                finally { Marshal.FreeHGlobal(profNameBuf); }
                if (findProfRc != NvApiOk)
                {
                    profBuf = Marshal.AllocHGlobal(ProfileSize);
                    ZeroMemory(profBuf, ProfileSize);
                    Marshal.WriteInt32(profBuf, 0, (int)StructVersion(ProfileSize, 1));
                    WriteUnicode(profBuf, 4, targetProfileName);
                    rc = createProfile(session, profBuf, out profileHandle);
                    if (rc != NvApiOk)
                        return (false, FormatWriteError("NvAPI_DRS_CreateProfile", rc));
                }

                ZeroMemory(appBuf, ApplicationSize);
                Marshal.WriteInt32(appBuf, 0, (int)StructVersion(ApplicationSize, 1));
                WriteUnicode(appBuf, 8, exeName);
                WriteUnicode(appBuf, 8 + UnicodeLen * 2, exeName);
                rc = createApp(session, profileHandle, appBuf);
                if (rc != NvApiOk)
                    return (false, FormatWriteError("NvAPI_DRS_CreateApplication", rc));
            }
            else if (rc != NvApiOk)
            {
                return (false, $"Erro ao buscar {exeName} na NVAPI (código {rc}).");
            }

            setBuf = Marshal.AllocHGlobal(SettingSize);
            ZeroMemory(setBuf, SettingSize);
            Marshal.WriteInt32(setBuf, 0, (int)StructVersion(SettingSize, 1));
            Marshal.WriteInt32(setBuf, 4100, unchecked((int)ShaderHeapSettingId)); // id
            Marshal.WriteInt32(setBuf, 4104, 0); // NVDRS_DWORD_TYPE = 0
            Marshal.WriteInt32(setBuf, 8220, unchecked((int)(megabytes << 20))); // current DWORD value

            rc = setSetting(session, profileHandle, setBuf);
            if (rc != NvApiOk)
                return (false, FormatWriteError("NvAPI_DRS_SetSetting", rc));

            rc = saveSettings(session);
            if (rc != NvApiOk)
                return (false, FormatWriteError("NvAPI_DRS_SaveSettings", rc));

            return (true, $"Perfil NVIDIA aplicado com sucesso: {exeName} → Shader Heap {megabytes} MB (0x001ABC0F = 0x{megabytes << 20:X8}).");
        }
        catch (Exception ex)
        {
            return (false, "Erro ao gravar perfil NVIDIA: " + ex.Message);
        }
        finally
        {
            if (setBuf != IntPtr.Zero) Marshal.FreeHGlobal(setBuf);
            if (profBuf != IntPtr.Zero) Marshal.FreeHGlobal(profBuf);
            if (appBuf != IntPtr.Zero) Marshal.FreeHGlobal(appBuf);
            if (session != IntPtr.Zero)
            {
                try { api.Get<SessionOnlyDelegate>(IdDestroySession)(session); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>Explicitly removes the custom NVIDIA profile for <paramref name="exeName"/> upon user consent.</summary>
    public static (bool Ok, string Message) RemoveProfile(string exeName = "larp.exe")
    {
        using var api = NvApiHandle.TryOpen(out var openErr);
        if (api == null) return (false, openErr);

        IntPtr session = IntPtr.Zero;
        IntPtr appBuf = IntPtr.Zero;
        try
        {
            var createSession = api.Get<CreateSessionDelegate>(IdCreateSession);
            var loadSettings = api.Get<SessionOnlyDelegate>(IdLoadSettings);
            var saveSettings = api.Get<SessionOnlyDelegate>(IdSaveSettings);
            var findApp = api.Get<FindApplicationByNameDelegate>(IdFindApplicationByName);
            var deleteProfile = api.Get<DeleteProfileDelegate>(IdDeleteProfile);

            var rc = createSession(out session);
            if (rc != NvApiOk) return (false, $"Falha ao criar sessão NVAPI (código {rc}).");
            rc = loadSettings(session);
            if (rc != NvApiOk) return (false, $"Falha ao carregar perfis NVAPI (código {rc}).");

            appBuf = Marshal.AllocHGlobal(ApplicationSize);
            ZeroMemory(appBuf, ApplicationSize);
            Marshal.WriteInt32(appBuf, 0, (int)StructVersion(ApplicationSize, 1));

            var exeBuf = AllocUnicode2048(exeName);
            IntPtr profileHandle;
            try { rc = findApp(session, exeBuf, out profileHandle, appBuf); }
            finally { Marshal.FreeHGlobal(exeBuf); }
            if (rc == NvApiExecutableNotFound)
                return (true, $"Nenhum perfil customizado existe para {exeName} (já está no padrão do driver).");
            if (rc != NvApiOk)
                return (false, $"Erro ao localizar perfil para {exeName} (código {rc}).");

            rc = deleteProfile(session, profileHandle);
            if (rc != NvApiOk)
                return (false, FormatWriteError("NvAPI_DRS_DeleteProfile", rc));

            rc = saveSettings(session);
            if (rc != NvApiOk)
                return (false, FormatWriteError("NvAPI_DRS_SaveSettings", rc));

            return (true, $"Perfil customizado para {exeName} removido com sucesso (driver voltou ao padrão).");
        }
        catch (Exception ex)
        {
            return (false, "Erro ao remover perfil NVIDIA: " + ex.Message);
        }
        finally
        {
            if (appBuf != IntPtr.Zero) Marshal.FreeHGlobal(appBuf);
            if (session != IntPtr.Zero)
            {
                try { api.Get<SessionOnlyDelegate>(IdDestroySession)(session); } catch { /* ignore */ }
            }
        }
    }

    private static IntPtr AllocUnicode2048(string text)
    {
        var size = UnicodeLen * 2;
        var ptr = Marshal.AllocHGlobal(size);
        ZeroMemory(ptr, size);
        WriteUnicode(ptr, 0, text);
        return ptr;
    }

    private static string FormatWriteError(string call, int rc) =>
        rc == -170 || rc == -1
            ? $"Permissão negada ao gravar no driver NVIDIA ({call}, código {rc}).\nFeche o Hive Queen, abra o HiveQueen.exe uma vez como Administrador (botão direito → Executar como administrador) apenas para gravar o perfil 0x001ABC0F, e depois volte a abrir normalmente."
            : $"Falha em {call} (código {rc}).";

    private static void ZeroMemory(IntPtr ptr, int length)
    {
        var zeros = new byte[Math.Min(length, 4096)];
        var offset = 0;
        while (offset < length)
        {
            var chunk = Math.Min(zeros.Length, length - offset);
            Marshal.Copy(zeros, 0, ptr + offset, chunk);
            offset += chunk;
        }
    }
}
