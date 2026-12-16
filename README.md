<p align="left">
  <img src="Assets/710SWL-512.png" alt="710 SWL Icon" width="96" height="96">
</p>

# 710 SWL (v2.0.0)

An unofficial cross-platform desktop HF broadcast schedule browser and live CAT monitor for the **Yaesu FT-710** transceiver — running natively on **Windows**, **Linux** (Ubuntu, Fedora, Mint, Debian, Raspberry Pi), and **macOS**.

**Author:** William Everette (WS4ASE)  
**Website:** https://ws4ase.com  
**Contact:** ws4ase@gmail.com  
**Development Assistance:** Google Gemini

## Installation (Windows, Linux & macOS — No .NET Runtime Install Required)
Every release bundles **.NET 10 LTS** + **Avalonia UI** into self-contained native packages on the [Releases](https://github.com/WS4ASE/710-SWL/releases) page:
- **Windows (x64):** `710SWL-vX.Y.Z-win-x64-Setup.exe` *(per-user installer, no admin prompt)* or `710SWL-vX.Y.Z-win-x64-standalone.zip` *(portable)*
- **Linux (x64 & ARM64 / Raspberry Pi):** `710SWL-vX.Y.Z-linux-x64.AppImage` / `linux-arm64.AppImage` *(universal)*, plus native `.deb` (Ubuntu/Debian) and `.rpm` (Fedora) packages
- **macOS (Apple Silicon & Intel):** `710SWL-vX.Y.Z-osx-arm64.dmg` (M1–M4) or `710SWL-vX.Y.Z-osx-x64.dmg` (Intel)

## Features
- Authentic Yaesu FT-710 display theme with embedded slanted frequency font, live VFO-A/VFO-B readouts, `A/B` swap, and calibrated S-meter (`SM0;`)
- Mouse-wheel per-digit tuning (`10 MHz` to `1 Hz`), direct keyboard frequency entry (`FREQ` button or press `F`), `SWL`/`HAM` band buttons, and 14 FT-710 mode buttons
- Quick FT-710 receiver CAT controls (`ATT`, `IPO/AMP`, `NB`, `DNR`, `AGC`) synced bi-directionally with the radio
- Live station `SEARCH`, `FULL BAND` active station browser, and persistent `★ FAVORITES` bookmarks
- Instant toggle between built-in/auto-updated EiBi schedules and ILGRadio databases (`.csv`, `.txt`, `.dbf`, or `.zip`), including one-click authenticated **ILGRadio Auto-Download** (`A`/`B`/`N` editions with Windows DPAPI-encrypted credentials)
- Slide-out `SETTINGS ☰` drawer with quick `SPAN` and `UTC: LIVE / ALL HOURS` toggles on the bottom status bar
- Great-circle distance (miles) and short-path beam heading from your Maidenhead grid square
- Double-click any schedule station or favorite to tune the active VFO
- Built-in **App Self-Updater** via GitHub Releases with SHA-256 verification (supports both Windows Installer and Standalone Portable ZIP updates)

## Trademark & Disclaimer
**710 SWL** is an independent, unofficial hobbyist application. **YAESU** and **FT-710** are trademarks or registered trademarks of **Yaesu Musen Co., Ltd.** This project is not affiliated with, endorsed by, or sponsored by Yaesu Musen Co., Ltd.

This software is provided **"AS-IS"** without warranty of any kind.

## Schedule Attribution
- Default embedded and auto-updated schedule data courtesy of **EiBi Shortwave Schedules** (`http://www.eibispace.de/`).





