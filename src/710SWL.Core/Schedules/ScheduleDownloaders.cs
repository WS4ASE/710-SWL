using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Swl710.Core.Models;

namespace Swl710.Core.Schedules
{
    public enum ScheduleUpdateStatus
    {
        Updated,
        AlreadyUpToDate,
        AuthFailed,
        Failed
    }

    public sealed record ScheduleUpdateResult(
        ScheduleUpdateStatus Status,
        string Message,
        string? FilePath = null,
        string? SeasonOrEdition = null,
        DateTimeOffset? LastModifiedUtc = null,
        List<ScheduleEntry>? Entries = null,
        int? HttpStatusCode = null);

    public static class ScheduleDownloaders
    {
        public const string IlgDownloadPageUrl = "https://www.ilgradio.com/Download/databases/A-B-database.html";

        public static string NormalizeIlgEdition(string? edition)
        {
            if (string.Equals(edition, "B", StringComparison.OrdinalIgnoreCase)) return "B";
            if (string.Equals(edition, "N", StringComparison.OrdinalIgnoreCase)) return "N";
            return "A";
        }

        public static string[] GetIlgEditionTargetFiles(string edition)
        {
            return NormalizeIlgEdition(edition) switch
            {
                "B" => new[] { "ilgbbcsv.zip", "ilgbbtxt.zip", "ilgbbdbf.zip" },
                "N" => new[] { "ilgndata.zip", "ilgdata.zip" },
                _ => new[] { "ilgaacsv.zip", "ilgaatxt.zip", "ilgaadbf.zip" }
            };
        }

        public static List<Uri> ExtractIlgDownloadUrlsFromHtml(string html, Uri baseUri, string edition)
        {
            var results = new List<Uri>();
            if (string.IsNullOrWhiteSpace(html)) return results;

            string[] targets = GetIlgEditionTargetFiles(edition);
            var allHrefs = new List<Uri>();

            foreach (Match m in Regex.Matches(html, @"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase))
            {
                string decoded = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                if (string.IsNullOrEmpty(decoded) || decoded.StartsWith('#') ||
                    decoded.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                    decoded.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (Uri.TryCreate(baseUri, decoded, out Uri? resolved) &&
                    (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps))
                {
                    allHrefs.Add(resolved);
                }
            }

            foreach (string target in targets)
            {
                foreach (Uri uri in allHrefs)
                {
                    string fileName = Path.GetFileName(uri.AbsolutePath);
                    if (string.Equals(fileName, target, StringComparison.OrdinalIgnoreCase) &&
                        !results.Any(u => u.AbsoluteUri.Equals(uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase)))
                    {
                        results.Add(uri);
                    }
                }
            }

            if (results.Count == 0)
            {
                foreach (string target in targets)
                {
                    string stem = Path.GetFileNameWithoutExtension(target);
                    foreach (Uri uri in allHrefs)
                    {
                        if (uri.AbsoluteUri.Contains(stem, StringComparison.OrdinalIgnoreCase) &&
                            uri.AbsoluteUri.Contains(".zip", StringComparison.OrdinalIgnoreCase) &&
                            !results.Any(u => u.AbsoluteUri.Equals(uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase)))
                        {
                            results.Add(uri);
                        }
                    }
                }
            }

            return results;
        }

        public static async Task<ScheduleUpdateResult> DownloadEibiAsync(
            string scheduleCacheDir,
            string? lastSeason,
            DateTimeOffset? lastModifiedUtc,
            string userAgent,
            CancellationToken ct = default)
        {
            string season = ScheduleParser.GetCurrentEibiSeasonCode(DateTime.UtcNow);
            string fileName = $"freq-{season}.txt";
            string cachedPath = Path.Combine(scheduleCacheDir, fileName);

            string[] candidateUrls =
            {
                $"https://www.eibispace.de/dx/{fileName}",
                $"http://www.eibispace.de/dx/{fileName}"
            };

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);

            foreach (string url in candidateUrls)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    if (File.Exists(cachedPath) &&
                        string.Equals(lastSeason, season, StringComparison.OrdinalIgnoreCase) &&
                        lastModifiedUtc.HasValue)
                    {
                        request.Headers.IfModifiedSince = lastModifiedUtc.Value;
                    }

                    using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        return new ScheduleUpdateResult(
                            ScheduleUpdateStatus.AlreadyUpToDate,
                            $"EiBi schedule ({fileName}) is already up to date.",
                            cachedPath,
                            season,
                            lastModifiedUtc);
                    }

                    if (!response.IsSuccessStatusCode)
                        continue;

                    byte[] rawBytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                    string preview = Encoding.Latin1.GetString(rawBytes, 0, Math.Min(rawBytes.Length, 600));
                    if (!preview.Contains("eibispace.de", StringComparison.OrdinalIgnoreCase) &&
                        !preview.Contains("Time(UTC)", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Directory.CreateDirectory(scheduleCacheDir);
                    await File.WriteAllBytesAsync(cachedPath, rawBytes, ct).ConfigureAwait(false);

                    DateTimeOffset modified = response.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;
                    var parsed = ScheduleParser.LoadFromFilePath(cachedPath);
                    if (parsed.Count == 0)
                        continue;

                    string stamp = modified.UtcDateTime.ToString("yyyy-MM-dd");
                    return new ScheduleUpdateResult(
                        ScheduleUpdateStatus.Updated,
                        $"Updated EiBi {fileName} ({stamp}): {parsed.Count:N0} entries loaded.",
                        cachedPath,
                        season,
                        modified,
                        parsed);
                }
                catch
                {
                    // Fallback HTTPS -> HTTP
                }
            }

            return new ScheduleUpdateResult(
                ScheduleUpdateStatus.Failed,
                $"Could not reach eibispace.de for {fileName}.");
        }

        public static async Task<ScheduleUpdateResult> DownloadIlgAsync(
            string scheduleCacheDir,
            string username,
            string password,
            string edition,
            string? lastEdition,
            DateTimeOffset? lastModifiedUtc,
            bool forceDownload,
            string userAgent,
            Action<string>? onProgress = null,
            CancellationToken ct = default)
        {
            string normEdition = NormalizeIlgEdition(edition);
            string cachedPath = Path.Combine(scheduleCacheDir, $"ilgradio-{normEdition.ToLowerInvariant()}.zip");

            try
            {
                onProgress?.Invoke($"Checking ilgradio.com for Version {normEdition} database...");

                string pageHtml;
                using (var pageClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    pageClient.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
                    pageHtml = await pageClient.GetStringAsync(IlgDownloadPageUrl, ct).ConfigureAwait(false);
                }

                var candidateUrls = ExtractIlgDownloadUrlsFromHtml(pageHtml, new Uri(IlgDownloadPageUrl), normEdition);
                if (candidateUrls.Count == 0)
                {
                    return new ScheduleUpdateResult(
                        ScheduleUpdateStatus.Failed,
                        $"Could not locate Version {normEdition} ZIP link on ilgradio.com. Use LOAD ILG FILE... instead.");
                }

                using var handler = new HttpClientHandler
                {
                    Credentials = new NetworkCredential(username, password),
                    PreAuthenticate = true,
                    AllowAutoRedirect = true
                };
                using var authClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
                authClient.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);

                bool sendIfModified = !forceDownload &&
                                      File.Exists(cachedPath) &&
                                      string.Equals(lastEdition, normEdition, StringComparison.OrdinalIgnoreCase) &&
                                      lastModifiedUtc.HasValue;

                foreach (Uri downloadUri in candidateUrls)
                {
                    try
                    {
                        onProgress?.Invoke($"Downloading {Path.GetFileName(downloadUri.AbsolutePath)} from ilgradio.com...");

                        using var req = new HttpRequestMessage(HttpMethod.Get, downloadUri);
                        if (sendIfModified && lastModifiedUtc.HasValue)
                            req.Headers.IfModifiedSince = lastModifiedUtc.Value;

                        HttpResponseMessage response = await authClient.SendAsync(req, ct).ConfigureAwait(false);

                        if (response.StatusCode == HttpStatusCode.Unauthorized && response.Headers.WwwAuthenticate.Count == 0)
                        {
                            response.Dispose();
                            using var retryReq = new HttpRequestMessage(HttpMethod.Get, downloadUri);
                            string basicToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
                            retryReq.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicToken);
                            if (sendIfModified && lastModifiedUtc.HasValue)
                                retryReq.Headers.IfModifiedSince = lastModifiedUtc.Value;
                            response = await authClient.SendAsync(retryReq, ct).ConfigureAwait(false);
                        }

                        using (response)
                        {
                            if (response.StatusCode == HttpStatusCode.NotModified)
                            {
                                return new ScheduleUpdateResult(
                                    ScheduleUpdateStatus.AlreadyUpToDate,
                                    $"ILGRadio (Ver. {normEdition}) is already up to date.",
                                    cachedPath,
                                    normEdition,
                                    lastModifiedUtc);
                            }

                            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                            {
                                return new ScheduleUpdateResult(
                                    ScheduleUpdateStatus.AuthFailed,
                                    $"ILGRadio login rejected (HTTP {(int)response.StatusCode}). Check username/password in ILG LOGIN.",
                                    HttpStatusCode: (int)response.StatusCode);
                            }

                            if (!response.IsSuccessStatusCode)
                                continue;

                            byte[] rawBytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                            bool isZip = rawBytes.Length >= 4 && rawBytes[0] == (byte)'P' && rawBytes[1] == (byte)'K';
                            if (!isZip)
                            {
                                string head = Encoding.Latin1.GetString(rawBytes, 0, Math.Min(rawBytes.Length, 400));
                                if (head.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
                                    head.Contains("<!doctype", StringComparison.OrdinalIgnoreCase))
                                    continue;
                            }

                            Directory.CreateDirectory(scheduleCacheDir);
                            string tempPath = cachedPath + ".tmp";
                            await File.WriteAllBytesAsync(tempPath, rawBytes, ct).ConfigureAwait(false);
                            File.Move(tempPath, cachedPath, overwrite: true);

                            onProgress?.Invoke($"Parsing ILGRadio Ver. {normEdition} ({rawBytes.Length / 1024.0 / 1024.0:F1} MB)...");

                            var parsed = await Task.Run(() => ScheduleParser.LoadFromFilePath(cachedPath), ct).ConfigureAwait(false);
                            if (parsed.Count == 0)
                                continue;

                            DateTimeOffset modified = response.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;
                            string stamp = modified.UtcDateTime.ToString("yyyy-MM-dd");
                            return new ScheduleUpdateResult(
                                ScheduleUpdateStatus.Updated,
                                $"Updated ILGRadio Ver. {normEdition} ({stamp}): {parsed.Count:N0} entries loaded.",
                                cachedPath,
                                normEdition,
                                modified,
                                parsed);
                        }
                    }
                    catch
                    {
                        // Try next candidate ZIP format
                    }
                }

                return new ScheduleUpdateResult(
                    ScheduleUpdateStatus.Failed,
                    $"Could not download ILGRadio Ver. {normEdition} from ilgradio.com.");
            }
            catch (Exception ex)
            {
                return new ScheduleUpdateResult(ScheduleUpdateStatus.Failed, $"ILGRadio update failed: {ex.Message}");
            }
        }
    }
}
