param([string]$Notes = '', [string]$Version = '')

$ErrorActionPreference = 'Stop'

$app = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$dist = Join-Path $app 'dist'
$release = Join-Path $dist 'WtKillSounds'

if ([string]::IsNullOrWhiteSpace($Version)) {
    $assembly = Get-Content (Join-Path $app 'src\AssemblyInfo.cs') -Raw
    $match = [regex]::Match($assembly, 'AssemblyVersion\("([0-9]+)\.([0-9]+)\.([0-9]+)')
    if (-not $match.Success) { throw 'cannot read version from src\AssemblyInfo.cs' }
    $Version = "$($match.Groups[1].Value).$($match.Groups[2].Value).$($match.Groups[3].Value)"
}

# Start from a clean staging folder so a fresh clone publishes the same zip
# as a machine that has released before.
if (Test-Path $release) { Remove-Item $release -Recurse -Force }
New-Item -ItemType Directory -Force -Path $release | Out-Null

$sourceNotice = Join-Path $app 'dist-src\使用说明.txt'
if (-not (Test-Path $sourceNotice)) { throw "missing source notice: $sourceNotice" }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $app 'build.ps1') -OutFile (Join-Path $release 'WtKillSounds.exe')
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$notice = Join-Path $release '使用说明.txt'
Copy-Item $sourceNotice $notice -Force
$lines = Get-Content $notice -Encoding UTF8
if ($lines.Count -eq 0) { throw 'empty 使用说明.txt' }
$lines[0] = '战争雷霆击杀音效  v' + $Version
Set-Content -Path $notice -Value $lines -Encoding UTF8
$firstLine = Get-Content $notice -Encoding UTF8 -TotalCount 1
if ($firstLine -notlike "*v$Version*") { throw "使用说明.txt version line was not updated: $firstLine" }

$zip = Join-Path $dist ("WtKillSounds-$Version-win64.zip")
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($release, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
$size = (Get-Item $zip).Length
$manifest = [ordered]@{
    version = $Version
    url = Split-Path $zip -Leaf
    sha256 = $hash
    size = $size
    notes = $Notes
}
$manifest | ConvertTo-Json | ForEach-Object { [System.IO.File]::WriteAllText((Join-Path $dist 'update.json'), $_, (New-Object System.Text.UTF8Encoding($false))) }

$upload = Join-Path $dist 'upload'
if (Test-Path $upload) { Remove-Item $upload -Recurse -Force }
New-Item -ItemType Directory -Path $upload | Out-Null
Copy-Item $zip $upload
Copy-Item (Join-Path $dist 'update.json') $upload

Write-Output ("version:  {0}" -f $Version)
Write-Output ("zip:      {0} ({1:N0} bytes)" -f $zip, $size)
Write-Output ("sha256:   {0}" -f $hash)
Write-Output ("manifest: {0}" -f (Join-Path $dist 'update.json'))
Write-Output ("upload:   {0}" -f $upload)
Write-Output ''
Write-Output ("Feed URL: {0}" -f 'https://github.com/Lzyprojection/wt-kill-sounds/releases/latest/download/update.json')
Write-Output 'Create a GitHub release tagged v<version> and attach both files from dist\upload (asset names must stay unchanged).'
