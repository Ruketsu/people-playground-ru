# Удаляет русификатор из игры.
param([string]$GameDir = "")
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "common.ps1")
$GameDir = Find-GameDir $GameDir
if (Get-Process "People Playground" -ErrorAction SilentlyContinue) { throw "Закройте игру перед удалением." }
$data = Join-Path $GameDir "People Playground_Data"

$sa = Join-Path $data "ScriptingAssemblies.json"
$text = [IO.File]::ReadAllText($sa)
if ($text -match '"PPRus\.dll"') {
    # убираем имя и соответствующий ему (последний добавленный) тип
    $text = $text -replace ',"PPRus\.dll"', '' -replace ',16\]\}\s*$', ']}'
    Write-Utf8NoBom $sa $text
}
$ri = Join-Path $data "RuntimeInitializeOnLoads.json"
$text = [IO.File]::ReadAllText($ri)
$text = $text -replace ',\{"assemblyName":"PPRus"[^}]*\}', ''
Write-Utf8NoBom $ri $text

Remove-Item (Join-Path $data "Managed\PPRus.dll") -ErrorAction SilentlyContinue
Remove-Item "$sa.rus-backup", "$ri.rus-backup" -ErrorAction SilentlyContinue
Write-Host "Русификатор удалён. Папку $GameDir\RussianTranslation можно удалить вручную (там ваши файлы перевода)."
