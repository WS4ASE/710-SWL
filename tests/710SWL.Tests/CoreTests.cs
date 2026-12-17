using FT710Monitor.Core.Geo;
using FT710Monitor.Core.Models;
using FT710Monitor.Core.Radio;
using Xunit;

namespace FT710Monitor.Tests
{
    public class CoreTests
    {
        [Theory]
        [InlineData(1_840_000, "LSB")]
        [InlineData(3_850_000, "LSB")]
        [InlineData(5_357_000, "USB")]
        [InlineData(7_200_000, "LSB")]
        [InlineData(10_136_000, "USB")]
        [InlineData(14_074_000, "USB")]
        [InlineData(21_300_000, "USB")]
        [InlineData(28_400_000, "USB")]
        [InlineData(50_313_000, "USB")]
        [InlineData(9_420_000, "AM")]
        [InlineData(15_770_000, "AM")]
        [InlineData(1_000_000, "AM")]
        public void GetDefaultModeForFrequency_ReturnsExpectedMode(long freqHz, string expectedMode)
        {
            Assert.Equal(expectedMode, Ft710Protocol.GetDefaultModeForFrequency(freqHz));
        }

        [Theory]
        [InlineData("NA", "North America")]
        [InlineData("cAS", "Central Asia")]
        [InlineData("nwME", "Northwest Middle East")]
        [InlineData("seEUse", "Southeast Europe")]
        [InlineData("nEU/neAT", "Northern Europe / Northeast Atlantic")]
        [InlineData("c/seAS", "Central / Southeast Asia")]
        [InlineData("(CHNe  )", "China (East)")]
        [InlineData("(S ne)", "Sweden (Northeast)")]
        [InlineData("(ISL )", "Iceland")]
        [InlineData("(E  se)", "Spain (Southeast)")]
        public void FormatTargetArea_DecodesCodesToReadableNames(string code, string expected)
        {
            Assert.Equal(expected, ScheduleEntry.FormatTargetArea(code));
        }

        [Theory]
        [InlineData("DATA:DATA", "Data")]
        [InlineData("DATA:MORSE BEACON", "Beacon")]
        [InlineData("DATA:TELEX", "Telex")]
        [InlineData("DATA:VOICE English", "Voice (English)")]
        [InlineData("English", "English")]
        public void LanguageDisplay_FormatsCleanly(string raw, string expected)
        {
            var entry = new ScheduleEntry { Language = raw };
            Assert.Equal(expected, entry.LanguageDisplay);
        }

        [Fact]
        public void MaidenheadCalculator_ParsesAndComputesDistance()
        {
            Assert.True(MaidenheadCalculator.TryParseMaidenhead("fm18", out double lat, out double lon, out string norm));
            Assert.Equal("FM18", norm);
            Assert.InRange(lat, 38.0, 39.0);
            Assert.InRange(lon, -78.0, -76.0);

            double dist = MaidenheadCalculator.CalculateDistanceMiles(lat, lon, 51.5074, -0.1278);
            Assert.InRange(dist, 3600, 3800);
        }

        [Theory]
        [InlineData("0.200", ".2 Kw")]
        [InlineData("0.050", ".05 Kw")]
        [InlineData("100.000", "100 Kw")]
        [InlineData("1.500", "1.5 Kw")]
        [InlineData("0", "")]
        [InlineData("", "")]
        public void FormatPowerKw_FormatsWithoutLeadingOrTrailingZeros(string raw, string expected)
        {
            Assert.Equal(expected, ScheduleEntry.FormatPowerKw(raw));
        }

        [Theory]
        [InlineData("DATA", "WWV", "", "Time Signal")]
        [InlineData("DATA:DATA", "NDB", "Beacon", "Beacon")]
        [InlineData("DATA:RTTY", "", "", "RTTY")]
        [InlineData("-D", "DWD", "WEFAX", "Fax")]
        public void LanguageDisplay_DetectsSubtypeFromStationOrRemarks(string lang, string station, string remarks, string expected)
        {
            var entry = new ScheduleEntry { Language = lang, StationName = station, Remarks = remarks };
            Assert.Equal(expected, entry.LanguageDisplay);
        }

        [Theory]
        [InlineData("v2.0.0-alpha.9", "v2.0.0-alpha.8", 1)]
        [InlineData("v2.0.0-alpha.10", "v2.0.0-alpha.9", 1)]
        [InlineData("v2.0.0", "v2.0.0-alpha.9", 1)]
        [InlineData("v2.0.0-alpha.8", "v2.0.0-alpha.8", 0)]
        [InlineData("v2.0.0-alpha.8", "v2.0.0-alpha.9", -1)]
        public void AppUpdater_CompareSemVer_OrdersPrereleasesAndStableCorrectly(string a, string b, int expectedSign)
        {
            int cmp = FT710Monitor.Core.Updates.AppUpdater.CompareSemVer(a, b);
            Assert.Equal(expectedSign, Math.Sign(cmp));
        }
    }
}
