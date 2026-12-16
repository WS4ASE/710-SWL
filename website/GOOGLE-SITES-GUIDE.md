# 710 SWL — Google Sites (`www.ws4ase.com`) Publishing Guide & Resource Kit

Everything you need to showcase **710 SWL** on Google Sites is included in this repository under `website/` and `Assets/`.

---

## Option A — Fastest: Full-Page Turnkey Showcase (1 Paste)

Google Sites supports full custom pages via **Full page embed**. The file [`website/710-swl-google-sites.html`](710-swl-google-sites.html) is completely self-contained (inline CSS, embedded app icon, interactive FT-710 front-panel preview, and live auto-updating GitHub Releases download links — you never have to edit the page when you release a new version!).

1. Open your Google Site editor for `www.ws4ase.com`.
2. In the right sidebar, click **Pages** → hover over **`+`** → choose **Full page embed**.
3. Name the page **710 SWL** (URL path: `710-swl`).
4. Click **Add embed** → switch to the **Embed code** tab.
5. Copy the entire contents of `website/710-swl-google-sites.html`, paste it into the box, and click **Next → Insert**.
6. Click **Publish**.

> **Tip:** You can also enable **GitHub Pages** on `WS4ASE/710-SWL` later and embed by URL instead of pasting code.

---

## Option B — Native Google Sites Layout (Best Match with Existing Site Theme)

If you prefer to build the page using Google Sites' native Header, Text, Image, and Button blocks (matching your existing navigation and fonts on `www.ws4ase.com`):

### 1. Upload These Image Assets
| File | Recommended Use in Google Sites |
| :--- | :--- |
| `website/710SWL-banner.jpg` (1344×756, 16:9) | Page **Header Background** image (set Header type to *Banner* or *Large Banner*) |
| `Assets/710SWL-512.png` (512×512 transparent) | Inline app logo next to the title or intro paragraph |
| `Assets/favicon-32x32.png` or `Assets/710SWL.ico` | Site favicon (if desired) |
| `Assets/apple-touch-icon.png` (180×180) | iOS / mobile bookmark icon |

### 2. Paste the Live Download Widget (Auto-Updates on New Releases)
1. Click **Insert → Embed → Embed code**.
2. Paste the contents of [`website/710-swl-download-widget.html`](710-swl-download-widget.html) and resize the embed box cleanly (~220 px tall).
3. Whenever you publish `v1.3.2`, `v1.4.0`, etc. on GitHub, the version tag, file sizes, and download links update automatically.

### 3. Ready-to-Paste Page Copy

**Page Title:**
> 710 SWL — HF Broadcast Schedule & CAT Monitor for the Yaesu FT-710

**Intro Paragraph:**
> **710 SWL** is a free, open-source Windows desktop application crafted for the **Yaesu FT-710** transceiver. It mirrors the FT-710 display aesthetic with live VFO-A/VFO-B frequency and mode readouts, a calibrated S1–S9 +60 dB S-meter, bi-directional receiver controls (`ATT`, `IPO/AMP`, `NB`, `DNR`, `AGC`), and real-time shortwave broadcast schedule filtering using **EiBi** and **ILGRadio** databases.

**Key Feature Bullets:**
- **Zero Prerequisites (`.NET 10 LTS` Bundled):** Available as a per-user Windows Installer (no admin prompt) or a single-file Standalone Portable ZIP — no separate .NET runtime download required.
- **Built-In Self-Updater:** Automatically checks GitHub Releases, verifies every download against its published SHA-256 checksum, and updates and relaunches while keeping all settings and favorites safe in `%LocalAppData%\710SWL`.
- **Live Yaesu FT-710 CAT Control:** Real-time VFO-A/VFO-B telemetry, `A/B SWAP`, mouse-wheel per-digit tuning (`10 MHz` to `1 Hz`), direct keyboard frequency entry (`F`), `SWL`/`HAM` band banks, and 14 FT-710 operating modes.
- **EiBi & ILGRadio Support:** Includes an auto-updating EiBi schedule out of the box, plus one-click switching to ILGRadio (`.csv`, `.txt`, `.dbf`, or `.zip`) with built-in authenticated auto-download for subscribers (Windows DPAPI-encrypted password storage).
- **Great-Circle Path, Search & Favorites:** Computes distance (miles) and short-path compass bearing from your 4-, 6-, or 8-character Maidenhead grid square, plus live station `SEARCH`, `FULL BAND` browsing, and persistent `★ FAVORITES`.

**Quick-Start Steps:**
1. Download and run **710SWL-Setup.exe** (or unzip the Standalone Portable ZIP).
2. Open **SETTINGS ☰**, select your FT-710 **Enhanced COM Port** at `38400` bps, enter your Maidenhead grid square, and click **CONNECT CAT**.
3. Spin the FT-710 dial to identify live broadcasts in UTC, or double-click any schedule station or favorite to tune immediately.

**Windows SmartScreen Note:**
> Because 710 SWL is a free hobbyist utility without a commercial code-signing certificate, Windows SmartScreen may show *"Windows protected your PC"* on first run. Click **More info → Run anyway**. Every official release is built publicly on GitHub Actions with verifiable SHA-256 checksums.

### 4. Ready-to-Use Button Links (Native Google Sites Buttons)
- **Latest Releases Page:** `https://github.com/WS4ASE/710-SWL/releases/latest`
- **GitHub Repository:** `https://github.com/WS4ASE/710-SWL`
- **User Guide (`HELP.md`):** `https://github.com/WS4ASE/710-SWL/blob/main/HELP.md`
- **Changelog:** `https://github.com/WS4ASE/710-SWL/blob/main/CHANGELOG.md`
- **Report an Issue:** `https://github.com/WS4ASE/710-SWL/issues`
- **ILGRadio Subscription:** `https://www.ilgradio.com/password-order/`
- **Optional PayPal Support:** `https://www.paypal.com/donate/?business=23XBZKU3E26WQ&no_recurring=0&item_name=Enjoying+710+SWL?+It+is+free+to+use%E2%80%94optional+donations+help+support+future+updates.+73%21&currency_code=USD`

**Footer / Trademark Notice:**
> Developed by William Everette (**WS4ASE**) · `ws4ase@gmail.com`. 710 SWL is an independent, unofficial amateur radio utility. YAESU and FT-710 are trademarks or registered trademarks of Yaesu Musen Co., Ltd. Default shortwave schedule data courtesy of EiBi (`eibispace.de`). Provided "AS-IS" without warranty of any kind.
