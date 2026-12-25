using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Night2155
{
    internal sealed class ScheduleDialog : Form
    {
        private readonly ScheduleEditor[] editors = new ScheduleEditor[ScheduleSettings.SlotCount];
        private readonly TabControl tabs;
        private readonly CheckBox startup;
        private readonly Button save;
        private readonly string path;
        private readonly Action<bool> configureStartup;
        private readonly bool retryStartup;
        public ScheduleSettings[] SavedSettings { get; private set; }
        public bool LaunchAtSignIn { get; private set; }
        public bool StartupRegistrationFailed { get; private set; }

        public ScheduleDialog(ScheduleSettings[] settings, string path, bool loadFailed, bool launchAtSignIn,
            bool retryStartup, Action<bool> configureStartup, Icon appIcon = null)
        {
            this.path = path;
            this.configureStartup = configureStartup;
            this.retryStartup = retryStartup;
            LaunchAtSignIn = launchAtSignIn;
            StartupRegistrationFailed = retryStartup;
            Text = "おやすみ放送局";
            Icon = appIcon;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);
            Font = SystemFonts.MessageBoxFont;
            BackColor = MascotArt.Cream;
            ForeColor = MascotArt.Ink;

            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true };
            Controls.Add(content);
            var titleFont = new Font(Font.FontFamily, 15f, FontStyle.Bold);
            var title = new Label { Text = "放送の設定", Font = titleFont, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
            title.Disposed += delegate { titleFont.Dispose(); };
            content.Controls.Add(title);
            tabs = new TabControl {
                Size = new Size(640, 303), Margin = new Padding(0, 0, 0, 12),
                DrawMode = TabDrawMode.OwnerDrawFixed, SizeMode = TabSizeMode.Fixed, ItemSize = new Size(162, 34)
            };
            tabs.DrawItem += DrawTab;
            save = new Button {
                Text = "保存", Size = new Size(104, 32), FlatStyle = FlatStyle.Flat,
                BackColor = MascotArt.Blue, ForeColor = Color.White
            };
            save.FlatAppearance.BorderSize = 0;
            for (int slot = 0; slot < editors.Length; slot++)
            {
                var page = new TabPage("放送 " + (slot + 1)) { BackColor = MascotArt.Cream };
                var editor = new ScheduleEditor(settings[slot]);
                editors[slot] = editor;
                editor.Changed += RefreshTabs;
                page.Controls.Add(editor);
                tabs.TabPages.Add(page);
            }
            content.Controls.Add(tabs);
            startup = new CheckBox {
                Text = "Windowsへのサインイン時に自動で起動する",
                AutoSize = true,
                Checked = launchAtSignIn
            };
            content.Controls.Add(startup);
            if (loadFailed)
                content.Controls.Add(new Label { Text = "保存済みの設定を読み込めなかったため、初期値を表示しています。", AutoSize = true });
            if (retryStartup)
                content.Controls.Add(new Label { Text = "自動起動を登録できませんでした。保存すると再試行します。", AutoSize = true });

            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
            var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            content.Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = cancel;
            save.Click += delegate { SaveSettings(); };
            RefreshTabs();
        }

        private void DrawTab(object sender, DrawItemEventArgs e)
        {
            bool selected = e.Index == tabs.SelectedIndex;
            Rectangle bounds = e.Bounds;
            bounds.Width -= 2;
            using (var brush = new SolidBrush(selected ? MascotArt.Blue : MascotArt.Sky))
                e.Graphics.FillRectangle(brush, bounds);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, Font, bounds,
                selected ? Color.White : MascotArt.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        }

        private void RefreshTabs()
        {
            bool valid = true;
            for (int slot = 0; slot < editors.Length; slot++)
            {
                var editor = editors[slot];
                tabs.TabPages[slot].Text = "放送 " + (slot + 1) +
                    (!editor.Valid ? "（要確認）" : (editor.HasDays ? "" : "（停止）"));
                valid = valid && editor.Valid;
            }
            save.Enabled = valid;
        }

        private void SaveSettings()
        {
            var settings = Array.ConvertAll(editors, editor => editor.ReadSettings());
            try { ScheduleStore.Save(path, settings); }
            catch (IOException) { ShowSaveError(); return; }
            catch (UnauthorizedAccessException) { ShowSaveError(); return; }

            SavedSettings = settings;
            if (startup.Checked != LaunchAtSignIn || (startup.Checked && retryStartup))
            {
                try
                {
                    configureStartup(startup.Checked);
                    LaunchAtSignIn = startup.Checked;
                    StartupRegistrationFailed = false;
                }
                catch (Exception)
                {
                    StartupRegistrationFailed = startup.Checked && LaunchAtSignIn;
                    MessageBox.Show(this, "放送設定は保存しました。自動起動の設定を変更できませんでした。",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            DialogResult = DialogResult.OK;
        }

        private void ShowSaveError()
        {
            MessageBox.Show(this, "設定を保存できませんでした。もう一度お試しください。",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private sealed class ScheduleEditor : UserControl
        {
            private readonly CheckBox[] weekdays = new CheckBox[7];
            private readonly DateTimePicker warningClock;
            private readonly DateTimePicker endClock;
            private readonly CheckBox overdue;
            private readonly NumericUpDown overdueDelay;
            private readonly ComboBox character;
            private readonly MascotPreview preview;
            private readonly Label status;
            public event Action Changed;

            private int WarningMinutes { get { return (int)warningClock.Value.TimeOfDay.TotalMinutes; } }
            private int EndMinutes { get { return (int)endClock.Value.TimeOfDay.TotalMinutes; } }
            public bool Valid { get { return WarningMinutes != EndMinutes; } }
            public bool HasDays { get { return SelectedDays() != 0; } }

            public ScheduleEditor(ScheduleSettings settings)
            {
                Dock = DockStyle.Fill;
                var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
                columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 69));
                columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31));
                Controls.Add(columns);
                var content = new TableLayoutPanel {
                    Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true
                };
                columns.Controls.Add(content, 0, 0);
                preview = new MascotPreview(settings.Character) { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
                columns.Controls.Add(preview, 1, 0);
                var selector = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
                selector.Controls.Add(new Label { Text = "キャラクター", AutoSize = true, Margin = new Padding(3, 8, 5, 0) });
                character = new ComboBox {
                    Name = "MascotCharacter", AccessibleName = "キャラクター", DropDownStyle = ComboBoxStyle.DropDownList,
                    DrawMode = DrawMode.OwnerDrawFixed, Width = 176, ItemHeight = 26
                };
                foreach (MascotCharacter option in Enum.GetValues(typeof(MascotCharacter)))
                    character.Items.Add(MascotArt.Name(option));
                character.SelectedIndex = (int)settings.Character;
                character.DrawItem += DrawCharacterOption;
                character.SelectedIndexChanged += delegate {
                    preview.Character = (MascotCharacter)character.SelectedIndex;
                    preview.Invalidate();
                };
                selector.Controls.Add(character);
                content.Controls.Add(selector);
                content.Controls.Add(new Label { Text = "放送する曜日", AutoSize = true });
                var days = new TableLayoutPanel {
                    AutoSize = true, ColumnCount = 4, RowCount = 2, Margin = new Padding(0, 2, 0, 8)
                };
                string[] labels = { "日曜", "月曜", "火曜", "水曜", "木曜", "金曜", "土曜" };
                for (int offset = 1; offset <= 7; offset++)
                {
                    int day = offset % 7;
                    var checkbox = new CheckBox {
                        Text = labels[day], AutoSize = true, Checked = settings.RunsOn((DayOfWeek)day),
                        Margin = new Padding(3, 3, 8, 3)
                    };
                    weekdays[day] = checkbox;
                    days.Controls.Add(checkbox, (offset - 1) % 4, (offset - 1) / 4);
                }
                content.Controls.Add(days);

                var times = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
                warningClock = AddTimePicker(times, "予告の時刻", settings.WarningMinutes, 0);
                endClock = AddTimePicker(times, "終了通知の時刻", settings.EndMinutes, 1);
                content.Controls.Add(times);
                var overdueRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
                overdue = new CheckBox {
                    Name = "OverdueEnabled", Text = "警告を表示する", AutoSize = true,
                    Checked = settings.OverdueEnabled, Margin = new Padding(3, 5, 12, 3)
                };
                overdueDelay = new NumericUpDown {
                    AccessibleName = "終了から警告までの分数", Minimum = 1, Maximum = ScheduleSettings.MaxOverdueDelay,
                    Value = settings.OverdueDelay, Width = 60, Enabled = overdue.Checked
                };
                overdueRow.Controls.Add(overdue);
                overdueRow.Controls.Add(new Label { Text = "終了から", AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
                overdueRow.Controls.Add(overdueDelay);
                overdueRow.Controls.Add(new Label { Text = "分後", AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
                content.Controls.Add(overdueRow);
                status = new Label { AutoSize = true, Margin = new Padding(3, 10, 3, 10) };
                content.Controls.Add(status);

                warningClock.ValueChanged += delegate { RefreshStatus(); };
                endClock.ValueChanged += delegate { RefreshStatus(); };
                overdue.CheckedChanged += delegate { overdueDelay.Enabled = overdue.Checked; };
                foreach (CheckBox day in weekdays)
                    day.CheckedChanged += delegate { RefreshStatus(); };
                RefreshStatus();
            }

            private static DateTimePicker AddTimePicker(TableLayoutPanel parent, string label, int minutes, int row)
            {
                parent.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
                var picker = new DateTimePicker {
                    AccessibleName = label, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm",
                    ShowUpDown = true, Value = DateTime.Today.AddMinutes(minutes), Width = 90
                };
                parent.Controls.Add(picker, 1, row);
                return picker;
            }

            private void DrawCharacterOption(object sender, DrawItemEventArgs e)
            {
                e.DrawBackground();
                if (e.Index < 0) return;
                Rectangle text = e.Bounds;
                text.X += 32;
                text.Width -= 32;
                MascotArt.DrawPortrait(e.Graphics, new RectangleF(e.Bounds.X + 3, e.Bounds.Y, 25, e.Bounds.Height),
                    (MascotCharacter)e.Index, BroadcastKind.Advance);
                TextRenderer.DrawText(e.Graphics, character.Items[e.Index].ToString(), Font, text, e.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                e.DrawFocusRectangle();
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
                if (!Valid)
                    status.Text = "予告と終了には別々の時刻を指定してください。";
                else if (!HasDays)
                    status.Text = "曜日を選ぶと、この放送を有効にできます。";
                else if (EndMinutes < WarningMinutes)
                    status.Text = "終了通知は選んだ曜日の翌日に放送します。";
                else
                    status.Text = "選んだ曜日に、この時刻で放送します。";
                if (Changed != null)
                    Changed();
            }

            public ScheduleSettings ReadSettings()
            {
                return new ScheduleSettings(SelectedDays(), WarningMinutes, EndMinutes,
                    overdue.Checked, (int)overdueDelay.Value, (MascotCharacter)character.SelectedIndex);
            }
        }

        private sealed class MascotPreview : Control
        {
            public MascotCharacter Character { get; set; }

            public MascotPreview(MascotCharacter character)
            {
                Character = character;
                BackColor = MascotArt.Sky;
                DoubleBuffered = true;
                TabStop = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var view = new RectangleF(8, 8, Math.Max(1, Width - 16), Math.Max(1, Height - 35));
                MascotArt.Draw(e.Graphics, view, Character, BroadcastKind.Advance);
                TextRenderer.DrawText(e.Graphics, MascotArt.Name(Character), Font,
                    new Rectangle(0, Math.Max(0, Height - 28), Width, 25), MascotArt.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
