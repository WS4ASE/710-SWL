# Changelog

All notable changes to **710 SWL** will be documented in this file.

## [1.0.0] - 2026-12-14

### Added
- **Live CAT Integration:** Real-time `VFO-A` / `VFO-B` frequency and mode display, S1–S9 +60 dB S-meter bar, and one-click `A/B SWAP` switching for the Yaesu FT-710 (and compatible ASCII-CAT Yaesu transceivers).
- **Real-Time Schedule Filtering:** Automatic filtering by tuned frequency (`±0`, `±5`, `±10`, `±25 kHz`), UTC time, and day of the week, plus an `ALL HOURS & DAYS` mode.
- **Unified EiBi & ILGRadio Selector:** Built-in EiBi schedule with automatic seasonal/mid-season background updates from `eibispace.de`, paired with a front-panel `SCHEDULE DB` dropdown to toggle between EiBi and a persistent user-supplied ILGRadio file (`ilgadata.csv` or `.dbf`).
- **Active Source Indicator:** Color-coded `SOURCE` badge (`EIBI` vs. `ILGRADIO`) in the status bar.
- **Click-to-Tune & Path Calculation:** Double-click any station row to tune the active VFO to AM, plus great-circle distance (miles) and short-path beam heading from a 4-, 6-, or 8-character Maidenhead grid square.
- **Dark Title Bar & About Dialog:** Native Windows immersive dark title bar and clickable website/email links (`ws4ase.com`).
