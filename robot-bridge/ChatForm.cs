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
        private readonly OpenAiCompatibleClient _openAi = new OpenAiCompatibleClient();
        private AiSettings _settings;

        private ComboBox _providerBox;
        private ComboBox _modelBox;
        private Button _keyButton;
        private Button _clearButton;
        private CheckBox _pinBox;
        private RichTextBox _chatBox;
        private TextBox _inputBox;
        private Button _sendButton;
        private Label _statusLabel;
        private bool _isBusy;
        private bool _suppressProviderEvents;

        public ChatForm(Func<string, Dictionary<string, object>, object> executeOnRobotUi)
        {
            _executeOnRobotUi = executeOnRobotUi;
            _settings = AiSettings.Load();
            InitializeUi();
        }

        private void InitializeUi()
        {
            Text = "Robot 2025 AI Assistant";
            Width = 540;
            Height = 730;
            MinimumSize = new Size(440, 500);
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(screen.Right - Width - 16, screen.Top + 40);
            Font = new Font("Segoe UI", 9.5f);

            var topPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Color.FromArgb(30, 41, 59),
                Padding = new Padding(8)
            };

            _providerBox = new ComboBox
            {
                Location = new Point(8, 10),
                Width = 96,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            foreach (var p in ProviderRegistry.All)
            {
                _providerBox.Items.Add(p.Name);
            }
            _providerBox.SelectedItem = ProviderRegistry.Get(_settings.Provider).Name;
            _providerBox.SelectedIndexChanged += (s, e) => OnProviderChanged();

            _modelBox = new ComboBox
            {
                Location = new Point(110, 10),
                Width = 205,
                DropDownStyle = ComboBoxStyle.DropDown
            };
            PopulateModelsForCurrentProvider();
            _modelBox.SelectedIndexChanged += (s, e) => SaveModelSelection();
            _modelBox.Leave += (s, e) => SaveModelSelection();

            _keyButton = new Button
            {
                Text = "API Key",
                Location = new Point(322, 9),
                Width = 68,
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
                Location = new Point(396, 9),
                Width = 56,
                Height = 26,
                BackColor = Color.FromArgb(71, 85, 105),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _clearButton.FlatAppearance.BorderSize = 0;
            _clearButton.Click += (s, e) => ClearChat();

            _pinBox = new CheckBox
            {
                Text = "Pin",
                Checked = true,
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(460, 13)
            };
            _pinBox.CheckedChanged += (s, e) => { TopMost = _pinBox.Checked; };

            topPanel.Controls.Add(_providerBox);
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
                ForeColor = Color.FromArgb(71, 85, 105),
                Font = new Font("Segoe UI", 8.5f)
            };
            UpdateStatusText();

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

        private void OnProviderChanged()
        {
            if (_suppressProviderEvents) return;
            _settings.Provider = Convert.ToString(_providerBox.SelectedItem);
            _settings.Save();
            PopulateModelsForCurrentProvider();
            UpdateStatusText();
        }

        private void PopulateModelsForCurrentProvider()
        {
            _suppressProviderEvents = true;
            try
            {
                ProviderInfo p = ProviderRegistry.Get(_settings.Provider);
                _modelBox.Items.Clear();
                foreach (string m in p.Models)
                {
                    _modelBox.Items.Add(m);
                }
                if (!string.IsNullOrWhiteSpace(_settings.Model) && !_modelBox.Items.Contains(_settings.Model))
                {
                    _modelBox.Items.Add(_settings.Model);
                }
                _modelBox.Text = _settings.Model;
            }
            finally
            {
                _suppressProviderEvents = false;
            }
        }

        private void ClearChat()
        {
            _gemini.ClearHistory();
            _openAi.ClearHistory();
            _chatBox.Clear();
            AppendBanner();
        }

        private void AppendBanner()
        {
            AppendColored("Robot 2025 AI Assistant\n", Color.FromArgb(30, 64, 175), true);
            AppendColored(
                "Providers: Gemini | Groq (Free/Fast) | OpenRouter (Claude/GPT/DeepSeek/Free) | DeepSeek | OpenAI | Ollama\n" +
                "---------------------------------------------------------------------\n",
                Color.Gray,
                false);
        }

        private void SaveModelSelection()
        {
            if (_suppressProviderEvents) return;
            if (!string.IsNullOrWhiteSpace(_modelBox.Text))
            {
                string m = _modelBox.Text.Trim();
                _settings.Model = m;
                if (!_modelBox.Items.Contains(m))
                {
                    _modelBox.Items.Add(m);
                }
                _settings.Save();
            }
            if (!_isBusy) UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            bool needsKey = !string.Equals(_settings.Provider, "Ollama", StringComparison.OrdinalIgnoreCase);
            _statusLabel.Text = (needsKey && string.IsNullOrWhiteSpace(_settings.ApiKey))
                ? "[" + _settings.Provider + "] Click 'API Key' to enter your key."
                : "Ready (" + _settings.Provider + " / " + _settings.Model + ")";
        }

        private void PromptApiKey()
        {
            ProviderInfo p = ProviderRegistry.Get(_settings.Provider);
            using (var dlg = new Form())
            {
                dlg.Text = p.Name + " API Settings";
                dlg.Width = 450;
                dlg.Height = 195;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.TopMost = true;

                var lbl = new Label
                {
                    Text = "Paste your " + p.Name + " API Key:",
                    Location = new Point(14, 14),
                    AutoSize = true
                };

                var link = new LinkLabel
                {
                    Text = "Get " + p.Name + " API Key (" + p.KeyUrl + ")",
                    Location = new Point(14, 36),
                    AutoSize = true
                };
                link.LinkClicked += (s, e) => Process.Start(p.KeyUrl);

                var txt = new TextBox
                {
                    Location = new Point(14, 64),
                    Width = 406,
                    Text = _settings.ApiKey ?? "",
                    UseSystemPasswordChar = true
                };

                var saveBtn = new Button
                {
                    Text = "Save",
                    DialogResult = DialogResult.OK,
                    Location = new Point(258, 104),
                    Width = 78
                };
                var cancelBtn = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(342, 104),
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
                    UpdateStatusText();
                }
            }
        }

        private async void SendCurrentMessage()
        {
            if (_isBusy) return;
            string text = _inputBox.Text.Trim();
            if (string.IsNullOrEmpty(text)) return;

            SaveModelSelection();
            bool needsKey = !string.Equals(_settings.Provider, "Ollama", StringComparison.OrdinalIgnoreCase);
            if (needsKey && string.IsNullOrWhiteSpace(_settings.ApiKey))
            {
                PromptApiKey();
                if (string.IsNullOrWhiteSpace(_settings.ApiKey)) return;
            }

            _inputBox.Clear();
            AppendColored("\nYou:\n", Color.FromArgb(15, 118, 110), true);
            AppendColored(text + "\n", Color.Black, false);

            SetBusy(true, "Thinking (" + _settings.Provider + " / " + _settings.Model + ")...");

            try
            {
                string providerName = _settings.Provider;
                string reply = await Task.Run(() =>
                {
                    Action<string> logger = logMsg => SafeUi(() =>
                        AppendColored("  [Tool] " + logMsg + "\n", Color.FromArgb(100, 116, 139), false));

                    if (string.Equals(providerName, "Gemini", StringComparison.OrdinalIgnoreCase))
                    {
                        return _gemini.SendMessage(text, _settings, _executeOnRobotUi, logger);
                    }
                    return _openAi.SendMessage(text, _settings, _executeOnRobotUi, logger);
                });

                AppendColored("\n" + providerName + ":\n", Color.FromArgb(30, 64, 175), true);
                AppendColored(reply + "\n", Color.Black, false);
            }
            catch (Exception ex)
            {
                AppendColored("\nError: " + ex.Message + "\n", Color.Crimson, true);
            }
            finally
            {
                SetBusy(false, "");
                UpdateStatusText();
            }
        }

        private void SetBusy(bool busy, string status)
        {
            _isBusy = busy;
            _sendButton.Enabled = !busy;
            _inputBox.Enabled = !busy;
            _providerBox.Enabled = !busy;
            if (!string.IsNullOrEmpty(status))
            {
                _statusLabel.Text = status;
            }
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
