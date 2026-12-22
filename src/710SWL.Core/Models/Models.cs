using System.ComponentModel;

namespace FT710Monitor.Core.Models
{
    public class AppSettings
    {
        public string ComPort { get; set; } = "";
        public string BaudRate { get; set; } = "38400";
        public bool AutoConnect { get; set; } = false;
        public bool InitialSetupCompleted { get; set; } = false;
        public double LastFrequencyKhz { get; set; } = 0;
        public string LastMode { get; set; } = "USB";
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
        public double SpectrumHeight { get; set; } = 92.0;
        public double WaterfallHeight { get; set; } = 64.0;
        public int SpectrumDecay { get; set; } = 6;
    }

    public class FavoriteStation
    {
        public double FrequencyKhz { get; set; }
        public string Mode { get; set; } = "AM";
        public string Name { get; set; } = "";
        public string Notes { get; set; } = "";
    }

    public sealed class DxCatchTimer : INotifyPropertyChanged
    {
        private bool _isArmed = true;
        private string _statusText = "ARMED";

        public Guid Id { get; } = Guid.NewGuid();
        public int TargetMinuteUtc { get; init; }
        public double FrequencyKhz { get; init; }
        public string Mode { get; init; } = "AM";
        public string Label { get; init; } = "";
        public DateTime? LastFiredUtcDate { get; set; }

        public string UtcTimeDisplay => $"{TargetMinuteUtc / 60:D2}:{TargetMinuteUtc % 60:D2}Z";

        public bool IsArmed
        {
            get => _isArmed;
            set { _isArmed = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsArmed))); }
        }

        public string StatusText
        {
            get => _statusText;
            set { _statusText = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
