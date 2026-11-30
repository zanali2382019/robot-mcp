import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerGetProjectInfoTool(server: McpServer) {
  server.tool(
    "get_project_info",
    "Get active Robot Structural Analysis 2025 project info, element counts, and analysis result availability.",
    {},
    async () => runRobotTool("get_project_info", {})
  );
}

