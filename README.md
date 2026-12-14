# 710 SWL

**HF Broadcast Schedule & CAT Monitor for the Yaesu FT-710**

**710 SWL** is a Windows desktop utility built for Yaesu FT-710 operators who monitor shortwave broadcasts, utility stations, and international transmissions alongside their amateur radio operations. Styled after the FT-710 front-panel display, it connects to your transceiver over USB CAT control to show what is currently on the air at your tuned frequency.

---

## Features

* **Live FT-710 CAT Integration:** Displays active and standby VFO frequencies (`VFO-A` / `VFO-B`), operating modes, a live S1–S9 +60 dB S-meter bar, and one-click `A/B SWAP` switching.
* **Real-Time Shortwave Schedule Filtering:** Matches thousands of broadcast and utility entries against your tuned frequency, the current UTC clock, and day of the week—with an adjustable `± kHz` span (`0`, `5`, `10`, or `25 kHz`) and an `ALL HOURS & DAYS` override.
* **Click-to-Tune Control:** Double-click any station row in the schedule grid to tune your active VFO directly to that frequency and switch the transceiver to AM.
* **Instant EiBi / ILGRadio Switching:** Includes a built-in EiBi shortwave schedule with automatic seasonal and mid-season background updates from `eibispace.de`, plus a front-panel `SCHEDULE DB` selector to toggle between **EiBi** and a user-supplied **ILGRadio** file (`ilgadata.csv` or `.dbf`).
* **Distance & Beam Heading Calculator:** Enter a 4-, 6-, or 8-character Maidenhead grid square (for example, `FM18` or `FM18aa`) to calculate great-circle distance in miles and short-path compass heading to transmitter sites with coordinate data.
* **Station Details & Remarks:** Click any row to inspect target reception zones and full broadcast remarks in the bottom detail strip.

---

## Compatible Transceivers

Designed primarily for the **Yaesu FT-710**, **710 SWL** uses standard semicolon-terminated Yaesu ASCII CAT commands (`VS;`, `FA;`, `MD0;`, `FB;`, `MD1;`, `SM0;`, `SV;`) and typically works out of the box with other modern Yaesu HF transceivers that share the same CAT command set:

* **Yaesu FT-710** (Primary target — Enhanced COM port, default `38400` bps)
* **Yaesu FTDX10**
* **Yaesu FT-991A**
* **Yaesu FTDX101D / FTDX101MP**

*(Older binary-CAT Yaesu models and single-VFO subsets without `MD1;` support are not supported.)*

---

## Requirements & Installation

### System Requirements
* Windows 10 or Windows 11 (64-bit)
* [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
* Yaesu USB Virtual COM Port drivers installed

### Running the Application
1. Download the latest release ZIP and extract `710SWL.exe` to a folder of your choice.
2. Connect your Yaesu FT-710 via USB and note the **Enhanced COM Port** number in Windows Device Manager.
3. Launch `710SWL.exe`, select your `CAT PORT` and `CAT RATE` (default `38400`), enter `MY GRID`, and click **CONNECT CAT**.

Settings and cached EiBi schedule files are stored locally in `%LocalAppData%\710SWL\`.

---

## Building from Source

Requires the **.NET 8 SDK** on Windows:

```powershell
git clone [https://github.com/ws4ase/710SWL.git](https://github.com/ws4ase/710SWL.git)
cd 710SWL
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
