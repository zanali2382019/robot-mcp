import { spawn } from "child_process";
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import { RobotClientConnection } from "./SocketClient.js";

let connectionMutex: Promise<void> = Promise.resolve();
let bridgeSpawnAttempted = false;

function getBridgeExePath(): string {
  const __filename = fileURLToPath(import.meta.url);
  const __dirname = path.dirname(__filename);
  return path.resolve(__dirname, "../../../robot-bridge/bin/RobotMCPBridge.exe");
}

function tryStartBridge(port: number): void {
  if (bridgeSpawnAttempted) {
    return;
  }
  bridgeSpawnAttempted = true;

  const exePath = getBridgeExePath();
  if (!fs.existsSync(exePath)) {
    return;
  }

  try {
    const child = spawn(exePath, ["--port", String(port)], {
      detached: true,
      stdio: "ignore",
      windowsHide: true,
    });
    child.unref();
  } catch (err) {
    console.error("Failed to auto-launch RobotMCPBridge.exe:", err);
  }
}

async function connectOnce(host: string, port: number): Promise<RobotClientConnection> {
  const client = new RobotClientConnection(host, port);
  await new Promise<void>((resolve, reject) => {
    const timer = setTimeout(() => {
      cleanup();
      reject(new Error(`Timed out connecting to RobotMCPBridge at ${host}:${port}`));
    }, 3000);

    const onConnect = () => {
      cleanup();
      resolve();
    };

    const onError = (err: Error) => {
      cleanup();
      reject(err);
    };

    const cleanup = () => {
      clearTimeout(timer);
      client.socket.removeListener("connect", onConnect);
      client.socket.removeListener("error", onError);
    };

    client.socket.on("connect", onConnect);
    client.socket.on("error", onError);
    client.connect();
  });
  return client;
}

export async function withRobotConnection<T>(
  operation: (client: RobotClientConnection) => Promise<T>
): Promise<T> {
  const previousMutex = connectionMutex;
  let releaseMutex: () => void;
  connectionMutex = new Promise<void>((resolve) => {
    releaseMutex = resolve;
  });
  await previousMutex;

  const host = process.env.ROBOT_MCP_HOST || "127.0.0.1";
  const port = Number(process.env.ROBOT_MCP_PORT || "8080");

  let client: RobotClientConnection | null = null;

  try {
    try {
      client = await connectOnce(host, port);
    } catch {
      tryStartBridge(port);
      await new Promise((r) => setTimeout(r, 1000));
      client = await connectOnce(host, port);
    }

    return await operation(client);
  } finally {
    if (client) {
      client.disconnect();
    }
    releaseMutex!();
  }
}
