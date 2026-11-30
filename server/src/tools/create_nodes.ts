import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerCreateNodesTool(server: McpServer) {
  server.tool(
    "create_nodes",
    "Create one or more structural nodes in Robot 2025 at (x, y, z) coordinates (meters).",
    {
      nodes: z.array(
        z.object({
          id: z.number().int().positive().optional().describe("Optional node number; auto-assigned if omitted."),
          x: z.number().describe("X coordinate (m)"),
          y: z.number().describe("Y coordinate (m)"),
          z: z.number().describe("Z coordinate (m)"),
        })
      ).min(1),
    },
    async (args) => runRobotTool("create_nodes", args)
  );
}

