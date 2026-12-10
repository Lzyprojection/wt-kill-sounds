using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Common surface for the two capture modes: a normal desktop window with
    /// a chroma background (直播姬 / BitBlt based capture) or a transparent
    /// layered mirror (OBS with Windows Graphics Capture).
    /// </summary>
    internal abstract class StreamWindowBase : Form
    {
        public abstract void OfferFrame(Bitmap surface, int width, int height, Rectangle canvas);

        public abstract void Clear();
    }

    /// <summary>
    /// Ordinary desktop window that mirrors the kill animation for streaming
    /// software whose "window capture" only lists normal application windows
    /// (bilibili 直播姬 and similar). It is resizable, has a title bar and a
    /// taskbar entry, and paints the animation over a chroma background
    /// (green by default) so the capture source can be keyed out.
    /// </summary>
    internal sealed class StreamOverlayWindow : StreamWindowBase
    {
        private Bitmap _buffer;
        private Graphics _bufferGraphics;
        private Color _background;
        private int _backgroundIndex;
        private readonly Timer _saveTimer;

        public event Action BoundsChanged;
        public event Action BackgroundChanged;
        public event Action HideRequested;

        public StreamOverlayWindow(Rectangle bounds, int backgroundIndex)
        {
            Text = "WtKillSounds 击杀动画（直播捕获）";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            TopMost = true;
            MinimumSize = new Size(320, 180);
            ClientSize = new Size(Math.Max(320, bounds.Width), Math.Max(180, bounds.Height));
            Location = new Point(bounds.X, bounds.Y);
            _backgroundIndex = backgroundIndex;
            _background = BackgroundColor(backgroundIndex);
            BackColor = _background;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            BuildMenu();

            _saveTimer = new Timer();
            _saveTimer.Interval = 450;
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                SaveBounds();
            };

            Move += delegate { QueueBoundsSave(); };
            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) return;
                CreateBuffer();
                QueueBoundsSave();
            };

            CreateBuffer();
        }

        public int BackgroundIndex
        {
            get { return _backgroundIndex; }
        }

        private static Color BackgroundColor(int index)
        {
            if (index == 1) return Color.Black;
            if (index == 2) return Color.FromArgb(0, 71, 187);
            return Color.FromArgb(0, 255, 0);
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = Theme.Body;

            ToolStripMenuItem background = new ToolStripMenuItem("背景颜色");
            AddBackground(background, "绿幕（色键）", 0);
            AddBackground(background, "黑底", 1);
            AddBackground(background, "蓝幕", 2);
            menu.Items.Add(background);

            ToolStripMenuItem size = new ToolStripMenuItem("窗口大小");
            AddSize(size, "480 × 270", 480, 270);
            AddSize(size, "640 × 360", 640, 360);
            AddSize(size, "960 × 540", 960, 540);
            AddSize(size, "1280 × 720", 1280, 720);
            menu.Items.Add(size);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem hide = new ToolStripMenuItem("隐藏直播窗口");
            hide.Click += delegate { if (HideRequested != null) HideRequested(); };
            menu.Items.Add(hide);

            ContextMenuStrip = menu;
        }

        private void AddBackground(ToolStripMenuItem parent, string label, int index)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(label);
            item.Checked = _backgroundIndex == index;
            item.Click += delegate
            {
                _backgroundIndex = index;
                _background = BackgroundColor(index);
                BackColor = _background;
                CreateBuffer();
                Invalidate();
                Update();
                if (BackgroundChanged != null) BackgroundChanged();
            };
            parent.DropDownItems.Add(item);
        }

        private void AddSize(ToolStripMenuItem parent, string label, int width, int height)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(label);
            item.Click += delegate
            {
                ClientSize = new Size(width, height);
                CreateBuffer();
                if (BoundsChanged != null) BoundsChanged();
            };
            parent.DropDownItems.Add(item);
        }

        private void QueueBoundsSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void SaveBounds()
        {
            if (BoundsChanged != null) BoundsChanged();
        }

        public Rectangle CurrentBounds
        {
            get { return Bounds; }
        }

        private void CreateBuffer()
        {
            int width = Math.Max(1, ClientSize.Width);
            int height = Math.Max(1, ClientSize.Height);
            if (_bufferGraphics != null)
            {
                _bufferGraphics.Dispose();
                _bufferGraphics = null;
            }
            if (_buffer != null)
            {
                _buffer.Dispose();
                _buffer = null;
            }
            _buffer = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            _bufferGraphics = Graphics.FromImage(_buffer);
            _bufferGraphics.CompositingMode = CompositingMode.SourceCopy;
            _bufferGraphics.Clear(_background);
            _bufferGraphics.CompositingMode = CompositingMode.SourceOver;
            _bufferGraphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            _bufferGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        /// <summary>
        /// Draws one already-rendered overlay frame over the chroma background,
        /// scaled to fit the window. Called on the UI thread right after the
        /// overlay uploads a frame.
        /// </summary>
        public override void OfferFrame(Bitmap surface, int sourceWidth, int sourceHeight, Rectangle canvas)
        {
            if (_buffer == null || _bufferGraphics == null || surface == null) return;
            if (sourceWidth <= 0 || sourceHeight <= 0) return;

            Graphics g = _bufferGraphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(_background);
            g.CompositingMode = CompositingMode.SourceOver;

            float scale = Math.Min(ClientSize.Width / (float)sourceWidth, ClientSize.Height / (float)sourceHeight);
            if (scale <= 0f) return;
            int width = Math.Max(1, (int)Math.Round(sourceWidth * scale));
            int height = Math.Max(1, (int)Math.Round(sourceHeight * scale));
            int left = (ClientSize.Width - width) / 2;
            int top = (ClientSize.Height - height) / 2;
            g.DrawImage(surface, new Rectangle(left, top, width, height),
                0, 0, sourceWidth, sourceHeight, GraphicsUnit.Pixel);

            Invalidate();
            Update();
        }

        public override void Clear()
        {
            if (_bufferGraphics == null) return;
            _bufferGraphics.CompositingMode = CompositingMode.SourceCopy;
            _bufferGraphics.Clear(_background);
            _bufferGraphics.CompositingMode = CompositingMode.SourceOver;
            Invalidate();
            Update();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_buffer == null) return;
            e.Graphics.CompositingMode = CompositingMode.SourceCopy;
            e.Graphics.DrawImageUnscaled(_buffer, 0, 0);
            e.Graphics.CompositingMode = CompositingMode.SourceOver;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_saveTimer != null) _saveTimer.Dispose();
                if (_bufferGraphics != null)
                {
                    _bufferGraphics.Dispose();
                    _bufferGraphics = null;
                }
                if (_buffer != null)
                {
                    _buffer.Dispose();
                    _buffer = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
