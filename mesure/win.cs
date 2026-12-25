// win.exe <Cloudex.exe> <url> <liste> <dossier> <étiquette> <pause par fichier, ms> : une récupération entière sur un PC vide, vrais délais.
using System; using System.Collections; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Reflection; using System.Threading; using System.Collections.Generic;
class Win : EssaiCommun
{
    static int Main(string[] a)
    {
        var asm = Assembly.LoadFrom(Path.GetFullPath(a[0])); Func<string, Type> T = n => asm.GetType("Cloudex." + n, true);
        bool neuf = T("Nuage").GetField("Silence", BindingFlags.NonPublic | BindingFlags.Static) != null;
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = neuf ? 24 : 16; ThreadPool.SetMinThreads(24, 24);
        ServicePointManager.Expect100Continue = false; ServicePointManager.UseNagleAlgorithm = false;
        T("Connexion").GetField("Url").SetValue(null, a[1]); T("Connexion").GetField("Code").SetValue(null, "ESSAI");
        string racine = Path.Combine(a[3], "monde"), etat = Path.Combine(a[3], "etat"); Directory.CreateDirectory(racine); Directory.CreateDirectory(etat);
        var tf = T("Fichier"); var td = typeof(Dictionary<,>).MakeGenericType(typeof(string), tf); var tm = T("Manifeste"); var m = Activator.CreateInstance(tm); tm.GetField("Generation").SetValue(m, 7L);
        var fs = (IDictionary)tm.GetField("Fichiers").GetValue(m); int i = 0; var attendus = new Dictionary<string, string>();
        foreach (var l in File.ReadAllLines(a[2])) { var x = Activator.CreateInstance(tf); var p = l.Split(' '); tf.GetField("H").SetValue(x, p[0]); tf.GetField("T").SetValue(x, long.Parse(p[1])); string n = "world/region/r." + i++ + ".0.mca"; fs[n] = x; attendus[n] = p[0]; }
        var ts = T("SynchroServeur"); var synchro = Activator.CreateInstance(ts, ServeurLocal(asm, "essai", racine, Path.Combine(a[3], "sauvegardes"), etat)); int pause = int.Parse(a[5]); var c = Stopwatch.StartNew(); var temps = new List<long>();
        ts.GetField("Progression").SetValue(synchro, (Action<string, long, long>)((t, f, n) => { lock (temps) temps.Add(c.ElapsedMilliseconds); Thread.Sleep(pause); }));
        if (pause > 0 && neuf) { var sans = (Func<bool>)T("Nuage").GetField("SansReseau", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null); string avant = ""; var fil = new Thread(() => { while (true) { string v = "SansReseau=" + sans() + " GetIsNetworkAvailable=" + System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(); if (v != avant) Console.WriteLine("    " + a[4] + " à " + c.ElapsedMilliseconds + " ms : " + (avant = v)); Thread.Sleep(500); } }); fil.IsBackground = true; fil.Start(); }
        string fin = "réussit";
        try { ts.GetMethod("Recuperer", new[] { td, tm, typeof(CancellationToken) }).Invoke(synchro, new object[] { Activator.CreateInstance(td, StringComparer.OrdinalIgnoreCase), m, new CancellationTokenSource().Token }); }
        catch (TargetInvocationException ex) { fin = "ECHOUE (" + ex.InnerException.GetType().Name + " " + ex.InnerException.Message + ")"; }
        long ms = c.ElapsedMilliseconds; int bons = attendus.Count(e => { string f = Path.Combine(racine, e.Key.Replace('/', '\\')); return File.Exists(f) && Sha(File.ReadAllBytes(f)) == e.Value; });
        string rec = Path.Combine(etat, "envoi-reception"); long trou = 0; for (int k = 1; k < temps.Count; k++) trou = Math.Max(trou, temps[k] - temps[k - 1]);
        Console.WriteLine("RESULTAT | {0} | {1} | {2} ms | bons {3}/{4} | plus long silence {5} ms | reste {6}", a[4], fin, ms, bons, attendus.Count, trou, Directory.Exists(rec) ? Directory.GetFiles(rec).Length + " dont à moitié " + Directory.GetFiles(rec).Count(f => f.EndsWith(".telechargement")) : "rien");
        return 0;
    }
}
