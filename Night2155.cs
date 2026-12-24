using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;

namespace Night2155 {
 public static class Program {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  public static void Run(bool sound, int previewMode, string version) {
   if (previewMode != 0 && previewMode != 2155 && previewMode != 2200) throw new ArgumentOutOfRangeException("previewMode");
   if (previewMode != 0) { RunContext(sound, previewMode, version); return; }
   bool created;
   using (Mutex mutex = new Mutex(true, "Local\\Night2155-v1", out created)) {
    if (!created) { MessageBox.Show("おやすみ放送局 はすでに起動しています。通知領域のアイコンから操作できます。", "おやすみ放送局"); return; }
    RunContext(sound, 0, version);
   }
  }
  static void RunContext(bool sound, int previewMode, string version) {
   try { SetProcessDPIAware(); } catch { }
   Application.EnableVisualStyles();
   Application.SetCompatibleTextRenderingDefault(false);
   using (NightContext context = new NightContext(sound, previewMode, version)) Application.Run(context);
  }
 }
 public sealed class BroadcastSchedule {
  DateTime lastWarning = DateTime.MinValue, lastEnd = DateTime.MinValue;
  public int TakeDue(DateTime now) {
   TimeSpan t = now.TimeOfDay;
   if (t >= new TimeSpan(22,0,0)) {
    if (lastEnd == now.Date) return 0;
    lastEnd = lastWarning = now.Date;
    return 2200;
   }
   if (t >= new TimeSpan(21,55,0) && lastWarning != now.Date) {
    lastWarning = now.Date;
    return 2155;
   }
   return 0;
  }
 }
 public sealed class NightContext : ApplicationContext {
  readonly NotifyIcon tray;
  readonly System.Windows.Forms.Timer timer;
  readonly bool sound, previewOnly;
  readonly System.Collections.Generic.List<Broadcast> windows = new System.Collections.Generic.List<Broadcast>();
  readonly BroadcastSchedule schedule = new BroadcastSchedule();
  bool closing = false;
  public NightContext(bool enableSound, int previewMode, string version) {
   sound = enableSound;
   previewOnly = previewMode != 0;
   if (previewOnly) {
    // Start after the message loop is running, with no resident timer or tray icon.
    timer = new System.Windows.Forms.Timer { Interval = 50 };
    timer.Tick += delegate { timer.Stop(); ShowBroadcast(previewMode == 2200, true); };
    timer.Start();
    return;
   }
   ContextMenuStrip menu = new ContextMenuStrip();
   menu.Items.Add("2155 を試写", null, delegate { ShowBroadcast(false, true); });
   menu.Items.Add("2200 を試写", null, delegate { ShowBroadcast(true, true); });
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("常駐を終了", null, delegate { ExitThread(); });
   tray = new NotifyIcon { Icon = SystemIcons.Information, Text = "おやすみ放送局 v" + version, ContextMenuStrip = menu, Visible = true };
   tray.DoubleClick += delegate { ShowBroadcast(false, true); };
   timer = new System.Windows.Forms.Timer { Interval = 1000 };
   timer.Tick += delegate { CheckTime(); };
   timer.Start();
  }
  void CheckTime() {
   int due = schedule.TakeDue(DateTime.Now);
   if (due != 0) ShowBroadcast(due == 2200, false);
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
   } finally { closing = false; }
  }
  void ShowBroadcast(bool end, bool preview) {
   CloseWindows();
   foreach (Screen screen in Screen.AllScreens) {
    Broadcast w = new Broadcast(screen, end, preview, Dismiss);
    windows.Add(w); w.Show();
   }
   foreach (Broadcast w in windows) { if (w.IsPrimary) { w.Activate(); w.FocusButton(); break; } }
   if (sound) { try { if (end) System.Media.SystemSounds.Asterisk.Play(); else System.Media.SystemSounds.Exclamation.Play(); } catch { } }
  }
  protected override void ExitThreadCore() {
   timer.Stop(); CloseWindows(); if (tray != null) { tray.Visible = false; tray.Dispose(); } timer.Dispose(); base.ExitThreadCore();
  }
 }
 public sealed class Broadcast : Form {
  readonly bool end, preview;
  readonly Action dismiss;
  readonly Button button;
  Font buttonFont;
  readonly System.Windows.Forms.Timer animation;
  readonly DateTime opened = DateTime.Now;
  readonly Color background, foreground, secondary;
  public bool IsPrimary { get; private set; }
  public Broadcast(Screen screen, bool isEnd, bool isPreview, Action dismissAll) {
   end = isEnd; preview = isPreview; dismiss = dismissAll; IsPrimary = screen.Primary;
   background = ColorTranslator.FromHtml(end ? "#172440" : "#F7E9CF");
   foreground = ColorTranslator.FromHtml(end ? "#F7EAC9" : "#594634");
   secondary = ColorTranslator.FromHtml(end ? "#B6C5E0" : "#89735E");
   Text = end ? "2200" : "2155"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
   AutoScaleMode = AutoScaleMode.None; Bounds = screen.Bounds; TopMost = true; ShowInTaskbar = false;
   BackColor = background; DoubleBuffered = true; KeyPreview = true;
   button = new Button(); button.Text = end ? "おやすみなさい" : "はーい！";
   button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0;
   button.BackColor = ColorTranslator.FromHtml(end ? "#435574" : "#D8BD92"); button.ForeColor = foreground;
   button.Cursor = Cursors.Hand; button.Click += delegate { dismiss(); }; Controls.Add(button);
   KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.Handled = true; dismiss(); } };
   FormClosed += delegate { if (animation != null) animation.Dispose(); dismiss(); };
   Disposed += delegate { if (buttonFont != null) buttonFont.Dispose(); };
   Resize += delegate { LayoutButton(); };
   animation = new System.Windows.Forms.Timer { Interval = 80 };
   animation.Tick += delegate { if (!end && (DateTime.Now - opened).TotalSeconds >= 20) { dismiss(); return; } Invalidate(); };
   LayoutButton(); animation.Start();
  }
  public void FocusButton() { button.Focus(); }
  float ScaleFactor { get { return Math.Max(0.1f, Math.Min(ClientSize.Width / 960f, ClientSize.Height / 540f)); } }
  void LayoutButton() {
   float s = ScaleFactor; float ox = (ClientSize.Width - 960*s)/2, oy = (ClientSize.Height - 540*s)/2;
   button.SetBounds((int)(ox + 385*s), (int)(oy + 460*s), Math.Max(1,(int)(190*s)), Math.Max(1,(int)(45*s)));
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
   if(end) {
    float[,] stars={{60,65},{175,210},{826,108},{743,285},{284,125},{890,310},{100,365},{668,62},{775,396},{234,365}};
    for(int i=0;i<stars.GetLength(0);i++) { float x=stars[i,0],y=stars[i,1]; float r=3+(float)(1.3*Math.Sin(elapsed*2+i)); Fill(g,"#F6E4AF",x-r,y-r,2*r,2*r); }
    Fill(g,"#F5D68B",808,33,69,69); Fill(g,"#172440",832,22,65,65);
   } else { Fill(g,"#EACB93",360,142,240,210); Fill(g,"#F3DCB3",381,157,198,182); }
   CenterText(g,end?"2 2 0 0":"2 1 5 5",foreground,76,72,true,"Segoe UI");
   CenterText(g,end?"おやすみ放送局  /  終了放送":"おやすみ放送局  /  予告放送",secondary,17,125,false,"Yu Gothic UI");
   float bob=end?0:(float)(4*Math.Sin(elapsed*2));
   GraphicsState state=g.Save(); g.TranslateTransform(0,bob);
   Fill(g,end?"#435574":"#D8BD92",385,306,190,25);
   // Original sleepy-cat character, drawn in vector shapes.
   Shape(g,"#BA8865",P(398,230),P(389,162),P(449,197));
   Shape(g,"#BA8865",P(562,230),P(571,162),P(511,197));
   Shape(g,"#E6A9A0",P(406,203),P(402,178),P(430,200));
   Shape(g,"#E6A9A0",P(554,203),P(558,178),P(530,200));
   Fill(g,"#BA8865",393,185,174,139); Fill(g,"#FFF4DF",412,202,136,110);
   Fill(g,"#E8B4A5",426,255,19,9); Fill(g,"#E8B4A5",515,255,19,9);
   bool blink=end||(elapsed%4.3>4.05);
   if(blink) { Line(g,"#533F32",4,P(437,242),P(449,249),P(461,242)); Line(g,"#533F32",4,P(499,242),P(511,249),P(523,242)); }
   else { Fill(g,"#533F32",444,234,10,13); Fill(g,"#533F32",506,234,10,13); }
   Fill(g,"#533F32",475,256,10,7); Line(g,"#533F32",3,P(470,267),P(480,272),P(490,267));
   if(end) CenterText(g,"z z z",C("#B6C5E0"),23,174,true,"Segoe UI");
   g.Restore(state);
   int minutes = preview?5:Math.Max(1, Math.Min(5,(int)Math.Ceiling((DateTime.Today.AddHours(22)-DateTime.Now).TotalMinutes)));
   CenterText(g,end?"今日はもうおしまい。":"あと"+minutes+"分で22時だよ！",foreground,43,370,true,"Yu Gothic UI");
   CenterText(g,end?"また明日。おやすみなさい。":"セーブして、終わる準備をしよう。",secondary,23,419,false,"Yu Gothic UI");
   CenterText(g,preview?"試写モード  /  Esc で閉じる":(end?"確認ボタンまたは Esc で閉じる":"20秒で閉じます  /  Esc でも閉じられます"),secondary,12,524,false,"Yu Gothic UI");
  }
 }
}
