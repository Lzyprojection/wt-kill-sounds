using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Per-award sound configuration: one row per award, each with its own
    /// on/off switch, sound file and preview button.
    /// </summary>
    internal sealed class AwardForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private readonly AppSettings _settings;
        private readonly KillSound _sound;
        private readonly Action _cacheCleared;
        private readonly float _scale;

        private ToggleSwitch _master;
        private ToggleSwitch _onlyOwn;
        private ToggleSwitch _missileToggle;
        private TextBox _missilePath;
        private ToggleSwitch _aiToggle;
        private TextBox _aiPath;
        private Panel _scroll;
        private Panel[] _rows;
        private string[] _searchKeys;
        private TextBox _search;
        private ToggleSwitch[] _toggles;
        private TextBox[] _paths;
        private FlatButton _save;
        private FlatButton _cancel;
        private FlatButton _clearCache;

        private string _hint = string.Empty;
        private bool _hintError;

        public AwardForm(AppSettings settings, KillSound sound, Action cacheCleared = null)
        {
            _settings = settings;
            _sound = sound;
            _cacheCleared = cacheCleared;
            _scale = DetectScale();

            Text = "音效设置";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(X(720), X(600));

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            BuildControls();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        private float DetectScale()
        {
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    float scale = g.DpiX / 96f;
                    if (scale < 1f) scale = 1f;
                    return scale;
                }
            }
            catch { return 1f; }
        }

        private int X(float value)
        {
            return (int)Math.Round(value * _scale);
        }

        private void BuildControls()
        {
            _master = new ToggleSwitch();
            _master.Caption = "启用嘉奖播报";
            _master.Backdrop = Theme.Bg;
            _master.Bounds = new Rectangle(X(120), X(156), X(190), X(26));

            _onlyOwn = new ToggleSwitch();
            _onlyOwn.Caption = "只播报自己的嘉奖";
            _onlyOwn.Backdrop = Theme.Bg;
            _onlyOwn.Bounds = new Rectangle(X(320), X(156), X(210), X(26));

            _scroll = new Panel();
            _scroll.Bounds = new Rectangle(X(24), X(204), X(672), X(324));
            _scroll.BackColor = Theme.Card;
            _scroll.AutoScroll = true;

            _save = new FlatButton();
            _save.Text = "保存并关闭";
            _save.Kind = ButtonKind.Primary;
            _save.Bounds = new Rectangle(X(720 - 24 - 120), X(552), X(120), X(36));
            _save.Click += delegate { SaveAndClose(); };

            _cancel = new FlatButton();
            _cancel.Text = "关闭";
            _cancel.Kind = ButtonKind.Secondary;
            _cancel.Bounds = new Rectangle(X(720 - 24 - 120 - 12 - 88), X(552), X(88), X(36));
            _cancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            _clearCache = new FlatButton();
            _clearCache.Kind = ButtonKind.Secondary;
            _clearCache.Backdrop = Theme.Bg;
            _clearCache.Bounds = new Rectangle(X(24), X(552), X(170), X(36));
            _clearCache.Click += delegate { ClearCache(); };
            UpdateCacheButton();

            _search = new TextBox();
            _search.BorderStyle = BorderStyle.FixedSingle;
            _search.BackColor = Theme.Field;
            _search.ForeColor = Theme.Text;
            _search.Font = Theme.Body;
            _search.Bounds = new Rectangle(X(470), X(178), X(226), X(24));
            _search.TextChanged += delegate { ApplyFilter(); };

            Controls.Add(_master);
            Controls.Add(_onlyOwn);
            Controls.Add(_scroll);
            Controls.Add(_save);
            Controls.Add(_cancel);
            Controls.Add(_clearCache);
            Controls.Add(_search);

            _master.Checked = _settings.AwardSoundsEnabled;
            _onlyOwn.Checked = _settings.OnlyOwnAwards;

            BuildSpecialRow(X(92), "击落导弹（任何人）", _settings.MissileKill, KillSound.BundledMissilePath,
                out _missileToggle, out _missilePath);
            BuildSpecialRow(X(126), "击毁地面 AI 单位", _settings.AiGroundKill, KillSound.BundledAiGroundPath,
                out _aiToggle, out _aiPath);

            int count = AwardCatalog.All.Length;
            _toggles = new ToggleSwitch[count];
            _paths = new TextBox[count];
            _rows = new Panel[count];
            _searchKeys = new string[count];

            for (int i = 0; i < count; i++)
            {
                int index = i;
                AwardCatalog.Def def = AwardCatalog.All[i];

                Panel row = new Panel();
                row.BackColor = Theme.Card;
                row.Bounds = new Rectangle(0, X(4) + i * X(34), X(648), X(34));

                ToggleSwitch toggle = new ToggleSwitch();
                toggle.Caption = string.Empty;
                toggle.Backdrop = Theme.Card;
                toggle.Bounds = new Rectangle(X(8), 0, X(56), X(28));

                Label label = new Label();
                label.Text = def.Label;
                label.AutoSize = false;
                label.BackColor = Color.Transparent;
                label.ForeColor = Theme.Text;
                label.Font = Theme.Body;
                label.TextAlign = ContentAlignment.MiddleLeft;
                label.Bounds = new Rectangle(X(70), 0, X(130), X(28));

                TextBox path = new TextBox();
                path.BorderStyle = BorderStyle.FixedSingle;
                path.BackColor = Theme.Field;
                path.ForeColor = Theme.Text;
                path.Font = Theme.Body;
                path.Bounds = new Rectangle(X(206), X(2), X(310), X(24));

                FlatButton browse = new FlatButton();
                browse.Text = "浏览…";
                browse.Kind = ButtonKind.Secondary;
                browse.Backdrop = Theme.Card;
                browse.Bounds = new Rectangle(X(522), 0, X(56), X(28));
                browse.Click += delegate { Browse(index); };

                FlatButton test = new FlatButton();
                test.Text = "试听";
                test.Kind = ButtonKind.Secondary;
                test.Backdrop = Theme.Card;
                test.Bounds = new Rectangle(X(584), 0, X(56), X(28));
                test.Click += delegate { Preview(index); };

                AwardSetting current;
                if (!_settings.Awards.TryGetValue(def.Id, out current) || current == null) current = new AwardSetting();
                toggle.Checked = current.Enabled;
                path.Text = current.SoundPath ?? string.Empty;

                _toggles[i] = toggle;
                _paths[i] = path;
                _rows[i] = row;
                _searchKeys[i] = BuildSearchKey(def);

                row.Controls.Add(toggle);
                row.Controls.Add(label);
                row.Controls.Add(path);
                row.Controls.Add(browse);
                row.Controls.Add(test);
                _scroll.Controls.Add(row);
            }

            ApplyFilter();
        }

        private static string BuildSearchKey(AwardCatalog.Def def)
        {
            StringBuilder text = new StringBuilder();
            text.Append(def.Label).Append(' ').Append(def.Id);
            for (int i = 0; i < def.Aliases.Length; i++) text.Append(' ').Append(def.Aliases[i]);
            return text.ToString().ToLowerInvariant();
        }

        private void ApplyFilter()
        {
            if (_rows == null) return;
            string query = _search != null ? _search.Text.Trim().ToLowerInvariant() : string.Empty;

            _scroll.AutoScrollPosition = new Point(0, 0);
            int top = X(4);
            int shown = 0;
            for (int i = 0; i < _rows.Length; i++)
            {
                bool match = query.Length == 0 ||
                             _searchKeys[i].IndexOf(query, StringComparison.Ordinal) >= 0;
                Panel row = _rows[i];
                row.Visible = match;
                if (!match) continue;
                row.Top = top;
                top += X(34);
                shown += 1;
            }
            _scroll.AutoScrollMinSize = new Size(0, Math.Max(top, 1));

            if (query.Length > 0) ShowHint(shown == 0 ? "没有匹配的嘉奖" : "匹配 " + shown + " 项", shown == 0);
            else ShowHint(string.Empty, false);
        }

        private void BuildSpecialRow(int top, string caption, KillCategorySetting current, string builtinFile,
            out ToggleSwitch toggle, out TextBox path)
        {
            toggle = new ToggleSwitch();
            toggle.Caption = string.Empty;
            toggle.Backdrop = Theme.Bg;
            toggle.Bounds = new Rectangle(X(32), top, X(56), X(28));
            toggle.Checked = current == null || current.Enabled;

            Label label = new Label();
            label.Text = caption;
            label.AutoSize = false;
            label.BackColor = Color.Transparent;
            label.ForeColor = Theme.Text;
            label.Font = Theme.Body;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Bounds = new Rectangle(X(94), top, X(130), X(28));

            TextBox box = new TextBox();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = Theme.Field;
            box.ForeColor = Theme.Text;
            box.Font = Theme.Body;
            box.Bounds = new Rectangle(X(230), top + X(2), X(310), X(24));
            box.Text = current != null ? (current.SoundPath ?? string.Empty) : string.Empty;
            path = box;

            FlatButton browse = new FlatButton();
            browse.Text = "浏览…";
            browse.Kind = ButtonKind.Secondary;
            browse.Backdrop = Theme.Bg;
            browse.Bounds = new Rectangle(X(546), top, X(56), X(28));
            browse.Click += delegate { BrowseFile(box, "为「" + caption + "」选择音效"); };

            FlatButton test = new FlatButton();
            test.Text = "试听";
            test.Kind = ButtonKind.Secondary;
            test.Backdrop = Theme.Bg;
            test.Bounds = new Rectangle(X(608), top, X(56), X(28));
            test.Click += delegate { PreviewFile(box, builtinFile); };

            Controls.Add(toggle);
            Controls.Add(label);
            Controls.Add(box);
            Controls.Add(browse);
            Controls.Add(test);
        }

        private void Browse(int index)
        {
            BrowseFile(_paths[index], "为「" + AwardCatalog.All[index].Label + "」选择音效");
        }

        private void Preview(int index)
        {
            string fallback = KillSound.BundledAwardDefaultPath(AwardCatalog.All[index].Id);
            if (string.IsNullOrEmpty(fallback)) fallback = KillSound.BundledAwardPath;
            PreviewFile(_paths[index], fallback);
        }

        private void BrowseFile(TextBox box, string title)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = title;
                dialog.Filter = "音频文件|*.m4a;*.mp3;*.wav;*.aac;*.wma|所有文件|*.*";
                dialog.Multiselect = false;
                string current = box.Text.Trim();
                try
                {
                    if (current.Length > 0 && File.Exists(current)) dialog.FileName = current;
                }
                catch { }
                if (dialog.ShowDialog(this) == DialogResult.OK) box.Text = dialog.FileName;
            }
        }

        private void PreviewFile(TextBox box, string builtinFile)
        {
            string file = box.Text.Trim();
            try
            {
                if (file.Length > 0 && !File.Exists(file)) file = string.Empty;
            }
            catch { file = string.Empty; }
            if (file.Length == 0) file = builtinFile ?? string.Empty;

            bool played;
            if (file.Length > 0) played = _sound.PlayFile(file);
            else played = _sound.Play(0);

            if (played) ShowHint("正在试听：" + (file.Length > 0 ? Path.GetFileName(file) : "普通击杀音"), false);
            else ShowHint("播放失败：" + (_sound.Error ?? "未知错误"), true);
        }

        private void SaveAndClose()
        {
            _settings.AwardSoundsEnabled = _master.Checked;
            _settings.OnlyOwnAwards = _onlyOwn.Checked;
            _settings.MissileKill = new KillCategorySetting();
            _settings.MissileKill.Enabled = _missileToggle.Checked;
            _settings.MissileKill.SoundPath = _missilePath.Text.Trim();
            _settings.AiGroundKill = new KillCategorySetting();
            _settings.AiGroundKill.Enabled = _aiToggle.Checked;
            _settings.AiGroundKill.SoundPath = _aiPath.Text.Trim();
            for (int i = 0; i < AwardCatalog.All.Length; i++)
            {
                AwardSetting setting = new AwardSetting();
                setting.Enabled = _toggles[i].Checked;
                setting.SoundPath = _paths[i].Text.Trim();
                _settings.Awards[AwardCatalog.All[i].Id] = setting;
            }
            _settings.Normalize();
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ShowHint(string text, bool error)
        {
            _hint = text;
            _hintError = error;
            Invalidate();
        }

        private void ClearCache()
        {
            DialogResult answer = MessageBox.Show(this,
                "确定删除所有已生成的升调缓存吗？\n删除后会按需重新生成。",
                "清理升调缓存", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (answer != DialogResult.OK) return;

            long freed = PitchRenderer.ClearCache();
            UpdateCacheButton();
            ShowHint("已清理 " + FormatSize(freed) + " 升调缓存，稍后会自动重新生成", false);

            if (_cacheCleared != null)
            {
                try { _cacheCleared(); }
                catch { }
            }
        }

        private void UpdateCacheButton()
        {
            if (_clearCache == null) return;
            _clearCache.Text = "清理缓存（" + FormatSize(PitchRenderer.CacheSizeBytes()) + "）";
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024 * 1024)
                return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            Theme.DrawText(g, "音效设置", Theme.Title, Theme.Text,
                new Rectangle(X(24), X(14), X(400), X(36)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, "特殊击杀和嘉奖都可以单独设置音效；留空时使用内置音效（导弹、地面 AI 各有内置音）。",
                Theme.Small, Theme.Muted,
                new Rectangle(X(24), X(50), X(672), X(20)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            Theme.DrawText(g, "特殊击杀", Theme.Label, Theme.Muted,
                new Rectangle(X(24), X(74), X(200), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            Theme.DrawText(g, "嘉奖播报", Theme.Label, Theme.Muted,
                new Rectangle(X(24), X(162), X(90), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            Theme.DrawText(g, "启用", Theme.Small, Theme.Faint,
                new Rectangle(X(32), X(186), X(60), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Theme.DrawText(g, "嘉奖", Theme.Small, Theme.Faint,
                new Rectangle(X(94), X(186), X(100), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Theme.DrawText(g, "音效文件", Theme.Small, Theme.Faint,
                new Rectangle(X(230), X(186), X(200), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Theme.DrawText(g, "搜索", Theme.Small, Theme.Faint,
                new Rectangle(X(432), X(183), X(34), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            if (_hint.Length > 0)
            {
                Theme.DrawText(g, _hint, Theme.Small, _hintError ? Theme.Danger : Theme.Success,
                    new Rectangle(X(24), X(534), X(520), X(18)),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
