[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$helper = Join-Path $root 'dist\Crossplay\Crossplay.Capture.exe'
if (!(Test-Path -LiteralPath $helper)) { throw 'Ejecuta Build.ps1 antes de la prueba.' }
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc = "$vs\MSBuild\Current\Bin\Roslyn\csc.exe"
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('CrossplayTest-' + [guid]::NewGuid().ToString('N'))
New-Item $tmp -ItemType Directory | Out-Null
try {
    # Mantener EnumWindows real y limitar la lectura de títulos al proceso sintético.
    $src = Get-Content -LiteralPath "$root\plugin\WindowCapture.cs" -Encoding UTF8 -Raw
    $hook = 'if (GetWindowText(hwnd, buffer, buffer.Capacity) <= 0)'
    if (!$src.Contains($hook)) { throw 'Ha cambiado el selector. Revisa el filtro de privacidad de la prueba.' }
    $src = $src.Replace($hook, 'if (pid != global::ManagedCapture.TargetPid) return true; ' + $hook)
    [IO.File]::WriteAllText("$tmp\WindowCapture.cs", $src)
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 "/out:$tmp\ManagedCapture.exe" "$PSScriptRoot\ManagedCapture.cs" "$tmp\WindowCapture.cs"
    if ($LASTEXITCODE) { throw 'Error al compilar la prueba de captura.' }
    & "$tmp\ManagedCapture.exe" $helper
    if ($LASTEXITCODE) { throw 'Fallo en la prueba de captura.' }
} finally {
    Remove-Item -LiteralPath "$tmp\WindowCapture.cs","$tmp\ManagedCapture.exe" -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
}
