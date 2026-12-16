using System;

namespace Swl710.Core.Models
{
    public class AppSettings
    {
        public string ComPort { get; set; } = "";
        public string BaudRate { get; set; } = "38400";
        public string ToleranceKhz { get; set; } = "0";
        public string GridSquare { get; set; } = "FM18";
        public bool ShowAllHours { get; set; } = false;
        public string LastEibiSeason { get; set; } = "";
        public DateTimeOffset? LastEibiModifiedUtc { get; set; }
        public string CustomSchedulePath { get; set; } = "";
        public string ActiveScheduleMode { get; set; } = "EIBI";
        public string BandBank { get; set; } = "SWL";
        public bool ShowFullBand { get; set; } = false;
        public string IlgUsername { get; set; } = "";
        public string IlgPasswordProtected { get; set; } = "";
        public string IlgEdition { get; set; } = "A";
        public bool IlgAutoUpdate { get; set; } = true;
        public DateTimeOffset? LastIlgModifiedUtc { get; set; }
        public string LastIlgEdition { get; set; } = "";
        public bool AppAutoUpdate { get; set; } = true;
        public string SkippedAppVersion { get; set; } = "";
    }

    public class FavoriteStation
    {
        public double FrequencyKhz { get; set; }
        public string Mode { get; set; } = "AM";
        public string Name { get; set; } = "";
        public string Notes { get; set; } = "";

        public string FrequencyDisplay => $"{FrequencyKhz:F1}";
    }

    public class ScheduleEntry
    {
        public double FrequencyKhz { get; set; }
        public int StartMinutesUtc { get; set; }
        public int EndMinutesUtc { get; set; }
        public string TimeWindow { get; set; } = "";
        public string Days { get; set; } = "";
        public bool IsEibiFormat { get; set; } = false;
        public string StationName { get; set; } = "";
        public string Language { get; set; } = "";
        public string PowerKw { get; set; } = "";
        public string Azimuth { get; set; } = "";
        public double? TargetLat { get; set; }
        public double? TargetLon { get; set; }
        public string DistanceDisplay { get; set; } = "";
        public string BearingDisplay { get; set; } = "";
        public string TargetArea { get; set; } = "";
        public string TransmitterSite { get; set; } = "";
        public string CirafZones { get; set; } = "";
        public string Remarks { get; set; } = "";

        public string FrequencyDisplay => $"{FrequencyKhz:F1}";
    }

    public sealed record BandDefinition(
        string Bank,
        string Label,
        string? HamBandCode,
        long DefaultFreqHz,
        long MinHz,
        long MaxHz,
        string DefaultMode,
        string ToolTip);

    public sealed record ModeDefinition(
        char CatCode,
        string Label,
        string ToolTip);

    public sealed class RadioStateSnapshot
    {
        public long FreqAHz { get; set; } = 14_074_000;
        public long FreqBHz { get; set; } = 14_231_000;
        public string ModeA { get; set; } = "USB";
        public string ModeB { get; set; } = "USB";
        public bool IsVfoBActive { get; set; } = false;
        public int SMeterRaw { get; set; } = 0;

        // FT-710 RX control state
        public int RxAttLevel { get; set; } = 0;  // 0: OFF, 1: 6dB, 2: 12dB, 3: 18dB (RA0x;)
        public int RxIpoLevel { get; set; } = 0;  // 0: IPO, 1: AMP1, 2: AMP2 (PA0x;)
        public bool RxNbOn { get; set; } = false; // NB00; / NB01;
        public bool RxNrOn { get; set; } = false; // NR00; / NR01;
        public int RxAgcMode { get; set; } = 4;   // 4: AUTO, 1: FAST, 2: MID, 3: SLOW, 0: OFF (GT0x;)

        public long ActiveFreqHz => IsVfoBActive ? FreqBHz : FreqAHz;
        public long StandbyFreqHz => IsVfoBActive ? FreqAHz : FreqBHz;
        public string ActiveMode => IsVfoBActive ? ModeB : ModeA;
        public string StandbyMode => IsVfoBActive ? ModeA : ModeB;
    }
}
