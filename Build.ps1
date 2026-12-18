[CmdletBinding()]
param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Scam With Your Friends',
    [switch]$SkipNative
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDir 'Scam With Your Friends_Data\Managed'
$output = Join-Path $PSScriptRoot 'dist\Crossplay'
$tools = Join-Path $PSScriptRoot '.tools'
$bep = Join-Path $tools 'bep'
$version = '5.4.23.6'
$hash = '6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755'
if (!(Test-Path -LiteralPath "$managed\Assembly-CSharp.dll")) { throw "No se encuentra el juego en $GameDir" }
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc = "$vs\MSBuild\Current\Bin\Roslyn\csc.exe"
if (!(Test-Path -LiteralPath $csc)) { throw 'Faltan MSBuild y Roslyn de Visual Studio Build Tools.' }
New-Item $output,$tools -ItemType Directory -Force | Out-Null
if (!(Test-Path -LiteralPath "$bep\BepInEx\core\BepInEx.dll")) {
    $zip = Join-Path $tools 'bep.zip'
    Invoke-WebRequest "https://github.com/BepInEx/BepInEx/releases/download/v$version/BepInEx_win_x64_$version.zip" -OutFile $zip -UseBasicParsing
    if ((Get-FileHash -LiteralPath $zip).Hash -ne $hash) { throw 'El SHA256 de BepInEx no coincide.' }
    Expand-Archive -LiteralPath $zip -DestinationPath $bep -Force
}
if (!$SkipNative) {
    & "$PSScriptRoot\helper\build.cmd"
    if ($LASTEXITCODE) { throw 'Error al compilar el capturador.' }
}
$assemblies = 'mscorlib','System','System.Core','netstandard','UnityEngine','UnityEngine.CoreModule',
    'UnityEngine.UIElementsModule','UnityEngine.TextRenderingModule','UnityEngine.UIModule','UnityEngine.IMGUIModule','Assembly-CSharp','ScriptsAssDef','Unity.WebRTC','UnityEngine.AudioModule','Unity.Collections','Mirror','Unity.InputSystem'
$refs = @($assemblies | ForEach-Object { "/reference:$managed\$_.dll" })
$refs += "/reference:$bep\BepInEx\core\BepInEx.dll","/reference:$bep\BepInEx\core\0Harmony.dll"
$sources = @(Get-ChildItem -LiteralPath "$PSScriptRoot\plugin" -Filter '*.cs' | Select-Object -ExpandProperty FullName)
& $csc /noconfig /nostdlib+ /nologo /target:library /langversion:latest /optimize+ /deterministic+ /utf8output /codepage:65001 "/out:$output\Crossplay.dll" $refs $sources
if ($LASTEXITCODE) { throw 'Error al compilar Crossplay.' }
Copy-Item -LiteralPath "$PSScriptRoot\plugin\Crossplay.svg","$PSScriptRoot\helper\bin\Crossplay.Capture.exe" -Destination $output
Get-ChildItem -LiteralPath $output | Format-Table Name,Length
