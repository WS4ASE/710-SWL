# Changelog

All notable changes to **710 SWL** will be documented in this file.

## [1.1.1] - 2026-12-15

### Fixed
- **ILGRadio Fixed-Width `.txt` Support:** Added dedicated parsers for official ILGRadio A/B/N fixed-width text files (`ilgadata.txt`, `ilgbdata.txt`, `ilgndata.txt`), WinRadio/Perseus HFCC `.txt`, and legacy/HRD space-aligned `.txt` schedules.
- **ILGRadio `.dbf` Field-Name Parsing:** Truncate dBase 11-byte field names at the first NUL byte (`0x00`) so trailing uninitialized header bytes no longer prevent `FREQ` and other columns from matching, and added support for `STOP`, `GC`/`POSITION` coordinates, Visual FoxPro binary numeric fields, and EOF markers (`0x1A`).
- **ILGRadio `.csv` Banner, Headerless & Locale Handling:** Skip leading date/copyright banners and `#####` separator lines when detecting delimiters and headers, support headerless ILGRadio A/B/N CSV exports, UTF-8/UTF-16 BOM encoding, European decimal commas (`5000,00`), Hz-to-kHz conversion (SDRConsole/ELAD), and `:`/`=` UTC time separators (`0600:1200`, `1400=1800`).
- **ILGRadio Day Masks:** Correctly evaluate dot-masked day strings (e.g., `.23456.`, `1.....7`) instead of misclassifying them as EiBi month/day letter expressions.

### Added
- **Direct `.zip` Archive Loading & Expanded Auto-Discovery:** `LOAD ILG FILE...` now accepts downloaded ILGRadio `.zip` archives directly (`ilgaacsv.zip`, `ilgaadbf.zip`, `ilgaatxt.zip`, etc.), and local folder auto-discovery now recognizes `ilgbdata.*`, `ilgndata.*`, `ilgcdata.csv`, `ilgsdata.*`, and `ilgtdata.*`.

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
