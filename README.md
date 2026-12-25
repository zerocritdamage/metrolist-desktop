# Metrolist Desktop

> [!IMPORTANT]
> **Unofficial Windows Port**: Community-made Windows client inspired by [Metrolist](https://github.com/MetrolistGroup/Metrolist), rebuilt in C# and released non-commercially under GPL-3.0. All credit for the original Metrolist project and design goes to [Metrolist Group](https://github.com/MetrolistGroup/Metrolist) and Mo Agamy—not affiliated with Metrolist Group LLC, Google LLC, or YouTube.

A lightweight native Windows desktop music client modeled after [Metrolist](https://github.com/MetrolistGroup/Metrolist), rebuilt in C# (WinForms on `.NET Framework 4.x`) and powered by `libmpv` (`mpv-2.dll`) for audio playback and direct YouTube Music integration.

## Highlights

- **Completely Free & Ad-Free**: Zero ads, zero subscriptions, and no paywalled features.
- **No Login Required**: Works immediately without a Google or YouTube account—fresh installs open with country-based Trending & Charts and an optional 4-step setup wizard.
- **No Telemetry or Tracking**: Listening history, taste profile, playlists, aliases, episode progress, recognition history, and caches stay locally under `%APPDATA%\Metrolist\`, with Privacy reset and `.zip` backup/restore controls.
- **Lightweight Native Windows App**: Built in pure C# 5 (`.NET Framework 4.x` WinForms + Direct2D/DirectWrite GPU acceleration with GDI+ fallback) without Electron, Chromium wrappers, or heavy background runtimes.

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

| Artist Page | Synced Lyrics & Romaji | Now Playing |
| :---: | :---: | :---: |
| <img src="static/artistpage.jpg" alt="Artist page with hero banner and About section" width="240" /> | <img src="static/player2.jpg" alt="Now Playing view with Dynamic Theme" width="240" /> | <img src="static/player.jpg" alt="Fullscreen synced lyrics with Japanese Romaji" width="240" /> |

## Features

- **Material 3 Expressive & Mobile Parity UI**:
  - Direct2D/DirectWrite GPU-accelerated rendering across primary views, lyrics, and overlays with smooth spring-driven motion and clean GDI+ fallback.
  - Floating Navigation Bar + Search FAB (with smooth sub-route slide transitions), GPU-accelerated morphing player sheet with interactive drag-to-expand/collapse/dismiss gestures, Compact MiniPlayer styles (`Expressive pill`, `Modern arc`, `Vintage card`), `Expressive` and `Vintage classic` full-player layouts, wavy/squiggly sliders, and universal Material 3 bottom-sheet menus.
  - Song & queue row swipe actions (swipe right on tracks to queue next, swipe left to like; swipe left on queue items to remove) and **Smart Radio / Autoplay** queue continuation when a queue finishes.
  - Inside-app draggable floating volume ball with spring-morphed liquid-fill capsule and touchscreen-style vertical drag-scroll.
  - **Dynamic Theme Engine**: Extracts Material 3 accent colors from current artwork with 19 preset palettes, 8 palette styles, Dark Mode, and Light Mode.
  - **First-Time Onboarding Wizard & In-App Updater**: Guided 4-step first-launch setup and in-app GitHub release checker & portable self-updater (`zerocritdamage/metrolist-desktop`).
- **Home, Browse, Search & Discovery**:
  - Speed Dial 3x3 pager with custom pin ordering (`Move left` / `Move right`), mood chips, Keep listening, Quick picks, Forgotten favorites, Community playlists, Home section drill-downs, Moods & Genres browse pages, and `"Hide from Home"` with floating Undo snackbar.
  - **Music Recognition**: Shazam-compatible acoustic fingerprinting from microphone capture (`winmm.dll`) with persisted match history.
  - **Artist Pages & Media Management**: Hero artwork photo viewer/saver, multi-artist splitting, local artist name aliases, song metadata overrides, and multi-select batch bar.
- **Library, Podcasts & Playlist Tools**:
  - **Two-Way YouTube Music Account Sync**: Syncs liked songs, playlists (with create, rename, delete, track removal, and reordering), subscribed artists, saved albums, podcasts, and saved episodes with your signed-in account.
  - Unified Library filter chips (`All`, `Playlists`, `Liked`, `Top 50`, `Downloaded`, `Cached`, `Podcasts`, `Local`), resilient auto-retry download queue, custom playlist cover images, RFC-4180 CSV & M3U playlist import, and CSV/M3U export.
  - **Podcast Episode Progress**: Automatic playback progress bars, completed badges, mark played/unplayed, and reset actions.
  - **Listening Statistics**: Preset and custom date ranges, activity bar chart, and 1080x1350 PNG stats card export.
- **Native `libmpv` Audio Engine & DSP**:
  - Powered by `mpv-2.dll` with automatic first-launch retrieval and Windows Shell (`IShellItem2`) local tag & duration scanning.
  - **Bit-Perfect Mode**: WASAPI Exclusive audio output with selectable output device, automatic DSP bypass, and physical endpoint volume handoff, plus ReplayGain support.
  - Dual-deck crossfade (`Off`, `0.7s`–`12s`), `MetroEQ` parametric equalizer with EqualizerAPO profile import, playback speed (`0.25x`–`2.0x`) & pitch (`-12` to `+12` semitones), dynamic audio normalization, skip silence, and advanced sleep timer.
- **Synced Lyrics, Romaji, Editor & AI Translation**:
  - Configurable provider priority & toggles across **BetterLyrics**, **SimpMusic**, **Paxsenix**, **lrc.red**, **Unison**, **LrcLib**, **KuGou**, and **NetEase**, plus manual alternate match search.
  - Word-synced lyric animation styles (`Apple`, `Braccato`, `Expressive`, `Simple`, `None`), live animated settings preview, inline sync offset & LRC retiming editor, and 4-preset PNG lyrics share card.
  - Offline Japanese Romaji (`data/jdict.txt`), Mandarin Pinyin (`data/mandarin.bin`), multi-script romanization, and AI (OpenRouter / OpenAI-compatible) or Google lyrics translation.
- **Accounts, Storage & Integrations**:
  - Optional YouTube Music sign-in via browser profile auto-detection, isolated WebAuth login, or cookie import.
  - **Windows Native Media Controls**: System Media Transport Controls (SMTC), global media keys, and taskbar thumbnail controls.
  - **Session Persistence, Deep-Links & Startup**: Saves active queue, track, timestamp, `shuffle`/`repeat`, and multi-monitor window bounds across restarts (resuming paused without polluting history); routes `metrolist://` and HTTPS YouTube/YouTube Music URLs (via CLI or pasted into Search); optional **Start with Windows** (+ minimized to tray).
  - **Security & Privacy Hardening**: Windows DPAPI encryption at rest for saved YouTube cookies, account profiles, and API/Last.fm keys (with transparent legacy migration), secret-stripped backup `.zip` exports, TLS 1.2+ only, loopback-bound CDP sign-in, redacted crash/playback logs, and GitHub HTTPS host-pinned + `SHA256SUMS.txt` verified portable self-updates & `mpv-2.dll` PE verification.
  - Multi-category storage breakdown card (`Storage`), full `.zip` backup & restore, Discord Rich Presence, Last.fm Scrobbling, Listen Together room sync, and Dynamic Island.

## Plugins

Metrolist Desktop supports optional, opt-in `.dll` plugins (`Metrolist.Plugins`, API v1) that stay outside `Metrolist.exe` so the core app remains lightweight. When disabled (the default), zero plugins are loaded.

- **Install a plugin**: place its subfolder (`plugin.json` + `.dll`) inside `%APPDATA%\Metrolist\plugins\` or a portable `plugins\` folder next to `Metrolist.exe`, enable plugins in **Settings -> Plugins**, then click a plugin card to open its settings or use its right-side switch to toggle it on/off.
- **Create a plugin**: see [plugins/README.md](plugins/README.md) for the manifest format, `ISearchProviderPlugin` / `IThemePlugin` templates, `IPluginHost` reference, and working examples ([Deezer Search](plugins/deezer-search/), [Custom Font](plugins/custom-font/), and [Custom Wallpaper](plugins/custom-wallpaper/)).

## Requirements

- Windows 10 / 11 (x64)
- `.NET Framework 4.x` (built into Windows; `build.bat` uses `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` so no Visual Studio installation is required)
- `mpv-2.dll`: Automatically downloaded to `%APPDATA%\Metrolist\mpv-2.dll` on first run if missing, or place `mpv-2.dll` in `lib\mpv-2.dll` before building

## Building

Run from the repository root:

```bat
cmd /c build.bat --both --nopause
```

The compiler outputs clean `bin\Metrolist.exe` (`--nopause` / `--prod`) and side-by-side `bin\Metrolist-Dev.exe` (`--dev` with `METROLIST_DEV` and `src\Debug\`), copying runtime assets (`data\` and `lib\mpv-2.dll` when present) into `%APPDATA%\Metrolist\`. Running `build.bat` without flags opens an interactive menu that also exposes independent plugin compilation (`[7] Plugins`, or `--plugins [id]` on the CLI without rebuilding `Metrolist.exe`), release verification (`--verify` via `scripts\verify-release.ps1`), portable release packaging (`--package` via `scripts\package-release.ps1`, writing `dist\Metrolist-Desktop-v<version>-win-x64.exe`, `dist\Metrolist-Desktop-v<version>-win-x64.zip`, and `dist\SHA256SUMS.txt`), and headless core logic unit tests (`--test` via `scripts\run-tests.ps1`).

## Uninstalling

Metrolist Desktop is portable and writes no entries under `Program Files` or `Installed apps`. To uninstall cleanly:

1. Open **Settings -> Storage** in Metrolist Desktop and click **Uninstall & clean all app data** -> **Uninstall**.
2. Confirm to unload `mpv-2.dll`, delete `%APPDATA%\Metrolist\` (settings, playlists, downloads, caches, logs, cookies, `data\`, and `mpv-2.dll`), remove the two per-user URL protocol keys (`HKCU\Software\Classes\metrolist` and `HKCU\Software\Classes\discord-1447278780795064401`) and optional Startup Run key (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), and clean `%TEMP%\Metrolist_mpv_*` folders.
3. Metrolist closes automatically and opens Explorer selecting `Metrolist.exe`; press **Delete** on `Metrolist.exe` (and remove `data\` / `LICENSE` / `README.md` if extracted alongside it).

## Project Structure

```text
Metrolist-Desktop/
├── src/
│   ├── App/                 # AssemblyInfo, BuildInfo, bootstrap, storage & AppWindow partials
│   ├── Core/                # Theme palette & M3 color scheme, GDI+/Direct2D GPU helpers, animations, typography
│   ├── Debug/               # DEV-only profiler, FPS HUD, playback/crash log dialogs & M3 component gallery (excluded from PROD)
│   ├── DesignSystem/        # M3 Tokens (Dimensions), reusable M3/list Components, and MaterialIcons / IconCatalog
│   ├── Features/
│   │   ├── Equalizer/       # MetroEQ parametric equalizer & tempo/pitch sheets
│   │   ├── Home/            # Home, Browse, Explore, Album & Artist views and sheets
│   │   ├── Library/         # Library, Playlists, History, Podcasts, local scanner & CSV/M3U import/export
│   │   ├── ListenTogether/  # Shared room UI, remote sync controller & join request toast
│   │   ├── Lyrics/          # Lyrics view, word animation, provider search, LRC editor & PNG share card
│   │   ├── Player/          # Expressive & Vintage player views, MiniPlayer, playback controllers & media sheets
│   │   ├── Queue/           # Queue screen & voting list
│   │   ├── Recognition/     # Acoustic fingerprint listener & match history
│   │   ├── Search/          # Search results, suggestions & item cards
│   │   ├── Settings/        # Settings controller, live lyrics preview, AI translation, Last.fm, onboarding & in-app updater
│   │   ├── Shell/           # CustomTitleBar, CloseConfirmOverlay, CornerResizeGripForm, FloatingVolumeBallForm, DynamicIslandForm, tray & splash
│   │   └── Statistics/      # Activity charts, date range picker & PNG share card
│   ├── Models/              # Track, online metadata, and lyrics models
│   └── Services/            # Audio (libmpv + WASAPI Core Audio), Cache, Data, Integrations (SMTC/RPC), ListenTogether, Lyrics, Recognition, YouTube
├── data/                    # Japanese (jdict.txt) & Mandarin (mandarin.bin) offline dictionaries and licenses
├── plugins/                 # Optional external plugins (deezer-search, custom-font, custom-wallpaper) & guide (plugins/README.md)
├── lib/                     # Local optional placement for mpv-2.dll (ignored by Git)
├── scripts/                 # PowerShell release verification (verify-release.ps1), core tests (run-tests.ps1), and ZIP packaging (package-release.ps1)
├── static/                  # README screenshots and preview images
├── app.ico                  # Application icon
├── app.manifest             # UAC asInvoker, Windows 7-11 compatibility, PerMonitorV2 DPI, and longPathAware manifest
├── build.bat                # Standalone x64 .NET Framework csc.exe build, test, verify & package entry point
├── AGENTS.md                # Contributor and AI agent guide
└── LICENSE                  # GNU General Public License v3.0
```

## License & Attribution

Licensed under the GNU General Public License v3.0 in accordance with upstream [Metrolist](https://github.com/MetrolistGroup/Metrolist) (GPL-3.0). See [LICENSE](LICENSE) for details.
Dictionary data attribution is provided in [data/LICENSE-EDRDG.txt](data/LICENSE-EDRDG.txt).
All original Metrolist trademarks, names, and assets remain the property of their respective owners.
