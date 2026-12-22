using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FT710Monitor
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

        public string LanguageDisplay
        {
            get
            {
                string l = (Language ?? "").Trim();
                if (string.IsNullOrEmpty(l)
                    || l.Equals("DATA", StringComparison.OrdinalIgnoreCase)
                    || l.Equals("DATA:DATA", StringComparison.OrdinalIgnoreCase)
                    || l == "-")
                    return "";
                return l;
            }
        }

        public string TargetDisplay => FormatTargetArea(TargetArea);

        public static string FormatTargetArea(string? raw)
        {
            string code = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(code)) return "";

            // Handle slash-separated multi-targets like "nEU/neAT", "EU/AF/ME", "c/seAS"
            if (code.Contains('/'))
            {
                var parts = code.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length > 1)
                {
                    var formatted = new List<string>(parts.Length);
                    foreach (string part in parts)
                    {
                        // Shorthand prefix before slash like "c/seAS" -> "Central" + "Southeast Asia"
                        string? dirOnly = FormatDirectionWord(part);
                        formatted.Add(dirOnly ?? FormatSingleTargetCode(part));
                    }
                    return string.Join(" / ", formatted);
                }
            }

            return FormatSingleTargetCode(code);
        }

        private static string FormatSingleTargetCode(string code)
        {
            // Parenthesized country/region like "(CHNe  )" or "(CHN   )" or "(USA)"
            if (code.StartsWith('(') && code.EndsWith(')'))
            {
                string inner = code[1..^1].Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    // Check for trailing lowercase direction like "CHNe" or "CHNsw"
                    string countryPart = inner;
                    string? subDir = null;
                    if (inner.Length > 3 && char.IsLower(inner[^1]))
                    {
                        int splitAt = inner.Length - 1;
                        while (splitAt > 0 && char.IsLower(inner[splitAt - 1]))
                            splitAt--;
                        countryPart = inner[..splitAt];
                        subDir = FormatDirectionWord(inner[splitAt..]);
                    }

                    string? resolved = TryResolveCountryName(countryPart);
                    if (resolved != null)
                        return subDir != null ? $"{resolved} ({subDir})" : resolved;
                }
            }

            // Exact known EiBi / ILGRadio codes
            string? exact = code.ToUpperInvariant() switch
            {
                "AF" => "Africa",
                "AM" => "Americas",
                "AS" => "Asia",
                "AT" => "Atlantic",
                "AU" or "AUS" => "Australia",
                "CA" or "CAM" => "Central America",
                "CAR" => "Caribbean",
                "CAU" => "Caucasus",
                "CIS" => "Former USSR (CIS)",
                "CNA" => "Central N. America",
                "ENA" => "Eastern N. America",
                "WNA" => "Western N. America",
                "NA" or "NAM" => "North America",
                "SA" or "SAM" => "South America",
                "LA" or "LAM" => "Latin America",
                "EU" => "Europe",
                "WEU" => "Western Europe",
                "EEU" => "Eastern Europe",
                "NEU" => "Northern Europe",
                "SEU" => "Southern Europe",
                "CEU" => "Central Europe",
                "SEE" => "Southeast Europe",
                "FE" => "Far East",
                "GLO" or "WORLD" or "ALL" => "Global",
                "IN" => "Indian Subcontinent",
                "IO" => "Indian Ocean",
                "ME" => "Middle East",
                "OC" => "Oceania",
                "PA" or "PAC" => "Pacific",
                "SEA" => "Southeast Asia",
                "SIB" => "Siberia",
                "TIB" => "Tibet",
                "EAF" => "East Africa",
                "WAF" => "West Africa",
                "NAF" => "North Africa",
                "SAF" => "South Africa",
                "CAF" => "Central Africa",
                "EAS" => "East Asia",
                "SAS" => "South Asia",
                "CAS" => "Central Asia",
                "WAS" => "West Asia",
                "NAO" => "N. Atlantic Ocean",
                "SAO" => "S. Atlantic Ocean",
                "WIO" => "W. Indian Ocean",
                "NE" => "Northeast",
                "NW" => "Northwest",
                "SE" => "Southeast",
                "SW" => "Southwest",
                "NNE" => "North-Northeast",
                "NNW" => "North-Northwest",
                "SSE" => "South-Southeast",
                "SSW" => "South-Southwest",
                "ENE" => "East-Northeast",
                "ESE" => "East-Southeast",
                "WNW" => "West-Northwest",
                "WSW" => "West-Southwest",
                "N" => "North",
                "S" => "South",
                "E" => "East",
                "W" => "West",
                _ => null
            };
            if (exact != null) return exact;

            // Composable ILGRadio notation: [optional lowercase dir] + [2-letter UPPER region] + [optional lowercase sub-dir]
            // Examples: "cAS", "nwME", "seEUse", "eAU", "neAT", "eNAe", "cNAs", "swSA"
            var m = System.Text.RegularExpressions.Regex.Match(
                code,
                @"^(n|s|e|w|c|ne|nw|se|sw)?(NA|CA|SA|LA|EU|AF|ME|AS|AU|PA|AT|IO|OC|FE)(n|s|e|w|c|ne|nw|se|sw)?$");
            if (m.Success)
            {
                string prefixDir = FormatDirectionAdjective(m.Groups[1].Value);
                string region = m.Groups[2].Value switch
                {
                    "NA" => "North America",
                    "CA" => "Central America",
                    "SA" => "South America",
                    "LA" => "Latin America",
                    "EU" => "Europe",
                    "AF" => "Africa",
                    "ME" => "Middle East",
                    "AS" => "Asia",
                    "AU" => "Australia",
                    "PA" => "Pacific",
                    "AT" => "Atlantic",
                    "IO" => "Indian Ocean",
                    "OC" => "Oceania",
                    "FE" => "Far East",
                    _ => m.Groups[2].Value
                };

                if (!string.IsNullOrEmpty(prefixDir))
                    return $"{prefixDir} {region}";

                string suffixDir = FormatDirectionAdjective(m.Groups[3].Value);
                return !string.IsNullOrEmpty(suffixDir) ? $"{suffixDir} {region}" : region;
            }

            // Fallback: ITU country code (e.g., "USA", "RUS", "CHN", "IND", "BRA")
            return TryResolveCountryName(code) ?? code;
        }

        private static string? FormatDirectionWord(string dir) => dir switch
        {
            "n" => "North",
            "s" => "South",
            "e" => "East",
            "w" => "West",
            "c" => "Central",
            "ne" => "Northeast",
            "nw" => "Northwest",
            "se" => "Southeast",
            "sw" => "Southwest",
            _ => null
        };

        private static string FormatDirectionAdjective(string dir) => dir switch
        {
            "n" => "Northern",
            "s" => "Southern",
            "e" => "Eastern",
            "w" => "Western",
            "c" => "Central",
            "ne" => "Northeast",
            "nw" => "Northwest",
            "se" => "Southeast",
            "sw" => "Southwest",
            _ => ""
        };

        public string? GoogleMapsUrl
        {
            get
            {
                if (TargetLat.HasValue && TargetLon.HasValue)
                {
                    return string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "https://www.google.com/maps/search/?api=1&query={0:F5},{1:F5}",
                        TargetLat.Value,
                        TargetLon.Value);
                }

                string query = ResolveLocationQuery(TransmitterSite);
                if (string.IsNullOrWhiteSpace(query))
                    return null;

                return $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(query)}";
            }
        }

        public string LocationTooltip => (TargetLat.HasValue && TargetLon.HasValue)
            ? $"Open transmitter coordinates ({TargetLat.Value:F4}, {TargetLon.Value:F4}) in Google Maps"
            : (string.IsNullOrWhiteSpace(TransmitterSite) ? "" : $"Search \"{ResolveLocationQuery(TransmitterSite)}\" in Google Maps");

        private static string ResolveLocationQuery(string? raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "";

            // Strip leading '/' from EiBi relay notation like "/RUS-s" -> "RUS"
            string trimmed = s.TrimStart('/');
            string prefix = trimmed.Split(new[] { '-', ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? trimmed;

            return TryResolveCountryName(prefix) ?? s;
        }

        private static string? TryResolveCountryName(string code)
        {
            return code.ToUpperInvariant() switch
            {
                "G" or "UK" or "GBR" => "United Kingdom",
                "USA" or "US" => "United States",
                "CAN" => "Canada",
                "D" or "DEU" => "Germany",
                "F" or "FRA" => "France",
                "I" or "ITA" => "Italy",
                "E" or "ESP" => "Spain",
                "POR" or "PRT" => "Portugal",
                "HOL" or "NLD" => "Netherlands",
                "BEL" => "Belgium",
                "SUI" or "CHE" => "Switzerland",
                "AUT" => "Austria",
                "NOR" => "Norway",
                "S" or "SWE" => "Sweden",
                "FIN" => "Finland",
                "DNK" => "Denmark",
                "ISL" => "Iceland",
                "FRO" => "Faroe Islands",
                "GRL" => "Greenland",
                "IRL" => "Ireland",
                "POL" => "Poland",
                "CZE" => "Czechia",
                "SVK" => "Slovakia",
                "HNG" or "HUN" => "Hungary",
                "ROU" => "Romania",
                "BUL" or "BGR" => "Bulgaria",
                "HRV" => "Croatia",
                "BIH" => "Bosnia and Herzegovina",
                "SRB" => "Serbia",
                "MNE" => "Montenegro",
                "MKD" => "North Macedonia",
                "SVN" => "Slovenia",
                "EST" => "Estonia",
                "LTU" => "Lithuania",
                "BLR" => "Belarus",
                "MDA" => "Moldova",
                "GRC" => "Greece",
                "CYP" => "Cyprus",
                "MLT" => "Malta",
                "GIB" => "Gibraltar",
                "TUR" => "Turkey",
                "RUS" => "Russia",
                "UKR" => "Ukraine",
                "GEO" => "Georgia",
                "AZE" => "Azerbaijan",
                "KGZ" => "Kyrgyzstan",
                "TJK" => "Tajikistan",
                "AFG" => "Afghanistan",
                "CHN" => "China",
                "TWN" => "Taiwan",
                "MNG" => "Mongolia",
                "J" or "JPN" => "Japan",
                "KOR" => "South Korea",
                "KRE" => "North Korea",
                "IND" => "India",
                "PAK" => "Pakistan",
                "BGD" => "Bangladesh",
                "NPL" => "Nepal",
                "MMR" or "BRM" => "Myanmar",
                "THA" => "Thailand",
                "LAO" => "Laos",
                "CBG" => "Cambodia",
                "VTN" => "Vietnam",
                "INS" or "IDN" => "Indonesia",
                "PHL" => "Philippines",
                "AUS" => "Australia",
                "NZL" => "New Zealand",
                "VUT" => "Vanuatu",
                "SLM" => "Solomon Islands",
                "B" or "BRA" => "Brazil",
                "ARG" => "Argentina",
                "MEX" => "Mexico",
                "CUB" => "Cuba",
                "CLM" or "COL" => "Colombia",
                "PRU" or "PER" => "Peru",
                "BOL" => "Bolivia",
                "EQA" => "Ecuador",
                "CHL" => "Chile",
                "EGY" => "Egypt",
                "AFS" or "ZAF" => "South Africa",
                "NIG" or "NGA" => "Nigeria",
                "BEN" => "Benin",
                "AGL" => "Angola",
                "MOZ" => "Mozambique",
                "TZA" => "Tanzania",
                "SOM" => "Somalia",
                "SSD" => "South Sudan",
                "ERI" => "Eritrea",
                "DJI" => "Djibouti",
                "MLI" => "Mali",
                "LBR" => "Liberia",
                "LSO" => "Lesotho",
                "MAU" => "Mauritius",
                "ROD" => "Rodrigues",
                "ETH" => "Ethiopia",
                "KEN" => "Kenya",
                "MAR" or "MRC" => "Morocco",
                "ALG" or "DZA" => "Algeria",
                "TUN" => "Tunisia",
                "AOE" => "Western Sahara",
                "ARS" or "SAU" => "Saudi Arabia",
                "IRN" => "Iran",
                "IRQ" => "Iraq",
                "JOR" => "Jordan",
                "ISR" => "Israel",
                "UAE" or "ARE" => "United Arab Emirates",
                "OMA" or "OMN" => "Oman",
                "KWT" => "Kuwait",
                "QAT" => "Qatar",
                "BHR" => "Bahrain",
                "VAT" => "Vatican City",
                "MCO" => "Monaco",
                "ASC" => "Ascension Island",
                "AZR" => "Azores",
                "CNR" => "Canary Islands",
                "MDR" => "Madeira",
                "GUM" => "Guam",
                "MRA" => "Saipan Northern Mariana Islands",
                "PLW" => "Palau",
                "MDG" => "Madagascar",
                "STP" => "Sao Tome and Principe",
                "BOT" or "BWA" => "Botswana",
                "PO" => "Polar",
                _ => null
            };
        }
    }

    public partial class MainWindow : Window
    {
        private const long MinFreqHz = 30_000;       // 30 kHz (FT-710 minimum RX)
        private const long MaxFreqHz = 75_000_000;   // 75 MHz (FT-710 maximum RX)

        private static readonly SolidColorBrush ActiveKeyBg = new((Color)ColorConverter.ConvertFromString("#6064F8"));
        private static readonly SolidColorBrush ActiveKeyBorder = new((Color)ColorConverter.ConvertFromString("#888CFF"));
        private static readonly SolidColorBrush InactiveKeyBg = new((Color)ColorConverter.ConvertFromString("#1B1814"));
        private static readonly SolidColorBrush InactiveKeyBorder = new((Color)ColorConverter.ConvertFromString("#060606"));
        private static readonly SolidColorBrush InactiveKeyFg = new((Color)ColorConverter.ConvertFromString("#E4E4E4"));
        private static readonly SolidColorBrush AmberBankBg = new((Color)ColorConverter.ConvertFromString("#2B1600"));
        private static readonly SolidColorBrush AmberBankBorder = new((Color)ColorConverter.ConvertFromString("#F88000"));
        private static readonly SolidColorBrush LeadingZeroBrush = new((Color)ColorConverter.ConvertFromString("#262626"));
        private static readonly SolidColorBrush Ft710WhiteFg = new((Color)ColorConverter.ConvertFromString("#F8FCF8"));

        private double _homeLatDeg = 38.50;
        private double _homeLonDeg = -77.00;
        private string _homeGrid = "FM18";

        private SerialPort? _serialPort;
        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _clockTimer;
        private List<ScheduleEntry> _allEntries = new();
        private readonly System.Collections.ObjectModel.ObservableCollection<DxCatchTimer> _dxTimers = new();
        private DxCatchWindow? _dxCatchWindow;
        private List<FavoriteStation> _favorites = new();

        private long _freqAHz = 14_074_000;
        private long _freqBHz = 14_231_000;
        private string _modeA = "USB";
        private string _modeB = "USB";
        private bool _isVfoBActive = false;
        private double _currentFreqKhz = 14074.0;
        private DateTime _suppressPollUntilUtc = DateTime.MinValue;
        private int _pollCounter = 0;

        // FT-710 RX control state (synced with radio via CAT)
        private int _rxAttLevel = 0;     // 0: OFF, 1: 6dB, 2: 12dB, 3: 18dB (RA0x;)
        private int _rxIpoLevel = 0;     // 0: IPO, 1: AMP1, 2: AMP2 (PA0x;)
        private bool _rxNbOn = false;    // NB00; / NB01;
        private bool _rxNrOn = false;    // NR00; / NR01;
        private int _rxAgcMode = 4;      // 4: AUTO, 1: FAST, 2: MID, 3: SLOW, 0: OFF (GT0x;)

        private bool _isInitializing = true;
        private string _savedComPort = "";
        private string _lastEibiSeason = "";
        private DateTimeOffset? _lastEibiModifiedUtc;
        private string _customSchedulePath = "";
        private string _activeScheduleMode = "EIBI";
        private string _ilgUsername = "";
        private string _ilgPasswordProtected = "";
        private string _ilgEdition = "A";
        private bool _ilgAutoUpdate = true;
        private DateTimeOffset? _lastIlgModifiedUtc = null;
        private string _lastIlgEdition = "";
        private bool _isUpdatingIlg = false;
        private bool _appAutoUpdate = true;
        private string _skippedAppVersion = "";
        private bool _isCheckingAppUpdate = false;
        private AppReleaseInfo? _availableAppUpdate = null;
        private readonly AppUpdateMode _appInstallMode;
        private string _activeBandBank = "SWL";
        private bool _showFullBand = false;
        private bool _showingFavorites = false;
        private double _spectrumSpanKhz = 100.0;
        private double? _spectrumHoverX = null;
        private Shapes.Line? _spectrumHoverLine = null;
        private bool _isSettingsOpen = false;

        private readonly Ft4222SpectrumService _ft4222Service = new();
        private byte[]? _liveSpectrumBins = null;
        private double[]? _smoothedSpectrumBins = null;
        private int _spectrumDecayLevel = 6;
        private DateTime _lastLiveSpectrumUtc = DateTime.MinValue;
        private DateTime _lastSpectrumUiRenderUtc = DateTime.MinValue;
        private int _spectrumUiPending = 0;
        private bool _showWaterfall = true;
        private WriteableBitmap? _waterfallBitmap = null;
        private int[]? _waterfallPixels = null;
        private const int WaterfallWidth = Ft4222SpectrumService.SpectrumBins;
        private const int WaterfallHeight = 96;
        private static readonly int[] WaterfallLut = BuildWaterfallColorLut();

        private const double DefaultSpectrumHeight = 92.0;
        private const double MinSpectrumHeight = 52.0;
        private const double MaxSpectrumHeight = 260.0;
        private const double DefaultWaterfallHeight = 64.0;
        private const double MinWaterfallHeight = 36.0;
        private const double MaxWaterfallHeight = 240.0;
        private double _spectrumHeight = DefaultSpectrumHeight;
        private double _waterfallHeight = DefaultWaterfallHeight;
        private bool _isDraggingSpectrumGrip = false;
        private bool _isDraggingBottomGrip = false;
        private Point _resizeDragStartScreen;
        private double _resizeDragStartHeight;

        private const string IlgDownloadPageUrl = "https://www.ilgradio.com/Download/databases/A-B-database.html";

        private static readonly HttpClient SharedHttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(12)
        };

        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "710SWL");

        private static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");
        private static readonly string FavoritesPath = Path.Combine(AppDataDir, "favorites.json");
        private static readonly string ScheduleCacheDir = Path.Combine(AppDataDir, "Schedules");

        public MainWindow()
        {
            InitializeComponent();

            _appInstallMode = AppUpdater.DetectInstallMode(AppContext.BaseDirectory);
            _ = Task.Run(AppUpdater.CleanupOldStagingFiles);

            SharedHttpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"710SWL/{AppUpdater.GetCurrentVersion().Major}.{AppUpdater.GetCurrentVersion().Minor} (WS4ASE)");

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) =>
            {
                DateTime utcNow = DateTime.UtcNow;
                UtcClockText.Text = $"{utcNow:ddd HH:mm:ss}Z".ToUpperInvariant();
                ProcessDxTimers(utcNow);
                if (!_showingFavorites)
                    UpdateFilteredList();
            };
            _clockTimer.Start();

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _pollTimer.Tick += PollRadio_Tick;

            _ft4222Service.FrameReceived += OnFt4222FrameReceived;
            _ft4222Service.StatusChanged += OnFt4222StatusChanged;
            if (WaterfallToggleBtn != null)
                ApplyKeyHighlight(WaterfallToggleBtn, _showWaterfall);

            RefreshComPorts();
            LoadSettings();
            LoadFavorites();
            ApplyBandBank(_activeBandBank, saveToDisk: false);
            ApplyGridSquare(GridSquareBox.Text, saveToDisk: false, refreshTable: false);
            UpdateRxButtonsUI();
            UpdateQuickFilterButtons();
            ApplyActiveViewTab(showFavorites: false);
            RefreshVfoDisplay();
            if (AppVersionModeText != null)
                AppVersionModeText.Text = GetAppVersionString();
            _isInitializing = false;

            LoadDefaultSchedule();
            TryAutoConnectCat();

            // Check eibispace.de, ilgradio.com, and GitHub Releases in the background
            _ = CheckAndUpdateEibiAsync(manualTrigger: false);
            _ = CheckAndUpdateIlgAsync(manualTrigger: false);
            _ = CheckForAppUpdateAsync(manualTrigger: false);
        }

        /// <summary>
        /// Computes the current ITU/EiBi seasonal code (e.g., "b26", "a27", "b27").
        /// A-season: Last Sunday of March -> Saturday before last Sunday of October.
        /// B-season: Last Sunday of October -> Saturday before last Sunday of March.
        /// </summary>
        private static string GetCurrentEibiSeasonCode(DateTime utcNow)
        {
            int year = utcNow.Year;
            DateTime aStart = GetLastSundayOfMonth(year, 3);
            DateTime bStart = GetLastSundayOfMonth(year, 10);

            if (utcNow.Date >= aStart.Date && utcNow.Date < bStart.Date)
            {
                return $"a{year % 100:D2}";
            }
            else if (utcNow.Date >= bStart.Date)
            {
                return $"b{year % 100:D2}";
            }
            else
            {
                // Jan 1 through day before March switchover belongs to prior year's B-season
                return $"b{(year - 1) % 100:D2}";
            }
        }

        private static DateTime GetLastSundayOfMonth(int year, int month)
        {
            int daysInMonth = DateTime.DaysInMonth(year, month);
            DateTime lastDay = new DateTime(year, month, daysInMonth, 0, 0, 0, DateTimeKind.Utc);
            int diff = (int)lastDay.DayOfWeek; // Sunday == 0
            return lastDay.AddDays(-diff);
        }

        private void UpdateDbSourceIndicator(string sourceLabel)
        {
            // Data source is shown and switched in Settings; no main-screen badge.
        }

        private static string DetectSourceLabel(List<ScheduleEntry> entries, string fileName)
        {
            if (fileName.Contains("ilg", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith(".dbf", StringComparison.OrdinalIgnoreCase))
            {
                return $"ILGRadio ({fileName})";
            }

            if (entries.Count > 0 && entries.All(e => !e.IsEibiFormat))
            {
                return $"ILGRadio ({fileName})";
            }

            return $"EiBi ({fileName})";
        }

        private void UpdateScheduleSourceUI()
        {
            bool isIlg = string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase);

            if (UseEibiBtn != null && UseIlgBtn != null)
            {
                ApplyKeyHighlight(UseEibiBtn, !isIlg);

                if (isIlg)
                {
                    UseIlgBtn.Background = AmberBankBg;
                    UseIlgBtn.BorderBrush = AmberBankBorder;
                    UseIlgBtn.Foreground = Ft710WhiteFg;
                }
                else
                {
                    ApplyKeyHighlight(UseIlgBtn, isActive: false);
                }
            }

            if (IlgFilePathText != null)
            {
                bool hasCreds = HasSavedIlgCredentials();
                string loginSuffix = hasCreds ? $"  |  Login: {_ilgUsername} (Ver. {_ilgEdition})" : "";

                if (!string.IsNullOrWhiteSpace(_customSchedulePath) && File.Exists(_customSchedulePath))
                {
                    IlgFilePathText.Text = $"ILGRadio: {Path.GetFileName(_customSchedulePath)}{loginSuffix}";
                    IlgFilePathText.ToolTip = _customSchedulePath;
                }
                else
                {
                    string? localIlg = FindLocalIlgFile();
                    if (localIlg != null)
                    {
                        IlgFilePathText.Text = $"ILGRadio: {Path.GetFileName(localIlg)} (in app folder){loginSuffix}";
                        IlgFilePathText.ToolTip = localIlg;
                    }
                    else if (hasCreds)
                    {
                        IlgFilePathText.Text = $"ILGRadio: Login saved ({_ilgUsername}, Ver. {_ilgEdition}) — click UPDATE ILG";
                        IlgFilePathText.ToolTip = "Click UPDATE ILG to download the latest ILGRadio database using your saved credentials.";
                    }
                    else
                    {
                        IlgFilePathText.Text = "ILGRadio: Demo Sample (use UPDATE ILG or LOAD ILG FILE...)";
                        IlgFilePathText.ToolTip = "Includes sample time-signal stations in ILGRadio CSV format. Click UPDATE ILG with your subscription login or LOAD ILG FILE... to use your full ILGRadio database.";
                    }
                }
            }
        }

        private static string? FindLocalIlgFile()
        {
            string exeDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                "ilgadata.csv", "ilgadata.dbf", "ilgadata.txt",
                "ilgbdata.csv", "ilgbdata.dbf", "ilgbdata.txt",
                "ilgndata.csv", "ilgndata.dbf", "ilgndata.txt",
                "ilgcdata.csv",
                "ilgsdata.dbf", "ilgsdata.txt",
                "ilgtdata.dbf", "ilgtdata.txt"
            };
            foreach (string name in candidates)
            {
                string fullPath = Path.Combine(exeDir, name);
                if (File.Exists(fullPath))
                    return fullPath;
            }
            return null;
        }

        private void UseEibiBtn_Click(object sender, RoutedEventArgs e)
        {
            SwitchToEibi();
        }

        private void UseIlgBtn_Click(object sender, RoutedEventArgs e)
        {
            SwitchToIlgRadio();
        }

        private void DbSourceBadge_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase))
                SwitchToEibi();
            else
                SwitchToIlgRadio();
            e.Handled = true;
        }

        private void SwitchToEibi()
        {
            _activeScheduleMode = "EIBI";
            SaveSettings();
            LoadDefaultSchedule();
        }

        private void SwitchToIlgRadio()
        {
            if (string.IsNullOrWhiteSpace(_customSchedulePath) || !File.Exists(_customSchedulePath))
            {
                string? localIlg = FindLocalIlgFile();
                if (localIlg != null)
                    _customSchedulePath = localIlg;
            }

            _activeScheduleMode = "ILG";
            SaveSettings();
            LoadDefaultSchedule();
        }

        private async void UpdateEibiBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToEibi();
            }
            await CheckAndUpdateEibiAsync(manualTrigger: true);
        }

        private async Task CheckAndUpdateEibiAsync(bool manualTrigger)
        {
            if (!string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase) && !manualTrigger)
                return;

            string season = GetCurrentEibiSeasonCode(DateTime.UtcNow);
            string fileName = $"freq-{season}.txt";
            string cachedPath = Path.Combine(ScheduleCacheDir, fileName);

            string[] candidateUrls =
            {
                $"https://www.eibispace.de/dx/{fileName}",
                $"http://www.eibispace.de/dx/{fileName}"
            };

            try
            {
                if (manualTrigger)
                {
                    UpdateEibiBtn.IsEnabled = false;
                    StatusText.Text = $"Checking eibispace.de for {fileName}...";
                }

                foreach (string url in candidateUrls)
                {
                    try
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, url);

                        // Send If-Modified-Since if we already have this season's cached file
                        if (File.Exists(cachedPath) &&
                            string.Equals(_lastEibiSeason, season, StringComparison.OrdinalIgnoreCase) &&
                            _lastEibiModifiedUtc.HasValue)
                        {
                            request.Headers.IfModifiedSince = _lastEibiModifiedUtc.Value;
                        }

                        using HttpResponseMessage response = await SharedHttpClient.SendAsync(request);

                        if (response.StatusCode == HttpStatusCode.NotModified)
                        {
                            if (manualTrigger)
                            {
                                LoadDefaultSchedule();
                                StatusText.Text = $"EiBi schedule ({fileName}) is already up to date ({_allEntries.Count:N0} entries).";
                            }
                            return;
                        }

                        if (!response.IsSuccessStatusCode)
                            continue;

                        byte[] rawBytes = await response.Content.ReadAsByteArrayAsync();
                        string preview = Encoding.Latin1.GetString(rawBytes, 0, Math.Min(rawBytes.Length, 600));

                        // Verify we actually received an EiBi schedule file and not an HTML error/404 page
                        if (!preview.Contains("eibispace.de", StringComparison.OrdinalIgnoreCase) &&
                            !preview.Contains("Time(UTC)", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        Directory.CreateDirectory(ScheduleCacheDir);
                        await File.WriteAllBytesAsync(cachedPath, rawBytes);

                        _lastEibiSeason = season;
                        _lastEibiModifiedUtc = response.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;
                        SaveSettings();

                        if (string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase))
                        {
                            var parsed = LoadScheduleFromFilePath(cachedPath);
                            if (parsed.Count > 0)
                            {
                                _allEntries = parsed;
                                RecalculateAllPaths();
                                UpdateFilteredList();

                                string stamp = _lastEibiModifiedUtc.Value.UtcDateTime.ToString("yyyy-MM-dd");
                                UpdateDbSourceIndicator($"EiBi ({fileName})");
                                UpdateScheduleSourceUI();
                                StatusText.Text = $"Updated EiBi {fileName} ({stamp}): {_allEntries.Count:N0} entries loaded.";
                            }
                        }
                        return;
                    }
                    catch
                    {
                        // Try next candidate URL (HTTPS -> HTTP fallback)
                    }
                }

                if (manualTrigger)
                    StatusText.Text = $"Could not reach eibispace.de for {fileName}. Keeping existing schedule ({_allEntries.Count:N0} entries).";
            }
            finally
            {
                if (manualTrigger)
                    UpdateEibiBtn.IsEnabled = true;
            }
        }

        private bool HasSavedIlgCredentials()
        {
            return !string.IsNullOrWhiteSpace(_ilgUsername) &&
                   !string.IsNullOrWhiteSpace(_ilgPasswordProtected);
        }

        private static string NormalizeIlgEdition(string? edition)
        {
            if (string.Equals(edition, "B", StringComparison.OrdinalIgnoreCase)) return "B";
            if (string.Equals(edition, "N", StringComparison.OrdinalIgnoreCase)) return "N";
            return "A";
        }

        private static string[] GetIlgEditionTargetFiles(string edition)
        {
            return NormalizeIlgEdition(edition) switch
            {
                "B" => new[] { "ilgbbcsv.zip", "ilgbbtxt.zip", "ilgbbdbf.zip" },
                "N" => new[] { "ilgndata.zip", "ilgdata.zip" },
                _ => new[] { "ilgaacsv.zip", "ilgaatxt.zip", "ilgaadbf.zip" }
            };
        }

        private static List<Uri> ExtractIlgDownloadUrlsFromHtml(string html, Uri baseUri, string edition)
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

            // Fallback: match any .zip URL containing the target stem (e.g. query string or alternate filename)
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

        private async void UpdateIlgBtn_Click(object sender, RoutedEventArgs e)
        {
            if (!HasSavedIlgCredentials())
            {
                bool downloadNow = ShowIlgCredentialsDialog();
                if (downloadNow)
                    await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
                return;
            }

            await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: false);
        }

        private async void IlgLoginBtn_Click(object sender, RoutedEventArgs e)
        {
            bool downloadNow = ShowIlgCredentialsDialog();
            if (downloadNow)
                await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
        }

        private bool ShowIlgCredentialsDialog()
        {
            bool triggerDownload = false;

            var dlg = new Window
            {
                Title = "ILGRadio Account & Auto-Update",
                Width = 460,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#141414")),
                Foreground = new SolidColorBrush(Colors.White)
            };

            var root = new StackPanel { Margin = new Thickness(18) };

            root.Children.Add(new TextBlock
            {
                Text = "ILGRADIO AUTOMATIC DOWNLOAD",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000")),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            root.Children.Add(new TextBlock
            {
                Text = "Enter your ILGRadio subscriber credentials to automatically download the latest database from ilgradio.com.",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C8C8C8")),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var inputBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#242424"));
            var inputBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#555555"));
            var labelFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D0D0D0"));

            root.Children.Add(new TextBlock { Text = "USERNAME", Foreground = labelFg, FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            var userBox = new TextBox
            {
                Text = _ilgUsername,
                Background = inputBg,
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = inputBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(userBox);

            root.Children.Add(new TextBlock { Text = "PASSWORD", Foreground = labelFg, FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            var passBox = new PasswordBox
            {
                Password = UnprotectSecret(_ilgPasswordProtected),
                Background = inputBg,
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = inputBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(passBox);

            root.Children.Add(new TextBlock { Text = "DATABASE EDITION", Foreground = labelFg, FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            var editionCombo = new ComboBox
            {
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var itemA = new ComboBoxItem { Content = "Version A — Complete SW + Utility (~88k entries)", Tag = "A" };
            var itemB = new ComboBoxItem { Content = "Version B — Broadcast, Weather & Time (~15k entries)", Tag = "B" };
            var itemN = new ComboBoxItem { Content = "Version N — Compact SW + Utility (~40k entries)", Tag = "N" };
            editionCombo.Items.Add(itemA);
            editionCombo.Items.Add(itemB);
            editionCombo.Items.Add(itemN);
            editionCombo.SelectedItem = NormalizeIlgEdition(_ilgEdition) switch
            {
                "B" => itemB,
                "N" => itemN,
                _ => itemA
            };
            root.Children.Add(editionCombo);

            var autoCheck = new CheckBox
            {
                Content = "Check ilgradio.com automatically on startup (when ILGRadio is active)",
                IsChecked = _ilgAutoUpdate,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D8D8D8")),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 8)
            };
            root.Children.Add(autoCheck);

            root.Children.Add(new TextBlock
            {
                Text = "Your password is encrypted locally with Windows DPAPI (current Windows user only) and is only sent to ilgradio.com.",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8E8E8E")),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var subBlock = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 0, 0, 14) };
            subBlock.Inlines.Add(new Run("Need a subscription? ") { Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8A8A8")) });
            var subLink = new Hyperlink(new Run("ilgradio.com/password-order/"))
            {
                NavigateUri = new Uri("https://www.ilgradio.com/password-order/"),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8090FF"))
            };
            subLink.RequestNavigate += (_, args) =>
            {
                try { Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                args.Handled = true;
            };
            subBlock.Inlines.Add(subLink);
            root.Children.Add(subBlock);

            bool SaveInputs(bool requireCredentials)
            {
                string u = userBox.Text.Trim();
                string p = passBox.Password;
                if (requireCredentials && (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p)))
                {
                    MessageBox.Show(dlg, "Please enter both your ILGRadio username and password.", "Missing Credentials", MessageBoxButton.OK, MessageBoxImage.Information);
                    return false;
                }

                string newEdition = NormalizeIlgEdition((editionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString());
                bool editionChanged = !string.Equals(_ilgEdition, newEdition, StringComparison.OrdinalIgnoreCase);

                _ilgUsername = u;
                _ilgPasswordProtected = string.IsNullOrEmpty(p) ? "" : ProtectSecret(p);
                _ilgEdition = newEdition;
                _ilgAutoUpdate = autoCheck.IsChecked == true;
                if (editionChanged)
                    _lastIlgModifiedUtc = null;

                SaveSettings();
                UpdateScheduleSourceUI();
                return true;
            }

            var btnRow = new DockPanel { LastChildFill = false };

            var clearBtn = new Button
            {
                Content = "CLEAR",
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 12,
                Style = (Style)FindResource("FtSoftKeyButton"),
                ToolTip = "Remove saved ILGRadio username and encrypted password"
            };
            clearBtn.Click += (_, _) =>
            {
                _ilgUsername = "";
                _ilgPasswordProtected = "";
                _lastIlgModifiedUtc = null;
                userBox.Text = "";
                passBox.Password = "";
                SaveSettings();
                UpdateScheduleSourceUI();
                StatusText.Text = "Cleared saved ILGRadio credentials.";
            };
            DockPanel.SetDock(clearBtn, Dock.Left);
            btnRow.Children.Add(clearBtn);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            var cancelBtn = new Button
            {
                Content = "CANCEL",
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12,
                Margin = new Thickness(0, 0, 6, 0),
                Style = (Style)FindResource("FtSoftKeyButton"),
                IsCancel = true
            };
            cancelBtn.Click += (_, _) => dlg.Close();
            rightBtns.Children.Add(cancelBtn);

            var saveBtn = new Button
            {
                Content = "SAVE",
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12,
                Margin = new Thickness(0, 0, 6, 0),
                Style = (Style)FindResource("FtSoftKeyButton")
            };
            saveBtn.Click += (_, _) =>
            {
                if (SaveInputs(requireCredentials: false))
                    dlg.Close();
            };
            rightBtns.Children.Add(saveBtn);

            var downloadBtn = new Button
            {
                Content = "SAVE & DOWNLOAD",
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Style = (Style)FindResource("FtSoftKeyButton"),
                Background = AmberBankBg,
                BorderBrush = AmberBankBorder,
                Foreground = Ft710WhiteFg,
                IsDefault = true
            };
            downloadBtn.Click += (_, _) =>
            {
                if (SaveInputs(requireCredentials: true))
                {
                    triggerDownload = true;
                    dlg.Close();
                }
            };
            rightBtns.Children.Add(downloadBtn);

            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            dlg.Content = root;
            dlg.SourceInitialized += (_, _) => ApplyDarkTitleBar(dlg);
            dlg.Loaded += (_, _) =>
            {
                if (string.IsNullOrEmpty(userBox.Text)) userBox.Focus();
                else passBox.Focus();
            };
            dlg.ShowDialog();
            return triggerDownload;
        }

        private async Task CheckAndUpdateIlgAsync(bool manualTrigger, bool forceDownload = false)
        {
            if (_isUpdatingIlg) return;
            if (!manualTrigger &&
                (!string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase) || !_ilgAutoUpdate))
                return;

            if (!HasSavedIlgCredentials())
                return;

            string password = UnprotectSecret(_ilgPasswordProtected);
            if (string.IsNullOrEmpty(password))
            {
                if (manualTrigger)
                    StatusText.Text = "Saved ILGRadio password could not be decrypted. Please re-enter it in ILG LOGIN.";
                return;
            }

            string edition = NormalizeIlgEdition(_ilgEdition);
            string cachedPath = Path.Combine(ScheduleCacheDir, $"ilgradio-{edition.ToLowerInvariant()}.zip");

            _isUpdatingIlg = true;
            try
            {
                if (manualTrigger)
                {
                    if (UpdateIlgBtn != null) UpdateIlgBtn.IsEnabled = false;
                    StatusText.Text = $"Checking ilgradio.com for Version {edition} database...";
                }

                // Step 1: Discover the current season's download link(s) from the public A-B database page
                string pageHtml;
                using (var pageClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    pageClient.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL/1.3 (WS4ASE)");
                    pageHtml = await pageClient.GetStringAsync(IlgDownloadPageUrl);
                }

                var candidateUrls = ExtractIlgDownloadUrlsFromHtml(pageHtml, new Uri(IlgDownloadPageUrl), edition);
                if (candidateUrls.Count == 0)
                {
                    if (manualTrigger)
                        StatusText.Text = $"Could not locate Version {edition} ZIP link on ilgradio.com. Use LOAD ILG FILE... instead.";
                    return;
                }

                // Step 2: Download with user-supplied HTTP Basic / Digest credentials
                using var handler = new HttpClientHandler
                {
                    Credentials = new NetworkCredential(_ilgUsername, password),
                    PreAuthenticate = true,
                    AllowAutoRedirect = true
                };
                using var authClient = new HttpClient(handler)
                {
                    Timeout = TimeSpan.FromSeconds(60)
                };
                authClient.DefaultRequestHeaders.UserAgent.ParseAdd("710SWL/1.3 (WS4ASE)");

                bool sendIfModified = !forceDownload &&
                                      File.Exists(cachedPath) &&
                                      string.Equals(_lastIlgEdition, edition, StringComparison.OrdinalIgnoreCase) &&
                                      _lastIlgModifiedUtc.HasValue;

                foreach (Uri downloadUri in candidateUrls)
                {
                    try
                    {
                        if (manualTrigger)
                            StatusText.Text = $"Downloading {Path.GetFileName(downloadUri.AbsolutePath)} from ilgradio.com...";

                        using var req = new HttpRequestMessage(HttpMethod.Get, downloadUri);
                        if (sendIfModified && _lastIlgModifiedUtc.HasValue)
                            req.Headers.IfModifiedSince = _lastIlgModifiedUtc.Value;

                        HttpResponseMessage response = await authClient.SendAsync(req);

                        // Fallback for servers that require preemptive Basic auth without sending WWW-Authenticate
                        if (response.StatusCode == HttpStatusCode.Unauthorized && response.Headers.WwwAuthenticate.Count == 0)
                        {
                            response.Dispose();
                            using var retryReq = new HttpRequestMessage(HttpMethod.Get, downloadUri);
                            string basicToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_ilgUsername}:{password}"));
                            retryReq.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicToken);
                            if (sendIfModified && _lastIlgModifiedUtc.HasValue)
                                retryReq.Headers.IfModifiedSince = _lastIlgModifiedUtc.Value;
                            response = await authClient.SendAsync(retryReq);
                        }

                        using (response)
                        {
                            if (response.StatusCode == HttpStatusCode.NotModified)
                            {
                                if (manualTrigger)
                                {
                                    _customSchedulePath = cachedPath;
                                    _activeScheduleMode = "ILG";
                                    SaveSettings();
                                    LoadDefaultSchedule();
                                    StatusText.Text = $"ILGRadio (Ver. {edition}) is already up to date ({_allEntries.Count:N0} entries).";
                                }
                                return;
                            }

                            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                            {
                                StatusText.Text = $"ILGRadio login rejected (HTTP {(int)response.StatusCode}). Check username/password in ILG LOGIN.";
                                if (manualTrigger)
                                {
                                    var res = MessageBox.Show(
                                        $"ILGRadio rejected the login credentials (HTTP {(int)response.StatusCode}).\n\nWould you like to update your username and password now?",
                                        "ILGRadio Authentication Failed",
                                        MessageBoxButton.YesNo,
                                        MessageBoxImage.Warning);
                                    if (res == MessageBoxResult.Yes)
                                    {
                                        _isUpdatingIlg = false;
                                        if (UpdateIlgBtn != null) UpdateIlgBtn.IsEnabled = true;
                                        bool retry = ShowIlgCredentialsDialog();
                                        if (retry)
                                            await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
                                    }
                                }
                                return;
                            }

                            if (!response.IsSuccessStatusCode)
                                continue;

                            byte[] rawBytes = await response.Content.ReadAsByteArrayAsync();
                            bool isZip = rawBytes.Length >= 4 && rawBytes[0] == (byte)'P' && rawBytes[1] == (byte)'K';
                            if (!isZip)
                            {
                                string head = Encoding.Latin1.GetString(rawBytes, 0, Math.Min(rawBytes.Length, 400));
                                if (head.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
                                    head.Contains("<!doctype", StringComparison.OrdinalIgnoreCase))
                                    continue;
                            }

                            Directory.CreateDirectory(ScheduleCacheDir);
                            string tempPath = cachedPath + ".tmp";
                            await File.WriteAllBytesAsync(tempPath, rawBytes);
                            File.Move(tempPath, cachedPath, overwrite: true);

                            if (manualTrigger)
                                StatusText.Text = $"Parsing ILGRadio Ver. {edition} ({rawBytes.Length / 1024.0 / 1024.0:F1} MB)...";

                            var parsed = await Task.Run(() => LoadScheduleFromFilePath(cachedPath));
                            if (parsed.Count == 0)
                                continue;

                            _lastIlgEdition = edition;
                            _lastIlgModifiedUtc = response.Content.Headers.LastModified ?? DateTimeOffset.UtcNow;
                            _customSchedulePath = cachedPath;
                            if (manualTrigger)
                                _activeScheduleMode = "ILG";
                            SaveSettings();

                            if (string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase))
                            {
                                _allEntries = parsed;
                                RecalculateAllPaths();
                                UpdateFilteredList();

                                string stamp = _lastIlgModifiedUtc.Value.UtcDateTime.ToString("yyyy-MM-dd");
                                UpdateDbSourceIndicator($"ILGRadio (Ver. {edition})");
                                UpdateScheduleSourceUI();
                                StatusText.Text = $"Updated ILGRadio Ver. {edition} ({stamp}): {_allEntries.Count:N0} entries loaded.";
                            }
                            return;
                        }
                    }
                    catch
                    {
                        // Try next candidate ZIP format for this edition
                    }
                }

                if (manualTrigger)
                    StatusText.Text = $"Could not download ILGRadio Ver. {edition} from ilgradio.com. Keeping existing schedule ({_allEntries.Count:N0} entries).";
            }
            catch (Exception ex)
            {
                if (manualTrigger)
                    StatusText.Text = $"ILGRadio update failed: {ex.Message}";
            }
            finally
            {
                _isUpdatingIlg = false;
                if (manualTrigger && UpdateIlgBtn != null)
                    UpdateIlgBtn.IsEnabled = true;
            }
        }

        private void GridSquareBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing || GridSquareBox == null) return;
            ApplyGridSquare(GridSquareBox.Text, saveToDisk: true, refreshTable: true);
        }

        private void ApplyGridSquare(string rawGrid, bool saveToDisk, bool refreshTable)
        {
            if (TryParseMaidenhead(rawGrid, out double lat, out double lon, out string normalized))
            {
                _homeLatDeg = lat;
                _homeLonDeg = lon;
                _homeGrid = normalized;

                GridSquareBox.Foreground = Ft710WhiteFg;
                GridSquareBox.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8"));

                RecalculateAllPaths();
                if (saveToDisk) SaveSettings();
                if (refreshTable)
                {
                    StationsGrid.Items.Refresh();
                    UpdateFilteredList();
                }
            }
            else
            {
                GridSquareBox.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
                GridSquareBox.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F81818"));
            }
        }

        private static bool TryParseMaidenhead(string input, out double latDeg, out double lonDeg, out string normalized)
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

        private void RecalculateAllPaths()
        {
            foreach (var entry in _allEntries)
            {
                if (entry.TargetLat.HasValue && entry.TargetLon.HasValue)
                {
                    var (distStr, beamStr) = ComputePath(_homeLatDeg, _homeLonDeg, entry.TargetLat.Value, entry.TargetLon.Value);
                    entry.DistanceDisplay = distStr;
                    entry.BearingDisplay = beamStr;
                }
            }
        }

        private void RefreshPortsBtn_Click(object sender, RoutedEventArgs e)
        {
            string? current = PortCombo.SelectedItem as string;
            RefreshComPorts();
            if (!string.IsNullOrEmpty(current) && PortCombo.Items.Contains(current))
                PortCombo.SelectedItem = current;
            StatusText.Text = $"Scanned COM ports: {PortCombo.Items.Count} found.";
        }

        private void RefreshComPorts()
        {
            PortCombo.ItemsSource = SerialPort.GetPortNames().OrderBy(p => p).ToList();
            if (PortCombo.Items.Count > 0)
                PortCombo.SelectedIndex = 0;
        }

        private void LoadSettings()
        {
            try
            {
                string legacySettings = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FT710Monitor",
                    "settings.json");

                if (!File.Exists(SettingsPath) && File.Exists(legacySettings))
                {
                    Directory.CreateDirectory(AppDataDir);
                    File.Copy(legacySettings, SettingsPath, overwrite: false);
                }

                if (!File.Exists(SettingsPath)) return;

                string json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings == null) return;

                _savedComPort = settings.ComPort;
                _lastEibiSeason = settings.LastEibiSeason;
                _lastEibiModifiedUtc = settings.LastEibiModifiedUtc;
                _customSchedulePath = settings.CustomSchedulePath ?? "";
                _activeScheduleMode = string.IsNullOrWhiteSpace(settings.ActiveScheduleMode) ? "EIBI" : settings.ActiveScheduleMode;
                _activeBandBank = string.Equals(settings.BandBank, "HAM", StringComparison.OrdinalIgnoreCase) ? "HAM" : "SWL";
                _showFullBand = settings.ShowFullBand;
                _ilgUsername = settings.IlgUsername ?? "";
                _ilgPasswordProtected = settings.IlgPasswordProtected ?? "";
                _ilgEdition = NormalizeIlgEdition(settings.IlgEdition);
                _ilgAutoUpdate = settings.IlgAutoUpdate;
                _lastIlgModifiedUtc = settings.LastIlgModifiedUtc;
                _lastIlgEdition = settings.LastIlgEdition ?? "";
                _appAutoUpdate = settings.AppAutoUpdate;
                _skippedAppVersion = settings.SkippedAppVersion ?? "";

                if (!string.IsNullOrWhiteSpace(settings.ComPort) && PortCombo.Items.Contains(settings.ComPort))
                {
                    PortCombo.SelectedItem = settings.ComPort;
                }

                foreach (ComboBoxItem item in BaudCombo.Items)
                {
                    if (item.Content?.ToString() == settings.BaudRate)
                    {
                        BaudCombo.SelectedItem = item;
                        break;
                    }
                }

                foreach (ComboBoxItem item in ToleranceCombo.Items)
                {
                    if (item.Tag?.ToString() == settings.ToleranceKhz)
                    {
                        ToleranceCombo.SelectedItem = item;
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(settings.GridSquare))
                {
                    GridSquareBox.Text = settings.GridSquare;
                }

                IgnoreTimeCheck.IsChecked = settings.ShowAllHours;
                if (AppAutoUpdateCheck != null)
                    AppAutoUpdateCheck.IsChecked = _appAutoUpdate;

                _spectrumHeight = Math.Clamp(settings.SpectrumHeight > 0 ? settings.SpectrumHeight : DefaultSpectrumHeight, MinSpectrumHeight, MaxSpectrumHeight);
                _waterfallHeight = Math.Clamp(settings.WaterfallHeight > 0 ? settings.WaterfallHeight : DefaultWaterfallHeight, MinWaterfallHeight, MaxWaterfallHeight);
                if (SpectrumCanvas != null) SpectrumCanvas.Height = _spectrumHeight;
                if (WaterfallImage != null) WaterfallImage.Height = _waterfallHeight;

                _spectrumDecayLevel = Math.Clamp(settings.SpectrumDecay is >= 1 and <= 10 ? settings.SpectrumDecay : 6, 1, 10);
                if (SpectrumDecaySlider != null) SpectrumDecaySlider.Value = _spectrumDecayLevel;
                if (SpectrumDecayValueText != null) SpectrumDecayValueText.Text = _spectrumDecayLevel.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
            }
        }

        private void TryAutoConnectCat()
        {
            if (string.IsNullOrWhiteSpace(_savedComPort)) return;
            if (!PortCombo.Items.Contains(_savedComPort)) return;

            PortCombo.SelectedItem = _savedComPort;
            ConnectCat(_savedComPort, isAutoConnect: true);
        }

        private void SaveSettings()
        {
            if (_isInitializing) return;

            try
            {
                string currentPort = PortCombo.SelectedItem as string ?? "";
                if (!string.IsNullOrWhiteSpace(currentPort))
                    _savedComPort = currentPort;

                var settings = new AppSettings
                {
                    ComPort = _savedComPort,
                    BaudRate = (BaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400",
                    ToleranceKhz = (ToleranceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0",
                    GridSquare = _homeGrid,
                    ShowAllHours = IgnoreTimeCheck.IsChecked == true,
                    LastEibiSeason = _lastEibiSeason,
                    LastEibiModifiedUtc = _lastEibiModifiedUtc,
                    CustomSchedulePath = _customSchedulePath,
                    ActiveScheduleMode = _activeScheduleMode,
                    BandBank = _activeBandBank,
                    ShowFullBand = _showFullBand,
                    IlgUsername = _ilgUsername,
                    IlgPasswordProtected = _ilgPasswordProtected,
                    IlgEdition = _ilgEdition,
                    IlgAutoUpdate = _ilgAutoUpdate,
                    LastIlgModifiedUtc = _lastIlgModifiedUtc,
                    LastIlgEdition = _lastIlgEdition,
                    AppAutoUpdate = _appAutoUpdate,
                    SkippedAppVersion = _skippedAppVersion,
                    SpectrumHeight = _spectrumHeight,
                    WaterfallHeight = _waterfallHeight,
                    SpectrumDecay = _spectrumDecayLevel
                };

                Directory.CreateDirectory(AppDataDir);
                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
            }
        }

        private void LoadDefaultSchedule()
        {
            string season = GetCurrentEibiSeasonCode(DateTime.UtcNow);

            // 0. If user selected ILGRadio mode, load their saved file, local folder file, or built-in demo sample
            if (string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase))
            {
                string? ilgPath = (!string.IsNullOrWhiteSpace(_customSchedulePath) && File.Exists(_customSchedulePath))
                    ? _customSchedulePath
                    : FindLocalIlgFile();

                if (!string.IsNullOrWhiteSpace(ilgPath) && File.Exists(ilgPath))
                {
                    try
                    {
                        var parsed = LoadScheduleFromFilePath(ilgPath);
                        if (parsed.Count > 0)
                        {
                            _customSchedulePath = ilgPath;
                            _allEntries = parsed;
                            RecalculateAllPaths();
                            string customName = Path.GetFileName(ilgPath);
                            UpdateDbSourceIndicator(DetectSourceLabel(_allEntries, customName));
                            UpdateScheduleSourceUI();
                            StatusText.Text = $"Loaded {_allEntries.Count:N0} entries from {customName}.";
                            UpdateFilteredList();
                            return;
                        }
                    }
                    catch
                    {
                    }
                }

                // Fallback to built-in demo sample in ILGRadio CSV format
                if (TryLoadBuiltInIlgSample())
                    return;

                // If sample resource is unavailable, fall back cleanly to EiBi
                _activeScheduleMode = "EIBI";
                SaveSettings();
            }

            // 1. EiBi mode: check auto-downloaded EiBi cache in %LocalAppData%\710SWL\Schedules\
            string cachedSeasonPath = Path.Combine(ScheduleCacheDir, $"freq-{season}.txt");
            if (File.Exists(cachedSeasonPath))
            {
                try
                {
                    var parsed = LoadScheduleFromFilePath(cachedSeasonPath);
                    if (parsed.Count > 0)
                    {
                        _allEntries = parsed;
                        RecalculateAllPaths();
                        UpdateDbSourceIndicator($"EiBi (freq-{season}.txt)");
                        UpdateScheduleSourceUI();
                        StatusText.Text = $"Loaded {_allEntries.Count:N0} EiBi entries (freq-{season}.txt).";
                        UpdateFilteredList();
                        return;
                    }
                }
                catch
                {
                }
            }

            // 2. EiBi mode: check for a local EiBi schedule file next to the app (never ILGRadio files)
            string exeDir = AppContext.BaseDirectory;
            string[] eibiLocalCandidates = { $"freq-{season}.txt", $"bc-{season}.txt", "freq-b26.txt", "bc-b26.txt" };
            foreach (string candidate in eibiLocalCandidates)
            {
                string fullPath = Path.Combine(exeDir, candidate);
                if (File.Exists(fullPath))
                {
                    try
                    {
                        var parsed = LoadScheduleFromFilePath(fullPath);
                        if (parsed.Count > 0)
                        {
                            _allEntries = parsed;
                            RecalculateAllPaths();
                            UpdateDbSourceIndicator($"EiBi ({candidate})");
                            UpdateScheduleSourceUI();
                            StatusText.Text = $"Loaded {_allEntries.Count:N0} EiBi entries from {candidate}.";
                            UpdateFilteredList();
                            return;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            // 3. Fallback to built-in embedded EiBi schedule resource
            var assembly = Assembly.GetExecutingAssembly();
            string? resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n =>
                    n.EndsWith("freq-b26.txt", StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith("bc-b26.txt", StringComparison.OrdinalIgnoreCase));

            if (resourceName == null)
            {
                UpdateScheduleSourceUI();
                StatusText.Text = "No embedded EiBi schedule found. Click UPDATE EIBI or LOAD ILG FILE.";
                return;
            }

            try
            {
                using Stream? stream = assembly.GetManifestResourceStream(resourceName);
                if (stream == null) return;

                _allEntries = ParseScheduleStream(stream, resourceName);
                RecalculateAllPaths();
                UpdateDbSourceIndicator("EiBi (Built-in)");
                UpdateScheduleSourceUI();
                StatusText.Text = $"Loaded {_allEntries.Count:N0} built-in EiBi entries.";
                UpdateFilteredList();
            }
            catch (Exception ex)
            {
                UpdateScheduleSourceUI();
                StatusText.Text = $"Embedded schedule load failed: {ex.Message}";
            }
        }

        private bool TryLoadBuiltInIlgSample()
        {
            var assembly = Assembly.GetExecutingAssembly();
            string? sampleResource = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("ilgadata-sample.csv", StringComparison.OrdinalIgnoreCase));

            if (sampleResource == null)
                return false;

            try
            {
                using Stream? stream = assembly.GetManifestResourceStream(sampleResource);
                if (stream == null) return false;

                var parsed = ParseScheduleStream(stream, "ilgadata-sample.csv");
                if (parsed.Count == 0) return false;

                _allEntries = parsed;
                RecalculateAllPaths();
                UpdateDbSourceIndicator("ILGRadio (Demo Sample)");
                UpdateScheduleSourceUI();
                StatusText.Text = $"Loaded {_allEntries.Count:N0} built-in ILGRadio demo entries (click LOAD ILG FILE... to load your full database).";
                UpdateFilteredList();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<ScheduleEntry> LoadScheduleFromFilePath(string filePath)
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

            return ParseScheduleStream(fs, filePath);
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
                        parsed = ParseScheduleStream(entryStream, entry.Name);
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

        private static List<ScheduleEntry> FilterReceivableEntries(List<ScheduleEntry> entries)
        {
            const double minFreqKhz = MinFreqHz / 1000.0; // 30.0 kHz (FT-710 minimum RX)
            return entries.Where(e => e.FrequencyKhz >= minFreqKhz).ToList();
        }

        private static List<ScheduleEntry> ParseScheduleStream(Stream stream, string sourceName)
        {
            return FilterReceivableEntries(ParseScheduleStreamCore(stream, sourceName));
        }

        private static List<ScheduleEntry> ParseScheduleStreamCore(Stream stream, string sourceName)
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

        private void ConnectBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                DisconnectCat();
                return;
            }

            if (PortCombo.SelectedItem is not string portName)
            {
                StatusText.Text = "No COM port selected.";
                return;
            }

            ConnectCat(portName, isAutoConnect: false);
        }

        private void ConnectCat(string portName, bool isAutoConnect)
        {
            try
            {
                int baud = int.Parse(((ComboBoxItem)BaudCombo.SelectedItem).Content.ToString()!);
                _serialPort = new SerialPort(portName, baud, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 250,
                    WriteTimeout = 250,
                    NewLine = ";",
                    DtrEnable = false,
                    RtsEnable = true
                };
                _serialPort.Open();
                try
                {
                    // Enable FT4222 SPI scope output and CENTER scope mode on the FT-710
                    _serialPort.Write("EX040101;EX040200;");
                }
                catch { }
                _pollCounter = 0;
                _pollTimer.Start();
                _ft4222Service.Start();

                SaveSettings();

                ConnectBtn.Content = "DISCONNECT";
                ConnectBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F81818"));
                CatLed.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F81818"));
                CatBadgeText.Text = $"CAT ONLINE ({portName} @ {baud})";

                string prefix = isAutoConnect ? "Auto-connected" : "Connected";
                StatusText.Text = $"{prefix} to FT-710 on {portName} at {baud} bps ({_allEntries.Count:N0} entries loaded).";
            }
            catch (Exception ex)
            {
                _serialPort?.Dispose();
                _serialPort = null;
                if (!isAutoConnect)
                    StatusText.Text = $"Serial Error: {ex.Message}";
            }
        }

        private void DisconnectCat()
        {
            _pollTimer.Stop();
            _ft4222Service.Stop();
            _liveSpectrumBins = null;
            _smoothedSpectrumBins = null;
            UpdateWaterfallVisibility();
            if (_serialPort != null)
            {
                if (_serialPort.IsOpen) _serialPort.Close();
                _serialPort.Dispose();
                _serialPort = null;
            }
            UpdateSMeter(0);
            RenderSpectrumDisplay();
            ConnectBtn.Content = "CONNECT CAT";
            ConnectBtn.Foreground = Ft710WhiteFg;
            CatLed.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#555555"));
            CatBadgeText.Text = "CAT STANDBY";
            StatusText.Text = "CAT disconnected.";
        }

        private void SettingsToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsDrawerOpen(!_isSettingsOpen);
        }

        private void CloseSettingsBtn_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsDrawerOpen(false);
        }

        private void SettingsBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            SetSettingsDrawerOpen(false);
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (DirectFreqPanel != null && DirectFreqPanel.Visibility == Visibility.Visible)
                {
                    CloseDirectFreqEntry();
                    e.Handled = true;
                    return;
                }
                if (_isSettingsOpen)
                {
                    SetSettingsDrawerOpen(false);
                    e.Handled = true;
                    return;
                }
            }

            if (e.Key == Key.F &&
                Keyboard.Modifiers == ModifierKeys.None &&
                Keyboard.FocusedElement is not TextBox &&
                !_isSettingsOpen)
            {
                OpenDirectFreqEntry();
                e.Handled = true;
            }
        }

        private void SetSettingsDrawerOpen(bool open)
        {
            _isSettingsOpen = open;

            if (SettingsToggleBtn != null)
            {
                Brush activeBg = TryFindResource("Ft710BlueBadgeBrush") as Brush ?? ActiveKeyBg;
                Brush inactiveBg = TryFindResource("Ft710SoftKeyBrush") as Brush ?? InactiveKeyBg;
                SettingsToggleBtn.Background = open ? activeBg : inactiveBg;
                SettingsToggleBtn.BorderBrush = open ? ActiveKeyBorder : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8"));
            }

            if (open)
            {
                SettingsOverlay.Visibility = Visibility.Visible;
                var slideIn = new DoubleAnimation
                {
                    From = 360,
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(180),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                SettingsDrawerTransform.BeginAnimation(TranslateTransform.XProperty, slideIn);
            }
            else
            {
                var slideOut = new DoubleAnimation
                {
                    To = 360,
                    Duration = TimeSpan.FromMilliseconds(150),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                slideOut.Completed += (_, _) =>
                {
                    if (!_isSettingsOpen)
                    {
                        SettingsOverlay.Visibility = Visibility.Collapsed;
                    }
                };
                SettingsDrawerTransform.BeginAnimation(TranslateTransform.XProperty, slideOut);
            }
        }

        // =========================================================================
        // 1. DIRECT FREQUENCY ENTRY
        // =========================================================================

        private void DirectFreqBtn_Click(object sender, RoutedEventArgs e)
        {
            if (DirectFreqPanel.Visibility == Visibility.Visible)
                CloseDirectFreqEntry();
            else
                OpenDirectFreqEntry();
        }

        private void DirectFreqOpen_MouseDown(object sender, MouseButtonEventArgs e)
        {
            OpenDirectFreqEntry();
            e.Handled = true;
        }

        private void FreqDigitsPanel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                OpenDirectFreqEntry();
                e.Handled = true;
            }
        }

        private void OpenDirectFreqEntry()
        {
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
            DirectFreqBox.Text = (activeHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            FreqDigitsPanel.Visibility = Visibility.Hidden;
            DirectFreqPanel.Visibility = Visibility.Visible;
            DirectFreqBox.Focus();
            DirectFreqBox.SelectAll();
        }

        private void CloseDirectFreqEntry()
        {
            DirectFreqPanel.Visibility = Visibility.Collapsed;
            FreqDigitsPanel.Visibility = Visibility.Visible;
        }

        private void DirectFreqCancelBtn_Click(object sender, RoutedEventArgs e)
        {
            CloseDirectFreqEntry();
        }

        private void DirectFreqApplyBtn_Click(object sender, RoutedEventArgs e)
        {
            ApplyDirectFrequencyInput();
        }

        private void DirectFreqBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyDirectFrequencyInput();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CloseDirectFreqEntry();
                e.Handled = true;
            }
        }

        private void ApplyDirectFrequencyInput()
        {
            if (!TryParseFrequencyInput(DirectFreqBox.Text, out long freqHz))
            {
                StatusText.Text = "Invalid frequency. Enter kHz (e.g. 9420) or MHz (e.g. 9.420 or 7.355.000) between 30 kHz and 75 MHz.";
                DirectFreqBox.SelectAll();
                DirectFreqBox.Focus();
                return;
            }

            CloseDirectFreqEntry();
            TuneActiveVfo(freqHz, GetDefaultModeForFrequency(freqHz), sourceDescription: "direct entry");
        }

        private static bool TryParseFrequencyInput(string raw, out long freqHz)
        {
            freqHz = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = raw.Trim().ToLowerInvariant().Replace(",", ".").Replace(" ", "");
            bool forceMhz = false;
            bool forceKhz = false;
            bool forceHz = false;

            if (cleaned.EndsWith("mhz")) { forceMhz = true; cleaned = cleaned[..^3]; }
            else if (cleaned.EndsWith("khz")) { forceKhz = true; cleaned = cleaned[..^3]; }
            else if (cleaned.EndsWith("hz")) { forceHz = true; cleaned = cleaned[..^2]; }
            else if (cleaned.EndsWith("m")) { forceMhz = true; cleaned = cleaned[..^1]; }
            else if (cleaned.EndsWith("k")) { forceKhz = true; cleaned = cleaned[..^1]; }

            // Handle FT-710 dotted notation such as "7.355.000" or "14.074.500"
            string[] dotParts = cleaned.Split('.');
            if (dotParts.Length == 3 &&
                long.TryParse(dotParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long mhzPart) &&
                long.TryParse(dotParts[1].PadRight(3, '0')[..3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long khzPart) &&
                long.TryParse(dotParts[2].PadRight(3, '0')[..3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long hzPart))
            {
                long candidate = mhzPart * 1_000_000 + khzPart * 1_000 + hzPart;
                if (candidate >= MinFreqHz && candidate <= MaxFreqHz)
                {
                    freqHz = candidate;
                    return true;
                }
                return false;
            }

            if (!double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
                return false;

            double hzVal;
            if (forceHz)
                hzVal = value;
            else if (forceMhz)
                hzVal = value * 1_000_000.0;
            else if (forceKhz)
                hzVal = value * 1_000.0;
            else if (value <= 75.0)
                hzVal = value * 1_000_000.0; // e.g. 7.355 or 14.074 -> MHz
            else if (value <= 75_000.0)
                hzVal = value * 1_000.0;     // e.g. 9420 or 5900.5 -> kHz
            else
                hzVal = value;               // raw Hz

            long rounded = (long)Math.Round(hzVal);
            if (rounded < MinFreqHz || rounded > MaxFreqHz)
                return false;

            freqHz = rounded;
            return true;
        }

        private void TuneActiveVfo(long freqHz, string? modeName, string sourceDescription)
        {
            freqHz = Math.Clamp(freqHz, MinFreqHz, MaxFreqHz);
            string vfoLabel = _isVfoBActive ? "VFO-B" : "VFO-A";
            char? modeCode = string.IsNullOrWhiteSpace(modeName) ? null : EncodeYaesuMode(modeName);

            if (_isVfoBActive)
            {
                _freqBHz = freqHz;
                if (!string.IsNullOrWhiteSpace(modeName)) _modeB = modeName;
            }
            else
            {
                _freqAHz = freqHz;
                if (!string.IsNullOrWhiteSpace(modeName)) _modeA = modeName;
            }

            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                    string freqCmd = _isVfoBActive ? $"FB{freqHz:D9};" : $"FA{freqHz:D9};";
                    string modeCmd = modeCode.HasValue ? $"MD0{modeCode.Value};" : "";
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(freqCmd + modeCmd);
                    string modeSuffix = string.IsNullOrWhiteSpace(modeName) ? "" : $" {modeName}";
                    StatusText.Text = $"Tuned {vfoLabel} to {FormatFt710Frequency(freqHz)} MHz{modeSuffix} ({sourceDescription}).";
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"Failed to tune FT-710: {ex.Message}";
                }
            }
            else
            {
                string modeSuffix = string.IsNullOrWhiteSpace(modeName) ? "" : $" {modeName}";
                StatusText.Text = $"Preview {vfoLabel}: {FormatFt710Frequency(freqHz)} MHz{modeSuffix} ({sourceDescription}) — connect CAT to tune FT-710.";
            }

            RefreshVfoDisplay();
        }

        // =========================================================================
        // 2. FT-710 QUICK RECEIVER CONTROLS (ATT / IPO / NB / DNR / AGC)
        // =========================================================================

        private void RxAttBtn_Click(object sender, RoutedEventArgs e)
        {
            _rxAttLevel = (_rxAttLevel + 1) % 4; // 0: OFF, 1: 6dB, 2: 12dB, 3: 18dB
            SendRxCatCommand($"RA0{_rxAttLevel};", $"RF Attenuator set to {FormatAttLabel(_rxAttLevel)}");
            UpdateRxButtonsUI();
        }

        private void RxIpoBtn_Click(object sender, RoutedEventArgs e)
        {
            _rxIpoLevel = (_rxIpoLevel + 1) % 3; // 0: IPO, 1: AMP1, 2: AMP2
            SendRxCatCommand($"PA0{_rxIpoLevel};", $"Preamp / IPO set to {FormatIpoLabel(_rxIpoLevel)}");
            UpdateRxButtonsUI();
        }

        private void RxNbBtn_Click(object sender, RoutedEventArgs e)
        {
            _rxNbOn = !_rxNbOn;
            SendRxCatCommand($"NB0{(_rxNbOn ? 1 : 0)};", $"Noise Blanker {(_rxNbOn ? "ON" : "OFF")}");
            UpdateRxButtonsUI();
        }

        private void RxNrBtn_Click(object sender, RoutedEventArgs e)
        {
            _rxNrOn = !_rxNrOn;
            SendRxCatCommand($"NR0{(_rxNrOn ? 1 : 0)};", $"Digital Noise Reduction {(_rxNrOn ? "ON" : "OFF")}");
            UpdateRxButtonsUI();
        }

        private void RxAgcBtn_Click(object sender, RoutedEventArgs e)
        {
            // Cycle: AUTO (4) -> FAST (1) -> MID (2) -> SLOW (3) -> OFF (0) -> AUTO (4)
            _rxAgcMode = _rxAgcMode switch
            {
                4 => 1,
                1 => 2,
                2 => 3,
                3 => 0,
                _ => 4
            };
            SendRxCatCommand($"GT0{_rxAgcMode};", $"AGC set to {FormatAgcLabel(_rxAgcMode)}");
            UpdateRxButtonsUI();
        }

        private void SendRxCatCommand(string catCommand, string actionDescription)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(catCommand);
                    StatusText.Text = $"FT-710: {actionDescription}.";
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"RX command failed: {ex.Message}";
                }
            }
            else
            {
                StatusText.Text = $"Preview: {actionDescription} — connect CAT to control FT-710.";
            }
        }

        private void UpdateRxButtonsUI()
        {
            if (RxAttBtn == null) return;

            RxAttValueText.Text = FormatAttLabel(_rxAttLevel);
            RxIpoValueText.Text = FormatIpoLabel(_rxIpoLevel);
            RxNbValueText.Text = _rxNbOn ? "ON" : "OFF";
            RxNrValueText.Text = _rxNrOn ? "ON" : "OFF";
            RxAgcValueText.Text = FormatAgcLabel(_rxAgcMode);

            ApplyKeyHighlight(RxAttBtn, _rxAttLevel > 0);
            ApplyKeyHighlight(RxIpoBtn, _rxIpoLevel > 0);
            ApplyKeyHighlight(RxNbBtn, _rxNbOn);
            ApplyKeyHighlight(RxNrBtn, _rxNrOn);
            ApplyKeyHighlight(RxAgcBtn, _rxAgcMode == 0);
        }

        private static string FormatAttLabel(int level) => level switch
        {
            1 => "6dB",
            2 => "12dB",
            3 => "18dB",
            _ => "OFF"
        };

        private static string FormatIpoLabel(int level) => level switch
        {
            1 => "AMP1",
            2 => "AMP2",
            _ => "IPO"
        };

        private static string FormatAgcLabel(int mode) => mode switch
        {
            0 => "OFF",
            1 => "FAST",
            2 => "MID",
            3 => "SLOW",
            _ => "AUTO"
        };

        private void ReadRxControls()
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;

            try
            {
                _serialPort.DiscardInBuffer();
                _serialPort.Write("RA0;PA0;NB0;NR0;GT0;");

                for (int i = 0; i < 5; i++)
                {
                    if (_serialPort.BytesToRead == 0)
                        System.Threading.Thread.Sleep(10);

                    string resp = _serialPort.ReadTo(";");
                    if (resp.StartsWith("RA0") && resp.Length >= 4 && int.TryParse(resp.Substring(3, 1), out int att))
                    {
                        _rxAttLevel = Math.Clamp(att, 0, 3);
                    }
                    else if (resp.StartsWith("PA0") && resp.Length >= 4 && int.TryParse(resp.Substring(3, 1), out int ipo))
                    {
                        _rxIpoLevel = Math.Clamp(ipo, 0, 2);
                    }
                    else if (resp.StartsWith("NB0") && resp.Length >= 4)
                    {
                        _rxNbOn = resp[3] != '0';
                    }
                    else if (resp.StartsWith("NR0") && resp.Length >= 4)
                    {
                        _rxNrOn = resp[3] != '0';
                    }
                    else if (resp.StartsWith("GT0") && resp.Length >= 4 && int.TryParse(resp.Substring(3, 1), out int agc))
                    {
                        _rxAgcMode = agc >= 4 ? 4 : Math.Clamp(agc, 0, 3);
                    }
                }

                UpdateRxButtonsUI();
            }
            catch (TimeoutException)
            {
            }
        }

        // =========================================================================
        // 3. FAVORITE STATIONS, SEARCH, FULL-BAND VIEW & BOTTOM QUICK FILTERS
        // =========================================================================

        private void LoadFavorites()
        {
            try
            {
                if (File.Exists(FavoritesPath))
                {
                    string json = File.ReadAllText(FavoritesPath);
                    var loaded = JsonSerializer.Deserialize<List<FavoriteStation>>(json);
                    if (loaded != null)
                    {
                        _favorites = loaded;
                        return;
                    }
                }
            }
            catch
            {
            }

            // Seed helpful default SWL time & frequency reference beacons on first launch
            _favorites = new List<FavoriteStation>
            {
                new() { FrequencyKhz = 5000.0, Mode = "AM", Name = "WWV / WWVH Time Signal", Notes = "Fort Collins CO / Kauai HI — 5 MHz" },
                new() { FrequencyKhz = 7850.0, Mode = "USB", Name = "CHU Canada Time Signal", Notes = "Ottawa, Canada — 7.850 MHz" },
                new() { FrequencyKhz = 10000.0, Mode = "AM", Name = "WWV / WWVH Time Signal", Notes = "Fort Collins CO / Kauai HI — 10 MHz" },
                new() { FrequencyKhz = 15000.0, Mode = "AM", Name = "WWV / WWVH Time Signal", Notes = "Fort Collins CO / Kauai HI — 15 MHz" }
            };
            SaveFavorites();
        }

        private void SaveFavorites()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                string json = JsonSerializer.Serialize(_favorites, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(FavoritesPath, json);
            }
            catch
            {
            }
        }

        private void TabScheduleBtn_Click(object sender, RoutedEventArgs e)
        {
            ApplyActiveViewTab(showFavorites: false);
        }

        private void TabFavoritesBtn_Click(object sender, RoutedEventArgs e)
        {
            ApplyActiveViewTab(showFavorites: true);
        }

        private void ApplyActiveViewTab(bool showFavorites)
        {
            _showingFavorites = showFavorites;

            if (StationsGrid != null && FavoritesGrid != null)
            {
                StationsGrid.Visibility = showFavorites ? Visibility.Collapsed : Visibility.Visible;
                FavoritesGrid.Visibility = showFavorites ? Visibility.Visible : Visibility.Collapsed;
            }

            if (RemoveFavoriteBtn != null)
                RemoveFavoriteBtn.Visibility = showFavorites ? Visibility.Visible : Visibility.Collapsed;

            if (TabScheduleBtn != null && TabFavoritesBtn != null)
            {
                ApplyKeyHighlight(TabScheduleBtn, !showFavorites);
                ApplyKeyHighlight(TabFavoritesBtn, showFavorites);
            }

            if (showFavorites)
                RefreshFavoritesGrid();
            else
                UpdateFilteredList();
        }

        private void RefreshFavoritesGrid()
        {
            if (FavoritesGrid == null) return;

            string query = SearchBox?.Text?.Trim() ?? "";
            var filtered = _favorites
                .Where(f => string.IsNullOrEmpty(query) ||
                            f.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            f.Notes.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            f.Mode.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            f.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.FrequencyKhz)
                .ToList();

            FavoritesGrid.ItemsSource = filtered;
            if (StationCountText != null)
                StationCountText.Text = $"{filtered.Count} favorite{(filtered.Count == 1 ? "" : "s")}";
        }

        private void AddFavoriteBtn_Click(object sender, RoutedEventArgs e)
        {
            // If a schedule station row is selected while on Schedule tab, save it directly
            if (!_showingFavorites && StationsGrid.SelectedItem is ScheduleEntry entry)
            {
                bool exists = _favorites.Any(f =>
                    Math.Abs(f.FrequencyKhz - entry.FrequencyKhz) < 0.05 &&
                    string.Equals(f.Name, entry.StationName, StringComparison.OrdinalIgnoreCase));

                if (exists)
                {
                    StatusText.Text = $"{entry.StationName} ({entry.FrequencyKhz:F1} kHz) is already in Favorites.";
                    return;
                }

                string notes = string.Join(" | ", new[] { entry.Language, entry.TransmitterSite, entry.TimeWindow }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));

                _favorites.Add(new FavoriteStation
                {
                    FrequencyKhz = entry.FrequencyKhz,
                    Mode = "AM",
                    Name = string.IsNullOrWhiteSpace(entry.StationName) ? $"{entry.FrequencyKhz:F1} kHz" : entry.StationName,
                    Notes = notes
                });
                SaveFavorites();
                StatusText.Text = $"Saved {entry.StationName} ({entry.FrequencyKhz:F1} kHz AM) to Favorites.";
                return;
            }

            ShowAddFavoriteDialog();
        }

        private void ShowAddFavoriteDialog()
        {
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
            string activeMode = _isVfoBActive ? _modeB : _modeA;

            var dlg = new Window
            {
                Title = "Save Favorite Station",
                Width = 420,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Black,
                Foreground = Ft710WhiteFg
            };

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock
            {
                Text = $"SAVE FAVORITE ({activeHz / 1000.0:F1} kHz • {activeMode})",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000")),
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 12)
            });

            root.Children.Add(new TextBlock { Text = "Station / Bookmark Name:", Foreground = Brushes.LightGray, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
            var nameBox = new TextBox
            {
                Text = $"{activeHz / 1000.0:F1} kHz {activeMode}",
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#080408")),
                Foreground = Ft710WhiteFg,
                CaretBrush = Ft710WhiteFg,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8")),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(nameBox);

            root.Children.Add(new TextBlock { Text = "Notes (optional):", Foreground = Brushes.LightGray, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
            var notesBox = new TextBox
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#080408")),
                Foreground = Ft710WhiteFg,
                CaretBrush = Ft710WhiteFg,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#464646")),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(notesBox);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancelBtn = new Button { Content = "CANCEL", Width = 90, Margin = new Thickness(0, 0, 8, 0), Style = (Style)FindResource("FtSoftKeyButton"), Padding = new Thickness(10, 5, 10, 5), FontSize = 12.5 };
            var saveBtn = new Button { Content = "SAVE", Width = 90, Style = (Style)FindResource("FtSoftKeyButton"), Padding = new Thickness(10, 5, 10, 5), FontSize = 12.5, BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8")) };

            cancelBtn.Click += (_, _) => dlg.DialogResult = false;
            saveBtn.Click += (_, _) => dlg.DialogResult = true;
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            root.Children.Add(btnRow);

            dlg.Content = root;
            dlg.SourceInitialized += (_, _) => ApplyDarkTitleBar(dlg);
            dlg.Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };

            if (dlg.ShowDialog() == true)
            {
                string favName = string.IsNullOrWhiteSpace(nameBox.Text) ? $"{activeHz / 1000.0:F1} kHz" : nameBox.Text.Trim();
                _favorites.Add(new FavoriteStation
                {
                    FrequencyKhz = Math.Round(activeHz / 1000.0, 3),
                    Mode = activeMode,
                    Name = favName,
                    Notes = notesBox.Text.Trim()
                });
                SaveFavorites();
                if (_showingFavorites) RefreshFavoritesGrid();
                StatusText.Text = $"Saved favorite: {favName} ({activeHz / 1000.0:F1} kHz {activeMode}).";
            }
        }

        private void RemoveFavoriteBtn_Click(object sender, RoutedEventArgs e)
        {
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav)
            {
                StatusText.Text = "Select a favorite row first to remove it.";
                return;
            }

            _favorites.Remove(fav);
            SaveFavorites();
            RefreshFavoritesGrid();
            StatusText.Text = $"Removed favorite: {fav.Name} ({fav.FrequencyKhz:F1} kHz).";
        }

        private void FavoritesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
        }

        private static bool IsClickInsideDataGridRow(object? originalSource)
        {
            DependencyObject? dep = originalSource as DependencyObject;
            while (dep != null)
            {
                if (dep is DataGridRow)
                    return true;
                if (dep is System.Windows.Controls.Primitives.DataGridColumnHeader)
                    return false;
                dep = VisualTreeHelper.GetParent(dep);
            }
            return false;
        }

        private void FavoritesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsClickInsideDataGridRow(e.OriginalSource)) return;
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav) return;
            long freqHz = (long)Math.Round(fav.FrequencyKhz * 1000.0);
            TuneActiveVfo(freqHz, fav.Mode, fav.Name);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (_showingFavorites)
                RefreshFavoritesGrid();
            else
                UpdateFilteredList();
        }

        private void ClearSearchBtn_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Text = "";
            SearchBox.Focus();
        }

        private void FullBandBtn_Click(object sender, RoutedEventArgs e)
        {
            _showFullBand = !_showFullBand;
            if (_showingFavorites && _showFullBand)
                ApplyActiveViewTab(showFavorites: false);

            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void QuickSpanBtn_Click(object sender, RoutedEventArgs e)
        {
            if (ToleranceCombo == null || ToleranceCombo.Items.Count == 0) return;
            ToleranceCombo.SelectedIndex = (ToleranceCombo.SelectedIndex + 1) % ToleranceCombo.Items.Count;
        }

        private void QuickAllHoursBtn_Click(object sender, RoutedEventArgs e)
        {
            if (IgnoreTimeCheck == null) return;
            IgnoreTimeCheck.IsChecked = !(IgnoreTimeCheck.IsChecked == true);
        }

        private void UpdateQuickFilterButtons()
        {
            if (FullBandBtn != null)
            {
                ApplyKeyHighlight(FullBandBtn, _showFullBand);
            }

            if (QuickSpanBtn != null && ToleranceCombo?.SelectedItem is ComboBoxItem spanItem)
            {
                string spanVal = spanItem.Tag?.ToString() ?? "0";
                QuickSpanBtn.Content = $"SPAN: ±{spanVal} kHz";
                ApplyKeyHighlight(QuickSpanBtn, spanVal != "0" && !_showFullBand);
            }

            if (QuickAllHoursBtn != null && IgnoreTimeCheck != null)
            {
                bool allHours = IgnoreTimeCheck.IsChecked == true;
                QuickAllHoursBtn.Content = allHours ? "All day" : "Current";
                if (allHours)
                {
                    QuickAllHoursBtn.Background = AmberBankBg;
                    QuickAllHoursBtn.BorderBrush = AmberBankBorder;
                    QuickAllHoursBtn.Foreground = Ft710WhiteFg;
                }
                else
                {
                    ApplyKeyHighlight(QuickAllHoursBtn, isActive: false);
                }
            }
        }

        private bool TryGetActiveBandRange(long activeHz, out double minKhz, out double maxKhz, out string bandLabel)
        {
            minKhz = 0;
            maxKhz = 0;
            bandLabel = "";

            // Prefer currently selected band bank first, then fall back to the other bank
            var panels = _activeBandBank == "HAM"
                ? new[] { HamBandsPanel, SwlBandsPanel }
                : new[] { SwlBandsPanel, HamBandsPanel };

            foreach (var panel in panels)
            {
                if (panel == null) continue;
                foreach (UIElement child in panel.Children)
                {
                    if (child is not Button btn || btn.Tag is not string tag) continue;
                    string[] parts = tag.Split('|');

                    if (parts[0] == "SWL" && parts.Length >= 5 &&
                        long.TryParse(parts[2], out long sMin) &&
                        long.TryParse(parts[3], out long sMax) &&
                        activeHz >= sMin && activeHz <= sMax)
                    {
                        minKhz = sMin / 1000.0;
                        maxKhz = sMax / 1000.0;
                        bandLabel = parts[4];
                        return true;
                    }

                    if (parts[0] == "HAM" && parts.Length >= 6 && parts[5] != "GEN" &&
                        long.TryParse(parts[3], out long hMin) &&
                        long.TryParse(parts[4], out long hMax) &&
                        activeHz >= hMin && activeHz <= hMax)
                    {
                        minKhz = hMin / 1000.0;
                        maxKhz = hMax / 1000.0;
                        bandLabel = parts[5];
                        return true;
                    }
                }
            }

            return false;
        }

        private void ActiveVfoCard_MouseDown(object sender, MouseButtonEventArgs e)
        {
            SwapVfoBtn_Click(sender, e);
        }

        private void SwapVfoBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                StatusText.Text = "Connect CAT first to switch between VFO-A and VFO-B.";
                return;
            }

            try
            {
                _pollTimer.Stop();
                _serialPort.DiscardInBuffer();
                _serialPort.Write("SV;");
                System.Threading.Thread.Sleep(45);
                ReadRadioState();
                _pollTimer.Start();

                string activeName = _isVfoBActive ? "VFO-B" : "VFO-A";
                long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
                StatusText.Text = $"Active tuner switched to {activeName} ({FormatFt710Frequency(activeHz)} MHz).";
            }
            catch (Exception ex)
            {
                _pollTimer.Start();
                StatusText.Text = $"VFO switch failed: {ex.Message}";
            }
        }

        private void FreqDigit_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is not FrameworkElement el ||
                !long.TryParse(el.Tag?.ToString(), out long stepHz))
            {
                return;
            }

            e.Handled = true;

            int steps = e.Delta / Mouse.MouseWheelDeltaForOneLine;
            if (steps == 0 && e.Delta != 0)
                steps = Math.Sign(e.Delta);
            if (steps == 0)
                return;

            StepActiveVfoByHz(steps * stepHz, FormatStepLabel(stepHz));
        }

        private void StepActiveVfoByHz(long deltaHz, string stepLabel)
        {
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
            long newFreqHz = Math.Clamp(activeHz + deltaHz, MinFreqHz, MaxFreqHz);
            if (newFreqHz == activeHz)
                return;

            if (_isVfoBActive)
                _freqBHz = newFreqHz;
            else
                _freqAHz = newFreqHz;

            string vfoLabel = _isVfoBActive ? "VFO-B" : "VFO-A";

            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                    string catCommand = _isVfoBActive
                        ? $"FB{newFreqHz:D9};"
                        : $"FA{newFreqHz:D9};";
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(catCommand);
                    StatusText.Text = $"Tuned {vfoLabel} to {FormatFt710Frequency(newFreqHz)} MHz ({stepLabel} step).";
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"Frequency tune failed: {ex.Message}";
                }
            }
            else
            {
                StatusText.Text = $"Preview {vfoLabel}: {FormatFt710Frequency(newFreqHz)} MHz ({stepLabel} step) — connect CAT to tune FT-710.";
            }

            RefreshVfoDisplay();
        }

        private static string FormatStepLabel(long stepHz) => stepHz switch
        {
            >= 1_000_000 => $"{stepHz / 1_000_000} MHz",
            >= 1_000 => $"{stepHz / 1_000} kHz",
            _ => $"{stepHz} Hz"
        };

        private void BandBankSwlBtn_Click(object sender, RoutedEventArgs e)
        {
            ApplyBandBank("SWL", saveToDisk: true);
        }

        private void BandBankHamBtn_Click(object sender, RoutedEventArgs e)
        {
            ApplyBandBank("HAM", saveToDisk: true);
        }

        private void ApplyBandBank(string bank, bool saveToDisk)
        {
            bool isHam = string.Equals(bank, "HAM", StringComparison.OrdinalIgnoreCase);
            _activeBandBank = isHam ? "HAM" : "SWL";

            if (SwlBandsPanel != null && HamBandsPanel != null)
            {
                SwlBandsPanel.Visibility = isHam ? Visibility.Collapsed : Visibility.Visible;
                HamBandsPanel.Visibility = isHam ? Visibility.Visible : Visibility.Collapsed;
            }

            if (BandBankSwlBtn != null && BandBankHamBtn != null)
            {
                Brush inactiveBg = TryFindResource("Ft710SoftKeyBrush") as Brush ?? InactiveKeyBg;

                BandBankSwlBtn.Background = isHam ? inactiveBg : AmberBankBg;
                BandBankSwlBtn.BorderBrush = isHam ? InactiveKeyBorder : AmberBankBorder;
                BandBankSwlBtn.Foreground = isHam ? InactiveKeyFg : Ft710WhiteFg;

                BandBankHamBtn.Background = isHam ? AmberBankBg : inactiveBg;
                BandBankHamBtn.BorderBrush = isHam ? AmberBankBorder : InactiveKeyBorder;
                BandBankHamBtn.Foreground = isHam ? Ft710WhiteFg : InactiveKeyFg;
            }

            UpdateBandButtonHighlights();
            if (saveToDisk) SaveSettings();
        }

        private void BandBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string tag)
                return;

            string[] parts = tag.Split('|');
            if (parts.Length < 5)
                return;

            string bankType = parts[0];
            string vfoLabel = _isVfoBActive ? "VFO-B" : "VFO-A";

            if (bankType == "SWL")
            {
                if (!long.TryParse(parts[1], out long freqHz))
                    return;

                string bandLabel = parts[4];

                if (_isVfoBActive)
                {
                    _freqBHz = freqHz;
                    _modeB = "AM";
                }
                else
                {
                    _freqAHz = freqHz;
                    _modeA = "AM";
                }

                if (_serialPort != null && _serialPort.IsOpen)
                {
                    try
                    {
                        _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                        string catCommand = _isVfoBActive
                            ? $"FB{freqHz:D9};MD05;"
                            : $"FA{freqHz:D9};MD05;";
                        _serialPort.DiscardInBuffer();
                        _serialPort.Write(catCommand);
                        StatusText.Text = $"Switched {vfoLabel} to {bandLabel} SWL band ({FormatFt710Frequency(freqHz)} MHz AM).";
                    }
                    catch (Exception ex)
                    {
                        StatusText.Text = $"Band change failed: {ex.Message}";
                    }
                }
                else
                {
                    StatusText.Text = $"Preview {bandLabel} SWL band ({FormatFt710Frequency(freqHz)} MHz AM) — connect CAT to tune FT-710.";
                }

                RefreshVfoDisplay();
            }
            else if (bankType == "HAM" && parts.Length >= 7)
            {
                string bsCode = parts[1];
                if (!long.TryParse(parts[2], out long fallbackHz))
                    return;

                string bandLabel = parts[5];
                string fallbackMode = parts[6];

                if (_serialPort != null && _serialPort.IsOpen)
                {
                    try
                    {
                        _pollTimer.Stop();
                        _serialPort.DiscardInBuffer();
                        _serialPort.Write($"BS{bsCode};");
                        System.Threading.Thread.Sleep(55);
                        ReadRadioState();
                        _pollTimer.Start();

                        long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
                        StatusText.Text = $"Switched FT-710 to {bandLabel} band ({FormatFt710Frequency(activeHz)} MHz).";
                    }
                    catch (Exception ex)
                    {
                        _pollTimer.Start();
                        StatusText.Text = $"Band change failed: {ex.Message}";
                    }
                }
                else
                {
                    if (_isVfoBActive)
                    {
                        _freqBHz = fallbackHz;
                        _modeB = fallbackMode;
                    }
                    else
                    {
                        _freqAHz = fallbackHz;
                        _modeA = fallbackMode;
                    }

                    RefreshVfoDisplay();
                    StatusText.Text = $"Preview {bandLabel} band ({FormatFt710Frequency(fallbackHz)} MHz {fallbackMode}) — connect CAT to switch FT-710 band.";
                }
            }
        }

        private void ModeBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string tag)
                return;

            string[] parts = tag.Split('|');
            if (parts.Length < 2 || string.IsNullOrEmpty(parts[0]))
                return;

            char modeCode = parts[0][0];
            string modeName = parts[1];
            string vfoLabel = _isVfoBActive ? "VFO-B" : "VFO-A";

            if (_isVfoBActive)
                _modeB = modeName;
            else
                _modeA = modeName;

            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                    string catCommand = $"MD0{modeCode};";
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(catCommand);
                    StatusText.Text = $"Set {vfoLabel} mode to {modeName}.";
                }
                catch (Exception ex)
                {
                    StatusText.Text = $"Mode change failed: {ex.Message}";
                }
            }
            else
            {
                StatusText.Text = $"Preview {vfoLabel} mode: {modeName} — connect CAT to change FT-710 mode.";
            }

            RefreshVfoDisplay();
        }

        private void StationsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
        }

        private void StationsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsClickInsideDataGridRow(e.OriginalSource)) return;
            if (StationsGrid.SelectedItem is not ScheduleEntry entry) return;
            long freqHz = (long)Math.Round(entry.FrequencyKhz * 1000.0);
            TuneActiveVfo(freqHz, GetDefaultModeForFrequency(freqHz), entry.StationName);
        }

        private void LocationCell_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not ScheduleEntry entry)
                return;

            string? url = entry.GoogleMapsUrl;
            if (string.IsNullOrWhiteSpace(url))
                return;

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                e.Handled = true;
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Could not open Google Maps: {ex.Message}";
            }
        }

        private void DxTimerBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_dxCatchWindow != null && _dxCatchWindow.IsLoaded)
            {
                _dxCatchWindow.RefreshSchedule(new List<ScheduleEntry>(_allEntries));
                if (_dxCatchWindow.WindowState == WindowState.Minimized)
                    _dxCatchWindow.WindowState = WindowState.Normal;
                _dxCatchWindow.Activate();
                return;
            }

            _dxCatchWindow = new DxCatchWindow(
                new List<ScheduleEntry>(_allEntries),
                _dxTimers,
                (freqHz, mode, label) => TuneActiveVfo(freqHz, mode, label),
                UpdateDxTimerButtonBadge)
            {
                Owner = this
            };
            _dxCatchWindow.Closed += (_, _) => _dxCatchWindow = null;
            _dxCatchWindow.Show();
        }

        private void ProcessDxTimers(DateTime utcNow)
        {
            if (_dxTimers.Count == 0) return;
            int nowMin = utcNow.Hour * 60 + utcNow.Minute;
            bool changed = false;

            foreach (var timer in _dxTimers.ToList())
            {
                if (!timer.IsArmed || timer.TargetMinuteUtc != nowMin)
                    continue;
                if (timer.LastFiredUtcDate.HasValue && timer.LastFiredUtcDate.Value.Date == utcNow.Date)
                    continue;

                timer.LastFiredUtcDate = utcNow.Date;
                timer.IsArmed = false;
                timer.StatusText = $"TUNED @ {utcNow:HH:mm}Z";
                long freqHz = (long)Math.Round(timer.FrequencyKhz * 1000.0);
                TuneActiveVfo(freqHz, timer.Mode, $"DX Timer: {timer.Label}");
                changed = true;
            }

            if (changed)
                UpdateDxTimerButtonBadge();
        }

        private void UpdateDxTimerButtonBadge()
        {
            if (DxTimerBtn == null) return;
            int armedCount = _dxTimers.Count(t => t.IsArmed);
            DxTimerBtn.Content = armedCount > 0 ? $"DX TIMER ({armedCount})" : "DX TIMER";
            DxTimerBtn.BorderBrush = armedCount > 0 ? AmberBankBorder : InactiveKeyBorder;
            DxTimerBtn.Foreground = armedCount > 0 ? AmberBankBorder : InactiveKeyFg;
        }

        private void PollRadio_Tick(object? sender, EventArgs e)
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;
            if (DateTime.UtcNow < _suppressPollUntilUtc) return;

            try
            {
                ReadRadioState();
            }
            catch (TimeoutException)
            {
            }
            catch (Exception ex)
            {
                DisconnectCat();
                StatusText.Text = $"CAT Lost: {ex.Message}";
            }
        }

        private void ReadRadioState()
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;

            _serialPort.DiscardInBuffer();
            _serialPort.Write("VS;FA;MD0;FB;MD1;SM0;");

            string? mainMode = null;
            string? subMode = null;

            for (int i = 0; i < 6; i++)
            {
                if (_serialPort.BytesToRead == 0)
                    System.Threading.Thread.Sleep(12);

                string resp = _serialPort.ReadTo(";");
                if (resp.StartsWith("VS") && resp.Length >= 3)
                {
                    _isVfoBActive = resp[2] == '1';
                }
                else if (resp.StartsWith("FA") && long.TryParse(resp.Substring(2), out long freqA))
                {
                    _freqAHz = freqA;
                }
                else if (resp.StartsWith("MD0") && resp.Length >= 4)
                {
                    mainMode = DecodeYaesuMode(resp[3]);
                }
                else if (resp.StartsWith("FB") && long.TryParse(resp.Substring(2), out long freqB))
                {
                    _freqBHz = freqB;
                }
                else if (resp.StartsWith("MD1") && resp.Length >= 4)
                {
                    subMode = DecodeYaesuMode(resp[3]);
                }
                else if (resp.StartsWith("SM0") && int.TryParse(resp.Substring(3), out int smVal))
                {
                    UpdateSMeter(smVal);
                }
            }

            // On the FT-710, MD0; is always the MAIN (active) VFO mode and MD1; is always the SUB (standby) VFO mode.
            if (_isVfoBActive)
            {
                if (mainMode != null) _modeB = mainMode;
                if (subMode != null) _modeA = subMode;
            }
            else
            {
                if (mainMode != null) _modeA = mainMode;
                if (subMode != null) _modeB = subMode;
            }

            RefreshVfoDisplay();

            _pollCounter++;
            if (_pollCounter == 1 || _pollCounter % 4 == 0)
            {
                ReadRxControls();
            }
        }

        private void UpdateSMeter(int rawValue)
        {
            int clamped = Math.Clamp(rawValue, 0, 255);
            double angle = -36.0 + (clamped / 255.0) * 72.0;
            SMeterNeedleAngle.Angle = angle;

            string sLabel;
            if (clamped <= 130)
            {
                int sUnit = (int)Math.Round((clamped / 130.0) * 9.0);
                sLabel = $"S{sUnit}";
                SMeterDigitalText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
            }
            else
            {
                int overDb = (int)Math.Round(((clamped - 130.0) / 125.0) * 60.0);
                sLabel = $"S9+{overDb}";
                SMeterDigitalText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8"));
            }

            SMeterDigitalText.Text = sLabel;
        }

        private void RefreshVfoDisplay()
        {
            long activeHz = Math.Clamp(_isVfoBActive ? _freqBHz : _freqAHz, 0, 99_999_999);
            long standbyHz = _isVfoBActive ? _freqAHz : _freqBHz;

            string digits = activeHz.ToString("D8", CultureInfo.InvariantCulture);
            Digit10MHz.Text = digits[0].ToString();
            Digit1MHz.Text = digits[1].ToString();
            Digit100kHz.Text = digits[2].ToString();
            Digit10kHz.Text = digits[3].ToString();
            Digit1kHz.Text = digits[4].ToString();
            Digit100Hz.Text = digits[5].ToString();
            Digit10Hz.Text = digits[6].ToString();
            Digit1Hz.Text = digits[7].ToString();

            Digit10MHz.Foreground = activeHz < 10_000_000 ? LeadingZeroBrush : Ft710WhiteFg;
            Digit1MHz.Foreground = activeHz < 1_000_000 ? LeadingZeroBrush : Ft710WhiteFg;

            VfoBFreqText.Text = FormatFt710Frequency(standbyHz);

            ActiveVfoTagText.Text = _isVfoBActive ? "VFO-B" : "VFO-A";
            SubVfoTagText.Text = _isVfoBActive ? "VFO-A" : "VFO-B";
            VfoALabelText.Text = _isVfoBActive ? "VFO-B" : "VFO-A";
            VfoBLabelText.Text = _isVfoBActive ? "VFO-A" : "VFO-B";

            // On the FT-710, MD0; returns the active (main) VFO mode and MD1; returns the standby (sub) VFO mode
            string activeMode = _isVfoBActive ? _modeB : _modeA;
            string standbyMode = _isVfoBActive ? _modeA : _modeB;
            ModeBadgeText.Text = activeMode;
            VfoBModeText.Text = standbyMode;

            (Brush activeBg, Brush activeFg) = GetFt710ModeColors(activeMode);
            (Brush standbyBg, Brush standbyFg) = GetFt710ModeColors(standbyMode);

            VfoAModeBorder.Background = activeBg;
            ModeBadgeText.Foreground = activeFg;
            VfoBModeBorder.Background = standbyBg;
            VfoBModeText.Foreground = standbyFg;
            VfoALabelText.Foreground = Ft710WhiteFg;
            VfoBLabelText.Foreground = Ft710WhiteFg;

            UpdateModeButtonHighlights();
            UpdateBandButtonHighlights();
            UpdateSpectrumSpanButtons();

            double newKhz = activeHz / 1000.0;
            if (Math.Abs(newKhz - _currentFreqKhz) >= 0.05)
            {
                _currentFreqKhz = newKhz;
                UpdateFilteredList();
            }

            RenderSpectrumDisplay();
        }

        private static string GetDefaultModeForFrequency(long freqHz)
        {
            // Amateur radio bands: LSB below 10 MHz (except 60m), USB on 60m and >= 10 MHz; AM outside amateur bands
            if ((freqHz >= 1_800_000 && freqHz <= 2_000_000) ||   // 160m
                (freqHz >= 3_500_000 && freqHz <= 4_000_000) ||   // 80m
                (freqHz >= 7_000_000 && freqHz <= 7_300_000))     // 40m
            {
                return "LSB";
            }

            if ((freqHz >= 5_330_000 && freqHz <= 5_410_000) ||   // 60m
                (freqHz >= 10_100_000 && freqHz <= 10_150_000) || // 30m
                (freqHz >= 14_000_000 && freqHz <= 14_350_000) || // 20m
                (freqHz >= 18_068_000 && freqHz <= 18_168_000) || // 17m
                (freqHz >= 21_000_000 && freqHz <= 21_450_000) || // 15m
                (freqHz >= 24_890_000 && freqHz <= 24_990_000) || // 12m
                (freqHz >= 28_000_000 && freqHz <= 29_700_000) || // 10m
                (freqHz >= 50_000_000 && freqHz <= 54_000_000))   // 6m
            {
                return "USB";
            }

            return "AM";
        }

        private void SpectrumSpanBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && double.TryParse(btn.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double spanKhz))
            {
                _spectrumSpanKhz = spanKhz;
                UpdateSpectrumSpanButtons();
                RenderSpectrumDisplay();
            }
        }

        private void UpdateSpectrumSpanButtons()
        {
            Button?[] buttons = { SpecSpan25Btn, SpecSpan50Btn, SpecSpan100Btn, SpecSpan250Btn, SpecSpan500Btn };
            foreach (var btn in buttons)
            {
                if (btn == null) continue;
                bool active = double.TryParse(btn.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double s)
                              && Math.Abs(s - _spectrumSpanKhz) < 0.1;
                ApplyKeyHighlight(btn, active);
            }
        }

        private void SpectrumDecaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _spectrumDecayLevel = Math.Clamp((int)Math.Round(e.NewValue), 1, 10);
            if (SpectrumDecayValueText != null)
                SpectrumDecayValueText.Text = _spectrumDecayLevel.ToString(CultureInfo.InvariantCulture);
        }

        private void ApplySpectrumBallistics(byte[] rawBins)
        {
            if (_smoothedSpectrumBins == null || _smoothedSpectrumBins.Length != rawBins.Length)
            {
                _smoothedSpectrumBins = new double[rawBins.Length];
                for (int i = 0; i < rawBins.Length; i++)
                    _smoothedSpectrumBins[i] = rawBins[i];
                return;
            }

            // Fast attack (0.85) so signal peaks jump up immediately;
            // adjustable slower decay (1 = instant 1.0, 6 = 0.525, 10 = 0.145) for smooth visual persistence.
            const double attackAlpha = 0.85;
            double decayAlpha = Math.Clamp(1.0 - (_spectrumDecayLevel - 1) * 0.095, 0.12, 1.0);

            for (int i = 0; i < rawBins.Length; i++)
            {
                double raw = rawBins[i];
                double prev = _smoothedSpectrumBins[i];
                _smoothedSpectrumBins[i] = raw >= prev
                    ? prev + attackAlpha * (raw - prev)
                    : prev - decayAlpha * (prev - raw);
            }
        }

        private void WaterfallToggleBtn_Click(object sender, RoutedEventArgs e)
        {
            _showWaterfall = !_showWaterfall;
            if (WaterfallToggleBtn != null)
                ApplyKeyHighlight(WaterfallToggleBtn, _showWaterfall);
            UpdateWaterfallVisibility();
        }

        private void UpdateWaterfallVisibility()
        {
            if (WaterfallImage == null) return;
            bool hasLive = _liveSpectrumBins != null && (DateTime.UtcNow - _lastLiveSpectrumUtc).TotalSeconds < 2.5;
            Visibility wfVis = (_showWaterfall && hasLive) ? Visibility.Visible : Visibility.Collapsed;
            WaterfallImage.Visibility = wfVis;
            if (SpectrumResizeGrip != null)
                SpectrumResizeGrip.Visibility = wfVis;
        }

        private bool IsPointerOverResizeGrip() =>
            (SpectrumResizeGrip != null && SpectrumResizeGrip.IsMouseOver) ||
            (BottomResizeGrip != null && BottomResizeGrip.IsMouseOver) ||
            _isDraggingSpectrumGrip ||
            _isDraggingBottomGrip;

        private void SpectrumResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (SpectrumCanvas == null) return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                _spectrumHeight = DefaultSpectrumHeight;
                SpectrumCanvas.Height = _spectrumHeight;
                SaveSettings();
                return;
            }
            _isDraggingSpectrumGrip = true;
            _resizeDragStartScreen = PointToScreen(e.GetPosition(this));
            _resizeDragStartHeight = SpectrumCanvas.Height;
            SpectrumResizeGrip?.CaptureMouse();
        }

        private void SpectrumResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingSpectrumGrip || SpectrumCanvas == null) return;
            e.Handled = true;
            Point currentScreen = PointToScreen(e.GetPosition(this));
            double deltaY = currentScreen.Y - _resizeDragStartScreen.Y;
            _spectrumHeight = Math.Clamp(_resizeDragStartHeight + deltaY, MinSpectrumHeight, MaxSpectrumHeight);
            SpectrumCanvas.Height = _spectrumHeight;
        }

        private void SpectrumResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingSpectrumGrip) return;
            e.Handled = true;
            _isDraggingSpectrumGrip = false;
            SpectrumResizeGrip?.ReleaseMouseCapture();
            SaveSettings();
        }

        private void BottomResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            bool waterfallVisible = WaterfallImage != null && WaterfallImage.Visibility == Visibility.Visible;
            if (e.ClickCount == 2)
            {
                if (waterfallVisible && WaterfallImage != null)
                {
                    _waterfallHeight = DefaultWaterfallHeight;
                    WaterfallImage.Height = _waterfallHeight;
                }
                else if (SpectrumCanvas != null)
                {
                    _spectrumHeight = DefaultSpectrumHeight;
                    SpectrumCanvas.Height = _spectrumHeight;
                }
                SaveSettings();
                return;
            }

            _isDraggingBottomGrip = true;
            _resizeDragStartScreen = PointToScreen(e.GetPosition(this));
            _resizeDragStartHeight = (waterfallVisible && WaterfallImage != null)
                ? WaterfallImage.Height
                : (SpectrumCanvas?.Height ?? DefaultSpectrumHeight);
            BottomResizeGrip?.CaptureMouse();
        }

        private void BottomResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingBottomGrip) return;
            e.Handled = true;
            Point currentScreen = PointToScreen(e.GetPosition(this));
            double deltaY = currentScreen.Y - _resizeDragStartScreen.Y;
            bool waterfallVisible = WaterfallImage != null && WaterfallImage.Visibility == Visibility.Visible;
            if (waterfallVisible && WaterfallImage != null)
            {
                _waterfallHeight = Math.Clamp(_resizeDragStartHeight + deltaY, MinWaterfallHeight, MaxWaterfallHeight);
                WaterfallImage.Height = _waterfallHeight;
            }
            else if (SpectrumCanvas != null)
            {
                _spectrumHeight = Math.Clamp(_resizeDragStartHeight + deltaY, MinSpectrumHeight, MaxSpectrumHeight);
                SpectrumCanvas.Height = _spectrumHeight;
            }
        }

        private void BottomResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingBottomGrip) return;
            e.Handled = true;
            _isDraggingBottomGrip = false;
            BottomResizeGrip?.ReleaseMouseCapture();
            SaveSettings();
        }

        private void OnFt4222StatusChanged(bool isStreaming, string statusText)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (SpectrumSourceText == null || SpectrumSourceBadge == null) return;

                if (isStreaming)
                {
                    SpectrumSourceText.Text = "LIVE SPI";
                    SpectrumSourceText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#29D870"));
                    SpectrumSourceBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F6E43"));
                    SpectrumSourceBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0C2418"));
                    SpectrumSourceBadge.ToolTip = "Receiving live 850-point FFT spectrum from FT-710 via FT4222 SPI.";
                }
                else if (_ft4222Service.IsRunning)
                {
                    SpectrumSourceText.Text = "SPI WAIT";
                    SpectrumSourceText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
                    SpectrumSourceBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6A4010"));
                    SpectrumSourceBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D140A"));
                    SpectrumSourceBadge.ToolTip = statusText;
                }
                else
                {
                    SpectrumSourceText.Text = "SCHEDULE";
                    SpectrumSourceText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8A90A8"));
                    SpectrumSourceBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D3248"));
                    SpectrumSourceBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#121624"));
                    SpectrumSourceBadge.ToolTip = statusText;
                }

                UpdateWaterfallVisibility();
            });
        }

        private void OnFt4222FrameReceived(byte[] bins)
        {
            _liveSpectrumBins = bins;
            _lastLiveSpectrumUtc = DateTime.UtcNow;

            if (Interlocked.Exchange(ref _spectrumUiPending, 1) == 1)
                return;

            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                try
                {
                    DateTime now = DateTime.UtcNow;
                    if ((now - _lastSpectrumUiRenderUtc).TotalMilliseconds < 45)
                        return;
                    _lastSpectrumUiRenderUtc = now;

                    byte[]? current = _liveSpectrumBins;
                    if (current == null) return;

                    UpdateWaterfallVisibility();
                    ApplySpectrumBallistics(current);
                    if (_showWaterfall)
                        PushWaterfallRow(current);

                    RenderSpectrumDisplay();
                }
                finally
                {
                    Interlocked.Exchange(ref _spectrumUiPending, 0);
                }
            });
        }

        private void PushWaterfallRow(byte[] bins)
        {
            if (WaterfallImage == null) return;

            if (_waterfallBitmap == null || _waterfallPixels == null)
            {
                _waterfallBitmap = new WriteableBitmap(WaterfallWidth, WaterfallHeight, 96, 96, PixelFormats.Bgra32, null);
                _waterfallPixels = new int[WaterfallWidth * WaterfallHeight];
                int bg = WaterfallLut[0];
                Array.Fill(_waterfallPixels, bg);
                WaterfallImage.Source = _waterfallBitmap;
            }

            // Scroll existing rows down by 1 line
            Buffer.BlockCopy(
                _waterfallPixels, 0,
                _waterfallPixels, WaterfallWidth * sizeof(int),
                WaterfallWidth * (WaterfallHeight - 1) * sizeof(int));

            // Write newest spectrum row at row 0
            int len = Math.Min(WaterfallWidth, bins.Length);
            for (int x = 0; x < len; x++)
            {
                _waterfallPixels[x] = WaterfallLut[bins[x]];
            }

            _waterfallBitmap.WritePixels(
                new Int32Rect(0, 0, WaterfallWidth, WaterfallHeight),
                _waterfallPixels,
                WaterfallWidth * sizeof(int),
                0);
        }

        private static int[] BuildWaterfallColorLut()
        {
            var lut = new int[256];
            for (int i = 0; i < 256; i++)
            {
                byte r, g, b;
                if (i < 40)
                {
                    double t = i / 40.0;
                    r = (byte)(2 + t * 6);
                    g = (byte)(3 + t * 17);
                    b = (byte)(8 + t * 48);
                }
                else if (i < 100)
                {
                    double t = (i - 40) / 60.0;
                    r = (byte)(8 + t * 18);
                    g = (byte)(20 + t * 72);
                    b = (byte)(56 + t * 199);
                }
                else if (i < 160)
                {
                    double t = (i - 100) / 60.0;
                    r = (byte)(26 - t * 26);
                    g = (byte)(92 + t * 124);
                    b = 255;
                }
                else if (i < 210)
                {
                    double t = (i - 160) / 50.0;
                    r = (byte)(t * 255);
                    g = (byte)(216 - t * 8);
                    b = (byte)(255 - t * 223);
                }
                else
                {
                    double t = (i - 210) / 45.0;
                    r = 255;
                    g = (byte)(208 - t * 152 + (i > 240 ? (i - 240) * 12 : 0));
                    b = (byte)(32 + (i > 235 ? (i - 235) * 11 : 0));
                }

                lut[i] = (255 << 24) | (r << 16) | (g << 8) | b;
            }
            return lut;
        }

        private void SpectrumCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderSpectrumDisplay();

        private void SpectrumCanvas_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            int steps = e.Delta / Mouse.MouseWheelDeltaForOneLine;
            if (steps == 0 && e.Delta != 0)
                steps = Math.Sign(e.Delta);
            if (steps == 0)
                return;

            StepActiveVfoByHz(steps * 1_000L, "1 kHz");
        }

        private void SpectrumCanvas_MouseLeave(object sender, MouseEventArgs e)
        {
            _spectrumHoverX = null;
            if (SpectrumHoverText != null) SpectrumHoverText.Text = "";
            if (_spectrumHoverLine != null) _spectrumHoverLine.Visibility = Visibility.Collapsed;
        }

        private void SpectrumCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (IsPointerOverResizeGrip()) return;
            if (SpectrumCanvas == null || SpectrumCanvas.ActualWidth <= 10) return;
            Point pos = e.GetPosition(SpectrumCanvas);
            double hx = Math.Clamp(pos.X, 0, SpectrumCanvas.ActualWidth);
            _spectrumHoverX = hx;

            double centerKhz = (_isVfoBActive ? _freqBHz : _freqAHz) / 1000.0;
            double minKhz = centerKhz - _spectrumSpanKhz;
            double hoverKhz = minKhz + (hx / SpectrumCanvas.ActualWidth) * (_spectrumSpanKhz * 2.0);
            var nearest = FindNearestSpectrumStation(hoverKhz, SpectrumCanvas.ActualWidth);

            if (SpectrumHoverText != null)
            {
                SpectrumHoverText.Text = nearest != null
                    ? $"{nearest.FrequencyKhz:F1} kHz  •  {nearest.StationName}"
                    : $"{hoverKhz:F1} kHz";
            }

            if (_spectrumHoverLine != null)
            {
                _spectrumHoverLine.X1 = hx;
                _spectrumHoverLine.X2 = hx;
                _spectrumHoverLine.Visibility = Visibility.Visible;
            }
        }

        private void SpectrumCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsPointerOverResizeGrip()) return;
            if (SpectrumCanvas == null || SpectrumCanvas.ActualWidth <= 10) return;
            e.Handled = true;
            double x = Math.Clamp(e.GetPosition(SpectrumCanvas).X, 0, SpectrumCanvas.ActualWidth);
            double centerKhz = (_isVfoBActive ? _freqBHz : _freqAHz) / 1000.0;
            double minKhz = centerKhz - _spectrumSpanKhz;
            double clickedKhz = minKhz + (x / SpectrumCanvas.ActualWidth) * (_spectrumSpanKhz * 2.0);

            var nearest = FindNearestSpectrumStation(clickedKhz, SpectrumCanvas.ActualWidth);
            double targetKhz;
            string sourceDesc;
            if (nearest != null)
            {
                targetKhz = nearest.FrequencyKhz;
                sourceDesc = $"spectrum: {nearest.StationName}";
            }
            else
            {
                double step = _spectrumSpanKhz <= 50.0 ? 0.5 : 1.0;
                targetKhz = Math.Round(clickedKhz / step) * step;
                sourceDesc = "spectrum click";
            }

            long freqHz = Math.Clamp((long)Math.Round(targetKhz * 1000.0), MinFreqHz, MaxFreqHz);
            string autoMode = GetDefaultModeForFrequency(freqHz);
            TuneActiveVfo(freqHz, autoMode, sourceDesc);
        }

        private ScheduleEntry? FindNearestSpectrumStation(double targetKhz, double canvasWidth)
        {
            double maxDeltaKhz = (6.0 / Math.Max(1.0, canvasWidth)) * (_spectrumSpanKhz * 2.0);
            ScheduleEntry? best = null;
            double bestDelta = maxDeltaKhz;

            DateTime now = DateTime.UtcNow;
            int nowMinutes = now.Hour * 60 + now.Minute;
            bool ignoreTime = IgnoreTimeCheck?.IsChecked == true;

            foreach (var entry in _allEntries)
            {
                double d = Math.Abs(entry.FrequencyKhz - targetKhz);
                if (d <= bestDelta)
                {
                    bool onAir = ignoreTime || IsEntryOnAirAt(entry, now.DayOfWeek, nowMinutes);
                    if (onAir || best == null)
                    {
                        best = entry;
                        bestDelta = d;
                    }
                }
            }
            return best;
        }

        private static bool IsEntryOnAirAt(ScheduleEntry entry, DayOfWeek utcDay, int nowMinutes)
        {
            if (!IsActiveOnUtcDay(entry.Days, utcDay, entry.IsEibiFormat))
                return false;
            if (entry.StartMinutesUtc <= entry.EndMinutesUtc)
                return nowMinutes >= entry.StartMinutesUtc && nowMinutes <= entry.EndMinutesUtc;
            return nowMinutes >= entry.StartMinutesUtc || nowMinutes <= entry.EndMinutesUtc;
        }

        private void RenderSpectrumDisplay()
        {
            if (SpectrumCanvas == null) return;
            double w = SpectrumCanvas.ActualWidth;
            double h = SpectrumCanvas.ActualHeight;
            if (w <= 20 || h <= 20) return;

            long activeHz = Math.Clamp(_isVfoBActive ? _freqBHz : _freqAHz, MinFreqHz, MaxFreqHz);
            double centerKhz = activeHz / 1000.0;
            double minKhz = centerKhz - _spectrumSpanKhz;
            double maxKhz = centerKhz + _spectrumSpanKhz;
            double totalSpan = _spectrumSpanKhz * 2.0;

            if (SpectrumRangeText != null)
                SpectrumRangeText.Text = $"{activeHz / 1_000_000.0:F3} MHz  |  {Math.Max(0, minKhz):F0}–{maxKhz:F0} kHz  (±{_spectrumSpanKhz:F0} kHz)";

            SpectrumCanvas.Children.Clear();

            double plotBottom = h - 16.0;
            double plotTop = 6.0;
            double plotHeight = Math.Max(10.0, plotBottom - plotTop);

            // 1. Subtle amateur band shading
            (double StartKhz, double EndKhz)[] hamBands =
            {
                (1800, 2000), (3500, 4000), (5330, 5410), (7000, 7300),
                (10100, 10150), (14000, 14350), (18068, 18168), (21000, 21450),
                (24890, 24990), (28000, 29700), (50000, 54000)
            };
            var hamShadeBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#101A32"));
            foreach (var band in hamBands)
            {
                double s = Math.Max(minKhz, band.StartKhz);
                double e = Math.Min(maxKhz, band.EndKhz);
                if (e > s)
                {
                    double x1 = ((s - minKhz) / totalSpan) * w;
                    double x2 = ((e - minKhz) / totalSpan) * w;
                    var rect = new Shapes.Rectangle { Width = Math.Max(1, x2 - x1), Height = plotBottom, Fill = hamShadeBrush };
                    Canvas.SetLeft(rect, x1);
                    Canvas.SetTop(rect, 0);
                    SpectrumCanvas.Children.Add(rect);
                }
            }

            // 2. Horizontal & vertical grid lines + bottom frequency scale
            var gridBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#171A26"));
            var labelBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8A90A8"));
            for (int r = 1; r <= 3; r++)
            {
                double y = plotTop + (plotHeight * r / 4.0);
                SpectrumCanvas.Children.Add(new Shapes.Line { X1 = 0, Y1 = y, X2 = w, Y2 = y, Stroke = gridBrush, StrokeThickness = 1 });
            }

            double tickStepKhz = _spectrumSpanKhz switch
            {
                <= 25 => 5,
                <= 50 => 10,
                <= 100 => 25,
                <= 250 => 50,
                _ => 100
            };
            double firstTick = Math.Ceiling(minKhz / tickStepKhz) * tickStepKhz;
            for (double fk = firstTick; fk <= maxKhz; fk += tickStepKhz)
            {
                if (fk < 0) continue;
                double x = ((fk - minKhz) / totalSpan) * w;
                SpectrumCanvas.Children.Add(new Shapes.Line { X1 = x, Y1 = 0, X2 = x, Y2 = plotBottom, Stroke = gridBrush, StrokeThickness = 1 });

                var lbl = new TextBlock
                {
                    Text = $"{fk:F0}",
                    Foreground = labelBrush,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10
                };
                Canvas.SetLeft(lbl, Math.Clamp(x - 14, 2, w - 34));
                Canvas.SetTop(lbl, plotBottom + 1);
                SpectrumCanvas.Children.Add(lbl);
            }

            // 3. Live FT4222 RF spectrum trace (or simulated noise floor fallback)
            byte[]? liveBins = _liveSpectrumBins;
            bool hasLiveSpectrum = liveBins != null
                && liveBins.Length == Ft4222SpectrumService.SpectrumBins
                && (DateTime.UtcNow - _lastLiveSpectrumUtc).TotalSeconds < 2.5;

            if (hasLiveSpectrum && liveBins != null)
            {
                var fillPoly = new Shapes.Polygon
                {
                    Fill = new LinearGradientBrush(
                        Color.FromArgb(115, 56, 182, 255),
                        Color.FromArgb(18, 12, 36, 90),
                        90.0)
                };
                var traceLine = new Shapes.Polyline
                {
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CC8FF")),
                    StrokeThickness = 1.4
                };

                fillPoly.Points.Add(new Point(0, plotBottom));
                double[]? smoothed = _smoothedSpectrumBins;
                bool useSmoothed = smoothed != null && smoothed.Length == liveBins.Length;
                int binCount = liveBins.Length;
                // Downsample to ~1 point per 1.5 px when canvas is narrower than 850 px for crisp rendering
                int step = Math.Max(1, binCount / Math.Max(1, (int)(w * 0.75)));
                for (int i = 0; i < binCount; i += step)
                {
                    double x = (i / (double)(binCount - 1)) * w;
                    double val = useSmoothed ? smoothed![i] : liveBins[i];
                    double norm = Math.Clamp(val / 255.0, 0.0, 1.0);
                    double y = plotBottom - (norm * plotHeight);
                    var pt = new Point(x, y);
                    fillPoly.Points.Add(pt);
                    traceLine.Points.Add(pt);
                }
                // Ensure final bin reaches right edge
                if ((binCount - 1) % step != 0)
                {
                    double lastVal = useSmoothed ? smoothed![binCount - 1] : liveBins[binCount - 1];
                    double yLast = plotBottom - (Math.Clamp(lastVal / 255.0, 0.0, 1.0) * plotHeight);
                    var ptLast = new Point(w, yLast);
                    fillPoly.Points.Add(ptLast);
                    traceLine.Points.Add(ptLast);
                }
                fillPoly.Points.Add(new Point(w, plotBottom));

                SpectrumCanvas.Children.Add(fillPoly);
                SpectrumCanvas.Children.Add(traceLine);
            }
            else
            {
                var noiseLine = new Shapes.Polyline
                {
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#233054")),
                    StrokeThickness = 1.2
                };
                int noisePts = Math.Min(180, (int)(w / 5));
                for (int i = 0; i <= noisePts; i++)
                {
                    double nx = (i / (double)Math.Max(1, noisePts)) * w;
                    double ripple = ((i * 37) % 5) * 1.1 + 2.0;
                    noiseLine.Points.Add(new Point(nx, plotBottom - ripple));
                }
                SpectrumCanvas.Children.Add(noiseLine);
            }

            // 4. Station carrier peaks from _allEntries
            DateTime now = DateTime.UtcNow;
            int nowMinutes = now.Hour * 60 + now.Minute;
            bool ignoreTime = IgnoreTimeCheck?.IsChecked == true;

            var inSpan = _allEntries
                .Where(e => e.FrequencyKhz >= minKhz && e.FrequencyKhz <= maxKhz)
                .GroupBy(e => Math.Round(e.FrequencyKhz, 1))
                .Select(g =>
                {
                    var onAirList = g.Where(e => ignoreTime || IsEntryOnAirAt(e, now.DayOfWeek, nowMinutes)).ToList();
                    var best = onAirList.FirstOrDefault() ?? g.First();
                    return new { Entry = best, IsOnAir = onAirList.Count > 0 };
                })
                .OrderBy(x => x.IsOnAir ? 1 : 0)
                .ToList();

            var offAirBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D3248"));
            var onAirBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F7BFF"));
            var onAirCapBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9CC2FF"));
            var stationTextBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C8D6FF"));

            double lastLabelRight = -100;
            foreach (var item in inSpan)
            {
                double x = ((item.Entry.FrequencyKhz - minKhz) / totalSpan) * w;
                double powerFrac = 0.45;
                if (double.TryParse(item.Entry.PowerKw, NumberStyles.Float, CultureInfo.InvariantCulture, out double pKw) && pKw > 0)
                    powerFrac = Math.Clamp(0.28 + Math.Log10(pKw + 1.0) * 0.24, 0.28, 0.90);

                double barH = item.IsOnAir ? plotHeight * powerFrac : plotHeight * 0.20;
                double yTop = plotBottom - barH;

                SpectrumCanvas.Children.Add(new Shapes.Line
                {
                    X1 = x, Y1 = plotBottom, X2 = x, Y2 = yTop,
                    Stroke = item.IsOnAir ? onAirBrush : offAirBrush,
                    StrokeThickness = item.IsOnAir ? 2.4 : 1.2
                });

                if (item.IsOnAir)
                {
                    var cap = new Shapes.Ellipse { Width = 5, Height = 5, Fill = onAirCapBrush };
                    Canvas.SetLeft(cap, x - 2.5);
                    Canvas.SetTop(cap, yTop - 2.5);
                    SpectrumCanvas.Children.Add(cap);

                    if (x - 4 > lastLabelRight && x < w - 50)
                    {
                        string shortName = item.Entry.StationName.Length > 14
                            ? item.Entry.StationName[..14]
                            : item.Entry.StationName;
                        var stLbl = new TextBlock
                        {
                            Text = shortName,
                            Foreground = stationTextBrush,
                            FontSize = 9.5,
                            FontWeight = FontWeights.SemiBold
                        };
                        Canvas.SetLeft(stLbl, x + 4);
                        Canvas.SetTop(stLbl, Math.Max(2, yTop - 6));
                        SpectrumCanvas.Children.Add(stLbl);
                        lastLabelRight = x + 4 + shortName.Length * 5.5;
                    }
                }
            }

            // 5. Center VFO passband + orange VFO marker
            string activeMode = _isVfoBActive ? _modeB : _modeA;
            double passbandKhz = activeMode.StartsWith("AM", StringComparison.OrdinalIgnoreCase) ? 3.0 : 1.5;
            double pbWidth = Math.Max(4.0, (passbandKhz * 2.0 / totalSpan) * w);
            double centerX = w / 2.0;

            var pbRect = new Shapes.Rectangle
            {
                Width = pbWidth,
                Height = plotBottom,
                Fill = new SolidColorBrush(Color.FromArgb(42, 248, 128, 0))
            };
            Canvas.SetLeft(pbRect, centerX - pbWidth / 2.0);
            Canvas.SetTop(pbRect, 0);
            SpectrumCanvas.Children.Add(pbRect);

            var vfoMarkerBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
            SpectrumCanvas.Children.Add(new Shapes.Line
            {
                X1 = centerX, Y1 = 0, X2 = centerX, Y2 = plotBottom,
                Stroke = vfoMarkerBrush,
                StrokeThickness = 1.8
            });

            var tri = new Shapes.Polygon
            {
                Fill = vfoMarkerBrush,
                Points = new PointCollection
                {
                    new Point(centerX - 5, 0),
                    new Point(centerX + 5, 0),
                    new Point(centerX, 7)
                }
            };
            SpectrumCanvas.Children.Add(tri);

            // 6. Dedicated hover crosshair line (updated on MouseMove without re-rendering canvas)
            double hx = _spectrumHoverX.HasValue ? Math.Clamp(_spectrumHoverX.Value, 0, w) : 0;
            _spectrumHoverLine = new Shapes.Line
            {
                X1 = hx, Y1 = 0, X2 = hx, Y2 = plotBottom,
                Stroke = new SolidColorBrush(Color.FromArgb(140, 136, 164, 255)),
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 3, 3 },
                Visibility = _spectrumHoverX.HasValue ? Visibility.Visible : Visibility.Collapsed
            };
            SpectrumCanvas.Children.Add(_spectrumHoverLine);
        }

        private static (Brush Background, Brush Foreground) GetFt710ModeColors(string mode)
        {
            string hexBg = (mode ?? "").Trim().ToUpperInvariant() switch
            {
                "AM" or "AM-N" => "#009400",
                "CW-U" or "CW-L" => "#F80000",
                "FM" or "FM-N" => "#F8FCF8",
                "DATA-U" or "DATA-L" or "DATA-FM" or "DATA-FM-N" or "D-FM-N" or "RTTY-L" or "RTTY-U" or "PSK" => "#F87800",
                _ => "#6064F8" // LSB, USB
            };

            string hexFg = hexBg == "#F8FCF8" ? "#000000" : "#F8FCF8";
            var bg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexBg));
            var fg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexFg));
            bg.Freeze();
            fg.Freeze();
            return (bg, fg);
        }

        private void UpdateModeButtonHighlights()
        {
            if (ModeButtonsPanel == null) return;
            string activeMode = _isVfoBActive ? _modeB : _modeA;

            foreach (UIElement child in ModeButtonsPanel.Children)
            {
                if (child is not Button btn || btn.Tag is not string tag) continue;
                string[] parts = tag.Split('|');
                bool isActive = parts.Length >= 2 &&
                                string.Equals(parts[1], activeMode, StringComparison.OrdinalIgnoreCase);
                ApplyKeyHighlight(btn, isActive);
            }
        }

        private void UpdateBandButtonHighlights()
        {
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;

            if (SwlBandsPanel != null)
            {
                foreach (UIElement child in SwlBandsPanel.Children)
                {
                    if (child is not Button btn || btn.Tag is not string tag) continue;
                    string[] parts = tag.Split('|');
                    bool isActive = parts.Length >= 4 &&
                                    long.TryParse(parts[2], out long minHz) &&
                                    long.TryParse(parts[3], out long maxHz) &&
                                    activeHz >= minHz && activeHz <= maxHz;
                    ApplyKeyHighlight(btn, isActive);
                }
            }

            if (HamBandsPanel != null)
            {
                bool matchedAnyHamBand = false;
                Button? genBtn = null;

                foreach (UIElement child in HamBandsPanel.Children)
                {
                    if (child is not Button btn || btn.Tag is not string tag) continue;
                    string[] parts = tag.Split('|');
                    if (parts.Length < 6) continue;

                    if (parts[5] == "GEN")
                    {
                        genBtn = btn;
                        continue;
                    }

                    bool isActive = long.TryParse(parts[3], out long minHz) &&
                                    long.TryParse(parts[4], out long maxHz) &&
                                    activeHz >= minHz && activeHz <= maxHz;
                    if (isActive) matchedAnyHamBand = true;
                    ApplyKeyHighlight(btn, isActive);
                }

                if (genBtn != null)
                {
                    ApplyKeyHighlight(genBtn, !matchedAnyHamBand);
                }
            }
        }

        private void ApplyKeyHighlight(Button btn, bool isActive)
        {
            Brush activeBg = TryFindResource("Ft710BlueBadgeBrush") as Brush ?? ActiveKeyBg;
            Brush inactiveBg = TryFindResource("Ft710SoftKeyBrush") as Brush ?? InactiveKeyBg;

            btn.Background = isActive ? activeBg : inactiveBg;
            btn.BorderBrush = isActive ? ActiveKeyBorder : InactiveKeyBorder;
            btn.Foreground = isActive ? Ft710WhiteFg : InactiveKeyFg;
        }

        private static string FormatFt710Frequency(long freqHz)
        {
            long mhz = freqHz / 1_000_000;
            long khz = (freqHz % 1_000_000) / 1_000;
            long hz = freqHz % 1_000;
            return $"{mhz}.{khz:D3}.{hz:D3}";
        }

        private static string DecodeYaesuMode(char code) => code switch
        {
            '1' => "LSB",
            '2' => "USB",
            '3' => "CW-U",
            '4' => "FM",
            '5' => "AM",
            '6' => "RTTY-L",
            '7' => "CW-L",
            '8' => "DATA-L",
            '9' => "RTTY-U",
            'A' => "DATA-FM",
            'B' => "FM-N",
            'C' => "DATA-U",
            'D' => "AM-N",
            'E' => "PSK",
            'F' => "DATA-FM-N",
            _ => "MODE"
        };

        private static char? EncodeYaesuMode(string modeName) => modeName.Trim().ToUpperInvariant() switch
        {
            "LSB" => '1',
            "USB" => '2',
            "CW-U" => '3',
            "FM" => '4',
            "AM" => '5',
            "RTTY-L" => '6',
            "CW-L" => '7',
            "DATA-L" => '8',
            "RTTY-U" => '9',
            "DATA-FM" => 'A',
            "FM-N" => 'B',
            "DATA-U" => 'C',
            "AM-N" => 'D',
            "PSK" => 'E',
            "DATA-FM-N" => 'F',
            _ => null
        };

        private void LoadFileBtn_Click(object sender, RoutedEventArgs e)
        {
            PromptAndLoadCustomFile();
        }

        private bool PromptAndLoadCustomFile()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "ILGRadio / Schedule Files (*.csv;*.txt;*.dbf;*.zip)|*.csv;*.txt;*.dbf;*.zip|All Files (*.*)|*.*",
                Title = "Select ILGRadio (.csv, .txt, .dbf, or .zip) Schedule File"
            };

            if (dlg.ShowDialog() != true) return false;

            try
            {
                var parsed = LoadScheduleFromFilePath(dlg.FileName);
                if (parsed.Count == 0)
                {
                    MessageBox.Show(
                        $"No schedule entries were found in \"{Path.GetFileName(dlg.FileName)}\".\n\nMake sure it is a valid ILGRadio (.csv, .txt, .dbf, or .zip) or EiBi schedule file.",
                        "Empty Schedule File",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return false;
                }

                _allEntries = parsed;
                _customSchedulePath = dlg.FileName;
                _activeScheduleMode = "ILG";
                SaveSettings();
                RecalculateAllPaths();
                string pickedName = Path.GetFileName(dlg.FileName);
                UpdateDbSourceIndicator(DetectSourceLabel(_allEntries, pickedName));
                UpdateScheduleSourceUI();
                StatusText.Text = $"Loaded {_allEntries.Count:N0} entries from {pickedName}.";
                UpdateFilteredList();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to parse file:\n{ex.Message}", "Parse Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private void FilterCriteria_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void UpdateFilteredList()
        {
            if (ToleranceCombo == null || ToleranceCombo.SelectedItem is not ComboBoxItem selectedSpan) return;

            if (_allEntries.Count == 0)
            {
                StationsGrid.ItemsSource = null;
                if (!_showingFavorites && StationCountText != null)
                    StationCountText.Text = "0 stations";
                return;
            }

            double toleranceKhz = double.Parse(selectedSpan.Tag?.ToString() ?? "0", CultureInfo.InvariantCulture);
            bool ignoreTimeAndDays = IgnoreTimeCheck.IsChecked == true;
            string query = SearchBox?.Text?.Trim() ?? "";
            string langTag = (LangFilterCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";

            DateTime now = DateTime.UtcNow;
            int nowMinutes = now.Hour * 60 + now.Minute;

            bool IsActiveNow(ScheduleEntry entry)
            {
                if (!MatchesLanguageFilter(entry, langTag))
                    return false;

                if (ignoreTimeAndDays)
                    return true;

                if (!IsActiveOnUtcDay(entry.Days, now.DayOfWeek, entry.IsEibiFormat))
                    return false;

                if (entry.StartMinutesUtc <= entry.EndMinutesUtc)
                    return nowMinutes >= entry.StartMinutesUtc && nowMinutes <= entry.EndMinutesUtc;
                else
                    return nowMinutes >= entry.StartMinutesUtc || nowMinutes <= entry.EndMinutesUtc;
            }

            List<ScheduleEntry> matches;
            string countLabel;

            if (!string.IsNullOrEmpty(query))
            {
                matches = _allEntries.Where(entry =>
                    IsActiveNow(entry) &&
                    (entry.StationName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.Language.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.LanguageDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.TargetArea.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.TargetDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.TransmitterSite.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.Remarks.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     entry.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(query, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(e => e.FrequencyKhz)
                    .ThenBy(e => e.TimeWindow)
                    .ToList();

                countLabel = $"Search: {matches.Count} hit{(matches.Count == 1 ? "" : "s")}";
            }
            else if (_showFullBand)
            {
                long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
                if (!TryGetActiveBandRange(activeHz, out double minKhz, out double maxKhz, out string bandLabel))
                {
                    minKhz = Math.Max(0, _currentFreqKhz - 250.0);
                    maxKhz = _currentFreqKhz + 250.0;
                    bandLabel = "±250 kHz";
                }

                matches = _allEntries.Where(entry =>
                    entry.FrequencyKhz >= minKhz &&
                    entry.FrequencyKhz <= maxKhz &&
                    IsActiveNow(entry))
                    .OrderBy(e => e.FrequencyKhz)
                    .ThenBy(e => e.TimeWindow)
                    .ToList();

                string suffix = ignoreTimeAndDays ? "scheduled" : "on air";
                countLabel = $"{bandLabel}: {matches.Count} {suffix}";
            }
            else
            {
                matches = _allEntries.Where(entry =>
                    Math.Abs(entry.FrequencyKhz - _currentFreqKhz) <= toleranceKhz &&
                    IsActiveNow(entry))
                    .OrderBy(e => Math.Abs(e.FrequencyKhz - _currentFreqKhz))
                    .ThenBy(e => e.TimeWindow)
                    .ToList();

                string suffix = ignoreTimeAndDays ? "scheduled" : "on air";
                countLabel = $"{matches.Count} {suffix}";
            }

            // Preserve any active column sort when refreshing the grid
            var activeSorts = StationsGrid.Items.SortDescriptions.ToList();
            var colDirs = StationsGrid.Columns.Select(c => c.SortDirection).ToList();

            StationsGrid.ItemsSource = matches;

            if (activeSorts.Count > 0)
            {
                var view = System.Windows.Data.CollectionViewSource.GetDefaultView(matches);
                if (view != null)
                {
                    view.SortDescriptions.Clear();
                    foreach (var sd in activeSorts)
                        view.SortDescriptions.Add(sd);
                }
                for (int i = 0; i < StationsGrid.Columns.Count && i < colDirs.Count; i++)
                    StationsGrid.Columns[i].SortDirection = colDirs[i];
            }

            if (!_showingFavorites && StationCountText != null)
                StationCountText.Text = countLabel;

            RenderSpectrumDisplay();
        }

        private static bool MatchesLanguageFilter(ScheduleEntry entry, string langTag)
        {
            if (string.IsNullOrEmpty(langTag))
                return true;

            string raw = (entry.Language ?? "").Trim();
            string disp = (entry.LanguageDisplay ?? "").Trim();
            string upperRaw = raw.ToUpperInvariant();
            string upperDisp = disp.ToUpperInvariant();

            bool isUtility = upperRaw.StartsWith("DATA") ||
                             upperDisp is "DATA" or "BEACON" or "TIME SIGNAL" or "MORSE" or "TELEX" or "FAX" or "RADAR" or "EMAIL" or "PULSE";

            return langTag switch
            {
                "DATA_ONLY" => isUtility,
                "VOICE_ONLY" => !isUtility,
                "EN" => upperRaw is "E" or "EN" or "ENG" || upperDisp.Contains("ENGLISH"),
                "SP" => upperRaw is "S" or "SP" or "SPA" || upperDisp.Contains("SPANISH"),
                "FR" => upperRaw is "F" or "FR" or "FRA" || upperDisp.Contains("FRENCH"),
                "DE" => upperRaw is "G" or "D" or "DE" or "GER" || upperDisp.Contains("GERMAN"),
                "PT" => upperRaw is "P" or "PT" or "POR" || upperDisp.Contains("PORTUGUESE"),
                "AR" => upperRaw is "A" or "AR" or "ARA" || upperDisp.Contains("ARABIC"),
                "CH" => upperRaw is "C" or "CH" or "CHN" or "M" || upperDisp.Contains("CHINESE") || upperDisp.Contains("MANDARIN"),
                "RU" => upperRaw is "R" or "RU" or "RUS" || upperDisp.Contains("RUSSIAN"),
                "JA" => upperRaw is "J" or "JA" or "JPN" || upperDisp.Contains("JAPANESE"),
                _ => true
            };
        }

        private static bool IsActiveOnUtcDay(string daysField, DayOfWeek utcDay, bool isEibiFormat)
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

        private static (string DistanceStr, string BearingStr) ComputePath(double homeLat, double homeLon, double targetLat, double targetLon)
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

        private static List<ScheduleEntry> ParseDbfFile(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return ParseDbfStream(fs);
        }

        private static List<ScheduleEntry> ParseDbfStream(Stream fs)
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

            return FilterReceivableEntries(list);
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

        private void AppAutoUpdateCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            _appAutoUpdate = AppAutoUpdateCheck.IsChecked == true;
            SaveSettings();
        }

        private void CheckAppUpdateBtn_Click(object sender, RoutedEventArgs e)
        {
            _ = CheckForAppUpdateAsync(manualTrigger: true);
        }

        private void AppUpdateBadgeBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_availableAppUpdate != null)
            {
                ShowAppUpdateDialog(_availableAppUpdate);
            }
            else
            {
                _ = CheckForAppUpdateAsync(manualTrigger: true);
            }
        }

        private async Task CheckForAppUpdateAsync(bool manualTrigger)
        {
            if (_isCheckingAppUpdate) return;
            if (!manualTrigger && !_appAutoUpdate) return;

            _isCheckingAppUpdate = true;
            try
            {
                if (!manualTrigger)
                {
                    await Task.Delay(3000);
                    if (!IsLoaded) return;
                }
                else
                {
                    if (CheckAppUpdateBtn != null)
                    {
                        CheckAppUpdateBtn.IsEnabled = false;
                        CheckAppUpdateBtn.Content = "CHECKING...";
                    }
                    StatusText.Text = "Checking GitHub Releases for 710 SWL updates...";
                }

                var currentVersion = AppUpdater.GetCurrentVersion();
                string ua = $"710SWL/{currentVersion.Major}.{currentVersion.Minor} (WS4ASE)";

                using var client = AppUpdater.CreateUpdateHttpClient(ua, TimeSpan.FromSeconds(15));
                AppReleaseInfo? latest = await AppUpdater.FetchLatestReleaseAsync(client, _appInstallMode);

                if (!IsLoaded) return;

                if (latest != null && AppUpdater.IsNewerVersion(currentVersion, latest.Version))
                {
                    _availableAppUpdate = latest;
                    if (AppUpdateBadgeBtn != null)
                    {
                        AppUpdateBadgeBtn.Content = $"UPDATE {latest.TagName}";
                        AppUpdateBadgeBtn.Visibility = Visibility.Visible;
                    }
                    StatusText.Text = $"App update available: 710 SWL {latest.TagName} (installed: {GetAppVersionString()}).";

                    bool skipped = string.Equals(_skippedAppVersion, latest.TagName, StringComparison.OrdinalIgnoreCase);
                    if (manualTrigger || !skipped)
                    {
                        ShowAppUpdateDialog(latest);
                    }
                }
                else
                {
                    _availableAppUpdate = null;
                    if (AppUpdateBadgeBtn != null)
                        AppUpdateBadgeBtn.Visibility = Visibility.Collapsed;

                    if (manualTrigger)
                    {
                        StatusText.Text = $"710 SWL {GetAppVersionString()} is up to date.";
                        MessageBox.Show(
                            this,
                            $"You are already running the latest version of 710 SWL ({GetAppVersionString()}).",
                            "710 SWL is Up to Date",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                if (manualTrigger && IsLoaded)
                {
                    StatusText.Text = $"App update check failed: {ex.Message}";
                    var openRes = MessageBox.Show(
                        this,
                        $"Could not check GitHub Releases right now:\n{ex.Message}\n\nWould you like to open the GitHub Releases page in your browser?",
                        "Update Check Failed",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (openRes == MessageBoxResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo(AppUpdater.ReleasesPageUrl) { UseShellExecute = true }); } catch { }
                    }
                }
            }
            finally
            {
                _isCheckingAppUpdate = false;
                if (CheckAppUpdateBtn != null)
                {
                    CheckAppUpdateBtn.IsEnabled = true;
                    CheckAppUpdateBtn.Content = "CHECK FOR UPDATES";
                }
            }
        }

        private void ShowAppUpdateDialog(AppReleaseInfo release)
        {
            var amberBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
            var blueBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8"));
            var hyperBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#888CFF"));
            var mutedBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B0B0B0"));

            var dlg = new Window
            {
                Title = $"Update Available — 710 SWL {release.TagName}",
                Width = 540,
                SizeToContent = SizeToContent.Height,
                MaxHeight = 640,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#141414")),
                Foreground = Brushes.White
            };

            var root = new StackPanel { Margin = new Thickness(18) };

            root.Children.Add(new TextBlock
            {
                Text = $"NEW VERSION AVAILABLE: 710 SWL {release.TagName}",
                Foreground = amberBrush,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            string modeLabel = release.InstallMode == AppUpdateMode.Installed
                ? "Windows Installer (silent in-place upgrade)"
                : "Portable Standalone ZIP (automatic replace & relaunch)";
            string sizeLabel = release.AssetSizeBytes > 0
                ? $"{release.AssetSizeBytes / (1024.0 * 1024.0):F1} MB"
                : "unknown size";
            string dateLabel = release.PublishedAt.HasValue
                ? release.PublishedAt.Value.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
                : "";

            var metaCard = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0D0C0A")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#383838")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var metaText = new TextBlock
            {
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCDCDC")),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Text = $"Current version:  {GetAppVersionString()}\n" +
                       $"Latest version:   {release.TagName}{(string.IsNullOrEmpty(dateLabel) ? "" : $"  (released {dateLabel})")}\n" +
                       $"Update method:    {modeLabel}\n" +
                       $"Package:          {release.AssetName} ({sizeLabel})"
            };
            metaCard.Child = metaText;
            root.Children.Add(metaCard);

            root.Children.Add(new TextBlock
            {
                Text = "RELEASE NOTES",
                Foreground = amberBrush,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var notesBox = new TextBox
            {
                Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
                    ? "See the GitHub release page for full release notes."
                    : release.ReleaseNotes,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 165,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#080808")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E4E4E4")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3E3E3E")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 8)
            };
            root.Children.Add(notesBox);

            var linkBlock = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 0, 0, 10) };
            linkBlock.Inlines.Add(new Run("SHA-256 verified from GitHub Releases. Your settings, favorites, and cached schedules in %LocalAppData%\\710SWL are preserved. ") { Foreground = mutedBrush });
            var releaseLink = new Hyperlink(new Run("View on GitHub"))
            {
                NavigateUri = new Uri(release.ReleaseUrl),
                Foreground = hyperBrush
            };
            releaseLink.RequestNavigate += (_, args) =>
            {
                try { Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                args.Handled = true;
            };
            linkBlock.Inlines.Add(releaseLink);
            linkBlock.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(linkBlock);

            var progressPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) };
            var progressStatus = new TextBlock
            {
                Text = "Preparing download...",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FCF8")),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 5)
            };
            var progressBar = new ProgressBar
            {
                Height = 14,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = blueBrush,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#242424")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#444444"))
            };
            progressPanel.Children.Add(progressStatus);
            progressPanel.Children.Add(progressBar);
            root.Children.Add(progressPanel);

            var btnRow = new DockPanel { LastChildFill = false };

            var skipBtn = new Button
            {
                Content = "SKIP VERSION",
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 12,
                Style = (Style)FindResource("FtSoftKeyButton"),
                ToolTip = "Don't prompt automatically for this version on startup"
            };
            DockPanel.SetDock(skipBtn, Dock.Left);
            btnRow.Children.Add(skipBtn);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            var laterBtn = new Button
            {
                Content = "LATER",
                Padding = new Thickness(14, 6, 14, 6),
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (Style)FindResource("FtSoftKeyButton")
            };

            var updateNowBtn = new Button
            {
                Content = "UPDATE NOW",
                Padding = new Thickness(16, 6, 16, 6),
                FontSize = 12.5,
                BorderBrush = amberBrush,
                Foreground = amberBrush,
                Style = (Style)FindResource("FtSoftKeyButton")
            };

            rightBtns.Children.Add(laterBtn);
            rightBtns.Children.Add(updateNowBtn);
            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            CancellationTokenSource? downloadCts = null;
            bool isInstalling = false;

            skipBtn.Click += (_, _) =>
            {
                _skippedAppVersion = release.TagName;
                SaveSettings();
                StatusText.Text = $"Skipped auto-prompt for {release.TagName}. Click UPDATE {release.TagName} anytime to install.";
                dlg.Close();
            };

            laterBtn.Click += (_, _) =>
            {
                if (downloadCts != null && !downloadCts.IsCancellationRequested)
                {
                    downloadCts.Cancel();
                }
                else
                {
                    dlg.Close();
                }
            };

            dlg.Closing += (_, _) =>
            {
                if (downloadCts != null && !downloadCts.IsCancellationRequested)
                    downloadCts.Cancel();
            };

            updateNowBtn.Click += async (_, _) =>
            {
                if (isInstalling) return;

                if (string.IsNullOrWhiteSpace(release.Sha256AssetDownloadUrl))
                {
                    var openManual = MessageBox.Show(
                        dlg,
                        $"This release does not include a SHA-256 checksum file ({release.AssetName}.sha256), so 710 SWL will not auto-install it unverified.\n\nOpen the GitHub Releases page in your browser to download manually?",
                        "Checksum Missing",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (openManual == MessageBoxResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo(release.ReleaseUrl) { UseShellExecute = true }); } catch { }
                    }
                    return;
                }

                isInstalling = true;
                updateNowBtn.IsEnabled = false;
                skipBtn.IsEnabled = false;
                laterBtn.Content = "CANCEL";
                progressPanel.Visibility = Visibility.Visible;
                progressBar.IsIndeterminate = true;
                progressStatus.Text = "Fetching SHA-256 checksum...";

                string downloadPath = Path.Combine(AppUpdater.StagingRootDir, release.AssetName);
                downloadCts = new CancellationTokenSource();
                var ct = downloadCts.Token;

                try
                {
                    Directory.CreateDirectory(AppUpdater.StagingRootDir);
                    var currentVersion = AppUpdater.GetCurrentVersion();
                    string ua = $"710SWL/{currentVersion.Major}.{currentVersion.Minor} (WS4ASE)";
                    using var client = AppUpdater.CreateUpdateHttpClient(ua, TimeSpan.FromMinutes(10));

                    string expectedSha256 = await AppUpdater.FetchExpectedSha256Async(client, release.Sha256AssetDownloadUrl, ct);

                    progressBar.IsIndeterminate = false;
                    progressBar.Value = 0;
                    progressStatus.Text = $"Downloading {release.AssetName}...";

                    var progress = new Progress<(long DownloadedBytes, long? TotalBytes)>(p =>
                    {
                        long total = p.TotalBytes ?? release.AssetSizeBytes;
                        double dlMb = p.DownloadedBytes / (1024.0 * 1024.0);
                        if (total > 0)
                        {
                            double pct = Math.Min(100.0, p.DownloadedBytes * 100.0 / total);
                            double totalMb = total / (1024.0 * 1024.0);
                            progressBar.IsIndeterminate = false;
                            progressBar.Value = pct;
                            progressStatus.Text = $"Downloading {release.AssetName}... {pct:F0}% ({dlMb:F1} / {totalMb:F1} MB)";
                        }
                        else
                        {
                            progressBar.IsIndeterminate = true;
                            progressStatus.Text = $"Downloading {release.AssetName}... {dlMb:F1} MB";
                        }
                    });

                    await AppUpdater.DownloadFileWithProgressAsync(client, release.AssetDownloadUrl, downloadPath, progress, ct);

                    progressBar.IsIndeterminate = true;
                    progressStatus.Text = "Verifying SHA-256 integrity checksum...";

                    bool verified = await Task.Run(() => AppUpdater.VerifyFileSha256(downloadPath, expectedSha256), ct);
                    if (!verified)
                    {
                        try { File.Delete(downloadPath); } catch { }
                        throw new InvalidDataException("SHA-256 checksum mismatch! The downloaded update package was rejected for your safety.");
                    }

                    if (release.InstallMode == AppUpdateMode.Installed)
                    {
                        progressStatus.Text = "Verified! Launching Windows Installer...";
                        SaveSettings();
                        DisconnectCat();
                        AppUpdater.LaunchInstallerUpdate(downloadPath);
                        dlg.Close();
                        Application.Current.Shutdown();
                        return;
                    }
                    else
                    {
                        progressStatus.Text = "Verified! Extracting standalone update...";
                        string extractRoot = Path.Combine(AppUpdater.StagingRootDir, "extracted");
                        string payloadDir = await Task.Run(
                            () => AppUpdater.ExtractAndValidatePortableArchive(downloadPath, extractRoot),
                            ct);

                        string targetDir = AppContext.BaseDirectory;
                        string exeName = Path.GetFileName(Environment.ProcessPath ?? "");
                        if (string.IsNullOrWhiteSpace(exeName))
                            exeName = "710SWL.exe";

                        bool canWrite = AppUpdater.CanWriteToDirectory(targetDir);
                        string scriptContent = AppUpdater.BuildPortableUpdateBatchScript(
                            Environment.ProcessId,
                            payloadDir,
                            targetDir,
                            exeName);
                        string scriptPath = Path.Combine(AppUpdater.StagingRootDir, "apply_update.cmd");
                        File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                        progressStatus.Text = canWrite
                            ? "Applying update and restarting 710 SWL..."
                            : "Requesting folder permission to apply update...";

                        AppUpdater.LaunchPortableUpdate(scriptPath, requiresElevation: !canWrite);
                        SaveSettings();
                        DisconnectCat();
                        dlg.Close();
                        Application.Current.Shutdown();
                        return;
                    }
                }
                catch (OperationCanceledException)
                {
                    try { if (File.Exists(downloadPath)) File.Delete(downloadPath); } catch { }
                    progressBar.IsIndeterminate = false;
                    progressBar.Value = 0;
                    progressStatus.Text = "Update cancelled.";
                }
                catch (System.ComponentModel.Win32Exception wex) when (wex.NativeErrorCode == 1223)
                {
                    progressBar.IsIndeterminate = false;
                    progressStatus.Text = "Elevation prompt cancelled. Update was not applied.";
                }
                catch (Exception ex)
                {
                    try { if (File.Exists(downloadPath)) File.Delete(downloadPath); } catch { }
                    progressBar.IsIndeterminate = false;
                    progressStatus.Text = $"Update failed: {ex.Message}";
                    var openManual = MessageBox.Show(
                        dlg,
                        $"Automatic update could not complete:\n{ex.Message}\n\nWould you like to open the GitHub Releases page in your browser to download manually?",
                        "Update Failed",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (openManual == MessageBoxResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo(release.ReleaseUrl) { UseShellExecute = true }); } catch { }
                    }
                }
                finally
                {
                    downloadCts?.Dispose();
                    downloadCts = null;
                    isInstalling = false;
                    updateNowBtn.IsEnabled = true;
                    skipBtn.IsEnabled = true;
                    laterBtn.Content = "LATER";
                }
            };

            dlg.Content = root;
            dlg.SourceInitialized += (_, _) => ApplyDarkTitleBar(dlg);
            dlg.ShowDialog();
        }

        private void AboutBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Window
            {
                Title = $"About 710 SWL {GetAppVersionString()}",
                Width = 560,
                Height = 545,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Black,
                Foreground = Brushes.White
            };

            var root = new StackPanel { Margin = new Thickness(18) };

            root.Children.Add(new TextBlock
            {
                Text = $"710 SWL {GetAppVersionString()} // HF Broadcast Schedule & CAT Monitor",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000")),
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var linkBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6064F8"));
            var hyperBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#888CFF"));
            var orangeBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F88000"));
            const string paypalDonateUrl = "https://www.paypal.com/donate/?business=23XBZKU3E26WQ&no_recurring=0&item_name=Enjoying+710+SWL?+It+is+free+to+use%E2%80%94optional+donations+help+support+future+updates.+73%21&currency_code=USD";

            void OpenExternalUrl(string url)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch
                {
                }
            }

            void OpenUri(object _, System.Windows.Navigation.RequestNavigateEventArgs args)
            {
                OpenExternalUrl(args.Uri.AbsoluteUri);
                args.Handled = true;
            }

            var websiteLink = new Hyperlink(new Run("https://ws4ase.com"))
            {
                NavigateUri = new Uri("https://ws4ase.com"),
                Foreground = hyperBrush
            };
            websiteLink.RequestNavigate += OpenUri;

            var emailLink = new Hyperlink(new Run("ws4ase@gmail.com"))
            {
                NavigateUri = new Uri("mailto:ws4ase@gmail.com?subject=710%20SWL"),
                Foreground = hyperBrush
            };
            emailLink.RequestNavigate += OpenUri;

            var creditsBlock = new TextBlock
            {
                Foreground = linkBrush,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12)
            };
            creditsBlock.Inlines.Add(new Run("Developed by William Everette (WS4ASE)\nWebsite: "));
            creditsBlock.Inlines.Add(websiteLink);
            creditsBlock.Inlines.Add(new Run("\nContact: "));
            creditsBlock.Inlines.Add(emailLink);
            creditsBlock.Inlines.Add(new Run("\nCode & Architecture Assistance: Google Gemini"));
            root.Children.Add(creditsBlock);

            root.Children.Add(new TextBlock
            {
                Text = "TRADEMARK NOTICE:\n710 SWL is an independent, unofficial amateur radio utility. YAESU and FT-710 are trademarks or registered trademarks of Yaesu Musen Co., Ltd. This software is not affiliated with, endorsed by, or sponsored by Yaesu Musen Co., Ltd.",
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var ilgSubLink = new Hyperlink(new Run("https://www.ilgradio.com/password-order/"))
            {
                NavigateUri = new Uri("https://www.ilgradio.com/password-order/"),
                Foreground = orangeBrush
            };
            ilgSubLink.RequestNavigate += OpenUri;

            var dataBlock = new TextBlock
            {
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CCCCCC")),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 14)
            };
            dataBlock.Inlines.Add(new Run("DATA & WARRANTY:\nShortwave schedule data is provided courtesy of EiBi (eibispace.de) with automatic seasonal/mid-season updates. A small built-in demo file in ILGRadio CSV format is included for testing. For full daily ILGRadio broadcast and utility databases, subscribe at: "));
            dataBlock.Inlines.Add(ilgSubLink);
            dataBlock.Inlines.Add(new Run("\nProvided \"AS-IS\" without warranty of any kind."));
            root.Children.Add(dataBlock);

            // Conspicuous PayPal Donate Card
            var paypalGold = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#FFD55A"),
                (Color)ColorConverter.ConvertFromString("#F3B41B"),
                90.0);
            var paypalGoldHover = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString("#FFE07D"),
                (Color)ColorConverter.ConvertFromString("#FFC439"),
                90.0);
            var paypalNavy = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#003087"));
            var paypalBlue = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0079C1"));

            var donatePanel = new StackPanel();
            donatePanel.Children.Add(new TextBlock
            {
                Text = "Enjoying 710 SWL? It is free to use — optional donations help support future updates. 73!",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFF4D4")),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var donateContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            donateContent.Children.Add(new TextBlock
            {
                Text = "♥  DONATE WITH ",
                Foreground = paypalNavy,
                FontSize = 14.5,
                FontWeight = FontWeights.ExtraBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            donateContent.Children.Add(new TextBlock
            {
                Text = "Pay",
                Foreground = paypalNavy,
                FontSize = 16,
                FontWeight = FontWeights.ExtraBold,
                FontStyle = FontStyles.Italic,
                VerticalAlignment = VerticalAlignment.Center
            });
            donateContent.Children.Add(new TextBlock
            {
                Text = "Pal",
                Foreground = paypalBlue,
                FontSize = 16,
                FontWeight = FontWeights.ExtraBold,
                FontStyle = FontStyles.Italic,
                VerticalAlignment = VerticalAlignment.Center
            });

            var donateTemplate = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "DonateBtnBorder";
            borderFactory.SetValue(Border.BackgroundProperty, paypalGold);
            borderFactory.SetValue(Border.BorderBrushProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE48F")));
            borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            borderFactory.SetValue(Border.PaddingProperty, new Thickness(16, 8, 16, 8));

            var presenterFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            presenterFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenterFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenterFactory);
            donateTemplate.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, paypalGoldHover, "DonateBtnBorder"));
            donateTemplate.Triggers.Add(hoverTrigger);

            var donateBtn = new Button
            {
                Content = donateContent,
                Template = donateTemplate,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = "Support 710 SWL development via PayPal"
            };
            donateBtn.Click += (_, _) => OpenExternalUrl(paypalDonateUrl);
            donatePanel.Children.Add(donateBtn);

            var donateCard = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D1605")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFC439")),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 14),
                Child = donatePanel
            };
            root.Children.Add(donateCard);

            var actionRow = new DockPanel { LastChildFill = false };

            var ilgBtn = new Button
            {
                Content = "GET ILGRADIO SUBSCRIPTION",
                Padding = new Thickness(12, 6, 12, 6),
                Style = (Style)FindResource("FtSoftKeyButton"),
                BorderBrush = orangeBrush,
                Foreground = orangeBrush,
                ToolTip = "Open the official ILGRadio subscription page (ilgradio.com/password-order/)"
            };
            ilgBtn.Click += (_, _) => OpenExternalUrl("https://www.ilgradio.com/password-order/");
            DockPanel.SetDock(ilgBtn, Dock.Left);
            actionRow.Children.Add(ilgBtn);

            var closeBtn = new Button
            {
                Content = "CLOSE",
                Width = 110,
                Style = (Style)FindResource("FtSoftKeyButton")
            };
            closeBtn.Click += (_, _) => dlg.Close();
            DockPanel.SetDock(closeBtn, Dock.Right);
            actionRow.Children.Add(closeBtn);

            root.Children.Add(actionRow);

            dlg.Content = root;
            dlg.SourceInitialized += (_, _) => ApplyDarkTitleBar(dlg);
            dlg.ShowDialog();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string? szDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            IntPtr pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        private static string ProtectSecret(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return "";
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            var inBlob = new DATA_BLOB { cbData = plainBytes.Length, pbData = Marshal.AllocHGlobal(plainBytes.Length) };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(plainBytes, 0, inBlob.pbData, plainBytes.Length);
                if (!CryptProtectData(ref inBlob, "710SWL-ILG", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob))
                    return "";

                byte[] cipherBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, cipherBytes, 0, outBlob.cbData);
                return Convert.ToBase64String(cipherBytes);
            }
            catch
            {
                return "";
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                {
                    Marshal.Copy(new byte[plainBytes.Length], 0, inBlob.pbData, plainBytes.Length);
                    Marshal.FreeHGlobal(inBlob.pbData);
                }
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }

        private static string UnprotectSecret(string protectedBase64)
        {
            if (string.IsNullOrWhiteSpace(protectedBase64)) return "";
            byte[] cipherBytes;
            try
            {
                cipherBytes = Convert.FromBase64String(protectedBase64);
            }
            catch
            {
                return "";
            }

            if (cipherBytes.Length == 0) return "";
            var inBlob = new DATA_BLOB { cbData = cipherBytes.Length, pbData = Marshal.AllocHGlobal(cipherBytes.Length) };
            var outBlob = new DATA_BLOB();
            try
            {
                Marshal.Copy(cipherBytes, 0, inBlob.pbData, cipherBytes.Length);
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outBlob))
                    return "";

                byte[] plainBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return "";
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero)
                    Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero)
                    LocalFree(outBlob.pbData);
            }
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private static void ApplyDarkTitleBar(Window window)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int useImmersiveDarkMode = 1;
            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useImmersiveDarkMode, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useImmersiveDarkMode, sizeof(int));
            }
        }

        private static string GetAppVersionString()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v1.0.0";
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyDarkTitleBar(this);
            this.Title = $"710 SWL {GetAppVersionString()} // HF Broadcast Schedule & CAT Monitor";
        }

        protected override void OnClosed(EventArgs e)
        {
            SaveSettings();
            DisconnectCat();
            _ft4222Service.Dispose();
            base.OnClosed(e);
        }
    }
}


















