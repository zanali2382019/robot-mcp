import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerAddBarUniformLoadTool(server: McpServer) {
  server.tool(
    "add_bar_uniform_load",
    "Apply a uniform distributed load (N/m) to selected bars in a Robot 2025 load case.",
    {
      caseId: z.number().int().positive().describe("Load case ID."),
      barIds: z.array(z.number().int().positive()).optional().describe("List of bar IDs."),
      barSelection: z.string().optional().describe("Alternative Robot bar selection text."),
      px: z.number().optional().default(0).describe("Distributed load X (N/m)"),
      py: z.number().optional().default(0).describe("Distributed load Y (N/m)"),
      pz: z.number().optional().default(0).describe("Distributed load Z (N/m, negative = downward)"),
      isLocal: z.boolean().optional().default(false).describe("True for local bar axes, false for global."),
      isProjected: z.boolean().optional().default(false).describe("True if projected on element."),
    },
    async (args) => runRobotTool("add_bar_uniform_load", args)
  );
}

