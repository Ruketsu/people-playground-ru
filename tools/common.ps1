function Find-GameDir([string]$GameDir) {
    if ($GameDir) {
        if (Test-Path (Join-Path $GameDir "People Playground.exe")) { return (Resolve-Path $GameDir).Path }
        throw "В папке '$GameDir' нет People Playground.exe"
    }
    $libs = New-Object System.Collections.Generic.List[string]
    $steam = (Get-ItemProperty "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $libs.Add((Join-Path $steam "steamapps"))
        $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libs.Add((Join-Path ($m.Groups[1].Value -replace '\\\\', '\') "steamapps"))
            }
        }
    }
    foreach ($drive in (Get-PSDrive -PSProvider FileSystem).Root) {
        foreach ($sub in "SteamLibrary\steamapps", "Program Files (x86)\Steam\steamapps", "Steam\steamapps", "Games\Steam\steamapps") {
            $libs.Add((Join-Path $drive $sub))
        }
    }
    foreach ($lib in $libs) {
        $p = Join-Path $lib "common\People Playground"
        if (Test-Path (Join-Path $p "People Playground.exe")) { return $p }
    }
    throw "Не удалось найти игру. Укажите путь: -GameDir 'D:\...\People Playground'"
}

function Write-Utf8NoBom([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
