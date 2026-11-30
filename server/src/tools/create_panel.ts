import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerCreatePanelTool(server: McpServer) {
  server.tool(
    "create_panel",
    "Create a structural slab or wall panel from 3D contour points in Robot 2025.",
    {
      id: z.number().int().positive().optional().describe("Optional panel number; auto-assigned if omitted."),
      points: z
        .array(
          z.object({
            x: z.number(),
            y: z.number(),
            z: z.number(),
          })
        )
        .min(3)
        .describe("Ordered 3D contour vertices in meters."),
      thickness: z.number().positive().optional().describe("Homogeneous panel thickness in meters (e.g., 0.20)."),
      thicknessName: z.string().optional().describe("Optional thickness label name."),
      material: z.string().optional().describe("Optional material name (e.g., 'CONCR')."),
    },
    async (args) => runRobotTool("create_panel", args)
  );
}

