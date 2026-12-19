# Covenant — Windows Installer Builder

This package contains the full source code, your logo (`logo.png` 256x256 + `covenant.ico`), configs (`radio.ini`, `ports.json`, `playlist.json`), and bundled tracks (0) ready to compile into **`CovenantSetup.exe`**.

## Supported PC Ports
- Victory / Bogdy (victory.exe, VIctory-Bogdy-Launcher.exe, victory-amd.exe, victory-nvidia.exe, bogdy.exe)
- VODKA (vodka.exe, VODKA-Launcher.exe, VodkaRunner.exe, vodka-amd.exe)
- LARP AMD (larp-amd.exe, LarpAMD.exe, larp.exe)
- LARP / LarpCity (larp.exe, LarpCity.exe, larpcity-launcher.exe)

## Option 1 — Build `CovenantSetup.exe` on GitHub Actions (No Local Tools)
1. Create a **GitHub** repository (private recommended if bundling personal music).
2. Upload all extracted files from this ZIP to the `main` branch.
3. Open **Actions** -> **Build CovenantSetup.exe**.
4. Download **`CovenantSetup.exe`** from **Artifacts** (and attach it to a **GitHub Release** so friends can download it in one click).

## Option 2 — Build `CovenantSetup.exe` Locally on Windows
1. Install **.NET 8 SDK** (`winget install Microsoft.DotNet.SDK.8`) and **Inno Setup 6** (`winget install JRSoftware.InnoSetup`).
2. Run **`scripts\Build-CovenantSetup.cmd`**.
3. Your installer will be created at **`dist\CovenantSetup.exe`**.

## Features Inside Covenant.exe
- **Install to selected ports** — automatically downloads **VISE** (`letilav0/VISE`) and **`kunaiss/GTA-6-Custom-Radio-Station`** if missing, installs your `256x256` `logo.png`, copies tracks, and safely updates `radio.ini`.
- **Check updates** — queries GitHub Releases for **VISE**, **Custom Radio Plugin**, **VODKA**, **LARP / LarpCity**, and **Victory / Bogdy (via AmericasLauncher)** with one-click update support.
- **Check** — verifies VISE, Custom Radio plugin, `logo.png`, `radio.ini`, `playlist.json`, `music/`, and the companion script.
- **Repair** — re-downloads or restores any missing/corrupted files without deleting existing tracks.
- **Uninstall** — removes only Covenant files (restores `radio.ini.bak` if present) without touching the game or other mods.
- **Discord Rich Presence** — displays **Playing Grand Theft Auto VI** with a large GTA 6 logo (`gta6_logo`), small Covenant badge (`covenant_logo`), and live Spotify track title (or radio status when idle). Upload both PNGs under **Discord Developer Portal → Rich Presence → Art Assets**.
- **Game lifecycle automation** — optionally waits hidden at Windows startup (`--watch`), auto-minimizes when GTA 6 starts, auto-closes when GTA 6 exits, and checks for updates silently on startup.

## Playback Defaults
- Station: **Covenant**
- Pause on vehicle exit: **Enabled**
- Resume from exact position: **Enabled**
- Fade duration: **450 ms**
- Spatial muffling outside vehicle: **Enabled**
- Radio menu hotkey: **Ctrl + Shift + K**
