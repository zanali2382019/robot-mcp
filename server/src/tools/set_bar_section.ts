import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerSetBarSectionTool(server: McpServer) {
  server.tool(
    "set_bar_section",
    "Assign a section and/or material label to specified bars in Robot 2025.",
    {
      barIds: z.array(z.number().int().positive()).optional().describe("List of bar IDs."),
      barSelection: z.string().optional().describe("Alternative Robot bar selection text."),
      section: z.string().optional().describe("Section label name."),
      material: z.string().optional().describe("Material label name."),
    },
    async (args) => runRobotTool("set_bar_section", args)
  );
}

