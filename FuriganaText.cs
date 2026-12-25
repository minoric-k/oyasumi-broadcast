using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;

namespace Night2155
{
    internal static class FuriganaText
    {
        private static readonly Regex Reading = new Regex(@"{([^{}|]+)\|([^{}|]+)}");
        private static readonly string[] Numbers = {
            "", "いち", "に", "さん", "よん", "ご", "ろく", "なな", "はち", "きゅう"
        };
        private static readonly string[] MinuteEndings = {
            "じゅっぷん", "いっぷん", "にふん", "さんぷん", "よんぷん",
            "ごふん", "ろっぷん", "ななふん", "はっぷん", "きゅうふん"
        };

        private sealed class Run
        {
            public readonly string Text;
            public readonly string Reading;
            public readonly float TextWidth;
            public readonly float ReadingWidth;
            public float Width { get { return Math.Max(TextWidth, ReadingWidth); } }

            public Run(Graphics graphics, string text, string reading, Font font, Font small, StringFormat format)
            {
                Text = text;
                Reading = reading;
                TextWidth = graphics.MeasureString(text, font, 2048, format).Width;
                ReadingWidth = reading == null ? 0 : graphics.MeasureString(reading, small, 2048, format).Width;
            }
        }

        public static string FormatMinutes(int minutes)
        {
            if (minutes >= 60)
                return (minutes / 60) + "{時間|じかん} " + MinuteCounter(minutes % 60);
            return MinuteCounter(minutes);
        }

        private static string MinuteCounter(int minutes)
        {
            int tens = minutes / 10;
            int ones = minutes % 10;
            string reading;
            if (minutes == 0)
                reading = "ぜろふん";
            else
            {
                string prefix = tens >= 2 ? Numbers[tens] : "";
                if (tens != 0 && ones != 0)
                    prefix += "じゅう";
                reading = prefix + MinuteEndings[ones];
            }
            return "{" + minutes + "分|" + reading + "}";
        }

        public static void DrawCentered(Graphics graphics, string text, Color color, float size, float centerY,
            bool bold, float left = 0, float width = 960)
        {
            using (var font = new Font("Yu Gothic UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var small = new Font(font.FontFamily, Math.Max(7, size * 0.37f), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                var runs = new List<Run>();
                int offset = 0;
                foreach (Match match in Reading.Matches(text))
                {
                    if (match.Index > offset)
                        runs.Add(new Run(graphics, text.Substring(offset, match.Index - offset), null, font, small, format));
                    runs.Add(new Run(graphics, match.Groups[1].Value, match.Groups[2].Value, font, small, format));
                    offset = match.Index + match.Length;
                }
                if (offset < text.Length)
                    runs.Add(new Run(graphics, text.Substring(offset), null, font, small, format));
                float total = 0;
                foreach (Run run in runs)
                    total += run.Width;
                float x = left + (width - total) / 2;
                float baseline = centerY - font.GetHeight(graphics) / 2;
                float above = baseline - small.GetHeight(graphics) + 1;
                foreach (Run run in runs)
                {
                    graphics.DrawString(run.Text, font, brush, new PointF(x + (run.Width - run.TextWidth) / 2, baseline), format);
                    if (run.Reading != null)
                        graphics.DrawString(run.Reading, small, brush, new PointF(x + (run.Width - run.ReadingWidth) / 2, above), format);
                    x += run.Width;
                }
            }
        }
    }
}
