# Changelog

All notable changes to **710 SWL** will be documented in this file.

## [2.1.1] - 2026-12-22

### Added
- **Resizable Spectrum & Waterfall Heights:** Added horizontal drag-resize grips below the spectrum (`52–260 px`, default `92 px`) and waterfall (`36–240 px`, default `64 px`). Double-click either grip to reset to the default height.
- **Persistent Layout & Decay:** `SpectrumHeight`, `WaterfallHeight`, and `SpectrumDecay` are now saved in `settings.json` and restored on startup.

## [2.1.0] - 2026-12-22

### Added
- **Live FT4222 RF Spectrum & Waterfall:** Added `Ft4222SpectrumService` to stream real-time 850-point FFT spectrum frames from the FT-710's internal FTDI FT4222H USB-to-SPI bridge (`EX040101;EX040200;`).
- **Waterfall Display & Controls:** Added a live `WriteableBitmap` waterfall (`850×96`) beneath the spectrum canvas, a **`WF`** toggle button, and a **`LIVE SPI` / `SPI WAIT` / `SCHEDULE`** source badge in the spectrum header.
- **Fast-Attack / Adjustable Slow-Decay Ballistics:** Added asymmetric peak smoothing (`0.85` fast attack) with an interactive **`DECAY` (`1–10`)** slider in the spectrum header for smooth visual persistence.
- **Bundled FT4222 Runtime DLLs:** `LibFT4222-64.dll` and `ftd2xx.dll` are now staged and packaged directly inside the Windows installer alongside `710SWL.exe`.
- **Graceful Fallback:** Automatically falls back to the schedule-only spectrum view if the FTDI USB driver or `FT4222 A` device is not present.

## [1.3.6] - 2026-12-16

### Changed
- **Squared Flush Band & Mode Tiles:** Styled the `SWL`/`HAM`, Band, and Mode selection buttons with squared corners (`CornerRadius="0"`) and thin 1px dividers matching the FT-710 screen's segmented tile bars.

## [1.3.5] - 2026-12-16

### Changed
- **Authentic FT-710 VFO Mode Indicator Colors:** Matched both active and standby VFO mode pills to the exact RGB colors sampled from the FT-710 screen:
  - `LSB` / `USB`: `#6064F8` blue with `#F8FCF8` white text
  - `AM` / `AM-N`: `#009400` green with `#F8FCF8` white text
  - `CW-U` / `CW-L`: `#F80000` red with `#F8FCF8` white text
  - `FM` / `FM-N`: `#F8FCF8` white with `#000000` black text
  - `DATA-*` / `RTTY-*` / `PSK`: `#F87800` orange with `#F8FCF8` white text

## [1.3.4] - 2026-12-16

### Fixed
- **VFO-A / VFO-B Mode Synchronization:** Fixed `ReadRadioState()`, `ModeBtn_Click()`, `TuneActiveVfo()`, and `BandBtn_Click()` so `MD0;` (MAIN/active VFO) and `MD1;` (SUB/standby VFO) always map to the active and standby VFOs rather than hardcoding `MD0` to VFO-A and `MD1` to VFO-B. Changing the active VFO mode on the radio or in the app now updates the active VFO badge in sync when either `VFO-A` or `VFO-B` is active.

## [1.3.3] - 2026-12-16

### Changed
- **FT-710 Screen-Matched VFO Layout:** Arranged the active VFO mode card and large frequency on the top row, and placed the standby VFO mode badge directly to the left of the standby frequency on the bottom row to match the actual FT-710 display.
- **Fixed-Width Band & Mode Buttons:** Switched Band and Mode rows from stretching grids to fixed-width buttons so spacing remains consistent when widening the window.
- **Streamlined Mode Bar:** Removed data modes (`DATA-U`, `DATA-L`, `RTTY-L`, `RTTY-U`, `DATA-FM`, `PSK`) from the Mode bar, keeping voice and CW modes (`AM`, `AM-N`, `LSB`, `USB`, `CW-U`, `CW-L`, `FM`, `FM-N`).
- **Windows Installer Only:** Standardized releases on the self-contained `.NET 10 LTS` Windows Installer (`Setup.exe` + `.sha256`), dropping the standalone portable ZIP.

## [1.3.2] - 2026-12-16

### Changed
- **Fixed Schedule Table Ordering:** Disabled manual column-header sorting on the active broadcast schedule table (`CanUserSortColumns="False"`) so accidental header clicks cannot reorder or fight with the live UTC/frequency-filtered schedule view.

## [1.3.1] - 2026-12-15

### Added
- **Custom FT-710 SWL App Icon & Web Assets (`Assets/`):** Added a custom multi-resolution Windows icon (`Assets/710SWL.ico`, `16×16` through `256×256`) featuring a stylized **710** over an electric-blue RF spectrum trace with a bold amber **SWL** corner tab. Wired into `710SWL.exe`, the WPF window title bar & taskbar, the Windows Installer (`Setup.exe`), Start Menu, Desktop shortcut, and *Installed Apps*. Also includes transparent website/PWA PNG assets (`710SWL-512.png`, `710SWL-192.png`, `apple-touch-icon.png`, `favicon-32x32.png`).

## [1.3.0] - 2026-12-15

### Added
- **Built-In Self-Updater (GitHub Releases + SHA-256 Verification):** Added automatic startup update checks (toggleable) and a manual **CHECK FOR UPDATES** button in **SETTINGS ☰**, plus a bottom-bar **UPDATE** badge and FT-710-styled Update Available dialog with release notes, live download progress, and **Skip Version** / **Later** / **Update Now** controls. Automatically detects whether you are running the **Windows Installer** copy (runs `Setup.exe /SILENT /CLOSEAPPLICATIONS /relaunch=1`) or the **Standalone Portable ZIP** copy (extracts, swaps files, and relaunches `710SWL.exe`), and verifies every download against its published `.sha256` checksum before installing.
- **Self-Contained Windows Installer (`710SWL-v1.3.0-win-x64-Setup.exe`):** Added a per-user Inno Setup 6 installer (no admin prompt required) with Start Menu and optional Desktop shortcuts, clean Windows *Installed Apps* uninstallation, and in-place upgrades that preserve user settings, favorites, and cached schedules in `%LocalAppData%\710SWL`.
- **Self-Contained Standalone Portable ZIP (`710SWL-v1.3.0-win-x64-standalone.zip`):** Bundled the `.NET 10 LTS` runtime and native WPF libraries into a single compressed `710SWL.exe` so users can unzip and run on any Windows 10/11 x64 PC with zero separate runtime installation.

### Changed
- **Upgraded to .NET 10 LTS (`net10.0-windows`):** Migrated from `.NET 8` (End of Support November 2026) to `.NET 10 LTS` (supported through November 2028) and updated `System.IO.Ports` to `10.0.0`.
- **Automated Release Pipeline:** Updated `build.ps1` and GitHub Actions (`release.yml`) to build and verify both the self-contained Windows Installer and Standalone ZIP with SHA-256 checksums.

## [1.2.0] - 2026-12-15

### Added
- **ILGRadio Automatic Download & Login:** Added **UPDATE ILG** and **ILG LOGIN...** buttons inside **SETTINGS ☰** so ILGRadio subscribers can automatically download the latest **Version A** (Complete SW + Utility), **Version B** (Broadcast/Weather/Volmet/Time), or **Version N** (Compact) database directly from `ilgradio.com`. Discovers seasonal download links automatically, uses `If-Modified-Since` caching, optionally checks for updates on startup, and stores passwords encrypted locally via Windows DPAPI (`CurrentUser` scope).
- **Direct `.zip` Archive Loading & Expanded Auto-Discovery:** `LOAD ILG FILE...` now accepts downloaded ILGRadio `.zip` archives directly (`ilgaacsv.zip`, `ilgaatxt.zip`, `ilgaadbf.zip`, etc.), and local folder auto-discovery now recognizes `ilgbdata.*`, `ilgndata.*`, `ilgcdata.csv`, `ilgsdata.*`, and `ilgtdata.*`.

### Fixed
- **ILGRadio Fixed-Width `.txt` Support:** Added dedicated parsers for official 502-char ILGRadio A/B/N fixed-width text files (`ILGADATA.TXT`, `ilgbdata.txt`, `ilgndata.txt`), 125-char WinRadio/Perseus HFCC `.txt`, and legacy/HRD space-aligned `.txt` schedules.
- **ILGRadio `.dbf` Field-Name Parsing:** Truncate dBase 11-byte field names at the first NUL byte (`0x00`) so trailing uninitialized header bytes no longer prevent `FREQ` and other columns from matching, and added support for `STOP`, `GC`/`POSITION` coordinates, Visual FoxPro binary numeric fields, and EOF markers (`0x1A`).
- **ILGRadio `.csv` Header, GRAPHIC & Locale Handling:** Handle `ILGADATA.CSV`'s date-stamped Station column header (`##Dec.14th ...`), realign rows containing `;` symbols inside the 48-char `GRAPHIC` column, preserve mid-field/unbalanced quotes and weekend (`=`)/non-daily (`#`) `GRAPHIC` rows, support headerless ILGRadio CSVs, UTF-8/UTF-16 BOM encoding, European decimal commas (`5000,00`), Hz-to-kHz conversion, and `:`/`=` UTC separators (`0600:1200`, `1400=1800`).
- **ILGRadio Day Masks:** Correctly evaluate dot-masked day strings (e.g., `.23456.`, `1.....7`) instead of misclassifying them as EiBi month/day letter expressions.

## [1.1.0] - 2026-12-15

### Added
- **Direct Frequency Entry:** Click `FREQ`, click the active VFO tag, double-click the frequency digits, or press `F` to type a frequency directly (`kHz`, `MHz`, or FT-710 dotted notation like `7.355.000`). Press `Enter` to tune or `Esc` to cancel.
- **Quick FT-710 Receiver CAT Controls:** Added front-panel `ATT` (`RA0`), `IPO / AMP` (`PA0`), `NB` (`NB0`), `DNR` (`NR0`), and `AGC` (`GT0`) buttons synced bi-directionally with the FT-710.
- **Live Station Search & Full-Band View:** Added a real-time `SEARCH` box (filters by station name, language, target area, site, remarks, or frequency) and a `FULL BAND` toggle to show every active station across the current SWL or HAM band.
- **Favorite Stations Bookmarks:** Added a `★ FAVORITES` tab backed by `%LocalAppData%\710SWL\favorites.json` (pre-seeded with WWV 5/10/15 MHz and CHU 7850 kHz), `★ SAVE` and `REMOVE` buttons, and double-click to tune both frequency and mode.
- **Band & Mode Buttons + Mouse-Wheel Tuning:** Added `SWL` and `HAM` band banks, 14 FT-710 operating mode buttons, and hoverable per-digit mouse-wheel tuning from `10 MHz` down to `1 Hz`.
- **Slide-Out Settings Drawer & Quick Bottom Filter Bar:** Moved rarely changed CAT/schedule/grid settings into a right-hand `SETTINGS ☰` slide-out panel, unified the bottom status bar, and added one-click `SPAN: ±X kHz` and `UTC: LIVE / ALL HOURS` toggles.
- **Built-In ILGRadio Demo Sample & About Dialog Buttons:** Embedded an ILGRadio demo sample CSV (`ilgadata-sample.csv`) for testing ILGRadio mode out of the box, and added ILGRadio subscription and PayPal Donate buttons to the About dialog.

### Changed
- **Authentic FT-710 Display Theme & Font:** Matched the Yaesu FT-710 color palette (`#6064F8` blue, `#F88000` orange, `#F81818` red, glossy dark keys) and embedded the slanted **Russo One** frequency font.
- **Settings Layout Alignment:** Aligned the `UPDATE EIBI` and `LOAD ILG FILE` buttons directly under their corresponding schedule database buttons.
- **Repository Cleanup:** Removed legacy `.bak` source snapshots and ignored `*.bak*` in `.gitignore`.

### Fixed
- **EiBi / ILGRadio Schedule Database Switching:** Fixed switching between EiBi and ILGRadio schedule databases and improved `.csv`, `.txt`, and `.dbf` file loading.

## [1.0.0] - 2026-12-14

### Added
- **Live CAT Integration:** Real-time `VFO-A` / `VFO-B` frequency and mode display, S1–S9 +60 dB S-meter bar, and one-click `A/B SWAP` switching for the Yaesu FT-710 (and compatible ASCII-CAT Yaesu transceivers).
- **Real-Time Schedule Filtering:** Automatic filtering by tuned frequency (`±0`, `±5`, `±10`, `±25 kHz`), UTC time, and day of the week, plus an `ALL HOURS & DAYS` mode.
- **Unified EiBi & ILGRadio Selector:** Built-in EiBi schedule with automatic seasonal/mid-season background updates from `eibispace.de`, paired with a front-panel `SCHEDULE DB` dropdown to toggle between EiBi and a persistent user-supplied ILGRadio file (`ilgadata.csv` or `.dbf`).
- **Active Source Indicator:** Color-coded `SOURCE` badge (`EIBI` vs. `ILGRADIO`) in the status bar.
- **Click-to-Tune & Path Calculation:** Double-click any station row to tune the active VFO to AM, plus great-circle distance (miles) and short-path beam heading from a 4-, 6-, or 8-character Maidenhead grid square.
- **Dark Title Bar & About Dialog:** Native Windows immersive dark title bar and clickable website/email links (`ws4ase.com`).
