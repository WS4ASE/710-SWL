using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace FT710Monitor.Core.Platform
{
    public interface IPlatformServices
    {
        string ConfigDirectory { get; }
        string CacheDirectory { get; }
        void OpenUrl(string url);
        string ProtectSecret(string plainText);
        string UnprotectSecret(string protectedText);
    }

    public sealed class DefaultPlatformServices : IPlatformServices
    {
        private const string AppFolderName = "710SWL";

        public string ConfigDirectory
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    return Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        AppFolderName);
                }

                if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    return Path.Combine(home, "Library", "Application Support", AppFolderName);
                }

                string xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                return Path.Combine(xdgConfig, AppFolderName);
            }
        }

        public string CacheDirectory
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ||
                    RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    return ConfigDirectory;
                }

                string xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME")
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
                return Path.Combine(xdgCache, AppFolderName);
            }
        }

        public void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Process.Start(new ProcessStartInfo("open", url) { UseShellExecute = false });
            }
            else
            {
                Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
            }
        }

        public string ProtectSecret(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return "";

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(plainText);
                byte[] encrypted = ProtectWindowsDpapi(bytes);
                return "DPAPI:" + Convert.ToBase64String(encrypted);
            }

            // Cross-platform user-local AES-GCM encryption keyed to a 0600 keyfile in ConfigDirectory
            return ProtectLocalAesGcm(plainText);
        }

        public string UnprotectSecret(string protectedText)
        {
            if (string.IsNullOrEmpty(protectedText)) return "";

            try
            {
                if (protectedText.StartsWith("DPAPI:", StringComparison.Ordinal))
                {
                    if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                        return "";
                    byte[] encrypted = Convert.FromBase64String(protectedText["DPAPI:".Length..]);
                    byte[] decrypted = UnprotectWindowsDpapi(encrypted);
                    return Encoding.UTF8.GetString(decrypted);
                }

                if (protectedText.StartsWith("AESGCM:", StringComparison.Ordinal))
                {
                    return UnprotectLocalAesGcm(protectedText["AESGCM:".Length..]);
                }

                // Legacy v1.x DPAPI base64 without prefix on Windows
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    byte[] legacyEncrypted = Convert.FromBase64String(protectedText);
                    byte[] legacyDecrypted = UnprotectWindowsDpapi(legacyEncrypted);
                    return Encoding.UTF8.GetString(legacyDecrypted);
                }
            }
            catch
            {
                // Ignore corrupt or cross-machine secrets
            }

            return "";
        }

        private byte[] GetOrCreateLocalKey()
        {
            Directory.CreateDirectory(ConfigDirectory);
            string keyPath = Path.Combine(ConfigDirectory, ".key");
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
                    // Best-effort 0600 permissions
                }
            }
            return key;
        }

        private string ProtectLocalAesGcm(string plainText)
        {
            byte[] key = GetOrCreateLocalKey();
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[16];

            using (var aes = new AesGcm(key, 16))
            {
                aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
            }

            byte[] packed = new byte[nonce.Length + tag.Length + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, packed, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, packed, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipherBytes, 0, packed, nonce.Length + tag.Length, cipherBytes.Length);
            return "AESGCM:" + Convert.ToBase64String(packed);
        }

        private string UnprotectLocalAesGcm(string base64Payload)
        {
            byte[] packed = Convert.FromBase64String(base64Payload);
            if (packed.Length < 28) return "";

            byte[] key = GetOrCreateLocalKey();
            byte[] nonce = packed[..12];
            byte[] tag = packed[12..28];
            byte[] cipherBytes = packed[28..];
            byte[] plainBytes = new byte[cipherBytes.Length];

            using (var aes = new AesGcm(key, 16))
            {
                aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
            }
            return Encoding.UTF8.GetString(plainBytes);
        }

        private static byte[] ProtectWindowsDpapi(byte[] data)
        {
            // Uses System.Security.Cryptography.ProtectedData only when running on Windows
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException();
            return ProtectedDataCompat.Protect(data);
        }

        private static byte[] UnprotectWindowsDpapi(byte[] data)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException();
            return ProtectedDataCompat.Unprotect(data);
        }

        private static class ProtectedDataCompat
        {
            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
            private static extern bool CryptProtectData(
                ref DATA_BLOB pDataIn, string? szDataDescr, IntPtr pOptionalEntropy,
                IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
            private static extern bool CryptUnprotectData(
                ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
                IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);

            [DllImport("kernel32.dll")]
            private static extern IntPtr LocalFree(IntPtr hMem);

            [StructLayout(LayoutKind.Sequential)]
            private struct DATA_BLOB
            {
                public int cbData;
                public IntPtr pbData;
            }

            public static byte[] Protect(byte[] plain)
            {
                var inBlob = new DATA_BLOB();
                var outBlob = new DATA_BLOB();
                GCHandle handle = GCHandle.Alloc(plain, GCHandleType.Pinned);
                try
                {
                    inBlob.cbData = plain.Length;
                    inBlob.pbData = handle.AddrOfPinnedObject();
                    if (!CryptProtectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
                        throw new CryptographicException(Marshal.GetLastWin32Error());
                    byte[] result = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                    return result;
                }
                finally
                {
                    handle.Free();
                    if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
                }
            }

            public static byte[] Unprotect(byte[] cipher)
            {
                var inBlob = new DATA_BLOB();
                var outBlob = new DATA_BLOB();
                GCHandle handle = GCHandle.Alloc(cipher, GCHandleType.Pinned);
                try
                {
                    inBlob.cbData = cipher.Length;
                    inBlob.pbData = handle.AddrOfPinnedObject();
                    if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
                        throw new CryptographicException(Marshal.GetLastWin32Error());
                    byte[] result = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
                    return result;
                }
                finally
                {
                    handle.Free();
                    if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
                }
            }
        }
    }
}
