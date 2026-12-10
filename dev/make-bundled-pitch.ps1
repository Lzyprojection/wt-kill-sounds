param(
    [string]$FfmpegDir = (Join-Path $env:TEMP 'ffmpeg-bin')
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$ffmpeg = Join-Path $FfmpegDir 'ffmpeg.exe'
$ffprobe = Join-Path $FfmpegDir 'ffprobe.exe'
if (-not (Test-Path $ffmpeg)) { throw "ffmpeg.exe not found in $FfmpegDir" }

$hasRubberband = (& $ffmpeg -hide_banner -filters 2>&1 | Select-String -SimpleMatch 'rubberband') -ne $null
Write-Output ("rubberband: " + $hasRubberband)

$sources = @(
    @{ Src = Join-Path $root 'assets\kill.m4a';  OutDir = Join-Path $root 'assets\pitch'  },
    @{ Src = Join-Path $root 'assets\kill2.m4a'; OutDir = Join-Path $root 'assets\pitch2' }
)

foreach ($item in $sources) {
    if (-not (Test-Path $item.Src)) { throw "missing source: $($item.Src)" }
    New-Item -ItemType Directory -Force -Path $item.OutDir | Out-Null

    $sampleRate = [int](& $ffprobe -v error -select_streams a:0 -show_entries stream=sample_rate -of csv=p=0 $item.Src)
    $duration = [double](& $ffprobe -v error -show_entries format=duration -of csv=p=0 $item.Src)
    Write-Output ("source {0}: {1} Hz, {2:0.000} s" -f (Split-Path $item.Src -Leaf), $sampleRate, $duration)

    for ($level = 1; $level -le 6; $level++) {
        $ratio = [Math]::Pow(2.0, ($level * 2.0) / 12.0)
        $target = Join-Path $item.OutDir ("p{0}.m4a" -f $level)
        if ($hasRubberband) {
            $r = $ratio.ToString('0.############', [System.Globalization.CultureInfo]::InvariantCulture)
            $filter = "rubberband=pitch=$r"
        } else {
            $atempo = (1.0 / $ratio).ToString('0.############', [System.Globalization.CultureInfo]::InvariantCulture)
            $asetrate = [int][Math]::Round([double]$sampleRate * $ratio)
            $filter = "asetrate={0},atempo={1},aresample={2}" -f $asetrate, $atempo, $sampleRate
        }
        & $ffmpeg -y -hide_banner -loglevel error -i $item.Src -af $filter -ar $sampleRate -ac 2 -c:a aac -b:a 160k $target
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed for $target" }

        $newDuration = [double](& $ffprobe -v error -show_entries format=duration -of csv=p=0 $target)
        $delta = [Math]::Abs($newDuration - $duration)
        Write-Output ("  p{0}: x{1:0.0000} -> {2:N0} bytes, {3:0.000} s (delta {4:0.000})" -f `
            $level, $ratio, (Get-Item $target).Length, $newDuration, $delta)
        if ($delta -gt 0.05) { throw "duration drift too large for $target" }
    }
}
