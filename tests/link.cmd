@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "rdp=%~dp0..\freerdp"
if not exist "%rdp%\dist\lib\freerdp3.lib" (
    echo Build the patched FreeRDP libraries first.
    exit /b 1
)
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set "test=%TEMP%\seat-lab-link-%RANDOM%-%RANDOM%"
if exist "%test%.exe" exit /b 1
set "PATH=%rdp%\dist\bin;%rdp%\ssl\bin;%PATH%"
cl /nologo /D_CRT_SECURE_NO_WARNINGS /W3 /wd4081 /O2 /MD /EHsc /std:c++17 /utf-8 /Fo"%test%.obj" /Fe"%test%.exe" /I"%rdp%\dist\include\freerdp3" /I"%rdp%\dist\include\winpr3" /I"%rdp%\ssl\include" LinkTests.cpp /link /IMPLIB:"%test%.lib" /LIBPATH:"%rdp%\dist\lib" freerdp3.lib winpr3.lib freerdp-client3.lib winmm.lib || exit /b 1
"%test%.exe"
set "result=%errorlevel%"
del "%test%.exe" "%test%.obj" "%test%.lib" "%test%.exp"
exit /b %result%
