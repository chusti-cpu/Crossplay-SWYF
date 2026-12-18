# Solo usa dos ventanas de prueba propias, sin tocar las ventanas del usuario.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$helper = Join-Path $PSScriptRoot 'bin\Crossplay.Capture.exe'
$test = Join-Path $PSScriptRoot 'bin\TestCapture.exe'
if (!(Test-Path -LiteralPath $helper)) { throw 'Compila primero con helper\build.cmd.' }
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$test" "$PSScriptRoot\TestCapture.cs"
if ($LASTEXITCODE) { throw 'Error al compilar la prueba.' }
& $test $helper
if ($LASTEXITCODE) { throw 'Fallo en la prueba de parada.' }
& $test $helper closed
if ($LASTEXITCODE) { throw 'Fallo en la prueba de cierre de ventana.' }
