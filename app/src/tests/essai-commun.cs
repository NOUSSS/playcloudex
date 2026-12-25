// Ce que partagent les essai-*.cs, compilé avec chacun par essais-mono.sh.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

class EssaiCommun
{
    protected static int ok, ko;
    protected static string url;

    protected static void Cas(string nom, bool bon, string detail = "")
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom + (bon || detail == "" ? "" : " : " + detail));
        if (bon) ok++; else ko++;
    }

    protected static string Sha(byte[] o) { using (var s = SHA256.Create()) return string.Concat(s.ComputeHash(o).Select(b => b.ToString("x2"))); }
    protected static byte[] Hasard(int taille, int graine) { var o = new byte[taille]; new Random(graine).NextBytes(o); return o; }

    protected static Dictionary<string, object> Local(string methode, string chemin)
    {
        var req = (HttpWebRequest)WebRequest.Create(url + chemin);
        req.Method = methode;
        if (methode == "POST") req.ContentLength = 0;
        using (var rep = req.GetResponse())
        using (var l = new StreamReader(rep.GetResponseStream()))
            return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(l.ReadToEnd());
    }

    // Vingt tronçons de Minecraft dans un .mca, compressés par l'appli (type Regions) ; la graine change chacun un peu.
    protected static byte[] Region(Type regions, int graine)
    {
        var compresser = regions.GetMethod("Compresser", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var r = new List<byte>(new byte[8192]);
        for (int i = 0; i < 20; i++)
        {
            var c = (byte[])compresser.Invoke(null, new object[] { Hasard(3000, i).Concat(Encoding.ASCII.GetBytes("tours:" + graine)).Concat(new byte[5000]).ToArray() });
            int n = (c.Length + 4095) / 4096, ou = r.Count / 4096;
            r[4 * i + 1] = (byte)(ou >> 8); r[4 * i + 2] = (byte)ou; r[4 * i + 3] = (byte)n;
            r.AddRange(c); r.AddRange(new byte[n * 4096 - c.Length]);
        }
        return r.ToArray();
    }

    // Un ServeurLocal de l'appli : un PC, son monde, et ce qu'il en sait dans « etat ».
    protected static object ServeurLocal(Assembly appli, string id, string dossier, string sauvegardes, string etat)
    {
        var ici = Activator.CreateInstance(appli.GetType("Cloudex.ServeurLocal", true));
        Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
        champ("Id", id); champ("Dossier", dossier); champ("Sauvegardes", sauvegardes);
        champ("Index", Path.Combine(etat, "index.json")); champ("Manifeste", Path.Combine(etat, "manifeste.json"));
        champ("EtatLocal", Path.Combine(etat, "etat.json")); champ("Envoi", Path.Combine(etat, "envoi"));
        return ici;
    }
}
