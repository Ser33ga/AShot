param(
    [switch]$SelfContained = $false,
    [switch]$Zip = $false,
    [string]$OutDir = "",
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root "src\AShot\AShot.csproj"
$outDir = if ([string]::IsNullOrWhiteSpace($OutDir)) { Join-Path $root "dist\AShot" } else { $OutDir }

Write-Host "Building AShot v$Version Release (x64)..." -ForegroundColor Cyan

if (Test-Path $outDir) {
    Remove-Item $outDir -Recurse -Force -ErrorAction SilentlyContinue
}

$argsList = @(
    "publish", $proj,
    "-c", "Release",
    "-r", "win-x64",
    "-p:Platform=x64",
    "-p:Version=$Version",
    "-p:DebugType=none",
    "-p:DebugSymbols=false",
    "-o", $outDir
)

if ($SelfContained) {
    $argsList += "--self-contained", "true"
} else {
    $argsList += "--self-contained", "false"
}

& dotnet @argsList
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# Remove large third-party debug symbols and XML docs to keep release ultra-lean
Get-ChildItem $outDir -Include "*.pdb","*.xml" -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

$totalMb = [Math]::Round(((Get-ChildItem $outDir -Recurse | Measure-Object Length -Sum).Sum / 1MB), 2)
Write-Host ""
Write-Host "Done! Portable build ready ($totalMb MB total) at:" -ForegroundColor Green
Write-Host "  $outDir\AShot.exe" -ForegroundColor White

if ($Zip) {
    $suffix = if ($SelfContained) { "win-x64-self-contained" } else { "win-x64-portable" }
    $zipPath = Join-Path (Split-Path -Parent $outDir) "AShot-v$Version-$suffix.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path "$outDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
    $zipMb = [Math]::Round(((Get-Item $zipPath).Length / 1MB), 2)
    Write-Host "Release archive created ($zipMb MB):" -ForegroundColor Green
    Write-Host "  $zipPath" -ForegroundColor White
}
