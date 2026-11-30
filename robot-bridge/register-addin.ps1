$ErrorActionPreference = "Stop"

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $scriptPath = $MyInvocation.MyCommand.Path
    Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList "-NoExit","-ExecutionPolicy","Bypass","-File","`"$scriptPath`""
    exit 0
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$dllPath = Join-Path $scriptDir "bin\RobotMCPAddIn.dll"
$regasm = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\regasm.exe"

if (-not (Test-Path $dllPath)) {
    throw "RobotMCPAddIn.dll not found at $dllPath. Run build.ps1 first."
}

& $regasm /codebase $dllPath
if ($LASTEXITCODE -ne 0) {
    throw "regasm failed with exit code $LASTEXITCODE"
}

$regPath = "HKLM:\SOFTWARE\Autodesk\Structural\RSA\AddIns\RobotMCP"
New-Item -Path $regPath -Force | Out-Null
Set-ItemProperty -Path $regPath -Name "ProgId" -Value "RobotMCP.AddIn"
Set-ItemProperty -Path $regPath -Name "Guid" -Value "{8F6E2A4D-5C1B-4B9E-9A3D-7E4C1B2A9001}"
Set-ItemProperty -Path $regPath -Name "Name" -Value "Robot MCP Add-In"

Write-Host ""
Write-Host "Registered RobotMCPAddIn.dll successfully!" -ForegroundColor Green
Write-Host "In Robot 2025: open Add-Ins -> Add-Ins Manager and load 'RobotMCP.AddIn' (or restart Robot 2025)." -ForegroundColor Cyan
