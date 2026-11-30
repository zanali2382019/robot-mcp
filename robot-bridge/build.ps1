$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path $scriptDir "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null

function Find-InteropRobotOM {
    $candidates = New-Object System.Collections.Generic.List[string]

    # 1. Detect installed Robot.Application path from Windows Registry
    try {
        $reg = Get-ItemProperty "HKLM:\SOFTWARE\Classes\CLSID\{F7870790-CDE5-11D1-8FF1-00A02447BAAE}\LocalServer32" -ErrorAction SilentlyContinue
        if ($reg -and $reg.'(default)') {
            $exePath = $reg.'(default)'.Trim('"').Split('"')[0].Trim()
            $exeDir = Split-Path -Parent $exePath
            if ($exeDir) {
                $candidates.Add((Join-Path $exeDir "Interop.RobotOM.dll"))
                $parentDir = Split-Path -Parent $exeDir
                if ($parentDir) {
                    $candidates.Add((Join-Path $parentDir "Dynamo\3.0\Rsa\package\SAD\bin\Interop.RobotOM.dll"))
                }
            }
        }
    } catch {}

    # 2. Check standard Autodesk installation directories on C: and D:
    foreach ($drive in @("C:", "D:", "E:")) {
        foreach ($ver in @("2025", "2026", "2024")) {
            $candidates.Add("$drive\Program Files\Autodesk\Robot Structural Analysis Professional $ver\System\Exe\Interop.RobotOM.dll")
            $candidates.Add("$drive\Program Files\Autodesk\Robot Structural Analysis Professional $ver\Exe\Interop.RobotOM.dll")
            $candidates.Add("$drive\Program Files\Autodesk\Robot Structural Analysis Professional $ver\Dynamo\3.0\Rsa\package\SAD\bin\Interop.RobotOM.dll")
            $candidates.Add("$drive\Program Files\Autodesk\Autodesk Robot Structural Analysis Professional $ver\System\Exe\Interop.RobotOM.dll")
        }
    }

    foreach ($c in $candidates) {
        if ($c -and (Test-Path $c)) {
            return $c
        }
    }

    # 3. Fallback search inside Program Files\Autodesk
    if (Test-Path "C:\Program Files\Autodesk") {
        $found = Get-ChildItem "C:\Program Files\Autodesk" -Recurse -Filter "Interop.RobotOM.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) { return $found.FullName }
    }

    return $null
}

$interopDest = Join-Path $binDir "Interop.RobotOM.dll"
if (-not (Test-Path $interopDest)) {
    $interopSrc = Find-InteropRobotOM
    if (-not $interopSrc) {
        throw "Interop.RobotOM.dll not found. Please ensure Autodesk Robot Structural Analysis 2025 is installed."
    }
    Write-Host "Found Interop.RobotOM.dll at: $interopSrc"
    Copy-Item -Path $interopSrc -Destination $interopDest -Force
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc (.NET Framework 4.x required)."
}

$outDll = Join-Path $binDir "RobotMCPAddIn.dll"
$cscArgs = @(
    "/nologo", "/target:library", "/platform:x64", "/optimize+",
    "/out:$outDll",
    "/reference:$interopDest",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:System.Windows.Forms.dll",
    (Join-Path $scriptDir "RobotAddIn.cs"),
    (Join-Path $scriptDir "RobotCommandHandler.cs"),
    (Join-Path $scriptDir "RobotToolCatalog.cs"),
    (Join-Path $scriptDir "GeminiClient.cs"),
    (Join-Path $scriptDir "OpenAiCompatibleClient.cs"),
    (Join-Path $scriptDir "ChatForm.cs"),
    (Join-Path $scriptDir "TrialGuard.cs")
)
& $csc @cscArgs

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
Write-Host "  - $outDll"
Write-Host "  - $outExe"
