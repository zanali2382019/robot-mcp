using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace RobotMCPBridge
{
    internal sealed class ProviderInfo
    {
        public string Name { get; set; }
        public string BaseUrl { get; set; }
        public string DefaultModel { get; set; }
        public string[] Models { get; set; }
        public string KeyUrl { get; set; }
    }

    internal static class ProviderRegistry
    {
        public static readonly ProviderInfo[] All = new[]
        {
            new ProviderInfo
            {
                Name = "Gemini",
                BaseUrl = "https://generativelanguage.googleapis.com/v1beta",
                DefaultModel = "gemini-flash-lite-latest",
                Models = new[] { "gemini-flash-lite-latest", "gemini-3.1-flash-lite", "gemini-3.5-flash-lite", "gemini-3.8-flash" },
                KeyUrl = "https://aistudio.google.com/apikey"
            },
            new ProviderInfo
            {
                Name = "Groq",
                BaseUrl = "https://api.groq.com/openai/v1/chat/completions",
                DefaultModel = "qwen/qwen3.8-27b",
                Models = new[] { "qwen/qwen3.8-27b", "openai/gpt-oss-120b", "openai/gpt-oss-20b" },
                KeyUrl = "https://console.groq.com/keys"
            },
            new ProviderInfo
            {
                Name = "OpenRouter",
                BaseUrl = "https://openrouter.ai/api/v1/chat/completions",
                DefaultModel = "meta-llama/llama-3.3-70b-instruct:free",
                Models = new[]
                {
                    "meta-llama/llama-3.3-70b-instruct:free",
                    "deepseek/deepseek-chat-v3-0324:free",
                    "anthropic/claude-3.7-sonnet",
                    "openai/gpt-4o-mini"
                },
                KeyUrl = "https://openrouter.ai/keys"
            },
            new ProviderInfo
            {
                Name = "DeepSeek",
                BaseUrl = "https://api.deepseek.com/v1/chat/completions",
                DefaultModel = "deepseek-chat",
                Models = new[] { "deepseek-chat", "deepseek-reasoner" },
                KeyUrl = "https://platform.deepseek.com/api_keys"
            },
            new ProviderInfo
            {
                Name = "OpenAI",
                BaseUrl = "https://api.openai.com/v1/chat/completions",
                DefaultModel = "gpt-4o-mini",
                Models = new[] { "gpt-4o-mini", "gpt-4o", "gpt-4.1-mini" },
                KeyUrl = "https://platform.openai.com/api-keys"
            },
            new ProviderInfo
            {
                Name = "Ollama",
                BaseUrl = "http://localhost:11434/v1/chat/completions",
                DefaultModel = "llama3.1",
                Models = new[] { "llama3.1", "qwen2.5", "mistral" },
                KeyUrl = "https://ollama.com"
            }
        };

        public static ProviderInfo Get(string name)
        {
            foreach (var p in All)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
                }
            }
            return All[0];
        }
    }

    internal sealed class AiSettings
    {
        public string Provider { get; set; }
        public Dictionary<string, string> ApiKeys { get; set; }
        public Dictionary<string, string> Models { get; set; }

        public AiSettings()
        {
            Provider = "Gemini";
            ApiKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Models = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string ApiKey
        {
            get
            {
                string val;
                if (ApiKeys.TryGetValue(Provider, out val) && !string.IsNullOrWhiteSpace(val)) return val;
                return "";
            }
            set { ApiKeys[Provider] = value ?? ""; }
        }

        public string Model
        {
            get
            {
                string val;
                if (Models.TryGetValue(Provider, out val) && !string.IsNullOrWhiteSpace(val)) return val;
                return ProviderRegistry.Get(Provider).DefaultModel;
            }
            set { Models[Provider] = value ?? ""; }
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
                        if (dict.ContainsKey("provider") && dict["provider"] != null)
                        {
                            s.Provider = Convert.ToString(dict["provider"]);
                        }
                        if (dict.ContainsKey("apiKeys") && dict["apiKeys"] is Dictionary<string, object>)
                        {
                            foreach (var kv in (Dictionary<string, object>)dict["apiKeys"])
                            {
                                s.ApiKeys[kv.Key] = kv.Value != null ? Convert.ToString(kv.Value) : "";
                            }
                        }
                        if (dict.ContainsKey("models") && dict["models"] is Dictionary<string, object>)
                        {
                            foreach (var kv in (Dictionary<string, object>)dict["models"])
                            {
                                s.Models[kv.Key] = kv.Value != null ? Convert.ToString(kv.Value) : "";
                            }
                        }
                        // Migrate legacy single apiKey/model if present
                        if (dict.ContainsKey("apiKey") && dict["apiKey"] != null && !s.ApiKeys.ContainsKey("Gemini"))
                        {
                            s.ApiKeys["Gemini"] = Convert.ToString(dict["apiKey"]);
                        }
                    }
                }
            }
            catch { }

            return s;
        }

        public void Save()
        {
            string dir = Path.GetDirectoryName(SettingsPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var json = new JavaScriptSerializer();
            string content = json.Serialize(new Dictionary<string, object>
            {
                { "provider", Provider ?? "Gemini" },
                { "apiKeys", ApiKeys },
                { "models", Models }
            });
            File.WriteAllText(SettingsPath, content, Encoding.UTF8);
        }
    }

    internal static class RobotToolCatalog
    {
        public const string SystemPrompt =
            "You are an expert structural engineering assistant embedded inside Autodesk Robot Structural Analysis Professional 2025. " +
            "Use the provided tools to inspect, model, load, analyze, and read results from the active Robot project. " +
            "Remember that RobotOM API units are SI: meters (m), Newtons (N), N*m, N/m, and N/m^2. " +
            "When the user writes in Arabic, reply clearly in Arabic with exact engineering values.";

        public static List<Dictionary<string, object>> GetDeclarations()
        {
            return new List<Dictionary<string, object>>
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
            if (required != null && required.Length > 0) d["required"] = required;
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

