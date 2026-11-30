import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerAddNodalLoadTool(server: McpServer) {
  server.tool(
    "add_nodal_load",
    "Apply nodal forces (N) and moments (N*m) to selected nodes in a Robot 2025 load case.",
    {
      caseId: z.number().int().positive().describe("Load case ID."),
      nodeIds: z.array(z.number().int().positive()).optional().describe("List of node IDs."),
      nodeSelection: z.string().optional().describe("Alternative Robot node selection text."),
      fx: z.number().optional().default(0).describe("Force X (N)"),
      fy: z.number().optional().default(0).describe("Force Y (N)"),
      fz: z.number().optional().default(0).describe("Force Z (N, negative = downward)"),
      mx: z.number().optional().default(0).describe("Moment X (N*m)"),
      my: z.number().optional().default(0).describe("Moment Y (N*m)"),
      mz: z.number().optional().default(0).describe("Moment Z (N*m)"),
    },
    async (args) => runRobotTool("add_nodal_load", args)
  );
}

