$ErrorActionPreference = "Stop"

$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Write-Host "=== Robot Structural Analysis 2025 MCP Setup ===" -ForegroundColor Cyan

# 1. Check Node.js
$nodeCmd = Get-Command node -ErrorAction SilentlyContinue
if (-not $nodeCmd) {
    throw "Node.js 20+ is required but was not found in PATH. Please install Node.js from https://nodejs.org/"
}
Write-Host "[1/5] Node.js detected: $(& node --version)" -ForegroundColor Green

# 2. Install & Build MCP Server
$serverDir = Join-Path $rootDir "server"
Push-Location $serverDir
try {
    if (-not (Test-Path (Join-Path $serverDir "node_modules"))) {
        Write-Host "[2/5] Installing MCP server dependencies..." -ForegroundColor Yellow
        & npm.cmd install
        if ($LASTEXITCODE -ne 0) { throw "npm install failed." }
    } else {
        Write-Host "[2/5] MCP server dependencies already installed." -ForegroundColor Green
    }

    Write-Host "[3/5] Building MCP server..." -ForegroundColor Yellow
    & npm.cmd run build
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
        command = "node"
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

