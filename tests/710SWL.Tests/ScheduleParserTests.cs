using System.Text;
using FT710Monitor.Core.Models;
using FT710Monitor.Core.Platform;
using FT710Monitor.Core.Schedules;
using Xunit;

namespace FT710Monitor.Tests
{
    public class ScheduleParserTests
    {
        [Fact]
        public void ParseScheduleStream_EibiFiltersBelow30Khz()
        {
            string eibi = string.Join("\n", new[]
            {
                "BC B26 - The comprehensive shortwave broadcasting schedule",
                "               http://www.eibispace.de/",
                "kHz           Time(UTC) Days  ITU Station                  Lang Target   Remarks",
                "================================================================================",
                "16.3          0000-2400       IND VTX1 Indian Navy             SAs         v",
                "9420          1200-1400 12345 G   BBC World Service        EN   NAm      /G-w"
            });

            using var ms = new MemoryStream(Encoding.Latin1.GetBytes(eibi));
            var entries = ScheduleParser.ParseScheduleStream(ms, "freq-b26.txt");

            var entry = Assert.Single(entries);
            Assert.Equal(9420.0, entry.FrequencyKhz);
            Assert.Equal("BBC World Service", entry.StationName);
            Assert.Equal("North America", entry.TargetDisplay);
        }

        [Fact]
        public void ParseScheduleStream_IlgCsvFiltersBelow30KhzAndParsesCoords()
        {
            string csv = string.Join("\n", new[]
            {
                "FREQkhz;##Dec.14th 2026###############;TIMES:UTC;1=Sun  ;LANGUAGE          ;TARGET  ;LOCATION OF TRANSMITTER  ;POWERkw;LONGI ;LATI ",
                "18.10;Russian Navy;0000-2400;1234567;DATA:DATA;EU;Kaliningrad;100;02030E;5442N",
                "15770.0;WRMI Radio Miami;1100-1500;1234567;English;cAS;Okeechobee;100;08056W;2727N"
            });

            using var ms = new MemoryStream(Encoding.Latin1.GetBytes(csv));
            var entries = ScheduleParser.ParseScheduleStream(ms, "ILGADATA.CSV");

            var entry = Assert.Single(entries);
            Assert.Equal(15770.0, entry.FrequencyKhz);
            Assert.Equal("WRMI Radio Miami", entry.StationName);
            Assert.Equal("Central Asia", entry.TargetDisplay);
            Assert.NotNull(entry.TargetLat);
            Assert.NotNull(entry.TargetLon);
        }

        [Fact]
        public void IsEntryOnAirAt_HandlesOvernightUtcRanges()
        {
            var entry = new ScheduleEntry
            {
                StartMinutesUtc = 23 * 60,
                EndMinutesUtc = 2 * 60,
                Days = "1234567",
                IsEibiFormat = true
            };

            Assert.True(ScheduleParser.IsEntryOnAirAt(entry, DayOfWeek.Wednesday, 23 * 60 + 30));
            Assert.True(ScheduleParser.IsEntryOnAirAt(entry, DayOfWeek.Thursday, 1 * 60 + 15));
            Assert.False(ScheduleParser.IsEntryOnAirAt(entry, DayOfWeek.Thursday, 12 * 60));
        }

        [Fact]
        public void PlatformServices_ProtectAndUnprotectRoundTrips()
        {
            var svc = new DefaultPlatformServices();
            string secret = "my-ilg-password-123!";
            string encrypted = svc.ProtectSecret(secret);

            Assert.NotEqual(secret, encrypted);
            Assert.Equal(secret, svc.UnprotectSecret(encrypted));
            Assert.False(string.IsNullOrWhiteSpace(svc.ConfigDirectory));
            Assert.False(string.IsNullOrWhiteSpace(svc.CacheDirectory));
        }
    }
}
