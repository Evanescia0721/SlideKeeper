using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// AI 模型设置（v1.6.4）：选服务商预设、填自己的 API Key 与模型名，保存到
    /// 本机课件库 _Config/ai-settings.json。带「测试连接」，Key 填错当场能看懂。
    /// showModeToggle=true 时（中转版）顶部有「使用我自己的 API」开关，关掉就走
    /// 内置通道且下方输入框禁用；自定义版恒走自定义，不显示开关。
    /// </summary>
    public sealed class AiSettingsDialog : Form
    {
        private readonly bool _showModeToggle;
        private readonly Func<AiCustomSettings, string> _trySaveSettings;
        private readonly CheckBox _useCustomCheckBox;
        private readonly ComboBox _presetComboBox;
        private readonly TextBox _baseUrlTextBox;
        private readonly TextBox _apiKeyTextBox;
        private readonly TextBox _modelTextBox;
        private readonly Button _testButton;
        private readonly Label _testResultLabel;
        private readonly Button _saveButton;
        private readonly Button _cancelButton;

        private string _lastPresetBaseUrl;
        private string _lastPresetModel;
        private bool _testing;

        // 每个预设各记各的 Key：切换服务商时把当前 Key 存下、恢复目标预设上次填的，
        // 免得 Key 框是掩码看不见，把 A 家的 Key 发去 B 家（Neon 复审修复）
        private readonly Dictionary<string, string> _presetKeys =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string _currentPresetId;

        public AiSettingsDialog(AiCustomSettings initial, bool showModeToggle)
            : this(initial, showModeToggle, null)
        {
        }

        public AiSettingsDialog(
            AiCustomSettings initial,
            bool showModeToggle,
            Func<AiCustomSettings, string> trySaveSettings)
        {
            _showModeToggle = showModeToggle;
            _trySaveSettings = trySaveSettings;
            AiCustomSettings settings = initial != null ? initial.Clone() : new AiCustomSettings();
            AiProviderPreset preset = AiProviderPresets.Find(settings.PresetId);
            _currentPresetId = preset.Id;
            _presetKeys[preset.Id] = settings.ApiKey ?? string.Empty;
            if (string.IsNullOrWhiteSpace(settings.BaseUrl))
            {
                settings.BaseUrl = preset.BaseUrl;
            }

            if (string.IsNullOrWhiteSpace(settings.Model))
            {
                settings.Model = preset.DefaultModel;
            }

            _lastPresetBaseUrl = preset.BaseUrl;
            _lastPresetModel = preset.DefaultModel;

            Text = "AI 模型设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, showModeToggle ? 396 : 356);
            BackColor = ColorHelper.SurfaceBackground;
            Font = FontManager.CreateFont(12.5F, FontStyle.Regular);

            int labelX = 28;
            int inputX = 128;
            int inputWidth = 364;
            int y = 24;

            if (showModeToggle)
            {
                _useCustomCheckBox = new CheckBox
                {
                    Text = "使用我自己的 API（不勾选则用内置通道）",
                    AutoSize = true,
                    Location = new Point(labelX, y),
                    Checked = settings.UseCustom,
                    ForeColor = ColorHelper.PrimaryText
                };
                _useCustomCheckBox.CheckedChanged += (s, e) => SyncEnabledState();
                Controls.Add(_useCustomCheckBox);
                y += 40;
            }

            Controls.Add(CreateLabel("服务商", labelX, y + 3));
            _presetComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(inputX, y),
                Size = new Size(inputWidth, 30)
            };
            foreach (AiProviderPreset item in AiProviderPresets.All)
            {
                _presetComboBox.Items.Add(item.DisplayName);
            }

            _presetComboBox.SelectedIndex = Math.Max(0, IndexOfPreset(preset.Id));
            _presetComboBox.SelectedIndexChanged += OnPresetChanged;
            Controls.Add(_presetComboBox);
            y += 44;

            Controls.Add(CreateLabel("接口地址", labelX, y + 3));
            _baseUrlTextBox = CreateTextBox(inputX, y, inputWidth, settings.BaseUrl);
            Controls.Add(_baseUrlTextBox);
            y += 44;

            Controls.Add(CreateLabel("API Key", labelX, y + 3));
            _apiKeyTextBox = CreateTextBox(inputX, y, inputWidth, settings.ApiKey);
            _apiKeyTextBox.UseSystemPasswordChar = true;
            Controls.Add(_apiKeyTextBox);
            y += 44;

            Controls.Add(CreateLabel("模型", labelX, y + 3));
            _modelTextBox = CreateTextBox(inputX, y, inputWidth, settings.Model);
            Controls.Add(_modelTextBox);
            y += 48;

            _testButton = new Button
            {
                Text = "测试连接",
                Location = new Point(inputX, y),
                Size = new Size(110, 34),
                FlatStyle = FlatStyle.Flat
            };
            _testButton.Click += OnTestConnectionClicked;
            Controls.Add(_testButton);

            _testResultLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(inputX + 122, y - 6),
                Size = new Size(inputWidth - 122, 46),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColorHelper.SecondaryText,
                Text = string.Empty
            };
            Controls.Add(_testResultLabel);
            y += 52;

            var noteLabel = new Label
            {
                AutoSize = false,
                Location = new Point(labelX, y),
                Size = new Size(ClientSize.Width - labelX * 2, 30),
                ForeColor = ColorHelper.SecondaryText,
                Text = "Key 会加密保存在这台电脑的课件库文件夹里，费用走你自己的服务商账户。"
            };
            Controls.Add(noteLabel);
            y += 40;

            _saveButton = new Button
            {
                Text = "保存",
                Location = new Point(ClientSize.Width - labelX - 196, y),
                Size = new Size(92, 36),
                FlatStyle = FlatStyle.Flat
            };
            _saveButton.Click += (s, e) => TryCommitSave();
            Controls.Add(_saveButton);

            _cancelButton = new Button
            {
                Text = "取消",
                Location = new Point(ClientSize.Width - labelX - 92, y),
                Size = new Size(92, 36),
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(_cancelButton);

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;

            SyncEnabledState();
        }

        public AiCustomSettings ResultSettings { get; private set; }

        internal bool TryCommitSaveForTest(out string statusText, out Color statusColor)
        {
            bool saved = TryCommitSave();
            statusText = _testResultLabel != null ? _testResultLabel.Text : string.Empty;
            statusColor = _testResultLabel != null ? _testResultLabel.ForeColor : Color.Empty;
            return saved;
        }

        private bool TryCommitSave()
        {
            AiCustomSettings candidate = BuildSettingsFromFields();
            if (_showModeToggle && candidate.UseCustom && !candidate.IsConfigured)
            {
                // 勾了「用自己的 API」却没填完整：拦下，别存出一个界面与实际路由
                // 对不上的状态（Neon 复审修复）
                _testResultLabel.ForeColor = ColorHelper.ErrorColor;
                _testResultLabel.Text = "要用自己的 API，请把接口地址、Key 和模型填完整，或取消勾选。";
                return false;
            }

            if (_trySaveSettings != null)
            {
                string saveError = null;
                try
                {
                    saveError = _trySaveSettings(candidate);
                }
                catch (Exception ex)
                {
                    saveError = "保存 AI 设置失败：" + ex.Message;
                }

                if (!string.IsNullOrWhiteSpace(saveError))
                {
                    _testResultLabel.ForeColor = ColorHelper.ErrorColor;
                    _testResultLabel.Text = saveError;
                    return false;
                }
            }

            ResultSettings = candidate;
            DialogResult = DialogResult.OK;
            return true;
        }

        private static int IndexOfPreset(string presetId)
        {
            for (int i = 0; i < AiProviderPresets.All.Count; i++)
            {
                if (string.Equals(AiProviderPresets.All[i].Id, presetId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return 0;
        }

        private Label CreateLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(x, y),
                ForeColor = ColorHelper.PrimaryText
            };
        }

        private static TextBox CreateTextBox(int x, int y, int width, string text)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Size = new Size(width, 30),
                Text = text ?? string.Empty
            };
        }

        private AiProviderPreset SelectedPreset
        {
            get
            {
                int index = _presetComboBox.SelectedIndex;
                return index >= 0 && index < AiProviderPresets.All.Count
                    ? AiProviderPresets.All[index]
                    : AiProviderPresets.DeepSeek;
            }
        }

        private void OnPresetChanged(object sender, EventArgs e)
        {
            AiProviderPreset preset = SelectedPreset;

            if (!string.Equals(preset.Id, _currentPresetId, StringComparison.OrdinalIgnoreCase))
            {
                _presetKeys[_currentPresetId ?? string.Empty] = _apiKeyTextBox.Text;
                _currentPresetId = preset.Id;
                string stashed;
                _apiKeyTextBox.Text = _presetKeys.TryGetValue(preset.Id, out stashed)
                    ? stashed
                    : string.Empty;
            }

            if (!string.Equals(preset.Id, AiProviderPresets.CustomId, StringComparison.Ordinal))
            {
                // 输入框还是上一个预设的默认值、或被清空了，才跟着换；手改过的不覆盖
                string currentBaseUrl = _baseUrlTextBox.Text.Trim();
                if (currentBaseUrl.Length == 0
                    || string.Equals(currentBaseUrl, _lastPresetBaseUrl ?? string.Empty, StringComparison.Ordinal))
                {
                    _baseUrlTextBox.Text = preset.BaseUrl;
                }

                string currentModel = _modelTextBox.Text.Trim();
                if (currentModel.Length == 0
                    || string.Equals(currentModel, _lastPresetModel ?? string.Empty, StringComparison.Ordinal))
                {
                    _modelTextBox.Text = preset.DefaultModel;
                }

                // 只在非「自定义」时更新基准值：经过一次「自定义」就把基准清空，
                // 会导致再切回其他预设时误判成「用户手改过」而不再回填（v1.6.4 复查修复）
                _lastPresetBaseUrl = preset.BaseUrl;
                _lastPresetModel = preset.DefaultModel;
            }
        }

        private void SyncEnabledState()
        {
            bool enabled = !_showModeToggle || (_useCustomCheckBox != null && _useCustomCheckBox.Checked);
            _presetComboBox.Enabled = enabled;
            _baseUrlTextBox.Enabled = enabled;
            _apiKeyTextBox.Enabled = enabled;
            _modelTextBox.Enabled = enabled;
            _testButton.Enabled = enabled && !_testing;
        }

        private AiCustomSettings BuildSettingsFromFields()
        {
            return new AiCustomSettings
            {
                UseCustom = !_showModeToggle || (_useCustomCheckBox != null && _useCustomCheckBox.Checked),
                PresetId = SelectedPreset.Id,
                BaseUrl = _baseUrlTextBox.Text.Trim(),
                ApiKey = _apiKeyTextBox.Text.Trim(),
                Model = _modelTextBox.Text.Trim()
            };
        }

        private void OnTestConnectionClicked(object sender, EventArgs e)
        {
            if (_testing)
            {
                return;
            }

            AiCustomSettings candidate = BuildSettingsFromFields();
            string snapshot = SettingsSnapshot(candidate);
            _testing = true;
            SyncEnabledState();
            _testResultLabel.ForeColor = ColorHelper.SecondaryText;
            _testResultLabel.Text = "正在连接…";

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = DirectAiAnswerProvider.TestConnection(candidate);
                if (IsDisposed)
                {
                    return;
                }

                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        // 委托真正执行时窗口可能已经关了，先查释放再碰控件（Neon 复审修复）
                        if (IsDisposed || Disposing)
                        {
                            return;
                        }

                        _testing = false;
                        SyncEnabledState();
                        if (!string.Equals(SettingsSnapshot(BuildSettingsFromFields()), snapshot, StringComparison.Ordinal))
                        {
                            // 测试期间用户改了设置：旧结果别盖到新配置头上
                            _testResultLabel.ForeColor = ColorHelper.SecondaryText;
                            _testResultLabel.Text = "设置已变更，请重新测试。";
                            return;
                        }

                        if (error == null)
                        {
                            _testResultLabel.ForeColor = ColorHelper.SuccessColor;
                            _testResultLabel.Text = "连接成功，可以用了。";
                        }
                        else
                        {
                            _testResultLabel.ForeColor = ColorHelper.ErrorColor;
                            _testResultLabel.Text = error;
                        }
                    }));
                }
                catch
                {
                    // 窗口已关，忽略
                }
            });
        }

        private static string SettingsSnapshot(AiCustomSettings settings)
        {
            return settings.PresetId + "|" + settings.BaseUrl + "|" + settings.Model
                + "|" + settings.ApiKey + "|" + settings.UseCustom;
        }
    }
}
