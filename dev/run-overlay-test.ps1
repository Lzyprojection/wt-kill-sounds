param([string]$Mode = 'render', [string]$OutFile = '')

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
if ([string]::IsNullOrWhiteSpace($OutFile)) { $OutFile = Join-Path $env:TEMP 'wtk-overlay-test.exe' }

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
$sources += Join-Path $root 'dev\overlay-selftest.cs'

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
foreach ($award in Get-ChildItem (Join-Path $root 'assets\awards') -Filter '*.m4a') {
    $args += "/resource:$($award.FullName),awarddef_$($award.BaseName)"
}
foreach ($ref in $refs) { $args += "/r:$ref" }
$args += $sources

Push-Location $root
$game = $null
try {
    & $csc $args
    if ($LASTEXITCODE -ne 0) { throw "compile failed with exit code $LASTEXITCODE" }

    if ($Mode -eq 'window' -or $Mode -eq 'game' -or $Mode -eq 'edit') {
        $gameExe = Join-Path $env:TEMP 'aces.exe'
        & $csc /nologo /target:winexe /platform:x64 /codepage:65001 "/out:$gameExe" `
            /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
            (Join-Path $root 'dev\fake-game.cs')
        if ($LASTEXITCODE -ne 0) { throw "fake game compile failed" }
        $game = Start-Process -FilePath $gameExe -PassThru
        Start-Sleep -Milliseconds 900
    }

    & $OutFile $Mode
    if ($LASTEXITCODE -ne 0) { throw "overlay test failed with exit code $LASTEXITCODE" }
}
finally {
    if ($game -ne $null -and -not $game.HasExited) {
        try { $game.Kill() } catch { }
    }
    Pop-Location
}
