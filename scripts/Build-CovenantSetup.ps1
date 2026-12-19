$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$publishDir = Join-Path $root "publish\win-x64"
$exePath = Join-Path $publishDir "Covenant.exe"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host ".NET 8 SDK is not installed. Run:" -ForegroundColor Red
    Write-Host "  winget install Microsoft.DotNet.SDK.8" -ForegroundColor Yellow
    Write-Host "Then open a new terminal and run Build-CovenantSetup.cmd again." -ForegroundColor Gray
    exit 1
}

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

Write-Host "1/2 Publishing Covenant.exe (.NET 8 WPF single-file)..." -ForegroundColor Yellow
& dotnet publish (Join-Path $root "src\Covenant.csproj") -c Release -r win-x64 --self-contained true -o $publishDir
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "Build failed (exit code $LASTEXITCODE). Check the red error above." -ForegroundColor Red
    exit $LASTEXITCODE
}

if (-not (Test-Path $exePath)) {
    Write-Host "Error: $exePath was not found after publishing." -ForegroundColor Red
    exit 1
}

Write-Host "2/2 Packaging CovenantSetup.exe (Inno Setup 6)..." -ForegroundColor Yellow
$iscc = @(
    "$env:ProgramFiles(x86)\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    Write-Host "Inno Setup 6 is not installed. Install it with: winget install JRSoftware.InnoSetup" -ForegroundColor Red
    exit 1
}

& $iscc (Join-Path $root "installer\CovenantSetup.iss")
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "Inno Setup packaging failed (exit code $LASTEXITCODE)." -ForegroundColor Red
    exit $LASTEXITCODE
}

Write-Host ""
Write-Host "Done! Installer created at: dist\CovenantSetup.exe" -ForegroundColor Green
