using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Swl710.Core.Updates
{
    public enum AppUpdateMode
    {
        WindowsInstalled,
        WindowsPortable,
        LinuxAppImage,
        LinuxManual,
        MacOsDmg
    }

    public sealed class AppReleaseInfo
    {
        public string TagName { get; init; } = "";
        public Version Version { get; init; } = new(2, 0, 0);
        public string ReleaseUrl { get; init; } = AppUpdater.ReleasesPageUrl;
        public string ReleaseNotes { get; init; } = "";
        public DateTimeOffset? PublishedAt { get; init; }
        public string AssetName { get; init; } = "";
        public string AssetDownloadUrl { get; init; } = "";
        public long AssetSizeBytes { get; init; }
        public string? Sha256AssetName { get; init; }
        public string? Sha256AssetDownloadUrl { get; init; }
        public AppUpdateMode InstallMode { get; init; } = AppUpdateMode.WindowsPortable;
    }

    /// <summary>
    /// Cross-platform GitHub Releases self-updater with SHA-256 verification.
    /// Supports:
    /// - Windows Installed (Inno Setup Setup.exe /SILENT /relaunch=1)
    /// - Windows Portable (standalone.zip swap &amp; relaunch)
    /// - Linux AppImage (atomic file replacement + chmod +x + relaunch)
    /// - Linux .deb / .rpm / standalone (downloads AppImage or opens Releases)
    /// - macOS Apple Silicon / Intel (downloads verified .dmg &amp; opens in Finder)
    /// </summary>
    public static class AppUpdater
    {
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/WS4ASE/710-SWL/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/WS4ASE/710-SWL/releases/latest";

        public static string StagingRootDir => Path.Combine(Path.GetTempPath(), "710SWL_Update");

        public static string GetCurrentRidArch()
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        }

        public static AppUpdateMode DetectInstallMode(string baseDirectory)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                return AppUpdateMode.MacOsDmg;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                string? appImagePath = Environment.GetEnvironmentVariable("APPIMAGE");
                if (!string.IsNullOrWhiteSpace(appImagePath) && File.Exists(appImagePath))
                    return AppUpdateMode.LinuxAppImage;
                return AppUpdateMode.LinuxManual;
            }

            // Windows
            if (!string.IsNullOrWhiteSpace(baseDirectory) && Directory.Exists(baseDirectory))
            {
                try
                {
                    if (File.Exists(Path.Combine(baseDirectory, "unins000.exe")) ||
                        Directory.EnumerateFiles(baseDirectory, "unins*.exe", SearchOption.TopDirectoryOnly).Any())
                        return AppUpdateMode.WindowsInstalled;
                }
                catch
                {
                }
            }

            return AppUpdateMode.WindowsPortable;
        }

        public static string FormatInstallModeLabel(AppUpdateMode mode) => mode switch
        {
            AppUpdateMode.WindowsInstalled => "Installed",
            AppUpdateMode.WindowsPortable => "Standalone",
            AppUpdateMode.LinuxAppImage => "AppImage",
            AppUpdateMode.LinuxManual => "Linux",
            AppUpdateMode.MacOsDmg => "macOS",
            _ => "Desktop"
        };

        public static string FormatUpdateMethodDescription(AppUpdateMode mode) => mode switch
        {
            AppUpdateMode.WindowsInstalled => "Windows Installer (silent in-place upgrade)",
            AppUpdateMode.WindowsPortable => "Windows Portable ZIP (automatic replace & relaunch)",
            AppUpdateMode.LinuxAppImage => "Linux AppImage (atomic replace & relaunch)",
            AppUpdateMode.LinuxManual => "Linux Package (download verified AppImage or open Releases)",
            AppUpdateMode.MacOsDmg => "macOS Disk Image (.dmg verified & opened in Finder)",
            _ => "GitHub Releases"
        };

        public static Version GetCurrentVersion(Assembly? assembly = null)
        {
            var raw = (assembly ?? Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly()).GetName().Version;
            return raw == null ? new Version(2, 0, 0, 0) : NormalizeVersion(raw);
        }

        public static Version NormalizeVersion(Version v)
        {
            return new Version(
                Math.Max(0, v.Major),
                Math.Max(0, v.Minor),
                Math.Max(0, v.Build),
                Math.Max(0, v.Revision));
        }

        public static string FormatVersion(Version v)
        {
            var norm = NormalizeVersion(v);
            return norm.Revision > 0
                ? $"v{norm.Major}.{norm.Minor}.{norm.Build}.{norm.Revision}"
                : $"v{norm.Major}.{norm.Minor}.{norm.Build}";
        }

        public static bool TryParseVersion(string? raw, out Version version)
        {
            version = new Version(0, 0, 0, 0);
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = raw.Trim();
            if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[1..];

            int plusIdx = cleaned.IndexOf('+');
            if (plusIdx >= 0) cleaned = cleaned[..plusIdx];
            if (cleaned.Contains('-')) return false;

            if (!Version.TryParse(cleaned, out var parsed) || parsed == null)
                return false;

            version = NormalizeVersion(parsed);
            return true;
        }

        public static bool IsNewerVersion(Version current, Version candidate)
            => NormalizeVersion(candidate) > NormalizeVersion(current);

        public static bool IsTrustedGitHubDownloadUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;

            string host = uri.Host;
            return string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "api.github.com", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        public static AppReleaseInfo? ParseLatestReleaseJson(string json, AppUpdateMode mode, string? archOverride = null)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
                return null;
            if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
                return null;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
            if (!TryParseVersion(tagName, out var parsedVersion)) return null;

            string htmlUrl = root.TryGetProperty("html_url", out var htmlProp) ? htmlProp.GetString() ?? ReleasesPageUrl : ReleasesPageUrl;
            if (!IsTrustedGitHubDownloadUrl(htmlUrl)) htmlUrl = ReleasesPageUrl;

            string body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";

            DateTimeOffset? publishedAt = null;
            if (root.TryGetProperty("published_at", out var pubProp) &&
                pubProp.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(pubProp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
            {
                publishedAt = dt;
            }

            if (!root.TryGetProperty("assets", out var assetsElem) || assetsElem.ValueKind != JsonValueKind.Array)
                return null;

            var assets = assetsElem.EnumerateArray()
                .Where(a => a.ValueKind == JsonValueKind.Object)
                .Select(a => (
                    Name: a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    Url: a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "",
                    Size: a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0L
                ))
                .Where(a => !string.IsNullOrWhiteSpace(a.Name) && IsTrustedGitHubDownloadUrl(a.Url))
                .ToList();

            string arch = string.IsNullOrWhiteSpace(archOverride) ? GetCurrentRidArch() : archOverride.ToLowerInvariant();
            (string Name, string Url, long Size) selected = default;

            switch (mode)
            {
                case AppUpdateMode.WindowsInstalled:
                    selected = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64-Setup.exe", StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrEmpty(selected.Name))
                        selected = assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && a.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase));
                    break;

                case AppUpdateMode.WindowsPortable:
                    selected = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64-standalone.zip", StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrEmpty(selected.Name))
                        selected = assets.FirstOrDefault(a => a.Name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase));
                    break;

                case AppUpdateMode.LinuxAppImage:
                case AppUpdateMode.LinuxManual:
                    selected = assets.FirstOrDefault(a => a.Name.EndsWith($"-linux-{arch}.AppImage", StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrEmpty(selected.Name))
                        selected = assets.FirstOrDefault(a => a.Name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase) && a.Name.Contains(arch, StringComparison.OrdinalIgnoreCase));
                    break;

                case AppUpdateMode.MacOsDmg:
                    selected = assets.FirstOrDefault(a => a.Name.EndsWith($"-osx-{arch}.dmg", StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrEmpty(selected.Name))
                        selected = assets.FirstOrDefault(a => a.Name.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase) && a.Name.Contains(arch, StringComparison.OrdinalIgnoreCase));
                    break;
            }

            if (string.IsNullOrEmpty(selected.Name))
                return null;

            string expectedShaName = selected.Name + ".sha256";
            var shaAsset = assets.FirstOrDefault(a =>
                string.Equals(a.Name, expectedShaName, StringComparison.OrdinalIgnoreCase));

            return new AppReleaseInfo
            {
                TagName = tagName.Trim(),
                Version = parsedVersion,
                ReleaseUrl = htmlUrl,
                ReleaseNotes = body.Trim(),
                PublishedAt = publishedAt,
                AssetName = selected.Name ?? "",
                AssetDownloadUrl = selected.Url ?? "",
                AssetSizeBytes = selected.Size,
                Sha256AssetName = string.IsNullOrEmpty(shaAsset.Name) ? null : shaAsset.Name,
                Sha256AssetDownloadUrl = string.IsNullOrEmpty(shaAsset.Url) ? null : shaAsset.Url,
                InstallMode = mode
            };
        }

        public static string? ParseExpectedSha256(string? content)
        {
            if (string.IsNullOrWhiteSpace(content)) return null;

            string firstLine = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            string token = firstLine.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (token.Length != 64) return null;

            for (int i = 0; i < token.Length; i++)
            {
                char c = token[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    return null;
            }
            return token.ToLowerInvariant();
        }

        public static string ComputeFileSha256(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static bool VerifyFileSha256(string filePath, string expectedHex)
        {
            string? normalizedExpected = ParseExpectedSha256(expectedHex);
            if (normalizedExpected == null || !File.Exists(filePath)) return false;
            return string.Equals(ComputeFileSha256(filePath), normalizedExpected, StringComparison.OrdinalIgnoreCase);
        }

        public static HttpClient CreateUpdateHttpClient(string userAgent, TimeSpan timeout)
        {
            var client = new HttpClient { Timeout = timeout };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
            return client;
        }

        public static async Task<AppReleaseInfo?> FetchLatestReleaseAsync(
            HttpClient httpClient,
            AppUpdateMode mode,
            CancellationToken ct = default)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            req.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

            using var resp = await httpClient.SendAsync(req, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseLatestReleaseJson(json, mode);
        }

        public static async Task<string> FetchExpectedSha256Async(HttpClient httpClient, string sha256Url, CancellationToken ct = default)
        {
            if (!IsTrustedGitHubDownloadUrl(sha256Url))
                throw new InvalidOperationException("Refusing to download checksum from untrusted host.");

            using var resp = await httpClient.GetAsync(sha256Url, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseExpectedSha256(text) ?? throw new InvalidDataException("Downloaded SHA-256 checksum file is invalid.");
        }

        public static async Task DownloadFileWithProgressAsync(
            HttpClient httpClient,
            string url,
            string destinationPath,
            IProgress<(long DownloadedBytes, long? TotalBytes)>? progress = null,
            CancellationToken ct = default)
        {
            if (!IsTrustedGitHubDownloadUrl(url))
                throw new InvalidOperationException("Refusing to download update package from untrusted host.");

            string? parentDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            using var resp = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            long? totalBytes = resp.Content.Headers.ContentLength;
            await using var remoteStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            long downloaded = 0;
            long lastReported = 0;
            int bytesRead;

            progress?.Report((0, totalBytes));
            while ((bytesRead = await remoteStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                downloaded += bytesRead;
                if (downloaded - lastReported >= 131072 || (totalBytes.HasValue && downloaded >= totalBytes.Value))
                {
                    lastReported = downloaded;
                    progress?.Report((downloaded, totalBytes));
                }
            }
            await fileStream.FlushAsync(ct).ConfigureAwait(false);
            progress?.Report((downloaded, totalBytes));
        }

        public static string ExtractAndValidatePortableArchive(string zipPath, string extractRoot, string expectedExeName = "710SWL.exe")
        {
            if (Directory.Exists(extractRoot))
                Directory.Delete(extractRoot, recursive: true);
            Directory.CreateDirectory(extractRoot);
            ZipFile.ExtractToDirectory(zipPath, extractRoot, overwriteFiles: true);
            return ResolveExtractedPayloadDirectory(extractRoot, expectedExeName);
        }

        public static string ResolveExtractedPayloadDirectory(string extractRoot, string expectedExeName = "710SWL.exe")
        {
            if (File.Exists(Path.Combine(extractRoot, expectedExeName)))
                return extractRoot;
            var subDirs = Directory.GetDirectories(extractRoot);
            if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], expectedExeName)))
                return subDirs[0];
            throw new InvalidDataException($"Update archive does not contain {expectedExeName}.");
        }

        public static bool CanWriteToDirectory(string directoryPath)
        {
            try
            {
                string probe = Path.Combine(directoryPath, $".710swl_write_probe_{Guid.NewGuid():N}");
                using (File.Create(probe)) { }
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string BuildPortableUpdateBatchScript(int currentPid, string sourceDir, string targetDir, string exeName)
        {
            string cleanSrc = SanitizeBatchPath(sourceDir);
            string cleanDst = SanitizeBatchPath(targetDir);
            string cleanExe = SanitizeBatchPath(exeName);

            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine("chcp 65001 >NUL");
            sb.AppendLine($"set \"PID={currentPid}\"");
            sb.AppendLine($"set \"SRC={cleanSrc}\"");
            sb.AppendLine($"set \"DST={cleanDst}\"");
            sb.AppendLine($"set \"EXE={cleanExe}\"");
            sb.AppendLine("set /a TRIES=0");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | findstr /R /C:\" %PID% \" >NUL");
            sb.AppendLine("if %ERRORLEVEL%==0 (");
            sb.AppendLine("    set /a TRIES+=1");
            sb.AppendLine("    if %TRIES% GEQ 60 goto copyfiles");
            sb.AppendLine("    timeout /t 1 /nobreak >NUL");
            sb.AppendLine("    goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine(":copyfiles");
            sb.AppendLine("timeout /t 1 /nobreak >NUL");
            sb.AppendLine("set /a COPYTRIES=0");
            sb.AppendLine(":copyloop");
            sb.AppendLine("xcopy \"%SRC%\\*\" \"%DST%\\\" /E /Y /I /Q >NUL");
            sb.AppendLine("if errorlevel 1 (");
            sb.AppendLine("    set /a COPYTRIES+=1");
            sb.AppendLine("    if %COPYTRIES% LSS 5 (");
            sb.AppendLine("        timeout /t 1 /nobreak >NUL");
            sb.AppendLine("        goto copyloop");
            sb.AppendLine("    )");
            sb.AppendLine(")");
            sb.AppendLine("start \"\" \"%DST%\\%EXE%\"");
            sb.AppendLine("rmdir /S /Q \"%SRC%\" 2>NUL");
            sb.AppendLine("exit /b 0");
            return sb.ToString();
        }

        public static string BuildLinuxAppImageSwapScript(int currentPid, string downloadedAppImage, string targetAppImage)
        {
            static string ShEscape(string p) => "'" + p.Replace("'", "'\"'\"'") + "'";
            var sb = new StringBuilder();
            sb.AppendLine("#!/bin/sh");
            sb.AppendLine($"PID={currentPid}");
            sb.AppendLine($"SRC={ShEscape(downloadedAppImage)}");
            sb.AppendLine($"DST={ShEscape(targetAppImage)}");
            sb.AppendLine("TRIES=0");
            sb.AppendLine("while kill -0 \"$PID\" 2>/dev/null && [ \"$TRIES\" -lt 60 ]; do");
            sb.AppendLine("  sleep 0.5");
            sb.AppendLine("  TRIES=$((TRIES + 1))");
            sb.AppendLine("done");
            sb.AppendLine("chmod +x \"$SRC\"");
            sb.AppendLine("mv -f \"$SRC\" \"$DST\" || cp -f \"$SRC\" \"$DST\"");
            sb.AppendLine("chmod +x \"$DST\"");
            sb.AppendLine("nohup \"$DST\" >/dev/null 2>&1 &");
            return sb.ToString();
        }

        private static string SanitizeBatchPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Update path cannot be empty.", nameof(value));
            if (value.Contains('"') || value.Contains('\r') || value.Contains('\n'))
                throw new InvalidOperationException("Update path contains unsupported characters.");
            return value.TrimEnd('\\', '/').Replace("%", "%%");
        }

        public static void LaunchWindowsInstallerUpdate(string installerPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/SILENT /CLOSEAPPLICATIONS /SUPPRESSMSGBOXES /relaunch=1",
                UseShellExecute = true
            });
        }

        public static void LaunchWindowsPortableUpdate(string batchScriptPath, bool requiresElevation)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{batchScriptPath}\"\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (requiresElevation) psi.Verb = "runas";
            Process.Start(psi);
        }

        public static void LaunchLinuxAppImageUpdate(string shellScriptPath)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                try { File.SetUnixFileMode(shellScriptPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/sh",
                ArgumentList = { shellScriptPath },
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }

        public static void OpenMacOsDmg(string dmgPath)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "open",
                ArgumentList = { dmgPath },
                UseShellExecute = false
            });
        }

        public static void CleanupOldStagingFiles()
        {
            try
            {
                if (Directory.Exists(StagingRootDir))
                    Directory.Delete(StagingRootDir, recursive: true);
            }
            catch
            {
            }
        }
    }
}
