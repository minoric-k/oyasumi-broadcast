using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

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

    private static IEnumerable<CheckBox> Weekdays(Control tab)
    {
        return Children(tab).OfType<CheckBox>().Where(day => day.Text.EndsWith("曜"));
    }

    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "oyasumi-dialog-" + Guid.NewGuid());
        string path = Path.Combine(directory, "schedules.ini");
        var startupChanges = new List<bool>();
        try
        {
            using (var dialog = new Night2155.ScheduleDialog(Night2155.ScheduleSettings.Defaults(),
                path, false, true, false, startupChanges.Add))
            {
                dialog.Show();
                Application.DoEvents();
                var tabs = Children(dialog).OfType<TabControl>().Single();
                var startup = Children(dialog).OfType<CheckBox>().Single(box => box.Text.StartsWith("Windows"));
                var save = Children(dialog).OfType<Button>().Single(button => button.Text == "保存");
                var weekdayControls = Weekdays(tabs.TabPages[0]).ToArray();
                if (weekdayControls.Length != 7 || weekdayControls.Any(day =>
                    !day.Visible || !day.Parent.ClientRectangle.Contains(day.Bounds)))
                    throw new Exception("All seven weekdays must be visible inside the settings form");
                if (tabs.TabPages.Count != 3 || !startup.Checked ||
                    Weekdays(tabs.TabPages[0]).Any(day => !day.Checked) ||
                    Weekdays(tabs.TabPages[1]).Any(day => day.Checked) ||
                    Weekdays(tabs.TabPages[2]).Any(day => day.Checked))
                    throw new Exception("Incorrect schedule or startup defaults");

                for (int slot = 0; slot < tabs.TabPages.Count; slot++)
                    if (Children(tabs.TabPages[slot]).OfType<ComboBox>().Single().SelectedItem.ToString() != "くまさん")
                        throw new Exception("All three broadcasts should select the bear by default");
                tabs.SelectedIndex = 1;
                Children(tabs.TabPages[1]).OfType<ComboBox>().Single().SelectedItem = "ねこさん";
                var days = Weekdays(tabs.TabPages[1]).ToArray();
                var clocks = Children(tabs.TabPages[1]).OfType<DateTimePicker>().ToArray();
                days.Single(day => day.Text == "金曜").Checked = true;
                clocks[0].Value = DateTime.Today.AddHours(23).AddMinutes(55);
                clocks[1].Value = clocks[0].Value;
                if (save.Enabled)
                    throw new Exception("The settings window accepted simultaneous notification times");
                clocks[1].Value = DateTime.Today.AddMinutes(10);
                var overdue = Children(tabs.TabPages[1]).OfType<CheckBox>().Single(box => box.Name == "OverdueEnabled");
                var delay = Children(tabs.TabPages[1]).OfType<NumericUpDown>().Single();
                if (overdue.Checked || delay.Enabled || delay.Value != 15)
                    throw new Exception("Overdue warning should be disabled with a 15-minute default");
                overdue.Checked = true;
                if (!delay.Enabled)
                    throw new Exception("The warning delay should be editable when enabled");
                delay.Value = 25;

                tabs.SelectedIndex = 2;
                Children(tabs.TabPages[2]).OfType<ComboBox>().Single().SelectedItem = "ひよこさん";
                Weekdays(tabs.TabPages[2]).Single(day => day.Text == "日曜").Checked = true;
                startup.Checked = false;
                save.PerformClick();
                var stored = Night2155.ScheduleStore.Load(path);
                if (dialog.DialogResult != DialogResult.OK || !stored[0].Matches(Night2155.ScheduleSettings.Default) ||
                    stored[1].Days != (1 << (int)DayOfWeek.Friday) || stored[1].WarningMinutes != 1435 ||
                    stored[1].EndMinutes != 10 || !stored[1].OverdueEnabled || stored[1].OverdueDelay != 25 ||
                    stored[1].Character != Night2155.MascotCharacter.Cat || stored[2].Character != Night2155.MascotCharacter.Chick ||
                    stored[2].Days != 1 || stored[2].OverdueEnabled ||
                    dialog.LaunchAtSignIn || !startupChanges.SequenceEqual(new[] { false }))
                    throw new Exception("The settings window did not save the three independent schedules and startup choice");
            }
            using (var reopened = new Night2155.ScheduleDialog(Night2155.ScheduleStore.Load(path),
                path, false, false, false, startupChanges.Add))
            {
                reopened.Show();
                Application.DoEvents();
                var tabs = Children(reopened).OfType<TabControl>().Single();
                tabs.SelectedIndex = 1;
                var selected = Weekdays(tabs.TabPages[1]).Single(day => day.Checked);
                var clocks = Children(tabs.TabPages[1]).OfType<DateTimePicker>().ToArray();
                var startup = Children(reopened).OfType<CheckBox>().Single(box => box.Text.StartsWith("Windows"));
                if (selected.Text != "金曜" || clocks[0].Value.TimeOfDay.TotalMinutes != 1435 ||
                    clocks[1].Value.TimeOfDay.TotalMinutes != 10 || startup.Checked ||
                    !Children(tabs.TabPages[1]).OfType<CheckBox>().Single(box => box.Name == "OverdueEnabled").Checked ||
                    Children(tabs.TabPages[1]).OfType<NumericUpDown>().Single().Value != 25 ||
                    Children(tabs.TabPages[1]).OfType<ComboBox>().Single().SelectedItem.ToString() != "ねこさん" ||
                    Children(tabs.TabPages[2]).OfType<ComboBox>().Single().SelectedItem.ToString() != "ひよこさん")
                    throw new Exception("The settings window did not reload the saved values");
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
        Console.WriteLine("Schedule dialog saved independent mascots and schedules and toggled startup off and on.");
    }
}
