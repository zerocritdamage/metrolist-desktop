# Working on Metrolist Desktop

This repository contains a standalone Windows desktop music client written in C# for `.NET Framework 4.x` (`WinForms` + `GDI+` + `libmpv`). It is separate from the upstream Android Kotlin/Gradle codebase; do not add Gradle, Android, or Kotlin tooling here.

## Build and Verification

1. Build from the repository root using the standalone C# compiler script:

```bat
cmd /c build.bat --both --nopause
```

   - `build.bat --nopause` (or `--prod --nopause`) builds the clean `bin\Metrolist.exe` (excluding `src\Debug\`).
   - `build.bat --dev --nopause` builds `bin\Metrolist-Dev.exe` with `METROLIST_DEV` and `src\Debug\` included.
   - `build.bat --both --nopause` builds both side-by-side targets.
   - `build.bat --test --nopause` runs the headless core logic unit tests (`scripts\run-tests.ps1`).
   - `build.bat --verify --nopause` runs release audits (`PROD_CLEAN_AUDIT`, `SOURCE_AND_MAP` with `Drift=0` and `ClipLeaks=0`, and `HEADLESS_AND_HANDLES`).
   - `build.bat --package --nopause` builds portable release artifacts and checksums in `dist\`.
2. Confirm `build.bat` exits with code `0` and produces `bin\Metrolist.exe` (and `bin\Metrolist-Dev.exe` when building `DEV`/`BOTH`). Before building, check for running `Metrolist*` processes; do not terminate them without asking.
3. Every `.cs` file under `src\` (except `src\Debug\` in `PROD`) is compiled automatically via `build.bat`. There is no `.csproj` or NuGet restore step; only standard `.NET Framework 4.x` assemblies referenced in `build.bat` may be used.

## Language and Compiler Constraints (C# 5)

`build.bat` invokes `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, which enforces **C# 5** syntax. Code using newer C# features will fail compilation.

- **Do not use**: string interpolation (`$"..."`), null-conditional operators (`?.`, `?[]`), `nameof(...)`, expression-bodied methods/properties (`=>`), target-typed `new()`, pattern matching (`is Type x`), tuples, `switch` expressions, or file-scoped namespaces.
- **Do use**: `string.Format`, explicit null checks, `delegate { ... }` or C# 5 lambdas (`x => ...`), traditional `namespace` / class blocks, and explicit types where required.

## Codebase Layout

Before searching `src/` or `Refrences/`, read [CODEBASE_MAP.md](CODEBASE_MAP.md) first to jump directly to exact `file:line` targets without broad directory scans.

- `src/App/`: Application entry point, window shell (`partial class AppWindow`), and local persistence (zero loose files at root):
  - `Bootstrap/`: `Program.cs` (`Main` + single-instance/DPI startup), `AssemblyInfo.cs`, `BuildInfo.cs`
  - `Window/`: `AppWindow.cs`, `AppWindowBoot.cs`, `AppWindowInit.cs`, `AppWindowInput.cs`, `AppWindowLayout.cs`, `AppWindowNavigation.cs`, `AppWindowOverlays.cs`, `AppWindowScaling.cs`, `AppWindowState.cs`, `AppWindowTick.cs`
  - `Storage/`: `AppStorageBackup.cs`, `AppStorageLibraryData.cs`, `AppStorageSettings.cs`
- `src/Core/`: Shared visual primitives and runtime helpers organized by domain (zero loose files at root):
  - `Animation/`: `Anim.cs`
  - `Graphics/` (`Cursors/`, `Gdi/`, `Gpu/`): `AppCursors.cs`, `GfxControls.cs`, `GfxHBitmap.cs`, `GfxImages.cs`, `GfxShapes.cs`, `Direct2DEngine.cs`, `Direct2DEngineEffects.cs`, `Direct2DPresenter.cs`, `Direct2DPresenterText.cs`, `Direct2DPresenterTextures.cs`, `Direct2DTextRenderer.cs`
  - `Theme/`: `Theme.cs`, `MaterialColor.cs`
  - `Text/`: `Txt.cs`, `ErrorText.cs`
  - `Utilities/`: `Util.cs`
- `src/DesignSystem/`: Shared Material 3 design system:
  - `Tokens/`: `Dimensions.cs`
  - `Icons/`: `MaterialIcons.cs`, `MaterialIconsRenderer.cs`, `IconCatalog.cs`
  - `M3/`: `M3Carousel.cs`, `M3Buttons.cs`, `M3Sliders.cs`, `M3ProgressIndicators.cs`, `M3Cards.cs`, `M3ListItems.cs`, `M3NavigationBar.cs`, `M3Dialogs.cs`, `M3BottomSheets.cs`, `M3Snackbar.cs`, `M3DialogControls.cs`
  - `Controls/` (`Contracts/`, `Inputs/`, `Navigation/`, `Overlays/`): `UiContracts.cs`, `Surface.cs`, `FlatBtn.cs`, `IconBtn.cs`, `CueTextBox.cs`, `SearchBox.cs`, `FloatingNavigationBar.cs`, `VirtualListView.cs`, `SheetOverlayBase.cs`, `Dialogs.cs`, `UndoSnackbar.cs`
  - `TrackList/`: `TrackList.cs`, `TrackListGpuRenderer.cs`, `TrackListInput.cs`, `TrackListLayout.cs`, `TrackListMouse.cs`, `TrackListMouseUp.cs`, `TrackListPaint.cs`, `TrackListModels.cs`, `GroupedListItem.cs`, `SongRowComponent.cs`
- `src/Models/`: Plain data classes (`Track.cs`, `Online.cs`, `Lyrics.cs`, `AppModels.cs`).
- `src/Services/`: Stateless/static and service-layer modules:
  - `Audio/`: `AudioEndpointVolume.cs`, `MpvPlayer.cs`, `MpvPlayerPlayback.cs`, `MpvDeck.cs`, `MpvDownloader.cs`
  - `Cache/`: `ArtLoader.cs`, `ArtLoaderSources.cs`, `ArtLoaderTagParsers.cs`, `WebCache.cs`
  - `Data/`: `ArtistAliasService.cs`, `AutoEqService.cs`, `DiagnosticsLogService.cs`, `EpisodeProgressService.cs`, `PlaylistUrlImporter.cs`, `Taste.cs`
  - `Integrations/`, `ListenTogether/`, `Lyrics/` (`Providers/`, `Romanization/`, `Tokenizer/`), `Recognition/`, `YouTube/` (`Auth/`, `Browse/`, `Api/`)
- `src/Features/`: Modular vertical-slice feature screens, overlays, dialogs, and controllers (`Home/{Feed,Artist,Album}`, `Search`, `Library/{Views,Storage,Playlists,ImportExport}`, `Statistics`, `Player/{Playback,View,MiniPlayer,Menus}`, `Lyrics/{View,Dialogs}`, `Queue`, `Equalizer`, `ListenTogether`, `Recognition`, `Settings/{Screen,Dialogs}`, `Shell/{DynamicIsland,SideControls,Chrome,Overlays}`).
- `src/Debug/`: `DEV`-only profiler (`Profiler/`) and M3 Component Gallery (`Gallery/`) tools (physically excluded from `PROD` builds).

## Engineering Guidelines

1. **No Designer / `.resx` Files**: All UI controls and icons are constructed and painted in code using `Theme` colors and `MaterialIcons` / `Ico` vector paths.
2. **Universal Naming & Modular Boundaries**: Use vendor-neutral domain names (`MaterialIcons`, `Services/Audio`, `Services/Cache`, `DesignSystem/Controls`, `DesignSystem/M3`, `App/Window`). Target `300-600` lines per file when authoring or splitting large modules, and keep `CODEBASE_MAP.md` synced.
3. **DRY, Minimal Scope & Shared-Helper Reuse**: Before writing any animation, math, text, graphics, row-painting, or Win32 layered-window/P/Invoke helper, check `src/Core/` (`Anim`/`AnimMorph`, `Util`, `Txt`, `GfxHBitmap`, `GfxShapes`, `GfxImages`) and `src/DesignSystem/` (`M3/*`, `SongRowComponent`, `GroupedListItem`, `SheetOverlayBase`) first. When the same animation, input, or UI state pattern spans 2+ controls/files in one pass, extract a single small helper **before** writing the call sites—never copy-paste `Anim.Run`/lifecycle boilerplate across files. Match complexity to scope (e.g., use a single-active-index helper like `AnimMorph` instead of per-item dictionaries when only one row can be pressed/hovered), unify parallel UI renderers on the first pass (leaving helpers separate only when semantics genuinely differ), and sanity-check net diff size before building so small UI tweaks do not bloat `bin\Metrolist.exe`.
4. **UI & Direct2D/GDI+ Invariants**:
   - Follow the Material 3 baseline (`M3Buttons`, `M3Dialogs`, `M3BottomSheets`, `SheetOverlayBase`); do not scale/zoom buttons on hover or draw unblurred flat offset drop-shadow lips.
   - Keep `TrackList` GPU caching in sync: any new interactive or animated `Row` type must update both `BuildRowTileKey` (`TrackListGpuRenderer.cs`) and `ShiftRowBoundsY` (`TrackListGpuOverlays.cs`).
   - Never quantize non-zero hover/animation state (`> 0.01f`) to `0` in VRAM tile cache keys, and snap animated values to their target in completion callbacks to prevent visual remnants.
   - Never assign `g.Clip = ...`; always use `g.Save()` / `g.SetClip(..., CombineMode.Intersect)` / `g.Restore()` to maintain `ClipLeaks=0`. Set `WrapMode.TileFlipXY` on `LinearGradientBrush`es and `AntiAliasGridFit` on transparent `Format32bppPArgb` surfaces.
   - Do not cache `Theme.PxFont(...)` results in separate static or field dictionaries (`Theme.FlushRetiredFonts()` disposes retired fonts); call `Theme.PxFont(...)` directly. Retire and dispose any custom `Font` handles when clearing caches (e.g., `Txt.FlushRetiredFonts()`), guard `Anim.Run` callbacks with `!IsDisposed`, and cancel animation keys in `Dispose`.
5. **Thread Safety & Resource Lifetimes**: Perform all network I/O, audio recognition, cookie verification, and `mpv` initialization off the UI thread, marshaling UI updates safely via `BeginInvoke` with disposal/closing checks. Never mutate or dispose shared GDI+ `Bitmap`/`Font` caches off the UI thread (pre-build bitmaps off-thread, adopt and dispose on the UI thread). Cap long-lived static caches (or clear them in `TrimTransientMemoryForBackground()`), and isolate profile/cache folders with `BuildInfo.AppDataFolderName`. From async callbacks, patch existing `list.Rows` in-place (calling `NotifyArtLoaded()` / `Invalidate()`) instead of triggering repeated `RefreshList(true)` rebuilds.
6. **Browser and OS Security Boundaries**: Keep browser integration compliant with OS and browser protections. In `BrowserSessionService.cs`, skip Chrome/Edge App-Bound (`v20`) encrypted cookies cleanly on disk rather than attempting to bypass `GoogleChromeElevationService`, spoof browser identities, or inject keystrokes into user browsers.
7. **Git Hygiene**: Never commit `bin/`, `lib/mpv-2.dll`, user credential files (`cookies.txt`, `WebAuth/`), or test executables. `lib/mpv-2.dll` exceeds GitHub's 100 MB file limit and is ignored by `.gitignore`; `MpvDownloader.cs` handles automatic runtime retrieval when missing.
8. **Documentation Style**: Keep source comments concise (explain non-obvious intent, not mechanics), keep Markdown files professional without emojis, and preserve `LICENSE` and `data/LICENSE-EDRDG.txt`.
9. **Reporting**: Only report files, symbol names, behaviors, and build/test checks directly verified after your final edit.
