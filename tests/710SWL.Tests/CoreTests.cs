using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Swl710.Core.Geo;
using Swl710.Core.Platform;
using Swl710.Core.Radio;
using Swl710.Core.Schedules;
using Swl710.Core.Updates;
using Xunit;

namespace Swl710.Tests
{
    public class CoreTests
    {
        [Theory]
        [InlineData("FM18", true, "FM18")]
        [InlineData("fm18aa", true, "FM18aa")]
        [InlineData("FM18aa55", true, "FM18aa55")]
        [InlineData("ZZ99", false, "")]
        [InlineData("FM1", false, "")]
        public void MaidenheadParsingWorks(string input, bool expectedValid, string expectedNorm)
        {
            bool ok = MaidenheadCalculator.TryParseMaidenhead(input, out double lat, out double lon, out string norm);
            Assert.Equal(expectedValid, ok);
            if (expectedValid)
            {
                Assert.Equal(expectedNorm, norm);
                Assert.InRange(lat, -90, 90);
                Assert.InRange(lon, -180, 180);
            }
        }

        [Fact]
        public void GreatCirclePathComputesReasonableDistanceAndBearing()
        {
            // FM18 (VA) -> WWV Fort Collins, CO
            var (dist, beam) = MaidenheadCalculator.ComputePath(38.5, -77.0, 40.68, -105.04);
            Assert.EndsWith("°", beam);
            Assert.True(int.Parse(dist.Replace(",", "")) is > 1400 and < 1600);
        }

        [Theory]
        [InlineData("9420", 9_420_000)]
        [InlineData("9.420", 9_420_000)]
        [InlineData("7.355.000", 7_355_000)]
        [InlineData("14.074 MHz", 14_074_000)]
        [InlineData("10000 kHz", 10_000_000)]
        public void DirectFrequencyEntryParsesAllNotations(string input, long expectedHz)
        {
            Assert.True(Ft710Protocol.TryParseFrequencyInput(input, out long hz));
            Assert.Equal(expectedHz, hz);
        }

        [Fact]
        public void YaesuModeEncodeDecodeRoundTrips()
        {
            foreach (var mode in Ft710Protocol.Modes)
            {
                Assert.Equal(mode.Label, Ft710Protocol.DecodeYaesuMode(mode.CatCode));
                Assert.Equal(mode.CatCode, Ft710Protocol.EncodeYaesuMode(mode.Label));
            }
        }

        [Fact]
        public void EmbeddedEibiAndIlgSampleLoadCleanly()
        {
            var eibi = ScheduleParser.LoadEmbeddedEibi();
            var ilgSample = ScheduleParser.LoadEmbeddedIlgSample();
            Assert.True(eibi.Count > 5000, $"Expected >5000 EiBi entries, got {eibi.Count}");
            Assert.True(ilgSample.Count >= 4, $"Expected >=4 ILG demo entries, got {ilgSample.Count}");
        }

        [Fact]
        public void DayMasksDistinguishEibiAndIlgFormats()
        {
            // ILGRadio: 1=Sun, 2=Mon .. 7=Sat -> ".23456." is Mon-Fri
            Assert.True(ScheduleParser.IsActiveOnUtcDay(".23456.", DayOfWeek.Monday, isEibiFormat: false));
            Assert.False(ScheduleParser.IsActiveOnUtcDay(".23456.", DayOfWeek.Sunday, isEibiFormat: false));
            Assert.True(ScheduleParser.IsActiveOnUtcDay("1.....7", DayOfWeek.Sunday, isEibiFormat: false));
            Assert.True(ScheduleParser.IsActiveOnUtcDay("1.....7", DayOfWeek.Saturday, isEibiFormat: false));

            // EiBi: 1=Mon .. 7=Sun -> "Mo-Fr"
            Assert.True(ScheduleParser.IsActiveOnUtcDay("Mo-Fr", DayOfWeek.Wednesday, isEibiFormat: true));
            Assert.False(ScheduleParser.IsActiveOnUtcDay("Mo-Fr", DayOfWeek.Saturday, isEibiFormat: true));
        }

        [Fact]
        public void IlgDownloadLinkDiscoverySupportsEditionsABN()
        {
            string html = """
                <a href="B26/ilgaacsv.zip">A CSV</a>
                <a href="B26/ilgbbcsv.zip">B CSV</a>
                <a href="B26/ilgndata.zip">N ZIP</a>
                """;
            var baseUri = new Uri(ScheduleDownloaders.IlgDownloadPageUrl);

            var aUrls = ScheduleDownloaders.ExtractIlgDownloadUrlsFromHtml(html, baseUri, "A");
            var bUrls = ScheduleDownloaders.ExtractIlgDownloadUrlsFromHtml(html, baseUri, "B");
            var nUrls = ScheduleDownloaders.ExtractIlgDownloadUrlsFromHtml(html, baseUri, "N");

            Assert.Single(aUrls);
            Assert.EndsWith("/B26/ilgaacsv.zip", aUrls[0].AbsoluteUri);
            Assert.Single(bUrls);
            Assert.EndsWith("/B26/ilgbbcsv.zip", bUrls[0].AbsoluteUri);
            Assert.Single(nUrls);
            Assert.EndsWith("/B26/ilgndata.zip", nUrls[0].AbsoluteUri);
        }

        [Fact]
        public void CrossPlatformSecretStoreRoundTripsAesGcm()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), $"710swl_sec_{Guid.NewGuid():N}");
            try
            {
                string secret = "My-Super-Secret-ILG-Pass!2026";
                string encrypted = CrossPlatformSecretStore.Protect(secret, tmpDir);
                Assert.StartsWith("v2gcm:", encrypted);
                Assert.DoesNotContain(secret, encrypted);
                Assert.Equal(secret, CrossPlatformSecretStore.Unprotect(encrypted, tmpDir));
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void AppUpdaterSelectsCrossPlatformAssetsAndVerifiesSha256()
        {
            string json = """
            {
              "tag_name": "v2.1.0",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/WS4ASE/710-SWL/releases/tag/v2.1.0",
              "assets": [
                { "name": "710SWL-v2.1.0-win-x64-Setup.exe", "size": 61000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-win-x64-Setup.exe" },
                { "name": "710SWL-v2.1.0-win-x64-Setup.exe.sha256", "size": 99, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-win-x64-Setup.exe.sha256" },
                { "name": "710SWL-v2.1.0-win-x64-standalone.zip", "size": 59000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-win-x64-standalone.zip" },
                { "name": "710SWL-v2.1.0-win-x64-standalone.zip.sha256", "size": 104, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-win-x64-standalone.zip.sha256" },
                { "name": "710SWL-v2.1.0-linux-x64.AppImage", "size": 55000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-linux-x64.AppImage" },
                { "name": "710SWL-v2.1.0-linux-x64.AppImage.sha256", "size": 100, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-linux-x64.AppImage.sha256" },
                { "name": "710SWL-v2.1.0-linux-arm64.AppImage", "size": 54000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-linux-arm64.AppImage" },
                { "name": "710SWL-v2.1.0-linux-arm64.AppImage.sha256", "size": 102, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-linux-arm64.AppImage.sha256" },
                { "name": "710SWL-v2.1.0-osx-arm64.dmg", "size": 58000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-osx-arm64.dmg" },
                { "name": "710SWL-v2.1.0-osx-arm64.dmg.sha256", "size": 96, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-osx-arm64.dmg.sha256" },
                { "name": "710SWL-v2.1.0-osx-x64.dmg", "size": 58000000, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-osx-x64.dmg" },
                { "name": "710SWL-v2.1.0-osx-x64.dmg.sha256", "size": 94, "browser_download_url": "https://github.com/WS4ASE/710-SWL/releases/download/v2.1.0/710SWL-v2.1.0-osx-x64.dmg.sha256" }
              ]
            }
            """;

            Assert.Equal("710SWL-v2.1.0-win-x64-Setup.exe", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.WindowsInstalled, "x64")?.AssetName);
            Assert.Equal("710SWL-v2.1.0-win-x64-standalone.zip", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.WindowsPortable, "x64")?.AssetName);
            Assert.Equal("710SWL-v2.1.0-linux-x64.AppImage", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.LinuxAppImage, "x64")?.AssetName);
            Assert.Equal("710SWL-v2.1.0-linux-arm64.AppImage", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.LinuxAppImage, "arm64")?.AssetName);
            Assert.Equal("710SWL-v2.1.0-osx-arm64.dmg", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.MacOsDmg, "arm64")?.AssetName);
            Assert.Equal("710SWL-v2.1.0-osx-x64.dmg", AppUpdater.ParseLatestReleaseJson(json, AppUpdateMode.MacOsDmg, "x64")?.AssetName);

            Assert.True(AppUpdater.IsNewerVersion(new Version(2, 0, 0), new Version(2, 1, 0)));
            Assert.False(AppUpdater.IsNewerVersion(new Version(2, 0, 0, 0), new Version(2, 0, 0)));

            string tmpFile = Path.Combine(Path.GetTempPath(), $"710swl_sha_{Guid.NewGuid():N}.bin");
            try
            {
                File.WriteAllText(tmpFile, "hello 710 SWL v2");
                string hash = AppUpdater.ComputeFileSha256(tmpFile);
                Assert.True(AppUpdater.VerifyFileSha256(tmpFile, $"{hash}  710SWL-v2.1.0-linux-x64.AppImage"));
                Assert.False(AppUpdater.VerifyFileSha256(tmpFile, new string('f', 64)));
            }
            finally
            {
                try { File.Delete(tmpFile); } catch { }
            }
        }
    }
}
