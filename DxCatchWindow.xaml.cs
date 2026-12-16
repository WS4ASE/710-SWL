using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FT710Monitor
{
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

    public partial class DxCatchWindow : Window
    {
        private readonly List<ScheduleEntry> _entries;
        private readonly ObservableCollection<DxCatchTimer> _timers;
        private readonly Action<long, string, string> _tuneAction;
        private readonly Action _timersChangedCallback;
        private readonly ICollectionView _view;
        private bool _onAirOnly = false;

        public DxCatchWindow(
            List<ScheduleEntry> entries,
            ObservableCollection<DxCatchTimer> timers,
            Action<long, string, string> tuneAction,
            Action timersChangedCallback)
        {
            InitializeComponent();
            _entries = entries;
            _timers = timers;
            _tuneAction = tuneAction;
            _timersChangedCallback = timersChangedCallback;

            _view = CollectionViewSource.GetDefaultView(_entries);
            _view.Filter = FilterEntry;
            BrowserGrid.ItemsSource = _view;
            TimersGrid.ItemsSource = _timers;
            UpdateMatchCount();
        }

        public void RefreshSchedule(List<ScheduleEntry> newEntries)
        {
            _entries.Clear();
            _entries.AddRange(newEntries);
            _view.Refresh();
            UpdateMatchCount();
        }

        private bool FilterEntry(object obj)
        {
            if (obj is not ScheduleEntry e) return false;

            if (_onAirOnly)
            {
                DateTime now = DateTime.UtcNow;
                int nowMin = now.Hour * 60 + now.Minute;
                if (!IsTimeActive(e.StartMinutesUtc, e.EndMinutesUtc, nowMin))
                    return false;
            }

            string q = SearchBox?.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(q))
                return true;

            return e.StationName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Language.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.TargetArea.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.TargetDisplay.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.TransmitterSite.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Remarks.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.TimeWindow.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture).Contains(q, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTimeActive(int startMin, int endMin, int nowMin)
        {
            if (startMin == 0 && endMin == 1440) return true;
            if (startMin <= endMin) return nowMin >= startMin && nowMin < endMin;
            return nowMin >= startMin || nowMin < endMin;
        }

        private void UpdateMatchCount()
        {
            int count = _view.Cast<object>().Count();
            MatchCountText.Text = $"{count:N0} broadcasts";
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _view.Refresh();
            UpdateMatchCount();
        }

        private void ClearSearch_Click(object sender, RoutedEventArgs e) => SearchBox.Text = "";

        private void OnAirOnlyBtn_Click(object sender, RoutedEventArgs e)
        {
            _onAirOnly = !_onAirOnly;
            OnAirOnlyBtn.Content = _onAirOnly ? "ON AIR NOW: ON" : "ON AIR NOW: OFF";
            OnAirOnlyBtn.BorderBrush = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_onAirOnly ? "#888CFF" : "#060606"));
            _view.Refresh();
            UpdateMatchCount();
        }

        private void BrowserGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (BrowserGrid.SelectedItem is not ScheduleEntry entry) return;
            int hh = Math.Clamp(entry.StartMinutesUtc / 60, 0, 23);
            int mm = Math.Clamp(entry.StartMinutesUtc % 60, 0, 59);
            TimerUtcBox.Text = $"{hh:D2}:{mm:D2}";
            TimerFreqBox.Text = entry.FrequencyKhz.ToString("F1", CultureInfo.InvariantCulture);
            TimerLabelBox.Text = entry.StationName;
        }

        private void BrowserGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DependencyObject? dep = e.OriginalSource as DependencyObject;
            while (dep != null)
            {
                if (dep is System.Windows.Controls.DataGridRow)
                {
                    TuneSelected();
                    return;
                }
                if (dep is System.Windows.Controls.Primitives.DataGridColumnHeader)
                    return;
                dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
            }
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
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                e.Handled = true;
            }
            catch
            {
            }
        }
        private void TuneNowBtn_Click(object sender, RoutedEventArgs e) => TuneSelected();

        private void TuneSelected()
        {
            if (BrowserGrid.SelectedItem is not ScheduleEntry entry) return;
            long freqHz = (long)Math.Round(entry.FrequencyKhz * 1000.0);
            string mode = (TimerModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";
            _tuneAction(freqHz, mode, entry.StationName);
        }

        private void ArmTimerBtn_Click(object sender, RoutedEventArgs e)
        {
            string rawTime = TimerUtcBox.Text.Trim().Replace("Z", "", StringComparison.OrdinalIgnoreCase);
            if (!TryParseUtcHhMm(rawTime, out int targetMinute))
            {
                MessageBox.Show("Enter UTC time as HH:MM (for example 02:00 or 2130).", "DX Catch Timer",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!double.TryParse(TimerFreqBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double freqKhz)
                || freqKhz < 30.0 || freqKhz > 75000.0)
            {
                MessageBox.Show("Enter a valid frequency in kHz (30.0 to 75000.0).", "DX Catch Timer",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string mode = (TimerModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AM";
            string label = string.IsNullOrWhiteSpace(TimerLabelBox.Text) ? $"{freqKhz:F1} kHz" : TimerLabelBox.Text.Trim();

            _timers.Add(new DxCatchTimer
            {
                TargetMinuteUtc = targetMinute,
                FrequencyKhz = freqKhz,
                Mode = mode,
                Label = label,
                IsArmed = true,
                StatusText = "ARMED"
            });
            _timersChangedCallback();
        }

        private static bool TryParseUtcHhMm(string raw, out int minuteOfDay)
        {
            minuteOfDay = 0;
            string clean = raw.Replace(":", "");
            if (clean.Length != 4 || !int.TryParse(clean.AsSpan(0, 2), out int hh) || !int.TryParse(clean.AsSpan(2, 2), out int mm))
                return false;
            if (hh < 0 || hh > 23 || mm < 0 || mm > 59)
                return false;
            minuteOfDay = hh * 60 + mm;
            return true;
        }

        private void RemoveTimerBtn_Click(object sender, RoutedEventArgs e)
        {
            if (TimersGrid.SelectedItem is DxCatchTimer timer)
            {
                _timers.Remove(timer);
                _timersChangedCallback();
            }
        }

        private void ClearTimersBtn_Click(object sender, RoutedEventArgs e)
        {
            _timers.Clear();
            _timersChangedCallback();
        }
    }
}
