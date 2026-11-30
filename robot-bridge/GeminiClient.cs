using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotMCPBridge
{
    internal sealed class AiSettings
    {
        public string ApiKey { get; set; }
        public string Model { get; set; }

        public AiSettings()
        {
            ApiKey = "";
            Model = "gemini-3.8-flash";
        }

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "RobotMCP");
                return Path.Combine(dir, "settings.json");
            }
        }

        public static AiSettings Load()
        {
            var s = new AiSettings();
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = new JavaScriptSerializer();
                    var dict = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                    if (dict != null)
                    {
                        if (dict.ContainsKey("apiKey") && dict["apiKey"] != null) s.ApiKey = Convert.ToString(dict["apiKey"]);
                        if (dict.ContainsKey("model") && dict["model"] != null && !string.IsNullOrWhiteSpace(Convert.ToString(dict["model"])))
                        {
                            s.Model = Convert.ToString(dict["model"]);
                        }
                    }
                }
            }
            catch { }

            string envKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            if (string.IsNullOrWhiteSpace(s.ApiKey) && !string.IsNullOrWhiteSpace(envKey))
            {
                s.ApiKey = envKey;
            }
            return s;
        }

        public void Save()
        {
            string dir = Path.GetDirectoryName(SettingsPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var json = new JavaScriptSerializer();
            string content = json.Serialize(new Dictionary<string, object>
            {
                { "apiKey", ApiKey ?? "" },
                { "model", string.IsNullOrWhiteSpace(Model) ? "gemini-3.8-flash" : Model.Trim() }
            });
            File.WriteAllText(SettingsPath, content, Encoding.UTF8);
        }
    }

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
                throw new InvalidOperationException("Gemini API Key is not set. Click 'API Settings' to enter your free Google AI Studio key.");
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            _history.Add(new Dictionary<string, object>
            {
                { "role", "user" },
                { "parts", new object[] { new Dictionary<string, object> { { "text", userText } } } }
            });
            int historyRollbackIndex = _history.Count - 1;

            try
            {

            var toolsPayload = new object[]
            {
                new Dictionary<string, object>
                {
                    { "functionDeclarations", BuildFunctionDeclarations() }
                }
            };

            var systemInstruction = new Dictionary<string, object>
            {
                {
                    "parts", new object[]
                    {
                        new Dictionary<string, object>
                        {
                            {
                                "text",
                                "You are an expert structural engineering assistant embedded inside Autodesk Robot Structural Analysis Professional 2025. " +
                                "Use the provided tools to inspect, model, load, analyze, and read results from the active Robot project. " +
                                "Remember that RobotOM API units are SI: meters (m), Newtons (N), N*m, N/m, and N/m^2. " +
                                "When the user writes in Arabic, reply clearly in Arabic with exact engineering values."
                            }
                        }
                    }
                }
            };

            string model = string.IsNullOrWhiteSpace(settings.Model) ? "gemini-3.8-flash" : settings.Model.Trim();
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

                if (resp == null || !resp.ContainsKey("candidates"))
                {
                    throw new InvalidOperationException("Unexpected response from Gemini API.");
                }

                var candidates = resp["candidates"] as ArrayList;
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
                if (_history.Count > historyRollbackIndex)
                {
                    _history.RemoveRange(historyRollbackIndex, _history.Count - historyRollbackIndex);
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
                        string errBody = errReader.ReadToEnd();
                        throw new InvalidOperationException("Gemini API error: " + errBody);
                    }
                }
                throw;
            }
        }

        private static object[] BuildFunctionDeclarations()
        {
            return new object[]
            {
                Decl("say_hello", "Check Robot 2025 connection and active project.", Obj(new Dictionary<string, object>())),
                Decl("get_project_info", "Get active Robot 2025 project info, element counts, and analysis results availability.", Obj(new Dictionary<string, object>())),
                Decl("get_available_sections", "List available bar sections and materials in the active project.", Obj(new Dictionary<string, object>())),
                Decl("get_nodes", "List structural nodes and their coordinates/supports.", Obj(new Dictionary<string, object>
                {
                    { "selection", Prop("string", "Optional Robot node selection text.") },
                    { "limit", Prop("integer", "Maximum nodes to return.") }
                })),
                Decl("create_nodes", "Create structural nodes at (x, y, z) coordinates in meters.", Obj(new Dictionary<string, object>
                {
                    {
                        "nodes", new Dictionary<string, object>
                        {
                            { "type", "array" },
                            { "description", "Array of nodes with x, y, z (m) and optional id." },
                            {
                                "items", Obj(new Dictionary<string, object>
                                {
                                    { "id", Prop("integer", "Optional node ID.") },
                                    { "x", Prop("number", "X in meters") },
                                    { "y", Prop("number", "Y in meters") },
                                    { "z", Prop("number", "Z in meters") }
                                }, new[] { "x", "y", "z" })
                            }
                        }
                    }
                }, new[] { "nodes" })),
                Decl("get_bars", "List structural bars with nodes, lengths, sections, and materials.", Obj(new Dictionary<string, object>
                {
                    { "selection", Prop("string", "Optional Robot bar selection text.") },
                    { "limit", Prop("integer", "Maximum bars to return.") }
                })),
                Decl("create_bars", "Create bars (columns/beams) between existing nodes.", Obj(new Dictionary<string, object>
                {
                    {
                        "bars", new Dictionary<string, object>
                        {
                            { "type", "array" },
                            {
                                "items", Obj(new Dictionary<string, object>
                                {
                                    { "id", Prop("integer", "Optional bar ID.") },
                                    { "startNode", Prop("integer", "Start node ID.") },
                                    { "endNode", Prop("integer", "End node ID.") },
                                    { "section", Prop("string", "Section label name.") },
                                    { "material", Prop("string", "Material name.") },
                                    { "gamma", Prop("number", "Gamma angle in degrees.") }
                                }, new[] { "startNode", "endNode" })
                            }
                        }
                    }
                }, new[] { "bars" })),
                Decl("set_bar_section", "Assign section and/or material to bars.", Obj(new Dictionary<string, object>
                {
                    { "barIds", IntArray("Bar IDs.") },
                    { "section", Prop("string", "Section name.") },
                    { "material", Prop("string", "Material name.") }
                })),
                Decl("set_supports", "Assign nodal supports (Fixed, Pinned, Roller, Custom).", Obj(new Dictionary<string, object>
                {
                    { "nodeIds", IntArray("Node IDs.") },
                    { "supportType", Prop("string", "Fixed, Pinned, Roller, or Custom.") },
                    { "ux", Prop("boolean", "Restrain UX") },
                    { "uy", Prop("boolean", "Restrain UY") },
                    { "uz", Prop("boolean", "Restrain UZ") },
                    { "rx", Prop("boolean", "Restrain RX") },
                    { "ry", Prop("boolean", "Restrain RY") },
                    { "rz", Prop("boolean", "Restrain RZ") }
                }, new[] { "nodeIds", "supportType" })),
                Decl("create_panel", "Create a slab or wall panel from 3D contour points.", Obj(new Dictionary<string, object>
                {
                    {
                        "points", new Dictionary<string, object>
                        {
                            { "type", "array" },
                            {
                                "items", Obj(new Dictionary<string, object>
                                {
                                    { "x", Prop("number", "X (m)") },
                                    { "y", Prop("number", "Y (m)") },
                                    { "z", Prop("number", "Z (m)") }
                                }, new[] { "x", "y", "z" })
                            }
                        }
                    },
                    { "thickness", Prop("number", "Thickness in meters.") },
                    { "material", Prop("string", "Material name.") }
                }, new[] { "points" })),
                Decl("create_load_case", "Create a simple static load case.", Obj(new Dictionary<string, object>
                {
                    { "id", Prop("integer", "Optional case ID.") },
                    { "name", Prop("string", "Case name.") },
                    { "nature", Prop("string", "DEAD, LIVE, WIND, SNOW, SEISMIC, etc.") }
                }, new[] { "name" })),
                Decl("add_nodal_load", "Apply nodal forces (N) and moments (N*m).", Obj(new Dictionary<string, object>
                {
                    { "caseId", Prop("integer", "Load case ID.") },
                    { "nodeIds", IntArray("Node IDs.") },
                    { "fx", Prop("number", "FX (N)") },
                    { "fy", Prop("number", "FY (N)") },
                    { "fz", Prop("number", "FZ (N)") },
                    { "mx", Prop("number", "MX (N*m)") },
                    { "my", Prop("number", "MY (N*m)") },
                    { "mz", Prop("number", "MZ (N*m)") }
                }, new[] { "caseId", "nodeIds" })),
                Decl("add_bar_uniform_load", "Apply uniform distributed load (N/m) on bars.", Obj(new Dictionary<string, object>
                {
                    { "caseId", Prop("integer", "Load case ID.") },
                    { "barIds", IntArray("Bar IDs.") },
                    { "px", Prop("number", "PX (N/m)") },
                    { "py", Prop("number", "PY (N/m)") },
                    { "pz", Prop("number", "PZ (N/m, negative=downward)") },
                    { "isLocal", Prop("boolean", "Local axes if true.") }
                }, new[] { "caseId", "barIds" })),
                Decl("add_surface_load", "Apply uniform surface load (N/m^2) on panels.", Obj(new Dictionary<string, object>
                {
                    { "caseId", Prop("integer", "Load case ID.") },
                    { "panelIds", IntArray("Panel IDs.") },
                    { "px", Prop("number", "PX (N/m^2)") },
                    { "py", Prop("number", "PY (N/m^2)") },
                    { "pz", Prop("number", "PZ (N/m^2)") }
                }, new[] { "caseId", "panelIds" })),
                Decl("create_load_combination", "Create ULS or SLS load combination.", Obj(new Dictionary<string, object>
                {
                    { "name", Prop("string", "Combination name.") },
                    { "combinationType", Prop("string", "ULS or SLS.") },
                    {
                        "factors", new Dictionary<string, object>
                        {
                            { "type", "array" },
                            {
                                "items", Obj(new Dictionary<string, object>
                                {
                                    { "caseId", Prop("integer", "Case ID.") },
                                    { "factor", Prop("number", "Factor.") }
                                }, new[] { "caseId", "factor" })
                            }
                        }
                    }
                }, new[] { "name", "factors" })),
                Decl("run_calculation", "Run structural analysis calculation on the active Robot 2025 model.", Obj(new Dictionary<string, object>())),
                Decl("get_analysis_results", "Get displacements, support reactions, and bar forces for a load case.", Obj(new Dictionary<string, object>
                {
                    { "caseId", Prop("integer", "Load case or combination ID.") },
                    { "nodeIds", IntArray("Optional node IDs.") },
                    { "barIds", IntArray("Optional bar IDs.") }
                }, new[] { "caseId" })),
                Decl("delete_elements", "Delete nodes, bars, panels, or load cases by IDs.", Obj(new Dictionary<string, object>
                {
                    { "elementType", Prop("string", "node, bar, panel, or case.") },
                    { "ids", IntArray("IDs to delete.") }
                }, new[] { "elementType", "ids" }))
            };
        }

        private static Dictionary<string, object> Decl(string name, string description, Dictionary<string, object> parameters)
        {
            return new Dictionary<string, object>
            {
                { "name", name },
                { "description", description },
                { "parameters", parameters }
            };
        }

        private static Dictionary<string, object> Obj(Dictionary<string, object> props, string[] required = null)
        {
            var d = new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", props }
            };
            if (required != null && required.Length > 0)
            {
                d["required"] = required;
            }
            return d;
        }

        private static Dictionary<string, object> Prop(string type, string description)
        {
            return new Dictionary<string, object>
            {
                { "type", type },
                { "description", description }
            };
        }

        private static Dictionary<string, object> IntArray(string description)
        {
            return new Dictionary<string, object>
            {
                { "type", "array" },
                { "description", description },
                { "items", new Dictionary<string, object> { { "type", "integer" } } }
            };
        }
    }
}

