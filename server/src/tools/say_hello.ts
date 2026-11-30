import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRobotTool } from "../utils/toolHelper.js";

export function registerSayHelloTool(server: McpServer) {
  server.tool(
    "say_hello",
    "Check connection to the Robot Structural Analysis 2025 MCP bridge and whether Robot 2025 is running.",
    {},
    async () => runRobotTool("say_hello", {})
  );
}
