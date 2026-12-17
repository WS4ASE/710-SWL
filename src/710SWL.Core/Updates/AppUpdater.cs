using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace FT710Monitor.Core.Updates
{
    public sealed class AppReleaseInfo
    {
        public string TagName { get; init; } = "";
        public Version Version { get; init; } = new(2, 0, 0);
        public string HtmlUrl { get; init; } = "";
        public string AssetName { get; init; } = "";
        public string AssetDownloadUrl { get; init; } = "";
        public string Sha256DownloadUrl { get; init; } = "";
    }

    public static class AppUpdater
    {
        private const string LatestReleaseApiUrl = "https://api.github.com/repos/WS4ASE/710-SWL/releases/latest";

        public static Version GetCurrentVersion()
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(2, 0, 0);
        }

        public static async Task<AppReleaseInfo?> CheckForUpdateAsync(CancellationToken ct = default)
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL-Updater/2.0");

            string json = await client.GetStringAsync(LatestReleaseApiUrl, ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.GetProperty("tag_name").GetString() ?? "";
            string cleanVer = tag.TrimStart('v', 'V').Split('-')[0];
            if (!Version.TryParse(cleanVer, out var remoteVer))
                return null;

            if (remoteVer <= GetCurrentVersion())
                return null;

            string htmlUrl = root.GetProperty("html_url").GetString() ?? "";
            var assets = root.GetProperty("assets").EnumerateArray()
                .Select(a => new
                {
                    Name = a.GetProperty("name").GetString() ?? "",
                    Url = a.GetProperty("browser_download_url").GetString() ?? ""
                })
                .ToList();

            string suffix = GetPlatformAssetSuffix();
            var match = assets.FirstOrDefault(a => a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        ?? assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

            if (match == null)
                return new AppReleaseInfo { TagName = tag, Version = remoteVer, HtmlUrl = htmlUrl };

            var sha = assets.FirstOrDefault(a => a.Name.Equals(match.Name + ".sha256", StringComparison.OrdinalIgnoreCase));

            return new AppReleaseInfo
            {
                TagName = tag,
                Version = remoteVer,
                HtmlUrl = htmlUrl,
                AssetName = match.Name,
                AssetDownloadUrl = match.Url,
                Sha256DownloadUrl = sha?.Url ?? ""
            };
        }

        public static string GetPlatformAssetSuffix()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return "-win-x64-Setup.exe";

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                    ? "-osx-arm64.zip"
                    : "-osx-x64.zip";

            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? "-linux-arm64.tar.gz"
                : "-linux-x64.tar.gz";
        }

        public static async Task<string> DownloadAndVerifyAssetAsync(
            AppReleaseInfo release,
            string cacheDir,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(release.AssetDownloadUrl))
                throw new InvalidOperationException("No downloadable asset URL for this platform.");

            Directory.CreateDirectory(cacheDir);
            string destPath = Path.Combine(cacheDir, release.AssetName);

            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL-Updater/2.0");

            byte[] assetBytes = await client.GetByteArrayAsync(release.AssetDownloadUrl, ct);
            if (!string.IsNullOrEmpty(release.Sha256DownloadUrl))
            {
                string expectedLine = (await client.GetStringAsync(release.Sha256DownloadUrl, ct)).Trim();
                string expectedHash = expectedLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                string actualHash = Convert.ToHexString(SHA256.HashData(assetBytes));
                if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"SHA-256 verification failed for {release.AssetName}.");
            }

            await File.WriteAllBytesAsync(destPath, assetBytes, ct);
            return destPath;
        }
    }
}
