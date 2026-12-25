using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Night2155 {
 public static class Program {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  public static void Run(bool sound, int previewMode, string version, string root,
                         bool launchAtSignIn, Action<bool> configureStartup, MascotCharacter? previewCharacter = null) {
   if (previewMode != 0 && previewMode != 2155 && previewMode != 2200 && previewMode != 3) throw new ArgumentOutOfRangeException("previewMode");
   if (previewMode != 0) { RunContext(sound, previewMode, version, root, false, configureStartup, previewCharacter); return; }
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
                           bool launchAtSignIn, Action<bool> configureStartup, MascotCharacter? previewCharacter = null) {
   try { SetProcessDPIAware(); } catch { }
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   using (NightContext context = new NightContext(sound, previewMode, version, root,
                                                  launchAtSignIn, configureStartup, previewCharacter)) {
    Application.Run(context);
    return context.RestartScript;
   }
  }
 }
 public sealed class BroadcastSchedule {
  static readonly BroadcastKind[] stages = { BroadcastKind.Overdue, BroadcastKind.End, BroadcastKind.Advance };
  readonly DateTime[] lastShown = new DateTime[4];

  public BroadcastKind TakeDue(DateTime now, ScheduleSettings settings, out DateTime day) {
   foreach (BroadcastKind stage in stages) {
    if (!settings.TryGetLiveDay(now, stage, out day)) continue;
    DateTime when = settings.ScheduledAt(day, stage);
    if (lastShown[(int)stage] == when) return BroadcastKind.None;
    lastShown[(int)stage] = when;
    return stage;
   }
   day = now.Date;
   return BroadcastKind.None;
  }
 }

 internal static class WindowsActivity {
  private const uint DesktopReadObjects = 0x0001;
  private const int DesktopName = 2;
  private const uint IdleMilliseconds = 10 * 60 * 1000;

  [StructLayout(LayoutKind.Sequential)]
  private struct LastInput {
   public uint Size;
   public uint Tick;
  }

  [DllImport("user32.dll")]
  private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
  [DllImport("user32.dll")]
  private static extern bool CloseDesktop(IntPtr desktop);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  private static extern bool GetUserObjectInformation(IntPtr desktop, int index, StringBuilder name, uint size, out uint needed);
  [DllImport("user32.dll")]
  private static extern bool GetLastInputInfo(ref LastInput input);

  internal static bool MayShow(bool waitWhenIdle) {
   IntPtr desktop = OpenInputDesktop(0, false, DesktopReadObjects);
   if (desktop == IntPtr.Zero) return false;
   try {
    var name = new StringBuilder(128);
    uint needed;
    if (!GetUserObjectInformation(desktop, DesktopName, name, (uint)(name.Capacity * sizeof(char)), out needed) ||
        !String.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase))
     return false;
   } finally { CloseDesktop(desktop); }

   if (!waitWhenIdle) return true;
   var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
   return !GetLastInputInfo(ref input) ||
    unchecked((uint)Environment.TickCount - input.Tick) < IdleMilliseconds;
  }
 }
 public sealed class NightContext : ApplicationContext {
  readonly NotifyIcon tray;
  readonly Icon trayIcon;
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
  bool editingSettings, settingsLoadFailed, launchAtSignIn, startupRegistrationFailed, waitWhenIdle;
  public string RestartScript { get; private set; }
  public NightContext(bool enableSound, int previewMode, string version, string root,
                      bool launchAtSignIn, Action<bool> configureStartup, MascotCharacter? previewCharacter = null) {
   sound = enableSound;
   this.version = version;
   this.root = root;
   this.launchAtSignIn = launchAtSignIn;
   this.configureStartup = configureStartup;
   try { settings = ScheduleStore.Load(ScheduleStore.UserPath, out waitWhenIdle); }
   catch (IOException) { settingsLoadFailed = true; }
   catch (UnauthorizedAccessException) { settingsLoadFailed = true; }
   catch (FormatException) { settingsLoadFailed = true; }
   catch (ArgumentException) { settingsLoadFailed = true; }
   previewOnly = previewMode != 0;
   if (previewOnly) {
    // Start after the message loop is running, with no resident timer or tray icon.
    timer = new System.Windows.Forms.Timer { Interval = 50 };
    timer.Tick += delegate { timer.Stop(); ShowPreview(0, previewMode == 3 ? BroadcastKind.Overdue :
      (previewMode == 2200 ? BroadcastKind.End : BroadcastKind.Advance), previewCharacter); };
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
   menu.Items.Add(PreviewByCharacterMenu());
   menu.Items.Add(new ToolStripSeparator());
   updateItem = new ToolStripMenuItem("更新を確認");
   updateItem.Click += delegate {
    if (downloadedVersion != null) Notify("保存済みの更新は、次回の起動時に反映します。");
    else if (offeredVersion == null) BeginUpdate(null, true);
    else ConfirmUpdate();
   };
   menu.Items.Add(updateItem);
   menu.Items.Add("常駐を終了", null, delegate { ExitThread(); });
   trayIcon = MascotArt.LoadIcon(root);
   tray = new NotifyIcon { Icon = trayIcon, Text = "おやすみ放送局 v" + version, ContextMenuStrip = menu, Visible = true };
   tray.DoubleClick += delegate { ShowPreview(0, BroadcastKind.Advance); };
   tray.BalloonTipClicked += delegate { ConfirmUpdate(); };
   timer = new System.Windows.Forms.Timer { Interval = 1000 };
   timer.Tick += delegate { CheckTime(); CheckUpdateTask(); };
   timer.Start();
  }
  void CheckTime() {
   DateTime now = DateTime.Now;
   if (activeBroadcast != null && now >= activeBroadcast.ExpiresAt) CloseWindows();
   if (editingSettings || !WindowsActivity.MayShow(waitWhenIdle)) return;
   queue.Collect(now, settings);
   PendingBroadcast next = windows.Count == 0 ? queue.TakeNext() : queue.TakeEscalation(activeBroadcast);
   if (next != null) {
    ShowBroadcast(next.Slot, next.Kind, false, settings[next.Slot], next.EndAt, next.ExpiresAt);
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
  ToolStripMenuItem PreviewByCharacterMenu() {
   var menu = new ToolStripMenuItem("キャラクターで試写");
   foreach (MascotCharacter character in Enum.GetValues(typeof(MascotCharacter))) {
    var selected = character;
    var child = new ToolStripMenuItem(MascotArt.Name(character));
    child.DropDownItems.Add("予告", null, delegate { ShowPreview(0, BroadcastKind.Advance, selected); });
    child.DropDownItems.Add("終了", null, delegate { ShowPreview(0, BroadcastKind.End, selected); });
    child.DropDownItems.Add("警告", null, delegate { ShowPreview(0, BroadcastKind.Overdue, selected); });
    menu.DropDownItems.Add(child);
   }
   return menu;
  }
  void ShowPreview(int slot, BroadcastKind kind, MascotCharacter? previewCharacter = null) {
   ScheduleSettings setting = settings[slot];
   DateTime now = DateTime.Now;
   ShowBroadcast(slot, kind, true, setting, now.AddMinutes(setting.LeadMinutes),
                 now.AddMinutes(ScheduleSettings.NoticeValidityMinutes), previewCharacter);
  }
  void EditSettings() {
   if (editingSettings) return;
   editingSettings = true;
   try {
    using (var dialog = new ScheduleDialog(settings, ScheduleStore.UserPath, settingsLoadFailed, launchAtSignIn,
                                            startupRegistrationFailed, configureStartup, trayIcon, waitWhenIdle)) {
     if (dialog.ShowDialog() == DialogResult.OK) {
      settings = dialog.SavedSettings;
      waitWhenIdle = dialog.WaitWhenIdle;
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
    bool inBroadcastPeriod = Array.Exists(settings, setting => setting.HasLiveNotice(now));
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
  void ShowBroadcast(int slot, BroadcastKind kind, bool preview, ScheduleSettings setting, DateTime endAt, DateTime expiresAt,
                     MascotCharacter? previewCharacter = null) {
   CloseWindows();
   var playback = new Stopwatch();
   foreach (Screen screen in Screen.AllScreens) {
    Broadcast w = new Broadcast(screen, slot, kind, preview, setting, endAt, expiresAt, Dismiss, playback, previewCharacter);
    windows.Add(w); w.Show();
   }
   playback.Start();
   foreach (Broadcast w in windows) { if (w.IsPrimary) { w.Activate(); w.FocusButton(); break; } }
   if (sound) { try { if (kind == BroadcastKind.End) System.Media.SystemSounds.Asterisk.Play(); else System.Media.SystemSounds.Exclamation.Play(); } catch { } }
  }
  protected override void ExitThreadCore() {
   timer.Stop();
   CloseWindows();
   if (tray != null) { tray.Visible = false; tray.Dispose(); }
   if (trayIcon != null) trayIcon.Dispose();
   timer.Dispose();
   base.ExitThreadCore();
  }
 }
 public sealed class Broadcast : Form {
  readonly bool end, overdue, preview;
  readonly Action dismiss;
  readonly Button button;
  Font buttonFont;
  readonly System.Windows.Forms.Timer animation;
  readonly Stopwatch playback;
  readonly BroadcastAnimation storyboard;
  readonly int clockMinutes;
  StoryFrame paintedFrame;
  int paintedMinutes;
  readonly DateTime endAt;
  readonly string broadcastTime;
  readonly string broadcastLabel;
  readonly MascotCharacter character;
  readonly BroadcastKind kind;
  readonly Color accent;
  readonly Color background, foreground, secondary;
  public bool IsPrimary { get; private set; }
  public Broadcast(Screen screen, int slot, BroadcastKind kind, bool isPreview, ScheduleSettings settings, DateTime endAt, DateTime expiresAt, Action dismissAll,
                   Stopwatch sharedPlayback = null, MascotCharacter? previewCharacter = null) {
   this.kind = kind;
   character = previewCharacter ?? settings.Character;
   playback = sharedPlayback ?? Stopwatch.StartNew();
   storyboard = BroadcastAnimation.For(kind);
   clockMinutes = settings.EndMinutes;
   end = kind == BroadcastKind.End;
   overdue = kind == BroadcastKind.Overdue;
   preview = isPreview; dismiss = dismissAll; IsPrimary = screen.Primary;
   this.endAt = endAt;
   broadcastTime = settings.FormatTime(kind);
   broadcastLabel = "{放送|ほうそう} " + (slot + 1) + (overdue ? "　/　{警告|けいこく}" :
    (end ? "　/　{終了|しゅうりょう}" : "　/　{予告|よこく}"));
   background = overdue ? C("#FFE4A0") : (end ? MascotArt.Ink : MascotArt.Cream);
   foreground = C(overdue ? "#722722" : (end ? "#FFF7E8" : "#1E304D"));
   secondary = C(overdue ? "#78382D" : (end ? "#C0D2EA" : "#426487"));
   accent = C(overdue ? "#9E3935" : (end ? "#35557B" : "#355B86"));
   Text = overdue ? "Overdue" : (end ? "2200" : "2155");
   FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
   AutoScaleMode = AutoScaleMode.None; Bounds = screen.Bounds; TopMost = true; ShowInTaskbar = false;
   BackColor = background; DoubleBuffered = true; KeyPreview = true;
   button = new Button(); button.Text = overdue ? "はーい、セーブする" : (end ? "おやすみなさい" : "はーい！");
   button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0;
   button.BackColor = accent;
   button.ForeColor = Color.White;
   button.FlatAppearance.MouseOverBackColor = C(overdue ? "#8A302C" : "#2B496B");
   button.Cursor = Cursors.Hand; button.Click += delegate { dismiss(); }; Controls.Add(button);
   KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.Handled = true; dismiss(); } };
   FormClosed += delegate { if (animation != null) animation.Dispose(); dismiss(); };
   Disposed += delegate { if (buttonFont != null) buttonFont.Dispose(); };
   Resize += delegate { LayoutButton(); };
   animation = new System.Windows.Forms.Timer { Interval = 50 };
   animation.Tick += delegate {
    DateTime now = DateTime.Now;
    if (now >= expiresAt || (kind == BroadcastKind.Advance && playback.ElapsedMilliseconds >= 20000)) {
     dismiss();
     return;
    }
    if (!ReferenceEquals(paintedFrame, storyboard.FrameAt(playback.ElapsedMilliseconds)) ||
        (kind == BroadcastKind.Advance && paintedMinutes != RemainingMinutes(now)))
     Invalidate();
   };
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
  static void Fill(Graphics g, Color color, float x, float y, float width, float height) {
   using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x, y, width, height);
  }
  static void Pill(Graphics g, Color color, float x, float y, float width, float height) {
   using (var brush = new SolidBrush(color)) g.FillRectangle(brush, x+height/2, y, width-height, height);
   Fill(g,color,x,y,height,height);
   Fill(g,color,x+width-height,y,height,height);
  }
  static void CenterText(Graphics g, string text, Color color, float px, float y, bool bold,
                         string family, float x = 0, float width = 960) {
   using (var font = new Font(family, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
   using (var brush = new SolidBrush(color))
   using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
    g.DrawString(text, font, brush, new RectangleF(x, y - px, width, px*2), format);
  }
  static void Cloud(Graphics g, float x, float y, float size, Color color) {
   Fill(g,color,x,y+15*size,67*size,30*size);
   Fill(g,color,x+13*size,y+2*size,31*size,35*size);
   Fill(g,color,x+34*size,y,33*size,39*size);
   Fill(g,color,x+47*size,y+15*size,29*size,28*size);
  }
  void DrawBackdrop(Graphics g) {
   if (end) {
    Color gold = C("#F9CF78");
    Fill(g,gold,807,45,59,59);
    Fill(g,background,827,34,57,59);
    Point[] stars = { new Point(62,112), new Point(159,181), new Point(758,155),
                      new Point(218,104), new Point(884,194), new Point(69,306), new Point(837,294) };
    using (var pen = new Pen(gold, 2)) {
     foreach (Point star in stars) {
      g.DrawLine(pen,star.X-4,star.Y,star.X+4,star.Y);
      g.DrawLine(pen,star.X,star.Y-4,star.X,star.Y+4);
     }
    }
   } else if (overdue) {
    using (var brush = new SolidBrush(accent)) {
     g.FillRectangle(brush,0,0,960,8);
     g.FillRectangle(brush,0,532,960,8);
    }
    Fill(g,C("#F8CC73"),76,158,145,145);
    Fill(g,C("#F8CC73"),753,153,145,145);
    Fill(g,accent,805,64,35,35);
    CenterText(g,"!",Color.White,22,82,true,"Segoe UI",805,35);
   } else {
    Cloud(g,76,109,1.52f,C("#DDE9F4"));
    Cloud(g,760,150,1.34f,C("#D3E3F3"));
    Cloud(g,134,264,0.88f,C("#E8EFF6"));
    Fill(g,C("#F2CB7B"),815,55,35,35);
   }
  }
  int RemainingMinutes(DateTime now) {
   return Math.Max(1, (int)Math.Ceiling((endAt - now).TotalMinutes));
  }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e);
   Graphics g = e.Graphics;
   g.SmoothingMode = SmoothingMode.AntiAlias;
   g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   float scale = ScaleFactor;
   g.TranslateTransform((ClientSize.Width-960*scale)/2,(ClientSize.Height-540*scale)/2);
   g.ScaleTransform(scale,scale);

   DrawBackdrop(g);
   Pill(g,accent,393,24,174,32);
   FuriganaText.DrawCentered(g,broadcastLabel,Color.White,16,44,true,393,174);
   CenterText(g,broadcastTime,foreground,65,100,true,"Segoe UI");
   StoryFrame frame = storyboard.FrameAt(playback.ElapsedMilliseconds);
   BroadcastSceneArt.Draw(g, new RectangleF(220,130,520,208), character, kind, frame, clockMinutes);
   paintedFrame = frame;
   int minutes = RemainingMinutes(DateTime.Now);
   paintedMinutes = minutes;
   string message = overdue ? "おしまいの{時間|じかん}、すぎてるよ！" :
    (end ? "{今日|きょう}はもうおしまい。" : "{終了|しゅうりょう}まであと " + FuriganaText.FormatMinutes(minutes));
   string detail = overdue ? "まだやってるの？ セーブして、そろそろおしまいにしよう。" :
    (end ? "また{明日|あした}。おやすみなさい。" : "セーブして、{終|お}わる{準備|じゅんび}をしよう。");
   FuriganaText.DrawCentered(g,message,foreground,35,382,true);
   FuriganaText.DrawCentered(g,detail,secondary,19,438,false);
   FuriganaText.DrawCentered(g,preview ? "{試写|ししゃ}モード  /  Esc で{閉|と}じる" :
    (end||overdue ? "{時間|じかん}が{来|く}ると{自動|じどう}で{閉|と}じます  /  Esc でも{閉|と}じられます" :
     "20{秒|びょう}で{閉|と}じます  /  Esc でも{閉|と}じられます"), secondary,12,523,false);
  }
 }
}
