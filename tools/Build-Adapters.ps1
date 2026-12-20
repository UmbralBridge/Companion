# Local build from a reviewed SDK checkout or an already prepared bundle.
param(
    [string]$Source = "$PSScriptRoot/../../Adapters",
    [string]$Bundle,
    [string]$LiveVlcFixture,
    [string]$LiveAudioFixture,
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$previousAudio = $env:UMBRAL_VLC_AUDIO_FIXTURE
$previous = $env:UMBRAL_VLC_FIXTURE
Push-Location "$PSScriptRoot/.."
try {
    if (!$Bundle) {
        $expected = (Get-Content "$PSScriptRoot/Adapters.commit" -Raw).Trim()
        if ((git -C $Source rev-parse HEAD) -cne $expected -or (git -C $Source status --porcelain)) {
            throw 'Use the reviewed, clean Adapters commit or provide a trusted -Bundle.'
        }
        & "$Source/Build-Bundle.ps1"
        if ($LASTEXITCODE) { throw 'Bundle preparation failed' }
        $Bundle = "$Source/tests/obj/adapter-bundle-v1"
    }
    $dir = (Resolve-Path $Bundle).Path
    foreach ($asset in 'UmbralBridge.AdapterSdk.dll','Worker/UmbralBridge.AdapterHost.exe','Worker/wasmtime.dll','vlc.json') {
        if (!(Test-Path "$dir/$asset" -PathType Leaf)) { throw "Missing $asset" }
    }
    if ($PrepareOnly) { return }
    dotnet build src/UmbralBridge.WinUI -c Release "-p:AdapterBundle=$dir" -p:RestoreLockedMode=true
    if ($LASTEXITCODE) { throw 'WinUI build failed' }
    $env:UMBRAL_VLC_FIXTURE = if ($LiveVlcFixture) { (Resolve-Path $LiveVlcFixture).Path } else { $null }
    if ($LiveAudioFixture -and !$LiveVlcFixture) { throw 'Mixed mode also requires -LiveVlcFixture' }
    $env:UMBRAL_VLC_AUDIO_FIXTURE = if ($LiveAudioFixture) { (Resolve-Path $LiveAudioFixture).Path } else { $null }
    dotnet test --project tests/UmbralBridge.Tests -c Release "-p:AdapterBundle=$dir" --filter-class '*AdapterCatalogTests' --filter-class '*VlcAdapterTests'
    if ($LASTEXITCODE) { throw 'Adapter tests failed' }
} finally {
    $env:UMBRAL_VLC_FIXTURE = $previous
    $env:UMBRAL_VLC_AUDIO_FIXTURE = $previousAudio
    Pop-Location
}
