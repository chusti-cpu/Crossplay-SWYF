[CmdletBinding()]
param(
    [string] $GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Scam With Your Friends',
    [switch] $English,
    [switch] $Uninstall
)
$ErrorActionPreference = 'Stop'
function Get-CrossplayText([string] $Spanish, [string] $Translation) {
    if ($English) { return $Translation }
    return $Spanish
}
if (!$PSBoundParameters.ContainsKey('GameDir') -and !(Test-Path -LiteralPath (Join-Path $GameDir 'Scam With Your Friends.exe'))) {
    Write-Host (Get-CrossplayText 'En Steam, abre las propiedades del juego y busca Archivos instalados > Explorar.' "In Steam, open game properties and select Installed Files > Browse.")
    $GameDir = (Read-Host (Get-CrossplayText 'Pega la ruta de la carpeta que se ha abierto' "Paste the path of the folder that opened")).Trim().Trim('"')
    if (!$GameDir) { return }
}
$GameDir = (Get-Item -LiteralPath $GameDir).FullName
$exe = Join-Path $GameDir 'Scam With Your Friends.exe'
if (-not [IO.File]::Exists($exe)) { throw (Get-CrossplayText "No se encuentra el juego en $GameDir. Indica su carpeta con -GameDir." "Game not found in $GameDir. Specify the game folder with -GameDir.") }
if (Get-Process -Name 'Scam With Your Friends' -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq $exe }) {
    throw (Get-CrossplayText 'Guarda la partida y cierra el juego antes de continuar.' "Save and close the game before continuing.")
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
        throw (Get-CrossplayText "Ruta inesperada o enlace en $key. No se ha modificado el juego." "Unexpected path or link at $key. No changes were made.")
    }
}
function Get-CrossplayHash([string] $Path) {
    if (![IO.File]::Exists($Path)) { return }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}
$owned = @{}
$previous = Get-CrossplayHash $manifest
if ($previous) {
    $record = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    if ($record.format -cne 'Crossplay-1') { throw (Get-CrossplayText "Registro desconocido en $manifest." "Unknown manifest format in $manifest.") }
    foreach ($entry in $record.files.PSObject.Properties) {
        if ($entry.Name -notin ($loader + $mod) -or $entry.Value -notmatch '^[0-9A-F]{64}$') {
            throw (Get-CrossplayText 'El registro de Crossplay no es válido.' "Invalid Crossplay installation record.")
        }
        $owned[$entry.Name] = $entry.Value
    }
} elseif ($Uninstall) {
    Write-Host (Get-CrossplayText 'No hay una instalación registrada de Crossplay en esta carpeta.' "No Crossplay installation found in this folder.")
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
            if ($key -in $mod) { throw (Get-CrossplayText "El archivo $key ha cambiado. Revísalo antes de desinstalar." "The file $key has changed. Check it before uninstalling.") }
            $keepLoader = $true
        }
    }
    if ($keepLoader) { Write-Host (Get-CrossplayText 'Se conserva BepInEx por otros archivos, ajustes o mods.' "Keeping BepInEx because other files, settings or mods are present.") }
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
        if (!$hash) { throw (Get-CrossplayText "Falta el archivo $source." "Missing file $source.") }
        $current = Get-CrossplayHash (Join-Path $GameDir $key)
        if ($current -and $current -ne $owned[$key]) {
            if ($key -in $loader -and $current -eq $hash) { continue }
            throw (Get-CrossplayText "Se ha encontrado un archivo ajeno o modificado en $key. Se cancela la instalación para conservarlo." "Unknown or modified file at $key. Installation stopped to preserve it.")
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
            if ($hash -ne $owned[$key]) { throw (Get-CrossplayText "Se ha modificado $key durante la operación." "The file $key changed during the operation.") }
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
if ($Uninstall) { Write-Host (Get-CrossplayText 'Crossplay desinstalado. Se conservan las preferencias y los registros.' "Crossplay removed. Preferences and logs were kept.") }
else { Write-Host (Get-CrossplayText 'Crossplay instalado. Abre el juego desde Steam y busca Crossplay en Escamazón.' "Crossplay installed. Launch the game from Steam and find Crossplay in Scamazon.") }


