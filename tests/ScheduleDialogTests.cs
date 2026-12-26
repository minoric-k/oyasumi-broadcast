using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Night2155;

public static class ScheduleDialogTests
{
    private static IEnumerable<Control> Children(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control descendant in Children(child))
                yield return descendant;
        }
    }

    private static T Named<T>(Control parent, string name) where T : Control
    {
        return Children(parent).OfType<T>().Single(control => control.Name == name);
    }

    private static IEnumerable<CheckBox> Weekdays(Control tab)
    {
        return Children(tab).OfType<CheckBox>().Where(day => day.Name.StartsWith("Weekday", StringComparison.Ordinal));
    }

    private static void VerifyChoices(ComboBox list, int start, int count, string suffix)
    {
        if (list.DropDownStyle != ComboBoxStyle.DropDownList ||
            !list.Items.Cast<string>().SequenceEqual(Enumerable.Range(0, count).Select(i => (start + 5 * i) + suffix)))
            throw new Exception("Incorrect timing choices");
    }

    public static void Run()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT && !WindowsActivity.MayShow(false))
            throw new Exception("The standard Windows desktop was not detected as available");
        string directory = Path.Combine(Path.GetTempPath(), "oyasumi-dialog-" + Guid.NewGuid());
        string path = Path.Combine(directory, "schedules.ini");
        var startupChanges = new List<bool>();
        var previews = new List<Tuple<int, BroadcastKind, ScheduleSettings>>();
        try
        {
            using (var dialog = new ScheduleDialog(ScheduleSettings.Defaults(), path, false, true, false, startupChanges.Add,
                playPreview: (slot, kind, draft) => previews.Add(Tuple.Create(slot, kind, draft))))
            {
                dialog.Show();
                Application.DoEvents();
                var tabs = Children(dialog).OfType<TabControl>().Single();
                var startup = Children(dialog).OfType<CheckBox>().Single(box => box.Text.StartsWith("Windows"));
                var idle = Named<CheckBox>(dialog, "WaitWhenIdle");
                var save = Children(dialog).OfType<Button>().Single(button => button.Text == "保存");
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    VerifyWindowsPainting(dialog, startup, idle, save, Named<Button>(tabs.TabPages[0], "PreviewAdvance"));
                var weekdays = Weekdays(tabs.TabPages[0]).ToArray();
                if (weekdays.Length != 7 || weekdays.Any(day => !day.Visible || !day.Parent.ClientRectangle.Contains(day.Bounds)))
                    throw new Exception("All seven weekdays must be visible");
                if (tabs.TabPages.Count != 3 || !startup.Checked || idle.Checked ||
                    weekdays.Any(day => !day.Checked) || Weekdays(tabs.TabPages[1]).Any(day => day.Checked) ||
                    Weekdays(tabs.TabPages[2]).Any(day => day.Checked))
                    throw new Exception("Incorrect schedule and startup defaults");

                tabs.SelectedIndex = 1;
                var second = tabs.TabPages[1];
                Named<ComboBox>(second, "MascotCharacter").SelectedItem = "ねこさん";
                Weekdays(second).Single(day => day.Text == "金").Checked = true;
                Children(second).OfType<DateTimePicker>().Single().Value = DateTime.Today.AddMinutes(10);
                var advance = Named<CheckBox>(second, "AdvanceEnabled");
                var lead = Named<ComboBox>(second, "AdvanceOffset");
                var overdue = Named<CheckBox>(second, "OverdueEnabled");
                var delay = Named<ComboBox>(second, "OverdueOffset");
                VerifyChoices(lead, 5, 6, "分前");
                VerifyChoices(delay, 10, 11, "分後");
                if (!advance.Checked || !lead.Enabled || (string)lead.SelectedItem != "5分前" ||
                    overdue.Checked || delay.Enabled || (string)delay.SelectedItem != "15分後")
                    throw new Exception("Incorrect default lead or delay");
                lead.SelectedItem = "20分前";
                overdue.Checked = true;
                delay.SelectedItem = "25分後";
                if (!delay.Enabled) throw new Exception("Enabling the warning did not enable its dropdown");
                var hint = Named<Label>(second, "TimingHint");
                if (!hint.Visible || hint.Text != "予告は終了日の前日" || !hint.Parent.ClientRectangle.Contains(hint.Bounds))
                    throw new Exception("The midnight timing note must fit in the settings layout");

                tabs.SelectedIndex = 2;
                var third = tabs.TabPages[2];
                Named<ComboBox>(third, "MascotCharacter").SelectedItem = "ひよこさん";
                Weekdays(third).Single(day => day.Text == "日").Checked = true;
                Named<CheckBox>(third, "AdvanceEnabled").Checked = false;
                if (Named<ComboBox>(third, "AdvanceOffset").Enabled)
                    throw new Exception("Turning advance off did not disable its dropdown");

                var stages = new[] { BroadcastKind.Advance, BroadcastKind.End, BroadcastKind.Overdue };
                var labels = new[] { "そろそろ準備", "おしまいの時間", "時間すぎたよ" };
                for (int slot = 0; slot < tabs.TabCount; slot++)
                {
                    tabs.SelectedIndex = slot;
                    for (int index = 0; index < stages.Length; index++)
                    {
                        var button = Named<Button>(tabs.TabPages[slot], "Preview" + stages[index]);
                        if (button.Text != labels[index] || !button.Visible || !button.Parent.ClientRectangle.Contains(button.Bounds))
                            throw new Exception("A preview button is missing or clipped");
                        button.PerformClick();
                    }
                }
                if (previews.Count != 9 || File.Exists(path) || !dialog.Visible || startupChanges.Count != 0)
                    throw new Exception("Previewing should keep the dialog open with unsaved settings");
                for (int index = 0; index < previews.Count; index++)
                {
                    var preview = previews[index];
                    if (preview.Item1 != index / 3 || preview.Item2 != stages[index % 3] ||
                        preview.Item3.Character != (MascotCharacter)(index / 3))
                        throw new Exception("A preview did not use the selected slot, stage, and draft mascot");
                }
                if (previews[3].Item3.EndMinutes != 10 || previews[3].Item3.LeadMinutes != 20 ||
                    previews[3].Item3.OverdueDelay != 25 || previews[6].Item3.AdvanceEnabled)
                    throw new Exception("Previews must use the current fields and work for disabled stages");

                startup.Checked = false;
                idle.Checked = true;
                save.PerformClick();
                bool waitWhenIdle;
                var stored = ScheduleStore.Load(path, out waitWhenIdle);
                if (dialog.DialogResult != DialogResult.OK || !stored[0].Matches(ScheduleSettings.Default) ||
                    stored[1].Days != 32 || stored[1].EndMinutes != 10 || !stored[1].AdvanceEnabled ||
                    stored[1].LeadMinutes != 20 || !stored[1].OverdueEnabled || stored[1].OverdueDelay != 25 ||
                    stored[1].Character != MascotCharacter.Cat || stored[2].Character != MascotCharacter.Chick ||
                    stored[2].Days != 1 || stored[2].AdvanceEnabled ||
                    dialog.LaunchAtSignIn || !dialog.WaitWhenIdle || !waitWhenIdle ||
                    !startupChanges.SequenceEqual(new[] { false }))
                    throw new Exception("Settings did not persist the relative timing and idle preference");
            }

            bool savedIdle;
            var saved = ScheduleStore.Load(path, out savedIdle);
            using (var reopened = new ScheduleDialog(saved, path, false, false, false, startupChanges.Add, null, savedIdle))
            {
                reopened.Show();
                Application.DoEvents();
                var tabs = Children(reopened).OfType<TabControl>().Single();
                tabs.SelectedIndex = 1;
                var second = tabs.TabPages[1];
                var startup = Children(reopened).OfType<CheckBox>().Single(box => box.Text.StartsWith("Windows"));
                if (Weekdays(second).Single(day => day.Checked).Text != "金" ||
                    (string)Named<ComboBox>(second, "AdvanceOffset").SelectedItem != "20分前" ||
                    (string)Named<ComboBox>(second, "OverdueOffset").SelectedItem != "25分後" ||
                    (string)Named<ComboBox>(second, "MascotCharacter").SelectedItem != "ねこさん" ||
                    !Named<CheckBox>(reopened, "WaitWhenIdle").Checked || startup.Checked)
                    throw new Exception("The saved configuration did not reload");
                startup.Checked = true;
                Children(reopened).OfType<Button>().Single(button => button.Text == "保存").PerformClick();
                if (!reopened.LaunchAtSignIn || !startupChanges.SequenceEqual(new[] { false, true }))
                    throw new Exception("The settings window did not turn startup back on");
            }
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
        VerifyDeadline(BroadcastKind.End);
        VerifyDeadline(BroadcastKind.Overdue);
        Console.WriteLine("Settings save and reload, all nine draft previews, dropdowns, and automatic dismissal passed.");
    }

    private static Bitmap Capture(Rectangle screenArea)
    {
        var image = new Bitmap(screenArea.Width, screenArea.Height);
        try
        {
            using (Graphics graphics = Graphics.FromImage(image))
                graphics.CopyFromScreen(screenArea.Location, Point.Empty, screenArea.Size);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static void VerifyWindowsPainting(Form dialog, params Control[] controls)
    {
        Point previousCursor = Cursor.Position;
        try
        {
            dialog.Activate();
            Cursor.Position = dialog.PointToScreen(new Point(1, 1));
            dialog.Refresh();
            Application.DoEvents();
            string screenshot = Environment.GetEnvironmentVariable("OYASUMI_SETTINGS_SCREENSHOT");
            if (!String.IsNullOrEmpty(screenshot))
                using (Bitmap image = Capture(dialog.RectangleToScreen(dialog.ClientRectangle)))
                    image.Save(screenshot, ImageFormat.Png);
            foreach (Control control in controls)
            {
                Rectangle bounds = control.RectangleToScreen(control.ClientRectangle);
                using (Bitmap original = Capture(bounds))
                {
                    int background = control.BackColor.ToArgb();
                    if (original.GetPixel(0, 0).ToArgb() != background ||
                        original.GetPixel(original.Width - 1, 0).ToArgb() != background)
                        throw new Exception(String.Format("Unexpected background on {0} at {1}: expected #{2:X8}, got {3} and {4}",
                            control.Text, bounds, background, original.GetPixel(0, 0), original.GetPixel(original.Width - 1, 0)));

                    // Simulate Windows invalidating only a strip of a label or button during repaint.
                    control.Invalidate(new Rectangle(control.Width / 4, 3, control.Width / 2, control.Height - 6));
                    control.Update();
                    Application.DoEvents();
                    using (Bitmap repainted = Capture(bounds))
                    {
                        for (int y = 0; y < original.Height; y++)
                            for (int x = 0; x < original.Width; x++)
                                if (original.GetPixel(x, y) != repainted.GetPixel(x, y))
                                    throw new Exception("Partial redraw changed the control's appearance: " + control.Text);
                    }
                }
            }

            Console.WriteLine("Windows settings remain clean during partial redraws.");
        }
        finally { Cursor.Position = previousCursor; }
    }

    private static void VerifyDeadline(BroadcastKind kind)
    {
        DateTime deadline = DateTime.Now.AddMilliseconds(700);
        DateTime closedAt = DateTime.MinValue;
        Broadcast frame = null;
        frame = new Broadcast(Screen.PrimaryScreen, 0, kind, false, ScheduleSettings.Default,
            deadline.AddMinutes(-10), deadline, delegate {
                if (closedAt != DateTime.MinValue) return;
                closedAt = DateTime.Now;
                frame.Close();
            });
        using (frame)
        {
            frame.Show();
            var timer = Stopwatch.StartNew();
            while (!frame.IsDisposed && timer.Elapsed.TotalSeconds < 3)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
            if (!frame.IsDisposed || closedAt < deadline)
                throw new Exception("The notification window did not close at its deadline");
        }
    }
}
