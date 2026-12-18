$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot 'Crossplay-Jugadores.zip'
$archive = [IO.Compression.ZipFile]::Open("$path.tmp",[IO.Compression.ZipArchiveMode]::Create)
try {
    function Add-CrossplayEntry($source,$dest) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $PSScriptRoot $source),$dest)
    }
    Add-CrossplayEntry 'LICENSE' 'LICENSE.txt'
    Add-CrossplayEntry 'LEEME.txt' 'LEEME.txt'
    Add-CrossplayEntry 'README-EN.txt' 'README-EN.txt'
    foreach ($cmd in 'Instalar.cmd','Desinstalar.cmd','Install.cmd','Uninstall.cmd') {
        $writer = [IO.StreamWriter]::new($archive.CreateEntry($cmd).Open(),[Text.Encoding]::ASCII)
        try {
            $text = Get-Content -LiteralPath (Join-Path $PSScriptRoot $cmd) -Raw
            $writer.Write($text.Replace('%~dp0Instalar.ps1','%~dp0Datos\Instalar.ps1'))
        } finally { $writer.Dispose() }
    }
    Add-CrossplayEntry 'Instalar.ps1' 'Datos/Instalar.ps1'
    foreach ($folder in 'dist\Crossplay','.tools\bep') {
        foreach ($file in Get-ChildItem (Join-Path $PSScriptRoot $folder) -File -Recurse -Force) {
            $name = $file.FullName.Substring($PSScriptRoot.Length+1)
            Add-CrossplayEntry $name ('Datos/'+$name.Replace('\','/'))
        }
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath "$path.tmp" -Destination $path -Force


