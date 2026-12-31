@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "rdp=%~dp0..\freerdp"
if not exist "%rdp%\dist\lib\winpr3.lib" (
    echo Build the patched FreeRDP libraries first.
    exit /b 1
)
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set "test=%TEMP%\seat-pools-%RANDOM%-%RANDOM%"
if exist "%test%.exe" exit /b 1
set "PATH=%rdp%\dist\bin;%rdp%\ssl\bin;%PATH%"
cl /nologo /W3 /wd4081 /O1 /MD /EHsc /std:c++17 /utf-8 /Fo"%test%.obj" /Fe"%test%.exe" /I"%rdp%\dist\include\winpr3" PoolTests.cpp /link /LIBPATH:"%rdp%\dist\lib" winpr3.lib || exit /b 1
"%test%.exe"
set "result=%errorlevel%"
del "%test%.exe" "%test%.obj"
exit /b %result%
