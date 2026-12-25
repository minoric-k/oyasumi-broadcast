using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Night2155
{
    internal sealed class ScheduleDialog : Form
    {
        private readonly CheckBox[] weekdays = new CheckBox[7];
        private readonly DateTimePicker warningClock;
        private readonly DateTimePicker endClock;
        private readonly Label status;
        private readonly Button save;
        private readonly string path;
        public ScheduleSettings SavedSettings { get; private set; }

        public ScheduleDialog(ScheduleSettings settings, string path, bool loadFailed)
        {
            this.path = path;
            Text = "おやすみ放送局の設定";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);
            Font = SystemFonts.MessageBoxFont;

            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
            Controls.Add(content);
            content.Controls.Add(new Label { Text = "放送する曜日", AutoSize = true });
            var days = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 12) };
            string[] labels = { "日曜", "月曜", "火曜", "水曜", "木曜", "金曜", "土曜" };
            for (int offset = 1; offset <= 7; offset++)
            {
                int day = offset % 7;
                var checkbox = new CheckBox {
                    Text = labels[day],
                    AutoSize = true,
                    Checked = settings.RunsOn((DayOfWeek)day),
                    Margin = new Padding(3, 3, 8, 3)
                };
                weekdays[day] = checkbox;
                days.Controls.Add(checkbox);
            }
            content.Controls.Add(days);

            var times = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
            warningClock = AddTimePicker(times, "予告の時刻", settings.WarningMinutes, 0);
            endClock = AddTimePicker(times, "終了通知の時刻", settings.EndMinutes, 1);
            content.Controls.Add(times);

            status = new Label { AutoSize = true, Margin = new Padding(3, 10, 3, 10) };
            content.Controls.Add(status);
            if (loadFailed)
                content.Controls.Add(new Label { Text = "保存済みの設定を読み込めなかったため、初期値を表示しています。", AutoSize = true });

            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
            save = new Button { Text = "保存", AutoSize = true };
            var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            content.Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = cancel;

            warningClock.ValueChanged += delegate { RefreshStatus(); };
            endClock.ValueChanged += delegate { RefreshStatus(); };
            foreach (CheckBox day in weekdays)
                day.CheckedChanged += delegate { RefreshStatus(); };
            save.Click += delegate { SaveSchedule(); };
            RefreshStatus();
        }

        private static DateTimePicker AddTimePicker(TableLayoutPanel parent, string label, int minutes, int row)
        {
            parent.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            var picker = new DateTimePicker {
                AccessibleName = label,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "HH:mm",
                ShowUpDown = true,
                Value = DateTime.Today.AddMinutes(minutes),
                Width = 90
            };
            parent.Controls.Add(picker, 1, row);
            return picker;
        }

        private int SelectedDays()
        {
            int days = 0;
            for (int day = 0; day < weekdays.Length; day++)
                if (weekdays[day].Checked)
                    days |= 1 << day;
            return days;
        }

        private void RefreshStatus()
        {
            TimeSpan warning = warningClock.Value.TimeOfDay;
            TimeSpan end = endClock.Value.TimeOfDay;
            save.Enabled = warning != end;
            if (warning == end)
                status.Text = "予告と終了には別々の時刻を指定してください。";
            else if (SelectedDays() == 0)
                status.Text = "曜日が選ばれていないため、予約放送は停止します。";
            else if (end < warning)
                status.Text = "終了通知は選んだ曜日の翌日に放送します。";
            else
                status.Text = "選んだ曜日に、この時刻で放送します。";
        }

        private void SaveSchedule()
        {
            var settings = new ScheduleSettings(SelectedDays(), (int)warningClock.Value.TimeOfDay.TotalMinutes,
                (int)endClock.Value.TimeOfDay.TotalMinutes);
            try
            {
                ScheduleStore.Save(path, settings);
                SavedSettings = settings;
                DialogResult = DialogResult.OK;
            }
            catch (IOException) { ShowSaveError(); }
            catch (UnauthorizedAccessException) { ShowSaveError(); }
        }

        private void ShowSaveError()
        {
            MessageBox.Show(this, "設定を保存できませんでした。もう一度お試しください。",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
