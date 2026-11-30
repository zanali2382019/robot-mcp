# mcp-server-for-robot (Autodesk Robot Structural Analysis 2025)

Connect AI assistants (Claude, Cursor, Antigravity, etc.) to **Autodesk Robot Structural Analysis Professional 2025** via the Model Context Protocol (MCP).

## Architecture

1. **MCP Server (`server/`)** — TypeScript/Node.js MCP server (`build/index.js`) exposing 19 structural engineering tools over `stdio`.
2. **Robot 2025 COM Bridge (`robot-bridge/`)** — C# (.NET Framework 4.x x64) TCP JSON-RPC 2.0 service (`bin/RobotMCPBridge.exe`) using `Interop.RobotOM.dll` on a dedicated STA thread to communicate with `Robot.Application` (Robot Structural Analysis 2025).

If `RobotMCPBridge.exe` is not already running on `127.0.0.1:8080`, the MCP server automatically launches it in the background on first tool call.

## Quick Setup (1-Click on Windows)

1. Ensure **Autodesk Robot Structural Analysis Professional 2025** is installed.
2. Clone or download this repository, then double-click **`setup.bat`** (or run `powershell -ExecutionPolicy Bypass -File .\install.ps1`).
   - It automatically installs/downloads **Node.js** if missing, installs & builds `server/`, auto-detects `Interop.RobotOM.dll`, builds `RobotMCPAddIn.dll`, registers `RobotMCP.AddIn` (with UAC prompt), and configures **Claude Desktop** & **Cursor** if installed.
3. Open **Robot 2025** → **`Add-Ins`** → **`Add-Ins Manager...`** → load **`RobotMCP.AddIn`** (once).

## Manual Build

### 1. Build & Register the Robot 2025 Add-In & Bridge
```powershell
powershell -ExecutionPolicy Bypass -File .\robot-bridge\build.ps1
powershell -ExecutionPolicy Bypass -File .\robot-bridge\register-addin.ps1
```
Output: `robot-bridge\bin\RobotMCPAddIn.dll` and `robot-bridge\bin\RobotMCPBridge.exe` (with `Interop.RobotOM.dll`).

### 2. Build the MCP Server
```powershell
cd server
npm install
npm run build
```

## MCP Client Configuration

```json
{
  "mcpServers": {
    "robot-mcp": {
      "command": "node",
      "args": ["c:/MCP/robot-mcp/server/build/index.js"]
    }
  }
}
```

## Supported Tools

- `say_hello` — Check bridge & Robot 2025 connection status
- `connect_or_launch_robot` — Attach to running Robot 2025 or launch it / create a new project
- `get_project_info` — Get active project name, type, element counts, and results availability
- `create_nodes` / `get_nodes` — Create and query structural nodes
- `create_bars` / `get_bars` — Create and query bars (beams, columns, braces)
- `get_available_sections` / `set_bar_section` — List and assign bar sections & materials
- `set_supports` — Assign Fixed, Pinned, Roller, or Custom nodal supports
- `create_panel` — Create structural slab/wall panels from 3D contour points
- `create_load_case` / `create_load_combination` — Create static load cases and ULS/SLS combinations
- `add_nodal_load` / `add_bar_uniform_load` / `add_surface_load` — Apply nodal, bar, and surface loads
- `run_calculation` — Run structural analysis
- `get_analysis_results` — Query displacements, support reactions, and bar internal forces
- `delete_elements` — Delete nodes, bars, panels, or load cases
