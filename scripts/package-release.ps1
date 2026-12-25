param(
    [switch]$SkipBuild,
    [switch]$SkipMpvZip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (!$SkipBuild) {
        & cmd /c build.bat --prod --nopause
        if ($LASTEXITCODE -ne 0) { throw "PROD build failed with exit code $LASTEXITCODE" }
    }

    $prodExe = Join-Path $root "bin\Metrolist.exe"
    if (!(Test-Path $prodExe)) { throw "Missing $prodExe" }

    $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($prodExe)
    $ver = if (![string]::IsNullOrEmpty($vi.ProductVersion)) { $vi.ProductVersion } else { "1.0.0" }
    $distDir = Join-Path $root "dist"
    $stageDir = Join-Path $distDir "stage"
    if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
    New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

    Copy-Item $prodExe (Join-Path $stageDir "Metrolist.exe") -Force
    if (Test-Path (Join-Path $root "data")) {
        Copy-Item (Join-Path $root "data") (Join-Path $stageDir "data") -Recurse -Force
    }
    if (Test-Path (Join-Path $root "LICENSE")) {
        Copy-Item (Join-Path $root "LICENSE") (Join-Path $stageDir "LICENSE") -Force
    }
    if (Test-Path (Join-Path $root "README.md")) {
        Copy-Item (Join-Path $root "README.md") (Join-Path $stageDir "README.md") -Force
    }

    $exeName = "Metrolist-Desktop-v$ver-win-x64.exe"
    $distExePath = Join-Path $distDir $exeName
    Copy-Item $prodExe $distExePath -Force

    $zipName = "Metrolist-Desktop-v$ver-win-x64.zip"
    $zipPath = Join-Path $distDir $zipName
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

    $exeHash = (Get-FileHash $distExePath -Algorithm SHA256).Hash
    $zipHash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
    $sumLines = @(
        "$exeHash  $exeName",
        "$zipHash  $zipName"
    )

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $mpvZipPath = $null
    $mpvZipHash = $null
    if (!$SkipMpvZip) {
        $mpvSrc = Join-Path $root "lib\mpv-2.dll"
        if (!(Test-Path $mpvSrc)) {
            $mpvSrc = Join-Path $env:APPDATA "Metrolist\mpv-2.dll"
        }
        if ((Test-Path $mpvSrc) -and ((Get-Item $mpvSrc).Length -gt 1048576)) {
            $mpvStage = Join-Path $distDir "mpv-stage"
            if (Test-Path $mpvStage) { Remove-Item $mpvStage -Recurse -Force }
            New-Item -ItemType Directory -Path $mpvStage -Force | Out-Null
            Copy-Item $mpvSrc (Join-Path $mpvStage "mpv-2.dll") -Force
            $licSrc = Join-Path $root "LICENSE"
            if (Test-Path $licSrc) { Copy-Item $licSrc (Join-Path $mpvStage "LICENSE") -Force }
            $noticeLines = @(
                "mpv-2.dll (x64 Windows runtime) for Metrolist Desktop",
                "License: GNU General Public License v3.0 (see LICENSE)",
                "",
                "Packaged from local mpv-2.dll runtime.",
                "",
                "Corresponding source code & build recipes:",
                "- https://github.com/shinchiro/mpv-winbuild-cmake",
                "- https://github.com/mpv-player/mpv",
                "- https://ffmpeg.org/"
            )
            [System.IO.File]::WriteAllText((Join-Path $mpvStage "MPV-NOTICE.txt"), ($noticeLines -join "`r`n") + "`r`n", $utf8NoBom)
            $mpvZipName = "mpv-2-win-x64.zip"
            $mpvZipPath = Join-Path $distDir $mpvZipName
            if (Test-Path $mpvZipPath) { Remove-Item $mpvZipPath -Force }
            [System.IO.Compression.ZipFile]::CreateFromDirectory($mpvStage, $mpvZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
            Remove-Item $mpvStage -Recurse -Force
            $mpvZipHash = (Get-FileHash $mpvZipPath -Algorithm SHA256).Hash
            $sumLines += "$mpvZipHash  $mpvZipName"
        }
    }

    $sumsPath = Join-Path $distDir "SHA256SUMS.txt"
    [System.IO.File]::WriteAllText($sumsPath, ($sumLines -join "`r`n") + "`r`n", $utf8NoBom)

    Remove-Item $stageDir -Recurse -Force

    Write-Output ("PACKAGE_OK: Exe=" + $distExePath + " (" + (Get-Item $distExePath).Length + " bytes)")
    Write-Output ("PACKAGE_OK: Zip=" + $zipPath + " (" + (Get-Item $zipPath).Length + " bytes)")
    if ($mpvZipPath -ne $null) {
        Write-Output ("PACKAGE_OK: MpvZip=" + $mpvZipPath + " (" + (Get-Item $mpvZipPath).Length + " bytes)")
    }
    Write-Output ("EXE_SHA256=" + $exeHash)
    Write-Output ("ZIP_SHA256=" + $zipHash)
    if ($mpvZipHash -ne $null) {
        Write-Output ("MPV_ZIP_SHA256=" + $mpvZipHash)
    }
}
finally {
    Pop-Location
}
