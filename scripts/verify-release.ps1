param(
    [switch]$DevOnly
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$prodPath = Join-Path $root "bin\Metrolist.exe"
$devPath = Join-Path $root "bin\Metrolist-Dev.exe"

Write-Output "=== Metrolist Desktop Release Verification ==="
if (!(Test-Path $devPath)) { throw "Missing DEV binary: $devPath" }
if (!$DevOnly -and !(Test-Path $prodPath)) { throw "Missing PROD binary: $prodPath" }

# 1. File sizes, SHA256, FileVersionInfo, and embedded app.manifest check
$targets = if ($DevOnly) { @($devPath) } else { @($prodPath, $devPath) }
foreach ($p in $targets) {
    $fi = Get-Item $p
    $sha = (Get-FileHash $p -Algorithm SHA256).Hash
    $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($p)
    if ($vi.CompanyName -ne "zerocritdamage") { throw "Unexpected CompanyName on $($fi.Name): $($vi.CompanyName)" }
    $raw = [System.IO.File]::ReadAllBytes($p)
    $ascii = [System.Text.Encoding]::ASCII.GetString($raw)
    if ($ascii.IndexOf("zerocritdamage.MetrolistDesktop", [System.StringComparison]::Ordinal) -lt 0 -or
        $ascii.IndexOf("asInvoker", [System.StringComparison]::Ordinal) -lt 0) {
        throw "Embedded app.manifest missing from $($fi.Name)"
    }
    Write-Output ("BIN[{0}]: Bytes={1} Company={2} Ver={3} Manifest=OK SHA256={4}" -f $fi.Name, $fi.Length, $vi.CompanyName, $vi.FileVersion, $sha)
}

# 2. Clean production binary type & string audit (PROD)
if (!$DevOnly) {
    $prodAsm = [System.Reflection.Assembly]::LoadFrom($prodPath)
    $biT = $prodAsm.GetType("BuildInfo", $true)
    $isDev = [bool]$biT.GetField("IsDev", [System.Reflection.BindingFlags]"Public,Static").GetValue($null)
    $subEnum = $prodAsm.GetType("AppWindow+SettingsSub", $true)
    $hasDebugSub = [Enum]::GetNames($subEnum) -contains "Debug"
    if ($isDev -or $hasDebugSub) { throw "PROD clean release BuildInfo/SettingsSub check failed!" }

    $prodTypes = $prodAsm.GetTypes() | ForEach-Object { $_.FullName }
    foreach ($pat in @("FpsHudControl", "ResourceMonitor", "M3ComponentGallery", "TokenLogin", "RadixIcon", "PureBlack", "SelfDestruct")) {
        $hits = @($prodTypes | Where-Object { $_ -match $pat })
        if ($hits.Count -gt 0) { throw "Forbidden type in PROD: $($hits -join ', ')" }
    }

    $rawBytes = [System.IO.File]::ReadAllBytes($prodPath)
    $asciiP = [System.Text.Encoding]::ASCII.GetString($rawBytes)
    $utf16P = [System.Text.Encoding]::Unicode.GetString($rawBytes)
    $forbiddenStrs = @(
        "FpsHudControl", "ResourceMonitorForm", "M3ComponentGalleryForm",
        "TokenLoginDialog", "RadixIcons", "Metrolist-Dev", "Metrolist_SingleInstance_Dev",
        "M3 Component Gallery", "Resource Monitor", "ShowPreview",
        "METROLIST_DEV", "BuildDebugSettingsItems", "OpenResourceMonitor", "OpenM3Gallery", "Toast Lab",
        "7zr.exe", "www.7-zip.org",
        "cmd.exe", "/c del", "MoveFileEx", "taskkill"
    )
    foreach ($pat in $forbiddenStrs) {
        if ($asciiP.IndexOf($pat, [System.StringComparison]::Ordinal) -ge 0 -or
            $utf16P.IndexOf($pat, [System.StringComparison]::Ordinal) -ge 0) {
            throw "Forbidden string in PROD: $pat"
        }
    }
    Write-Output "PROD_CLEAN_AUDIT=PASS (0 debug/retired/dropper types or strings)"
}

# 3. Source hygiene & CODEBASE_MAP.md parity
if (Test-Path (Join-Path $root "src\UI")) { throw "Retired src\UI directory still exists!" }
$srcFiles = Get-ChildItem -Path (Join-Path $root "src") -Recurse -File -Filter "*.cs"
$clipLeaks = 0
foreach ($f in $srcFiles) {
    $txt = [System.IO.File]::ReadAllText($f.FullName)
    foreach ($bad in @("RadixIcons", "TokenLogin", "PureBlack", "SelfDestruct", "7zr.exe", "www.7-zip.org")) {
        if ($txt.IndexOf($bad, [System.StringComparison]::Ordinal) -ge 0) { throw "Retired/forbidden pattern '$bad' in $($f.FullName)" }
    }
    foreach ($l in ($txt -split "`r?`n")) {
        if ($l -match '\bg\.Clip\b' -and $l -match '=' -and $l -notmatch 'using\s*\(') { $clipLeaks++ }
    }
}
if ($clipLeaks -gt 0) { throw "Found $clipLeaks un-disposed g.Clip assignments!" }

foreach ($md in @("AGENTS.md", "CODEBASE_MAP.md", "ROADMAP.md", "README.md")) {
    $mp = Join-Path $root $md
    if (Test-Path $mp) {
        $mt = [System.IO.File]::ReadAllText($mp)
        if ($mt -match '[\uD83C-\uDBFF][\uDC00-\uDFFF]') { throw "Surrogate emoji found in $md" }
    }
}

$mapPath = Join-Path $root "CODEBASE_MAP.md"
if (Test-Path $mapPath) {
    $indexed = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
    $missing = 0; $drift = 0
    foreach ($l in [System.IO.File]::ReadAllLines($mapPath)) {
        if ($l -match '^\- \*\*([^*]+\.cs)\*\* \((\d+)L\):') {
            $rel = $matches[1].Replace("/", "\")
            $indexed.Add($rel) | Out-Null
            $full = Join-Path $root $rel
            if (!(Test-Path $full)) { $missing++ }
            elseif ([System.IO.File]::ReadAllLines($full).Length -ne [int]$matches[2]) { $drift++ }
        }
    }
    $unindexed = 0
    foreach ($f in $srcFiles) {
        if (!$indexed.Contains($f.FullName.Substring($root.Length + 1))) { $unindexed++ }
    }
    if ($missing -gt 0 -or $unindexed -gt 0 -or $drift -gt 0) {
        throw "CODEBASE_MAP parity failed (missing=$missing, unindexed=$unindexed, drift=$drift)"
    }
    Write-Output ("SOURCE_AND_MAP=PASS (Files=" + $srcFiles.Count + ", Missing=0, Unindexed=0, Drift=0, ClipLeaks=0)")
}
else {
    Write-Output ("SOURCE_AND_MAP=PASS (Files=" + $srcFiles.Count + ", Map=Skipped, ClipLeaks=0)")
}

# 4. Headless Dark/Light M3 & Core View paint pass + 200-frame GDI/USER handle check
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$pinvoke = @"
using System;
using System.Runtime.InteropServices;
public static class VerifyGui {
  [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
  [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);
}
"@
Add-Type -TypeDefinition $pinvoke
$hProc = [VerifyGui]::GetCurrentProcess()
$devAsm = [System.Reflection.Assembly]::LoadFrom($devPath)
$themeT = $devAsm.GetType("Theme", $true)
$applyPalette = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
$nonPubInst = [System.Reflection.BindingFlags]"Instance,NonPublic"

$controls = @(
    "TrackList", "FloatingNavBarControl", "SelectionTopBarControl",
    "PlayerView", "QueueView", "SettingsView", "EqualizerSheetOverlay",
    "ListenTogetherView", "UndoSnackbarControl", "CustomTitleBar"
)
$passes = 0
foreach ($light in @($false, $true)) {
    $applyPalette.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
    foreach ($cn in $controls) {
        $t = $devAsm.GetType($cn, $true)
        $ctrl = [System.Activator]::CreateInstance($t, $true)
        $ctrl.CreateControl(); $ctrl.Size = New-Object System.Drawing.Size(420, 740)
        $bmp = New-Object System.Drawing.Bitmap(420, 740)
        $gr = [System.Drawing.Graphics]::FromImage($bmp)
        $pe = New-Object System.Windows.Forms.PaintEventArgs($gr, (New-Object System.Drawing.Rectangle(0, 0, 420, 740)))
        $t.GetMethod("OnPaint", $nonPubInst).Invoke($ctrl.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
        $pe.Dispose(); $gr.Dispose(); $bmp.Dispose(); $ctrl.Dispose()
        $passes++
    }
}

$qT = $devAsm.GetType("QueueView", $true)
$eqT = $devAsm.GetType("EqualizerSheetOverlay", $true)
$qOnPaint = $qT.GetMethod("OnPaint", $nonPubInst)
$eqOnPaint = $eqT.GetMethod("OnPaint", $nonPubInst)
$trackT = $devAsm.GetType("Track", $true)
$listT = ([System.Collections.Generic.List`1]).MakeGenericType([Type[]]@($trackT))
$tracks = [System.Activator]::CreateInstance($listT)
for ($i = 0; $i -lt 15; $i++) {
    $tr = [System.Activator]::CreateInstance($trackT)
    $tr.Title = "Track $i"; $tr.Artist = "Artist $i"; $tr.Src = "yt:vid_$i"; $tr.Dur = 180
    $tracks.Add($tr)
}
$q = [System.Activator]::CreateInstance($qT, $true); $q.CreateControl(); $q.Size = New-Object System.Drawing.Size(420, 740)
$qT.GetMethod("SetQueue").Invoke($q.PSObject.BaseObject, [object[]]@($tracks.PSObject.BaseObject, $tracks[0].PSObject.BaseObject, [int]0)) | Out-Null
$eq = [System.Activator]::CreateInstance($eqT, $true); $eq.CreateControl(); $eq.Size = New-Object System.Drawing.Size(420, 740)
$bmpH = New-Object System.Drawing.Bitmap(420, 740)
$grH = [System.Drawing.Graphics]::FromImage($bmpH)
$peH = New-Object System.Windows.Forms.PaintEventArgs($grH, (New-Object System.Drawing.Rectangle(0, 0, 420, 740)))
$qOnPaint.Invoke($q.PSObject.BaseObject, [object[]]@($peH.PSObject.BaseObject)) | Out-Null
$eqOnPaint.Invoke($eq.PSObject.BaseObject, [object[]]@($peH.PSObject.BaseObject)) | Out-Null
$g0 = [int64][VerifyGui]::GetGuiResources($hProc, 0); $u0 = [int64][VerifyGui]::GetGuiResources($hProc, 1)
for ($i = 0; $i -lt 200; $i++) {
    $qOnPaint.Invoke($q.PSObject.BaseObject, [object[]]@($peH.PSObject.BaseObject)) | Out-Null
    $eqOnPaint.Invoke($eq.PSObject.BaseObject, [object[]]@($peH.PSObject.BaseObject)) | Out-Null
}
$g1 = [int64][VerifyGui]::GetGuiResources($hProc, 0); $u1 = [int64][VerifyGui]::GetGuiResources($hProc, 1)
$peH.Dispose(); $grH.Dispose(); $bmpH.Dispose(); $q.Dispose(); $eq.Dispose()
if (($g1 - $g0) -gt 6 -or ($u1 - $u0) -gt 6) {
    throw "Handle growth exceeded threshold (GDI=$($g1 - $g0), USER=$($u1 - $u0))"
}
Write-Output ("HEADLESS_AND_HANDLES=PASS (PaintPasses=$passes, HandleDelta_200Frames GDI=$($g1 - $g0) USER=$($u1 - $u0))")
