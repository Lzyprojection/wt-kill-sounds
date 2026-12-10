param(
    [string]$OutDir = '',
    [switch]$StopRunning,
    [int]$GameX = 200,
    [int]$GameY = 40,
    [int]$GameW = 1360,
    [int]$GameH = 860
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $root 'dev\overlay-shots' }
New-Item -ItemType Directory -Force $OutDir | Out-Null

$appExe = Join-Path $root 'WtKillSounds.exe'
if (-not (Test-Path $appExe)) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
}
$capture = Join-Path $root 'tools\capture.exe'
if (-not (Test-Path $capture)) {
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 "/out:$capture" `
        /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        (Join-Path $root 'tools\capture.cs')
    if ($LASTEXITCODE -ne 0) { throw 'capture tool compile failed' }
}

$running = @(Get-Process WtKillSounds -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    if ($StopRunning) {
        $running | Stop-Process -Force
        Start-Sleep -Milliseconds 800
    }
    else {
        throw 'WtKillSounds is already running (single-instance mutex); close it or pass -StopRunning'
    }
}

Add-Type -AssemblyName System.Windows.Forms
$primary = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$streamW = 480
$streamH = 270
$streamX = [Math]::Max(0, $primary.Right - $streamW - 120)
$streamY = [Math]::Max(0, $primary.Bottom - $streamH - 120)
$streamShotW = [Math]::Min($primary.Width, $streamW + 100)
$streamShotH = [Math]::Min($primary.Height, $streamH + 100)
$streamShotX = [Math]::Max(0, [Math]::Min($streamX - 50, $primary.Right - $streamShotW))
$streamShotY = [Math]::Max(0, [Math]::Min($streamY - 50, $primary.Bottom - $streamShotH))

$temp = Join-Path $env:TEMP ('wtk-e2e-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $temp | Out-Null

$dataDir = Join-Path $env:LOCALAPPDATA 'WtKillSounds'
$settingsPath = Join-Path $dataDir 'settings.json'
$logPath = Join-Path $dataDir 'log.txt'
$settingsBackup = $null
$logStart = 0

function Shot([string]$Name, [int]$x, [int]$y, [int]$w, [int]$h) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size $w, $h))
        $bmp.Save((Join-Path $OutDir $Name), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
    Write-Output ("captured " + $Name)
}

function LogTail {
    if (-not (Test-Path $logPath)) { return '' }
    $text = [System.IO.File]::ReadAllText($logPath)
    if ($text.Length -le $logStart) { return '' }
    return $text.Substring([int]$logStart)
}

function Wait-Log([string]$pattern, [int]$minCount = 1, [int]$timeoutMs = 20000) {
    $deadline = (Get-Date).AddMilliseconds($timeoutMs)
    while ((Get-Date) -lt $deadline) {
        $tail = LogTail
        if (([regex]::Matches($tail, $pattern)).Count -ge $minCount) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

$game = $null
$server = $null
$app = $null

try {
    $aces = Join-Path $temp 'aces.exe'
    & $csc /nologo /target:winexe /platform:x64 /codepage:65001 "/out:$aces" `
        /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        (Join-Path $root 'dev\fake-game.cs')
    if ($LASTEXITCODE -ne 0) { throw 'fake game compile failed' }

    $fakeServer = Join-Path $temp 'fake8111.exe'
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 "/out:$fakeServer" `
        /r:System.dll `
        (Join-Path $root 'dev\fake-8111.cs')
    if ($LASTEXITCODE -ne 0) { throw 'fake 8111 compile failed' }

    New-Item -ItemType Directory -Force $dataDir | Out-Null
    if (Test-Path $settingsPath) {
        $settingsBackup = Join-Path $temp 'settings.json.bak'
        Copy-Item $settingsPath $settingsBackup -Force
    }
    if (Test-Path $logPath) { $logStart = ([System.IO.File]::ReadAllText($logPath)).Length }

    $settings = @'
{
  "playerName": "TestPilot",
  "playMode": "sequence",
  "soundPaths": [],
  "soundVolumes": {},
  "bundledVolumes": [],
  "volume": 0,
  "onlyOwnKills": true,
  "enabled": true,
  "playDeathSound": true,
  "pitchStreak": false,
  "awardSoundsEnabled": false,
  "onlyOwnAwards": true,
  "autoCheckUpdates": false,
  "baseUrl": "http://127.0.0.1:8111",
  "pollMs": 300,
  "overlayEnabled": true,
  "overlayOpacity": 100,
  "overlayScale": 100,
  "streamEnabled": true,
  "streamX": __STREAM_X__,
  "streamY": __STREAM_Y__,
  "streamWidth": __STREAM_W__,
  "streamHeight": __STREAM_H__,
  "streamBackground": 0,
  "streamMode": 0
}
'@
    $settings = $settings.Replace('__STREAM_X__', [string]$streamX).Replace('__STREAM_Y__', [string]$streamY).Replace('__STREAM_W__', [string]$streamW).Replace('__STREAM_H__', [string]$streamH)
    [System.IO.File]::WriteAllText($settingsPath, $settings, (New-Object System.Text.UTF8Encoding $false))

    $game = Start-Process -FilePath $aces -ArgumentList '--focus' -PassThru
    Start-Sleep -Milliseconds 900
    $server = Start-Process -FilePath $fakeServer -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 300

    # The overlay normally follows the foreground window. The test machine is
    # headless, so keep it pinned to the game window for the capture.
    $env:WTK_OVERLAY_IGNORE_FOREGROUND = '1'
    try {
        $app = Start-Process -FilePath $appExe -PassThru
    }
    finally {
        Remove-Item Env:\WTK_OVERLAY_IGNORE_FOREGROUND -ErrorAction SilentlyContinue
    }

    if (-not (Wait-Log 'kill detected:' 1 25000)) { throw 'no kill detected in time' }
    Start-Sleep -Milliseconds 500
    Shot '8-e2e-kill.png' $GameX $GameY $GameW $GameH

    Wait-Log 'kill detected:' 2 8000 | Out-Null
    Start-Sleep -Milliseconds 500
    Shot '9-e2e-double.png' $GameX $GameY $GameW $GameH

    Wait-Log 'kill detected:' 3 8000 | Out-Null
    Start-Sleep -Milliseconds 500
    Shot '10-e2e-triple.png' $GameX $GameY $GameW $GameH
    Shot '13-stream-window.png' $streamShotX $streamShotY $streamShotW $streamShotH

    # First icon appears at +2 s and fades after 10 s: by now the plane icon
    # should be gone and the two tank icons shifted left.
    Start-Sleep -Milliseconds 8200
    Shot '11-e2e-expire.png' $GameX $GameY $GameW $GameH

    if (-not (Wait-Log 'death detected:' 1 20000)) { Write-Output 'warning: no death detected' }
    Start-Sleep -Milliseconds 350
    Shot '12-e2e-death.png' $GameX $GameY $GameW $GameH

    if ($game -ne $null -and -not $game.HasExited) { $game.Kill(); Start-Sleep -Milliseconds 900 }
    $app.Refresh()
    if ($app.MainWindowHandle -ne [IntPtr]::Zero) {
        & $capture $app.MainWindowHandle.ToString() (Join-Path $OutDir '12-app-ui.png') full
    }
}
finally {
    foreach ($p in @($app, $server, $game)) {
        if ($p -ne $null -and -not $p.HasExited) {
            try { $p.Kill() } catch { }
        }
    }
    Start-Sleep -Milliseconds 400
    if ($settingsBackup -ne $null -and (Test-Path $settingsBackup)) {
        Copy-Item $settingsBackup $settingsPath -Force
    }

    $logFile = Join-Path $dataDir 'log.txt'
    if (Test-Path $logFile) {
        Write-Output '--- log tail ---'
        Get-Content $logFile -Tail 20 | ForEach-Object { Write-Output $_ }
    }

    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
}
