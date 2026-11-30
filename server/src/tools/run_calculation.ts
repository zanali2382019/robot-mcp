import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerRunCalculationTool(server: McpServer) {
  server.tool(
    "run_calculation",
    "Run structural analysis calculation on the active Robot Structural Analysis 2025 model.",
    {},
    async () => runRobotTool("run_calculation", {})
  );
}

