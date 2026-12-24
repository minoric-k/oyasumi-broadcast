public static class ScheduleTests {
 static void Expect(Night2155.BroadcastSchedule schedule, System.DateTime now, int expected) {
  int actual = schedule.TakeDue(now);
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
  System.Console.WriteLine("Schedule tests passed");
 }
}
