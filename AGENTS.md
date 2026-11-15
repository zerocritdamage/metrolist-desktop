# Working on Metrolist Desktop

This repository contains a standalone Windows desktop music client written in C# for `.NET Framework 4.x` (`WinForms` + `GDI+` + `libmpv`). It is separate from the upstream Android Kotlin/Gradle codebase; do not add Gradle, Android, or Kotlin tooling here.

## Build and Verification

1. Build from the repository root using the standalone C# compiler script:

```bat
cmd /c build.bat --nopause
```

2. Confirm `build.bat --nopause` exits with code `0` and produces `bin\Metrolist.exe`.
3. Every `.cs` file under `src\` is compiled automatically via `/recurse:src\*.cs`. There is no `.csproj` or NuGet restore step; only standard `.NET Framework 4.x` assemblies referenced in `build.bat` may be used.

## Language and Compiler Constraints (C# 5)

`build.bat` invokes `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, which enforces **C# 5** syntax. Code using newer C# features will fail compilation.

- **Do not use**: string interpolation (`$"..."`), null-conditional operators (`?.`, `?[]`), `nameof(...)`, expression-bodied methods/properties (`=>`), target-typed `new()`, pattern matching (`is Type x`), tuples, `switch` expressions, or file-scoped namespaces.
- **Do use**: `string.Format`, explicit null checks, `delegate { ... }` or C# 5 lambdas (`x => ...`), traditional `namespace` / class blocks, and explicit types where required.

## Codebase Layout

- `src/App/`: Split `partial class MainForm` files organized by responsibility (`MainForm.cs`, `MainForm.Init.cs`, `MainForm.Views.cs`, `MainForm.Playback.cs`, `MainForm.Stream.cs`, `MainForm.SettingsPage.cs`, `MainForm.Home.cs`, `MainForm.Persistence.cs`, etc.).
- `src/Core/`: Shared visual primitives and helpers (`Theme.cs`, `Gfx.cs`, `Anim.cs`, `Txt.cs`, `Util.cs`).
- `src/Models/`: Plain data classes (`Track.cs`, `Online.cs`, `Lyrics.cs`).
- `src/Services/`: Stateless/static and service-layer modules:
  - `YouTube/`: `Innertube.cs`, `MetrolistBrowse.cs`, `YouTubeService.cs`, `BrowserSessionService.cs`
  - `Player/`: `MpvPlayer.cs`, `MpvDeck.cs`, `MpvDownloader.cs`
  - `Lyrics/`: `LyricsService.cs`, `JpRomaji.cs`, `Romanizer.cs`
  - `Integrations/`, `ListenTogether/`, `Recognition/`, `Art/`, `Data/`, `Search/`
- `src/UI/`: Custom-drawn WinForms controls (`MetrolistScreens.cs`, `PlayerView.cs`, `DynamicIslandForm.cs`, `TrackList.cs`, `SettingsView.cs`, `CookiesConnectDialog.cs`), dialogs, and vector icons (`RadixIcons.cs`).

## Engineering Guidelines

1. **No Designer / `.resx` Files**: All UI controls and icons are constructed and painted in code using `Theme` colors and `RadixIcons` paths.
2. **Thread Safety**: Perform all network I/O, audio recognition, cookie verification, and `mpv` initialization off the UI thread, marshaling UI updates safely via `BeginInvoke` with disposal/closing checks.
3. **Browser and OS Security Boundaries**: Keep browser integration compliant with OS and browser protections. In `BrowserSessionService.cs`, skip Chrome/Edge App-Bound (`v20`) encrypted cookies cleanly on disk rather than attempting to bypass `GoogleChromeElevationService`, spoof browser identities, or inject keystrokes into user browsers.
4. **Git Hygiene**: Never commit `bin/`, `lib/mpv-2.dll`, user credential files (`cookies.txt`, `WebAuth/`), or test executables. `lib/mpv-2.dll` exceeds GitHub's 100 MB file limit and is ignored by `.gitignore`; `MpvDownloader.cs` handles automatic runtime retrieval when missing.
5. **Documentation Style**: Keep source comments concise (explain non-obvious intent, not mechanics), keep Markdown files professional without emojis, and preserve `LICENSE` and `data/LICENSE-EDRDG.txt`.
6. **Reporting**: Only report files, symbol names, behaviors, and build/test checks directly verified after your final edit.
