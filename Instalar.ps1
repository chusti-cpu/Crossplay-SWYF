[CmdletBinding()]
param(
    [string] $GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Scam With Your Friends',
    [switch] $Uninstall
)
$ErrorActionPreference = 'Stop'
if (!$PSBoundParameters.ContainsKey('GameDir') -and !(Test-Path -LiteralPath (Join-Path $GameDir 'Scam With Your Friends.exe'))) {
    Write-Host 'En Steam, abre las propiedades del juego y busca Archivos instalados > Explorar.'
    $GameDir = (Read-Host 'Pega la ruta de la carpeta que se ha abierto').Trim().Trim('"')
    if (!$GameDir) { return }
}
$GameDir = (Get-Item -LiteralPath $GameDir).FullName
$exe = Join-Path $GameDir 'Scam With Your Friends.exe'
if (-not [IO.File]::Exists($exe)) { throw "No se encuentra el juego en $GameDir. Indica su carpeta con -GameDir." }
if (Get-Process -Name 'Scam With Your Friends' -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq $exe }) {
    throw 'Guarda la partida y cierra el juego antes de continuar.'
}

# Solo se admiten estas rutas, incluso al leer un registro de instalación anterior.
$plugin = 'BepInEx\plugins\Crossplay'
$mod = @("$plugin\Crossplay.Capture.exe", "$plugin\Crossplay.svg", "$plugin\Crossplay.dll")
$loader = @('0Harmony','0Harmony20','BepInEx','BepInEx.Harmony','BepInEx.Preloader','HarmonyXInterop',
    'Mono.Cecil','Mono.Cecil.Mdb','Mono.Cecil.Pdb','Mono.Cecil.Rocks','MonoMod.RuntimeDetour','MonoMod.Utils') |
    ForEach-Object { "BepInEx\core\$_.dll" }
$loader += '.doorstop_version','doorstop_config.ini','winhttp.dll'
$marker = '.crossplay-installed.json'
$manifest = Join-Path $GameDir $marker
$dirs = @('BepInEx','BepInEx\core','BepInEx\plugins',$plugin,'BepInEx\patchers')
foreach ($key in $dirs + $mod + $loader + $marker) {
    $item = Get-Item -LiteralPath (Join-Path $GameDir $key) -Force -ErrorAction SilentlyContinue
    if ($item -and (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or ($item.PSIsContainer -ne ($key -in $dirs)))) {
        throw "Ruta inesperada o enlace en $key. No se ha modificado el juego."
    }
}
function Get-CrossplayHash([string] $Path) {
    if ([IO.File]::Exists($Path)) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
}
$owned = @{}
$previous = Get-CrossplayHash $manifest
if ($previous) {
    $record = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    if ($record.format -cne 'Crossplay-1') { throw "Registro desconocido en $manifest." }
    foreach ($entry in $record.files.PSObject.Properties) {
        if ($entry.Name -notin ($loader + $mod) -or $entry.Value -notmatch '^[0-9A-F]{64}$') {
            throw 'El registro de Crossplay no es válido.'
        }
        $owned[$entry.Name] = $entry.Value
    }
} elseif ($Uninstall) {
    Write-Host 'No hay una instalación registrada de Crossplay en esta carpeta.'
    return
}

$changes = [ordered]@{}
if ($Uninstall) {
    # Si hay otro mod, algún archivo compartido o cambios en el cargador, conservarlo entero.
    $keepLoader = $false
    foreach ($dir in 'BepInEx\plugins',$plugin,'BepInEx\patchers','BepInEx\core') {
        $path = Join-Path $GameDir $dir
        if (Test-Path -LiteralPath $path) {
            foreach ($item in Get-ChildItem -LiteralPath $path -Force) {
                $relative = Join-Path $dir $item.Name
                if ($relative -ne $plugin -and !$owned.ContainsKey($relative)) { $keepLoader = $true }
            }
        }
    }
    foreach ($key in $mod + $loader) {
        $current = Get-CrossplayHash (Join-Path $GameDir $key)
        if ($current -and $current -ne $owned[$key]) {
            if ($key -in $mod) { throw "El archivo $key ha cambiado. Revísalo antes de desinstalar." }
            $keepLoader = $true
        }
    }
    if ($keepLoader) { Write-Host 'Se conserva BepInEx por otros archivos, ajustes o mods.' }
    foreach ($key in $mod + $loader) {
        if ($owned[$key] -and !($keepLoader -and $key -in $loader)) { $changes[$key] = $null }
    }
    $changes[$marker] = $null
} else {
    $next = @{}
    foreach ($key in $loader + $mod) {
        $source = if ($key -in $mod) { Join-Path "$PSScriptRoot\dist\Crossplay" (Split-Path $key -Leaf) }
                  else { Join-Path "$PSScriptRoot\.tools\bep" $key }
        $hash = Get-CrossplayHash $source
        if (!$hash) { throw "Falta el archivo $source." }
        $current = Get-CrossplayHash (Join-Path $GameDir $key)
        if ($current -and $current -ne $owned[$key]) {
            if ($key -in $loader -and $current -eq $hash) { continue }
            throw "Se ha encontrado un archivo ajeno o modificado en $key. Se cancela la instalación para conservarlo."
        }
        $next[$key] = $hash
        if ($current -ne $hash) { $changes[$key] = [IO.File]::ReadAllBytes($source) }
    }
    $json = @{ format = 'Crossplay-1'; files = $next } | ConvertTo-Json
    $changes[$marker] = [Text.Encoding]::UTF8.GetBytes($json)
}

# Preparar los cambios antes de copiar. Si falla una escritura, restaurar la versión anterior.
$owned[$marker] = $previous
$backups = @{}
$created = @()
try {
    foreach ($key in $changes.Keys) {
        $path = Join-Path $GameDir $key
        $hash = Get-CrossplayHash $path
        if ($hash) {
            if ($hash -ne $owned[$key]) { throw "Se ha modificado $key durante la operación." }
            $backup = "$path.$([guid]::NewGuid().ToString('N')).bak"
            [IO.File]::Move($path, $backup)
            $backups[$path] = $backup
        }
        $data = $changes[$key]
        if ($null -ne $data) {
            [void][IO.Directory]::CreateDirectory((Split-Path $path -Parent))
            $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            $created += $path
            try { $stream.Write($data, 0, $data.Length) } finally { $stream.Dispose() }
        }
    }
} catch {
    foreach ($path in $created) { Remove-Item -LiteralPath $path -Force }
    foreach ($path in $backups.Keys) { [IO.File]::Move($backups[$path], $path) }
    throw
}
foreach ($backup in $backups.Values) { Remove-Item -LiteralPath $backup -Force }
if ($Uninstall) { Write-Host 'Crossplay desinstalado. Se conservan las preferencias y los registros.' }
else { Write-Host 'Crossplay instalado. Abre el juego desde Steam y busca Crossplay en Escamazón.' }

