import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerConnectOrLaunchRobotTool(server: McpServer) {
  server.tool(
    "connect_or_launch_robot",
    "Connect to a running Autodesk Robot Structural Analysis 2025 instance or launch it, optionally creating a new project.",
    {
      launch: z.boolean().optional().default(true).describe("Launch Robot 2025 if not already running."),
      newProjectType: z
        .enum(["FRAME_3D", "FRAME_2D", "TRUSS_2D", "TRUSS_3D", "GRILLAGE", "PLATE", "SHELL", "BUILDING"])
        .optional()
        .describe("Optional structure type to create a new project."),
    },
    async (args) => runRobotTool("connect_or_launch_robot", args)
  );
}

