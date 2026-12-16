using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Swl710.Core.Platform
{
    public static class AppPaths
    {
        public static string AppDataDir { get; } = ResolveAppDataDir();
        public static string SettingsPath => Path.Combine(AppDataDir, "settings.json");
        public static string FavoritesPath => Path.Combine(AppDataDir, "favorites.json");
        public static string ScheduleCacheDir => Path.Combine(AppDataDir, "Schedules");

        public static string DisplayAppDataPath
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    return @"%LocalAppData%\710SWL";
                if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                    return "~/Library/Application Support/710SWL";
                return "~/.config/710SWL";
            }
        }

        private static string ResolveAppDataDir()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "710SWL");
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(home, "Library", "Application Support", "710SWL");
            }

            // Linux / Unix: XDG_CONFIG_HOME or ~/.config/710SWL
            string? xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (!string.IsNullOrWhiteSpace(xdg))
                return Path.Combine(xdg, "710SWL");

            string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(userHome, ".config", "710SWL");
        }
    }

    public static class UrlLauncher
    {
        public static void OpenExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    Process.Start("open", url);
                }
                else
                {
                    Process.Start("xdg-open", url);
                }
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Encrypts saved subscriber credentials locally per-user:
    /// - Windows: native Windows DPAPI (crypt32.dll, CurrentUser scope — 100% compatible with v1.x).
    /// - macOS &amp; Linux: AES-256-GCM with a random per-user 256-bit key stored with 0600 permissions.
    /// </summary>
    public static class CrossPlatformSecretStore
    {
        private const string AesGcmPrefix = "v2gcm:";
        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        public static string SecurityDescription
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    return "encrypted locally with Windows DPAPI (current Windows user only)";
                return "encrypted locally with per-user AES-256-GCM (0600 user-only keystore)";
            }
        }

        public static string Protect(string plainText, string? keyDirOverride = null)
        {
            if (string.IsNullOrEmpty(plainText)) return "";

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && keyDirOverride == null)
                return ProtectWindowsDpapi(plainText);

            return ProtectAesGcm(plainText, keyDirOverride ?? AppPaths.AppDataDir);
        }

        public static string Unprotect(string protectedValue, string? keyDirOverride = null)
        {
            if (string.IsNullOrWhiteSpace(protectedValue)) return "";

            if (protectedValue.StartsWith(AesGcmPrefix, StringComparison.Ordinal))
                return UnprotectAesGcm(protectedValue[AesGcmPrefix.Length..], keyDirOverride ?? AppPaths.AppDataDir);

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return UnprotectWindowsDpapi(protectedValue);

            return "";
        }

        private static byte[] GetOrCreateLocalKey(string keyDir)
        {
            Directory.CreateDirectory(keyDir);
            string keyPath = Path.Combine(keyDir, ".keystore");
            if (File.Exists(keyPath))
            {
                byte[] existing = File.ReadAllBytes(keyPath);
                if (existing.Length == 32)
                    return existing;
            }

            byte[] key = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(keyPath, key);

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                try
                {
                    File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
                catch
                {
                }
            }

            return key;
        }

        private static string ProtectAesGcm(string plainText, string keyDir)
        {
            try
            {
                byte[] key = GetOrCreateLocalKey(keyDir);
                byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
                byte[] nonce = RandomNumberGenerator.GetBytes(12);
                byte[] cipher = new byte[plainBytes.Length];
                byte[] tag = new byte[16];

                using var aes = new AesGcm(key, 16);
                aes.Encrypt(nonce, plainBytes, cipher, tag);

                byte[] payload = new byte[12 + 16 + cipher.Length];
                Buffer.BlockCopy(nonce, 0, payload, 0, 12);
                Buffer.BlockCopy(tag, 0, payload, 12, 16);
                Buffer.BlockCopy(cipher, 0, payload, 28, cipher.Length);
                return AesGcmPrefix + Convert.ToBase64String(payload);
            }
            catch
            {
                return "";
            }
        }

        private static string UnprotectAesGcm(string base64Payload, string keyDir)
        {
            try
            {
                byte[] payload = Convert.FromBase64String(base64Payload);
                if (payload.Length < 28) return "";

                byte[] key = GetOrCreateLocalKey(keyDir);
                byte[] nonce = payload[..12];
                byte[] tag = payload[12..28];
                byte[] cipher = payload[28..];
                byte[] plain = new byte[cipher.Length];

                using var aes = new AesGcm(key, 16);
                aes.Decrypt(nonce, cipher, tag, plain);
                return Encoding.UTF8.GetString(plain);
            }
            catch
            {
                return "";
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string? szDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private static string ProtectWindowsDpapi(string plainText)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            var inBlob = new DATA_BLOB { cbData = plainBytes.Length, pbData = Marshal.AllocHGlobal(plainBytes.Length) };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(plainBytes, 0, inBlob.pbData, plainBytes.Length);
                if (!CryptProtectData(ref inBlob, "710SWL-ILG", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob))
                    return "";

                byte[] cipherBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, cipherBytes, 0, outBlob.cbData);
                return Convert.ToBase64String(cipherBytes);
            }
            catch
            {
                return "";
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                {
                    Marshal.Copy(new byte[plainBytes.Length], 0, inBlob.pbData, plainBytes.Length);
                    Marshal.FreeHGlobal(inBlob.pbData);
                }
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }

        private static string UnprotectWindowsDpapi(string protectedBase64)
        {
            byte[] cipherBytes;
            try
            {
                cipherBytes = Convert.FromBase64String(protectedBase64);
            }
            catch
            {
                return "";
            }

            if (cipherBytes.Length == 0) return "";
            var inBlob = new DATA_BLOB { cbData = cipherBytes.Length, pbData = Marshal.AllocHGlobal(cipherBytes.Length) };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(cipherBytes, 0, inBlob.pbData, cipherBytes.Length);
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob))
                    return "";

                byte[] plainBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return "";
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                    Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }
    }
}
