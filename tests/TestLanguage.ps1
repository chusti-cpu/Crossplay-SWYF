$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$tmp = Join-Path "$root\.tools" ('languages-' + [guid]::NewGuid().ToString('N'))
New-Item $tmp -ItemType Directory | Out-Null
Copy-Item "$root\.tools\bep\BepInEx\core\*.dll" $tmp
& "$vs\MSBuild\Current\Bin\Roslyn\csc.exe" /nologo /codepage:65001 "/reference:$tmp\BepInEx.dll" "/out:$tmp\languages.exe" "$root\plugin\Language.cs" "$PSScriptRoot\TestLanguage.cs"
if ($LASTEXITCODE) {throw 'Compilation failed'}
& "$tmp\languages.exe" $tmp
if ($LASTEXITCODE) {throw 'Language test failed'}
