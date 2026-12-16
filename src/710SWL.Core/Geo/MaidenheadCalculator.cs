using System;
using System.Collections.Generic;
using Swl710.Core.Models;

namespace Swl710.Core.Geo
{
    public static class MaidenheadCalculator
    {
        public static bool TryParseMaidenhead(string? input, out double latDeg, out double lonDeg, out string normalized)
        {
            latDeg = 0;
            lonDeg = 0;
            normalized = "";

            if (string.IsNullOrWhiteSpace(input)) return false;
            string s = input.Trim();

            if (s.Length != 4 && s.Length != 6 && s.Length != 8)
                return false;

            char f1 = char.ToUpperInvariant(s[0]);
            char f2 = char.ToUpperInvariant(s[1]);
            if (f1 < 'A' || f1 > 'R' || f2 < 'A' || f2 > 'R') return false;

            if (!char.IsDigit(s[2]) || !char.IsDigit(s[3])) return false;
            int sq1 = s[2] - '0';
            int sq2 = s[3] - '0';

            double lon = -180.0 + (f1 - 'A') * 20.0 + sq1 * 2.0;
            double lat = -90.0 + (f2 - 'A') * 10.0 + sq2 * 1.0;
            double lonSize = 2.0;
            double latSize = 1.0;

            string normSb = $"{f1}{f2}{sq1}{sq2}";

            if (s.Length >= 6)
            {
                char sub1 = char.ToLowerInvariant(s[4]);
                char sub2 = char.ToLowerInvariant(s[5]);
                if (sub1 < 'a' || sub1 > 'x' || sub2 < 'a' || sub2 > 'x') return false;

                lonSize = 2.0 / 24.0;
                latSize = 1.0 / 24.0;
                lon += (sub1 - 'a') * lonSize;
                lat += (sub2 - 'a') * latSize;
                normSb += $"{sub1}{sub2}";
            }

            if (s.Length == 8)
            {
                if (!char.IsDigit(s[6]) || !char.IsDigit(s[7])) return false;
                int ext1 = s[6] - '0';
                int ext2 = s[7] - '0';

                lonSize /= 10.0;
                latSize /= 10.0;
                lon += ext1 * lonSize;
                lat += ext2 * latSize;
                normSb += $"{ext1}{ext2}";
            }

            lonDeg = lon + lonSize / 2.0;
            latDeg = lat + latSize / 2.0;
            normalized = normSb;
            return true;
        }

        public static (string DistanceStr, string BearingStr) ComputePath(
            double homeLat,
            double homeLon,
            double targetLat,
            double targetLon)
        {
            const double earthRadiusMiles = 3958.7613;
            double lat1 = homeLat * Math.PI / 180.0;
            double lon1 = homeLon * Math.PI / 180.0;
            double lat2 = targetLat * Math.PI / 180.0;
            double lon2 = targetLon * Math.PI / 180.0;

            double dLat = lat2 - lat1;
            double dLon = lon2 - lon1;

            double a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0) +
                       Math.Cos(lat1) * Math.Cos(lat2) *
                       Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);
            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
            double miles = earthRadiusMiles * c;

            double y = Math.Sin(dLon) * Math.Cos(lat2);
            double x = Math.Cos(lat1) * Math.Sin(lat2) -
                       Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
            double bearingRad = Math.Atan2(y, x);
            double bearingDeg = (bearingRad * 180.0 / Math.PI + 360.0) % 360.0;

            return ($"{miles:N0}", $"{(int)Math.Round(bearingDeg) % 360:D3}°");
        }

        public static void RecalculateAllPaths(IEnumerable<ScheduleEntry> entries, double homeLatDeg, double homeLonDeg)
        {
            foreach (var entry in entries)
            {
                if (entry.TargetLat.HasValue && entry.TargetLon.HasValue)
                {
                    var (distStr, beamStr) = ComputePath(homeLatDeg, homeLonDeg, entry.TargetLat.Value, entry.TargetLon.Value);
                    entry.DistanceDisplay = distStr;
                    entry.BearingDisplay = beamStr;
                }
            }
        }
    }
}
