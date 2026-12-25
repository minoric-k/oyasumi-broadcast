using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Night2155
{
    internal static class BroadcastSceneArt
    {
        private static readonly Color Line = Color.FromArgb(94, 65, 49);
        private static readonly Color Parchment = Color.FromArgb(250, 241, 225);
        private static readonly Color Gold = Color.FromArgb(223, 159, 65);
        private static readonly Color Navy = MascotArt.Ink;
        private static readonly Color Blue = MascotArt.Blue;
        private static readonly Color Sky = MascotArt.Sky;
        private static readonly Color White = Color.FromArgb(255, 251, 240);
        private static readonly int[] WalkCenters = { 216, 252, 289, 324 };
        private static readonly int[] RunCenters = { 216, 249, 287, 325 };

        public static void Draw(Graphics g, RectangleF bounds, MascotCharacter mascot, BroadcastKind kind,
            StoryFrame frame, int clockMinutes)
        {
            GraphicsState state = g.Save();
            float scale = Math.Min(bounds.Width / 520, bounds.Height / 224);
            g.TranslateTransform(bounds.Left + (bounds.Width-520*scale)/2, bounds.Top + (bounds.Height-224*scale)/2);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color backdrop = kind == BroadcastKind.End ? Color.FromArgb(235, 237, 242) :
                (kind == BroadcastKind.Overdue ? Color.FromArgb(255, 242, 206) : Parchment);
            Box(g, 3, 3, 514, 218, 17, backdrop, Color.FromArgb(213, 192, 160), 2);
            Stroke(g, Color.FromArgb(210, 190, 163), 2, 20, 204, 500, 204);
            switch (kind)
            {
                case BroadcastKind.Advance:
                    DrawAdvance(g, mascot, frame, clockMinutes);
                    break;
                case BroadcastKind.Overdue:
                    DrawOverdue(g, mascot, frame);
                    break;
                default:
                    DrawEnd(g, mascot, frame, clockMinutes);
                    break;
            }
            g.Restore(state);
        }

        private static void DrawAdvance(Graphics g, MascotCharacter mascot, StoryFrame frame, int clockMinutes)
        {
            StoryScene scene = frame.Scene;
            MascotExpression face = MascotExpression.Focused;
            MascotPose pose = MascotPose.Sitting;
            if (scene == StoryScene.Playing) face = MascotExpression.Happy;
            if (scene == StoryScene.Clock || scene == StoryScene.Surprised) face = MascotExpression.Surprised;
            if (scene == StoryScene.Saved || scene == StoryScene.Relieved) face = MascotExpression.Relieved;
            if (scene == StoryScene.Relieved) pose = MascotPose.Raised;
            Actor(g, mascot, 244, 24, 192, face, pose);
            Box(g, 128, 176, 232, 22, 9, Color.FromArgb(214, 174, 128), Line, 3);
            Device(g, 200, 135, 87, false, scene == StoryScene.Saving);
            if (scene == StoryScene.Playing || scene == StoryScene.Saving)
            {
                Circle(g, White, 200, 154 + frame.Step * 5, 9, Line, 2);
                Circle(g, White, 274, 154 - frame.Step * 5, 9, Line, 2);
            }
            if (scene == StoryScene.Clock || scene == StoryScene.Surprised)
                Clock(g, 370, 50, 26, clockMinutes);
            if (scene == StoryScene.SaveCue || scene == StoryScene.Saving)
                Save(g, 370, 55, 43);
            if (scene == StoryScene.Saving)
            {
                Circle(g, White, 258, 160 + frame.Step * 7, 9, Line, 2);
                if (frame.Step == 1) Rays(g, 292, 154, Gold);
            }
            if (scene == StoryScene.Saved || scene == StoryScene.Relieved)
                Check(g, 372, 56, 27);
            if (scene == StoryScene.Surprised) Rays(g, 310, 62, Gold);
        }

        private static void DrawEnd(Graphics g, MascotCharacter mascot, StoryFrame frame, int clockMinutes)
        {
            StoryScene scene = frame.Scene;
            bool off = scene >= StoryScene.ScreenOff;
            DrawBedFrame(g);
            Desk(g, off);
            switch (scene)
            {
                case StoryScene.Desk:
                case StoryScene.DeskClock:
                    Actor(g, mascot, 103, 65, 148, scene == StoryScene.DeskClock ?
                        MascotExpression.Surprised : MascotExpression.Focused, MascotPose.Sitting);
                    if (scene == StoryScene.Desk) Circle(g, White, 140 + frame.Step * 5, 157, 7, Line, 2);
                    if (scene == StoryScene.DeskClock) Clock(g, 234, 45, 25, clockMinutes);
                    break;
                case StoryScene.ReachPower:
                case StoryScene.PressPower:
                    Actor(g, mascot, scene == StoryScene.PressPower ? 117 : 110, 60, 154,
                        MascotExpression.Focused, MascotPose.Reaching);
                    Power(g, 193, 102, 12, White);
                    if (scene == StoryScene.PressPower)
                    {
                        Circle(g, White, 200, 146, 8, Line, 2);
                        Rays(g, 215, 120, Gold);
                    }
                    break;
                case StoryScene.ScreenOff:
                    Actor(g, mascot, 112, 65, 148, MascotExpression.Relieved, MascotPose.Sitting);
                    break;
                case StoryScene.Stand:
                    Actor(g, mascot, 112, 39, 179, MascotExpression.Focused, MascotPose.Standing);
                    break;
                case StoryScene.Walk:
                    Actor(g, mascot, WalkCenters[frame.Step], 38, 179, MascotExpression.Happy,
                        frame.Step % 2 == 0 ? MascotPose.StepLeft : MascotPose.StepRight);
                    break;
                case StoryScene.TakeCap:
                    Actor(g, mascot, 338, 38, 179, MascotExpression.Happy, MascotPose.Reaching);
                    MascotArt.DrawLooseCap(g, new RectangleF(386, 116, 82, 49));
                    break;
                case StoryScene.AtBed:
                case StoryScene.Tuck:
                case StoryScene.Sleep:
                    MascotArt.DrawBedtime(g, new RectangleF(307, 60, 193, 143), mascot,
                        scene != StoryScene.AtBed, frame.Step == 2);
                    if (scene == StoryScene.Sleep) QuietStars(g, 461, 59, Color.FromArgb(235, 237, 242));
                    break;
            }
        }

        private static void DrawOverdue(Graphics g, MascotCharacter mascot, StoryFrame frame)
        {
            StoryScene scene = frame.Scene;
            DrawBedFrame(g);
            Box(g, 119, 185, 121, 13, 6, Color.FromArgb(214, 174, 128), Line, 3);
            bool off = scene >= StoryScene.LateOff;
            Device(g, 148, 155, 69, off, false);

            if (scene != StoryScene.LatePlaying)
            {
                bool calm = scene == StoryScene.SafeSleep && frame.Step != 0;
                Actor(g, mascot, calm ? 302 : (scene == StoryScene.GuardianArrives ? 58 : 78),
                    calm ? 56 : 30, calm ? 136 : 185,
                    calm ? MascotExpression.Relieved : MascotExpression.Stern,
                    calm ? MascotPose.Standing : MascotPose.Crossed);
                if (scene == StoryScene.GuardianCrossed)
                {
                    Stroke(g, Color.FromArgb(174, 75, 62), 3, 125, 57, 135, 50);
                    Stroke(g, Color.FromArgb(174, 75, 62), 3, 129, 66, 141, 64);
                }
            }
            switch (scene)
            {
                case StoryScene.LatePlaying:
                case StoryScene.GuardianArrives:
                case StoryScene.GuardianCrossed:
                case StoryScene.LateSurprise:
                    Actor(g, mascot, 177, 72, 132, scene == StoryScene.LateSurprise ?
                        MascotExpression.Surprised : MascotExpression.Focused, MascotPose.Sitting);
                    Device(g, 148, 155, 69, false, false);
                    if (scene == StoryScene.LateSurprise) Rays(g, 214, 106, Blue);
                    break;
                case StoryScene.LatePower:
                    Actor(g, mascot, 173, 72, 135, MascotExpression.Focused, MascotPose.Reaching);
                    Device(g, 148, 155, 69, false, false);
                    Power(g, 180, 171, 8, White);
                    Circle(g, White, 210, 176, 7, Line, 2);
                    break;
                case StoryScene.LateOff:
                    Actor(g, mascot, 178, 74, 134, MascotExpression.Focused, MascotPose.Standing);
                    Device(g, 148, 155, 69, true, false);
                    break;
                case StoryScene.Run:
                    int center = RunCenters[frame.Step];
                    Actor(g, mascot, center, 78, 137, MascotExpression.Surprised,
                        frame.Step % 2 == 0 ? MascotPose.StepLeft : MascotPose.StepRight);
                    Stroke(g, Color.FromArgb(110, 136, 164), 2, center-59, 174, center-42, 174);
                    Stroke(g, Color.FromArgb(110, 136, 164), 2, center-63, 182, center-49, 182);
                    break;
                case StoryScene.HurryToBed:
                case StoryScene.SafeSleep:
                    MascotArt.DrawBedtime(g, new RectangleF(322, 75, 173, 128), mascot,
                        scene == StoryScene.SafeSleep, frame.Step == 2);
                    if (scene == StoryScene.SafeSleep) QuietStars(g, 462, 68, Color.FromArgb(255, 242, 206));
                    break;
            }
        }

        private static void Actor(Graphics g, MascotCharacter mascot, float x, float y, float height,
            MascotExpression face, MascotPose pose)
        {
            float width = height * 240 / 230;
            MascotArt.DrawActor(g, new RectangleF(x - width/2, y, width, height), mascot, face, pose);
        }

        private static void Desk(Graphics g, bool off)
        {
            Box(g, 56, 111, 49, 64, 12, Color.FromArgb(187, 165, 151), Line, 3);
            Stroke(g, Line, 4, 62, 173, 60, 202);
            Box(g, 145, 69, 93, 66, 8, Blue, Line, 3);
            Box(g, 151, 75, 81, 49, 4, off ? Color.FromArgb(42, 55, 72) :
                Color.FromArgb(125, 165, 199), Navy, 2);
            if (!off) Stroke(g, Color.FromArgb(163, 196, 218), 3, 161, 84, 210, 84);
            Circle(g, off ? Color.FromArgb(126, 114, 115) : Gold, 201, 130, 2, Line, 1);
            Stroke(g, Line, 5, 192, 135, 192, 145);
            Stroke(g, Line, 5, 178, 148, 206, 148);
            Box(g, 31, 152, 222, 12, 5, Color.FromArgb(214, 174, 128), Line, 3);
            Stroke(g, Line, 4, 44, 165, 44, 202);
            Stroke(g, Line, 4, 236, 165, 236, 202);
        }

        private static void DrawBedFrame(Graphics g)
        {
            Box(g, 331, 101, 157, 97, 15, Color.FromArgb(210, 182, 155), Line, 3);
            Box(g, 339, 123, 140, 43, 14, White, Line, 2.5f);
            Box(g, 320, 158, 178, 43, 11, Sky, Line, 3);
            Color stripe = Color.FromArgb(166, 196, 221);
            for (int x = 335; x < 494; x += 26) Stroke(g, stripe, 4, x, 164, x, 196);
            Stroke(g, stripe, 3, 327, 180, 489, 180);
            Stroke(g, Line, 4, 331, 201, 331, 205);
            Stroke(g, Line, 4, 487, 201, 487, 205);
        }

        private static void Device(Graphics g, float x, float y, float width, bool off, bool saving)
        {
            Box(g, x, y, width, 36, 9, Blue, Line, 3);
            Box(g, x+14, y+5, width-28, 25, 4, off ? Color.FromArgb(43, 54, 71) :
                Color.FromArgb(127, 173, 199), Navy, 2);
            Circle(g, White, x+7, y+18, 2.5f, Line, 1);
            Circle(g, saving ? Gold : White, x+width-7, y+18, 2.5f, Line, 1);
            if (saving) Save(g, x+width/2, y+18, 17);
            else if (!off) Stroke(g, Sky, 2, x+21, y+11, x+width-21, y+11);
        }

        private static void Clock(Graphics g, int x, int y, int size, int minutes)
        {
            Circle(g, White, x, y, size, Blue, 3.5f);
            double minuteAngle = minutes % 60 * Math.PI / 30 - Math.PI / 2;
            double hourAngle = minutes % 720 * Math.PI / 360 - Math.PI / 2;
            Stroke(g, Blue, 3, x, y, x + (float)Math.Cos(minuteAngle)*size*.68f, y + (float)Math.Sin(minuteAngle)*size*.68f);
            Stroke(g, Navy, 4, x, y, x + (float)Math.Cos(hourAngle)*size*.46f, y + (float)Math.Sin(hourAngle)*size*.46f);
            Circle(g, Gold, x, y, 2.5f, Blue, 1);
        }

        private static void Save(Graphics g, float x, float y, float size)
        {
            Box(g, x-size/2, y-size/2, size, size, size*.11f, Sky, Navy, Math.Max(1.5f,size*.068f));
            Box(g, x-size*.25f, y-size*.44f, size*.52f, size*.36f, size*.03f, Blue, Navy, Math.Max(1,size*.045f));
            Stroke(g, White, Math.Max(1,size*.065f), x+size*.13f, y-size*.37f, x+size*.13f, y-size*.15f);
            Box(g, x-size*.29f, y+size*.06f, size*.58f, size*.31f, size*.035f, White, Blue, Math.Max(1,size*.04f));
        }

        private static void Check(Graphics g, int x, int y, int size)
        {
            Color green = Color.FromArgb(50, 121, 85);
            Circle(g, Color.FromArgb(232, 244, 219), x, y, size, green, 3);
            Stroke(g, green, 5, x-size*.48f, y, x-size*.1f, y+size*.36f, x+size*.51f, y-size*.4f);
            Rays(g, x+size+11, y-12, Gold);
        }

        private static void Power(Graphics g, int x, int y, int size, Color color)
        {
            using (var pen = MakePen(color, 2.5f))
                g.DrawArc(pen, x-size, y-size, 2*size, 2*size, -48, 276);
            Stroke(g, color, 3, x, y-size-3, x, y+1);
        }

        private static void QuietStars(Graphics g, int x, int y, Color backdrop)
        {
            Circle(g, Gold, x+1, y, 11, Gold, 1);
            Circle(g, backdrop, x+7, y-4, 10, Color.Transparent, 0);
            Stroke(g, Gold, 2, x+18, y+10, x+24, y+10);
            Stroke(g, Gold, 2, x+21, y+7, x+21, y+13);
        }

        private static void Rays(Graphics g, int x, int y, Color color)
        {
            Stroke(g, color, 3, x, y-6, x+8, y-12);
            Stroke(g, color, 3, x+3, y+2, x+12, y+1);
        }

        private static void Box(Graphics g, float x, float y, float width, float height, float radius,
            Color fill, Color outline, float stroke)
        {
            float curve = radius * 2;
            using (var path = new GraphicsPath())
            {
                path.AddArc(x, y, curve, curve, 180, 90);
                path.AddArc(x+width-curve, y, curve, curve, 270, 90);
                path.AddArc(x+width-curve, y+height-curve, curve, curve, 0, 90);
                path.AddArc(x, y+height-curve, curve, curve, 90, 90);
                path.CloseFigure();
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                using (var pen = MakePen(outline, stroke)) g.DrawPath(pen, path);
            }
        }

        private static void Circle(Graphics g, Color color, float x, float y, float radius, Color stroke, float width)
        {
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x-radius, y-radius, radius*2, radius*2);
            if (width > 0)
                using (var pen = MakePen(stroke, width)) g.DrawEllipse(pen, x-radius, y-radius, radius*2, radius*2);
        }

        private static Pen MakePen(Color color, float width)
        {
            return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        private static void Stroke(Graphics g, Color color, float width, params float[] points)
        {
            var path = new PointF[points.Length/2];
            for (int i = 0; i < path.Length; i++) path[i] = new PointF(points[i*2], points[i*2+1]);
            using (var pen = MakePen(color, width)) g.DrawLines(pen, path);
        }
    }
}
