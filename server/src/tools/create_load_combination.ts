import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerCreateLoadCombinationTool(server: McpServer) {
  server.tool(
    "create_load_combination",
    "Create a manual load combination (ULS or SLS) from existing load cases and factors in Robot 2025.",
    {
      id: z.number().int().positive().optional().describe("Optional combination number; auto-assigned if omitted."),
      name: z.string().describe("Combination name (e.g., '1.2DL + 1.6LL')."),
      combinationType: z.enum(["ULS", "SLS"]).default("ULS").describe("Combination limit state."),
      factors: z
        .array(
          z.object({
            caseId: z.number().int().positive().describe("Load case ID."),
            factor: z.number().describe("Load factor."),
          })
        )
        .min(1),
    },
    async (args) => runRobotTool("create_load_combination", args)
  );
}

