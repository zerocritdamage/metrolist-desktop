# Metrolist Desktop (Unofficial Fan Port)

> [!IMPORTANT]
> **Unofficial, Non-Commercial Fan Port**: Community-made Windows port inspired by [Metrolist](https://github.com/MetrolistGroup/Metrolist), released not-for-profit under GPL-3.0 with no affiliation to Metrolist Group LLC, Mo Agamy, Google LLC, or YouTube. For the official Android app, see [github.com/MetrolistGroup/Metrolist](https://github.com/MetrolistGroup/Metrolist).

A lightweight native Windows desktop music client inspired by Metrolist, written in C# (WinForms on .NET Framework 4.x) and powered by `libmpv` (`mpv-2.dll`) for audio playback and direct YouTube Music integration.

## Highlights

- **Completely Free & Ad-Free**: Zero ads, zero subscriptions, and no paywalled features.
- **No Login Required**: Works immediately without a Google or YouTube account—fresh installs open with a search prompt and country-based Trending & Charts so you can start listening right away.
- **No Telemetry or Tracking**: No analytics, cloud tracking, or external telemetry. Your listening history, taste profile, playlists, and cache stay locally under `%APPDATA%\Metrolist\`, with Privacy reset and `.zip` backup/restore controls.
- **Lightweight Native Windows App**: Built in pure C# (`.NET Framework 4.x` WinForms + GDI+) without Electron, Chromium wrappers, or heavy background runtimes.

## Screenshots

### Dynamic Island & Discord Rich Presence

| Compact Pill | Expanded Controls |
| :---: | :---: |
| <img src="static/island3.jpg" alt="Compact Dynamic Island pill" width="380" /> | <img src="static/island.jpg" alt="Expanded Dynamic Island playback controls" width="380" /> |

| Synced Lyrics + Hover Volume | Discord Rich Presence |
| :---: | :---: |
| <img src="static/island2.jpg" alt="Dynamic Island with right-side synced lyrics and vertical volume slider" width="380" /> | <img src="static/rpc.jpg" alt="Discord Rich Presence displaying current song" width="260" /> |

### App Screens & Player

| Home Feed | Personalized Mixes | Search & Suggestions |
| :---: | :---: | :---: |
| <img src="static/home.jpg" alt="Home screen with mood chips and Listen again" width="240" /> | <img src="static/home2.jpg" alt="Home Albums for you and Mixed for you shelves" width="240" /> | <img src="static/search.jpg" alt="Search suggestions and artist results" width="240" /> |

| Artist Page | Now Playing | Synced Lyrics & Romaji |
| :---: | :---: | :---: |
| <img src="static/artistpage.jpg" alt="Artist page with hero banner and About section" width="240" /> | <img src="static/player2.jpg" alt="Now Playing view with Dynamic Theme" width="240" /> | <img src="static/player.jpg" alt="Fullscreen synced lyrics with Japanese Romaji" width="240" /> |

## Features

- **Dynamic Island (`DynamicIslandForm`)**:
  - Floating playback pill when the main window is minimized, with album art, transport controls, and a vertical hover volume slider.
  - Side-by-side live synchronized lyrics with **click-to-seek** and **drag-to-scroll**.
  - **Gaming Mouse Lock (`WS_EX_TRANSPARENT`)**: Makes the Dynamic Island click-through so hovering or clicking never steals focus during games (toggleable from the tray or Settings).
- **Material 3 Theme Engine**:
  - **Dynamic Theme** automatically extracts Material 3 accent colors from the current song's artwork.
  - Multiple theme palette presets plus **Pure Black (`#000000`)** OLED mode across the app, search bar, and Dynamic Island.
- **YouTube Music & Local Library**:
  - Home feeds, mood/genre chips, country-based Trending & Charts, instant search suggestions, full Artist pages (top songs, albums, singles, videos, related artists), Album/Playlist views, Queue drawer, History, and Listening Stats with time-range filters and visual collages.
  - Watch local music folders alongside online streams, download tracks for offline listening, and configure smart song caching (`1 GB`–`10 GB` or unlimited).
- **Native `libmpv` Audio Engine & DSP**:
  - Powered by `mpv-2.dll` (`MpvPlayer`, `MpvDeck`) with automatic first-launch retrieval (`MpvDownloader`).
  - **Dual-Deck Crossfade** (`Off`, `0.7s`, `2s`, `5s`, `8s`, `12s`), **10-Band Parametric Equalizer** (`31Hz`–`16kHz` presets + EqualizerAPO profile import), **Playback Speed (`0.25x`–`2.0x`) & Pitch (`-12` to `+12` semitones)**, **Audio Normalization** (`dynaudnorm`), **Skip Silence**, and **Sleep Timer** (countdown or end of track).
- **Synced Lyrics, Romaji & Translation**:
  - Automatic lyrics fetching across **BetterLyrics**, **lrc.red**, **Unison**, **LrcLib**, **KuGou**, **Paxsenix**, and **NetEase** (supporting word-synced TTML/ELRC, LRC, plain text, and duration matching).
  - Offline Japanese **Romaji romanization** powered by `data/jdict.txt` and on-the-fly **lyrics translation** into English, Indonesian, Japanese, Korean, Spanish, French, German, Portuguese, Russian, or Chinese.
- **Optional Account Sync & Profile Switching**:
  - Completely optional sign-in when you want personalized YouTube Music account feeds.
  - **Saved Account Profiles** for quick switching and **Brand Channel** selection.
  - Automatic session detection for Gecko browsers (Firefox, Zen, Floorp, LibreWolf, Waterfox) and `v10`/`v11` Chromium profiles, isolated default-browser sign-in (`%APPDATA%\Metrolist\WebAuth`), or manual import via Netscape `cookies.txt` (`#HttpOnly_`), Cookie-Editor JSON, and Chromium DevTools (`Copy request headers`, `Copy as cURL`, `Copy as fetch`).
- **Desktop & Social Integrations**:
  - **Discord Rich Presence**: Displays current track, artist, and live remaining time.
  - **Listen Together**: Sync playback in real time with friends.
  - **System Tray Mode**: Continue playing in the background when closing the window.

## Requirements

- Windows 10 / 11 (x64)
- `.NET Framework 4.x` (built into Windows; `build.bat` uses `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` so no Visual Studio installation is required)
- `mpv-2.dll`: Automatically downloaded to `%APPDATA%\Metrolist\mpv-2.dll` on first run if missing, or place `mpv-2.dll` in `lib\mpv-2.dll` before building

## Building

Run from the repository root:

```bat
build.bat --nopause
```

The compiler outputs `bin\Metrolist.exe` and copies runtime assets (`data\` and `lib\mpv-2.dll` when present) into `%APPDATA%\Metrolist\`.

## Project Structure

```text
Metrolist-Desktop/
├── src/
│   ├── App/        # MainForm partial classes (UI loop, navigation, playback, persistence)
│   ├── Core/       # Theme palette, GDI+ helpers, timing/animations, utilities
│   ├── Models/     # Track, online metadata, and lyrics models
│   ├── Services/   # YouTube/InnerTube API, browser sessions, mpv playback, lyrics, RPC
│   └── UI/         # Custom WinForms controls, overlays, dialogs, and vector icons
├── data/           # Japanese dictionary data (jdict.txt) and EDRDG license
├── lib/            # Local optional placement for mpv-2.dll (ignored by Git)
├── static/         # README screenshots and preview images
├── app.ico         # Application icon
├── build.bat       # Standalone x64 .NET Framework csc.exe build script
├── AGENTS.md       # Contributor and AI agent guide
└── LICENSE         # GNU General Public License v3.0
```

## License & Attribution

Licensed under the GNU General Public License v3.0 in accordance with upstream [Metrolist](https://github.com/MetrolistGroup/Metrolist) (GPL-3.0). See [LICENSE](LICENSE) for details.
Dictionary data attribution is provided in [data/LICENSE-EDRDG.txt](data/LICENSE-EDRDG.txt).
All original Metrolist trademarks, names, and assets remain the property of their respective owners.
