# Metrolist Desktop Plugins

Metrolist Desktop includes an opt-in, versioned **Plugin System (`Metrolist.Plugins`, API v1)** that lets you extend the app with external `.dll` plugins without bloating the main `Metrolist.exe` binary.

When plugins are disabled (the default), zero plugin assemblies are loaded and there is zero runtime CPU or memory overhead.

## Installing a Plugin

Place each plugin inside its own subfolder containing `plugin.json` and the compiled `.dll`:

- **Per-user folder:** `%APPDATA%\Metrolist\plugins\<plugin-id>\`
- **Portable folder:** `<folder containing Metrolist.exe>\plugins\<plugin-id>\`

If the same `id` exists in both locations, the portable folder takes precedence.

Then inside Metrolist Desktop:

1. Open **Settings -> Plugins**.
2. Toggle **Enable plugins** on.
3. Click a plugin card to open its settings page, or click its right-side switch to toggle it on or off.

## Plugin Folder Structure

```text
plugins/
└── my-search-plugin/
    ├── plugin.json
    └── MySearchPlugin.dll
```

### Example `plugin.json`

```json
{
  "id": "my-search-plugin",
  "name": "My Search Plugin",
  "version": "1.0.0",
  "author": "your-name",
  "description": "Adds a custom search source tab to Metrolist Desktop",
  "entryAssembly": "MySearchPlugin.dll",
  "apiVersion": 1
}
```

Validation rules:
- `id`: 1-64 characters matching `[A-Za-z0-9._-]`.
- `entryAssembly`: relative path to a `.dll` strictly inside the plugin folder (path traversal is rejected).
- `apiVersion`: must be `<= 1` for the current host.

## Creating a Search Provider Plugin

Implement `Metrolist.Plugins.ISearchProviderPlugin` (which extends `IMetrolistPlugin`) with a public parameterless constructor:

```csharp
using System;
using System.Collections.Generic;
using Metrolist.Plugins;

namespace MySearchPlugin
{
    public sealed class MySearchProvider : ISearchProviderPlugin
    {
        IPluginHost host;

        public int ApiVersion { get { return 1; } }
        public string Id { get { return "my-search-plugin"; } }
        public string Name { get { return "My Search Plugin"; } }
        public string Version { get { return "1.0.0"; } }
        public string Author { get { return "your-name"; } }
        public string Description { get { return "Example custom search source"; } }
        public string SearchTabLabel { get { return "Example"; } }
        public string SearchPlaceholder { get { return "Search Example..."; } }

        public IList<PluginSettingField> GetSettingsSchema()
        {
            return new List<PluginSettingField>
            {
                new PluginSettingField
                {
                    Key = "apiKey",
                    Label = "API Key",
                    Description = "Stored with Windows DPAPI encryption",
                    Kind = PluginSettingKind.Secret,
                    DefaultValue = ""
                }
            };
        }

        public void Initialize(IPluginHost pluginHost) { host = pluginHost; }
        public void Shutdown() { host = null; }
        public bool CanHandleUrl(string input) { return false; }

        public PluginSearchResult Search(string query)
        {
            PluginSearchResult res = new PluginSearchResult();
            PluginSearchSection sec = new PluginSearchSection { Title = "Tracks" };
            sec.Items.Add(new PluginSearchItem
            {
                Kind = PluginSearchItemKind.Track,
                Id = "1",
                Title = "Sample Track",
                Artist = "Sample Artist",
                DurationSeconds = 180
            });
            res.Sections.Add(sec);
            return res;
        }

        public PluginSearchResult ResolveUrl(string url) { return new PluginSearchResult(); }
        public List<PluginSearchItem> GetCollectionTracks(PluginSearchItem collection)
        {
            return new List<PluginSearchItem>();
        }
    }
}
```

For complete, working examples, see:
- [deezer-search/](deezer-search/) (`ISearchProviderPlugin` — zero-API-key Deezer search)
- [custom-font/](custom-font/) (`IThemePlugin` — live UI & lyrics font family / scale override)
- [custom-wallpaper/](custom-wallpaper/) (`IThemePlugin` — blurred/dimmed background wallpaper image)

## Creating a Theme / Font / Wallpaper Plugin

Implement `Metrolist.Plugins.IThemePlugin` (also extending `IMetrolistPlugin`) and return a `PluginThemeOverrides` object with any combination of:
- `FontFamily` (`string`): empty string for default `Segoe UI`; validated against installed Windows fonts with automatic fallback.
- `FontScale` (`float`): `0.85f` to `1.25f`.
- `BackgroundImagePath` (`string`): local image path rendered without locking the file on disk.
- `BackgroundOpacity` (`float`): `0.05f` to `0.85f`.
- `BackgroundBlur` (`int`): blur pass count (`0` to `6`).

Multiple active `IThemePlugin`s merge cleanly (so `custom-font` and `custom-wallpaper` work together at the same time).

`PluginSettingKind.Choice` (`Options = new string[] { ... }`) renders a native Material 3 picker, and `PluginSettingKind.File` (`FileFilter = "..."`) renders a native Choose / Change / Clear file picker row.

## Compiling Your Plugin

### Option 1: Built-in Windows `csc.exe` (no SDK required, C# 5)

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:library /platform:x64 /optimize+ ^
  /reference:"path\to\Metrolist.exe" ^
  /reference:System.Drawing.dll ^
  /reference:System.Web.Extensions.dll ^
  /reference:System.Core.dll ^
  /out:MySearchPlugin.dll ^
  MySearchPlugin.cs
```

When building inside this repository, run `cmd /c build.bat --plugins --nopause` (or choose `[7] Plugins` in the interactive menu) to compile plugins without rebuilding `Metrolist.exe`. To compile a single plugin independently, pass its folder name:

```bat
cmd /c build.bat --plugins deezer-search --nopause
```

### Option 2: `.NET SDK` / Visual Studio (`net472` or `net48`)

Target `net472` (or `net48`) and reference `Metrolist.exe` with `<Private>false</Private>` so you do not copy the host binary into your plugin folder:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Metrolist">
      <HintPath>path\to\Metrolist.exe</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

At runtime, Metrolist's `AssemblyResolve` hook redirects any `Metrolist*` reference to the running executable, so one compiled `.dll` works across `Metrolist.exe`, `Metrolist-Dev.exe`, and portable release filenames (`Metrolist-Desktop-v<version>-win-x64.exe`).

## `IPluginHost` Reference

- `HostApiVersion` (`int`): Currently `1`.
- `AppVersion` (`string`): Running Metrolist Desktop version string.
- `GetSetting(string key, string defaultValue)`: Reads per-plugin settings from `%APPDATA%\Metrolist\plugin-settings\<id>.txt` and automatically decrypts DPAPI-protected values.
- `SetSetting(string key, string value, bool isSecret)`: Saves per-plugin settings atomically. Pass `isSecret: true` (or use `PluginSettingKind.Secret` in your schema) to encrypt values with Windows DPAPI (`dpapi:v1:`).
- `HttpGet(string url, IDictionary<string, string> headers, out int statusCode)`: HTTPS-only GET request with 12s timeout and gzip/deflate decompression.
- `HttpPostForm(string url, string formBody, IDictionary<string, string> headers, out int statusCode)`: HTTPS-only form POST request with 12s timeout and gzip/deflate decompression.

## Security Notes

- Loaded `.dll` plugins run in-process with the same permissions as Metrolist Desktop. Only enable plugins from sources you trust.
- `Metrolist.exe` never compiles `.cs` scripts at runtime.
- Plugin HTTP helpers reject non-HTTPS URLs, and manifest validation rejects path-traversal `entryAssembly` paths.
