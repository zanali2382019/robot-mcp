import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerCreateBarsTool(server: McpServer) {
  server.tool(
    "create_bars",
    "Create one or more structural bar elements (beams/columns/braces) between existing nodes in Robot 2025.",
    {
      bars: z.array(
        z.object({
          id: z.number().int().positive().optional().describe("Optional bar number; auto-assigned if omitted."),
          startNode: z.number().int().positive().describe("Start node number."),
          endNode: z.number().int().positive().describe("End node number."),
          section: z.string().optional().describe("Optional bar section label name (e.g., 'IPE 300')."),
          material: z.string().optional().describe("Optional material name."),
          gamma: z.number().optional().describe("Optional gamma rotation angle in degrees."),
        })
      ).min(1),
    },
    async (args) => runRobotTool("create_bars", args)
  );
}

