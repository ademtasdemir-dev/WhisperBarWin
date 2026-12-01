param(
    [string]$Version = "1.0.0",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$ProjectFile = Join-Path $RepoRoot "src\WhisperBarWin\WhisperBarWin.csproj"
$TestProject = Join-Path $RepoRoot "tests\WhisperBarWin.Tests\WhisperBarWin.Tests.csproj"
$PublishDir = Join-Path $RepoRoot "publish\win-x64"
$IssFile = Join-Path $RepoRoot "installer\WhisperBarWin.iss"

Write-Host "==> 1/4 Bereinige vorherige Publish-Dateien..." -ForegroundColor Cyan
if (Test-Path $PublishDir) {
    Remove-Item $PublishDir -Recurse -Force
}

if (-not $SkipTests) {
    Write-Host "==> 2/4 Führe automatisierte Tests aus..." -ForegroundColor Cyan
    dotnet test $TestProject -c Release
    if ($LASTEXITCODE -ne 0) { throw "Tests fehlgeschlagen." }
}

Write-Host "==> 3/4 Erstelle Self-Contained Windows-x64 Build (inkl. .NET & whisper.cpp Vulkan/CPU)..." -ForegroundColor Cyan
dotnet publish $ProjectFile `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:Version=$Version `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fehlgeschlagen." }

# Entferne nicht benötigte Zielarchitekturen aus dem Windows-x64-Paket
foreach ($unused in @("runtimes\vulkan\linux-x64", "runtimes\win-arm64", "runtimes\win-x86")) {
    $p = Join-Path $PublishDir $unused
    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
}

Write-Host "==> 4/4 Kompiliere Windows-Installer mit Inno Setup 6..." -ForegroundColor Cyan
$IsccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$IsccPath = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $IsccPath) {
    throw "Inno Setup 6 (ISCC.exe) wurde nicht gefunden. Bitte installiere Inno Setup 6."
}

& $IsccPath "/DMyAppVersion=$Version" $IssFile
if ($LASTEXITCODE -ne 0) { throw "Inno Setup Kompilierung fehlgeschlagen." }

$OutputExe = Join-Path $RepoRoot "installer\Output\WhisperBarWin-Setup-$Version.exe"
Write-Host ""
Write-Host "FERTIG! Windows-Installer erstellt:" -ForegroundColor Green
Write-Host "  $OutputExe" -ForegroundColor Yellow
