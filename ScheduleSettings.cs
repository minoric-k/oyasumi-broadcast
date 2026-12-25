using System;
using System.Globalization;
using System.IO;

namespace Night2155
{
    public sealed class ScheduleSettings
    {
        public const int AllDays = 0x7f;
        public const int SlotCount = 3;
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

        public static ScheduleSettings[] Defaults()
        {
            var inactive = new ScheduleSettings(0, Default.WarningMinutes, Default.EndMinutes);
            return new[] { Default, inactive, inactive };
        }

        public bool Matches(ScheduleSettings other)
        {
            return Days == other.Days && WarningMinutes == other.WarningMinutes && EndMinutes == other.EndMinutes;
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
                    "OyasumiBroadcast", "schedules.ini");
            }
        }

        public static ScheduleSettings[] Load(string path)
        {
            var settings = ScheduleSettings.Defaults();
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (FileNotFoundException)
            {
                string legacy = Path.Combine(Path.GetDirectoryName(path), "schedule.ini");
                try { lines = File.ReadAllLines(legacy); }
                catch (FileNotFoundException) { return settings; }
                catch (DirectoryNotFoundException) { return settings; }
                if (lines.Length != 3)
                    throw new FormatException("Invalid legacy schedule settings.");
                settings[0] = ReadSlot(lines, 0);
                return settings;
            }
            catch (DirectoryNotFoundException) { return settings; }

            if (lines.Length != settings.Length * 3)
                throw new FormatException("Invalid schedule settings.");
            for (int slot = 0; slot < settings.Length; slot++)
                settings[slot] = ReadSlot(lines, slot * 3);
            return settings;
        }

        private static ScheduleSettings ReadSlot(string[] lines, int offset)
        {
            int days;
            TimeSpan warning;
            TimeSpan end;
            if (!lines[offset].StartsWith("days=", StringComparison.Ordinal) ||
                !int.TryParse(lines[offset].Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out days) ||
                !ReadTime(lines[offset + 1], "warning=", out warning) ||
                !ReadTime(lines[offset + 2], "end=", out end))
                throw new FormatException("Invalid schedule settings.");
            return new ScheduleSettings(days, (int)warning.TotalMinutes, (int)end.TotalMinutes);
        }

        private static bool ReadTime(string line, string key, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            return line.StartsWith(key, StringComparison.Ordinal) &&
                TimeSpan.TryParseExact(line.Substring(key.Length), @"hh\:mm", CultureInfo.InvariantCulture, out time);
        }

        public static void Save(string path, ScheduleSettings[] settings)
        {
            if (settings.Length != ScheduleSettings.SlotCount)
                throw new ArgumentException("Expected three schedules.", "settings");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var lines = new System.Collections.Generic.List<string>();
                foreach (ScheduleSettings slot in settings)
                {
                    lines.Add("days=" + slot.Days.ToString(CultureInfo.InvariantCulture));
                    lines.Add("warning=" + ScheduleSettings.FormatTime(slot.WarningMinutes));
                    lines.Add("end=" + ScheduleSettings.FormatTime(slot.EndMinutes));
                }
                File.WriteAllLines(temporary, lines.ToArray());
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
