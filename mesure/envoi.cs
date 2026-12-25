// Le vrai envoi en jeu (Analyser(false) + Preparer + Publier) contre worker-mesure.mjs.
// mono bench-envoi.exe <Cloudex.exe> <port> <dossier monde> <regions> <modifiees> <reps> <rtt> <r2ms> <debit> [final]
// Avant chaque répétition, « node muter.mjs <monde> <modifiees> <graine> » réécrit des tronçons (hors chrono).
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Reflection; using System.Text; using System.Threading; using System.Web.Script.Serialization;
static class B {
  [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr p, long[] c); static int fd = 0; static void flock(int a, int b) { }
  static string url; static JavaScriptSerializer J = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
  static Dictionary<string, object> Local(string methode, string ch, string corps = null) {
    var q = (HttpWebRequest)WebRequest.Create(url + ch); q.Method = methode; q.Timeout = 60000;
    if (methode == "POST") { var b = Encoding.UTF8.GetBytes(corps ?? ""); q.ContentLength = b.Length; using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length); }
    using (var r = q.GetResponse()) using (var l = new StreamReader(r.GetResponseStream())) return (Dictionary<string, object>)J.DeserializeObject(l.ReadToEnd()); }
  static long Lus() { var c = new long[6]; try { GetProcessIoCounters(Process.GetCurrentProcess().Handle, c); } catch (EntryPointNotFoundException) { } return c[3]; }
  static string Med(List<double> v) { var t = v.OrderBy(x => x).ToList(); return t[t.Count / 2].ToString("0") + " [" + t[0].ToString("0") + "-" + t[t.Count - 1].ToString("0") + "]"; }
  static int Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false);
    var asm = Assembly.LoadFrom(a[0]); url = a[1]; string monde = a[2]; int regions = int.Parse(a[3]), modif = int.Parse(a[4]), reps = int.Parse(a[5]); bool final = a.Length > 9 && a[9] == "final";
    Func<string, Type> T = n => asm.GetType("Cloudex." + n, true);
    if (Environment.GetEnvironmentVariable("SHA") == "cng") System.Security.Cryptography.CryptoConfig.AddAlgorithm(typeof(System.Security.Cryptography.SHA256Cng), "System.Security.Cryptography.SHA256", "SHA256"); ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = 16; ServicePointManager.Expect100Continue = false; ServicePointManager.UseNagleAlgorithm = false; ThreadPool.SetMinThreads(24, 24);
    T("Connexion").GetField("Url").SetValue(null, url); T("Connexion").GetField("Code").SetValue(null, "ESSAI");
    var ici = Activator.CreateInstance(T("ServeurLocal")); Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
    string etat = monde + "-etat"; Directory.CreateDirectory(etat);
    champ("Id", "essai"); champ("Dossier", monde); champ("Sauvegardes", monde + "-sauv"); champ("Index", etat + "/index.json"); champ("Manifeste", etat + "/manifeste.json"); champ("EtatLocal", etat + "/etat.json"); champ("Envoi", etat + "/envoi");
    var st = T("SynchroServeur"); var sy = Activator.CreateInstance(st, ici); if (Path.DirectorySeparatorChar == '/') { var arbre = st.GetField("Arbre").GetValue(sy); arbre.GetType().GetField("Separateur").SetValue(arbre, '/'); }
    
    var journal = new List<string>(); st.GetField("Journal").SetValue(sy, (Action<string>)(t => { lock (journal) journal.Add(t); }));
    Local("POST", "/essai/reglages?rtt=0&r2=0&debit=0");
    var rep = T("Nuage").GetMethod("Appeler").Invoke(null, new object[] { "POST", "/prendre", new Dictionary<string, object> { { "machine", "pc" }, { "pseudo", "Essai" } }, null, null, 20000, null, null });
    string jeton = (string)((Dictionary<string, object>)rep.GetType().GetField("Donnees").GetValue(rep))["jeton"];
    // Mise en place : analyse complète (index), objets faux semés, première génération, puis vrai envoi des régions qui vont changer.
    var f0 = st.GetMethod("Analyser").Invoke(sy, new object[] { true });
    var tousJson = T("Manifeste").GetMethod("FichiersJson").Invoke(null, new object[] { f0 });
    Local("POST", "/essai/semer", J.Serialize(new Dictionary<string, object> { { "fichiers", tousJson } }));
    long gen = 0; Func<object, object> publier = e => { var m = st.GetMethod("Publier").Invoke(sy, new object[] { e, jeton, gen, "Essai", true }); gen = (long)m.GetType().GetField("Generation").GetValue(m); return m; };
    var vide = Activator.CreateInstance(T("Envoi")); vide.GetType().GetField("Fichiers").SetValue(vide, f0); publier(vide);
    Func<object> hashes = () => { var l = st.GetField("Local").GetValue(sy); return l.GetType().GetMethod("Hashes").Invoke(l, null); };
    int touchees = int.Parse(Environment.GetEnvironmentVariable("TOUCHEES") ?? "0"); Action<int> muter = g => { var p = Process.Start(new ProcessStartInfo("node", Environment.GetEnvironmentVariable("MUTER") + " " + monde + " " + (g == 1 ? Math.Max(touchees, modif) : modif) + " " + g) { UseShellExecute = false }); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("muter"); };
    var tA = new List<double>(); var tP = new List<double>(); var tE = new List<double>(); var tT = new List<double>(); var cpu = new List<double>(); var lus = new List<double>(); var cw = new List<double>(); Dictionary<string, object> c = null;
    for (int i = -1; i < reps; i++) {   // -1 : premier envoi réel des régions changées (entier), pas compté
      muter(i + 2);
      if (i >= 0) Local("POST", "/essai/oublier");
      Local("GET", "/essai/compte?zero=1");
      if (i >= 0) { Local("POST", "/essai/reglages?rtt=" + a[6] + "&r2=" + a[7] + "&debit=" + a[8]); ServicePointManager.FindServicePoint(new Uri(url)).CloseConnectionGroup(""); }
      if (i >= 0) { Local("GET", "/essai/compte?zero=1"); GC.Collect(); }
      if (i == 0 || (i > 0 && modif > 5)) if (Environment.GetEnvironmentVariable("SANS_VERROU") == null) flock(fd, 2); long l0 = Lus(); var p0 = Process.GetCurrentProcess().TotalProcessorTime; var w = Stopwatch.StartNew();
      var f = st.GetMethod("Analyser").Invoke(sy, new object[] { final }); double x1 = w.Elapsed.TotalMilliseconds;
      var e = st.GetMethod("Preparer").Invoke(sy, new object[] { f, hashes() }); double x2 = w.Elapsed.TotalMilliseconds;
      e.GetType().GetField("EnJeu").SetValue(e, true);
      publier(e); double x3 = w.Elapsed.TotalMilliseconds; var p1 = Process.GetCurrentProcess().TotalProcessorTime; long l1 = Lus();
      if (modif > 5 || i == reps - 1) flock(fd, 8); Local("POST", "/essai/reglages?rtt=0&r2=0&debit=0"); c = Local("GET", "/essai/compte?zero=1");
      if (i < 0) { var ec = T("TuilesCarte").GetField("enCours", BindingFlags.NonPublic | BindingFlags.Static); while ((bool)ec.GetValue(null)) Thread.Sleep(100); continue; }
      tA.Add(x1); tP.Add(x2 - x1); tE.Add(x3 - x2); tT.Add(x3); cpu.Add((p1 - p0).TotalMilliseconds); lus.Add((l1 - l0) / 1024.0); cw.Add(Convert.ToDouble(c["cpuMs"]));
    }
    Console.WriteLine((Environment.GetEnvironmentVariable("ETIQ") ?? "") + (touchees > 0 ? "[" + touchees + " touchées avant] " : "") + "R=" + regions + " M=" + modif + " rtt=" + a[6] + " r2=" + a[7] + " debit=" + a[8] + (final ? " FINAL" : "") + " | total " + Med(tT) + " ms = analyser " + Med(tA) + " + preparer " + Med(tP) + " + publier " + Med(tE)
      + " | cpu appli " + Med(cpu) + " ms, lus " + Med(lus) + " Ko | cpu worker " + Med(cw) + " ms");
    Console.WriteLine("   " + J.Serialize(c)); foreach (var l in journal.Skip(Math.Max(0, journal.Count - 2))) Console.WriteLine("   " + l);
    return 0; } }
