import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerCreateLoadCaseTool(server: McpServer) {
  server.tool(
    "create_load_case",
    "Create a simple static load case in Robot 2025 (Dead, Live, Wind, Snow, Seismic, etc.).",
    {
      id: z.number().int().positive().optional().describe("Optional load case number; auto-assigned if omitted."),
      name: z.string().describe("Load case name (e.g., 'DL1', 'LL1', 'Wind X')."),
      nature: z
        .enum(["DEAD", "PERMANENT", "LIVE", "EXPLOATATION", "WIND", "SNOW", "TEMPERATURE", "ACCIDENTAL", "SEISMIC"])
        .default("PERMANENT")
        .describe("Load case nature."),
    },
    async (args) => runRobotTool("create_load_case", args)
  );
}

