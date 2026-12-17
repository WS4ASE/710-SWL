using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using FT710Monitor.Core.Models;

namespace FT710Monitor.Core.Schedules
{
    public sealed class ScheduleDownloadResult
    {
        public bool Success { get; init; }
        public bool NotModified { get; init; }
        public string Message { get; init; } = "";
        public string CachedFilePath { get; init; } = "";
        public DateTimeOffset? LastModifiedUtc { get; init; }
        public List<ScheduleEntry> Entries { get; init; } = new();
    }

    public static class ScheduleDownloader
    {
        private const string IlgDownloadPageUrl = "https://www.ilgradio.com/Download/databases/A-B-database.html";

        public static string GetCurrentEibiSeasonCode(DateTime utcNow)
        {
            int yy = utcNow.Year % 100;
            DateTime marchSwitch = GetLastSundayOfMonth(utcNow.Year, 3);
            DateTime octSwitch = GetLastSundayOfMonth(utcNow.Year, 10);

            if (utcNow >= marchSwitch && utcNow < octSwitch)
                return $"a{yy:D2}";

            if (utcNow < marchSwitch)
            {
                int prevYy = (utcNow.Year - 1) % 100;
                return $"b{prevYy:D2}";
            }

            return $"b{yy:D2}";
        }

        private static DateTime GetLastSundayOfMonth(int year, int month)
        {
            int daysInMonth = DateTime.DaysInMonth(year, month);
            DateTime lastDay = new(year, month, daysInMonth, 0, 0, 0, DateTimeKind.Utc);
            return lastDay.AddDays(-(int)lastDay.DayOfWeek);
        }

        public static async Task<ScheduleDownloadResult> DownloadEibiAsync(
            string cacheDir,
            DateTimeOffset? lastModifiedUtc,
            CancellationToken ct = default)
        {
            string season = GetCurrentEibiSeasonCode(DateTime.UtcNow);
            string fileName = $"freq-{season}.txt";
            string[] candidateUrls =
            {
                $"https://www.eibispace.de/dx/{fileName}",
                $"http://www.eibispace.de/dx/{fileName}"
            };
            string cachePath = Path.Combine(cacheDir, fileName);

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL/2.0");

            Exception? lastEx = null;
            foreach (string url in candidateUrls)
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, url);
                    if (lastModifiedUtc.HasValue && File.Exists(cachePath))
                        req.Headers.IfModifiedSince = lastModifiedUtc.Value;

                    using var resp = await client.SendAsync(req, ct);
                    if (resp.StatusCode == HttpStatusCode.NotModified && File.Exists(cachePath))
                    {
                        return new ScheduleDownloadResult
                        {
                            Success = true,
                            NotModified = true,
                            CachedFilePath = cachePath,
                            LastModifiedUtc = lastModifiedUtc,
                            Message = $"EiBi {season.ToUpperInvariant()} is already up to date."
                        };
                    }

                    if (!resp.IsSuccessStatusCode) continue;

                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                    Directory.CreateDirectory(cacheDir);
                    await File.WriteAllBytesAsync(cachePath, bytes, ct);

                    using var ms = new MemoryStream(bytes);
                    var entries = ScheduleParser.ParseScheduleStream(ms, fileName);
                    DateTimeOffset lm = resp.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;

                    return new ScheduleDownloadResult
                    {
                        Success = entries.Count > 0,
                        CachedFilePath = cachePath,
                        LastModifiedUtc = lm,
                        Entries = entries,
                        Message = $"Downloaded EiBi {season.ToUpperInvariant()} ({entries.Count:N0} entries)."
                    };
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                }
            }

            throw lastEx ?? new HttpRequestException($"Could not download {fileName} from eibispace.de.");
        }

        public static async Task<ScheduleDownloadResult> DownloadIlgAsync(
            string username,
            string password,
            string edition,
            string cacheDir,
            DateTimeOffset? lastModifiedUtc,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                return new ScheduleDownloadResult { Success = false, Message = "ILGRadio username and password are required." };
            }

            string ed = string.IsNullOrWhiteSpace(edition) ? "A" : edition.Trim().ToUpperInvariant();
            string cachePath = Path.Combine(cacheDir, $"ilg_{ed.ToLowerInvariant()}_latest.zip");

            var handler = new HttpClientHandler
            {
                Credentials = new NetworkCredential(username, password),
                PreAuthenticate = true
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL/2.0");
            string basicToken = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{username}:{password}"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basicToken);

            // Fetch ILGRadio database page and locate the matching ZIP link
            string html = await client.GetStringAsync(IlgDownloadPageUrl, ct);
            string pattern = ed == "B"
                ? @"href\s*=\s*[""']([^""']*ilgb[^""']*\.zip)[""']"
                : @"href\s*=\s*[""']([^""']*ilga[^""']*csv[^""']*\.zip|[^""']*ilga[^""']*\.zip)[""']";

            var match = Regex.Match(html, pattern, RegexOptions.IgnoreCase);
            if (!match.Success)
            {
                return new ScheduleDownloadResult
                {
                    Success = false,
                    Message = $"Could not find ILGRadio Edition {ed} archive link on download page."
                };
            }

            Uri baseUri = new(IlgDownloadPageUrl);
            Uri zipUri = new(baseUri, match.Groups[1].Value);

            using var req = new HttpRequestMessage(HttpMethod.Get, zipUri);
            if (lastModifiedUtc.HasValue && File.Exists(cachePath))
                req.Headers.IfModifiedSince = lastModifiedUtc.Value;

            using var resp = await client.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.NotModified && File.Exists(cachePath))
            {
                return new ScheduleDownloadResult
                {
                    Success = true,
                    NotModified = true,
                    CachedFilePath = cachePath,
                    LastModifiedUtc = lastModifiedUtc,
                    Message = $"ILGRadio Edition {ed} is already up to date."
                };
            }

            resp.EnsureSuccessStatusCode();
            byte[] bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            Directory.CreateDirectory(cacheDir);
            await File.WriteAllBytesAsync(cachePath, bytes, ct);

            using var ms = new MemoryStream(bytes);
            var entries = ScheduleParser.ParseScheduleArchive(ms);
            DateTimeOffset lm = resp.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;

            return new ScheduleDownloadResult
            {
                Success = entries.Count > 0,
                CachedFilePath = cachePath,
                LastModifiedUtc = lm,
                Entries = entries,
                Message = $"Downloaded ILGRadio {ed} ({entries.Count:N0} entries)."
            };
        }
    }
}
