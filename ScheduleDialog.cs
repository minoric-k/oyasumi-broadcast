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
        private readonly CheckBox idle;
        private readonly Button save;
        private readonly string path;
        private readonly Action<bool> configureStartup;
        private readonly bool retryStartup;
        public ScheduleSettings[] SavedSettings { get; private set; }
        public bool LaunchAtSignIn { get; private set; }
        public bool StartupRegistrationFailed { get; private set; }
        public bool WaitWhenIdle { get; private set; }

        public ScheduleDialog(ScheduleSettings[] settings, string path, bool loadFailed, bool launchAtSignIn,
            bool retryStartup, Action<bool> configureStartup, Icon appIcon = null, bool waitWhenIdle = false,
            Action<int, BroadcastKind, ScheduleSettings> playPreview = null)
        {
            this.path = path;
            this.configureStartup = configureStartup;
            this.retryStartup = retryStartup;
            LaunchAtSignIn = launchAtSignIn;
            WaitWhenIdle = waitWhenIdle;
            StartupRegistrationFailed = retryStartup;
            Text = "おやすみ放送局";
            Icon = appIcon;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(19, 14, 19, 14);
            var uiFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 10f);
            Font = uiFont;
            Disposed += delegate { uiFont.Dispose(); };
            BackColor = ScheduleTheme.Background;
            ForeColor = ScheduleTheme.Text;

            var content = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill, BackColor = BackColor };
            Controls.Add(content);
            var title = Heading("放送の設定", 20);
            title.Margin = new Padding(0, 0, 0, 12);
            content.Controls.Add(title);
            tabs = new TabControl {
                Size = new Size(700, 315), Margin = new Padding(0, 0, 0, 11), Appearance = TabAppearance.FlatButtons,
                DrawMode = TabDrawMode.OwnerDrawFixed, SizeMode = TabSizeMode.Fixed, ItemSize = new Size(132, 36)
            };
            tabs.DrawItem += DrawTab;
            save = new ScheduleButton("保存", 96, ScheduleButtonKind.Primary);
            for (int slot = 0; slot < editors.Length; slot++)
            {
                int number = slot;
                var page = new TabPage { BackColor = BackColor };
                Action<BroadcastKind, ScheduleSettings> preview = playPreview == null ? null :
                    (Action<BroadcastKind, ScheduleSettings>)((kind, draft) => playPreview(number, kind, draft));
                var editor = new ScheduleEditor(settings[slot], preview);
                editors[slot] = editor;
                editor.Changed += RefreshTabs;
                page.Controls.Add(editor);
                tabs.TabPages.Add(page);
            }
            content.Controls.Add(tabs);

            var footer = new TableLayoutPanel {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0), BackColor = BackColor
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var options = new FlowLayoutPanel {
                AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0), BackColor = BackColor
            };
            startup = new ScheduleCheckBox("Windowsにサインインしたときに起動", launchAtSignIn);
            idle = new ScheduleCheckBox("10分以上操作がないときは通知を待つ", waitWhenIdle) { Name = "WaitWhenIdle" };
            options.Controls.Add(startup);
            options.Controls.Add(idle);
            footer.Controls.Add(options, 0, 0);

            var buttons = new FlowLayoutPanel {
                AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                Margin = new Padding(0, 0, 0, 2), BackColor = BackColor
            };
            var cancel = new ScheduleButton("閉じる", 90, ScheduleButtonKind.Outline) { DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            footer.Controls.Add(buttons, 1, 0);
            content.Controls.Add(footer);
            if (loadFailed)
                content.Controls.Add(new Label { Text = "保存済みの設定を読み込めなかったため、初期値を表示しています。", AutoSize = true });
            if (retryStartup)
                content.Controls.Add(new Label { Text = "自動起動を登録できませんでした。保存すると再試行します。", AutoSize = true });
            AcceptButton = save;
            CancelButton = cancel;
            save.Click += delegate { SaveSettings(); };
            RefreshTabs();
        }

        private static Label Heading(string text, float size)
        {
            var label = new Label { Text = text, AutoSize = true };
            var font = new Font(SystemFonts.MessageBoxFont.FontFamily, size, FontStyle.Bold);
            label.Font = font;
            label.Disposed += delegate { font.Dispose(); };
            return label;
        }

        private void DrawTab(object sender, DrawItemEventArgs e)
        {
            bool selected = e.Index == tabs.SelectedIndex;
            Rectangle bounds = Rectangle.Inflate(e.Bounds, -1, -1);
            using (var brush = new SolidBrush(ScheduleTheme.Background)) e.Graphics.FillRectangle(brush, e.Bounds);
            ScheduleTheme.PaintBox(e.Graphics, bounds, 9, selected ? ScheduleTheme.Primary : ScheduleTheme.SoftBlue);
            ScheduleTheme.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, Font, bounds,
                selected ? ScheduleTheme.PrimaryText : ScheduleTheme.Text);
            if ((e.State & DrawItemState.Focus) != 0)
                ScheduleTheme.DrawFocus(e.Graphics, bounds, selected ? ScheduleTheme.PrimaryText : ScheduleTheme.Text);
        }

        private void RefreshTabs()
        {
            for (int slot = 0; slot < editors.Length; slot++)
                tabs.TabPages[slot].Text = "放送" + (slot + 1) + (editors[slot].HasDays ? "" : "（停止）");
        }

        private void SaveSettings()
        {
            var settings = Array.ConvertAll(editors, editor => editor.ReadSettings());
            try { ScheduleStore.Save(path, settings, idle.Checked); }
            catch (IOException) { ShowSaveError(); return; }
            catch (UnauthorizedAccessException) { ShowSaveError(); return; }

            SavedSettings = settings;
            WaitWhenIdle = idle.Checked;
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
            private readonly DateTimePicker endClock;
            private readonly CheckBox overdue;
            private readonly ComboBox overdueDelay;
            private readonly CheckBox advance;
            private readonly ComboBox advanceLead;
            private readonly ComboBox character;
            private readonly Label timingHint;
            public event Action Changed;

            private int EndMinutes { get { return (int)endClock.Value.TimeOfDay.TotalMinutes; } }
            private int LeadMinutes { get { return ScheduleSettings.MinLead + advanceLead.SelectedIndex * ScheduleSettings.MinuteStep; } }
            private int OverdueDelay { get { return ScheduleSettings.MinOverdueDelay + overdueDelay.SelectedIndex * ScheduleSettings.MinuteStep; } }
            public bool HasDays { get { return SelectedDays() != 0; } }

            public ScheduleEditor(ScheduleSettings settings, Action<BroadcastKind, ScheduleSettings> playPreview)
            {
                Dock = DockStyle.Fill;
                var sections = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(1, 5, 1, 1) };
                sections.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                sections.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                Controls.Add(sections);

                var appearance = Section(sections, 0);
                appearance.ColumnCount = 2;
                appearance.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 109));
                appearance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                appearance.Controls.Add(FieldLabel("キャラクター"), 0, 0);
                character = new ComboBox {
                    Name = "MascotCharacter", AccessibleName = "キャラクター", DropDownStyle = ComboBoxStyle.DropDownList,
                    DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28
                };
                foreach (MascotCharacter option in Enum.GetValues(typeof(MascotCharacter)))
                    character.Items.Add(MascotArt.Name(option));
                character.SelectedIndex = (int)settings.Character;
                character.DrawItem += DrawCharacterOption;
                appearance.Controls.Add(FrameInput(character, 251), 1, 0);
                appearance.Controls.Add(FieldLabel("お試し再生"), 0, 1);
                var playback = new FlowLayoutPanel {
                    AutoSize = true, WrapContents = false, Margin = new Padding(0, 7, 0, 0), Anchor = AnchorStyles.Left
                };
                AddPreview(playback, "そろそろ準備", BroadcastKind.Advance, playPreview);
                AddPreview(playback, "おしまいの時間", BroadcastKind.End, playPreview);
                AddPreview(playback, "時間すぎたよ", BroadcastKind.Overdue, playPreview);
                appearance.Controls.Add(playback, 1, 1);

                var timing = Section(sections, 1);
                var heading = Heading("放送時刻", 12);
                heading.Margin = new Padding(0, 0, 0, 4);
                timing.Controls.Add(heading, 0, 0);
                var columns = new TableLayoutPanel {
                    Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0)
                };
                columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
                columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
                timing.Controls.Add(columns, 0, 1);

                var date = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(0), Anchor = AnchorStyles.Left | AnchorStyles.Top };
                columns.Controls.Add(date, 0, 0);
                date.Controls.Add(FieldLabel("終了時刻"), 0, 0);
                endClock = new DateTimePicker {
                    AccessibleName = "終了時刻", Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm",
                    ShowUpDown = true, Value = DateTime.Today.AddMinutes(settings.EndMinutes)
                };
                date.Controls.Add(FrameInput(endClock, 106), 1, 0);
                date.Controls.Add(FieldLabel("曜日"), 0, 1);
                var days = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                date.Controls.Add(days, 1, 1);
                string[] labels = { "日", "月", "火", "水", "木", "金", "土" };
                for (int offset = 1; offset <= 7; offset++)
                {
                    int day = offset % 7;
                    string label = labels[day];
                    var checkbox = new ScheduleCheckBox(label, settings.RunsOn((DayOfWeek)day), true) {
                        Name = "Weekday" + day, AccessibleName = label + "曜日"
                    };
                    weekdays[day] = checkbox;
                    days.Controls.Add(checkbox);
                }

                var offsets = new TableLayoutPanel {
                    AutoSize = true, ColumnCount = 2, Margin = new Padding(0), Anchor = AnchorStyles.Left | AnchorStyles.Top
                };
                columns.Controls.Add(offsets, 1, 0);
                AddOffsetRow(offsets, 0, "Advance", "予告する", "分前", ScheduleSettings.MinLead,
                    ScheduleSettings.MaxLead, settings.LeadMinutes, settings.AdvanceEnabled, out advance, out advanceLead);
                AddOffsetRow(offsets, 1, "Overdue", "警告する", "分後", ScheduleSettings.MinOverdueDelay,
                    ScheduleSettings.MaxOverdueDelay, settings.OverdueDelay, settings.OverdueEnabled, out overdue, out overdueDelay);
                timingHint = new Label {
                    Name = "TimingHint", AutoSize = true, ForeColor = ScheduleTheme.Text, Margin = new Padding(0, 3, 0, 0)
                };
                timing.Controls.Add(timingHint, 0, 2);

                endClock.ValueChanged += delegate { RefreshStatus(); };
                advance.CheckedChanged += delegate { RefreshStatus(); };
                advanceLead.SelectedIndexChanged += delegate { RefreshStatus(); };
                overdue.CheckedChanged += delegate { RefreshStatus(); };
                overdueDelay.SelectedIndexChanged += delegate { RefreshStatus(); };
                foreach (CheckBox day in weekdays)
                    day.CheckedChanged += delegate { RefreshStatus(); };
                RefreshStatus();
            }

            private static TableLayoutPanel Section(TableLayoutPanel parent, int row)
            {
                var frame = new SchedulePanel {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Padding = new Padding(13, 11, 13, 11), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 7)
                };
                var content = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1 };
                frame.Controls.Add(content);
                parent.Controls.Add(frame, 0, row);
                return content;
            }

            private static Label FieldLabel(string text)
            {
                return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 11, 0) };
            }

            private static Panel FrameInput(Control control, int width)
            {
                var list = control as ComboBox;
                if (list != null)
                {
                    list.FlatStyle = FlatStyle.Flat;
                    list.BackColor = ScheduleTheme.Input;
                    list.ForeColor = ScheduleTheme.Text;
                }
                var picker = control as DateTimePicker;
                if (picker != null)
                {
                    picker.CalendarMonthBackground = ScheduleTheme.Input;
                    picker.CalendarForeColor = ScheduleTheme.Text;
                }
                var frame = new SchedulePanel {
                    Width = width, Height = Math.Max(30, Math.Max(control.Height, control.GetPreferredSize(Size.Empty).Height) + 5),
                    Anchor = AnchorStyles.Left, Margin = new Padding(0, 1, 0, 1), Padding = new Padding(6, 2, 6, 2),
                    FillColor = ScheduleTheme.Input
                };
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                frame.Controls.Add(control);
                frame.Resize += delegate {
                    control.SetBounds(frame.Padding.Left, (frame.ClientSize.Height - control.Height) / 2,
                        Math.Max(1, frame.ClientSize.Width - frame.Padding.Horizontal), control.Height);
                };
                control.SetBounds(frame.Padding.Left, (frame.ClientSize.Height - control.Height) / 2,
                    width - frame.Padding.Horizontal, control.Height);
                return frame;
            }

            private void AddPreview(FlowLayoutPanel row, string label, BroadcastKind kind, Action<BroadcastKind, ScheduleSettings> play)
            {
                var button = new ScheduleButton(label, 171, ScheduleButtonKind.Play) {
                    Name = "Preview" + kind, AccessibleName = label + "をお試し再生", Enabled = play != null
                };
                if (play != null)
                    button.Click += delegate { play(kind, ReadSettings()); };
                row.Controls.Add(button);
            }

            private static void AddOffsetRow(TableLayoutPanel parent, int row, string name, string label, string suffix,
                int minimum, int maximum, int value, bool enabled, out CheckBox toggle, out ComboBox dropdown)
            {
                var check = new ScheduleCheckBox(label, enabled) { Name = name + "Enabled", Anchor = AnchorStyles.Left };
                var list = new ComboBox {
                    Name = name + "Offset", AccessibleName = "終了の何" + suffix + "に" + label,
                    DropDownStyle = ComboBoxStyle.DropDownList, Enabled = enabled
                };
                for (int minutes = minimum; minutes <= maximum; minutes += ScheduleSettings.MinuteStep)
                    list.Items.Add(minutes + suffix);
                list.SelectedIndex = (value - minimum) / ScheduleSettings.MinuteStep;
                check.CheckedChanged += delegate { list.Enabled = check.Checked; };
                parent.Controls.Add(check, 0, row);
                parent.Controls.Add(FrameInput(list, 112), 1, row);
                toggle = check;
                dropdown = list;
            }

            private void DrawCharacterOption(object sender, DrawItemEventArgs e)
            {
                e.DrawBackground();
                if (e.Index < 0) return;
                Rectangle text = e.Bounds;
                text.X += 34;
                text.Width -= 34;
                MascotArt.DrawPortrait(e.Graphics, new RectangleF(e.Bounds.X + 3, e.Bounds.Y, 27, e.Bounds.Height),
                    (MascotCharacter)e.Index, BroadcastKind.Advance);
                ScheduleTheme.DrawText(e.Graphics, character.Items[e.Index].ToString(), Font, text, e.ForeColor, true);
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
                if (HasDays && advance.Checked && EndMinutes < LeadMinutes)
                    timingHint.Text = "予告は終了日の前日";
                else if (HasDays && overdue.Checked && EndMinutes + OverdueDelay >= 1440)
                    timingHint.Text = "警告は終了日の翌日";
                else
                    timingHint.Text = "";
                timingHint.Visible = timingHint.Text.Length != 0;
                if (Changed != null)
                    Changed();
            }

            public ScheduleSettings ReadSettings()
            {
                return new ScheduleSettings(SelectedDays(), EndMinutes, advance.Checked, LeadMinutes,
                    overdue.Checked, OverdueDelay, (MascotCharacter)character.SelectedIndex);
            }
        }
    }
}
