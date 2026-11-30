using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotMCPBridge
{
    internal sealed class GeminiClient
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly List<Dictionary<string, object>> _history = new List<Dictionary<string, object>>();

        public void ClearHistory()
        {
            _history.Clear();
        }

        public string SendMessage(
            string userText,
            AiSettings settings,
            Func<string, Dictionary<string, object>, object> executeTool,
            Action<string> onToolLog)
        {
            if (string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                throw new InvalidOperationException("Gemini API Key is not set. Click 'API Key' to enter your key.");
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            _history.Add(new Dictionary<string, object>
            {
                { "role", "user" },
                { "parts", new object[] { new Dictionary<string, object> { { "text", userText } } } }
            });
            int rollbackIndex = _history.Count - 1;

            try
            {
                var toolsPayload = new object[]
                {
                    new Dictionary<string, object>
                    {
                        { "functionDeclarations", RobotToolCatalog.GetDeclarations() }
                    }
                };

                var systemInstruction = new Dictionary<string, object>
                {
                    {
                        "parts", new object[]
                        {
                            new Dictionary<string, object> { { "text", RobotToolCatalog.SystemPrompt } }
                        }
                    }
                };

                string model = settings.Model;
                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(model) + ":generateContent";

                for (int step = 0; step < 12; step++)
                {
                    var body = new Dictionary<string, object>
                    {
                        { "systemInstruction", systemInstruction },
                        { "contents", _history },
                        { "tools", toolsPayload }
                    };

                    string responseJson = PostJsonWithRetry(url, settings.ApiKey.Trim(), Json.Serialize(body));
                    var resp = Json.Deserialize<Dictionary<string, object>>(responseJson);

                    var candidates = resp != null && resp.ContainsKey("candidates") ? resp["candidates"] as ArrayList : null;
                    if (candidates == null || candidates.Count == 0)
                    {
                        throw new InvalidOperationException("Gemini returned no candidates.");
                    }

                    var firstCand = candidates[0] as Dictionary<string, object>;
                    var content = firstCand != null && firstCand.ContainsKey("content")
                        ? firstCand["content"] as Dictionary<string, object>
                        : null;

                    if (content == null || !content.ContainsKey("parts"))
                    {
                        throw new InvalidOperationException("Gemini candidate has no content parts.");
                    }

                    _history.Add(content);

                    var parts = content["parts"] as ArrayList;
                    var functionCalls = new List<Dictionary<string, object>>();
                    var textReply = new StringBuilder();

                    if (parts != null)
                    {
                        foreach (object partObj in parts)
                        {
                            var part = partObj as Dictionary<string, object>;
                            if (part == null) continue;
                            if (part.ContainsKey("text") && part["text"] != null)
                            {
                                textReply.Append(Convert.ToString(part["text"]));
                            }
                            if (part.ContainsKey("functionCall") && part["functionCall"] is Dictionary<string, object>)
                            {
                                functionCalls.Add((Dictionary<string, object>)part["functionCall"]);
                            }
                        }
                    }

                    if (functionCalls.Count == 0)
                    {
                        return textReply.ToString();
                    }

                    var responseParts = new List<object>();
                    foreach (var fc in functionCalls)
                    {
                        string fnName = fc.ContainsKey("name") ? Convert.ToString(fc["name"]) : "";
                        var fnArgs = fc.ContainsKey("args") && fc["args"] is Dictionary<string, object>
                            ? (Dictionary<string, object>)fc["args"]
                            : new Dictionary<string, object>();

                        if (onToolLog != null) onToolLog("-> " + fnName + "(" + Json.Serialize(fnArgs) + ")");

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

                        responseParts.Add(new Dictionary<string, object>
                        {
                            {
                                "functionResponse", new Dictionary<string, object>
                                {
                                    { "name", fnName },
                                    {
                                        "response", new Dictionary<string, object>
                                        {
                                            { "result", toolResult }
                                        }
                                    }
                                }
                            }
                        });
                    }

                    _history.Add(new Dictionary<string, object>
                    {
                        { "role", "user" },
                        { "parts", responseParts }
                    });
                }

                return "Reached maximum tool-calling steps.";
            }
            catch
            {
                if (_history.Count > rollbackIndex)
                {
                    _history.RemoveRange(rollbackIndex, _history.Count - rollbackIndex);
                }
                throw;
            }
        }

        private static string PostJsonWithRetry(string url, string apiKey, string jsonBody)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    return PostJson(url, apiKey, jsonBody);
                }
                catch (InvalidOperationException ex)
                {
                    bool isTransient = ex.Message.Contains("503") || ex.Message.Contains("UNAVAILABLE") || ex.Message.Contains("429");
                    if (!isTransient || attempt == 2) throw;
                    System.Threading.Thread.Sleep(2000 * (attempt + 1));
                }
            }
            throw new InvalidOperationException("Gemini API request failed.");
        }

        private static string PostJson(string url, string apiKey, string jsonBody)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Headers.Add("x-goog-api-key", apiKey);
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
                        throw new InvalidOperationException("Gemini API error: " + errReader.ReadToEnd());
                    }
                }
                throw;
            }
        }
    }
}
