using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Click-through, per-pixel-alpha overlay that draws the kill feedback on
    /// top of the game window. It attaches to the War Thunder window when the
    /// game is running and parks itself off-screen otherwise, so the overlay
    /// never covers the desktop or steals focus.
    ///
    /// The same window doubles as the layout editor: while editing it stops
    /// being click-through and lets the user drag the aircraft icon, the kill
    /// card and the multi-kill call-out independently.
    /// </summary>
    internal sealed class KillOverlayWindow : Form
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private const double CardLife = 4.0;
        private const double KillStreakWindow = 6.0;
        private const double PreviewSeconds = 7.0;
        private const double IconLifeSeconds = 10.0;
        private const double IconFadeSeconds = 0.5;
        private const double IconRemoveSeconds = IconLifeSeconds + IconFadeSeconds;
        private const int WM_FRAME = 0x8001;
        private const double FrameIntervalMs = 1000.0 / 120.0;

        private const int DragNone = 0;
        private const int DragCard = 1;
        private const int DragIcon = 2;
        private const int DragCallout = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int Width;
            public int Height;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage,
            out IntPtr bits, IntPtr section, uint offset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc, ref POINT dst, ref SIZE size,
            IntPtr srcDc, ref POINT src, int colorKey, ref BLENDFUNCTION blend, int flags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        private sealed class Card
        {
            public OverlayCardData Data;
            public double Born;
            public float SlotY;
            public int Slot;
            public Bitmap Cache;
            public float CacheScale;
            public float CacheAlpha;
        }

        private sealed class Callout
        {
            public string Text;
            public double Born;
            public Bitmap Cache;
            public float CacheScale;
            public float CacheAlpha;
        }


        private sealed class KillIcon
        {
            public bool Aircraft;
            public double Born;
            public float X;
            public float TargetX;
            public bool Positioned;
        }

        private sealed class PendingAction
        {
            public double At;
            public Action Action;
        }

        private readonly AppSettings _settings;
        private readonly OverlayPainter _painter;
        private readonly Stopwatch _clock;
        private readonly Timer _locateTimer;
        private readonly Timer _expiryTimer;
        private System.Threading.Thread _pacer;
        private IntPtr _hwnd;
        private volatile bool _pacerRun;
        private volatile bool _pacerActive;
        private int _framePending;
        private int _framesRendered;
        private readonly List<Card> _cards = new List<Card>();
        private readonly List<Callout> _callouts = new List<Callout>();
        private readonly List<KillIcon> _icons = new List<KillIcon>();
        private readonly List<PendingAction> _pending = new List<PendingAction>();
        private readonly bool _ignoreForeground;
        private StreamWindowBase _stream;

        private IntPtr _gameHwnd;
        private bool _disposed;
        private bool _placed;
        private Rectangle _placedRect;
        private Point _anchorPhysical;
        private int _anchorHeight;
        private Rectangle _screenRect;
        private int _originX;
        private int _originY;
        private IntPtr _loggedGameHwnd;
        private IntPtr _screenDc;
        private IntPtr _memoryDc;
        private IntPtr _dib;
        private IntPtr _oldBitmap;
        private Bitmap _surface;
        private Graphics _graphics;
        private int _surfaceWidth;
        private int _surfaceHeight;
        private RectangleF _dirty;
        private double _lastFrameAt;
        private double _deathFlashAt = -1.0;
        private double _lastKillAt = -1.0;
        private double _previewUntil = -1.0;
        private double _nextScanAt;
        private double _lastLocateCheck;
        private int _streak;
        private bool _hadContent;
        private bool _iconLayoutDirty;

        private bool _editing;
        private int _dragTarget = DragNone;
        private PointF _dragStart;
        private int _dragBaseX;
        private int _dragBaseY;
        private int _editCardX;
        private int _editCardY;
        private int _editIconX;
        private int _editIconY;
        private int _editCalloutX;
        private int _editCalloutY;
        private RectangleF _editCardRect;
        private RectangleF _editIconRect;
        private RectangleF _editCalloutRect;
        private RectangleF _editSaveRect;
        private RectangleF _editCancelRect;
        private double _lastDragRender;

        public event Action LayoutSaved;

        public KillOverlayWindow(AppSettings settings)
        {
            _settings = settings.Copy();
            _painter = new OverlayPainter();
            _clock = Stopwatch.StartNew();
            _screenRect = Screen.PrimaryScreen.Bounds;
            _anchorPhysical = new Point(_screenRect.X + _screenRect.Width / 2, _screenRect.Y + _screenRect.Height / 2);
            _anchorHeight = _screenRect.Height;
            _ignoreForeground = string.Equals(Environment.GetEnvironmentVariable("WTK_OVERLAY_IGNORE_FOREGROUND"),
                "1", StringComparison.Ordinal);

            Text = "WtKillSounds Overlay";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.Black;
            DoubleBuffered = false;
            Location = new Point(-32000, -32000);
            ClientSize = new Size(2, 2);


            _locateTimer = new Timer();
            _locateTimer.Interval = 400;
            _locateTimer.Tick += delegate { Locate(); };

            _expiryTimer = new Timer();
            _expiryTimer.Interval = 1000;
            _expiryTimer.Tick += delegate { OnIconExpiryWake(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // The window surface is updated through UpdateLayeredWindow.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                SetWindowPos(Handle, HWND_TOPMOST, -32000, -32000, 2, 2, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
            catch { }
        }

        private double Now
        {
            get { return _clock.Elapsed.TotalSeconds; }
        }

        public bool IsEditing
        {
            get { return _editing; }
        }

        public int CardOffsetX { get { return _settings.OverlayCardDx; } }
        public int CardOffsetY { get { return _settings.OverlayCardDy; } }
        public int IconOffsetX { get { return _settings.OverlayIconDx; } }
        public int IconOffsetY { get { return _settings.OverlayIconDy; } }
        public int CalloutOffsetX { get { return _settings.OverlayCalloutDx; } }
        public int CalloutOffsetY { get { return _settings.OverlayCalloutDy; } }

        public void Start()
        {
            try
            {
                Show();
            }
            catch (Exception ex)
            {
                Log.Write("overlay: show failed: " + ex.Message);
            }
            _locateTimer.Start();
            StartPacer();
            Locate();
        }

        /// <summary>
        /// 120 Hz frame pacer: a small worker thread posts coalesced WM_FRAME
        /// messages so the animation is not limited by the 15.6 ms WinForms
        /// timer resolution. Rendering itself stays on the UI thread.
        /// </summary>
        private void StartPacer()
        {
            if (_pacer != null) return;
            _hwnd = Handle;
            try { timeBeginPeriod(1); }
            catch { }
            _pacerRun = true;
            _pacer = new System.Threading.Thread(PacerLoop);
            _pacer.IsBackground = true;
            _pacer.Name = "WtKillOverlayPacer";
            _pacer.Start();
        }

        private void PacerLoop()
        {
            Stopwatch clock = Stopwatch.StartNew();
            double next = 0.0;
            while (_pacerRun)
            {
                if (!_pacerActive)
                {
                    System.Threading.Thread.Sleep(5);
                    next = clock.Elapsed.TotalMilliseconds;
                    continue;
                }

                double now = clock.Elapsed.TotalMilliseconds;
                if (now + 0.5 < next)
                {
                    int sleep = (int)Math.Max(1.0, next - now - 0.5);
                    System.Threading.Thread.Sleep(sleep);
                    continue;
                }

                next += FrameIntervalMs;
                if (next < now) next = now + FrameIntervalMs;

                // At most one frame may be queued: if the UI thread is busy the
                // pacer simply coalesces instead of flooding the message queue.
                if (System.Threading.Interlocked.Exchange(ref _framePending, 1) == 0)
                {
                    if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, WM_FRAME, IntPtr.Zero, IntPtr.Zero);
                    else System.Threading.Interlocked.Exchange(ref _framePending, 0);
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_FRAME)
            {
                System.Threading.Interlocked.Exchange(ref _framePending, 0);
                OnFrame();
                return;
            }
            base.WndProc(ref m);
        }

        private void PauseFrames()
        {
            _pacerActive = false;
        }

        private void ResumeFrames()
        {
            if (_disposed || _editing) return;
            if (_pacerActive) return;
            if (_hwnd == IntPtr.Zero) _hwnd = Handle;
            _lastFrameAt = Now;
            _pacerActive = true;
        }

        public string DebugState()
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            text.Append("cards=").Append(_cards.Count);
            for (int i = 0; i < _cards.Count; i++)
            {
                text.Append("|").Append(_cards[i].Data.Title).Append("@").Append(_cards[i].SlotY.ToString("0"))
                    .Append("#").Append(_cards[i].Slot).Append(_cards[i].Cache != null ? "+cache" : "");
            }
            text.Append(" icons=").Append(_icons.Count);
            return text.ToString();
        }

        public int FramesRendered
        {
            get { return _framesRendered; }
        }

        public void ApplySettings(AppSettings settings)
        {
            _settings.OverlayEnabled = settings.OverlayEnabled;
            _settings.OverlayOpacity = settings.OverlayOpacity;
            _settings.OverlayScale = settings.OverlayScale;
            _settings.OverlayCardDx = settings.OverlayCardDx;
            _settings.OverlayCardDy = settings.OverlayCardDy;
            _settings.OverlayIconDx = settings.OverlayIconDx;
            _settings.OverlayIconDy = settings.OverlayIconDy;
            _settings.OverlayCalloutDx = settings.OverlayCalloutDx;
            _settings.OverlayCalloutDy = settings.OverlayCalloutDy;

            if (_editing) return;
            if (!_settings.OverlayEnabled)
            {
                ClearContent();
                Park();
            }
            else
            {
                Locate();
                if (_placed) Render(Now);
            }
        }

        public void ShowPreview()
        {
            if (!_settings.OverlayEnabled || _editing) return;
            ClearContent();
            _previewUntil = Now + PreviewSeconds;
            Locate();

            OverlayCardData first = new OverlayCardData();
            first.Tag = "KILL";
            first.Title = "Taras";
            first.Subtitle = "F-15EX";
            first.RightLabel = "F-4E Phantom II";
            first.Points = "+100";
            AddKillCard(first);
            AddKillIcon(true);

            OverlayCardData second = new OverlayCardData();
            second.Tag = "KILL";
            second.Title = "Inna";
            second.Subtitle = "Pz.IV G";
            second.RightLabel = "M4A2";
            second.Points = "+100";
            _pending.Add(new PendingAction
            {
                At = Now + 0.55,
                Action = delegate
                {
                    AddKillCard(second);
                    AddKillIcon(false);
                    AddCallout("DOUBLE KILL");
                }
            });
            EnsureFrameLoop();
        }

        public void ShowKill(KillInfo kill, bool special)
        {
            if (!_settings.OverlayEnabled || _editing || kill == null) return;

            double now = Now;
            OverlayCardData data = new OverlayCardData();
            data.Tag = "KILL";
            data.Title = kill.Victim;
            data.Subtitle = VictimVehicleLabel(kill);
            data.RightLabel = (kill.AttackerVehicle ?? string.Empty).Trim();
            data.Special = special || kill.Kind != KillVictim.Player;
            data.Points = "+" + PointsFor(kill.Kind).ToString(CultureInfo.InvariantCulture);

            AddKillCard(data);
            if (kill.Aircraft) AddKillIcon(true);
            else if (kill.Kind == KillVictim.Player || kill.Kind == KillVictim.AiGround) AddKillIcon(false);
            Locate();

            if (_lastKillAt >= 0.0 && now - _lastKillAt <= KillStreakWindow) _streak++;
            else _streak = 1;
            _lastKillAt = now;
            if (_streak >= 2) AddCallout(CalloutText(_streak));
            EnsureFrameLoop();
        }

        public void ShowDeath(KillInfo kill)
        {
            if (!_settings.OverlayEnabled || _editing || kill == null) return;

            OverlayCardData data = new OverlayCardData();
            data.Tag = "KILLED";
            data.Title = kill.Attacker;
            data.Subtitle = (kill.AttackerVehicle ?? string.Empty).Trim();
            data.Death = true;
            ClearCards();
            ClearCallouts();
            _icons.Clear();
            _iconLayoutDirty = true;
            AddKillCard(data);
            _deathFlashAt = Now;
            _streak = 0;
            _lastKillAt = -1.0;
            Locate();
            EnsureFrameLoop();
        }

        public void BeginLayoutEdit()
        {
            if (_disposed || _editing) return;
            _editing = true;
            _editCardX = _settings.OverlayCardDx;
            _editCardY = _settings.OverlayCardDy;
            _editIconX = _settings.OverlayIconDx;
            _editIconY = _settings.OverlayIconDy;
            _editCalloutX = _settings.OverlayCalloutDx;
            _editCalloutY = _settings.OverlayCalloutDy;
            _dragTarget = DragNone;

            ClearContent();
            _previewUntil = Now + 3600.0;
            ApplyEditStyle(true);
            Locate();
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            Render(Now);
            PauseFrames();
            Log.Write("overlay: layout editor opened");
        }

        public void EndLayoutEdit(bool save)
        {
            if (!_editing) return;
            _editing = false;
            _dragTarget = DragNone;
            Capture = false;

            if (save)
            {
                _settings.OverlayCardDx = _editCardX;
                _settings.OverlayCardDy = _editCardY;
                _settings.OverlayIconDx = _editIconX;
                _settings.OverlayIconDy = _editIconY;
                _settings.OverlayCalloutDx = _editCalloutX;
                _settings.OverlayCalloutDy = _editCalloutY;
            }

            ApplyEditStyle(false);
            ClearContent();
            _previewUntil = -1.0;
            Locate();
            Log.Write("overlay: layout editor closed, saved=" + save);

            if (save && LayoutSaved != null)
            {
                try { LayoutSaved(); }
                catch (Exception ex) { Log.Write("overlay: layout save handler failed: " + ex.Message); }
            }
        }

        private void ApplyEditStyle(bool editing)
        {
            if (Handle == IntPtr.Zero) return;
            int style = GetWindowLong(Handle, GWL_EXSTYLE);
            if (editing) style &= ~WS_EX_TRANSPARENT;
            else style |= WS_EX_TRANSPARENT;
            SetWindowLong(Handle, GWL_EXSTYLE, style);
        }

        private static int PointsFor(KillVictim kind)
        {
            if (kind == KillVictim.Missile) return 150;
            if (kind == KillVictim.AiGround) return 50;
            return 100;
        }

        private static string VictimVehicleLabel(KillInfo kill)
        {
            string vehicle = (kill.VictimVehicle ?? string.Empty).Trim();
            if (vehicle.Length > 0) return vehicle;
            if (kill.Kind == KillVictim.Missile)
            {
                string text = kill.Victim ?? string.Empty;
                string[] parts = text.Split('/');
                if (parts.Length >= 2) return parts[1].Replace('_', ' ');
            }
            if (kill.Kind == KillVictim.AiGround) return "Ground target";
            return string.Empty;
        }

        private static string CalloutText(int streak)
        {
            if (streak == 2) return "DOUBLE KILL";
            if (streak == 3) return "TRIPLE KILL";
            if (streak == 4) return "MULTI KILL";
            if (streak == 5) return "MEGA KILL";
            if (streak == 6) return "ULTRA KILL";
            return "RAMPAGE";
        }

        private static void DisposeCard(Card card)
        {
            if (card == null) return;
            if (card.Cache != null)
            {
                card.Cache.Dispose();
                card.Cache = null;
            }
        }

        private void ClearCards()
        {
            for (int i = 0; i < _cards.Count; i++) DisposeCard(_cards[i]);
            _cards.Clear();
        }

        private static void DisposeCallout(Callout callout)
        {
            if (callout == null) return;
            if (callout.Cache != null)
            {
                callout.Cache.Dispose();
                callout.Cache = null;
            }
        }

        private void ClearCallouts()
        {
            for (int i = 0; i < _callouts.Count; i++) DisposeCallout(_callouts[i]);
            _callouts.Clear();
        }

        private Bitmap BuildCalloutCache(Callout callout, SizeF box, float scale, float alpha)
        {
            const float margin = 12f;
            int pixelWidth = Math.Max(1, (int)Math.Ceiling((box.Width + margin * 2f) * scale));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling((box.Height + margin * 2f) * scale));
            Bitmap bitmap = new Bitmap(pixelWidth, pixelHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.ScaleTransform(scale, scale);
                _painter.DrawCallout(g, callout.Text, margin + box.Width / 2f, margin + box.Height / 2f, 0.5, alpha);
            }
            callout.CacheScale = scale;
            callout.CacheAlpha = alpha;
            return bitmap;
        }

        private Bitmap BuildCardCache(Card card, float width, float scale, float alpha)
        {
            const float margin = 10f;
            int pixelWidth = Math.Max(1, (int)Math.Ceiling((width + margin * 2f) * scale));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling((_painter.CardHeight + margin * 2f) * scale));
            Bitmap bitmap = new Bitmap(pixelWidth, pixelHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.ScaleTransform(scale, scale);
                _painter.DrawCard(g, card.Data, margin, margin, width, 0.9, alpha);
            }
            card.CacheScale = scale;
            card.CacheAlpha = alpha;
            return bitmap;
        }

        private void AddKillCard(OverlayCardData data)
        {
            Card card = new Card();
            card.Data = data;
            card.Born = Now;
            card.Slot = 0;
            card.SlotY = -_painter.CardStep * 0.5f;
            _cards.Insert(0, card);
            while (_cards.Count > 3)
            {
                DisposeCard(_cards[_cards.Count - 1]);
                _cards.RemoveAt(_cards.Count - 1);
            }
            for (int i = 0; i < _cards.Count; i++) _cards[i].Slot = i;
        }

        private void AddCallout(string text)
        {
            Callout callout = new Callout();
            callout.Text = text;
            callout.Born = Now;
            _callouts.Add(callout);
            while (_callouts.Count > 2) _callouts.RemoveAt(0);
        }

        private void AddKillIcon(bool aircraft)
        {
            KillIcon icon = new KillIcon();
            icon.Aircraft = aircraft;
            icon.Born = Now;
            icon.Positioned = false;
            _icons.Add(icon);
            while (_icons.Count > 10) _icons.RemoveAt(0);
            _iconLayoutDirty = true;
            ScheduleIconExpiry();
        }

        /// <summary>
        /// Wakes the frame loop when the oldest icon starts fading so the fade
        /// and the left-shift of the remaining icons are animated.
        /// </summary>
        private void ScheduleIconExpiry()
        {
            _expiryTimer.Stop();
            if (_disposed || _editing || _icons.Count == 0) return;

            double now = Now;
            double soonest = double.MaxValue;
            for (int i = 0; i < _icons.Count; i++)
            {
                double age = now - _icons[i].Born;
                if (age >= IconLifeSeconds) continue;
                double remain = IconLifeSeconds - age;
                if (remain < soonest) soonest = remain;
            }
            if (soonest == double.MaxValue) return;

            int ms = (int)Math.Ceiling(soonest * 1000.0);
            if (ms < 40) ms = 40;
            _expiryTimer.Interval = ms;
            _expiryTimer.Start();
        }

        private void OnIconExpiryWake()
        {
            if (_disposed) return;
            _iconLayoutDirty = true;
            ScheduleIconExpiry();
            EnsureFrameLoop();
            if (_placed) Render(Now);
        }

        /// <summary>
        /// Clears the kill strip and any transient card, e.g. when a battle
        /// starts or ends, so icons never leak between matches.
        /// </summary>
        public void ResetSession()
        {
            if (_editing) return;
            ClearCards();
            ClearCallouts();
            _pending.Clear();
            _icons.Clear();
            _deathFlashAt = -1.0;
            _lastKillAt = -1.0;
            _streak = 0;
            _iconLayoutDirty = true;
            _expiryTimer.Stop();
            PauseFrames();
            if (_placed) Render(Now);
            _hadContent = false;
        }

        private void ClearContent()
        {
            ClearCards();
            ClearCallouts();
            _icons.Clear();
            _pending.Clear();
            _deathFlashAt = -1.0;
            _lastKillAt = -1.0;
            _streak = 0;
            _previewUntil = -1.0;
            _iconLayoutDirty = true;
            _hadContent = false;
            _expiryTimer.Stop();
        }

        private void EnsureFrameLoop()
        {
            ResumeFrames();
        }

        private void OnFrame()
        {
            if (_disposed) return;
            double now = Now;
            double delta = Math.Max(0.0, now - _lastFrameAt);
            _lastFrameAt = now;
            _framesRendered++;

            // WM_TIMER is starved while the 120 Hz frame messages are flowing,
            // so the foreground tracking has to run from the frame loop too.
            if (now - _lastLocateCheck >= 0.5)
            {
                _lastLocateCheck = now;
                Locate();
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (now < _pending[i].At) continue;
                Action action = _pending[i].Action;
                _pending.RemoveAt(i);
                try { action(); }
                catch (Exception ex) { Log.Write("overlay: preview step failed: " + ex.Message); }
            }

            for (int i = _cards.Count - 1; i >= 0; i--)
            {
                if (now - _cards[i].Born > CardLife)
                {
                    DisposeCard(_cards[i]);
                    _cards.RemoveAt(i);
                }
            }
            for (int i = _callouts.Count - 1; i >= 0; i--)
            {
                if (now - _callouts[i].Born > 1.7)
                {
                    DisposeCallout(_callouts[i]);
                    _callouts.RemoveAt(i);
                }
            }
            if (_deathFlashAt >= 0.0 && now - _deathFlashAt > 1.0) _deathFlashAt = -1.0;

            for (int i = _icons.Count - 1; i >= 0; i--)
            {
                if (now - _icons[i].Born < IconRemoveSeconds) continue;
                _icons.RemoveAt(i);
                _iconLayoutDirty = true;
            }
            if (_icons.Count == 0) _expiryTimer.Stop();
            else ScheduleIconExpiry();

            for (int i = 0; i < _cards.Count; i++)
            {
                float target = _cards[i].Slot * _painter.CardStep;
                float factor = (float)(1.0 - Math.Exp(-delta * 16.0));
                _cards[i].SlotY += (target - _cards[i].SlotY) * factor;
            }

            if (!_placed || !HasContent(now))
            {
                if (!HasContent(now))
                {
                    if (_placed && _hadContent) Render(now);
                    _hadContent = false;
                    PauseFrames();
                }
                return;
            }
            _hadContent = true;
            Render(now);
        }

        private bool HasContent(double now)
        {
            if (_iconLayoutDirty) return true;
            for (int i = 0; i < _icons.Count; i++)
            {
                KillIcon icon = _icons[i];
                double age = now - icon.Born;
                if (age < 0.55) return true;
                if (age >= IconLifeSeconds && age < IconRemoveSeconds) return true;
                if (icon.Positioned && Math.Abs(icon.X - icon.TargetX) > 0.4f) return true;
            }
            return _cards.Count > 0 || _callouts.Count > 0 ||
                   _pending.Count > 0 || _deathFlashAt >= 0.0;
        }

        private void Locate()
        {
            if (_disposed) return;

            bool forced = Now < _previewUntil || _editing;
            IntPtr game = FindGameWindow();

            Rectangle gameRect = Rectangle.Empty;
            if (game != IntPtr.Zero && IsWindowVisible(game) && !IsIconic(game))
            {
                RECT client;
                if (GetClientRect(game, out client))
                {
                    int width = client.Right - client.Left;
                    int height = client.Bottom - client.Top;
                    if (width >= 160 && height >= 120)
                    {
                        POINT origin = new POINT();
                        if (ClientToScreen(game, ref origin))
                            gameRect = new Rectangle(origin.X, origin.Y, width, height);
                    }
                }
            }

            Rectangle primary = Screen.PrimaryScreen.Bounds;
            if (gameRect != Rectangle.Empty)
            {
                _anchorPhysical = new Point(gameRect.X + gameRect.Width / 2, gameRect.Y + gameRect.Height / 2);
                _anchorHeight = gameRect.Height;
            }
            else
            {
                _anchorPhysical = new Point(primary.X + primary.Width / 2, primary.Y + primary.Height / 2);
                _anchorHeight = primary.Height;
            }

            Rectangle screen = gameRect != Rectangle.Empty
                ? Screen.FromRectangle(gameRect).Bounds
                : primary;
            _screenRect = screen;

            bool foreground = _ignoreForeground || (game != IntPtr.Zero && GetForegroundWindow() == game);
            if ((gameRect == Rectangle.Empty && !forced) || (!foreground && !forced))
            {
                Park();
                return;
            }

            if (game != IntPtr.Zero && game != _loggedGameHwnd)
            {
                _loggedGameHwnd = game;
                Log.Write("overlay: game window " + game.ToInt64().ToString(CultureInfo.InvariantCulture) +
                          (gameRect == Rectangle.Empty
                              ? " (no client rect yet)"
                              : " at " + gameRect.X + "," + gameRect.Y + " " + gameRect.Width + "x" + gameRect.Height));
            }

            // Normal animation only needs the screen stripe that contains the
            // elements; the whole screen is used while dragging or for the
            // full-screen death vignette.
            bool fullScreen = _editing || _deathFlashAt >= 0.0;
            Place(ComputeCanvas(CurrentScale(), screen, fullScreen));
        }

        private Rectangle ComputeCanvas(float scale, Rectangle screen, bool fullScreen)
        {
            if (fullScreen) return screen;

            float anchorX = (_anchorPhysical.X - screen.X) / scale;
            float anchorY = (_anchorPhysical.Y - screen.Y) / scale;
            float anchorHeight = _anchorHeight / scale;
            float baseY = anchorY - anchorHeight * 0.385f;

            float cardLeft = anchorX - 300f + _settings.OverlayCardDx;
            float cardTop = baseY + _settings.OverlayCardDy;
            RectangleF card = new RectangleF(cardLeft - 100f, cardTop - 60f, 1000f,
                _painter.CardStep * 3f + 100f);

            float rowLeft = anchorX - 300f + _settings.OverlayIconDx;
            float rowY = baseY - 52f + _settings.OverlayIconDy;
            float rowWidth = 10f * (90f + OverlayPainter.IconGapUnits) + 60f;
            RectangleF row = new RectangleF(rowLeft - 40f, rowY - 90f, rowWidth, 190f);

            float calloutX = anchorX + _settings.OverlayCalloutDx;
            RectangleF callout = new RectangleF(calloutX - 440f, baseY + 140f + _settings.OverlayCalloutDy,
                880f, 500f);

            RectangleF area = Union(card, row);
            area = Union(area, callout);
            area.Intersect(new RectangleF(0f, 0f, screen.Width / scale, screen.Height / scale));
            if (area.Width < 1f || area.Height < 1f) return screen;

            int x = screen.X + (int)Math.Floor(area.X * scale);
            int y = screen.Y + (int)Math.Floor(area.Y * scale);
            int width = (int)Math.Ceiling(area.Width * scale);
            int height = (int)Math.Ceiling(area.Height * scale);
            return Rectangle.Intersect(new Rectangle(x, y, width, height), screen);
        }

        private void Place(Rectangle rect)
        {
            if (Handle == IntPtr.Zero) return;
            bool resized = _surfaceWidth != rect.Width || _surfaceHeight != rect.Height;
            if (_placed && _placedRect == rect && !resized)
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                return;
            }

            // Design (0,0) is the top-left corner of the game screen; the
            // surface may be only a sub-rectangle of it.
            _originX = _screenRect.X - rect.X;
            _originY = _screenRect.Y - rect.Y;

            EnsureSurface(rect.Width, rect.Height);
            if (resized) _dirty = RectangleF.Empty;
            SetWindowPos(Handle, HWND_TOPMOST, rect.X, rect.Y, rect.Width, rect.Height,
                SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            _placedRect = rect;
            _placed = true;
            Render(Now);
            EnsureFrameLoop();
        }

        public void AttachStream(StreamWindowBase stream)
        {
            _stream = stream;
        }

        private void Park()
        {
            if (_stream != null) _stream.Clear();
            if (!_placed) return;
            _placed = false;
            PauseFrames();
            SetWindowPos(Handle, HWND_TOPMOST, -32000, -32000, Math.Max(2, _surfaceWidth), Math.Max(2, _surfaceHeight),
                SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        private IntPtr FindGameWindow()
        {
            if (_gameHwnd != IntPtr.Zero && IsWindow(_gameHwnd) && IsWindowVisible(_gameHwnd)) return _gameHwnd;
            _gameHwnd = IntPtr.Zero;

            // The locate timer runs four times a second; scanning the process
            // list every tick is pointless while the game is not running.
            if (Now < _nextScanAt) return IntPtr.Zero;
            _nextScanAt = Now + 1.5;

            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName("aces");
                for (int i = 0; i < processes.Length; i++)
                {
                    IntPtr handle = processes[i].MainWindowHandle;
                    if (handle == IntPtr.Zero) continue;
                    if (!IsWindowVisible(handle)) continue;
                    _gameHwnd = handle;
                    Log.Write("overlay: found War Thunder window " + handle.ToInt64().ToString(CultureInfo.InvariantCulture));
                    break;
                }
            }
            catch (Exception ex)
            {
                Log.Write("overlay: window lookup failed: " + ex.Message);
            }
            finally
            {
                if (processes != null)
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        try { processes[i].Dispose(); }
                        catch { }
                    }
                }
            }
            return _gameHwnd;
        }

        private void EnsureSurface(int width, int height)
        {
            if (width <= 0 || height <= 0) return;
            if (_surfaceWidth == width && _surfaceHeight == height && _surface != null) return;

            DisposeSurface();

            _surfaceWidth = width;
            _surfaceHeight = height;
            _screenDc = GetDC(IntPtr.Zero);
            _memoryDc = CreateCompatibleDC(_screenDc);

            BITMAPINFOHEADER header = new BITMAPINFOHEADER();
            header.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            header.biWidth = width;
            header.biHeight = -height;
            header.biPlanes = 1;
            header.biBitCount = 32;
            header.biCompression = 0;

            IntPtr bits;
            _dib = CreateDIBSection(_memoryDc, ref header, 0, out bits, IntPtr.Zero, 0);
            if (_dib == IntPtr.Zero)
            {
                Log.Write("overlay: CreateDIBSection failed (" + width + "x" + height + ")");
                return;
            }
            _oldBitmap = SelectObject(_memoryDc, _dib);
            _surface = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
            _graphics = Graphics.FromImage(_surface);
            _graphics.SmoothingMode = SmoothingMode.AntiAlias;
            _graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            _graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _graphics.CompositingQuality = CompositingQuality.HighQuality;
            _graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            _graphics.CompositingMode = CompositingMode.SourceOver;
            _dirty = new RectangleF(0f, 0f, width, height);
        }

        private void DisposeSurface()
        {
            if (_graphics != null)
            {
                _graphics.Dispose();
                _graphics = null;
            }
            if (_surface != null)
            {
                _surface.Dispose();
                _surface = null;
            }
            if (_memoryDc != IntPtr.Zero)
            {
                if (_oldBitmap != IntPtr.Zero) SelectObject(_memoryDc, _oldBitmap);
                if (_dib != IntPtr.Zero) DeleteObject(_dib);
                DeleteDC(_memoryDc);
            }
            else if (_dib != IntPtr.Zero)
            {
                DeleteObject(_dib);
            }
            _dib = IntPtr.Zero;
            _oldBitmap = IntPtr.Zero;
            _memoryDc = IntPtr.Zero;
            if (_screenDc != IntPtr.Zero)
            {
                ReleaseDC(IntPtr.Zero, _screenDc);
                _screenDc = IntPtr.Zero;
            }
            _surfaceWidth = 0;
            _surfaceHeight = 0;
        }

        private float CurrentScale()
        {
            float scale = OverlayPainter.ScaleFor(_screenRect.Size, _settings.OverlayScale);
            if (scale <= 0.01f) scale = 1f;
            return scale;
        }

        private RectangleF SurfaceDirty(float scale)
        {
            return new RectangleF(-_originX / scale, -_originY / scale,
                Math.Max(1f, _surfaceWidth / scale), Math.Max(1f, _surfaceHeight / scale));
        }

        private void Render(double now)
        {
            if (!_placed || _graphics == null || _surface == null) return;

            Graphics g = _graphics;
            g.ResetTransform();

            float scale = CurrentScale();
            Rectangle primary = _screenRect;
            float designWidth = primary.Width / scale;
            float designHeight = primary.Height / scale;
            float anchorX = (_anchorPhysical.X - primary.X) / scale;
            float anchorY = (_anchorPhysical.Y - primary.Y) / scale;
            float anchorHeight = _anchorHeight / scale;
            float baseY = anchorY - anchorHeight * 0.385f;
            if (baseY < 8f) baseY = 8f;
            if (baseY > designHeight * 0.8f) baseY = designHeight * 0.8f;

            using (Matrix transform = new Matrix())
            {
                transform.Scale(scale, scale);
                transform.Translate(_originX, _originY, MatrixOrder.Append);
                g.Transform = transform;
            }

            // The dirty rect lives in design units, so the transform has to be
            // active for the clear to line up with what was drawn last frame.
            g.CompositingMode = CompositingMode.SourceCopy;
            if (!_dirty.IsEmpty)
            {
                // A small inflation avoids a one-pixel anti-aliased seam that
                // would otherwise survive the clear and leave a faint ghost.
                RectangleF clearRect = _dirty;
                clearRect.Inflate(2f, 2f);
                using (SolidBrush clear = new SolidBrush(Color.Transparent))
                {
                    g.FillRectangle(clear, clearRect);
                }
            }
            g.CompositingMode = CompositingMode.SourceOver;

            if (_editing)
            {
                RenderEditor(g, designWidth, designHeight, anchorX, baseY);
                Upload();
                _dirty = SurfaceDirty(scale);
                return;
            }

            float alpha = _settings.OverlayOpacity / 100f;
            RectangleF dirty = RectangleF.Empty;

            if (_deathFlashAt >= 0.0)
            {
                _painter.DrawDeathVignette(g, new SizeF(designWidth, designHeight), now - _deathFlashAt, alpha);
                dirty = new RectangleF(0f, 0f, designWidth, designHeight);
            }

            float cardLeft = anchorX - 300f + _settings.OverlayCardDx;
            float cardTop = baseY + _settings.OverlayCardDy;
            for (int i = _cards.Count - 1; i >= 0; i--)
            {
                Card card = _cards[i];
                double age = now - card.Born;
                if (age > CardLife) continue;
                float width = _painter.MeasureCard(g, card.Data);
                float top = cardTop + card.SlotY;

                float fadeIn = Math.Min(1f, (float)(age / 0.11));
                float exit = age > 3.30 ? Math.Min(1f, (float)((age - 3.30) / 0.55)) : 0f;
                bool steady = fadeIn >= 0.995f && exit <= 0.001f;
                if (steady)
                {
                    // The text-heavy card is rendered once into a small bitmap
                    // and then just blitted while it only slides around.
                    if (card.Cache == null || Math.Abs(card.CacheScale - scale) > 0.001f ||
                        Math.Abs(card.CacheAlpha - alpha) > 0.001f)
                    {
                        if (card.Cache != null) card.Cache.Dispose();
                        card.Cache = BuildCardCache(card, width, scale, alpha);
                    }
                    g.DrawImage(card.Cache, new RectangleF(cardLeft - 10f, top - 10f,
                        width + 20f, _painter.CardHeight + 20f));
                }
                else
                {
                    _painter.DrawCard(g, card.Data, cardLeft, top, width, age, alpha);
                }
                dirty = Union(dirty, new RectangleF(cardLeft - 80f, top - 24f, width + 160f, _painter.CardHeight + 60f));
            }

            if (_icons.Count > 0)
            {
                float rowLeft = anchorX - 300f + _settings.OverlayIconDx;
                float rowY = baseY - 52f + _settings.OverlayIconDy;
                float pointer = rowLeft;
                RectangleF rowDirty = RectangleF.Empty;
                for (int i = 0; i < _icons.Count; i++)
                {
                    KillIcon icon = _icons[i];
                    float width = _painter.KillIconWidth(icon.Aircraft, OverlayPainter.IconHeightUnits);
                    float target = pointer + width / 2f;
                    if (!icon.Positioned)
                    {
                        icon.Positioned = true;
                        icon.X = target + 30f;
                    }
                    icon.TargetX = target;
                    icon.X += (target - icon.X) * 0.25f;
                    double age = now - icon.Born;
                    float fade = 1f;
                    if (age >= IconLifeSeconds)
                    {
                        fade = (float)Math.Max(0.0, 1.0 - (age - IconLifeSeconds) / IconFadeSeconds);
                    }
                    _painter.DrawKillIcon(g, icon.Aircraft, icon.X, rowY, OverlayPainter.IconHeightUnits,
                        age, alpha * fade);

                    // Cover the icon's *current* position: it is still sliding
                    // left after the previous icon expired, and the settled row
                    // rectangle may not include where it was drawn this frame.
                    float drawnWidth = width * 1.18f + 24f;
                    float drawnHeight = OverlayPainter.IconHeightUnits * 1.18f + 28f;
                    rowDirty = Union(rowDirty, new RectangleF(icon.X - drawnWidth / 2f,
                        rowY - drawnHeight / 2f, drawnWidth, drawnHeight));
                    pointer += width + OverlayPainter.IconGapUnits;
                }
                _iconLayoutDirty = false;
                rowDirty = Union(rowDirty, new RectangleF(rowLeft - 24f,
                    rowY - OverlayPainter.IconHeightUnits / 2f - 24f,
                    Math.Max(60f, pointer - rowLeft) + 48f, OverlayPainter.IconHeightUnits + 48f));
                dirty = Union(dirty, rowDirty);
            }
            else
            {
                _iconLayoutDirty = false;
            }

            for (int i = 0; i < _callouts.Count; i++)
            {
                Callout callout = _callouts[i];
                double age = now - callout.Born;
                float centerX = anchorX + _settings.OverlayCalloutDx;
                float stackBottom = cardTop + Math.Max(1, _cards.Count) * _painter.CardStep;
                float defaultCalloutY = baseY + 250f;
                // Until the user drags the call-out, keep it below the card
                // stack so a triple kill cannot overlap the newest card.
                if (_settings.OverlayCalloutDy == 0 && stackBottom + 46f > defaultCalloutY)
                    defaultCalloutY = stackBottom + 46f;
                float centerY = defaultCalloutY + _settings.OverlayCalloutDy;
                SizeF box = _painter.MeasureCallout(g, callout.Text);
                bool steady = age >= 0.25 && age <= 1.05;
                if (steady)
                {
                    if (callout.Cache == null || Math.Abs(callout.CacheScale - scale) > 0.001f ||
                        Math.Abs(callout.CacheAlpha - alpha) > 0.001f)
                    {
                        if (callout.Cache != null) callout.Cache.Dispose();
                        callout.Cache = BuildCalloutCache(callout, box, scale, alpha);
                    }
                    const float cacheMargin = 12f;
                    g.DrawImage(callout.Cache, new RectangleF(
                        centerX - box.Width / 2f - cacheMargin,
                        centerY - box.Height / 2f - cacheMargin,
                        box.Width + cacheMargin * 2f, box.Height + cacheMargin * 2f));
                }
                else
                {
                    _painter.DrawCallout(g, callout.Text, centerX, centerY, age, alpha);
                }
                // The call-out pops in at 1.42x, so the dirty rect has to be
                // larger than the measured (settled) size.
                dirty = Union(dirty, new RectangleF(centerX - box.Width * 0.75f - 40f,
                    centerY - box.Height * 0.8f - 40f,
                    box.Width * 1.5f + 80f, box.Height * 1.6f + 80f));
            }

            _dirty = dirty;
            Upload();
        }
        private void RenderEditor(Graphics g, float designWidth, float designHeight, float anchorX, float baseY)
        {
            OverlayCardData sample = new OverlayCardData();
            sample.Tag = "KILL";
            sample.Title = "Taras";
            sample.Subtitle = "F-15EX";
            sample.RightLabel = "F-4E Phantom II";
            sample.Points = "+100";

            float cardWidth = _painter.MeasureCard(g, sample);
            float cardLeft = anchorX - 300f + _editCardX;
            float cardTop = baseY + _editCardY;
            _painter.DrawCard(g, sample, cardLeft, cardTop, cardWidth, 0.9, 1f);

            bool[] samples = new bool[] { false, true, false };
            float rowLeft = anchorX - 300f + _editIconX;
            float rowY = baseY - 52f + _editIconY;
            float pointer = rowLeft;
            for (int i = 0; i < samples.Length; i++)
            {
                float width = _painter.KillIconWidth(samples[i], OverlayPainter.IconHeightUnits);
                _painter.DrawKillIcon(g, samples[i], pointer + width / 2f, rowY,
                    OverlayPainter.IconHeightUnits, 0.6, 1f);
                pointer += width + OverlayPainter.IconGapUnits;
            }

            SizeF calloutBox = _painter.MeasureCallout(g, "DOUBLE KILL");
            float calloutX = anchorX + _editCalloutX;
            float calloutY = baseY + 250f + _editCalloutY;
            _painter.DrawCallout(g, "DOUBLE KILL", calloutX, calloutY, 0.5, 1f);

            _editCardRect = Inflate(new RectangleF(cardLeft, cardTop, cardWidth, _painter.CardHeight), 10f);
            _editIconRect = Inflate(new RectangleF(rowLeft, rowY - OverlayPainter.IconHeightUnits / 2f,
                Math.Max(60f, pointer - rowLeft - OverlayPainter.IconGapUnits),
                OverlayPainter.IconHeightUnits), 10f);
            _editCalloutRect = Inflate(new RectangleF(calloutX - calloutBox.Width / 2f, calloutY - calloutBox.Height / 2f,
                calloutBox.Width, calloutBox.Height), 8f);

            _painter.DrawEditFrame(g, _editCardRect, "击杀卡片", true);
            _painter.DrawEditFrame(g, _editIconRect, "击杀图标");
            _painter.DrawEditFrame(g, _editCalloutRect, "多杀播报");

            _painter.DrawEditHint(g, designWidth / 2f, designHeight - 145f,
                "拖动 图标 / 卡片 / 播报 调整位置，游戏画面里实时预览");

            float buttonY = designHeight - 78f;
            _editSaveRect = new RectangleF(designWidth / 2f - 128f, buttonY, 120f, 40f);
            _editCancelRect = new RectangleF(designWidth / 2f + 8f, buttonY, 120f, 40f);
            _painter.DrawEditButton(g, _editSaveRect, "保存", true);
            _painter.DrawEditButton(g, _editCancelRect, "取消", false);
            _iconLayoutDirty = false;
        }

        private static RectangleF Inflate(RectangleF rect, float amount)
        {
            return new RectangleF(rect.X - amount, rect.Y - amount, rect.Width + amount * 2f, rect.Height + amount * 2f);
        }

        private void Upload()
        {
            POINT destination = new POINT();
            destination.X = _placedRect.X;
            destination.Y = _placedRect.Y;
            SIZE size = new SIZE();
            size.Width = _surfaceWidth;
            size.Height = _surfaceHeight;
            POINT source = new POINT();
            BLENDFUNCTION blend = new BLENDFUNCTION();
            blend.BlendOp = AC_SRC_OVER;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = AC_SRC_ALPHA;
            bool ok = UpdateLayeredWindow(Handle, _screenDc, ref destination, ref size, _memoryDc, ref source, 0, ref blend, ULW_ALPHA);
            if (!ok)
            {
                Log.Write("overlay: UpdateLayeredWindow failed");
                PauseFrames();
            }
            else if (_stream != null && _stream.Visible && !_editing && _surface != null)
            {
                try { _stream.OfferFrame(_surface, _surfaceWidth, _surfaceHeight, _placedRect); }
                catch (Exception ex) { Log.Write("stream window frame failed: " + ex.Message); }
            }
        }

        private static RectangleF Union(RectangleF left, RectangleF right)
        {
            if (left.IsEmpty) return right;
            float x = Math.Min(left.X, right.X);
            float y = Math.Min(left.Y, right.Y);
            float rightEdge = Math.Max(left.Right, right.Right);
            float bottomEdge = Math.Max(left.Bottom, right.Bottom);
            return new RectangleF(x, y, rightEdge - x, bottomEdge - y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_editing || e.Button != MouseButtons.Left) return;

            PointF point = ToDesign(e.Location);
            if (_editSaveRect.Contains(point))
            {
                EndLayoutEdit(true);
                return;
            }
            if (_editCancelRect.Contains(point))
            {
                EndLayoutEdit(false);
                return;
            }

            int target = DragNone;
            if (_editCalloutRect.Contains(point)) target = DragCallout;
            else if (_editIconRect.Contains(point)) target = DragIcon;
            else if (_editCardRect.Contains(point)) target = DragCard;
            if (target == DragNone) return;

            _dragTarget = target;
            _dragStart = point;
            if (target == DragCard) { _dragBaseX = _editCardX; _dragBaseY = _editCardY; }
            else if (target == DragIcon) { _dragBaseX = _editIconX; _dragBaseY = _editIconY; }
            else { _dragBaseX = _editCalloutX; _dragBaseY = _editCalloutY; }
            Capture = true;
            Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_editing) return;

            PointF point = ToDesign(e.Location);
            if (_dragTarget == DragNone)
            {
                bool over = _editCardRect.Contains(point) || _editIconRect.Contains(point) ||
                            _editCalloutRect.Contains(point) || _editSaveRect.Contains(point) ||
                            _editCancelRect.Contains(point);
                Cursor = over ? Cursors.SizeAll : Cursors.Default;
                return;
            }

            int dx = (int)Math.Round(point.X - _dragStart.X);
            int dy = (int)Math.Round(point.Y - _dragStart.Y);
            int nextX = ClampOffset(_dragBaseX + dx);
            int nextY = ClampOffset(_dragBaseY + dy);
            if (_dragTarget == DragCard) { _editCardX = nextX; _editCardY = nextY; }
            else if (_dragTarget == DragIcon) { _editIconX = nextX; _editIconY = nextY; }
            else { _editCalloutX = nextX; _editCalloutY = nextY; }
            if (Now - _lastDragRender >= 0.02)
            {
                _lastDragRender = Now;
                Render(Now);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragTarget != DragNone)
            {
                _dragTarget = DragNone;
                Capture = false;
                Cursor = Cursors.Default;
                Render(Now);
            }
        }

        private PointF ToDesign(Point location)
        {
            float scale = CurrentScale();
            return new PointF((location.X - _originX) / scale, (location.Y - _originY) / scale);
        }

        private static int ClampOffset(int value)
        {
            if (value < -3000) return -3000;
            if (value > 3000) return 3000;
            return value;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _disposed = true;
                PauseFrames();
                _pacerRun = false;
                if (_pacer != null)
                {
                    try { _pacer.Join(500); } catch { }
                    _pacer = null;
                }
                try { timeEndPeriod(1); } catch { }
                try { _locateTimer.Stop(); _locateTimer.Dispose(); } catch { }
                try { _expiryTimer.Stop(); _expiryTimer.Dispose(); } catch { }
                try { _painter.Dispose(); } catch { }
                DisposeSurface();
            }
            base.Dispose(disposing);
        }
    }
}

