// Mesure de la réception du monde avec le vrai code (réflexion sur Cloudex.exe).
// mesure.exe <Cloudex.exe> <port> <dossier du PC> <action> [args…] ; une action par processus (pic mémoire).
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq;
using System.Net; using System.Reflection; using System.Threading;
static class Mesure
{
    const BindingFlags Tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Assembly appli; static object synchro; static string dossier;
    static Type T(string n) { return appli.GetType("Cloudex." + n, true); }
    static object Lire(object o, string n) { var f = o.GetType().GetField(n, Tout); return f != null ? f.GetValue(o) : o.GetType().GetProperty(n, Tout).GetValue(o, null); }
    static object Appel(MethodInfo m, object o, object[] a) { try { return m.Invoke(o, a); } catch (TargetInvocationException ex) { throw ex.InnerException; } }
    static object Faire(object o, string n, params object[] a) { return Appel(o.GetType().GetMethods(Tout).First(m => m.Name == n && m.GetParameters().Length == a.Length), o, a); }
    static object Statique(string t, string n, params object[] a) { return Appel(T(t).GetMethods(Tout).First(m => m.Name == n && m.GetParameters().Length == a.Length), null, a); }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr p, long[] c);
    static long Proc(string f, string cle) { if (cle == "VmHWM:") { var q = Process.GetCurrentProcess(); q.Refresh(); return q.PeakWorkingSet64 / 1024; } var c = new long[6]; try { GetProcessIoCounters(Process.GetCurrentProcess().Handle, c); } catch (EntryPointNotFoundException) { } return cle == "rchar:" ? c[3] : c[4]; }
    static T_ Phase<T_>(string nom, Func<T_> f)
    {
        var p = Process.GetCurrentProcess(); double cpu = p.TotalProcessorTime.TotalMilliseconds; long l = Proc("/proc/self/io", "rchar:"), e = Proc("/proc/self/io", "wchar:"); int gc = GC.CollectionCount(0), gc2 = GC.CollectionCount(1);
        var c = Stopwatch.StartNew(); T_ r; string err = "";
        try { r = f(); } catch (Exception ex) { r = default(T_); err = " ERREUR " + ex.GetType().Name + " " + ex.Message; }
        long ms = c.ElapsedMilliseconds; p.Refresh();
        Console.WriteLine("{0,-22} {1,7} ms  cpu {2,7:0} ms  lus {3,6} Mo  écrits {4,6} Mo  gc {5}/{6}  pic {7} Mo{8}", nom, ms, p.TotalProcessorTime.TotalMilliseconds - cpu,
            (Proc("/proc/self/io", "rchar:") - l) / 1000000, (Proc("/proc/self/io", "wchar:") - e) / 1000000, GC.CollectionCount(0) - gc, GC.CollectionCount(1) - gc2, Proc("/proc/self/status", "VmHWM:") / 1024, err);
        return r;
    }
    static void Main(string[] a)
    {
        appli = Assembly.LoadFrom(a[0]); dossier = a[2]; string action = a[3];
        // Comme Program.Main.
        ServicePointManager.DefaultConnectionLimit = 2 * (int)T("Nuage").GetField("Transferts").GetValue(null); int x, y; ThreadPool.GetMinThreads(out x, out y); ThreadPool.SetMinThreads(Math.Max(x, 3 * (int)T("Nuage").GetField("Transferts").GetValue(null)), y);
        if (Environment.GetEnvironmentVariable("ERR") == "libre") HttpWebRequest.DefaultMaximumErrorResponseLength = -1;
        if (Environment.GetEnvironmentVariable("SHA") == "cng") System.Security.Cryptography.CryptoConfig.AddAlgorithm(typeof(System.Security.Cryptography.SHA256Cng), "System.Security.Cryptography.SHA256", "SHA256");
        Console.OutputEncoding = new System.Text.UTF8Encoding(false); ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.Expect100Continue = false; ServicePointManager.UseNagleAlgorithm = false;
        T("Connexion").GetField("Url").SetValue(null, a[1]); T("Connexion").GetField("Code").SetValue(null, "ESSAI");
        string sauv = Path.Combine(dossier, "sauvegardes");
        if (action != "sauver" && action != "lister" && action != "reduire" && action != "sortir") Monter();
        long g = a.Length > 4 && action == "recevoir" ? long.Parse(a[4]) : 0;
        if (action == "recevoir")
        {
            var total = Stopwatch.StartNew();
            var fichiers = Phase("Analyser", () => Faire(synchro, "Analyser", true));
            var m = Phase("Telecharger (liste)", () => Faire(synchro, "Telecharger", g));
            Stopwatch place = null;
            synchro.GetType().GetField("Progression").SetValue(synchro, (Action<string, long, long>)((t, f, n) => { if (f == n) place = Stopwatch.StartNew(); }));
            Phase("Recuperer", () => Faire(synchro, "Recuperer", fichiers, m, CancellationToken.None));
            Console.WriteLine("dont mise en place     {0,7} ms", place == null ? -1 : place.ElapsedMilliseconds);
            Console.WriteLine("TOTAL                  {0,7} ms", total.ElapsedMilliseconds);
        }
        else if (action == "envoyer")   // premier envoi d'un monde entier
        {
            var total = Stopwatch.StartNew(); synchro.GetType().GetField("Local").SetValue(synchro, null);
            var f = Phase("Analyser", () => Faire(synchro, "Analyser", true)); var e = Phase("Preparer", () => Faire(synchro, "Preparer", f, new HashSet<string>()));
            string jeton = "jeton"; long base_ = 0;   // vrai Worker (worker-mesure) : place prise d'abord
            var rep = Statique("Nuage", "Appeler", "POST", "/prendre", new Dictionary<string, object> { { "machine", "pc" }, { "pseudo", "Moi" } }, null, null, 20000, null, null); var dn = (Dictionary<string, object>)Lire(rep, "Donnees"); if (dn.ContainsKey("jeton")) { jeton = (string)dn["jeton"]; base_ = Convert.ToInt64(dn["generation"]); }
            Phase("Publier", () => Faire(synchro, "Publier", e, jeton, base_, "Moi", true)); Console.WriteLine("TOTAL                  {0,7} ms", total.ElapsedMilliseconds);
        }
        else if (action == "analyser") Phase("Analyser", () => Faire(synchro, "Analyser", true));
        else if (action == "sauver")   // sauver <manifeste.json> <racine à plat> : une sauvegarde de fin de partie
        {
            var m = Statique("Manifeste", "Depuis", Statique("Json", "Lire", a[4]));
            Phase("Creer", () => Statique("SauvegardesLocales", "Creer", sauv, "auto", a[5], Lire(m, "Fichiers"), 0L, "Moi", null));
        }
        else if (action == "petits")   // <n> petits fichiers dans le monde
        { for (int i = 0; i < int.Parse(a[4]); i++) { string f = Path.Combine(dossier, "monde", "world", "region", "r." + i + ".0.mca"); Directory.CreateDirectory(Path.GetDirectoryName(f)); var o = new byte[5000]; new Random(i).NextBytes(o); File.WriteAllBytes(f, o); } }
        else if (action == "lister")
        {
            Phase("Derniere", () => Statique("SauvegardesLocales", "Derniere", sauv)); Phase("Derniere (2e)", () => Statique("SauvegardesLocales", "Derniere", sauv));
            Phase("Lister", () => Statique("SauvegardesLocales", "Lister", sauv)); Phase("Trier", () => Statique("SauvegardesLocales", "Trier", sauv));
        }
        else if (action == "sortir") Phase("Sortir " + a[4], () => Statique("SauvegardesLocales", "Sortir", sauv, a[4], a[5]));
        else if (action == "reduire") { Phase("Reduire", () => Statique("SauvegardesLocales", "Reduire", sauv, CancellationToken.None)); Phase("Reduire (2e)", () => Statique("SauvegardesLocales", "Reduire", sauv, CancellationToken.None)); }
    }
    static void Monter()
    {
        string etat = Path.Combine(dossier, "etat"); Directory.CreateDirectory(etat); Directory.CreateDirectory(Path.Combine(dossier, "monde"));
        var ici = Activator.CreateInstance(T("ServeurLocal")); Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
        champ("Id", "essai"); champ("Dossier", Path.Combine(dossier, "monde")); champ("Sauvegardes", Path.Combine(dossier, "sauvegardes"));
        champ("Index", Path.Combine(etat, "index.json")); champ("Manifeste", Path.Combine(etat, "manifeste.json")); champ("EtatLocal", Path.Combine(etat, "etat.json")); champ("Envoi", Path.Combine(etat, "envoi"));
        synchro = Phase("SynchroServeur()", () => Activator.CreateInstance(T("SynchroServeur"), ici));
        if (Path.DirectorySeparatorChar == '/') { var arbre = Lire(synchro, "Arbre"); arbre.GetType().GetField("Separateur").SetValue(arbre, '/'); }
        
    }
}
