<div align="center">

# Feiye Wardrobe (绯夜)

**Windows 11 Live Desktop Wardrobe · ChatGPT / Codex Desktop Backdrop · AI CLI Live Terminal (Antigravity / Codex / Claude Code) · Cross-Window Ambient Audio**

[![Version](https://img.shields.io/badge/release-v2.3.2-edbbd5?style=flat-square)](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2)
[![Platform](https://img.shields.io/badge/platform-Windows%2011%20x64-17152c?style=flat-square)](#requirements)
[![.NET](https://img.shields.io/badge/.NET-10.0-512bd4?style=flat-square)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/license-MIT-4caf50?style=flat-square)](LICENSE)

[简体中文](README.md) · [English](README.en.md) · [Download v2.3.2](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2) · [Architecture (ZH)](docs/ARCHITECTURE.md)

<br>

<img src="docs/assets/wardrobe-ui.jpg" alt="Feiye Wardrobe UI Preview" width="92%">

</div>

---

## Overview

**Feiye Wardrobe** is a fully offline, zero-telemetry, non-elevated Windows x64 live companion desktop application written in **.NET 10 (WinForms + WebView2)** and vanilla web UI (`xterm.js 6.0`). It bundles 5 original 60 fps seamless-loop character outfits (`B Velvet`, `H2 Gilt`, `A Midnight`, `D Jade`, `E Garnet`) and renders them behind:

- **ChatGPT / Codex Desktop Client (`--chat`)**: Real-time `SetWinEventHook` tracking behind the foreground client window, backed by a dedicated `--guard` recovery process that restores window styles even after an unexpected crash. Never patches client binaries or reads chat contents.
- **Windows 11 Primary Desktop (`--wall`)**: Compatible with both modern raised `Progman` (`WS_EX_NOREDIRECTIONBITMAP`) and classic `WorkerW` icon layers; pauses decoding when covered by maximized windows and auto-reattaches after `explorer.exe` restarts.
- **Built-in AI CLI Live Terminals (`--agy` / `--codex` / `--claude`)**: Connects native PowerShell 7 (`pwsh`) via Win32 ConPTY to `xterm.js 6.0`. Remembers the 6 most recent project directories for zero-dialog instant launch (`Shift+Click` opens a one-off directory without mutating the default), supports drag-and-drop paths, `Ctrl+V` clipboard screenshot auto-save & safe quoting, `pipeAck` write confirmation, and WebView2 crash recovery with read-only scrollback replay.
- **Cross-Window Ambient Music**: Offline playback for local `.mp3` / `.flac` / `.wav` / `.m4a` / `.ogg` / `.aac` / `.opus` tracks via WebView2 virtual host (`https://music.feiye.invalid`). A global mutex (`Local\Feiye.AudioMaster`) prevents overlapping playback across windows while shared-memory `MusicClock` hands off playback position (`< 0.3s` delta) seamlessly when closing the active audio window. Separate lock/sleep tracking keeps audio muted until both clear.
- **Transactional Installer & Safe Uninstaller (`FeiyeSetup`)**: Installs under standard user privileges (`%LOCALAPPDATA%\Programs\Feiye`), verifies all 44 release SHA-256 hashes before atomic swap, rolls back automatically on failure, refuses to force-kill active AI terminal sessions, and removes only unmodified manifest-owned files on uninstall.

<div align="center">
  <img src="docs/assets/outfits-showcase.jpg" alt="Five original outfits showcase" width="92%">
</div>

---

## Quick Start

### Option 1: Prebuilt Binaries (Recommended)

Download from [GitHub Releases (`v2.3.2`)](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2):
- **`Feiye-Setup-2.3.2-win-x64.exe`** — Single-file graphical installer with SHA-256 verification, rollback, Explorer context menu ("Open in Feiye Terminal"), and safe uninstaller.
- **`Feiye-Portable-2.3.2-win-x64.zip`** — Portable archive containing 43 runtime files; extract and launch `绯夜.exe`.

### Option 2: Build from Source

#### Requirements
- Windows 11 x64 (or Windows 10 1903+ x64) with Microsoft Edge WebView2 Runtime
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

```powershell
git clone https://github.com/phanngochai72340-star/feiye-wardrobe.git
cd feiye-wardrobe

# Build self-contained executable and assemble runnable dist/ folder
.\scripts\build.ps1

# Launch Wardrobe
.\dist\绯夜.exe
```

---

## Testing

```powershell
dotnet build Feiye.sln -c Release
dotnet run --project tests/HostTests/HostTests.csproj -c Release
python tests/frontend.py
```

---

## Privacy & License

- **100% Local**: No telemetry, no background network calls, no local HTTP listening ports. See [SECURITY.md](SECURITY.md).
- **Third-Party Licenses**: See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- **License**: Released under the [MIT License](LICENSE).
