# Собирает PPRus.dll компилятором C# из .NET Framework (есть в любой Windows).
# Запуск: powershell -ExecutionPolicy Bypass -File tools\build.ps1 [-GameDir "путь к игре"]
param([string]$GameDir = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "common.ps1")
$GameDir = Find-GameDir $GameDir
$managed = Join-Path $GameDir "People Playground_Data\Managed"

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "Не найден csc.exe (.NET Framework 4)." }

$refs = "mscorlib", "System", "System.Core", "netstandard", "Assembly-CSharp", "Newtonsoft.Json", "Unity.TextMeshPro",
        "UnityEngine", "UnityEngine.CoreModule", "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.TextRenderingModule",
        "UnityEngine.IMGUIModule", "UnityEngine.TextCoreModule" |
    ForEach-Object { "/r:" + (Join-Path $managed "$_.dll") }

$out = Join-Path $root "build\PPRus.dll"
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
$sources = Get-ChildItem (Join-Path $root "src") -Filter *.cs | ForEach-Object FullName
& $csc /noconfig /nologo /nostdlib+ /target:library /optimize+ /utf8output /codepage:65001 $refs "/out:$out" $sources
if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции" }
Write-Host "Собрано: $out"
