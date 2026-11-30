import * as net from "net";

export class RobotClientConnection {
  host: string;
  port: number;
  socket: net.Socket;
  isConnected: boolean = false;
  responseCallbacks: Map<string, (response: string) => void> = new Map();
  buffer: string = "";

  constructor(host: string, port: number) {
    this.host = host;
    this.port = port;
    this.socket = new net.Socket();
    this.setupSocketListeners();
  }

  private setupSocketListeners(): void {
    this.socket.on("connect", () => {
      this.isConnected = true;
    });

    this.socket.on("data", (data) => {
      this.buffer += data.toString("utf8");
      this.processBuffer();
    });

    this.socket.on("close", () => {
      this.isConnected = false;
    });

    this.socket.on("error", (error) => {
      console.error("RobotClientConnection error:", error.message);
      this.isConnected = false;
    });
  }

  private processBuffer(): void {
    let newlineIndex: number;
    while ((newlineIndex = this.buffer.indexOf("\n")) !== -1) {
      const line = this.buffer.slice(0, newlineIndex).trim();
      this.buffer = this.buffer.slice(newlineIndex + 1);
      if (line.length > 0) {
        this.handleResponse(line);
      }
    }

    const trimmed = this.buffer.trim();
    if (trimmed.length > 0) {
      try {
        JSON.parse(trimmed);
        this.handleResponse(trimmed);
        this.buffer = "";
      } catch {
        // Wait for more bytes
      }
    }
  }

  public connect(): boolean {
    if (this.isConnected) {
      return true;
    }

    try {
      this.socket.connect(this.port, this.host);
      return true;
    } catch (error) {
      console.error("Failed to connect to RobotMCPBridge:", error);
      return false;
    }
  }

  public disconnect(): void {
    this.socket.end();
    this.isConnected = false;
  }

  private generateRequestId(): string {
    return Date.now().toString() + Math.random().toString().substring(2, 8);
  }

  private handleResponse(responseData: string): void {
    try {
      const response = JSON.parse(responseData);
      const requestId = String(response.id || "default");

      const callback = this.responseCallbacks.get(requestId);
      if (callback) {
        callback(responseData);
        this.responseCallbacks.delete(requestId);
      }
    } catch (error) {
      console.error("Error parsing RobotMCPBridge response:", error);
    }
  }

  public sendCommand(command: string, params: Record<string, any> = {}): Promise<any> {
    return new Promise((resolve, reject) => {
      try {
        if (!this.isConnected) {
          this.connect();
        }

        const requestId = this.generateRequestId();
        const commandObj = {
          jsonrpc: "2.0",
          method: command,
          params,
          id: requestId,
        };

        const timeoutHandle = setTimeout(() => {
          if (this.responseCallbacks.has(requestId)) {
            this.responseCallbacks.delete(requestId);
            reject(new Error(`Command timed out after 5 minutes: ${command}`));
          }
        }, 300000);

        this.responseCallbacks.set(requestId, (responseData) => {
          clearTimeout(timeoutHandle);
          try {
            const response = JSON.parse(responseData);
            if (response.error) {
              reject(
                new Error(response.error.message || "Unknown error from Robot 2025 Bridge")
              );
            } else {
              resolve(response.result);
            }
          } catch (error) {
            reject(
              new Error(
                `Failed to parse response: ${
                  error instanceof Error ? error.message : String(error)
                }`
              )
            );
          }
        });

        this.socket.write(JSON.stringify(commandObj) + "\n");
      } catch (error) {
        reject(error);
      }
    });
  }
}
