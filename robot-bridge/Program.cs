using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RobotMCPBridge
{
    internal sealed class PendingCommand
    {
        public string Method { get; set; }
        public Dictionary<string, object> Params { get; set; }
        public TaskCompletionSource<object> Completion { get; set; }
    }

    internal static class Program
    {
        private static readonly BlockingCollection<PendingCommand> CommandQueue = new BlockingCollection<PendingCommand>();
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        [STAThread]
        private static int Main(string[] args)
        {
            int port = 8080;
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--port" || args[i] == "-p") && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out port);
                }
            }

            string envPort = Environment.GetEnvironmentVariable("ROBOT_MCP_PORT");
            if (!string.IsNullOrEmpty(envPort))
            {
                int.TryParse(envPort, out port);
            }

            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("[RobotMCPBridge] Starting Robot Structural Analysis 2025 MCP Bridge on 127.0.0.1:" + port);

            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
                CommandQueue.CompleteAdding();
            };

            // Dedicated STA thread for all Robot COM operations
            var staThread = new Thread(() => RunStaLoop(cts.Token));
            staThread.SetApartmentState(ApartmentState.STA);
            staThread.IsBackground = true;
            staThread.Start();

            try
            {
                RunTcpServer(port, cts.Token);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[RobotMCPBridge] Fatal server error: " + ex.Message);
                return 1;
            }

            return 0;
        }

        private static void RunStaLoop(CancellationToken token)
        {
            var handler = new RobotCommandHandler();
            try
            {
                foreach (var cmd in CommandQueue.GetConsumingEnumerable(token))
                {
                    try
                    {
                        object result = handler.Execute(cmd.Method, cmd.Params);
                        cmd.Completion.TrySetResult(result);
                    }
                    catch (Exception ex)
                    {
                        cmd.Completion.TrySetException(ex);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Shutdown
            }
        }

        private static void RunTcpServer(int port, CancellationToken token)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Console.WriteLine("[RobotMCPBridge] Listening on 127.0.0.1:" + port);

            while (!token.IsCancellationRequested)
            {
                if (!listener.Pending())
                {
                    Thread.Sleep(25);
                    continue;
                }

                TcpClient client = listener.AcceptTcpClient();
                Task.Run(() => HandleClientAsync(client, token));
            }

            listener.Stop();
        }

        private static async Task HandleClientAsync(TcpClient client, CancellationToken token)
        {
            using (client)
            {
                client.NoDelay = true;
                using (NetworkStream stream = client.GetStream())
                {
                    byte[] buffer = new byte[8192];
                    var sb = new StringBuilder();

                    while (!token.IsCancellationRequested && client.Connected)
                    {
                        int bytesRead;
                        try
                        {
                            bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, token);
                        }
                        catch
                        {
                            break;
                        }

                        if (bytesRead <= 0)
                        {
                            break;
                        }

                        sb.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));

                        // Process complete JSON messages (supports newline-delimited or single JSON object)
                        string raw = sb.ToString().Trim();
                        if (string.IsNullOrEmpty(raw))
                        {
                            continue;
                        }

                        List<string> messages = ExtractJsonMessages(sb);
                        foreach (string msg in messages)
                        {
                            string responseJson = await ProcessJsonRpcAsync(msg);
                            byte[] outBytes = Encoding.UTF8.GetBytes(responseJson + "\n");
                            await stream.WriteAsync(outBytes, 0, outBytes.Length, token);
                            await stream.FlushAsync(token);
                        }
                    }
                }
            }
        }

        private static List<string> ExtractJsonMessages(StringBuilder sb)
        {
            var result = new List<string>();
            string text = sb.ToString();
            int depth = 0;
            bool inString = false;
            bool escape = false;
            int start = -1;
            int lastConsumed = 0;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape)
                    {
                        escape = false;
                    }
                    else if (c == '\\')
                    {
                        escape = true;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                }
                else if (c == '{')
                {
                    if (depth == 0)
                    {
                        start = i;
                    }
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        result.Add(text.Substring(start, i - start + 1));
                        lastConsumed = i + 1;
                        start = -1;
                    }
                }
            }

            if (lastConsumed > 0)
            {
                sb.Remove(0, lastConsumed);
            }

            return result;
        }

        private static async Task<string> ProcessJsonRpcAsync(string jsonText)
        {
            object id = "default";
            try
            {
                var req = Json.Deserialize<Dictionary<string, object>>(jsonText);
                if (req == null)
                {
                    return BuildError(id, -32600, "Invalid JSON-RPC request");
                }

                if (req.ContainsKey("id") && req["id"] != null)
                {
                    id = req["id"];
                }

                string method = req.ContainsKey("method") ? Convert.ToString(req["method"]) : null;
                if (string.IsNullOrWhiteSpace(method))
                {
                    return BuildError(id, -32600, "Missing method");
                }

                Dictionary<string, object> parameters = null;
                if (req.ContainsKey("params") && req["params"] is Dictionary<string, object>)
                {
                    parameters = (Dictionary<string, object>)req["params"];
                }
                else
                {
                    parameters = new Dictionary<string, object>();
                }

                var tcs = new TaskCompletionSource<object>();
                CommandQueue.Add(new PendingCommand
                {
                    Method = method,
                    Params = parameters,
                    Completion = tcs
                });

                object result = await tcs.Task;
                return Json.Serialize(new Dictionary<string, object>
                {
                    { "jsonrpc", "2.0" },
                    { "id", id },
                    { "result", result }
                });
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException ?? ex;
                return BuildError(id, -32000, inner.Message);
            }
        }

        private static string BuildError(object id, int code, string message)
        {
            return Json.Serialize(new Dictionary<string, object>
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "error", new Dictionary<string, object>
                    {
                        { "code", code },
                        { "message", message }
                    }
                }
            });
        }
    }
}

