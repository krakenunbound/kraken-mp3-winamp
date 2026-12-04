# Kraken MP3 — v3 changelog

## 3.3.3 — 2026-12-04 — dark-themed context menus

- **Fully themed context menus & submenus:** replaced WPF's default Aero2
  `ContextMenu`, `MenuItem`, and `Separator` templates with custom Kraken-themed
  templates, eliminating the white left-side icon gutter strip and styling
  checkmarks, shortcuts, hover highlights, and submenus to match the active
  color theme.

## 3.3.2 — 2026-12-04 — fixed EQ slider orientation & ID3/filename toggle

- **Fixed inverted EQ sliders:** removed `IsDirectionReversed="True"` from the
  vertical Equalizer slider template so `+12 dB` is at the top and `−12 dB` is
  at the bottom, matching the labels and the live EQ frequency curve.
- **One-click `TAGS` / `FILE` display toggle:** keeps ID3 tags as the default,
  with a quick button in the Playlist title bar (plus options in Playlist `MISC`
  and the main right-click menu) to switch to showing filenames instead — great
  for renamed Suno/AI takes that share the same embedded ID3 title tag.

## 3.3.1 — 2026-12-04 — instant drag-to-play & clean track removal

- **Drag onto player plays immediately:** dropping a song (or folder/playlist)
  onto the main player window now stops whatever was playing, adds it to the
  playlist (deduped), and starts playing it right away.
- **Removing the active track unloads it cleanly:** deleting the currently
  loaded/playing song from the playlist (or clearing the playlist) now stops
  playback, resets the display, and immediately releases the Windows file handle
  so you can delete unwanted files from Explorer right away — and pressing Play
  will never resume a removed track.
- **Fixed queue cursor after emptying:** removing the last song and adding a
  new one now advances straight to the newly added track.

## 3.3.0 — 2026-12-03 — power-user features & multi-tone signature themes

- **Jump-to-File (`J`, `Ctrl+F`, or `J` button):** classic Winamp instant
  multi-word search popup over your playlist (matches title, artist, album, and
  filename). Press `Enter` to play now or `Alt+Q` / `Ctrl+Enter` to queue as
  Play Next.
- **Play Next priority queue (`Q` or right-click in Playlist):** queue tracks
  to play immediately after the current song (works even with Shuffle on!),
  shown with a `NEXT` badge right in the playlist.
- **Global Media Keys & Windows Media Overlay (SMTC):** keyboard/headset
  Play/Pause, Next, Previous, and Stop keys now work globally from any app or
  game, and the Windows volume flyout / lock screen displays the track title,
  artist, album, and cover art.
- **Windowshade Mini-Bar Mode (`Ctrl+W`, `▬` button, or double-click the title
  bar):** collapses the player into a sleek single-row mini bar (clock, track
  title, transport, scroll-wheel volume) and automatically reflows docked panels
  underneath.
- **Interactive Waveform Seekbar:** scans the current track in the background
  and renders a mirrored waveform silhouette lit in your theme's accent up to
  the playhead, with smooth drag-scrubbing and a floating hover timestamp badge.
- **Optional Smooth Crossfade (Off / 2–6 s in Effects):** true equal-power
  overlapping crossfade across any sample rates and audio formats.
- **7 new multi-tone signature color themes:** **Classic 98** (Winamp steel
  chassis, phosphor green LCD, green→gold→red spectrum), **Synthwave** (cyan→
  violet→hot pink), **Biolume** (deep-sea aqua→cobalt), **Sunset** (rose→coral→
  gold), **Cyber Acid** (lime→cyan), **Aurora** (emerald→cyan→violet), and
  **Prism** (full 320° rainbow spectrum).

## 3.2.1 — 2026-12-03 — live Auto EQ, full-width spectrum & silky frame pacing

- **Live Auto EQ (`AUTO` button in the Equalizer + right-click menu):**
  continuously listens to the live 10-band spectrum and gently glides the EQ
  bands and live spline curve toward a warm, balanced tonal profile with
  anti-clipping preamp compensation and a silence gate. Touching any slider or
  picking a preset hands control straight back to you.
- **Full-width edge-to-edge visualizers:** maps the musical frequency range
  (~40 Hz to ~15 kHz, stopping before the MP3 16 kHz brickwall cutoff) across
  100% of the canvas width with gentle perceptual treble tilt compensation so
  Bars, Mirror, LED, Spectrum, and Waterfall fill all the way across instead of
  cutting off on the right.
- **Smooth, tear-free visualizer performance:**
  - Replaced the expensive full-canvas CPU `SaveLayer` ColorMatrix pass in
    key-background particle mode (Black / Green / Magenta / Transparent) with
    direct solid particle drawing (~20× faster).
  - Fixed a 0.5 ms VSync frame-jitter skip bug in both the Visualizer and the
    docked Particle Overlay that caused random dropped frames on 60 Hz displays.
  - Switched album art glow to fast `SKMaskFilter.Outer` blur and scaled
    Waterfall scroll speed cleanly with DPI.

## 3.2.0 — 2026-12-03 — visual glow-up, DVD-style bouncing art & upgraded visualizers

- **True DVD-logo bouncing album art:**
  - Auto-scales cleanly to the visualizer size (plus an **Art Size %** slider
    in Effects) and bumps the default Visualizer window height to 260 px so the
    cover art always bounces freely in 2D right out of the box.
  - Gentle spring-damped upright tilt (±14° max) that never flips upside down,
    rotated-corner wall collision so edges never clip, soft wall-impact glow,
    and celebratory **corner-hit spark bursts** when it nails a corner.
  - New **Art Shape** options (Square, Rounded, Vinyl Disc), toggleable
    **Beat Pulse**, and a themed **Kraken emblem** fallback for tracks without
    embedded cover art.
- **Easier window resizing:** widened border grab zones to 8 px on sides and
  bottom (`FlatFrame`), plus a dedicated 20×20 bottom-right resize grip on the
  Visualizer (works smoothly even in Transparent mode).
- **Upgraded visualizers & beat-reactive particles:**
  - Classic Winamp falling **Peak Caps** and fast **Glow** accents (both
    toggleable in Effects) on Bars, Mirror, LED, and the main LCD mini-spectrum.
  - Fixed **Circle** mode to use mirrored log-frequency scaling across the whole
    ring.
  - Two new modes: **Orbital** (bioluminescent frequency rings & orbiting motes)
    and **Phosphor** (retro CRT oscilloscope with glowing persistence trails).
  - Toggleable **Beat Reactive** particles so ambient effects gently surge and
    glow with bass hits.
- **Tactile hardware polish & Adaptive Album-Art theme:**
  - Live interactive **EQ frequency curve** above the 10 sliders (drag directly
    across the curve to sculpt bands).
  - Recessed LCD scanline texture, hardware-bevelled buttons/faders, and a
    clickable **mini album art thumbnail** in the main player LCD.
  - **✦ Album Art (Adaptive)** theme extracts vibrant dominant colours from each
    song's cover art and tints the entire player, visualizer, EQ curve, and
    particles automatically.

## 3.1.0 — 2026-12-03 — rock-solid docking

- **Stack Lock (`L` or padlock button in title bar, on by default):** dragging
  any docked panel moves the whole stack together in a single frame
  (`DeferWindowPos`). Hold `Shift` while dragging to peel a panel off, or unlock
  the stack for classic free-drag (with 12 DIP breakaway resistance so small
  accidental title-bar nudges no longer detach panels).
- **One-click Re-dock (`Ctrl+D` or stack button in title bar):** snaps all open
  panels back into a flush vertical stack under the player; the button glows
  whenever a panel is currently detached.
- **Automatic stack reflow:** showing or hiding EQ, Playlist, or Visualizer
  automatically closes gaps and keeps the remaining docked panels flush;
  resizing a panel's bottom border shifts docked panels below it in lockstep.
- **DPI-safe alignment & Z-order sync:** startup aligns docked stack panels in
  exact physical pixels (no 1–2 px DPI drift), dragging snaps the full stack's
  bounds to the screen work area, Always-on-Top and window activation keep an
  unowned docked Visualizer on the same layer, and Effects window placement is
  now saved reliably.

## 3.0.3 — 2026-11-10

- The playlist never holds the same file twice. Adding a folder, files or an
  M3U that is already (partly) in the list adds only the songs that are not;
  opening an already-listed song from Explorer plays its existing entry.
- A saved playlist that already has repeats is cleaned up on the next start
  (the track you were on is kept).

## 3.0.2 — 2026-11-10

- Particle **Opacity** slider (10–300 %) in Effects & Visualizers.
- On a green, magenta, black or transparent visualizer background, particles
  are drawn inside the visualizer window itself (so OBS Window Capture records
  them) and drawn solid, so a chroma/luma key keeps them instead of removing
  their see-through pixels along with the background.

## 3.0.1 — 2026-11-10

- Follows Windows' default playback device: change speakers/headphones in
  Windows and the music moves over at the same spot (playing stays playing,
  paused stays paused).
- Unplugging the device in use no longer skips to the next song; playback
  continues on the new default device.

## 3.0.0 — 2026-11-10 — native rewrite

Kraken MP3 is now a native Windows app (C# / .NET 10, WPF, NAudio, SkiaSharp)
instead of Electron. One process, ~180–200 MB, no browser engine.

### Why
- The visualizer no longer freezes when another window covers the player or
  the player is minimised (it keeps full frame rate; ideal for OBS).

### Player
- Plays MP3, FLAC, WAV, OGG, M4A, AAC, WMA and Opus; 10-band EQ with v2's
  presets plus a remembered Custom curve; volume, mute, balance.
- LCD with mini spectrum, clock (click for remaining time), scrolling title,
  bitrate / sample rate / stereo.
- Smart shuffle (every track once per cycle, Previous/Next walk real history,
  no back-to-back repeat) and repeat off / all / one.
- Remembers playlist, track, position, volume, EQ, theme, effects and window
  layout. One copy runs at a time; files opened from Explorer are added and
  played.
- Keyboard: Space, Ctrl+←/→, ←/→ (±5 s), ↑/↓ volume, M, S, R, V (visualizer),
  E (EQ), P (playlist), ~ (effects), Ctrl+O, Ctrl+Shift+O, media keys.

### Windows
- **Magnetic docking:** panels snap to each other and to screen edges; drag
  the player to move the whole stack, drag a panel to pull it off, drop it
  near an edge to snap it back. Shift+drag moves the player alone.
- **Playlist:** drag to reorder, drop files/folders/M3U anywhere in the list,
  sort, reverse, randomise, remove duplicates or missing files, crop, save and
  load M3U8, show in Explorer.
- **Visualizer:** Bars, Mirror, LED, Spectrum, Wave, Circle, Waterfall;
  floating album art Float / Bounce (as in v2); backgrounds Normal, Green,
  Magenta, Black, and true Transparent for streaming; 30 / 60 fps or match
  display.
- **Effects & Visualizers:** 8 colour themes plus a Custom palette, particle
  effects (Bubbles, Rain, Stars, Embers, Dust, Snow, Fireflies) over the
  docked stack, and a burst on every track change.

### Install
- `Kraken MP3 Setup 3.0.0.exe` replaces Kraken MP3 2.x in place (same folder
  and Apps entry; file types you set to Kraken MP3 stay set; 2.x settings
  folder is not deleted). `Kraken MP3 3.0.0.exe` is the portable build.
- v3 settings start fresh (v2's were stored inside Chromium and are not read).

### Not in 3.0.0
- Wallpapers (v2's docked build did not show them either), v2's per-panel
  lock buttons, global media keys when another app has focus.
