# Собирает архив для раздачи: dist\PPRus-<версия>.zip
param([string]$Version = "1.0")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot "build.ps1")

$stage = Join-Path $root "dist\PPRus-$Version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage "translations"), (Join-Path $stage "tools") | Out-Null

Copy-Item (Join-Path $root "build\PPRus.dll") $stage
Copy-Item (Join-Path $root "translations\*.json") (Join-Path $stage "translations")
Copy-Item (Join-Path $root "tools\install.ps1"), (Join-Path $root "tools\uninstall.ps1"), (Join-Path $root "tools\common.ps1") (Join-Path $stage "tools")
Copy-Item (Join-Path $root "README.md") $stage
[IO.File]::WriteAllText((Join-Path $stage "config.json"), "{`n  `"CollectStrings`": false,`n  `"FallbackFonts`": [`"Arial`", `"Segoe UI`", `"Tahoma`", `"Verdana`"]`n}`n")
foreach ($n in "install", "uninstall") {
    $bat = "@echo off`r`nchcp 65001 >nul`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0tools\$n.ps1`" %*`r`npause`r`n"
    [IO.File]::WriteAllText((Join-Path $stage "$n.bat"), $bat)
}
$zip = Join-Path $root "dist\PPRus-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip
Write-Host "Готово: $zip"
