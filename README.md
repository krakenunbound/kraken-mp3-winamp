# Kraken MP3 (v3)

Native Windows modular desktop music player — Winamp-inspired magnetic docking with stack lock, DVD-style bouncing album art, 9 SkiaSharp visualizers, live Auto EQ, interactive waveform seekbar, particle effects, multi-tone & adaptive album-art themes, and OBS streaming backgrounds.

## Why Kraken MP3 exists

Kraken MP3 began with a simple idea: make a modern Windows music player with the spirit of classic Winamp, without turning it into a bloated platform. It plays local music, stays fast and easy to understand, and adds the useful extras—dockable panels, an equalizer, playlists, themes, and visualizers—without ads, telemetry, bundled junk, or unnecessary background services.

As of **v3**, Kraken MP3 is a **native Windows app** (C# / .NET 10, WPF, NAudio, SkiaSharp) — one lightweight process with no browser engine, and a visualizer that never freezes when covered or minimised (ideal for OBS Window Capture).

The source is public so the player and its installer can be inspected, built, and improved by anyone.

> **Classic v1** (single-window Kraken MP3) lives in a **separate repo**: [kraken-mp3](https://github.com/krakenunbound/kraken-mp3). See [docs/V1_VS_V2.md](docs/V1_VS_V2.md).

## Download (v3.3.1)

| Asset | Link |
|-------|------|
| **Windows installer (recommended)** | [Kraken MP3 — Latest release](https://github.com/krakenunbound/kraken-mp3-winamp/releases/latest) (`Kraken MP3 Setup 3.3.1.exe`) |
| **Portable .exe** | Same [Releases](https://github.com/krakenunbound/kraken-mp3-winamp/releases/latest) page (`Kraken MP3 3.3.1.exe`) |
| **Local build copy** | `Install File/` after `powershell -ExecutionPolicy Bypass -File native\build-release.ps1` |

Upgrading from 2.x replaces Kraken MP3 in place (same folder and Apps entry; your file-type associations keep working and your 2.x settings folder is left untouched).

## Documentation

| Guide | Link |
|-------|------|
| **v3 changelog** | [CHANGELOG_V3.md](CHANGELOG_V3.md) |
| **v3 native architecture notes** | [docs/NATIVE_REWRITE_PLAN.md](docs/NATIVE_REWRITE_PLAN.md) |
| **Install notes** | [Install File/README.md](Install%20File/README.md) |
| **v2 user guide** (docking & legacy Electron notes) | [docs/V2_USER_GUIDE.md](docs/V2_USER_GUIDE.md) |
| **v2 changelog** | [CHANGELOG_V2.md](CHANGELOG_V2.md) |
| **v1 vs v2** | [docs/V1_VS_V2.md](docs/V1_VS_V2.md) |

## Demo

[![Watch Kraken MP3 in action on YouTube](https://img.youtube.com/vi/t21i5fS1UZY/hqdefault.jpg)](https://youtube.com/shorts/t21i5fS1UZY)

**[▶ Watch on YouTube Shorts](https://youtube.com/shorts/t21i5fS1UZY)** — UI overview (v1-era capture; v3 is a full native Windows rewrite with modular panels, Auto EQ, waveform seekbar, and more).

## Screenshots

| Detached modular panels | Docked player stack |
|---|---|
| ![Kraken MP3 with its player, visualizer, equalizer, and playlist detached](screenshots/v2-detached-panels.png) | ![Kraken MP3 panels snapped into one vertical stack](screenshots/v2-docked-stack.png) |

## v3.3.0 highlights

- **Native audio & Windows integration:** Plays MP3, FLAC, WAV, OGG, M4A, AAC, WMA, and Opus via NAudio/WASAPI; automatically follows Windows' default playback device; integrates with **Windows SMTC** (global media keys work from any app/game + track & cover art in the Windows volume flyout); optional smooth **equal-power crossfade** (`Off` / `2–6 s`).
- **Rock-solid magnetic docking:** Stack Lock (`L`, on by default) moves the entire docked stack together in one frame no matter which panel you drag (`Shift+drag` detaches anytime); automatic stack reflow when toggling or resizing panels; one-click **Re-dock All** (`Ctrl+D`).
- **DVD-style bouncing album art:** Auto-scales to fit any visualizer size (`Art Size %` slider), gentle upright tilt that never flips upside down, wall-bounce glow, celebratory **corner-hit spark bursts**, **Beat Pulse**, shapes (`Square`, `Rounded`, `Vinyl`), and a Kraken emblem fallback for untagged tracks.
- **9 full-width visualizers & OBS modes:** `Bars`, `Mirror`, `LED`, `Spectrum`, `Wave`, `Circle`, `Waterfall`, `Orbital`, and `Phosphor` CRT scope — with classic falling **Peak Caps**, **Glow**, beat-reactive **Particle Effects**, and OBS-ready **Green / Magenta / Black / Transparent** backgrounds that keep running even when covered or minimised.
- **10-band Equalizer with live Auto EQ:** Interactive glowing **EQ frequency curve** (drag across the curve to sculpt bands) plus a live dynamic **AUTO** mode that gently balances each song with anti-clipping preamp compensation.
- **Power-user player UX:** Interactive **Waveform Seekbar** with hover timestamp preview, classic Winamp **Jump-to-File** (`J` / `Ctrl+F`), **Play Next** priority queue (`Q`), **Windowshade** mini-bar mode (`Ctrl+W` or double-click the title bar), smart shuffle with real history, and automatic playlist deduplication.
- **Multi-tone & Adaptive themes:** 7 signature gradient themes (**Classic 98**, **Synthwave**, **Biolume**, **Sunset**, **Cyber Acid**, **Aurora**, **Prism**), **✦ Album Art (Adaptive)** theme that tints the whole player from each song's cover art, 8 classic solids, and a full Custom palette editor.

## Development

### Native v3 (current — C# / .NET 10 / WPF)

```powershell
# Run unit tests
dotnet test native\tests\KrakenMp3.Tests

# Run in development
dotnet run --project native\src\KrakenMp3.App

# Build release installer + single-file portable .exe into "Install File\"
powershell -ExecutionPolicy Bypass -File native\build-release.ps1
```

### Legacy v2 (Electron, archived in `src/`)

```bash
npm install
npm run start:v2
```

## Keyboard shortcuts

| Key | Action |
|-----|--------|
| `Space` | Play / Pause |
| `←` / `→` | Seek ±5 s |
| `Ctrl+←` / `Ctrl+→` | Previous / Next |
| `↑` / `↓` | Volume |
| `M` | Mute |
| `S` | Shuffle |
| `R` | Repeat (`Off` / `All` / `One`) |
| `J` / `Ctrl+F` | Jump to file (instant search) |
| `Q` | Toggle **Play Next** (in Playlist; `Alt+Q` in Jump dialog) |
| `V` / `E` / `P` / `~` | Toggle Visualizer / EQ / Playlist / Effects |
| `L` | Lock / Unlock docked stack (`Shift+drag` detaches) |
| `Ctrl+D` | Re-dock all panels into stack |
| `Ctrl+W` | Toggle Windowshade mini-bar (or double-click title bar) |
| `Ctrl+O` / `Ctrl+Shift+O` | Open files / Add folder |
| Media keys | Play/Pause, Next, Previous, Stop (global via Windows SMTC) |

## Tech

- **v3 (current):** .NET 10 · WPF · NAudio (WASAPI) · SkiaSharp · TagLibSharp · Concentus / NVorbis · NSIS 3
- **v2 (legacy):** Electron 28 · music-metadata · Web Audio API · vanilla JS/HTML/CSS

## License

MIT — see [LICENSE](LICENSE).
