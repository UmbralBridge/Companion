# Run from an interactive, unlocked desktop. Use a separate test playlist/profile.
param(
    [ValidateSet('music','video','both')] [string]$Mode = 'both',
    [string]$Fixtures = "$PSScriptRoot\..\..\TestSuite\media",
    [string]$VLC = "$env:ProgramFiles\VideoLAN\VLC\vlc.exe",
    [string]$Foobar,
    [switch]$ObserveOnly,
    [switch]$Control,
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$previousControl = $env:UMBRAL_TEST_CONTROL
$previous = $env:UMBRAL_MEDIA_TEST
Push-Location "$PSScriptRoot\.."
try {
    if (!$NoBuild) {
        dotnet build tests/UmbralBridge.Tests -c Release
        if ($LASTEXITCODE) { throw 'Build failed' }
    }
    if (!$ObserveOnly) {
        if (Get-Process -Name vlc,foobar2000 -ErrorAction SilentlyContinue) {
            throw 'Close any existing VLC and foobar2000 instances or use -ObserveOnly.'
        }
        if ($Mode -ne 'music') {
            $movie = (Resolve-Path -LiteralPath "$Fixtures\UmbralBridge-Video.mp4").Path
            $VLC = (Resolve-Path -LiteralPath $VLC).Path
        }
        if ($Mode -ne 'video') {
            $song = (Resolve-Path -LiteralPath "$Fixtures\UmbralBridge-Audio.mp3").Path
            $options = '/command:"New playlist" /immediate /add "' + $song + '"'
            $package = if (!$Foobar) { Get-AppxPackage Resolute.foobar2000modern }
            if ($package) {
                # Pass CLI arguments through the Store package's registered entry point.
                if (!('UmbralFixtureLauncher' -as [type])) {
                    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class UmbralFixtureLauncher {
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint pid);
    }
    public static void Play(string args) {
        var type = Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"));
        var manager = (IApplicationActivationManager)Activator.CreateInstance(type);
        uint pid;
        manager.ActivateApplication("Resolute.foobar2000modern_cg7j1awqsza28!foobar2000", args, 0, out pid);
    }
}
'@
                }
                [UmbralFixtureLauncher]::Play($options)
            } else {
                if (!$Foobar) { $Foobar = "$env:ProgramFiles\foobar2000\foobar2000.exe" }
                Start-Process -FilePath $Foobar -ArgumentList $options
            }
            Start-Sleep -Seconds 3
            if ($package) { [UmbralFixtureLauncher]::Play('/play') }
            else { Start-Process -FilePath $Foobar -ArgumentList '/play' }
            Start-Sleep -Seconds 2
        }
        if ($Mode -ne 'music') {
            Start-Process -FilePath $VLC -ArgumentList ('--no-one-instance --play-and-exit --no-repeat --no-loop "' + $movie + '"')
        }
    }
    $env:UMBRAL_MEDIA_TEST = $Mode
    $env:UMBRAL_TEST_CONTROL = if ($Control) { "1" } else { "0" }
    dotnet test --project tests/UmbralBridge.Tests -c Release --no-build --output Detailed --filter-class '*LiveMediaTests'
    if ($LASTEXITCODE) { throw 'Live media test failed' }
}
finally {
    $env:UMBRAL_MEDIA_TEST = $previous
    $env:UMBRAL_TEST_CONTROL = $previousControl
    Pop-Location
}
