import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerGetAnalysisResultsTool(server: McpServer) {
  server.tool(
    "get_analysis_results",
    "Query node displacements, support reactions, and bar internal forces (FX, FY, FZ, MX, MY, MZ) for a load case or combination.",
    {
      caseId: z.number().int().positive().default(1).describe("Load case or combination ID."),
      nodeIds: z.array(z.number().int().positive()).optional().describe("Optional node IDs (defaults to first 100 nodes)."),
      barIds: z.array(z.number().int().positive()).optional().describe("Optional bar IDs (defaults to first 100 bars)."),
      includeDisplacements: z.boolean().optional().default(true),
      includeReactions: z.boolean().optional().default(true),
      includeBarForces: z.boolean().optional().default(true),
    },
    async (args) => runRobotTool("get_analysis_results", args)
  );
}

