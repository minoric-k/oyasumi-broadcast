public static class ScheduleTests {
 static void Expect(Night2155.BroadcastSchedule schedule, System.DateTime now, int expected, Night2155.ScheduleSettings settings = null) {
  System.DateTime day;
  var due = schedule.TakeDue(now, settings ?? Night2155.ScheduleSettings.Default, out day);
  int actual = due == Night2155.BroadcastKind.Advance ? 2155 :
   (due == Night2155.BroadcastKind.End ? 2200 : (due == Night2155.BroadcastKind.Overdue ? 3 : 0));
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
  TestOverdueWarning();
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

   migrated[1] = new Night2155.ScheduleSettings(16, 1439, 0, true, 25, Night2155.MascotCharacter.Cat);
   migrated[2] = new Night2155.ScheduleSettings(4, 510, 540, false, 15, Night2155.MascotCharacter.Chick);
   const string previousSlot = "days=62\nwarning=21:30\nend=22:00\n";
   System.IO.File.WriteAllText(path, previousSlot + previousSlot + previousSlot);
   var oldThree = Night2155.ScheduleStore.Load(path);
   foreach (var slot in oldThree)
    if (slot.Days != 62 || slot.WarningMinutes != 1290 || slot.EndMinutes != 1320 ||
        slot.OverdueEnabled || slot.OverdueDelay != 15)
     throw new System.Exception("The previous 3-slot configuration was not preserved");
   const string previousWithOverdue = "days=16\nwarning=23:55\nend=00:00\noverdueEnabled=1\noverdueDelay=25\n";
   System.IO.File.WriteAllText(path, previousWithOverdue + previousWithOverdue + previousWithOverdue);
   foreach (var slot in Night2155.ScheduleStore.Load(path))
    if (slot.Days != 16 || slot.WarningMinutes != 1435 || slot.EndMinutes != 0 ||
        !slot.OverdueEnabled || slot.OverdueDelay != 25 || slot.Character != Night2155.MascotCharacter.Bear)
     throw new System.Exception("The previous configuration must retain its warning and default to the bear");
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
  if (next == null || next.Slot != slot || next.Kind != (end ? Night2155.BroadcastKind.End : Night2155.BroadcastKind.Advance))
   throw new System.Exception("Unexpected slot or order in the broadcast queue");
 }

 static void TestOverdueWarning() {
  var day = new System.DateTime(2027, 1, 4);
  var end = day.AddHours(22);
  var enabled = new Night2155.ScheduleSettings(2, 1315, 1320, true);
  var schedule = new Night2155.BroadcastSchedule();
  Expect(schedule, end, 2200, enabled);
  Expect(schedule, end.AddMinutes(15).AddTicks(-1), 0, enabled);
  Expect(schedule, end.AddMinutes(15), 3, enabled);
  Expect(schedule, end.AddMinutes(16), 0, enabled);
  Expect(schedule, end.AddDays(1).AddMinutes(15), 0, enabled);
  Expect(new Night2155.BroadcastSchedule(), end.AddMinutes(17), 3, enabled);

  var disabled = new Night2155.ScheduleSettings(2, 1315, 1320);
  schedule = new Night2155.BroadcastSchedule();
  Expect(schedule, end, 2200, disabled);
  Expect(schedule, end.AddMinutes(16), 0, disabled);

  var crossing = new Night2155.ScheduleSettings(2, 1425, 1435, true);
  var midnight = day.AddDays(1);
  schedule = new Night2155.BroadcastSchedule();
  Expect(schedule, day.AddMinutes(1435), 2200, crossing);
  Expect(schedule, midnight.AddMinutes(10).AddTicks(-1), 0, crossing);
  Expect(schedule, midnight.AddMinutes(10), 3, crossing);
  Expect(schedule, midnight.AddMinutes(11), 0, crossing);
  Expect(new Night2155.BroadcastSchedule(), midnight.AddDays(1).AddMinutes(11), 0, crossing);

  var crossesTwice = new Night2155.ScheduleSettings(2, 1435, 1430, true);
  Expect(new Night2155.BroadcastSchedule(), day.AddDays(2).AddMinutes(5), 3, crossesTwice);

  var settings = Night2155.ScheduleSettings.Defaults();
  settings[0] = enabled;
  var queue = new Night2155.BroadcastQueue();
  queue.Collect(end, settings);
  var activeEnd = queue.TakeNext();
  queue.Collect(end.AddMinutes(15), settings);
  var overdue = queue.TakeEscalation(activeEnd);
  if (overdue == null || overdue.Kind != Night2155.BroadcastKind.Overdue || overdue.Day != day)
   throw new System.Exception("Overdue warning must replace a visible end notification for its broadcast");

  queue = new Night2155.BroadcastQueue();
  queue.Collect(end, settings);
  queue.Collect(end.AddMinutes(15), settings);
  if (queue.TakeNext().Kind != Night2155.BroadcastKind.Overdue || queue.TakeNext() != null)
   throw new System.Exception("A queued end notification must be superseded by its overdue warning");
 }

}
