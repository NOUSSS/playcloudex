// micro.exe <Cloudex.exe> calcul|json|parefeu|proxy|fichiers|connexions …  (comme Cloudex.exe : csc, sans TargetFramework)
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.IO.Compression; using System.Linq; using System.Net; using System.Reflection; using System.Runtime.InteropServices; using System.Security.Cryptography; using System.Text; using System.Threading;
static class Micro {
  const BindingFlags Tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; static Assembly appli;
  static Type T(string n) { return appli.GetType("Cloudex." + n, true); }
  static object St(string t, string n, params object[] a) { try { return T(t).GetMethods(Tout).First(m => m.Name == n && m.GetParameters().Length == a.Length && m.GetParameters().Zip(a, (p, x) => x == null || p.ParameterType.IsInstanceOfType(x)).All(b => b)).Invoke(null, a); } catch (TargetInvocationException e) { throw e.InnerException; } }
  static double[] Fois(int n, Action f) { var r = new List<double>(); f(); for (int i = 0; i < n; i++) { var c = Stopwatch.StartNew(); f(); r.Add(c.Elapsed.TotalMilliseconds); } r.Sort(); return r.ToArray(); }
  static void Dire(string nom, double[] r, double mo = 0) { double m = r[r.Length / 2]; Console.WriteLine("{0,-58} {1,9:0.00} ms [{2:0.00}-{3:0.00}]{4}", nom, m, r[0], r[r.Length - 1], mo > 0 ? string.Format("  {0:0} Mo/s", mo / m * 1000) : ""); }
  static byte[] Hasard(int n, int g) { var b = new byte[n]; new Random(g).NextBytes(b); return b; }
  static void Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false); appli = Assembly.LoadFrom(a[0]);
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => null;
    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = 16; int x, y; ThreadPool.GetMinThreads(out x, out y); ThreadPool.SetMinThreads(Math.Max(x, 24), y); ServicePointManager.Expect100Continue = false; ServicePointManager.UseNagleAlgorithm = false;
    if (a[1] == "calcul") Calcul(); else if (a[1] == "json") JsonM(); else if (a[1] == "parefeu") Parefeu(); else if (a[1] == "proxy") Proxy(a[2]); else if (a[1] == "fichiers") Fichiers(a[2]); else if (a[1] == "connexions") Connexions(a[2]); else if (a[1] == "box") Box(); else if (a[1] == "debit") Debit(a[2], int.Parse(a[3]), a.Length > 4 ? int.Parse(a[4]) : -1);
  }
  static void Calcul() {
    Console.WriteLine("cadre visé : " + (AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName ?? "aucun") + " ; SHA256.Create() = " + SHA256.Create().GetType().FullName + " ; GC serveur " + System.Runtime.GCSettings.IsServerGC + " ; cœurs " + Environment.ProcessorCount);
    var b = Hasard(8 << 20, 1); double mo = b.Length / 1e6;
    Dire("Nuage.Sha (appli) 8 Mo", Fois(7, () => St("Nuage", "Sha", (object)b)), mo);
    Dire("SHA256Managed 8 Mo", Fois(7, () => new SHA256Managed().ComputeHash(b)), mo);
    Dire("SHA256Cng 8 Mo", Fois(7, () => new SHA256Cng().ComputeHash(b)), mo);
    Dire("SHA256CryptoServiceProvider 8 Mo", Fois(7, () => new SHA256CryptoServiceProvider().ComputeHash(b)), mo);
    foreach (var h in new HashAlgorithm[] { SHA256.Create(), new SHA256Cng(), new SHA256CryptoServiceProvider() }) { var hh = h; Dire("2048 secteurs de 4 Ko, " + h.GetType().Name, Fois(7, () => { for (int i = 0; i < 2048; i++) hh.ComputeHash(b, i * 4096, 4096); }), mo); }
    var petit = Hasard(600, 2); Dire("1000 petits (600 o) SHA256.Create", Fois(7, () => { for (int i = 0; i < 1000; i++) using (var s = SHA256.Create()) s.ComputeHash(petit); }));
    Dire("1000 petits (600 o) SHA256Cng", Fois(7, () => { for (int i = 0; i < 1000; i++) using (var s = new SHA256Cng()) s.ComputeHash(petit); }));
    var region = (byte[])b.Clone(); for (int i = 0; i < region.Length; i += 8192) Array.Clear(region, i + 7000, 1192);
    string tmp = Path.GetTempFileName();
    Dire("Nuage.Compresser région (gzip Fastest + fichier)", Fois(7, () => St("Nuage", "Compresser", tmp, region)), mo); Console.WriteLine("   taille " + new FileInfo(tmp).Length);
    foreach (CompressionLevel n in new[] { CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.NoCompression }) { var nn = n; long t = 0; Dire("GZipStream " + n + " en mémoire", Fois(7, () => { using (var m = new MemoryStream(9 << 20)) { using (var g = new GZipStream(m, nn, true)) g.Write(region, 0, region.Length); t = m.Length; } }), mo); Console.WriteLine("   taille " + t); }
    var gz = File.ReadAllBytes(tmp); var tampon = new byte[81920];
    Dire("GZipStream décompresser", Fois(7, () => { using (var g = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress)) while (g.Read(tampon, 0, tampon.Length) > 0) { } }), mo);
    Dire("Nuage.HacherPartage (fichier de 8 Mo en cache)", Fois(7, () => { })); File.WriteAllBytes(tmp, b); Dire("Nuage.HacherFichier 8 Mo", Fois(7, () => St("Nuage", "HacherFichier", tmp)), mo);
    Dire("Nuage.LireFichier 8 Mo", Fois(7, () => St("Nuage", "LireFichier", tmp)), mo); Dire("File.ReadAllBytes 8 Mo", Fois(7, () => File.ReadAllBytes(tmp)), mo); Dire("File.WriteAllBytes 8 Mo", Fois(7, () => File.WriteAllBytes(tmp, b)), mo);
  }
  static void JsonM() {
    foreach (int n in new[] { 1150, 6250 }) { var f = new Dictionary<string, object>(); for (int i = 0; i < n; i++) f["world/region/r." + i + ".-" + i % 7 + ".mca"] = new Dictionary<string, object> { { "h", BitConverter.ToString(Hasard(32, i)).Replace("-", "").ToLower() }, { "t", (long)i * 4096 } };
      var d = new Dictionary<string, object> { { "generation", 5L }, { "date", 1L }, { "par", "A" }, { "fichiers", f } }; var ser = T("Json").GetField("Serialiseur").GetValue(null) as System.Web.Script.Serialization.JavaScriptSerializer; string t = ser.Serialize(d);
      Dire(n + " fichiers : écrire le JSON (" + t.Length / 1024 + " Ko)", Fois(7, () => ser.Serialize(d))); Dire(n + " fichiers : lire le JSON", Fois(7, () => ser.DeserializeObject(t))); var o = ser.DeserializeObject(t); Dire(n + " fichiers : Manifeste.Depuis", Fois(7, () => St("Manifeste", "Depuis", o))); }
  }
  static void Parefeu() {
    var t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2"); object p = Activator.CreateInstance(t), r = t.InvokeMember("Rules", BindingFlags.GetProperty, null, p, null); int n = Convert.ToInt32(r.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, r, null)); Console.WriteLine("règles : " + n);
    string java = Process.GetCurrentProcess().MainModule.FileName;
    Dire("ConnexionDirecte.ParefeuOuvert (java)", Fois(5, () => St("ConnexionDirecte", "ParefeuOuvert", java, 6)));
    Dire("ConnexionDirecte.ParefeuPret(false)", Fois(5, () => St("ConnexionDirecte", "ParefeuPret", false)));
    Dire("DiagnosticAdresse.VpnActif", Fois(5, () => St("DiagnosticAdresse", "VpnActif")));
    var c = Stopwatch.StartNew(); try { var o = St("ConnexionDirecte", "EnSta".Length > 0 ? "Redirections" : ""); Console.WriteLine("Redirections() sans box : " + c.ElapsedMilliseconds + " ms, " + (o == null ? "null" : "liste")); } catch (Exception e) { Console.WriteLine("Redirections : " + e.Message + " " + c.ElapsedMilliseconds + " ms"); }
  }
  // Box muette (la passerelle de cette machine ne répond pas) : ce qu'attend celui qui héberge, port ouvert à la main ou UPnP coupé.
  static void Box() { string ip = (string)St("ConnexionDirecte", "IpLocale"); var bm = T("Box").GetMethods(Tout).First(m => m.Name == "Ouvrir"); var cm = T("ConnexionDirecte").GetMethods(Tout).First(m => m.Name == "Ouvrir" && m.GetParameters().Length == 5);
    Action<string, Func<object>> un = (n, f) => Dire(n, Fois(5, () => { try { f(); } catch (TargetInvocationException e) { if (e.InnerException.Message != "upnp") Console.WriteLine("   " + e.InnerException.Message); } }));
    var t = new List<string>(); Action<string> j = x => t.Add(x); un("Box.Ouvrir (UPnP, PCP, NAT-PMP)", () => bm.Invoke(null, new object[] { "TCP", 25601, 25005, ip, null, null })); un("ConnexionDirecte.Ouvrir (l'appli : les mêmes, puis Windows)", () => cm.Invoke(null, new object[] { "TCP", 25601, 25005, ip, j })); Console.WriteLine("   " + string.Join(" | ", t.Take(5))); }
  [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpDetectAutoProxyConfigUrl(int f, out IntPtr u);
  [StructLayout(LayoutKind.Sequential)] struct Ie { public int Auto; public IntPtr A, B, C; } [DllImport("winhttp.dll", SetLastError = true)] static extern bool WinHttpGetIEProxyConfigForCurrentUser(out Ie c);
  static void Proxy(string url) { Ie ie; WinHttpGetIEProxyConfigForCurrentUser(out ie); Console.WriteLine("-- détection automatique lue par Windows : " + (ie.Auto != 0));   // un processus par essai : la détection n'a lieu qu'une fois
    Action<string, bool> un = (n, sans) => { var c = Stopwatch.StartNew(); var q = (HttpWebRequest)WebRequest.Create(url); if (sans) q.Proxy = null; string e = ""; try { using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream())) s.ReadToEnd(); } catch (WebException ex) { e = ex.Message; } Console.WriteLine("{0,-34} {1,7:0} ms {2}", n, c.Elapsed.TotalMilliseconds, e); };
    un("sans mandataire (Proxy = null)", true); un("réglage de Windows, 1re demande", false); un("réglage de Windows, 2e demande", false); un("sans mandataire, encore", true);
    if (url.StartsWith("http:")) { IntPtr u; foreach (int f in new[] { 1, 2 }) { var c = Stopwatch.StartNew(); bool ok = WinHttpDetectAutoProxyConfigUrl(f, out u); Console.WriteLine("   WPAD {0} : {1} ms ({2})", f == 1 ? "DHCP" : "DNS", c.ElapsedMilliseconds, ok ? "trouvé" : "erreur " + Marshal.GetLastWin32Error()); } }
  }
  static void Fichiers(string d) {
    int n = 6250; var rnd = Hasard(20000, 3); var chronos = new Dictionary<string, List<double>>(); Action<string, Action> note = (k, f) => { var c = Stopwatch.StartNew(); f(); if (!chronos.ContainsKey(k)) chronos[k] = new List<double>(); chronos[k].Add(c.Elapsed.TotalMilliseconds); };
    for (int tour = 0; tour < 5; tour++) { string m = Path.Combine(d, "monde" + tour), rec = Path.Combine(d, "rec" + tour); Directory.CreateDirectory(m); Directory.CreateDirectory(rec);
      note("1 écrire 6250 fichiers de 20 Ko, 8 fils", () => System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 8 }, i => { using (var s = new FileStream(Path.Combine(rec, i + ".telechargement"), FileMode.Create, FileAccess.Write)) s.Write(rnd, 0, rnd.Length); St("Nuage", "Remplacer", Path.Combine(rec, i + ".telechargement"), Path.Combine(rec, i + "")); }));
      note("2 mise en place (Remplacer, un fil)", () => { for (int i = 0; i < n; i++) { string dest = Path.Combine(m, "world", "d" + i % 6, "r." + i + ".mca"); Directory.CreateDirectory(Path.GetDirectoryName(dest)); St("Nuage", "Remplacer", Path.Combine(rec, i + ""), dest); } });
      var t = T("Arbre"); Func<string, bool> oui = z => true; object ar = null; Func<object> neuf = () => Activator.CreateInstance(t, m, Path.Combine(d, "index" + tour + ".json"), oui, oui); var an = t.GetMethods(Tout).First(z => z.Name == "Analyser");
      note("3 Arbre.Analyser sans index (sha256)", () => { ar = neuf(); an.Invoke(ar, new object[] { null, true }); });
      note("4 Arbre.Analyser avec index, appli neuve", () => { ar = neuf(); an.Invoke(ar, new object[] { null, true }); });
      note("5 Arbre.Analyser encore", () => an.Invoke(ar, new object[] { null, true }));
      note("6   dont Lister", () => t.GetMethod("Lister").Invoke(ar, null));
      note("7   essai : DirectoryInfo.GetFiles, dates comprises", () => { long s = 0; foreach (var f in new DirectoryInfo(m).GetFiles("*", SearchOption.AllDirectories)) s += f.Length + f.LastWriteTimeUtc.Ticks % 2; });
      note("8 effacer", () => { Directory.Delete(m, true); Directory.Delete(rec, true); }); }
    foreach (var k in chronos) { k.Value.Sort(); Dire(k.Key, k.Value.ToArray()); }
  }
  static void Connexions(string u) {   // u : https://cloud.essai.test:port ; objets petits « /o/<n> »
    Func<string, string> lire = c => { var q = (HttpWebRequest)WebRequest.Create(u + c); q.Proxy = null; q.ConnectionGroupName = "banc"; using (var r = q.GetResponse()) using (var s = new StreamReader(r.GetResponseStream())) return s.ReadToEnd(); };
    T("Connexion").GetField("Url").SetValue(null, u); T("Connexion").GetField("Code").SetValue(null, "ESSAI"); string tmp = Path.GetTempFileName();
    var hs = new JavaS().DeserializeObject(lire("/liste")) as object[]; var par = T("Nuage").GetMethod("EnParallele", Tout).MakeGenericMethod(typeof(string));
    Action<string, int, int, Action<string>> un = (nom, nb, fils, f) => { var t = new List<double>(); string c = ""; for (int k = 0; k < 6; k++) { ServicePointManager.FindServicePoint(new Uri(u)).CloseConnectionGroup(""); lire("/compte"); var w = Stopwatch.StartNew(); par.Invoke(null, new object[] { hs.Take(nb).Select(h => (string)h).ToList(), fils, f }); if (k > 0) t.Add(w.Elapsed.TotalMilliseconds); c = lire("/compte"); } t.Sort(); Dire(nom, t.ToArray()); Console.WriteLine("   " + c); };
    string dos = Path.Combine(Path.GetTempPath(), "cnx"); Directory.CreateDirectory(dos);
    Action<string> prendre = h => St("Nuage", "RecupererObjet", h, Path.Combine(dos, h), null, -1L, CancellationToken.None);
    un("GET 400 objets, 8 à la fois (appli)", 400, 8, prendre); un("GET 400 objets, 16 à la fois", 400, 16, prendre); ServicePointManager.FindServicePoint(new Uri(u)).ConnectionLimit = 32; un("GET 400 objets, 32 à la fois", 400, 32, prendre); un("GET 60 objets, un à la fois", 60, 1, prendre);
    string gz = Path.Combine(dos, "x.gz"); St("Nuage", "Compresser", gz, Hasard(20000, 9)); un("PUT 400 objets, 8 à la fois (appli)", 400, 8, h => St("Nuage", "EnvoyerObjet", h, gz, null, null));
    var app = T("Nuage").GetMethods(Tout).First(m => m.Name == "Appeler"); un("POST JSON 60, un à la fois (Appeler)", 60, 1, h => app.Invoke(null, new object[] { "POST", "/etat", new Dictionary<string, object> { { "a", 1 } }, null, null, 20000, null, null }));
    foreach (bool v in new[] { false, true }) { ServicePointManager.FindServicePoint(new Uri(u)).Expect100Continue = v; ServicePointManager.FindServicePoint(new Uri(u)).UseNagleAlgorithm = v; un("  POST avec Expect et Nagle " + (v ? "allumés" : "coupés (appli)"), 60, 1, h => app.Invoke(null, new object[] { "POST", "/etat", new Dictionary<string, object> { { "a", 1 } }, null, null, 20000, null, null })); }
  }
  class JavaS : System.Web.Script.Serialization.JavaScriptSerializer { public JavaS() { MaxJsonLength = int.MaxValue; } }
  // Un gros corps montant puis descendant, sur une seule connexion : fenêtre et tampon TCP.
  static void Debit(string u, int mo, int tampon) {
    var b = Hasard(mo * 1000000, 5); if (tampon > 0) Console.WriteLine("   ReceiveBufferSize = " + tampon);
    foreach (string sens in new[] { "montant", "descendant" }) { var t = new List<double>(); for (int k = 0; k < 6; k++) { var q = (HttpWebRequest)WebRequest.Create(u + (sens == "montant" ? "/__up" : "/__down?bytes=" + b.Length)); q.Timeout = q.ReadWriteTimeout = 120000; q.UserAgent = "essai"; if (tampon > 0) q.ServicePoint.ReceiveBufferSize = tampon; var w = Stopwatch.StartNew();
        if (sens == "montant") { q.Method = "POST"; q.ContentType = "application/octet-stream"; q.ContentLength = b.Length; q.AllowWriteStreamBuffering = false; using (var s = q.GetRequestStream()) for (int i = 0; i < b.Length; i += 65536) s.Write(b, i, Math.Min(65536, b.Length - i)); using (q.GetResponse()) { } }
        else using (var r = q.GetResponse()) using (var s = r.GetResponseStream()) { var z = new byte[81920]; while (s.Read(z, 0, z.Length) > 0) { } }
        if (k > 0) t.Add(w.Elapsed.TotalMilliseconds); } t.Sort(); Dire(sens + " " + mo + " Mo, une connexion", t.ToArray(), mo); } }
}
