using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;

namespace WtKillSounds
{
    /// <summary>
    /// Renders the overlay artwork off-screen (no game needed) and, with
    /// --window, runs the real layered window for one preview and captures the
    /// desktop so the composition can be checked.
    /// </summary>
    internal static class OverlaySelfTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                SetProcessDPIAware();
            }
            catch { }

            string mode = args.Length > 0 ? args[0] : "render";
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "dev", "overlay-shots");
            Directory.CreateDirectory(outDir);

            if (mode == "window") RunWindow(outDir);
            else if (mode == "edit") RunEdit(outDir);
            else if (mode == "paint") RunPaint(outDir);
            else if (mode == "bench") RunBench();
            else if (mode == "stream") RunStream(outDir);
            else if (mode == "hero") RunHero(outDir);
            else RunRender(outDir);

            Console.WriteLine("done");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;

        private static IntPtr LParam(int x, int y)
        {
            return (IntPtr)((y << 16) | (x & 0xFFFF));
        }

        /// <summary>
        /// Opens the drag-to-position editor against the fake game window and
        /// captures it, so the frames, handles and buttons can be inspected.
        /// </summary>
        private static void RunEdit(string outDir)
        {
            Application.EnableVisualStyles();
            AppSettings settings = new AppSettings();
            settings.OverlayEnabled = true;

            bool saved = false;
            Console.WriteLine("edit: creating overlay");
            Console.Out.Flush();
            using (KillOverlayWindow overlay = new KillOverlayWindow(settings))
            {
                overlay.LayoutSaved += delegate { saved = true; };
                Console.WriteLine("edit: start");
                Console.Out.Flush();
                overlay.Start();
                Console.WriteLine("edit: begin layout");
                Console.Out.Flush();
                overlay.BeginLayoutEdit();
                Console.WriteLine("edit: layout begun");
                Console.Out.Flush();

                DateTime until = DateTime.Now.AddMilliseconds(700);
                int ticks = 0;
                while (DateTime.Now < until)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                    ticks++;
                    if (ticks % 20 == 0) { Console.Write("."); Console.Out.Flush(); }
                }
                Console.WriteLine(" edit: pump done " + ticks);
                Console.Out.Flush();

                int editingStyle = GetWindowLong(overlay.Handle, -20);
                Console.WriteLine("edit exstyle=0x" + editingStyle.ToString("X8") +
                                  " clickthrough=" + ((editingStyle & 0x00000020) != 0));

                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                int gameX, gameY, gameW, gameH;
                FindGameRect(out gameX, out gameY, out gameW, out gameH);
                RECT window;
                GetWindowRect(overlay.Handle, out window);
                using (Bitmap shot = new Bitmap(bounds.Width, bounds.Height))
                using (Graphics g = Graphics.FromImage(shot))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
                    Rectangle crop = Rectangle.FromLTRB(
                        Math.Max(0, gameX - 140), Math.Max(0, gameY - 140),
                        Math.Min(bounds.Width, gameX + gameW + 140),
                        Math.Min(bounds.Height, gameY + gameH + 260));
                    using (Bitmap slice = shot.Clone(crop, shot.PixelFormat))
                    {
                        slice.Save(Path.Combine(outDir, "12-editor-crop.png"), ImageFormat.Png);
                    }
                }

                // Drag the card 90 design units right and 45 down, then commit.
                // The overlay's anchor is the centre of the fake game window.
                Rectangle primary = Screen.PrimaryScreen.Bounds;
                float scale = OverlayPainter.ScaleFor(primary.Size, 100);
                float anchorX = gameX + gameW / 2f;
                float anchorY = gameY + gameH / 2f;
                float cardLeft = anchorX - 300f * scale;
                float cardTop = anchorY - gameH * 0.385f;
                int screenX = (int)Math.Round(cardLeft + 200f * scale);
                int screenY = (int)Math.Round(cardTop + 43f * scale);
                int dx = (int)Math.Round(90 * scale);
                int dy = (int)Math.Round(45 * scale);
                Console.WriteLine("game=" + gameX + "," + gameY + " " + gameW + "x" + gameH +
                                  " overlay=" + window.Left + "," + window.Top + " " +
                                  (window.Right - window.Left) + "x" + (window.Bottom - window.Top) +
                                  " scale=" + scale);
                Console.WriteLine("drag " + screenX + "," + screenY + " + " + dx + "," + dy);
                SetCursorPos(screenX, screenY);
                Pump(120);
                mouse_event(MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
                Pump(100);
                SetCursorPos(screenX + dx, screenY + dy);
                Pump(220);
                mouse_event(MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
                Pump(150);

                overlay.EndLayoutEdit(true);
                Console.WriteLine("saved=" + saved + " card=" + overlay.CardOffsetX + "," + overlay.CardOffsetY);
                int restoredStyle = GetWindowLong(overlay.Handle, -20);
                Console.WriteLine("restored clickthrough=" + ((restoredStyle & 0x00000020) != 0));
            }
            Console.WriteLine("captured editor");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

        private const uint MouseLeftDown = 0x0002;
        private const uint MouseLeftUp = 0x0004;

        private static void FindGameRect(out int x, out int y, out int width, out int height)
        {
            x = 0;
            y = 0;
            width = 1280;
            height = 720;
            Process[] processes = Process.GetProcessesByName("aces");
            try
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    IntPtr hwnd = processes[i].MainWindowHandle;
                    if (hwnd == IntPtr.Zero) continue;
                    RECT client;
                    POINT origin = new POINT();
                    if (GetClientRect(hwnd, out client) && ClientToScreen(hwnd, ref origin))
                    {
                        x = origin.X;
                        y = origin.Y;
                        width = client.Right - client.Left;
                        height = client.Bottom - client.Top;
                    }
                    return;
                }
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++) processes[i].Dispose();
            }
        }

        private static void Pump(int milliseconds)
        {
            DateTime until = DateTime.Now.AddMilliseconds(milliseconds);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(5);            }
        }

        /// <summary>
        /// Produces the screenshot used by the README: the kill card over a
        /// clean sky backdrop (no game footage needed).
        /// </summary>
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static void RunBench()
        {
            Stopwatch create = Stopwatch.StartNew();
            OverlayPainter painter = new OverlayPainter();
            create.Stop();
            Console.WriteLine("painter create: " + create.Elapsed.TotalMilliseconds.ToString("0.0") + " ms");
            using (painter)
            using (Bitmap bmp = new Bitmap(3840, 2160, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.ScaleTransform(2f, 2f);

                OverlayCardData data = new OverlayCardData();
                data.Tag = "KILL";
                data.Title = "Taras";
                data.Subtitle = "F-15EX";
                data.RightLabel = "F-4E Phantom II";
                data.Points = "+100";

                string[] names = new string[] { "clear", "card", "icons", "callout" };
                for (int pass = 0; pass < 4; pass++)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    for (int i = 0; i < 20; i++)
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (SolidBrush clear = new SolidBrush(Color.Transparent))
                            g.FillRectangle(clear, 0, 0, 1920, 1080);
                        g.CompositingMode = CompositingMode.SourceOver;
                        if (pass >= 1) painter.DrawCard(g, data, 300, 150, 600, 0.9, 1f);
                        if (pass >= 2)
                        {
                            painter.DrawKillIcon(g, true, 250, 100, OverlayPainter.IconHeightUnits, 0.5, 1f);
                            painter.DrawKillIcon(g, false, 330, 100, OverlayPainter.IconHeightUnits, 0.5, 1f);
                        }
                        if (pass >= 3) painter.DrawCallout(g, "TRIPLE KILL", 960, 400, 0.5, 1f);
                    }
                    sw.Stop();
                    Console.WriteLine(names[pass] + ": " + (sw.Elapsed.TotalMilliseconds / 20.0).ToString("0.00") + " ms");
                }

                g.ResetTransform();
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                Stopwatch nearest = Stopwatch.StartNew();
                g.ScaleTransform(2f, 2f);
                for (int i = 0; i < 40; i++)
                {
                    painter.DrawKillIcon(g, true, 200, 200, OverlayPainter.IconHeightUnits, 1.0, 1f);
                    painter.DrawKillIcon(g, false, 320, 200, OverlayPainter.IconHeightUnits, 1.0, 1f);
                }
                nearest.Stop();
                Console.WriteLine("icons nearest: " + (nearest.Elapsed.TotalMilliseconds / 40.0).ToString("0.00") + " ms");
                g.ResetTransform();
                Stopwatch direct = Stopwatch.StartNew();
                for (int i = 0; i < 40; i++)
                {
                    painter.DrawKillIcon(g, true, 200, 200, OverlayPainter.IconHeightUnits, 1.0, 1f);
                    painter.DrawKillIcon(g, false, 320, 200, OverlayPainter.IconHeightUnits, 1.0, 1f);
                }
                direct.Stop();
                Console.WriteLine("icons no-transform: " + (direct.Elapsed.TotalMilliseconds / 40.0).ToString("0.00") + " ms");
            }
        }

        private static void RunPaint(string outDir)
        {
            using (OverlayPainter painter = new OverlayPainter())
            using (Bitmap bmp = new Bitmap(1920, 1080, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                OverlayCardData data = new OverlayCardData();
                data.Tag = "KILL";
                data.Title = "Taras";
                data.Subtitle = "F-15EX";
                data.RightLabel = "F-4E Phantom II";
                data.Points = "+100";
                painter.DrawCard(g, data, 660, 124, 600, 0.9, 1f);
                Console.WriteLine("paint: card");
                painter.DrawKillIcon(g, true, 700, 70, OverlayPainter.IconHeightUnits, 0.6, 1f);
                painter.DrawKillIcon(g, false, 790, 70, OverlayPainter.IconHeightUnits, 0.6, 1f);
                Console.WriteLine("paint: icons");
                painter.DrawCallout(g, "TRIPLE KILL", 960, 470, 0.5, 1f);
                Console.WriteLine("paint: callout");
                painter.DrawEditFrame(g, new RectangleF(600, 100, 620, 120), "击杀卡片");
                painter.DrawEditFrame(g, new RectangleF(660, 20, 200, 110), "击杀图标");
                painter.DrawEditButton(g, new RectangleF(832, 900, 120, 40), "保存", true);
                painter.DrawEditButton(g, new RectangleF(964, 900, 120, 40), "取消", false);
                painter.DrawEditHint(g, 960, 18, "拖动 图标 / 卡片 / 播报 调整位置，游戏画面里实时预览");
                Console.WriteLine("paint: editor bits");
                bmp.Save(Path.Combine(outDir, "13-paint.png"), ImageFormat.Png);
            }
            Console.WriteLine("paint: done");
        }

        private static void RunHero(string outDir)
        {
            Size size = new Size(1920, 1080);
            using (OverlayPainter painter = new OverlayPainter())
            using (Bitmap bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    DrawHeroBackdrop(g, size);

                    float scale = OverlayPainter.ScaleFor(size, 100);
                    g.ScaleTransform(scale, scale);
                    float designWidth = size.Width / scale;
                    float designHeight = size.Height / scale;
                    float baseY = designHeight * 0.115f;

                    OverlayCardData data = new OverlayCardData();
                    data.Tag = "KILL";
                    data.Title = "Taras";
                    data.Subtitle = "F-15EX";
                    data.RightLabel = "F-4E Phantom II";
                    data.Points = "+100";
                    float width = painter.MeasureCard(g, data);
                    painter.DrawCard(g, data, designWidth / 2f - 300f, baseY, width, 0.9, 1f);
                    DrawIconRow(painter, g, designWidth, baseY, 0.9, true, false, false);
                    painter.DrawCallout(g, "TRIPLE KILL", designWidth / 2f, baseY + 250f, 0.55, 1f);
                }
                string path = Path.Combine(Directory.GetCurrentDirectory(), "screenshot-overlay.png");
                bitmap.Save(path, ImageFormat.Png);
                Console.WriteLine("wrote " + path);
            }
        }

        private static void DrawHeroBackdrop(Graphics g, Size size)
        {
            using (LinearGradientBrush sky = new LinearGradientBrush(
                new Rectangle(0, 0, size.Width, size.Height),
                Color.FromArgb(0x17, 0x22, 0x30),
                Color.FromArgb(0x9F, 0xB2, 0xC2), 90f))
            {
                g.FillRectangle(sky, 0, 0, size.Width, size.Height);
            }
            using (GraphicsPath glare = new GraphicsPath())
            {
                glare.AddEllipse(size.Width * 0.62f, -size.Width * 0.10f, size.Width * 0.34f, size.Width * 0.34f);
                using (PathGradientBrush brush = new PathGradientBrush(glare))
                {
                    brush.CenterColor = Color.FromArgb(90, 255, 240, 214);
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, 255, 240, 214) };
                    g.FillPath(brush, glare);
                }
            }
            using (SolidBrush haze = new SolidBrush(Color.FromArgb(48, 210, 222, 232)))
            {
                g.FillRectangle(haze, 0, size.Height * 0.54f, size.Width, size.Height * 0.10f);
            }
            using (GraphicsPath hills = new GraphicsPath())
            {
                hills.AddPolygon(new PointF[]
                {
                    new PointF(0, size.Height * 0.68f),
                    new PointF(size.Width * 0.22f, size.Height * 0.60f),
                    new PointF(size.Width * 0.40f, size.Height * 0.66f),
                    new PointF(size.Width * 0.62f, size.Height * 0.58f),
                    new PointF(size.Width * 0.83f, size.Height * 0.65f),
                    new PointF(size.Width, size.Height * 0.61f),
                    new PointF(size.Width, size.Height),
                    new PointF(0, size.Height)
                });
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(0x3F, 0x46, 0x3B)))
                {
                    g.FillPath(brush, hills);
                }
            }
            using (LinearGradientBrush ground = new LinearGradientBrush(
                new Rectangle(0, (int)(size.Height * 0.66f), size.Width, (int)(size.Height * 0.34f)),
                Color.FromArgb(0x4C, 0x52, 0x42), Color.FromArgb(0x31, 0x35, 0x2B), 90f))
            {
                g.FillRectangle(ground, 0, size.Height * 0.66f, size.Width, size.Height * 0.34f);
            }
        }

        private static void RunRender(string outDir)
        {
            using (OverlayPainter painter = new OverlayPainter())
            {
                Size size = new Size(1920, 1080);
                using (Bitmap frame = RenderFrame(painter, size, 0.09, null)) frame.Save(Path.Combine(outDir, "1-enter.png"));
                using (Bitmap frame = RenderFrame(painter, size, 0.85, "double")) frame.Save(Path.Combine(outDir, "2-hold.png"));
                using (Bitmap frame = RenderFrame(painter, size, 3.55, null)) frame.Save(Path.Combine(outDir, "3-exit.png"));
                using (Bitmap frame = RenderFrameDeath(painter, size)) frame.Save(Path.Combine(outDir, "4-death.png"));
                using (Bitmap frame = RenderFrame(painter, new Size(1280, 720), 0.85, null)) frame.Save(Path.Combine(outDir, "5-720p.png"));
                Console.WriteLine("wrote frames to " + outDir);
            }
        }

        private static void DrawIconRow(OverlayPainter painter, Graphics g, float designWidth, float baseY, double age, params bool[] aircraft)
        {
            float x = designWidth / 2f - 300f;
            float y = baseY - 52f;
            for (int i = 0; i < aircraft.Length; i++)
            {
                float width = painter.KillIconWidth(aircraft[i], OverlayPainter.IconHeightUnits);
                painter.DrawKillIcon(g, aircraft[i], x + width / 2f, y, OverlayPainter.IconHeightUnits, age, 1f);
                x += width + OverlayPainter.IconGapUnits;
            }
        }

        private static Bitmap RenderFrame(OverlayPainter painter, Size size, double age, string callout)
        {
            Bitmap bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                DrawBackdrop(g, size);

                float scale = OverlayPainter.ScaleFor(size, 100);
                g.ScaleTransform(scale, scale);
                float designWidth = size.Width / scale;
                float designHeight = size.Height / scale;
                float baseY = Math.Max(64f, designHeight * 0.115f);

                OverlayCardData data = new OverlayCardData();
                data.Tag = "KILL";
                data.Title = "Taras";
                data.Subtitle = "F-15EX";
                data.RightLabel = "F-4E Phantom II";
                data.Points = "+100";

                float width = painter.MeasureCard(g, data);
                float left = designWidth / 2f - 300f;
                painter.DrawCard(g, data, left, baseY, width, age, 1f);
                DrawIconRow(painter, g, designWidth, baseY, age, true, false);

                OverlayCardData longData = new OverlayCardData();
                longData.Tag = "KILL";
                longData.Title = "VeryLongPlayerNameHere";
                longData.Subtitle = "M4A3 (105) Sherman";
                longData.RightLabel = "Pz.IV G";
                longData.Points = "+150";
                float longWidth = painter.MeasureCard(g, longData);
                painter.DrawCard(g, longData, left, baseY + painter.CardStep,
                    longWidth, age < 0.2 ? 0.05 : 0.35, 0.85f);

                if (callout != null)
                {
                    painter.DrawCallout(g, "DOUBLE KILL", designWidth / 2f, baseY + 250f, 0.45, 1f);
                }
            }
            return bitmap;
        }

        private static Bitmap RenderFrameDeath(OverlayPainter painter, Size size)
        {
            Bitmap bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                DrawBackdrop(g, size);

                float scale = OverlayPainter.ScaleFor(size, 100);
                g.ScaleTransform(scale, scale);
                float designWidth = size.Width / scale;
                float designHeight = size.Height / scale;
                float baseY = Math.Max(64f, designHeight * 0.115f);

                OverlayCardData data = new OverlayCardData();
                data.Tag = "KILLED";
                data.Title = "Inna";
                data.Subtitle = "Pz.IV G";
                data.Death = true;
                float width = painter.MeasureCard(g, data);
                painter.DrawDeathVignette(g, new SizeF(designWidth, designHeight), 0.25, 1f);
                painter.DrawCard(g, data, designWidth / 2f - 300f, baseY, width, 0.35, 1f);            }
            return bitmap;
        }

        private static void DrawBackdrop(Graphics g, Size size)
        {
            using (LinearGradientBrush sky = new LinearGradientBrush(
                new Rectangle(0, 0, size.Width, size.Height),
                Color.FromArgb(0x2A, 0x39, 0x4B),
                Color.FromArgb(0x8C, 0xA6, 0xBC), 90f))
            {
                g.FillRectangle(sky, 0, 0, size.Width, size.Height);
            }
            // Bright sun glare near the top centre: the worst case for the card.
            using (GraphicsPath glare = new GraphicsPath())
            {
                glare.AddEllipse(size.Width / 2 - size.Width / 5, -size.Width / 6,
                    size.Width / 2.5f, size.Width / 2.5f);
                using (PathGradientBrush brush = new PathGradientBrush(glare))
                {
                    brush.CenterColor = Color.FromArgb(120, 255, 244, 220);
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, 255, 244, 220) };
                    g.FillPath(brush, glare);
                }
            }
            using (SolidBrush ground = new SolidBrush(Color.FromArgb(0x4C, 0x52, 0x3E)))
            {
                g.FillRectangle(ground, 0, size.Height * 0.62f, size.Width, size.Height);
            }
            using (Font font = new Font("Consolas", 14f))
            using (SolidBrush hud = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
            {
                g.DrawString("test backdrop 1920x1080   (game footage replaced for the render test)", font, hud, 24, size.Height - 40);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private static void RunWindow(string outDir)
        {
            Application.EnableVisualStyles();
            AppSettings settings = new AppSettings();
            settings.OverlayEnabled = true;
            settings.OverlayOpacity = 100;
            settings.OverlayScale = 100;

            using (KillOverlayWindow overlay = new KillOverlayWindow(settings))
            {
                overlay.Start();
                overlay.ShowPreview();

                int framesBefore = overlay.FramesRendered;
                DateTime measureStart = DateTime.Now;
                DateTime until = DateTime.Now.AddMilliseconds(1100);
                while (DateTime.Now < until)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
                double measured = (DateTime.Now - measureStart).TotalSeconds;
                int framesAfter = overlay.FramesRendered;
                Console.WriteLine("fps=" + ((framesAfter - framesBefore) / measured).ToString("0.0") +
                                  " (" + (framesAfter - framesBefore) + " frames in " + measured.ToString("0.00") + "s)");

                RECT window;
                GetWindowRect(overlay.Handle, out window);
                int exStyle = GetWindowLong(overlay.Handle, -20);
                Console.WriteLine("overlay window rect=" + window.Left + "," + window.Top + " " +
                                  (window.Right - window.Left) + "x" + (window.Bottom - window.Top));
                Console.WriteLine("overlay exstyle=0x" + exStyle.ToString("X8") +
                                  " layered=" + ((exStyle & 0x00080000) != 0) +
                                  " clickthrough=" + ((exStyle & 0x00000020) != 0) +
                                  " noactivate=" + ((exStyle & 0x08000000) != 0));
                POINT center;
                center.X = (window.Left + window.Right) / 2;
                center.Y = (window.Top + window.Bottom) / 2;
                Console.WriteLine("hit test: under point=" + WindowFromPoint(center).ToInt64() +
                                  " overlay=" + overlay.Handle.ToInt64() +
                                  " foreground=" + GetForegroundWindow().ToInt64());

                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                using (Bitmap shot = new Bitmap(bounds.Width, bounds.Height))
                using (Graphics g = Graphics.FromImage(shot))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
                    using (Bitmap small = new Bitmap(1920, 1080))
                    using (Graphics sg = Graphics.FromImage(small))
                    {
                        sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        sg.DrawImage(shot, 0, 0, 1920, 1080);
                        small.Save(Path.Combine(outDir, "6-window-screen.png"), ImageFormat.Png);
                    }
                }

                until = DateTime.Now.AddMilliseconds(400);
                while (DateTime.Now < until)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
            }
            Console.WriteLine("captured " + outDir);
        }
    }
}
