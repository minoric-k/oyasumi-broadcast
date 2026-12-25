using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Night2155 {
 public static class Program {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  public static void Run(bool sound, int previewMode, string version, string root,
                         bool launchAtSignIn, Action<bool> configureStartup) {
   if (previewMode != 0 && previewMode != 2155 && previewMode != 2200 && previewMode != 3) throw new ArgumentOutOfRangeException("previewMode");
   if (previewMode != 0) { RunContext(sound, previewMode, version, root, false, configureStartup); return; }
   bool created;
   string restartScript;
   using (Mutex mutex = new Mutex(true, "Local\\Night2155-v1", out created)) {
    if (!created) { MessageBox.Show("おやすみ放送局 はすでに起動しています。通知領域のアイコンから操作できます。", "おやすみ放送局"); return; }
    restartScript = RunContext(sound, 0, version, root, launchAtSignIn, configureStartup);
   }
   if (restartScript != null) {
    try {
     using (Process next = Process.Start(PowerShell(restartScript, "-SkipUpdate" + (sound ? "" : " -Silent")))) { }
    } catch {
     MessageBox.Show("更新は保存されました。Start.cmd から再起動してください。", "おやすみ放送局");
    }
   }
  }
  internal static ProcessStartInfo PowerShell(string script, string arguments) {
   return new ProcessStartInfo {
    FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
    Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" " + arguments,
    UseShellExecute = false,
    CreateNoWindow = true
   };
  }
  static string RunContext(bool sound, int previewMode, string version, string root,
                           bool launchAtSignIn, Action<bool> configureStartup) {
   try { SetProcessDPIAware(); } catch { }
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   using (NightContext context = new NightContext(sound, previewMode, version, root,
                                                  launchAtSignIn, configureStartup)) {
    Application.Run(context);
    return context.RestartScript;
   }
  }
 }
 public sealed class BroadcastSchedule {
  DateTime lastWarning = DateTime.MinValue, lastEnd = DateTime.MinValue, lastOverdue = DateTime.MinValue;

  public BroadcastKind TakeDue(DateTime now, ScheduleSettings settings, out DateTime day) {
   day = settings.BroadcastDay(now);
   DateTime overdueDay;
   if (settings.OverdueEnabled && FindOverdueDay(now, settings, out overdueDay) &&
       lastOverdue != settings.OverdueAt(overdueDay)) {
    lastOverdue = settings.OverdueAt(overdueDay);
    if (overdueDay == day) {
     lastWarning = day.AddMinutes(settings.WarningMinutes);
     lastEnd = settings.EndAt(day);
    }
    day = overdueDay;
    return BroadcastKind.Overdue;
   }

   DateTime warningAt = day.AddMinutes(settings.WarningMinutes);
   DateTime endAt = settings.EndAt(day);
   if (!settings.RunsOn(day.DayOfWeek) || now < warningAt) return BroadcastKind.None;
   if (now >= endAt) {
    if (lastEnd == endAt) return BroadcastKind.None;
    lastEnd = endAt;
    lastWarning = warningAt;
    return BroadcastKind.End;
   }
   if (lastWarning == warningAt) return BroadcastKind.None;
   lastWarning = warningAt;
   return BroadcastKind.Advance;
  }

  static bool FindOverdueDay(DateTime now, ScheduleSettings settings, out DateTime day) {
   // An overnight end plus the delay may fall two dates after the selected weekday.
   day = now.Date;
   for (int daysBack = 0; daysBack <= 2; daysBack++) {
    if (settings.RunsOn(day.DayOfWeek) && now >= settings.OverdueAt(day) &&
        now < settings.AvailableUntil(day, BroadcastKind.Overdue))
     return true;
    if (day == DateTime.MinValue || daysBack == 2) break;
    day = day.AddDays(-1);
   }
   return false;
  }
 }
 public sealed class NightContext : ApplicationContext {
  readonly NotifyIcon tray;
  readonly System.Windows.Forms.Timer timer;
  readonly bool sound, previewOnly;
  readonly string version, root;
  readonly ToolStripMenuItem updateItem;
  readonly System.Collections.Generic.List<Broadcast> windows = new System.Collections.Generic.List<Broadcast>();
  readonly BroadcastQueue queue = new BroadcastQueue();
  readonly Action<bool> configureStartup;
  ScheduleSettings[] settings = ScheduleSettings.Defaults();
  PendingBroadcast activeBroadcast;
  Task<string> updateTask;
  DateTime nextUpdateCheck = DateTime.UtcNow.AddSeconds(5);
  string offeredVersion, downloadedVersion;
  bool installingUpdate, manualCheck;
  bool closing = false;
  bool editingSettings, settingsLoadFailed, launchAtSignIn, startupRegistrationFailed;
  public string RestartScript { get; private set; }
  public NightContext(bool enableSound, int previewMode, string version, string root,
                      bool launchAtSignIn, Action<bool> configureStartup) {
   sound = enableSound;
   this.version = version;
   this.root = root;
   this.launchAtSignIn = launchAtSignIn;
   this.configureStartup = configureStartup;
   try { settings = ScheduleStore.Load(ScheduleStore.UserPath); }
   catch (IOException) { settingsLoadFailed = true; }
   catch (UnauthorizedAccessException) { settingsLoadFailed = true; }
   catch (FormatException) { settingsLoadFailed = true; }
   catch (ArgumentException) { settingsLoadFailed = true; }
   previewOnly = previewMode != 0;
   if (previewOnly) {
    // Start after the message loop is running, with no resident timer or tray icon.
    timer = new System.Windows.Forms.Timer { Interval = 50 };
    timer.Tick += delegate { timer.Stop(); ShowPreview(0, previewMode == 3 ? BroadcastKind.Overdue :
      (previewMode == 2200 ? BroadcastKind.End : BroadcastKind.Advance)); };
    timer.Start();
    return;
   }
   if (launchAtSignIn) {
    try { configureStartup(true); }
    catch (Exception) { startupRegistrationFailed = true; }
   }
   ContextMenuStrip menu = new ContextMenuStrip();
   menu.Items.Add("放送の設定…", null, delegate { EditSettings(); });
   menu.Items.Add(PreviewMenu("予告を試写", BroadcastKind.Advance));
   menu.Items.Add(PreviewMenu("終了通知を試写", BroadcastKind.End));
   menu.Items.Add(PreviewMenu("警告を試写", BroadcastKind.Overdue));
   menu.Items.Add(new ToolStripSeparator());
   updateItem = new ToolStripMenuItem("更新を確認");
   updateItem.Click += delegate {
    if (downloadedVersion != null) Notify("保存済みの更新は、次回の起動時に反映します。");
    else if (offeredVersion == null) BeginUpdate(null, true);
    else ConfirmUpdate();
   };
   menu.Items.Add(updateItem);
   menu.Items.Add("常駐を終了", null, delegate { ExitThread(); });
   tray = new NotifyIcon { Icon = SystemIcons.Information, Text = "おやすみ放送局 v" + version, ContextMenuStrip = menu, Visible = true };
   tray.DoubleClick += delegate { ShowPreview(0, BroadcastKind.Advance); };
   tray.BalloonTipClicked += delegate { ConfirmUpdate(); };
   timer = new System.Windows.Forms.Timer { Interval = 1000 };
   timer.Tick += delegate { CheckTime(); CheckUpdateTask(); };
   timer.Start();
  }
  void CheckTime() {
   if (editingSettings) return;
   queue.Collect(DateTime.Now, settings);
   PendingBroadcast next = windows.Count == 0 ? queue.TakeNext() : queue.TakeEscalation(activeBroadcast);
   if (next != null) {
    ShowBroadcast(next.Slot, next.Kind, false, next.Settings, next.EndAt);
    activeBroadcast = next;
   }
  }
  ToolStripMenuItem PreviewMenu(string label, BroadcastKind kind) {
   var menu = new ToolStripMenuItem(label);
   for (int slot = 0; slot < settings.Length; slot++) {
    int selected = slot;
    menu.DropDownItems.Add("放送 " + (slot + 1), null, delegate { ShowPreview(selected, kind); });
   }
   return menu;
  }
  void ShowPreview(int slot, BroadcastKind kind) {
   ScheduleSettings setting = settings[slot];
   ShowBroadcast(slot, kind, true, setting, DateTime.Now.AddMinutes(setting.LeadMinutes));
  }
  void EditSettings() {
   if (editingSettings) return;
   editingSettings = true;
   try {
    using (var dialog = new ScheduleDialog(settings, ScheduleStore.UserPath, settingsLoadFailed, launchAtSignIn,
                                            startupRegistrationFailed, configureStartup)) {
     if (dialog.ShowDialog() == DialogResult.OK) {
      settings = dialog.SavedSettings;
      launchAtSignIn = dialog.LaunchAtSignIn;
      startupRegistrationFailed = dialog.StartupRegistrationFailed;
      settingsLoadFailed = false;
     }
    }
   } finally { editingSettings = false; }
  }
  static bool ValidVersion(string value) {
   return value != null && Regex.IsMatch(value, @"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}(-preview\.[1-9][0-9]{0,4})?\z");
  }
  string RunUpdater(string requestedVersion) {
   if (!ValidVersion(version) || (requestedVersion != null && !ValidVersion(requestedVersion))) return null;
   string operation = requestedVersion == null ? "Check" : "Install -TargetVersion " + requestedVersion;
   ProcessStartInfo start = Program.PowerShell(Path.Combine(root, "Updater.ps1"),
                                               "-Action " + operation + " -CurrentVersion " + version);
   start.RedirectStandardOutput = true;
   try {
    using (Process child = Process.Start(start)) {
     if (child == null) return null;
     Task<string> output = child.StandardOutput.ReadToEndAsync();
     if (!child.WaitForExit(40000)) { child.Kill(); return null; }
     return child.ExitCode == 0 ? output.GetAwaiter().GetResult().Trim() : null;
    }
   } catch (System.ComponentModel.Win32Exception) { return null; }
     catch (InvalidOperationException) { return null; }
     catch (IOException) { return null; }
  }
  void BeginUpdate(string requestedVersion, bool manual) {
   if (updateTask != null) return;
   installingUpdate = requestedVersion != null;
   manualCheck = manual;
   updateItem.Enabled = false;
   updateItem.Text = installingUpdate ? "更新をダウンロード中…" : "更新を確認中…";
   updateTask = Task.Run(() => RunUpdater(requestedVersion));
  }
  void ConfirmUpdate() {
   if (offeredVersion == null || updateTask != null || editingSettings) return;
   if (windows.Count > 0) {
    Notify("放送を閉じてから、通知領域の「更新する」を選んでください。");
    return;
   }
   if (MessageBox.Show("v" + offeredVersion + " に更新しますか？", "おやすみ放送局の更新",
                       MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
    BeginUpdate(offeredVersion, true);
  }
  void CheckUpdateTask() {
   if (editingSettings) return;
   if (updateTask == null) {
    if (downloadedVersion == null && DateTime.UtcNow >= nextUpdateCheck && windows.Count == 0) BeginUpdate(null, false);
    return;
   }
   if (!updateTask.IsCompleted) return;
   string result = updateTask.Status == TaskStatus.RanToCompletion ? updateTask.Result : null;
   updateTask = null;
   nextUpdateCheck = DateTime.UtcNow.AddMinutes(30);
   updateItem.Enabled = true;
   updateItem.Text = offeredVersion == null ? "更新を確認" : "v" + offeredVersion + " に更新する";
   if (installingUpdate) {
    if (!ValidVersion(result) || result != offeredVersion) {
     Notify("更新を取得できませんでした。時間をおいて再試行してください。");
     return;
    }
    string nextScript = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "OyasumiBroadcast", "versions", result, "2155.ps1");
    DateTime now = DateTime.Now;
    bool inBroadcastPeriod = Array.Exists(settings, setting => {
     DateTime day = setting.BroadcastDay(now);
     return setting.RunsOn(day.DayOfWeek) && now >= day.AddMinutes(setting.WarningMinutes);
    });
    if (windows.Count == 0 && !inBroadcastPeriod && File.Exists(nextScript)) {
     RestartScript = nextScript;
     ExitThread();
    } else {
     downloadedVersion = result;
     offeredVersion = null;
     updateItem.Text = "更新は次回起動時に反映";
     Notify("更新を保存しました。次回の起動時に反映します。");
    }
    return;
   }
   if (ValidVersion(result) && result != offeredVersion) {
    offeredVersion = result;
    updateItem.Text = "v" + result + " に更新する";
    Notify("v" + result + " を利用できます。この通知をクリックして更新できます。");
   } else if (manualCheck) {
    Notify(result == null ? "更新を確認できませんでした。" : "現在のバージョンが最新です。");
   }
  }
  void Notify(string message) {
   tray.ShowBalloonTip(6000, "おやすみ放送局", message, ToolTipIcon.Info);
  }
  void Dismiss() {
   if (closing) return;
   CloseWindows();
   if (previewOnly) ExitThread();
  }
  void CloseWindows() {
   if (closing) return;
   closing = true;
   try {
    foreach (Broadcast w in windows.ToArray()) { if (!w.IsDisposed) w.Close(); }
    windows.Clear();
    activeBroadcast = null;
   } finally { closing = false; }
  }
  void ShowBroadcast(int slot, BroadcastKind kind, bool preview, ScheduleSettings setting, DateTime endAt) {
   CloseWindows();
   foreach (Screen screen in Screen.AllScreens) {
    Broadcast w = new Broadcast(screen, slot, kind, preview, setting, endAt, Dismiss);
    windows.Add(w); w.Show();
   }
   foreach (Broadcast w in windows) { if (w.IsPrimary) { w.Activate(); w.FocusButton(); break; } }
   if (sound) { try { if (kind == BroadcastKind.End) System.Media.SystemSounds.Asterisk.Play(); else System.Media.SystemSounds.Exclamation.Play(); } catch { } }
  }
  protected override void ExitThreadCore() {
   timer.Stop(); CloseWindows(); if (tray != null) { tray.Visible = false; tray.Dispose(); } timer.Dispose(); base.ExitThreadCore();
  }
 }
 public sealed class Broadcast : Form {
  readonly bool end, overdue, preview;
  readonly Action dismiss;
  readonly Button button;
  Font buttonFont;
  readonly System.Windows.Forms.Timer animation;
  readonly DateTime opened = DateTime.Now;
  readonly DateTime endAt;
  readonly string broadcastTime;
  readonly string broadcastLabel;
  readonly Color background, foreground, secondary;
  public bool IsPrimary { get; private set; }
  public Broadcast(Screen screen, int slot, BroadcastKind kind, bool isPreview, ScheduleSettings settings, DateTime endAt, Action dismissAll) {
   end = kind == BroadcastKind.End;
   overdue = kind == BroadcastKind.Overdue;
   preview = isPreview; dismiss = dismissAll; IsPrimary = screen.Primary;
   this.endAt = endAt;
   int minutes = overdue ? (settings.EndMinutes + settings.OverdueDelay) % 1440 :
    (end ? settings.EndMinutes : settings.WarningMinutes);
   broadcastTime = ScheduleSettings.FormatTime(minutes);
   broadcastLabel = "放送 " + (slot + 1) + (overdue ? "  /  警告" :
    (end ? "  /  終了放送" : "  /  予告放送"));
   background = C(overdue ? "#FFDD77" : (end ? "#172440" : "#F7E9CF"));
   foreground = C(overdue ? "#722722" : (end ? "#F7EAC9" : "#594634"));
   secondary = C(overdue ? "#843628" : (end ? "#B6C5E0" : "#89735E"));
   Text = overdue ? "Overdue" : (end ? "2200" : "2155");
   FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
   AutoScaleMode = AutoScaleMode.None; Bounds = screen.Bounds; TopMost = true; ShowInTaskbar = false;
   BackColor = background; DoubleBuffered = true; KeyPreview = true;
   button = new Button(); button.Text = overdue ? "はーい、セーブする" : (end ? "おやすみなさい" : "はーい！");
   button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0;
   button.BackColor = C(overdue ? "#A73430" : (end ? "#435574" : "#D8BD92"));
   button.ForeColor = overdue ? Color.White : foreground;
   button.Cursor = Cursors.Hand; button.Click += delegate { dismiss(); }; Controls.Add(button);
   KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.Handled = true; dismiss(); } };
   FormClosed += delegate { if (animation != null) animation.Dispose(); dismiss(); };
   Disposed += delegate { if (buttonFont != null) buttonFont.Dispose(); };
   Resize += delegate { LayoutButton(); };
   animation = new System.Windows.Forms.Timer { Interval = 80 };
   animation.Tick += delegate { if (!end && !overdue && (DateTime.Now - opened).TotalSeconds >= 20) { dismiss(); return; } Invalidate(); };
   LayoutButton(); animation.Start();
  }
  public void FocusButton() { button.Focus(); }
  float ScaleFactor { get { return Math.Max(0.1f, Math.Min(ClientSize.Width / 960f, ClientSize.Height / 540f)); } }
  void LayoutButton() {
   float s = ScaleFactor; float ox = (ClientSize.Width - 960*s)/2, oy = (ClientSize.Height - 540*s)/2;
   int width = overdue ? 240 : 190;
   button.SetBounds((int)(ox + (960-width)/2*s), (int)(oy + 460*s), Math.Max(1,(int)(width*s)), Math.Max(1,(int)(45*s)));
   Font old = buttonFont; buttonFont = new Font("Yu Gothic UI", Math.Max(8,18*s), FontStyle.Bold, GraphicsUnit.Pixel);
   button.Font = buttonFont; if (old != null) old.Dispose();
  }
  static Color C(string hex) { return ColorTranslator.FromHtml(hex); }
  static void Fill(Graphics g, string hex, float x,float y,float w,float h) { using(SolidBrush b = new SolidBrush(C(hex))) g.FillEllipse(b,x,y,w,h); }
  static void Shape(Graphics g, string hex, params PointF[] p) { using(SolidBrush b = new SolidBrush(C(hex))) g.FillPolygon(b,p); }
  static void Line(Graphics g, string hex, float weight, params PointF[] p) { using(Pen pen = new Pen(C(hex),weight)) { pen.StartCap=LineCap.Round; pen.EndCap=LineCap.Round; pen.LineJoin=LineJoin.Round; g.DrawLines(pen,p); } }
  static PointF P(float x,float y) { return new PointF(x,y); }
  static void CenterText(Graphics g, string text, Color color, float px, float y, bool bold, string family) {
   using(Font f = new Font(family,px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
   using(SolidBrush b = new SolidBrush(color))
   using(StringFormat fmt = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
    g.DrawString(text,f,b,new RectangleF(0,y-Math.Max(38,px*0.8f),960,Math.Max(76,px*1.6f)),fmt);
  }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e); Graphics g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   float s=ScaleFactor; g.TranslateTransform((ClientSize.Width-960*s)/2,(ClientSize.Height-540*s)/2); g.ScaleTransform(s,s);
   double elapsed=(DateTime.Now-opened).TotalSeconds;
   if(overdue) {
    using (SolidBrush stripe = new SolidBrush(C("#A73430"))) {
     g.FillRectangle(stripe,0,0,960,10); g.FillRectangle(stripe,0,530,960,10);
    }
    Fill(g,"#FFBE58",356,145,248,210);
    Fill(g,"#FFE7A0",375,157,210,184);
    Fill(g,"#A73430",807,37,57,57);
    Line(g,"#FFF5DD",4,P(835,51),P(835,68)); Fill(g,"#FFF5DD",832,75,6,6);
   } else if(end) {
    float[,] stars={{60,65},{175,210},{826,108},{743,285},{284,125},{890,310},{100,365},{668,62},{775,396},{234,365}};
    for(int i=0;i<stars.GetLength(0);i++) { float x=stars[i,0],y=stars[i,1]; float r=3+(float)(1.3*Math.Sin(elapsed*2+i)); Fill(g,"#F6E4AF",x-r,y-r,2*r,2*r); }
    Fill(g,"#F5D68B",808,33,69,69); Fill(g,"#172440",832,22,65,65);
   } else { Fill(g,"#EACB93",360,142,240,210); Fill(g,"#F3DCB3",381,157,198,182); }
   CenterText(g,broadcastTime,foreground,76,72,true,"Segoe UI");
   CenterText(g,broadcastLabel,secondary,17,125,false,"Yu Gothic UI");
   float bob=end?0:(float)((overdue?2:4)*Math.Sin(elapsed*(overdue?4:2)));
   GraphicsState state=g.Save(); g.TranslateTransform(0,bob);
   Fill(g,overdue?"#E59B4A":(end?"#435574":"#D8BD92"),385,306,190,25);
   // Original sleepy-cat character, drawn in vector shapes.
   Shape(g,"#BA8865",P(398,230),P(389,162),P(449,197));
   Shape(g,"#BA8865",P(562,230),P(571,162),P(511,197));
   Shape(g,"#E6A9A0",P(406,203),P(402,178),P(430,200));
   Shape(g,"#E6A9A0",P(554,203),P(558,178),P(530,200));
   Fill(g,"#BA8865",393,185,174,139); Fill(g,"#FFF4DF",412,202,136,110);
   Fill(g,overdue?"#EE9A82":"#E8B4A5",426,255,19,9); Fill(g,overdue?"#EE9A82":"#E8B4A5",515,255,19,9);
   if(overdue) {
    Line(g,"#752E29",4,P(440,229),P(459,236));
    Line(g,"#752E29",4,P(501,236),P(520,229));
    Fill(g,"#752E29",448,240,9,12); Fill(g,"#752E29",503,240,9,12);
    Fill(g,"#752E29",475,256,10,7);
    Line(g,"#752E29",3,P(469,275),P(475,270),P(480,273),P(485,270),P(491,275));
    // Small expressive marks echo the warning colors without flashing.
    Line(g,"#B94832",4,P(565,178),P(576,170));
    Line(g,"#B94832",4,P(568,191),P(584,189));
   } else {
    bool blink=end||(elapsed%4.3>4.05);
    if(blink) { Line(g,"#533F32",4,P(437,242),P(449,249),P(461,242)); Line(g,"#533F32",4,P(499,242),P(511,249),P(523,242)); }
    else { Fill(g,"#533F32",444,234,10,13); Fill(g,"#533F32",506,234,10,13); }
    Fill(g,"#533F32",475,256,10,7); Line(g,"#533F32",3,P(470,267),P(480,272),P(490,267));
   }
   if(end) CenterText(g,"z z z",C("#B6C5E0"),23,174,true,"Segoe UI");
   g.Restore(state);
   int minutes = Math.Max(1, (int)Math.Ceiling((endAt - DateTime.Now).TotalMinutes));
   string remaining = minutes < 60 ? minutes + "分" : (minutes / 60) + "時間 " + (minutes % 60) + "分";
   string message = overdue ? "おしまいの時間、すぎてるよ！" :
    (end ? "今日はもうおしまい。" : "終了まであと " + remaining);
   CenterText(g,message,foreground,43,370,true,"Yu Gothic UI");
   string detail = overdue ? "まだやってるの？ セーブして、そろそろおしまいにしよう。" :
    (end ? "また明日。おやすみなさい。" : "セーブして、終わる準備をしよう。");
   CenterText(g,detail,secondary,23,419,false,"Yu Gothic UI");
   CenterText(g,preview?"試写モード  /  Esc で閉じる":(end||overdue?"確認ボタンまたは Esc で閉じる":"20秒で閉じます  /  Esc でも閉じられます"),secondary,12,524,false,"Yu Gothic UI");
  }
 }
}
