using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Night2155
{
    public enum MascotCharacter { Bear, Cat, Chick }
    internal enum MascotExpression { Focused, Happy, Surprised, Stern, Sleep, Relieved }
    internal enum MascotPose { Sitting, Standing, Reaching, Crossed, StepLeft, StepRight, Raised }

    public static class MascotArt
    {
        public const string IconFileName = "OyasumiBear.ico";
        public static readonly Color Ink = Color.FromArgb(30, 48, 77);
        public static readonly Color Blue = Color.FromArgb(53, 91, 134);
        public static readonly Color Cream = Color.FromArgb(251, 246, 236);
        public static readonly Color Sky = Color.FromArgb(221, 234, 245);
        private static readonly Color Outline = Color.FromArgb(87, 56, 33);
        private static readonly Color Fur = Color.FromArgb(255, 241, 216);
        private static readonly Color White = Color.FromArgb(255, 251, 240);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr handle);

        public static string Name(MascotCharacter character)
        {
            switch (character)
            {
                case MascotCharacter.Cat: return "ねこさん";
                case MascotCharacter.Chick: return "ひよこさん";
                default: return "くまさん";
            }
        }

        public static void Draw(Graphics graphics, RectangleF area, MascotCharacter character, BroadcastKind kind)
        {
            GraphicsState state = Fit(graphics, area, 240, 224);
            if (kind == BroadcastKind.End)
            {
                using (GraphicsPath pillow = RoundBox(24, 109, 192, 95, 30))
                    Paint(graphics, pillow, Sky, Outline, 3.5f);
                Stroke(graphics, White, 3, 36, 138, 44, 126, 63, 120);
            }

            DrawPajamas(graphics);
            DrawHead(graphics, character, ExpressionFor(kind), character == MascotCharacter.Bear);
            if (kind == BroadcastKind.Overdue)
            {
                Paw(graphics, character, 31, 134);
                Paw(graphics, character, 168, 134);
                Stroke(graphics, Color.FromArgb(168, 53, 49), 4, 211, 35, 218, 32, 222, 23);
                Stroke(graphics, Color.FromArgb(168, 53, 49), 4, 223, 46, 231, 49, 234, 57);
            }
            else
            {
                DrawBlanket(graphics);
                Paw(graphics, character, 57, 155);
                Paw(graphics, character, 146, 155);
                if (kind == BroadcastKind.Advance)
                {
                    Color gold = Color.FromArgb(206, 145, 51);
                    Stroke(graphics, gold, 4, 27, 82, 19, 73);
                    Stroke(graphics, gold, 4, 21, 94, 10, 90);
                }
            }
            graphics.Restore(state);
        }

        public static void DrawPortrait(Graphics graphics, RectangleF area, MascotCharacter character, BroadcastKind kind)
        {
            GraphicsState state = Fit(graphics, area, 170, 154);
            graphics.TranslateTransform(-35, 0);
            DrawHead(graphics, character, ExpressionFor(kind), character == MascotCharacter.Bear);
            graphics.Restore(state);
        }

        public static Icon LoadIcon(string root)
        {
            string path = Path.Combine(root, IconFileName);
            if (File.Exists(path))
                return new Icon(path);
            using (Bitmap bitmap = IconBitmap(32))
            {
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon borrowed = Icon.FromHandle(handle))
                        return (Icon)borrowed.Clone();
                }
                finally { DestroyIcon(handle); }
            }
        }

        public static void SaveIcon(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64 };
            byte[][] images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bitmap = IconBitmap(sizes[i]))
                using (var bytes = new MemoryStream())
                {
                    bitmap.Save(bytes, ImageFormat.Png);
                    images[i] = bytes.ToArray();
                }
            }
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)images.Length);
                int offset = 6 + images.Length * 16;
                for (int i = 0; i < images.Length; i++)
                {
                    writer.Write((byte)sizes[i]);
                    writer.Write((byte)sizes[i]);
                    writer.Write((ushort)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write(images[i].Length);
                    writer.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images)
                    writer.Write(image);
            }
        }

        private static Bitmap IconBitmap(int size)
        {
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float padding = size / 24f;
                Ellipse(graphics, Ink, padding, padding, size - padding * 2, size - padding * 2);
                DrawPortrait(graphics, new RectangleF(size * .10f, size * .095f, size * .80f, size * .80f),
                    MascotCharacter.Bear, BroadcastKind.End);
            }
            return bitmap;
        }

        private static GraphicsState Fit(Graphics graphics, RectangleF area, float width, float height)
        {
            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(area.Width / width, area.Height / height);
            graphics.TranslateTransform(area.Left + (area.Width - width * scale) / 2,
                area.Top + (area.Height - height * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            return state;
        }

        private static MascotExpression ExpressionFor(BroadcastKind kind)
        {
            return kind == BroadcastKind.End ? MascotExpression.Sleep :
                (kind == BroadcastKind.Overdue ? MascotExpression.Stern : MascotExpression.Happy);
        }

        internal static void DrawActor(Graphics graphics, RectangleF area, MascotCharacter character,
            MascotExpression expression, MascotPose pose, bool cap = false)
        {
            GraphicsState state = Fit(graphics, area, 240, 230);
            if (pose != MascotPose.Sitting && pose != MascotPose.Reaching)
            {
                int left = pose == MascotPose.StepLeft ? 67 : 78;
                int right = pose == MascotPose.StepRight ? 135 : 123;
                Ellipse(graphics, Fur, left, pose == MascotPose.StepRight ? 192 : 198, 36, 27, Outline, 3);
                Ellipse(graphics, Fur, right, pose == MascotPose.StepLeft ? 192 : 198, 36, 27, Outline, 3);
            }
            DrawPajamas(graphics);
            DrawHead(graphics, character, expression, cap);
            switch (pose)
            {
                case MascotPose.Reaching:
                    Stroke(graphics, Outline, 22, 149, 162, 168, 168, 190, 148);
                    Stroke(graphics, Blue, 16, 149, 162, 168, 168, 190, 148);
                    Paw(graphics, character, 177, 132);
                    break;
                case MascotPose.Crossed:
                    Stroke(graphics, Outline, 20, 75, 162, 99, 181, 149, 173);
                    Stroke(graphics, Blue, 14, 75, 162, 99, 181, 149, 173);
                    Stroke(graphics, Outline, 20, 166, 161, 142, 183, 94, 174);
                    Stroke(graphics, Blue, 14, 166, 161, 142, 183, 94, 174);
                    Paw(graphics, character, 80, 159);
                    break;
                case MascotPose.Raised:
                    Paw(graphics, character, 42, 145);
                    Paw(graphics, character, 158, 145);
                    break;
                case MascotPose.StepLeft:
                    Paw(graphics, character, 58, 165);
                    Paw(graphics, character, 143, 151);
                    break;
                case MascotPose.StepRight:
                    Paw(graphics, character, 57, 151);
                    Paw(graphics, character, 142, 165);
                    break;
                default:
                    Paw(graphics, character, 61, 160);
                    Paw(graphics, character, 139, 160);
                    break;
            }
            graphics.Restore(state);
        }

        internal static void DrawBedtime(Graphics graphics, RectangleF area, MascotCharacter character,
            bool tucked, bool breathing)
        {
            GraphicsState state = Fit(graphics, area, 240, 224);
            using (GraphicsPath pillow = RoundBox(24, 109, 192, 95, 30))
                Paint(graphics, pillow, Sky, Outline, 3.5f);
            Stroke(graphics, White, 3, 39, 136, 46, 126, 65, 121);
            DrawPajamas(graphics);
            GraphicsState head = graphics.Save();
            if (tucked) graphics.TranslateTransform(0, 8);
            DrawHead(graphics, character, tucked ? MascotExpression.Sleep : MascotExpression.Focused, true);
            graphics.Restore(head);
            if (breathing) graphics.TranslateTransform(0, -2);
            DrawBlanket(graphics);
            Paw(graphics, character, 57, 155);
            Paw(graphics, character, 146, 155);
            graphics.Restore(state);
        }

        private static void DrawHead(Graphics graphics, MascotCharacter character, MascotExpression expression, bool cap)
        {
            if (character == MascotCharacter.Bear)
            {
                Ellipse(graphics, Fur, 43, 43, 43, 43, Outline, 4);
                Ellipse(graphics, Fur, 155, 43, 43, 43, Outline, 4);
                Ellipse(graphics, Color.FromArgb(239, 202, 166), 51, 51, 26, 25);
                Ellipse(graphics, Color.FromArgb(239, 202, 166), 163, 51, 26, 25);
            }

            using (var head = new GraphicsPath())
            {
                if (character == MascotCharacter.Cat)
                {
                    head.AddBezier(48, 103, 47, 84, 49, 57, 56, 41);
                    head.AddBezier(56, 41, 61, 33, 81, 48, 92, 60);
                    head.AddBezier(92, 60, 106, 55, 134, 55, 148, 60);
                    head.AddBezier(148, 60, 159, 48, 179, 33, 184, 41);
                    head.AddBezier(184, 41, 191, 57, 193, 84, 192, 103);
                }
                else
                {
                    head.AddBezier(48, 103, 48, 71, 79, 50, 120, 50);
                    head.AddBezier(120, 50, 161, 50, 192, 71, 192, 103);
                }
                head.AddBezier(192, 103, 193, 136, 166, 151, 120, 151);
                head.AddBezier(120, 151, 74, 151, 47, 136, 48, 103);
                head.CloseFigure();
                Paint(graphics, head, character == MascotCharacter.Chick ? Color.FromArgb(255, 245, 209) : Fur, Outline, 4);
            }

            if (character == MascotCharacter.Cat)
            {
                Color stripe = Color.FromArgb(219, 158, 87);
                Stroke(graphics, stripe, 4, 112, 59, 112, 67);
                Stroke(graphics, stripe, 4, 126, 59, 126, 68);
                Stroke(graphics, Outline, 2.5f, 42, 111, 57, 114);
                Stroke(graphics, Outline, 2.5f, 42, 123, 58, 120);
                Stroke(graphics, Outline, 2.5f, 198, 111, 183, 114);
                Stroke(graphics, Outline, 2.5f, 198, 123, 182, 120);
            }
            if (cap)
                DrawCap(graphics);
            if (character == MascotCharacter.Chick)
                Curve(graphics, Outline, 3, 117, 50, 112, 43, 120, 42, 123, 46);

            DrawExpression(graphics, character, expression);
        }

        internal static void DrawLooseCap(Graphics graphics, RectangleF area)
        {
            GraphicsState state = Fit(graphics, area, 122, 72);
            graphics.TranslateTransform(-93, -7);
            DrawCap(graphics);
            graphics.Restore(state);
        }

        private static void DrawCap(Graphics graphics)
        {
            using (var cap = new GraphicsPath())
            {
                cap.AddBezier(96, 62, 116, 34, 126, 10, 145, 11);
                cap.AddBezier(145, 11, 165, 11, 184, 30, 204, 37);
                cap.AddLine(204, 37, 176, 46);
                cap.AddLine(176, 46, 164, 74);
                cap.CloseFigure();
                Paint(graphics, cap, Blue, Outline, 3.5f);
                GraphicsState state = graphics.Save();
                graphics.SetClip(cap, CombineMode.Intersect);
                for (int y = 30; y < 170; y += 16)
                    Stroke(graphics, Sky, 6, 89, y, 204, y - 56);
                graphics.Restore(state);
                using (var pen = Pen(Outline, 3.5f))
                    graphics.DrawPath(pen, cap);
            }
            Ellipse(graphics, White, 192, 26, 20, 20, Outline, 3);
        }

        private static void DrawExpression(Graphics graphics, MascotCharacter character, MascotExpression expression)
        {
            Color cheeks = Color.FromArgb(238, 178, 156);
            Ellipse(graphics, cheeks, 65, 115, 19, 8);
            Ellipse(graphics, cheeks, 156, 115, 19, 8);
            if (expression == MascotExpression.Sleep)
            {
                Curve(graphics, Outline, 3.5f, 78, 98, 83, 108, 91, 108, 97, 98);
                Curve(graphics, Outline, 3.5f, 143, 98, 149, 108, 157, 108, 162, 98);
            }
            else if (expression == MascotExpression.Relieved)
            {
                Curve(graphics, Outline, 3.5f, 78, 103, 83, 94, 91, 94, 97, 103);
                Curve(graphics, Outline, 3.5f, 143, 103, 149, 94, 157, 94, 162, 103);
            }
            else
            {
                float eye = expression == MascotExpression.Surprised ? 14 : 10;
                Ellipse(graphics, Outline, 88 - eye/2, 96, eye, 13);
                Ellipse(graphics, Outline, 152 - eye/2, 96, eye, 13);
                Ellipse(graphics, White, 85, 97, 3, 3);
                Ellipse(graphics, White, 149, 97, 3, 3);
                if (expression == MascotExpression.Stern)
                {
                    Stroke(graphics, Outline, 4.5f, 80, 89, 94, 96);
                    Stroke(graphics, Outline, 4.5f, 146, 96, 160, 89);
                }
                else if (expression == MascotExpression.Surprised)
                {
                    Curve(graphics, Outline, 2.7f, 80, 89, 84, 85, 89, 85, 95, 89);
                    Curve(graphics, Outline, 2.7f, 145, 89, 151, 85, 156, 85, 161, 89);
                }
            }
            if (character == MascotCharacter.Chick)
            {
                bool open = expression == MascotExpression.Surprised || expression == MascotExpression.Stern;
                Ellipse(graphics, Color.FromArgb(246, 176, 63), 108, 109, 24, open ? 22 : 17,
                    Color.FromArgb(173, 93, 31), 2.5f);
                if (open) Ellipse(graphics, Outline, 116, 117, 8, 8);
                else Stroke(graphics, Color.FromArgb(173, 93, 31), 2, 111, 118, 120, 120, 129, 118);
            }
            else
            {
                Ellipse(graphics, Outline, 114, 109, 12, 8);
                if (expression == MascotExpression.Surprised || expression == MascotExpression.Stern)
                    Ellipse(graphics, Color.FromArgb(226, 143, 122), 112, 120, 16, 13, Outline, 2.7f);
                else if (expression == MascotExpression.Happy || expression == MascotExpression.Relieved)
                    Curve(graphics, Outline, 2.5f, 111, 121, 116, 127, 124, 127, 129, 121);
            }
        }

        private static void DrawPajamas(Graphics graphics)
        {
            using (var body = new GraphicsPath())
            {
                body.AddBezier(63, 211, 67, 171, 75, 141, 120, 141);
                body.AddBezier(120, 141, 166, 141, 174, 174, 178, 211);
                body.CloseFigure();
                Paint(graphics, body, Blue, Outline, 4);
            }
            Curve(graphics, White, 2.5f, 96, 148, 100, 164, 112, 171, 120, 156);
            Curve(graphics, White, 2.5f, 120, 156, 129, 171, 140, 164, 144, 148);
            Ellipse(graphics, White, 117, 171, 6, 6);
            Ellipse(graphics, White, 117, 184, 6, 6);
            Stroke(graphics, Sky, 2.5f, 80, 177, 75, 197);
            Stroke(graphics, Sky, 2.5f, 160, 177, 165, 197);
        }

        private static void DrawBlanket(Graphics graphics)
        {
            using (var blanket = new GraphicsPath())
            {
                blanket.AddBezier(16, 219, 24, 177, 47, 170, 120, 170);
                blanket.AddBezier(120, 170, 193, 170, 216, 177, 224, 219);
                blanket.CloseFigure();
                Paint(graphics, blanket, White, Outline, 4);
                GraphicsState state = graphics.Save();
                graphics.SetClip(blanket, CombineMode.Intersect);
                using (var brush = new SolidBrush(Color.FromArgb(93, 90, 143, 191)))
                {
                    for (int x = 20; x < 225; x += 28)
                        graphics.FillRectangle(brush, x, 165, 14, 60);
                    for (int y = 179; y < 225; y += 24)
                        graphics.FillRectangle(brush, 12, y, 220, 12);
                }
                graphics.Restore(state);
                using (var pen = Pen(Outline, 4))
                    graphics.DrawPath(pen, blanket);
            }
        }

        private static void Paw(Graphics graphics, MascotCharacter character, int x, int y)
        {
            Ellipse(graphics, character == MascotCharacter.Chick ? Color.FromArgb(255, 219, 135) : Fur,
                x, y, 40, 28, Outline, 3.2f);
        }

        private static GraphicsPath RoundBox(float x, float y, float width, float height, float radius)
        {
            float corner = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(x, y, corner, corner, 180, 90);
            path.AddArc(x + width - corner, y, corner, corner, 270, 90);
            path.AddArc(x + width - corner, y + height - corner, corner, corner, 0, 90);
            path.AddArc(x, y + height - corner, corner, corner, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Pen Pen(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        private static void Paint(Graphics graphics, GraphicsPath path, Color fill, Color outline, float width)
        {
            using (var brush = new SolidBrush(fill))
                graphics.FillPath(brush, path);
            using (var pen = Pen(outline, width))
                graphics.DrawPath(pen, path);
        }

        private static void Ellipse(Graphics graphics, Color color, float x, float y, float width, float height,
            Color outline = default(Color), float stroke = 0)
        {
            using (var brush = new SolidBrush(color))
                graphics.FillEllipse(brush, x, y, width, height);
            if (stroke > 0)
                using (var pen = Pen(outline, stroke))
                    graphics.DrawEllipse(pen, x, y, width, height);
        }

        private static void Curve(Graphics graphics, Color color, float width,
            float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4)
        {
            using (var pen = Pen(color, width))
                graphics.DrawBezier(pen, x1, y1, x2, y2, x3, y3, x4, y4);
        }

        private static void Stroke(Graphics graphics, Color color, float width, params float[] points)
        {
            var path = new PointF[points.Length / 2];
            for (int i = 0; i < path.Length; i++)
                path[i] = new PointF(points[i * 2], points[i * 2 + 1]);
            using (var pen = Pen(color, width))
                graphics.DrawLines(pen, path);
        }
    }
}
