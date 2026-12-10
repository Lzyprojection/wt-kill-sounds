using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WtKillSounds
{
    /// <summary>
    /// Transparent, click-through mirror of the in-game animation for capture
    /// tools that can read a layered window with its alpha channel (OBS with
    /// "Windows 10 / WGC" window capture). It sits exactly on the overlay's
    /// content rectangle, so OBS gets the animation already aligned, with no
    /// chroma key needed.
    /// </summary>
    internal sealed class TransparentStreamWindow : StreamWindowBase
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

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

        private IntPtr _screenDc;
        private IntPtr _memoryDc;
        private IntPtr _dib;
        private IntPtr _oldBitmap;
        private Bitmap _surface;
        private Graphics _graphics;
        private int _width;
        private int _height;
        private Rectangle _frame;
        private bool _logged;

        public TransparentStreamWindow()
        {
            Text = "WtKillSounds 直播叠加";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.Black;
            Location = new Point(-32000, -32000);
            ClientSize = new Size(2, 2);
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
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        public override void OfferFrame(Bitmap source, int width, int height, Rectangle canvas)
        {
            if (source == null || width <= 0 || height <= 0) return;
            EnsureSurface(width, height);
            if (!_logged)
            {
                _logged = true;
                Log.Write("stream: transparent mirror " + width + "x" + height + " at " + canvas.X + "," + canvas.Y);
            }

            if (_frame != canvas)
            {
                _frame = canvas;
                SetWindowPos(Handle, HWND_TOPMOST, canvas.X, canvas.Y, canvas.Width, canvas.Height,
                    SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            }

            Graphics g = _graphics;
            g.ResetTransform();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            Upload();
        }

        public override void Clear()
        {
            if (_graphics == null) return;
            _graphics.CompositingMode = CompositingMode.SourceCopy;
            _graphics.Clear(Color.Transparent);
            _graphics.CompositingMode = CompositingMode.SourceOver;
            Upload();
        }

        private void EnsureSurface(int width, int height)
        {
            if (_surface != null && _width == width && _height == height) return;
            DisposeSurface();

            _width = width;
            _height = height;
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
                Log.Write("stream: CreateDIBSection failed");
                return;
            }
            _oldBitmap = SelectObject(_memoryDc, _dib);
            _surface = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, bits);
            _graphics = Graphics.FromImage(_surface);
            _graphics.SmoothingMode = SmoothingMode.AntiAlias;
            _graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            _graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            _graphics.CompositingMode = CompositingMode.SourceOver;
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
            _width = 0;
            _height = 0;
        }

        private void Upload()
        {
            if (_graphics == null || _surface == null) return;
            POINT destination = new POINT();
            destination.X = _frame.X;
            destination.Y = _frame.Y;
            SIZE size = new SIZE();
            size.Width = _width;
            size.Height = _height;
            POINT source = new POINT();
            BLENDFUNCTION blend = new BLENDFUNCTION();
            blend.BlendOp = AC_SRC_OVER;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = AC_SRC_ALPHA;
            if (!UpdateLayeredWindow(Handle, _screenDc, ref destination, ref size, _memoryDc, ref source, 0, ref blend, ULW_ALPHA))
            {
                Log.Write("stream: UpdateLayeredWindow failed");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeSurface();
            base.Dispose(disposing);
        }
    }
}
