# Runaway

Offline desktop (**Windows**) and mobile (**Android**) edition of the interactive **Runaway** MPC sampler by **azizbekce**.

## Features
- **100% Offline** — all 13 audio samples, fonts, styles, and scripts are bundled locally with zero network requests.
- **Camera-Free** — opens directly into the playable MPC with no camera prompts or permissions.
- **Pure Dark Mode** — dark Windows title bar, dark WebView2 color scheme, custom pure-dark installer & uninstaller.
- **Responsive Design** — GPU-scaled desktop/landscape mode for any window size + authentic portrait MPC layout for Android phones.
- **Clean Install & Uninstall** — Windows installer registers in Installed Apps, creates Desktop & Start Menu shortcuts, and uninstalls cleanly.

## Play Online
Play directly in your browser (desktop & phone):
- **Live Web App:** https://azizbekce.github.io/runaway/

## Download (Offline)
Grab the latest binaries from [Releases](https://github.com/azizbekce/runaway/releases) or directly from the repository root:
- **Windows Installer:** `Runaway-Setup.exe`
- **Android Phone:** `Runaway.apk` (Android 7.0+)

## Controls (Desktop)
- `A` – `K` — Piano pads
- `Z` — Beat Loop
- `X`, `C`, `V`, `B` — Vocal samples
- `N` — Stop all
- `M` — Mute / Unmute
- `F11` — Fullscreen

## Building from Source
- **Windows (`Runaway.exe`, `Uninstall.exe`, `Runaway-Setup.exe`):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File build.ps1
  ```
- **Android (`Runaway.apk`):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File build-apk.ps1
  ```
