// Figure Eight for Windows: a window that runs the game from the files beside the app, with no browser around it.
// Everything the player makes (settings, seasons, pictures) is kept as files in %APPDATA%\Figure Eight.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FigureEight {
  static class Program {
    public static readonly string Edition = Application.ProductVersion, Inside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "game");
    public static readonly string Own = Environment.GetEnvironmentVariable("FIGURE_EIGHT_FOLDER"); // for tests: keep everything somewhere else
    public static string Roaming { get { return Own ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Figure Eight"); } }
    public static string Local { get { return Own != null ? Path.Combine(Own, "Local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Figure Eight"); } }

    [STAThread] static int Main(string[] args) {
#if TESTING
      if (args.Length == 2 && args[0] == "--selftest") return Test.Letters(args[1]);
#endif
      bool first; using (var one = new Mutex(true, "Local\\FigureEight" + (Own == null ? "" : "-" + (uint)Own.GetHashCode()), out first)) { // two games at once would write over each other's saves
        if (!first) { if (Own == null) Native.Wake("Figure Eight"); return 0; }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Game()); GC.KeepAlive(one);
      }
      return 0;
    }
  }

  // The player's files
  sealed class Store {
    public readonly string Folder = Program.Roaming; Task last = Task.FromResult(0); readonly object gate = new object();
    static readonly Regex safe = new Regex("^[A-Za-z0-9_-]{1,80}$"); static readonly UTF8Encoding utf = new UTF8Encoding(false);
    public Store() { Directory.CreateDirectory(Folder); }
    string Place(string key) { return key != null && safe.IsMatch(key) ? Path.Combine(Folder, key + ".json") : null; }
    public Dictionary<string, string> All() {
      var o = new Dictionary<string, string>();
      foreach (var f in Directory.GetFiles(Folder, "*.json")) try { o[Path.GetFileNameWithoutExtension(f)] = File.ReadAllText(f, utf); } catch (IOException) { } catch (UnauthorizedAccessException) { }
      return o;
    }
    Task<string> Do(Action a) { // one after the other, never on the window's own thread
      lock (gate) { var t = last.ContinueWith(_ => { for (int n = 0; ; n++) try { a(); return (string)null; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (n >= 5) return e.Message; Thread.Sleep(40 << n); } }, TaskScheduler.Default); last = t; return t; } // (a virus scanner may hold a file for a moment)
    }
    // Written to a new file first and then swapped in, so a crash can never leave half a save.
    public static void Write(string f, string text) {
      var b = utf.GetBytes(text); var t = f + ".new"; using (var s = new FileStream(t, FileMode.Create, FileAccess.Write, FileShare.None)) { s.Write(b, 0, b.Length); s.Flush(true); }
      if (File.Exists(f)) File.Replace(t, f, null, true); else File.Move(t, f);
    }
    public Task<string> Set(string key, string text) { var f = Place(key); return f == null ? Task.FromResult("name") : Do(() => Write(f, text)); }
    public Task<string> Remove(string key) { var f = Place(key); return f == null ? Task.FromResult("name") : Do(() => File.Delete(f)); }
    public void Wait() { Task t; lock (gate) t = last; try { t.Wait(3000); } catch (AggregateException) { } }
    // Once a day the saves are copied to the Backups folder; the last 14 days stay.
    public void BackUp() {
      try {
        var all = Path.Combine(Folder, "Backups"); var to = Path.Combine(all, DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)); var saves = Directory.GetFiles(Folder, "*.json").Where(f => !Path.GetFileName(f).Contains("-decal-")).ToArray();
        if (saves.Length == 0 || Directory.Exists(to)) return; Directory.CreateDirectory(to); foreach (var f in saves) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        var days = Directory.GetDirectories(all).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{4}-\d\d-\d\d$")).OrderBy(d => d, StringComparer.Ordinal).ToArray(); foreach (var d in days.Take(Math.Max(0, days.Length - 14))) Directory.Delete(d, true);
      } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
  }

  static class Native {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int a, ref int v, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr w);
    public static uint Dpi(IntPtr w) { var d = GetDpiForWindow(w); return d == 0 ? 96 : d; }
    public static void Wake(string title) { var w = FindWindow(null, title); if (w == IntPtr.Zero) return; if (IsIconic(w)) ShowWindow(w, 9); SetForegroundWindow(w); }
    public static void Awake(bool on) { SetThreadExecutionState(on ? 0x80000003 : 0x80000000); } // the screen stays on during a race; in the menus and while paused the PC may rest as usual
    public static void Dark(IntPtr w) { try { int v = 1; if (DwmSetWindowAttribute(w, 20, ref v, 4) != 0) DwmSetWindowAttribute(w, 19, ref v, 4); } catch (DllNotFoundException) { } }
  }

  sealed class Game : Form {
    public readonly Store Files = new Store(); public readonly Updates News; public WebView2 View;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; readonly string note = Path.Combine(Program.Local, "window.json");
#if TESTING
    static readonly string Extra = " " + Environment.GetEnvironmentVariable("FIGURE_EIGHT_ARGS");
#else
    const string Extra = "";
#endif
    CoreWebView2Environment env; string host = "", script; bool full, wantFull, leaving, bye; Rectangle normal; FormWindowState state; int falls; DateTime fell;

    public Game() {
      News = new Updates(Program.Local, this); Text = "Figure Eight"; BackColor = Color.FromArgb(13, 14, 15); AutoScaleMode = AutoScaleMode.None; KeyPreview = true;
      try { Icon = new Icon(typeof(Game).Assembly.GetManifestResourceStream("icon"), 256, 256); } catch (Exception) { }
      var a = Screen.PrimaryScreen.WorkingArea; float k; using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f; MinimumSize = new Size(Math.Min((int)(880 * k), a.Width), Math.Min((int)(580 * k), a.Height));
      StartPosition = FormStartPosition.Manual; var w = (int)Math.Min(1456 * k, a.Width * .92); var h = (int)Math.Min(940 * k, a.Height * .94); Bounds = new Rectangle(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h); if (a.Height < 860 * k || a.Width < 1400 * k) WindowState = FormWindowState.Maximized; // a small screen: use all of it
      try { // where the window was last time
        var o = json.DeserializeObject(File.ReadAllText(note)) as Dictionary<string, object>; var r = new Rectangle((int)o["x"], (int)o["y"], (int)o["w"], (int)o["h"]);
        if (Screen.AllScreens.Any(s => { var i = Rectangle.Intersect(s.WorkingArea, r); return i.Width > 200 && i.Height > 150; })) { WindowState = FormWindowState.Normal; Bounds = r; if ((bool)o["max"]) WindowState = FormWindowState.Maximized; } wantFull = (bool)o["full"];
      } catch (Exception) { }
      normal = Bounds; Files.BackUp();
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.Dark(Handle); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); var i = Icon; Icon = null; Icon = i; } // a window that opens at full size otherwise keeps a plain icon in the taskbar
    protected override async void OnLoad(EventArgs e) { base.OnLoad(e); if (wantFull) Full(true); News.Choose(); await Begin(); }

    async Task Begin() {
      try {
        if (View != null) { Controls.Remove(View); View.Dispose(); }
        script = null; View = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor, AllowExternalDrop = false }; Controls.Add(View);
        if (env == null) env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.Local, "Browser"), new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --force_high_performance_gpu" + Extra)); // an online race goes on behind other windows
        await View.EnsureCoreWebView2Async(env);
      } catch (WebView2RuntimeNotFoundException) { Missing(); return; }
      catch (Exception e) when (!leaving) { MessageBox.Show(this, "The game could not start.\n\n" + e.Message, "Figure Eight", MessageBoxButtons.OK, MessageBoxIcon.Error); bye = true; Close(); return; }
      var c = View.CoreWebView2; var s = c.Settings; s.AreDefaultContextMenusEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false; s.IsStatusBarEnabled = false; s.IsZoomControlEnabled = false; s.IsPinchZoomEnabled = false; s.IsSwipeNavigationEnabled = false; s.IsGeneralAutofillEnabled = false; s.IsPasswordAutosaveEnabled = false; s.IsBuiltInErrorPageEnabled = false; s.AreHostObjectsAllowed = false; s.IsReputationCheckingRequired = false;
#if !TESTING
      s.AreDevToolsEnabled = false;
#endif
      c.WebMessageReceived += Heard; c.PermissionRequested += (o, e) => { var k = e.PermissionKind.ToString(); e.State = k == "Autoplay" || k.StartsWith("Local") ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; }; // sound, and friends on the same Wi-Fi; never the camera, the microphone or the place c.DownloadStarting += (o, e) => { e.Cancel = true; };
      c.NavigationStarting += (o, e) => { Uri u; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out u) && u.Host == host) return; e.Cancel = true; if (e.IsUserInitiated) Web(e.Uri); };
      c.NewWindowRequested += (o, e) => { e.Handled = true; if (e.IsUserInitiated) Web(e.Uri); };
      View.SizeChanged += (o, e) => Fit(); c.ContentLoading += (o, e) => Fit(); c.NavigationCompleted += (o, e) => { Fit(); if (full) Say("window.fullChanged && window.fullChanged(true)"); View.Focus(); };
      c.ProcessFailed += (o, e) => { if (leaving) return; var gone = e.ProcessFailedKind; if (gone != CoreWebView2ProcessFailedKind.BrowserProcessExited && gone != CoreWebView2ProcessFailedKind.RenderProcessExited) return; if ((DateTime.Now - fell).TotalMinutes > 5) falls = 0; fell = DateTime.Now; if (++falls > 3) { bye = true; Close(); return; } Files.Wait(); BeginInvoke((Action)(async () => { if (gone == CoreWebView2ProcessFailedKind.BrowserProcessExited) { env = null; await Begin(); } else await Open(); })); };
      await Open();
#if TESTING
      Test.Begin(this);
#endif
    }

    // Starts the game's page and hands it the saves. Every version has an address of its own, so no old file is ever mixed in.
    public async Task Open() {
      var c = View.CoreWebView2; if (host != "") try { c.ClearVirtualHostNameToFolderMapping(host); } catch (Exception) { }
      host = "game-" + News.Playing.Replace('.', '-') + ".figure8.example"; c.SetVirtualHostNameToFolderMapping(host, News.Folder, CoreWebView2HostResourceAccessKind.DenyCors);
      var given = json.Serialize(new Dictionary<string, object> { { "store", Files.All() }, { "version", News.Playing }, { "os", "win" } });
      if (script != null) c.RemoveScriptToExecuteOnDocumentCreated(script);
      script = await c.AddScriptToExecuteOnDocumentCreatedAsync("if (window.top === window) { window.figureEight = " + given + @";
        { const w = window.chrome.webview, wait = new Map(), post = w.postMessage.bind(w); let n = 0;
          w.addEventListener('message', e => { const m = e.data, p = m && wait.get(m.re); if (!p) return; wait.delete(m.re); m.err != null ? p[1](new Error(m.err)) : p[0](m.val); });
          const tell = q => new Promise((a, b) => { wait.set(++n, [a, b]); post({ id: n, q }); }); window.webkit = { messageHandlers: { game: { postMessage: tell } } };
          addEventListener('keydown', e => { if (e.key === 'F11' || (e.key === 'Enter' && e.altKey)) { e.preventDefault(); e.stopImmediatePropagation(); if (!e.repeat) tell({ do: 'full' }); } }, true); } }");
      c.Navigate("https://" + host + "/index.html"); News.WatchStart();
    }
    public void Say(string js) { if (View != null && View.CoreWebView2 != null) View.CoreWebView2.ExecuteScriptAsync(js); }
    static void Web(string to) { Uri u; if (Uri.TryCreate(to, UriKind.Absolute, out u) && u.Scheme == "https") try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { } }
    void Missing() {
      if (MessageBox.Show(this, "Figure Eight needs a free part of Windows from Microsoft, called WebView2. It is missing on this PC.\n\nOpen Microsoft's download now? Install it, then start Figure Eight again.", "Figure Eight", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Web("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
      bye = true; Close();
    }

    // Requests from the game
    async void Heard(object from, CoreWebView2WebMessageReceivedEventArgs e) {
      Uri u; if (!Uri.TryCreate(e.Source, UriKind.Absolute, out u) || u.Host != host) return; Dictionary<string, object> m; try { m = json.DeserializeObject(e.WebMessageAsJson) as Dictionary<string, object>; } catch (ArgumentException) { return; }
#if TESTING
      if (m != null && m.ContainsKey("test")) { Test.Answer(m["test"] as string); return; }
#endif
      object id, qo; if (m == null || !m.TryGetValue("id", out id) || !m.TryGetValue("q", out qo)) return; var q = qo as Dictionary<string, object>; if (q == null) return;
      Func<string, string> text = k => { object v; return q.TryGetValue(k, out v) ? v as string : null; }; Func<string, bool> yes = k => { object v; return q.TryGetValue(k, out v) && v is bool && (bool)v; };
      object val = true; string err = null; Action then = null;
      switch (text("do")) {
        case "set": if (text("val") == null) err = "no"; else err = await Files.Set(text("key"), text("val")); break;
        case "del": err = await Files.Remove(text("key")); break;
        case "give":
          if (text("name") == null || text("text") == null) { err = "no"; break; }
          using (var p = new SaveFileDialog { FileName = string.Join("-", text("name").Split(Path.GetInvalidFileNameChars())), Filter = "Figure Eight save|*.json", DefaultExt = "json", Title = "Keep a copy of this save" }) if (p.ShowDialog(this) != DialogResult.OK) val = false; else try { File.WriteAllText(p.FileName, text("text"), new UTF8Encoding(false)); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { err = x.Message; }
          break;
        case "take":
          using (var p = new OpenFileDialog { Filter = "Figure Eight save|*.json", Title = "Choose a save file made in Figure Eight" }) if (p.ShowDialog(this) != DialogResult.OK) val = null; else try { val = new FileInfo(p.FileName).Length > 3000000 ? "" : File.ReadAllText(p.FileName, Encoding.UTF8); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { val = ""; }
          break;
        case "awake": Native.Awake(yes("on")); break;
        case "show": Files.Wait(); try { Process.Start("explorer.exe", "\"" + Files.Folder + "\""); } catch (Exception) { } break;
        case "ready": News.Started(); if (yes("look")) then = async () => { var s = await News.Look(); if (s == "new" || s == "page") Say("window.newVersion && window.newVersion(" + json.Serialize(News.Tell()) + "); 0"); }; break;
        case "look": await News.Look(); val = News.Tell(); break;
        case "use": if (News.State != "new") err = "no"; else then = async () => { Files.Wait(); News.Choose(); await Open(); }; break;
        case "page": Web(Updates.Page); break;
        case "full": Full(!full); break;
        case "quit": then = Close; break;
        default: err = "no"; break;
      }
      if (bye || IsDisposed) return; if (View.CoreWebView2 != null && u.Host == host) View.CoreWebView2.PostWebMessageAsJson(json.Serialize(new Dictionary<string, object> { { "re", id }, { "val", val }, { "err", err } })); if (then != null) then();
    }

    // The game's screens are drawn for a window about 760 to 1100 points high. In a lower one, as on many laptops, everything gets a little smaller, and on a big monitor larger, so that all of it fits and can be read.
    void Fit() {
      if (View == null || View.CoreWebView2 == null || View.Width < 50 || View.Height < 50) return; var k = Native.Dpi(Handle) / 96.0; double w = View.Width / k, h = View.Height / k, z = Math.Min(h / 760, w / 1120); z = z < 1 ? Math.Max(.6, z) : Math.Max(1, Math.Min(h / 1100, w / 1500));
      if (Math.Abs(View.ZoomFactor - z) > .004) View.ZoomFactor = z;
    }
    // The whole screen, without a frame
    void Full(bool on) {
      if (on == full) return; full = on; SuspendLayout();
      if (on) { state = WindowState; if (state == FormWindowState.Normal) normal = Bounds; else normal = RestoreBounds; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; Bounds = Screen.FromRectangle(normal).Bounds; }
      else { FormBorderStyle = FormBorderStyle.Sizable; Bounds = normal; WindowState = state == FormWindowState.Maximized ? state : FormWindowState.Normal; Native.Dark(Handle); }
      ResumeLayout(true); Say("window.fullChanged && window.fullChanged(" + (on ? "true" : "false") + ")"); if (View != null) View.Focus();
    }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (View != null) View.Focus(); }

    // Give the game a moment to write its last save before the app goes away.
    protected override async void OnFormClosing(FormClosingEventArgs e) {
      base.OnFormClosing(e); if (e.CloseReason == CloseReason.WindowsShutDown) { Files.Wait(); return; } if (bye) return; e.Cancel = true; if (leaving) return; leaving = true;
      try {
        var r = full ? normal : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; Directory.CreateDirectory(Program.Local); Store.Write(note, json.Serialize(new Dictionary<string, object> { { "x", r.X }, { "y", r.Y }, { "w", r.Width }, { "h", r.Height }, { "max", (full ? state : WindowState) == FormWindowState.Maximized }, { "full", full } }));
      } catch (Exception) { }
      try { if (View != null && View.CoreWebView2 != null) { await Task.WhenAny(View.CoreWebView2.ExecuteScriptAsync("window.beforeQuit && window.beforeQuit(); 0"), Task.Delay(1500)); await Task.Delay(200); } } catch (Exception) { }
      Files.Wait(); bye = true; Close();
    }
  }
}
