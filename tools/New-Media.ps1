param([string]$FFmpeg, [string]$folder = "$PSScriptRoot/../../TestSuite/media")
$ErrorActionPreference = 'Stop'
if (!$FFmpeg) { $FFmpeg = (Get-Command ffmpeg.exe).Source }
New-Item -ItemType Directory -Force $folder | Out-Null
function New-UmbralSample($name, $options) {
    $path = Join-Path $folder "UmbralBridge-$name"
    if (!(Test-Path -LiteralPath $path)) {
        & $FFmpeg -nostdin -hide_banner -loglevel error -n @options -t 180 -metadata "title=UmbralBridge-$name" $path
        if ($LASTEXITCODE) { throw "Error generando $name" }
    }
    Get-Item $path | Select-Object Name,Length
}
New-UmbralSample 'Video.mp4' @('-f','lavfi','-i','testsrc=size=1280x720:rate=30','-an','-c:v','libx264','-threads','4','-preset','veryfast','-crf','24','-pix_fmt','yuv420p')
New-UmbralSample 'Audio.mp3' @('-f','lavfi','-i','sine=frequency=330:sample_rate=44100','-af','volume=0.025,afade=t=in:d=2,afade=t=out:st=178:d=2','-c:a','libmp3lame','-b:a','96k')
