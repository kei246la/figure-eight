// Test build only: runs the scripts put into a folder and writes back what they answer.
#if TESTING
using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace FigureEight {
  static class Test {
    static string dir; static Timer beat;
    public static int Letters(string f) { File.WriteAllText(f + ".out", Updates.Letter(File.ReadAllBytes(f))); return 0; }
    public static void Answer(string s) { File.WriteAllText(Path.Combine(dir, "out.tmp"), s ?? "null"); File.Delete(Path.Combine(dir, "out.txt")); File.Move(Path.Combine(dir, "out.tmp"), Path.Combine(dir, "out.txt")); }
    public static void Begin(Game g) {
      dir = Environment.GetEnvironmentVariable("FIGURE_EIGHT_TEST"); if (dir == null || beat != null) return; beat = new Timer { Interval = 100 };
      beat.Tick += async (o, e) => {
        var f = Path.Combine(dir, "cmd.js"); string js; try { if (!File.Exists(f)) return; js = File.ReadAllText(f); File.Delete(f); } catch (IOException) { return; }
        if (js.StartsWith("shot ")) { using (var s = File.Create(js.Substring(5).Trim())) await g.View.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, s); Answer("shot"); return; }
        if (js.StartsWith("close")) { Answer("closing"); g.Close(); return; }
        await g.View.CoreWebView2.ExecuteScriptAsync("(async () => {" + js + "\n})().then(v => window.chrome.webview.postMessage({ test: String(v) }), e => window.chrome.webview.postMessage({ test: 'ERR ' + (e && e.stack || e) }))");
      }; beat.Start();
    }
  }
}
#endif
