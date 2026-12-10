param([string]$OutFile = '')

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
if ([string]::IsNullOrWhiteSpace($OutFile)) { $OutFile = Join-Path $env:TEMP 'wtk-award-selftest.exe' }

$refs = @(
    'C:\Windows\Microsoft.NET\assembly\GAC_64\PresentationCore\v4.0_4.0.0.0__31bf3856ad364e35\PresentationCore.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.IO.Compression.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.IO.Compression.FileSystem.dll'
)
foreach ($ref in $refs) { if (-not (Test-Path $ref)) { throw "missing reference: $ref" } }

$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' |
    Where-Object { $_.Name -ne 'Program.cs' } |
    Sort-Object Name | ForEach-Object { $_.FullName }
$sources += Join-Path $root 'dev\award-selftest.cs'

$args = @(
    '/nologo',
    '/target:exe',
    '/platform:x64',
    '/codepage:65001',
    '/optimize+',
    "/out:$OutFile",
    "/resource:$root\lib\NAudio.dll,NAudio.dll",
    "/resource:$root\assets\kill.m4a,kill.m4a",
    "/resource:$root\assets\kill2.m4a,kill2.m4a",
    "/resource:$root\assets\award.wav,award.wav",
    "/resource:$root\assets\missile.m4a,missile.m4a",
    "/resource:$root\assets\aiground.m4a,aiground.m4a",
    "/resource:$root\assets\aircraft.png,aircraft.png",
    "/resource:$root\assets\tank.png,tank.png",
    "/resource:$root\assets\pitch\p1.m4a,pitch1",
    "/resource:$root\assets\pitch\p2.m4a,pitch2",
    "/resource:$root\assets\pitch\p3.m4a,pitch3",
    "/resource:$root\assets\pitch\p4.m4a,pitch4",
    "/resource:$root\assets\pitch\p5.m4a,pitch5",
    "/resource:$root\assets\pitch\p6.m4a,pitch6",
    "/resource:$root\assets\pitch2\p1.m4a,pitch2_1",
    "/resource:$root\assets\pitch2\p2.m4a,pitch2_2",
    "/resource:$root\assets\pitch2\p3.m4a,pitch2_3",
    "/resource:$root\assets\pitch2\p4.m4a,pitch2_4",
    "/resource:$root\assets\pitch2\p5.m4a,pitch2_5",
    "/resource:$root\assets\pitch2\p6.m4a,pitch2_6",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    "/r:$root\lib\NAudio.dll"
)
$awardResources = @()
$awardDir = Join-Path $root 'assets\awards'
if (Test-Path $awardDir) {
    $awardResources = Get-ChildItem $awardDir -Filter '*.m4a' | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),awarddef_$($_.BaseName)"
    }
}
$args += $awardResources
foreach ($ref in $refs) { $args += "/r:$ref" }
$args += $sources

& $csc $args
if ($LASTEXITCODE -ne 0) { throw "compile failed with exit code $LASTEXITCODE" }
& $OutFile
if ($LASTEXITCODE -ne 0) { throw "self-test failed with exit code $LASTEXITCODE" }
