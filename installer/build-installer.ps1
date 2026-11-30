param(
    [switch]$RebuildBridge
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$bridgeBin = Join-Path $rootDir "robot-bridge\bin"
$releasesDir = Join-Path $rootDir "releases"
New-Item -ItemType Directory -Force -Path $releasesDir | Out-Null

$addInDll = Join-Path $bridgeBin "RobotMCPAddIn.dll"
$bridgeExe = Join-Path $bridgeBin "RobotMCPBridge.exe"
$interopDll = Join-Path $bridgeBin "Interop.RobotOM.dll"

if ($RebuildBridge -or -not ((Test-Path $addInDll) -and (Test-Path $bridgeExe) -and (Test-Path $interopDll))) {
    Write-Host "Building Robot 2025 Add-In and Bridge..." -ForegroundColor Yellow
    & powershell -ExecutionPolicy Bypass -File (Join-Path $rootDir "robot-bridge\build.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Robot bridge build failed." }
}

foreach ($req in @($addInDll, $bridgeExe, $interopDll)) {
    if (-not (Test-Path $req)) {
        throw "Required binary not found: $req"
    }
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc (.NET Framework 4.x required)."
}

$outExe = Join-Path $releasesDir "RobotMCP-Setup.exe"
$manifest = Join-Path $scriptDir "app.manifest"
$source = Join-Path $scriptDir "Program.cs"

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/out:$outExe",
    "/win32manifest:$manifest",
    "/reference:System.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/resource:$addInDll,RobotMCPAddIn.dll",
    "/resource:$bridgeExe,RobotMCPBridge.exe",
    "/resource:$interopDll,Interop.RobotOM.dll",
    $source
)

Write-Host "Compiling standalone installer..." -ForegroundColor Cyan
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Installer compilation failed with exit code $LASTEXITCODE"
}

$sizeKB = [math]::Round((Get-Item $outExe).Length / 1KB, 1)
Write-Host ""
Write-Host "Built standalone installer successfully!" -ForegroundColor Green
Write-Host "  Output: $outExe ($sizeKB KB)" -ForegroundColor White

