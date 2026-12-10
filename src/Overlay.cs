using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace WtKillSounds
{
    /// <summary>
    /// One kill notification as it appears in the overlay. The painter only
    /// needs the text and a couple of style flags, so it stays independent of
    /// the monitor that produced the event.
    /// </summary>
    internal sealed class OverlayCardData
    {
        public string Tag = "KILL";
        public string Title = string.Empty;
        public string Subtitle = string.Empty;
        public string Points = string.Empty;
        public string RightLabel = string.Empty;
        public bool Death;
        public bool Special;
    }

    /// <summary>
    /// Draws the Battlefield-style kill feedback. The 2.0 style is a white /
    /// transparent language: no dark card body, a white tag with the "KILL"
    /// word knocked out of it, white text and a white underline. Everything is
    /// expressed in 1080p design units; the window applies one uniform scale
    /// transform so the artwork stays crisp on any resolution.
    /// </summary>
    internal sealed class OverlayPainter : IDisposable
    {
        public const float CardHeightUnits = 86f;
        public const float CardGapUnits = 14f;
        public const float TagWidthUnits = 110f;
        public const float SkewUnits = 18f;
        public const float IconHeightUnits = 100f;
        public const float IconGapUnits = 12f;
        private const float RightWidthUnits = 200f;
        private const float NameMaxUnits = 430f;

        private static readonly Color White = Color.FromArgb(250, 250, 252);
        private static readonly Color Shadow = Color.FromArgb(0, 0, 0);

        private readonly Font _title;
        private readonly Font _sub;
        private readonly Font _tag;
        private readonly Font _tagSmall;
        private readonly Font _points;
        private readonly Font _right;
        private readonly Font _callout;
        private readonly Font _hint;
        private readonly Font _label;
        private readonly Font _editButton;
        private const int AlphaLevels = 16;
        private readonly Bitmap[] _aircraftWhite;
        private readonly Bitmap[] _aircraftBlack;
        private readonly float _aircraftAspect;
        private readonly Bitmap[] _tankWhite;
        private readonly Bitmap[] _tankBlack;
        private readonly float _tankAspect;

        private static readonly StringFormat Typographic = CreateFormat();

        public OverlayPainter()
        {
            _title = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 33f, FontStyle.Bold);
            _sub = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 17f, FontStyle.Regular);
            _right = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 15f, FontStyle.Regular);
            _tag = MakeFont(new string[] { "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift", "Arial Narrow", "Microsoft YaHei UI" },
                30f, FontStyle.Bold);
            _tagSmall = MakeFont(new string[] { "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift", "Arial Narrow", "Microsoft YaHei UI" },
                22f, FontStyle.Bold);
            _points = MakeFont(new string[] { "Bahnschrift SemiBold SemiCondensed", "Bahnschrift SemiCondensed", "Bahnschrift", "Arial Narrow", "Microsoft YaHei UI" },
                30f, FontStyle.Bold);
            _callout = MakeFont(new string[] { "Bahnschrift SemiBold SemiCondensed", "Bahnschrift SemiCondensed", "Bahnschrift", "Impact", "Arial Narrow", "Microsoft YaHei UI" },
                68f, FontStyle.Bold);
            _hint = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 15f, FontStyle.Regular);
            _label = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 14f, FontStyle.Regular);
            _editButton = MakeFont(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" }, 15f, FontStyle.Bold);

            Bitmap plane = LoadIcon("aircraft.png", out _aircraftAspect);
            Bitmap tank = LoadIcon("tank.png", out _tankAspect);
            _aircraftWhite = BuildBuckets(plane, White);
            _aircraftBlack = BuildBuckets(plane, Shadow);
            _tankWhite = BuildBuckets(tank, White);
            _tankBlack = BuildBuckets(tank, Shadow);
            if (plane != null) plane.Dispose();
            if (tank != null) tank.Dispose();
        }

        public float CardHeight { get { return CardHeightUnits; } }
        public float CardStep { get { return CardHeightUnits + CardGapUnits; } }
        public float AircraftAspect { get { return _aircraftAspect; } }

        public float KillIconWidth(bool aircraft, float height)
        {
            float aspect = aircraft ? _aircraftAspect : _tankAspect;
            return height * aspect;
        }

        public static float ScaleFor(Size pixelSize, int userPercent)
        {
            float scale = pixelSize.Height / 1080f;
            if (scale < 0.55f) scale = 0.55f;
            if (scale > 1.55f) scale = 1.55f;
            return scale * (userPercent / 100f);
        }

        public float MeasureCard(Graphics g, OverlayCardData data)
        {
            string title = Upper(data.Title);
            string subtitle = Upper(data.Subtitle);
            float name = Math.Max(MeasureSpaced(g, title, _title, 1.4f), MeasureSpaced(g, subtitle, _sub, 1.8f));
            if (name < 170f) name = 170f;
            if (name > NameMaxUnits) name = NameMaxUnits;
            float right = 30f;
            if (data.Points.Length > 0 || data.RightLabel.Length > 0) right = RightWidthUnits;
            return TagWidthUnits + 16f + name + 24f + right;
        }

        public void DrawCard(Graphics g, OverlayCardData data, float left, float top, float width, double age, float alpha)
        {
            float enter = EaseOut(Clamp01((float)(age / 0.30)));
            float fadeIn = Clamp01((float)(age / 0.11));
            float exit = age > 3.30 ? Clamp01((float)((age - 3.30) / 0.55)) : 0f;
            float a = alpha * fadeIn * (1f - exit);
            if (a <= 0.004f) return;

            float x = left + (1f - enter) * -54f;
            float y = top - exit * 12f;
            float h = CardHeightUnits;
            float right = x + width;
            float bottom = y + h;

            // Growing white underline along the bottom edge.
            float grow = EaseOut(Clamp01((float)(age / 0.46)));
            float lineLeft = x + TagWidthUnits + 6f;
            float lineWidth = Math.Max(0f, (right - 16f - lineLeft) * grow);
            if (lineWidth > 1f)
            {
                using (SolidBrush line = new SolidBrush(Mul(White, 0.92f * a)))
                {
                    g.FillRectangle(line, lineLeft, bottom - 3f, lineWidth, 2.4f);
                }
            }

            DrawTag(g, data, x, y, h, a);

            float nameX = x + TagWidthUnits + 16f;
            float rightEdge = right - 22f;
            float rightBlock = HasRightBlock(data) ? RightWidthUnits : 30f;
            float nameMax = width - (nameX - x) - rightBlock - 22f;

            string title = FitSpaced(g, Upper(data.Title), _title, 1.4f, nameMax);
            DrawSpaced(g, title, _title, Mul(White, a), nameX, y + 8f, 1.4f, a, 150);

            if (data.Subtitle.Length > 0)
            {
                string sub = FitSpaced(g, Upper(data.Subtitle), _sub, 1.8f, nameMax);
                DrawSpaced(g, sub, _sub, Mul(White, 0.66f * a), nameX, y + 52f, 1.8f, a, 130);
            }

            if (HasRightBlock(data))
            {
                float divider = right - RightWidthUnits + 4f;
                using (Pen pen = new Pen(Mul(White, 0.20f * a), 1f))
                {
                    g.DrawLine(pen, divider, y + 14f, divider, bottom - 14f);
                }
            }

            if (data.Points.Length > 0)
            {
                DrawRight(g, data.Points, _points, Mul(White, a), rightEdge, y + 11f, a, 0f, 130);
            }
            if (data.RightLabel.Length > 0)
            {
                string label = FitSpaced(g, Upper(data.RightLabel), _right, 1.2f, RightWidthUnits - 30f);
                DrawRight(g, label, _right, Mul(White, 0.56f * a), rightEdge, y + 55f, a, 1.2f, 120);
            }
        }

        private void DrawTag(Graphics g, OverlayCardData data, float x, float y, float h, float a)
        {
            PointF[] points = new PointF[]
            {
                new PointF(x, y),
                new PointF(x + TagWidthUnits, y),
                new PointF(x + TagWidthUnits - SkewUnits, y + h),
                new PointF(x, y + h)
            };

            using (GraphicsPath tag = new GraphicsPath())
            {
                tag.AddPolygon(points);
                using (SolidBrush shadow = new SolidBrush(Mul(Shadow, 0.30f * a)))
                {
                    PointF[] shifted = Offset(points, 2f, 5f);
                    g.FillPolygon(shadow, shifted);
                }

                Font font = data.Tag.Length > 4 ? _tagSmall : _tag;
                float centerX = x + TagWidthUnits / 2f - SkewUnits / 4f;
                float centerY = y + h / 2f;

                using (GraphicsPath holes = BuildTextPath(g, data.Tag, font, 2.2f, centerX, centerY))
                using (GraphicsPath combined = new GraphicsPath(FillMode.Alternate))
                {
                    combined.AddPath(tag, false);
                    combined.AddPath(holes, false);
                    GraphicsState state = g.Save();
                    g.SetClip(tag, CombineMode.Intersect);
                    using (SolidBrush white = new SolidBrush(Mul(White, a)))
                    {
                        g.FillPath(white, combined);
                    }
                    g.Restore(state);
                }
            }
        }

        /// <summary>
        /// Builds a glyph-outline path for the given text and centres its ink
        /// box on (centerX, centerY). The outlines are used with an even-odd
        /// fill to knock the word out of a white shape.
        /// </summary>
        private GraphicsPath BuildTextPath(Graphics g, string text, Font font, float spacing, float centerX, float centerY)
        {
            GraphicsPath combined = new GraphicsPath();
            float pen = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                string character = text.Substring(i, 1);
                float advance = character == " " ? font.Size * 0.30f : MeasureString(g, character, font).Width;
                if (character != " ")
                {
                    try
                    {
                        using (GraphicsPath glyph = new GraphicsPath())
                        {
                            glyph.AddString(character, font.FontFamily, (int)font.Style, font.Size,
                                new PointF(pen, 0f), Typographic);
                            combined.AddPath(glyph, false);
                        }
                    }
                    catch
                    {
                        // A font whose outline cannot be built simply leaves the
                        // tag solid instead of taking the whole overlay down.
                    }
                }
                pen += advance + spacing;
            }
            if (combined.PointCount == 0) return combined;

            RectangleF bounds = combined.GetBounds();
            using (Matrix move = new Matrix())
            {
                move.Translate(centerX - (bounds.X + bounds.Width / 2f), centerY - (bounds.Y + bounds.Height / 2f));
                combined.Transform(move);
            }
            return combined;
        }

        public void DrawCallout(Graphics g, string text, float centerX, float centerY, double age, float alpha)
        {
            float inP = Clamp01((float)(age / 0.17));
            float scale = 1.42f - 0.42f * EaseOutBack(inP);
            float a = alpha * Clamp01((float)(age / 0.07));
            if (age > 1.05)
            {
                float q = Clamp01((float)((age - 1.05) / 0.45));
                a *= 1f - q;
                scale *= 1f - 0.06f * q;
            }
            if (a <= 0.004f) return;

            GraphicsState state = g.Save();
            g.TranslateTransform(centerX, centerY - MeasureString(g, text, _callout).Height / 2f);
            g.ScaleTransform(scale, scale);

            float textW = MeasureSpaced(g, text, _callout, 3f);
            float textH = MeasureString(g, text, _callout).Height;
            float barW = textW + 120f;
            float barTop = textH * 0.90f;

            PointF[] bar = new PointF[]
            {
                new PointF(-barW / 2f - 26f, barTop),
                new PointF(barW / 2f + 12f, barTop),
                new PointF(barW / 2f, barTop + 7f),
                new PointF(-barW / 2f - 38f, barTop + 7f)
            };
            using (SolidBrush barBrush = new SolidBrush(Mul(White, 0.92f * a)))
            {
                g.FillPolygon(barBrush, bar);
            }

            float textX = -textW / 2f;
            DrawSpaced(g, text, _callout, Mul(Shadow, 0.55f * a), textX + 2.5f, 3.5f, 3f, a, 200);
            DrawSpaced(g, text, _callout, Mul(White, a), textX, 0f, 3f, a, 0);

            g.Restore(state);
        }

        public void DrawKillIcon(Graphics g, bool aircraft, float centerX, float centerY, float height, double age, float alpha)
        {
            Bitmap[] white = aircraft ? _aircraftWhite : _tankWhite;
            Bitmap[] black = aircraft ? _aircraftBlack : _tankBlack;
            if (white == null) return;
            float fadeIn = Clamp01((float)(age / 0.14));
            float a = alpha * fadeIn;
            if (a <= 0.004f) return;

            float pop = 1f - 0.14f * (1f - EaseOutBack(Clamp01((float)(age / 0.30))));
            float h = height * pop;
            float w = h * (aircraft ? _aircraftAspect : _tankAspect);
            RectangleF target = new RectangleF(centerX - w / 2f, centerY - h / 2f, w, h);
            RectangleF shadow = new RectangleF(target.X + 3f, target.Y + 5f, target.Width, target.Height);

            // Alpha is baked into a cached bucket (16 steps), so the per-frame
            // cost is a plain DrawImage instead of a slow ColorMatrix draw.
            int bucket = (int)Math.Round(a * AlphaLevels);
            if (bucket < 0) bucket = 0;
            if (bucket > AlphaLevels) bucket = AlphaLevels;
            g.DrawImage(black[bucket], shadow);
            g.DrawImage(white[bucket], target);
        }

        private static Bitmap[] BuildBuckets(Bitmap source, Color color)
        {
            if (source == null) return null;
            int width = source.Width;
            int height = source.Height;
            Bitmap[] result = new Bitmap[AlphaLevels + 1];

            BitmapData sourceData = source.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            int sourceStride = sourceData.Stride;
            byte[] pixels = new byte[sourceStride * height];
            Marshal.Copy(sourceData.Scan0, pixels, 0, pixels.Length);
            source.UnlockBits(sourceData);

            for (int level = 0; level <= AlphaLevels; level++)
            {
                float alpha = level / (float)AlphaLevels;
                Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                BitmapData targetData = bitmap.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                int targetStride = targetData.Stride;
                byte[] output = new byte[targetStride * height];
                for (int y = 0; y < height; y++)
                {
                    int sourceRow = y * sourceStride;
                    int targetRow = y * targetStride;
                    for (int x = 0; x < width; x++)
                    {
                        int sourceIndex = sourceRow + x * 4;
                        int targetIndex = targetRow + x * 4;
                        int a = (int)(pixels[sourceIndex + 3] * alpha);
                        output[targetIndex] = (byte)(color.B * a / 255);
                        output[targetIndex + 1] = (byte)(color.G * a / 255);
                        output[targetIndex + 2] = (byte)(color.R * a / 255);
                        output[targetIndex + 3] = (byte)a;
                    }
                }
                Marshal.Copy(output, 0, targetData.Scan0, output.Length);
                bitmap.UnlockBits(targetData);
                result[level] = bitmap;
            }
            return result;
        }
        public void DrawDeathVignette(Graphics g, SizeF size, double age, float alpha)
        {
            float fade = 1f - Clamp01((float)(age / 0.85));
            int a = (int)(150 * fade * alpha);
            if (a <= 2) return;
            float band = Math.Min(150f, size.Height * 0.16f);
            RectangleF top = new RectangleF(0f, 0f, size.Width, band);
            RectangleF bottom = new RectangleF(0f, size.Height - band, size.Width, band);
            RectangleF left = new RectangleF(0f, 0f, band, size.Height);
            RectangleF right = new RectangleF(size.Width - band, 0f, band, size.Height);
            Color dark = Color.FromArgb(a, 150, 8, 12);
            Color clear = Color.FromArgb(0, 150, 8, 12);
            using (LinearGradientBrush brush = new LinearGradientBrush(top, dark, clear, 90f))
            {
                g.FillRectangle(brush, top);
            }
            using (LinearGradientBrush brush = new LinearGradientBrush(bottom, clear, dark, 90f))
            {
                g.FillRectangle(brush, bottom);
            }
            using (LinearGradientBrush brush = new LinearGradientBrush(left, dark, clear, 0f))
            {
                g.FillRectangle(brush, left);
            }
            using (LinearGradientBrush brush = new LinearGradientBrush(right, clear, dark, 0f))
            {
                g.FillRectangle(brush, right);
            }
        }

        public SizeF MeasureCallout(Graphics g, string text)
        {
            float width = MeasureSpaced(g, text, _callout, 3f) + 150f;
            float height = MeasureString(g, text, _callout).Height + 20f;
            return new SizeF(width, height);
        }

        public SizeF MeasureKillIcon(bool aircraft, float height)
        {
            return new SizeF(KillIconWidth(aircraft, height), height);
        }

        public void DrawEditFrame(Graphics g, RectangleF rect, string label)
        {
            DrawEditFrame(g, rect, label, false);
        }

        public void DrawEditFrame(Graphics g, RectangleF rect, string label, bool rightAlign)
        {
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(14, 255, 255, 255)))
            {
                g.FillRectangle(fill, rect);
            }
            using (Pen pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1.3f))
            {
                pen.DashStyle = DashStyle.Dash;
                pen.DashPattern = new float[] { 5f, 4f };
                g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
            }

            float textW = MeasureString(g, label, _label).Width + 14f;
            float textH = 22f;
            float labelY = rect.Top - textH - 4f;
            if (labelY < 4f) labelY = rect.Top + 4f;
            float labelX = rightAlign ? rect.Right - textW : rect.Left;
            RectangleF tab = new RectangleF(labelX, labelY, textW, textH);
            using (SolidBrush tabBrush = new SolidBrush(Color.FromArgb(215, 8, 10, 14)))
            {
                g.FillRectangle(tabBrush, tab);
            }
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
            {
                g.DrawString(label, _label, textBrush, tab.X + 7f, tab.Y + 4f, Typographic);
            }
        }

        public void DrawEditButton(Graphics g, RectangleF rect, string text, bool primary)
        {
            using (GraphicsPath path = Theme.RoundRect(rect, 8f))
            {
                if (primary)
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                    {
                        g.FillPath(fill, path);
                    }
                }
                else
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(190, 12, 16, 22)))
                    {
                        g.FillPath(fill, path);
                    }
                    using (Pen border = new Pen(Color.FromArgb(220, 255, 255, 255), 1.2f))
                    {
                        g.DrawPath(border, path);
                    }
                }
            }
            using (SolidBrush brush = new SolidBrush(primary ? Color.FromArgb(255, 16, 20, 28) : Color.FromArgb(255, 255, 255, 255)))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(text, _editButton, brush, rect, format);
            }
        }

        public void DrawEditHint(Graphics g, float centerX, float top, string text)
        {
            float textW = MeasureString(g, text, _hint).Width + 44f;
            float textH = 34f;
            RectangleF box = new RectangleF(centerX - textW / 2f, top, textW, textH);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(190, 8, 10, 14)))
            {
                g.FillRectangle(fill, box);
            }
            using (Pen line = new Pen(Color.FromArgb(220, 255, 255, 255), 2f))
            {
                g.DrawLine(line, box.Left, box.Top, box.Left, box.Bottom);
            }
            DrawSpaced(g, text, _hint, Color.FromArgb(245, 255, 255, 255), box.Left + 12f, box.Top + 7f, 0.6f, 1f, 0);
        }

        private static Bitmap LoadIcon(string name, out float aspect)
        {
            aspect = 0.65f;
            try
            {
                using (Stream stream = typeof(OverlayPainter).Assembly.GetManifestResourceStream(name))
                {
                    if (stream == null) return null;
                    using (Bitmap source = new Bitmap(stream))
                    {
                        // Pre-scale once: a ColorMatrix draw over the original
                        // 1.4 MP icon costs tens of ms, over this 300 px version
                        // it is a fraction of a millisecond.
                        int height = 160;
                        int width = Math.Max(1, (int)Math.Round(height * source.Width / (float)source.Height));
                        Bitmap small = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(small))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(source, new Rectangle(0, 0, width, height));
                        }
                        aspect = width / (float)height;
                        return small;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static PointF[] Offset(PointF[] points, float dx, float dy)
        {
            PointF[] copy = new PointF[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                copy[i] = new PointF(points[i].X + dx, points[i].Y + dy);
            }
            return copy;
        }

        private void DrawRight(Graphics g, string text, Font font, Color color, float right, float y, float alpha, float spacing, int shadowAlpha)
        {
            float width = spacing > 0f ? MeasureSpaced(g, text, font, spacing) : MeasureString(g, text, font).Width;
            float x = right - width;
            if (spacing > 0f) DrawSpaced(g, text, font, color, x, y, spacing, alpha, shadowAlpha);
            else DrawSpaced(g, text, font, color, x, y, 0f, alpha, shadowAlpha);
        }

        private static void DrawSpaced(Graphics g, string text, Font font, Color color, float x, float y, float spacing, float alpha, int shadowAlpha)
        {
            if (string.IsNullOrEmpty(text) || alpha <= 0.004f) return;
            if (shadowAlpha > 0)
            {
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb((int)(shadowAlpha * alpha), 0, 0, 0)))
                {
                    DrawSpacedCore(g, text, font, shadow, x + 1.5f, y + 2.5f, spacing);
                }
            }
            using (SolidBrush brush = new SolidBrush(color))
            {
                DrawSpacedCore(g, text, font, brush, x, y, spacing);
            }
        }

        private static void DrawSpacedCore(Graphics g, string text, Font font, Brush brush, float x, float y, float spacing)
        {
            float pen = x;
            for (int i = 0; i < text.Length; i++)
            {
                string character = text.Substring(i, 1);
                if (character == " ")
                {
                    pen += font.Size * 0.30f + spacing;
                    continue;
                }
                g.DrawString(character, font, brush, pen, y, Typographic);
                pen += MeasureCharWidth(g, character, font) + spacing;
            }
        }

        private static float MeasureSpaced(Graphics g, string text, Font font, float spacing)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float total = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                string character = text.Substring(i, 1);
                total += (character == " " ? font.Size * 0.30f : MeasureCharWidth(g, character, font)) + spacing;
            }
            return total;
        }

        private string FitSpaced(Graphics g, string text, Font font, float spacing, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (MeasureSpaced(g, text, font, spacing) <= maxWidth) return text;

            int low = 1;
            int high = text.Length - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                string candidate = text.Substring(0, mid).TrimEnd() + "\u2026";
                if (MeasureSpaced(g, candidate, font, spacing) <= maxWidth) low = mid;
                else high = mid - 1;
            }
            return text.Substring(0, Math.Max(1, low)).TrimEnd() + "\u2026";
        }

        private static readonly Dictionary<string, float> CharWidths = new Dictionary<string, float>(StringComparer.Ordinal);

        private static float MeasureCharWidth(Graphics g, string character, Font font)
        {
            string key = font.Name + "|" + font.Size + "|" + character;
            float width;
            if (CharWidths.TryGetValue(key, out width)) return width;
            width = g.MeasureString(character, font, new PointF(0f, 0f), Typographic).Width;
            CharWidths[key] = width;
            return width;
        }

        private static SizeF MeasureString(Graphics g, string text, Font font)
        {
            return g.MeasureString(text, font, new PointF(0f, 0f), Typographic);
        }

        private static StringFormat CreateFormat()
        {
            StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            format.Trimming = StringTrimming.None;
            format.HotkeyPrefix = HotkeyPrefix.None;
            return format;
        }

        private static Font MakeFont(string[] families, float size, FontStyle style)
        {
            for (int i = 0; i < families.Length; i++)
            {
                try
                {
                    Font font = new Font(families[i], size, style, GraphicsUnit.Pixel);
                    if (string.Equals(font.Name, families[i], StringComparison.OrdinalIgnoreCase)) return font;
                    font.Dispose();
                }
                catch { }
            }
            return new Font("Segoe UI", size, style, GraphicsUnit.Pixel);
        }

        private static string Upper(string value)
        {
            return string.IsNullOrEmpty(value) ? string.Empty : value.ToUpperInvariant();
        }

        private static Color Mul(Color color, float alpha)
        {
            if (alpha < 0f) alpha = 0f;
            if (alpha > 1f) alpha = 1f;
            return Color.FromArgb((int)(color.A * alpha), color.R, color.G, color.B);
        }

        private static bool HasRightBlock(OverlayCardData data)
        {
            return data.Points.Length > 0 || data.RightLabel.Length > 0;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        private static float EaseOut(float p)
        {
            float q = 1f - p;
            return 1f - q * q * q;
        }

        private static float EaseOutBack(float p)
        {
            float c = 1.70158f;
            float q = p - 1f;
            return 1f + (c + 1f) * q * q * q + c * q * q;
        }

        public void Dispose()
        {
            _title.Dispose();
            _sub.Dispose();
            _tag.Dispose();
            _tagSmall.Dispose();
            _points.Dispose();
            _right.Dispose();
            _callout.Dispose();
            _hint.Dispose();
            _label.Dispose();
            _editButton.Dispose();
            DisposeBuckets(_aircraftWhite);
            DisposeBuckets(_aircraftBlack);
            DisposeBuckets(_tankWhite);
            DisposeBuckets(_tankBlack);
        }

        private static void DisposeBuckets(Bitmap[] buckets)
        {
            if (buckets == null) return;
            for (int i = 0; i < buckets.Length; i++)
            {
                if (buckets[i] != null) buckets[i].Dispose();
            }
        }
    }
}
