using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RobotMCPInstaller
{
    internal static class Program
    {
        public const string DefaultInstallDir = @"C:\Program Files\RobotMCP";
        public const string AddInRegSubKey = @"SOFTWARE\Autodesk\Structural\RSA\AddIns\RobotMCP";
        public const string AddInProgId = "RobotMCP.AddIn";
        public const string AddInGuid = "{8F6E2A4D-5C1B-4B9E-9A3D-7E4C1B2A9001}";
        public const string AddInDisplayName = "Robot MCP Add-In";

        [STAThread]
        private static int Main(string[] args)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
                {
                    return RunSilentInstall();
                }
                if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    return RunSilentUninstall();
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
            return 0;
        }

        private static int RunSilentInstall()
        {
            try
            {
                InstallerCore.Install(DefaultInstallDir, msg => { });
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Robot MCP silent installation failed:\n\n" + ex.Message,
                    "Robot MCP Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int RunSilentUninstall()
        {
            try
            {
                InstallerCore.Uninstall(DefaultInstallDir, msg => { });
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Robot MCP uninstall failed:\n\n" + ex.Message,
                    "Robot MCP Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }
    }

    internal static class InstallerCore
    {
        private static readonly string[] EmbeddedFiles = new[]
        {
            "RobotMCPAddIn.dll",
            "RobotMCPBridge.exe",
            "Interop.RobotOM.dll"
        };

        public static string FindRobotExe()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\{F7870790-CDE5-11D1-8FF1-00A02447BAAE}\LocalServer32"))
                {
                    if (key != null)
                    {
                        string val = key.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(val))
                        {
                            string exe = val.Trim().Trim('"').Split('"')[0].Trim();
                            if (File.Exists(exe))
                            {
                                return exe;
                            }
                        }
                    }
                }
            }
            catch { }

            string[] drives = new[] { "C:", "D:", "E:" };
            string[] versions = new[] { "2025", "2026", "2024" };
            foreach (string d in drives)
            {
                foreach (string v in versions)
                {
                    string[] candidates = new[]
                    {
                        d + @"\Program Files\Autodesk\Robot Structural Analysis Professional " + v + @"\System\Exe\robot.exe",
                        d + @"\Program Files\Autodesk\Robot Structural Analysis Professional " + v + @"\Exe\robot.exe",
                        d + @"\Program Files\Autodesk\Autodesk Robot Structural Analysis Professional " + v + @"\System\Exe\robot.exe"
                    };
                    foreach (string c in candidates)
                    {
                        if (File.Exists(c)) return c;
                    }
                }
            }
            return null;
        }

        public static bool IsRobotRunning()
        {
            return Process.GetProcessesByName("robot").Length > 0;
        }

        public static bool IsInstalled(string installDir)
        {
            string dll = Path.Combine(installDir, "RobotMCPAddIn.dll");
            if (!File.Exists(dll)) return false;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(Program.AddInRegSubKey))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void Install(string installDir, Action<string> log)
        {
            if (IsRobotRunning())
            {
                throw new InvalidOperationException(
                    "Autodesk Robot Structural Analysis is currently running.\n" +
                    "Please close Robot first so the Add-In files can be updated, then click Install again.");
            }

            string regasm = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\regasm.exe";
            if (!File.Exists(regasm))
            {
                throw new FileNotFoundException("64-bit .NET Framework 4.x RegAsm.exe was not found at: " + regasm);
            }

            log("Preparing installation directory: " + installDir);
            Directory.CreateDirectory(installDir);

            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string fileName in EmbeddedFiles)
            {
                string destPath = Path.Combine(installDir, fileName);
                using (Stream stream = asm.GetManifestResourceStream(fileName))
                {
                    if (stream == null)
                    {
                        throw new InvalidOperationException("Embedded resource missing: " + fileName);
                    }
                    using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.CopyTo(fs);
                    }
                }
                log("Extracted: " + fileName);
            }

            // Prefer the Interop.RobotOM.dll from the local Robot installation if found next to robot.exe
            string robotExe = FindRobotExe();
            if (!string.IsNullOrEmpty(robotExe))
            {
                string localInterop = Path.Combine(Path.GetDirectoryName(robotExe), "Interop.RobotOM.dll");
                if (File.Exists(localInterop))
                {
                    File.Copy(localInterop, Path.Combine(installDir, "Interop.RobotOM.dll"), true);
                    log("Synced Interop.RobotOM.dll from local Robot installation.");
                }
            }

            string addInDll = Path.Combine(installDir, "RobotMCPAddIn.dll");
            log("Registering COM Add-In via RegAsm (/codebase)...");
            RunProcess(regasm, "/codebase \"" + addInDll + "\"", log);

            log("Writing Robot 2025 Add-In registry key...");
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(Program.AddInRegSubKey))
            {
                if (key == null)
                {
                    throw new InvalidOperationException(@"Failed to open HKLM\" + Program.AddInRegSubKey);
                }
                key.SetValue("ProgId", Program.AddInProgId, RegistryValueKind.String);
                key.SetValue("Guid", Program.AddInGuid, RegistryValueKind.String);
                key.SetValue("Name", Program.AddInDisplayName, RegistryValueKind.String);
            }

            log("Installation complete!");
        }

        public static void Uninstall(string installDir, Action<string> log)
        {
            if (IsRobotRunning())
            {
                throw new InvalidOperationException(
                    "Autodesk Robot Structural Analysis is currently running.\n" +
                    "Please close Robot first before uninstalling.");
            }

            string addInDll = Path.Combine(installDir, "RobotMCPAddIn.dll");
            string regasm = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\regasm.exe";

            if (File.Exists(addInDll) && File.Exists(regasm))
            {
                log("Unregistering COM Add-In...");
                try
                {
                    RunProcess(regasm, "/unregister \"" + addInDll + "\"", log);
                }
                catch (Exception ex)
                {
                    log("Warning during unregister: " + ex.Message);
                }
            }

            log("Removing Robot Add-In registry key...");
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(Program.AddInRegSubKey, false);
            }
            catch (Exception ex)
            {
                log("Warning removing registry key: " + ex.Message);
            }

            if (Directory.Exists(installDir))
            {
                log("Removing files from " + installDir + "...");
                Directory.Delete(installDir, true);
            }

            log("Uninstalled successfully.");
        }

        private static void RunProcess(string fileName, string arguments, Action<string> log)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (Process proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrWhiteSpace(stdout))
                {
                    foreach (string line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        log("  " + line);
                    }
                }
                if (!string.IsNullOrWhiteSpace(stderr))
                {
                    foreach (string line in stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        log("  [err] " + line);
                    }
                }

                if (proc.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        Path.GetFileName(fileName) + " exited with code " + proc.ExitCode +
                        (string.IsNullOrWhiteSpace(stderr) ? "" : ("\n" + stderr)));
                }
            }
        }
    }

    internal sealed class InstallerForm : Form
    {
        private Label _robotStatusLabel;
        private Label _installStatusLabel;
        private TextBox _dirBox;
        private TextBox _logBox;
        private Button _installBtn;
        private Button _uninstallBtn;
        private Button _launchRobotBtn;
        private string _detectedRobotExe;

        public InstallerForm()
        {
            InitializeUi();
            RefreshStatus();
        }

        private void InitializeUi()
        {
            Text = "Robot 2025 AI & MCP Add-In — Setup";
            Width = 600;
            Height = 470;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(248, 250, 252);

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(16, 12, 16, 10)
            };

            var title = new Label
            {
                Text = "Robot Structural Analysis 2025 — AI & MCP Add-In",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(16, 12)
            };

            var subtitle = new Label
            {
                Text = "Installs & registers RobotMCP.AddIn (AI Chat + MCP Bridge) directly into Robot",
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 9f),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(16, 38)
            };

            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            _robotStatusLabel = new Label
            {
                Location = new Point(18, 84),
                Width = 548,
                Height = 20,
                ForeColor = Color.FromArgb(30, 41, 59)
            };

            _installStatusLabel = new Label
            {
                Location = new Point(18, 108),
                Width = 548,
                Height = 20,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            var dirLabel = new Label
            {
                Text = "Install Folder:",
                Location = new Point(18, 140),
                AutoSize = true,
                ForeColor = Color.FromArgb(51, 65, 85)
            };

            _dirBox = new TextBox
            {
                Text = Program.DefaultInstallDir,
                Location = new Point(110, 137),
                Width = 454,
                ReadOnly = true,
                BackColor = Color.White
            };

            _installBtn = new Button
            {
                Text = "Install / Update in Robot",
                Location = new Point(18, 174),
                Width = 200,
                Height = 36,
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _installBtn.FlatAppearance.BorderSize = 0;
            _installBtn.Click += (s, e) => OnInstall();

            _uninstallBtn = new Button
            {
                Text = "Uninstall",
                Location = new Point(228, 174),
                Width = 110,
                Height = 36,
                BackColor = Color.FromArgb(220, 38, 38),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _uninstallBtn.FlatAppearance.BorderSize = 0;
            _uninstallBtn.Click += (s, e) => OnUninstall();

            _launchRobotBtn = new Button
            {
                Text = "Open Robot 2025",
                Location = new Point(414, 174),
                Width = 150,
                Height = 36,
                BackColor = Color.FromArgb(15, 118, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _launchRobotBtn.FlatAppearance.BorderSize = 0;
            _launchRobotBtn.Click += (s, e) => OnLaunchRobot();

            _logBox = new TextBox
            {
                Location = new Point(18, 224),
                Width = 546,
                Height = 190,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly = true,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Consolas", 9f)
            };

            Controls.Add(header);
            Controls.Add(_robotStatusLabel);
            Controls.Add(_installStatusLabel);
            Controls.Add(dirLabel);
            Controls.Add(_dirBox);
            Controls.Add(_installBtn);
            Controls.Add(_uninstallBtn);
            Controls.Add(_launchRobotBtn);
            Controls.Add(_logBox);
        }

        private void RefreshStatus()
        {
            _detectedRobotExe = InstallerCore.FindRobotExe();
            if (!string.IsNullOrEmpty(_detectedRobotExe))
            {
                _robotStatusLabel.Text = "Detected Robot: " + _detectedRobotExe;
                _launchRobotBtn.Enabled = true;
            }
            else
            {
                _robotStatusLabel.Text = "Robot 2025 executable not auto-detected (you can still register the Add-In).";
                _launchRobotBtn.Enabled = false;
            }

            bool installed = InstallerCore.IsInstalled(_dirBox.Text);
            if (installed)
            {
                _installStatusLabel.Text = "Add-In Status: INSTALLED & REGISTERED";
                _installStatusLabel.ForeColor = Color.FromArgb(22, 163, 74);
                _uninstallBtn.Enabled = true;
            }
            else
            {
                _installStatusLabel.Text = "Add-In Status: Not Installed";
                _installStatusLabel.ForeColor = Color.FromArgb(180, 83, 9);
                _uninstallBtn.Enabled = false;
            }
        }

        private void AppendLog(string message)
        {
            if (_logBox.TextLength > 0)
            {
                _logBox.AppendText(Environment.NewLine);
            }
            _logBox.AppendText(message);
        }

        private void OnInstall()
        {
            _logBox.Clear();
            try
            {
                InstallerCore.Install(_dirBox.Text, AppendLog);
                RefreshStatus();
                MessageBox.Show(
                    "Robot MCP Add-In has been installed and registered!\n\n" +
                    "Next (one-time inside Robot 2025):\n" +
                    "1. Open Robot Structural Analysis 2025.\n" +
                    "2. Go to Add-Ins -> Add-Ins Manager...\n" +
                    "3. Load 'RobotMCP.AddIn'.\n\n" +
                    "You will then see 'Robot MCP: AI Chat' and 'Robot MCP: Status' in the Add-Ins menu.",
                    "Installation Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                MessageBox.Show(ex.Message, "Installation Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUninstall()
        {
            _logBox.Clear();
            try
            {
                InstallerCore.Uninstall(_dirBox.Text, AppendLog);
                RefreshStatus();
                MessageBox.Show(
                    "Robot MCP Add-In has been uninstalled.",
                    "Uninstall Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                MessageBox.Show(ex.Message, "Uninstall Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnLaunchRobot()
        {
            if (!string.IsNullOrEmpty(_detectedRobotExe) && File.Exists(_detectedRobotExe))
            {
                Process.Start(_detectedRobotExe);
            }
        }
    }
}

