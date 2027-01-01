@echo off
setlocal
cd /d "%~dp0src"
if not exist ..\dist mkdir ..\dist
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%i"
set "CARGO_TARGET_DIR=%~dp0rust\target"
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
where cargo.exe >nul 2>nul || (echo Install the x64 MSVC Rust toolchain and add Cargo to PATH. & exit /b 1)
cargo build --manifest-path "..\rust\Cargo.toml" --release --locked --offline || exit /b 1
copy /y "..\rust\target\release\seatlab.dll" "..\dist\seatlab.dll" >nul || exit /b 1
cl /nologo /D_CRT_SECURE_NO_WARNINGS /W4 /EHsc /std:c++17 /O2 /MT /utf-8 /Fo%TEMP%\ /Fe..\dist\seatview.exe seatview.cpp seatsound.cpp windowsapp.lib ole32.lib avrt.lib user32.lib dxgi.lib d3d11.lib dxguid.lib winmm.lib advapi32.lib d3dcompiler.lib shlwapi.lib dwmapi.lib /link /SUBSYSTEM:WINDOWS /ENTRY:wmainCRTStartup || exit /b 1
set rdp=%~dp0freerdp
cl /nologo /LD /D_CRT_SECURE_NO_WARNINGS /W3 /wd4081 /EHsc /std:c++17 /O2 /MD /utf-8 /I"%rdp%\dist\include\freerdp3" /I"%rdp%\dist\include\winpr3" /I"%rdp%\ssl\include" /Fo%TEMP%\ /Fe..\dist\seatlink.dll seatlink.cpp /link /IMPLIB:%TEMP%\seatlink.lib /LIBPATH:"%rdp%\dist\lib" freerdp3.lib winpr3.lib freerdp-client3.lib winmm.lib || exit /b 1
copy /y "%rdp%\dist\bin\*.dll" ..\dist >nul || exit /b 1
copy /y "%rdp%\ssl\bin\*.dll" ..\dist >nul || exit /b 1
cl /nologo /D_CRT_SECURE_NO_WARNINGS /EHsc /std:c++17 /O2 /MT /utf-8 /Fo%TEMP%\ /Fe..\dist\seateye.exe seateye.cpp user32.lib gdi32.lib dwmapi.lib winmm.lib /link /SUBSYSTEM:WINDOWS /ENTRY:mainCRTStartup || exit /b 1
set csc=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set opt=/nologo /optimize+ /nowarn:0649 /utf8output /codepage:65001 /platform:x64 /target:winexe /win32icon:seat.ico /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll /r:System.Security.dll
set seat=Version.cs Locale.cs SetupStrings.cs DesignStrings.cs ControlStrings.cs TrayStrings.cs SeatTray.cs SharedInput.cs SeatApps.cs SeatLab.cs SeatService.cs SeatLink.cs SeatInput.cs SeatDoor.cs SeatPause.cs Session.cs UsbDevice.cs
%csc% %opt% /out:..\dist\SeatLab.exe %seat% || exit /b 1
set ui=LanguagePicker.cs SeatSetup.cs SeatDesign.cs PanelHost.cs PanelSave.cs ControlCenter.cs ControlClient.cs %seat%
copy /y ..\THIRD-PARTY.txt ..\dist >nul || exit /b 1
copy /y ..\LICENSE ..\dist >nul || exit /b 1
%csc% %opt% /define:CONTROL /main:ControlCenter /r:System.IO.Compression.dll /out:..\dist\SecondSeat.exe %ui% || exit /b 1
set setup=%opt% /define:SETUP /main:Setup /win32manifest:setup.manifest /r:System.IO.Compression.dll %ui%
%csc% /out:..\dist\Setup.exe %setup% || exit /b 1
%WINDIR%\System32\tar.exe -a -cf %TEMP%\seatlab-dist.zip -C ..\dist . || exit /b 1
%csc% /out:..\SecondSeatSetup.exe /resource:%TEMP%\seatlab-dist.zip,dist %setup% || exit /b 1
%csc% %opt% /main:LabPreview /r:System.IO.Compression.dll /out:..\SecondSeatPreview.exe %ui% || exit /b 1
echo BUILT
