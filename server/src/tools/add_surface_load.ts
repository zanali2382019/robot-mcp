import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerAddSurfaceLoadTool(server: McpServer) {
  server.tool(
    "add_surface_load",
    "Apply a uniform surface load (N/m^2 = Pa) to selected panels/slabs in a Robot 2025 load case.",
    {
      caseId: z.number().int().positive().describe("Load case ID."),
      panelIds: z.array(z.number().int().positive()).optional().describe("List of panel IDs."),
      panelSelection: z.string().optional().describe("Alternative Robot panel selection text."),
      px: z.number().optional().default(0).describe("Surface pressure X (N/m^2)"),
      py: z.number().optional().default(0).describe("Surface pressure Y (N/m^2)"),
      pz: z.number().optional().default(0).describe("Surface pressure Z (N/m^2, negative = downward)"),
      isLocal: z.boolean().optional().default(false).describe("True for local panel axes, false for global."),
      isProjected: z.boolean().optional().default(false).describe("True if projected."),
    },
    async (args) => runRobotTool("add_surface_load", args)
  );
}

