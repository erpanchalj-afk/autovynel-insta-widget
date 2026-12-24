// Autovynel Insta Widget. WPF, .NET Framework 4 (C# 5: built with the csc.exe that is part of Windows, see build.ps1).
// All network work is in reader.mjs (Node), started hidden once per refresh. The login token is typed in once and kept in data\login.bin, encrypted by Windows for this user on this PC,
// or read by reader.mjs from the file named in local.json (a private file next to the exe that is never shared).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;
using Shape = System.Windows.Shapes.Path;

[assembly: System.Reflection.AssemblyTitle(App.Name)] [assembly: System.Reflection.AssemblyProduct(App.Name)] [assembly: System.Reflection.AssemblyCompany("AutoVynel")] [assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 AutoVynel, MIT licence")] [assembly: System.Reflection.AssemblyVersion("1.1.0.0")]

public class Day { public string day; public int? v; public bool net; }
public class Reel { public string id, title, date; public long? views, comments, likes, saves, reposts; }
public class Note { public string kind, id, media, text, who, reply; public int n; public double ts; }
public class Acct { public string id, name; }
public class Local { public string tokenFile, node; }
public class Gain { public int v; public double from; public bool whole; }
public class Data {
  public string user, acct; public bool noComments; public List<Acct> choose;
  public string error; public double wait, usage, ok, baseline; public long? followers;
  public bool savesErr, dailyErr; public Gain gain;
  public List<Day> daily = new List<Day>(); public List<Reel> reels = new List<Reel>(); public List<Note> notes = new List<Note>();
}
public class Settings { public string account; public bool pinned, bar, names; public double scale = 1, read, barRight = 130, barWidth; public int glass = 5; public bool barLow; public double barTall = 1; public int barSit = 1; public bool barPin = true, barAuto = true; }     // barLow: the slim row sits in the taskbar; barTall: 0 = its own height, 1 = as high as the taskbar; barSit: 0 top edge, 1 middle, 2 bottom edge. barPin: the row stays; off = it hides like a dock. barAuto: it moves to free space by itself; off = always exactly where he put it.     // glass: how solid the frosted glass is, 1-100 %

static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] struct ACCENT { public int state, flags; public uint color; public int anim; }
  [StructLayout(LayoutKind.Sequential)] struct WCA { public int attr; public IntPtr data; public int size; }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo([In, Out] uint[] i);
  public static double Idle() { var i = new uint[] { 8, 0 }; return GetLastInputInfo(i) ? unchecked((uint)Environment.TickCount - i[1]) : 0; }     // milliseconds since the last key or mouse move
  [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WCA d);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  // A film or game that fills the main screen: no title bar and as big as the screen (the desktop itself does not count).
  public static bool FullScreen(int w, int h) {
    var f = GetForegroundWindow(); if (f == IntPtr.Zero || (GetWindowLong(f, -16) & 0xC00000) == 0xC00000) return false;
    var c = new StringBuilder(64); GetClassName(f, c, 64); string n = c.ToString(); if (n == "Progman" || n == "WorkerW" || n.StartsWith("Shell_") || n.StartsWith("XamlExplorerHost") || n.StartsWith("Windows.UI.Core")) return false;
    RECT r; GetWindowRect(f, out r); return r.L <= 0 && r.T <= 0 && r.R >= w && r.B >= h;
  }
  [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PT p); [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
  public static bool Taskbar(out RECT r) { r = new RECT(); var h = FindWindow("Shell_TrayWnd", null); return h != IntPtr.Zero && GetWindowRect(h, out r) && r.R - r.L > r.B - r.T; }     // a flat one, as on Windows 11
  public static bool UnderTaskbar(IntPtr h) {     // pressed on, the taskbar comes to the front of everything
    RECT r; if (!GetWindowRect(h, out r)) return false; var w = GetAncestor(WindowFromPoint(new PT { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }), 2); if (w == h || w == IntPtr.Zero) return false;
    var c = new StringBuilder(64); GetClassName(w, c, 64); return c.ToString() == "Shell_TrayWnd";
  }
  public static IntPtr H(Window w) { return new WindowInteropHelper(w).Handle; }
  // Live frosted glass: Windows only blurs whatever is behind the window (its other style, 4, adds a grey haze of its own). How solid the glass looks is Ui.Film, painted on top.
  // It ignores custom window shapes, so corners use Windows own rounding (Round).
  public static void Frost(Window w) {
    HwndSource.FromHwnd(H(w)).CompositionTarget.BackgroundColor = Colors.Transparent;
    var a = new ACCENT { state = 3, flags = 0, color = 0 };
    int n = Marshal.SizeOf(a); IntPtr p = Marshal.AllocHGlobal(n);
    try { Marshal.StructureToPtr(a, p, false); var d = new WCA { attr = 19, data = p, size = n }; SetWindowCompositionAttribute(H(w), ref d); }
    finally { Marshal.FreeHGlobal(p); }
  }
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
  public static void Round(Window w) { int v = 2; DwmSetWindowAttribute(H(w), 33, ref v, 4); v = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(H(w), 34, ref v, 4); }     // 8 px corners, no border line
  public static void ExStyle(Window w, int add) { SetWindowLong(H(w), -20, GetWindowLong(H(w), -20) | add); }
  public const int NOACTIVATE = 0x08000000, TOOL = 0x80, THROUGH = 0x20;
}

static class Ui {
  public static readonly Brush Ink = B("#17211B"), Soft = B("#C817211B"), Faint = B("#5517211B"), Red = B("#D3202A"), Amber = B("#B86A00"), Green = B("#1E8E4E");
  // Everything that stands directly on the glass uses these: they turn light over a dark background and dark over a light one (Tone).
  public static readonly SolidColorBrush Film = M("#0DE9EEE9"), GInk = M("#17211B"), GSoft = M("#D817211B"), GFaint = M("#5517211B"), GPlate = M("#66FFFFFF"), GBack = M("#FFFFFF");
  static readonly DropShadowEffect halo = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = .6, Color = Colors.White };
  static SolidColorBrush M(string c) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); }
  static Color C(string c) { return (Color)ColorConverter.ConvertFromString(c); }
  public static bool Night;
  public static void Tone(int light) {     // 0-255, how bright the glass is on screen now; the gap between the two limits stops flicker
    bool n = Night ? light < 140 : light < 110; if (n == Night) return; Night = n;
    GInk.Color = C(n ? "#FAFCFA" : "#17211B"); GSoft.Color = C(n ? "#DCFAFCFA" : "#D817211B"); GFaint.Color = C(n ? "#66FAFCFA" : "#5517211B"); GPlate.Color = C(n ? "#38FFFFFF" : "#66FFFFFF"); GBack.Color = C(n ? "#17211B" : "#FFFFFF"); halo.Color = n ? Color.FromRgb(12, 18, 14) : Colors.White;
  }
  public static T Glow<T>(T e) where T : UIElement { e.Effect = halo; return e; }
  public static Border GBtn(string icon, double size, string tip, Action click) { var b = Btn(icon, size, tip, click); b.Background = GPlate; ((Shape)b.Child).Stroke = GInk; return b; }
  public static readonly FontFamily Head = new FontFamily("Century Gothic, Segoe UI"), Body = new FontFamily("Segoe UI");
  public static Brush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
  public static readonly Dictionary<string, string> Icons = new Dictionary<string, string> {
    {"views", "M6 3.5 L20.5 12 L6 20.5 Z"},
    {"likes", "M16.792 3.904 A4.989 4.989 0 0 1 21.5 9.122 C21.5 12.194 18.848 14.081 16.303 16.344 C13.791 18.587 12.438 19.813 12 20.096 C11.523 19.787 9.857 18.273 7.697 16.344 C5.141 14.072 2.5 12.167 2.5 9.122 A4.989 4.989 0 0 1 7.208 3.904 A4.21 4.21 0 0 1 10.883 5.845 C11.723 7.02 11.863 7.608 12.003 7.608 C12.143 7.608 12.281 7.02 13.113 5.842 A4.17 4.17 0 0 1 16.792 3.904 Z"},
    {"comments", "M20.656 17.008 A9.993 9.993 0 1 0 17.066 20.623 L22 22 Z"},
    {"saves", "M20 21 L12 13.44 L4 21 L4 3 L20 3 Z"},
    {"reposts", "M4 12 V9 A3.5 3.5 0 0 1 7.5 5.5 H19.5 M16 2 L19.5 5.5 L16 9 M20 12 V15 A3.5 3.5 0 0 1 16.5 18.5 H4.5 M8 15 L4.5 18.5 L8 22"},
    {"person", "M12 12 A4.3 4.3 0 1 0 12 3.4 A4.3 4.3 0 1 0 12 12 Z M3.5 21 C3.5 17 7.3 15 12 15 C16.7 15 20.5 17 20.5 21"},
    {"follow", "M9.5 12 A4 4 0 1 0 9.5 4 A4 4 0 1 0 9.5 12 Z M2 20.5 C2 17 5.2 15 9.5 15 C13.8 15 17 17 17 20.5 M19 6 V13 M15.5 9.5 H22.5"},
    {"bell", "M12 3 A6 6 0 0 0 6 9 V13.5 L4 17 H20 L18 13.5 V9 A6 6 0 0 0 12 3 Z M9.7 20 A2.4 2.4 0 0 0 14.3 20"},
    {"pin", "M8.5 3 H15.5 L14.5 9.5 L18 13.5 H6 L9.5 9.5 Z M12 13.5 V21"},
    {"bar", "M3 5 H21 V19 H3 Z M3 10 H21"},
    {"card", "M14 4 H20 V10 M20 4 L13.5 10.5 M10 20 H4 V14 M4 20 L10.5 13.5"},
    {"close", "M6 6 L18 18 M18 6 L6 18"},
    {"key", "M7.5 20 A4.5 4.5 0 1 0 7.5 11 A4.5 4.5 0 1 0 7.5 20 Z M10.8 12.4 L19.5 3.7 M15.5 7.7 L19 11.2"},
    {"gear", "M4 7 H12 M18 7 H20 M4 17 H6 M12 17 H20 M15 10 A3 3 0 1 0 15 4 A3 3 0 1 0 15 10 Z M9 20 A3 3 0 1 0 9 14 A3 3 0 1 0 9 20 Z"},
    {"left", "M15 5 L8 12 L15 19"}, {"right", "M9 5 L16 12 L9 19"},
    {"grip", "M4 9 L15 20 M4 15 L9 20"},
  };
  public static Shape Icon(string k, double size, Brush b) {
    return new Shape { Data = Geometry.Parse("M0 0 M24 24 " + Icons[k]), Stroke = b, StrokeThickness = 2 * size / 24, Width = size, Height = size, Stretch = Stretch.Uniform,
      StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center };
  }
  public static TextBlock T(string s, double size, Brush b, bool bold = false, FontFamily f = null) {
    return new TextBlock { Text = s, FontSize = size, Foreground = b, FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, FontFamily = f ?? Body, VerticalAlignment = VerticalAlignment.Center };
  }
  public static Border Btn(string icon, double size, string tip, Action click) {
    var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = B("#66FFFFFF"), Cursor = Cursors.Hand, ToolTip = tip,
      Child = Icon(icon, size * .56, Ink), Margin = new Thickness(3, 0, 3, 0) };
    b.MouseEnter += (s, e) => b.Opacity = .75; b.MouseLeave += (s, e) => b.Opacity = 1;
    b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
    b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
    System.Windows.Automation.AutomationProperties.SetName(b, tip);
    return b;
  }
  public static string N(long? v) { return v.HasValue ? v.Value.ToString("N0", CultureInfo.InvariantCulture) : "–"; }
  public static DateTime Local(double ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime(); }
  public static double Now() { return (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
  public static string Age(double ms) {
    double s = Math.Max(0, (Now() - ms) / 1000);
    return s < 60 ? (int)s + "s" : s < 3600 ? (int)(s / 60) + "m" : s < 86400 ? (int)(s / 3600) + "h" : (int)(s / 86400) + "d";
  }
  public static string DayName(string k) { return DateTime.ParseExact(k, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d MMM", CultureInfo.InvariantCulture); }
  public static void At(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); }
}

// How bright the widget's own place on the screen is (middle value, so letters do not count). The picture stays in memory for a moment and is never kept.
static class Eye {
  public static int Look(IntPtr h) {
    Win.RECT r; Win.GetWindowRect(h, out r); int w = r.R - r.L, hh = r.B - r.T; if (w < 8 || hh < 8) return -1;
    using (var m = new System.Drawing.Bitmap(w, hh, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) {
      using (var g = System.Drawing.Graphics.FromImage(m)) g.CopyFromScreen(r.L, r.T, 0, 0, m.Size);
      var d = m.LockBits(new System.Drawing.Rectangle(0, 0, w, hh), System.Drawing.Imaging.ImageLockMode.ReadOnly, m.PixelFormat); var row = new byte[w * 4]; var n = new int[256]; int all = 0;
      for (int y = 2; y < hh - 2; y += hh < 60 ? 1 : 5) { Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), row, 0, row.Length); for (int x = 8; x < w - 8; x += 3) { n[(row[x * 4] * 29 + row[x * 4 + 1] * 150 + row[x * 4 + 2] * 77) >> 8]++; all++; } }
      m.UnlockBits(d); int s = 0; for (int i = 0; i < 256; i++) if ((s += n[i]) * 2 >= all) return i; return -1;
    }
  }
}

// The live frosted sheet that always sits directly under the card.
class Glass : Window {
  public Glass() { WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Background = Brushes.Transparent; Title = App.Name + " glass"; Width = Height = 10; Left = Top = -9999; }
  protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Win.ExStyle(this, Win.NOACTIVATE | Win.TOOL | Win.THROUGH); Win.Round(this); Win.Frost(this); }
  public void Under(IntPtr card, double k) {
    Win.RECT r; Win.GetWindowRect(card, out r);
    int x = r.L + (int)Math.Round(44 * k), y = r.T + (int)Math.Round(36 * k), w = (int)Math.Round(580 * k), h = (int)Math.Round(384 * k);
    Win.SetWindowPos(Win.H(this), card, x, y, w, h, 0x0010 | 0x0200);
  }
}

// Closes an open list at the first mouse press outside it, in this widget or in any other program. Only looks at the mouse while the list is open.
class Outside {
  readonly FrameworkElement list, bell; readonly Action close; readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
  public Outside(FrameworkElement l, FrameworkElement b, Action c) { list = l; bell = b; close = c; t.Tick += (s, e) => { bool tap, held = Read(out tap); var p = System.Windows.Forms.Cursor.Position; Step(held, tap, new Point(p.X, p.Y)); }; }
  bool was;
  static bool Read(out bool tap) { bool held = false; tap = false; foreach (int k in new[] { 1, 2, 4 }) { int v = Win.GetAsyncKeyState(k); if ((v & 0x8000) != 0) held = true; if ((v & 1) != 0) tap = true; } return held; }
  public void Watch(bool on) { if (on) { bool tap; was = Read(out tap); t.Start(); } else t.Stop(); }
  public void Step(bool held, bool tap, Point p) { bool fresh = !was && (held || tap); was = held; if (fresh) Press(p); }      // only where a press starts counts, so dragging the scroll bar out of the list keeps it open
  static bool Over(FrameworkElement f, Point p) { if (!f.IsVisible || PresentationSource.FromVisual(f) == null) return false; return new Rect(f.PointToScreen(new Point(0, 0)), f.PointToScreen(new Point(f.ActualWidth, f.ActualHeight))).Contains(p); }
  public void Press(Point p) { if (!Over(list, p) && !Over(bell, p)) close(); }      // the bell opens and closes by itself
}

// Notification list laid out like Instagram's: New / Today / Yesterday / Earlier, round picture, sentence, age, reel picture, my reply below.
class NotesView : Border {
  readonly StackPanel list = new StackPanel(); double from; public Action More; public bool Signed;
  static readonly Dictionary<string, ImageSource> pics = new Dictionary<string, ImageSource>();
  public NotesView() {
    Background = Ui.B("#FCF4F6F4"); CornerRadius = new CornerRadius(14); BorderBrush = Ui.B("#AAFFFFFF"); BorderThickness = new Thickness(1); Padding = new Thickness(14, 10, 4, 10);
    Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    MouseLeftButtonDown += (s, e) => e.Handled = true;
  }
  public void Open(Data d, double read) { from = read; Fill(d); ((ScrollViewer)Child).ScrollToTop(); }
  static ImageSource Pic(string id) {
    ImageSource p; if (id == null || pics.TryGetValue(id, out p)) return id == null ? null : pics[id];
    var f = Path.Combine(App.Root, "data", "thumbs", id + ".jpg"); if (!File.Exists(f)) return null;
    try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 110; b.UriSource = new Uri(f); b.EndInit(); b.Freeze(); return pics[id] = b; } catch { return null; }
  }
  static UIElement Round(Note n) {
    var c = new Grid { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 11, 0) };
    bool person = n.kind == "comment" || n.kind == "reply";
    c.Children.Add(new Ellipse { Fill = Ui.B(person ? "#D5DBD5" : n.kind == "like" ? "#E8303A" : "#26332B") });
    UIElement x; if (person) x = Ui.T(n.who.Trim('_', '.').PadRight(1).Substring(0, 1).ToUpperInvariant(), 16, Ui.Ink, true); else x = Ui.Icon(n.kind == "like" ? "likes" : n.kind == "save" ? "saves" : n.kind == "repost" ? "reposts" : "follow", 19, Brushes.White);
    ((FrameworkElement)x).HorizontalAlignment = HorizontalAlignment.Center; c.Children.Add(x); return c;
  }
  static TextBlock Say(string bold, string rest, string age, double size) {
    var t = new TextBlock { FontFamily = Ui.Body, FontSize = size, Foreground = Ui.Ink, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    t.Inlines.Add(new System.Windows.Documents.Run(bold) { FontWeight = FontWeights.Bold }); t.Inlines.Add(new System.Windows.Documents.Run(" " + rest));
    if (age != null) t.Inlines.Add(new System.Windows.Documents.Run("  " + age) { Foreground = Ui.Soft }); return t;
  }
  // Everything of one kind on one reel since the last look is one line, as on the phone. Comments stay separate.
  IEnumerable<Note> Join(List<Note> all) {
    var o = new List<Note>(); var by = new Dictionary<string, Note>();
    foreach (var n in all) {
      if (n.ts <= from || n.kind == "comment" || n.kind == "reply") { o.Add(n); continue; }
      Note m; string k = n.kind + n.id; if (by.TryGetValue(k, out m)) { m.n += n.n; continue; }
      by[k] = m = new Note { kind = n.kind, id = n.id, media = n.media, text = n.text, who = n.who, n = n.n, ts = n.ts }; o.Add(m);
    }
    return o;
  }
  public void Fill(Data d) {
    list.Children.Clear(); string head = null;
    if (More != null) {
      var mg = new DockPanel(); var mi = Ui.Icon("right", 11, Brushes.White); DockPanel.SetDock(mi, Dock.Right); mg.Children.Add(mi); mg.Children.Add(Ui.T(Signed ? "Names and pictures" : "Show names and pictures: sign in once", 13, Brushes.White, true));
      var mb = new Border { Background = Ui.Ink, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 7, 12, 8), Margin = new Thickness(0, 0, 10, 9), Cursor = Cursors.Hand, Child = mg }; mb.MouseLeftButtonUp += (s, e) => { e.Handled = true; More(); }; list.Children.Add(mb);
    }
    if (d.notes.Count == 0) list.Children.Add(Ui.T("Nothing yet", 13, Ui.Soft));
    foreach (var n in Join(d.notes)) {
      int ago = (DateTime.Today - Ui.Local(n.ts).Date).Days; string h = n.ts > from ? "New" : ago <= 0 ? "Today" : ago == 1 ? "Yesterday" : "Earlier";
      if (h != head) { head = h; var ht = Ui.T(h, 14.5, Ui.Ink, true); ht.Margin = new Thickness(0, head == null || list.Children.Count == 0 ? 0 : 8, 0, 5); list.Children.Add(ht); }
      var g = new DockPanel { Margin = new Thickness(0, 5, 10, 6) };
      var av = Round(n); DockPanel.SetDock(av, Dock.Left); g.Children.Add(av);
      var pic = n.kind == "follow" ? null : Pic(n.media ?? n.id);
      if (pic != null) { var b = new Border { Width = 38, Height = 44, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 0), Background = new ImageBrush(pic) { Stretch = Stretch.UniformToFill } }; DockPanel.SetDock(b, Dock.Right); g.Children.Add(b); }
      string people = n.n == 1 ? "1 person" : n.n + " people", age = Ui.Age(n.ts); var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
      if (n.kind == "comment") body.Children.Add(Say(n.who, "commented: " + n.text, age, 13));
      else if (n.kind == "reply") body.Children.Add(Say(n.who, "replied: " + n.text, age, 13));
      else if (n.kind == "follow") body.Children.Add(Say(n.n == 1 ? "1 person" : n.n + " people", "started following you.", age, 13));
      else body.Children.Add(Say(people, n.kind == "like" ? "liked your reel." : n.kind == "save" ? "saved your reel." : "reposted your reel.", age, 13));
      if (!string.IsNullOrEmpty(n.reply)) body.Children.Add(new Border { BorderBrush = Ui.Faint, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(9, 0, 0, 0), Margin = new Thickness(1, 5, 0, 0), Child = Say(string.IsNullOrEmpty(d.user) ? "you" : d.user, n.reply, null, 12) });
      g.Children.Add(body); list.Children.Add(g);
    }
  }
}

// Settings, on the card (button) and on the slim row (right click). Every change is shown at once.
class Options : Border {
  readonly App app; readonly StackPanel p = new StackPanel { Width = L }; const double L = 206; readonly List<Action> sync = new List<Action>(); readonly Action<int> glass;
  public Options(App a) {
    app = a; Background = Ui.B("#F8F4F6F4"); CornerRadius = new CornerRadius(12); Padding = new Thickness(14, 9, 14, 11); Cursor = Cursors.Arrow; Child = p; MouseLeftButtonDown += (s, e) => e.Handled = true; MouseRightButtonUp += (s, e) => e.Handled = true;
    var knob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, Margin = new Thickness(3, 0, 3, 0) }; var way = new Border { Width = 36, Height = 20, CornerRadius = new CornerRadius(10), Child = knob }; var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 9), ToolTip = "Small bar. On: moves to free space by itself. Off: stays exactly where you put it." };
    DockPanel.SetDock(way, Dock.Right); row.Children.Add(way); row.Children.Add(Ui.T("Auto position", 13, Ui.Ink)); p.Children.Add(row); sync.Add(() => { bool on = app.Set.barAuto; way.Background = on ? Ui.Ink : Ui.Faint; knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left; });
    row.MouseLeftButtonDown += (s, e) => { e.Handled = true; app.Set.barAuto = !app.Set.barAuto; app.Save(); app.Auto(); Sync(); };
    glass = Slide("Glass opacity", () => 1, () => 100, () => app.Set.glass, v => app.Glass((int)Math.Round(v)), v => Math.Round(v) + "%");
    Slide("Height in taskbar", () => Bar.BH, () => Bar.Tall, () => Bar.High(app.Set), v => { app.Set.barTall = Bar.Tall <= Bar.BH ? 1 : (v - Bar.BH) / (Bar.Tall - Bar.BH); app.Refit(); }, v => v >= Bar.Tall - .5 ? "full" : v <= Bar.BH + .5 ? "smallest" : Math.Round(v) + " px");
    p.Children.Add(Ui.T("Place in taskbar", 13, Ui.Ink)); var g = new UniformGrid { Columns = 3, Margin = new Thickness(-2, 6, -2, 0) }; p.Children.Add(g); int n = 0;
    foreach (var s in new[] { "Top", "Middle", "Bottom" }) { int me = n++; var t = Ui.T(s, 12.5, Ui.Ink); t.HorizontalAlignment = HorizontalAlignment.Center; var b = new Border { Height = 25, CornerRadius = new CornerRadius(8), Margin = new Thickness(2, 0, 2, 0), Cursor = Cursors.Hand, Child = t };
      b.MouseLeftButtonDown += (o, e) => { e.Handled = true; app.Set.barSit = me; app.Refit(); app.Save(); Sync(); }; sync.Add(() => { bool on = app.Set.barSit == me; b.Background = on ? Ui.Ink : Ui.B("#1817211B"); t.Foreground = on ? Brushes.White : Ui.Ink; }); g.Children.Add(b); }
  }
  Action<int> Slide(string name, Func<double> lo, Func<double> hi, Func<double> get, Action<double> set, Func<double, string> say) {
    var num = Ui.T("", 13, Ui.Ink, true); var h = new DockPanel(); DockPanel.SetDock(num, Dock.Right); h.Children.Add(num); h.Children.Add(Ui.T(name, 13, Ui.Ink)); p.Children.Add(h);
    var c = new Canvas { Width = L, Height = 24, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 3, 0, 5) }; p.Children.Add(c);
    var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Ink }; var knob = new Ellipse { Width = 15, Height = 15, Fill = Ui.Ink };
    var line = new Border { Width = L, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Faint }; Ui.At(line, 0, 10); c.Children.Add(line); Ui.At(fill, 0, 10); c.Children.Add(fill); Ui.At(knob, 0, 4.5); c.Children.Add(knob);
    Action show = () => { double v = get(), k = hi() <= lo() ? 1 : Math.Max(0, Math.Min(1, (v - lo()) / (hi() - lo()))); num.Text = say(v); Canvas.SetLeft(knob, k * (L - 15)); fill.Width = k * (L - 15) + 7; }; sync.Add(show);
    Action<MouseEventArgs> to = e => { set(lo() + (hi() - lo()) * Math.Max(0, Math.Min(1, (e.GetPosition(c).X - 7.5) / (L - 15)))); show(); };
    c.MouseLeftButtonDown += (s, e) => { e.Handled = true; c.CaptureMouse(); to(e); }; c.MouseMove += (s, e) => { if (c.IsMouseCaptured) to(e); }; c.MouseLeftButtonUp += (s, e) => { e.Handled = true; c.ReleaseMouseCapture(); app.Save(); };
    return d => { set(Math.Max(lo(), Math.Min(hi(), get() + d))); show(); };
  }
  public void Sync() { foreach (var x in sync) x(); }
  public void Step(int d) { glass(d); }
}

class Card : Window {
  public const double W = 668, H = 460;
  readonly App app; public readonly Glass glass = new Glass();
  readonly Canvas root = new Canvas { Width = W, Height = H };
  readonly StackPanel big = new StackPanel { Orientation = Orientation.Horizontal }, gain = new StackPanel { Orientation = Orientation.Horizontal }, days = new StackPanel { Orientation = Orientation.Horizontal }, strip = new StackPanel { Orientation = Orientation.Horizontal }, dots = new StackPanel { Orientation = Orientation.Horizontal };
  readonly Border edge = new Border { Width = 580, Height = 384, BorderBrush = Ui.B("#90FFFFFF"), IsHitTestVisible = false, Background = Ui.Film };
  readonly StackPanel who = new StackPanel { Orientation = Orientation.Horizontal }; string shown;
  readonly TranslateTransform slide = new TranslateTransform();
  readonly TextBlock age = Ui.T("", 12, Ui.GInk), badgeText = Ui.T("", 9.5, Brushes.White, true);
  readonly Ellipse dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) };
  readonly Options opts; readonly Outside optsOut; readonly Border badge, pin; public readonly NotesView notes = new NotesView(); public readonly Outside outside;
  const double PW = 516; int count; bool dragging; double x0, s0; double lastWheel;
  double k = 1; public readonly Action List;

  public Card(App a) {
    app = a; opts = new Options(a); Title = App.Name; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
    Icon = a.Picture;
    var img = new Image { Source = App.Art("card.png"), Width = W, Height = H };
    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); Put(edge, 44, 36); root.Children.Add(img);

    Put(Ui.Glow(who), 76, 58);
    Put(Ui.Glow(big), 74, 92); Put(Ui.Glow(gain), 76, 146);
    Put(Ui.Glow(days), 402, 70);

    var view = new Canvas { Width = PW, Height = 94, ClipToBounds = true, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
    strip.RenderTransform = slide; view.Children.Add(Ui.Glow(strip)); Put(view, 76, 288);
    view.MouseLeftButtonDown += (s, e) => { e.Handled = true; dragging = true; x0 = e.GetPosition(root).X; s0 = slide.X; slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = s0; view.CaptureMouse(); };
    view.MouseMove += (s, e) => { if (dragging) slide.X = s0 + e.GetPosition(root).X - x0; };
    view.MouseLeftButtonUp += (s, e) => { if (!dragging) return; dragging = false; view.ReleaseMouseCapture(); double dx = e.GetPosition(root).X - x0; Go(app.Index + (dx < -50 ? 1 : dx > 50 ? -1 : 0)); };
    view.LostMouseCapture += (s, e) => { if (dragging) { dragging = false; Go(app.Index); } };
    MouseWheel += (s, e) => { if (opts.Visibility == Visibility.Visible) { opts.Step(e.Delta > 0 ? 1 : -1); return; } if (notes.Visibility == Visibility.Visible || Ui.Now() - lastWheel < 180) return; lastWheel = Ui.Now(); Go(app.Index + (e.Delta < 0 ? 1 : -1)); };
    KeyDown += (s, e) => { if (opts.Visibility == Visibility.Visible) { if (e.Key == Key.Left) opts.Step(-1); else if (e.Key == Key.Right) opts.Step(1); else if (e.Key == Key.Escape) ShowOpts(false); return; } if (e.Key == Key.Left) Go(app.Index - 1); else if (e.Key == Key.Right) Go(app.Index + 1); else if (e.Key == Key.Escape) ShowNotes(false); };
    Put(Arrow("left", -1), 51, 318); Put(Arrow("right", 1), 593, 318);
    Put(dots, 306, 384);

    var foot = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Refresh now" };
    foot.Children.Add(dot); foot.Children.Add(age); foot.MouseLeftButtonDown += (s, e) => { e.Handled = true; app.Refresh(true); }; Put(Ui.Glow(foot), 76, 382);
    if (!App.Private) { var brand = Ui.T(App.Name, 9.5, Ui.GSoft, true); brand.Width = 200; brand.TextAlignment = TextAlignment.Center; brand.IsHitTestVisible = false; Put(Ui.Glow(brand), W / 2 - 100, 402); }
    notes.Width = 552; notes.Height = 318; notes.Visibility = Visibility.Collapsed; Put(notes, 58, 48);

    var bs = new StackPanel { Orientation = Orientation.Horizontal };
    var bell = new Grid(); bell.Children.Add(Ui.GBtn("bell", 27, "Notifications", () => { if (app.CloseNames()) return; if (notes.Visibility != Visibility.Visible && app.OpenNames(bell, false)) return; ShowNotes(notes.Visibility != Visibility.Visible); })); outside = new Outside(notes, bell, () => ShowNotes(false));
    if (Names.Ready) notes.More = () => { ShowNotes(false); app.OpenNames(bell, true); }; List = () => ShowNotes(true);
    badge = new Border { Background = Ui.Red, CornerRadius = new CornerRadius(8), MinWidth = 16, Height = 16, Padding = new Thickness(4, 0, 4, 1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -5, -3, 0), Child = badgeText, IsHitTestVisible = false };
    badgeText.HorizontalAlignment = HorizontalAlignment.Center; bell.Children.Add(badge); bs.Children.Add(bell);
    pin = Ui.GBtn("pin", 27, "Always on top", () => { app.Set.pinned = !app.Set.pinned; app.Save(); Pin(); }); bs.Children.Add(pin);
    if (!App.Private) bs.Children.Add(Ui.GBtn("key", 27, "Change account", () => app.Login()));
    var gear = Ui.GBtn("gear", 27, "Settings", () => ShowOpts(opts.Visibility != Visibility.Visible)); bs.Children.Add(gear); optsOut = new Outside(opts, gear, () => ShowOpts(false));
    bs.Children.Add(Ui.GBtn("bar", 27, "Slim row at top", () => app.Mode(true)));
    bs.Children.Add(Ui.GBtn("close", 27, "Hide (Exit is at the icon near the clock)", () => app.Away())); Put(bs, App.Private ? 431 : 398, 376); opts.Visibility = Visibility.Collapsed; Put(opts, 366, 0); opts.ClearValue(Canvas.TopProperty); Canvas.SetBottom(opts, H - 368);

    var grip = new Thumb { Width = 26, Height = 26, Cursor = Cursors.SizeNESW, ToolTip = "Drag to resize" };
    var ft = new FrameworkElementFactory(typeof(Border)); ft.SetValue(Border.BackgroundProperty, Brushes.Transparent); grip.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = ft };
    var gi = Ui.Icon("grip", 13, Ui.GSoft); gi.IsHitTestVisible = false; Put(gi, 54, 396); Put(grip, 46, 390);
    double gx = 0, gk = 1, right = 0;
    grip.DragStarted += (s, e) => { gx = PointToScreen(Mouse.GetPosition(this)).X; gk = app.Set.scale; right = Left + Width; };
    grip.DragDelta += (s, e) => {
      double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
      double want = gk + (gx - PointToScreen(Mouse.GetPosition(this)).X) / dpi / W;
      if (want < .5) { grip.CancelDrag(); app.Set.scale = Math.Max(.6, gk); app.Mode(true); return; }     // made very small = slim row
      app.Set.scale = Math.Max(.6, Math.Min(1.7, want)); Size(); Left = right - Width;
    };
    grip.DragCompleted += (s, e) => app.Save();

    Content = new Viewbox { Child = root, Stretch = Stretch.Fill };
    MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    ShowInTaskbar = false;      // the icon near the clock is its only place
    SourceInitialized += (s, e) => { Win.ExStyle(this, Win.TOOL); new WindowInteropHelper(glass).EnsureHandle(); glass.Show(); HwndSource.FromHwnd(Win.H(this)).AddHook(Hook); };
    IsVisibleChanged += (s, e) => { glass.Visibility = IsVisible ? Visibility.Visible : Visibility.Hidden; if (IsVisible) Sync(); };
    StateChanged += (s, e) => { glass.Visibility = WindowState == WindowState.Minimized ? Visibility.Hidden : Visibility.Visible; if (WindowState == WindowState.Minimized) app.Away(); };     // no taskbar button to bring it back, so it goes to the icon near the clock
    ContentRendered += (s, e) => Sync();
    Closing += (s, e) => { if (!app.Quitting) { e.Cancel = true; app.Away(); } };
    Size(); TopRight(); Pin();
  }
  void Put(UIElement e, double x, double y) { Ui.At(e, x, y); root.Children.Add(e); }
  UIElement Arrow(string i, int d) {
    var b = new Border { Width = 22, Height = 34, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = d < 0 ? "Newer reel" : "Older reel", Child = Ui.Icon(i, 15, Ui.GInk) };
    b.MouseLeftButtonDown += (s, e) => { e.Handled = true; Go(app.Index + d); }; return b;
  }
  IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x47) Sync(); return IntPtr.Zero; }     // moved, resized or re-ordered
  void Sync() { if (IsVisible && WindowState != WindowState.Minimized && Win.H(glass) != IntPtr.Zero) { Win.RECT r; Win.GetWindowRect(Win.H(this), out r); k = (r.R - r.L) / W; double px = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
    edge.CornerRadius = new CornerRadius(8 * px / k); edge.BorderThickness = new Thickness(1.3 * px / k); glass.Under(Win.H(this), k); } }
  void Size() { Width = W * app.Set.scale; Height = H * app.Set.scale; }
  public void TopRight() { var a = SystemParameters.WorkArea; Size(); Left = a.Right - Width + 30 * app.Set.scale; Top = a.Top - 20 * app.Set.scale; }
  void Pin() { Topmost = app.Set.pinned; glass.Topmost = app.Set.pinned; pin.Background = app.Set.pinned ? Ui.GInk : Ui.GPlate; ((Shape)pin.Child).Stroke = app.Set.pinned ? Ui.GBack : Ui.GInk; pin.ToolTip = app.Set.pinned ? "On top: on" : "Always on top"; Sync(); }
  public Rect Spot { get { return new Rect(root.PointToScreen(new Point(58, 48)), root.PointToScreen(new Point(58 + 552, 48 + 318))); } }     // where the list opens, on the screen
  public bool Covered { get { return notes.Visibility == Visibility.Visible; } }
  void ShowOpts(bool on) { if (on) { app.CloseNames(); ShowNotes(false); opts.Sync(); } else if (opts.Visibility == Visibility.Visible) app.Save(); opts.Visibility = on ? Visibility.Visible : Visibility.Collapsed; optsOut.Watch(on); }
  public void ShowNotes(bool on) {
    if (on || !IsVisible) ShowOpts(false);
    if (on) { notes.Signed = app.Set.names; notes.Open(app.D, app.ReadTo); app.MarkRead(); }
    notes.Visibility = on ? Visibility.Visible : Visibility.Collapsed; outside.Watch(on);
  }
  public void Go(int i) {
    app.Index = Math.Max(0, Math.Min(Math.Max(0, count - 1), i));
    slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-app.Index * PW, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    for (int j = 0; j < dots.Children.Count; j++) ((Ellipse)dots.Children[j]).Fill = j == app.Index ? Ui.GInk : Ui.GFaint;
  }
  public void Fill() {
    var d = app.D;
    if (shown != d.acct + d.user) {                         // name, and for a shared copy the account's own picture 
      shown = d.acct + d.user; who.Children.Clear(); var f = Path.Combine(App.Root, "data", "thumbs", "me-" + d.acct + ".jpg");
      if (!App.Private && File.Exists(f)) try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 90; b.UriSource = new Uri(f); b.EndInit(); who.Children.Add(new Ellipse { Width = 24, Height = 24, Margin = new Thickness(0, -3, 8, -3), Fill = new ImageBrush(b) { Stretch = Stretch.UniformToFill } }); } catch { }
      who.Children.Add(Ui.T(string.IsNullOrEmpty(d.user) ? "" : "@" + d.user, 12.5, Ui.GInk, true));
    }
    big.Children.Clear(); foreach (char c in Ui.N(d.followers)) { var t = Ui.T(c.ToString(), 41, Ui.GInk, true, Ui.Head); t.Margin = new Thickness(0, 0, c == ',' ? 1 : 3, 0); big.Children.Add(t); }
    gain.Children.Clear(); gain.Children.Add(Ui.Icon("person", 17, Ui.GInk));
    var last = App.Latest(d);
    if (last != null) { var t = Ui.T(last.Item1, 15, Ui.GInk, true); t.Margin = new Thickness(8, 0, 7, 0); gain.Children.Add(t); gain.Children.Add(Ui.T(last.Item2, 12, Ui.GSoft)); }
    days.Children.Clear();
    double max = Math.Max(1, d.daily.Where(x => x.v.HasValue).Select(x => (double)x.v.Value).DefaultIfEmpty(1).Max());
    foreach (var x in d.daily) {
      var c = new StackPanel { Width = 27.5, Background = Brushes.Transparent, ToolTip = Ui.DayName(x.day) + (x.v == null ? ": Instagram has not given this day yet" : x.net ? ": " + x.v + " net so far (new minus lost, own count)" : ": " + x.v + " new followers") };
      double h = x.v.HasValue && x.v > 0 ? Math.Max(3, 74 * x.v.Value / max) : 3;
      var n = Ui.T(x.v == null ? "–" : x.net && x.v > 0 ? "~" + x.v : x.v.ToString(), 11, Ui.GInk, true); n.HorizontalAlignment = HorizontalAlignment.Center; n.Margin = new Thickness(0, 74 - h, 0, 3); c.Children.Add(n);
      c.Children.Add(new Border { Width = 13, Height = h, CornerRadius = new CornerRadius(Math.Min(4, h / 2)), Background = x.v == null ? Ui.GFaint : x.net ? Ui.B("#40FFFFFF") : Ui.GInk, BorderBrush = Ui.GInk, BorderThickness = new Thickness(x.net ? 1.3 : 0) });
      var l = Ui.T(int.Parse(x.day.Substring(8)).ToString(), 10.5, Ui.GSoft); l.HorizontalAlignment = HorizontalAlignment.Center; l.Margin = new Thickness(0, 4, 0, 0); c.Children.Add(l);
      days.Children.Add(c);
    }
    strip.Children.Clear(); dots.Children.Clear(); count = d.reels.Count;
    foreach (var r in d.reels) {
      var p = new StackPanel { Width = PW, Background = Brushes.Transparent };
      var cap = Ui.T(r.title, 12.5, Ui.GInk); cap.TextTrimming = TextTrimming.CharacterEllipsis; cap.HorizontalAlignment = HorizontalAlignment.Center; cap.MaxWidth = 470; p.Children.Add(cap);
      var row = new UniformGrid { Columns = 5, Margin = new Thickness(0, 14, 0, 0) };
      foreach (var s in App.Stats(r)) {
        var c = new StackPanel { ToolTip = char.ToUpper(s.Item1[0]) + s.Item1.Substring(1) }; var ic = Ui.Icon(s.Item1, 23, Ui.GInk); ic.HorizontalAlignment = HorizontalAlignment.Center; c.Children.Add(ic);
        var t = Ui.T(Ui.N(s.Item2), 17, Ui.GInk, true, Ui.Head); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 7, 0, 0); c.Children.Add(t); row.Children.Add(c);
      }
      p.Children.Add(row); strip.Children.Add(p);
      dots.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new Thickness(2.5, 5, 2.5, 0) });
    }
    if (!dragging) Go(app.Index);
    if (notes.Visibility == Visibility.Visible) { notes.Fill(d); app.MarkRead(); }
    Tick();
  }
  public void Tick() {
    int u = app.Unread; badge.Visibility = u > 0 ? Visibility.Visible : Visibility.Collapsed; badgeText.Text = u > 99 ? "99+" : u.ToString();
    age.Text = app.Status(); dot.Fill = app.StatusColour();
  }
}

// The free stretches of the taskbar between its buttons, in screen pixels. Only the places of the buttons are read, no names. null = not known.
static class Shelf {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
  public static List<int[]> Gaps() {
    try {
      Win.RECT t; if (!Win.Taskbar(out t)) return null; var bar = System.Windows.Automation.AutomationElement.FromHandle(FindWindow("Shell_TrayWnd", null)); var ask = new System.Windows.Automation.CacheRequest { AutomationElementMode = System.Windows.Automation.AutomationElementMode.None }; ask.Add(System.Windows.Automation.AutomationElement.BoundingRectangleProperty); var got = new List<Rect>();
      using (ask.Activate()) foreach (System.Windows.Automation.AutomationElement e in bar.FindAll(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button))) got.Add(e.Cached.BoundingRectangle);
      got = got.Where(b => !b.IsEmpty && b.Width > 1 && b.Width < (t.R - t.L) / 2 && b.Bottom > t.T && b.Top < t.B).OrderBy(b => b.Left).ToList(); if (got.Count == 0) return null;
      var o = new List<int[]>(); int x = t.L; foreach (var b in got) { if (b.Left - x > 40) o.Add(new[] { x, (int)b.Left }); x = Math.Max(x, (int)b.Right); } if (t.R - x > 40) o.Add(new[] { x, t.R }); return o;
    } catch { return null; }
  }
}

// The free stretches of the strip at the top of the main screen, whatever program lies there. Windows is asked which spots of a program's title bar are empty; for programs that do not tell everything (Office hides its search box from that question)
// the places of the buttons and boxes in that strip are read too. Only places, never names or text. null = not known.
static class Head {
  delegate bool Each(IntPtr h, IntPtr l); [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
  [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r); [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, PT p, uint f); [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref PT p);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
  public class W { public IntPtr h; public int L, T, R, B; public string kind; }
  delegate void Told(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time); static Told ear;
  [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr mod, Told t, uint pid, uint thread, uint f);
  public static void Listen(Action a) { ear = (k, ev, h, o, c, t, z) => a(); SetWinEventHook(3, 3, IntPtr.Zero, ear, 0, 0, 2); SetWinEventHook(0x16, 0x17, IntPtr.Zero, ear, 0, 0, 2); }     // Windows tells at once when another program comes to the front, or one is minimised or brought back
  static readonly uint own = (uint)Process.GetCurrentProcess().Id;
  // The programs that lie in the strip, front one first.
  public static List<W> Over(int wide, int low) {
    var o = new List<W>(); EnumWindows((h, l) => {
      if (!IsWindowVisible(h) || IsIconic(h)) return true; uint p; GetWindowThreadProcessId(h, out p); if (p == own) return true; var c = new StringBuilder(80); GetClassName(h, c, 80); var k = c.ToString(); if (k == "Progman" || k == "WorkerW") return false;
      Win.RECT r; if ((Win.GetWindowLong(h, -20) & (Win.TOOL | Win.THROUGH)) != 0 || !Win.GetWindowRect(h, out r) || r.T >= low || r.B < 100 || r.R - r.L < 200 || r.R <= 40 || r.L >= wide - 40) return true; /* a full-size window on a second screen sticks a few pixels into this one */ int cloak; if (DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0) return true;
      o.Add(new W { h = h, L = Math.Max(0, r.L), T = r.T, R = Math.Min(wide, r.R), B = r.B, kind = k }); return !(r.L <= 0 && r.R >= wide);
    }, IntPtr.Zero); return o;
  }
  public static string Key(List<W> l) { return string.Join(" ", l.Select(w => w.h + ":" + w.L + "," + w.T + "," + w.R + "," + w.B)); }
  const int C = 4;     // one cell = 4 screen pixels
  public static List<int[]> Gaps(List<W> all, int wide, double k) {
    try {
      int n = wide / C; var owner = new int[n]; var busy = new bool[n];
      for (int i = 0; i < all.Count; i++) {
        var w = all[i]; var mine = new bool[n]; int cells = 0; for (int c = w.L / C; c < Math.Min(n, w.R / C); c++) if (owner[c] == 0) { owner[c] = i + 1; mine[c] = true; cells++; } if (cells == 0) continue;
        bool web = w.kind.StartsWith("Chrome_") || w.kind.StartsWith("Mozilla"), told = false; var spots = new bool[n];
        double stop = Ui.Now() + 400; foreach (int y in new[] { (int)(11 * k), (int)(20 * k) }) { if (y < w.T) continue; int said = 0; var row = new bool[n]; for (int c = w.L / C + 1; c < n; c += 6) { if (!mine[c]) continue; if (Ui.Now() > stop) throw new TimeoutException(); int v = Hit(w.h, c * C, y); if (v == 2) said++; else if (!(v >= 10 && v <= 17) && v != 0 && v != -1) for (int q = Math.Max(0, c - 3); q <= Math.Min(n - 1, c + 3); q++) row[q] = true; } if (said > 3) { told = true; for (int c = 0; c < n; c++) spots[c] |= row[c]; } }     // a row with hardly any empty spot is only the window's edge and says nothing
        var boxes = web ? new List<int[]>() : Boxes(w, (int)(3 * k), (int)(24 * k)); if (!told && boxes.Count == 0) { if (cells > n / 2) return null; for (int c = 0; c < n; c++) busy[c] |= mine[c]; continue; }     // a program that tells nothing: his own place is kept; a small one is only left alone
        if (told) for (int c = 0; c < n; c++) if (mine[c] && spots[c]) busy[c] = true;
        foreach (var b in boxes) for (int c = Math.Max(0, b[0] / C); c <= Math.Min(n - 1, b[1] / C); c++) if (mine[c]) busy[c] = true;
        if ((Win.GetWindowLong(w.h, -16) & 0x80000) != 0) for (int c = Math.Max(0, (int)(w.R - 138 * k) / C); c < Math.Min(n, w.R / C); c++) if (mine[c]) busy[c] = true;     // smaller, bigger, close: never covered
      }
      var o = new List<int[]>(); int s = -1; for (int c = 0; c <= n; c++) { bool free = c < n && !busy[c]; if (free && s < 0) s = c; if (!free && s >= 0) { if ((c - s) * C > 40) o.Add(new[] { s * C, c * C }); s = -1; } } return o;
    } catch { return null; }
  }
  static int Hit(IntPtr h, int x, int y) {
    for (int i = 0; i < 12; i++) { var p = new PT { X = x, Y = y }; ScreenToClient(h, ref p); var c = ChildWindowFromPointEx(h, p, 5); if (c == IntPtr.Zero || c == h) break; h = c; }
    IntPtr r; if (SendMessageTimeout(h, 0x84, IntPtr.Zero, (IntPtr)((y << 16) | (x & 0xffff)), 2, 80, out r) == IntPtr.Zero) throw new TimeoutException(); return (int)(long)r;     // a program that is busy is not asked further
  }
  // Read again only when the program or its place changed, else every 2 seconds: this question costs the program a little time.
  static readonly Dictionary<string, Tuple<double, List<int[]>>> kept = new Dictionary<string, Tuple<double, List<int[]>>>();
  static List<int[]> Boxes(W w, int top, int low) {
    var key = Key(new List<W> { w }); Tuple<double, List<int[]>> t; if (kept.TryGetValue(key, out t) && Ui.Now() - t.Item1 < 2000) return t.Item2; var o = new List<int[]>(); int left = 400;
    var ask = new System.Windows.Automation.CacheRequest { TreeFilter = System.Windows.Automation.Automation.ControlViewCondition }; ask.Add(System.Windows.Automation.AutomationElement.BoundingRectangleProperty); ask.Add(System.Windows.Automation.AutomationElement.ControlTypeProperty);
    var root = System.Windows.Automation.AutomationElement.FromHandle(w.h); double until = Ui.Now() + 1500; using (ask.Activate()) Walk(root, 0, top, low, (w.R - w.L) * .6, o, ref left, until); if (kept.Count > 20) kept.Clear(); kept[key] = Tuple.Create(Ui.Now(), o); return o;
  }
  static readonly HashSet<string> holders = new HashSet<string> { "Pane", "ToolBar", "TitleBar", "MenuBar", "Tab", "List", "Group", "Window", "Custom", "Document", "Tree", "DataGrid", "Table" };
  static void Walk(System.Windows.Automation.AutomationElement e, int deep, int top, int low, double wide, List<int[]> o, ref int left, double until) {
    if (deep > 14) return; foreach (System.Windows.Automation.AutomationElement x in e.FindAll(System.Windows.Automation.TreeScope.Children, System.Windows.Automation.Condition.TrueCondition)) {
      if (--left < 0 || Ui.Now() > until) return; var r = x.Cached.BoundingRectangle; if (r.IsEmpty || r.Width < 2 || r.Height < 2 || r.Bottom <= top || r.Top >= low) continue;
      if (holders.Contains(x.Cached.ControlType.ProgrammaticName.Substring(12)) || r.Width > wide) Walk(x, deep + 1, top, low, wide, o, ref left, until); else o.Add(new[] { (int)r.Left, (int)Math.Ceiling(r.Right) });
    }
  }
}

// One slim row that lies in the empty part of a maximised window's title bar: followers, views of one reel and the bell always; made wider it adds likes, comments, reposts, saves, arrows, hide and at last today's new followers, one after the other. Same glass as the card. Dragged to the lower half of the screen it sits in the taskbar instead, dragged up it goes back. Its two ends can be dragged to make it wider or narrower. In a title bar it slides by itself to a free spot and gets narrower if it must, so it never covers a search box or a button. Pin off: it hides at the screen edge like a dock. Takes no space from other windows.
class Bar : Window {
  readonly App app; readonly StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }, reel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Cursor = Cursors.Hand };
  readonly Popup pop = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Bottom, VerticalOffset = 7 }; readonly NotesView notes = new NotesView { Width = 470, MaxHeight = 460 };
  readonly Border badge, lamp; readonly TextBlock badgeText = Ui.T("", 8.5, Brushes.White, true); readonly Ellipse dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center }; readonly Grid g;
  double lastWheel, x0, r0, w0; bool drag, moved; public readonly Outside outside; public readonly Action List; public const double BH = 23; readonly ScaleTransform size = new ScaleTransform(1, 1); readonly Grid all0 = new Grid(); readonly Options opts; readonly Popup optPop = new Popup { AllowsTransparency = true, StaysOpen = true }; readonly Outside optsOut; string bench;
  // The taskbar's height on this PC now, in the widget's own units.
  public static double Tall { get { Win.RECT r; return Win.Taskbar(out r) ? Math.Max(BH, (r.B - r.T) / Unit) : 48; } }
  static double Unit { get { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96.0; } }
  public static double High(Settings s) { return BH + Math.Max(0, Math.Min(1, s.barTall)) * (Tall - BH); }
  public Bar(App a) {
    app = a; Title = App.Name; Icon = a.Picture; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Transparent; Height = BH; Width = 260; Top = 1; Left = 0; UseLayoutRounding = true;
    g = new Grid { Background = Ui.Film, Cursor = Cursors.SizeAll }; foreach (int star in new[] { 0, 1, 1, 0, 0, 0, 0, 0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = star == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
    Action<UIElement, int> put = (e, col) => { Grid.SetColumn(e, col); g.Children.Add(e); };
    lamp = new Border { Padding = new Thickness(13, 0, 3, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = dot }; lamp.MouseLeftButtonDown += (s, e) => { e.Handled = true; app.Refresh(true); }; put(lamp, 0);
    put(Ui.Glow(left), 1); put(Ui.Glow(reel), 2); reel.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (app.D.reels.Count > 0) { app.Index = (app.Index + 1) % app.D.reels.Count; Fill(); } };
    var bell = new Grid { Margin = new Thickness(5, 0, 0, 0) }; bell.Children.Add(Ui.GBtn("bell", 19, "Notifications", () => { if (app.CloseNames()) return; if (pop.IsOpen) { pop.IsOpen = false; return; } if (!app.OpenNames(bell, false)) List(); })); outside = new Outside(notes, bell, () => pop.IsOpen = false);
    List = () => { notes.Signed = app.Set.names; notes.Open(app.D, app.ReadTo); app.MarkRead(); pop.IsOpen = true; outside.Watch(true); };
    if (Names.Ready) notes.More = () => { pop.IsOpen = false; app.OpenNames(bell, true); };
    badge = new Border { Background = Ui.Red, CornerRadius = new CornerRadius(6.5), MinWidth = 13, Height = 13, Padding = new Thickness(3, 0, 3, 1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, -2, 0), Child = badgeText, IsHitTestVisible = false }; badgeText.HorizontalAlignment = HorizontalAlignment.Center; bell.Children.Add(badge);
    put(bell, 3); pin = Ui.GBtn("pin", 19, "", () => { app.Set.barPin = !app.Set.barPin; app.Save(); Pin(); }); pin.Margin = new Thickness(5, 0, 0, 0); put(pin, 4); Pin(); var card = Ui.GBtn("card", 19, "Back to card", () => app.Mode(false)); card.Margin = new Thickness(5, 0, 0, 0); put(card, 5); var x = Ui.GBtn("close", 19, "Hide (the icon near the clock brings it back)", () => app.Away()); x.Margin = new Thickness(5, 0, 0, 0); hide = x; put(x, 6); put(new Border { Width = 12 }, 7);
    foreach (bool l in new[] { true, false }) { var mark = new Border { Width = 2, Height = 11, CornerRadius = new CornerRadius(1), Background = Ui.GFaint, IsHitTestVisible = false, Margin = new Thickness(4, 0, 4, 0), HorizontalAlignment = l ? HorizontalAlignment.Left : HorizontalAlignment.Right }; Grid.SetColumnSpan(mark, 8); g.Children.Add(mark); var e = End(l); Grid.SetColumnSpan(e, 8); g.Children.Add(e); }
    g.LayoutTransform = size; all0.Children.Add(g); pop.Child = notes; pop.PlacementTarget = all0; pop.Closed += (s, e) => outside.Watch(false); all0.Children.Add(pop);
    opts = new Options(a); optPop.Child = opts; optPop.PlacementTarget = all0; all0.Children.Add(optPop); optsOut = new Outside(opts, all0, () => optPop.IsOpen = false); optPop.Closed += (s, e) => { optsOut.Watch(false); app.Save(); };
    MouseRightButtonUp += (s, e) => { e.Handled = true; bool on = !optPop.IsOpen; app.CloseNames(); pop.IsOpen = false; if (on) opts.Sync(); optPop.IsOpen = on; optsOut.Watch(on); };
    MouseWheel += (s, e) => { if (optPop.IsOpen) { opts.Step(e.Delta > 0 ? 1 : -1); return; } if (pop.IsOpen || Ui.Now() - lastWheel < 180) return; lastWheel = Ui.Now(); Step(e.Delta < 0 ? 1 : -1); };
    g.MouseLeftButtonDown += (s, e) => { drag = true; x0 = MouseX(); r0 = Here(); pop.IsOpen = optPop.IsOpen = false; moved = false; g.CaptureMouse(); };
    g.MouseMove += (s, e) => { if (drag && (moved || Math.Abs(MouseX() - x0) > 3 || (System.Windows.Forms.Cursor.Position.Y / Dpi > SystemParameters.PrimaryScreenHeight / 2) != app.Set.barLow)) { moved = true; Shift(MouseX() - x0, System.Windows.Forms.Cursor.Position.Y / Dpi); } };
    g.LostMouseCapture += (s, e) => { if (drag) { drag = false; if (moved) Settle(); app.Save(); } }; g.MouseLeftButtonUp += (s, e) => g.ReleaseMouseCapture();
    Content = all0; Closing += (s, e) => { if (!app.Quitting) { e.Cancel = true; app.Away(); } }; SizeChanged += (s, e) => { pop.HorizontalOffset = ActualWidth - 470; optPop.HorizontalOffset = ActualWidth - 234; };
    SourceInitialized += (s, e) => { Win.ExStyle(this, Win.NOACTIVATE | Win.TOOL); Win.Round(this); Win.Frost(this); };
    Head.Listen(() => Scan()); edge.Tick += (s, e) => Edge(); slide.Tick += (s, e) => Slid();
    keep.Tick += (s, e) => { if (IsVisible && !slide.IsEnabled && app.Set.barLow && Win.UnderTaskbar(Win.H(this))) Win.SetWindowPos(Win.H(this), new IntPtr(-1), 0, 0, 0, 0, 0x13); };
  }
  readonly Border pin; void Pin() { bool on = app.Set.barPin; last = Ui.Now(); pin.Background = on ? Ui.GInk : Ui.GPlate; ((Shape)pin.Child).Stroke = on ? Ui.GBack : Ui.GInk; pin.ToolTip = on ? "Pinned: stays here" : "Not pinned: hides after a moment, comes back when the mouse goes there"; }
  // Pin off, or no room in this program's title bar: the row slides out at the screen edge. The mouse at the edge where it was, or resting on its place, brings it back.
  bool tucked, tight, full; double last, rest, looked; string strip = ""; Win.RECT box; readonly DispatcherTimer edge = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }, slide = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(12) }; double from; bool into;
  public bool Tucked { get { return tucked; } }
  int Wide { get { return (int)Math.Round(SystemParameters.PrimaryScreenWidth * Dpi); } } int Tief { get { return (int)Math.Round(SystemParameters.PrimaryScreenHeight * Dpi); } }
  static System.Drawing.Point Mouse2() { return System.Windows.Forms.Cursor.Position; }
  void Edge() {
    if (!app.Set.bar || full) return; Scan();
    double now = Ui.Now(); var p = Mouse2(); bool low = app.Set.barLow, inX = p.X >= box.L && p.X < box.R, over = inX && (low ? p.Y >= box.T : p.Y >= 0 && p.Y <= box.B), held = (Win.GetAsyncKeyState(1) & 0x8000) != 0;
    if (!tucked) { if (over || (app.Set.barPin && !tight) || pop.IsOpen || optPop.IsOpen || drag || pull || app.NamesOpen) last = now; else if (now - last > (app.Set.barPin ? 600 : 3000)) Tuck(); return; }
    if (app.Set.barPin && !tight) { Reveal(); return; } if (!over || held) { rest = 0; return; } if (rest == 0) rest = now; if (now - rest >= ((low ? p.Y >= Tief - 2 : p.Y <= 1) ? 100 : 500)) Reveal();
  }
  // Another program lies in the strip: the free space it had last time is used at once, then it is looked at again.
  readonly Dictionary<string, List<int[]>> known = new Dictionary<string, List<int[]>>();
  void Scan() {
    if (!app.Set.bar || app.Set.barLow || !app.Set.barAuto || full || drag || pull || !(IsVisible || tucked)) return; var l = Head.Over(Wide, (int)(24 * Dpi)); var key = Head.Key(l); if (key == strip) return;
    List<int[]> g; if (known.TryGetValue(key, out g)) { strip = key; gaps = g; Place(); } Watch();
  }
  public void Auto() { gaps = null; strip = ""; tight = false; last = Ui.Now(); if (!(IsVisible || tucked)) return; Place(); Watch(); }
  void Tuck() { if (tucked) return; tucked = true; rest = 0; Glide(false); }
  public void Reveal() { last = Ui.Now(); if (!tucked) return; tucked = false; if (full) return; slide.Stop(); Place(); Glide(true); }
  // A second screen right behind the edge would show the row sliding: there it only disappears.
  void Glide(bool on) {
    into = on; from = Ui.Now(); bool low = app.Set.barLow; var c = new System.Drawing.Point((box.L + box.R) / 2, low ? Tief + 5 : -5); if (System.Windows.Forms.Screen.AllScreens.Any(z => z.Bounds.Contains(c))) from = 0;
    if (on) { Shove(from == 0 ? 0 : 1); Visibility = Visibility.Visible; Win.SetWindowPos(Win.H(this), new IntPtr(-1), 0, 0, 0, 0, 0x13); } slide.Start(); Slid();
  }
  void Slid() { double t = Math.Min(1, (Ui.Now() - from) / 170), e = 1 - (1 - t) * (1 - t); if (from != 0) Shove(into ? 1 - e : e); if (t < 1) return; slide.Stop(); if (into) Place(); else Visibility = Visibility.Hidden; }
  void Shove(double part) { int h = box.B - box.T, y = app.Set.barLow ? box.T + (int)((Tief - box.T + 2) * part) : box.T - (int)((box.B + 2) * part); Win.SetWindowPos(Win.H(this), IntPtr.Zero, box.L, y, box.R - box.L, h, 0x0214); }
  readonly DispatcherTimer keep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };      // only runs while the row sits in the taskbar
  double Here() { return SystemParameters.PrimaryScreenWidth - Left - ActualWidth; }      // where the right end is now
  double Dpi { get { var s = PresentationSource.FromVisual(this); return s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; } }
  double MouseX() { return System.Windows.Forms.Cursor.Position.X / Dpi; }
  // One end of the row: dragging it changes the width, the other end stays where it is.
  Thumb End(bool l) {
    var f = new FrameworkElementFactory(typeof(Border)); f.SetValue(Border.BackgroundProperty, Brushes.Transparent);
    var t = new Thumb { Width = 9, HorizontalAlignment = l ? HorizontalAlignment.Left : HorizontalAlignment.Right, Cursor = Cursors.SizeWE, ToolTip = "Drag to change the width", Template = new ControlTemplate(typeof(Thumb)) { VisualTree = f } };
    t.DragStarted += (s, e) => { pull = true; x0 = MouseX(); r0 = Here(); w0 = ActualWidth; };
    t.DragDelta += (s, e) => Stretch(l, MouseX() - x0);
    t.DragCompleted += (s, e) => { pull = false; Place(); app.Save(); }; return t;
  }
  void Shift(double dx, double y) { app.Set.barRight = r0 - dx; bool b = y > SystemParameters.PrimaryScreenHeight / 2; if (b != app.Set.barLow) { gaps = null; strip = ""; tight = false; } app.Set.barLow = b; Place(); if (gaps == null) Watch(); }
  void Stretch(bool l, double d) { double right = SystemParameters.PrimaryScreenWidth - r0, w = Math.Max(floor, Math.Min(most, Math.Min(l ? right : w0 + r0, l ? w0 - d : w0 + d))); app.Set.barWidth = w; if (!l) app.Set.barRight = r0 - (w - w0); Place(); }
  double Least() { g.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); double w = Math.Ceiling(g.DesiredSize.Width) + 2; g.InvalidateMeasure(); return w; }      // everything still fits
  void Step(int d) { app.Index = Math.Max(0, Math.Min(app.D.reels.Count - 1, app.Index + d)); Fill(); }
  // In the taskbar the row may be as high as the taskbar; what is on it grows with it, only less.
  public void Place() {
    bool low = app.Set.barLow; double k = Dpi, high = SystemParameters.PrimaryScreenHeight, y = 1, h = low ? High(app.Set) : BH; size.ScaleX = size.ScaleY = 1 + (h / BH - 1) * .42;
    double all = SystemParameters.PrimaryScreenWidth, w = Math.Min(all, Wish()); app.Set.barRight = Math.Max(0, Math.Min(all - w, app.Set.barRight)); double x = all - app.Set.barRight - w; if (!app.Set.barAuto) tight = false; else if (!drag && !pull) { if (low) { tight = false; Fit(k, ref x, ref w); } else Slot(k, ref x, ref w); } Room(w);
    pop.Placement = optPop.Placement = low ? PlacementMode.Top : PlacementMode.Bottom; pop.VerticalOffset = optPop.VerticalOffset = low ? -7 : 7; keep.IsEnabled = low && IsVisible; int px = (int)Math.Round(h * k), py = (int)Math.Round(k);
    if (low) { Win.RECT t; if (Win.Taskbar(out t) && t.T / k < high - BH && t.T / k > high / 2) { px = Math.Min(px, t.B - t.T); py = app.Set.barSit == 0 ? t.T : app.Set.barSit == 2 ? t.B - px : (t.T + t.B - px) / 2; } else py = (int)Math.Round(high * k) - px; }     // a taskbar that hides itself: at the bottom edge of the screen
    int a = (int)Math.Round(x * k), b = (int)Math.Round((x + w) * k); box = new Win.RECT { L = a, T = py, R = b, B = py + px }; if (slide.IsEnabled) return;
    y = py / k; if (Win.H(this) == IntPtr.Zero || !IsVisible) { Width = w; Height = h; Left = x; Top = y; return; }
    Win.SetWindowPos(Win.H(this), IntPtr.Zero, a, py, b - a, px, 0x0214);     // place and size in one step, so the other end does not shake
  }
  // In the taskbar the row takes only free space: more programs = narrower, fewer = back to the place and width he set (those stay saved as they are).
  List<int[]> gaps; bool pull, asking;
  double[] Gap(double k, double x, double w) {      // the free stretch where his place is, or the nearest one that is big enough
    double[] best = null; double top = double.NegativeInfinity; if (gaps != null) foreach (var q in gaps) { double a = q[0] / k + 5, b = q[1] / k - 5; if (b - a < floor) continue; double over = Math.Min(x + w, b) - Math.Max(x, a); if (over > top) { top = over; best = new[] { a, b }; } } return best;
  }
  void Fit(double k, ref double x, ref double w) {
    var f = Gap(k, x, w); if (f == null) { if (gaps != null && gaps.Count > 0) { x += w - floor; w = floor; } return; } double l = Math.Max(x, f[0]), r = Math.Min(x + w, f[1]);
    if (r - l < floor) { if (x + w / 2 > (f[0] + f[1]) / 2) { r = Math.Max(r, f[0] + floor); r = Math.Min(r, f[1]); l = r - floor; } else { l = Math.Min(l, f[1] - floor); l = Math.Max(l, f[0]); r = l + floor; } } x = l; w = r - l;
  }
  // In a title bar: the free spot he put it on, or the nearest one; the row gets narrower to fit there. No spot at all: it hides instead of covering something.
  void Slot(double k, ref double x, ref double w) {
    tight = false; if (gaps == null) return; double top = double.NegativeInfinity, nx = 0, nw = 0; foreach (var q in gaps) { double a = q[0] / k + (q[0] > 0 ? 5 : 0), b = q[1] / k - 5; if (b - a < floor) continue; double v = Math.Min(w, b - a), at = Math.Max(a, Math.Min(b - v, x + w - v)), mid = x + w / 2, score = -Math.Max(0, Math.Max(a - mid, mid - b)); if (score > top) { top = score; nx = at; nw = v; } }
    if (nw > 0) { x = nx; w = nw; } else { tight = true; x += w - floor; w = floor; }
  }
  // Let go over the icons: it slides to the free space beside them, as wide as before if there is room, and that is his new place.
  void Settle() {
    if (!app.Set.barAuto) return; if (!app.Set.barLow) { Place(); Watch(); return; } double all = SystemParameters.PrimaryScreenWidth, w = Wish(), x = all - app.Set.barRight - w; var f = Gap(Dpi, x, w); if (f != null) { x = f[1] - f[0] < w ? f[1] - w : Math.Max(f[0], Math.Min(f[1] - w, x)); app.Set.barRight = Math.Max(0, all - x - w); } Place();
  }
  void Watch() {
    if (asking || !app.Set.barAuto || !(IsVisible || tucked) || full) return; asking = true; looked = Ui.Now(); bool low = app.Set.barLow; int wide = Wide; double k = Dpi; var l = low ? null : Head.Over(wide, (int)(24 * k)); var was = strip; var key = low ? "" : Head.Key(l); if (!low) strip = key;
    Task.Factory.StartNew(() => low ? Shelf.Gaps() : Head.Gaps(l, wide, k)).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => {
      asking = false; var n = r.Result; if (!low && n != null) { if (known.Count > 40) known.Clear(); known[key] = n; } if (!low && app.Set.barAuto && !app.Set.barLow && Head.Key(Head.Over(wide, (int)(24 * k))) != key) { Scan(); return; } /* another program came to the front meanwhile */ if (!app.Set.barAuto || (!low && key != strip) || low != app.Set.barLow || (n == null && (low || was == strip)) || (n != null && gaps != null && n.Count == gaps.Count && n.Zip(gaps, (a, b) => a[0] == b[0] && a[1] == b[1]).All(s => s))) return; gaps = n; if ((IsVisible || tucked) && !drag && !pull) Place();
    })));
  }
  // The taskbar or the screen got another size in Windows' settings: the row follows.
  void Follow() { if (app.Set.barLow || Ui.Now() - looked > 900) Watch(); if (!app.Set.barLow || drag || pull) return; Win.RECT t; Win.Taskbar(out t); var s = t.L + " " + t.T + " " + t.R + " " + t.B + " " + Dpi; if (s == bench) return; bench = s; Place(); }
  public Rect Spot { get { var g = all0; double y = app.Set.barLow ? -467 : g.ActualHeight + 7; return new Rect(g.PointToScreen(new Point(g.ActualWidth - 470, y)), g.PointToScreen(new Point(g.ActualWidth, y + 460))); } }     // where the list opens, on the screen
  public void Open(bool on) { slide.Stop(); tucked = false; last = Ui.Now(); edge.IsEnabled = on; if (on) { Show(); Place(); } else { pop.IsOpen = optPop.IsOpen = false; keep.Stop(); Hide(); } }
  // What the row shows only when there is room, most important first.
  readonly List<UIElement[]> more = new List<UIElement[]>(); UIElement hide;
  static StackPanel Item(StackPanel to, string icon, string text, string tip, string small = null) {
    var p = new StackPanel { Orientation = Orientation.Horizontal, ToolTip = tip, Background = Brushes.Transparent, Margin = new Thickness(5, 0, 5, 0) }; var i = Ui.Icon(icon, 14, Ui.GInk); i.Margin = new Thickness(1, 0, 5, 0); p.Children.Add(i);
    var t = Ui.T(text, 12.5, Ui.GInk, true); t.Margin = new Thickness(0, 0, 0, 1); p.Children.Add(t);
    if (small != null) { var s = Ui.T(small, 10.5, Ui.GSoft); s.Margin = new Thickness(5, 0, 0, 0); p.Children.Add(s); }
    to.Children.Add(p); return p;
  }
  UIElement Arrow(string i, int d) { var b = new Border { Width = 18, Height = 22, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = Ui.Icon(i, 10, Ui.GInk), ToolTip = d < 0 ? "Newer reel" : "Older reel" }; b.MouseLeftButtonDown += (s, e) => { e.Handled = true; Step(d); }; return b; }
  // Shows as much as fits into this width; the two middle parts share the space by what they need.
  double floor, most; double Wish() {     // the width he set. floor: only what is always there; most: everything is there, wider makes no sense
    foreach (var m in more) foreach (var e in m) e.Visibility = Visibility.Visible; most = Least(); foreach (var m in more) foreach (var e in m) e.Visibility = Visibility.Collapsed; floor = Least(); return Math.Min(most, app.Set.barWidth > 0 ? Math.Max(floor, app.Set.barWidth) : floor + 30);
  }
  void Room(double w) {
    foreach (var m in more) { foreach (var e in m) e.Visibility = Visibility.Visible; if (Least() > w) { foreach (var e in m) e.Visibility = Visibility.Collapsed; break; } }
    Least(); g.ColumnDefinitions[1].Width = new GridLength(Math.Max(1, left.DesiredSize.Width), GridUnitType.Star); g.ColumnDefinitions[2].Width = new GridLength(Math.Max(1, reel.DesiredSize.Width), GridUnitType.Star);
  }
  public void Fill() {
    var d = app.D; var l = App.Latest(d); left.Children.Clear(); reel.Children.Clear(); more.Clear();
    Item(left, "person", Ui.N(d.followers), "Followers" + (l == null ? "" : ": " + l.Item1 + " " + l.Item2)); var won = l == null ? null : Item(left, "follow", l.Item1, "New followers", l.Item2);
    if (d.reels.Count > 0) {
      int i = Math.Min(app.Index, d.reels.Count - 1); var r = d.reels[i]; var a = Arrow("left", -1); var b = Arrow("right", 1); reel.Children.Add(a);
      foreach (var s in App.Stats(r)) { bool v = s.Item1 == "views"; var e = Item(reel, s.Item1, Ui.N(s.Item2), char.ToUpper(s.Item1[0]) + s.Item1.Substring(1) + ": " + r.title + "\nClick or turn the wheel for the next reel", v ? (i + 1) + "/" + d.reels.Count : null); if (!v) more.Add(new UIElement[] { e }); }
      reel.Children.Add(b); more.Add(new[] { a, b });
    }
    more.Add(new[] { hide }); if (won != null) more.Add(new UIElement[] { won });
    if (pop.IsOpen) { notes.Fill(d); app.MarkRead(); }
    if (IsVisible || tucked) Place(); Tick();
  }
  public void Tick() {
    int u = app.Unread; badge.Visibility = u > 0 ? Visibility.Visible : Visibility.Collapsed; badgeText.Text = u > 99 ? "99+" : u.ToString(); lamp.ToolTip = app.Status() + " · refresh now"; dot.Fill = app.StatusColour();
    if (!app.Set.bar || Win.H(this) == IntPtr.Zero) return;
    var m = PresentationSource.FromVisual(this); if (m == null) return; var t = m.CompositionTarget.TransformToDevice;
    full = Win.FullScreen((int)(SystemParameters.PrimaryScreenWidth * t.M11), (int)(SystemParameters.PrimaryScreenHeight * t.M22));
    Follow(); if (full) { pop.IsOpen = optPop.IsOpen = false; app.CloseNames(); }
    if (full) { slide.Stop(); Visibility = Visibility.Hidden; } else if (!tucked) Visibility = Visibility.Visible; if (!full && !tucked && !pop.IsOpen && !optPop.IsOpen) Win.SetWindowPos(Win.H(this), new IntPtr(-1), 0, 0, 0, 0, 0x13);     // stay above, never take the keyboard
  }
}

// Instagram's own notifications page (names, pictures, reels), dressed by src\look.js as the widget's own list and put exactly where that list opens. The person signs in there on Instagram's page; the widget never reads that page or the password,
// it only looks at the page's address and look.js hides its bars and buttons and switches off clicks. The page stays loaded while the panel is closed (asleep: no scripts, no traffic), so the bell shows it at once; each opening loads a fresh copy unseen and swaps it in. Needs Microsoft's two WebView2 files (own web folder, or the ones in Office); without them the list with numbers stays.
class Names : Window {
  public static readonly string Dir = Find(); const string Url = "https://www.instagram.com/notifications/"; const double HEAD = 38;
  static bool Has(string d) { return File.Exists(Path.Combine(d, "Microsoft.Web.WebView2.Core.dll")) && File.Exists(Path.Combine(d, "WebView2Loader.dll")); }
  static string Find() { var own = Path.Combine(App.Root, "web"); return Has(own) ? own : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft Office\root\Office16\ADDINS\Microsoft Power Query for Excel Integrated\bin"); }     // Office has them too: used where they are, never copied
  public static bool Ready { get { return Has(Dir); } }
  class View { public object c; public string at = ""; public bool ok; public int waited, pics; }
  readonly App app; Action list; readonly TextBlock where = Ui.T("Opening…", 12.5, Ui.Ink, true); Outside outside; readonly DockPanel head; Rect spot, big; View cur, next; object env; bool gone, open, login, bare, direct, making, looking, redo; double zoom = 1, born, hold; static double refused; public static bool Held { get { return Ui.Now() < refused; } } int run, waited, tries, again; static Process web; const double OFF = -12000; readonly TextBlock wait = Ui.T("Opening…", 14, Ui.Ink, true); readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; public string At { get { return cur == null ? "" : cur.at; } } public bool Opened { get { return open; } } FrameworkElement body;
  // Sign-in and security-code pages stay open when he clicks elsewhere (password manager, code from another window).
  public static bool SignIn(string u) { Uri x; if (!Uri.TryCreate(u, UriKind.Absolute, out x) || x.Scheme == "about") return false; if (x.Host != "www.instagram.com") return true; var p = x.AbsolutePath; return p.StartsWith("/accounts/") || p.StartsWith("/challenge") || p.StartsWith("/auth_platform") || p.StartsWith("/two_factor") || p.StartsWith("/consent"); }
  public Names(App a) {
    app = a; Title = "Instagram notifications"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Background = Ui.B("#F4F6F4"); UseLayoutRounding = true;
    var g = new DockPanel { LastChildFill = true, Background = Background }; body = g; var h = head = new DockPanel { Height = HEAD }; DockPanel.SetDock(h, Dock.Top); g.Children.Add(h);
    var bs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) }; DockPanel.SetDock(bs, Dock.Right); h.Children.Add(bs);
    bs.Children.Add(Ui.Btn("bell", 24, "Notifications", () => Go())); bs.Children.Add(Ui.Btn("bar", 24, "List with numbers", () => { Park(); list(); })); bs.Children.Add(Ui.Btn("close", 24, "Close", () => Park()));
    where.Margin = new Thickness(14, 0, 0, 0); h.Children.Add(where); var under = new Grid(); wait.HorizontalAlignment = HorizontalAlignment.Left; wait.VerticalAlignment = VerticalAlignment.Top; wait.Margin = new Thickness(16, 12, 16, 0); wait.TextWrapping = TextWrapping.Wrap; under.Children.Add(wait); g.Children.Add(under); Content = g; watch.Tick += (s, e) => Look();
    SourceInitialized += (s, e) => { Win.ExStyle(this, Win.TOOL); Win.Round(this); };
    SizeChanged += (s, e) => Fit();
    Closing += (s, e) => { if (!gone && !app.Quitting) { e.Cancel = true; Park(); } };
    Closed += (s, e) => { gone = true; run++; watch.Stop(); if (outside != null) outside.Watch(false); End(ref next); End(ref cur); };
  }
  void Place(FrameworkElement bell, Rect place, double size) {
    var m = PresentationSource.FromVisual(bell).CompositionTarget.TransformFromDevice; Point p = m.Transform(bell.PointToScreen(new Point(bell.ActualWidth, bell.ActualHeight))), q = m.Transform(bell.PointToScreen(new Point(0, 0)));
    var w = SystemParameters.WorkArea; spot = new Rect(m.Transform(place.TopLeft), m.Transform(place.BottomRight)); spot.X = Math.Max(4, spot.X); zoom = .9 * size; double W = 430, H = Math.Min(660, w.Height - 40), x = Math.Max(w.Left + 8, Math.Min(w.Right - W - 8, p.X - W + 60));
    double y = p.Y + 8 + H <= w.Bottom ? p.Y + 8 : q.Y - 8 - H >= w.Top ? q.Y - 8 - H : Math.Max(w.Top + 8, w.Bottom - H - 8); if (y < q.Y && y + H > q.Y) x = Math.Max(w.Left + 8, q.X - W - 12);     // never over the bell
    big = new Rect(x, y, W, H);
  }
  // Loads the page outside the screen, without taking the keyboard.
  public void Prepare(FrameworkElement at, Rect place, double size) { Place(at, place, size); Lay(true); ShowActivated = false; Show(); Begin(); }
  public void Open(FrameworkElement bell, Rect place, double size, Action back, bool unread) {
    list = back; open = true; tries = 0; Place(bell, place, size); if (outside != null) outside.Watch(false); outside = new Outside(body, bell, () => { if (!SignIn(At)) Park(); });
    Lay(app.Set.names && !SignIn(At)); ShowActivated = !bare; if (cur != null && cur.ok) Wake(); Show(); Fit(); outside.Watch(true);
    if (cur == null) { if (!making) Begin(); } else if (cur.ok && !Held && Ui.Now() >= hold && Ui.Now() - born > (unread ? 5000 : 60000)) Fresh();     // pressing again and again does not ask Instagram again and again
    if (!bare && cur != null) Focus2();
  }
  // Something new arrived while the panel is open: a fresh copy is loaded at once and swapped in. Never by the clock: only for a real new notification, at most every 20 seconds and only while somebody uses this PC.
  bool due; double news, asked; int missed;
  public void News(double ts) { if (open && ts > news) { news = ts; due = true; missed = 0; Auto(); } }
  public void Auto() { if (!due || !open || cur == null || !cur.ok || next != null || making || Held || Ui.Now() < hold || Ui.Now() - asked < 20000 || Win.Idle() > 120000) return; Fresh(); }
  // Closed for the eye only: the page stays, asleep. A page that is still loading finishes outside the screen.
  public void Park() {
    if (!open) return; open = false; outside.Watch(false); if (redo) { Redo(); return; }
    if (!app.Set.names || SignIn(At)) { Discard(); return; } Lay(true); if (cur != null && cur.ok && next == null && !making) Rest();
  }
  public void Discard() { if (gone) return; gone = true; open = false; Close(); }
  public bool Differs(bool d) { return env != null && d != direct; }
  public void Redo() { if (open) { redo = true; return; } Discard(); app.Preload(); }
  // The list looks like the widget's own (no strip, same place); a sign-in page gets a strip with its address and more room.
  void Lay(bool b) { bare = b; head.Visibility = b ? Visibility.Collapsed : Visibility.Visible; var q = b ? spot : big; Left = open ? q.X : OFF; Top = q.Y; Width = q.Width; Height = q.Height; }
  static Microsoft.Web.WebView2.Core.CoreWebView2Controller Ctl(View v) { return (Microsoft.Web.WebView2.Core.CoreWebView2Controller)v.c; }
  void Fit() { if (cur != null) Fit(cur, 0); if (next != null) Fit(next, 1); }
  void Fit(View v, int side) {      // the copy that is loading lies beside the visible part of the panel
    var c = Ctl(v); Win.RECT r; Win.GetClientRect(Win.H(this), out r); int top = bare ? 0 : (int)Math.Ceiling(HEAD * PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M22);
    c.Bounds = new System.Drawing.Rectangle(side * (r.R + 20), top, r.R, Math.Max(1, r.B - top)); double z = bare ? zoom : 1; if (Math.Abs(c.ZoomFactor - z) > .001) c.ZoomFactor = z;
  }
  void Wake() { Ctl(cur).IsVisible = true; }
  async void Rest() {
    watch.Stop(); var v = cur; if (v == null) return; var c = Ctl(v);
    try {
      await c.CoreWebView2.ExecuteScriptAsync("for(const e of [document.scrollingElement,...document.querySelectorAll('div,main,section')])if(e&&e.scrollTop)e.scrollTop=0"); if (gone || open || v != cur || next != null || making) return;
      Hide(); c.IsVisible = false; await c.CoreWebView2.TrySuspendAsync();
    } catch (Exception x) { App.Log(x); if (!gone && !open && v == cur) Hide(); }     // awake or asleep, the page stays
  }
  void Fail(Exception x) { App.Log(x); if (gone) return; bool seen = open; Discard(); if (seen) list(); }
  // Everything that touches Microsoft's file is in methods of its own, so the widget runs without it.
  async void Begin() {
    int me = ++run; waited = again = 0; making = true; watch.Start();
    try {
      bool? d = await Task.Factory.StartNew(() => ProxyGone()); if (gone || me != run) return; direct = d ?? true;
      try { Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(Dir); } catch (InvalidOperationException) { }     // already loaded by an earlier look
      env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, Path.Combine(App.Root, "data", "web"), new Microsoft.Web.WebView2.Core.CoreWebView2EnvironmentOptions(direct ? "--no-proxy-server" : null)); if (gone || me != run) return;
      var v = await Make(me); if (v == null) return; making = false; cur = v; Fit(); Go(); if (!bare && open) Focus2();
    } catch (Exception x) { if (gone || me != run) return; making = false; if (tries < 2) { App.Log(x); Again(); } else Fail(x); }
  }
  async Task<View> Make(int me) {
    var c = await ((Microsoft.Web.WebView2.Core.CoreWebView2Environment)env).CreateCoreWebView2ControllerAsync(Win.H(this)); if (gone || me != run) { c.Close(); return null; }
    var o = new View { c = c }; c.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 0xF4, 0xF6, 0xF4); c.IsVisible = false;
    var v = c.CoreWebView2; try { web = Process.GetProcessById((int)v.BrowserProcessId); } catch { } v.Settings.AreDevToolsEnabled = false; v.Settings.IsStatusBarEnabled = false; v.Settings.IsZoomControlEnabled = false; v.Profile.PreferredColorScheme = Microsoft.Web.WebView2.Core.CoreWebView2PreferredColorScheme.Light;
    v.SourceChanged += (s, e) => Moved(o, v.Source); v.ContentLoading += (s, e) => { if (!e.IsErrorPage) c.IsVisible = true; };      // until then the word Opening is seen, never an empty sheet
    v.NavigationCompleted += (s, e) => {
      if (e.IsSuccess || e.WebErrorStatus == Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.OperationCanceled || o.ok || gone) return; int code = e.HttpStatusCode;
      if (o == next) { Dispatcher.BeginInvoke(new Action(() => { if (o == next) Stale(code); })); return; } if (o != cur) return;
      if (code >= 400) { Dispatcher.BeginInvoke(new Action(() => { if (o == cur) { refused = Ui.Now() + 600000; Fail(new Exception("Instagram answered " + code)); } })); return; } /* a refusal is never asked again */ c.IsVisible = false; wait.Text = "No connection yet, trying again…"; again = 10; };
    v.ProcessFailed += (s, e) => { var k = e.ProcessFailedKind; if (k == Microsoft.Web.WebView2.Core.CoreWebView2ProcessFailedKind.BrowserProcessExited || k == Microsoft.Web.WebView2.Core.CoreWebView2ProcessFailedKind.RenderProcessExited) Dispatcher.BeginInvoke(new Action(() => { if (gone) return; if (o == next) Stale(0); else if (o == cur) { if (open) Again(); else { Discard(); app.Lost(); } } })); };
    await v.AddScriptToExecuteOnDocumentCreatedAsync(File.ReadAllText(Path.Combine(App.Root, "src", "look.js"))); if (gone || me != run) { c.Close(); return null; }
    return o;
  }
  // A fresh copy loads unseen while the kept one is on screen.
  async void Fresh() {
    if (next != null || making || env == null) return; int me = run; making = true; due = false; asked = Ui.Now();
    try { var v = await Make(me); if (v == null) return; making = false; next = v; Fit(); Ctl(v).CoreWebView2.Navigate(Url); watch.Start(); }
    catch (Exception x) { if (gone || me != run) return; making = false; App.Log(x); Stale(0); }
  }
  // The fresh copy did not come: the kept one stays. After a refusal Instagram is left alone for 10 minutes.
  void Stale(int code) { End(ref next); hold = Ui.Now() + 15000; if (code >= 400) refused = Ui.Now() + 600000; if (code >= 400) App.Log(new Exception("Instagram answered " + code)); if (!open) Rest(); else if (missed++ < 2) due = true; app.Recheck(); }
  void Swap() { var old = cur; cur = next; next = null; born = Ui.Now(); Fit(); End(ref old); if (SignIn(cur.at)) { cur.ok = false; if (open) Moved(cur, cur.at); else Discard(); return; } if (!open) Rest(); else if (!due) app.MarkRead(); }
  // Windows can be told to ask an office server which proxy to use. Away from the office that server never answers and the browser waits 21 s before it connects directly by itself.
  // So: server silent = connect directly at once; server there = everything stays as the office set it.
  public static bool? ProxyGone() {
    try {
      const string K = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings"; string u = null;
      foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser }) using (var k = root.OpenSubKey(K)) if (string.IsNullOrEmpty(u) && k != null) u = k.GetValue("AutoConfigURL") as string;
      Uri x; if (!Uri.TryCreate(u, UriKind.Absolute, out x) || !x.Scheme.StartsWith("http")) return false;
      using (var c = new System.Net.Sockets.TcpClient()) { var w = c.BeginConnect(x.Host, x.Port, null, null); if (!w.AsyncWaitHandle.WaitOne(2000)) return true; try { c.EndConnect(w); return false; } catch { return null; } }      // null: no answer worth trusting, for example no network yet
    } catch { return false; }
  }
  // Until the list is on screen. look.js marks the page when it is; a page that stays silent is started afresh, and after three tries the list with numbers opens.
  async void Look() {
    if (gone) return; var n = next; int me = run;      // the time limits come first: they also catch a page that never answers
    if (n != null) { if (++n.waited > 130) { looking = false; Stale(0); return; } }
    else if (cur == null ? making : !cur.ok) { if (cur != null && cur.at.StartsWith("http") && !cur.at.StartsWith("https://www.instagram.com/notifications")) { waited = 0; if (!open) Discard(); return; }     // signing in, codes, questions: never disturbed
      if (++waited > 130) { looking = false; Again(); return; } }
    if (looking) return; looking = true;
    try {
      if (n != null) {
        if (SignIn(n.at)) { Swap(); return; }
        if (!n.ok) n.ok = await Ask(n, "document.documentElement.classList.contains('aw-ok')"); if (!n.ok || n != next) return;
        if (++n.pics < 10 && !await Ask(n, "[...document.images].every(i=>i.complete||i.getBoundingClientRect().top>innerHeight)")) return;     // pictures first, so nothing blinks
        if (open && await Ask(cur, "document.documentElement.classList.contains('aw-moved')")) { n.waited = 0; return; }     // he is reading further down: not pulled away, the fresh one is taken when he scrolls up or closes
        if (n == next) Swap(); return;
      }
      if (cur == null || cur.ok) return;
      if (again > 0 && --again == 0) Go();
      var c = cur; if (await Ask(c, "document.documentElement.classList.contains('aw-ok')") && c == cur) { c.ok = true; born = Ui.Now(); tries = 0; wait.Text = "Opening…"; if (!open) Rest(); }
    } catch { } finally { if (me == run && (n == null || n == next || next == null)) looking = false; }
  }
  static async Task<bool> Ask(View v, string js) { return await Ctl(v).CoreWebView2.ExecuteScriptAsync(js) == "true"; }
  async void Again() {
    if (++tries > 2) { Fail(new Exception("Instagram's page did not open")); return; }
    int me = ++run; waited = 0; looking = false; making = true; wait.Text = "Trying again…"; End(ref next); End(ref cur);
    try { if (web != null && !web.WaitForExit(0)) { await Task.Delay(1500); if (!web.HasExited) web.Kill(); } } catch { } web = null;     // only the page's own hidden browser
    await Task.Delay(500); if (!gone && me == run) Begin();
  }
  void Focus2() { Activate(); Ctl(cur).MoveFocus(Microsoft.Web.WebView2.Core.CoreWebView2MoveFocusReason.Programmatic); }
  void Go() { if (cur != null) Ctl(cur).CoreWebView2.Navigate(Url); }
  static void End(ref View v) { var x = v; v = null; if (x != null) try { Ctl(x).Close(); } catch { } }
  void Moved(View v, string u) {
    v.at = u; if (v != cur) return; Uri x; if (!Uri.TryCreate(u, UriKind.Absolute, out x) || x.Scheme != "https") return; where.Text = x.Host.StartsWith("www.") ? x.Host.Substring(4) : x.Host;
    if (SignIn(u)) { login = true; v.ok = false; watch.Start(); if (bare && open) { Lay(false); Fit(); Focus2(); } return; }
    if (x.AbsolutePath == "/" && login) { login = false; Go(); return; }                      // Instagram opens its home page after signing in
    if (x.AbsolutePath.StartsWith("/notifications") && !app.Set.names) { app.Set.names = true; app.Save(); }
    if (x.AbsolutePath.StartsWith("/notifications") && !bare) { Lay(true); Fit(); }     // signed in: from now on the bell opens this page
  }
}

// Asks for the Instagram token once. Nothing is kept until Instagram has accepted it.
class LoginWindow : Window {
  readonly App app; readonly PasswordBox box = new PasswordBox { FontSize = 14, Padding = new Thickness(8, 7, 8, 7), BorderBrush = Ui.Faint, MaxLength = 2000 };
  readonly TextBlock say = Ui.T("", 13, Ui.Red); readonly StackPanel pick = new StackPanel(); readonly Button ok; string token;
  static Button B(string t, bool main) { return new Button { Content = t, FontFamily = Ui.Body, FontSize = 14, FontWeight = FontWeights.SemiBold, Padding = new Thickness(18, 7, 18, 8), Margin = new Thickness(0, 0, 10, 0), Foreground = main ? Brushes.White : Ui.Ink, Background = main ? Ui.Ink : Ui.B("#E3E8E3"), BorderThickness = new Thickness(0), Cursor = Cursors.Hand }; }
  public LoginWindow(App a) {
    app = a; Title = App.Name; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Ui.B("#F1F4F1"); Topmost = true;
    Icon = App.Art("widget.ico");
    var p = new StackPanel { Margin = new Thickness(26, 22, 26, 24) }; Content = p; say.TextWrapping = TextWrapping.Wrap; say.Visibility = Visibility.Collapsed; say.Margin = new Thickness(0, 10, 0, 0);
    var h = Ui.T("Paste your Instagram token", 19, Ui.Ink, true); p.Children.Add(h);
    var s = Ui.T("It stays on this PC, encrypted, and goes only to Instagram.", 13, Ui.Soft); s.TextWrapping = TextWrapping.Wrap; s.Margin = new Thickness(0, 5, 0, 13); p.Children.Add(s);
    System.Windows.Automation.AutomationProperties.SetName(box, "Instagram token"); p.Children.Add(box); p.Children.Add(say); p.Children.Add(pick);
    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) }; ok = B("Save", true); ok.IsDefault = true; ok.Click += (o, e) => Try(); row.Children.Add(ok);
    var how = B("How to get a token", false); how.Click += (o, e) => { try { Process.Start(Path.Combine(App.Root, "READ ME FIRST.txt")); } catch { Tell("The file READ ME FIRST.txt is missing from the widget's folder."); } }; row.Children.Add(how); p.Children.Add(row);
    Loaded += (o, e) => { Activate(); box.Focus(); };
  }
  void Tell(string t) { say.Text = t; say.Visibility = t == "" ? Visibility.Collapsed : Visibility.Visible; }
  void Try() {
    var t = new string(box.Password.Where(c => !char.IsWhiteSpace(c) && c != '"' && c != '\'').ToArray()); int q = t.IndexOf("access_token="); if (q >= 0) t = t.Substring(q + 13).Split('&')[0];
    if (t.Length < 20 || !t.All(c => c < 128 && (char.IsLetterOrDigit(c) || "_-.|".IndexOf(c) >= 0))) { Tell("That does not look like a token. Copy it again, all of it."); return; }
    token = t; app.Set.account = null; Check();
  }
  void Check() {
    ok.IsEnabled = false; pick.Children.Clear(); ok.Content = "Checking…"; Tell("");
    app.TryToken(token, d => {
      ok.IsEnabled = true; ok.Content = "Save";
      if (d == null) Tell("The reader did not start. Extract the whole folder and try again; an antivirus may also be blocking node.exe.");
      else if (d.error == "") { DialogResult = true; }
      else if (d.error == "choose") { Tell("Which account?"); foreach (var x in d.choose) { var id = x.id; var b = B("@" + x.name, false); b.Margin = new Thickness(0, 8, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; b.Click += (o, e) => { app.Set.account = id; app.Save(); Check(); }; pick.Children.Add(b); } }
      else Tell(d.error == "token" ? "Instagram did not accept this token. It may be cut short or expired." : d.error == "account" ? "No Instagram business or creator account belongs to this token." : d.error == "permission" ? "This token is missing permissions. Make a new one and allow everything it asks for." : d.error == "limit" ? "Instagram says too many requests. Try again in half an hour." : d.error == "blocked" ? "This network blocks Instagram." : "Could not reach Instagram. Check the internet and try again.");
    });
  }
}

class App : Application {
  // The name and the pictures are part of the program (build.ps1 puts the pictures inside the exe): no setting or loose file changes them.
  public const string Name = "Autovynel Insta Widget";
  public static Stream ArtFile(string f) { return System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(f) ?? File.OpenRead(Path.Combine(Root, "assets", f)); }
  public static BitmapSource Art(string f) { using (var s = ArtFile(f)) return BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); }
  public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
  static readonly string SetFile = Path.Combine(Root, "data", "settings.json");
  static readonly string LoginFile = Path.Combine(Root, "data", "login.bin");
  static readonly Local Loc = ReadLocal(); public static bool Private { get { return !string.IsNullOrEmpty(Loc.tokenFile); } }
  static Local ReadLocal() { try { return new JavaScriptSerializer().Deserialize<Local>(File.ReadAllText(Path.Combine(Root, "local.json"))) ?? new Local(); } catch { return new Local(); } }
  static string Token() { try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(LoginFile), null, DataProtectionScope.CurrentUser)); } catch { return null; } }
  static void Keep(string t) { Directory.CreateDirectory(Path.Combine(Root, "data")); File.WriteAllBytes(LoginFile + ".tmp", ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser)); if (File.Exists(LoginFile)) File.Delete(LoginFile); File.Move(LoginFile + ".tmp", LoginFile); }
  readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
  public Data D = new Data(); public Settings Set = new Settings(); public int Index;
  Card card; Bar bar; bool busy, locked, helperFailed; double next, lastManual; DispatcherTimer tick;

  [STAThread] static void Main() {
    AppDomain.CurrentDomain.AssemblyResolve += (s, x) => { var f = Path.Combine(Names.Dir, new System.Reflection.AssemblyName(x.Name).Name + ".dll"); return File.Exists(f) ? System.Reflection.Assembly.UnsafeLoadFrom(f) : null; };     // Unsafe = also when Windows marked the file as downloaded (a zip from the internet)
    if (!File.Exists(Path.Combine(Root, "src", "reader.mjs"))) { MessageBox.Show("Extract the whole folder first, then open the widget from there.", Name); return; }
    string me = "Local\\InstagramWidget " + Root.ToLowerInvariant().Replace('\\', '/');     // one per folder
    bool first; var mutex = new Mutex(true, me, out first); var ev = new EventWaitHandle(false, EventResetMode.AutoReset, me + " show");
    var bye = new EventWaitHandle(false, EventResetMode.AutoReset, me + " quit");
    if (Environment.GetCommandLineArgs().Contains("--quit")) { if (!first) bye.Set(); return; }     // used by build.ps1
    if (!first) { ev.Set(); return; }                    // already open: bring that one forward
    var a = new App(); ThreadPool.RegisterWaitForSingleObject(ev, (s, t) => a.Dispatcher.BeginInvoke(new Action(a.Front)), null, -1, false);
    ThreadPool.RegisterWaitForSingleObject(bye, (s, t) => a.Dispatcher.BeginInvoke(new Action(a.Quit)), null, -1, false);
    a.ShutdownMode = ShutdownMode.OnExplicitShutdown; a.Run(); GC.KeepAlive(mutex);
  }
  protected override void OnStartup(StartupEventArgs e) {
    base.OnStartup(e);
    try { Set = js.Deserialize<Settings>(File.ReadAllText(SetFile)) ?? Set; } catch { }
    if (!(Set.scale >= .6 && Set.scale <= 1.7)) Set.scale = 1;
    Glass(Set.glass); try { FromState(); } catch { }
    DispatcherUnhandledException += (s, x) => { x.Handled = true; Log(x.Exception); };
    AppDomain.CurrentDomain.UnhandledException += (s, x) => Tidy();
    SessionEnding += (s, x) => { quitting = true; Tidy(); }; Exit += (s, x) => { if (tray != null) tray.Dispose(); Tidy(); };
    Microsoft.Win32.SystemEvents.SessionSwitch += (s, x) => Dispatcher.BeginInvoke(new Action(() => {
      if (x.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) { locked = true; CloseNames(); } else if (x.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) { locked = false; }
    }));
    Picture = Art("widget.ico"); Tray(); seen = Ui.Now();
    card = new Card(this); bar = new Bar(this); Mode(Set.bar);
    tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    tick.Tick += (s, x) => { if (names != null) names.Auto(); double now = Ui.Now(); if (now - seen > 20000) { CloseNames(); Later(15, Recheck); if (D.error != "limit") next = Math.Min(next, now + 3000); } seen = now;     // the PC slept: the panel closes, its page stays ready
      if (!away) { if (Set.bar) bar.Tick(); else card.Tick(); Sense(); } if (!busy && !locked && now >= next + (away ? 285000 : 0)) Refresh(false); };     // hidden: every 5 minutes is enough
    tick.Start(); if (!Private && Token() == null) Dispatcher.BeginInvoke(new Action(Login), DispatcherPriority.Background); else Refresh(false); Later(2, Preload);
  }
  public void Glass(int v) { Set.glass = Math.Max(1, Math.Min(100, v)); Ui.Film.Color = Color.FromArgb((byte)Math.Max(3, Math.Round(Set.glass * 2.55)), 0xE9, 0xEE, 0xE9); }     // never fully 0: Windows would let clicks fall through
  public void Auto() { if (Set.bar && !away) bar.Auto(); }
  public void Refit() { if (Set.bar && !away) bar.Place(); }
  // Dark or light letters, once a second from what the glass looks like now.
  bool sensing; void Sense() {
    if (sensing || away || locked || (names != null && names.Opened) || (!Set.bar && card.Covered) || (Set.bar && !bar.IsVisible)) return; var h = Win.H(Set.bar ? (Window)bar : card.glass); if (h == IntPtr.Zero) return; sensing = true;
    Task.Factory.StartNew(() => { try { return Eye.Look(h); } catch { return -1; } }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => { sensing = false; if (r.Result >= 0) Ui.Tone(r.Result); })));
  }
  Names names;
  public bool NamesOpen { get { return names != null && names.Opened; } }
  public bool CloseNames() { if (names == null || !names.Opened) return false; names.Park(); return true; }
  public bool OpenNames(FrameworkElement bell, bool asked) {     // Instagram's own notifications page: from the row in the list, and straight from the bell once he has signed in there
    if (!Names.Ready || (!asked && !Set.names)) return false;
    if (names == null && Names.Held) { if (asked) { if (Set.bar) bar.List(); else card.List(); } return false; }     // Instagram refused a moment ago: 10 minutes with the numbers list
    Pane().Open(bell, Set.bar ? bar.Spot : card.Spot, Set.bar ? 1 : Set.scale, () => { if (Set.bar) bar.List(); else card.List(); }, Unread > 0); MarkRead(); return true;
  }
  Names Pane() { if (names == null) { var n = names = new Names(this); n.Closed += (s, e) => { if (names == n) names = null; }; } return names; }
  // Loads the page once, unseen, so the bell opens it at once. Never on a timer: only when the widget starts and when the network it was loaded on has changed.
  public void Preload() {
    if (quitting || locked || names != null || !Names.Ready || Names.Held || !Set.names) return;
    try { Pane().Prepare(Set.bar ? (FrameworkElement)bar : card, Set.bar ? bar.Spot : card.Spot, Set.bar ? 1 : Set.scale); } catch (Exception x) { Log(x); if (names != null) names.Discard(); }
  }
  double lost; public void Lost() { if (Ui.Now() - lost < 3600000) return; lost = Ui.Now(); Later(5, Preload); }     // the browser itself fell over while asleep: loaded again, at most once an hour
  static void Later(double sec, Action a) { var w = new DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) }; w.Tick += (s, e) => { w.Stop(); a(); }; w.Start(); }
  // Office or home? If the way to the internet changed, the hidden browser has to be started again. Asks only the office server, never Instagram.
  public void Recheck() {
    if (names == null || quitting || !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return; var n = names;
    Task.Factory.StartNew(() => Names.ProxyGone()).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => { if (names == n && !quitting && r.Result.HasValue && n.Differs(r.Result.Value)) n.Redo(); })));
  }
  LoginWindow login;
  public void Login() { if (Private) return; if (login != null) { login.Activate(); return; } login = new LoginWindow(this); try { login.ShowDialog(); } finally { login = null; } }
  public void TryToken(string t, Action<Data> done) {     // waits for a running refresh, then reads with the new token; it is kept only if that worked
    if (busy) { var w = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; w.Tick += (s, e) => { if (!busy) { w.Stop(); TryToken(t, done); } }; w.Start(); return; }
    busy = true; string kept = t;
    Task.Factory.StartNew(() => RunReader(t, n => kept = n)).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => {
      busy = false; Data d = null; string o = r.IsFaulted ? null : r.Result; if (r.IsFaulted) Log(r.Exception);
      if (d == null && !string.IsNullOrWhiteSpace(o)) try { d = js.Deserialize<Data>(o); } catch { }
      if (d != null && d.error == "") { Keep(kept); Take(d, o); }
      done(d);
    })));
  }
  void Take(Data d, string o) {
    helperFailed = false; if (d.acct != D.acct) Index = 0; D = d; next = Ui.Now() + Math.Max(10, d.wait) * 1000;
    if (d.error == "") try { File.WriteAllText(Path.Combine(Root, "data", "last.json"), o); } catch (Exception x) { Log(x); }
    if (names != null && names.Opened && Unread > 0) names.News(D.notes.Max(n => n.ts));
    if (away) return; if (Set.bar) bar.Fill(); else card.Fill();
  }
  void FromState() {                                      // last real numbers, shown with their age until the first refresh lands
    var p = Path.Combine(Root, "data", "last.json"); if (File.Exists(p)) { D = js.Deserialize<Data>(File.ReadAllText(p)); D.error = ""; }
  }
  void Tidy() { try { if (bar != null) bar.Open(false); } catch { } }
  public static void Log(Exception x) { try { File.WriteAllText(Path.Combine(Root, "data", "error.txt"), DateTime.Now + " " + x); } catch { } }
  public void Save() { try { Directory.CreateDirectory(Path.Combine(Root, "data")); File.WriteAllText(SetFile, js.Serialize(Set)); } catch (Exception x) { Log(x); } }
  // x hides the widget; the icon near the clock brings it back and has Exit.
  System.Windows.Forms.NotifyIcon tray; bool away; double seen; public bool Quitting { get { return quitting; } } public ImageSource Picture;
  void Tray() {
    var m = new System.Windows.Forms.ContextMenuStrip(); m.Items.Add("Show", null, (s, e) => Front()); m.Items.Add("Hide", null, (s, e) => Away()); m.Items.Add(new System.Windows.Forms.ToolStripSeparator()); m.Items.Add("Exit", null, (s, e) => Quit());
    m.Opening += (s, e) => { m.Items[0].Enabled = away || !Set.bar || bar.Tucked; m.Items[1].Enabled = !away; };
    tray = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(ArtFile("widget.ico"), System.Windows.Forms.SystemInformation.SmallIconSize), Text = Name, ContextMenuStrip = m, Visible = true };
    tray.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) Front(); };
  }
  public void Away() { if (away) return; CloseNames(); away = true; if (Set.bar) bar.Open(false); else { card.ShowNotes(false); card.Hide(); } }
  void Back() { if (!away) return; away = false; if (Set.bar) { bar.Fill(); bar.Open(true); bar.Tick(); } else card.Fill(); if (Ui.Now() - D.ok > 15000 && D.error != "limit") next = Math.Min(next, Ui.Now()); }
  public void Mode(bool toBar) {
    away = false; CloseNames(); Set.bar = toBar; Save();
    if (toBar) { card.ShowNotes(false); card.Hide(); bar.Fill(); bar.Open(true); bar.Tick(); } else { bar.Open(false); card.Fill(); card.Show(); Dispatcher.BeginInvoke(new Action(() => { card.TopRight(); card.Activate(); }), DispatcherPriority.Background); }
  }
  void Front() { Back(); if (Set.bar) { bar.Reveal(); return; } card.WindowState = WindowState.Normal; card.Show(); bool t = card.Topmost; card.Topmost = true; card.Topmost = t; card.Activate(); }
  bool quitting; public void Quit() { if (quitting) return; quitting = true; if (tray != null) { tray.Visible = false; tray.Dispose(); } if (names != null) names.Discard(); Tidy(); Save(); Dispatcher.BeginInvoke(new Action(() => Shutdown())); }
  public double ReadTo { get { return Math.Max(Set.read, D.baseline); } }
  public int Unread { get { return D.notes.Count(n => n.ts > ReadTo); } }
  public void MarkRead() { Set.read = Math.Max(Set.read, D.notes.Count == 0 ? 0 : D.notes.Max(n => n.ts)); Save(); if (Set.bar) bar.Tick(); else card.Tick(); }
  public static Tuple<string, string> Latest(Data d) {        // followers won today by the widget's own count: Instagram's daily numbers come 1-2 days late
    if (d.gain != null) {
      DateTime f = Ui.Local(d.gain.from), day = Ui.Local(d.ok).Date;
      string when = day != DateTime.Now.Date ? day.ToString("d MMM", CultureInfo.InvariantCulture) : d.gain.whole ? "today" : "since " + f.ToString("HH:mm", CultureInfo.InvariantCulture);
      return Tuple.Create(d.gain.v < 0 ? "\u2212" + -d.gain.v : "+" + d.gain.v, when);
    }
    var l = d.daily.LastOrDefault(x => x.v.HasValue && !x.net); return l == null ? null : Tuple.Create("+" + l.v, Ui.DayName(l.day));
  }
  public static List<Tuple<string, long?>> Stats(Reel r) { return new List<Tuple<string, long?>> { Tuple.Create("views", r.views), Tuple.Create("likes", r.likes), Tuple.Create("comments", r.comments), Tuple.Create("reposts", r.reposts), Tuple.Create("saves", r.saves) }; }
  public string Status() {
    string why = helperFailed ? "no reader" : D.error == "token" ? "login expired" : D.error == "permission" || D.error == "account" || D.error == "choose" ? "check login" : D.error == "blocked" ? "network blocks it" : D.error == "limit" ? "limit, waiting" : D.error == "offline" ? "offline" : D.noComments ? "no comments access" : "";
    if (!Private && !busy && !File.Exists(LoginFile)) return "add your token";
    return D.ok == 0 ? (why == "" ? "…" : why) : Ui.Age(D.ok) + (why == "" ? "" : " · " + why);
  }
  public Brush StatusColour() { return D.error == "token" || helperFailed ? Ui.Red : !string.IsNullOrEmpty(D.error) || D.ok == 0 || D.savesErr || D.dailyErr ? Ui.Amber : Ui.Green; }
  public void Refresh(bool manual) {
    if (busy) return; string tok = null;
    if (!Private) { tok = Token(); if (tok == null || (manual && (D.error == "token" || D.error == "permission" || D.error == "account" || D.error == "choose"))) { next = Ui.Now() + 60000; if (manual) Login(); return; } }
    if (manual) { if (Ui.Now() - lastManual < 5000 || D.error == "limit") return; lastManual = Ui.Now(); }
    busy = true;
    Task.Factory.StartNew(() => RunReader(tok, Keep)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => {
      busy = false; string o = t.IsFaulted ? null : t.Result; Data d = null;
      try { if (!string.IsNullOrWhiteSpace(o)) d = js.Deserialize<Data>(o); } catch { }
      helperFailed = d == null;
      if (d == null) { next = Ui.Now() + 30000; return; }
      Take(d, o);
    })));
  }
  static string RunReader(string token, Action<string> renewed) {
    var node = Path.Combine(Root, "node", "node.exe"); if (!File.Exists(node) && !string.IsNullOrEmpty(Loc.node)) node = Path.GetFullPath(Path.Combine(Root, Loc.node));
    var i = new ProcessStartInfo(node, "--use-system-ca \"" + Path.Combine(Root, @"src\reader.mjs") + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Root };
    using (var p = Process.Start(i)) {
      var o = p.StandardOutput.ReadToEndAsync(); try { p.StandardInput.Write(token ?? ""); p.StandardInput.Close(); } catch { }     // the token never goes on the command line
      if (!p.WaitForExit(70000)) { try { p.Kill(); } catch { } return null; }
      string last = null; foreach (var l in o.Result.Split('\n')) if (l.StartsWith("TOKEN ")) { if (renewed != null) renewed(l.Substring(6).Trim()); } else if (l.Trim() != "") last = l.Trim();
      return last;
    }
  }
}
