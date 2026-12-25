param(
    [string]$BinaryPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($BinaryPath)) {
    $BinaryPath = Join-Path $root "bin\Metrolist.exe"
}
if (!(Test-Path $BinaryPath)) {
    throw "Missing binary for core logic tests: $BinaryPath"
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$asm = [System.Reflection.Assembly]::LoadFrom((Resolve-Path $BinaryPath).Path)

$pubNonPubStatic = [System.Reflection.BindingFlags]"Public,NonPublic,Static"
$pubNonPubInst = [System.Reflection.BindingFlags]"Public,NonPublic,Instance"

function Unwrap-Arg($val) {
    if ($null -eq $val) { return $null }
    if ($val -is [PSObject]) { return $val.PSObject.BaseObject }
    return $val
}

function Get-StaticMethod($typeName, $methodName, [int]$paramCount = -1) {
    $t = $asm.GetType($typeName, $true)
    $methods = @($t.GetMethods($pubNonPubStatic) | Where-Object { $_.Name -eq $methodName })
    if ($paramCount -ge 0) {
        $methods = @($methods | Where-Object { $_.GetParameters().Length -eq $paramCount })
    }
    if ($methods.Count -eq 0) {
        throw "Method not found: $typeName.$methodName (paramCount=$paramCount)"
    }
    if ($methods.Count -gt 1) {
        throw "Ambiguous method: $typeName.$methodName ($($methods.Count) overloads matched)"
    }
    return $methods[0]
}

function Invoke-Static($typeName, $methodName, [object[]]$argList = @(), [int]$paramCount = -1) {
    $m = Get-StaticMethod $typeName $methodName $paramCount
    $unwrapped = New-Object object[] $argList.Length
    for ($i = 0; $i -lt $argList.Length; $i++) {
        $unwrapped[$i] = Unwrap-Arg $argList[$i]
    }
    return $m.Invoke($null, $unwrapped)
}

function Assert-True([bool]$cond, [string]$msg) {
    if (!$cond) { throw "Assert-True failed: $msg" }
}

function Assert-False([bool]$cond, [string]$msg) {
    if ($cond) { throw "Assert-False failed: $msg" }
}

function Assert-Eq($actual, $expected, [string]$msg) {
    if ($actual -ne $expected) {
        throw "Assert-Eq failed ($msg): expected='$expected', actual='$actual'"
    }
}

function Assert-Near([double]$actual, [double]$expected, [double]$tol, [string]$msg) {
    if ([Math]::Abs($actual - $expected) -gt $tol) {
        throw "Assert-Near failed ($msg): expected=$expected +/- $tol, actual=$actual"
    }
}

function Assert-NotNull($val, [string]$msg) {
    if ($null -eq $val) { throw "Assert-NotNull failed: $msg" }
}

function Assert-Null($val, [string]$msg) {
    if ($null -ne $val) { throw "Assert-Null failed: $msg (got '$val')" }
}

$script:passed = 0
$script:failed = 0
$script:suites = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)

function Run-Test([string]$suite, [string]$name, [scriptblock]$body) {
    $script:suites.Add($suite) | Out-Null
    try {
        & $body
        $script:passed++
        Write-Output ("[PASS] {0} :: {1}" -f $suite, $name)
    }
    catch {
        $script:failed++
        Write-Output ("[FAIL] {0} :: {1} -> {2}" -f $suite, $name, $_.Exception.Message)
    }
}

Write-Output "=== Metrolist Desktop Core Logic Tests ==="
Write-Output ("Target: {0}" -f $BinaryPath)

# ----------------------------------------------------------------------------
# 1. Lyrics Parsing (LyricsService)
# ----------------------------------------------------------------------------
Run-Test "Lyrics" "ParseLrc basic synced lines and metadata" {
    $lrc = "[ti:Title]`n[ar:Artist]`n[00:12.34]First line`n[01:02.5]Second line"
    $res = Invoke-Static "LyricsService" "ParseLrc" @($lrc)
    Assert-NotNull $res "LyricsResult"
    Assert-True ([bool]$res.Synced) "Synced should be true"
    Assert-Eq $res.Lines.Count 2 "Line count"
    Assert-Near ([double]$res.Lines[0].T) 12.34 0.01 "Line 0 timestamp"
    Assert-Eq $res.Lines[0].Text "First line" "Line 0 text"
    Assert-Near ([double]$res.Lines[1].T) 62.5 0.01 "Line 1 timestamp"
    Assert-Eq $res.Lines[1].Text "Second line" "Line 1 text"
}

Run-Test "Lyrics" "ParseLrc enhanced word-synced ELRC" {
    $elrc = "[00:10.00]<00:10.00>Hello <00:10.50>world"
    $res = Invoke-Static "LyricsService" "ParseLrc" @($elrc)
    Assert-NotNull $res "LyricsResult"
    Assert-Eq $res.Lines.Count 1 "Line count"
    Assert-NotNull $res.Lines[0].Words "Words list"
    Assert-Eq $res.Lines[0].Words.Count 2 "Word count"
    Assert-Near ([double]$res.Lines[0].Words[0].StartT) 10.0 0.01 "Word 0 start"
    Assert-Near ([double]$res.Lines[0].Words[1].StartT) 10.5 0.01 "Word 1 start"
}

Run-Test "Lyrics" "StripElrcAndCleanSpaces removes artificial CJK space" {
    $chBurn = [char]0x71C3
    $chYa = [char]0x3084
    $raw = "$chBurn <00:11.70>$chYa"
    $cleaned = [string](Invoke-Static "LyricsService" "StripElrcAndCleanSpaces" @($raw))
    Assert-Eq $cleaned "$chBurn$chYa" "CJK ELRC space stripped"
}

Run-Test "Lyrics" "TtmlTime and TtmlToLrc round-trip via ParseLrc" {
    $t1 = [double](Invoke-Static "LyricsService" "TtmlTime" @("01:02.500"))
    $t2 = [double](Invoke-Static "LyricsService" "TtmlTime" @("15.25s"))
    $t3 = [double](Invoke-Static "LyricsService" "TtmlTime" @("1:02:03.5"))
    Assert-Near $t1 62.5 0.01 "01:02.500"
    Assert-Near $t2 15.25 0.01 "15.25s"
    Assert-Near $t3 3723.5 0.01 "1:02:03.5"

    $ttml = '<tt xmlns="http://www.w3.org/ns/ttml"><body><div><p begin="00:05.000" end="00:08.500"><span>Hello </span><span>world</span></p></div></body></tt>'
    $lrc = [string](Invoke-Static "LyricsService" "TtmlToLrc" @($ttml))
    Assert-False ([string]::IsNullOrWhiteSpace($lrc)) "TtmlToLrc output non-empty"
    $res = Invoke-Static "LyricsService" "ParseLrc" @($lrc)
    Assert-True ([bool]$res.Synced) "Converted TTML synced"
    Assert-Eq $res.Lines.Count 1 "Converted line count"
    Assert-Near ([double]$res.Lines[0].T) 5.0 0.05 "Converted line timestamp"
    Assert-True ($res.Lines[0].Text.Contains("Hello world")) "Converted text contains Hello world"
}

Run-Test "Lyrics" "ParseLrc treats all-zero timestamps as unsynced and HasRealSyncTimestamps matches" {
    $zeroLrc = "[00:00.00]Line one`n[00:00.00]Line two`n[00:00.00]Line three`n[00:00.00]Line four"
    $zeroRes = Invoke-Static "LyricsService" "ParseLrc" @($zeroLrc)
    Assert-NotNull $zeroRes "Zero LRC result"
    Assert-False ([bool]$zeroRes.Synced) "All-zero LRC must be unsynced"
    Assert-Eq $zeroRes.Lines.Count 4 "All-zero line count"
    Assert-Near ([double]$zeroRes.Lines[0].T) -1.0 0.001 "Line 0 T reset to -1"
    $hasSyncMethod = Get-StaticMethod "LyricsService" "HasRealSyncTimestamps" 1
    Assert-False ([bool]$hasSyncMethod.Invoke($null, [object[]]@((,($zeroRes.Lines))))) "HasRealSyncTimestamps false for zero LRC"

    $plainRes = Invoke-Static "LyricsService" "ParsePlain" @("First plain`nSecond plain")
    Assert-False ([bool]$plainRes.Synced) "Plain lyrics unsynced"
    Assert-False ([bool]$hasSyncMethod.Invoke($null, [object[]]@((,($plainRes.Lines))))) "HasRealSyncTimestamps false for plain lyrics"

    $okRes = Invoke-Static "LyricsService" "ParseLrc" @("[00:05.00]Start`n[00:09.50]Next")
    Assert-True ([bool]$okRes.Synced) "Normal synced LRC synced"
    Assert-True ([bool]$hasSyncMethod.Invoke($null, [object[]]@((,($okRes.Lines))))) "HasRealSyncTimestamps true for normal LRC"

    $oneRes = Invoke-Static "LyricsService" "ParseLrc" @("[00:05.00]Single timed line")
    Assert-True ([bool]$oneRes.Synced) "Single timed line T>0 synced"
    Assert-True ([bool]$hasSyncMethod.Invoke($null, [object[]]@((,($oneRes.Lines))))) "HasRealSyncTimestamps true for single T>0 line"
}

Run-Test "Lyrics" "IsJunkAutoCaptionRaw detects YouTube ASR caption tags" {
    $sMusicJa = [string]([char]0x97F3) + [char]0x697D
    $sKashi = [string]([char]0x6B4C) + [char]0x8A5E
    $junk1 = "[00:01.00][$sMusicJa]`n[00:05.00][Music]"
    $junk2 = "[00:01.00]$sKashi[$sMusicJa]"
    $clean = "[00:01.00]Hello from the other side`n[00:05.00]Singing in the rain"
    Assert-True ([bool](Invoke-Static "LyricsService" "IsJunkAutoCaptionRaw" @($junk1))) "Multi-line junk"
    Assert-True ([bool](Invoke-Static "LyricsService" "IsJunkAutoCaptionRaw" @($junk2))) "Inline junk"
    Assert-False ([bool](Invoke-Static "LyricsService" "IsJunkAutoCaptionRaw" @($clean))) "Clean lyrics"
}

# ----------------------------------------------------------------------------
# 2. Security & DPAPI (SecurityHelpers)
# ----------------------------------------------------------------------------
Run-Test "Security" "DPAPI string protect/unprotect round-trip and legacy passthrough" {
    $plain = "secret-" + [char]0x9375 + "-123"
    $enc = [string](Invoke-Static "SecurityHelpers" "ProtectString" @($plain))
    Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsProtected" @($enc))) "IsProtected true"
    Assert-False ($enc -eq $plain) "Encrypted differs from plain"
    $enc2 = [string](Invoke-Static "SecurityHelpers" "ProtectString" @($enc))
    Assert-Eq $enc2 $enc "Double-protect idempotent"
    $dec = [string](Invoke-Static "SecurityHelpers" "UnprotectString" @($enc))
    Assert-Eq $dec $plain "UTF-8 round-trip"
    Assert-Eq ([string](Invoke-Static "SecurityHelpers" "UnprotectString" @("legacy_plain"))) "legacy_plain" "Legacy plaintext passthrough"
    Assert-Eq ([string](Invoke-Static "SecurityHelpers" "UnprotectString" @("dpapi:v1:!!!bad!!!"))) "" "Corrupt payload returns empty"
}

Run-Test "Security" "DPAPI protected file round-trip" {
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("metrolist_test_" + [Guid]::NewGuid().ToString("N") + ".txt")
    try {
        $payload = "cookie=abc;" + [char]0x9375
        Invoke-Static "SecurityHelpers" "WriteProtectedTextFile" @($tmp, $payload) | Out-Null
        Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsFileProtected" @($tmp))) "IsFileProtected true"
        $read = [string](Invoke-Static "SecurityHelpers" "ReadProtectedTextFile" @($tmp))
        Assert-Eq $read $payload "Protected file round-trip"
    }
    finally {
        if (Test-Path $tmp) { Remove-Item -Force $tmp -ErrorAction SilentlyContinue }
    }
}

Run-Test "Security" "IsSafeHttpsUrl host pinning" {
    $mSafe = Get-StaticMethod "SecurityHelpers" "IsSafeHttpsUrl" 2
    [string[]]$bothHosts = @("github.com", "githubusercontent.com")
    [string[]]$ghOnly = @("github.com")
    Assert-True ([bool]$mSafe.Invoke($null, [object[]]@("https://github.com/zerocritdamage/metrolist-desktop", $bothHosts))) "github.com allowed"
    Assert-True ([bool]$mSafe.Invoke($null, [object[]]@("https://objects.githubusercontent.com/a/b", $bothHosts))) "githubusercontent allowed"
    Assert-False ([bool]$mSafe.Invoke($null, [object[]]@("http://github.com/x", $ghOnly))) "http rejected"
    Assert-False ([bool]$mSafe.Invoke($null, [object[]]@("file:///C:/a", $ghOnly))) "file rejected"
    Assert-False ([bool]$mSafe.Invoke($null, [object[]]@("https://user:pw@github.com/x", $ghOnly))) "userinfo rejected"
    Assert-False ([bool]$mSafe.Invoke($null, [object[]]@("https://evilgithub.com/x", $ghOnly))) "suffix spoof rejected"
    Assert-False ([bool]$mSafe.Invoke($null, [object[]]@("https://github.com.evil.com/x", $ghOnly))) "subdomain spoof rejected"
}

Run-Test "Security" "IsSafeLoopbackWsUrl strict loopback and port guard" {
    Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsSafeLoopbackWsUrl" @("ws://127.0.0.1:9222/devtools/browser/1", [int]9222))) "Valid loopback ws"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeLoopbackWsUrl" @("ws://127.0.0.1:9223/devtools/browser/1", [int]9222))) "Wrong port rejected"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeLoopbackWsUrl" @("ws://localhost:9222/x", [int]9222))) "localhost rejected"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeLoopbackWsUrl" @("wss://127.0.0.1:9222/x", [int]9222))) "wss rejected"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeLoopbackWsUrl" @("ws://192.168.1.5:9222/x", [int]9222))) "LAN IP rejected"
}

Run-Test "Security" "IsSafeVideoId validation" {
    Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("dQw4w9WgXcQ"))) "Standard ID"
    Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("a_B-09"))) "Allowed chars"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @(""))) "Empty"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("bad id"))) "Space"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("../etc"))) "Path traversal"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("a&b"))) "Query char"
    Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsSafeVideoId" @("a" * 33))) "Too long"
}

Run-Test "Security" "IsValidPeFile checks MZ/PE signature" {
    Assert-True ([bool](Invoke-Static "SecurityHelpers" "IsValidPeFile" @($BinaryPath, [int64]65536))) "Valid EXE passes"
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("metrolist_fake_" + [Guid]::NewGuid().ToString("N") + ".exe")
    try {
        [System.IO.File]::WriteAllText($tmp, ("not a pe file " * 20))
        Assert-False ([bool](Invoke-Static "SecurityHelpers" "IsValidPeFile" @($tmp, [int64]64))) "Plain text rejected"
    }
    finally {
        if (Test-Path $tmp) { Remove-Item -Force $tmp -ErrorAction SilentlyContinue }
    }
}

Run-Test "Security" "MpvDownloader.TryExtractFromZip extracts valid PE dll and rejects non-PE" {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("metrolist_mpvzip_" + [Guid]::NewGuid().ToString("N"))
    try {
        New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
        $goodZip = Join-Path $tmpRoot "good.zip"
        $badZip = Join-Path $tmpRoot "bad.zip"
        $extDir = Join-Path $tmpRoot "ext"

        $peBytes = New-Object byte[] 1100000
        $peBytes[0] = 0x4D; $peBytes[1] = 0x5A
        $peBytes[0x3C] = 0x80
        $peBytes[0x80] = 0x50; $peBytes[0x81] = 0x45; $peBytes[0x82] = 0x00; $peBytes[0x83] = 0x00
        $goodStage = Join-Path $tmpRoot "gstage"
        New-Item -ItemType Directory -Path $goodStage -Force | Out-Null
        [System.IO.File]::WriteAllBytes((Join-Path $goodStage "libmpv-2.dll"), $peBytes)
        [System.IO.Compression.ZipFile]::CreateFromDirectory($goodStage, $goodZip)

        $badStage = Join-Path $tmpRoot "bstage"
        New-Item -ItemType Directory -Path $badStage -Force | Out-Null
        [System.IO.File]::WriteAllBytes((Join-Path $badStage "mpv-2.dll"), (New-Object byte[] 1100000))
        [System.IO.Compression.ZipFile]::CreateFromDirectory($badStage, $badZip)

        $mZip = Get-StaticMethod "MpvDownloader" "TryExtractFromZip" 4
        $goodArgs = [object[]]@([string]$goodZip, [string]$extDir, "", "")
        $goodOk = [bool]$mZip.Invoke($null, $goodArgs)
        Assert-True $goodOk "Valid PE zip extracted"
        Assert-True (Test-Path ([string]$goodArgs[2])) "Extracted mpv-2.dll exists"

        $badArgs = [object[]]@([string]$badZip, [string](Join-Path $tmpRoot "ext2"), "", "")
        $badOk = [bool]$mZip.Invoke($null, $badArgs)
        Assert-False $badOk "Non-PE zip rejected"
    }
    finally {
        if (Test-Path $tmpRoot) { Remove-Item -Recurse -Force $tmpRoot -ErrorAction SilentlyContinue }
    }
}

Run-Test "Security" "StripSensitiveSettingsLines strips secrets and preserves preferences" {
    [string[]]$lines = @(
        "volume=80",
        "aiApiKey=dpapi:v1:abc",
        "lastFmApiKey=key1",
        "lastFmSecret=sec1",
        "lastFmSession=sess1",
        "winBounds=10,10,347,704"
    )
    $mStrip = Get-StaticMethod "SecurityHelpers" "StripSensitiveSettingsLines" 1
    $stripArgs = [System.Array]::CreateInstance([object], 1)
    $stripArgs.SetValue($lines, 0)
    $kept = [string[]]$mStrip.Invoke($null, $stripArgs)
    Assert-Eq $kept.Length 2 "Only non-sensitive lines kept"
    Assert-Eq $kept[0] "volume=80" "volume preserved"
    Assert-Eq $kept[1] "winBounds=10,10,347,704" "winBounds preserved"
}

Run-Test "Security" "RedactSecrets removes tokens, cookies, API keys, and query secrets" {
    $raw = "Authorization: Bearer tok123`nSAPISID=abc999;`nsk-or-v1-1234567890abcdef`nhttps://x.test/p?api_key=xyz&ok=1"
    $red = [string](Invoke-Static "SecurityHelpers" "RedactSecrets" @($raw))
    Assert-False ($red.Contains("tok123")) "Bearer token redacted"
    Assert-False ($red.Contains("abc999")) "SAPISID redacted"
    Assert-False ($red.Contains("1234567890abcdef")) "API key redacted"
    Assert-False ($red.Contains("=xyz")) "Query secret redacted"
}

# ----------------------------------------------------------------------------
# 3. Deep-Links & Timestamps (AppWindow)
# ----------------------------------------------------------------------------
Run-Test "DeepLinks" "ParseYouTubeTimestampSec formats and bounds" {
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @("90"))) 90 "Plain seconds"
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @("1m30s"))) 90 "1m30s"
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @("1h2m3s"))) 3723 "1h2m3s"
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @(""))) 0 "Empty"
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @("999999"))) 86400 "Clamped max"
    Assert-Eq ([int](Invoke-Static "AppWindow" "ParseYouTubeTimestampSec" @("notatime"))) 0 "Invalid"
}

Run-Test "DeepLinks" "TryParseDeepLink accepts valid metrolist/HTTPS links and rejects unsafe ones" {
    $m = Get-StaticMethod "AppWindow" "TryParseDeepLink" 4
    $cases = @(
        @{ Url = "metrolist://watch/dQw4w9WgXcQ?t=45"; Ok = $true; Kind = "track"; Id = "dQw4w9WgXcQ"; Sec = 45 },
        @{ Url = "metrolist://playlist/PL1234567890"; Ok = $true; Kind = "playlist"; Id = "PL1234567890"; Sec = 0 },
        @{ Url = "metrolist://artist/UC1234567890"; Ok = $true; Kind = "artist"; Id = "UC1234567890"; Sec = 0 },
        @{ Url = "https://music.youtube.com/watch?v=dQw4w9WgXcQ&t=2m10s"; Ok = $true; Kind = "track"; Id = "dQw4w9WgXcQ"; Sec = 130 },
        @{ Url = "https://youtu.be/dQw4w9WgXcQ?t=15"; Ok = $true; Kind = "track"; Id = "dQw4w9WgXcQ"; Sec = 15 },
        @{ Url = "https://music.youtube.com/playlist?list=PLabcdef123456"; Ok = $true; Kind = "playlist"; Id = "PLabcdef123456"; Sec = 0 },
        @{ Url = "http://youtube.com/watch?v=dQw4w9WgXcQ"; Ok = $false; Kind = ""; Id = ""; Sec = 0 },
        @{ Url = "https://evil.example/watch?v=dQw4w9WgXcQ"; Ok = $false; Kind = ""; Id = ""; Sec = 0 },
        @{ Url = "metrolist://watch/bad!id"; Ok = $false; Kind = ""; Id = ""; Sec = 0 }
    )
    foreach ($c in $cases) {
        $argsArr = [object[]]@($c.Url, "", "", [int]0)
        $ok = [bool]$m.Invoke($null, $argsArr)
        Assert-Eq $ok $c.Ok ("Ok for " + $c.Url)
        if ($c.Ok) {
            Assert-Eq ([string]$argsArr[1]) $c.Kind ("Kind for " + $c.Url)
            Assert-Eq ([string]$argsArr[2]) $c.Id ("TargetId for " + $c.Url)
            Assert-Eq ([int]$argsArr[3]) $c.Sec ("StartSec for " + $c.Url)
        }
    }
}

# ----------------------------------------------------------------------------
# 4. Session Serialization (AppWindow)
# ----------------------------------------------------------------------------
Run-Test "Session" "FormatSessionHeader and TryParseSessionHeader round-trip with seed" {
    $hdr = [string](Invoke-Static "AppWindow" "FormatSessionHeader" @([int]3, [double]123.456, $true, [int]2, [int]-14502011) 5)
    $mParse = Get-StaticMethod "AppWindow" "TryParseSessionHeader" 6
    $argsArr = [object[]]@($hdr, [int]0, [double]0.0, $false, [int]0, [int]0)
    $ok = [bool]$mParse.Invoke($null, $argsArr)
    Assert-True $ok "Parse succeeded"
    Assert-Eq ([int]$argsArr[1]) 3 "qIdx"
    Assert-Near ([double]$argsArr[2]) 123.456 0.001 "posSec"
    Assert-Eq ([bool]$argsArr[3]) $true "shuf"
    Assert-Eq ([int]$argsArr[4]) 2 "rep"
    Assert-Eq ([int]$argsArr[5]) -14502011 "seedArgb"
}

Run-Test "Session" "TryParseSessionHeader legacy 5-field header and clamping" {
    $mParse = Get-StaticMethod "AppWindow" "TryParseSessionHeader" 6
    $argsLeg = [object[]]@("v1`t1`t42.5`t0`t1", [int]0, [double]0.0, $false, [int]0, [int]0)
    Assert-True ([bool]$mParse.Invoke($null, $argsLeg)) "Legacy header ok"
    Assert-Eq ([int]$argsLeg[1]) 1 "Legacy qIdx"
    Assert-Near ([double]$argsLeg[2]) 42.5 0.001 "Legacy posSec"
    Assert-Eq ([bool]$argsLeg[3]) $false "Legacy shuf"
    Assert-Eq ([int]$argsLeg[4]) 1 "Legacy rep"
    Assert-Eq ([int]$argsLeg[5]) 0 "Legacy seedArgb=0"

    $argsBad = [object[]]@("v2`t0`t0`t0`t0", [int]0, [double]0.0, $false, [int]0, [int]0)
    Assert-False ([bool]$mParse.Invoke($null, $argsBad)) "v2 header rejected"

    $argsClamp = [object[]]@("v1`t-5`t-9.0`t0`t9", [int]0, [double]0.0, $false, [int]0, [int]0)
    Assert-True ([bool]$mParse.Invoke($null, $argsClamp)) "Clamp header ok"
    Assert-Eq ([int]$argsClamp[1]) 0 "qIdx clamped to 0"
    Assert-Near ([double]$argsClamp[2]) 0.0 0.001 "posSec clamped to 0"
    Assert-Eq ([int]$argsClamp[4]) 2 "rep clamped to 2"
}

# ----------------------------------------------------------------------------
# 5. Updater Version & Checksums (UpdatesDialog)
# ----------------------------------------------------------------------------
Run-Test "Updater" "CompareVersionStrings semver ordering" {
    Assert-Eq ([int](Invoke-Static "UpdatesDialog" "CompareVersionStrings" @("2.0.0", "v2.0.0"))) 0 "Equal"
    Assert-True ([int](Invoke-Static "UpdatesDialog" "CompareVersionStrings" @("2.0.0", "v2.1.0")) -lt 0) "Older < Newer"
    Assert-True ([int](Invoke-Static "UpdatesDialog" "CompareVersionStrings" @("2.0.0", "v1.9.9")) -gt 0) "Newer > Older"
    Assert-True ([int](Invoke-Static "UpdatesDialog" "CompareVersionStrings" @("2.0.0", "v2.0.1-beta.1")) -lt 0) "2.0.0 < 2.0.1-beta.1"
}

Run-Test "Updater" "ParseExpectedSha256 and ComputeFileSha256Hex" {
    $hashA = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF"
    $hashB = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210"
    $sums = "$hashA  Metrolist.exe`n$hashB *Metrolist-Desktop-v2.0.0-win-x64.zip`nBADHASH  broken.exe"
    $parsedA = [string](Invoke-Static "UpdatesDialog" "ParseExpectedSha256" @($sums, "metrolist.exe"))
    $parsedB = [string](Invoke-Static "UpdatesDialog" "ParseExpectedSha256" @($sums, "Metrolist-Desktop-v2.0.0-win-x64.zip"))
    $parsedMiss = [string](Invoke-Static "UpdatesDialog" "ParseExpectedSha256" @($sums, "missing.exe"))
    $parsedBad = [string](Invoke-Static "UpdatesDialog" "ParseExpectedSha256" @($sums, "broken.exe"))
    Assert-Eq $parsedA.ToUpperInvariant() $hashA "Two-space format case-insensitive"
    Assert-Eq $parsedB.ToUpperInvariant() $hashB.ToUpperInvariant() "Star format"
    Assert-True ([string]::IsNullOrEmpty($parsedMiss)) "Missing file empty"
    Assert-True ([string]::IsNullOrEmpty($parsedBad)) "Malformed hash empty"

    $actual = [string](Invoke-Static "UpdatesDialog" "ComputeFileSha256Hex" @($BinaryPath))
    $expected = (Get-FileHash $BinaryPath -Algorithm SHA256).Hash
    Assert-Eq $actual.ToUpperInvariant() $expected.ToUpperInvariant() "ComputeFileSha256Hex matches Get-FileHash"
}

Run-Test "Updater" "Format helpers and changelog Markdown parser" {
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "StripLeadingV" @("v2.1.0"))) "2.1.0" "StripLeadingV lowercase"
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "StripLeadingV" @("V14.2.0"))) "14.2.0" "StripLeadingV uppercase"
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "FormatByteSize" @([int64]18454937))) "17.6 MB" "FormatByteSize MB"
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "FormatByteSize" @([int64]2048))) "2 KB" "FormatByteSize KB"
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "FormatByteSize" @([int64]0))) ([string][char]0x2014) "FormatByteSize zero dash"
    Assert-Eq ([string](Invoke-Static "UpdatesDialog" "FormatCheckTime" @([DateTime]::MinValue))) "Never" "FormatCheckTime Never"

    $md = "# Big update`nIntro line.`n## Highlights`n- Built by @zerocritdamage`n- See https://github.com/zerocritdamage/metrolist-desktop/releases."
    $blocks = Invoke-Static "AppUpdateOverlay" "ParseChangelogMarkdown" @($md)
    Assert-Eq $blocks.Count 5 "5 parsed changelog blocks"
    Assert-Eq ([int]$blocks[0].Kind) 1 "Block 0 H1"
    Assert-Eq ([int]$blocks[1].Kind) 0 "Block 1 Paragraph"
    Assert-Eq ([int]$blocks[2].Kind) 2 "Block 2 H2"
    Assert-Eq ([int]$blocks[3].Kind) 3 "Block 3 Bullet"
    Assert-Eq $blocks[3].Links.Count 1 "@mention link extracted"
    Assert-Eq ([string]$blocks[3].Links[0].Url) "https://github.com/zerocritdamage" "@mention resolves to GitHub profile"
    Assert-Eq $blocks[4].Links.Count 1 "HTTPS link extracted"
    Assert-Eq ([string]$blocks[4].Links[0].Url) "https://github.com/zerocritdamage/metrolist-desktop/releases" "Trailing period stripped from URL"
}

Run-Test "Updater" "AppUpdateOverlay and UpdateAvailableOverlay paint cleanly in Dark and Light modes" {
    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $ovT = $asm.GetType("AppUpdateOverlay", $true)
    $stEnumT = $asm.GetType("AppUpdateOverlay+UpdateScreenState", $true)
    $infoT = $asm.GetType("AppUpdateReleaseInfo", $true)
    $modalT = $asm.GetType("UpdateAvailableOverlay", $true)

    $info = [Activator]::CreateInstance($infoT)
    $info.Tag = "v2.1.0"
    $info.VersionDisplay = "2.1.0"
    $info.PublishedDate = "2026-12-22"
    $info.AssetSizeBytes = [int64]18454937
    $info.AssetUrl = "https://github.com/zerocritdamage/metrolist-desktop/releases/download/v2.1.0/Metrolist.exe"
    $info.IsUpdateAvailable = $true
    $info.CheckedAtUtc = [DateTime]::UtcNow
    $info.Body = "# Desktop polish`n## Highlights`n- Wavy progress bar (@zerocritdamage)"

    $ov = [Activator]::CreateInstance($ovT)
    $ov.Size = New-Object System.Drawing.Size(360, 720)
    $ovT.GetField("openAnim", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, [single]1.0)
    $ovT.GetMethod("ApplyReleaseInfo", $pubNonPubInst).Invoke($ov.PSObject.BaseObject, [object[]]@($info.PSObject.BaseObject)) | Out-Null

    $modal = [Activator]::CreateInstance($modalT)
    $modal.Size = New-Object System.Drawing.Size(360, 720)
    $modalT.GetField("releaseInfo", $pubNonPubInst).SetValue($modal.PSObject.BaseObject, $info.PSObject.BaseObject)
    $modalT.GetField("titleText", $pubNonPubInst).SetValue($modal.PSObject.BaseObject, "Metrolist 2.1.0 is available")
    $modalT.GetField("whatsNewText", $pubNonPubInst).SetValue($modal.PSObject.BaseObject, "Highlights: wavy progress bar")
    $modalT.GetField("sheetAnim", $pubNonPubInst).SetValue($modal.PSObject.BaseObject, [single]1.0)

    $bmp = New-Object System.Drawing.Bitmap(360, 720, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $pe = New-Object System.Windows.Forms.PaintEventArgs($gr, (New-Object System.Drawing.Rectangle(0, 0, 360, 720)))
    $ovPaint = $ovT.GetMethod("OnPaint", $pubNonPubInst)
    $mPaint = $modalT.GetMethod("OnPaint", $pubNonPubInst)

    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        foreach ($stName in @("UpToDate", "Available", "Downloading", "Installing", "Checking", "Error")) {
            $stVal = [Enum]::Parse($stEnumT, $stName)
            $ovT.GetField("state", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, $stVal)
            $ovT.GetField("downloadProgress", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, [single]0.55)
            $ovT.GetField("waveElapsedSec", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, [double]0.8)
            $ovT.GetField("statusCaption", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, "Downloading and installing the update")
            $ovPaint.Invoke($ov.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
        }
        $mPaint.Invoke($modal.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
    }
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $pe.Dispose(); $gr.Dispose(); $bmp.Dispose()
    $ov.Dispose(); $modal.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "Updater" "Pending WhatsNew format/parse round-trip and WhatsNewSheetOverlay paint" {
    $raw = [string](Invoke-Static "UpdatesDialog" "FormatPendingWhatsNew" @("v2.1.0", "# Title`n- Bullet (@zerocritdamage)"))
    $mParse = Get-StaticMethod "UpdatesDialog" "ParsePendingWhatsNew" 3
    $argsArr = [object[]]@($raw, "", "")
    $ok = [bool]$mParse.Invoke($null, $argsArr)
    Assert-True $ok "ParsePendingWhatsNew ok"
    Assert-Eq ([string]$argsArr[1]) "2.1.0" "Version stripped"
    Assert-True (([string]$argsArr[2]).Contains("@zerocritdamage")) "Body preserved"

    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $wnT = $asm.GetType("WhatsNewSheetOverlay", $true)
    $wn = [Activator]::CreateInstance($wnT)
    $wn.Size = New-Object System.Drawing.Size(360, 720)
    $wnT.GetField("versionDisplay", $pubNonPubInst).SetValue($wn.PSObject.BaseObject, "2.1.0")
    $mBlocks = Get-StaticMethod "AppUpdateOverlay" "ParseChangelogMarkdown" 1
    $blocks = $mBlocks.Invoke($null, [object[]]@("# Big update`nIntro.`n## Highlights`n- Built by @zerocritdamage`n- https://github.com/zerocritdamage/metrolist-desktop"))
    $wnT.GetField("blocks", $pubNonPubInst).SetValue($wn.PSObject.BaseObject, $blocks)
    $wnT.GetField("sheetAnim", $pubNonPubInst).SetValue($wn.PSObject.BaseObject, [single]1.0)

    $bmp = New-Object System.Drawing.Bitmap(360, 720, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $pe = New-Object System.Windows.Forms.PaintEventArgs($gr, (New-Object System.Drawing.Rectangle(0, 0, 360, 720)))
    $wnPaint = $wnT.GetMethod("OnPaint", $pubNonPubInst)
    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        $wnPaint.Invoke($wn.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
    }
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $pe.Dispose(); $gr.Dispose(); $bmp.Dispose()
    $wn.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "UI" "AccountDialogOverlay guest and logout confirm paint cleanly" {
    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $accT = $asm.GetType("AccountDialogOverlay", $true)
    $acc = [Activator]::CreateInstance($accT)
    $acc.Size = New-Object System.Drawing.Size(360, 720)
    $accT.GetField("sheetAnim", $pubNonPubInst).SetValue($acc.PSObject.BaseObject, [single]1.0)
    $bmp = New-Object System.Drawing.Bitmap(360, 720, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $pe = New-Object System.Windows.Forms.PaintEventArgs($gr, (New-Object System.Drawing.Rectangle(0, 0, 360, 720)))
    $onPaint = $accT.GetMethod("OnPaint", $pubNonPubInst)
    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        $accT.GetField("confirmLogout", $pubNonPubInst).SetValue($acc.PSObject.BaseObject, $false)
        $accT.GetField("confirmAnim", $pubNonPubInst).SetValue($acc.PSObject.BaseObject, [single]0.0)
        $onPaint.Invoke($acc.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
        $accT.GetField("confirmLogout", $pubNonPubInst).SetValue($acc.PSObject.BaseObject, $true)
        $accT.GetField("confirmAnim", $pubNonPubInst).SetValue($acc.PSObject.BaseObject, [single]1.0)
        $onPaint.Invoke($acc.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
    }
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $pe.Dispose(); $gr.Dispose(); $bmp.Dispose()
    $acc.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "UI" "UninstallConfirmOverlay and MpvInstallOverlay paint cleanly in Dark and Light modes" {
    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $unT = $asm.GetType("UninstallConfirmOverlay", $true)
    $un = [Activator]::CreateInstance($unT)
    $un.Size = New-Object System.Drawing.Size(360, 720)
    $unT.GetField("profileDir", $pubNonPubInst).SetValue($un.PSObject.BaseObject, "C:\Users\Test\AppData\Roaming\Metrolist")
    $unT.GetField("exeName", $pubNonPubInst).SetValue($un.PSObject.BaseObject, "Metrolist.exe")
    $unT.GetField("sheetAnim", $pubNonPubInst).SetValue($un.PSObject.BaseObject, [single]1.0)

    $mpvT = $asm.GetType("MpvInstallOverlay", $true)
    $mpvStT = $asm.GetType("MpvInstallOverlay+InstallState", $true)
    $mpv = [Activator]::CreateInstance($mpvT)
    $mpv.Size = New-Object System.Drawing.Size(360, 720)
    $mpvT.GetField("sheetAnim", $pubNonPubInst).SetValue($mpv.PSObject.BaseObject, [single]1.0)

    $bmp = New-Object System.Drawing.Bitmap(360, 720, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $pe = New-Object System.Windows.Forms.PaintEventArgs($gr, (New-Object System.Drawing.Rectangle(0, 0, 360, 720)))
    $unPaint = $unT.GetMethod("OnPaint", $pubNonPubInst)
    $mpvPaint = $mpvT.GetMethod("OnPaint", $pubNonPubInst)

    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        $unPaint.Invoke($un.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
        foreach ($sn in @("Prompt", "Downloading", "Success", "Error")) {
            $sv = [Enum]::Parse($mpvStT, $sn)
            $mpvT.GetField("state", $pubNonPubInst).SetValue($mpv.PSObject.BaseObject, $sv)
            $mpvT.GetField("statusText", $pubNonPubInst).SetValue($mpv.PSObject.BaseObject, "Checking latest mpv release...")
            $mpvT.GetField("errorText", $pubNonPubInst).SetValue($mpv.PSObject.BaseObject, "Network error")
            $mpvT.GetField("progressFrac", $pubNonPubInst).SetValue($mpv.PSObject.BaseObject, [single]0.52)
            $mpvPaint.Invoke($mpv.PSObject.BaseObject, [object[]]@($pe.PSObject.BaseObject)) | Out-Null
        }
    }
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $pe.Dispose(); $gr.Dispose(); $bmp.Dispose()
    $un.Dispose(); $mpv.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "UI" "StatisticsDateRangeOverlay period presets and Dark/Light paint" {
    $dtT = $asm.GetType("StatisticsDateRangeOverlay", $true)
    $mCalc = Get-StaticMethod "StatisticsDateRangeOverlay" "ComputeCalendarPeriodRange" 4
    $anchor = New-Object System.DateTime(2026, 12, 23) # Wednesday

    $a1 = [object[]]@([int]1, $anchor, [DateTime]::MinValue, [DateTime]::MinValue)
    $mCalc.Invoke($null, $a1) | Out-Null
    Assert-Eq ([DateTime]$a1[2]) (New-Object System.DateTime(2026, 12, 21)) "Mon-Sun start"
    Assert-Eq ([DateTime]$a1[3]) (New-Object System.DateTime(2026, 12, 27)) "Mon-Sun end"

    $a2 = [object[]]@([int]2, $anchor, [DateTime]::MinValue, [DateTime]::MinValue)
    $mCalc.Invoke($null, $a2) | Out-Null
    Assert-Eq ([DateTime]$a2[2]) (New-Object System.DateTime(2026, 12, 18)) "Fri-Thu start"
    Assert-Eq ([DateTime]$a2[3]) (New-Object System.DateTime(2026, 12, 24)) "Fri-Thu end"

    $a3 = [object[]]@([int]3, $anchor, [DateTime]::MinValue, [DateTime]::MinValue)
    $mCalc.Invoke($null, $a3) | Out-Null
    Assert-Eq ([DateTime]$a3[2]) (New-Object System.DateTime(2026, 12, 1)) "Month start"
    Assert-Eq ([DateTime]$a3[3]) (New-Object System.DateTime(2026, 12, 31)) "Month end"

    $a4 = [object[]]@([int]4, $anchor, [DateTime]::MinValue, [DateTime]::MinValue)
    $mCalc.Invoke($null, $a4) | Out-Null
    Assert-Eq ([DateTime]$a4[2]) (New-Object System.DateTime(2026, 1, 1)) "Year start"
    Assert-Eq ([DateTime]$a4[3]) (New-Object System.DateTime(2026, 12, 31)) "Year end"

    $pubNonPubInst = [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::Public -bor [System.Reflection.BindingFlags]::NonPublic
    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $ov = [Activator]::CreateInstance($dtT)
    $ov.Size = New-Object System.Drawing.Size(420, 740)
    $dtT.GetField("sheetAnim", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, [single]1.0)
    $paintM = $dtT.GetMethod("PaintModalContent", $pubNonPubInst)
    $computeM = $dtT.GetMethod("ComputeLayout", $pubNonPubInst)
    $bmp = New-Object System.Drawing.Bitmap(420, 740, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        $computeM.Invoke($ov.PSObject.BaseObject, [object[]]@([int]0)) | Out-Null
        $paintM.Invoke($ov.PSObject.BaseObject, [object[]]@($gr)) | Out-Null
    }
    $dtT.GetField("editMode", $pubNonPubInst).SetValue($ov.PSObject.BaseObject, $true)
    $computeM.Invoke($ov.PSObject.BaseObject, [object[]]@([int]0)) | Out-Null
    $paintM.Invoke($ov.PSObject.BaseObject, [object[]]@($gr)) | Out-Null
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $gr.Dispose(); $bmp.Dispose(); $ov.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "UI" "WrappedCopyBuilder and WrappedCardRenderer render all 11 slides across 4 themes" {
    $entryT = $asm.GetType("StatsShareEntry", $true)
    $listT = [System.Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($entryT)
    $tracks = [Activator]::CreateInstance($listT)
    $t1 = [Activator]::CreateInstance($entryT)
    $t1.Title = "GO ON DOLL"; $t1.Artist = "9Lana"; $t1.Plays = 155; $t1.Seconds = [long]31057; $t1.IsCircle = $false
    $t2 = [Activator]::CreateInstance($entryT)
    $t2.Title = "The Abyss"; $t2.Artist = "natori"; $t2.Plays = 27; $t2.Seconds = [long]2430; $t2.IsCircle = $false
    $tracks.Add($t1); $tracks.Add($t2)

    $artists = [Activator]::CreateInstance($listT)
    $a1 = [Activator]::CreateInstance($entryT)
    $a1.Title = "9Lana"; $a1.Artist = "9Lana"; $a1.Plays = 173; $a1.Seconds = [long]34427; $a1.IsCircle = $true
    $a2 = [Activator]::CreateInstance($entryT)
    $a2.Title = "natori"; $a2.Artist = "natori"; $a2.Plays = 58; $a2.Seconds = [long]8170; $a2.IsCircle = $true
    $artists.Add($a1); $artists.Add($a2)

    $daily = [System.Array]::CreateInstance([int], 10)
    $daily.SetValue(3, 2); $daily.SetValue(5, 3); $daily.SetValue(2, 4); $daily.SetValue(4, 5); $daily.SetValue(1, 8)
    $hourly = [System.Array]::CreateInstance([int], 24)
    $hourly.SetValue(18, 23); $hourly.SetValue(7, 14)

    $buildM = Get-StaticMethod "WrappedCopyBuilder" "Build" 10
    $buildArgs = [System.Array]::CreateInstance([object], 10)
    $buildArgs.SetValue("All time", 0)
    $buildArgs.SetValue([long]277, 1)
    $buildArgs.SetValue([long]49790, 2)
    $buildArgs.SetValue([int]12, 3)
    $buildArgs.SetValue([int]6, 4)
    $buildArgs.SetValue([int]4, 5)
    $buildArgs.SetValue($daily, 6)
    $buildArgs.SetValue($hourly, 7)
    $buildArgs.SetValue($tracks, 8)
    $buildArgs.SetValue($artists, 9)
    $snap = $buildM.Invoke($null, $buildArgs)
    Assert-Eq ([int]$snap.ActiveDays) 5 "Active days"
    Assert-Eq ([int]$snap.LongestStreak) 4 "Longest streak"
    Assert-Eq ([int]$snap.PeakHour) 23 "Peak hour"
    Assert-True ($snap.TopTrackFlavour.Contains("GO ON DOLL")) "Top track flavour mentions track"
    Assert-True ($snap.TopArtistFlavour.Contains("9Lana")) "Top artist flavour mentions artist"
    Assert-True (-not [string]::IsNullOrEmpty($snap.PersonaTitle)) "Persona title non-empty"
    Assert-Eq ([string](Invoke-Static "WrappedCopyBuilder" "FormatDurationFriendly" @([long]50040))) "13.9 hrs" "Invariant decimal separator"
    Assert-Eq ([string](Invoke-Static "WrappedCopyBuilder" "FormatClockDuration" @([long]3976))) "1:06:16" "FormatClockDuration H:MM:SS"
    Assert-Eq ([string](Invoke-Static "WrappedCopyBuilder" "FormatClockDuration" @([long]3334))) "55:34" "FormatClockDuration M:SS"
    Assert-True ([bool](Invoke-Static "WrappedCardRenderer" "IsLightSlide" @([int]4, [int]0))) "Slide 4 light on Dynamic"
    Assert-True ([bool](Invoke-Static "WrappedCardRenderer" "IsLightSlide" @([int]10, [int]0))) "Slide 10 light on Dynamic"
    Assert-False ([bool](Invoke-Static "WrappedCardRenderer" "IsLightSlide" @([int]0, [int]0))) "Slide 0 dark on Dynamic"
    Assert-True ([bool](Invoke-Static "WrappedCardRenderer" "IsLightSlide" @([int]0, [int]3))) "Slide 0 light on Light theme"

    $bmp = New-Object System.Drawing.Bitmap(360, 450, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gr = [System.Drawing.Graphics]::FromImage($bmp)
    $dst = New-Object System.Drawing.RectangleF(0, 0, 360, 450)
    $renderM = Get-StaticMethod "WrappedCardRenderer" "RenderSlide" 7
    $renderArgs = [System.Array]::CreateInstance([object], 7)
    $renderArgs.SetValue($gr, 0)
    $renderArgs.SetValue($dst, 1)
    $renderArgs.SetValue($snap, 2)
    $renderArgs.SetValue([single]1.0, 5)
    $renderArgs.SetValue($false, 6)
    for ($sl = 0; $sl -lt 11; $sl++) {
        for ($th = 0; $th -lt 4; $th++) {
            $renderArgs.SetValue([int]$sl, 3)
            $renderArgs.SetValue([int]$th, 4)
            $renderM.Invoke($null, $renderArgs) | Out-Null
        }
    }
    $animM = Get-StaticMethod "WrappedCardRenderer" "RenderSlide" 10
    $animArgs = [System.Array]::CreateInstance([object], 10)
    $animArgs.SetValue($gr, 0)
    $animArgs.SetValue($dst, 1)
    $animArgs.SetValue($snap, 2)
    $animArgs.SetValue([int]0, 4)
    $animArgs.SetValue([single]1.0, 5)
    $animArgs.SetValue($true, 6)
    $animArgs.SetValue([single]54.0, 7)
    $animArgs.SetValue([single]58.0, 8)
    for ($sl = 0; $sl -lt 11; $sl++) {
        $animArgs.SetValue([int]$sl, 3)
        foreach ($at in @(0.0, 0.5, 2.5)) {
            $animArgs.SetValue([single]$at, 9)
            $animM.Invoke($null, $animArgs) | Out-Null
        }
    }
    $gr.Dispose(); $bmp.Dispose()

    # Verify banded summary poster renders across all 4 themes and exports at 1080x1620 / 1080x1350
    $pbmp = New-Object System.Drawing.Bitmap(360, 540, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $pgr = [System.Drawing.Graphics]::FromImage($pbmp)
    $pdst = New-Object System.Drawing.RectangleF(0, 0, 360, 540)
    $posterM = Get-StaticMethod "WrappedCardRenderer" "RenderCompletePoster" 6
    $posterArgs = [System.Array]::CreateInstance([object], 6)
    $posterArgs.SetValue($pgr, 0)
    $posterArgs.SetValue($pdst, 1)
    $posterArgs.SetValue($snap, 2)
    $posterArgs.SetValue([single]1.0, 4)
    $posterArgs.SetValue($false, 5)
    for ($th = 0; $th -lt 4; $th++) {
        $posterArgs.SetValue([int]$th, 3)
        $posterM.Invoke($null, $posterArgs) | Out-Null
    }
    $pgr.Dispose(); $pbmp.Dispose()

    $expM = Get-StaticMethod "WrappedCardRenderer" "RenderExportBitmap" 3
    $expArgs = [System.Array]::CreateInstance([object], 3)
    $expArgs.SetValue($snap, 0)
    $expArgs.SetValue([int]11, 1)
    $expArgs.SetValue([int]0, 2)
    $expBmp = $expM.Invoke($null, $expArgs)
    Assert-Eq $expBmp.Width 1080 "Summary poster export width"
    Assert-Eq $expBmp.Height 1620 "Summary poster export height"
    $expBmp.Dispose()

    $slArgs = [System.Array]::CreateInstance([object], 3)
    $slArgs.SetValue($snap, 0)
    $slArgs.SetValue([int]0, 1)
    $slArgs.SetValue([int]0, 2)
    $slBmp = $expM.Invoke($null, $slArgs)
    Assert-Eq $slBmp.Width 1080 "Single slide export width"
    Assert-Eq $slBmp.Height 1350 "Single slide export height"
    $slBmp.Dispose()
}

Run-Test "UI" "WrappedSnapshot.GetSoundtrackForSlide and ComputeHookStartSec" {
    $trackT = $asm.GetType("Track", $true)
    $entryT = $asm.GetType("StatsShareEntry", $true)
    $listT = [System.Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($entryT)
    $snapT = $asm.GetType("WrappedSnapshot", $true)

    $tr1 = [Activator]::CreateInstance($trackT); $tr1.Title = "Song 1"; $tr1.Artist = "Artist A"; $tr1.Src = "yt:s1"
    $tr2 = [Activator]::CreateInstance($trackT); $tr2.Title = "Song 2"; $tr2.Artist = "Artist B"; $tr2.Src = "yt:s2"
    $tr3 = [Activator]::CreateInstance($trackT); $tr3.Title = "Song 3"; $tr3.Artist = "Artist C"; $tr3.Src = "yt:s3"
    $tr4 = [Activator]::CreateInstance($trackT); $tr4.Title = "Song 4"; $tr4.Artist = "Artist D"; $tr4.Src = "yt:s4"
    $trA = [Activator]::CreateInstance($trackT); $trA.Title = "Artist Sig"; $trA.Artist = "Artist A"; $trA.Src = "yt:sa"

    $tracks = [Activator]::CreateInstance($listT)
    $e1 = [Activator]::CreateInstance($entryT); $e1.Title = "Song 1"; $e1.Artist = "Artist A"; $e1.TrackRef = $tr1
    $e2 = [Activator]::CreateInstance($entryT); $e2.Title = "Song 2"; $e2.Artist = "Artist B"; $e2.TrackRef = $tr2
    $e3 = [Activator]::CreateInstance($entryT); $e3.Title = "Song 3"; $e3.Artist = "Artist C"; $e3.TrackRef = $tr3
    $e4 = [Activator]::CreateInstance($entryT); $e4.Title = "Song 4"; $e4.Artist = "Artist D"; $e4.TrackRef = $tr4
    $tracks.Add($e1); $tracks.Add($e2); $tracks.Add($e3); $tracks.Add($e4)

    $artists = [Activator]::CreateInstance($listT)
    $a1 = [Activator]::CreateInstance($entryT); $a1.Title = "Artist A"; $a1.Artist = "Artist A"; $a1.TrackRef = $trA
    $artists.Add($a1)

    $snap = [Activator]::CreateInstance($snapT)
    $snap.TopTracks = $tracks
    $snap.TopArtists = $artists
    Assert-True ([bool]$snap.HasAnySoundtrack) "HasAnySoundtrack true"
    $getM = $snapT.GetMethod("GetSoundtrackForSlide", $pubNonPubInst)
    $s0 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]0)).Src
    $s3 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]3)).Src
    $s4 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]4)).Src
    $s5 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]5)).Src
    $s6 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]6)).Src
    $s7 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]7)).Src
    $s8 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]8)).Src
    $s10 = $getM.Invoke($snap.PSObject.BaseObject, [object[]]@([int]10)).Src
    Assert-Eq $s0 "yt:s1" "Slide 0 -> t1"
    Assert-Eq $s3 "yt:s1" "Slide 3 (#1 Song) -> t1 (continuous)"
    Assert-Eq $s4 "yt:s2" "Slide 4 (Streak) -> t2"
    Assert-Eq $s5 "yt:sa" "Slide 5 (#1 Artist) -> a1 sig"
    Assert-Eq $s6 "yt:sa" "Slide 6 (Artist Mix) -> a1 sig (continuous)"
    Assert-Eq $s7 "yt:s4" "Slide 7 (Biggest Day) -> t4"
    Assert-Eq $s8 "yt:s3" "Slide 8 (Top Album fallback) -> t3"
    Assert-True ($s10 -ne $s0) "Slide 10 (Summary) never repeats Slide 0"

    # With only 2 tracks, slide 10 must hold s2 and never loop back to s1
    $twoTracks = [Activator]::CreateInstance($listT)
    $twoTracks.Add($e1); $twoTracks.Add($e2)
    $twoSnap = [Activator]::CreateInstance($snapT)
    $twoSnap.TopTracks = $twoTracks
    $twoSnap.TopArtists = [Activator]::CreateInstance($listT)
    Assert-Eq ($getM.Invoke($twoSnap.PSObject.BaseObject, [object[]]@([int]0)).Src) "yt:s1" "2-track slide 0 -> s1"
    Assert-Eq ($getM.Invoke($twoSnap.PSObject.BaseObject, [object[]]@([int]4)).Src) "yt:s2" "2-track slide 4 -> s2"
    Assert-Eq ($getM.Invoke($twoSnap.PSObject.BaseObject, [object[]]@([int]10)).Src) "yt:s2" "2-track slide 10 holds s2"

    $emptySnap = [Activator]::CreateInstance($snapT)
    $emptySnap.TopTracks = [Activator]::CreateInstance($listT)
    $emptySnap.TopArtists = [Activator]::CreateInstance($listT)
    Assert-False ([bool]$emptySnap.HasAnySoundtrack) "Empty HasAnySoundtrack false"
    Assert-Null ($getM.Invoke($emptySnap.PSObject.BaseObject, [object[]]@([int]0))) "Empty slide 0 null"

    Assert-Near ([double](Invoke-Static "WrappedSoundtrackPlayer" "ComputeHookStartSec" @([double]25.0))) 0.0 0.01 "25s -> 0"
    Assert-Near ([double](Invoke-Static "WrappedSoundtrackPlayer" "ComputeHookStartSec" @([double]60.0))) 15.0 0.01 "60s -> 15"
    Assert-Near ([double](Invoke-Static "WrappedSoundtrackPlayer" "ComputeHookStartSec" @([double]100.0))) 28.0 0.01 "100s -> 28"
    Assert-Near ([double](Invoke-Static "WrappedSoundtrackPlayer" "ComputeHookStartSec" @([double]200.0))) 45.0 0.01 "200s -> 45"
}

Run-Test "UI" "AppWindow.IsValidPortraitWindowSize validates aspect ratio" {
    Assert-True ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]347, [int]704))) "347x704 valid"
    Assert-True ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]408, [int]828))) "408x828 valid"
    Assert-False ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]1920, [int]1040))) "1920x1040 rejected"
    Assert-False ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]960, [int]1040))) "960x1040 rejected"
    Assert-False ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]800, [int]800))) "800x800 rejected"
    Assert-False ([bool](Invoke-Static "AppWindow" "IsValidPortraitWindowSize" @([int]200, [int]400))) "200x400 rejected"
}

# ----------------------------------------------------------------------------
# 6. Track & Playlist Parsers (Track, PlaylistFileParser, MetrolistBrowse)
# ----------------------------------------------------------------------------
Run-Test "Parsers" "Track.CleanArtist, SplitArtists, and FromOnline" {
    $bullet = [char]0x2022
    Assert-Eq ([string](Invoke-Static "Track" "CleanArtist" @("YOASOBI - Topic"))) "YOASOBI" "Topic suffix stripped"
    Assert-Eq ([string](Invoke-Static "Track" "CleanArtist" @("natori $bullet 3:40"))) "natori" "Bullet metadata stripped"
    Assert-Eq ([string](Invoke-Static "Track" "CleanArtist" @("1.2M monthly listeners"))) "" "Listener noise stripped"

    $split = Invoke-Static "Track" "SplitArtists" @("Ado, natori & YOASOBI feat. Vaundy, Ado", $null, "")
    Assert-Eq $split.Count 4 "4 unique artists"
    Assert-Eq $split[0].Key "Ado" "Artist 0"
    Assert-Eq $split[1].Key "natori" "Artist 1"
    Assert-Eq $split[2].Key "YOASOBI" "Artist 2"
    Assert-Eq $split[3].Key "Vaundy" "Artist 3"

    $tr = Invoke-Static "Track" "FromOnline" @("dQw4w9WgXcQ", "Ado - Show (Official Music Video)", "", [int]190)
    Assert-Eq $tr.Src "yt:dQw4w9WgXcQ" "Track Src"
    Assert-Eq $tr.Artist "Ado" "Split artist"
    Assert-Eq $tr.Title "Show" "Noise stripped title"
    Assert-Eq ([int]$tr.Dur) 190 "Duration"
}

Run-Test "Parsers" "PlaylistFileParser CSV, M3U, and JSON" {
    $csv = "Title,Artist,Album,Url`n`"Hello, `"`"World`"`"`",natori,Album1,https://youtu.be/dQw4w9WgXcQ"
    $mDelim = Get-StaticMethod "PlaylistFileParser" "ParseDelimitedText" 2
    $rows = $mDelim.Invoke($null, [object[]]@($csv, [char]','))
    $mGuess = Get-StaticMethod "PlaylistFileParser" "GuessMapping" 1
    $guessArgs = New-Object object[] 1
    $guessArgs[0] = $rows
    $map = $mGuess.Invoke($null, $guessArgs)
    Assert-True ([bool]$map.HasHeader) "CSV header detected"
    $mExtract = Get-StaticMethod "PlaylistFileParser" "ExtractCsvTracks" 2
    $csvTracks = $mExtract.Invoke($null, [object[]]@($rows, $map))
    Assert-Eq $csvTracks.Count 1 "CSV track count"
    Assert-Eq $csvTracks[0].Title 'Hello, "World"' "Quoted comma and escaped quote"
    Assert-Eq $csvTracks[0].Artist "natori" "CSV artist"

    $m3u = "#EXTM3U`n#EXTINF:220,natori - Puppet`nhttps://music.youtube.com/watch?v=dQw4w9WgXcQ"
    $mM3u = Get-StaticMethod "PlaylistFileParser" "ParseM3uText" 1
    $m3uTracks = $mM3u.Invoke($null, [object[]]@($m3u))
    Assert-Eq $m3uTracks.Count 1 "M3U track count"
    Assert-Eq $m3uTracks[0].Artist "natori" "M3U artist"
    Assert-Eq $m3uTracks[0].Title "Puppet" "M3U title"
    Assert-Eq ([int]$m3uTracks[0].Dur) 220 "M3U dur"

    $json = '{"tracks":[{"title":"T","artist":"A","videoId":"dQw4w9WgXcQ","duration":185}]}'
    $mJson = Get-StaticMethod "PlaylistFileParser" "ParseJsonText" 1
    $jsonTracks = $mJson.Invoke($null, [object[]]@($json))
    Assert-Eq $jsonTracks.Count 1 "JSON track count"
    Assert-Eq $jsonTracks[0].Title "T" "JSON title"
    Assert-Eq $jsonTracks[0].Artist "A" "JSON artist"
    Assert-Eq ([int]$jsonTracks[0].Dur) 185 "JSON dur"
    Assert-Eq $jsonTracks[0].Url "https://music.youtube.com/watch?v=dQw4w9WgXcQ" "JSON synthesized URL"
}

Run-Test "Parsers" "MetrolistBrowse.ParseLen duration strings" {
    Assert-Eq ([int](Invoke-Static "MetrolistBrowse" "ParseLen" @("3:40"))) 220 "3:40"
    Assert-Eq ([int](Invoke-Static "MetrolistBrowse" "ParseLen" @("1:02:05"))) 3725 "1:02:05"
    Assert-Eq ([int](Invoke-Static "MetrolistBrowse" "ParseLen" @(""))) 0 "Empty"
}

Run-Test "Parsers" "YouTubeService.ExtractBestAudioInfo extracts videoDetails metadata" {
    $mockJson = '{"videoDetails":{"author":"9Lana - Topic","channelId":"UClZMIQn97IcvrdGviWz-qRw","lengthSeconds":"201"},"streamingData":{"adaptiveFormats":[{"itag":251,"mimeType":"audio/webm; codecs=\"opus\"","bitrate":160000,"url":"https://example.com/audio.webm"}]}}'
    $info = Invoke-Static "YouTubeService" "ExtractBestAudioInfo" @($mockJson, "ANDROID_VR", "Android VR", "UA/1.0")
    Assert-NotNull $info "StreamFormatInfo"
    Assert-Eq $info.Author "9Lana - Topic" "Author"
    Assert-Eq $info.ChannelId "UClZMIQn97IcvrdGviWz-qRw" "ChannelId"
    Assert-Eq ([int]$info.DurationSec) 201 "DurationSec"
    Assert-Eq $info.Url "https://example.com/audio.webm" "Url"
}

# ----------------------------------------------------------------------------
# 7. Error Classification (ErrorText)
# ----------------------------------------------------------------------------
Run-Test "Errors" "ErrorText retry, transient, and friendly fallback" {
    $mRetry = Get-StaticMethod "ErrorText" "IsRetryableDownloadError" 2
    $exTimeout = Unwrap-Arg (New-Object System.TimeoutException("timeout"))
    $aTimeout = [object[]]@($exTimeout, $false)
    Assert-True ([bool]$mRetry.Invoke($null, $aTimeout)) "Timeout retryable"
    Assert-False ([bool]$aTimeout[1]) "Timeout shouldRefreshClient=false"

    $exDir = Unwrap-Arg (New-Object System.IO.DirectoryNotFoundException("missing"))
    $aDir = [object[]]@($exDir, $false)
    Assert-False ([bool]$mRetry.Invoke($null, $aDir)) "DirectoryNotFound not retryable"

    Assert-True ([bool](Invoke-Static "ErrorText" "IsTransient" @((New-Object System.IO.IOException("reset"))))) "IOException transient"
    Assert-False ([bool](Invoke-Static "ErrorText" "IsTransient" @((New-Object System.IO.FileNotFoundException("nope"))))) "FileNotFound not transient"
    $friendly = [string](Invoke-Static "ErrorText" "Friendly" @(,$null))
    Assert-False ([string]::IsNullOrWhiteSpace($friendly)) "Friendly(null) non-empty"
}

# ----------------------------------------------------------------------------
# 8. UI Geometry, Color & Resize Reveal
# ----------------------------------------------------------------------------
Run-Test "UI" "ComputeAspectResizeTarget enforces bounds and portrait aspect" {
    $wa = New-Object System.Drawing.Rectangle(0, 0, 1280, 720)
    $minSz = New-Object System.Drawing.Size(260, 520)
    $m = Get-StaticMethod "AppWindow" "ComputeAspectResizeTarget" 7
    $argsArr = [object[]]@([int]600, [int]900, $wa.PSObject.BaseObject, $minSz.PSObject.BaseObject, [single]0, [int]0, [int]0)
    $m.Invoke($null, $argsArr) | Out-Null
    $newW = [int]$argsArr[5]
    $newH = [int]$argsArr[6]
    Assert-True ($newW -ge $minSz.Width -and $newW -le $wa.Width) "newW in bounds ($newW)"
    Assert-True ($newH -ge $minSz.Height -and $newH -le $wa.Height) "newH in bounds ($newH)"
    Assert-True ($newH -gt $newW) "Portrait aspect preserved (${newW}x${newH})"
}

Run-Test "UI" "MaterialColor.BuildScheme produces distinct dark and light backgrounds" {
    $seed = [System.Drawing.Color]::FromArgb(255, 0xC5, 0xC6, 0xFF)
    $styleT = $asm.GetType("ThemePaletteStyle", $true)
    $tonal = [Enum]::Parse($styleT, "TonalSpot")
    $dark = Invoke-Static "MaterialColor" "BuildScheme" @($seed, $tonal, $false)
    $light = Invoke-Static "MaterialColor" "BuildScheme" @($seed, $tonal, $true)
    Assert-True ($light.Bg.R -gt $dark.Bg.R) "Light Bg brighter than Dark Bg"
}

Run-Test "UI" "ResizeOverlay borderless icon badge and 260ms reveal lifecycle" {
    $themeT = $asm.GetType("Theme", $true)
    $bg = [System.Drawing.Color]$themeT.GetField("Bg", $pubNonPubStatic).GetValue($null)
    $roT = $asm.GetType("ResizeOverlay", $true)
    $ro = [Activator]::CreateInstance($roT)
    $ro.Size = New-Object System.Drawing.Size(434, 880)
    $roT.GetMethod("BeginPreview", $pubNonPubInst).Invoke($ro.PSObject.BaseObject, @()) | Out-Null

    $badge = [System.Drawing.Bitmap]$roT.GetMethod("EnsureBadgeBitmap", $pubNonPubInst).Invoke($ro.PSObject.BaseObject, @())
    Assert-NotNull $badge "Badge bitmap"
    Assert-True ($badge.Height -gt 80) ("Badge height > 80 (got " + $badge.Height + ")")

    $prevBmp = New-Object System.Drawing.Bitmap(434, 880, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gPrev = [System.Drawing.Graphics]::FromImage($prevBmp)
    $pePrev = New-Object System.Windows.Forms.PaintEventArgs($gPrev, (New-Object System.Drawing.Rectangle(0, 0, 434, 880)))
    $onPaint = $roT.GetMethod("OnPaint", $pubNonPubInst)
    $onPaint.Invoke($ro.PSObject.BaseObject, [object[]]@($pePrev.PSObject.BaseObject)) | Out-Null
    $p00 = $prevBmp.GetPixel(0, 0)
    Assert-Eq $p00.ToArgb() $bg.ToArgb() "Corner pixel matches Theme.Bg (zero outline)"

    $snap = New-Object System.Drawing.Bitmap(434, 880, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $gSnap = [System.Drawing.Graphics]::FromImage($snap)
    $gSnap.Clear([System.Drawing.Color]::FromArgb(255, 64, 96, 160))
    $gSnap.Dispose()

    $script:cbHits = 0
    $cb = [Action]{ $script:cbHits++ }
    $roT.GetMethod("BeginReveal", $pubNonPubInst).Invoke($ro.PSObject.BaseObject, [object[]]@($snap.PSObject.BaseObject, $cb)) | Out-Null
    Assert-True ([bool]$roT.GetProperty("IsRevealing", $pubNonPubInst).GetValue($ro.PSObject.BaseObject, $null)) "IsRevealing true"

    $progField = $roT.GetField("revealProgress", $pubNonPubInst)
    foreach ($p in @(0.0, 0.5, 1.0)) {
        $progField.SetValue($ro.PSObject.BaseObject, [single]$p)
        $onPaint.Invoke($ro.PSObject.BaseObject, [object[]]@($pePrev.PSObject.BaseObject)) | Out-Null
    }
    $gPrev.Dispose()
    $prevBmp.Dispose()

    $roT.GetMethod("FinishReveal", $pubNonPubInst).Invoke($ro.PSObject.BaseObject, @()) | Out-Null
    Assert-False ([bool]$ro.Visible) "Visible false after FinishReveal"
    Assert-False ([bool]$roT.GetProperty("IsRevealing", $pubNonPubInst).GetValue($ro.PSObject.BaseObject, $null)) "IsRevealing false after FinishReveal"
    Assert-Null ($roT.GetField("revealSnap", $pubNonPubInst).GetValue($ro.PSObject.BaseObject)) "revealSnap cleared"
    Assert-Eq $script:cbHits 1 "Callback invoked once"
    $ro.Dispose()

    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

Run-Test "UI" "DynamicIslandForm DIB render in Top-Notch and Floating MiniPlayer modes" {
    $themeT = $asm.GetType("Theme", $true)
    $applyPal = $themeT.GetMethod("ApplyPalette", [System.Reflection.BindingFlags]"Public,Static")
    $diT = $asm.GetType("DynamicIslandForm", $true)
    $di = [Activator]::CreateInstance($diT)
    $di.TrackTitle = "Test Song"
    $di.TrackArtist = "Test Artist"
    $di.IsPlaying = $true
    $di.Progress = 0.42
    $diT.GetField("_showT", $pubNonPubInst).SetValue($di.PSObject.BaseObject, [single]1.0)
    $diT.GetField("_awakeT", $pubNonPubInst).SetValue($di.PSObject.BaseObject, [single]1.0)
    $diT.GetField("_islandAwake", $pubNonPubInst).SetValue($di.PSObject.BaseObject, $true)
    $mEnsure = $diT.GetMethod("EnsureBackBmp", $pubNonPubInst)
    $mGeom = $diT.GetMethod("ComputeGeometry", $pubNonPubInst)
    $mDrawC = $diT.GetMethod("DrawCompactContent", $pubNonPubInst)
    $mDrawE = $diT.GetMethod("DrawExpandedContent", $pubNonPubInst)
    $mDrawV = $diT.GetMethod("DrawVerticalVolumePopup", $pubNonPubInst)
    $fBmp = $diT.GetField("_backBmp", $pubNonPubInst)

    $mEnsure.Invoke($di.PSObject.BaseObject, @()) | Out-Null
    $backBmp = $fBmp.GetValue($di.PSObject.BaseObject)
    Assert-NotNull $backBmp "DIB backing bitmap allocated"
    $gr = [System.Drawing.Graphics]::FromImage($backBmp)
    foreach ($light in @($false, $true)) {
        $applyPal.Invoke($null, [object[]]@([int]0, [bool]$light)) | Out-Null
        foreach ($mini in @($false, $true)) {
            $di.FloatingMiniMode = $mini
            $diT.GetField("_expandT", $pubNonPubInst).SetValue($di.PSObject.BaseObject, [single]0.0)
            $mGeom.Invoke($di.PSObject.BaseObject, @()) | Out-Null
            $mDrawC.Invoke($di.PSObject.BaseObject, [object[]]@($gr.PSObject.BaseObject, [single]1.0)) | Out-Null
            $diT.GetField("_expandT", $pubNonPubInst).SetValue($di.PSObject.BaseObject, [single]1.0)
            $diT.GetField("_volPopT", $pubNonPubInst).SetValue($di.PSObject.BaseObject, [single]1.0)
            $mGeom.Invoke($di.PSObject.BaseObject, @()) | Out-Null
            $mDrawE.Invoke($di.PSObject.BaseObject, [object[]]@($gr.PSObject.BaseObject, [single]1.0)) | Out-Null
            $mDrawV.Invoke($di.PSObject.BaseObject, [object[]]@($gr.PSObject.BaseObject, [single]1.0)) | Out-Null
        }
    }
    $gr.Dispose()
    $applyPal.Invoke($null, [object[]]@([int]0, $false)) | Out-Null
    $di.Dispose()
    Invoke-Static "Anim" "Shutdown" @() | Out-Null
}

# ----------------------------------------------------------------------------
# Plugin Host & External Spotify Search Plugin Tests
# ----------------------------------------------------------------------------
Run-Test "Plugins" "Disabled PluginManager returns zero search providers" {
    $pmT = $asm.GetType("PluginManager", $true)
    $fEn = $pmT.GetField("PluginsEnabled", [System.Reflection.BindingFlags]"Public,Static")
    $origEn = [bool]$fEn.GetValue($null)
    try {
        $fEn.SetValue($null, $false)
        $providers = Invoke-Static "PluginManager" "GetSearchProviders" @()
        Assert-Eq $providers.Count 0 "Disabled plugin host must expose 0 providers"
    }
    finally {
        $fEn.SetValue($null, $origEn)
    }
}

Run-Test "Plugins" "Rejects path traversal entryAssembly in plugin.json" {
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ml_plug_trav_" + [Guid]::NewGuid().ToString("N"))
    $badDir = Join-Path $tmpRoot "plugins\evil"
    New-Item -ItemType Directory -Path $badDir -Force | Out-Null
    try {
        $manifest = '{"id":"evil-test","name":"Evil","version":"1.0.0","entryAssembly":"..\\evil.dll","apiVersion":1}'
        [System.IO.File]::WriteAllText((Join-Path $badDir "plugin.json"), $manifest, [System.Text.Encoding]::UTF8)
        $pmT = $asm.GetType("PluginManager", $true)
        $fEn = $pmT.GetField("PluginsEnabled", [System.Reflection.BindingFlags]"Public,Static")
        $origEn = [bool]$fEn.GetValue($null)
        try {
            $fEn.SetValue($null, $true)
            Invoke-Static "PluginManager" "Reload" @($tmpRoot) | Out-Null
            $snap = Invoke-Static "PluginManager" "GetDiscoveredPluginsSnapshot" @()
            $found = $null
            foreach ($p in $snap) {
                if ($p.Id -eq "evil-test") { $found = $p; break }
            }
            Assert-NotNull $found "Evil manifest discovered with error"
            Assert-False ([bool]$found.IsLoaded) "Traversal plugin must not load"
            Assert-True (![string]::IsNullOrEmpty($found.ManifestError)) "ManifestError must be set for path traversal"
        }
        finally {
            $fEn.SetValue($null, $origEn)
            Invoke-Static "PluginManager" "UnloadAll" @() | Out-Null
        }
    }
    finally {
        if (Test-Path $tmpRoot) { Remove-Item $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Run-Test "Plugins" "DPAPI secret setting round-trip encrypts value on disk" {
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ml_plug_sec_" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
    try {
        $secret = "sp_secret_test_12345"
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "spotify-test", "clientSecret", $secret, $true) | Out-Null
        $file = Join-Path $tmpRoot "plugin-settings\spotify-test.txt"
        Assert-True (Test-Path $file) "Settings file written"
        $raw = [System.IO.File]::ReadAllText($file, [System.Text.Encoding]::UTF8)
        Assert-True ($raw.IndexOf("dpapi:v1:", [System.StringComparison]::Ordinal) -ge 0) "Secret stored with DPAPI prefix"
        Assert-False ($raw.Contains($secret)) "Plaintext secret must not appear on disk"
        $got = Invoke-Static "PluginManager" "GetPluginSetting" @($tmpRoot, "spotify-test", "clientSecret", "", $true)
        Assert-Eq $got $secret "Round-tripped secret matches"
    }
    finally {
        if (Test-Path $tmpRoot) { Remove-Item $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Run-Test "Plugins" "External DeezerSearchPlugin loads and validates URLs (spotify-search removed)" {
    $plugDll = Join-Path $root "bin\plugins\deezer-search\DeezerSearchPlugin.dll"
    Assert-True (Test-Path $plugDll) "DeezerSearchPlugin.dll must exist in bin\plugins\deezer-search"
    Assert-False (Test-Path (Join-Path $root "bin\plugins\spotify-search")) "spotify-search must not exist in bin\plugins"
    Assert-False (Test-Path (Join-Path $root "plugins\spotify-search")) "spotify-search must not exist in plugins"
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ml_plug_dz_" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
    $pmT = $asm.GetType("PluginManager", $true)
    $fEn = $pmT.GetField("PluginsEnabled", [System.Reflection.BindingFlags]"Public,Static")
    $origEn = [bool]$fEn.GetValue($null)
    try {
        $fEn.SetValue($null, $true)
        Invoke-Static "PluginManager" "Reload" @($tmpRoot) | Out-Null
        $providers = Invoke-Static "PluginManager" "GetSearchProviders" @()
        $dz = $null
        foreach ($p in $providers) {
            if ($p.Id -eq "deezer-search") { $dz = $p; break }
        }
        Assert-NotNull $dz "Deezer search provider loaded"
        Assert-Eq $dz.ApiVersion 1 "ApiVersion == 1"
        Assert-Eq $dz.SearchTabLabel "Deezer" "SearchTabLabel == Deezer"
        $schema = $dz.GetSettingsSchema()
        Assert-Eq $schema.Count 2 "2 settings fields declared"

        Assert-True ([bool]$dz.CanHandleUrl("https://www.deezer.com/track/3135556")) "Track URL accepted"
        Assert-True ([bool]$dz.CanHandleUrl("https://www.deezer.com/us/album/302127")) "Region album URL accepted"
        Assert-True ([bool]$dz.CanHandleUrl("https://deezer.com/en/playlist/908622995")) "Playlist URL accepted"
        Assert-False ([bool]$dz.CanHandleUrl("https://music.youtube.com/watch?v=dQw4w9WgXcQ")) "YouTube URL rejected"
        Assert-False ([bool]$dz.CanHandleUrl("daft punk around the world")) "Plain query rejected as URL"
    }
    finally {
        $fEn.SetValue($null, $origEn)
        Invoke-Static "PluginManager" "UnloadAll" @() | Out-Null
        if (Test-Path $tmpRoot) { Remove-Item $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Run-Test "Plugins" "External CustomFontPlugin overrides and resets Theme font safely" {
    $plugDll = Join-Path $root "bin\plugins\custom-font\CustomFontPlugin.dll"
    Assert-True (Test-Path $plugDll) "CustomFontPlugin.dll must exist in bin\plugins\custom-font"
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ml_plug_cf_" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
    $pmT = $asm.GetType("PluginManager", $true)
    $fEn = $pmT.GetField("PluginsEnabled", [System.Reflection.BindingFlags]"Public,Static")
    $dimT = $asm.GetType("Dimensions", $true)
    $themeT = $asm.GetType("Theme", $true)
    $origEn = [bool]$fEn.GetValue($null)
    try {
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-font", "fontPreset", "Consolas", $false) | Out-Null
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-font", "fontScale", "110%", $false) | Out-Null
        $fEn.SetValue($null, $true)
        Invoke-Static "PluginManager" "Reload" @($tmpRoot) | Out-Null
        $ov = Invoke-Static "PluginManager" "GetActiveThemeOverrides" @()
        Assert-NotNull $ov "Active theme overrides returned"
        Assert-Eq $ov.FontFamily "Consolas" "FontFamily matches configured preset"
        Assert-Near ([double]$ov.FontScale) 1.10 0.01 "FontScale parses 110%"

        $sv0 = [int]$dimT.GetField("ScaleVersion", [System.Reflection.BindingFlags]"Public,Static").GetValue($null)
        $changed = [bool](Invoke-Static "Theme" "SetCustomFont" @($ov.FontFamily, [single]$ov.FontScale))
        Assert-True $changed "SetCustomFont reports change"
        $sv1 = [int]$dimT.GetField("ScaleVersion", [System.Reflection.BindingFlags]"Public,Static").GetValue($null)
        Assert-True ($sv1 -gt $sv0) "ScaleVersion incremented for cache invalidation"
        $bodyFont = $themeT.GetProperty("Body", [System.Reflection.BindingFlags]"Public,Static").GetValue($null, $null)
        Assert-Eq $bodyFont.FontFamily.Name "Consolas" "Theme.Body switched to Consolas"

        Invoke-Static "Theme" "SetCustomFont" @("NonExistentFontXYZ123", [single]1.0) | Out-Null
        $fbFont = $themeT.GetProperty("Body", [System.Reflection.BindingFlags]"Public,Static").GetValue($null, $null)
        Assert-Eq $fbFont.FontFamily.Name "Segoe UI" "Invalid font falls back to Segoe UI"
    }
    finally {
        $fEn.SetValue($null, $origEn)
        Invoke-Static "PluginManager" "UnloadAll" @() | Out-Null
        Invoke-Static "Theme" "SetCustomFont" @("", [single]1.0) | Out-Null
        Invoke-Static "Theme" "FlushRetiredFonts" @() | Out-Null
        if (Test-Path $tmpRoot) { Remove-Item $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Run-Test "Plugins" "External CustomWallpaperPlugin merges with CustomFontPlugin and caches wallpaper safely" {
    $plugDll = Join-Path $root "bin\plugins\custom-wallpaper\CustomWallpaperPlugin.dll"
    Assert-True (Test-Path $plugDll) "CustomWallpaperPlugin.dll must exist in bin\plugins\custom-wallpaper"
    $tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("ml_plug_cw_" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
    $tmpPng = Join-Path $tmpRoot "bg.png"
    $pmT = $asm.GetType("PluginManager", $true)
    $fEn = $pmT.GetField("PluginsEnabled", [System.Reflection.BindingFlags]"Public,Static")
    $origEn = [bool]$fEn.GetValue($null)
    try {
        $b = New-Object System.Drawing.Bitmap(32, 32)
        $g = [System.Drawing.Graphics]::FromImage($b)
        $g.Clear([System.Drawing.Color]::FromArgb(40, 80, 140))
        $g.Dispose()
        $b.Save($tmpPng, [System.Drawing.Imaging.ImageFormat]::Png)
        $b.Dispose()

        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-font", "fontPreset", "Consolas", $false) | Out-Null
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-wallpaper", "imagePath", $tmpPng, $false) | Out-Null
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-wallpaper", "opacity", "35%", $false) | Out-Null
        Invoke-Static "PluginManager" "SetPluginSetting" @($tmpRoot, "custom-wallpaper", "blur", "Subtle", $false) | Out-Null
        $fEn.SetValue($null, $true)
        Invoke-Static "PluginManager" "Reload" @($tmpRoot) | Out-Null

        $ov = Invoke-Static "PluginManager" "GetActiveThemeOverrides" @()
        Assert-NotNull $ov "Merged overrides returned"
        Assert-Eq $ov.FontFamily "Consolas" "Font merged from custom-font"
        Assert-Eq $ov.BackgroundImagePath $tmpPng "Wallpaper path merged from custom-wallpaper"
        Assert-Near ([double]$ov.BackgroundOpacity) 0.35 0.01 "Opacity parses 35%"
        Assert-Eq $ov.BackgroundBlur 1 "Subtle blur maps to 1 pass"

        $fontBefore = $asm.GetType("Theme", $true).GetProperty("BigTitle", [System.Reflection.BindingFlags]"Public,Static").GetValue($null, $null)
        $changed = [bool](Invoke-Static "Theme" "SetCustomBackground" @($ov.BackgroundImagePath, [single]$ov.BackgroundOpacity, [int]$ov.BackgroundBlur) 3)
        Assert-True $changed "SetCustomBackground reports change"
        $fontAfter = $asm.GetType("Theme", $true).GetProperty("BigTitle", [System.Reflection.BindingFlags]"Public,Static").GetValue($null, $null)
        Assert-True ([object]::ReferenceEquals($fontBefore, $fontAfter)) "SetCustomBackground must not retire or replace Theme.BigTitle"
        $bmp = Invoke-Static "Theme" "GetCustomBgBitmap" @([int]120, [int]120)
        Assert-NotNull $bmp "Cached wallpaper bitmap generated"
        Assert-Eq $bmp.Width 120 "Bitmap width matches target"
        Assert-Eq $bmp.Height 120 "Bitmap height matches target"
    }
    finally {
        $fEn.SetValue($null, $origEn)
        Invoke-Static "PluginManager" "UnloadAll" @() | Out-Null
        Invoke-Static "Theme" "SetCustomBackground" @("", [single]0.25, [int]2) 3 | Out-Null
        Invoke-Static "Theme" "ClearCustomBgCache" @() | Out-Null
        if (Test-Path $tmpRoot) { Remove-Item $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

Write-Output ""
if ($script:failed -gt 0) {
    Write-Output ("CORE_TESTS=FAIL (Suites={0}, Passed={1}, Failed={2})" -f $script:suites.Count, $script:passed, $script:failed)
    exit 1
}
Write-Output ("CORE_TESTS=PASS (Suites={0}, Passed={1}, Failed=0)" -f $script:suites.Count, $script:passed)
exit 0
