$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path $scriptDir "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null

$interopCandidates = @(
    "C:\Program Files\Autodesk\Robot Structural Analysis Professional 2025\Dynamo\3.0\Rsa\package\SAD\bin\Interop.RobotOM.dll",
    "D:\program\civil program\Robot stupe\Robot Structural Analysis Professional 2025\Exe\Interop.RobotOM.dll"
)

$interopSrc = $interopCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $interopSrc) {
    throw "Interop.RobotOM.dll not found. Please ensure Autodesk Robot Structural Analysis 2025 is installed."
}

$interopDest = Join-Path $binDir "Interop.RobotOM.dll"
if (-not (Test-Path $interopDest)) {
    Copy-Item -Path $interopSrc -Destination $interopDest -Force
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$outDll = Join-Path $binDir "RobotMCPAddIn.dll"
& $csc /nologo /target:library /platform:x64 /optimize+ `
    "/out:$outDll" `
    "/reference:$interopDest" `
    "/reference:System.dll" `
    "/reference:System.Core.dll" `
    "/reference:System.Web.Extensions.dll" `
    "/reference:System.Windows.Forms.dll" `
    (Join-Path $scriptDir "RobotAddIn.cs") `
    (Join-Path $scriptDir "RobotCommandHandler.cs")

if ($LASTEXITCODE -ne 0) {
    throw "Add-In compilation failed with exit code $LASTEXITCODE"
}

$outExe = Join-Path $binDir "RobotMCPBridge.exe"
try {
    & $csc /nologo /target:exe /platform:x64 /optimize+ `
        "/out:$outExe" `
        "/reference:$interopDest" `
        "/reference:System.dll" `
        "/reference:System.Core.dll" `
        "/reference:System.Web.Extensions.dll" `
        (Join-Path $scriptDir "Program.cs") `
        (Join-Path $scriptDir "RobotCommandHandler.cs")
} catch {
    Write-Warning "Could not overwrite RobotMCPBridge.exe (close it first if you want to update it)."
}

Write-Host "Built successfully:"
Write-Host "  - $outExe"
Write-Host "  - $outDll"
