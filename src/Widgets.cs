using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WtKillSounds
{
    internal enum ButtonKind
    {
        Primary,
        Secondary
    }

    internal sealed class FlatButton : Control
    {
        public ButtonKind Kind = ButtonKind.Primary;
        public Color Backdrop = Theme.Bg;
        private bool _hover;
        private bool _down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            Font = Theme.Button;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _down = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush backdrop = new SolidBrush(Backdrop))
            {
                g.FillRectangle(backdrop, ClientRectangle);
            }
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

            Color fill;
            Color border;
            Color text;
            if (!Enabled)
            {
                fill = Theme.Secondary;
                border = Theme.CardBorder;
                text = Theme.Faint;
            }
            else if (Kind == ButtonKind.Primary)
            {
                fill = _down ? Theme.AccentDown : (_hover ? Theme.AccentHover : Theme.Accent);
                border = fill;
                text = Color.White;
            }
            else
            {
                fill = _hover ? Theme.Secondary : Theme.Card;
                border = _hover ? Color.FromArgb(0x3C, 0x46, 0x59) : Theme.FieldBorder;
                text = Theme.Text;
            }

            using (GraphicsPath path = Theme.RoundRect(rect, 10f))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            Theme.DrawText(g, Text, Font, text, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;
        public string Caption = string.Empty;
        public Color Backdrop = Theme.Card;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            Font = Theme.Body;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public int PillWidth
        {
            get { return 42; }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush backdrop = new SolidBrush(Backdrop))
            {
                g.FillRectangle(backdrop, ClientRectangle);
            }

            int pillW = PillWidth;
            int pillH = 24;
            int top = (Height - pillH) / 2;
            RectangleF pill = new RectangleF(0.5f, top + 0.5f, pillW - 1f, pillH - 1f);

            using (GraphicsPath path = Theme.RoundRect(pill, pillH / 2f))
            using (SolidBrush brush = new SolidBrush(_checked ? Theme.Accent : Color.FromArgb(0x2A, 0x31, 0x40)))
            {
                g.FillPath(brush, path);
            }

            float knob = 18f;
            float knobX = _checked ? pill.Right - knob - 3f : pill.Left + 3f;
            using (SolidBrush knobBrush = new SolidBrush(_checked ? Color.White : Color.FromArgb(0xC9, 0xD2, 0xE0)))
            {
                g.FillEllipse(knobBrush, knobX, top + 3f, knob, knob);
            }

            Rectangle captionRect = new Rectangle(pillW + 10, 0, Width - pillW - 10, Height);
            Theme.DrawText(g, Caption, Font, _checked ? Theme.Text : Theme.Muted, captionRect,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class VolumeSlider : Control
    {
        private int _value = 80;
        private bool _dragging;
        public Color Backdrop = Theme.Card;
        public event EventHandler ValueCommitted;

        public VolumeSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int next = Math.Max(0, Math.Min(100, value));
                if (next == _value) return;
                _value = next;
                Invalidate();
            }
        }

        private void SetFromX(int x)
        {
            float usable = Math.Max(1f, Width - 16f);
            float ratio = (x - 8f) / usable;
            Value = (int)Math.Round(ratio * 100f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _dragging = true;
            SetFromX(e.X);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) SetFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                if (ValueCommitted != null) ValueCommitted(this, EventArgs.Empty);
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush backdrop = new SolidBrush(Backdrop))
            {
                g.FillRectangle(backdrop, ClientRectangle);
            }

            float trackH = 6f;
            float trackY = (Height - trackH) / 2f;
            RectangleF track = new RectangleF(8f, trackY, Width - 16f, trackH);
            Color trackColor = Enabled ? Color.FromArgb(0x2A, 0x31, 0x40) : Color.FromArgb(0x1B, 0x21, 0x2B);
            Color fillColor = Enabled ? Theme.Accent : Color.FromArgb(0x33, 0x3D, 0x4C);
            Color knobColor = Enabled ? Color.White : Color.FromArgb(0x5D, 0x68, 0x79);
            using (GraphicsPath path = Theme.RoundRect(track, trackH / 2f))
            using (SolidBrush brush = new SolidBrush(trackColor))
            {
                g.FillPath(brush, path);
            }

            float ratio = _value / 100f;
            float fillW = track.Width * ratio;
            if (fillW > 0.5f)
            {
                RectangleF filled = new RectangleF(track.X, track.Y, Math.Max(trackH, fillW), trackH);
                using (GraphicsPath path = Theme.RoundRect(filled, trackH / 2f))
                using (SolidBrush brush = new SolidBrush(fillColor))
                {
                    g.FillPath(brush, path);
                }
            }

            float knobX = track.X + track.Width * ratio;
            float knobSize = 16f;
            RectangleF knob = new RectangleF(knobX - knobSize / 2f, (Height - knobSize) / 2f, knobSize, knobSize);
            using (SolidBrush ring = new SolidBrush(Theme.Card))
            {
                g.FillEllipse(ring, knob.X - 2f, knob.Y - 2f, knobSize + 4f, knobSize + 4f);
            }
            using (SolidBrush knobBrush = new SolidBrush(knobColor))
            {
                g.FillEllipse(knobBrush, knob);
            }
        }
    }

    internal sealed class InputBox : TextBox
    {
        public InputBox()
        {
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Field;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            Multiline = true;
            WordWrap = false;
            ScrollBars = ScrollBars.None;
            ShortcutsEnabled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
    }
}
