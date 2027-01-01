# Use 64-bit Windows PowerShell. No installation, logon or service operations.
param([switch]$ExpectStableRunning)
$ProjectFolder = Join-Path $PSScriptRoot '..'

$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $ProjectFolder).Path
$dist = Join-Path $folder 'dist'
$installer = Join-Path $folder 'SecondSeatLabSetup.exe'
$setupAssembly = [Reflection.Assembly]::LoadFrom($installer)
Add-Type -AssemblyName System.IO.Compression
$payload = $setupAssembly.GetManifestResourceStream('dist')
if (!$payload) { throw 'No embedded distribution found' }
$archive = [IO.Compression.ZipArchive]::new($payload, [IO.Compression.ZipArchiveMode]::Read)
$checkedFiles = @{}
try {
    foreach ($entry in $archive.Entries) {
        if (!$entry.Name) { continue }
        $relative = $entry.FullName -replace '^\./',''
        if ($entry.Name -ne $relative -or $checkedFiles.ContainsKey($entry.Name)) { throw "Unexpected entry $relative" }
        $stream = $entry.Open()
        try { $inside = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        $onDisk = (Get-FileHash -LiteralPath (Join-Path $dist $entry.Name)).Hash
        if ($inside -ne $onDisk) { throw "Payload mismatch for $relative" }
        $checkedFiles.Add($relative, $inside)
    }
} finally { $archive.Dispose(); $payload.Dispose() }
if ($checkedFiles.Count -ne @(Get-ChildItem -LiteralPath $dist -File).Count) { throw 'Payload file count mismatch' }
if ($checkedFiles.Count -ne 24 -or $checkedFiles.ContainsKey('Seat.exe')) { throw 'Unexpected Lab distribution' }
foreach ($required in 'LICENSE','THIRD-PARTY.txt','SeatLab.exe','SeatLabControl.exe','seatlab.dll','seatlink.dll','seatview.exe','seateye.exe','Setup.exe','freerdp3.dll','freerdp-client3.dll','winpr3.dll','libz.dll') {
    if (!$checkedFiles.ContainsKey($required)) { throw "Missing $required" }
}
Write-Output "Verified $($checkedFiles.Count) embedded files against dist"

Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
public static class SeatLoaderCheck {
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
    [DllImport("kernel32", CharSet=CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32", CharSet=CharSet.Ansi, ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr module);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr VersionFn();
    public static string Version(string directory) {
        var link = LoadLibraryEx(Path.Combine(directory, "seatlink.dll"), IntPtr.Zero, 0x900);
        if (link == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            if (GetProcAddress(link, "LinkOpen") == IntPtr.Zero) throw new Exception("Missing LinkOpen");
            var version = GetProcAddress(GetModuleHandle("freerdp3.dll"), "freerdp_get_version_string");
            if (version == IntPtr.Zero) throw new Exception("Missing FreeRDP version export");
            return Marshal.PtrToStringAnsi(((VersionFn)Marshal.GetDelegateForFunctionPointer(version, typeof(VersionFn)))());
        } finally { FreeLibrary(link); }
    }
}
'@
$rdpVersion = [SeatLoaderCheck]::Version($dist)
if ($rdpVersion -notlike '3.35.1*') { throw "Unexpected FreeRDP version $rdpVersion" }
Write-Output "Native client successfully loaded FreeRDP $rdpVersion"
$app = [Reflection.Assembly]::LoadFrom((Join-Path $dist 'SeatLab.exe'))
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$rust = $app.GetType('UserServices',$true)
$empty = [object[]]@([uint32]0,[uint32]0)
if($rust.GetMethod('LabChildLogon',$flags).Invoke($null,$empty) -ne 0){throw 'Invalid target accepted'}
if($rust.GetMethod('LabInstanceSuffix',$flags).Invoke($null,[object[]]@([uint32]0,[uint32]0,[uint64]0)) -ne 0){throw 'Invalid suffix accepted'}
$module = [Diagnostics.Process]::GetCurrentProcess().Modules | Where-Object ModuleName -eq 'seatlab.dll'
if (!$module -or $module.FileName -ne (Join-Path $dist 'seatlab.dll')) {throw 'Expected the packaged Rust DLL'}
'Lab runtime successfully called both read-only Rust exports.'
if ($ExpectStableRunning) {
    $method = $setupAssembly.GetType('LabIsolation',$true).GetMethod('RequireExclusive',$flags)
    $arguments = [object[]]::new(1)
    $arguments[0]=[string[]]@()
    try { $method.Invoke($null,$arguments); throw 'Expected to block concurrent use' }
    catch {
        if ($_.Exception.GetBaseException().Message -notlike 'Close the regular seat*') { throw }
        'Concurrent use correctly blocked. The regular service was only queried.'
    }
}
Get-FileHash -LiteralPath $installer | Select-Object -ExpandProperty Hash
