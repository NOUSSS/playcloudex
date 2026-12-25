// Mesures de l'envoi du monde sur le vrai Windows (branche de mesure, jamais fusionnée).
//   Mesure.exe sha                                          débit du sha256 et de la lecture
//   Mesure.exe vitesse <etiquette> <Cloudex.exe> <dossier> <touchées> <changées> <passages>
//   Mesure.exe tenu <java> <classes> <dossier>              date et taille d'un fichier que Java tient ouvert
//   Mesure.exe jeu <Cloudex.exe> <java> <dossier Paper> <port du Worker local> <tours>
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.IO.Compression; using System.Linq; using System.Net; using System.Reflection; using System.Security.Cryptography; using System.Text; using System.Threading;
class Mesure : EssaiCommun {
  static readonly char S = Path.DirectorySeparatorChar;
  static string Med(List<double> v) { var t = v.OrderBy(x => x).ToList(); return t[t.Count / 2].ToString("0") + " [" + t[0].ToString("0") + "-" + t[t.Count - 1].ToString("0") + "]"; }
  static int Main(string[] a) { Console.OutputEncoding = new UTF8Encoding(false); ServicePointManager.DefaultConnectionLimit = 16; ServicePointManager.Expect100Continue = false; ThreadPool.SetMinThreads(24, 24);
    if (a[0] == "sha") return Debit(); if (a[0] == "vitesse") return Vitesse(a); if (a[0] == "tenu") return Tenu(a); return Jeu(a); }
  static int Debit() { var o = Hasard(64 << 20, 1); Console.WriteLine("cœurs " + Environment.ProcessorCount + ", " + Environment.Version + ", SHA256.Create() = " + SHA256.Create().GetType().Name);
    foreach (var f in new Func<HashAlgorithm>[] { () => SHA256.Create(), () => new SHA256Cng() }) { var t = new List<double>(); string n = ""; for (int i = 0; i < 5; i++) using (var s = f()) { n = s.GetType().Name; var w = Stopwatch.StartNew(); s.ComputeHash(o); t.Add(64000 / w.Elapsed.TotalMilliseconds); } Console.WriteLine(n + " : " + Med(t) + " Mo/s"); } return 0; }
  static object Champ(object o, string n) { return o.GetType().GetField(n).GetValue(o); }
  static object synchro; static Type st; static string etat;
  static void Ouvrir(Assembly asm, string dossier) { etat = dossier + "-etat"; Directory.CreateDirectory(etat); st = asm.GetType("Cloudex.SynchroServeur", true); synchro = Activator.CreateInstance(st, ServeurLocal(asm, "essai", dossier, dossier + "-sauv", etat)); if (S == '/') { var arbre = Champ(synchro, "Arbre"); arbre.GetType().GetField("Separateur").SetValue(arbre, '/'); } }
  static object Appel(string n, params object[] x) { try { return st.GetMethod(n).Invoke(synchro, x); } catch (TargetInvocationException e) { throw new Exception(e.InnerException.GetType().Name + " " + e.InnerException.Message + e.InnerException.StackTrace); } }
  static int Vitesse(string[] a) { var asm = Assembly.LoadFrom(Path.GetFullPath(a[2])); string d = Path.GetFullPath(a[3]) ; int touchees = int.Parse(a[4]), changees = int.Parse(a[5]), passages = int.Parse(a[6]);
    if (Directory.Exists(d)) Directory.Delete(d, true); if (Directory.Exists(d + "-etat")) Directory.Delete(d + "-etat", true); Directory.CreateDirectory(d + S + "world" + S + "region"); long poids = 0;
    Func<int, string> f = i => d + S + "world" + S + "region" + S + "r." + i + ".0.mca"; for (int i = 0; i < touchees; i++) { var o = Hasard((6 + i % 5) << 20, i); poids += o.Length; File.WriteAllBytes(f(i), o); }
    Ouvrir(asm, d); Appel("Analyser", true); int tour = 0;
    Action<int> toucher = n => { tour++; Thread.Sleep(20); for (int i = 0; i < n; i++) using (var x = new FileStream(f(i), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { var b = BitConverter.GetBytes(tour * 1000 + i); x.Position = 4096 + 4 * i; x.Write(b, 0, 4); x.Position = 4096 * 200; x.Write(b, 0, 4); } };
    Func<object, HashSet<string>> empreintes = fs => { var h = new HashSet<string>(); foreach (DictionaryEntry e in (IDictionary)fs) h.Add((string)Champ(e.Value, "H")); return h; };
    foreach (bool final in new[] { false, true }) { toucher(touchees); var connus = empreintes(Champ(Appel("Preparer", Appel("Analyser", false), new HashSet<string>()), "Fichiers"));
      var t = new List<double>(); var cpu = new List<double>(); for (int p = 0; p < passages; p++) { toucher(changees); GC.Collect(); var c0 = Process.GetCurrentProcess().TotalProcessorTime; var w = Stopwatch.StartNew(); var e = Appel("Preparer", Appel("Analyser", final), connus); t.Add(w.Elapsed.TotalMilliseconds); cpu.Add((Process.GetCurrentProcess().TotalProcessorTime - c0).TotalMilliseconds); connus = empreintes(Champ(e, "Fichiers"));
        if (final) { toucher(touchees); connus = empreintes(Champ(Appel("Preparer", Appel("Analyser", false), connus), "Fichiers")); } }
      Console.WriteLine(a[1].PadRight(6) + (final ? " à l'arrêt" : " en jeu   ") + " : " + touchees + " régions touchées (" + (poids >> 20) + " Mo), " + changees + " changées depuis l'envoi d'avant : analyser + préparer " + Med(t) + " ms, processeur " + Med(cpu) + " ms"); }
    Directory.Delete(d, true); return 0; }
  static Process Lancer(string exe, string args, string dossier, Action<string> ligne) { var p = new Process { StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = dossier } }; p.OutputDataReceived += (o, e) => { if (e.Data != null) ligne(e.Data); }; p.Start(); p.BeginOutputReadLine(); return p; }
  static int Tenu(string[] a) { string d = Path.GetFullPath(a[3]); Directory.CreateDirectory(d); string f = d + S + "r.0.0.mca"; File.WriteAllBytes(f, Hasard(4 << 20, 1)); File.SetLastWriteTimeUtc(f, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var fait = new AutoResetEvent(false); var p = Lancer(a[1], "-cp \"" + a[2] + "\" Tenu \"" + f + "\"", d, l => fait.Set()); fait.WaitOne(20000);
    foreach (var quoi in new[] { "ecrire", "forcer", "ecrire", "fermer" }) { var i0 = new FileInfo(f); long d0 = i0.LastWriteTimeUtc.Ticks, t0 = i0.Length; string h0 = Sha(File_(f)); p.StandardInput.WriteLine(quoi); p.StandardInput.Flush(); fait.WaitOne(20000);
      var r = new StringBuilder(); int dodo = 0; foreach (int ms in new[] { 0, 50, 1000, 5000, 15000 }) { Thread.Sleep(ms - dodo); dodo = ms; var i = new FileInfo(f); var par = new DirectoryInfo(d).GetFiles("r.0.0.mca")[0]; r.Append(" ; " + ms + " ms : date " + (i.LastWriteTimeUtc.Ticks != d0 ? "bougée" : "FIGÉE") + ", par le dossier " + (par.LastWriteTimeUtc.Ticks != d0 ? "bougée" : "FIGÉE") + ", contenu " + (Sha(File_(f)) != h0 ? "changé" : "pareil")); if (quoi == "fermer" && ms == 50) break; }
      Console.WriteLine("tenu, " + quoi + r); }
    p.WaitForExit(5000); return 0; }
  static byte[] File_(string f) { using (var x = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var m = new MemoryStream()) { x.CopyTo(m); return m.ToArray(); } }
  static byte[] Complet(string rel, byte[] o) { if (!rel.EndsWith(".mca") || o.Length < 8192 || o.Length % 4096 == 0) return o; Array.Resize(ref o, (o.Length + 4095) / 4096 * 4096); return o; }
  // Un vrai Paper joue (blocs posés, tronçons gardés chargés, régions tenues ouvertes) et le vrai Cloudex.exe envoie comme en jeu, à chaque tour.
  static int Jeu(string[] a) { var asm = Assembly.LoadFrom(Path.GetFullPath(a[1])); string d = Path.GetFullPath(a[3]); url = "http://127.0.0.1:" + a[4]; int tours = int.Parse(a[5]);
    asm.GetType("Cloudex.Connexion").GetField("Url").SetValue(null, url); asm.GetType("Cloudex.Connexion").GetField("Code").SetValue(null, "ESSAI");
    var queue = new List<string>(); var journal = new List<string>(); Process p = Lancer(a[2], "-Xmx2G -Dpaper.disablePluginRemapping=true -jar paper.jar nogui", d, l => { lock (queue) queue.Add(l); });
    Func<string, int, bool> attendre = (mot, s) => { var w = Stopwatch.StartNew(); while (w.Elapsed.TotalSeconds < s) { lock (queue) { int i = queue.FindIndex(l => l.Contains(mot)); if (i >= 0) { queue.RemoveRange(0, i + 1); return true; } } if (p.HasExited) break; Thread.Sleep(50); } lock (queue) foreach (var l in queue.Skip(Math.Max(0, queue.Count - 15))) Console.WriteLine("   | " + l); return false; };
    Action<string> dire = c => { p.StandardInput.WriteLine(c); p.StandardInput.Flush(); };
    if (!attendre("Done (", 400)) { Cas("Paper démarre", false); return 1; } Cas("Paper démarre", true);
    dire("gamerule doMobSpawning true"); int[] cx = { -500, 0, 500, 1000, 1500 }; foreach (int x in cx) dire("forceload add " + x + " 0 " + (x + 110) + " 110"); Thread.Sleep(25000);
    Ouvrir(asm, d); st.GetField("Journal").SetValue(synchro, (Action<string>)(t => { lock (journal) journal.Add(t); }));
    var rep = asm.GetType("Cloudex.Nuage").GetMethod("Appeler").Invoke(null, new object[] { "POST", "/prendre", new Dictionary<string, object> { { "machine", "pc" }, { "pseudo", "Essai" } }, null, null, 20000, null, null }); string jeton = (string)((Dictionary<string, object>)Champ(rep, "Donnees"))["jeton"]; long gen = 0;
    var etats = new Dictionary<string, object[]>(); int figees = 0, changees = 0, enteteMuette = 0, manquees = 0, relues = 0; var tp = new List<double>();
    Func<string, bool> sauver = quoi => { lock (queue) queue.Clear(); dire("save-off"); dire("save-all flush"); return attendre("Saved the game", 120); };
    dire("save-off"); sauver(""); Appel("Analyser", true);   // l'index du lancement : tout ce qui est là est « à jour »
    foreach (var f in Directory.GetFiles(d + S + "world", "*.mca", SearchOption.AllDirectories)) { var o = File_(f); var i = new FileInfo(f); etats[f] = new object[] { i.Length, i.LastWriteTimeUtc.Ticks, Sha(o), Sha(o.Take(8192).ToArray()) }; } dire("save-on");
    for (int t = 0; t < tours; t++) { bool fin = t == tours - 1;
      for (int k = 0; k < 40; k++) dire("setblock " + (cx[(t + k) % (t % 2 == 0 ? 2 : 5)] + (k * 7) % 110) + " " + (150 + t) + " " + (k * 13 % 110) + " " + (t % 2 == 0 ? "stone" : "gold_block")); dire("summon pig 5 200 5"); Thread.Sleep(4000);
      if (fin) { dire("stop"); p.WaitForExit(120000); } else if (!sauver("")) { Cas("save-all", false); break; }
      var w = Stopwatch.StartNew(); var fs = Appel("Analyser", fin); var vus = (IDictionary)fs; int muets = 0, n = 0; double tAnalyse = w.Elapsed.TotalMilliseconds; var nuls = new HashSet<string>(); foreach (DictionaryEntry e in vus) if (Champ(e.Value, "H") == null) nuls.Add((string)e.Key);
      var local = Champ(synchro, "Local"); var connus = local == null ? new HashSet<string>() : (HashSet<string>)local.GetType().GetMethod("Hashes").Invoke(local, null); w.Restart(); var envoi = Appel("Preparer", fs, connus); tp.Add(tAnalyse + w.Elapsed.TotalMilliseconds);
      foreach (var f in Directory.GetFiles(d + S + "world", "*.mca", SearchOption.AllDirectories)) { var o = File_(f); var i = new FileInfo(f); var apres = new object[] { i.Length, i.LastWriteTimeUtc.Ticks, Sha(o), Sha(o.Take(8192).ToArray()) }; object[] av; string rel = f.Substring(d.Length + 1).Replace(S, '/'); bool lue = nuls.Contains(rel); if (lue) relues++;
        if (etats.TryGetValue(f, out av) && (string)av[2] != (string)apres[2]) { n++; if ((long)av[0] == (long)apres[0] && (long)av[1] == (long)apres[1]) muets++; if ((string)av[3] == (string)apres[3]) { enteteMuette++; Console.WriteLine("   entête pareille : " + rel + ", taille " + av[0] + " -> " + apres[0] + ", date " + ((long)av[1] == (long)apres[1] ? "figée" : "bougée")); } if (!lue && !fin) { manquees++; Console.WriteLine("   pas vue : " + rel + ", date " + av[1] + " -> " + apres[1]); } } etats[f] = apres; }
      changees += n; figees += muets; dire_(fin, dire);
      envoi.GetType().GetField("EnJeu").SetValue(envoi, !fin); var m = Appel("Publier", envoi, jeton, gen, "Essai", true); gen = (long)Champ(m, "Generation");
      // Chaque fichier publié se relit dans le cloud avec la bonne empreinte ; Minecraft arrêté, c'est aussi celui du disque.
      int faux = 0, compares = 0; foreach (DictionaryEntry e in (IDictionary)Champ(m, "Fichiers")) { string rel = (string)e.Key, h = (string)Champ(e.Value, "H"); if (!rel.EndsWith(".mca")) continue; compares++; using (var r = WebRequest.Create(url + "/objet/" + h).GetResponse()) using (var gz = new GZipStream(r.GetResponseStream(), CompressionMode.Decompress)) using (var mem = new MemoryStream()) { gz.CopyTo(mem); if (Sha(mem.ToArray()) != h) faux++; } string ici = d + S + rel.Replace('/', S); if (etats.ContainsKey(ici) && Sha(Complet(rel, fin ? File_(ici) : new byte[0])) != h && fin) faux++; }
      Cas("tour " + (t + 1) + (fin ? " (arrêt)" : "") + " : " + n + " régions changées, " + muets + " sans que taille ni date bougent ; " + compares + " régions du cloud relues, génération " + gen, faux == 0); }
    if (!p.HasExited) { dire("stop"); if (!p.WaitForExit(60000)) p.Kill(); }
    Console.WriteLine("BILAN jeu : " + changees + " changements de régions, " + figees + " sans date ni taille neuves, " + enteteMuette + " sans entête neuve, " + manquees + " pas vues par l'appli ; " + relues + " relectures ; analyser + préparer " + Med(tp) + " ms"); foreach (var l in journal.Where(x => x.Contains("différence")).Take(4)) Console.WriteLine("   " + l);
    Cas("aucun changement de région manqué", manquees == 0); Console.WriteLine(ok + " réussis, " + ko + " en échec"); return ko == 0 ? 0 : 1; }
  static void dire_(bool fin, Action<string> dire) { if (!fin) dire("save-on"); }
}
