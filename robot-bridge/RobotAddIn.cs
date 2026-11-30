using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using RobotOM;

namespace RobotMCPBridge
{
    [ComVisible(true)]
    [Guid("8F6E2A4D-5C1B-4B9E-9A3D-7E4C1B2A9001")]
    [ProgId("RobotMCP.AddIn")]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class RobotAddIn : IRobotAddIn
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private IRobotApplication _app;
        private RobotCommandHandler _handler;
        private Control _uiControl;
        private ChatForm _chatForm;
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private int _port = 8080;

        public double GetExpectedVersion()
        {
            return 0.0;
        }

        public bool Connect(RobotApplication robot_app, int add_in_id, bool first_time)
        {
            try
            {
                _app = robot_app;
                _handler = new RobotCommandHandler(_app);

                // Create a hidden WinForms control on Robot's UI thread for safe marshaling
                _uiControl = new Control();
                var _ = _uiControl.Handle;

                string envPort = Environment.GetEnvironmentVariable("ROBOT_MCP_PORT");
                if (!string.IsNullOrEmpty(envPort))
                {
                    int.TryParse(envPort, out _port);
                }

                string trialReason;
                if (TrialGuard.IsExpired(out trialReason))
                {
                    TrialGuard.ShowExpiredDialog();
                    return true;
                }

                StartServer();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Robot MCP Add-In failed to connect: " + ex.Message, "Robot MCP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        public int InstallCommands(RobotCmdList cmd_list)
        {
            string trialReason;
            if (TrialGuard.IsExpired(out trialReason))
            {
                return cmd_list.Count;
            }

            cmd_list.New(1, "Robot MCP: AI Chat");
            cmd_list.New(2, "Robot MCP: Status");
            return cmd_list.Count;
        }

        public void DoCommand(int cmd_id)
        {
            string trialReason;
            if (TrialGuard.IsExpired(out trialReason))
            {
                TrialGuard.ShowExpiredDialog();
                return;
            }

            if (cmd_id == 1)
            {
                if (_chatForm == null || _chatForm.IsDisposed)
                {
                    _chatForm = new ChatForm(ExecuteOnRobotUiThread);
                }
                _chatForm.Show();
                _chatForm.BringToFront();
            }
            else if (cmd_id == 2)
            {
                string projName = "(No active project)";
                string projType = "-";
                try
                {
                    if (_app != null && _app.Project != null && _app.Project.IsActive != 0)
                    {
                        projName = _app.Project.Name;
                        projType = _app.Project.Type.ToString();
                    }
                }
                catch { }

                MessageBox.Show(
                    "Robot Structural Analysis 2025 MCP Add-In is ACTIVE.\n\n" +
                    "Listening on: 127.0.0.1:" + _port + "\n" +
                    "Active Project: " + projName + "\n" +
                    "Structure Type: " + projType,
                    "Robot MCP Status",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private object ExecuteOnRobotUiThread(string method, Dictionary<string, object> parameters)
        {
            if (_uiControl != null && !_uiControl.IsDisposed && _uiControl.InvokeRequired)
            {
                object result = null;
                Exception uiException = null;
                _uiControl.Invoke((Action)(() =>
                {
                    try
                    {
                        result = _handler.Execute(method, parameters);
                    }
                    catch (Exception ex)
                    {
                        uiException = ex;
                    }
                }));
                if (uiException != null) throw uiException;
                return result;
            }
            return _handler.Execute(method, parameters);
        }

        public bool Disconnect()
        {
            try
            {
                if (_cts != null)
                {
                    _cts.Cancel();
                }
                if (_listener != null)
                {
                    _listener.Stop();
                }
                if (_chatForm != null && !_chatForm.IsDisposed)
                {
                    _chatForm.Dispose();
                    _chatForm = null;
                }
                if (_uiControl != null)
                {
                    _uiControl.Dispose();
                    _uiControl = null;
                }
            }
            catch { }
            return true;
        }

        private void StartServer()
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();

            Task.Run(async () =>
            {
                while (!_cts.IsCancellationRequested)
                {
                    try
                    {
                        if (!_listener.Pending())
                        {
                            await Task.Delay(25, _cts.Token);
                            continue;
                        }
                        TcpClient client = await _listener.AcceptTcpClientAsync();
                        var _ = Task.Run(() => HandleClientAsync(client, _cts.Token));
                    }
                    catch
                    {
                        if (_cts.IsCancellationRequested) break;
                    }
                }
            });
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken token)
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

                        if (bytesRead <= 0) break;

                        sb.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));
                        List<string> messages = ExtractJsonMessages(sb);
                        foreach (string msg in messages)
                        {
                            string responseJson = ProcessJsonRpc(msg);
                            byte[] outBytes = Encoding.UTF8.GetBytes(responseJson + "\n");
                            await stream.WriteAsync(outBytes, 0, outBytes.Length, token);
                            await stream.FlushAsync(token);
                        }
                    }
                }
            }
        }

        private string ProcessJsonRpc(string jsonText)
        {
            object id = "default";
            try
            {
                var req = Json.Deserialize<Dictionary<string, object>>(jsonText);
                if (req == null) return BuildError(id, -32600, "Invalid JSON-RPC request");
                if (req.ContainsKey("id") && req["id"] != null) id = req["id"];

                string method = req.ContainsKey("method") ? Convert.ToString(req["method"]) : null;
                if (string.IsNullOrWhiteSpace(method)) return BuildError(id, -32600, "Missing method");

                Dictionary<string, object> parameters = req.ContainsKey("params") && req["params"] is Dictionary<string, object>
                    ? (Dictionary<string, object>)req["params"]
                    : new Dictionary<string, object>();

                object result = null;
                Exception uiException = null;

                if (_uiControl != null && !_uiControl.IsDisposed && _uiControl.InvokeRequired)
                {
                    _uiControl.Invoke((Action)(() =>
                    {
                        try
                        {
                            result = _handler.Execute(method, parameters);
                        }
                        catch (Exception ex)
                        {
                            uiException = ex;
                        }
                    }));
                }
                else
                {
                    result = _handler.Execute(method, parameters);
                }

                if (uiException != null) throw uiException;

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
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }

                if (c == '"') inString = true;
                else if (c == '{')
                {
                    if (depth == 0) start = i;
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

            if (lastConsumed > 0) sb.Remove(0, lastConsumed);
            return result;
        }
    }
}

