@echo off
setlocal
cd /d "%~dp0" || exit /b 1
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set "test=%TEMP%\seat-lab-media-%RANDOM%-%RANDOM%"
if exist "%test%.exe" exit /b 1
if exist "%test%.obj" exit /b 1
cl /nologo /W4 /O2 /EHsc /std:c++17 /utf-8 /Fo"%test%.obj" /Fe"%test%.exe" MediaTests.cpp || exit /b 1
"%test%.exe"
set "result=%errorlevel%"
del "%test%.exe" "%test%.obj"
exit /b %result%
