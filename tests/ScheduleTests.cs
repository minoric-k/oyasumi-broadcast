using System;
using System.IO;
using Night2155;

public static class ScheduleTests
{
    private static readonly DateTime Monday = new DateTime(2027, 1, 4);
    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void ExpectDue(BroadcastSchedule schedule, ScheduleSettings settings, DateTime now, BroadcastKind kind)
    {
        DateTime day;
        var actual = schedule.TakeDue(now, settings, out day);
        Expect(actual == kind, now + ": expected " + kind + ", got " + actual);
    }

    public static void Main()
    {
        ValidityWindows();
        AcrossMidnight();
        QueuedNotices();
        StorageAndMigration();
        AnimationTests.Run();
        Console.WriteLine("Schedule, expiration, and migration tests passed.");
    }

    private static void ValidityWindows()
    {
        var schedule = new BroadcastSchedule();
        var settings = new ScheduleSettings(2, 1320, true, 20, true, 10);
        DateTime end = Monday.AddHours(22);
        DateTime advance = end.AddMinutes(-20);
        ExpectDue(schedule, settings, advance.AddTicks(-1), BroadcastKind.None);
        ExpectDue(schedule, settings, advance, BroadcastKind.Advance);
        ExpectDue(schedule, settings, advance.AddMinutes(5), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), settings, advance.AddMinutes(10), BroadcastKind.None);
        ExpectDue(schedule, settings, end, BroadcastKind.End);
        ExpectDue(new BroadcastSchedule(), settings, end.AddMinutes(9).AddSeconds(59), BroadcastKind.End);
        ExpectDue(schedule, settings, end.AddMinutes(10), BroadcastKind.Overdue);
        ExpectDue(schedule, settings, end.AddMinutes(11), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), settings, end.AddMinutes(19).AddSeconds(59), BroadcastKind.Overdue);
        ExpectDue(new BroadcastSchedule(), settings, end.AddMinutes(20), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), settings, end.AddHours(10), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), settings, end.AddDays(1), BroadcastKind.None);

        var muted = new ScheduleSettings(2, 1320, false, 10, false, 10);
        ExpectDue(new BroadcastSchedule(), muted, end.AddMinutes(-10), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), muted, end.AddMinutes(10), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), muted, end, BroadcastKind.End);
        ExpectDue(new BroadcastSchedule(), new ScheduleSettings(0, 1320), end, BroadcastKind.None);

        var revised = new ScheduleSettings(2, 1350, false);
        ExpectDue(schedule, revised, Monday.AddHours(22).AddMinutes(30), BroadcastKind.End);
        ExpectDue(schedule, revised, Monday.AddHours(22).AddMinutes(31), BroadcastKind.None);
    }

    private static void AcrossMidnight()
    {
        var early = new ScheduleSettings(2, 5, true, 10);
        var before = Monday.AddDays(-1).AddHours(23).AddMinutes(55);
        DateTime day;
        Expect(new BroadcastSchedule().TakeDue(before, early, out day) == BroadcastKind.Advance && day == Monday,
            "Advance should use the selected end weekday even when it falls on the previous day");
        ExpectDue(new BroadcastSchedule(), early, Monday.AddMinutes(4), BroadcastKind.Advance);
        ExpectDue(new BroadcastSchedule(), early, Monday.AddMinutes(5), BroadcastKind.End);

        var late = new ScheduleSettings(2, 1435, true, 5, true, 15);
        DateTime midnight = Monday.AddDays(1);
        ExpectDue(new BroadcastSchedule(), late, midnight.AddMinutes(4), BroadcastKind.End);
        ExpectDue(new BroadcastSchedule(), late, midnight.AddMinutes(5), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), late, midnight.AddMinutes(10), BroadcastKind.Overdue);
        ExpectDue(new BroadcastSchedule(), late, midnight.AddMinutes(20), BroadcastKind.None);
        ExpectDue(new BroadcastSchedule(), late, midnight.AddHours(8), BroadcastKind.None);
    }

    private static void QueuedNotices()
    {
        var settings = new[] {
            new ScheduleSettings(2, 1320, true, 5, true, 10),
            new ScheduleSettings(2, 1320, false),
            new ScheduleSettings(2, 1320, false)
        };
        var queue = new BroadcastQueue();
        DateTime end = Monday.AddHours(22);
        queue.Collect(end, settings);
        var first = queue.TakeNext();
        Expect(first != null && first.Slot == 0 && first.Kind == BroadcastKind.End, "First slot must be shown");
        Expect(first.ExpiresAt == end.AddMinutes(10), "Closing time must use the scheduled time");
        Expect(queue.TakeNext().Slot == 1, "Second slot must be queued in order");

        queue.Collect(end.AddMinutes(10), settings);
        var next = queue.TakeNext();
        Expect(next != null && next.Slot == 0 && next.Kind == BroadcastKind.Overdue,
            "Warning should be available exactly when the ending expires");
        Expect(queue.TakeNext() == null, "The queued third end notice must expire");

        var afterUnlock = new BroadcastQueue();
        afterUnlock.Collect(end.AddMinutes(6), settings);
        Expect(afterUnlock.TakeNext().ExpiresAt == end.AddMinutes(10), "Unlock must not restart the 10-minute window");
        var nextMorning = new BroadcastQueue();
        nextMorning.Collect(end.AddHours(10), settings);
        Expect(nextMorning.TakeNext() == null, "A morning resume should not enqueue last night's notices");
    }

    private static void StorageAndMigration()
    {
        string root = Path.Combine(Path.GetTempPath(), "oyasumi-test-" + Guid.NewGuid());
        string path = Path.Combine(root, "schedules.ini");
        string legacy = Path.Combine(root, "schedule.ini");
        try
        {
            bool wait;
            var defaults = ScheduleStore.Load(path, out wait);
            Expect(defaults[0].AdvanceEnabled && defaults[0].LeadMinutes == 5 && defaults[0].OverdueDelay == 15 && !wait,
                "Default timing and idle preference are incorrect");
            Expect(defaults[1].Days == 0 && defaults[2].Days == 0, "Only one broadcast should be active by default");

            Directory.CreateDirectory(root);
            const string oldSingle = "days=32\nwarning=23:52\nend=00:00\n";
            File.WriteAllText(legacy, oldSingle);
            var converted = ScheduleStore.Load(path);
            Expect(converted[0].Days == 64 && converted[0].EndMinutes == 0 && converted[0].LeadMinutes == 10,
                "An overnight schedule should retain the actual ending weekday and round its advance");

            const string oldSlot = "days=62\nwarning=21:58\nend=22:00\noverdueEnabled=1\noverdueDelay=3\ncharacter=Cat\n";
            const string differentSlot = "days=64\nwarning=18:00\nend=22:00\noverdueEnabled=0\noverdueDelay=180\ncharacter=Chick\n";
            File.WriteAllText(path, oldSlot + differentSlot + oldSlot);
            converted = ScheduleStore.Load(path, out wait);
            Expect(converted[0].Days == 62 && converted[0].EndMinutes == 1320 &&
                converted[0].LeadMinutes == 5 && converted[0].OverdueEnabled && converted[0].OverdueDelay == 10 &&
                converted[0].Character == MascotCharacter.Cat, "Old values did not migrate to the nearest dropdown choices");
            Expect(converted[1].LeadMinutes == 30 && converted[1].OverdueDelay == 60 &&
                converted[1].Character == MascotCharacter.Chick && !wait, "Out-of-range choices must be capped");

            converted[2] = new ScheduleSettings(4, 540, false, 15, true, 25, MascotCharacter.Bear);
            ScheduleStore.Save(path, converted, true);
            var actual = ScheduleStore.Load(path, out wait);
            Expect(wait, "Idle option was not preserved");
            for (int slot = 0; slot < actual.Length; slot++)
                Expect(converted[slot].Matches(actual[slot]), "Slot " + slot + " did not survive save and load");
            Expect(File.ReadAllText(legacy) == oldSingle, "The original legacy file was modified");

            try
            {
                new ScheduleSettings(2, 1320, true, 7);
                throw new Exception("Non-dropdown advance values were accepted");
            }
            catch (ArgumentOutOfRangeException) { }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
