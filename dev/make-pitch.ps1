param(
    [string]$FfmpegDir = 'E:\deepseek\wt\WtKillSounds\dev\ffmpeg'
)

$ErrorActionPreference = 'Stop'
$root = 'E:\deepseek\wt\WtKillSounds'
$src = Join-Path $root 'assets\kill.m4a'
$outDir = Join-Path $root 'assets\pitch'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$ffmpeg = (Get-ChildItem $FfmpegDir -Recurse -Filter 'ffmpeg.exe' | Select-Object -First 1).FullName
$ffprobe = (Get-ChildItem $FfmpegDir -Recurse -Filter 'ffprobe.exe' | Select-Object -First 1).FullName
if (-not $ffmpeg) { throw 'ffmpeg.exe not found' }

$sampleRate = & $ffprobe -v error -select_streams a:0 -show_entries stream=sample_rate -of csv=p=0 $src
$duration = & $ffprobe -v error -show_entries format=duration -of csv=p=0 $src
Write-Output ("source: {0} Hz, {1} s" -f $sampleRate, $duration)

$hasRubberband = (& $ffmpeg -hide_banner -filters 2>&1 | Select-String -SimpleMatch 'rubberband') -ne $null
Write-Output ("rubberband filter: " + $hasRubberband)

for ($level = 1; $level -le 6; $level++) {
    $ratio = [Math]::Pow(2.0, ($level * 2.0) / 12.0)
    $target = Join-Path $outDir ("p{0}.m4a" -f $level)
    if ($hasRubberband) {
        $filter = "rubberband=pitch={0}" -f $ratio.ToString('0.############', [System.Globalization.CultureInfo]::InvariantCulture)
    } else {
        $atempo = (1.0 / $ratio).ToString('0.############', [System.Globalization.CultureInfo]::InvariantCulture)
        $asetrate = [int][Math]::Round([double]$sampleRate * $ratio)
        $filter = "asetrate={0},atempo={1},aresample={2}" -f $asetrate, $atempo, $sampleRate
    }
    & $ffmpeg -y -hide_banner -loglevel error -i $src -af $filter -ar $sampleRate -ac 2 -c:a aac -b:a 128k $target
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed for level $level" }
    $newDuration = & $ffprobe -v error -show_entries format=duration -of csv=p=0 $target
    Write-Output ("p{0}: x{1:0.0000} -> {2:N0} bytes, duration {3} s" -f $level, $ratio, (Get-Item $target).Length, $newDuration)
}
