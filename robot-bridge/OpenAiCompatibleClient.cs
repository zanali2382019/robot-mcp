using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotMCPBridge
{
    internal sealed class OpenAiCompatibleClient
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly List<Dictionary<string, object>> _messages = new List<Dictionary<string, object>>();

        public void ClearHistory()
        {
            _messages.Clear();
        }

        public string SendMessage(
            string userText,
            AiSettings settings,
            Func<string, Dictionary<string, object>, object> executeTool,
            Action<string> onToolLog)
        {
            ProviderInfo provider = ProviderRegistry.Get(settings.Provider);
            bool requiresKey = !string.Equals(provider.Name, "Ollama", StringComparison.OrdinalIgnoreCase);

            if (requiresKey && string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                throw new InvalidOperationException(provider.Name + " API Key is not set. Click 'API Key' to enter your key.");
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            if (_messages.Count == 0)
            {
                _messages.Add(new Dictionary<string, object>
                {
                    { "role", "system" },
                    { "content", RobotToolCatalog.SystemPrompt }
                });
            }

            _messages.Add(new Dictionary<string, object>
            {
                { "role", "user" },
                { "content", userText }
            });
            int rollbackIndex = _messages.Count - 1;

            try
            {
                var tools = BuildOpenAiTools();
                string model = settings.Model;

                for (int step = 0; step < 12; step++)
                {
                    var body = new Dictionary<string, object>
                    {
                        { "model", model },
                        { "messages", _messages },
                        { "tools", tools },
                        { "tool_choice", "auto" }
                    };

                    string responseJson = PostJsonWithRetry(provider, settings.ApiKey.Trim(), Json.Serialize(body));
                    var resp = Json.Deserialize<Dictionary<string, object>>(responseJson);

                    var choices = resp != null && resp.ContainsKey("choices") ? resp["choices"] as ArrayList : null;
                    if (choices == null || choices.Count == 0)
                    {
                        throw new InvalidOperationException(provider.Name + " returned no choices.");
                    }

                    var firstChoice = choices[0] as Dictionary<string, object>;
                    var assistantMsg = firstChoice != null && firstChoice.ContainsKey("message")
                        ? firstChoice["message"] as Dictionary<string, object>
                        : null;

                    if (assistantMsg == null)
                    {
                        throw new InvalidOperationException(provider.Name + " returned an empty message.");
                    }

                    _messages.Add(assistantMsg);

                    var toolCalls = assistantMsg.ContainsKey("tool_calls") ? assistantMsg["tool_calls"] as ArrayList : null;
                    if (toolCalls == null || toolCalls.Count == 0)
                    {
                        return assistantMsg.ContainsKey("content") && assistantMsg["content"] != null
                            ? Convert.ToString(assistantMsg["content"])
                            : "";
                    }

                    foreach (object tcObj in toolCalls)
                    {
                        var tc = tcObj as Dictionary<string, object>;
                        if (tc == null) continue;

                        string tcId = tc.ContainsKey("id") ? Convert.ToString(tc["id"]) : "call_1";
                        var fn = tc.ContainsKey("function") ? tc["function"] as Dictionary<string, object> : null;
                        string fnName = fn != null && fn.ContainsKey("name") ? Convert.ToString(fn["name"]) : "";
                        string argsRaw = fn != null && fn.ContainsKey("arguments") && fn["arguments"] != null
                            ? Convert.ToString(fn["arguments"])
                            : "{}";

                        Dictionary<string, object> fnArgs;
                        try
                        {
                            fnArgs = Json.Deserialize<Dictionary<string, object>>(argsRaw) ?? new Dictionary<string, object>();
                        }
                        catch
                        {
                            fnArgs = new Dictionary<string, object>();
                        }

                        if (onToolLog != null) onToolLog("-> " + fnName + "(" + argsRaw + ")");

                        object toolResult;
                        try
                        {
                            toolResult = executeTool(fnName, fnArgs);
                        }
                        catch (Exception ex)
                        {
                            toolResult = new Dictionary<string, object>
                            {
                                { "error", (ex.InnerException ?? ex).Message }
                            };
                        }

                        if (onToolLog != null) onToolLog("<- " + fnName + " done.");

                        _messages.Add(new Dictionary<string, object>
                        {
                            { "role", "tool" },
                            { "tool_call_id", tcId },
                            { "content", Json.Serialize(toolResult) }
                        });
                    }
                }

                return "Reached maximum tool-calling steps.";
            }
            catch
            {
                if (_messages.Count > rollbackIndex)
                {
                    _messages.RemoveRange(rollbackIndex, _messages.Count - rollbackIndex);
                }
                throw;
            }
        }

        private static List<Dictionary<string, object>> BuildOpenAiTools()
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var decl in RobotToolCatalog.GetDeclarations())
            {
                list.Add(new Dictionary<string, object>
                {
                    { "type", "function" },
                    { "function", decl }
                });
            }
            return list;
        }

        private static string PostJsonWithRetry(ProviderInfo provider, string apiKey, string jsonBody)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    return PostJson(provider, apiKey, jsonBody);
                }
                catch (InvalidOperationException ex)
                {
                    bool isTransient = ex.Message.Contains("503") || ex.Message.Contains("429") || ex.Message.Contains("rate_limit_exceeded");
                    if (!isTransient || attempt == 2) throw;
                    System.Threading.Thread.Sleep(4000 * (attempt + 1));
                }
            }
            throw new InvalidOperationException(provider.Name + " request failed.");
        }

        private static string PostJson(ProviderInfo provider, string apiKey, string jsonBody)
        {
            var req = (HttpWebRequest)WebRequest.Create(provider.BaseUrl);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                req.Headers.Add("Authorization", "Bearer " + apiKey);
            }
            if (string.Equals(provider.Name, "OpenRouter", StringComparison.OrdinalIgnoreCase))
            {
                req.Headers.Add("HTTP-Referer", "https://github.com/zanali2382019/robot-mcp");
                req.Headers.Add("X-Title", "Robot 2025 AI Assistant");
            }
            req.Timeout = 120000;

            byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = bytes.Length;
            using (Stream reqStream = req.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                if (wex.Response != null)
                {
                    using (var errReader = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        throw new InvalidOperationException(provider.Name + " API error: " + errReader.ReadToEnd());
                    }
                }
                throw;
            }
        }
    }
}

