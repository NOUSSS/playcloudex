// parcours.exe <Cloudex.exe> <box http://ip:5000 ou -> <réglage JSON> <manuel oui|non> <ip publique d'essai> <titre> : de « Héberger » à l'adresse prête, avec les
// vraies méthodes VerifierBox et EssayerDirect de la fenêtre, sans la montrer, et un faux Worker ici. Le démarrage du jeu n'est pas compté (0 s).
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Text; using System.Text.RegularExpressions; using System.Threading; using System.Windows.Forms;
static class Parcours {
  const BindingFlags Tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; static Assembly appli; static string box, ipEssai; static bool manuel; static object fen; static Type tf; static readonly List<string> vus = new List<string>(); static Stopwatch H;
  static Type T(string n) { return appli.GetType("Cloudex." + n, true); }
  static string Http(string c, string corps) { if (box == "-") return "{\"red\": {}}"; using (var w = new WebClient { Proxy = null, Encoding = Encoding.UTF8 }) return corps == null ? w.DownloadString(box + c) : w.UploadString(box + c, corps); }
  static void Met(string n, object v) { var f = tf.GetField(n, Tout); if (f == null) throw new Exception("champ " + n); f.SetValue(fen, v); }
  static object Lit(string n) { return tf.GetField(n, Tout).GetValue(fen); }
  static bool Entre() { return manuel || !Http("/etat", null).Contains("\"red\": {}"); }
  static void Servir(TcpClient c) { using (c) { var s = c.GetStream(); var o = new List<byte>(); string t = ""; int fin = -1, taille = 0; var b = new byte[8192];
      while (true) { int n = s.Read(b, 0, b.Length); if (n <= 0) return; o.AddRange(b.Take(n)); t = Encoding.UTF8.GetString(o.ToArray()); if (fin < 0 && (fin = t.IndexOf("\r\n\r\n")) >= 0) { var m = Regex.Match(t, @"(?i)content-length: (\d+)"); taille = m.Success ? int.Parse(m.Groups[1].Value) : 0; if (Regex.IsMatch(t, "(?i)expect: 100")) { var x = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); s.Write(x, 0, x.Length); } } if (fin >= 0 && o.Count >= fin + 4 + taille) break; }
      string chemin = t.Split(' ')[1], corps = t.Substring(fin + 4), r = "{\"ok\":true}";
      if (chemin == "/direct/essai") { bool joint = false; if (Entre()) try { using (var j = new TcpClient(new IPEndPoint(IPAddress.Parse(ipEssai), 0))) { j.Connect(ipEssai, 25005); joint = new StreamReader(j.GetStream()).ReadLine() == Regex.Match(corps, "\"mot\":\"([0-9a-f]+)").Groups[1].Value; } } catch (Exception e) { Console.WriteLine("   essai : " + e.Message); }
        r = "{\"ok\":true,\"joignable\":" + (joint ? "true" : "false") + ",\"ip\":\"82.66.1.2\",\"fai\":\"orange\"}"; }
      if (chemin == "/direct") r = "{\"ok\":true,\"direct\":true,\"joignable\":" + (Entre() ? "true" : "false") + "}";
      if (chemin.StartsWith("/direct")) lock (vus) vus.Add(H.Elapsed.TotalSeconds.ToString("0.00") + " " + chemin + " " + Regex.Replace(corps, "\"(jeton|mot)\":\"[^\"]*\",?", "") + " -> " + r);
      var q = Encoding.UTF8.GetBytes(r); var h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + q.Length + "\r\nConnection: close\r\n\r\n"); s.Write(h, 0, h.Length); s.Write(q, 0, q.Length); } }
  [STAThread] static void Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false); string dos = Path.GetDirectoryName(Path.GetFullPath(a[0])); AppDomain.CurrentDomain.AssemblyResolve += (o, e) => { string f = Path.Combine(dos, "bin", new AssemblyName(e.Name).Name + ".dll"); return File.Exists(f) ? Assembly.LoadFrom(f) : null; };
    appli = Assembly.LoadFrom(a[0]); box = a[1]; manuel = a[3] == "oui"; ipEssai = a[4]; int x, y; ThreadPool.GetMinThreads(out x, out y); ThreadPool.SetMinThreads(Math.Max(x, 24), y);
    Http("/reglage", a[2].Replace('\'', '"')); var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); new Thread(() => { while (true) { var c = l.AcceptTcpClient(); new Thread(() => { try { Servir(c); } catch (Exception e) { Console.WriteLine("   worker : " + e.Message); } }) { IsBackground = true }.Start(); } }) { IsBackground = true }.Start();
    T("Connexion").GetField("Url", Tout).SetValue(null, "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port); T("Connexion").GetField("Code", Tout).SetValue(null, "CODE");
    tf = T("FenetrePrincipale"); bool win = Path.DirectorySeparatorChar == '\\'; var opt = Activator.CreateInstance(T("Options"), new object[] { new string[0] });
    if (win) { fen = Activator.CreateInstance(tf, Tout, null, new[] { opt }, null); foreach (var n in new[] { "minuteurNuage", "minuteurConsole" }) ((System.Windows.Forms.Timer)Lit(n)).Stop(); }
    else { fen = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(tf); foreach (var f in tf.GetFields(Tout | BindingFlags.DeclaredOnly)) if (!f.IsStatic && f.FieldType.IsGenericType && f.FieldType.Namespace == "System.Collections.Generic" && f.FieldType.IsClass && f.Name != "box") f.SetValue(fen, Activator.CreateInstance(f.FieldType)); Met("options", opt); Met("moi", Activator.CreateInstance(T("Moi"))); Met("port", 25005); Met("directEtat", ""); }
    var s = Activator.CreateInstance(T("InfosServeur")); s.GetType().GetField("Id").SetValue(s, "essai"); s.GetType().GetField("Nom").SetValue(s, "Essai"); s.GetType().GetField("Code").SetValue(s, "CODE"); s.GetType().GetField("Joignable").SetValue(s, true); Met("actuel", s);
    var ici = tf.GetProperty("Ici", Tout).GetValue(fen, null); string ports = (string)ici.GetType().GetField("Ports").GetValue(ici); Directory.CreateDirectory(Path.GetDirectoryName(ports)); File.WriteAllText(ports, "{\"java\":25601,\"bedrock\":19201}");
    double lance = -1, pret = -1; bool parti = false; H = Stopwatch.StartNew();
    Action suite = () => { lance = H.Elapsed.TotalSeconds; Met("jeton", "jeton"); Met("serveur", Process.GetCurrentProcess()); Met("etat", Enum.Parse(tf.GetNestedType("Etat", Tout), "EnLigne")); Met("directPrevu", true); Met("gardeDirect", true); };
    var m = new System.Windows.Forms.Timer { Interval = 15 }; m.Tick += (o, e) => {
      try {
        if (lance >= 0 && !parti) { parti = true; tf.GetMethod("EssayerDirect", Tout).Invoke(fen, null); }
        if (parti && pret < 0 && (string)Lit("directEtat") == "actif") pret = H.Elapsed.TotalSeconds;
        var bo = Lit("box") as Dictionary<string, object>; bool bloque = bo != null && (string)bo["etat"] == "bloque";
        if (bloque || H.Elapsed.TotalSeconds > 90 || parti && !(bool)Lit("directEnCours")) { m.Stop(); double fini = H.Elapsed.TotalSeconds;
          Console.WriteLine("RESULTAT {0,-44} clic -> lancé {1:0.00} s ; prêt -> adresse {2} ; en tout {3} ; fini {4:0.00} s{5}", a[5], bloque ? fini : lance, pret < 0 ? "jamais" : (pret - lance).ToString("0.00") + " s", pret < 0 ? "-" : pret.ToString("0.00") + " s", fini, bloque ? " ; BLOQUÉ (" + bo["cas"] + ")" : "");
          lock (vus) foreach (var v in vus) Console.WriteLine("   " + v); var op = Lit("directOuverture"); Console.WriteLine("   ouverture : " + (op == null ? "aucune" : op.GetType().GetField("Methode").GetValue(op) + " " + op.GetType().GetField("IpExterne").GetValue(op)));
          foreach (var j in ((List<string>)Lit("historique"))) Console.WriteLine("   " + j);
          Met("serveur", null); tf.GetMethod("FermerDirect", Tout).Invoke(fen, null); Thread.Sleep(1500); if (!Http("/etat", null).Contains("\"red\": {}")) Console.WriteLine("   RESTE OUVERT " + Http("/etat", null)); Environment.Exit(0); } }
      catch (Exception ex) { Console.WriteLine("ECHEC " + (ex.InnerException ?? ex)); Environment.Exit(1); } };
    m.Start();
    var debut = new System.Windows.Forms.Timer { Interval = 50 }; debut.Tick += (o, e) => { debut.Stop(); H.Restart(); if (win) tf.GetMethod("VerifierBox", Tout).Invoke(fen, new object[] { suite, false }); else { if (tf.GetField("boxALaMain", Tout) != null) Met("boxALaMain", manuel); suite(); } }; debut.Start();
    Application.Run(new ApplicationContext());
  }
}
