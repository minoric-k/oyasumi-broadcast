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

    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "oyasumi-dialog-" + Guid.NewGuid());
        string path = Path.Combine(directory, "schedule.ini");
        try
        {
            using (var dialog = new Night2155.ScheduleDialog(Night2155.ScheduleSettings.Default, path, false))
            {
                dialog.Show();
                Application.DoEvents();
                var days = Children(dialog).OfType<CheckBox>().ToArray();
                var clocks = Children(dialog).OfType<DateTimePicker>().ToArray();
                var save = Children(dialog).OfType<Button>().Single(button => button.Text == "保存");
                if (days.Length != 7 || days.Any(day => !day.Checked) || clocks.Length != 2)
                    throw new Exception("Missing default schedule controls");
                foreach (var day in days)
                    day.Checked = day.Text == "金曜";

                clocks[0].Value = DateTime.Today.AddHours(23).AddMinutes(55);
                clocks[1].Value = clocks[0].Value;
                if (save.Enabled)
                    throw new Exception("The settings window accepted simultaneous notification times");
                clocks[1].Value = DateTime.Today.AddMinutes(10);

                save.PerformClick();
                var stored = Night2155.ScheduleStore.Load(path);
                if (dialog.DialogResult != DialogResult.OK || stored.Days != (1 << (int)DayOfWeek.Friday) ||
                    stored.WarningMinutes != 1435 || stored.EndMinutes != 10)
                    throw new Exception("The settings window did not save the selected overnight schedule");
            }
            using (var reopened = new Night2155.ScheduleDialog(Night2155.ScheduleStore.Load(path), path, false))
            {
                var selected = Children(reopened).OfType<CheckBox>().Single(day => day.Checked);
                var clocks = Children(reopened).OfType<DateTimePicker>().ToArray();
                if (selected.Text != "金曜" || clocks[0].Value.TimeOfDay.TotalMinutes != 1435 ||
                    clocks[1].Value.TimeOfDay.TotalMinutes != 10)
                    throw new Exception("The settings window did not reload the saved values");
            }
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
        Console.WriteLine("Schedule dialog saved and reloaded a Friday overnight schedule.");
    }
}
