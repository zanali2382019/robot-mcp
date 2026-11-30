$ErrorActionPreference = "Stop"

$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Write-Host "=== Robot Structural Analysis 2025 MCP Setup ===" -ForegroundColor Cyan

# 1. Ensure Node.js is available (auto-install or download portable runtime if missing)
function Resolve-Node {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $localNode = Join-Path $rootDir "runtime\node22\node.exe"
    if (Test-Path $localNode) { return $localNode }

    $stdNode = "C:\Program Files\nodejs\node.exe"
    if (Test-Path $stdNode) { return $stdNode }

    Write-Host "[1/5] Node.js not found. Attempting automatic installation..." -ForegroundColor Yellow

    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        try {
            & winget install OpenJS.NodeJS.LTS --accept-package-agreements --accept-source-agreements --silent
            if (Test-Path $stdNode) { return $stdNode }
            $env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path", "User")
            $cmd = Get-Command node -ErrorAction SilentlyContinue
            if ($cmd) { return $cmd.Source }
        } catch {
            Write-Warning "winget install failed, falling back to portable Node.js download..."
        }
    }

    # Fallback: download portable Node.js 22 LTS into runtime\node22
    $runtimeDir = Join-Path $rootDir "runtime"
    $targetDir = Join-Path $runtimeDir "node22"
    New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null

    $nodeVer = "v22.14.0"
    $zipName = "node-$nodeVer-win-x64.zip"
    $zipUrl = "https://nodejs.org/dist/$nodeVer/$zipName"
    $zipPath = Join-Path $env:TEMP $zipName

    Write-Host "Downloading portable Node.js $nodeVer..." -ForegroundColor Yellow
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $zipUrl -OutFile $zipPath -UseBasicParsing

    Expand-Archive -Path $zipPath -DestinationPath $runtimeDir -Force
    $extracted = Join-Path $runtimeDir "node-$nodeVer-win-x64"
    if (Test-Path $targetDir) { Remove-Item $targetDir -Recurse -Force }
    Rename-Item -Path $extracted -NewName "node22"
    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue

    if (-not (Test-Path $localNode)) {
        throw "Failed to install Node.js automatically."
    }
    return $localNode
}

$nodeExe = Resolve-Node
$nodeDir = Split-Path -Parent $nodeExe
if ($env:Path -notlike "*$nodeDir*") {
    $env:Path = "$nodeDir;$env:Path"
}
$npmCmd = Join-Path $nodeDir "npm.cmd"
if (-not (Test-Path $npmCmd)) { $npmCmd = "npm.cmd" }

Write-Host "[1/5] Node.js ready: $(& $nodeExe --version) ($nodeExe)" -ForegroundColor Green

# 2. Install & Build MCP Server
$serverDir = Join-Path $rootDir "server"
$tscBin = Join-Path $serverDir "node_modules\.bin\tsc.cmd"
$rimrafBin = Join-Path $serverDir "node_modules\.bin\rimraf.cmd"
Push-Location $serverDir
try {
    if (-not ((Test-Path $tscBin) -and (Test-Path $rimrafBin))) {
        Write-Host "[2/5] Installing MCP server dependencies..." -ForegroundColor Yellow
        & $npmCmd install
        if ($LASTEXITCODE -ne 0) { throw "npm install failed." }
    } else {
        Write-Host "[2/5] MCP server dependencies already installed." -ForegroundColor Green
    }

    Write-Host "[3/5] Building MCP server..." -ForegroundColor Yellow
    & $npmCmd run build
    if ($LASTEXITCODE -ne 0) { throw "npm run build failed." }
} finally {
    Pop-Location
}

# 3. Build Robot 2025 Add-In & Bridge
Write-Host "[4/5] Building Robot 2025 Add-In and Bridge..." -ForegroundColor Yellow
& powershell -ExecutionPolicy Bypass -File (Join-Path $rootDir "robot-bridge\build.ps1")
if ($LASTEXITCODE -ne 0) { throw "Robot bridge build failed." }

# 4. Register Robot 2025 Add-In (auto-elevates via UAC)
Write-Host "[5/5] Registering RobotMCP.AddIn with Robot 2025..." -ForegroundColor Yellow
& powershell -ExecutionPolicy Bypass -File (Join-Path $rootDir "robot-bridge\register-addin.ps1")
if ($LASTEXITCODE -ne 0) { throw "Add-In registration failed." }

# 5. Auto-configure Claude Desktop and Cursor if installed
$indexJs = (Join-Path $rootDir "server\build\index.js") -replace '\\', '/'
$nodeCommand = if (Get-Command node -ErrorAction SilentlyContinue) { "node" } else { $nodeExe -replace '\\', '/' }

function Update-McpConfig($configPath, $label) {
    $dir = Split-Path -Parent $configPath
    if (-not (Test-Path $dir)) {
        return
    }
    $obj = @{}
    if (Test-Path $configPath) {
        try {
            $raw = Get-Content $configPath -Raw -Encoding UTF8
            if ($raw.Trim().Length -gt 0) {
                $parsed = $raw | ConvertFrom-Json
                foreach ($prop in $parsed.PSObject.Properties) {
                    $obj[$prop.Name] = $prop.Value
                }
            }
        } catch {
            Write-Warning "Could not parse existing $configPath; skipping auto-update for $label."
            return
        }
    }
    $servers = @{}
    if ($obj.ContainsKey("mcpServers") -and $obj["mcpServers"] -ne $null) {
        foreach ($prop in $obj["mcpServers"].PSObject.Properties) {
            $servers[$prop.Name] = $prop.Value
        }
    }
    $servers["robot-mcp"] = @{
        command = $nodeCommand
        args = @($indexJs)
    }
    $obj["mcpServers"] = $servers
    $obj | ConvertTo-Json -Depth 10 | Set-Content -Path $configPath -Encoding UTF8
    Write-Host "  -> Updated $label config: $configPath" -ForegroundColor Green
}

Update-McpConfig (Join-Path $env:APPDATA "Claude\claude_desktop_config.json") "Claude Desktop"
Update-McpConfig (Join-Path $env:USERPROFILE ".cursor\mcp.json") "Cursor"

Write-Host ""
Write-Host "Setup complete!" -ForegroundColor Green
Write-Host "Next: Open Robot 2025 -> Add-Ins -> Add-Ins Manager -> load 'RobotMCP.AddIn' (once)." -ForegroundColor Cyan
Write-Host "MCP Server path: $indexJs" -ForegroundColor Gray
