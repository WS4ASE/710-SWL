# 710 SWL — User Guide & Feature Reference

**HF Broadcast Schedule & CAT Monitor for the Yaesu FT-710**

---

## 1. Initial Setup & CAT Connection

1. **Install Prerequisites:** **710 SWL** bundles **.NET 10 LTS** (no separate .NET runtime download required). For live radio control, ensure the **Yaesu USB Virtual COM Port drivers** are installed.
2. **Identify Your COM Port:** Connect your Yaesu FT-710 via USB and open Windows **Device Manager > Ports (COM & LPT)**. Note the **Enhanced COM Port** number (used for CAT control; the Standard COM port is used for PTT/CW/FSK).
3. **Configure CAT Rate:** Verify the transceiver's CAT baud rate matches `CAT RATE` in **710 SWL** (default is `38400` bps on the FT-710).
4. **Connect:** Click **SETTINGS ☰** at the bottom-right corner to open the slide-out Settings panel, choose your `CAT PORT` and `CAT RATE`, and click **CONNECT CAT** (you can also click the CAT status badge on the bottom bar to connect or disconnect with one click).

---

## 2. Front-Panel Controls & Telemetry

* **VFO-A / VFO-B Readouts:** Displays the live frequency and operating mode (`AM`, `USB`, `LSB`, `CW-U`, `CW-L`, `FM`, `DATA-U`, etc.) for both VFOs. The active VFO is highlighted.
* **Mouse-Wheel Frequency Tuning:** Hover your mouse over any digit in the active VFO frequency readout (`10 MHz` down to `1 Hz`) and move the scroll wheel up or down to tune the FT-710 in that digit's step size.
* **Direct Frequency Entry (`FREQ` or Press `F`):** Click the `FREQ` button, click the active `VFO-A`/`VFO-B` badge, double-click the frequency digits, or press `F` on your keyboard. Type a frequency in `kHz` (e.g. `9420`), `MHz` (e.g. `9.420`), or FT-710 dotted notation (`7.355.000`), then press `Enter` to tune (`Esc` cancels).
* **Quick Receiver Controls (`ATT`, `IPO`, `NB`, `DNR`, `AGC`):** Click to cycle RF Attenuator (`OFF`/`6dB`/`12dB`/`18dB`), Preamp (`IPO`/`AMP1`/`AMP2`), Noise Blanker, Digital Noise Reduction, and AGC (`AUTO`/`FAST`/`MID`/`SLOW`/`OFF`). Button states stay synced with your FT-710 over CAT.
* **Band Buttons (`SWL` / `HAM`):** Switch between Shortwave Broadcast (`MW`, `120m`–`11m`) and FT-710 Amateur (`160m`–`6m`, `GEN`) band buttons. SWL buttons tune the active VFO to the band in `AM`; HAM buttons send the FT-710 `BS` band-select command.
* **Mode Buttons:** Click any FT-710 operating mode button (`AM`, `AM-N`, `LSB`, `USB`, `CW-U`, `CW-L`, `FM`, `FM-N`, `DATA-U`, `DATA-L`, `RTTY-L`, `RTTY-U`, `DATA-FM`, `PSK`) to change the active VFO's mode immediately.
* **A/B SWAP:** Swaps `VFO-A` and `VFO-B` directly on the transceiver using the Yaesu `SV;` CAT command.
* **Live S-Meter Gauge:** Shows real-time signal strength calibrated from `S1` to `S9 +60 dB` (`SM0;` CAT polling).
* **UTC Clock:** Displays live Coordinated Universal Time (`UTC`) used to match active broadcast transmissions.
* **Slide-Out Settings Panel (`SETTINGS ☰`):** Holds CAT port/rate setup, `SCAN PORTS`, `SCHEDULE DB`, `UPDATE EIBI`, `SPAN (± kHz)`, `MY GRID`, `ALL HOURS & DAYS`, and `ABOUT`, keeping the main radio screen uncluttered. Press `Esc` or click outside to close.

---

## 3. Schedule Search, Full-Band Browsing & Favorites

* **Live Search (`SEARCH`):** Type any station name, language, country, target area, remark, or frequency (for example, `BBC`, `Spanish`, or `9420`) to search across the entire schedule database. Click `✕` to clear.
* **Full-Band View (`FULL BAND`):** Toggle `FULL BAND` on to list every active station across the entire band your VFO is tuned to (for example, all stations on air in `31m`). Toggle it off to return to tuning around your VFO frequency.
* **Favorite Stations (`★ FAVORITES` / `★ SAVE`):**
  * Select a row in `SCHEDULE` and click `★ SAVE` to bookmark it in one click, or click `★ SAVE` with no row selected to save your current VFO frequency and mode with a custom name and notes.
  * Switch to the `★ FAVORITES` tab and double-click any bookmark to tune both frequency and mode on the active VFO.
  * Select a favorite and click `REMOVE` to delete it. Favorites are stored in `%LocalAppData%\710SWL\favorites.json`.
* **Bottom Quick Filter Toggles:** Click `SPAN: ±X kHz` on the bottom bar to cycle `±0`, `±5`, `±10`, and `±25 kHz`, or click `UTC: LIVE` / `ALL HOURS` to toggle the live UTC clock filter without opening Settings.
* **Double-Click to Tune:** Double-click any station row in the schedule grid to tune the active VFO to that station's frequency in `AM` (works in preview mode even before CAT is connected).
* **Bottom Detail Strip:** Single-click any station row to view full reception target zones, languages, transmitter sites, and complete station remarks.

---

## 4. Schedule Databases (EiBi & ILGRadio)

* **Built-in EiBi Schedule:** Ships with an embedded EiBi shortwave schedule (`eibispace.de`) and checks automatically in the background for seasonal (`A`/`B`) and mid-season updates.
* **Built-in ILGRadio Demo Sample:** Includes a small built-in demo file (`ilgadata-sample.csv`) with public time-signal stations and transmitter coordinates so you can test ILGRadio mode, distance, and beam heading immediately.
* **ILGRadio Automatic Download (Subscribers):** Open **SETTINGS ☰**, click **ILG LOGIN...** (or **UPDATE ILG**), enter your ILGRadio username and password, and choose your preferred edition (**Version A** Complete SW + Utility, **Version B** Broadcast/Weather/Time, or **Version N** Compact). Your password is encrypted locally using Windows DPAPI (current user only). **710 SWL** discovers the current season's download link from `ilgradio.com`, caches the ZIP in `%LocalAppData%\710SWL\Schedules\`, and checks for newer uploads automatically on startup using `If-Modified-Since`.
* **Local ILGRadio File Loading:** Click **LOAD ILG FILE...** to load any local ILGRadio `.csv`, `.txt`, `.dbf`, or `.zip` file (including `ilgaacsv.zip`, `ilgaatxt.zip`, `ilgaadbf.zip`, `ilgbdata.*`, `ilgndata.*`, or `hfcc.txt`). Your linked file path is saved across sessions. For an ILGRadio subscription, click **ABOUT 710 SWL** > **GET ILGRADIO SUBSCRIPTION**.
* **Instant Database Switch:** Click **EIBI (BUILT-IN)** or **ILGRADIO** inside **SETTINGS ☰** — or click the **SOURCE** badge directly on the bottom status bar — to switch back and forth immediately without restarting.
* **SOURCE Status Badge:** The bottom status bar displays `SOURCE: EIBI (...)` in blue or `SOURCE: ILGRADIO (...)` in orange so you always know which database is active.

---

## 5. Distance & Beam Heading Calculator

1. Enter your **4-, 6-, or 8-character Maidenhead grid square** (for example, `FM18` or `FM18aa`) into the `MY GRID` box.
2. For any station entry that includes transmitter coordinates (common in ILGRadio records), **710 SWL** calculates:
   * **Distance:** Great-circle path in statute miles.
   * **Heading:** Short-path compass bearing in degrees (`0°–360°`) from your station to the transmitter site.

---

## 6. App Updates & Local Data Locations

* **Automatic App Updates:** **710 SWL** checks GitHub Releases automatically on startup (configurable under **SETTINGS ☰ > APP UPDATES & ABOUT**) or whenever you click **CHECK FOR UPDATES**. When a new version is published, **710 SWL** displays the release notes, downloads the matching package for your OS and installation type (**Windows Installer / Portable ZIP**, **Linux AppImage**, or **macOS `.dmg`**), verifies its **SHA-256** checksum, and upgrades automatically while keeping all user data intact.
* **Settings, Favorites & Cached Schedules:**
  * **Windows:** `%LocalAppData%\710SWL\`
  * **Linux:** `~/.config/710SWL/` (or `$XDG_CONFIG_HOME/710SWL/`)
  * **macOS:** `~/Library/Application Support/710SWL/`

---

## 7. Troubleshooting

| Symptom | Likely Cause & Fix |
| :--- | :--- |
| **COM / serial port opens, but frequency stays blank** | Select the **Enhanced** COM port (Windows), the first `/dev/ttyUSB*` (Linux), or `/dev/cu.SLAB_USBtoUART*` / `/dev/cu.usbserial*` (macOS), and verify `CAT RATE` matches your FT-710 (`38400` default). |
| **Linux: Permission denied opening `/dev/ttyUSB0`** | Add your user to the `dialout` group once: `sudo usermod -aG dialout $USER` (on Fedora also check `lock` if needed), then log out and back in. |
| **Access to serial port denied** | Another program (WSJT-X, Ham Radio Deluxe, FLDIGI, Omni-Rig) already has the Enhanced CAT port open. Close the other program or use a CAT splitter / `rigctld`. |
| **No stations appear on a known broadcast frequency** | Confirm your system clock and time zone are accurate (so `UTC` matches actual UTC), or toggle **ALL HOURS & DAYS** to verify the station's schedule window. |
| **Windows SmartScreen / macOS Gatekeeper warning** | Releases bundle **.NET 10 LTS** and are built publicly on GitHub Actions with SHA-256 checksums. On Windows click **More info → Run anyway**; on macOS allow the app under **System Settings → Privacy & Security → Open Anyway**. |

---

## Author & Support

* **Developer:** William Everette (**WS4ASE**)
* **Website:** [https://ws4ase.com](https://ws4ase.com)
* **Email:** [ws4ase@gmail.com](mailto:ws4ase@gmail.com)
