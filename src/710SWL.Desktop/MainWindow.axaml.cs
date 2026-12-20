using System.Collections.ObjectModel;
using System.Globalization;
using System.IO.Ports;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FT710Monitor.Core.Diagnostics;
using FT710Monitor.Core.Geo;
using FT710Monitor.Core.Models;
using FT710Monitor.Core.Platform;
using FT710Monitor.Core.Radio;
using FT710Monitor.Core.Schedules;
using FT710Monitor.Core.Updates;
using Shapes = Avalonia.Controls.Shapes;

namespace FT710Monitor.Desktop
{
    public partial class MainWindow : Window
    {
        private readonly IPlatformServices _platform = new DefaultPlatformServices();
        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _sMeterAnimTimer;
        private double _targetSMeter = 0;
        private double _displaySMeter = 0;

        private SerialPort? _serialPort;
        private List<ScheduleEntry> _allEntries = new();
        private List<FavoriteStation> _favorites = new();
        private readonly ObservableCollection<DxCatchTimer> _dxTimers = new();
        private DxCatchWindow? _dxCatchWindow;

        private long _freqAHz = 14_074_000;
        private long _freqBHz = 14_231_000;
        private string _modeA = "USB";
        private string _modeB = "USB";
        private bool _isVfoBActive = false;
        private double _currentFreqKhz = 14074.0;
        private DateTime _suppressPollUntilUtc = DateTime.MinValue;

        private int _rxAttLevel = 0;
        private int _rxIpoLevel = 0;
        private bool _rxNbOn = false;
        private bool _rxNrOn = false;
        private int _rxAgcMode = 4;

        private double _homeLatDeg = 38.50;
        private double _homeLonDeg = -77.00;
        private string _homeGrid = "FM18";

        private bool _isInitializing = true;
        private string _activeBandBank = "SWL";
        private bool _showFullBand = false;
        private bool _showingFavorites = false;
        private string _customSchedulePath = "";
        private double _spectrumSpanKhz = 25.0;
        private double? _spectrumHoverX = null;
        private Shapes.Line? _spectrumHoverLine = null;
        private bool _isSettingsOpen = false;
        private DateTimeOffset? _lastEibiModifiedUtc;
        private DateTimeOffset? _lastIlgModifiedUtc;
        private AppReleaseInfo? _availableUpdate;
        private string _savedComPort = "";
        private bool _autoConnectCat = false;
        private bool _initialSetupCompleted = false;
        private DateTime _lastCatResponseUtc = DateTime.MinValue;
        private string _connectedPortName = "";

        private static readonly IBrush ActiveKeyBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#7276FF"), 0.0),
                new GradientStop(Color.Parse("#6064F8"), 0.45),
                new GradientStop(Color.Parse("#4D51DC"), 1.0)
            }
        };
        private static readonly IBrush ActiveKeyBorder = new SolidColorBrush(Color.Parse("#888CFF"));
        private static readonly IBrush InactiveKeyBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#343434"), 0.0),
                new GradientStop(Color.Parse("#25231F"), 0.24),
                new GradientStop(Color.Parse("#1B1814"), 0.65),
                new GradientStop(Color.Parse("#12100C"), 1.0)
            }
        };
        private static readonly IBrush InactiveKeyBorder = new SolidColorBrush(Color.Parse("#060606"));
        private static readonly IBrush InactiveKeyFg = new SolidColorBrush(Color.Parse("#E4E4E4"));
        private static readonly IBrush AmberBankBg = new SolidColorBrush(Color.Parse("#2B1600"));
        private static readonly IBrush AmberBankBorder = new SolidColorBrush(Color.Parse("#F88000"));
        private static readonly IBrush LeadingZeroBrush = new SolidColorBrush(Color.Parse("#262626"));
        private static readonly IBrush WhiteFg = new SolidColorBrush(Color.Parse("#F8FCF8"));

        private string SettingsFilePath => Path.Combine(_platform.ConfigDirectory, "settings.json");
        private string FavoritesFilePath => Path.Combine(_platform.ConfigDirectory, "favorites.json");

        public MainWindow()
        {
            InitializeComponent();

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _pollTimer.Tick += (_, _) => ReadRadioState();

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += ClockTimer_Tick;
            _clockTimer.Start();
            UpdateUtcClock();

            _sMeterAnimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            _sMeterAnimTimer.Tick += (_, _) => StepSMeterAnimation();

            PortCombo.SelectionChanged += (_, _) =>
            {
                if (_isInitializing) return;
                if (PortCombo.SelectedItem is string p && !string.IsNullOrWhiteSpace(p))
                    _savedComPort = p;
                SaveSettings();
            };
            BaudCombo.SelectionChanged += (_, _) =>
            {
                if (!_isInitializing) SaveSettings();
            };
            Closing += (_, _) =>
            {
                SaveSettings();
                DisconnectCat();
            };

            LoadSettings();
            LoadFavorites();
            RefreshSerialPorts();
            LoadEmbeddedSchedule();
            ApplyBandBank(_activeBandBank, saveToDisk: false);
            UpdateQuickFilterButtons();

            _isInitializing = false;
            RefreshVfoDisplay();
            UpdateFilteredList();
            if (VersionText != null)
                VersionText.Text = $"710 SWL v{AppUpdater.GetCurrentVersionString()}";

            if (!File.Exists(SettingsFilePath) || !_initialSetupCompleted)
            {
                OpenInitialSetupWizard();
            }
            else if (_autoConnectCat && PortCombo.SelectedItem is string autoPort && !string.IsNullOrWhiteSpace(autoPort))
            {
                ConnectCat(autoPort);
            }

            _ = CheckForUpdatesAsync();
        }

        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            UpdateUtcClock();
            ProcessDxTimers();
        }

        private void UpdateUtcClock()
        {
            DateTime utcNow = DateTime.UtcNow;
            if (UtcClockText != null)
                UtcClockText.Text = $"{utcNow:ddd HH:mm:ss}Z".ToUpperInvariant();
        }

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsFilePath)) return;
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFilePath));
                if (settings == null) return;

                _savedComPort = settings.ComPort ?? "";
                _autoConnectCat = settings.AutoConnect;
                _initialSetupCompleted = settings.InitialSetupCompleted || !string.IsNullOrWhiteSpace(settings.ComPort);
                if (settings.LastFrequencyKhz >= 30 && settings.LastFrequencyKhz <= 75000)
                    _currentFreqKhz = settings.LastFrequencyKhz;
                if (!string.IsNullOrWhiteSpace(settings.LastMode))
                    _modeA = settings.LastMode;

                if (!string.IsNullOrWhiteSpace(settings.BaudRate))
                {
                    foreach (var item in BaudCombo.Items.OfType<ComboBoxItem>())
                    {
                        if (string.Equals(item.Content?.ToString(), settings.BaudRate, StringComparison.OrdinalIgnoreCase))
                        {
                            BaudCombo.SelectedItem = item;
                            break;
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(settings.GridSquare))
                    GridSquareBox.Text = settings.GridSquare;
                IgnoreTimeCheck.IsChecked = settings.ShowAllHours;
                _showFullBand = settings.ShowFullBand;
                _activeBandBank = string.IsNullOrWhiteSpace(settings.BandBank) ? "SWL" : settings.BandBank;
                _customSchedulePath = settings.CustomSchedulePath ?? "";
                _lastEibiModifiedUtc = settings.LastEibiModifiedUtc;
                _lastIlgModifiedUtc = settings.LastIlgModifiedUtc;
                IlgUsernameBox.Text = settings.IlgUsername ?? "";
                IlgPasswordBox.Text = _platform.UnprotectSecret(settings.IlgPasswordProtected ?? "");
                IlgEditionCombo.SelectedIndex = string.Equals(settings.IlgEdition, "B", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

                foreach (var item in ToleranceCombo.Items.OfType<ComboBoxItem>())
                {
                    if (item.Tag?.ToString() == settings.ToleranceKhz)
                    {
                        ToleranceCombo.SelectedItem = item;
                        break;
                    }
                }
            }
            catch
            {
                // Use defaults on corrupt settings
            }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(_platform.ConfigDirectory);
                var settings = new AppSettings
                {
                    ComPort = PortCombo.SelectedItem as string ?? _savedComPort,
                    BaudRate = (BaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400",
                    AutoConnect = _autoConnectCat,
                    InitialSetupCompleted = _initialSetupCompleted,
                    LastFrequencyKhz = _currentFreqKhz,
                    LastMode = _modeA,
                    ToleranceKhz = (ToleranceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0",
                    GridSquare = _homeGrid,
                    ShowAllHours = IgnoreTimeCheck.IsChecked == true,
                    BandBank = _activeBandBank,
                    ShowFullBand = _showFullBand,
                    CustomSchedulePath = _customSchedulePath,
                    LastEibiModifiedUtc = _lastEibiModifiedUtc,
                    LastIlgModifiedUtc = _lastIlgModifiedUtc,
                    IlgUsername = IlgUsernameBox.Text?.Trim() ?? "",
                    IlgPasswordProtected = _platform.ProtectSecret(IlgPasswordBox.Text ?? ""),
                    IlgEdition = (IlgEditionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "A"
                };
                File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Ignore disk write errors
            }
        }

        private void LoadFavorites()
        {
            try
            {
                if (File.Exists(FavoritesFilePath))
                {
                    _favorites = JsonSerializer.Deserialize<List<FavoriteStation>>(File.ReadAllText(FavoritesFilePath)) ?? new();
                }
            }
            catch
            {
                _favorites = new();
            }
        }

        private void SaveFavorites()
        {
            try
            {
                Directory.CreateDirectory(_platform.ConfigDirectory);
                File.WriteAllText(FavoritesFilePath, JsonSerializer.Serialize(_favorites, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Ignore disk write errors
            }
        }

        private void LoadEmbeddedSchedule()
        {
            if (!string.IsNullOrEmpty(_customSchedulePath) && File.Exists(_customSchedulePath))
            {
                try
                {
                    _allEntries = ScheduleParser.ParseScheduleFile(_customSchedulePath);
                    RecalculateAllPaths();
                    ScheduleSourceInfoText.Text = $"Custom: {Path.GetFileName(_customSchedulePath)} ({_allEntries.Count:N0} entries)";
                    return;
                }
                catch
                {
                    // Fall back to embedded EiBi
                }
            }

            var asm = Assembly.GetExecutingAssembly();
            string? resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("freq-b26.txt", StringComparison.OrdinalIgnoreCase));
            if (resName != null)
            {
                using var stream = asm.GetManifestResourceStream(resName);
                if (stream != null)
                {
                    _allEntries = ScheduleParser.ParseScheduleStream(stream, resName);
                    RecalculateAllPaths();
                    ScheduleSourceInfoText.Text = $"Embedded EiBi ({_allEntries.Count:N0} entries)";
                }
            }
        }

        private void RecalculateAllPaths()
        {
            foreach (var entry in _allEntries)
            {
                if (entry.TargetLat.HasValue && entry.TargetLon.HasValue)
                {
                    var (dist, brng) = ScheduleParser.ComputePath(_homeLatDeg, _homeLonDeg, entry.TargetLat.Value, entry.TargetLon.Value);
                    entry.DistanceDisplay = dist;
                    entry.BearingDisplay = brng;
                }
                else
                {
                    entry.DistanceDisplay = "";
                    entry.BearingDisplay = "";
                }
            }
        }

        private void RefreshSerialPorts()
        {
            string preferred = PortCombo.SelectedItem as string ?? _savedComPort;
            string[] ports = Ft710Protocol.GetOrderedSerialPorts();
            PortCombo.ItemsSource = ports;

            if (!string.IsNullOrWhiteSpace(preferred))
            {
                string? match = ports.FirstOrDefault(p => string.Equals(p, preferred, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    PortCombo.SelectedItem = match;
                    return;
                }
            }

            if (ports.Length > 0)
                PortCombo.SelectedIndex = 0;
        }

        private void RefreshPortsBtn_Click(object? sender, RoutedEventArgs e) => RefreshSerialPorts();

        private void DisconnectCat()
        {
            _pollTimer.Stop();
            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen) _serialPort.Close();
                    _serialPort.Dispose();
                }
                catch { }
                _serialPort = null;
            }
            _lastCatResponseUtc = DateTime.MinValue;
            _connectedPortName = "";
            CatBadgeText.Text = "CAT STANDBY";
            CatLed.Fill = new SolidColorBrush(Color.Parse("#555555"));
            ConnectBtn.Content = "CONNECT";
        }

        private void ConnectCat(string portName)
        {
            try
            {
                int baud = int.Parse((BaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400");
                _serialPort = new SerialPort(portName, baud, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 250,
                    WriteTimeout = 250,
                    NewLine = ";",
                    DtrEnable = false,
                    RtsEnable = true
                };
                _serialPort.Open();
                _connectedPortName = portName;
                _lastCatResponseUtc = DateTime.MinValue;
                _pollTimer.Start();
                DebugLog.Log("CAT", $"Opened {portName} @ {baud} baud (waiting for radio reply)");
                CatBadgeText.Text = $"CAT WAITING ({portName})";
                CatLed.Fill = new SolidColorBrush(Color.Parse("#F88000"));
                ConnectBtn.Content = "DISCONNECT";
                _savedComPort = portName;
                _autoConnectCat = true;
                SaveSettings();
                ReadRadioState();
            }
            catch (Exception ex)
            {
                DebugLog.Log("CAT", $"Connect failed on {portName}: {ex.Message}");
                StatusText.Text = $"CAT failed: {ex.Message}";
            }
        }

        private void ConnectBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                _autoConnectCat = false;
                DisconnectCat();
                SaveSettings();
                return;
            }

            if (PortCombo.SelectedItem is not string portName) return;
            ConnectCat(portName);
        }

        private void ReadRadioState()
        {
            if (_serialPort == null || !_serialPort.IsOpen || DateTime.UtcNow < _suppressPollUntilUtc)
                return;

            try
            {
                _serialPort.DiscardInBuffer();
                _serialPort.Write("VS;FA;MD0;FB;MD1;SM0;");
                Thread.Sleep(45);
                string resp = _serialPort.ReadExisting();
                bool gotValidToken = false;

                foreach (string tok in resp.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (tok.StartsWith("VS") && tok.Length >= 3)
                    {
                        _isVfoBActive = tok[2] == '1';
                        gotValidToken = true;
                    }
                    else if (tok.StartsWith("FA") && tok.Length >= 11 && long.TryParse(tok.Substring(2, 9), out long fa))
                    {
                        _freqAHz = fa;
                        gotValidToken = true;
                    }
                    else if (tok.StartsWith("FB") && tok.Length >= 11 && long.TryParse(tok.Substring(2, 9), out long fb))
                    {
                        _freqBHz = fb;
                        gotValidToken = true;
                    }
                    else if (tok.StartsWith("MD0") && tok.Length >= 4)
                    {
                        string m = Ft710Protocol.DecodeYaesuMode(tok[3]);
                        if (_isVfoBActive) _modeB = m; else _modeA = m;
                        gotValidToken = true;
                    }
                    else if (tok.StartsWith("MD1") && tok.Length >= 4)
                    {
                        string m = Ft710Protocol.DecodeYaesuMode(tok[3]);
                        if (_isVfoBActive) _modeA = m; else _modeB = m;
                        gotValidToken = true;
                    }
                    else if (tok.StartsWith("SM0") && tok.Length >= 6 && int.TryParse(tok.Substring(3, 3), out int sm))
                    {
                        UpdateSMeter(sm);
                        gotValidToken = true;
                    }
                }

                if (gotValidToken)
                {
                    if (_lastCatResponseUtc == DateTime.MinValue)
                        DebugLog.Log("CAT", $"CAT ONLINE on {_connectedPortName}");
                    _lastCatResponseUtc = DateTime.UtcNow;
                    CatBadgeText.Text = $"CAT ONLINE ({_connectedPortName})";
                    CatLed.Fill = new SolidColorBrush(Color.Parse("#00E676"));
                    RefreshVfoDisplay();
                }
                else if (_lastCatResponseUtc != DateTime.MinValue && (DateTime.UtcNow - _lastCatResponseUtc).TotalSeconds > 2.5)
                {
                    if (!CatBadgeText.Text.StartsWith("CAT NO RESPONSE", StringComparison.Ordinal))
                        DebugLog.Log("CAT", $"Lost CAT response on {_connectedPortName}");
                    CatBadgeText.Text = $"CAT NO RESPONSE ({_connectedPortName})";
                    CatLed.Fill = new SolidColorBrush(Color.Parse("#F88000"));
                }
            }
            catch (InvalidOperationException)
            {
                DisconnectCat();
            }
            catch (IOException)
            {
                DisconnectCat();
            }
            catch
            {
                // Ignore transient serial read timeout
            }
        }

        private void UpdateSMeter(int rawVal)
        {
            _targetSMeter = Math.Clamp(rawVal, 0, 255);
            if (!_sMeterAnimTimer.IsEnabled)
                _sMeterAnimTimer.Start();
        }

        private void StepSMeterAnimation()
        {
            double diff = _targetSMeter - _displaySMeter;
            if (Math.Abs(diff) < 0.25)
            {
                _displaySMeter = _targetSMeter;
                _sMeterAnimTimer.Stop();
            }
            else
            {
                // Fast attack when signal rises, smoother decay when it drops
                double alpha = diff > 0 ? 0.38 : 0.18;
                _displaySMeter += diff * alpha;
            }

            RenderSMeter(_displaySMeter);
        }

        private void RenderSMeter(double value)
        {
            double clamped = Math.Clamp(value, 0.0, 255.0);
            double angleDeg = -36.0 + (clamped / 255.0) * 72.0;
            double rad = angleDeg * Math.PI / 180.0;
            double endX = 150.0 + 178.0 * Math.Sin(rad);
            double endY = 220.0 - 178.0 * Math.Cos(rad);
            SMeterNeedle.EndPoint = new Point(endX, endY);

            int rounded = (int)Math.Round(clamped);
            int sUnit = rounded <= 130 ? (int)Math.Round(rounded / 130.0 * 9.0) : 9;
            int dbOver = rounded > 130 ? (int)Math.Round((rounded - 130) / 125.0 * 60.0) : 0;
            SMeterDigitalText.Text = dbOver > 0 ? $"S9+{dbOver}" : $"S{sUnit}";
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

            Digit10MHz.Foreground = activeHz < 10_000_000 ? LeadingZeroBrush : WhiteFg;
            Digit1MHz.Foreground = activeHz < 1_000_000 ? LeadingZeroBrush : WhiteFg;
            VfoBFreqText.Text = Ft710Protocol.FormatFt710Frequency(standbyHz);

            VfoALabelText.Text = _isVfoBActive ? "VFO-B" : "VFO-A";
            VfoBLabelText.Text = _isVfoBActive ? "VFO-A" : "VFO-B";

            string activeMode = _isVfoBActive ? _modeB : _modeA;
            string standbyMode = _isVfoBActive ? _modeA : _modeB;
            ModeBadgeText.Text = activeMode;
            VfoBModeText.Text = standbyMode;

            (IBrush aBg, IBrush aFg) = GetModeColors(activeMode);
            (IBrush bBg, IBrush bFg) = GetModeColors(standbyMode);
            VfoAModeBorder.Background = aBg;
            ModeBadgeText.Foreground = aFg;
            VfoBModeBorder.Background = bBg;
            VfoBModeText.Foreground = bFg;

            UpdateSpectrumSpanButtons();

            double newKhz = activeHz / 1000.0;
            if (Math.Abs(newKhz - _currentFreqKhz) >= 0.05)
            {
                _currentFreqKhz = newKhz;
                UpdateFilteredList();
            }

            RenderSpectrumDisplay();
        }

        private static (IBrush Bg, IBrush Fg) GetModeColors(string mode)
        {
            string hexBg = (mode ?? "").Trim().ToUpperInvariant() switch
            {
                "AM" or "AM-N" => "#009400",
                "CW-U" or "CW-L" => "#F80000",
                "FM" or "FM-N" => "#404040",
                _ => "#6064F8"
            };
            return (new SolidColorBrush(Color.Parse(hexBg)), WhiteFg);
        }

        private void TuneActiveVfo(long freqHz, string? modeName, string sourceDescription)
        {
            freqHz = Math.Clamp(freqHz, Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            char? modeCode = string.IsNullOrWhiteSpace(modeName) ? null : Ft710Protocol.EncodeYaesuMode(modeName);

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
                }
                catch { }
            }

            RefreshVfoDisplay();
        }

        private void StepActiveVfoByHz(long deltaHz)
        {
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
            long newFreqHz = Math.Clamp(activeHz + deltaHz, Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            if (newFreqHz == activeHz) return;

            if (_isVfoBActive) _freqBHz = newFreqHz; else _freqAHz = newFreqHz;

            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
                    string cmd = _isVfoBActive ? $"FB{newFreqHz:D9};" : $"FA{newFreqHz:D9};";
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write(cmd);
                }
                catch { }
            }

            RefreshVfoDisplay();
        }

        private void ActiveVfoCard_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    _pollTimer.Stop();
                    _serialPort.DiscardInBuffer();
                    _serialPort.Write("SV;");
                    Thread.Sleep(45);
                    ReadRadioState();
                    _pollTimer.Start();
                }
                catch { }
            }
            else
            {
                _isVfoBActive = !_isVfoBActive;
                RefreshVfoDisplay();
            }
        }

        private void FreqDigit_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            if (sender is not Control c || !long.TryParse(c.Tag?.ToString(), out long stepHz)) return;
            e.Handled = true;
            int steps = (int)Math.Round(e.Delta.Y);
            if (steps == 0 && Math.Abs(e.Delta.Y) > 0) steps = Math.Sign(e.Delta.Y);
            if (steps != 0) StepActiveVfoByHz(steps * stepHz);
        }

        private void FreqDigitsPanel_DoubleTapped(object? sender, TappedEventArgs e)
        {
            DirectFreqPanel.IsVisible = true;
            long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
            DirectFreqBox.Text = (activeHz / 1000.0).ToString("F1", CultureInfo.InvariantCulture);
            DirectFreqBox.Focus();
            DirectFreqBox.SelectAll();
        }

        private void DirectFreqBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) ApplyDirectFreq();
            else if (e.Key == Key.Escape) DirectFreqPanel.IsVisible = false;
        }

        private void DirectFreqApplyBtn_Click(object? sender, RoutedEventArgs e) => ApplyDirectFreq();
        private void DirectFreqCancelBtn_Click(object? sender, RoutedEventArgs e) => DirectFreqPanel.IsVisible = false;

        private void ApplyDirectFreq()
        {
            string s = (DirectFreqBox.Text ?? "").Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && val > 0)
            {
                long hz = val < 100.0 ? (long)Math.Round(val * 1_000_000.0) : (long)Math.Round(val * 1_000.0);
                DirectFreqPanel.IsVisible = false;
                TuneActiveVfo(hz, Ft710Protocol.GetDefaultModeForFrequency(hz), "direct entry");
            }
        }

        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && DirectFreqPanel.IsVisible)
            {
                DirectFreqPanel.IsVisible = false;
                e.Handled = true;
            }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.None && !_isSettingsOpen && FocusManager?.GetFocusedElement() is not TextBox)
            {
                FreqDigitsPanel_DoubleTapped(this, new TappedEventArgs(TappedEvent, null!));
                e.Handled = true;
            }
        }

        // Spectrum Display
        private void SpectrumSpanBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Button btn && double.TryParse(btn.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double span))
            {
                _spectrumSpanKhz = span;
                UpdateSpectrumSpanButtons();
                RenderSpectrumDisplay();
            }
        }

        private void UpdateSpectrumSpanButtons()
        {
            Button?[] buttons = { SpecSpan10Btn, SpecSpan25Btn, SpecSpan50Btn, SpecSpan100Btn, SpecSpan250Btn, SpecSpan500Btn };
            foreach (var btn in buttons)
            {
                if (btn == null) continue;
                bool active = double.TryParse(btn.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double s)
                              && Math.Abs(s - _spectrumSpanKhz) < 0.1;
                ApplyKeyHighlight(btn, active);
            }
        }

        private void SpectrumCanvas_SizeChanged(object? sender, SizeChangedEventArgs e) => RenderSpectrumDisplay();

        private void SpectrumCanvas_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            e.Handled = true;
            int steps = (int)Math.Round(e.Delta.Y);
            if (steps == 0 && Math.Abs(e.Delta.Y) > 0) steps = Math.Sign(e.Delta.Y);
            if (steps != 0) StepActiveVfoByHz(steps * 1_000L);
        }

        private void SpectrumCanvas_PointerExited(object? sender, PointerEventArgs e)
        {
            _spectrumHoverX = null;
            SpectrumHoverText.Text = "";
            if (_spectrumHoverLine != null) _spectrumHoverLine.IsVisible = false;
        }

        private void SpectrumCanvas_PointerMoved(object? sender, PointerEventArgs e)
        {
            double w = SpectrumCanvas.Bounds.Width;
            if (w <= 10) return;
            double hx = Math.Clamp(e.GetPosition(SpectrumCanvas).X, 0, w);
            _spectrumHoverX = hx;

            double centerKhz = (_isVfoBActive ? _freqBHz : _freqAHz) / 1000.0;
            double hoverKhz = (centerKhz - _spectrumSpanKhz) + (hx / w) * (_spectrumSpanKhz * 2.0);
            var nearest = FindNearestSpectrumStation(hoverKhz, w);
            SpectrumHoverText.Text = nearest != null
                ? $"{nearest.FrequencyKhz:F1} kHz  •  {nearest.StationName}"
                : $"{hoverKhz:F1} kHz";

            if (_spectrumHoverLine != null)
            {
                _spectrumHoverLine.StartPoint = new Point(hx, 0);
                _spectrumHoverLine.EndPoint = new Point(hx, Math.Max(10, SpectrumCanvas.Bounds.Height - 16));
                _spectrumHoverLine.IsVisible = true;
            }
        }

        private void SpectrumCanvas_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            double w = SpectrumCanvas.Bounds.Width;
            if (w <= 10) return;
            e.Handled = true;
            double x = Math.Clamp(e.GetPosition(SpectrumCanvas).X, 0, w);
            double centerKhz = (_isVfoBActive ? _freqBHz : _freqAHz) / 1000.0;
            double clickedKhz = (centerKhz - _spectrumSpanKhz) + (x / w) * (_spectrumSpanKhz * 2.0);

            var nearest = FindNearestSpectrumStation(clickedKhz, w);
            double targetKhz = nearest != null
                ? nearest.FrequencyKhz
                : Math.Round(clickedKhz / (_spectrumSpanKhz <= 50 ? 0.5 : 1.0)) * (_spectrumSpanKhz <= 50 ? 0.5 : 1.0);

            long freqHz = Math.Clamp((long)Math.Round(targetKhz * 1000.0), Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            TuneActiveVfo(freqHz, Ft710Protocol.GetDefaultModeForFrequency(freqHz), nearest?.StationName ?? "spectrum click");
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
                    bool onAir = ignoreTime || ScheduleParser.IsEntryOnAirAt(entry, now.DayOfWeek, nowMinutes);
                    if (onAir || best == null)
                    {
                        best = entry;
                        bestDelta = d;
                    }
                }
            }
            return best;
        }

        private void RenderSpectrumDisplay()
        {
            double w = SpectrumCanvas.Bounds.Width;
            double h = SpectrumCanvas.Bounds.Height;
            if (w <= 20 || h <= 20) return;

            long activeHz = Math.Clamp(_isVfoBActive ? _freqBHz : _freqAHz, Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            double centerKhz = activeHz / 1000.0;
            double minKhz = centerKhz - _spectrumSpanKhz;
            double maxKhz = centerKhz + _spectrumSpanKhz;
            double totalSpan = _spectrumSpanKhz * 2.0;

            SpectrumRangeText.Text = $"{activeHz / 1_000_000.0:F3} MHz  |  {Math.Max(0, minKhz):F0}–{maxKhz:F0} kHz  (±{_spectrumSpanKhz:F0} kHz)";
            SpectrumCanvas.Children.Clear();

            double plotBottom = h - 16.0;
            double plotTop = 6.0;
            double plotHeight = Math.Max(10.0, plotBottom - plotTop);

            var gridBrush = new SolidColorBrush(Color.Parse("#171A26"));
            var labelBrush = new SolidColorBrush(Color.Parse("#8A90A8"));
            for (int r = 1; r <= 3; r++)
            {
                double y = plotTop + (plotHeight * r / 4.0);
                SpectrumCanvas.Children.Add(new Shapes.Line { StartPoint = new Point(0, y), EndPoint = new Point(w, y), Stroke = gridBrush, StrokeThickness = 1 });
            }

            double tickStepKhz = _spectrumSpanKhz <= 10 ? 2 : _spectrumSpanKhz <= 25 ? 5 : _spectrumSpanKhz <= 50 ? 10 : _spectrumSpanKhz <= 100 ? 25 : _spectrumSpanKhz <= 250 ? 50 : 100;
            for (double fk = Math.Ceiling(minKhz / tickStepKhz) * tickStepKhz; fk <= maxKhz; fk += tickStepKhz)
            {
                if (fk < 0) continue;
                double x = ((fk - minKhz) / totalSpan) * w;
                SpectrumCanvas.Children.Add(new Shapes.Line { StartPoint = new Point(x, 0), EndPoint = new Point(x, plotBottom), Stroke = gridBrush, StrokeThickness = 1 });

                var lbl = new TextBlock { Text = $"{fk:F0}", Foreground = labelBrush, FontFamily = new FontFamily("Consolas, monospace"), FontSize = 10 };
                Canvas.SetLeft(lbl, Math.Clamp(x - 14, 2, w - 34));
                Canvas.SetTop(lbl, plotBottom + 1);
                SpectrumCanvas.Children.Add(lbl);
            }

            DateTime now = DateTime.UtcNow;
            int nowMinutes = now.Hour * 60 + now.Minute;
            bool ignoreTime = IgnoreTimeCheck?.IsChecked == true;

            var inSpan = _allEntries
                .Where(e => e.FrequencyKhz >= minKhz && e.FrequencyKhz <= maxKhz)
                .GroupBy(e => Math.Round(e.FrequencyKhz, 1))
                .Select(g =>
                {
                    var onAirList = g.Where(e => ignoreTime || ScheduleParser.IsEntryOnAirAt(e, now.DayOfWeek, nowMinutes)).ToList();
                    return new { Entry = onAirList.FirstOrDefault() ?? g.First(), IsOnAir = onAirList.Count > 0 };
                })
                .OrderBy(x => x.IsOnAir ? 1 : 0)
                .ToList();

            var offAirBrush = new SolidColorBrush(Color.Parse("#2D3248"));
            var onAirBrush = new SolidColorBrush(Color.Parse("#4F7BFF"));
            var onAirCapBrush = new SolidColorBrush(Color.Parse("#9CC2FF"));
            var stationTextBrush = new SolidColorBrush(Color.Parse("#C8D6FF"));

            double lastLabelRight = -100;
            foreach (var item in inSpan)
            {
                double x = ((item.Entry.FrequencyKhz - minKhz) / totalSpan) * w;
                double powerFrac = 0.45;
                if (double.TryParse(item.Entry.PowerKw, NumberStyles.Float, CultureInfo.InvariantCulture, out double pKw) && pKw > 0)
                    powerFrac = Math.Clamp(0.28 + Math.Log10(pKw + 1.0) * 0.24, 0.28, 0.90);

                double yTop = plotBottom - (item.IsOnAir ? plotHeight * powerFrac : plotHeight * 0.20);
                SpectrumCanvas.Children.Add(new Shapes.Line
                {
                    StartPoint = new Point(x, plotBottom),
                    EndPoint = new Point(x, yTop),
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
                        string shortName = item.Entry.StationName.Length > 14 ? item.Entry.StationName[..14] : item.Entry.StationName;
                        var stLbl = new TextBlock { Text = shortName, Foreground = stationTextBrush, FontSize = 9.5, FontWeight = FontWeight.SemiBold };
                        Canvas.SetLeft(stLbl, x + 4);
                        Canvas.SetTop(stLbl, Math.Max(2, yTop - 6));
                        SpectrumCanvas.Children.Add(stLbl);
                        lastLabelRight = x + 4 + shortName.Length * 5.5;
                    }
                }
            }

            double centerX = w / 2.0;
            var vfoMarkerBrush = new SolidColorBrush(Color.Parse("#F88000"));
            SpectrumCanvas.Children.Add(new Shapes.Line { StartPoint = new Point(centerX, 0), EndPoint = new Point(centerX, plotBottom), Stroke = vfoMarkerBrush, StrokeThickness = 1.8 });

            if (inSpan.Count == 0)
            {
                var emptyHint = new TextBlock
                {
                    Text = $"No scheduled stations in ±{_spectrumSpanKhz:F0} kHz (schedule map — not live RF)",
                    Foreground = new SolidColorBrush(Color.Parse("#6F768E")),
                    FontSize = 11,
                    FontStyle = FontStyle.Italic
                };
                Canvas.SetLeft(emptyHint, Math.Max(12, centerX - 185));
                Canvas.SetTop(emptyHint, Math.Max(8, plotHeight * 0.42));
                SpectrumCanvas.Children.Add(emptyHint);
            }

            double hx = _spectrumHoverX.HasValue ? Math.Clamp(_spectrumHoverX.Value, 0, w) : 0;
            _spectrumHoverLine = new Shapes.Line
            {
                StartPoint = new Point(hx, 0),
                EndPoint = new Point(hx, plotBottom),
                Stroke = new SolidColorBrush(Color.FromArgb(140, 136, 164, 255)),
                StrokeThickness = 1,
                IsVisible = _spectrumHoverX.HasValue
            };
            SpectrumCanvas.Children.Add(_spectrumHoverLine);
        }

        // RX, Band & Mode Controls
        private void RxAttBtn_Click(object? sender, RoutedEventArgs e)
        {
            _rxAttLevel = (_rxAttLevel + 1) % 4;
            RxAttValueText.Text = _rxAttLevel == 0 ? "OFF" : $"{_rxAttLevel * 6} dB";
            SendCat($"RA0{_rxAttLevel};");
        }

        private void RxIpoBtn_Click(object? sender, RoutedEventArgs e)
        {
            _rxIpoLevel = (_rxIpoLevel + 1) % 3;
            RxIpoValueText.Text = _rxIpoLevel == 0 ? "IPO" : $"AMP{_rxIpoLevel}";
            SendCat($"PA0{_rxIpoLevel};");
        }

        private void RxNbBtn_Click(object? sender, RoutedEventArgs e)
        {
            _rxNbOn = !_rxNbOn;
            RxNbValueText.Text = _rxNbOn ? "ON" : "OFF";
            SendCat(_rxNbOn ? "NB01;" : "NB00;");
        }

        private void RxNrBtn_Click(object? sender, RoutedEventArgs e)
        {
            _rxNrOn = !_rxNrOn;
            RxNrValueText.Text = _rxNrOn ? "ON" : "OFF";
            SendCat(_rxNrOn ? "NR01;" : "NR00;");
        }

        private void RxAgcBtn_Click(object? sender, RoutedEventArgs e)
        {
            _rxAgcMode = _rxAgcMode switch { 4 => 1, 1 => 2, 2 => 3, 3 => 0, _ => 4 };
            RxAgcValueText.Text = _rxAgcMode switch { 1 => "FAST", 2 => "MID", 3 => "SLOW", 0 => "OFF", _ => "AUTO" };
            SendCat($"GT0{_rxAgcMode};");
        }

        private void SendCat(string cmd)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                try { _serialPort.Write(cmd); } catch { }
            }
        }

        private void BandBankSwlBtn_Click(object? sender, RoutedEventArgs e) => ApplyBandBank("SWL", saveToDisk: true);
        private void BandBankHamBtn_Click(object? sender, RoutedEventArgs e) => ApplyBandBank("HAM", saveToDisk: true);

        private void ApplyBandBank(string bank, bool saveToDisk)
        {
            _activeBandBank = bank;
            SwlBandsPanel.IsVisible = bank == "SWL";
            HamBandsPanel.IsVisible = bank == "HAM";
            ApplyKeyHighlight(BandBankSwlBtn, bank == "SWL");
            ApplyKeyHighlight(BandBankHamBtn, bank == "HAM");
            if (saveToDisk) SaveSettings();
        }

        private void BandBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string tag) return;
            var p = tag.Split('|');
            if (p[0] == "SWL" && long.TryParse(p[1], out long freqHz))
            {
                TuneActiveVfo(freqHz, "AM", p[4]);
            }
            else if (p[0] == "HAM" && p.Length >= 7 && long.TryParse(p[2], out long hamHz))
            {
                if (_serialPort != null && _serialPort.IsOpen)
                    SendCat($"BS{p[1]};");
                else
                    TuneActiveVfo(hamHz, p[6], p[5]);
            }
        }

        private void ModeBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string tag) return;
            var p = tag.Split('|');
            if (p.Length != 2) return;
            if (_isVfoBActive) _modeB = p[1]; else _modeA = p[1];
            SendCat($"MD0{p[0]};");
            RefreshVfoDisplay();
        }

        // Filters, Tabs & Grid
        private void QuickSpanBtn_Click(object? sender, RoutedEventArgs e)
        {
            ToleranceCombo.SelectedIndex = (ToleranceCombo.SelectedIndex + 1) % ToleranceCombo.Items.Count;
        }

        private void QuickAllHoursBtn_Click(object? sender, RoutedEventArgs e)
        {
            IgnoreTimeCheck.IsChecked = !(IgnoreTimeCheck.IsChecked == true);
        }

        private void FullBandBtn_Click(object? sender, RoutedEventArgs e)
        {
            _showFullBand = !_showFullBand;
            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void FilterCriteria_Changed(object? sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void FilterCriteria_Changed(object? sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void UpdateQuickFilterButtons()
        {
            ApplyKeyHighlight(FullBandBtn, _showFullBand);
            if (ToleranceCombo.SelectedItem is ComboBoxItem spanItem)
            {
                string v = spanItem.Tag?.ToString() ?? "0";
                QuickSpanBtn.Content = $"SPAN: ±{v} kHz";
                ApplyKeyHighlight(QuickSpanBtn, v != "0" && !_showFullBand);
            }
            bool allHours = IgnoreTimeCheck.IsChecked == true;
            QuickAllHoursBtn.Content = allHours ? "All day" : "Current";
            if (allHours)
            {
                QuickAllHoursBtn.Background = AmberBankBg;
                QuickAllHoursBtn.BorderBrush = AmberBankBorder;
                QuickAllHoursBtn.Foreground = WhiteFg;
            }
            else
            {
                ApplyKeyHighlight(QuickAllHoursBtn, false);
            }
        }

        private static void ApplyKeyHighlight(Button btn, bool active)
        {
            btn.Background = active ? ActiveKeyBg : InactiveKeyBg;
            btn.BorderBrush = active ? ActiveKeyBorder : InactiveKeyBorder;
            btn.Foreground = active ? WhiteFg : InactiveKeyFg;
        }

        private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            UpdateFilteredList();
        }

        private void ClearSearchBtn_Click(object? sender, RoutedEventArgs e) => SearchBox.Text = "";

        private void UpdateFilteredList()
        {
            if (_allEntries.Count == 0)
            {
                StationsGrid.ItemsSource = null;
                StationCountText.Text = "0 stations";
                return;
            }

            double tol = double.Parse((ToleranceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0", CultureInfo.InvariantCulture);
            bool ignoreTime = IgnoreTimeCheck.IsChecked == true;
            string query = SearchBox?.Text?.Trim() ?? "";
            string langTag = (LangFilterCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";

            DateTime now = DateTime.UtcNow;
            int nowMinutes = now.Hour * 60 + now.Minute;

            bool IsActive(ScheduleEntry e) =>
                MatchesLang(e, langTag) && (ignoreTime || ScheduleParser.IsEntryOnAirAt(e, now.DayOfWeek, nowMinutes));

            List<ScheduleEntry> matches;
            if (!string.IsNullOrEmpty(query))
            {
                matches = _allEntries.Where(e => IsActive(e) &&
                    (e.StationName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     e.LanguageDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     e.TargetDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     e.TransmitterSite.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     e.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(query, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(e => e.FrequencyKhz).ToList();
            }
            else if (_showFullBand)
            {
                matches = _allEntries.Where(e => Math.Abs(e.FrequencyKhz - _currentFreqKhz) <= 250.0 && IsActive(e))
                    .OrderBy(e => e.FrequencyKhz).ToList();
            }
            else
            {
                matches = _allEntries.Where(e => Math.Abs(e.FrequencyKhz - _currentFreqKhz) <= tol && IsActive(e))
                    .OrderBy(e => Math.Abs(e.FrequencyKhz - _currentFreqKhz)).ToList();
            }

            StationsGrid.ItemsSource = matches;
            if (!_showingFavorites)
                StationCountText.Text = $"{matches.Count} {(ignoreTime ? "scheduled" : "on air")}";
            RenderSpectrumDisplay();
        }

        private static bool MatchesLang(ScheduleEntry entry, string langTag)
        {
            if (string.IsNullOrEmpty(langTag)) return true;
            string upperRaw = (entry.Language ?? "").Trim().ToUpperInvariant();
            string upperDisp = (entry.LanguageDisplay ?? "").Trim().ToUpperInvariant();
            bool isUtility = upperRaw.StartsWith("DATA") || upperDisp is "DATA" or "BEACON" or "TIME SIGNAL" or "MORSE" or "TELEX" or "FAX" or "RADAR" or "EMAIL" or "PULSE";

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

        private void StationsGrid_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Control c && c.FindAncestorOfType<DataGridRow>() == null) return;
            if (StationsGrid.SelectedItem is not ScheduleEntry entry) return;
            long freqHz = (long)Math.Round(entry.FrequencyKhz * 1000.0);
            TuneActiveVfo(freqHz, Ft710Protocol.GetDefaultModeForFrequency(freqHz), entry.StationName);
        }

        private void FavoritesGrid_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Control c && c.FindAncestorOfType<DataGridRow>() == null) return;
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav) return;
            TuneActiveVfo((long)Math.Round(fav.FrequencyKhz * 1000.0), fav.Mode, fav.Name);
        }

        private void LocationCell_PointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (sender is not Control fe || fe.DataContext is not ScheduleEntry entry) return;
            string? url = entry.GoogleMapsUrl;
            if (!string.IsNullOrWhiteSpace(url))
            {
                try { _platform.OpenUrl(url); e.Handled = true; } catch { }
            }
        }

        private void TabScheduleBtn_Click(object? sender, RoutedEventArgs e)
        {
            _showingFavorites = false;
            StationsGrid.IsVisible = true;
            FavoritesGrid.IsVisible = false;
            RemoveFavoriteBtn.IsVisible = false;
            UpdateFilteredList();
        }

        private void TabFavoritesBtn_Click(object? sender, RoutedEventArgs e)
        {
            _showingFavorites = true;
            StationsGrid.IsVisible = false;
            FavoritesGrid.IsVisible = true;
            RemoveFavoriteBtn.IsVisible = true;
            FavoritesGrid.ItemsSource = null;
            FavoritesGrid.ItemsSource = _favorites;
            StationCountText.Text = $"{_favorites.Count} favorite{(_favorites.Count == 1 ? "" : "s")}";
        }

        private void AddFavoriteBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (StationsGrid.SelectedItem is ScheduleEntry entry)
            {
                _favorites.Add(new FavoriteStation
                {
                    FrequencyKhz = entry.FrequencyKhz,
                    Mode = Ft710Protocol.GetDefaultModeForFrequency((long)Math.Round(entry.FrequencyKhz * 1000.0)),
                    Name = entry.StationName,
                    Notes = entry.TransmitterSite
                });
            }
            else
            {
                long activeHz = _isVfoBActive ? _freqBHz : _freqAHz;
                _favorites.Add(new FavoriteStation
                {
                    FrequencyKhz = activeHz / 1000.0,
                    Mode = _isVfoBActive ? _modeB : _modeA,
                    Name = $"{activeHz / 1000.0:F1} kHz"
                });
            }
            SaveFavorites();
            if (_showingFavorites) TabFavoritesBtn_Click(sender, e);
        }

        private void RemoveFavoriteBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (FavoritesGrid.SelectedItem is FavoriteStation fav)
            {
                _favorites.Remove(fav);
                SaveFavorites();
                TabFavoritesBtn_Click(sender, e);
            }
        }

        private void DxTimerBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (_dxCatchWindow != null && _dxCatchWindow.IsVisible)
            {
                _dxCatchWindow.RefreshSchedule(new List<ScheduleEntry>(_allEntries));
                _dxCatchWindow.Activate();
                return;
            }

            _dxCatchWindow = new DxCatchWindow(
                new List<ScheduleEntry>(_allEntries),
                _dxTimers,
                (freqHz, mode, label) => TuneActiveVfo(freqHz, mode, label),
                _platform);
            _dxCatchWindow.Closed += (_, _) => _dxCatchWindow = null;
            _dxCatchWindow.Show(this);
        }

        private void ProcessDxTimers()
        {
            if (_dxTimers.Count == 0) return;
            DateTime utcNow = DateTime.UtcNow;
            int nowMin = utcNow.Hour * 60 + utcNow.Minute;

            foreach (var timer in _dxTimers)
            {
                if (!timer.IsArmed || timer.TargetMinuteUtc != nowMin) continue;
                if (timer.LastFiredUtcDate.HasValue && timer.LastFiredUtcDate.Value.Date == utcNow.Date) continue;

                timer.LastFiredUtcDate = utcNow.Date;
                timer.IsArmed = false;
                timer.StatusText = $"TUNED {utcNow:HH:mm}Z";
                TuneActiveVfo((long)Math.Round(timer.FrequencyKhz * 1000.0), timer.Mode, timer.Label);
            }
        }

        // Settings Drawer & Schedule File Picker
        private void SettingsToggleBtn_Click(object? sender, RoutedEventArgs e)
        {
            _isSettingsOpen = !_isSettingsOpen;
            SettingsOverlay.IsVisible = _isSettingsOpen;
        }

        private void CloseSettingsBtn_Click(object? sender, RoutedEventArgs e)
        {
            _isSettingsOpen = false;
            SettingsOverlay.IsVisible = false;
        }

        private void SettingsBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e) => CloseSettingsBtn_Click(sender, e);

        private void GridSquareBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (MaidenheadCalculator.TryParseMaidenhead(GridSquareBox.Text, out double lat, out double lon, out string norm))
            {
                _homeLatDeg = lat;
                _homeLonDeg = lon;
                _homeGrid = norm;
                RecalculateAllPaths();
                SaveSettings();
                UpdateFilteredList();
            }
        }

        private async void LoadScheduleFileBtn_Click(object? sender, RoutedEventArgs e)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select EiBi or ILGRadio Schedule File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Schedule Files") { Patterns = new[] { "*.csv", "*.txt", "*.dbf", "*.zip" } }
                }
            });

            if (files.Count == 0) return;
            string? path = files[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;

            _customSchedulePath = path;
            SaveSettings();
            LoadEmbeddedSchedule();
            UpdateFilteredList();
        }

        private void ResetEibiBtn_Click(object? sender, RoutedEventArgs e)
        {
            _customSchedulePath = "";
            SaveSettings();
            LoadEmbeddedSchedule();
            UpdateFilteredList();
        }

        private async void DownloadEibiBtn_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                ScheduleSourceInfoText.Text = "Downloading EiBi schedule...";
                var res = await ScheduleDownloader.DownloadEibiAsync(_platform.CacheDirectory, _lastEibiModifiedUtc);
                var entries = res.Entries.Count > 0
                    ? res.Entries
                    : (res.NotModified && File.Exists(res.CachedFilePath) ? ScheduleParser.ParseScheduleFile(res.CachedFilePath) : new List<ScheduleEntry>());

                if (res.Success && entries.Count > 0)
                {
                    _allEntries = entries;
                    _customSchedulePath = res.CachedFilePath;
                    _lastEibiModifiedUtc = res.LastModifiedUtc;
                    RecalculateAllPaths();
                    SaveSettings();
                    UpdateFilteredList();
                    ScheduleSourceInfoText.Text = res.NotModified
                        ? $"EiBi (cached: {_allEntries.Count:N0} entries)"
                        : res.Message;
                }
                else
                {
                    ScheduleSourceInfoText.Text = res.Message;
                }
            }
            catch (Exception ex)
            {
                ScheduleSourceInfoText.Text = $"EiBi download failed: {ex.Message}";
            }
        }

        private async void DownloadIlgBtn_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                string user = IlgUsernameBox.Text?.Trim() ?? "";
                string pass = IlgPasswordBox.Text ?? "";
                string ed = (IlgEditionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "A";
                SaveSettings();

                ScheduleSourceInfoText.Text = $"Downloading ILGRadio Edition {ed}...";
                var res = await ScheduleDownloader.DownloadIlgAsync(user, pass, ed, _platform.CacheDirectory, _lastIlgModifiedUtc);
                var entries = res.Entries.Count > 0
                    ? res.Entries
                    : (res.NotModified && File.Exists(res.CachedFilePath) ? ScheduleParser.ParseScheduleFile(res.CachedFilePath) : new List<ScheduleEntry>());

                if (res.Success && entries.Count > 0)
                {
                    _allEntries = entries;
                    _customSchedulePath = res.CachedFilePath;
                    _lastIlgModifiedUtc = res.LastModifiedUtc;
                    RecalculateAllPaths();
                    SaveSettings();
                    UpdateFilteredList();
                    ScheduleSourceInfoText.Text = res.NotModified
                        ? $"ILGRadio {ed} (cached: {_allEntries.Count:N0} entries)"
                        : res.Message;
                }
                else
                {
                    ScheduleSourceInfoText.Text = res.Message;
                }
            }
            catch (Exception ex)
            {
                ScheduleSourceInfoText.Text = $"ILGRadio download failed: {ex.Message}";
            }
        }

        private async Task CheckForUpdatesAsync(bool manual = false)
        {
            try
            {
                if (manual && UpdateStatusText != null)
                    UpdateStatusText.Text = "Checking...";

                _availableUpdate = await AppUpdater.CheckForUpdateAsync();
                if (_availableUpdate != null)
                {
                    if (AppUpdateBadgeBtn != null)
                    {
                        AppUpdateBadgeBtn.Content = $"UPDATE {_availableUpdate.TagName}";
                        AppUpdateBadgeBtn.IsVisible = true;
                    }
                    if (UpdateStatusText != null)
                        UpdateStatusText.Text = $"Update available: {_availableUpdate.TagName}";
                }
                else if (manual && UpdateStatusText != null)
                {
                    UpdateStatusText.Text = "Up to date.";
                }
            }
            catch (Exception ex)
            {
                if (manual && UpdateStatusText != null)
                    UpdateStatusText.Text = $"Check failed: {ex.Message}";
            }
        }

        private void CheckUpdatesBtn_Click(object? sender, RoutedEventArgs e)
        {
            _ = CheckForUpdatesAsync(manual: true);
        }

        private async void AppUpdateBadgeBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (_availableUpdate == null) return;

            if (OperatingSystem.IsWindows() &&
                !string.IsNullOrEmpty(_availableUpdate.AssetDownloadUrl) &&
                _availableUpdate.AssetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    AppUpdateBadgeBtn.IsEnabled = false;
                    StatusText.Text = $"Downloading {_availableUpdate.AssetName}...";
                    string updateDir = Path.Combine(_platform.CacheDirectory, "updates");
                    string installerPath = await AppUpdater.DownloadAndVerifyAssetAsync(_availableUpdate, updateDir);
                    StatusText.Text = $"Launching {_availableUpdate.AssetName}...";
                    AppUpdater.LaunchWindowsInstaller(installerPath);
                    Close();
                    return;
                }
                catch (Exception ex)
                {
                    AppUpdateBadgeBtn.IsEnabled = true;
                    StatusText.Text = $"Update failed: {ex.Message}";
                }
            }

            if (!string.IsNullOrEmpty(_availableUpdate.HtmlUrl))
            {
                try { _platform.OpenUrl(_availableUpdate.HtmlUrl); } catch { }
            }
        }

        private void OpenSetupWizardBtn_Click(object? sender, RoutedEventArgs e)
        {
            CloseSettingsBtn_Click(sender, e);
            OpenInitialSetupWizard();
        }

        private void OpenInitialSetupWizard()
        {
            if (InitialSetupOverlay == null) return;

            // Default baud to 38400 (index 2) or current selection
            string currentBaud = (BaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400";
            foreach (var item in SetupBaudCombo.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Content?.ToString(), currentBaud, StringComparison.OrdinalIgnoreCase))
                {
                    SetupBaudCombo.SelectedItem = item;
                    break;
                }
            }

            SetupIlgUserBox.Text = IlgUsernameBox.Text ?? "";
            SetupIlgPassBox.Text = IlgPasswordBox.Text ?? "";
            SetupIlgEdCombo.SelectedIndex = IlgEditionCombo.SelectedIndex >= 0 ? IlgEditionCombo.SelectedIndex : 0;

            InitialSetupOverlay.IsVisible = true;
            _ = ScanSetupPortsAsync();
        }

        private async Task ScanSetupPortsAsync()
        {
            try
            {
                int baud = int.Parse((SetupBaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400");
                SetupPortStatusText.Text = $"Scanning for Enhanced COM Port @ {baud} baud...";
                var candidates = await Task.Run(() => Ft710Protocol.GetSerialPortCandidates(probeCat: true, baudRate: baud));
                SetupPortCombo.ItemsSource = candidates;

                if (candidates.Count > 0)
                {
                    var best = candidates[0];
                    if (!string.IsNullOrWhiteSpace(_savedComPort))
                    {
                        var saved = candidates.FirstOrDefault(c => string.Equals(c.PortName, _savedComPort, StringComparison.OrdinalIgnoreCase));
                        if (saved != null && !best.IsVerifiedCat && !best.IsEnhanced)
                            best = saved;
                    }

                    SetupPortCombo.SelectedItem = best;

                    if (best.IsVerifiedCat)
                        SetupPortStatusText.Text = $"Detected live FT-710 CAT on {best.PortName} @ {baud} baud. Confirm below.";
                    else if (best.IsEnhanced)
                        SetupPortStatusText.Text = $"Auto-selected Enhanced COM Port: {best.PortName} @ {baud} baud. Please confirm.";
                    else
                        SetupPortStatusText.Text = $"Selected {best.PortName} @ {baud} baud (no Enhanced label detected—verify your port).";
                }
                else
                {
                    SetupPortStatusText.Text = "No serial ports detected. Connect your FT-710 USB cable and click SCAN.";
                }
            }
            catch (Exception ex)
            {
                SetupPortStatusText.Text = $"Port scan error: {ex.Message}";
            }
        }

        private void SetupScanBtn_Click(object? sender, RoutedEventArgs e)
        {
            _ = ScanSetupPortsAsync();
        }

        private void SetupDbCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (SetupIlgPanel == null || SetupDbCombo == null) return;
            string? tag = (SetupDbCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            SetupIlgPanel.IsVisible = string.Equals(tag, "ILG", StringComparison.OrdinalIgnoreCase);
        }

        private void SetupSkipBtn_Click(object? sender, RoutedEventArgs e)
        {
            _initialSetupCompleted = true;
            SaveSettings();
            InitialSetupOverlay.IsVisible = false;
        }

        private void SetupConfirmBtn_Click(object? sender, RoutedEventArgs e)
        {
            string baudStr = (SetupBaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400";
            foreach (var item in BaudCombo.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Content?.ToString(), baudStr, StringComparison.OrdinalIgnoreCase))
                {
                    BaudCombo.SelectedItem = item;
                    break;
                }
            }

            if (SetupPortCombo.SelectedItem is Ft710Protocol.SerialPortCandidate cand && !string.IsNullOrWhiteSpace(cand.PortName))
            {
                _savedComPort = cand.PortName;
                RefreshSerialPorts();
            }

            _autoConnectCat = SetupAutoConnectCheck.IsChecked == true;
            _initialSetupCompleted = true;

            string dbTag = (SetupDbCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "EIBI";
            if (string.Equals(dbTag, "ILG", StringComparison.OrdinalIgnoreCase))
            {
                IlgUsernameBox.Text = SetupIlgUserBox.Text?.Trim() ?? "";
                IlgPasswordBox.Text = SetupIlgPassBox.Text ?? "";
                IlgEditionCombo.SelectedIndex = SetupIlgEdCombo.SelectedIndex >= 0 ? SetupIlgEdCombo.SelectedIndex : 0;
            }

            SaveSettings();
            InitialSetupOverlay.IsVisible = false;

            if (_autoConnectCat && !string.IsNullOrWhiteSpace(_savedComPort))
                ConnectCat(_savedComPort);

            if (SetupDownloadDbCheck.IsChecked == true)
            {
                if (string.Equals(dbTag, "ILG", StringComparison.OrdinalIgnoreCase))
                    DownloadIlgBtn_Click(this, new RoutedEventArgs());
                else
                    DownloadEibiBtn_Click(this, new RoutedEventArgs());
            }
        }

        private string BuildCurrentDebugReport()
        {
            string catStatus = CatBadgeText?.Text ?? "CAT STANDBY";
            string port = PortCombo?.SelectedItem as string ?? _savedComPort;
            string baud = (BaudCombo?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400";
            string schedInfo = ScheduleSourceInfoText?.Text ?? "Embedded EiBi";
            return DebugLog.BuildDiagnosticReport(catStatus, port, baud, _autoConnectCat, schedInfo, _allEntries.Count);
        }

        private async void CopyDebugBtn_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                string report = BuildCurrentDebugReport();
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                {
                    await clipboard.SetTextAsync(report);
                    DebugStatusText.Text = "Copied debug info to clipboard.";
                }
            }
            catch (Exception ex)
            {
                DebugStatusText.Text = $"Copy failed: {ex.Message}";
            }
        }

        private async void SaveDebugBtn_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save 710 SWL Debug Report",
                    SuggestedFileName = $"710SWL-debug-{DateTime.UtcNow:yyyyMMdd-HHmm}.txt",
                    FileTypeChoices = new[] { new FilePickerFileType("Text Files") { Patterns = new[] { "*.txt", "*.md" } } }
                });
                if (file == null) return;
                string? path = file.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;

                await File.WriteAllTextAsync(path, BuildCurrentDebugReport());
                DebugStatusText.Text = $"Saved {Path.GetFileName(path)}.";
            }
            catch (Exception ex)
            {
                DebugStatusText.Text = $"Save failed: {ex.Message}";
            }
        }

        private async void ReportGitHubBtn_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                string report = BuildCurrentDebugReport();
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                    await clipboard.SetTextAsync(report);

                string url = DebugLog.BuildGitHubIssueUrl(report);
                _platform.OpenUrl(url);
                DebugStatusText.Text = "Opened GitHub Issue form (report also copied to clipboard).";
            }
            catch (Exception ex)
            {
                DebugStatusText.Text = $"Could not open GitHub: {ex.Message}";
            }
        }
    }
}
