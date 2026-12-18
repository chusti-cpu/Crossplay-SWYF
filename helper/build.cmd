@echo off
setlocal
pushd "%~dp0"
if not defined VSCMD_VER (
    for /f "usebackq tokens=*" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%I"
)
if defined VSROOT call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" >nul
if not defined VSCMD_VER (
    echo Se requiere Visual Studio Build Tools con C++ x64 y Windows SDK 10.0.19041 o posterior.
    exit /b 1
)
if not exist bin mkdir bin
cl.exe /nologo /std:c++20 /permissive- /utf-8 /O2 /EHsc /MT /W4 /Fo:bin\Capture.obj /Fe:bin\Crossplay.Capture.exe Capture.cpp /link /SUBSYSTEM:WINDOWS /MACHINE:X64 /OPT:REF /OPT:ICF windowsapp.lib d3d11.lib d2d1.lib user32.lib shell32.lib
set "result=%ERRORLEVEL%"
popd
exit /b %result%
