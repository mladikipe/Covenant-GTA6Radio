# Covenant

Custom radio station manager for **Grand Theft Auto VI** PC ports — with one-click installation, a quick overlay menu, **Phone Passenger Mode**, **Discord Rich Presence**, and automatic **Volume Mixer** protection.

## Download

**[Download Covenant Radio for Windows x64](https://github.com/mladikipe/Covenant-GTA6Radio/releases/download/radio-v1.1.1/CovenantRadioSetup.exe)**

The standalone radio from Covenant Games runs in its own window. Set up your station, save playlists, preview local tracks and adjust your mix. No Covenant Games installation is required. This edition leaves out the Atlas phone tab and launcher integration.

Open **Ports** to select your installed game, then use **Install plugins** if needed. Setup does not include the game, music or in-game plugins. Apply your station, then close GTA VI and choose **Files > Install Glass Beta**. Confirm the game folder to download Glass 0.12.58 from GitHub. Covenant verifies the plugin and backs up the previous one automatically. Start GTA VI and press **Ctrl + Shift + K** to open Glass. Run setup again to uninstall the desktop radio.

Requires Windows x64 with .NET Framework 4.8. The installer is unsigned.

SHA-256 for version 1.1.1 is `3a0132ee68111a9f111f31c96020c423f438cef66fa969127faa474125b8d148`.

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
