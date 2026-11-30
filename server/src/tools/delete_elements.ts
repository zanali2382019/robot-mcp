import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerDeleteElementsTool(server: McpServer) {
  server.tool(
    "delete_elements",
    "Delete nodes, bars, panels, or load cases by IDs in Robot 2025.",
    {
      elementType: z.enum(["node", "bar", "panel", "case"]).describe("Type of element to delete."),
      ids: z.array(z.number().int().positive()).min(1).describe("IDs to delete."),
    },
    async (args) => runRobotTool("delete_elements", args)
  );
}

