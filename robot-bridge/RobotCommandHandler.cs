using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using RobotOM;

namespace RobotMCPBridge
{
    internal sealed class RobotCommandHandler
    {
        private IRobotApplication _app;
        private readonly bool _hostedInAddIn;

        public RobotCommandHandler()
        {
            _hostedInAddIn = false;
        }

        public RobotCommandHandler(IRobotApplication existingApp)
        {
            _app = existingApp;
            _hostedInAddIn = true;
        }

        public object Execute(string method, Dictionary<string, object> p)
        {
            switch (method)
            {
                case "say_hello":
                    return SayHello(p);
                case "connect_or_launch_robot":
                    return ConnectOrLaunch(p);
                case "get_project_info":
                    return GetProjectInfo();
                case "create_nodes":
                    return CreateNodes(p);
                case "get_nodes":
                    return GetNodes(p);
                case "create_bars":
                    return CreateBars(p);
                case "get_bars":
                    return GetBars(p);
                case "set_supports":
                    return SetSupports(p);
                case "get_available_sections":
                    return GetAvailableSections();
                case "set_bar_section":
                    return SetBarSection(p);
                case "create_panel":
                    return CreatePanel(p);
                case "create_load_case":
                    return CreateLoadCase(p);
                case "add_nodal_load":
                    return AddNodalLoad(p);
                case "add_bar_uniform_load":
                    return AddBarUniformLoad(p);
                case "add_surface_load":
                    return AddSurfaceLoad(p);
                case "create_load_combination":
                    return CreateLoadCombination(p);
                case "run_calculation":
                    return RunCalculation();
                case "get_analysis_results":
                    return GetAnalysisResults(p);
                case "delete_elements":
                    return DeleteElements(p);
                default:
                    throw new InvalidOperationException("Unknown Robot MCP method: " + method);
            }
        }

        private IRobotApplication GetRobotApp(bool autoLaunchIfMissing = false)
        {
            if (_app != null)
            {
                if (_hostedInAddIn)
                {
                    return _app;
                }
                try
                {
                    var _ = _app.Visible;
                    return _app;
                }
                catch
                {
                    _app = null;
                }
            }

            try
            {
                _app = (IRobotApplication)Marshal.GetActiveObject("Robot.Application");
                return _app;
            }
            catch
            {
                bool isRobotProcessRunning = Process.GetProcessesByName("robot").Length > 0;
                if (isRobotProcessRunning)
                {
                    throw new InvalidOperationException(
                        "Robot 2025 process is running, but COM could not attach (Marshal.GetActiveObject failed). " +
                        "If Robot 2025 is running as Administrator, please run RobotMCPBridge.exe as Administrator as well (or launch Robot 2025 without Administrator elevation).");
                }
                if (!autoLaunchIfMissing)
                {
                    throw new InvalidOperationException(
                        "Autodesk Robot Structural Analysis 2025 is not running. Please open Robot 2025 or call connect_or_launch_robot with launch=true.");
                }
            }

            _app = new RobotApplication();
            _app.Interactive = 1;
            _app.Visible = 1;
            return _app;
        }

        private IRobotStructure GetStructure()
        {
            IRobotApplication app = GetRobotApp(false);
            if (app.Project == null || app.Project.IsActive == 0)
            {
                throw new InvalidOperationException("No active project is open in Robot Structural Analysis 2025.");
            }
            return app.Project.Structure;
        }

        private object SayHello(Dictionary<string, object> p)
        {
            bool robotRunning = false;
            string projectName = null;
            string robotType = null;
            try
            {
                IRobotApplication app = GetRobotApp(false);
                robotRunning = true;
                if (app.Project != null && app.Project.IsActive != 0)
                {
                    projectName = app.Project.Name;
                    robotType = app.Project.Type.ToString();
                }
            }
            catch
            {
                robotRunning = false;
            }

            return new Dictionary<string, object>
            {
                { "status", "ok" },
                { "bridge", "RobotMCPBridge (Robot Structural Analysis 2025)" },
                { "robotRunning", robotRunning },
                { "projectName", projectName },
                { "projectType", robotType }
            };
        }

        private object ConnectOrLaunch(Dictionary<string, object> p)
        {
            bool launch = GetBool(p, "launch", true);
            string projectTypeStr = GetString(p, "newProjectType", null);

            IRobotApplication app = GetRobotApp(launch);
            app.Visible = 1;
            app.Interactive = 1;

            if (!string.IsNullOrWhiteSpace(projectTypeStr))
            {
                IRobotProjectType pt = ParseProjectType(projectTypeStr);
                app.Project.New(pt);
            }
            else if (app.Project == null || app.Project.IsActive == 0)
            {
                app.Project.New(IRobotProjectType.I_PT_FRAME_3D);
            }

            return new Dictionary<string, object>
            {
                { "connected", true },
                { "projectName", app.Project.Name },
                { "projectType", app.Project.Type.ToString() }
            };
        }

        private object GetProjectInfo()
        {
            IRobotApplication app = GetRobotApp(false);
            IRobotProject proj = app.Project;
            if (proj == null || proj.IsActive == 0)
            {
                return new Dictionary<string, object>
                {
                    { "isActive", false }
                };
            }

            IRobotStructure st = proj.Structure;
            int nodeCount = st.Nodes.GetAll().Count;
            int barCount = st.Bars.GetAll().Count;
            int objCount = st.Objects.GetAll().Count;
            int caseCount = st.Cases.GetAll().Count;
            int resultsAvailable = proj.CalcEngine != null && st.Results != null ? st.Results.Available : 0;

            return new Dictionary<string, object>
            {
                { "isActive", true },
                { "name", proj.Name },
                { "fileName", proj.FileName },
                { "projectType", proj.Type.ToString() },
                { "nodesCount", nodeCount },
                { "barsCount", barCount },
                { "objectsCount", objCount },
                { "casesCount", caseCount },
                { "resultsAvailable", resultsAvailable != 0 }
            };
        }

        private object CreateNodes(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            var nodesList = GetDictList(p, "nodes");
            if (nodesList.Count == 0)
            {
                throw new ArgumentException("Parameter 'nodes' must be a non-empty array.");
            }

            var created = new List<Dictionary<string, object>>();
            st.Nodes.BeginMultiOperation();
            try
            {
                foreach (var n in nodesList)
                {
                    int id = GetInt(n, "id", 0);
                    if (id <= 0)
                    {
                        id = st.Nodes.FreeNumber;
                    }
                    double x = GetDouble(n, "x", 0.0);
                    double y = GetDouble(n, "y", 0.0);
                    double z = GetDouble(n, "z", 0.0);

                    st.Nodes.Create(id, x, y, z);
                    created.Add(new Dictionary<string, object>
                    {
                        { "id", id },
                        { "x", x },
                        { "y", y },
                        { "z", z }
                    });
                }
            }
            finally
            {
                st.Nodes.EndMultiOperation();
            }

            return new Dictionary<string, object>
            {
                { "createdCount", created.Count },
                { "nodes", created }
            };
        }

        private object GetNodes(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            string selectionText = GetString(p, "selection", null);
            int limit = GetInt(p, "limit", 500);

            IRobotCollection col;
            if (!string.IsNullOrWhiteSpace(selectionText))
            {
                RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_NODE);
                sel.FromText(selectionText);
                col = st.Nodes.GetMany(sel);
            }
            else
            {
                col = st.Nodes.GetAll();
            }

            var items = new List<Dictionary<string, object>>();
            int count = Math.Min(col.Count, limit);
            for (int i = 1; i <= count; i++)
            {
                IRobotNode node = (IRobotNode)col.Get(i);
                string supportName = null;
                if (node.HasLabel(IRobotLabelType.I_LT_SUPPORT) != 0)
                {
                    supportName = node.GetLabelName(IRobotLabelType.I_LT_SUPPORT);
                }
                items.Add(new Dictionary<string, object>
                {
                    { "id", node.Number },
                    { "x", node.X },
                    { "y", node.Y },
                    { "z", node.Z },
                    { "support", supportName }
                });
            }

            return new Dictionary<string, object>
            {
                { "totalCount", col.Count },
                { "returnedCount", items.Count },
                { "nodes", items }
            };
        }

        private object CreateBars(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            var barsList = GetDictList(p, "bars");
            if (barsList.Count == 0)
            {
                throw new ArgumentException("Parameter 'bars' must be a non-empty array.");
            }

            var created = new List<Dictionary<string, object>>();
            foreach (var b in barsList)
            {
                int id = GetInt(b, "id", 0);
                if (id <= 0)
                {
                    id = st.Bars.FreeNumber;
                }
                int startNode = GetInt(b, "startNode", 0);
                int endNode = GetInt(b, "endNode", 0);
                if (startNode <= 0 || endNode <= 0)
                {
                    throw new ArgumentException("Each bar must specify valid 'startNode' and 'endNode'.");
                }

                st.Bars.Create(id, startNode, endNode);

                string section = GetString(b, "section", null);
                string material = GetString(b, "material", null);
                double? gamma = GetNullableDouble(b, "gamma");

                if (!string.IsNullOrWhiteSpace(section))
                {
                    RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_BAR);
                    sel.FromText(id.ToString(CultureInfo.InvariantCulture));
                    st.Bars.SetLabel(sel, IRobotLabelType.I_LT_BAR_SECTION, section);
                }

                if (!string.IsNullOrWhiteSpace(material))
                {
                    RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_BAR);
                    sel.FromText(id.ToString(CultureInfo.InvariantCulture));
                    st.Bars.SetLabel(sel, IRobotLabelType.I_LT_MATERIAL, material);
                }

                IRobotBar bar = (IRobotBar)st.Bars.Get(id);
                if (gamma.HasValue)
                {
                    bar.Gamma = gamma.Value;
                }

                created.Add(new Dictionary<string, object>
                {
                    { "id", id },
                    { "startNode", bar.StartNode },
                    { "endNode", bar.EndNode },
                    { "length", bar.Length },
                    { "section", section },
                    { "material", material }
                });
            }

            return new Dictionary<string, object>
            {
                { "createdCount", created.Count },
                { "bars", created }
            };
        }

        private object GetBars(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            string selectionText = GetString(p, "selection", null);
            int limit = GetInt(p, "limit", 500);

            IRobotCollection col;
            if (!string.IsNullOrWhiteSpace(selectionText))
            {
                RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_BAR);
                sel.FromText(selectionText);
                col = st.Bars.GetMany(sel);
            }
            else
            {
                col = st.Bars.GetAll();
            }

            var items = new List<Dictionary<string, object>>();
            int count = Math.Min(col.Count, limit);
            for (int i = 1; i <= count; i++)
            {
                IRobotBar bar = (IRobotBar)col.Get(i);
                string section = bar.HasLabel(IRobotLabelType.I_LT_BAR_SECTION) != 0
                    ? bar.GetLabelName(IRobotLabelType.I_LT_BAR_SECTION)
                    : null;
                string material = bar.HasLabel(IRobotLabelType.I_LT_MATERIAL) != 0
                    ? bar.GetLabelName(IRobotLabelType.I_LT_MATERIAL)
                    : null;

                items.Add(new Dictionary<string, object>
                {
                    { "id", bar.Number },
                    { "startNode", bar.StartNode },
                    { "endNode", bar.EndNode },
                    { "length", bar.Length },
                    { "gamma", bar.Gamma },
                    { "section", section },
                    { "material", material }
                });
            }

            return new Dictionary<string, object>
            {
                { "totalCount", col.Count },
                { "returnedCount", items.Count },
                { "bars", items }
            };
        }

        private object SetSupports(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            string nodeSelection = GetString(p, "nodeSelection", null);
            if (string.IsNullOrWhiteSpace(nodeSelection))
            {
                var ids = GetIntList(p, "nodeIds");
                if (ids.Count == 0)
                {
                    throw new ArgumentException("Provide 'nodeIds' or 'nodeSelection'.");
                }
                nodeSelection = string.Join(" ", ids);
            }

            string supportType = GetString(p, "supportType", "Pinned");
            string labelName = GetString(p, "labelName", null);

            if (string.IsNullOrWhiteSpace(labelName))
            {
                labelName = "MCP_" + supportType;
            }

            if (st.Labels.Exist(IRobotLabelType.I_LT_SUPPORT, labelName) == 0)
            {
                IRobotLabel label = st.Labels.Create(IRobotLabelType.I_LT_SUPPORT, labelName);
                IRobotNodeSupportData data = (IRobotNodeSupportData)label.Data;

                switch (supportType.ToLowerInvariant())
                {
                    case "fixed":
                    case "encastre":
                        data.UX = 1; data.UY = 1; data.UZ = 1;
                        data.RX = 1; data.RY = 1; data.RZ = 1;
                        break;
                    case "pinned":
                    case "hinged":
                        data.UX = 1; data.UY = 1; data.UZ = 1;
                        data.RX = 0; data.RY = 0; data.RZ = 0;
                        break;
                    case "roller":
                    case "rollerz":
                        data.UX = 0; data.UY = 0; data.UZ = 1;
                        data.RX = 0; data.RY = 0; data.RZ = 0;
                        break;
                    case "custom":
                        data.UX = GetBool(p, "ux", false) ? 1 : 0;
                        data.UY = GetBool(p, "uy", false) ? 1 : 0;
                        data.UZ = GetBool(p, "uz", false) ? 1 : 0;
                        data.RX = GetBool(p, "rx", false) ? 1 : 0;
                        data.RY = GetBool(p, "ry", false) ? 1 : 0;
                        data.RZ = GetBool(p, "rz", false) ? 1 : 0;
                        break;
                    default:
                        throw new ArgumentException("Unsupported supportType: " + supportType);
                }

                st.Labels.Store(label);
            }

            RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_NODE);
            sel.FromText(nodeSelection);
            st.Nodes.SetLabel(sel, IRobotLabelType.I_LT_SUPPORT, labelName);

            return new Dictionary<string, object>
            {
                { "supportLabel", labelName },
                { "nodeSelection", nodeSelection }
            };
        }

        private object GetAvailableSections()
        {
            IRobotStructure st = GetStructure();
            var sections = new List<string>();
            RobotNamesArray secArr = st.Labels.GetAvailableNames(IRobotLabelType.I_LT_BAR_SECTION);
            for (int i = 1; i <= secArr.Count; i++)
            {
                sections.Add(secArr.Get(i));
            }

            var materials = new List<string>();
            RobotNamesArray matArr = st.Labels.GetAvailableNames(IRobotLabelType.I_LT_MATERIAL);
            for (int i = 1; i <= matArr.Count; i++)
            {
                materials.Add(matArr.Get(i));
            }

            return new Dictionary<string, object>
            {
                { "sections", sections },
                { "materials", materials }
            };
        }

        private object SetBarSection(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            string barSelection = GetString(p, "barSelection", null);
            if (string.IsNullOrWhiteSpace(barSelection))
            {
                var ids = GetIntList(p, "barIds");
                if (ids.Count == 0)
                {
                    throw new ArgumentException("Provide 'barIds' or 'barSelection'.");
                }
                barSelection = string.Join(" ", ids);
            }

            string section = GetString(p, "section", null);
            string material = GetString(p, "material", null);

            RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_BAR);
            sel.FromText(barSelection);

            if (!string.IsNullOrWhiteSpace(section))
            {
                st.Bars.SetLabel(sel, IRobotLabelType.I_LT_BAR_SECTION, section);
            }
            if (!string.IsNullOrWhiteSpace(material))
            {
                st.Bars.SetLabel(sel, IRobotLabelType.I_LT_MATERIAL, material);
            }

            return new Dictionary<string, object>
            {
                { "barSelection", barSelection },
                { "section", section },
                { "material", material }
            };
        }

        private object CreatePanel(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            var pts = GetDictList(p, "points");
            if (pts.Count < 3)
            {
                throw new ArgumentException("A panel requires at least 3 contour points.");
            }

            int id = GetInt(p, "id", 0);
            if (id <= 0)
            {
                id = st.Objects.FreeNumber;
            }

            RobotPointsArray arr = (RobotPointsArray)GetRobotApp(false).CmpntFactory.Create(IRobotComponentType.I_CT_POINTS_ARRAY);
            arr.SetSize(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                double x = GetDouble(pts[i], "x", 0.0);
                double y = GetDouble(pts[i], "y", 0.0);
                double z = GetDouble(pts[i], "z", 0.0);
                arr.Set(i + 1, x, y, z);
            }

            st.Objects.CreateContour(id, arr);

            string thicknessName = GetString(p, "thicknessName", null);
            double? thicknessMeters = GetNullableDouble(p, "thickness");
            string material = GetString(p, "material", null);

            if (thicknessMeters.HasValue && string.IsNullOrWhiteSpace(thicknessName))
            {
                thicknessName = "MCP_TH_" + thicknessMeters.Value.ToString("0.###", CultureInfo.InvariantCulture);
            }

            if (!string.IsNullOrWhiteSpace(thicknessName))
            {
                if (st.Labels.Exist(IRobotLabelType.I_LT_PANEL_THICKNESS, thicknessName) == 0 && thicknessMeters.HasValue)
                {
                    IRobotLabel thLabel = st.Labels.Create(IRobotLabelType.I_LT_PANEL_THICKNESS, thicknessName);
                    IRobotThicknessData thData = (IRobotThicknessData)thLabel.Data;
                    thData.ThicknessType = IRobotThicknessType.I_TT_HOMOGENEOUS;
                    IRobotThicknessHomoData homo = (IRobotThicknessHomoData)thData.Data;
                    homo.ThickConst = thicknessMeters.Value;
                    if (!string.IsNullOrWhiteSpace(material))
                    {
                        thData.MaterialName = material;
                    }
                    st.Labels.Store(thLabel);
                }

                RobotSelection sel = st.Selections.Create(IRobotObjectType.I_OT_PANEL);
                sel.FromText(id.ToString(CultureInfo.InvariantCulture));
                st.Objects.SetLabel(sel, IRobotLabelType.I_LT_PANEL_THICKNESS, thicknessName);
            }

            return new Dictionary<string, object>
            {
                { "id", id },
                { "pointsCount", pts.Count },
                { "thicknessName", thicknessName }
            };
        }

        private object CreateLoadCase(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            int id = GetInt(p, "id", 0);
            if (id <= 0)
            {
                id = st.Cases.FreeNumber;
            }
            string name = GetString(p, "name", "Case " + id);
            string natureStr = GetString(p, "nature", "PERMANENT");
            IRobotCaseNature nature = ParseCaseNature(natureStr);

            RobotSimpleCase sc = st.Cases.CreateSimple(id, name, nature, IRobotCaseAnalizeType.I_CAT_STATIC_LINEAR);
            return new Dictionary<string, object>
            {
                { "id", sc.Number },
                { "name", sc.Name },
                { "nature", nature.ToString() }
            };
        }

        private object AddNodalLoad(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            int caseId = GetInt(p, "caseId", 1);
            string nodeSelection = GetString(p, "nodeSelection", null);
            if (string.IsNullOrWhiteSpace(nodeSelection))
            {
                var ids = GetIntList(p, "nodeIds");
                nodeSelection = string.Join(" ", ids);
            }
            if (string.IsNullOrWhiteSpace(nodeSelection))
            {
                throw new ArgumentException("Provide 'nodeIds' or 'nodeSelection'.");
            }

            RobotSimpleCase sc = (RobotSimpleCase)st.Cases.Get(caseId);
            IRobotLoadRecord rec = sc.Records.Create(IRobotLoadRecordType.I_LRT_NODE_FORCE);
            rec.Objects.FromText(nodeSelection);
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_FX, GetDouble(p, "fx", 0.0));
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_FY, GetDouble(p, "fy", 0.0));
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_FZ, GetDouble(p, "fz", 0.0));
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_CX, GetDouble(p, "mx", 0.0));
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_CY, GetDouble(p, "my", 0.0));
            rec.SetValue((short)IRobotNodeForceRecordValues.I_NFRV_CZ, GetDouble(p, "mz", 0.0));

            return new Dictionary<string, object>
            {
                { "caseId", caseId },
                { "nodeSelection", nodeSelection },
                { "fx", GetDouble(p, "fx", 0.0) },
                { "fy", GetDouble(p, "fy", 0.0) },
                { "fz", GetDouble(p, "fz", 0.0) }
            };
        }

        private object AddBarUniformLoad(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            int caseId = GetInt(p, "caseId", 1);
            string barSelection = GetString(p, "barSelection", null);
            if (string.IsNullOrWhiteSpace(barSelection))
            {
                var ids = GetIntList(p, "barIds");
                barSelection = string.Join(" ", ids);
            }
            if (string.IsNullOrWhiteSpace(barSelection))
            {
                throw new ArgumentException("Provide 'barIds' or 'barSelection'.");
            }

            RobotSimpleCase sc = (RobotSimpleCase)st.Cases.Get(caseId);
            IRobotLoadRecord rec = sc.Records.Create(IRobotLoadRecordType.I_LRT_BAR_UNIFORM);
            rec.Objects.FromText(barSelection);
            rec.SetValue((short)IRobotBarUniformRecordValues.I_BURV_PX, GetDouble(p, "px", 0.0));
            rec.SetValue((short)IRobotBarUniformRecordValues.I_BURV_PY, GetDouble(p, "py", 0.0));
            rec.SetValue((short)IRobotBarUniformRecordValues.I_BURV_PZ, GetDouble(p, "pz", 0.0));
            rec.SetValue((short)IRobotBarUniformRecordValues.I_BURV_LOCAL, GetBool(p, "isLocal", false) ? 1.0 : 0.0);
            rec.SetValue((short)IRobotBarUniformRecordValues.I_BURV_PROJECTION, GetBool(p, "isProjected", false) ? 1.0 : 0.0);

            return new Dictionary<string, object>
            {
                { "caseId", caseId },
                { "barSelection", barSelection },
                { "px", GetDouble(p, "px", 0.0) },
                { "py", GetDouble(p, "py", 0.0) },
                { "pz", GetDouble(p, "pz", 0.0) }
            };
        }

        private object AddSurfaceLoad(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            int caseId = GetInt(p, "caseId", 1);
            string panelSelection = GetString(p, "panelSelection", null);
            if (string.IsNullOrWhiteSpace(panelSelection))
            {
                var ids = GetIntList(p, "panelIds");
                panelSelection = string.Join(" ", ids);
            }
            if (string.IsNullOrWhiteSpace(panelSelection))
            {
                throw new ArgumentException("Provide 'panelIds' or 'panelSelection'.");
            }

            RobotSimpleCase sc = (RobotSimpleCase)st.Cases.Get(caseId);
            IRobotLoadRecord rec = sc.Records.Create(IRobotLoadRecordType.I_LRT_UNIFORM);
            rec.Objects.FromText(panelSelection);
            rec.SetValue((short)IRobotUniformRecordValues.I_URV_PX, GetDouble(p, "px", 0.0));
            rec.SetValue((short)IRobotUniformRecordValues.I_URV_PY, GetDouble(p, "py", 0.0));
            rec.SetValue((short)IRobotUniformRecordValues.I_URV_PZ, GetDouble(p, "pz", 0.0));
            rec.SetValue((short)IRobotUniformRecordValues.I_URV_LOCAL_SYSTEM, GetBool(p, "isLocal", false) ? 1.0 : 0.0);
            rec.SetValue((short)IRobotUniformRecordValues.I_URV_PROJECTED, GetBool(p, "isProjected", false) ? 1.0 : 0.0);

            return new Dictionary<string, object>
            {
                { "caseId", caseId },
                { "panelSelection", panelSelection },
                { "px", GetDouble(p, "px", 0.0) },
                { "py", GetDouble(p, "py", 0.0) },
                { "pz", GetDouble(p, "pz", 0.0) }
            };
        }

        private object CreateLoadCombination(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            int id = GetInt(p, "id", 0);
            if (id <= 0)
            {
                id = st.Cases.FreeNumber;
            }
            string name = GetString(p, "name", "COMB " + id);
            string combTypeStr = GetString(p, "combinationType", "ULS");
            IRobotCombinationType combType = combTypeStr.ToUpperInvariant() == "SLS"
                ? IRobotCombinationType.I_CBT_SLS
                : IRobotCombinationType.I_CBT_ULS;

            RobotCaseCombination comb = st.Cases.CreateCombination(
                id,
                name,
                combType,
                IRobotCaseNature.I_CN_PERMANENT,
                IRobotCaseAnalizeType.I_CAT_COMB);

            var factors = GetDictList(p, "factors");
            foreach (var f in factors)
            {
                int caseId = GetInt(f, "caseId", 0);
                double factor = GetDouble(f, "factor", 1.0);
                if (caseId > 0)
                {
                    comb.CaseFactors.New(caseId, factor);
                }
            }

            return new Dictionary<string, object>
            {
                { "id", comb.Number },
                { "name", comb.Name },
                { "combinationType", combType.ToString() },
                { "factorsCount", factors.Count }
            };
        }

        private object RunCalculation()
        {
            IRobotApplication app = GetRobotApp(false);
            if (app.Project == null || app.Project.IsActive == 0)
            {
                throw new InvalidOperationException("No active project in Robot 2025.");
            }

            app.Project.CalcEngine.UseStatusWindow = false;
            int calcResult = app.Project.CalcEngine.Calculate();
            int available = app.Project.Structure.Results.Available;

            return new Dictionary<string, object>
            {
                { "calculateReturnCode", calcResult },
                { "resultsAvailable", available != 0 }
            };
        }

        private object GetAnalysisResults(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            if (st.Results.Available == 0)
            {
                throw new InvalidOperationException("Analysis results are not available. Run calculation first.");
            }

            int caseId = GetInt(p, "caseId", 1);
            var nodeIds = GetIntList(p, "nodeIds");
            var barIds = GetIntList(p, "barIds");
            bool includeReactions = GetBool(p, "includeReactions", true);
            bool includeDisplacements = GetBool(p, "includeDisplacements", true);
            bool includeBarForces = GetBool(p, "includeBarForces", true);

            if (nodeIds.Count == 0)
            {
                IRobotCollection allNodes = st.Nodes.GetAll();
                int maxNodes = Math.Min(allNodes.Count, 100);
                for (int i = 1; i <= maxNodes; i++)
                {
                    nodeIds.Add(((IRobotNode)allNodes.Get(i)).Number);
                }
            }

            if (barIds.Count == 0)
            {
                IRobotCollection allBars = st.Bars.GetAll();
                int maxBars = Math.Min(allBars.Count, 100);
                for (int i = 1; i <= maxBars; i++)
                {
                    barIds.Add(((IRobotBar)allBars.Get(i)).Number);
                }
            }

            var displacements = new List<Dictionary<string, object>>();
            var reactions = new List<Dictionary<string, object>>();
            var barForces = new List<Dictionary<string, object>>();

            if (includeDisplacements)
            {
                foreach (int nid in nodeIds)
                {
                    IRobotDisplacementData d = st.Results.Nodes.Displacements.Value(nid, caseId);
                    displacements.Add(new Dictionary<string, object>
                    {
                        { "nodeId", nid },
                        { "ux", d.UX }, { "uy", d.UY }, { "uz", d.UZ },
                        { "rx", d.RX }, { "ry", d.RY }, { "rz", d.RZ }
                    });
                }
            }

            if (includeReactions)
            {
                foreach (int nid in nodeIds)
                {
                    IRobotNode node = (IRobotNode)st.Nodes.Get(nid);
                    if (node.HasLabel(IRobotLabelType.I_LT_SUPPORT) != 0)
                    {
                        IRobotReactionData r = st.Results.Nodes.Reactions.Value(nid, caseId);
                        reactions.Add(new Dictionary<string, object>
                        {
                            { "nodeId", nid },
                            { "fx", r.FX }, { "fy", r.FY }, { "fz", r.FZ },
                            { "mx", r.MX }, { "my", r.MY }, { "mz", r.MZ }
                        });
                    }
                }
            }

            if (includeBarForces)
            {
                double[] points = new[] { 0.0, 0.5, 1.0 };
                foreach (int bid in barIds)
                {
                    var ptsList = new List<Dictionary<string, object>>();
                    foreach (double pt in points)
                    {
                        RobotBarForceData f = st.Results.Bars.Forces.Value(bid, caseId, pt);
                        ptsList.Add(new Dictionary<string, object>
                        {
                            { "position", pt },
                            { "fx", f.FX }, { "fy", f.FY }, { "fz", f.FZ },
                            { "mx", f.MX }, { "my", f.MY }, { "mz", f.MZ }
                        });
                    }
                    barForces.Add(new Dictionary<string, object>
                    {
                        { "barId", bid },
                        { "points", ptsList }
                    });
                }
            }

            return new Dictionary<string, object>
            {
                { "caseId", caseId },
                { "displacements", displacements },
                { "reactions", reactions },
                { "barForces", barForces }
            };
        }

        private object DeleteElements(Dictionary<string, object> p)
        {
            IRobotStructure st = GetStructure();
            string elementType = GetString(p, "elementType", "bar").ToLowerInvariant();
            var ids = GetIntList(p, "ids");
            if (ids.Count == 0)
            {
                throw new ArgumentException("Provide a non-empty 'ids' array.");
            }

            string selText = string.Join(" ", ids);
            switch (elementType)
            {
                case "node":
                case "nodes":
                    RobotSelection nSel = st.Selections.Create(IRobotObjectType.I_OT_NODE);
                    nSel.FromText(selText);
                    st.Nodes.DeleteMany(nSel);
                    break;
                case "bar":
                case "bars":
                    RobotSelection bSel = st.Selections.Create(IRobotObjectType.I_OT_BAR);
                    bSel.FromText(selText);
                    st.Bars.DeleteMany(bSel);
                    break;
                case "panel":
                case "panels":
                case "object":
                case "objects":
                    RobotSelection oSel = st.Selections.Create(IRobotObjectType.I_OT_PANEL);
                    oSel.FromText(selText);
                    st.Objects.DeleteMany(oSel);
                    break;
                case "case":
                case "cases":
                    RobotSelection cSel = st.Selections.Create(IRobotObjectType.I_OT_CASE);
                    cSel.FromText(selText);
                    st.Cases.DeleteMany(cSel);
                    break;
                default:
                    throw new ArgumentException("Unsupported elementType: " + elementType);
            }

            return new Dictionary<string, object>
            {
                { "deletedType", elementType },
                { "deletedIds", ids }
            };
        }

        private static IRobotProjectType ParseProjectType(string s)
        {
            switch (s.Trim().ToUpperInvariant())
            {
                case "FRAME_2D": return IRobotProjectType.I_PT_FRAME_2D;
                case "TRUSS_2D": return IRobotProjectType.I_PT_TRUSS_2D;
                case "GRILLAGE": return IRobotProjectType.I_PT_GRILLAGE;
                case "FRAME_3D": return IRobotProjectType.I_PT_FRAME_3D;
                case "TRUSS_3D": return IRobotProjectType.I_PT_TRUSS_3D;
                case "PLATE": return IRobotProjectType.I_PT_PLATE;
                case "SHELL": return IRobotProjectType.I_PT_SHELL;
                case "BUILDING": return IRobotProjectType.I_PT_BUILDING;
                default: return IRobotProjectType.I_PT_FRAME_3D;
            }
        }

        private static IRobotCaseNature ParseCaseNature(string s)
        {
            switch (s.Trim().ToUpperInvariant())
            {
                case "PERMANENT":
                case "DEAD": return IRobotCaseNature.I_CN_PERMANENT;
                case "EXPLOATATION":
                case "LIVE": return IRobotCaseNature.I_CN_EXPLOATATION;
                case "WIND": return IRobotCaseNature.I_CN_WIND;
                case "SNOW": return IRobotCaseNature.I_CN_SNOW;
                case "TEMPERATURE": return IRobotCaseNature.I_CN_TEMPERATURE;
                case "ACCIDENTAL": return IRobotCaseNature.I_CN_ACCIDENTAL;
                case "SEISMIC": return IRobotCaseNature.I_CN_SEISMIC;
                default: return IRobotCaseNature.I_CN_PERMANENT;
            }
        }

        private static bool TryGetVal(Dictionary<string, object> d, string key, out object val)
        {
            val = null;
            if (d == null || string.IsNullOrEmpty(key)) return false;
            if (d.TryGetValue(key, out val) && val != null) return true;
            foreach (var kv in d)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                {
                    val = kv.Value;
                    return true;
                }
            }
            return false;
        }

        private static string GetString(Dictionary<string, object> d, string key, string defVal)
        {
            object val;
            return TryGetVal(d, key, out val) ? Convert.ToString(val, CultureInfo.InvariantCulture) : defVal;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            object val;
            return TryGetVal(d, key, out val) ? Convert.ToInt32(val, CultureInfo.InvariantCulture) : defVal;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double defVal)
        {
            object val;
            return TryGetVal(d, key, out val) ? Convert.ToDouble(val, CultureInfo.InvariantCulture) : defVal;
        }

        private static double? GetNullableDouble(Dictionary<string, object> d, string key)
        {
            object val;
            return TryGetVal(d, key, out val) ? (double?)Convert.ToDouble(val, CultureInfo.InvariantCulture) : null;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            object val;
            return TryGetVal(d, key, out val) ? Convert.ToBoolean(val, CultureInfo.InvariantCulture) : defVal;
        }

        private static List<int> GetIntList(Dictionary<string, object> d, string key)
        {
            var result = new List<int>();
            object val;
            if (TryGetVal(d, key, out val) && !(val is string))
            {
                IEnumerable list = val as IEnumerable;
                if (list != null)
                {
                    foreach (object item in list)
                    {
                        if (item != null)
                        {
                            result.Add(Convert.ToInt32(item, CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            return result;
        }

        private static List<Dictionary<string, object>> GetDictList(Dictionary<string, object> d, string key)
        {
            var result = new List<Dictionary<string, object>>();
            object val;
            if (TryGetVal(d, key, out val) && !(val is string))
            {
                IEnumerable list = val as IEnumerable;
                if (list != null)
                {
                    foreach (object item in list)
                    {
                        Dictionary<string, object> dict = item as Dictionary<string, object>;
                        if (dict != null)
                        {
                            result.Add(dict);
                        }
                    }
                }
            }
            return result;
        }
    }
}
