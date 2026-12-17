using System.Diagnostics;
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
        private const string ReleasesListApiUrl = "https://api.github.com/repos/WS4ASE/710-SWL/releases?per_page=15";

        public static Version GetCurrentVersion()
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(2, 0, 0);
        }

        public static string GetCurrentVersionString()
        {
            var entry = Assembly.GetEntryAssembly();
            string? info = entry?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                int plusIdx = info.IndexOf('+');
                if (plusIdx >= 0) info = info[..plusIdx];
                return info.TrimStart('v', 'V');
            }
            var v = GetCurrentVersion();
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }

        public static (Version Base, bool IsPrerelease, string PreLabel, int PreNum) ParseSemVer(string? tagOrVersion)
        {
            string s = (tagOrVersion ?? "").Trim().TrimStart('v', 'V');
            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0) s = s[..plusIdx];

            int dashIdx = s.IndexOf('-');
            string corePart = dashIdx >= 0 ? s[..dashIdx] : s;
            string prePart = dashIdx >= 0 ? s[(dashIdx + 1)..] : "";

            if (!Version.TryParse(corePart, out var baseVer) || baseVer == null)
                baseVer = new Version(0, 0, 0);
            else
                baseVer = new Version(Math.Max(0, baseVer.Major), Math.Max(0, baseVer.Minor), Math.Max(0, baseVer.Build));

            if (string.IsNullOrWhiteSpace(prePart))
                return (baseVer, false, "", 0);

            var segments = prePart.Split('.', StringSplitOptions.RemoveEmptyEntries);
            string label = segments.Length > 0 ? segments[0].ToLowerInvariant() : "";
            int num = 0;
            if (segments.Length > 1 && int.TryParse(segments[^1], out int parsedNum))
                num = parsedNum;

            return (baseVer, true, label, num);
        }

        public static int CompareSemVer(string? a, string? b)
        {
            var pa = ParseSemVer(a);
            var pb = ParseSemVer(b);

            int baseCmp = pa.Base.CompareTo(pb.Base);
            if (baseCmp != 0) return baseCmp;

            if (pa.IsPrerelease != pb.IsPrerelease)
                return pa.IsPrerelease ? -1 : 1; // stable > prerelease

            int labelCmp = string.Compare(pa.PreLabel, pb.PreLabel, StringComparison.OrdinalIgnoreCase);
            if (labelCmp != 0) return labelCmp;

            return pa.PreNum.CompareTo(pb.PreNum);
        }

        public static async Task<AppReleaseInfo?> CheckForUpdateAsync(bool? includePrereleases = null, CancellationToken ct = default)
        {
            string currentVer = GetCurrentVersionString();
            bool checkPre = includePrereleases ?? currentVer.Contains('-');

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL-Updater/2.0");

            if (!checkPre)
            {
                string json = await client.GetStringAsync(LatestReleaseApiUrl, ct);
                using var doc = JsonDocument.Parse(json);
                return ParseReleaseIfNewer(doc.RootElement, currentVer);
            }

            string listJson = await client.GetStringAsync(ReleasesListApiUrl, ct);
            using var listDoc = JsonDocument.Parse(listJson);
            AppReleaseInfo? best = null;
            foreach (var rel in listDoc.RootElement.EnumerateArray())
            {
                if (rel.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
                    continue;
                var candidate = ParseReleaseIfNewer(rel, best?.TagName ?? currentVer);
                if (candidate != null)
                    best = candidate;
            }
            return best;
        }

        private static AppReleaseInfo? ParseReleaseIfNewer(JsonElement root, string baselineVersion)
        {
            string tag = root.TryGetProperty("tag_name", out var tagProp) ? (tagProp.GetString() ?? "") : "";
            if (string.IsNullOrWhiteSpace(tag)) return null;

            if (CompareSemVer(tag, baselineVersion) <= 0)
                return null;

            var parsed = ParseSemVer(tag);
            string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? (urlProp.GetString() ?? "") : "";
            var assets = root.TryGetProperty("assets", out var assetsProp)
                ? assetsProp.EnumerateArray()
                    .Select(a => new
                    {
                        Name = a.GetProperty("name").GetString() ?? "",
                        Url = a.GetProperty("browser_download_url").GetString() ?? ""
                    })
                    .ToList()
                : new();

            string suffix = GetPlatformAssetSuffix();
            var match = assets.FirstOrDefault(a => a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        ?? assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

            if (match == null)
                return new AppReleaseInfo { TagName = tag, Version = parsed.Base, HtmlUrl = htmlUrl };

            var sha = assets.FirstOrDefault(a => a.Name.Equals(match.Name + ".sha256", StringComparison.OrdinalIgnoreCase));

            return new AppReleaseInfo
            {
                TagName = tag,
                Version = parsed.Base,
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

        public static void LaunchWindowsInstaller(string installerPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS",
                UseShellExecute = true
            });
        }
    }
}
