# Covenant Radio

Manage your GTA VI custom station, install Glass and control your desktop listening queue from your phone.

## Standalone Covenant Radio

**[Download CovenantRadioSetup.exe for Windows x64](https://github.com/mladikipe/Covenant-GTA6Radio/releases/latest/download/CovenantRadioSetup.exe)**

### Radio 1.3.0 for Windows

1. Close GTA VI. Install the desktop app and open it. Setup checks for updates and scans common game folders on local drives.
2. Select the build you actually use or browse to its folder. **Install** adds missing VISE and Custom Radio packages and verifies **Glass 0.12.65**. You can retry if a download fails. Existing stations keep their settings.
3. Choose your station and music source. Select **Apply station**, launch the game and select Covenant on the radio wheel. Use **Ctrl + Shift + K** for the Glass panel.

**Phone** opens Passenger mode. Put the phone and PC on a trusted private Wi-Fi network, choose the PC address and start pairing. Scan the QR code to control the desktop preview queue, including seek and volume. The remote does not stream audio or steer in-game Spotify. Anyone with the code can see track names and control the queue. The connection uses local HTTP. Disconnect under Phone or close Radio to invalidate the code.

Open **Updates** for version checks and release notes. The standalone app requires Windows x64 and .NET Framework 4.8. The installer is unsigned. Run it again to uninstall. No Covenant Games installation is required.

[Build instructions](RadioApp/BUILD.md) · [Glass 0.12.65 corresponding source and licenses](downloads/Glass-Source-0.12.65.zip) · [QRCoder license](RadioApp/Assets/QRCoder-LICENSE.txt)

### Detected game builds

Victory / Bogdy, VODKA, LARP AMD and LARP / LarpCity, plus Tequila, Darner, CoinTosser, LarpSandwich and Fidelity Hustler. Detection uses executable names. Verify the folder before installing. New profiles have been tested with fixture folders only. In-game compatibility depends on your build and the installed VISE version.

## Legacy project

The following documentation describes the original project. The current standalone installer and instructions are above.

### Original installer

Get the original installer from the **[Releases page](https://github.com/mladikipe/Covenant-GTA6Radio/releases/tag/v1.0.0)** — just download and run **`CovenantSetup.exe`**.

## Supported PC Ports

- **Victory / Bogdy** (`victory.exe`, `VIctory-Bogdy-Launcher.exe`, `victory-amd.exe`, `victory-nvidia.exe`, `bogdy.exe`)
- **VODKA** (`vodka.exe`, `VODKA-Launcher.exe`, `VodkaRunner.exe`, `vodka-amd.exe`, `vodka-nvidia.exe`)
- **LARP AMD** (`larp-amd.exe`, `LarpAMD.exe`, `larp_amd.exe`, `CNF-Larp-AMD.exe`, `larp.exe`)
- **LARP / LarpCity** (`larp.exe`, `LarpCity.exe`, `larp-city.exe`, `larpcity-launcher.exe`, `cnf-larp.exe`)

Automatically detects installed versions (e.g. `2.7.0`, `2.6.0`, `2.5.0`) and lets you pick which build to install into.

## Features

- **One-click setup & repair** — automatically installs **VISE** (`letilav0/VISE`) and **`kunaiss/GTA-6-Custom-Radio-Station`**, copies your tracks, `logo.png`, and configs, and supports **Check**, **Repair**, and clean **Uninstall**.
- **In-game Quick Menu (`Ctrl + Shift + K`)** — switch between **Local Music**, **Spotify**, and **YouTube**, and control playback without leaving the game.
- **Phone Passenger Mode (QR code)** — scan the QR code inside Covenant on the same Wi-Fi network to skip tracks, adjust volume, switch audio sources, and view your local playlist from your phone. No admin rights required.
- **Discord Rich Presence** — built-in settings & live preview card inside Covenant. Supports custom details/idle status, optional corner badge, session timer, live **Spotify** track, and in-game radio track / street bridge (when reported by your port's mod/runtime).
- **Smart Game Lifecycle & Volume Mixer Restore** — hides straight to the **system tray** when GTA 6 starts, closes cleanly when GTA 6 exits, and automatically restores **Windows Volume Mixer** levels (so apps like Firefox or Spotify never stay stuck at 0% / 1%).
- **Update Checker** — checks GitHub Releases for **VISE**, **Custom Radio**, **VODKA**, **LARP / LarpCity**, and **Victory / Bogdy**.

## In-Game Controls

| Action | Key |
| --- | --- |
| Quick Menu | `Ctrl + Shift + K` |
| Switch source (Local / Spotify / YouTube) | `Page Down` / `Page Up` |
| Play / Pause | `Pause` |
| Previous / Next track | `Home` / `End` |
| Volume down / up | `-` / `=` |

## Building from Source (Optional)

### Local (Windows)
1. Install **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`) and **Inno Setup 6** (`winget install JRSoftware.InnoSetup`).
2. Run `scripts\Build-CovenantSetup.cmd`.
3. Output installer: `dist\CovenantSetup.exe`.

### GitHub Actions
Push a tag like `v1.0.1` and `.github/workflows/build-covenant-exe.yml` will automatically compile and attach **`CovenantSetup.exe`** to the release.

## Notes

- **Windows Firewall** may ask once for local network access so Phone Passenger Mode can work on your Wi-Fi.
- For **Discord Rich Presence**, upload `gta6_logo` (512×512 PNG with ~18% transparent padding to avoid cropping) and optionally `covenant_logo` under **Discord Developer Portal → Rich Presence → Art Assets**.
