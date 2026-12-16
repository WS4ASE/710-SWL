using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Swl710.Core.Geo;
using Swl710.Core.Models;
using Swl710.Core.Platform;
using Swl710.Core.Radio;
using Swl710.Core.Schedules;
using Swl710.Core.Storage;
using Swl710.Core.Updates;
using Swl710.Desktop.Dialogs;

namespace Swl710.Desktop
{
    public partial class MainWindow : Window
    {
        private static readonly IBrush LeadingZeroBrush = Brush.Parse("#262626");
        private static readonly IBrush WhiteBrush = Brush.Parse("#F8FCF8");
        private static readonly IBrush AmberBrush = Brush.Parse("#F88000");
        private static readonly IBrush BlueBrush = Brush.Parse("#6064F8");
        private static readonly IBrush BlueDimBrush = Brush.Parse("#323696");
        private static readonly IBrush RedBrush = Brush.Parse("#F81818");
        private static readonly IBrush GrayBrush = Brush.Parse("#808080");
        private static readonly IBrush LedOffBrush = Brush.Parse("#555555");
        private static readonly IBrush EibiBadgeBg = Brush.Parse("#121438");
        private static readonly IBrush IlgBadgeBg = Brush.Parse("#2B1600");

        private readonly Ft710CatClient _cat = new();
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _pollTimer;
        private readonly AppUpdateMode _appInstallMode;
        private readonly RotateTransform _sMeterNeedleAngle = new(-36);

        private readonly List<(Button Btn, BandDefinition Band)> _swlBandButtons = new();
        private readonly List<(Button Btn, BandDefinition Band)> _hamBandButtons = new();
        private readonly List<(Button Btn, ModeDefinition Mode)> _modeButtons = new();

        private List<ScheduleEntry> _allEntries = new();
        private List<FavoriteStation> _favorites = new();

        private double _homeLatDeg = 38.50;
        private double _homeLonDeg = -77.00;
        private string _homeGrid = "FM18";
        private double _currentFreqKhz = 14074.0;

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
        private DateTimeOffset? _lastIlgModifiedUtc;
        private string _lastIlgEdition = "";
        private bool _isUpdatingIlg = false;
        private bool _appAutoUpdate = true;
        private string _skippedAppVersion = "";
        private bool _isCheckingAppUpdate = false;
        private AppReleaseInfo? _availableAppUpdate;

        private string _activeBandBank = "SWL";
        private bool _showFullBand = false;
        private bool _showingFavorites = false;
        private bool _isSettingsOpen = false;

        public MainWindow()
        {
            InitializeComponent();

            var needleGroup = new TransformGroup();
            needleGroup.Children.Add(new TranslateTransform(-150, -220));
            needleGroup.Children.Add(_sMeterNeedleAngle);
            needleGroup.Children.Add(new TranslateTransform(150, 220));
            SMeterNeedle.RenderTransform = needleGroup;

            _appInstallMode = AppUpdater.DetectInstallMode(AppContext.BaseDirectory);
            _ = Task.Run(AppUpdater.CleanupOldStagingFiles);

            BuildBandAndModeDecks();

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) =>
            {
                DateTime utcNow = DateTime.UtcNow;
                UtcClockText.Text = $"{utcNow:ddd HH:mm:ss}Z".ToUpperInvariant();
                if (!_showingFavorites)
                    UpdateFilteredList();
            };
            _clockTimer.Start();

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _pollTimer.Tick += PollRadio_Tick;

            RefreshComPorts();
            LoadSettings();
            _favorites = AppDataStore.LoadFavorites();
            ApplyBandBank(_activeBandBank, saveToDisk: false);
            ApplyGridSquare(GridSquareBox.Text ?? "FM18", saveToDisk: false, refreshTable: false);
            UpdateRxButtonsUI();
            UpdateQuickFilterButtons();
            ApplyActiveViewTab(showFavorites: false);
            RefreshVfoDisplay();

            string verLabel = AppUpdater.FormatVersion(AppUpdater.GetCurrentVersion());
            Title = $"710 SWL {verLabel} // HF Broadcast Schedule & CAT Monitor";
            AppVersionModeText.Text = $"{verLabel} ({AppUpdater.FormatInstallModeLabel(_appInstallMode)})";

            _isInitializing = false;

            Opened += (_, _) =>
            {
                NativeWindowChrome.ApplyDarkTitleBar(this);
                LoadDefaultSchedule();
                TryAutoConnectCat();
                _ = CheckAndUpdateEibiAsync(manualTrigger: false);
                _ = CheckAndUpdateIlgAsync(manualTrigger: false);
                _ = CheckForAppUpdateAsync(manualTrigger: false);
            };
        }

        private string GetUserAgent()
        {
            var v = AppUpdater.GetCurrentVersion();
            return $"710SWL/{v.Major}.{v.Minor} (WS4ASE)";
        }

        private void BuildBandAndModeDecks()
        {
            foreach (var band in Ft710Protocol.SwlBands)
            {
                var btn = new Button { Content = band.Label };
                btn.Classes.Add("ft-mini");
                ToolTip.SetTip(btn, band.ToolTip);
                btn.Click += (_, _) => OnBandButtonClicked(band);
                SwlBandsPanel.Children.Add(btn);
                _swlBandButtons.Add((btn, band));
            }

            foreach (var band in Ft710Protocol.HamBands)
            {
                var btn = new Button { Content = band.Label };
                btn.Classes.Add("ft-mini");
                ToolTip.SetTip(btn, band.ToolTip);
                btn.Click += (_, _) => OnBandButtonClicked(band);
                HamBandsPanel.Children.Add(btn);
                _hamBandButtons.Add((btn, band));
            }

            foreach (var mode in Ft710Protocol.Modes)
            {
                var btn = new Button { Content = mode.Label };
                btn.Classes.Add("ft-mini");
                ToolTip.SetTip(btn, mode.ToolTip);
                btn.Click += (_, _) => OnModeButtonClicked(mode);
                ModeButtonsPanel.Children.Add(btn);
                _modeButtons.Add((btn, mode));
            }
        }

        private static void SetKeyHighlighted(Button btn, bool active)
        {
            if (active)
            {
                if (!btn.Classes.Contains("ft-active"))
                    btn.Classes.Add("ft-active");
            }
            else
            {
                btn.Classes.Remove("ft-active");
            }
        }

        private static void SetAmberHighlighted(Button btn, bool active)
        {
            if (active)
            {
                if (!btn.Classes.Contains("ft-amber"))
                    btn.Classes.Add("ft-amber");
            }
            else
            {
                btn.Classes.Remove("ft-amber");
            }
        }

        // =========================================================================
        // SETTINGS & PERSISTENCE
        // =========================================================================

        private void RefreshComPorts()
        {
            var ports = Ft710CatClient.GetAvailablePorts();
            PortCombo.ItemsSource = ports;
            if (ports.Count > 0)
                PortCombo.SelectedIndex = 0;
        }

        private void LoadSettings()
        {
            var s = AppDataStore.LoadSettings();
            _savedComPort = s.ComPort;
            _lastEibiSeason = s.LastEibiSeason;
            _lastEibiModifiedUtc = s.LastEibiModifiedUtc;
            _customSchedulePath = s.CustomSchedulePath ?? "";
            _activeScheduleMode = string.IsNullOrWhiteSpace(s.ActiveScheduleMode) ? "EIBI" : s.ActiveScheduleMode;
            _activeBandBank = string.Equals(s.BandBank, "HAM", StringComparison.OrdinalIgnoreCase) ? "HAM" : "SWL";
            _showFullBand = s.ShowFullBand;
            _ilgUsername = s.IlgUsername ?? "";
            _ilgPasswordProtected = s.IlgPasswordProtected ?? "";
            _ilgEdition = ScheduleDownloaders.NormalizeIlgEdition(s.IlgEdition);
            _ilgAutoUpdate = s.IlgAutoUpdate;
            _lastIlgModifiedUtc = s.LastIlgModifiedUtc;
            _lastIlgEdition = s.LastIlgEdition ?? "";
            _appAutoUpdate = s.AppAutoUpdate;
            _skippedAppVersion = s.SkippedAppVersion ?? "";

            if (!string.IsNullOrWhiteSpace(s.ComPort) && PortCombo.ItemsSource is List<string> ports && ports.Contains(s.ComPort))
                PortCombo.SelectedItem = s.ComPort;

            foreach (var item in BaudCombo.Items.OfType<ComboBoxItem>())
            {
                if (item.Content?.ToString() == s.BaudRate)
                {
                    BaudCombo.SelectedItem = item;
                    break;
                }
            }

            foreach (var item in ToleranceCombo.Items.OfType<ComboBoxItem>())
            {
                if (item.Tag?.ToString() == s.ToleranceKhz)
                {
                    ToleranceCombo.SelectedItem = item;
                    break;
                }
            }

            if (!string.IsNullOrWhiteSpace(s.GridSquare))
                GridSquareBox.Text = s.GridSquare;

            IgnoreTimeCheck.IsChecked = s.ShowAllHours;
            AppAutoUpdateCheck.IsChecked = _appAutoUpdate;
        }

        private void SaveSettings()
        {
            if (_isInitializing) return;

            string currentPort = PortCombo.SelectedItem as string ?? "";
            if (!string.IsNullOrWhiteSpace(currentPort))
                _savedComPort = currentPort;

            AppDataStore.SaveSettings(new AppSettings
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
                SkippedAppVersion = _skippedAppVersion
            });
        }

        // =========================================================================
        // SCHEDULE LOADING, SWITCHING & DOWNLOADING
        // =========================================================================

        private void UpdateDbSourceIndicator(string sourceLabel)
        {
            bool isIlg = sourceLabel.Contains("ILG", StringComparison.OrdinalIgnoreCase);
            DbSourceText.Text = $"SOURCE: {sourceLabel.ToUpperInvariant()}";
            DbSourceText.Foreground = isIlg ? AmberBrush : BlueBrush;
            DbSourceBorder.BorderBrush = isIlg ? AmberBrush : BlueBrush;
            DbSourceBorder.Background = isIlg ? IlgBadgeBg : EibiBadgeBg;
        }

        private bool HasSavedIlgCredentials() =>
            !string.IsNullOrWhiteSpace(_ilgUsername) && !string.IsNullOrWhiteSpace(_ilgPasswordProtected);

        private void UpdateScheduleSourceUI()
        {
            bool isIlg = string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase);
            SetKeyHighlighted(UseEibiBtn, !isIlg);
            SetAmberHighlighted(UseIlgBtn, isIlg);

            bool hasCreds = HasSavedIlgCredentials();
            string loginSuffix = hasCreds ? $"  |  Login: {_ilgUsername} (Ver. {_ilgEdition})" : "";

            if (!string.IsNullOrWhiteSpace(_customSchedulePath) && File.Exists(_customSchedulePath))
            {
                IlgFilePathText.Text = $"ILGRadio: {Path.GetFileName(_customSchedulePath)}{loginSuffix}";
                ToolTip.SetTip(IlgFilePathText, _customSchedulePath);
            }
            else
            {
                string? localIlg = ScheduleParser.FindLocalIlgFile(AppContext.BaseDirectory);
                if (localIlg != null)
                {
                    IlgFilePathText.Text = $"ILGRadio: {Path.GetFileName(localIlg)} (in app folder){loginSuffix}";
                    ToolTip.SetTip(IlgFilePathText, localIlg);
                }
                else if (hasCreds)
                {
                    IlgFilePathText.Text = $"ILGRadio: Login saved ({_ilgUsername}, Ver. {_ilgEdition}) — click UPDATE ILG";
                }
                else
                {
                    IlgFilePathText.Text = "ILGRadio: Demo Sample (use UPDATE ILG or LOAD ILG FILE...)";
                }
            }
        }

        private void LoadDefaultSchedule()
        {
            string season = ScheduleParser.GetCurrentEibiSeasonCode(DateTime.UtcNow);

            if (string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase))
            {
                string? ilgPath = (!string.IsNullOrWhiteSpace(_customSchedulePath) && File.Exists(_customSchedulePath))
                    ? _customSchedulePath
                    : ScheduleParser.FindLocalIlgFile(AppContext.BaseDirectory);

                if (!string.IsNullOrWhiteSpace(ilgPath) && File.Exists(ilgPath))
                {
                    try
                    {
                        var parsed = ScheduleParser.LoadFromFilePath(ilgPath);
                        if (parsed.Count > 0)
                        {
                            _customSchedulePath = ilgPath;
                            _allEntries = parsed;
                            MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                            string name = Path.GetFileName(ilgPath);
                            UpdateDbSourceIndicator(ScheduleParser.DetectSourceLabel(_allEntries, name));
                            UpdateScheduleSourceUI();
                            StatusText.Text = $"Loaded {_allEntries.Count:N0} entries from {name}.";
                            UpdateFilteredList();
                            return;
                        }
                    }
                    catch { }
                }

                var sample = ScheduleParser.LoadEmbeddedIlgSample();
                if (sample.Count > 0)
                {
                    _allEntries = sample;
                    MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                    UpdateDbSourceIndicator("ILGRadio (Demo Sample)");
                    UpdateScheduleSourceUI();
                    StatusText.Text = $"Loaded {_allEntries.Count:N0} built-in ILGRadio demo entries (use UPDATE ILG or LOAD ILG FILE...).";
                    UpdateFilteredList();
                    return;
                }

                _activeScheduleMode = "EIBI";
                SaveSettings();
            }

            // 1. Cached EiBi
            string cachedSeasonPath = Path.Combine(AppPaths.ScheduleCacheDir, $"freq-{season}.txt");
            if (File.Exists(cachedSeasonPath))
            {
                try
                {
                    var parsed = ScheduleParser.LoadFromFilePath(cachedSeasonPath);
                    if (parsed.Count > 0)
                    {
                        _allEntries = parsed;
                        MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                        UpdateDbSourceIndicator($"EiBi (freq-{season}.txt)");
                        UpdateScheduleSourceUI();
                        StatusText.Text = $"Loaded {_allEntries.Count:N0} EiBi entries (freq-{season}.txt).";
                        UpdateFilteredList();
                        return;
                    }
                }
                catch { }
            }

            // 2. Embedded EiBi
            _allEntries = ScheduleParser.LoadEmbeddedEibi();
            MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
            UpdateDbSourceIndicator("EiBi (Built-in)");
            UpdateScheduleSourceUI();
            StatusText.Text = $"Loaded {_allEntries.Count:N0} built-in EiBi entries.";
            UpdateFilteredList();
        }

        private void UseEibiBtn_Click(object? sender, RoutedEventArgs e)
        {
            _activeScheduleMode = "EIBI";
            SaveSettings();
            LoadDefaultSchedule();
        }

        private void UseIlgBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_customSchedulePath) || !File.Exists(_customSchedulePath))
            {
                string? local = ScheduleParser.FindLocalIlgFile(AppContext.BaseDirectory);
                if (local != null) _customSchedulePath = local;
            }
            _activeScheduleMode = "ILG";
            SaveSettings();
            LoadDefaultSchedule();
        }

        private void DbSourceBadge_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase))
                UseIlgBtn_Click(sender, e);
            else
                UseEibiBtn_Click(sender, e);
        }

        private async void UpdateEibiBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (!string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase))
            {
                _activeScheduleMode = "EIBI";
                SaveSettings();
                LoadDefaultSchedule();
            }
            await CheckAndUpdateEibiAsync(manualTrigger: true);
        }

        private async Task CheckAndUpdateEibiAsync(bool manualTrigger)
        {
            if (!string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase) && !manualTrigger)
                return;

            try
            {
                if (manualTrigger)
                {
                    UpdateEibiBtn.IsEnabled = false;
                    StatusText.Text = "Checking eibispace.de for seasonal EiBi update...";
                }

                var result = await ScheduleDownloaders.DownloadEibiAsync(
                    AppPaths.ScheduleCacheDir, _lastEibiSeason, _lastEibiModifiedUtc, GetUserAgent());

                if (result.Status == ScheduleUpdateStatus.Updated && result.Entries != null)
                {
                    _lastEibiSeason = result.SeasonOrEdition ?? _lastEibiSeason;
                    _lastEibiModifiedUtc = result.LastModifiedUtc;
                    SaveSettings();

                    if (string.Equals(_activeScheduleMode, "EIBI", StringComparison.OrdinalIgnoreCase))
                    {
                        _allEntries = result.Entries;
                        MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                        UpdateDbSourceIndicator($"EiBi (freq-{_lastEibiSeason}.txt)");
                        UpdateScheduleSourceUI();
                        StatusText.Text = result.Message;
                        UpdateFilteredList();
                    }
                }
                else if (manualTrigger)
                {
                    StatusText.Text = result.Message;
                }
            }
            finally
            {
                if (manualTrigger) UpdateEibiBtn.IsEnabled = true;
            }
        }

        private async void UpdateIlgBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (!HasSavedIlgCredentials())
            {
                bool trigger = await PromptIlgLoginAsync();
                if (trigger) await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
                return;
            }
            await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: false);
        }

        private async void IlgLoginBtn_Click(object? sender, RoutedEventArgs e)
        {
            bool trigger = await PromptIlgLoginAsync();
            if (trigger) await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
        }

        private async Task<bool> PromptIlgLoginAsync()
        {
            string plain = CrossPlatformSecretStore.Unprotect(_ilgPasswordProtected);
            var res = await AppDialogs.ShowIlgLoginAsync(this, _ilgUsername, plain, _ilgEdition, _ilgAutoUpdate);
            if (res == null || !res.Saved) return false;

            if (res.Cleared)
            {
                _ilgUsername = "";
                _ilgPasswordProtected = "";
                _lastIlgModifiedUtc = null;
                SaveSettings();
                UpdateScheduleSourceUI();
                StatusText.Text = "Cleared saved ILGRadio credentials.";
                return false;
            }

            bool editionChanged = !string.Equals(_ilgEdition, res.Edition, StringComparison.OrdinalIgnoreCase);
            _ilgUsername = res.Username;
            _ilgPasswordProtected = string.IsNullOrEmpty(res.PasswordPlain) ? "" : CrossPlatformSecretStore.Protect(res.PasswordPlain);
            _ilgEdition = res.Edition;
            _ilgAutoUpdate = res.AutoUpdate;
            if (editionChanged) _lastIlgModifiedUtc = null;

            SaveSettings();
            UpdateScheduleSourceUI();
            return res.TriggerDownload;
        }

        private async Task CheckAndUpdateIlgAsync(bool manualTrigger, bool forceDownload = false)
        {
            if (_isUpdatingIlg) return;
            if (!manualTrigger && (!string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase) || !_ilgAutoUpdate))
                return;
            if (!HasSavedIlgCredentials()) return;

            string password = CrossPlatformSecretStore.Unprotect(_ilgPasswordProtected);
            if (string.IsNullOrEmpty(password))
            {
                if (manualTrigger) StatusText.Text = "Saved ILGRadio password could not be decrypted. Please re-enter it in ILG LOGIN.";
                return;
            }

            _isUpdatingIlg = true;
            try
            {
                if (manualTrigger) UpdateIlgBtn.IsEnabled = false;

                var result = await ScheduleDownloaders.DownloadIlgAsync(
                    AppPaths.ScheduleCacheDir,
                    _ilgUsername,
                    password,
                    _ilgEdition,
                    _lastIlgEdition,
                    _lastIlgModifiedUtc,
                    forceDownload,
                    GetUserAgent(),
                    onProgress: msg =>
                    {
                        if (manualTrigger) Dispatcher.UIThread.Post(() => StatusText.Text = msg);
                    });

                if (result.Status == ScheduleUpdateStatus.Updated && result.Entries != null && result.FilePath != null)
                {
                    _lastIlgEdition = result.SeasonOrEdition ?? _ilgEdition;
                    _lastIlgModifiedUtc = result.LastModifiedUtc;
                    _customSchedulePath = result.FilePath;
                    if (manualTrigger) _activeScheduleMode = "ILG";
                    SaveSettings();

                    if (string.Equals(_activeScheduleMode, "ILG", StringComparison.OrdinalIgnoreCase))
                    {
                        _allEntries = result.Entries;
                        MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                        UpdateDbSourceIndicator($"ILGRadio (Ver. {_lastIlgEdition})");
                        UpdateScheduleSourceUI();
                        StatusText.Text = result.Message;
                        UpdateFilteredList();
                    }
                }
                else if (result.Status == ScheduleUpdateStatus.AlreadyUpToDate && manualTrigger && result.FilePath != null)
                {
                    _customSchedulePath = result.FilePath;
                    _activeScheduleMode = "ILG";
                    SaveSettings();
                    LoadDefaultSchedule();
                    StatusText.Text = $"ILGRadio (Ver. {_ilgEdition}) is already up to date ({_allEntries.Count:N0} entries).";
                }
                else if (result.Status == ScheduleUpdateStatus.AuthFailed)
                {
                    StatusText.Text = result.Message;
                    if (manualTrigger)
                    {
                        bool retry = await AppDialogs.ShowConfirmAsync(
                            this,
                            "ILGRadio Authentication Failed",
                            $"ILGRadio rejected the login credentials (HTTP {result.HttpStatusCode}).\n\nUpdate your username and password now?");
                        if (retry)
                        {
                            _isUpdatingIlg = false;
                            UpdateIlgBtn.IsEnabled = true;
                            if (await PromptIlgLoginAsync())
                                await CheckAndUpdateIlgAsync(manualTrigger: true, forceDownload: true);
                        }
                    }
                }
                else if (manualTrigger)
                {
                    StatusText.Text = result.Message;
                }
            }
            finally
            {
                _isUpdatingIlg = false;
                if (manualTrigger) UpdateIlgBtn.IsEnabled = true;
            }
        }

        private async void LoadFileBtn_Click(object? sender, RoutedEventArgs e)
        {
            var topLevel = GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select ILGRadio (.csv, .txt, .dbf, or .zip) Schedule File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ILGRadio / Schedule Files") { Patterns = new[] { "*.csv", "*.txt", "*.dbf", "*.zip" } },
                    FilePickerFileTypes.All
                }
            });

            var file = files.FirstOrDefault();
            if (file == null) return;

            string? path = file.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;

            try
            {
                StatusText.Text = $"Parsing {Path.GetFileName(path)}...";
                var parsed = await Task.Run(() => ScheduleParser.LoadFromFilePath(path));
                if (parsed.Count == 0)
                {
                    await AppDialogs.ShowMessageAsync(
                        this,
                        "Empty Schedule File",
                        $"No schedule entries were found in \"{Path.GetFileName(path)}\".\n\nMake sure it is a valid ILGRadio (.csv, .txt, .dbf, or .zip) or EiBi schedule file.");
                    return;
                }

                _allEntries = parsed;
                _customSchedulePath = path;
                _activeScheduleMode = "ILG";
                SaveSettings();
                MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                string pickedName = Path.GetFileName(path);
                UpdateDbSourceIndicator(ScheduleParser.DetectSourceLabel(_allEntries, pickedName));
                UpdateScheduleSourceUI();
                StatusText.Text = $"Loaded {_allEntries.Count:N0} entries from {pickedName}.";
                UpdateFilteredList();
            }
            catch (Exception ex)
            {
                await AppDialogs.ShowMessageAsync(this, "Parse Error", $"Failed to parse file:\n{ex.Message}");
            }
        }

        // =========================================================================
        // CAT SERIAL CONNECTION & POLLING
        // =========================================================================

        private void RefreshPortsBtn_Click(object? sender, RoutedEventArgs e)
        {
            string? current = PortCombo.SelectedItem as string;
            RefreshComPorts();
            if (!string.IsNullOrEmpty(current) && PortCombo.ItemsSource is List<string> ports && ports.Contains(current))
                PortCombo.SelectedItem = current;
            int count = (PortCombo.ItemsSource as List<string>)?.Count ?? 0;
            StatusText.Text = $"Scanned serial ports: {count} found.";
        }

        private void TryAutoConnectCat()
        {
            if (string.IsNullOrWhiteSpace(_savedComPort)) return;
            if (PortCombo.ItemsSource is not List<string> ports || !ports.Contains(_savedComPort)) return;

            PortCombo.SelectedItem = _savedComPort;
            ConnectCat(_savedComPort, isAutoConnect: true);
        }

        private void ConnectBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (_cat.IsConnected)
            {
                DisconnectCat();
                return;
            }

            if (PortCombo.SelectedItem is not string portName)
            {
                StatusText.Text = "No serial / COM port selected.";
                return;
            }

            ConnectCat(portName, isAutoConnect: false);
        }

        private void ConnectCat(string portName, bool isAutoConnect)
        {
            try
            {
                int baud = int.Parse((BaudCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "38400");
                _cat.Connect(portName, baud);
                _pollTimer.Start();
                SaveSettings();

                ConnectBtn.Content = "DISCONNECT";
                ConnectBtn.Foreground = RedBrush;
                CatLed.Fill = RedBrush;
                CatBadgeText.Text = $"CAT ONLINE ({Path.GetFileName(portName)} @ {baud})";
                StatusText.Text = $"{(isAutoConnect ? "Auto-connected" : "Connected")} to FT-710 on {portName} at {baud} bps ({_allEntries.Count:N0} entries loaded).";
            }
            catch (Exception ex)
            {
                _cat.Disconnect();
                if (!isAutoConnect)
                    StatusText.Text = Ft710CatClient.FormatConnectErrorHint(ex, portName);
            }
        }

        private void DisconnectCat()
        {
            _pollTimer.Stop();
            _cat.Disconnect();
            UpdateSMeter(0);
            ConnectBtn.Content = "CONNECT CAT";
            ConnectBtn.Foreground = WhiteBrush;
            CatLed.Fill = LedOffBrush;
            CatBadgeText.Text = "CAT STANDBY";
            StatusText.Text = "CAT disconnected.";
        }

        private void PollRadio_Tick(object? sender, EventArgs e)
        {
            if (!_cat.IsConnected) return;
            try
            {
                if (_cat.PollOnce())
                {
                    UpdateSMeter(_cat.State.SMeterRaw);
                    RefreshVfoDisplay();
                    UpdateRxButtonsUI();
                }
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

        // =========================================================================
        // VFO, S-METER, BAND, MODE & RX CONTROLS
        // =========================================================================

        private void UpdateSMeter(int rawValue)
        {
            var (angle, label, isOverS9) = Ft710Protocol.ComputeSMeter(rawValue);
            _sMeterNeedleAngle.Angle = angle;
            SMeterDigitalText.Text = label;
            SMeterDigitalText.Foreground = isOverS9 ? BlueBrush : AmberBrush;
        }

        private void RefreshVfoDisplay()
        {
            long activeHz = Math.Clamp(_cat.State.ActiveFreqHz, 0, 99_999_999);
            long standbyHz = _cat.State.StandbyFreqHz;

            string digits = activeHz.ToString("D8", CultureInfo.InvariantCulture);
            Digit10MHz.Text = digits[0].ToString();
            Digit1MHz.Text = digits[1].ToString();
            Digit100kHz.Text = digits[2].ToString();
            Digit10kHz.Text = digits[3].ToString();
            Digit1kHz.Text = digits[4].ToString();
            Digit100Hz.Text = digits[5].ToString();
            Digit10Hz.Text = digits[6].ToString();
            Digit1Hz.Text = digits[7].ToString();

            Digit10MHz.Foreground = activeHz < 10_000_000 ? LeadingZeroBrush : WhiteBrush;
            Digit1MHz.Foreground = activeHz < 1_000_000 ? LeadingZeroBrush : WhiteBrush;

            VfoBFreqText.Text = Ft710Protocol.FormatFt710Frequency(standbyHz);
            ActiveVfoTagText.Text = _cat.State.IsVfoBActive ? "VFO-B" : "VFO-A";
            SubVfoTagText.Text = _cat.State.IsVfoBActive ? "VFO-A" : "VFO-B";
            ModeBadgeText.Text = _cat.State.ActiveMode;
            VfoBModeText.Text = _cat.State.StandbyMode;

            IBrush activeBadgeBg = Application.Current?.TryFindResource("Ft710BlueBadgeBrush", out var bObj) == true && bObj is IBrush b ? b : BlueBrush;
            VfoAModeBorder.Background = _cat.State.IsVfoBActive ? BlueDimBrush : activeBadgeBg;
            VfoBModeBorder.Background = _cat.State.IsVfoBActive ? activeBadgeBg : BlueDimBrush;
            VfoALabelText.Foreground = _cat.State.IsVfoBActive ? GrayBrush : WhiteBrush;
            VfoBLabelText.Foreground = _cat.State.IsVfoBActive ? WhiteBrush : GrayBrush;

            foreach (var (btn, mode) in _modeButtons)
                SetKeyHighlighted(btn, string.Equals(mode.Label, _cat.State.ActiveMode, StringComparison.OrdinalIgnoreCase));

            foreach (var (btn, band) in _swlBandButtons)
                SetKeyHighlighted(btn, band.MaxHz > band.MinHz && activeHz >= band.MinHz && activeHz <= band.MaxHz);

            bool matchedHam = false;
            Button? genBtn = null;
            foreach (var (btn, band) in _hamBandButtons)
            {
                if (band.Label == "GEN") { genBtn = btn; continue; }
                bool hit = band.MaxHz > band.MinHz && activeHz >= band.MinHz && activeHz <= band.MaxHz;
                if (hit) matchedHam = true;
                SetKeyHighlighted(btn, hit);
            }
            if (genBtn != null) SetKeyHighlighted(genBtn, !matchedHam);

            double newKhz = activeHz / 1000.0;
            if (Math.Abs(newKhz - _currentFreqKhz) >= 0.05)
            {
                _currentFreqKhz = newKhz;
                UpdateFilteredList();
            }
        }

        private void UpdateRxButtonsUI()
        {
            RxAttValueText.Text = Ft710Protocol.FormatAttLabel(_cat.State.RxAttLevel);
            RxIpoValueText.Text = Ft710Protocol.FormatIpoLabel(_cat.State.RxIpoLevel);
            RxNbValueText.Text = _cat.State.RxNbOn ? "ON" : "OFF";
            RxNrValueText.Text = _cat.State.RxNrOn ? "ON" : "OFF";
            RxAgcValueText.Text = Ft710Protocol.FormatAgcLabel(_cat.State.RxAgcMode);

            SetKeyHighlighted(RxAttBtn, _cat.State.RxAttLevel > 0);
            SetKeyHighlighted(RxIpoBtn, _cat.State.RxIpoLevel > 0);
            SetKeyHighlighted(RxNbBtn, _cat.State.RxNbOn);
            SetKeyHighlighted(RxNrBtn, _cat.State.RxNrOn);
            SetKeyHighlighted(RxAgcBtn, _cat.State.RxAgcMode == 0);
        }

        private void RxAttBtn_Click(object? sender, RoutedEventArgs e) { StatusText.Text = _cat.CycleAtt(); UpdateRxButtonsUI(); }
        private void RxIpoBtn_Click(object? sender, RoutedEventArgs e) { StatusText.Text = _cat.CycleIpo(); UpdateRxButtonsUI(); }
        private void RxNbBtn_Click(object? sender, RoutedEventArgs e) { StatusText.Text = _cat.ToggleNb(); UpdateRxButtonsUI(); }
        private void RxNrBtn_Click(object? sender, RoutedEventArgs e) { StatusText.Text = _cat.ToggleNr(); UpdateRxButtonsUI(); }
        private void RxAgcBtn_Click(object? sender, RoutedEventArgs e) { StatusText.Text = _cat.CycleAgc(); UpdateRxButtonsUI(); }

        private void SwapVfoBtn_Click(object? sender, RoutedEventArgs e)
        {
            StatusText.Text = _cat.SwapVfo();
            RefreshVfoDisplay();
        }

        private void OnBandButtonClicked(BandDefinition band)
        {
            StatusText.Text = _cat.SelectBand(band);
            RefreshVfoDisplay();
        }

        private void OnModeButtonClicked(ModeDefinition mode)
        {
            StatusText.Text = _cat.SetActiveMode(mode);
            RefreshVfoDisplay();
        }

        private void BandBankSwlBtn_Click(object? sender, RoutedEventArgs e) => ApplyBandBank("SWL", saveToDisk: true);
        private void BandBankHamBtn_Click(object? sender, RoutedEventArgs e) => ApplyBandBank("HAM", saveToDisk: true);

        private void ApplyBandBank(string bank, bool saveToDisk)
        {
            _activeBandBank = string.Equals(bank, "HAM", StringComparison.OrdinalIgnoreCase) ? "HAM" : "SWL";
            bool isHam = _activeBandBank == "HAM";
            SwlBandsPanel.IsVisible = !isHam;
            HamBandsPanel.IsVisible = isHam;
            SetAmberHighlighted(BandBankSwlBtn, !isHam);
            SetAmberHighlighted(BandBankHamBtn, isHam);
            if (saveToDisk) SaveSettings();
            if (_showFullBand) UpdateFilteredList();
        }

        private void FreqDigit_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            if (sender is not Border border || border.Tag is not string tagStr || !long.TryParse(tagStr, out long stepHz))
                return;

            long delta = e.Delta.Y >= 0 ? stepHz : -stepHz;
            long targetHz = Math.Clamp(_cat.State.ActiveFreqHz + delta, Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            StatusText.Text = _cat.TuneActiveVfo(targetHz, modeName: null, $"wheel {(delta > 0 ? "+" : "-")}{Ft710Protocol.FormatStepLabel(stepHz)}");
            RefreshVfoDisplay();
            e.Handled = true;
        }

        // =========================================================================
        // DIRECT FREQUENCY ENTRY & KEYBOARD SHORTCUTS
        // =========================================================================

        private void DirectFreqBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (DirectFreqPanel.IsVisible) CloseDirectFreqEntry();
            else OpenDirectFreqEntry();
        }

        private void DirectFreqOpen_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            OpenDirectFreqEntry();
            e.Handled = true;
        }

        private void FreqDigitsPanel_DoubleTapped(object? sender, TappedEventArgs e)
        {
            OpenDirectFreqEntry();
            e.Handled = true;
        }

        private void OpenDirectFreqEntry()
        {
            DirectFreqBox.Text = (_cat.State.ActiveFreqHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            FreqDigitsPanel.IsVisible = false;
            DirectFreqPanel.IsVisible = true;
            DirectFreqBox.Focus();
            DirectFreqBox.SelectAll();
        }

        private void CloseDirectFreqEntry()
        {
            DirectFreqPanel.IsVisible = false;
            FreqDigitsPanel.IsVisible = true;
        }

        private void DirectFreqCancelBtn_Click(object? sender, RoutedEventArgs e) => CloseDirectFreqEntry();
        private void DirectFreqApplyBtn_Click(object? sender, RoutedEventArgs e) => ApplyDirectFrequencyInput();

        private void DirectFreqBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { ApplyDirectFrequencyInput(); e.Handled = true; }
            else if (e.Key == Key.Escape) { CloseDirectFreqEntry(); e.Handled = true; }
        }

        private void ApplyDirectFrequencyInput()
        {
            if (!Ft710Protocol.TryParseFrequencyInput(DirectFreqBox.Text, out long freqHz))
            {
                StatusText.Text = "Invalid frequency. Enter kHz (e.g. 9420) or MHz (e.g. 9.420 or 7.355.000) between 30 kHz and 75 MHz.";
                DirectFreqBox.SelectAll();
                DirectFreqBox.Focus();
                return;
            }
            CloseDirectFreqEntry();
            StatusText.Text = _cat.TuneActiveVfo(freqHz, modeName: null, "direct entry");
            RefreshVfoDisplay();
        }

        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (DirectFreqPanel.IsVisible) { CloseDirectFreqEntry(); e.Handled = true; return; }
                if (_isSettingsOpen) { SetSettingsDrawerOpen(false); e.Handled = true; return; }
            }

            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.None && FocusManager?.GetFocusedElement() is not TextBox && !_isSettingsOpen)
            {
                OpenDirectFreqEntry();
                e.Handled = true;
            }
        }

        // =========================================================================
        // SCHEDULE TABLE, FAVORITES, SEARCH & GRID SQUARE
        // =========================================================================

        private void TabScheduleBtn_Click(object? sender, RoutedEventArgs e) => ApplyActiveViewTab(showFavorites: false);
        private void TabFavoritesBtn_Click(object? sender, RoutedEventArgs e) => ApplyActiveViewTab(showFavorites: true);

        private void ApplyActiveViewTab(bool showFavorites)
        {
            _showingFavorites = showFavorites;
            StationsGrid.IsVisible = !showFavorites;
            FavoritesGrid.IsVisible = showFavorites;
            RemoveFavoriteBtn.IsVisible = showFavorites;
            SetKeyHighlighted(TabScheduleBtn, !showFavorites);
            SetAmberHighlighted(TabFavoritesBtn, showFavorites);
            if (showFavorites) RefreshFavoritesGrid();
            else UpdateFilteredList();
        }

        private void RefreshFavoritesGrid()
        {
            string q = SearchBox.Text?.Trim() ?? "";
            var list = string.IsNullOrEmpty(q)
                ? _favorites.OrderBy(f => f.FrequencyKhz).ToList()
                : _favorites.Where(f =>
                    f.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    f.Notes.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    f.Mode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    f.FrequencyDisplay.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f.FrequencyKhz).ToList();

            FavoritesGrid.ItemsSource = list;
            StationCountText.Text = $"{list.Count} favorite{(list.Count == 1 ? "" : "s")}";
        }

        private async void AddFavoriteBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (!_showingFavorites && StationsGrid.SelectedItem is ScheduleEntry selected)
            {
                if (!_favorites.Any(f => Math.Abs(f.FrequencyKhz - selected.FrequencyKhz) < 0.05 && f.Name.Equals(selected.StationName, StringComparison.OrdinalIgnoreCase)))
                {
                    _favorites.Add(new FavoriteStation
                    {
                        FrequencyKhz = selected.FrequencyKhz,
                        Mode = "AM",
                        Name = string.IsNullOrWhiteSpace(selected.StationName) ? $"{selected.FrequencyKhz:F1} kHz" : selected.StationName,
                        Notes = selected.TransmitterSite
                    });
                    AppDataStore.SaveFavorites(_favorites);
                    StatusText.Text = $"Saved \"{selected.StationName}\" ({selected.FrequencyKhz:F1} kHz) to Favorites.";
                }
                else
                {
                    StatusText.Text = $"\"{selected.StationName}\" is already in Favorites.";
                }
                return;
            }

            var fav = await AppDialogs.ShowAddFavoriteAsync(this, Math.Round(_cat.State.ActiveFreqHz / 1000.0, 1), _cat.State.ActiveMode);
            if (fav != null)
            {
                _favorites.Add(fav);
                AppDataStore.SaveFavorites(_favorites);
                if (_showingFavorites) RefreshFavoritesGrid();
                StatusText.Text = $"Saved \"{fav.Name}\" ({fav.FrequencyKhz:F1} kHz {fav.Mode}) to Favorites.";
            }
        }

        private void RemoveFavoriteBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav) return;
            _favorites.Remove(fav);
            AppDataStore.SaveFavorites(_favorites);
            RefreshFavoritesGrid();
            StatusText.Text = $"Removed \"{fav.Name}\" from Favorites.";
        }

        private void StationsGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (StationsGrid.SelectedItem is not ScheduleEntry entry) return;
            DetailCirafText.Text = string.IsNullOrWhiteSpace(entry.CirafZones) ? "—" : entry.CirafZones;
            DetailRemarksText.Text = string.IsNullOrWhiteSpace(entry.Remarks)
                ? $"{entry.StationName}  |  {entry.TransmitterSite}  |  {entry.Language}"
                : entry.Remarks;
        }

        private void StationsGrid_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (StationsGrid.SelectedItem is not ScheduleEntry entry) return;
            StatusText.Text = _cat.TuneActiveVfo((long)Math.Round(entry.FrequencyKhz * 1000.0), "AM", entry.StationName);
            RefreshVfoDisplay();
        }

        private void FavoritesGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav) return;
            DetailCirafText.Text = "★ FAVORITE";
            DetailRemarksText.Text = $"{fav.Name} ({fav.FrequencyKhz:F1} kHz {fav.Mode})" + (string.IsNullOrEmpty(fav.Notes) ? "" : $"  |  {fav.Notes}");
        }

        private void FavoritesGrid_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (FavoritesGrid.SelectedItem is not FavoriteStation fav) return;
            StatusText.Text = _cat.TuneActiveVfo((long)Math.Round(fav.FrequencyKhz * 1000.0), fav.Mode, fav.Name);
            RefreshVfoDisplay();
        }

        private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (_showingFavorites) RefreshFavoritesGrid();
            else UpdateFilteredList();
        }

        private void ClearSearchBtn_Click(object? sender, RoutedEventArgs e) => SearchBox.Text = "";

        private void FullBandBtn_Click(object? sender, RoutedEventArgs e)
        {
            _showFullBand = !_showFullBand;
            SaveSettings();
            UpdateQuickFilterButtons();
            if (_showingFavorites) ApplyActiveViewTab(showFavorites: false);
            else UpdateFilteredList();
        }

        private void QuickSpanBtn_Click(object? sender, RoutedEventArgs e)
        {
            ToleranceCombo.SelectedIndex = (ToleranceCombo.SelectedIndex + 1) % ToleranceCombo.Items.Count;
        }

        private void QuickAllHoursBtn_Click(object? sender, RoutedEventArgs e)
        {
            IgnoreTimeCheck.IsChecked = IgnoreTimeCheck.IsChecked != true;
        }

        private void FilterCriteria_Changed(object? sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            SaveSettings();
            UpdateQuickFilterButtons();
            UpdateFilteredList();
        }

        private void UpdateQuickFilterButtons()
        {
            string spanVal = (ToleranceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0";
            QuickSpanBtn.Content = $"SPAN: ±{spanVal} kHz";
            bool allHours = IgnoreTimeCheck.IsChecked == true;
            QuickAllHoursBtn.Content = allHours ? "UTC: ALL HOURS" : "UTC: LIVE";
            SetAmberHighlighted(QuickAllHoursBtn, allHours);
            SetKeyHighlighted(FullBandBtn, _showFullBand);
        }

        private void UpdateFilteredList()
        {
            string spanStr = (ToleranceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0";
            double toleranceKhz = double.TryParse(spanStr, CultureInfo.InvariantCulture, out double t) ? t : 0;

            var (matches, label) = ScheduleParser.FilterEntries(
                _allEntries,
                _cat.State.ActiveFreqHz,
                _activeBandBank,
                toleranceKhz,
                IgnoreTimeCheck.IsChecked == true,
                _showFullBand,
                SearchBox.Text,
                DateTime.UtcNow);

            StationsGrid.ItemsSource = matches;
            if (!_showingFavorites)
                StationCountText.Text = label;
        }

        private void GridSquareBox_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            ApplyGridSquare(GridSquareBox.Text ?? "", saveToDisk: true, refreshTable: true);
        }

        private void ApplyGridSquare(string rawGrid, bool saveToDisk, bool refreshTable)
        {
            if (MaidenheadCalculator.TryParseMaidenhead(rawGrid, out double lat, out double lon, out string normalized))
            {
                _homeLatDeg = lat;
                _homeLonDeg = lon;
                _homeGrid = normalized;

                GridSquareBox.Foreground = WhiteBrush;
                GridSquareBox.BorderBrush = BlueBrush;

                string latDir = lat >= 0 ? "N" : "S";
                string lonDir = lon >= 0 ? "E" : "W";
                QthHeaderText.Text = $"QTH: {normalized} ({Math.Abs(lat):F2}°{latDir}, {Math.Abs(lon):F2}°{lonDir})";

                MaidenheadCalculator.RecalculateAllPaths(_allEntries, _homeLatDeg, _homeLonDeg);
                if (saveToDisk) SaveSettings();
                if (refreshTable) UpdateFilteredList();
            }
            else
            {
                GridSquareBox.Foreground = AmberBrush;
                GridSquareBox.BorderBrush = RedBrush;
            }
        }

        // =========================================================================
        // SETTINGS DRAWER, APP UPDATES & ABOUT
        // =========================================================================

        private void SettingsToggleBtn_Click(object? sender, RoutedEventArgs e) => SetSettingsDrawerOpen(!_isSettingsOpen);
        private void CloseSettingsBtn_Click(object? sender, RoutedEventArgs e) => SetSettingsDrawerOpen(false);
        private void SettingsBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e) => SetSettingsDrawerOpen(false);

        private void SetSettingsDrawerOpen(bool open)
        {
            _isSettingsOpen = open;
            SettingsOverlay.IsVisible = open;
            SetKeyHighlighted(SettingsToggleBtn, open);
        }

        private void AppAutoUpdateCheck_Changed(object? sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;
            _appAutoUpdate = AppAutoUpdateCheck.IsChecked == true;
            SaveSettings();
        }

        private void CheckAppUpdateBtn_Click(object? sender, RoutedEventArgs e)
        {
            _ = CheckForAppUpdateAsync(manualTrigger: true);
        }

        private async void AppUpdateBadgeBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (_availableAppUpdate != null)
                await OpenUpdateDialogAsync(_availableAppUpdate);
            else
                await CheckForAppUpdateAsync(manualTrigger: true);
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
                    if (!IsVisible) return;
                }
                else
                {
                    CheckAppUpdateBtn.IsEnabled = false;
                    CheckAppUpdateBtn.Content = "CHECKING...";
                    StatusText.Text = "Checking GitHub Releases for 710 SWL updates...";
                }

                var currentVersion = AppUpdater.GetCurrentVersion();
                using var client = AppUpdater.CreateUpdateHttpClient(GetUserAgent(), TimeSpan.FromSeconds(15));
                var latest = await AppUpdater.FetchLatestReleaseAsync(client, _appInstallMode);

                if (!IsVisible) return;

                if (latest != null && AppUpdater.IsNewerVersion(currentVersion, latest.Version))
                {
                    _availableAppUpdate = latest;
                    AppUpdateBadgeBtn.Content = $"UPDATE {latest.TagName}";
                    AppUpdateBadgeBtn.IsVisible = true;
                    StatusText.Text = $"App update available: 710 SWL {latest.TagName} (installed: {AppUpdater.FormatVersion(currentVersion)}).";

                    bool skipped = string.Equals(_skippedAppVersion, latest.TagName, StringComparison.OrdinalIgnoreCase);
                    if (manualTrigger || !skipped)
                        await OpenUpdateDialogAsync(latest);
                }
                else
                {
                    _availableAppUpdate = null;
                    AppUpdateBadgeBtn.IsVisible = false;
                    if (manualTrigger)
                    {
                        string cur = AppUpdater.FormatVersion(currentVersion);
                        StatusText.Text = $"710 SWL {cur} is up to date.";
                        await AppDialogs.ShowMessageAsync(this, "710 SWL is Up to Date", $"You are already running the latest version of 710 SWL ({cur}).");
                    }
                }
            }
            catch (Exception ex)
            {
                if (manualTrigger && IsVisible)
                {
                    StatusText.Text = $"App update check failed: {ex.Message}";
                    bool open = await AppDialogs.ShowConfirmAsync(
                        this,
                        "Update Check Failed",
                        $"Could not check GitHub Releases right now:\n{ex.Message}\n\nOpen the GitHub Releases page in your browser?");
                    if (open) UrlLauncher.OpenExternalUrl(AppUpdater.ReleasesPageUrl);
                }
            }
            finally
            {
                _isCheckingAppUpdate = false;
                CheckAppUpdateBtn.IsEnabled = true;
                CheckAppUpdateBtn.Content = "CHECK FOR UPDATES";
            }
        }

        private async Task OpenUpdateDialogAsync(AppReleaseInfo release)
        {
            var result = await AppDialogs.ShowAppUpdateAsync(
                this,
                release,
                AppUpdater.FormatVersion(AppUpdater.GetCurrentVersion()),
                prepareForShutdown: () => { SaveSettings(); DisconnectCat(); },
                shutdownApp: () =>
                {
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        desktop.Shutdown();
                    else
                        Close();
                });

            if (result == UpdateDialogAction.SkipVersion)
            {
                _skippedAppVersion = release.TagName;
                SaveSettings();
                StatusText.Text = $"Skipped auto-prompt for {release.TagName}. Click UPDATE {release.TagName} anytime to install.";
            }
        }

        private async void AboutBtn_Click(object? sender, RoutedEventArgs e)
        {
            await AppDialogs.ShowAboutAsync(this, AppUpdater.FormatVersion(AppUpdater.GetCurrentVersion()));
        }

        protected override void OnClosed(EventArgs e)
        {
            _clockTimer.Stop();
            SaveSettings();
            DisconnectCat();
            base.OnClosed(e);
        }
    }
}
