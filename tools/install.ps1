# Устанавливает русификатор в игру.
# Запуск: powershell -ExecutionPolicy Bypass -File tools\install.ps1 [-GameDir "путь к игре"]
param([string]$GameDir = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "common.ps1")
$GameDir = Find-GameDir $GameDir

if (Get-Process "People Playground" -ErrorAction SilentlyContinue) { throw "Закройте игру перед установкой." }

$data = Join-Path $GameDir "People Playground_Data"
$dll = Join-Path $root "build\PPRus.dll"
if (-not (Test-Path $dll)) { $dll = Join-Path $root "PPRus.dll" }   # архив релиза: dll лежит рядом
if (-not (Test-Path $dll)) { throw "Нет PPRus.dll — сначала запустите tools\build.ps1" }

# 1. Сборка в Managed
Copy-Item $dll (Join-Path $data "Managed\PPRus.dll") -Force

# 2. Регистрация сборки в ScriptingAssemblies.json
$sa = Join-Path $data "ScriptingAssemblies.json"
$text = [IO.File]::ReadAllText($sa)
if ($text -notmatch '"PPRus\.dll"') {
    Copy-Item $sa "$sa.rus-backup" -Force
    $text = $text -replace '\],"types":\[', ',"PPRus.dll"],"types":['
    $text = $text -replace '\]\}\s*$', ',16]}'
    Write-Utf8NoBom $sa $text
}

# 3. Точка входа в RuntimeInitializeOnLoads.json
$ri = Join-Path $data "RuntimeInitializeOnLoads.json"
$text = [IO.File]::ReadAllText($ri)
if ($text -notmatch '"assemblyName":"PPRus"') {
    Copy-Item $ri "$ri.rus-backup" -Force
    $entry = '{"assemblyName":"PPRus","nameSpace":"RussianTranslation","className":"Bootstrap","methodName":"Init","loadTypes":0,"isUnityClass":false}'
    $text = $text -replace '\]\}\s*$', (",$entry]}")
    Write-Utf8NoBom $ri $text
}

# 4. Файлы перевода
$dst = Join-Path $GameDir "RussianTranslation"
New-Item -ItemType Directory -Force (Join-Path $dst "translations") | Out-Null
Get-ChildItem (Join-Path $dst "translations") -Filter *.json | Remove-Item -Force
Copy-Item (Join-Path $root "translations\*.json") (Join-Path $dst "translations") -Force
if (-not (Test-Path (Join-Path $dst "config.json"))) { Copy-Item (Join-Path $root "config.json") $dst }

# Остатки старой версии (в виде обычного мода)
$oldMod = Join-Path $GameDir "Mods\RussianTranslation"
if (Test-Path $oldMod) { Remove-Item $oldMod -Recurse -Force }

Write-Host "Русификатор установлен в $GameDir"
Write-Host "После обновления игры Steam может сбросить установку — просто запустите install.ps1 ещё раз."
