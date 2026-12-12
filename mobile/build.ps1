param(
    [string]$GameData = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($GameData)) {
    if (-not [string]::IsNullOrWhiteSpace($env:PVZHE_GAME_DATA)) {
        $GameData = $env:PVZHE_GAME_DATA
    } elseif (Test-Path (Join-Path $root 'arm64')) {
        $GameData = Join-Path $root 'arm64'
    } elseif (Test-Path (Join-Path $root 'data_PlantsVsZombies_windows_x86_64')) {
        $GameData = Join-Path $root 'data_PlantsVsZombies_windows_x86_64'
    } else {
        throw 'Please specify -GameData "<path-to-game-dlls>" (e.g. Android arm64 DLL dir or Windows data_PlantsVsZombies_windows_x86_64) or set $env:PVZHE_GAME_DATA.'
    }
}

Write-Host '[1/2] Compiling cross-platform ModAssembly.dll...'
$outDll = Join-Path $root 'bridge\build\Runtime\ModAssembly.dll'
dotnet "$root\compiler\RoslynCompile.dll" $GameData ModAssembly $outDll "$root\bridge\TrainerBridge.cs" "$root\bridge\MobileOverlay.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host '[2/2] Packing dist/pvzhe_trainer_mobile.pmod...'
$distDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$pmodPath = Join-Path $distDir 'pvzhe_trainer_mobile.pmod'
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
        $outDll,
        'Runtime/ModAssembly.dll',
        [System.IO.Compression.CompressionLevel]::Optimal
    ) | Out-Null
} finally {
    $zip.Dispose()
}

$fi = Get-Item $pmodPath
Write-Host ("Build succeeded: {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)
