param([string]$OutFile = '')

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$work = Join-Path $env:TEMP 'wtk-apply-test'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Path $work | Out-Null

if ([string]::IsNullOrWhiteSpace($OutFile)) { $OutFile = Join-Path $env:TEMP 'WtKillSounds-applytest.exe' }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1') -OutFile $OutFile

$dummy = Join-Path $root 'dev\dummy-app.cs'
$target = Join-Path $work 'target.exe'
$new = Join-Path $work 'new.exe'
& $csc /nologo /target:winexe "/out:$target" $dummy | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'dummy target compile failed' }
& $csc /nologo /target:winexe "/out:$new" $dummy | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'dummy new compile failed' }

# Stand-in for the running application: the updater waits for this PID.
$sleeper = Start-Process powershell -ArgumentList '-NoProfile', '-Command', 'Start-Sleep -Seconds 3' -PassThru -WindowStyle Hidden

$arguments = @(
    '--apply-update',
    ('"' + $new + '"'),
    ('"' + $target + '"'),
    $sleeper.Id.ToString()
)
$apply = Start-Process $OutFile -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden

Start-Sleep -Milliseconds 800
$sameHash = (Get-FileHash $target).Hash -eq (Get-FileHash $new).Hash
$started = Test-Path (Join-Path $work 'started.txt')
$updateDir = Join-Path $env:TEMP 'WtKillSounds-update'
$leftover = @()
if (Test-Path $updateDir) {
    $leftover = Get-ChildItem $updateDir -File |
        Where-Object { $_.Name -notlike 'WtKillSounds-updater-*.exe' } |
        Select-Object -ExpandProperty Name
}

try { if (-not $sleeper.HasExited) { $sleeper | Stop-Process -Force } } catch { }

$ok = ($apply.ExitCode -eq 0) -and $sameHash -and $started -and ($leftover.Count -eq 0)
"applyExit=$($apply.ExitCode) sameHash=$sameHash restarted=$started leftovers=$($leftover -join ',')"
if ($ok) { 'PASS' } else { 'FAIL'; exit 1 }

Remove-Item $work -Recurse -Force
if (Test-Path $updateDir) { Remove-Item $updateDir -Recurse -Force }
