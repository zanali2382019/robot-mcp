import { withRobotConnection } from "./ConnectionManager.js";

export async function runRobotTool(method: string, params: Record<string, any> = {}) {
  try {
    const response = await withRobotConnection(async (client) => {
      return await client.sendCommand(method, params);
    });
    return {
      content: [
        {
          type: "text" as const,
          text: JSON.stringify(response, null, 2),
        },
      ],
    };
  } catch (error) {
    return {
      isError: true,
      content: [
        {
          type: "text" as const,
          text: `${method} failed: ${error instanceof Error ? error.message : String(error)}`,
        },
      ],
    };
  }
}

