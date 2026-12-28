// New versions come from the download page. The game's files are fetched quietly, checked against the maker's key, and used after "Update now" or at the next start.
// The app itself stays as it is; when that has to change too (a higher "shell"), the player is sent to the download page.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FigureEight {
  sealed class Updates {
    public const string Page = "https://github.com/kei246la/figure-eight/releases/latest"; const int Shell = 1;
    static readonly byte[] key = Convert.FromBase64String("TLmGC586oSM/hFe3LosPQ1m2t1xP1CWaCwA0lYIhOto=");
    sealed class Item { public string version = "", notes = "", sha256 = ""; public int shell; public long size; }
    readonly string home; readonly Game game; Item news; Task<string> looking; System.Windows.Forms.Timer watch;
    public string State = "none", Playing = Program.Edition, Folder = Program.Inside;
    static readonly HttpClient web = Client();
    static HttpClient Client() { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var c = new HttpClient { Timeout = TimeSpan.FromMinutes(15) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("Figure-Eight"); return c; }
    public Updates(string local, Game g) { home = Path.Combine(local, "Game"); game = g; }

    static bool Number(string v) { return Regex.IsMatch(v ?? "", @"^\d{1,4}(\.\d{1,4}){1,2}$"); }
    static bool Newer(string a, string b) { var x = a.Split('.').Select(int.Parse).ToArray(); var y = b.Split('.').Select(int.Parse).ToArray(); for (int i = 0; i < Math.Max(x.Length, y.Length); i++) { int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0; if (p != q) return p > q; } return false; }
    string Place(string v) { return Path.Combine(home, v); }
    string Mark(string v) { return Path.Combine(home, v + ".tries"); }
    int Tries(string v) { try { return int.Parse(File.ReadAllText(Mark(v))); } catch (Exception) { return 0; } }
    void Note(string v, int n) { try { File.WriteAllText(Mark(v), n.ToString()); } catch (Exception) { } }
    bool Have(string v) { return File.Exists(Path.Combine(Place(v), "index.html")); }

    // Chooses the newest version that works. One that did not start twice is never used again.
    public void Choose() {
      var v = Program.Edition; var all = Directory.Exists(home) ? Directory.GetDirectories(home).Select(Path.GetFileName).Where(Number).ToArray() : new string[0];
      foreach (var d in all) if (Newer(d, v) && Have(d) && Tries(d) < 2) v = d;
      foreach (var d in all) if (d != v) try { Directory.Delete(Place(d), true); } catch (Exception) { }
      Playing = v; Folder = v == Program.Edition ? Program.Inside : Place(v); if (v != Program.Edition) Note(v, Tries(v) + 1); if (news != null && news.version == v) { news = null; State = "none"; }
    }
    public void WatchStart() {
      if (watch != null) { watch.Dispose(); watch = null; } if (Playing == Program.Edition) return; var v = Playing; watch = new System.Windows.Forms.Timer { Interval = 90000 };
      watch.Tick += async (o, e) => { watch.Dispose(); watch = null; Note(v, 2); Choose(); await game.Open(); }; watch.Start();
    }
    public void Started() { if (watch != null) { watch.Dispose(); watch = null; } if (Playing != Program.Edition) try { File.Delete(Mark(Playing)); } catch (Exception) { } }

    static async Task<byte[]> Get(string v) { // null: the page has no such file
      var file = v == null ? "latest.json" : "game.zip";
#if TESTING
      var feed = Environment.GetEnvironmentVariable("FIGURE_EIGHT_FEED"); if (feed != null) return File.ReadAllBytes(Path.Combine(feed, file));
#endif
      using (var r = await web.GetAsync("https://github.com/kei246la/figure-eight/releases/" + (v == null ? "latest/download/" : "download/v" + v + "/") + file)) { if (r.StatusCode == HttpStatusCode.NotFound) return null; r.EnsureSuccessStatusCode(); return await r.Content.ReadAsByteArrayAsync(); }
    }
    static Item Read(byte[] d) { // null when it was not signed by the maker of the game
      try {
        var js = new JavaScriptSerializer(); var l = js.DeserializeObject(Encoding.UTF8.GetString(d)) as Dictionary<string, object>; byte[] body = Convert.FromBase64String((string)l["body"]), sig = Convert.FromBase64String((string)l["sig"]), k = key;
#if TESTING
        var other = Environment.GetEnvironmentVariable("FIGURE_EIGHT_KEY"); if (other != null) k = Convert.FromBase64String(other);
#endif
        if (!Seal.Good(k, body, sig)) return null; var n = js.Deserialize<Item>(Encoding.UTF8.GetString(body)); return Number(n.version) && n.size > 0 && n.size < 300000000 ? n : null;
      } catch (Exception) { return null; }
    }
    // Answers "new", "page" (needs a new app), "none", "offline" or "bad".
    public Task<string> Look() { if (looking == null || looking.IsCompleted) looking = LookNow(); return looking; } // asked twice at once: both get the same answer
    async Task<string> LookNow() {
      if (State == "new") return "new";
      try {
        var d = await Get(null); if (d == null) return State = "none"; var n = d.Length < 100000 ? await Task.Run(() => Read(d)) : null; if (n == null) return State = "bad";
        if (!Newer(n.version, Playing)) return State = "none"; news = n; if (n.shell > Shell || Tries(n.version) >= 2) return State = "page"; if (Have(n.version)) return State = "new";
        var z = await Get(n.version); if (z == null) return State = "offline"; return State = await Task.Run(() => Unpack(z, n)) ? "new" : "bad";
      } catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is IOException) { return State = "offline"; }
    }
    bool Unpack(byte[] z, Item n) {
      using (var h = SHA256.Create()) if (z.LongLength != n.size || BitConverter.ToString(h.ComputeHash(z)).Replace("-", "").ToLowerInvariant() != n.sha256) return false;
      var to = Path.Combine(home, "new"); try {
        if (Directory.Exists(to)) Directory.Delete(to, true); Directory.CreateDirectory(to); var root = Path.GetFullPath(to) + Path.DirectorySeparatorChar;
        using (var a = new ZipArchive(new MemoryStream(z), ZipArchiveMode.Read)) foreach (var e in a.Entries) { var f = Path.GetFullPath(Path.Combine(to, e.FullName)); if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false; if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(f); continue; } Directory.CreateDirectory(Path.GetDirectoryName(f)); e.ExtractToFile(f, true); }
        if (!File.Exists(Path.Combine(to, "index.html"))) return false; if (Directory.Exists(Place(n.version))) Directory.Delete(Place(n.version), true); Directory.Move(to, Place(n.version)); return true;
      } catch (Exception) { return false; } finally { try { if (Directory.Exists(to)) Directory.Delete(to, true); } catch (Exception) { } }
    }
    public Dictionary<string, object> Tell() { return new Dictionary<string, object> { { "state", State }, { "version", news == null ? "" : news.version }, { "notes", news == null ? "" : news.notes } }; }
#if TESTING
    public static string Letter(byte[] d) { var n = Read(d); return n == null ? "bad" : n.version; }
#endif
  }

  // Checks an Ed25519 signature (RFC 8032). Only public values are used here, so it need not hide its timing.
  static class Seal {
    static readonly BigInteger P = BigInteger.Pow(2, 255) - 19, L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493"), D = M(-121665 * Inv(121666)), I = BigInteger.ModPow(2, (P - 1) / 4, P);
    static BigInteger M(BigInteger a) { a %= P; return a.Sign < 0 ? a + P : a; }
    static BigInteger Inv(BigInteger a) { return BigInteger.ModPow(M(a), P - 2, P); }
    static BigInteger Int(byte[] b, int at, int n) { var c = new byte[n + 1]; Array.Copy(b, at, c, 0, n); return new BigInteger(c); } // little end first, never negative
    static BigInteger X(BigInteger y, bool odd) { // -1 when there is no such point
      BigInteger u = M(y * y - 1), v = M(D * y * y + 1), xx = M(u * Inv(v)), x = BigInteger.ModPow(xx, (P + 3) / 8, P); if (M(x * x - xx) != 0) x = M(x * I); if (M(x * x - xx) != 0 || (x.IsZero && odd)) return -1; return x.IsEven == odd ? P - x : x;
    }
    static BigInteger[] Point(byte[] b, int at) { var y = Int(b, at, 32); bool odd = (b[at + 31] & 128) != 0; if (odd) y -= BigInteger.Pow(2, 255); if (y >= P) return null; var x = X(y, odd); return x.Sign < 0 ? null : new[] { x, y, BigInteger.One, M(x * y) }; }
    static BigInteger[] Add(BigInteger[] p, BigInteger[] q) { BigInteger a = M((p[1] - p[0]) * (q[1] - q[0])), b = M((p[1] + p[0]) * (q[1] + q[0])), c = M(2 * p[3] * q[3] * D), d = M(2 * p[2] * q[2]), e = b - a, f = d - c, g = d + c, h = b + a; return new[] { M(e * f), M(g * h), M(f * g), M(e * h) }; }
    static BigInteger[] Times(BigInteger[] p, BigInteger n) { var r = new[] { BigInteger.Zero, BigInteger.One, BigInteger.One, BigInteger.Zero }; for (; !n.IsZero; n >>= 1) { if (!n.IsEven) r = Add(r, p); p = Add(p, p); } return r; }
    public static bool Good(byte[] key, byte[] text, byte[] sig) {
      if (key.Length != 32 || sig.Length != 64) return false; BigInteger[] a = Point(key, 0), r = Point(sig, 0); var s = Int(sig, 32, 32); if (a == null || r == null || s >= L) return false;
      BigInteger h; using (var sha = SHA512.Create()) h = Int(sha.ComputeHash(sig.Take(32).Concat(key).Concat(text).ToArray()), 0, 64) % L; var by = M(4 * Inv(5)); var bx = X(by, false);
      BigInteger[] x = Times(new[] { bx, by, BigInteger.One, M(bx * by) }, s), y = Add(r, Times(a, h)); return M(x[0] * y[2] - y[0] * x[2]).IsZero && M(x[1] * y[2] - y[1] * x[2]).IsZero;
    }
  }
}
