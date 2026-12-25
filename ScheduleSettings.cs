using System;
using System.Globalization;
using System.IO;

namespace Night2155
{
    public sealed class ScheduleSettings
    {
        public const int AllDays = 0x7f;
        public const int SlotCount = 3;
        public const int MinuteStep = 5;
        public const int MinLead = 5;
        public const int MaxLead = 30;
        public const int MinOverdueDelay = 10;
        public const int MaxOverdueDelay = 60;
        public const int DefaultOverdueDelay = 15;
        public const int NoticeValidityMinutes = 10;
        public static readonly ScheduleSettings Default = new ScheduleSettings(AllDays, 22 * 60);

        public int Days { get; private set; }
        public int EndMinutes { get; private set; }
        public bool AdvanceEnabled { get; private set; }
        public int LeadMinutes { get; private set; }
        public bool OverdueEnabled { get; private set; }
        public int OverdueDelay { get; private set; }
        public MascotCharacter Character { get; private set; }

        public ScheduleSettings(int days, int endMinutes, bool advanceEnabled = true, int leadMinutes = MinLead,
            bool overdueEnabled = false, int overdueDelay = DefaultOverdueDelay, MascotCharacter character = MascotCharacter.Bear)
        {
            if (days < 0 || days > AllDays)
                throw new ArgumentOutOfRangeException("days");
            if (endMinutes < 0 || endMinutes >= 1440)
                throw new ArgumentOutOfRangeException("endMinutes");
            if (leadMinutes < MinLead || leadMinutes > MaxLead || leadMinutes % MinuteStep != 0)
                throw new ArgumentOutOfRangeException("leadMinutes");
            if (overdueDelay < MinOverdueDelay || overdueDelay > MaxOverdueDelay || overdueDelay % MinuteStep != 0)
                throw new ArgumentOutOfRangeException("overdueDelay");
            if (!Enum.IsDefined(typeof(MascotCharacter), character))
                throw new ArgumentOutOfRangeException("character");

            Days = days;
            EndMinutes = endMinutes;
            AdvanceEnabled = advanceEnabled;
            LeadMinutes = leadMinutes;
            OverdueEnabled = overdueEnabled;
            OverdueDelay = overdueDelay;
            Character = character;
        }

        public static ScheduleSettings[] Defaults()
        {
            var inactive = new ScheduleSettings(0, Default.EndMinutes);
            return new[] { Default, inactive, inactive };
        }

        public bool Matches(ScheduleSettings other)
        {
            return SameTiming(other) && Character == other.Character;
        }

        internal bool SameTiming(ScheduleSettings other)
        {
            return Days == other.Days && EndMinutes == other.EndMinutes &&
                AdvanceEnabled == other.AdvanceEnabled && LeadMinutes == other.LeadMinutes &&
                OverdueEnabled == other.OverdueEnabled && OverdueDelay == other.OverdueDelay;
        }

        public bool RunsOn(DayOfWeek day)
        {
            return (Days & (1 << (int)day)) != 0;
        }

        private int Offset(BroadcastKind kind)
        {
            switch (kind)
            {
                case BroadcastKind.Advance: return -LeadMinutes;
                case BroadcastKind.Overdue: return OverdueDelay;
                default: return 0;
            }
        }

        public DateTime EndAt(DateTime endDay)
        {
            return endDay.Date.AddMinutes(EndMinutes);
        }

        public DateTime ScheduledAt(DateTime endDay, BroadcastKind kind)
        {
            return endDay.Date.AddMinutes(EndMinutes + Offset(kind));
        }

        public DateTime AvailableUntil(DateTime endDay, BroadcastKind kind)
        {
            DateTime cutoff = ScheduledAt(endDay, kind).AddMinutes(NoticeValidityMinutes);
            DateTime end = EndAt(endDay);
            return kind == BroadcastKind.Advance && cutoff > end ? end : cutoff;
        }

        public string FormatTime(BroadcastKind kind)
        {
            int minutes = (EndMinutes + Offset(kind) + 1440) % 1440;
            return TimeSpan.FromMinutes(minutes).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }

        internal bool TryGetLiveDay(DateTime now, BroadcastKind kind, out DateTime endDay)
        {
            endDay = now.Date;
            if ((kind == BroadcastKind.Advance && !AdvanceEnabled) ||
                (kind == BroadcastKind.Overdue && !OverdueEnabled))
                return false;

            // Relative times may be on the day before or after the selected end date.
            int minutes = EndMinutes + Offset(kind);
            if (minutes < 0 && now.TimeOfDay.TotalMinutes >= 1440 + minutes)
                endDay = endDay.AddDays(1);
            else if (now < ScheduledAt(endDay, kind))
                endDay = endDay.AddDays(-1);

            return RunsOn(endDay.DayOfWeek) && now >= ScheduledAt(endDay, kind) && now < AvailableUntil(endDay, kind);
        }

        internal bool HasLiveNotice(DateTime now)
        {
            DateTime day;
            return TryGetLiveDay(now, BroadcastKind.Advance, out day) ||
                TryGetLiveDay(now, BroadcastKind.End, out day) ||
                TryGetLiveDay(now, BroadcastKind.Overdue, out day);
        }

        internal static ScheduleSettings FromLegacy(int days, int warning, int end,
            bool overdueEnabled, int overdueDelay, MascotCharacter character)
        {
            if (days < 0 || days > AllDays)
                throw new ArgumentOutOfRangeException("days");
            // Older versions selected the date of the absolute advance time.
            // Preserve the dates on which the end notifications actually occurred.
            if (warning > end)
                days = ((days << 1) | (days >> 6)) & AllDays;
            int lead = (end - warning + 1440) % 1440;
            return new ScheduleSettings(days, end, true, RoundToChoice(lead, MinLead, MaxLead),
                overdueEnabled, RoundToChoice(overdueDelay, MinOverdueDelay, MaxOverdueDelay), character);
        }

        private static int RoundToChoice(int minutes, int minimum, int maximum)
        {
            int bounded = Math.Max(minimum, Math.Min(maximum, minutes));
            return (bounded + MinuteStep / 2) / MinuteStep * MinuteStep;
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
            bool waitWhenIdle;
            return Load(path, out waitWhenIdle);
        }

        public static ScheduleSettings[] Load(string path, out bool waitWhenIdle)
        {
            waitWhenIdle = false;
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
                settings[0] = ReadLegacySlot(lines, 0, 3);
                return settings;
            }
            catch (DirectoryNotFoundException) { return settings; }

            const int stride = 7;
            bool idle;
            if (lines.Length == settings.Length * stride + 1 &&
                ReadFlag(lines[0], "waitWhenIdle=", out idle))
            {
                for (int slot = 0; slot < settings.Length; slot++)
                    settings[slot] = ReadSlot(lines, 1 + slot * stride);
                waitWhenIdle = idle;
                return settings;
            }

            int legacyStride = lines.Length / settings.Length;
            if (lines.Length != settings.Length * legacyStride ||
                (legacyStride != 3 && legacyStride != 5 && legacyStride != 6))
                throw new FormatException("Invalid schedule settings.");
            for (int slot = 0; slot < settings.Length; slot++)
                settings[slot] = ReadLegacySlot(lines, slot * legacyStride, legacyStride);
            return settings;
        }

        private static ScheduleSettings ReadSlot(string[] lines, int offset)
        {
            int days, lead, delay;
            TimeSpan end;
            bool advance, overdue;
            if (!ReadNumber(lines[offset], "days=", out days) ||
                !ReadTime(lines[offset + 1], "end=", out end) ||
                !ReadFlag(lines[offset + 2], "advanceEnabled=", out advance) ||
                !ReadNumber(lines[offset + 3], "advanceLead=", out lead) ||
                !ReadFlag(lines[offset + 4], "overdueEnabled=", out overdue) ||
                !ReadNumber(lines[offset + 5], "overdueDelay=", out delay))
                throw new FormatException("Invalid schedule settings.");
            return new ScheduleSettings(days, (int)end.TotalMinutes, advance, lead, overdue, delay,
                ReadCharacter(lines[offset + 6]));
        }

        private static ScheduleSettings ReadLegacySlot(string[] lines, int offset, int stride)
        {
            int days;
            TimeSpan warning, end;
            if (!ReadNumber(lines[offset], "days=", out days) ||
                !ReadTime(lines[offset + 1], "warning=", out warning) ||
                !ReadTime(lines[offset + 2], "end=", out end))
                throw new FormatException("Invalid legacy schedule settings.");
            bool overdue = false;
            int delay = ScheduleSettings.DefaultOverdueDelay;
            if (stride >= 5 && (!ReadFlag(lines[offset + 3], "overdueEnabled=", out overdue) ||
                !ReadNumber(lines[offset + 4], "overdueDelay=", out delay)))
                throw new FormatException("Invalid legacy overdue settings.");
            return ScheduleSettings.FromLegacy(days, (int)warning.TotalMinutes, (int)end.TotalMinutes, overdue, delay,
                stride >= 6 ? ReadCharacter(lines[offset + 5]) : MascotCharacter.Bear);
        }

        private static MascotCharacter ReadCharacter(string line)
        {
            MascotCharacter character;
            if (!line.StartsWith("character=", StringComparison.Ordinal) ||
                !Enum.TryParse(line.Substring(10), out character) || !Enum.IsDefined(typeof(MascotCharacter), character))
                throw new FormatException("Invalid mascot character.");
            return character;
        }

        private static bool ReadNumber(string line, string key, out int number)
        {
            number = 0;
            return line.StartsWith(key, StringComparison.Ordinal) &&
                int.TryParse(line.Substring(key.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }

        private static bool ReadFlag(string line, string key, out bool enabled)
        {
            enabled = line == key + "1";
            return enabled || line == key + "0";
        }

        private static bool ReadTime(string line, string key, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            return line.StartsWith(key, StringComparison.Ordinal) &&
                TimeSpan.TryParseExact(line.Substring(key.Length), @"hh\:mm", CultureInfo.InvariantCulture, out time);
        }

        public static void Save(string path, ScheduleSettings[] settings, bool waitWhenIdle = false)
        {
            if (settings.Length != ScheduleSettings.SlotCount)
                throw new ArgumentException("Expected three schedules.", "settings");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var lines = new System.Collections.Generic.List<string> {
                    "waitWhenIdle=" + (waitWhenIdle ? "1" : "0")
                };
                foreach (ScheduleSettings slot in settings)
                {
                    lines.Add("days=" + slot.Days.ToString(CultureInfo.InvariantCulture));
                    lines.Add("end=" + slot.FormatTime(BroadcastKind.End));
                    lines.Add("advanceEnabled=" + (slot.AdvanceEnabled ? "1" : "0"));
                    lines.Add("advanceLead=" + slot.LeadMinutes.ToString(CultureInfo.InvariantCulture));
                    lines.Add("overdueEnabled=" + (slot.OverdueEnabled ? "1" : "0"));
                    lines.Add("overdueDelay=" + slot.OverdueDelay.ToString(CultureInfo.InvariantCulture));
                    lines.Add("character=" + slot.Character);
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
