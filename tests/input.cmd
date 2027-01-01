@echo off
setlocal
cd /d "%~dp0..\src" || exit /b 1
set "test=%TEMP%\seat-input-%RANDOM%-%RANDOM%.exe"
if exist "%test%" exit /b 1
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /codepage:65001 /platform:x64 /main:InputTests /out:"%test%" ^
    /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll /r:System.Security.dll ^
    Locale.cs SetupStrings.cs DesignStrings.cs ControlStrings.cs TrayStrings.cs SeatTray.cs SharedInput.cs SeatApps.cs SeatLab.cs SeatService.cs SeatLink.cs SeatInput.cs SeatDoor.cs SeatPause.cs Session.cs UsbDevice.cs ..\tests\InputTests.cs || exit /b 1
"%test%"
set "result=%errorlevel%"
del "%test%"
exit /b %result%
