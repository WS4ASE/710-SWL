using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using FT710Monitor.Core.Models;
using FT710Monitor.Core.Platform;
using FT710Monitor.Core.Radio;
using FT710Monitor.Core.Schedules;

namespace FT710Monitor.Desktop
{
    public partial class DxCatchWindow : Window
    {
        private List<ScheduleEntry> _entries;
        private readonly ObservableCollection<DxCatchTimer> _timers;
        private readonly Action<long, string, string> _tuneCallback;
        private readonly IPlatformServices _platform;
        private bool _onAirOnly = false;

        public DxCatchWindow() : this(new List<ScheduleEntry>(), new ObservableCollection<DxCatchTimer>(), (_, _, _) => { }, new DefaultPlatformServices())
        {
        }

        public DxCatchWindow(
            List<ScheduleEntry> entries,
            ObservableCollection<DxCatchTimer> timers,
            Action<long, string, string> tuneCallback,
            IPlatformServices platform)
        {
            InitializeComponent();
            _entries = entries;
            _timers = timers;
            _tuneCallback = tuneCallback;
            _platform = platform;

            TimersGrid.ItemsSource = _timers;
            RefreshFilteredView();
        }

        public void RefreshSchedule(List<ScheduleEntry> entries)
        {
            _entries = entries;
            RefreshFilteredView();
        }

        private void RefreshFilteredView()
        {
            string q = BrowserSearchBox?.Text?.Trim() ?? "";
            DateTime now = DateTime.UtcNow;
            int nowMin = now.Hour * 60 + now.Minute;

            var filtered = _entries.Where(e =>
            {
                if (_onAirOnly && !ScheduleParser.IsEntryOnAirAt(e, now.DayOfWeek, nowMin))
                    return false;

                if (string.IsNullOrEmpty(q))
                    return true;

                return e.StationName.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.Language.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.LanguageDisplay.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.TargetArea.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.TargetDisplay.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.TransmitterSite.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || e.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(q, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            BrowserGrid.ItemsSource = filtered;
            if (MatchCountText != null)
                MatchCountText.Text = $"{filtered.Count:N0} entries";
        }

        private void BrowserSearchBox_TextChanged(object? sender, TextChangedEventArgs e) => RefreshFilteredView();

        private void ClearBrowserSearchBtn_Click(object? sender, RoutedEventArgs e)
        {
            BrowserSearchBox.Text = "";
            BrowserSearchBox.Focus();
        }

        private void OnAirOnlyBtn_Click(object? sender, RoutedEventArgs e)
        {
            _onAirOnly = !_onAirOnly;
            OnAirOnlyBtn.Content = _onAirOnly ? "ON AIR NOW: ON" : "ON AIR NOW: OFF";
            OnAirOnlyBtn.BorderBrush = new SolidColorBrush(Color.Parse(_onAirOnly ? "#888CFF" : "#060606"));
            RefreshFilteredView();
        }

        private void BrowserGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (BrowserGrid.SelectedItem is not ScheduleEntry entry) return;
            int hh = Math.Clamp(entry.StartMinutesUtc / 60, 0, 23);
            int mm = Math.Clamp(entry.StartMinutesUtc % 60, 0, 59);
            TimerUtcBox.Text = $"{hh:D2}:{mm:D2}";
            TimerFreqBox.Text = entry.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture);
            TimerLabelBox.Text = entry.StationName;
        }

        private void BrowserGrid_DoubleTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Control c && c.FindAncestorOfType<DataGridRow>() != null)
            {
                TuneSelected();
            }
        }

        private void LocationCell_PointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (sender is not Control fe || fe.DataContext is not ScheduleEntry entry)
                return;

            string? url = entry.GoogleMapsUrl;
            if (string.IsNullOrWhiteSpace(url))
                return;

            try
            {
                _platform.OpenUrl(url);
                e.Handled = true;
            }
            catch
            {
                // Ignore browser launch errors
            }
        }

        private void TuneSelectedBtn_Click(object? sender, RoutedEventArgs e) => TuneSelected();

        private void TuneSelected()
        {
            if (BrowserGrid.SelectedItem is not ScheduleEntry entry) return;
            long freqHz = (long)Math.Round(entry.FrequencyKhz * 1000.0);
            _tuneCallback(freqHz, Ft710Protocol.GetDefaultModeForFrequency(freqHz), entry.StationName);
        }

        private void ArmTimerBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (!TryParseUtcTime(TimerUtcBox.Text ?? "", out int targetMin))
            {
                TimerUtcBox.Focus();
                return;
            }

            if (!double.TryParse((TimerFreqBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double freqKhz) || freqKhz < Ft710Protocol.MinFreqKhz)
            {
                TimerFreqBox.Focus();
                return;
            }

            string mode = (TimerModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";
            string label = string.IsNullOrWhiteSpace(TimerLabelBox.Text) ? $"{freqKhz:F1} kHz" : TimerLabelBox.Text.Trim();

            _timers.Add(new DxCatchTimer
            {
                TargetMinuteUtc = targetMin,
                FrequencyKhz = freqKhz,
                Mode = mode,
                Label = label,
                StatusText = "ARMED"
            });
        }

        private void RemoveTimerBtn_Click(object? sender, RoutedEventArgs e)
        {
            if (TimersGrid.SelectedItem is DxCatchTimer timer)
                _timers.Remove(timer);
        }

        private static bool TryParseUtcTime(string? raw, out int totalMinutes)
        {
            totalMinutes = 0;
            string s = (raw ?? "").Trim().Replace(":", "");
            if (s.Length == 4 && int.TryParse(s[..2], out int hh) && int.TryParse(s[2..], out int mm) &&
                hh is >= 0 and <= 23 && mm is >= 0 and <= 59)
            {
                totalMinutes = hh * 60 + mm;
                return true;
            }
            return false;
        }
    }
}
