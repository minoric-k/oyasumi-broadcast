using System;
using System.Globalization;
using System.IO;

namespace Night2155
{
    public sealed class ScheduleSettings
    {
        public const int AllDays = 0x7f;
        public static readonly ScheduleSettings Default = new ScheduleSettings(AllDays, 21 * 60 + 55, 22 * 60);
        public int Days { get; private set; }
        public int WarningMinutes { get; private set; }
        public int EndMinutes { get; private set; }
        public bool EndsNextDay { get { return EndMinutes < WarningMinutes; } }
        public int LeadMinutes { get { return (EndMinutes - WarningMinutes + 1440) % 1440; } }

        public ScheduleSettings(int days, int warningMinutes, int endMinutes)
        {
            if (days < 0 || days > AllDays)
                throw new ArgumentOutOfRangeException("days");
            if (warningMinutes < 0 || warningMinutes >= 1440)
                throw new ArgumentOutOfRangeException("warningMinutes");
            if (endMinutes < 0 || endMinutes >= 1440 || endMinutes == warningMinutes)
                throw new ArgumentOutOfRangeException("endMinutes");

            Days = days;
            WarningMinutes = warningMinutes;
            EndMinutes = endMinutes;
        }

        public bool RunsOn(DayOfWeek day)
        {
            return (Days & (1 << (int)day)) != 0;
        }

        public DateTime BroadcastDay(DateTime now)
        {
            if (EndsNextDay && now.TimeOfDay.TotalMinutes < WarningMinutes && now.Date > DateTime.MinValue)
                return now.Date.AddDays(-1);
            return now.Date;
        }

        public DateTime EndAt(DateTime broadcastDay)
        {
            return broadcastDay.Date.AddMinutes(WarningMinutes + LeadMinutes);
        }

        public static string FormatTime(int minutes)
        {
            return TimeSpan.FromMinutes(minutes).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }
    }

    public static class ScheduleStore
    {
        public static string UserPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OyasumiBroadcast", "schedule.ini");
            }
        }

        public static ScheduleSettings Load(string path)
        {
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (FileNotFoundException) { return ScheduleSettings.Default; }
            catch (DirectoryNotFoundException) { return ScheduleSettings.Default; }

            int days;
            TimeSpan warning;
            TimeSpan end;
            if (lines.Length != 3 ||
                !lines[0].StartsWith("days=", StringComparison.Ordinal) ||
                !int.TryParse(lines[0].Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out days) ||
                !ReadTime(lines[1], "warning=", out warning) ||
                !ReadTime(lines[2], "end=", out end))
                throw new FormatException("Invalid schedule settings.");

            return new ScheduleSettings(days, (int)warning.TotalMinutes, (int)end.TotalMinutes);
        }

        private static bool ReadTime(string line, string key, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            return line.StartsWith(key, StringComparison.Ordinal) &&
                TimeSpan.TryParseExact(line.Substring(key.Length), @"hh\:mm", CultureInfo.InvariantCulture, out time);
        }

        public static void Save(string path, ScheduleSettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temporary, new[] {
                    "days=" + settings.Days.ToString(CultureInfo.InvariantCulture),
                    "warning=" + ScheduleSettings.FormatTime(settings.WarningMinutes),
                    "end=" + ScheduleSettings.FormatTime(settings.EndMinutes)
                });
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}
