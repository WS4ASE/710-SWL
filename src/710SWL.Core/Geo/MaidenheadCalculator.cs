namespace FT710Monitor.Core.Geo
{
    public static class MaidenheadCalculator
    {
        public static bool TryParseMaidenhead(string? grid, out double lat, out double lon, out string normalized)
        {
            lat = 0;
            lon = 0;
            normalized = "";

            string g = (grid ?? "").Trim();
            if (g.Length < 4) return false;

            char c0 = char.ToUpperInvariant(g[0]);
            char c1 = char.ToUpperInvariant(g[1]);
            char c2 = g[2];
            char c3 = g[3];

            if (c0 < 'A' || c0 > 'R' || c1 < 'A' || c1 > 'R' || !char.IsDigit(c2) || !char.IsDigit(c3))
                return false;

            double calcLon = -180.0 + (c0 - 'A') * 20.0 + (c2 - '0') * 2.0;
            double calcLat = -90.0 + (c1 - 'A') * 10.0 + (c3 - '0') * 1.0;

            if (g.Length >= 6 &&
                char.ToLowerInvariant(g[4]) is >= 'a' and <= 'x' &&
                char.ToLowerInvariant(g[5]) is >= 'a' and <= 'x')
            {
                char c4 = char.ToLowerInvariant(g[4]);
                char c5 = char.ToLowerInvariant(g[5]);
                calcLon += (c4 - 'a') * (2.0 / 24.0) + (1.0 / 24.0);
                calcLat += (c5 - 'a') * (1.0 / 24.0) + (0.5 / 24.0);
                normalized = $"{c0}{c1}{c2}{c3}{c4}{c5}";
            }
            else
            {
                calcLon += 1.0;
                calcLat += 0.5;
                normalized = $"{c0}{c1}{c2}{c3}";
            }

            lat = calcLat;
            lon = calcLon;
            return true;
        }

        public static double CalculateDistanceMiles(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
        {
            const double earthRadiusMiles = 3958.7613;
            double dLat = DegreesToRadians(lat2Deg - lat1Deg);
            double dLon = DegreesToRadians(lon2Deg - lon1Deg);
            double rLat1 = DegreesToRadians(lat1Deg);
            double rLat2 = DegreesToRadians(lat2Deg);

            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(rLat1) * Math.Cos(rLat2) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadiusMiles * c;
        }

        public static double CalculateBearingDeg(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
        {
            double rLat1 = DegreesToRadians(lat1Deg);
            double rLat2 = DegreesToRadians(lat2Deg);
            double dLon = DegreesToRadians(lon2Deg - lon1Deg);

            double y = Math.Sin(dLon) * Math.Cos(rLat2);
            double x = Math.Cos(rLat1) * Math.Sin(rLat2) -
                       Math.Sin(rLat1) * Math.Cos(rLat2) * Math.Cos(dLon);
            double brng = Math.Atan2(y, x) * (180.0 / Math.PI);
            return (brng + 360.0) % 360.0;
        }

        private static double DegreesToRadians(double deg) => deg * (Math.PI / 180.0);
    }
}
