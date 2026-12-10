using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// "A new version is available" prompt with the release notes and a
    /// one-click update action.
    /// </summary>
    internal sealed class UpdateForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private readonly AppSettings _settings;
        private readonly UpdateInfo _info;
        private readonly float _scale;
        private TextBox _notes;
        private ToggleSwitch _autoCheck;
        private FlatButton _update;
        private FlatButton _later;

        public UpdateForm(AppSettings settings, UpdateInfo info)
        {
            _settings = settings;
            _info = info;
            _scale = DetectScale();

            Text = "发现新版本";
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
            ClientSize = new Size(X(560), X(380));

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildControls();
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
            _notes = new TextBox();
            _notes.Multiline = true;
            _notes.ReadOnly = true;
            _notes.ScrollBars = ScrollBars.Vertical;
            _notes.BorderStyle = BorderStyle.FixedSingle;
            _notes.BackColor = Theme.Field;
            _notes.ForeColor = Theme.Text;
            _notes.Font = Theme.Body;
            _notes.Bounds = new Rectangle(X(24), X(104), X(512), X(150));
            _notes.TabStop = false;
            _notes.Text = _info.Notes.Length > 0 ? NormalizeNotes(_info.Notes) : "（这次更新没有附带说明）";

            _autoCheck = new ToggleSwitch();
            _autoCheck.Caption = "启动时自动检查更新";
            _autoCheck.Backdrop = Theme.Bg;
            _autoCheck.Checked = _settings.AutoCheckUpdates;
            _autoCheck.Bounds = new Rectangle(X(24), X(270), X(240), X(26));

            _update = new FlatButton();
            _update.Text = "立即更新";
            _update.Kind = ButtonKind.Primary;
            _update.Bounds = new Rectangle(X(560 - 24 - 120), X(320), X(120), X(36));
            _update.Click += delegate
            {
                _settings.AutoCheckUpdates = _autoCheck.Checked;
                DialogResult = DialogResult.OK;
                Close();
            };

            _later = new FlatButton();
            _later.Text = "稍后";
            _later.Kind = ButtonKind.Secondary;
            _later.Bounds = new Rectangle(X(560 - 24 - 120 - 12 - 88), X(320), X(88), X(36));
            _later.Click += delegate
            {
                _settings.AutoCheckUpdates = _autoCheck.Checked;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            Controls.Add(_notes);
            Controls.Add(_autoCheck);
            Controls.Add(_update);
            Controls.Add(_later);

            Shown += delegate
            {
                try { ActiveControl = _update; }
                catch { }
            };
        }

        private static string NormalizeNotes(string notes)
        {
            return (notes ?? string.Empty).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            Theme.DrawText(g, "发现新版本", Theme.Title, Theme.Text,
                new Rectangle(X(24), X(12), X(320), X(36)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            string sizes = _info.Size > 0
                ? " · 约 " + Math.Max(1, _info.Size / 1024) + " KB"
                : string.Empty;
            Theme.DrawText(g, "当前 v" + UpdateChecker.CurrentVersion + "  →  新版本 v" + _info.Version + sizes,
                Theme.Body, Theme.Muted,
                new Rectangle(X(24), X(54), X(512), X(20)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            Theme.DrawText(g, "更新说明", Theme.Label, Theme.Muted,
                new Rectangle(X(24), X(82), X(200), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            Theme.DrawText(g, "确认后会下载新版并自动替换、重启程序；窗口关闭则保持当前版本。",
                Theme.Small, Theme.Faint,
                new Rectangle(X(24), X(302), X(512), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
}
