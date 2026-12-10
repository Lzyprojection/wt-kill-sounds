using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WtKillSounds
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(0x0E, 0x11, 0x16);
        public static readonly Color Card = Color.FromArgb(0x16, 0x1A, 0x21);
        public static readonly Color CardBorder = Color.FromArgb(0x23, 0x2A, 0x36);
        public static readonly Color Text = Color.FromArgb(0xE8, 0xEE, 0xF7);
        public static readonly Color Muted = Color.FromArgb(0x94, 0xA0, 0xB3);
        public static readonly Color Faint = Color.FromArgb(0x6B, 0x77, 0x8A);
        public static readonly Color Accent = Color.FromArgb(0x4C, 0x8D, 0xFF);
        public static readonly Color AccentHover = Color.FromArgb(0x6C, 0xA3, 0xFF);
        public static readonly Color AccentDown = Color.FromArgb(0x3B, 0x76, 0xDB);
        public static readonly Color Success = Color.FromArgb(0x3D, 0xD6, 0x8C);
        public static readonly Color Warn = Color.FromArgb(0xE8, 0xB0, 0x4A);
        public static readonly Color Idle = Color.FromArgb(0x5D, 0x68, 0x79);
        public static readonly Color Danger = Color.FromArgb(0xF2, 0x70, 0x70);
        public static readonly Color Field = Color.FromArgb(0x0F, 0x13, 0x19);
        public static readonly Color FieldBorder = Color.FromArgb(0x2A, 0x31, 0x40);
        public static readonly Color Secondary = Color.FromArgb(0x1D, 0x24, 0x31);

        public static readonly string Family = ResolveFamily();

        public static readonly Font Title = new Font(Family, 17f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Subtitle = new Font(Family, 9f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Status = new Font(Family, 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Label = new Font(Family, 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Value = new Font(Family, 15f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Body = new Font(Family, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font BodyStrong = new Font(Family, 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        public static readonly Font Small = new Font(Family, 8f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Button = new Font(Family, 9.5f, FontStyle.Bold, GraphicsUnit.Point);

        private static string ResolveFamily()
        {
            string[] wanted = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" };
            for (int i = 0; i < wanted.Length; i++)
            {
                try
                {
                    using (Font probe = new Font(wanted[i], 9f))
                    {
                        if (string.Equals(probe.Name, wanted[i], StringComparison.OrdinalIgnoreCase))
                            return wanted[i];
                    }
                }
                catch { }
            }
            return "Segoe UI";
        }

        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height)));
            float a = d / 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void DrawText(Graphics g, string value, Font font, Color color, Rectangle bounds, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, value ?? string.Empty, font, bounds, color,
                flags | TextFormatFlags.NoPrefix);
        }

        public static void DrawCard(Graphics g, RectangleF rect)
        {
            using (GraphicsPath path = RoundRect(rect, 16f))
            using (SolidBrush fill = new SolidBrush(Card))
            using (Pen border = new Pen(CardBorder, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }
    }
}
