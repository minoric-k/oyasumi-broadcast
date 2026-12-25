public static class ScheduleTests {
 static void Expect(Night2155.BroadcastSchedule schedule, System.DateTime now, int expected, Night2155.ScheduleSettings settings = null) {
  int actual = schedule.TakeDue(now, settings ?? Night2155.ScheduleSettings.Default);
  if (actual != expected) throw new System.Exception(now + ": expected " + expected + ", got " + actual);
 }
 public static void Main() {
  var s = new Night2155.BroadcastSchedule();
  var day = new System.DateTime(2026, 12, 31);
  var warning = day.AddHours(21).AddMinutes(55);
  var end = day.AddHours(22);
  Expect(s, warning.AddTicks(-1), 0);
  Expect(s, warning, 2155);
  Expect(s, end.AddTicks(-1), 0);
  Expect(s, end, 2200);
  Expect(s, day.AddDays(1).AddTicks(-1), 0);
  Expect(s, day.AddDays(1), 0);
  Expect(s, warning.AddDays(1), 2155);
  Expect(s, end.AddDays(1), 2200);
  var late = new Night2155.BroadcastSchedule();
  Expect(late, end.AddMinutes(30), 2200);
  Expect(late, warning, 0);
  Expect(new Night2155.BroadcastSchedule(), end.AddTicks(-1), 2155);
  TestCustomSchedule();
  TestScheduleStorage();
  TestThreeBroadcasts();
  System.Console.WriteLine("Schedule tests passed");
 }

 static void TestCustomSchedule() {
  var monday = new System.DateTime(2027, 1, 4);
  var schedule = new Night2155.BroadcastSchedule();
  var weekdays = new Night2155.ScheduleSettings(62, 8 * 60, 8 * 60 + 30);
  Expect(schedule, monday.AddDays(-1).AddHours(9), 0, weekdays);
  Expect(schedule, monday.AddHours(8).AddTicks(-1), 0, weekdays);
  Expect(schedule, monday.AddHours(8), 2155, weekdays);
  Expect(schedule, monday.AddHours(8).AddMinutes(30), 2200, weekdays);
  Expect(schedule, monday.AddHours(9), 0, weekdays);
  var revised = new Night2155.ScheduleSettings(62, 9 * 60, 9 * 60 + 30);
  Expect(schedule, monday.AddHours(9), 2155, revised);
  Expect(schedule, monday.AddHours(9).AddMinutes(30), 2200, revised);
  Expect(schedule, monday.AddHours(10), 0, revised);
  Expect(schedule, monday.AddDays(1).AddHours(8), 2155, weekdays);
  Expect(schedule, monday.AddDays(5).AddHours(9), 0, weekdays);
  Expect(new Night2155.BroadcastSchedule(), monday.AddHours(9), 0, new Night2155.ScheduleSettings(0, 480, 510));

  var overnight = new Night2155.ScheduleSettings(1 << (int)System.DayOfWeek.Monday, 23 * 60 + 55, 10);
  var midnight = monday.AddDays(1);
  var night = new Night2155.BroadcastSchedule();
  Expect(night, monday.AddHours(23).AddMinutes(55), 2155, overnight);
  Expect(night, midnight, 0, overnight);
  Expect(night, midnight.AddMinutes(10), 2200, overnight);
  Expect(night, midnight.AddMinutes(15), 0, overnight);
  Expect(night, midnight.AddHours(23).AddMinutes(55), 0, overnight);
  Expect(new Night2155.BroadcastSchedule(), midnight.AddMinutes(15), 2200, overnight);
  if (overnight.EndAt(overnight.BroadcastDay(midnight)) != midnight.AddMinutes(10))
   throw new System.Exception("Midnight countdown must use the following day");
 }

 static void TestScheduleStorage() {
  var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "oyasumi-test-" + System.Guid.NewGuid());
  var path = System.IO.Path.Combine(directory, "schedules.ini");
  var legacy = System.IO.Path.Combine(directory, "schedule.ini");
  try {
   var defaults = Night2155.ScheduleStore.Load(path);
   if (defaults.Length != 3 || defaults[0] != Night2155.ScheduleSettings.Default ||
       defaults[1].Days != 0 || defaults[2].Days != 0)
    throw new System.Exception("Only the first schedule should be active by default");

   System.IO.Directory.CreateDirectory(directory);
   const string original = "days=42\nwarning=12:00\nend=13:00";
   System.IO.File.WriteAllText(legacy, original);
   var migrated = Night2155.ScheduleStore.Load(path);
   if (migrated[0].Days != 42 || migrated[0].WarningMinutes != 720 || migrated[0].EndMinutes != 780 ||
       migrated[1].Days != 0 || migrated[2].Days != 0)
    throw new System.Exception("The previous profile was not carried over into the first schedule");

   migrated[1] = new Night2155.ScheduleSettings(16, 1439, 0);
   migrated[2] = new Night2155.ScheduleSettings(4, 510, 540);
   Night2155.ScheduleStore.Save(path, migrated);
   migrated[0] = new Night2155.ScheduleSettings(0, 720, 780);
   Night2155.ScheduleStore.Save(path, migrated);
   var stored = Night2155.ScheduleStore.Load(path);
   for (int slot = 0; slot < stored.Length; slot++)
    if (!stored[slot].Matches(migrated[slot]))
     throw new System.Exception("Schedule settings did not survive save and reload");
   if (System.IO.File.ReadAllText(legacy) != original)
    throw new System.Exception("Migration changed the previous profile");

   System.IO.File.WriteAllText(path, System.IO.File.ReadAllText(path).Replace("days=0", "days=128"));
   try {
    Night2155.ScheduleStore.Load(path);
    throw new System.Exception("Invalid weekdays were accepted");
   } catch (System.ArgumentException) { }
  } finally {
   if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true);
  }
 }

 static void TestThreeBroadcasts() {
  var settings = new[] {
   new Night2155.ScheduleSettings(2, 480, 490),
   new Night2155.ScheduleSettings(2, 480, 495),
   new Night2155.ScheduleSettings(2, 485, 490)
  };
  var queue = new Night2155.BroadcastQueue();
  var monday = new System.DateTime(2027, 1, 4, 8, 0, 0);
  queue.Collect(monday, settings);
  ExpectNext(queue, 0, false);
  ExpectNext(queue, 1, false);
  if (queue.TakeNext() != null) throw new System.Exception("Duplicate broadcast");
  queue.Collect(monday.AddMinutes(5), settings);
  ExpectNext(queue, 2, false);
  queue.Collect(monday.AddMinutes(10), settings);
  ExpectNext(queue, 0, true);
  ExpectNext(queue, 2, true);
  queue.Collect(monday.AddMinutes(15), settings);
  ExpectNext(queue, 1, true);

  queue = new Night2155.BroadcastQueue();
  queue.Collect(monday, settings);
  ExpectNext(queue, 0, false);
  queue.Collect(monday.AddMinutes(15), settings);
  ExpectNext(queue, 0, true);
  ExpectNext(queue, 2, true);
  ExpectNext(queue, 1, true);
  if (queue.TakeNext() != null) throw new System.Exception("Stale warning was not replaced by its end notification");
 }

 static void ExpectNext(Night2155.BroadcastQueue queue, int slot, bool end) {
  var next = queue.TakeNext();
  if (next == null || next.Slot != slot || next.IsEnd != end)
   throw new System.Exception("Unexpected slot or order in the broadcast queue");
 }
}
