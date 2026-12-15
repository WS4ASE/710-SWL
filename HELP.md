# 710 SWL — User Guide & Feature Reference

**HF Broadcast Schedule & CAT Monitor for the Yaesu FT-710**

---

## 1. Initial Setup & CAT Connection

1. **Install Prerequisites:** Ensure the [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) and Yaesu USB Virtual COM Port drivers are installed.
2. **Identify Your COM Port:** Connect your Yaesu FT-710 via USB and open Windows **Device Manager > Ports (COM & LPT)**. Note the **Enhanced COM Port** number (used for CAT control; the Standard COM port is used for PTT/CW/FSK).
3. **Configure CAT Rate:** Verify the transceiver's CAT baud rate matches `CAT RATE` in **710 SWL** (default is `38400` bps on the FT-710).
4. **Connect:** Click **SETTINGS ☰** at the bottom-right corner to open the slide-out Settings panel, choose your `CAT PORT` and `CAT RATE`, and click **CONNECT CAT** (you can also click the CAT status badge on the bottom bar to connect or disconnect with one click).

---

## 2. Front-Panel Controls & Telemetry

* **VFO-A / VFO-B Readouts:** Displays the live frequency and operating mode (`AM`, `USB`, `LSB`, `CW-U`, `CW-L`, `FM`, `DATA-U`, etc.) for both VFOs. The active VFO is highlighted.
* **Mouse-Wheel Frequency Tuning:** Hover your mouse over any digit in the active VFO frequency readout (`10 MHz` down to `1 Hz`) and move the scroll wheel up or down to tune the FT-710 in that digit's step size.
* **Band Buttons (`SWL` / `HAM`):** Switch between Shortwave Broadcast (`MW`, `120m`–`11m`) and FT-710 Amateur (`160m`–`6m`, `GEN`) band buttons. SWL buttons tune the active VFO to the band in `AM`; HAM buttons send the FT-710 `BS` band-select command.
* **Mode Buttons:** Click any FT-710 operating mode button (`AM`, `AM-N`, `LSB`, `USB`, `CW-U`, `CW-L`, `FM`, `FM-N`, `DATA-U`, `DATA-L`, `RTTY-L`, `RTTY-U`, `DATA-FM`, `PSK`) to change the active VFO's mode immediately.
* **A/B SWAP:** Swaps `VFO-A` and `VFO-B` directly on the transceiver using the Yaesu `SV;` CAT command.
* **Live S-Meter Gauge:** Shows real-time signal strength calibrated from `S1` to `S9 +60 dB` (`SM0;` CAT polling).
* **UTC Clock:** Displays live Coordinated Universal Time (`UTC`) used to match active broadcast transmissions.
* **Slide-Out Settings Panel (`SETTINGS ☰`):** Holds CAT port/rate setup, `SCAN PORTS`, `SCHEDULE DB`, `UPDATE EIBI`, `SPAN (± kHz)`, `MY GRID`, `ALL HOURS & DAYS`, and `ABOUT`, keeping the main radio screen uncluttered. Press `Esc` or click outside to close.

---

## 3. Schedule Filtering & Tuning

* **Frequency Span (`± kHz`):** Filters the schedule around your active VFO frequency:
  * `± 0 kHz` — Exact frequency match only.
  * `± 5 kHz` — Shows stations within 5 kHz above or below your tuned frequency (useful for nearby channels or offset carriers).
  * `± 10 kHz` / `± 25 kHz` — Wider band scanning around your VFO.
* **Time & Day Filtering:** By default, **710 SWL** shows only broadcasts scheduled to be on the air at the current UTC hour, minute, and day of the week.
* **ALL HOURS & DAYS:** Check this option to ignore the UTC clock and day filter and view every scheduled broadcast on that frequency across a 24-hour period.
* **Double-Click to Tune:** Double-click any station row in the schedule grid to set your active VFO to that station's frequency and automatically switch the transceiver mode to `AM`.
* **Bottom Detail Strip:** Single-click any station row to view full reception target zones, languages, transmitter sites, and complete station remarks.

---

## 4. Schedule Databases (EiBi & ILGRadio)

* **Built-in EiBi Schedule:** Ships with an embedded EiBi shortwave schedule (`eibispace.de`) and checks automatically in the background for seasonal (`A`/`B`) and mid-season updates.
* **User-Supplied ILGRadio Support:** Click the `...` button next to `SCHEDULE DB` to load your own `ilgadata.csv` or `.dbf` file.
* **Instant Database Toggle:** Use the `SCHEDULE DB` dropdown to switch back and forth between **EiBi** and **ILGRadio** without restarting. Your linked ILGRadio file path persists across sessions.
* **SOURCE Status Badge:** The bottom status bar displays `EIBI` or `ILGRADIO` so you always know which schedule database is active.

---

## 5. Distance & Beam Heading Calculator

1. Enter your **4-, 6-, or 8-character Maidenhead grid square** (for example, `FM18` or `FM18aa`) into the `MY GRID` box.
2. For any station entry that includes transmitter coordinates (common in ILGRadio records), **710 SWL** calculates:
   * **Distance:** Great-circle path in statute miles.
   * **Heading:** Short-path compass bearing in degrees (`0°–360°`) from your station to the transmitter site.

---

## 6. Local Data & File Locations

* **Settings & Cached Schedules:** Stored in `%LocalAppData%\710SWL\`. Deleting this folder resets window preferences and forces a fresh EiBi schedule cache on next launch.

---

## 7. Troubleshooting

| Symptom | Likely Cause & Fix |
| :--- | :--- |
| **COM port opens, but frequency stays blank** | You likely selected the **Standard** COM port instead of the **Enhanced** COM port, or `CAT RATE` does not match the radio's menu setting (`38400` default). |
| **Access to COM port denied** | Another program (WSJT-X, Ham Radio Deluxe, Log4OM, Omni-Rig) already has the Enhanced COM port open. Close the other program or use a virtual port splitter. |
| **No stations appear on a known broadcast frequency** | Confirm your Windows system clock and time zone are accurate (so `UTC` matches actual UTC), or toggle **ALL HOURS & DAYS** to verify the station's schedule window. |
| **App fails to start on a new PC** | Install the **.NET 8 Desktop Runtime (x64)** from Microsoft, or use the standalone `-SelfContained` release build. |

---

## Author & Support

* **Developer:** William Everette (**WS4ASE**)
* **Website:** [https://ws4ase.com](https://ws4ase.com)
* **Email:** [ws4ase@gmail.com](mailto:ws4ase@gmail.com)
