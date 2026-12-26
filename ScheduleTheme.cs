using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Night2155
{
    internal static class ScheduleTheme
    {
        public static Color Background { get { return SystemInformation.HighContrast ? SystemColors.Control : MascotArt.Cream; } }
        public static Color Input { get { return SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(255, 254, 251); } }
        public static Color Text { get { return SystemInformation.HighContrast ? SystemColors.ControlText : MascotArt.Ink; } }
        public static Color Primary { get { return SystemInformation.HighContrast ? SystemColors.Highlight : MascotArt.Blue; } }
        public static Color PrimaryText { get { return SystemInformation.HighContrast ? SystemColors.HighlightText : Color.White; } }
        public static Color SoftBlue { get { return SystemInformation.HighContrast ? SystemColors.Control : MascotArt.Sky; } }
        public static Color Hover { get { return SystemInformation.HighContrast ? SystemColors.Control : Color.FromArgb(197, 218, 238); } }
        public static Color Line { get { return SystemInformation.HighContrast ? SystemColors.ControlText : Color.FromArgb(146, 172, 198); } }

        public static void PaintBox(Graphics graphics, Rectangle bounds, int radius, Color fill, Color? outline = null)
        {
            if (bounds.Width <= 1 || bounds.Height <= 1) return;
            using (var shape = new GraphicsPath())
            using (var brush = new SolidBrush(fill))
            {
                int size = Math.Min(radius * 2, Math.Min(bounds.Width - 1, bounds.Height - 1));
                int right = bounds.Right - size - 1;
                int bottom = bounds.Bottom - size - 1;
                shape.AddArc(bounds.Left, bounds.Top, size, size, 180, 90);
                shape.AddArc(right, bounds.Top, size, size, 270, 90);
                shape.AddArc(right, bottom, size, size, 0, 90);
                shape.AddArc(bounds.Left, bottom, size, size, 90, 90);
                shape.CloseFigure();
                SmoothingMode previous = graphics.SmoothingMode;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(brush, shape);
                if (outline.HasValue)
                    using (var pen = new Pen(outline.Value)) graphics.DrawPath(pen, shape);
                graphics.SmoothingMode = previous;
            }
        }

        public static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds, Color color, bool left = false)
        {
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat {
                Alignment = left ? StringAlignment.Near : StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            })
                graphics.DrawString(text, font, brush, bounds, format);
        }

        public static void DrawFocus(Graphics graphics, Rectangle bounds, Color foreground)
        {
            using (var pen = new Pen(foreground) { DashStyle = DashStyle.Dot })
                graphics.DrawRectangle(pen, Rectangle.Inflate(bounds, -5, -4));
        }

        public static void PaintBackground(Graphics graphics, Rectangle bounds, Color background)
        {
            using (var brush = new SolidBrush(background)) graphics.FillRectangle(brush, bounds);
        }
    }

    // Keep standard focus, keyboard and accessibility behavior for the interactive controls.
    internal enum ScheduleButtonKind { Outline, Primary, Play }
    internal sealed class ScheduleButton : Button
    {
        private readonly ScheduleButtonKind kind;

        public ScheduleButton(string label, int width, ScheduleButtonKind kind)
        {
            this.kind = kind;
            Text = label;
            Size = new Size(width, 33);
            Margin = new Padding(0, 0, 6, 0);
            BackColor = ScheduleTheme.Background;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.DoubleBuffer, false);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ScheduleTheme.PaintBackground(e.Graphics, ClientRectangle, BackColor);
            bool primary = kind == ScheduleButtonKind.Primary;
            bool play = kind == ScheduleButtonKind.Play;
            bool hover = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            Color fill = primary ? ScheduleTheme.Primary : hover ? ScheduleTheme.Hover : play ? ScheduleTheme.SoftBlue : ScheduleTheme.Input;
            Color ink = !Enabled ? SystemColors.GrayText : primary ? ScheduleTheme.PrimaryText : ScheduleTheme.Text;
            Color? outline = play && !SystemInformation.HighContrast ? (Color?)null : ScheduleTheme.Line;
            int radius = play ? Height / 2 : 8;
            ScheduleTheme.PaintBox(e.Graphics, ClientRectangle, radius, fill, outline);

            Rectangle text = ClientRectangle;
            if (play)
            {
                int y = Height / 2;
                int x = Math.Max(9, Width / 12);
                int arrow = Math.Max(5, Height / 6);
                using (var brush = new SolidBrush(ink))
                    e.Graphics.FillPolygon(brush, new[] { new Point(x, y - arrow), new Point(x, y + arrow), new Point(x + arrow + 2, y) });
                text.X += x + arrow + 6;
                text.Width -= text.X + 5;
            }
            ScheduleTheme.DrawText(e.Graphics, Text, Font, text, ink);
            if (Focused && ShowFocusCues) ScheduleTheme.DrawFocus(e.Graphics, ClientRectangle, ink);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    internal sealed class ScheduleCheckBox : CheckBox
    {
        private readonly bool day;

        public ScheduleCheckBox(string label, bool selected, bool day = false)
        {
            this.day = day;
            Text = label;
            Checked = selected;
            BackColor = ScheduleTheme.Background;
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.DoubleBuffer, false);
            Cursor = Cursors.Hand;
            Margin = day ? new Padding(0, 0, 3, 0) : new Padding(0, 1, 8, 1);
            Padding = day ? new Padding(0) : new Padding(9, 3, 2, 3);
            Size = new Size(29, 28);
            AutoSize = !day;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ScheduleTheme.PaintBackground(e.Graphics, ClientRectangle, BackColor);
            Color fill = Checked ? ScheduleTheme.Primary : ScheduleTheme.Input;
            Color ink = Checked ? ScheduleTheme.PrimaryText : ScheduleTheme.Text;
            Rectangle bounds = ClientRectangle;
            if (day)
            {
                ScheduleTheme.PaintBox(e.Graphics, bounds, 6, fill, ScheduleTheme.Line);
                ScheduleTheme.DrawText(e.Graphics, Text, Font, bounds, ink);
            }
            else
            {
                int side = Math.Min(Height - 4, Font.Height + 2);
                var mark = new Rectangle(1, (Height - side) / 2, side, side);
                ScheduleTheme.PaintBox(e.Graphics, mark, 4, fill, ScheduleTheme.Line);
                if (Checked)
                {
                    using (var pen = new Pen(ink, Math.Max(1.6f, side / 8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        e.Graphics.DrawLines(pen, new[] {
                            new PointF(mark.X + side * .25f, mark.Y + side * .48f),
                            new PointF(mark.X + side * .43f, mark.Y + side * .66f),
                            new PointF(mark.X + side * .75f, mark.Y + side * .33f)
                        });
                    }
                }
                var text = new Rectangle(mark.Right + 5, 0, Math.Max(1, Width - mark.Right - 5), Height);
                ScheduleTheme.DrawText(e.Graphics, Text, Font, text, ScheduleTheme.Text, true);
            }
            if (Focused && ShowFocusCues)
                ScheduleTheme.DrawFocus(e.Graphics, bounds, day ? ink : ScheduleTheme.Text);
        }
    }

    internal sealed class SchedulePanel : Panel
    {
        public Color FillColor { get; set; }

        public SchedulePanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            BackColor = ScheduleTheme.Background;
            FillColor = ScheduleTheme.Background;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            ScheduleTheme.PaintBackground(e.Graphics, ClientRectangle, BackColor);
            ScheduleTheme.PaintBox(e.Graphics, ClientRectangle, 10, FillColor, ScheduleTheme.Line);
        }
    }
}
