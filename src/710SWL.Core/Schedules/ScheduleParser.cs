using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Swl710.Core.Models;
using Swl710.Core.Radio;

namespace Swl710.Core.Schedules
{
    public static class ScheduleParser
    {
        /// <summary>
        /// Computes the current ITU/EiBi seasonal code (e.g., "b26", "a27", "b27").
        /// A-season: Last Sunday of March -> Saturday before last Sunday of October.
        /// B-season: Last Sunday of October -> Saturday before last Sunday of March.
        /// </summary>
        public static string GetCurrentEibiSeasonCode(DateTime utcNow)
        {
            int year = utcNow.Year;
            DateTime aStart = GetLastSundayOfMonth(year, 3);
            DateTime bStart = GetLastSundayOfMonth(year, 10);

            if (utcNow.Date >= aStart.Date && utcNow.Date < bStart.Date)
                return $"a{year % 100:D2}";
            if (utcNow.Date >= bStart.Date)
                return $"b{year % 100:D2}";
            return $"b{(year - 1) % 100:D2}";
        }

        private static DateTime GetLastSundayOfMonth(int year, int month)
        {
            int daysInMonth = DateTime.DaysInMonth(year, month);
            DateTime lastDay = new DateTime(year, month, daysInMonth, 0, 0, 0, DateTimeKind.Utc);
            return lastDay.AddDays(-(int)lastDay.DayOfWeek);
        }

        public static string DetectSourceLabel(List<ScheduleEntry> entries, string fileName)
        {
            if (entries.Count == 0)
                return $"Custom ({fileName})";

            if (entries.Any(e => !e.IsEibiFormat) ||
                fileName.Contains("ilg", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith(".dbf", StringComparison.OrdinalIgnoreCase))
            {
                return $"ILGRadio ({fileName})";
            }

            return $"EiBi ({fileName})";
        }

        public static string? FindLocalIlgFile(string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(baseDirectory) || !Directory.Exists(baseDirectory))
                return null;

            string[] candidates =
            {
                "ilgadata.csv", "ilgadata.dbf", "ilgadata.txt",
                "ilgbdata.csv", "ilgbdata.dbf", "ilgbdata.txt",
                "ilgndata.csv", "ilgndata.dbf", "ilgndata.txt",
                "ilgcdata.csv",
                "ilgsdata.dbf", "ilgsdata.txt",
                "ilgtdata.dbf", "ilgtdata.txt"
            };

            try
            {
                var files = Directory.EnumerateFiles(baseDirectory).ToList();
                foreach (string name in candidates)
                {
                    string? match = files.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                        return match;
                }
            }
            catch
            {
            }
            return null;
        }

        public static List<ScheduleEntry> LoadEmbeddedEibi()
        {
            var assembly = typeof(ScheduleParser).Assembly;
            string? resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n =>
                    n.EndsWith("freq-b26.txt", StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith("bc-b26.txt", StringComparison.OrdinalIgnoreCase));
            if (resourceName == null) return new List<ScheduleEntry>();
            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            return stream == null ? new List<ScheduleEntry>() : ParseStream(stream, resourceName);
        }

        public static List<ScheduleEntry> LoadEmbeddedIlgSample()
        {
            var assembly = typeof(ScheduleParser).Assembly;
            string? resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("ilgadata-sample.csv", StringComparison.OrdinalIgnoreCase));
            if (resourceName == null) return new List<ScheduleEntry>();
            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            return stream == null ? new List<ScheduleEntry>() : ParseStream(stream, "ilgadata-sample.csv");
        }

        public static (List<ScheduleEntry> Matches, string CountLabel) FilterEntries(
            List<ScheduleEntry> allEntries,
            long activeFreqHz,
            string activeBandBank,
            double toleranceKhz,
            bool ignoreTimeAndDays,
            bool showFullBand,
            string? searchQuery,
            DateTime utcNow)
        {
            if (allEntries.Count == 0)
                return (new List<ScheduleEntry>(), "0 stations");

            double currentFreqKhz = activeFreqHz / 1000.0;
            string query = (searchQuery ?? "").Trim();
            int nowMinutes = utcNow.Hour * 60 + utcNow.Minute;

            bool IsActiveNow(ScheduleEntry entry)
            {
                if (ignoreTimeAndDays)
                    return true;
                if (!IsActiveOnUtcDay(entry.Days, utcNow.DayOfWeek, entry.IsEibiFormat))
                    return false;
                if (entry.StartMinutesUtc <= entry.EndMinutesUtc)
                    return nowMinutes >= entry.StartMinutesUtc && nowMinutes <= entry.EndMinutesUtc;
                return nowMinutes >= entry.StartMinutesUtc || nowMinutes <= entry.EndMinutesUtc;
            }

            if (!string.IsNullOrEmpty(query))
            {
                var matches = allEntries.Where(entry =>
                    IsActiveNow(entry) &&
                    (entry.StationName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.Language.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.TargetArea.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.TransmitterSite.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.Remarks.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(query, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(e => e.FrequencyKhz)
                    .ThenBy(e => e.TimeWindow)
                    .ToList();
                return (matches, $"Search: {matches.Count} hit{(matches.Count == 1 ? "" : "s")}");
            }

            if (showFullBand)
            {
                if (!Ft710Protocol.TryGetActiveBandRange(activeFreqHz, activeBandBank, out double minKhz, out double maxKhz, out string bandLabel))
                {
                    minKhz = Math.Max(0, currentFreqKhz - 250.0);
                    maxKhz = currentFreqKhz + 250.0;
                    bandLabel = "±250 kHz";
                }

                var matches = allEntries.Where(entry =>
                    entry.FrequencyKhz >= minKhz &&
                    entry.FrequencyKhz <= maxKhz &&
                    IsActiveNow(entry))
                    .OrderBy(e => e.FrequencyKhz)
                    .ThenBy(e => e.TimeWindow)
                    .ToList();

                string suffix = ignoreTimeAndDays ? "scheduled" : "on air";
                return (matches, $"{bandLabel}: {matches.Count} {suffix}");
            }
            else
            {
                var matches = allEntries.Where(entry =>
                    Math.Abs(entry.FrequencyKhz - currentFreqKhz) <= toleranceKhz &&
                    IsActiveNow(entry))
                    .OrderBy(e => Math.Abs(e.FrequencyKhz - currentFreqKhz))
                    .ThenBy(e => e.TimeWindow)
                    .ToList();

                string suffix = ignoreTimeAndDays ? "scheduled" : "on air";
                return (matches, $"{matches.Count} {suffix}");
            }
        }

        public static List<ScheduleEntry> LoadFromFilePath(string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".zip")
                return LoadScheduleFromZipPath(filePath);
            if (ext == ".dbf")
                return ParseDbfFile(filePath);

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length >= 4)
            {
                byte[] magic = new byte[4];
                int read = fs.Read(magic, 0, 4);
                fs.Seek(0, SeekOrigin.Begin);
                if (read >= 2 && magic[0] == (byte)'P' && magic[1] == (byte)'K')
                    return LoadScheduleFromZipPath(filePath);
            }

            return ParseStream(fs, filePath);
        }

        private static List<ScheduleEntry> LoadScheduleFromZipPath(string zipPath)
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var candidates = archive.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name))
                .Where(e =>
                {
                    string ext = Path.GetExtension(e.Name).ToLowerInvariant();
                    if (ext != ".csv" && ext != ".dbf" && ext != ".txt") return false;
                    string lower = e.Name.ToLowerInvariant();
                    return !lower.Contains("readme") && !lower.Contains("license") && !lower.Contains("help") && !lower.Contains("info");
                })
                .OrderByDescending(e => e.Name.Contains("ilg", StringComparison.OrdinalIgnoreCase))
                .ThenBy(e => Path.GetExtension(e.Name).ToLowerInvariant() switch
                {
                    ".csv" => 0,
                    ".dbf" => 1,
                    ".txt" => 2,
                    _ => 3
                })
                .ThenByDescending(e => e.Length)
                .ToList();

            foreach (var entry in candidates)
            {
                try
                {
                    using var entryStream = entry.Open();
                    string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    List<ScheduleEntry> parsed;
                    if (ext == ".dbf")
                    {
                        using var ms = new MemoryStream();
                        entryStream.CopyTo(ms);
                        ms.Position = 0;
                        parsed = ParseDbfStream(ms);
                    }
                    else
                    {
                        parsed = ParseStream(entryStream, entry.Name);
                    }

                    if (parsed.Count > 0)
                        return parsed;
                }
                catch
                {
                    // Try next candidate entry in archive
                }
            }

            return new List<ScheduleEntry>();
        }

        public static List<ScheduleEntry> ParseStream(Stream stream, string sourceName)
        {
            using var reader = new StreamReader(stream, Encoding.Latin1, detectEncodingFromByteOrderMarks: true);
            var lines = new List<string>();
            while (!reader.EndOfStream)
            {
                string? line = reader.ReadLine();
                if (line != null)
                    lines.Add(line);
            }

            if (lines.Count == 0)
                return new List<ScheduleEntry>();

            bool isEibiText = lines.Take(25).Any(l =>
                l.Contains("eibispace.de", StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("Time(UTC) Days  ITU", StringComparison.OrdinalIgnoreCase) ||
                l.StartsWith("kHz           Time(UTC)", StringComparison.OrdinalIgnoreCase));

            if (isEibiText)
            {
                var eibi = ParseEibiFixedWidthLines(lines);
                if (eibi.Count > 0)
                    return eibi;
            }

            // 1. Fast-detect ILGRadio current A/B/N fixed-width text (502-char columns, no delimiters)
            bool looksLikeIlgFixed = lines.Take(30).Count(l =>
                l.Length >= 470 &&
                TryParseFrequencyKhz(SafeSlice(l, 0, 8), allowCommaDecimal: true, headerIsHz: false, headerIsMhz: false, out _) &&
                LooksLikeTimeWindow(SafeSlice(l, 38, 9))) >= 2;
            if (looksLikeIlgFixed)
            {
                var ilgFast = ParseIlgFixedWidthLines(lines);
                if (ilgFast.Count > 0)
                    return ilgFast;
            }

            // 2. Delimited CSV / TSV / PSV (ILGRadio CSV, SDRConsole CSV, ELAD CSV, EiBi CSV)
            var delimited = ParseDelimitedLines(lines, ';');
            if (delimited.Count > 0)
                return delimited;

            // 3. ILGRadio current A/B/N fixed-width text fallback (for shorter/trimmed files)
            var ilgFixed = ParseIlgFixedWidthLines(lines);
            if (ilgFixed.Count > 0)
                return ilgFixed;

            // 3. ILGRadio / WinRadio HFCC fixed-width text (125-char columns)
            var hfcc = ParseHfccFixedWidthLines(lines);
            if (hfcc.Count > 0)
                return hfcc;

            // 4. Generic fixed-width / space-aligned ILGRadio legacy or HRD text schedules
            return ParseGenericFixedWidthLines(lines);
        }

        private static List<ScheduleEntry> ParseEibiFixedWidthLines(List<string> lines)
        {
            var list = new List<ScheduleEntry>();
            bool isTimeVersion = false;
            bool inDataSection = false;

            string curTime = "";
            int curStart = 0;
            int curEnd = 1440;
            string curDays = "";
            string curItu = "";
            string curStation = "";
            string curLang = "";
            string curTarget = "";

            foreach (string rawLine in lines)
            {
                if (string.IsNullOrWhiteSpace(rawLine)) continue;

                if (!inDataSection)
                {
                    if (rawLine.StartsWith("Time(UTC) Days  ITU", StringComparison.OrdinalIgnoreCase))
                        isTimeVersion = true;
                    else if (rawLine.StartsWith("kHz           Time(UTC)", StringComparison.OrdinalIgnoreCase))
                        isTimeVersion = false;
                    else if (rawLine.StartsWith("========"))
                        inDataSection = true;
                    continue;
                }

                if (isTimeVersion)
                {
                    if (rawLine.Length < 53) continue;

                    string startStr = SafeSlice(rawLine, 0, 4);
                    string endStr = SafeSlice(rawLine, 5, 4);

                    if (startStr.Length == 4 && endStr.Length == 4 &&
                        startStr.All(char.IsDigit) && endStr.All(char.IsDigit))
                    {
                        curTime = $"{startStr}-{endStr}";
                        (curStart, curEnd) = ParseTimeRange(curTime);
                        curDays = SafeSlice(rawLine, 10, 5);
                        curItu = SafeSlice(rawLine, 16, 3);
                        curStation = SafeSlice(rawLine, 20, 24);
                        curLang = SafeSlice(rawLine, 44, 4);

                        string targetCandidate = SafeSlice(rawLine, 48, 4);
                        if (!string.IsNullOrEmpty(targetCandidate))
                            curTarget = targetCandidate;
                    }
                    else
                    {
                        string targetCandidate = SafeSlice(rawLine, 48, 4);
                        if (!string.IsNullOrEmpty(targetCandidate))
                            curTarget = targetCandidate;
                    }

                    if (string.IsNullOrEmpty(curTime)) continue;

                    string freqChunk = SafeSlice(rawLine, 52, rawLine.Length - 52);
                    foreach (string token in freqChunk.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (TryParseEibiFreqToken(token, out double freqKhz, out string siteNote))
                        {
                            string fullSite = string.IsNullOrEmpty(siteNote)
                                ? curItu
                                : (string.IsNullOrEmpty(curItu) ? siteNote : $"{curItu} ({siteNote})");

                            list.Add(new ScheduleEntry
                            {
                                FrequencyKhz = freqKhz,
                                TimeWindow = curTime,
                                StartMinutesUtc = curStart,
                                EndMinutesUtc = curEnd,
                                Days = curDays,
                                IsEibiFormat = true,
                                StationName = curStation,
                                Language = curLang,
                                TargetArea = curTarget,
                                TransmitterSite = fullSite,
                                Remarks = string.IsNullOrEmpty(siteNote)
                                    ? $"EiBi  |  ITU: {curItu}"
                                    : $"EiBi  |  ITU: {curItu}  |  Transmitter/Relay: {siteNote}"
                            });
                        }
                    }
                }
                else
                {
                    if (rawLine.Length < 35) continue;

                    string freqStr = SafeSlice(rawLine, 0, 14);
                    if (!double.TryParse(freqStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double freqKhz))
                        continue;

                    string timeStr = SafeSlice(rawLine, 14, 10);
                    var (startMin, endMin) = ParseTimeRange(timeStr);
                    string daysStr = SafeSlice(rawLine, 24, 6);
                    string ituStr = SafeSlice(rawLine, 30, 4);
                    string stationStr = SafeSlice(rawLine, 34, 25);
                    string langStr = SafeSlice(rawLine, 59, 4);
                    string targetStr = SafeSlice(rawLine, 63, 9);
                    string siteCode = rawLine.Length > 72 ? SafeSlice(rawLine, 72, rawLine.Length - 72) : "";

                    string fullSite = string.IsNullOrEmpty(siteCode)
                        ? ituStr
                        : (string.IsNullOrEmpty(ituStr) ? siteCode : $"{ituStr} ({siteCode})");

                    list.Add(new ScheduleEntry
                    {
                        FrequencyKhz = freqKhz,
                        TimeWindow = timeStr,
                        StartMinutesUtc = startMin,
                        EndMinutesUtc = endMin,
                        Days = daysStr,
                        IsEibiFormat = true,
                        StationName = stationStr,
                        Language = langStr,
                        TargetArea = targetStr,
                        TransmitterSite = fullSite,
                        Remarks = string.IsNullOrEmpty(siteCode)
                            ? $"EiBi  |  ITU: {ituStr}"
                            : $"EiBi  |  ITU: {ituStr}  |  Transmitter/Relay: {siteCode}"
                    });
                }
            }

            return list;
        }

        private static string SafeSlice(string line, int start, int length)
        {
            if (start >= line.Length) return "";
            int actualLen = Math.Min(length, line.Length - start);
            return line.Substring(start, actualLen).Trim();
        }

        private static bool TryParseEibiFreqToken(string token, out double freqKhz, out string siteNote)
        {
            freqKhz = 0;
            siteNote = "";
            if (string.IsNullOrWhiteSpace(token)) return false;

            var match = Regex.Match(token.Trim(), @"^(\d+(?:\.\d+)?)(.*)$");
            if (!match.Success) return false;

            if (!double.TryParse(match.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out freqKhz))
                return false;

            siteNote = match.Groups[2].Value.TrimStart('/');
            return true;
        }

        public static bool IsActiveOnUtcDay(string daysField, DayOfWeek utcDay, bool isEibiFormat)
        {
            if (string.IsNullOrWhiteSpace(daysField))
                return true;

            string trimmed = daysField.Trim();
            if (trimmed.Equals("DAILY", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("ALL", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("irr", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("alt", StringComparison.OrdinalIgnoreCase) ||
                trimmed == "1234567")
            {
                return true;
            }

            char targetDigit = isEibiFormat
                ? utcDay switch
                {
                    DayOfWeek.Monday => '1',
                    DayOfWeek.Tuesday => '2',
                    DayOfWeek.Wednesday => '3',
                    DayOfWeek.Thursday => '4',
                    DayOfWeek.Friday => '5',
                    DayOfWeek.Saturday => '6',
                    DayOfWeek.Sunday => '7',
                    _ => '1'
                }
                : utcDay switch
                {
                    DayOfWeek.Sunday => '1',
                    DayOfWeek.Monday => '2',
                    DayOfWeek.Tuesday => '3',
                    DayOfWeek.Wednesday => '4',
                    DayOfWeek.Thursday => '5',
                    DayOfWeek.Friday => '6',
                    DayOfWeek.Saturday => '7',
                    _ => '1'
                };

            if (trimmed.All(c => c == '.' || c == '-' || c == ' '))
                return true;

            if (trimmed.Contains('.'))
            {
                string afterDot = trimmed.Split('.').Last();
                if (afterDot.Any(char.IsLetter))
                    return MatchesEibiLetterDays(afterDot, utcDay);
            }

            if (trimmed.Any(char.IsDigit))
            {
                return trimmed.Contains(targetDigit);
            }

            return MatchesEibiLetterDays(trimmed, utcDay);
        }

        private static bool MatchesEibiLetterDays(string daySpec, DayOfWeek utcDay)
        {
            string[] orderedDays = { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };
            int todayIdx = utcDay switch
            {
                DayOfWeek.Monday => 0,
                DayOfWeek.Tuesday => 1,
                DayOfWeek.Wednesday => 2,
                DayOfWeek.Thursday => 3,
                DayOfWeek.Friday => 4,
                DayOfWeek.Saturday => 5,
                DayOfWeek.Sunday => 6,
                _ => 0
            };

            if (daySpec.Contains('-'))
            {
                var parts = daySpec.Split('-', 2);
                int startIdx = Array.FindIndex(orderedDays, d => d.Equals(parts[0].Trim(), StringComparison.OrdinalIgnoreCase));
                int endIdx = Array.FindIndex(orderedDays, d => d.Equals(parts[1].Trim(), StringComparison.OrdinalIgnoreCase));
                if (startIdx >= 0 && endIdx >= 0)
                {
                    if (startIdx <= endIdx)
                        return todayIdx >= startIdx && todayIdx <= endIdx;
                    else
                        return todayIdx >= startIdx || todayIdx <= endIdx;
                }
            }

            return daySpec.Contains(orderedDays[todayIdx], StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseIlgCoord(string raw, bool isLongitude, out double decimalDeg)
        {
            decimalDeg = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim().ToUpperInvariant().Replace(',', '.');
            int sign = 1;

            if (s.Contains('W') || s.Contains('S') || s.StartsWith('-'))
                sign = -1;

            string digitsOnly = new string(s.Where(c => char.IsDigit(c) || c == '.').ToArray());
            if (string.IsNullOrEmpty(digitsOnly)) return false;

            if (digitsOnly.Contains('.'))
            {
                if (double.TryParse(digitsOnly, NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                {
                    decimalDeg = sign * val;
                    return Math.Abs(decimalDeg) <= (isLongitude ? 180.0 : 90.0);
                }
                return false;
            }

            if (isLongitude && digitsOnly.Length == 5)
            {
                int deg = int.Parse(digitsOnly.Substring(0, 3));
                int min = int.Parse(digitsOnly.Substring(3, 2));
                decimalDeg = sign * (deg + min / 60.0);
                return Math.Abs(decimalDeg) <= 180.0;
            }
            if (!isLongitude && digitsOnly.Length == 4)
            {
                int deg = int.Parse(digitsOnly.Substring(0, 2));
                int min = int.Parse(digitsOnly.Substring(2, 2));
                decimalDeg = sign * (deg + min / 60.0);
                return Math.Abs(decimalDeg) <= 90.0;
            }

            if (double.TryParse(digitsOnly, NumberStyles.Any, CultureInfo.InvariantCulture, out double fallbackDeg))
            {
                decimalDeg = sign * fallbackDeg;
                return Math.Abs(decimalDeg) <= (isLongitude ? 180.0 : 90.0);
            }

            return false;
        }

        private static bool TryParseIlgGcOrPosition(string raw, out double lat, out double lon)
        {
            lat = 0;
            lon = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string trimmed = raw.Trim();

            // 1. GC format: "40.6800000, -105.0400000" or "40.6800000 -105.0400000"
            var gcMatch = Regex.Match(trimmed, @"^\s*([+-]?\d{1,2}\.\d+)\s*[,;\s]\s*([+-]?\d{1,3}\.\d+)\s*$");
            if (gcMatch.Success &&
                double.TryParse(gcMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gcLat) &&
                double.TryParse(gcMatch.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double gcLon) &&
                Math.Abs(gcLat) <= 90.0 && Math.Abs(gcLon) <= 180.0)
            {
                lat = gcLat;
                lon = gcLon;
                return true;
            }

            // 2. POSITION DMS format: e.g. "40°40'48\"N 105°02'24\"W" or "40N4048 105W0224" or "40 40 48N 105 02 24W"
            var dmsMatches = Regex.Matches(trimmed.ToUpperInvariant(), @"(\d{1,3})\D+(\d{1,2})(?:\D+(\d{1,2}))?\s*([NSEW])");
            if (dmsMatches.Count >= 2)
            {
                double? parsedLat = null;
                double? parsedLon = null;
                foreach (Match m in dmsMatches)
                {
                    int d = int.Parse(m.Groups[1].Value);
                    int min = int.Parse(m.Groups[2].Value);
                    int sec = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
                    char hemi = m.Groups[4].Value[0];
                    double val = d + min / 60.0 + sec / 3600.0;
                    if (hemi == 'S' || hemi == 'W') val = -val;
                    if ((hemi == 'N' || hemi == 'S') && Math.Abs(val) <= 90.0) parsedLat = val;
                    else if ((hemi == 'E' || hemi == 'W') && Math.Abs(val) <= 180.0) parsedLon = val;
                }
                if (parsedLat.HasValue && parsedLon.HasValue)
                {
                    lat = parsedLat.Value;
                    lon = parsedLon.Value;
                    return true;
                }
            }

            return false;
        }

        private static bool IsIlgIgnoredLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return true;
            if (line.Contains("Copyright by ILG", StringComparison.OrdinalIgnoreCase)) return true;
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("####", StringComparison.Ordinal) || trimmed.StartsWith("====", StringComparison.Ordinal))
                return true;
            return false;
        }

        private static bool TryParseFrequencyKhz(string raw, bool allowCommaDecimal, bool headerIsHz, bool headerIsMhz, out double freqKhz)
        {
            freqKhz = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim().Trim('"').Trim();
            if (s.Length == 0) return false;

            bool explicitHz = headerIsHz;
            bool explicitMhz = headerIsMhz;

            if (s.EndsWith("kHz", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 3).Trim();
            else if (s.EndsWith("MHz", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 3).Trim();
                explicitMhz = true;
            }
            else if (s.EndsWith("Hz", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - 2).Trim();
                explicitHz = true;
            }

            // Strip inner spaces (e.g., "11 650.00")
            s = s.Replace(" ", "");
            if (s.Length == 0) return false;

            // Handle European decimal comma (e.g., "5000,0" or "11650,00") vs thousands comma ("10,000")
            if (s.Contains(',') && !s.Contains('.'))
            {
                var parts = s.Split(',');
                if (allowCommaDecimal && parts.Length == 2 && parts[0].All(char.IsDigit) && parts[1].All(char.IsDigit))
                {
                    if (parts[1].Length <= 2)
                    {
                        s = $"{parts[0]}.{parts[1]}";
                    }
                    else if (parts[1].Length == 3 && !explicitMhz && int.TryParse(parts[0], out int whole) && whole <= 30)
                    {
                        // e.g. "10,000" -> 10000 kHz
                        s = parts[0] + parts[1];
                    }
                    else
                    {
                        s = $"{parts[0]}.{parts[1]}";
                    }
                }
                else
                {
                    s = s.Replace(",", "");
                }
            }

            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                return false;

            if (!double.IsFinite(val) || val <= 0)
                return false;

            if (explicitHz)
                val /= 1000.0;
            else if (explicitMhz)
                val *= 1000.0;
            else if (val >= 100000.0 && val <= 300000000.0)
                // Values >= 100,000 with no unit are in Hz (e.g. SDRConsole/ELAD 10000000 Hz = 10000 kHz)
                val /= 1000.0;

            if (val <= 0 || val > 100000.0)
                return false;

            freqKhz = val;
            return true;
        }

        private static bool LooksLikeTimeWindow(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Trim();
            if (t.Length == 9 &&
                char.IsDigit(t[0]) && char.IsDigit(t[1]) && char.IsDigit(t[2]) && char.IsDigit(t[3]) &&
                (t[4] == '-' || t[4] == ':' || t[4] == '=') &&
                char.IsDigit(t[5]) && char.IsDigit(t[6]) && char.IsDigit(t[7]) && char.IsDigit(t[8]))
                return true;
            return Regex.IsMatch(t, @"^\d{2}:?\d{2}\s*[-:=–—]\s*\d{2}:?\d{2}$");
        }

        private static string NormalizeHeaderKey(string raw)
        {
            string cleaned = raw.Trim().TrimStart('\uFEFF').Trim('"').Trim().ToUpperInvariant();
            return Regex.Replace(cleaned, @"\s+", " ");
        }

        private static bool IsRecognizedHeaderRow(string[] cols)
        {
            if (cols.Length < 3) return false;
            int matches = 0;
            foreach (string c in cols)
            {
                string key = NormalizeHeaderKey(c);
                string compact = Regex.Replace(key, @"[^A-Z0-9]", "");
                if (compact is "FREQ" or "FREQKHZ" or "FREQUENCY" or "FREQUENCYKHZ" or "FREQUENCYHZ" or "FREQHZ" or "FREQMHZ" or "KHZ" or "QRG" or "FRQ" or "HZ" or
                    "STATION" or "STATIONNAME" or "BROADCASTER" or "NAME" or "CALL" or "STN" or "CALLSIGNNETWORKIDENTIFICATION" or
                    "UTC" or "TIME" or "TIMESUTC" or "TIMEUTC" or "HOURS" or "START" or "STOP" or "END" or "TIMEON" or "TIMEOFF" or
                    "DAYS" or "DAY" or "1SUN" or "LANGUAGE" or "LANG" or "LNG" or "TARGET" or "LOCATION" or "SITE" or "COUNTRY" or
                    "POWER" or "POWERKW" or "AZI" or "AZIMUTH" or "REMARKS" or "NOTES" or "MOD" or "MODE")
                {
                    matches++;
                }
            }
            return matches >= 2;
        }

        private static char DetectDelimiter(List<string> lines, char primaryDelimiter)
        {
            char[] candidates = { ';', '\t', ',', '|' };
            char bestDelim = primaryDelimiter;
            int bestScore = 0;

            var sample = lines.Where(l => !IsIlgIgnoredLine(l)).Take(40).ToList();
            if (sample.Count == 0) return '\0';

            foreach (char d in candidates)
            {
                var counts = sample
                    .Select(l => SplitDelimitedLine(l, d).Length)
                    .Where(c => c >= 3)
                    .ToList();

                if (counts.Count == 0) continue;

                // Favor delimiters that appear on many lines with consistent column count >= 3
                int modeCount = counts.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Count();
                int avgCols = (int)counts.Average();
                int score = modeCount * 100 + Math.Min(avgCols, 70);
                if (d == ';') score += 5; // slight tie-break preference for standard ILG/EiBi semicolon

                if (score > bestScore)
                {
                    bestScore = score;
                    bestDelim = d;
                }
            }

            return bestScore > 0 ? bestDelim : '\0';
        }

        private static List<ScheduleEntry> ParseDelimitedLines(List<string> rawLines, char primaryDelimiter)
        {
            var list = new List<ScheduleEntry>();
            var lines = rawLines
                .Select(l => l.TrimStart('\uFEFF'))
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();
            if (lines.Count == 0) return list;

            char delim = DetectDelimiter(lines, primaryDelimiter);
            if (delim == '\0') return list;

            bool allowCommaDecimal = delim != ',';

            // Scan up to the first 15 lines for a real header row BEFORE filtering out ######
            // (real ILGADATA.CSV embeds the update date like "##Dec.14th 2026###############" inside column 1 of its header row)
            int headerIdx = -1;
            int headerColCount = 0;
            int idxGraphic = -1;
            Dictionary<string, int> colMap = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> compactColMap = new(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < lines.Count && i < 15; i++)
            {
                var cols = SplitDelimitedLine(lines[i], delim);
                if (IsRecognizedHeaderRow(cols))
                {
                    headerIdx = i;
                    headerColCount = cols.Length;
                    for (int c = 0; c < cols.Length; c++)
                    {
                        string key = NormalizeHeaderKey(cols[c]);
                        if (!string.IsNullOrEmpty(key) && !colMap.ContainsKey(key))
                            colMap[key] = c;

                        string compact = Regex.Replace(key, @"[^A-Z0-9]", "");
                        if (!string.IsNullOrEmpty(compact) && !compactColMap.ContainsKey(compact))
                            compactColMap[compact] = c;

                        if (idxGraphic < 0 && (key.Contains("TIMES BY LINES", StringComparison.OrdinalIgnoreCase) ||
                                               key.Contains("GRAPHIC", StringComparison.OrdinalIgnoreCase)))
                            idxGraphic = c;
                    }

                    // Official ILGADATA.CSV puts the upload date (e.g. "##Dec.14th 2026###############") in column 1's header
                    // for the Station Name column while column 0 is FREQkhz and column 2 is TIMES:UTC.
                    if (!compactColMap.ContainsKey("STATION") &&
                        cols.Length > 2 &&
                        (compactColMap.TryGetValue("FREQKHZ", out int fIdx) || compactColMap.TryGetValue("FREQ", out fIdx)) &&
                        fIdx == 0 &&
                        cols[1].Trim().StartsWith('#'))
                    {
                        colMap["STATION"] = 1;
                        compactColMap["STATION"] = 1;
                    }
                    break;
                }
            }

            bool hasHeader = headerIdx >= 0;
            int startRow = hasHeader ? headerIdx + 1 : 0;

            bool freqHeaderIsHz = false;
            bool freqHeaderIsMhz = false;

            // Pre-resolve column indices once for fast loading of 90,000+ row ILGRadio files
            int[] idxFreqCols = Array.Empty<int>();
            int[] idxTimeCols = Array.Empty<int>();
            int[] idxStartCols = Array.Empty<int>();
            int[] idxStopCols = Array.Empty<int>();
            int[] idxStationCols = Array.Empty<int>();
            int[] idxCallCols = Array.Empty<int>();
            int[] idxSiteCols = Array.Empty<int>();
            int[] idxCountryCols = Array.Empty<int>();
            int[] idxLongiCols = Array.Empty<int>();
            int[] idxLatiCols = Array.Empty<int>();
            int[] idxGcCols = Array.Empty<int>();
            int[] idxRemark1Cols = Array.Empty<int>();
            int[] idxRemark2Cols = Array.Empty<int>();
            int[] idxCirafCols = Array.Empty<int>();
            int[] idxDaysCols = Array.Empty<int>();
            int[] idxLangCols = Array.Empty<int>();
            int[] idxPowerCols = Array.Empty<int>();
            int[] idxAziCols = Array.Empty<int>();
            int[] idxTargetCols = Array.Empty<int>();

            if (hasHeader)
            {
                string matchedFreqHeader = FindMatchingHeaderKey(colMap, compactColMap,
                    "FREQKHZ", "FREQUENCYKHZ", "FREQ", "FREQUENCY", "KHZ", "QRG", "FRQ",
                    "FREQHZ", "FREQUENCYHZ", "HZ", "FREQMHZ", "FREQUENCYMHZ", "MHZ");
                if (matchedFreqHeader is "FREQHZ" or "FREQUENCYHZ" or "HZ")
                    freqHeaderIsHz = true;
                else if (matchedFreqHeader is "FREQMHZ" or "FREQUENCYMHZ" or "MHZ")
                    freqHeaderIsMhz = true;

                idxFreqCols = ResolveColIndices(colMap, compactColMap,
                    "FREQKHZ", "FREQUENCYKHZ", "FREQUENCY", "FREQ", "KHZ", "QRG", "FRQ",
                    "FREQHZ", "FREQUENCYHZ", "HZ", "FREQMHZ", "FREQUENCYMHZ", "MHZ", "CFFREQ");
                idxTimeCols = ResolveColIndices(colMap, compactColMap, "TIMES:UTC", "TIMESUTC", "TIME(UTC)", "TIMEUTC", "UTC", "TIME", "HOURS");
                idxStartCols = ResolveColIndices(colMap, compactColMap, "START", "TIMEON", "FROM", "STARTTIME");
                idxStopCols = ResolveColIndices(colMap, compactColMap, "STOP", "END", "TIMEOFF", "TO", "STOPTIME", "ENDTIME");
                idxStationCols = ResolveColIndices(colMap, compactColMap,
                    "STATION", "STATIONNAME", "CALL SIGN - NETWORK IDENTIFICATION", "BROADCASTER", "NAME", "CALL", "STN", "BRC");
                idxCallCols = ResolveColIndices(colMap, compactColMap, "CALL SIGN - NETWORK IDENTIFICATION", "CALL");
                idxSiteCols = ResolveColIndices(colMap, compactColMap, "LOCATION OF TRANSMITTER", "LOCATION", "SITE", "QTH", "LOC");
                idxCountryCols = ResolveColIndices(colMap, compactColMap, "COUNTRY OF TRANSM.", "COUNTRY", "ADM", "ITU");
                idxLongiCols = ResolveColIndices(colMap, compactColMap, "LONGI", "LON", "LONGITUDE");
                idxLatiCols = ResolveColIndices(colMap, compactColMap, "LATI", "LAT", "LATITUDE");
                idxGcCols = ResolveColIndices(colMap, compactColMap, "GC", "POSITION: LONGI,LATI", "POSITION", "COORDS");
                idxRemark1Cols = ResolveColIndices(colMap, compactColMap, "REMARKS/COMMENT", "REMARKS", "COMMENT");
                idxRemark2Cols = ResolveColIndices(colMap, compactColMap, "NOTES - FURTHER INFO", "NOTES", "INFO", "MODTYPE", "MOD");
                idxCirafCols = ResolveColIndices(colMap, compactColMap, "CIRAFZONES - RECEPTION ZONES", "CIRAFZONES", "CIRAF");
                idxDaysCols = ResolveColIndices(colMap, compactColMap, "1=SUN", "DAYS", "DAY");
                idxLangCols = ResolveColIndices(colMap, compactColMap, "LANGUAGE", "LANG", "LNG");
                idxPowerCols = ResolveColIndices(colMap, compactColMap, "POWERKW", "POWER", "KW", "PWR");
                idxAziCols = ResolveColIndices(colMap, compactColMap, "AZI", "AZIMUTH", "BEARING");
                idxTargetCols = ResolveColIndices(colMap, compactColMap, "TARGET", "AREA", "ITU", "ADM");
            }

            // If headerless, inspect first numeric data rows to detect ILGRadio vs EiBi positional layout
            bool headerlessIsIlg = false;
            if (!hasHeader)
            {
                int ilgVotes = 0;
                int eibiVotes = 0;
                foreach (string line in lines.Take(60))
                {
                    if (IsIlgIgnoredLine(line)) continue;
                    var cols = SplitDelimitedLine(line, delim);
                    if (cols.Length < 3) continue;
                    if (!TryParseFrequencyKhz(cols[0], allowCommaDecimal, false, false, out _)) continue;

                    if (LooksLikeTimeWindow(cols[1]))
                        eibiVotes++;
                    else if (cols.Length >= 10 || LooksLikeTimeWindow(cols[2]))
                        ilgVotes++;
                }
                headerlessIsIlg = ilgVotes >= eibiVotes;
            }

            for (int r = startRow; r < lines.Count; r++)
            {
                if (IsIlgIgnoredLine(lines[r]))
                    continue;

                var cols = SplitDelimitedLine(lines[r], delim);
                if (cols.Length < 3) continue;

                // In ILGADATA.CSV, ';' is also used as a digital-signal symbol inside the 48-char GRAPHIC column.
                // Merge any extra columns inside GRAPHIC so all trailing columns remain aligned.
                if (hasHeader && delim == ';' && idxGraphic >= 0 && cols.Length > headerColCount)
                {
                    int extra = cols.Length - headerColCount;
                    var aligned = new string[headerColCount];
                    Array.Copy(cols, 0, aligned, 0, idxGraphic);
                    aligned[idxGraphic] = string.Join(";", cols, idxGraphic, extra + 1);
                    int tailLen = headerColCount - idxGraphic - 1;
                    if (tailLen > 0)
                        Array.Copy(cols, idxGraphic + extra + 1, aligned, idxGraphic + 1, tailLen);
                    cols = aligned;
                }

                if (hasHeader)
                {
                    string freqStr = GetFirstColAt(cols, idxFreqCols);
                    if (!TryParseFrequencyKhz(freqStr, allowCommaDecimal, freqHeaderIsHz, freqHeaderIsMhz, out double freq))
                        continue;

                    string station = GetFirstColAt(cols, idxStationCols);
                    if (station.StartsWith("##", StringComparison.Ordinal) || station.Contains("####"))
                        continue;

                    string timeStr = GetFirstColAt(cols, idxTimeCols);
                    if (string.IsNullOrEmpty(timeStr))
                    {
                        string start = GetFirstColAt(cols, idxStartCols);
                        string end = GetFirstColAt(cols, idxStopCols);
                        // Guard against 6-digit DDMMYY FDATE/TDATE columns named "Start"/"Stop"
                        if (!string.IsNullOrEmpty(start) && !string.IsNullOrEmpty(end) &&
                            start.Length <= 5 && end.Length <= 5)
                            timeStr = $"{start}-{end}";
                    }

                    string site = GetFirstColAt(cols, idxSiteCols);
                    string country = GetFirstColAt(cols, idxCountryCols);
                    string fullSite = (!string.IsNullOrEmpty(site) && !string.IsNullOrEmpty(country) && !site.Equals(country, StringComparison.OrdinalIgnoreCase))
                        ? $"{site} ({country})"
                        : (!string.IsNullOrEmpty(site) ? site : country);

                    string longi = GetFirstColAt(cols, idxLongiCols);
                    string lati = GetFirstColAt(cols, idxLatiCols);
                    double? tLat = TryParseIlgCoord(lati, isLongitude: false, out double parsedLat) ? parsedLat : null;
                    double? tLon = TryParseIlgCoord(longi, isLongitude: true, out double parsedLon) ? parsedLon : null;
                    if (!tLat.HasValue || !tLon.HasValue)
                    {
                        string gc = GetFirstColAt(cols, idxGcCols);
                        if (TryParseIlgGcOrPosition(gc, out double gcLat, out double gcLon))
                        {
                            tLat = gcLat;
                            tLon = gcLon;
                        }
                    }

                    string remark1 = GetFirstColAt(cols, idxRemark1Cols);
                    string remark2 = GetFirstColAt(cols, idxRemark2Cols);
                    string callSign = GetFirstColAt(cols, idxCallCols);
                    var remarkParts = new List<string>(3);
                    if (!string.IsNullOrEmpty(remark1)) remarkParts.Add(remark1);
                    if (!string.IsNullOrEmpty(remark2) && !remark2.Equals(remark1, StringComparison.OrdinalIgnoreCase)) remarkParts.Add(remark2);
                    if (!string.IsNullOrEmpty(callSign) && !callSign.Equals(station, StringComparison.OrdinalIgnoreCase))
                        remarkParts.Add($"Call: {callSign}");
                    string combinedRemarks = string.Join("  |  ", remarkParts);

                    string ciraf = GetFirstColAt(cols, idxCirafCols);

                    var (startMin, endMin) = ParseTimeRange(timeStr);
                    list.Add(new ScheduleEntry
                    {
                        FrequencyKhz = freq,
                        TimeWindow = string.IsNullOrEmpty(timeStr) ? "0000-2400" : timeStr,
                        StartMinutesUtc = startMin,
                        EndMinutesUtc = endMin,
                        Days = GetFirstColAt(cols, idxDaysCols),
                        IsEibiFormat = false,
                        StationName = station,
                        Language = GetFirstColAt(cols, idxLangCols),
                        PowerKw = GetFirstColAt(cols, idxPowerCols),
                        Azimuth = GetFirstColAt(cols, idxAziCols),
                        TargetLat = tLat,
                        TargetLon = tLon,
                        TargetArea = GetFirstColAt(cols, idxTargetCols),
                        TransmitterSite = fullSite,
                        CirafZones = ciraf,
                        Remarks = combinedRemarks
                    });
                }
                else if (headerlessIsIlg)
                {
                    // Official ILGRadio A/B/N positional CSV (no header row):
                    // 0:FREQ, 1:STATION, 2:UTC, 3:DAYS, 4:LANGUAGE, 5:GRAPHIC, 6:TARGET, 7:LOCATION,
                    // 9:POWER, 10:AZI, 12:REMARKS, 24:CIRAFZONES, 28:COUNTRY, 30:LONGI, 31:LATI,
                    // 32:POSITION, 33:NOTES, 36:CALL, 40:START, 41:STOP, 66:GC
                    if (!TryParseFrequencyKhz(cols[0], allowCommaDecimal, false, false, out double freq))
                        continue;

                    string station = cols.Length > 1 ? cols[1].Trim() : "";
                    if (station.Contains("#####")) continue;
                    if (string.IsNullOrEmpty(station) && cols.Length > 36)
                        station = cols[36].Trim();

                    string timeStr = cols.Length > 2 ? cols[2].Trim() : "";
                    if (string.IsNullOrEmpty(timeStr) && cols.Length > 41)
                    {
                        string st = cols[40].Trim();
                        string sp = cols[41].Trim();
                        if (!string.IsNullOrEmpty(st) && !string.IsNullOrEmpty(sp))
                            timeStr = $"{st}-{sp}";
                    }
                    if (string.IsNullOrEmpty(timeStr)) timeStr = "0000-2400";

                    string days = cols.Length > 3 ? cols[3].Trim() : "";
                    string lang = cols.Length > 4 ? cols[4].Trim() : "";
                    string target = cols.Length > 6 ? cols[6].Trim() : "";
                    string site = cols.Length > 7 ? cols[7].Trim() : "";
                    string power = cols.Length > 9 ? cols[9].Trim() : "";
                    string azi = cols.Length > 10 ? cols[10].Trim() : "";
                    string remark1 = cols.Length > 12 ? cols[12].Trim() : "";
                    string ciraf = cols.Length > 24 ? cols[24].Trim() : "";
                    string country = cols.Length > 28 ? cols[28].Trim() : "";
                    string longi = cols.Length > 30 ? cols[30].Trim() : "";
                    string lati = cols.Length > 31 ? cols[31].Trim() : "";
                    string position = cols.Length > 32 ? cols[32].Trim() : "";
                    string remark2 = cols.Length > 33 ? cols[33].Trim() : "";
                    string gc = cols.Length > 66 ? cols[66].Trim() : "";

                    string fullSite = (!string.IsNullOrEmpty(site) && !string.IsNullOrEmpty(country) && !site.Equals(country, StringComparison.OrdinalIgnoreCase))
                        ? $"{site} ({country})"
                        : (!string.IsNullOrEmpty(site) ? site : country);

                    double? tLat = TryParseIlgCoord(lati, isLongitude: false, out double parsedLat) ? parsedLat : null;
                    double? tLon = TryParseIlgCoord(longi, isLongitude: true, out double parsedLon) ? parsedLon : null;
                    if ((!tLat.HasValue || !tLon.HasValue) &&
                        (TryParseIlgGcOrPosition(gc, out double gcLat, out double gcLon) ||
                         TryParseIlgGcOrPosition(position, out gcLat, out gcLon)))
                    {
                        tLat = gcLat;
                        tLon = gcLon;
                    }

                    string combinedRemarks = (!string.IsNullOrEmpty(remark1) && !string.IsNullOrEmpty(remark2) && !remark1.Equals(remark2, StringComparison.OrdinalIgnoreCase))
                        ? $"{remark1}  |  {remark2}"
                        : (!string.IsNullOrEmpty(remark1) ? remark1 : remark2);

                    var (startMin, endMin) = ParseTimeRange(timeStr);
                    list.Add(new ScheduleEntry
                    {
                        FrequencyKhz = freq,
                        TimeWindow = timeStr,
                        StartMinutesUtc = startMin,
                        EndMinutesUtc = endMin,
                        Days = days,
                        IsEibiFormat = false,
                        StationName = station,
                        Language = lang,
                        PowerKw = power,
                        Azimuth = azi,
                        TargetLat = tLat,
                        TargetLon = tLon,
                        TargetArea = target,
                        TransmitterSite = fullSite,
                        CirafZones = ciraf,
                        Remarks = combinedRemarks
                    });
                }
                else
                {
                    if (TryParseFrequencyKhz(cols[0], allowCommaDecimal, false, false, out double freq))
                    {
                        string timeStr = cols.Length > 1 ? cols[1].Trim() : "0000-2400";
                        var (startMin, endMin) = ParseTimeRange(timeStr);

                        list.Add(new ScheduleEntry
                        {
                            FrequencyKhz = freq,
                            TimeWindow = timeStr,
                            StartMinutesUtc = startMin,
                            EndMinutesUtc = endMin,
                            Days = cols.Length > 2 ? cols[2].Trim() : "",
                            IsEibiFormat = true,
                            StationName = cols.Length > 4 ? cols[4].Trim() : (cols.Length > 2 ? cols[2].Trim() : ""),
                            Language = cols.Length > 5 ? cols[5].Trim() : "",
                            TargetArea = cols.Length > 6 ? cols[6].Trim() : "",
                            TransmitterSite = cols.Length > 7 ? cols[7].Trim() : ""
                        });
                    }
                }
            }
            return list;
        }

        // Official ILGRadio A/B/N fixed-width text format (67 fields, 502 characters per record, no column delimiters)
        private static List<ScheduleEntry> ParseIlgFixedWidthLines(List<string> rawLines)
        {
            var list = new List<ScheduleEntry>();
            int confirmedIlgShape = 0;

            foreach (string rawLine in rawLines)
            {
                if (IsIlgIgnoredLine(rawLine)) continue;
                if (rawLine.Length < 47) continue;

                string freqStr = SafeSlice(rawLine, 0, 8);
                if (!TryParseFrequencyKhz(freqStr, allowCommaDecimal: true, headerIsHz: false, headerIsMhz: false, out double freq))
                    continue;

                string station = SafeSlice(rawLine, 8, 30);
                if (station.StartsWith("##", StringComparison.Ordinal) || station.Contains("####"))
                    continue;

                string utc = SafeSlice(rawLine, 38, 9);
                string startFld = rawLine.Length >= 425 ? SafeSlice(rawLine, 420, 5) : "";
                string stopFld = rawLine.Length >= 430 ? SafeSlice(rawLine, 425, 5) : "";

                bool hasValidUtc = LooksLikeTimeWindow(utc);
                if (!hasValidUtc && !string.IsNullOrEmpty(startFld) && !string.IsNullOrEmpty(stopFld))
                {
                    utc = $"{startFld}-{stopFld}";
                    hasValidUtc = LooksLikeTimeWindow(utc);
                }

                if (hasValidUtc)
                    confirmedIlgShape++;

                // Require either a valid UTC time window at offset 38 or full-length A/B record with station text
                if (!hasValidUtc && (rawLine.Length < 120 || string.IsNullOrWhiteSpace(station)))
                    continue;

                string days = SafeSlice(rawLine, 47, 7);
                string lang = SafeSlice(rawLine, 54, 20);
                string target = SafeSlice(rawLine, 122, 8);
                string location = SafeSlice(rawLine, 130, 26);
                string power = SafeSlice(rawLine, 159, 8);
                string azi = SafeSlice(rawLine, 167, 3);
                string remark1 = SafeSlice(rawLine, 180, 16);
                string mod = SafeSlice(rawLine, 196, 3);
                string ciraf = SafeSlice(rawLine, 223, 30);
                string stnShort = SafeSlice(rawLine, 253, 5);
                string adm = SafeSlice(rawLine, 261, 3);
                string country = SafeSlice(rawLine, 264, 18);
                string longi = SafeSlice(rawLine, 284, 6);
                string lati = SafeSlice(rawLine, 290, 5);
                string position = SafeSlice(rawLine, 295, 20);
                string remark2 = SafeSlice(rawLine, 315, 30);
                string call = SafeSlice(rawLine, 350, 50);
                string gc = SafeSlice(rawLine, 478, 24);

                if (string.IsNullOrEmpty(station))
                    station = !string.IsNullOrEmpty(call) ? call : stnShort;

                string siteCountry = !string.IsNullOrEmpty(country) ? country : adm;
                string fullSite = (!string.IsNullOrEmpty(location) && !string.IsNullOrEmpty(siteCountry) && !location.Equals(siteCountry, StringComparison.OrdinalIgnoreCase))
                    ? $"{location} ({siteCountry})"
                    : (!string.IsNullOrEmpty(location) ? location : siteCountry);

                double? tLat = TryParseIlgCoord(lati, isLongitude: false, out double parsedLat) ? parsedLat : null;
                double? tLon = TryParseIlgCoord(longi, isLongitude: true, out double parsedLon) ? parsedLon : null;
                if ((!tLat.HasValue || !tLon.HasValue) &&
                    (TryParseIlgGcOrPosition(gc, out double gcLat, out double gcLon) ||
                     TryParseIlgGcOrPosition(position, out gcLat, out gcLon)))
                {
                    tLat = gcLat;
                    tLon = gcLon;
                }

                var remarkParts = new List<string>(3);
                if (!string.IsNullOrEmpty(remark1)) remarkParts.Add(remark1);
                if (!string.IsNullOrEmpty(remark2) && !remark2.Equals(remark1, StringComparison.OrdinalIgnoreCase)) remarkParts.Add(remark2);
                if (!string.IsNullOrEmpty(call) && !call.Equals(station, StringComparison.OrdinalIgnoreCase))
                    remarkParts.Add($"Call: {call}");
                string combinedRemarks = string.Join("  |  ", remarkParts);
                if (!string.IsNullOrEmpty(mod) && string.IsNullOrEmpty(combinedRemarks))
                    combinedRemarks = mod;

                string timeStr = string.IsNullOrEmpty(utc) ? "0000-2400" : utc;
                var (startMin, endMin) = ParseTimeRange(timeStr);

                list.Add(new ScheduleEntry
                {
                    FrequencyKhz = freq,
                    TimeWindow = timeStr,
                    StartMinutesUtc = startMin,
                    EndMinutesUtc = endMin,
                    Days = days,
                    IsEibiFormat = false,
                    StationName = station,
                    Language = lang,
                    PowerKw = power,
                    Azimuth = azi,
                    TargetLat = tLat,
                    TargetLon = tLon,
                    TargetArea = target,
                    TransmitterSite = fullSite,
                    CirafZones = ciraf,
                    Remarks = combinedRemarks
                });
            }

            return confirmedIlgShape > 0 ? list : new List<ScheduleEntry>();
        }

        // Official ILGRadio / WinRadio / Perseus HFCC fixed-width text format (125 chars per record)
        private static List<ScheduleEntry> ParseHfccFixedWidthLines(List<string> rawLines)
        {
            var list = new List<ScheduleEntry>();
            foreach (string rawLine in rawLines)
            {
                if (IsIlgIgnoredLine(rawLine)) continue;
                if (rawLine.Length < 80) continue;

                string freqStr = SafeSlice(rawLine, 0, 5);
                string startStr = SafeSlice(rawLine, 6, 4);
                string stopStr = SafeSlice(rawLine, 11, 4);

                if (startStr.Length != 4 || stopStr.Length != 4 || !startStr.All(char.IsDigit) || !stopStr.All(char.IsDigit))
                    continue;
                if (!TryParseFrequencyKhz(freqStr, allowCommaDecimal: true, headerIsHz: false, headerIsMhz: false, out double freq))
                    continue;

                string ciraf = SafeSlice(rawLine, 16, 30);
                string loc = SafeSlice(rawLine, 47, 3);
                string power = SafeSlice(rawLine, 51, 4);
                string azi = SafeSlice(rawLine, 56, 7);
                string days = SafeSlice(rawLine, 72, 7);
                string mode = SafeSlice(rawLine, 94, 1);
                string lang = SafeSlice(rawLine, 102, 10);
                string itu = SafeSlice(rawLine, 113, 3);
                string brc = SafeSlice(rawLine, 117, 3);

                string timeStr = $"{startStr}-{stopStr}";
                var (startMin, endMin) = ParseTimeRange(timeStr);

                string station = !string.IsNullOrEmpty(brc) ? brc : (!string.IsNullOrEmpty(itu) ? itu : "HFCC Station");
                string fullSite = (!string.IsNullOrEmpty(loc) && !string.IsNullOrEmpty(itu)) ? $"{loc} ({itu})" : (!string.IsNullOrEmpty(loc) ? loc : itu);

                list.Add(new ScheduleEntry
                {
                    FrequencyKhz = freq,
                    TimeWindow = timeStr,
                    StartMinutesUtc = startMin,
                    EndMinutesUtc = endMin,
                    Days = days,
                    IsEibiFormat = false,
                    StationName = station,
                    Language = lang,
                    PowerKw = power,
                    Azimuth = azi,
                    TargetArea = ciraf,
                    TransmitterSite = fullSite,
                    CirafZones = ciraf,
                    Remarks = string.IsNullOrEmpty(mode) ? "HFCC" : $"HFCC  |  Mode: {mode}"
                });
            }
            return list;
        }

        // Generic fixed-width / space-aligned text fallback (legacy ILGRadio S/T, HRD W/X, custom space-padded lists)
        private static List<ScheduleEntry> ParseGenericFixedWidthLines(List<string> rawLines)
        {
            var list = new List<ScheduleEntry>();
            var freqStationTimeRegex = new Regex(@"^\s*(\d+(?:[.,]\d+)?)\s+(.+?)\s+(\d{2}:?\d{2}[-:=]\d{2}:?\d{2})(?:\s+(.*))?$");
            var freqTimeRestRegex = new Regex(@"^\s*(\d+(?:[.,]\d+)?)\s+(\d{2}:?\d{2}[-:=]\d{2}:?\d{2})\s+(.*)$");

            foreach (string rawLine in rawLines)
            {
                if (IsIlgIgnoredLine(rawLine)) continue;

                Match m1 = freqTimeRestRegex.Match(rawLine);
                if (m1.Success && TryParseFrequencyKhz(m1.Groups[1].Value, allowCommaDecimal: true, false, false, out double freq1))
                {
                    string timeStr = m1.Groups[2].Value.Trim();
                    string rest = m1.Groups[3].Value.Trim();
                    var parts = Regex.Split(rest, @"\s{2,}");
                    string days = "";
                    string station = rest;
                    string lang = "";
                    string site = "";

                    var firstTokens = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                    if (firstTokens.Length == 2 && Regex.IsMatch(firstTokens[0], @"^[1-7.]{1,7}$"))
                    {
                        days = firstTokens[0];
                        rest = firstTokens[1].Trim();
                        parts = Regex.Split(rest, @"\s{2,}");
                    }
                    if (parts.Length >= 1) station = parts[0].Trim();
                    if (parts.Length >= 2) lang = parts[1].Trim();
                    if (parts.Length >= 3) site = parts[2].Trim();

                    var (startMin, endMin) = ParseTimeRange(timeStr);
                    list.Add(new ScheduleEntry
                    {
                        FrequencyKhz = freq1,
                        TimeWindow = timeStr,
                        StartMinutesUtc = startMin,
                        EndMinutesUtc = endMin,
                        Days = days,
                        IsEibiFormat = false,
                        StationName = station,
                        Language = lang,
                        TransmitterSite = site
                    });
                    continue;
                }

                Match m2 = freqStationTimeRegex.Match(rawLine);
                if (m2.Success && TryParseFrequencyKhz(m2.Groups[1].Value, allowCommaDecimal: true, false, false, out double freq2))
                {
                    string station = m2.Groups[2].Value.Trim();
                    string timeStr = m2.Groups[3].Value.Trim();
                    string tail = m2.Groups[4].Success ? m2.Groups[4].Value.Trim() : "";

                    string days = "";
                    string lang = "";
                    string site = "";
                    if (!string.IsNullOrEmpty(tail))
                    {
                        var tailTokens = tail.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                        if (tailTokens.Length >= 1 && Regex.IsMatch(tailTokens[0], @"^[1-7.]{1,7}$"))
                        {
                            days = tailTokens[0];
                            tail = tailTokens.Length > 1 ? tailTokens[1].Trim() : "";
                        }
                        var tailCols = Regex.Split(tail, @"\s{2,}");
                        if (tailCols.Length >= 1) lang = tailCols[0].Trim();
                        if (tailCols.Length >= 2) site = tailCols[1].Trim();
                    }

                    var (startMin, endMin) = ParseTimeRange(timeStr);
                    list.Add(new ScheduleEntry
                    {
                        FrequencyKhz = freq2,
                        TimeWindow = timeStr,
                        StartMinutesUtc = startMin,
                        EndMinutesUtc = endMin,
                        Days = days,
                        IsEibiFormat = false,
                        StationName = station,
                        Language = lang,
                        TransmitterSite = site
                    });
                }
            }

            return list;
        }

        private static string FindMatchingHeaderKey(Dictionary<string, int> map, Dictionary<string, int> compactMap, params string[] names)
        {
            foreach (var name in names)
            {
                if (map.ContainsKey(name)) return name;
                string compact = Regex.Replace(name.ToUpperInvariant(), @"[^A-Z0-9]", "");
                if (compactMap.ContainsKey(compact)) return compact;
            }
            return "";
        }

        private static int[] ResolveColIndices(Dictionary<string, int> map, Dictionary<string, int> compactMap, params string[] names)
        {
            var indices = new List<int>(names.Length);
            foreach (var name in names)
            {
                if (map.TryGetValue(name, out int idx))
                {
                    if (!indices.Contains(idx)) indices.Add(idx);
                    continue;
                }

                string compact = Regex.Replace(name.ToUpperInvariant(), @"[^A-Z0-9]", "");
                if (compactMap.TryGetValue(compact, out int cIdx) && !indices.Contains(cIdx))
                    indices.Add(cIdx);
            }
            return indices.ToArray();
        }

        private static string GetFirstColAt(string[] cols, int[] indices)
        {
            for (int i = 0; i < indices.Length; i++)
            {
                int idx = indices[i];
                if (idx >= 0 && idx < cols.Length)
                {
                    string val = cols[idx].Trim();
                    if (val.Length > 0)
                        return val;
                }
            }
            return "";
        }

        private static string[] SplitDelimitedLine(string line, char delim)
        {
            var result = new List<string>(32);
            var current = new StringBuilder();
            bool inQuotes = false;
            bool atFieldStart = true;

            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else if (i + 1 >= line.Length || line[i + 1] == delim || char.IsWhiteSpace(line[i + 1]))
                        {
                            inQuotes = false;
                        }
                        else
                        {
                            current.Append('"');
                        }
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
                else if (ch == '"' && atFieldStart)
                {
                    inQuotes = true;
                    atFieldStart = false;
                }
                else if (ch == delim)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    atFieldStart = true;
                }
                else
                {
                    if (atFieldStart && !char.IsWhiteSpace(ch))
                        atFieldStart = false;
                    current.Append(ch);
                }
            }
            result.Add(current.ToString());
            return result.ToArray();
        }

        public static List<ScheduleEntry> ParseDbfFile(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return ParseDbfStream(fs);
        }

        public static List<ScheduleEntry> ParseDbfStream(Stream fs)
        {
            var list = new List<ScheduleEntry>();
            if (fs.Length < 32) return list;

            using var br = new BinaryReader(fs, Encoding.Latin1, leaveOpen: true);

            byte version = br.ReadByte();
            br.ReadBytes(3);
            uint recordCount = br.ReadUInt32();
            ushort headerLength = br.ReadUInt16();
            ushort recordLength = br.ReadUInt16();
            br.ReadBytes(20);

            if (headerLength < 33 || recordLength < 2 || headerLength > fs.Length)
                return list;

            var fields = new List<(string Name, char Type, int Length)>();
            while (fs.Position < headerLength - 1)
            {
                byte firstByte = br.ReadByte();
                if (firstByte == 0x0D) break;

                byte[] nameBytes = new byte[11];
                nameBytes[0] = firstByte;
                if (br.Read(nameBytes, 1, 10) < 10) break;

                // dBase field names are NUL-terminated; bytes after the first 0x00 may contain uninitialized garbage
                int nulIdx = Array.IndexOf(nameBytes, (byte)0);
                int nameLen = nulIdx >= 0 ? nulIdx : nameBytes.Length;
                string fieldName = Encoding.ASCII.GetString(nameBytes, 0, nameLen).Trim().ToUpperInvariant();

                char fieldType = (char)br.ReadByte();
                br.ReadBytes(4);
                byte fieldLen = br.ReadByte();
                br.ReadBytes(15);

                if (fieldLen > 0)
                    fields.Add((fieldName, fieldType, fieldLen));
            }

            if (fields.Count == 0) return list;

            fs.Seek(headerLength, SeekOrigin.Begin);
            if (recordCount == 0 && fs.Length > headerLength)
                recordCount = (uint)((fs.Length - headerLength) / recordLength);

            for (uint i = 0; i < recordCount; i++)
            {
                if (fs.Position + recordLength > fs.Length) break;
                byte deleteFlag = br.ReadByte();
                if (deleteFlag == 0x1A) break; // dBase EOF marker
                byte[] recordBytes = br.ReadBytes(recordLength - 1);
                if (deleteFlag == 0x2A) continue; // deleted record

                int offset = 0;
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in fields)
                {
                    if (offset + f.Length <= recordBytes.Length)
                    {
                        string val;
                        if ((f.Type == 'B' || f.Type == 'O') && f.Length == 8)
                            val = BitConverter.ToDouble(recordBytes, offset).ToString(CultureInfo.InvariantCulture);
                        else if (f.Type == 'I' && f.Length == 4)
                            val = BitConverter.ToInt32(recordBytes, offset).ToString(CultureInfo.InvariantCulture);
                        else
                            val = Encoding.Latin1.GetString(recordBytes, offset, f.Length).Trim();

                        row[f.Name] = val;
                    }
                    offset += f.Length;
                }

                string freqStr = GetFirstMatch(row, "FREQKHZ", "FREQUENCY", "FREQ", "KHZ", "QRG", "FRQ", "CFFREQ");
                if (!TryParseFrequencyKhz(freqStr, allowCommaDecimal: true, headerIsHz: false, headerIsMhz: false, out double freq))
                    continue;

                string station = GetFirstMatch(row, "STATION", "BROADCASTER", "NAME", "CALL", "STN", "BRC");
                string graphic = GetFirstMatch(row, "GRAPHIC");
                if (station.StartsWith("##", StringComparison.Ordinal) || station.Contains("####") ||
                    graphic.Contains("00##########06", StringComparison.Ordinal) ||
                    station.Contains("Copyright by ILG", StringComparison.OrdinalIgnoreCase))
                    continue;

                string timeStr = GetFirstMatch(row, "TIMES:UTC", "UTC", "TIME", "HOURS", "TIMEUTC");
                if (string.IsNullOrEmpty(timeStr))
                {
                    string start = GetFirstMatch(row, "START", "TIMEON", "FROM");
                    string end = GetFirstMatch(row, "STOP", "END", "TIMEOFF", "TO");
                    if (!string.IsNullOrEmpty(start) && !string.IsNullOrEmpty(end))
                        timeStr = $"{start}-{end}";
                }

                string site = GetFirstMatch(row, "LOCATION", "SITE", "QTH", "LOC");
                string country = GetFirstMatch(row, "COUNTRY", "ADM", "ITU");
                string fullSite = (!string.IsNullOrEmpty(site) && !string.IsNullOrEmpty(country) && !site.Equals(country, StringComparison.OrdinalIgnoreCase))
                    ? $"{site} ({country})"
                    : (!string.IsNullOrEmpty(site) ? site : country);

                string longi = GetFirstMatch(row, "LONGI", "LON", "LONGITUDE");
                string lati = GetFirstMatch(row, "LATI", "LAT", "LATITUDE");
                double? tLat = TryParseIlgCoord(lati, isLongitude: false, out double parsedLat) ? parsedLat : null;
                double? tLon = TryParseIlgCoord(longi, isLongitude: true, out double parsedLon) ? parsedLon : null;
                if ((!tLat.HasValue || !tLon.HasValue) &&
                    (TryParseIlgGcOrPosition(GetFirstMatch(row, "GC"), out double gcLat, out double gcLon) ||
                     TryParseIlgGcOrPosition(GetFirstMatch(row, "POSITION"), out gcLat, out gcLon)))
                {
                    tLat = gcLat;
                    tLon = gcLon;
                }

                string remark1 = GetFirstMatch(row, "REMARKS", "COMMENT");
                string remark2 = GetFirstMatch(row, "NOTES", "INFO", "MODTYPE", "MOD");
                string combinedRemarks = (!string.IsNullOrEmpty(remark1) && !string.IsNullOrEmpty(remark2) && !remark1.Equals(remark2, StringComparison.OrdinalIgnoreCase))
                    ? $"{remark1}  |  {remark2}"
                    : (!string.IsNullOrEmpty(remark1) ? remark1 : remark2);

                string resolvedTime = string.IsNullOrEmpty(timeStr) ? "0000-2400" : timeStr;
                var (startMin, endMin) = ParseTimeRange(resolvedTime);

                list.Add(new ScheduleEntry
                {
                    FrequencyKhz = freq,
                    TimeWindow = resolvedTime,
                    StartMinutesUtc = startMin,
                    EndMinutesUtc = endMin,
                    Days = GetFirstMatch(row, "1=SUN", "DAYS", "DAY"),
                    IsEibiFormat = false,
                    StationName = station,
                    Language = GetFirstMatch(row, "LANGUAGE", "LANG", "LNG"),
                    PowerKw = GetFirstMatch(row, "POWERKW", "POWER", "KW", "PWR"),
                    Azimuth = GetFirstMatch(row, "AZI", "AZIMUTH", "BEARING"),
                    TargetLat = tLat,
                    TargetLon = tLon,
                    TargetArea = GetFirstMatch(row, "TARGET", "AREA", "ITU", "ADM"),
                    TransmitterSite = fullSite,
                    CirafZones = GetFirstMatch(row, "CIRAFZONES", "CIRAF"),
                    Remarks = combinedRemarks
                });
            }

            return list;
        }

        private static string GetFirstMatch(Dictionary<string, string> row, params string[] keys)
        {
            foreach (var k in keys)
                if (row.TryGetValue(k, out var val) && !string.IsNullOrWhiteSpace(val))
                    return val;
            return "";
        }

        private static (int StartMin, int EndMin) ParseTimeRange(string timeStr)
        {
            if (string.IsNullOrWhiteSpace(timeStr))
                return (0, 1440);

            string t = timeStr.Trim();
            if (t.Length == 9 &&
                char.IsDigit(t[0]) && char.IsDigit(t[1]) && char.IsDigit(t[2]) && char.IsDigit(t[3]) &&
                (t[4] == '-' || t[4] == ':' || t[4] == '=') &&
                char.IsDigit(t[5]) && char.IsDigit(t[6]) && char.IsDigit(t[7]) && char.IsDigit(t[8]))
            {
                int sh = (t[0] - '0') * 10 + (t[1] - '0');
                int sm = (t[2] - '0') * 10 + (t[3] - '0');
                int eh = (t[5] - '0') * 10 + (t[6] - '0');
                int em = (t[7] - '0') * 10 + (t[8] - '0');
                if (sh <= 24 && sm <= 59 && eh <= 24 && em <= 59)
                    return (sh * 60 + sm, eh * 60 + em);
            }

            var m = Regex.Match(t, @"(\d{2}):?(\d{2})\s*[-:=–—\s]\s*(\d{2}):?(\d{2})");
            if (m.Success)
            {
                int sh = int.Parse(m.Groups[1].Value);
                int sm = int.Parse(m.Groups[2].Value);
                int eh = int.Parse(m.Groups[3].Value);
                int em = int.Parse(m.Groups[4].Value);
                if (sh <= 24 && sm <= 59 && eh <= 24 && em <= 59)
                    return (sh * 60 + sm, eh * 60 + em);
            }
            return (0, 1440);
        }
    }
}
