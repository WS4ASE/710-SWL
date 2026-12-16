using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Swl710.Core.Models;
using Swl710.Core.Platform;
using Swl710.Core.Radio;
using Swl710.Core.Schedules;
using Swl710.Core.Updates;

namespace Swl710.Desktop.Dialogs
{
    public sealed record IlgLoginDialogResult(
        bool Saved,
        bool TriggerDownload,
        bool Cleared,
        string Username,
        string PasswordPlain,
        string Edition,
        bool AutoUpdate);

    public enum UpdateDialogAction
    {
        Later,
        SkipVersion,
        InstallStarted
    }

    public static class AppDialogs
    {
        private static readonly IBrush DialogBg = Brush.Parse("#141414");
        private static readonly IBrush CardBg = Brush.Parse("#0D0C0A");
        private static readonly IBrush InputBg = Brush.Parse("#242424");
        private static readonly IBrush BorderMuted = Brush.Parse("#3E3E3E");
        private static readonly IBrush AmberBrush = Brush.Parse("#F88000");
        private static readonly IBrush BlueBrush = Brush.Parse("#6064F8");
        private static readonly IBrush HyperBrush = Brush.Parse("#888CFF");
        private static readonly IBrush WhiteBrush = Brush.Parse("#F8FCF8");
        private static readonly IBrush MutedBrush = Brush.Parse("#B8B8B8");

        private static Window CreateStyledDialog(Window owner, string title, double width)
        {
            var dlg = new Window
            {
                Title = title,
                Width = width,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                Background = DialogBg,
                Foreground = WhiteBrush,
                Icon = owner.Icon
            };
            dlg.Opened += (_, _) => NativeWindowChrome.ApplyDarkTitleBar(dlg);
            return dlg;
        }

        private static Button MakeSoftButton(string text, bool amberAccent = false)
        {
            var btn = new Button { Content = text, Padding = new Thickness(14, 7) };
            btn.Classes.Add("ft-soft");
            if (amberAccent)
            {
                btn.BorderBrush = AmberBrush;
                btn.Foreground = AmberBrush;
            }
            return btn;
        }

        private static Button MakeLinkButton(string text, string url)
        {
            var btn = new Button
            {
                Content = text,
                Foreground = HyperBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand),
                FontSize = 12.5
            };
            btn.Click += (_, _) => UrlLauncher.OpenExternalUrl(url);
            return btn;
        }

        public static async Task ShowMessageAsync(Window owner, string title, string message)
        {
            var dlg = CreateStyledDialog(owner, title, 430);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 14 };
            root.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), Foreground = AmberBrush, FontWeight = FontWeight.Bold, FontSize = 13.5 });
            root.Children.Add(new TextBlock { Text = message, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 });

            var okBtn = MakeSoftButton("OK", amberAccent: true);
            okBtn.HorizontalAlignment = HorizontalAlignment.Right;
            okBtn.Width = 96;
            okBtn.Click += (_, _) => dlg.Close();
            root.Children.Add(okBtn);

            dlg.Content = root;
            await dlg.ShowDialog(owner);
        }

        public static async Task<bool> ShowConfirmAsync(Window owner, string title, string message, string yesLabel = "YES", string noLabel = "NO")
        {
            bool confirmed = false;
            var dlg = CreateStyledDialog(owner, title, 450);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 14 };
            root.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), Foreground = AmberBrush, FontWeight = FontWeight.Bold, FontSize = 13.5 });
            root.Children.Add(new TextBlock { Text = message, Foreground = WhiteBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 });

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            var noBtn = MakeSoftButton(noLabel);
            noBtn.Click += (_, _) => dlg.Close();
            var yesBtn = MakeSoftButton(yesLabel, amberAccent: true);
            yesBtn.Click += (_, _) => { confirmed = true; dlg.Close(); };
            btns.Children.Add(noBtn);
            btns.Children.Add(yesBtn);
            root.Children.Add(btns);

            dlg.Content = root;
            await dlg.ShowDialog(owner);
            return confirmed;
        }

        public static async Task<FavoriteStation?> ShowAddFavoriteAsync(Window owner, double defaultFreqKhz, string defaultMode)
        {
            FavoriteStation? result = null;
            var dlg = CreateStyledDialog(owner, "Save Favorite Station", 420);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 10 };

            root.Children.Add(new TextBlock { Text = "SAVE FAVORITE BOOKMARK", Foreground = AmberBrush, FontWeight = FontWeight.Bold, FontSize = 14 });
            root.Children.Add(new TextBlock { Text = $"Frequency: {defaultFreqKhz:F1} kHz   |   Mode: {defaultMode}", Foreground = BlueBrush, FontWeight = FontWeight.Bold, FontSize = 12.5 });

            root.Children.Add(new TextBlock { Text = "STATION NAME", Foreground = MutedBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var nameBox = new TextBox
            {
                Text = $"Station {defaultFreqKhz:F1} kHz",
                Background = InputBg,
                Foreground = WhiteBrush,
                BorderBrush = BorderMuted
            };
            root.Children.Add(nameBox);

            root.Children.Add(new TextBlock { Text = "NOTES (OPTIONAL)", Foreground = MutedBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var notesBox = new TextBox
            {
                Text = "",
                Background = InputBg,
                Foreground = WhiteBrush,
                BorderBrush = BorderMuted
            };
            root.Children.Add(notesBox);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
            var cancelBtn = MakeSoftButton("CANCEL");
            cancelBtn.Click += (_, _) => dlg.Close();
            var saveBtn = MakeSoftButton("SAVE", amberAccent: true);
            saveBtn.Click += (_, _) =>
            {
                string name = nameBox.Text?.Trim() ?? "";
                if (string.IsNullOrEmpty(name)) name = $"{defaultFreqKhz:F1} kHz";
                result = new FavoriteStation
                {
                    FrequencyKhz = defaultFreqKhz,
                    Mode = defaultMode,
                    Name = name,
                    Notes = notesBox.Text?.Trim() ?? ""
                };
                dlg.Close();
            };
            btns.Children.Add(cancelBtn);
            btns.Children.Add(saveBtn);
            root.Children.Add(btns);

            dlg.Content = root;
            await dlg.ShowDialog(owner);
            return result;
        }

        public static async Task<IlgLoginDialogResult?> ShowIlgLoginAsync(
            Window owner,
            string currentUsername,
            string currentPasswordPlain,
            string currentEdition,
            bool currentAutoUpdate)
        {
            IlgLoginDialogResult? result = null;
            var dlg = CreateStyledDialog(owner, "ILGRadio Account & Auto-Update", 470);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 10 };

            root.Children.Add(new TextBlock { Text = "ILGRADIO AUTOMATIC DOWNLOAD", Foreground = AmberBrush, FontSize = 14, FontWeight = FontWeight.Bold });
            root.Children.Add(new TextBlock
            {
                Text = "Enter your ILGRadio subscriber credentials to automatically download the latest database from ilgradio.com.",
                Foreground = MutedBrush,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });

            root.Children.Add(new TextBlock { Text = "USERNAME", Foreground = MutedBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var userBox = new TextBox { Text = currentUsername, Background = InputBg, Foreground = WhiteBrush, BorderBrush = BorderMuted };
            root.Children.Add(userBox);

            root.Children.Add(new TextBlock { Text = "PASSWORD", Foreground = MutedBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var passBox = new TextBox { Text = currentPasswordPlain, PasswordChar = '•', Background = InputBg, Foreground = WhiteBrush, BorderBrush = BorderMuted };
            root.Children.Add(passBox);

            root.Children.Add(new TextBlock { Text = "DATABASE EDITION", Foreground = MutedBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var editionCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            var itemA = new ComboBoxItem { Content = "Version A — Complete SW + Utility (~88k entries)", Tag = "A" };
            var itemB = new ComboBoxItem { Content = "Version B — Broadcast, Weather & Time (~15k entries)", Tag = "B" };
            var itemN = new ComboBoxItem { Content = "Version N — Compact SW + Utility (~40k entries)", Tag = "N" };
            editionCombo.Items.Add(itemA);
            editionCombo.Items.Add(itemB);
            editionCombo.Items.Add(itemN);
            editionCombo.SelectedItem = ScheduleDownloaders.NormalizeIlgEdition(currentEdition) switch
            {
                "B" => itemB,
                "N" => itemN,
                _ => itemA
            };
            root.Children.Add(editionCombo);

            var autoCheck = new CheckBox
            {
                Content = "Check ilgradio.com automatically on startup (when ILGRadio is active)",
                IsChecked = currentAutoUpdate,
                Foreground = WhiteBrush,
                FontSize = 12
            };
            root.Children.Add(autoCheck);

            root.Children.Add(new TextBlock
            {
                Text = $"Your password is {CrossPlatformSecretStore.SecurityDescription} and is only sent to ilgradio.com.",
                Foreground = Brush.Parse("#8E8E8E"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            });

            var subRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            subRow.Children.Add(new TextBlock { Text = "Need a subscription?", Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            subRow.Children.Add(MakeLinkButton("ilgradio.com/password-order/", "https://www.ilgradio.com/password-order/"));
            root.Children.Add(subRow);

            var btnRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 0) };
            var clearBtn = MakeSoftButton("CLEAR");
            clearBtn.Click += (_, _) =>
            {
                userBox.Text = "";
                passBox.Text = "";
                result = new IlgLoginDialogResult(Saved: true, TriggerDownload: false, Cleared: true, "", "", "A", autoCheck.IsChecked == true);
                dlg.Close();
            };
            DockPanel.SetDock(clearBtn, Dock.Left);
            btnRow.Children.Add(clearBtn);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            DockPanel.SetDock(rightBtns, Dock.Right);

            var cancelBtn = MakeSoftButton("CANCEL");
            cancelBtn.Click += (_, _) => dlg.Close();

            var saveBtn = MakeSoftButton("SAVE");
            saveBtn.Click += (_, _) =>
            {
                string ed = ScheduleDownloaders.NormalizeIlgEdition((editionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString());
                result = new IlgLoginDialogResult(true, false, false, userBox.Text?.Trim() ?? "", passBox.Text ?? "", ed, autoCheck.IsChecked == true);
                dlg.Close();
            };

            var dlBtn = MakeSoftButton("SAVE & DOWNLOAD", amberAccent: true);
            dlBtn.Click += async (_, _) =>
            {
                string u = userBox.Text?.Trim() ?? "";
                string p = passBox.Text ?? "";
                if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p))
                {
                    await ShowMessageAsync(dlg, "Missing Credentials", "Please enter both your ILGRadio username and password.");
                    return;
                }
                string ed = ScheduleDownloaders.NormalizeIlgEdition((editionCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString());
                result = new IlgLoginDialogResult(true, true, false, u, p, ed, autoCheck.IsChecked == true);
                dlg.Close();
            };

            rightBtns.Children.Add(cancelBtn);
            rightBtns.Children.Add(saveBtn);
            rightBtns.Children.Add(dlBtn);
            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            dlg.Content = root;
            await dlg.ShowDialog(owner);
            return result;
        }

        public static async Task<UpdateDialogAction> ShowAppUpdateAsync(
            Window owner,
            AppReleaseInfo release,
            string currentVersionLabel,
            Action prepareForShutdown,
            Action shutdownApp)
        {
            UpdateDialogAction action = UpdateDialogAction.Later;
            var dlg = CreateStyledDialog(owner, $"Update Available — 710 SWL {release.TagName}", 540);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 10 };

            root.Children.Add(new TextBlock
            {
                Text = $"NEW VERSION AVAILABLE: 710 SWL {release.TagName}",
                Foreground = AmberBrush,
                FontSize = 15,
                FontWeight = FontWeight.Bold
            });

            string sizeLabel = release.AssetSizeBytes > 0
                ? $"{release.AssetSizeBytes / (1024.0 * 1024.0):F1} MB"
                : "unknown size";
            string dateLabel = release.PublishedAt.HasValue
                ? release.PublishedAt.Value.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
                : "";

            var metaCard = new Border
            {
                Background = CardBg,
                BorderBrush = BorderMuted,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8)
            };
            metaCard.Child = new TextBlock
            {
                Foreground = Brush.Parse("#DCDCDC"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Text = $"Current version:  {currentVersionLabel}\n" +
                       $"Latest version:   {release.TagName}{(string.IsNullOrEmpty(dateLabel) ? "" : $"  (released {dateLabel})")}\n" +
                       $"Update method:    {AppUpdater.FormatUpdateMethodDescription(release.InstallMode)}\n" +
                       $"Package:          {release.AssetName} ({sizeLabel})"
            };
            root.Children.Add(metaCard);

            root.Children.Add(new TextBlock { Text = "RELEASE NOTES", Foreground = AmberBrush, FontSize = 11.5, FontWeight = FontWeight.Bold });
            var notesBox = new TextBox
            {
                Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
                    ? "See the GitHub release page for full release notes."
                    : release.ReleaseNotes,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 155,
                Background = Brush.Parse("#080808"),
                Foreground = Brush.Parse("#E4E4E4"),
                BorderBrush = BorderMuted,
                FontFamily = new FontFamily("Consolas,Menlo,DejaVu Sans Mono,monospace"),
                FontSize = 11.5
            };
            root.Children.Add(notesBox);

            var infoRow = new StackPanel { Spacing = 4 };
            infoRow.Children.Add(new TextBlock
            {
                Text = $"SHA-256 verified from GitHub Releases. Your data in {AppPaths.DisplayAppDataPath} is preserved.",
                Foreground = MutedBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap
            });
            infoRow.Children.Add(MakeLinkButton("View Release on GitHub ↗", release.ReleaseUrl));
            root.Children.Add(infoRow);

            var progressPanel = new StackPanel { IsVisible = false, Spacing = 5 };
            var progressStatus = new TextBlock { Text = "Preparing download...", Foreground = WhiteBrush, FontSize = 12, FontWeight = FontWeight.SemiBold };
            var progressBar = new ProgressBar { Height = 12, Minimum = 0, Maximum = 100, Value = 0, Foreground = BlueBrush };
            progressPanel.Children.Add(progressStatus);
            progressPanel.Children.Add(progressBar);
            root.Children.Add(progressPanel);

            var btnRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
            var skipBtn = MakeSoftButton("SKIP VERSION");
            DockPanel.SetDock(skipBtn, Dock.Left);
            btnRow.Children.Add(skipBtn);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            DockPanel.SetDock(rightBtns, Dock.Right);
            var laterBtn = MakeSoftButton("LATER");
            var updateNowBtn = MakeSoftButton(release.InstallMode == AppUpdateMode.LinuxManual ? "OPEN RELEASES" : "UPDATE NOW", amberAccent: true);
            rightBtns.Children.Add(laterBtn);
            rightBtns.Children.Add(updateNowBtn);
            btnRow.Children.Add(rightBtns);
            root.Children.Add(btnRow);

            CancellationTokenSource? downloadCts = null;
            bool isInstalling = false;

            skipBtn.Click += (_, _) => { action = UpdateDialogAction.SkipVersion; dlg.Close(); };
            laterBtn.Click += (_, _) =>
            {
                if (downloadCts != null && !downloadCts.IsCancellationRequested)
                    downloadCts.Cancel();
                else
                    dlg.Close();
            };
            dlg.Closing += (_, _) =>
            {
                if (downloadCts != null && !downloadCts.IsCancellationRequested)
                    downloadCts.Cancel();
            };

            updateNowBtn.Click += async (_, _) =>
            {
                if (isInstalling) return;

                if (release.InstallMode == AppUpdateMode.LinuxManual)
                {
                    UrlLauncher.OpenExternalUrl(release.ReleaseUrl);
                    dlg.Close();
                    return;
                }

                if (string.IsNullOrWhiteSpace(release.Sha256AssetDownloadUrl))
                {
                    bool open = await ShowConfirmAsync(
                        dlg,
                        "Checksum Missing",
                        $"This release does not include a SHA-256 checksum ({release.AssetName}.sha256), so 710 SWL will not auto-install it unverified.\n\nOpen GitHub Releases in your browser?");
                    if (open) UrlLauncher.OpenExternalUrl(release.ReleaseUrl);
                    return;
                }

                isInstalling = true;
                updateNowBtn.IsEnabled = false;
                skipBtn.IsEnabled = false;
                laterBtn.Content = "CANCEL";
                progressPanel.IsVisible = true;
                progressBar.IsIndeterminate = true;
                progressStatus.Text = "Fetching SHA-256 checksum...";

                string downloadPath = Path.Combine(AppUpdater.StagingRootDir, release.AssetName);
                downloadCts = new CancellationTokenSource();
                var ct = downloadCts.Token;

                try
                {
                    Directory.CreateDirectory(AppUpdater.StagingRootDir);
                    var ver = AppUpdater.GetCurrentVersion();
                    using var client = AppUpdater.CreateUpdateHttpClient($"710SWL/{ver.Major}.{ver.Minor} (WS4ASE)", TimeSpan.FromMinutes(10));

                    string expectedSha = await AppUpdater.FetchExpectedSha256Async(client, release.Sha256AssetDownloadUrl, ct);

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

                    bool verified = await Task.Run(() => AppUpdater.VerifyFileSha256(downloadPath, expectedSha), ct);
                    if (!verified)
                    {
                        try { File.Delete(downloadPath); } catch { }
                        throw new InvalidDataException("SHA-256 checksum mismatch! The downloaded update package was rejected.");
                    }

                    switch (release.InstallMode)
                    {
                        case AppUpdateMode.WindowsInstalled:
                            progressStatus.Text = "Verified! Launching Windows Installer...";
                            prepareForShutdown();
                            AppUpdater.LaunchWindowsInstallerUpdate(downloadPath);
                            action = UpdateDialogAction.InstallStarted;
                            dlg.Close();
                            shutdownApp();
                            return;

                        case AppUpdateMode.WindowsPortable:
                            progressStatus.Text = "Verified! Extracting standalone update...";
                            string extractRoot = Path.Combine(AppUpdater.StagingRootDir, "extracted");
                            string payloadDir = await Task.Run(() => AppUpdater.ExtractAndValidatePortableArchive(downloadPath, extractRoot), ct);
                            string targetDir = AppContext.BaseDirectory;
                            string exeName = Path.GetFileName(Environment.ProcessPath ?? "");
                            if (string.IsNullOrWhiteSpace(exeName)) exeName = "710SWL.exe";
                            bool canWrite = AppUpdater.CanWriteToDirectory(targetDir);
                            string script = AppUpdater.BuildPortableUpdateBatchScript(Environment.ProcessId, payloadDir, targetDir, exeName);
                            string scriptPath = Path.Combine(AppUpdater.StagingRootDir, "apply_update.cmd");
                            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
                            prepareForShutdown();
                            AppUpdater.LaunchWindowsPortableUpdate(scriptPath, requiresElevation: !canWrite);
                            action = UpdateDialogAction.InstallStarted;
                            dlg.Close();
                            shutdownApp();
                            return;

                        case AppUpdateMode.LinuxAppImage:
                            string? appImageTarget = Environment.GetEnvironmentVariable("APPIMAGE");
                            if (string.IsNullOrWhiteSpace(appImageTarget))
                                throw new InvalidOperationException("APPIMAGE path not detected.");
                            progressStatus.Text = "Verified! Applying AppImage update & relaunching...";
                            string shScript = AppUpdater.BuildLinuxAppImageSwapScript(Environment.ProcessId, downloadPath, appImageTarget);
                            string shPath = Path.Combine(AppUpdater.StagingRootDir, "apply_update.sh");
                            File.WriteAllText(shPath, shScript, new UTF8Encoding(false));
                            prepareForShutdown();
                            AppUpdater.LaunchLinuxAppImageUpdate(shPath);
                            action = UpdateDialogAction.InstallStarted;
                            dlg.Close();
                            shutdownApp();
                            return;

                        case AppUpdateMode.MacOsDmg:
                            progressStatus.Text = "Verified! Opening macOS disk image (.dmg)...";
                            AppUpdater.OpenMacOsDmg(downloadPath);
                            await ShowMessageAsync(
                                dlg,
                                "macOS Update Ready",
                                $"The verified disk image ({release.AssetName}) has been opened in Finder.\n\nDrag 710 SWL.app into Applications to complete the update, then reopen 710 SWL.");
                            action = UpdateDialogAction.InstallStarted;
                            dlg.Close();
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
                catch (Exception ex)
                {
                    try { if (File.Exists(downloadPath)) File.Delete(downloadPath); } catch { }
                    progressBar.IsIndeterminate = false;
                    progressStatus.Text = $"Update failed: {ex.Message}";
                    bool open = await ShowConfirmAsync(
                        dlg,
                        "Update Failed",
                        $"Automatic update could not complete:\n{ex.Message}\n\nOpen GitHub Releases in your browser to download manually?");
                    if (open) UrlLauncher.OpenExternalUrl(release.ReleaseUrl);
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
            await dlg.ShowDialog(owner);
            return action;
        }

        public static async Task ShowAboutAsync(Window owner, string versionLabel)
        {
            const string paypalDonateUrl = "https://www.paypal.com/donate/?business=23XBZKU3E26WQ&no_recurring=0&item_name=Enjoying+710+SWL?+It+is+free+to+use%E2%80%94optional+donations+help+support+future+updates.+73%21&currency_code=USD";
            var dlg = CreateStyledDialog(owner, $"About 710 SWL {versionLabel}", 550);
            var root = new StackPanel { Margin = new Thickness(18), Spacing = 10 };

            root.Children.Add(new TextBlock
            {
                Text = $"710 SWL {versionLabel} // HF Broadcast Schedule & CAT Monitor",
                Foreground = AmberBrush,
                FontSize = 15.5,
                FontWeight = FontWeight.Bold
            });

            var credits = new StackPanel { Spacing = 3 };
            credits.Children.Add(new TextBlock { Text = "Developed by William Everette (WS4ASE)", Foreground = BlueBrush, FontWeight = FontWeight.SemiBold, FontSize = 13 });
            var webRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            webRow.Children.Add(new TextBlock { Text = "Website:", Foreground = BlueBrush, FontSize = 12.5 });
            webRow.Children.Add(MakeLinkButton("https://ws4ase.com", "https://ws4ase.com"));
            webRow.Children.Add(new TextBlock { Text = "  |  Email:", Foreground = BlueBrush, FontSize = 12.5 });
            webRow.Children.Add(MakeLinkButton("ws4ase@gmail.com", "mailto:ws4ase@gmail.com?subject=710%20SWL"));
            credits.Children.Add(webRow);
            credits.Children.Add(new TextBlock { Text = "Cross-Platform Edition (.NET 10 LTS + Avalonia UI)  |  Code & Architecture Assistance: Google Gemini", Foreground = MutedBrush, FontSize = 11.5 });
            root.Children.Add(credits);

            root.Children.Add(new TextBlock
            {
                Text = "TRADEMARK NOTICE:\n710 SWL is an independent, unofficial amateur radio utility. YAESU and FT-710 are trademarks or registered trademarks of Yaesu Musen Co., Ltd. This software is not affiliated with, endorsed by, or sponsored by Yaesu Musen Co., Ltd.",
                Foreground = WhiteBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12
            });

            root.Children.Add(new TextBlock
            {
                Text = "DATA & WARRANTY:\nShortwave schedule data is provided courtesy of EiBi (eibispace.de) with automatic seasonal/mid-season updates. Includes an ILGRadio demo sample and full ILGRadio (.csv, .txt, .dbf, .zip) & subscriber auto-download support. Provided \"AS-IS\" without warranty of any kind.",
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5
            });

            var donatePanel = new StackPanel { Spacing = 8 };
            donatePanel.Children.Add(new TextBlock
            {
                Text = "Enjoying 710 SWL? It is free to use — optional donations help support future updates. 73!",
                Foreground = Brush.Parse("#FFF4D4"),
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            var donateBtn = new Button
            {
                Content = "♥  DONATE WITH PayPal",
                Background = Brush.Parse("#F8C12C"),
                Foreground = Brush.Parse("#003087"),
                FontWeight = FontWeight.ExtraBold,
                FontSize = 14,
                Padding = new Thickness(16, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(5),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            donateBtn.Click += (_, _) => UrlLauncher.OpenExternalUrl(paypalDonateUrl);
            donatePanel.Children.Add(donateBtn);

            root.Children.Add(new Border
            {
                Background = Brush.Parse("#1D1605"),
                BorderBrush = Brush.Parse("#FFC439"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10),
                Child = donatePanel
            });

            var actionRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
            var ilgBtn = MakeSoftButton("GET ILGRADIO SUBSCRIPTION", amberAccent: true);
            ilgBtn.Click += (_, _) => UrlLauncher.OpenExternalUrl("https://www.ilgradio.com/password-order/");
            DockPanel.SetDock(ilgBtn, Dock.Left);
            actionRow.Children.Add(ilgBtn);

            var closeBtn = MakeSoftButton("CLOSE");
            closeBtn.Width = 105;
            closeBtn.Click += (_, _) => dlg.Close();
            DockPanel.SetDock(closeBtn, Dock.Right);
            actionRow.Children.Add(closeBtn);
            root.Children.Add(actionRow);

            dlg.Content = root;
            await dlg.ShowDialog(owner);
        }
    }
}
