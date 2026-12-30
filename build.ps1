param(
    [string]$GameData = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($GameData)) {
    if (-not [string]::IsNullOrWhiteSpace($env:PVZHE_GAME_DATA)) {
        $GameData = $env:PVZHE_GAME_DATA
    } elseif (Test-Path (Join-Path $root 'data_PlantsVsZombies_windows_x86_64')) {
        $GameData = Join-Path $root 'data_PlantsVsZombies_windows_x86_64'
    } else {
        throw 'Please specify -GameData "<path-to>\data_PlantsVsZombies_windows_x86_64" or set $env:PVZHE_GAME_DATA.'
    }
}
$gameData = $GameData

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($csc)) {
    throw 'Could not locate .NET Framework 4.x csc.exe.'
}

Write-Host '[1/3] Compiling .NET 10 bridge ModAssembly.dll...'
dotnet "$root\compiler\RoslynCompile.dll" $gameData ModAssembly "$root\bridge\build\Runtime\ModAssembly.dll" "$root\bridge\TrainerBridge.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host '[2/3] Packing pvzhe_trainer_bridge.pmod...'
$distDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$pmodPath = Join-Path $distDir 'pvzhe_trainer_bridge.pmod'
if (Test-Path $pmodPath) { Remove-Item -Force $pmodPath }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($pmodPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip,
        (Join-Path $root 'bridge\mod.json'),
        'mod.json',
        [System.IO.Compression.CompressionLevel]::Optimal
    ) | Out-Null
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip,
        (Join-Path $root 'bridge\build\Runtime\ModAssembly.dll'),
        'Runtime/ModAssembly.dll',
        [System.IO.Compression.CompressionLevel]::Optimal
    ) | Out-Null
} finally {
    $zip.Dispose()
}

Write-Host '[3/3] Generating icon & compiling standalone PVZHE修改器.exe...'
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bmp)
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$leaf = New-Object System.Drawing.Drawing2D.GraphicsPath
$bgBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(24, 38, 30))
$borderPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(88, 168, 122), 2.5)
$leafBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(88, 168, 122))
$veinPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(24, 38, 30), 3.0)
$msPng = New-Object System.IO.MemoryStream
try {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = 14
    $gp.AddArc(2, 2, $r*2, $r*2, 180, 90)
    $gp.AddArc(62 - $r*2, 2, $r*2, $r*2, 270, 90)
    $gp.AddArc(62 - $r*2, 62 - $r*2, $r*2, $r*2, 0, 90)
    $gp.AddArc(2, 62 - $r*2, $r*2, $r*2, 90, 90)
    $gp.CloseFigure()
    $g.FillPath($bgBrush, $gp)
    $g.DrawPath($borderPen, $gp)
    $leaf.AddBezier(16, 48, 16, 22, 32, 14, 48, 14)
    $leaf.AddBezier(48, 14, 48, 36, 36, 48, 16, 48)
    $g.FillPath($leafBrush, $leaf)
    $g.DrawLine($veinPen, 18, 46, 40, 24)
    $bmp.Save($msPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $msPng.ToArray()
} finally {
    $msPng.Dispose()
    $veinPen.Dispose()
    $leafBrush.Dispose()
    $borderPen.Dispose()
    $bgBrush.Dispose()
    $leaf.Dispose()
    $gp.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}

$icoPath = Join-Path $root 'gui\app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter $fs
try {
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
    $bw.Write([Byte]64); $bw.Write([Byte]64); $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngBytes.Length); $bw.Write([UInt32]22)
    $bw.Write($pngBytes)
} finally {
    $bw.Dispose()
    $fs.Dispose()
}

& $csc /nologo /optimize+ /target:winexe `
  "/out:$root\dist\PVZHE修改器.exe" `
  "/win32manifest:$root\gui\app.manifest" `
  "/win32icon:$icoPath" `
  "/resource:$pmodPath,pvzhe_trainer_bridge.pmod" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
  "$root\gui\Program.cs" "$root\gui\TrainerLog.cs" "$root\gui\Theme.cs" "$root\gui\BridgeClient.cs" "$root\gui\TrainerSettings.cs" "$root\gui\ModInstaller.cs" "$root\gui\MainForm.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$fi = Get-Item "$root\dist\PVZHE修改器.exe"
Write-Host ("Build succeeded: {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)
