import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerGetAvailableSectionsTool(server: McpServer) {
  server.tool(
    "get_available_sections",
    "List available bar sections and materials currently loaded in the active Robot 2025 project.",
    {},
    async () => runRobotTool("get_available_sections", {})
  );
}

