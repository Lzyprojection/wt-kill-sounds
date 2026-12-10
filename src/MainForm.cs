using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WtKillSounds
{
    internal sealed class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private readonly AppSettings _settings;
        private readonly KillMonitor _monitor;
        private readonly KillSound _sound;
        private readonly Icon _appIcon;
        private readonly List<string> _paths = new List<string>();
        private string _playMode = "sequence";

        private NotifyIcon _tray;
        private ToolStripMenuItem _trayEnabled;
        private ToolStripMenuItem _trayOverlay;
        private ToolStripMenuItem _trayStream;
        private System.Windows.Forms.Timer _updateTimer;
        private bool _checkingUpdate;

        private InputBox _nameBox;
        private ListBox _list;
        private FlatButton _add;
        private FlatButton _remove;
        private FlatButton _seq;
        private FlatButton _rand;
        private FlatButton _test;
        private FlatButton _save;
        private FlatButton _awardButton;
        private FlatButton _restoreButton;
        private ToggleSwitch _ownOnly;
        private ToggleSwitch _death;
        private ToggleSwitch _enabled;
        private ToggleSwitch _pitch;
        private VolumeSlider _volume;
        private VolumeSlider _itemVolume;
        private ToggleSwitch _overlayToggle;
        private VolumeSlider _overlayOpacity;
        private VolumeSlider _overlayScale;
        private FlatButton _overlayPreview;
        private FlatButton _overlayLayout;
        private KillOverlayWindow _overlay;
        private StreamWindowBase _streamWindow;
        private ToolStripMenuItem _trayStreamModeDesktop;
        private ToolStripMenuItem _trayStreamModeTransparent;

        private Rectangle _card1;
        private Rectangle _card2;
        private Rectangle _card3;
        private Rectangle _nameField;
        private Rectangle _listField;

        private MonitorSnapshot _snapshot = new MonitorSnapshot();
        private string _message = string.Empty;
        private bool _messageError;
        private DateTime _lastKillAt = DateTime.MinValue;
        private int _streak;
        private bool _lastInBattle;
        private bool _exiting;
        private bool _tornDown;
        private bool _ready;
        private bool _syncing;
        private bool _trayHintShown;
        private float _scale = 1f;

        public MainForm()
        {
            _settings = AppSettings.Load();
            _settings.Normalize();
            _paths.AddRange(_settings.SoundPaths);
            _playMode = _settings.PlayMode;

            Text = "战争雷霆击杀音效 v" + UpdateChecker.CurrentVersion;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            ShowIcon = true;

            try
            {
                _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (_appIcon != null) Icon = _appIcon;
            }
            catch { }

            _scale = DetectScale();
            ClientSize = new Size(X(880), X(760));

            _sound = new KillSound();
            BuildControls();
            _ready = true;
            BuildTray();

            _monitor = new KillMonitor(_settings);
            _monitor.StatusChanged += OnStatusChanged;
            _monitor.KillDetected += OnKillDetected;
            _monitor.SpecialKillDetected += OnSpecialKillDetected;
            _monitor.AwardDetected += OnAwardDetected;

            LayoutAll();
            ApplySettingsToControls();
            ApplySound();
            RebuildList();
            UpdateModeButtons();
            RenderPitchInBackground(new List<string>(_paths));

            Shown += delegate
            {
                try
                {
                    ActiveControl = null;
                    Focus();
                }
                catch { }
                ScheduleUpdateCheck();
                if (_settings.StreamEnabled) EnsureStreamWindow();
                SyncStreamModeChecks();
            };

            Log.Write("started, settings: " + AppSettings.SettingsFile);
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
            _nameBox = new InputBox();
            _nameBox.Enter += delegate { Invalidate(); };
            _nameBox.Leave += delegate { Invalidate(); };

            _list = new ListBox();
            _list.BorderStyle = BorderStyle.None;
            _list.BackColor = Theme.Field;
            _list.ForeColor = Theme.Text;
            _list.Font = Theme.Body;
            _list.DrawMode = DrawMode.OwnerDrawFixed;
            _list.ItemHeight = X(24);
            _list.IntegralHeight = false;
            _list.DrawItem += OnDrawListItem;
            _list.SelectedIndexChanged += delegate { if (!_syncing) SyncItemVolume(); };

            _add = new FlatButton();
            _add.Text = "添加…";
            _add.Kind = ButtonKind.Secondary;
            _add.Backdrop = Theme.Card;
            _add.Click += delegate { AddSounds(); };

            _remove = new FlatButton();
            _remove.Text = "移除";
            _remove.Kind = ButtonKind.Secondary;
            _remove.Backdrop = Theme.Card;
            _remove.Click += delegate { RemoveSound(); };

            _seq = new FlatButton();
            _seq.Text = "顺序播放";
            _seq.Backdrop = Theme.Card;
            _seq.Click += delegate { SetMode("sequence"); };

            _rand = new FlatButton();
            _rand.Text = "随机播放";
            _rand.Backdrop = Theme.Card;
            _rand.Click += delegate { SetMode("random"); };

            _test = new FlatButton();
            _test.Text = "测试音效";
            _test.Kind = ButtonKind.Secondary;
            _test.Click += delegate { TestSound(); };

            _save = new FlatButton();
            _save.Text = "保存设置";
            _save.Kind = ButtonKind.Primary;
            _save.Click += delegate { SaveSettings(false); };

            _awardButton = new FlatButton();
            _awardButton.Text = "音效设置…";
            _awardButton.Kind = ButtonKind.Secondary;
            _awardButton.Backdrop = Theme.Card;
            _awardButton.Click += delegate { OpenAwards(); };

            _restoreButton = new FlatButton();
            _restoreButton.Text = "还原默认音效";
            _restoreButton.Kind = ButtonKind.Secondary;
            _restoreButton.Click += delegate { RestoreDefaults(); };

            _ownOnly = new ToggleSwitch();
            _ownOnly.Caption = "只播放自己的击杀";
            _ownOnly.CheckedChanged += delegate { if (!_syncing) SaveSettings(true); };

            _death = new ToggleSwitch();
            _death.Caption = "被击毁时也播放";
            _death.CheckedChanged += delegate { if (!_syncing) SaveSettings(true); };

            _enabled = new ToggleSwitch();
            _enabled.Caption = "启用击杀音效";
            _enabled.CheckedChanged += delegate
            {
                if (!_syncing) ApplyEnabled(_enabled.Checked);
            };

            _pitch = new ToggleSwitch();
            _pitch.Caption = "连杀升调";
            _pitch.CheckedChanged += delegate { if (!_syncing) SaveSettings(true); };

            _volume = new VolumeSlider();
            _volume.ValueCommitted += delegate { if (!_syncing) SaveSettings(true); };

            _itemVolume = new VolumeSlider();
            _itemVolume.Enabled = false;
            _itemVolume.ValueCommitted += delegate { if (!_syncing) CommitItemVolume(); };

            _overlayToggle = new ToggleSwitch();
            _overlayToggle.Caption = "显示击杀动画";
            _overlayToggle.CheckedChanged += delegate { if (!_syncing) ApplyOverlayEnabled(_overlayToggle.Checked); };

            _overlayOpacity = new VolumeSlider();
            _overlayOpacity.ValueCommitted += delegate { if (!_syncing) SaveSettings(true); };

            _overlayScale = new VolumeSlider();
            _overlayScale.ValueCommitted += delegate { if (!_syncing) SaveSettings(true); };

            _overlayPreview = new FlatButton();
            _overlayPreview.Text = "预览动画";
            _overlayPreview.Kind = ButtonKind.Secondary;
            _overlayPreview.Backdrop = Theme.Card;
            _overlayPreview.Click += delegate { PreviewOverlay(); };

            _overlayLayout = new FlatButton();
            _overlayLayout.Text = "调整位置…";
            _overlayLayout.Kind = ButtonKind.Secondary;
            _overlayLayout.Backdrop = Theme.Card;
            _overlayLayout.Click += delegate { EditOverlayLayout(); };

            Controls.Add(_nameBox);
            Controls.Add(_list);
            Controls.Add(_add);
            Controls.Add(_remove);
            Controls.Add(_seq);
            Controls.Add(_rand);
            Controls.Add(_test);
            Controls.Add(_save);
            Controls.Add(_ownOnly);
            Controls.Add(_death);
            Controls.Add(_enabled);
            Controls.Add(_pitch);
            Controls.Add(_awardButton);
            Controls.Add(_volume);
            Controls.Add(_itemVolume);
            Controls.Add(_restoreButton);
            Controls.Add(_overlayToggle);
            Controls.Add(_overlayOpacity);
            Controls.Add(_overlayScale);
            Controls.Add(_overlayPreview);
            Controls.Add(_overlayLayout);
        }

        private void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = _appIcon ?? SystemIcons.Application;
            _tray.Text = "战争雷霆击杀音效 v" + UpdateChecker.CurrentVersion;
            _tray.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = Theme.Body;

            ToolStripMenuItem show = new ToolStripMenuItem("显示窗口");
            show.Click += delegate { ShowFromTray(); };
            menu.Items.Add(show);

            _trayEnabled = new ToolStripMenuItem("启用击杀音效");
            _trayEnabled.CheckOnClick = true;
            _trayEnabled.Checked = _settings.Enabled;
            _trayEnabled.CheckedChanged += delegate
            {
                if (!_syncing) ApplyEnabled(_trayEnabled.Checked);
            };
            menu.Items.Add(_trayEnabled);

            _trayOverlay = new ToolStripMenuItem("显示击杀动画");
            _trayOverlay.CheckOnClick = true;
            _trayOverlay.Checked = _settings.OverlayEnabled;
            _trayOverlay.CheckedChanged += delegate
            {
                if (!_syncing) ApplyOverlayEnabled(_trayOverlay.Checked);
            };
            menu.Items.Add(_trayOverlay);

            _trayStream = new ToolStripMenuItem("直播捕获窗口");
            _trayStream.CheckOnClick = true;
            _trayStream.Checked = _settings.StreamEnabled;
            _trayStream.CheckedChanged += delegate
            {
                if (!_syncing) ApplyStreamEnabled(_trayStream.Checked);
            };
            menu.Items.Add(_trayStream);

            ToolStripMenuItem modeMenu = new ToolStripMenuItem("直播捕获方式");
            _trayStreamModeDesktop = new ToolStripMenuItem("桌面窗口（直播姬 / 抠像）");
            _trayStreamModeDesktop.Click += delegate { ApplyStreamMode(0); };
            modeMenu.DropDownItems.Add(_trayStreamModeDesktop);
            _trayStreamModeTransparent = new ToolStripMenuItem("透明镜像（OBS / WGC）");
            _trayStreamModeTransparent.Click += delegate { ApplyStreamMode(1); };
            modeMenu.DropDownItems.Add(_trayStreamModeTransparent);
            menu.Items.Add(modeMenu);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem checkUpdate = new ToolStripMenuItem("检查更新…");
            checkUpdate.Click += delegate { CheckForUpdates(false); };
            menu.Items.Add(checkUpdate);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += delegate { ExitApp(); };
            menu.Items.Add(exit);

            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { ShowFromTray(); };
        }

        private void LayoutAll()
        {
            // Minimizing reports a 0x0 client size; laying out with it would
            // push every control off-screen and the restore path used to skip
            // the next layout because the cards had already gone negative.
            if (ClientSize.Width < X(200) || ClientSize.Height < X(200)) return;

            int margin = X(28);
            int pad = X(20);

            _card1 = new Rectangle(margin, X(88), ClientSize.Width - margin * 2, X(170));
            _card2 = new Rectangle(margin, X(274), ClientSize.Width - margin * 2, X(278));
            _card3 = new Rectangle(margin, X(566), ClientSize.Width - margin * 2, X(120));

            _nameField = new Rectangle(_card2.Left + pad, _card2.Top + X(32), X(430), X(34));
            _nameBox.Bounds = Inset(_nameField, X(12), X(8));

            int buttonWidth = X(88);
            _add.Bounds = new Rectangle(_card2.Right - pad - buttonWidth, _card2.Top + X(76), buttonWidth, X(30));
            _remove.Bounds = new Rectangle(_add.Left - X(8) - buttonWidth, _card2.Top + X(76), buttonWidth, X(30));

            _listField = new Rectangle(_card2.Left + pad, _card2.Top + X(96), _card2.Width - pad * 2 - (buttonWidth * 2 + X(8) + X(12)), X(62));
            _list.Bounds = Inset(_listField, X(8), X(6));

            _itemVolume.Bounds = new Rectangle(_card2.Left + pad + X(104), _card2.Top + X(162), X(200), X(22));

            _seq.Bounds = new Rectangle(_card2.Left + pad, _card2.Top + X(196), X(84), X(28));
            _rand.Bounds = new Rectangle(_seq.Right + X(8), _card2.Top + X(196), X(84), X(28));
            _volume.Bounds = new Rectangle(_card2.Left + pad + X(264), _card2.Top + X(196), X(200), X(22));

            _ownOnly.Bounds = new Rectangle(_card2.Left + pad, _card2.Top + X(240), X(170), X(26));
            _death.Bounds = new Rectangle(_card2.Left + pad + X(178), _card2.Top + X(240), X(165), X(26));
            _enabled.Bounds = new Rectangle(_card2.Left + pad + X(351), _card2.Top + X(240), X(150), X(26));
            _pitch.Bounds = new Rectangle(_card2.Left + pad + X(509), _card2.Top + X(240), X(130), X(26));
            _awardButton.Bounds = new Rectangle(_card2.Left + pad + X(648), _card2.Top + X(240), X(120), X(26));

            _overlayToggle.Bounds = new Rectangle(_card3.Left + pad, _card3.Top + X(54), X(190), X(26));
            _overlayOpacity.Bounds = new Rectangle(_card3.Left + pad + X(252), _card3.Top + X(56), X(140), X(22));
            _overlayScale.Bounds = new Rectangle(_card3.Left + pad + X(494), _card3.Top + X(56), X(140), X(22));
            _overlayPreview.Bounds = new Rectangle(_card3.Right - pad - X(120), _card3.Top + X(12), X(120), X(30));
            _overlayLayout.Bounds = new Rectangle(_card3.Left + pad, _card3.Top + X(88), X(120), X(28));

            _save.Bounds = new Rectangle(ClientSize.Width - margin - X(128), X(700), X(128), X(38));
            _test.Bounds = new Rectangle(_save.Left - X(12) - X(112), X(700), X(112), X(38));
            _restoreButton.Bounds = new Rectangle(_test.Left - X(12) - X(120), X(700), X(120), X(38));
        }

        private static Rectangle Inset(Rectangle rect, int dx, int dy)
        {
            return new Rectangle(rect.X + dx, rect.Y + dy, rect.Width - dx * 2, rect.Height - dy * 2);
        }

        private void ApplySettingsToControls()
        {
            _syncing = true;
            _nameBox.Text = _settings.PlayerName;
            _volume.Value = _settings.Volume;
            _ownOnly.Checked = _settings.OnlyOwnKills;
            _death.Checked = _settings.PlayDeathSound;
            _enabled.Checked = _settings.Enabled;
            _pitch.Checked = _settings.PitchStreak;
            _overlayToggle.Checked = _settings.OverlayEnabled;
            _overlayOpacity.Value = _settings.OverlayOpacity;
            _overlayScale.Value = _settings.OverlayScale;
            _overlayOpacity.Enabled = _settings.OverlayEnabled;
            _overlayScale.Enabled = _settings.OverlayEnabled;
            _syncing = false;
        }

        private void ReadControls()
        {
            _settings.PlayerName = _nameBox.Text.Trim();
            _settings.Volume = _volume.Value;
            _settings.OnlyOwnKills = _ownOnly.Checked;
            _settings.PlayDeathSound = _death.Checked;
            _settings.Enabled = _enabled.Checked;
            _settings.PitchStreak = _pitch.Checked;
            _settings.OverlayEnabled = _overlayToggle.Checked;
            _settings.OverlayOpacity = _overlayOpacity.Value;
            _settings.OverlayScale = _overlayScale.Value;
            _settings.PlayMode = _playMode;
            _settings.SoundPaths = new List<string>(_paths);
            _settings.Normalize();
            _overlayOpacity.Value = _settings.OverlayOpacity;
            _overlayScale.Value = _settings.OverlayScale;
        }

        private void SaveSettings(bool quiet)
        {
            ReadControls();
            _settings.Save();
            _monitor.UpdateSettings(_settings);
            ApplySound();
            if (_overlay != null) _overlay.ApplySettings(_settings);
            if (!quiet) ShowMessage("设置已保存", false);
            else ShowMessage("已自动保存", false);
            Invalidate();
        }

        private void RestoreDefaults()
        {
            DialogResult answer = MessageBox.Show(this,
                "把所有音效恢复成内置默认吗？\n音效列表、逐段音量、特殊击杀和嘉奖的音效文件都会被重置。",
                "还原默认音效", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (answer != DialogResult.OK) return;

            _paths.Clear();
            _settings.SoundPaths = new List<string>();
            _settings.SoundVolumes.Clear();
            _settings.BundledVolumes.Clear();
            _settings.MissileKill = new KillCategorySetting();
            _settings.AiGroundKill = new KillCategorySetting();
            for (int i = 0; i < AwardCatalog.All.Length; i++)
            {
                _settings.Awards[AwardCatalog.All[i].Id] = new AwardSetting();
            }

            RebuildList();
            UpdateModeButtons();
            SaveSettings(true);
            ShowMessage("已还原默认音效", false);
            Invalidate();
        }

        private void ApplyEnabled(bool value)
        {
            _syncing = true;
            _enabled.Checked = value;
            if (_trayEnabled != null) _trayEnabled.Checked = value;
            _syncing = false;
            SaveSettings(true);
        }

        private KillOverlayWindow EnsureOverlay()
        {
            if (_overlay == null)
            {
                _overlay = new KillOverlayWindow(_settings);
                _overlay.LayoutSaved += delegate
                {
                    _settings.OverlayCardDx = _overlay.CardOffsetX;
                    _settings.OverlayCardDy = _overlay.CardOffsetY;
                    _settings.OverlayIconDx = _overlay.IconOffsetX;
                    _settings.OverlayIconDy = _overlay.IconOffsetY;
                    _settings.OverlayCalloutDx = _overlay.CalloutOffsetX;
                    _settings.OverlayCalloutDy = _overlay.CalloutOffsetY;
                    SaveSettings(true);
                    ShowMessage("击杀动画位置已保存", false);
                };
                if (_streamWindow != null) _overlay.AttachStream(_streamWindow);
                _overlay.Start();
            }
            return _overlay;
        }

        private void ApplyOverlayEnabled(bool value)
        {
            if (!value && _overlay != null && _overlay.IsEditing) _overlay.EndLayoutEdit(false);
            _syncing = true;
            _overlayToggle.Checked = value;
            if (_trayOverlay != null) _trayOverlay.Checked = value;
            _syncing = false;
            _settings.OverlayEnabled = value;
            SaveSettings(true);
            _overlayOpacity.Enabled = value;
            _overlayScale.Enabled = value;
            Invalidate();

            if (value)
            {
                EnsureOverlay().ApplySettings(_settings);
            }
            else if (_overlay != null)
            {
                _overlay.ApplySettings(_settings);
            }
            ShowMessage(value ? "击杀动画已开启" : "击杀动画已关闭", false);
        }

        private void PreviewOverlay()
        {
            if (!_settings.OverlayEnabled)
            {
                ShowMessage("先打开「显示击杀动画」再预览", true);
                return;
            }
            try
            {
                EnsureOverlay().ShowPreview();
                ShowMessage("正在预览击杀动画，切到游戏窗口即可看到", false);
            }
            catch (Exception ex)
            {
                ShowMessage("预览失败：" + ex.Message, true);
                Log.Write("overlay preview failed: " + ex);
            }
            Invalidate();
        }

        private void EditOverlayLayout()
        {
            if (_overlay != null && _overlay.IsEditing)
            {
                _overlay.EndLayoutEdit(false);
                ShowMessage("已取消位置调整", false);
                Invalidate();
                return;
            }
            if (!_settings.OverlayEnabled)
            {
                ShowMessage("先打开「显示击杀动画」再调整位置", true);
                return;
            }
            try
            {
                EnsureOverlay().BeginLayoutEdit();
                ShowMessage("在游戏画面上拖动 图标 / 卡片 / 播报，点「保存」生效", false);
            }
            catch (Exception ex)
            {
                ShowMessage("无法打开位置编辑：" + ex.Message, true);
                Log.Write("overlay layout edit failed: " + ex);
            }
            Invalidate();
        }

        private StreamWindowBase EnsureStreamWindow()
        {
            if (_streamWindow != null && !_streamWindow.IsDisposed) return _streamWindow;

            if (_settings.StreamMode == 1)
            {
                TransparentStreamWindow transparent = new TransparentStreamWindow();
                _streamWindow = transparent;
                transparent.Show();
            }
            else
            {
                Rectangle bounds = DefaultStreamBounds();
                StreamOverlayWindow desktop = new StreamOverlayWindow(bounds, _settings.StreamBackground);
                desktop.BoundsChanged += delegate { SaveStreamBounds(); };
                desktop.BackgroundChanged += delegate
                {
                    _settings.StreamBackground = desktop.BackgroundIndex;
                    _settings.Save();
                };
                desktop.HideRequested += delegate { ApplyStreamEnabled(false); };
                _streamWindow = desktop;
                desktop.Show();
            }
            if (_overlay != null) _overlay.AttachStream(_streamWindow);
            return _streamWindow;
        }

        private void SyncStreamModeChecks()
        {
            if (_trayStreamModeDesktop != null) _trayStreamModeDesktop.Checked = _settings.StreamMode != 1;
            if (_trayStreamModeTransparent != null) _trayStreamModeTransparent.Checked = _settings.StreamMode == 1;
        }

        private void ApplyStreamMode(int mode)
        {
            if (mode < 0) mode = 0;
            if (mode > 1) mode = 1;
            if (_settings.StreamMode == mode)
            {
                SyncStreamModeChecks();
                return;
            }

            _settings.StreamMode = mode;
            _settings.Save();
            SyncStreamModeChecks();

            bool enabled = _settings.StreamEnabled;
            if (_overlay != null) _overlay.AttachStream(null);
            if (_streamWindow != null)
            {
                _streamWindow.Dispose();
                _streamWindow = null;
            }
            if (enabled)
            {
                EnsureStreamWindow();
                ShowMessage(mode == 1
                    ? "已切换为透明镜像：OBS 用窗口捕获，捕获方式选 Windows 10 (WGC)"
                    : "已切换为桌面窗口：直播姬用窗口捕获，绿色抠像", false);
            }
            Invalidate();
        }

        private Rectangle DefaultStreamBounds()
        {
            int width = _settings.StreamWidth >= 320 ? _settings.StreamWidth : 960;
            int height = _settings.StreamHeight >= 180 ? _settings.StreamHeight : 540;

            if (_settings.StreamWidth >= 320 && _settings.StreamHeight >= 180)
            {
                Rectangle saved = new Rectangle(_settings.StreamX, _settings.StreamY, width, height);
                for (int i = 0; i < Screen.AllScreens.Length; i++)
                {
                    if (Screen.AllScreens[i].Bounds.IntersectsWith(saved)) return saved;
                }
            }

            Screen target = Screen.PrimaryScreen;
            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                if (!Screen.AllScreens[i].Primary)
                {
                    target = Screen.AllScreens[i];
                    break;
                }
            }
            Rectangle area = target.WorkingArea;
            int x = area.Left + (area.Width - width) / 2;
            int y = area.Top + (area.Height - height) / 2;
            if (Screen.AllScreens.Length == 1) y = area.Bottom - height - 24;
            return new Rectangle(x, y, width, height);
        }

        private void ApplyStreamEnabled(bool value)
        {
            _syncing = true;
            if (_trayStream != null) _trayStream.Checked = value;
            _syncing = false;

            _settings.StreamEnabled = value;
            _settings.Save();

            if (value)
            {
                EnsureStreamWindow();
                ShowMessage("直播捕获窗口已开启：在直播姬里添加「窗口捕获」选 WtKillSounds 击杀动画", false);
            }
            else if (_streamWindow != null)
            {
                _streamWindow.Hide();
                ShowMessage("直播捕获窗口已关闭", false);
            }
            Invalidate();
        }

        private void SaveStreamBounds()
        {
            StreamOverlayWindow desktop = _streamWindow as StreamOverlayWindow;
            if (desktop == null || desktop.IsDisposed) return;
            Rectangle bounds = desktop.CurrentBounds;
            _settings.StreamX = bounds.X;
            _settings.StreamY = bounds.Y;
            // Persist the client size: the window is recreated with ClientSize,
            // so saving Bounds would add the frame size on every restart.
            _settings.StreamWidth = desktop.ClientSize.Width;
            _settings.StreamHeight = desktop.ClientSize.Height;
            _settings.Save();
        }

        private void ApplySound()
        {
            _sound.Ensure(_settings.SoundPaths, _settings.PlayMode, _settings.Volume);

            Dictionary<string, int> volumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (_settings.SoundVolumes != null)
            {
                foreach (KeyValuePair<string, int> pair in _settings.SoundVolumes) volumes[pair.Key] = pair.Value;
            }
            string[] bundled = KillSound.BundledPaths;
            for (int i = 0; i < bundled.Length; i++)
            {
                int volume = i < _settings.BundledVolumes.Count ? _settings.BundledVolumes[i] : 100;
                if (!string.IsNullOrEmpty(bundled[i])) volumes[bundled[i]] = volume;
            }
            _sound.SetFileVolumes(volumes);
        }

        private void RenderPitchInBackground(IList<string> files)
        {
            if (files == null || files.Count == 0) return;

            List<string> todo = new List<string>();
            for (int i = 0; i < files.Count; i++)
            {
                string file = files[i];
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;
                if (PitchRenderer.IsRendered(file)) continue;
                todo.Add(file);
            }
            if (todo.Count == 0) return;

            Log.Write("pitch queue: " + todo.Count + " file(s)");
            ShowMessage("正在生成升调音频…", false);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Log.Write("pitch worker start");
                int failed = 0;
                for (int i = 0; i < todo.Count; i++)
                {
                    try { PitchRenderer.Render(todo[i]); }
                    catch (Exception ex)
                    {
                        failed += 1;
                        Log.Write("pitch render failed: " + todo[i] + " " + ex.Message);
                    }
                }
                Log.Write("pitch worker done, failed=" + failed);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        ShowMessage(failed == 0 ? "升调音频已就绪" : "部分音频升调生成失败，仍会变速", failed > 0);
                        Invalidate();
                    }));
                }
                catch { }
            });
        }

        /// <summary>
        /// The list shows the custom files, or the bundled sounds when the
        /// custom list is empty; both map to a settings key (path).
        /// </summary>
        private string KeyAt(int index)
        {
            if (index < 0) return null;
            if (_paths.Count > 0) return index < _paths.Count ? _paths[index] : null;
            string[] bundled = KillSound.BundledPaths;
            return index < bundled.Length ? bundled[index] : null;
        }

        private int VolumeFor(string key)
        {
            if (string.IsNullOrEmpty(key)) return 100;
            int bundledIndex = KillSound.BundledIndex(key);
            if (bundledIndex >= 0)
            {
                return bundledIndex < _settings.BundledVolumes.Count ? _settings.BundledVolumes[bundledIndex] : 100;
            }
            int volume;
            if (_settings.SoundVolumes != null && _settings.SoundVolumes.TryGetValue(key, out volume)) return volume;
            return 100;
        }

        private void SetMode(string mode)
        {
            _playMode = mode;
            UpdateModeButtons();
            SaveSettings(true);
        }

        private void UpdateModeButtons()
        {
            bool sequence = !string.Equals(_playMode, "random", StringComparison.OrdinalIgnoreCase);
            _seq.Kind = sequence ? ButtonKind.Primary : ButtonKind.Secondary;
            _rand.Kind = sequence ? ButtonKind.Secondary : ButtonKind.Primary;
            _seq.Invalidate();
            _rand.Invalidate();
        }

        private void RebuildList()
        {
            _list.Items.Clear();
            if (_paths.Count == 0)
            {
                string[] bundled = KillSound.BundledPaths;
                for (int i = 0; i < bundled.Length; i++)
                {
                    _list.Items.Add("内置 · " + Path.GetFileName(bundled[i]));
                }
                _list.Enabled = _list.Items.Count > 0;
            }
            else
            {
                for (int i = 0; i < _paths.Count; i++)
                {
                    _list.Items.Add(Path.GetFileName(_paths[i]));
                }
                _list.Enabled = true;
            }
            if (_list.Items.Count > 0 && _list.SelectedIndex < 0) _list.SelectedIndex = 0;
            SyncItemVolume();
        }

        private void SyncItemVolume()
        {
            string key = KeyAt(_list.SelectedIndex);
            _itemVolume.Enabled = key != null;
            if (key != null) _itemVolume.Value = VolumeFor(key);
            Invalidate();
        }

        private void CommitItemVolume()
        {
            string key = KeyAt(_list.SelectedIndex);
            if (key == null) return;

            int bundledIndex = KillSound.BundledIndex(key);
            if (bundledIndex >= 0)
            {
                while (_settings.BundledVolumes.Count <= bundledIndex) _settings.BundledVolumes.Add(100);
                _settings.BundledVolumes[bundledIndex] = _itemVolume.Value;
            }
            else
            {
                if (_settings.SoundVolumes == null)
                    _settings.SoundVolumes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _settings.SoundVolumes[key] = _itemVolume.Value;
            }

            SaveSettings(true);
            _list.Invalidate();
        }

        private void AddSounds()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "添加击杀音效";
                dialog.Filter = "音频文件|*.m4a;*.mp3;*.wav;*.aac;*.wma|所有文件|*.*";
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                List<string> added = new List<string>();
                for (int i = 0; i < dialog.FileNames.Length; i++)
                {
                    if (_paths.Count >= AppSettings.MaxSounds) break;
                    string file = dialog.FileNames[i];
                    bool exists = false;
                    for (int j = 0; j < _paths.Count; j++)
                    {
                        if (string.Equals(_paths[j], file, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        _paths.Add(file);
                        added.Add(file);
                    }
                }

                RebuildList();
                SaveSettings(true);
                RenderPitchInBackground(added);
            }
        }

        private void RemoveSound()
        {
            if (_paths.Count == 0) return;
            int index = _list.SelectedIndex;
            if (index < 0 || index >= _paths.Count) return;
            _paths.RemoveAt(index);
            RebuildList();
            SaveSettings(true);
        }

        private void OnDrawListItem(object sender, DrawItemEventArgs e)
        {
            using (SolidBrush background = new SolidBrush(Theme.Field))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            if (e.Index < 0) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            if (selected)
            {
                using (SolidBrush highlight = new SolidBrush(Theme.Secondary))
                {
                    e.Graphics.FillRectangle(highlight, e.Bounds);
                }
            }

            string text = Convert.ToString(_list.Items[e.Index]);
            Color color = _list.Enabled ? (selected ? Theme.Text : Theme.Muted) : Theme.Faint;
            string key = KeyAt(e.Index);
            int volumeWidth = key != null ? X(46) : 0;
            Theme.DrawText(e.Graphics, text, Theme.Body, color,
                new Rectangle(e.Bounds.X + X(10), e.Bounds.Y,
                    Math.Max(X(20), e.Bounds.Width - X(16) - volumeWidth), e.Bounds.Height),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (volumeWidth > 0)
            {
                Theme.DrawText(e.Graphics, VolumeFor(key) + "%", Theme.Body,
                    selected ? Theme.Text : Theme.Faint,
                    new Rectangle(e.Bounds.Right - volumeWidth - X(6), e.Bounds.Y, volumeWidth, e.Bounds.Height),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        private void TestSound()
        {
            ApplySound();
            if (_sound.Play()) ShowMessage("已播放测试音效：" + Path.GetFileName(_sound.LastFile), false);
            else ShowMessage("播放失败：" + (_sound.Error ?? "未知错误"), true);
            Invalidate();
        }

        private void OpenAwards()
        {
            using (AwardForm form = new AwardForm(_settings, _sound,
                delegate { RenderPitchInBackground(new List<string>(_paths)); }))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    SaveSettings(true);
                }
            }
        }

        private bool AwardEnabled(string id)
        {
            AwardSetting setting;
            if (_settings.Awards.TryGetValue(id, out setting) && setting != null) return setting.Enabled;
            return true;
        }

        private void ScheduleUpdateCheck()
        {
            if (!_settings.AutoCheckUpdates) return;
            _updateTimer = new System.Windows.Forms.Timer();
            _updateTimer.Interval = 4000;
            _updateTimer.Tick += delegate
            {
                _updateTimer.Stop();
                _updateTimer.Dispose();
                _updateTimer = null;
                CheckForUpdates(true);
            };
            _updateTimer.Start();
        }

        private void CheckForUpdates(bool silent)
        {
            if (_checkingUpdate) return;
            string feed = UpdateChecker.FeedUrl(_settings);
            if (feed.Length == 0)
            {
                if (!silent)
                {
                    MessageBox.Show(this,
                        "还没有配置更新源。\n把 update.json 的地址填到设置文件的 updateFeedUrl，或告诉作者把它写进程序。",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            _checkingUpdate = true;
            if (!silent) ShowMessage("正在检查更新…", false);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo info = null;
                string error = null;
                try { info = UpdateChecker.Check(feed); }
                catch (Exception ex) { error = ex.Message; }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _checkingUpdate = false;
                        if (IsDisposed) return;
                        if (error != null)
                        {
                            Log.Write("update check failed: " + error);
                            if (!silent) ShowMessage("检查更新失败：" + error, true);
                            return;
                        }
                        if (info == null)
                        {
                            if (!silent) ShowMessage("已是最新版本 v" + UpdateChecker.CurrentVersion, false);
                            return;
                        }
                        Log.Write("update available: " + info.Version);
                        PromptUpdate(info);
                    }));
                }
                catch { }
            });
        }

        private void PromptUpdate(UpdateInfo info)
        {
            DialogResult result;
            using (UpdateForm form = new UpdateForm(_settings, info))
            {
                result = form.ShowDialog(this);
            }
            SaveSettings(true);
            if (result == DialogResult.OK) ApplyUpdate(info);
        }

        private void ApplyUpdate(UpdateInfo info)
        {
            ShowMessage("正在下载更新…", false);
            Invalidate();
            Update();

            Cursor previous = Cursor;
            Cursor = Cursors.WaitCursor;
            string error;
            string newExecutable = UpdateChecker.Prepare(info, out error);
            Cursor = previous;

            if (newExecutable == null)
            {
                ShowMessage("更新失败：" + error, true);
                MessageBox.Show(this, "更新失败：" + error, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                UpdateChecker.StartUpdater(newExecutable);
            }
            catch (Exception ex)
            {
                ShowMessage("启动更新程序失败：" + ex.Message, true);
                return;
            }

            _exiting = true;
            Application.Exit();
        }

        private void OnStatusChanged(MonitorSnapshot snapshot)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    _snapshot = snapshot;
                    bool changed = snapshot.InBattle != _lastInBattle;
                    _lastInBattle = snapshot.InBattle;
                    if (changed && _overlay != null) _overlay.ResetSession();
                    Invalidate();
                }));
            }
            catch { }
        }

        private void OnKillDetected(KillInfo kill)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (_settings.OverlayEnabled)
                    {
                        try
                        {
                            if (kill.IsDeath) EnsureOverlay().ShowDeath(kill);
                            else EnsureOverlay().ShowKill(kill, false);
                        }
                        catch (Exception ex) { Log.Write("overlay kill failed: " + ex.Message); }
                    }
                    if (_settings.Enabled)
                    {
                        int level = 0;
                        if (!kill.IsDeath && _settings.PitchStreak)
                        {
                            // Every kill within 10 s of the previous one raises the
                            // pitch by two semitones, capped one octave up.
                            DateTime now = DateTime.Now;
                            if (_lastKillAt != DateTime.MinValue &&
                                (now - _lastKillAt).TotalSeconds <= 10.0)
                            {
                                _streak += 1;
                            }
                            else
                            {
                                _streak = 0;
                            }
                            _lastKillAt = now;
                            level = Math.Min(_streak, 6);
                        }
                        else if (!kill.IsDeath)
                        {
                            _lastKillAt = DateTime.Now;
                            _streak = 0;
                        }
                        _sound.Play(level);
                    }
                    _snapshot = _monitor.Snapshot();
                    Invalidate();
                }));
            }
            catch { }
        }

        private void OnSpecialKillDetected(KillInfo kill)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (_settings.OverlayEnabled)
                    {
                        try { EnsureOverlay().ShowKill(kill, true); }
                        catch (Exception ex) { Log.Write("overlay special failed: " + ex.Message); }
                    }
                    if (_settings.Enabled)
                    {
                        string file = CategorySoundPath(kill.Kind);
                        bool played = string.IsNullOrEmpty(file) ? _sound.Play(0) : _sound.PlayFile(file);
                        if (played)
                        {
                            ShowMessage(kill.Kind == KillVictim.Missile
                                ? "击落导弹：" + kill.Text
                                : "击毁地面 AI：" + kill.Text, false);
                        }
                    }
                    _snapshot = _monitor.Snapshot();
                    Invalidate();
                }));
            }
            catch { }
        }

        private string CategorySoundPath(KillVictim kind)
        {
            KillCategorySetting setting = kind == KillVictim.Missile ? _settings.MissileKill : _settings.AiGroundKill;
            string path = setting != null ? (setting.SoundPath ?? string.Empty).Trim() : string.Empty;
            if (path.Length > 0)
            {
                try
                {
                    if (File.Exists(path)) return path;
                }
                catch { }
            }

            // Empty (or missing) path means the bundled default for that
            // category, not the normal kill sound.
            string builtin = kind == KillVictim.Missile
                ? KillSound.BundledMissilePath
                : KillSound.BundledAiGroundPath;
            return string.IsNullOrEmpty(builtin) ? null : builtin;
        }

        private void OnAwardDetected(AwardInfo award)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (_settings.AwardSoundsEnabled && AwardEnabled(award.Id))
                    {
                        string file = AwardCatalog.SoundPath(_settings, award.Id);
                        if (!string.IsNullOrEmpty(file) && _sound.PlayFile(file))
                        {
                            ShowMessage("嘉奖：" + award.Name, false);
                        }
                    }
                    _snapshot = _monitor.Snapshot();
                    Invalidate();
                }));
            }
            catch { }
        }

        private void ShowMessage(string text, bool error)
        {
            _message = text;
            _messageError = error;
            Invalidate();
        }

        private void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                try
                {
                    _tray.ShowBalloonTip(4000, "战争雷霆击杀音效",
                        "程序仍在后台运行，双击托盘图标可以重新打开窗口。", ToolTipIcon.Info);
                }
                catch { }
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = FormWindowState.Normal;
            LayoutAll();
            Invalidate();
            Activate();
        }

        private void ExitApp()
        {
            _exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            Teardown();
            base.OnFormClosing(e);
        }

        private void Teardown()
        {
            if (_tornDown) return;
            _tornDown = true;
            try
            {
                if (_updateTimer != null)
                {
                    _updateTimer.Stop();
                    _updateTimer.Dispose();
                    _updateTimer = null;
                }
            }
            catch { }
            try
            {
                if (_monitor != null)
                {
                    _monitor.StatusChanged -= OnStatusChanged;
                    _monitor.KillDetected -= OnKillDetected;
                    _monitor.SpecialKillDetected -= OnSpecialKillDetected;
                    _monitor.AwardDetected -= OnAwardDetected;
                    _monitor.Dispose();
                }
            }
            catch { }
            try
            {
                if (_sound != null) _sound.Dispose();
            }
            catch { }
            try
            {
                if (_overlay != null)
                {
                    _overlay.Dispose();
                    _overlay = null;
                }
            }
            catch { }
            try
            {
                if (_streamWindow != null)
                {
                    _streamWindow.Dispose();
                    _streamWindow = null;
                }
            }
            catch { }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Teardown();
            base.Dispose(disposing);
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // Resize fires while the window handle is created in the
            // constructor, before any child control exists.
            if (!_ready) return;
            if (WindowState == FormWindowState.Minimized) return;
            LayoutAll();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_ready) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush bg = new SolidBrush(Theme.Bg))
            {
                g.FillRectangle(bg, 0, 0, Width, Height);
            }

            int margin = X(28);
            Theme.DrawText(g, "战争雷霆击杀音效", Theme.Title, Theme.Text,
                new Rectangle(margin, X(20), Width - margin * 2, X(36)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, "读取游戏自带的 8111 端口战报，拿到击杀或嘉奖时播放音效", Theme.Subtitle, Theme.Muted,
                new Rectangle(margin, X(58), Width - margin * 2, X(20)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);

            Theme.DrawCard(g, _card1);
            Theme.DrawCard(g, _card2);
            Theme.DrawCard(g, _card3);

            DrawStatus(g);
            DrawSettings(g);
            DrawOverlayCard(g);
            DrawFooter(g);
        }

        private void DrawStatus(Graphics g)
        {
            MonitorSnapshot snapshot = _snapshot;
            int pad = X(20);
            int left = _card1.Left + pad;
            int top = _card1.Top;

            Color dotColor = snapshot.Connected ? (snapshot.InBattle ? Theme.Success : Theme.Warn) : Theme.Idle;
            int dotSize = X(10);
            int dotX = left + X(2);
            int dotY = top + X(28);
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(38, dotColor)))
            {
                g.FillEllipse(halo, dotX - X(5), dotY - X(5), dotSize + X(10), dotSize + X(10));
            }
            using (SolidBrush dot = new SolidBrush(dotColor))
            {
                g.FillEllipse(dot, dotX, dotY, dotSize, dotSize);
            }

            string status;
            if (!snapshot.Connected) status = "未连接 8111";
            else if (snapshot.InBattle) status = "已连接 · 战斗中";
            else status = "已连接 · 未在战斗中";

            Theme.DrawText(g, status, Theme.Status, snapshot.Connected ? Theme.Text : Theme.Muted,
                new Rectangle(dotX + dotSize + X(12), top + X(16), X(420), X(28)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            Theme.DrawText(g, EndpointText(snapshot.BaseUrl), Theme.Small, Theme.Faint,
                new Rectangle(_card1.Right - pad - X(240), top + X(20), X(240), X(18)),
                TextFormatFlags.Right | TextFormatFlags.SingleLine);

            string detail;
            if (!snapshot.Connected) detail = "等待战争雷霆启动，游戏会自动开放本地 8111 接口";
            else if (!snapshot.InBattle) detail = "已连接，进入对局后开始读取战报";
            else detail = "正在读取对局战报";
            Theme.DrawText(g, detail, Theme.Small, Theme.Faint,
                new Rectangle(dotX + dotSize + X(12), top + X(46), _card1.Width - pad * 2 - X(30), X(18)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            using (Pen pen = new Pen(Theme.CardBorder, 1f))
            {
                g.DrawLine(pen, left, top + X(72), _card1.Right - pad, top + X(72));
            }

            DrawStat(g, left, top + X(82), "本次击杀", snapshot.Kills.ToString(CultureInfo.InvariantCulture));
            DrawStat(g, left + X(210), top + X(82), "战报击杀总数", snapshot.TotalKills.ToString(CultureInfo.InvariantCulture));
            DrawStat(g, left + X(420), top + X(82), "本次嘉奖", snapshot.Awards.ToString(CultureInfo.InvariantCulture));

            Theme.DrawText(g, "最近击杀", Theme.Label, Theme.Muted,
                new Rectangle(left, top + X(140), X(64), X(18)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            string lastKill = snapshot.LastKill != null ? snapshot.LastKill.Text : "暂无";
            Theme.DrawText(g, lastKill, Theme.Body, snapshot.LastKill != null ? Theme.Text : Theme.Faint,
                new Rectangle(left + X(70), top + X(138), X(330), X(20)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            Theme.DrawText(g, "最近嘉奖", Theme.Label, Theme.Muted,
                new Rectangle(left + X(410), top + X(140), X(64), X(18)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            string lastAward = snapshot.LastAward != null ? snapshot.LastAward.Text : "暂无";
            Theme.DrawText(g, lastAward, Theme.Body, snapshot.LastAward != null ? Theme.Text : Theme.Faint,
                new Rectangle(left + X(480), top + X(138), _card1.Width - pad * 2 - X(480), X(20)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private void DrawStat(Graphics g, int x, int y, string label, string value)
        {
            Theme.DrawText(g, label, Theme.Label, Theme.Muted,
                new Rectangle(x, y, X(180), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Theme.DrawText(g, value, Theme.Value, Theme.Text,
                new Rectangle(x, y + X(14), X(180), X(26)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
        }

        private void DrawSettings(Graphics g)
        {
            int pad = X(20);
            int left = _card2.Left + pad;
            int top = _card2.Top;

            Theme.DrawText(g, "我的游戏昵称", Theme.Label, Theme.Muted,
                new Rectangle(left, top + X(14), X(300), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            DrawFieldBox(g, _nameField, _nameBox.Focused);

            if (_nameBox.Text.Trim().Length == 0)
            {
                Theme.DrawText(g, "填写后才会识别「自己的击杀」", Theme.Small, Theme.Warn,
                    new Rectangle(_nameField.Right + X(14), _nameField.Top, X(320), _nameField.Height),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            }

            string listLabel;
            if (_paths.Count == 0)
            {
                listLabel = "音效列表（内置音效 · " + KillSound.BundledCount + " 段）";
            }
            else
            {
                listLabel = "音效列表 · 已添加 " + _paths.Count.ToString(CultureInfo.InvariantCulture) + " 段";
            }
            Theme.DrawText(g, listLabel, Theme.Label, Theme.Muted,
                new Rectangle(left, top + X(78), X(320), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            DrawFieldBox(g, _listField, _list.Focused);

            Theme.DrawText(g, "选中音效", Theme.Label, Theme.Muted,
                new Rectangle(left, top + X(164), X(96), X(16)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Theme.DrawText(g, _itemVolume.Enabled ? _itemVolume.Value + "%" : "—", Theme.BodyStrong,
                _itemVolume.Enabled ? Theme.Text : Theme.Faint,
                new Rectangle(left + X(312), top + X(158), X(70), X(28)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            Theme.DrawText(g, "总音量", Theme.Label, Theme.Muted,
                new Rectangle(left + X(220), top + X(197), X(60), X(18)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, _volume.Value + "%", Theme.BodyStrong, Theme.Text,
                new Rectangle(left + X(472), top + X(191), X(70), X(28)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        }

        private void DrawOverlayCard(Graphics g)
        {
            int pad = X(20);
            int left = _card3.Left + pad;
            int top = _card3.Top;

            Theme.DrawText(g, "击杀动画", Theme.BodyStrong, Theme.Text,
                new Rectangle(left, top + X(13), X(112), X(22)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            string hint = _settings.OverlayEnabled
                ? "《战地 5》风格：击杀卡片、命中标记、多杀播报叠加在游戏画面上（游戏请用「全屏窗口」或窗口模式）"
                : "把击杀提示以《战地 5》风格叠加在游戏画面上，先在右侧打开开关";
            Theme.DrawText(g, hint, Theme.Small, Theme.Faint,
                new Rectangle(left + X(120), top + X(16), X(520), X(18)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            bool on = _settings.OverlayEnabled;
            Color labelColor = on ? Theme.Muted : Theme.Faint;

            Theme.DrawText(g, "透明度", Theme.Small, labelColor,
                new Rectangle(left + X(196), top + X(55), X(54), X(24)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, _overlayOpacity.Value + "%", Theme.BodyStrong, on ? Theme.Text : Theme.Faint,
                new Rectangle(left + X(398), top + X(53), X(56), X(28)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            Theme.DrawText(g, "尺寸", Theme.Small, labelColor,
                new Rectangle(left + X(450), top + X(55), X(40), X(24)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, _overlayScale.Value + "%", Theme.BodyStrong, on ? Theme.Text : Theme.Faint,
                new Rectangle(left + X(640), top + X(53), X(56), X(28)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);

            Theme.DrawText(g, "在游戏画面上拖动 图标 / 卡片 / 播报，点「保存」写回位置", Theme.Small, Theme.Faint,
                new Rectangle(left + X(132), top + X(89), X(540), X(26)),
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void DrawFieldBox(Graphics g, Rectangle rect, bool focused)
        {
            RectangleF r = new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(r, 9f))
            using (SolidBrush fill = new SolidBrush(Theme.Field))
            using (Pen pen = new Pen(focused ? Theme.Accent : Theme.FieldBorder, focused ? 1.6f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }

        private void DrawFooter(Graphics g)
        {
            if (_message.Length > 0)
            {
                Theme.DrawText(g, _message, Theme.Small, _messageError ? Theme.Danger : Theme.Success,
                    new Rectangle(X(28), X(709), _restoreButton.Left - X(28) - X(16), X(20)),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            }
        }

        private static string EndpointText(string baseUrl)
        {
            try
            {
                Uri uri = new Uri(baseUrl);
                return uri.Host + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return baseUrl ?? string.Empty;
            }
        }
    }
}
