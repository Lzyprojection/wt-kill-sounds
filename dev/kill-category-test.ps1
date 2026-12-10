param([switch]$Restart)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$node = $env:WTK_NODE
if ([string]::IsNullOrWhiteSpace($node)) {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $node = $cmd.Source }
}
if ([string]::IsNullOrWhiteSpace($node)) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\nodejs\node.exe'),
        (Join-Path $env:ProgramFiles 'nodejs\node.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { $node = $candidate; break }
    }
}
if ([string]::IsNullOrWhiteSpace($node) -or -not (Test-Path $node)) {
    throw "node not found; put node on PATH or set WTK_NODE to node.exe"
}

$exe = Join-Path $env:TEMP 'WtKillSounds-category-test.exe'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1') -OutFile $exe

$wasRunning = @(Get-Process WtKillSounds -ErrorAction SilentlyContinue)
if ($wasRunning.Count -gt 0) {
    $wasRunning | Stop-Process -Force
    Start-Sleep -Milliseconds 700
}

$data = Join-Path $env:LOCALAPPDATA 'WtKillSounds'
$settings = Join-Path $data 'settings.json'
$logPath = Join-Path $data 'log.txt'
$backup = Join-Path $env:TEMP 'wtk-category-settings-backup.json'
if (Test-Path $settings) { Copy-Item $settings $backup -Force }

$test = [ordered]@{
    playerName        = '玩家甲'
    playMode          = 'sequence'
    soundPaths        = @()
    volume            = 0
    onlyOwnKills      = $true
    enabled           = $true
    playDeathSound    = $false
    pitchStreak       = $false
    awardSoundsEnabled = $false
    onlyOwnAwards     = $true
    baseUrl           = 'http://127.0.0.1:18114'
    pollMs            = 200
}
New-Item -ItemType Directory -Force -Path $data | Out-Null
$test | ConvertTo-Json | Set-Content -Path $settings -Encoding UTF8

$startLen = if (Test-Path $logPath) { (Get-Item $logPath).Length } else { 0 }

$server = Start-Process -FilePath $node -ArgumentList (Join-Path $root 'dev\award-fake-server.cjs') -PassThru -WindowStyle Hidden
Start-Sleep -Milliseconds 900
$app = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 7
if (-not $app.HasExited) { $app | Stop-Process -Force }
Start-Sleep -Milliseconds 500
if (-not $server.HasExited) { $server | Stop-Process -Force -ErrorAction SilentlyContinue }

$tail = ''
if (Test-Path $logPath) {
    $bytes = [System.IO.File]::ReadAllBytes($logPath)
    if ($bytes.Length -gt $startLen) {
        $slice = New-Object byte[] ($bytes.Length - $startLen)
        [Array]::Copy($bytes, $startLen, $slice, 0, $slice.Length)
        $tail = [System.Text.Encoding]::UTF8.GetString($slice)
    }
}
$lines = $tail -split "`n"

$missile = @($lines | Where-Object { $_ -match 'special kill detected \(missile\)' }).Count
$ai = @($lines | Where-Object { $_ -match 'special kill detected \(ai\)' }).Count
$normal = @($lines | Where-Object { $_ -match 'kill detected:' }).Count
$aiNormal = @($lines | Where-Object { $_ -match 'kill detected:.*Howitzer' }).Count
$strangerAi = @($lines | Where-Object { $_ -match 'BTR-152A' }).Count
$awards = @($lines | Where-Object { $_ -match 'award detected' }).Count

$tail.Trim()
"missile=$missile ai=$ai normal=$normal aiNormal=$aiNormal strangerAi=$strangerAi awards=$awards"

if ($backup -and (Test-Path $backup)) { Copy-Item $backup $settings -Force }

if ($Restart -and $wasRunning.Count -gt 0) { Start-Process -FilePath (Join-Path $root 'WtKillSounds.exe') }

$ok = ($missile -eq 1) -and ($ai -eq 1) -and ($normal -eq 1) -and ($aiNormal -eq 0) -and ($awards -eq 3)
if ($ok) { 'PASS' } else { 'FAIL'; exit 1 }
