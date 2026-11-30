import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerGetBarsTool(server: McpServer) {
  server.tool(
    "get_bars",
    "List structural bars in the active Robot 2025 model with start/end nodes, lengths, sections, and materials.",
    {
      selection: z.string().optional().describe("Optional Robot bar selection text (e.g., '1 2 3' or '1to20')."),
      limit: z.number().int().positive().optional().default(500),
    },
    async (args) => runRobotTool("get_bars", args)
  );
}

