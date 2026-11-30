import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerSetSupportsTool(server: McpServer) {
  server.tool(
    "set_supports",
    "Assign nodal supports (Fixed, Pinned, Roller, or Custom DOFs) to nodes in Robot 2025.",
    {
      nodeIds: z.array(z.number().int().positive()).optional().describe("List of node IDs to support."),
      nodeSelection: z.string().optional().describe("Alternative Robot selection string (e.g., '1 2 5')."),
      supportType: z
        .enum(["Fixed", "Pinned", "Roller", "Custom"])
        .default("Pinned")
        .describe("Support restraint type."),
      labelName: z.string().optional().describe("Optional existing or custom support label name."),
      ux: z.boolean().optional(),
      uy: z.boolean().optional(),
      uz: z.boolean().optional(),
      rx: z.boolean().optional(),
      ry: z.boolean().optional(),
      rz: z.boolean().optional(),
    },
    async (args) => runRobotTool("set_supports", args)
  );
}

