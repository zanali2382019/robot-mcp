import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerGetNodesTool(server: McpServer) {
  server.tool(
    "get_nodes",
    "List structural nodes in the active Robot 2025 model with their coordinates and supports.",
    {
      selection: z.string().optional().describe("Optional Robot node selection text (e.g., '1 2 3' or '1to10')."),
      limit: z.number().int().positive().optional().default(500),
    },
    async (args) => runRobotTool("get_nodes", args)
  );
}

