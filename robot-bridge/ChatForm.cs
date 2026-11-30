using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RobotMCPBridge
{
    internal sealed class ChatForm : Form
    {
        private readonly Func<string, Dictionary<string, object>, object> _executeOnRobotUi;
        private readonly GeminiClient _gemini = new GeminiClient();
        private AiSettings _settings;

        private ComboBox _modelBox;
        private Button _keyButton;
        private Button _clearButton;
        private CheckBox _pinBox;
        private RichTextBox _chatBox;
        private TextBox _inputBox;
        private Button _sendButton;
        private Label _statusLabel;
        private bool _isBusy;

        public ChatForm(Func<string, Dictionary<string, object>, object> executeOnRobotUi)
        {
            _executeOnRobotUi = executeOnRobotUi;
            _settings = AiSettings.Load();
            InitializeUi();
        }

        private void InitializeUi()
        {
            Text = "Robot 2025 AI Assistant (Gemini)";
            Width = 480;
            Height = 720;
            MinimumSize = new Size(380, 500);
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(screen.Right - Width - 16, screen.Top + 40);

            Font uiFont = new Font("Segoe UI", 9.5f);
            Font = uiFont;

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Color.FromArgb(30, 41, 59),
                Padding = new Padding(8, 8, 8, 8)
            };

            var modelLabel = new Label
            {
                Text = "Model:",
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(8, 13)
            };

            _modelBox = new ComboBox
            {
                Location = new Point(58, 10),
                Width = 175,
                DropDownStyle = ComboBoxStyle.DropDown
            };
            _modelBox.Items.AddRange(new object[]
            {
                "gemini-3.8-flash",
                "gemini-3.7-flash",
                "gemini-3.6-flash"
            });
            _modelBox.Text = _settings.Model;
            _modelBox.SelectedIndexChanged += (s, e) => SaveModelSelection();
            _modelBox.Leave += (s, e) => SaveModelSelection();

            _keyButton = new Button
            {
                Text = "API Key",
                Location = new Point(242, 9),
                Width = 72,
                Height = 26,
                BackColor = Color.FromArgb(59, 130, 246),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _keyButton.FlatAppearance.BorderSize = 0;
            _keyButton.Click += (s, e) => PromptApiKey();

            _clearButton = new Button
            {
                Text = "Clear",
                Location = new Point(320, 9),
                Width = 60,
                Height = 26,
                BackColor = Color.FromArgb(71, 85, 105),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _clearButton.FlatAppearance.BorderSize = 0;
            _clearButton.Click += (s, e) =>
            {
                _gemini.ClearHistory();
                _chatBox.Clear();
                AppendBanner();
            };

            _pinBox = new CheckBox
            {
                Text = "Pin",
                Checked = true,
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(390, 13)
            };
            _pinBox.CheckedChanged += (s, e) => { TopMost = _pinBox.Checked; };

            topPanel.Controls.Add(modelLabel);
            topPanel.Controls.Add(_modelBox);
            topPanel.Controls.Add(_keyButton);
            topPanel.Controls.Add(_clearButton);
            topPanel.Controls.Add(_pinBox);

            var bottomPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 105,
                BackColor = Color.FromArgb(241, 245, 249),
                Padding = new Padding(8)
            };

            _statusLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 20,
                Text = string.IsNullOrWhiteSpace(_settings.ApiKey)
                    ? "Click 'API Key' to add your free Google AI Studio key."
                    : "Ready (" + _settings.Model + ")",
                ForeColor = Color.FromArgb(71, 85, 105),
                Font = new Font("Segoe UI", 8.5f)
            };

            _inputBox = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(8, 28),
                Width = bottomPanel.Width - 96,
                Height = 66,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Segoe UI", 10f)
            };
            _inputBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    SendCurrentMessage();
                }
            };

            _sendButton = new Button
            {
                Text = "Send",
                Location = new Point(bottomPanel.Width - 80, 28),
                Width = 72,
                Height = 66,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right,
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _sendButton.FlatAppearance.BorderSize = 0;
            _sendButton.Click += (s, e) => SendCurrentMessage();

            bottomPanel.Controls.Add(_inputBox);
            bottomPanel.Controls.Add(_sendButton);
            bottomPanel.Controls.Add(_statusLabel);

            _chatBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 10f),
                Padding = new Padding(8)
            };

            Controls.Add(_chatBox);
            Controls.Add(topPanel);
            Controls.Add(bottomPanel);

            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };

            AppendBanner();
        }

        private void AppendBanner()
        {
            AppendColored("Robot 2025 AI Assistant\n", Color.FromArgb(30, 64, 175), true);
            AppendColored(
                "Ask in Arabic or English to inspect, model, load, analyze, and read results in your active Robot 2025 project.\n" +
                "------------------------------------------------------------\n",
                Color.Gray,
                false);
        }

        private void SaveModelSelection()
        {
            _settings.Model = _modelBox.Text.Trim();
            _settings.Save();
            if (!_isBusy)
            {
                _statusLabel.Text = string.IsNullOrWhiteSpace(_settings.ApiKey)
                    ? "Click 'API Key' to add your free Google AI Studio key."
                    : "Ready (" + _settings.Model + ")";
            }
        }

        private void PromptApiKey()
        {
            using (var dlg = new Form())
            {
                dlg.Text = "Gemini API Settings";
                dlg.Width = 440;
                dlg.Height = 195;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.TopMost = true;

                var lbl = new Label
                {
                    Text = "Paste your Google Gemini API Key (free at aistudio.google.com/apikey):",
                    Location = new Point(14, 14),
                    AutoSize = true
                };

                var link = new LinkLabel
                {
                    Text = "Open Google AI Studio (Get Free API Key)",
                    Location = new Point(14, 36),
                    AutoSize = true
                };
                link.LinkClicked += (s, e) => Process.Start("https://aistudio.google.com/apikey");

                var txt = new TextBox
                {
                    Location = new Point(14, 64),
                    Width = 396,
                    Text = _settings.ApiKey ?? "",
                    UseSystemPasswordChar = true
                };

                var saveBtn = new Button
                {
                    Text = "Save",
                    DialogResult = DialogResult.OK,
                    Location = new Point(248, 104),
                    Width = 78
                };
                var cancelBtn = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(332, 104),
                    Width = 78
                };

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(link);
                dlg.Controls.Add(txt);
                dlg.Controls.Add(saveBtn);
                dlg.Controls.Add(cancelBtn);
                dlg.AcceptButton = saveBtn;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.ApiKey = txt.Text.Trim();
                    _settings.Model = _modelBox.Text.Trim();
                    _settings.Save();
                    _statusLabel.Text = string.IsNullOrWhiteSpace(_settings.ApiKey)
                        ? "API Key cleared."
                        : "API Key saved (" + _settings.Model + ")";
                }
            }
        }

        private async void SendCurrentMessage()
        {
            if (_isBusy) return;
            string text = _inputBox.Text.Trim();
            if (string.IsNullOrEmpty(text)) return;

            SaveModelSelection();
            if (string.IsNullOrWhiteSpace(_settings.ApiKey))
            {
                PromptApiKey();
                if (string.IsNullOrWhiteSpace(_settings.ApiKey)) return;
            }

            _inputBox.Clear();
            AppendColored("\nYou:\n", Color.FromArgb(15, 118, 110), true);
            AppendColored(text + "\n", Color.Black, false);

            SetBusy(true, "Thinking (" + _settings.Model + ")...");

            try
            {
                string reply = await Task.Run(() => _gemini.SendMessage(
                    text,
                    _settings,
                    _executeOnRobotUi,
                    logMsg => SafeUi(() => AppendColored("  [Tool] " + logMsg + "\n", Color.FromArgb(100, 116, 139), false))));

                AppendColored("\nGemini:\n", Color.FromArgb(30, 64, 175), true);
                AppendColored(reply + "\n", Color.Black, false);
            }
            catch (Exception ex)
            {
                AppendColored("\nError: " + ex.Message + "\n", Color.Crimson, true);
            }
            finally
            {
                SetBusy(false, "Ready (" + _settings.Model + ")");
            }
        }

        private void SetBusy(bool busy, string status)
        {
            _isBusy = busy;
            _sendButton.Enabled = !busy;
            _inputBox.Enabled = !busy;
            _statusLabel.Text = status;
        }

        private void SafeUi(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) Invoke(action);
            else action();
        }

        private void AppendColored(string text, Color color, bool bold)
        {
            SafeUi(() =>
            {
                _chatBox.SelectionStart = _chatBox.TextLength;
                _chatBox.SelectionLength = 0;
                _chatBox.SelectionColor = color;
                _chatBox.SelectionFont = new Font(_chatBox.Font, bold ? FontStyle.Bold : FontStyle.Regular);
                _chatBox.AppendText(text);
                _chatBox.ScrollToCaret();
            });
        }
    }
}

