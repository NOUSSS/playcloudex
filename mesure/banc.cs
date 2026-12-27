// banc.exe <Cloudex.exe> <box http://ip:5000> windows|ouvrir|deux <réglage JSON> <fois> <titre>
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Reflection; using System.Text; using System.Threading;
static class Banc {
  const BindingFlags Tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; static Assembly appli; static string box;
  static Type T(string n) { return appli.GetType("Cloudex." + n, true); }
  static string Http(string c, string corps) { using (var w = new WebClient { Proxy = null, Encoding = Encoding.UTF8 }) return corps == null ? w.DownloadString(box + c) : w.UploadString(box + c, corps); }
  static object Lire(object o, string nom) { return o.GetType().InvokeMember(nom, BindingFlags.GetProperty, null, o, null); }
  static string F(object o, string n) { return Convert.ToString(o.GetType().GetField(n).GetValue(o)); }
  static void Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false); appli = Assembly.LoadFrom(a[0]); box = a[1]; string r = a[3].Replace('\'', '"'); int fois = int.Parse(a[4]);
    int x, y; ThreadPool.GetMinThreads(out x, out y); ThreadPool.SetMinThreads(Math.Max(x, 24), y); ServicePointManager.Expect100Continue = false; ServicePointManager.UseNagleAlgorithm = false;
    string ip = (string)T("ConnexionDirecte").GetMethod("IpLocale", Tout).Invoke(null, null);
    var temps = new List<double>(); var dits = new List<string>();
    for (int i = 0; i < fois; i++) {
      if (box != "-") Http("/reglage", r);
      if (a[2].StartsWith("windows")) {
        var f = new Thread(() => { var c = Stopwatch.StartNew(); object nat = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.NATUPnP")); double cree = c.Elapsed.TotalSeconds, plus = 0; object l = null; int n = 0;
          while (c.Elapsed.TotalSeconds < 20 && l == null) { double d = c.Elapsed.TotalSeconds; try { l = Lire(nat, "StaticPortMappingCollection"); } catch (Exception e) { Console.WriteLine("   " + (e.InnerException ?? e).Message); } n++; plus = Math.Max(plus, c.Elapsed.TotalSeconds - d); if (l == null) { if (a[2].EndsWith("join")) Thread.CurrentThread.Join(100); else Thread.Sleep(100); } }
          Console.WriteLine("   objet créé {0:0.00} s, liste {1} à {2:0.00} s, {3} demandes, la plus longue {4:0.00} s", cree, l == null ? "absente" : "là", c.Elapsed.TotalSeconds, n, plus); });
        f.SetApartmentState(a[2].EndsWith("mta") ? ApartmentState.MTA : ApartmentState.STA); f.Start(); f.Join(); if (box != "-") Console.WriteLine("   " + Http("/etat", null)); continue;
      }
      var j = new List<string>(); object o = null; string dit; var w = Stopwatch.StartNew();
      try { o = T("ConnexionDirecte").GetMethods(Tout).First(m => m.Name == "Ouvrir" && m.GetParameters().Length == 5).Invoke(null, new object[] { "TCP", 25601, 25005, ip, new Action<string>(j.Add) }); dit = F(o, "Methode") + " " + F(o, "IpExterne"); }
      catch (TargetInvocationException e) { dit = "échec : " + e.InnerException.Message; }
      temps.Add(w.Elapsed.TotalSeconds); dits.Add(dit); if (i == 0) { Console.WriteLine("   journal : " + string.Join(" | ", j)); }
      Thread.Sleep(300); if (box != "-") { var e = Http("/etat", null); if (i == 0) Console.WriteLine("   box : " + e); }
      if (o != null) { T("ConnexionDirecte").GetMethod("Fermer", Tout).Invoke(null, new[] { o }); if (box != "-") { string e = Http("/etat", null); if (!e.Contains("\"red\": {}")) Console.WriteLine("   RESTE OUVERT " + e); } }
      Thread.Sleep(box != "-" && r.Contains("\"rssdp\"") ? 9000 : 500);   // les réponses en retard d'un essai ne servent pas au suivant
    }
    if (temps.Count > 0) { temps.Sort(); Console.WriteLine("RESULTAT {0,-46} {1,6:0.00} s [{2:0.00}-{3:0.00}] x{4} {5}", a[5], temps[temps.Count / 2], temps[0], temps[temps.Count - 1], fois, string.Join(" ; ", dits.Distinct())); }
  }
}
