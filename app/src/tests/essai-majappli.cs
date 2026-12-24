// Essai des gardes de la publication et de la mise à jour de l'appli (MajAppli, Nuage.cs), sur
// l'exe compilé par mcs : aucune fenêtre, aucun réseau. Puis une vraie mise à jour qui retire l'ancienne
// interface, et le nettoyage qui la suit, dans une fausse installation : le dossier de cet essai, à lui seul.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-majappli.exe essai-majappli.cs && mono /tmp/build/essai-majappli.exe <Cloudex.exe>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

static class EssaiMajAppli
{
    static int ok, ko;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    // Ne doivent partir que les fichiers de l'interface locale, jamais un monde, une sauvegarde ou un réglage.
    static void Nettoyer(Type maj)
    {
        string racine = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string[] gardes = { "app/ui/index.html", "app/bin/Microsoft.Web.WebView2.Core.dll", "app/java/bin/java.exe", "LISEZ-MOI.txt",
            "serveurs/principal/world/level.dat", "serveurs/principal/app/ui/copie.png", "sauvegardes/principal/objets/a", "app/serveurs/principal/etat.json",
            "app/moi.json", "app/serveurs.json", "app/connexion.txt", "app/desec.json", "app/cloudflare.json", "app/cle-admin.json", "app/instance.txt",
            "app/webview2/EBWebView/cookies", "app/cache/paper/x.jar" };
        string[] partent = { "app/ui/jeux/minecraft.png", "app/ui/box/free.svg" }, caches = { "app/cache/joueurs/principal/fiches.json", "app/cache/skins/a.png" };
        foreach (var f in gardes.Concat(partent).Concat(caches))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(racine, f)));
            File.WriteAllText(Path.Combine(racine, f), f);
        }
        Func<string, bool> la = f => File.Exists(Path.Combine(racine, f));
        // La version du cloud a exactement ces fichiers de l'appli : rien à télécharger.
        var arbre = maj.GetMethod("Arbre").Invoke(null, null);
        var ici = (IDictionary)arbre.GetType().GetMethod("Analyser").Invoke(arbre, new object[] { null, true });
        foreach (var f in partent) ici.Remove(f);
        var json = maj.Assembly.GetType("SurvieGifi.Manifeste").GetMethod("FichiersJson").Invoke(null, new object[] { ici });
        maj.GetMethod("Appliquer").Invoke(null, new object[] { new Dictionary<string, object> { { "version", 200L }, { "fichiers", json } }, (Action<string, long, long>)((t, f, n) => { }) });
        Cas("mise à jour sans l'ancienne interface : ses fichiers partent", !partent.Any(la));
        var nettoyage = maj.Assembly.GetType("SurvieGifi.Nettoyage");
        string app = Path.Combine(racine, "app");
        Action<int> jour = n => nettoyage.GetMethod("NoterSite").Invoke(null, new object[] { app, new DateTime(2026, 12, n) });
        Action passer = () => nettoyage.GetMethod("Passer").Invoke(null, new object[] { app });
        jour(1); jour(1); jour(2); passer();
        Cas("site affiché deux jours : les caches restent", caches.All(la));
        jour(3); passer();
        Cas("site affiché trois jours : les caches partent, dossiers vides compris", !caches.Any(la) && !Directory.Exists(Path.Combine(app, "ui/jeux")));
        Cas("mondes, sauvegardes et réglages intacts", gardes.All(f => la(f) && File.ReadAllText(Path.Combine(racine, f)) == f));
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var maj = Assembly.LoadFrom(args[0]).GetType("SurvieGifi.MajAppli");
        var manquants = maj.GetMethod("Manquants");
        var pourInstaller = maj.GetMethod("ManquantsPourInstaller");
        var chute = maj.GetMethod("ChuteNette");
        if (manquants == null || pourInstaller == null || chute == null)
        {
            Console.WriteLine("ECHEC MajAppli n'a pas Manquants, ManquantsPourInstaller et ChuteNette");
            return 1;
        }
        var indispensables = (string[])maj.GetField("Indispensables").GetValue(null);
        Func<MethodInfo, IEnumerable<string>, List<string>> appel = (m, liste) => (List<string>)m.Invoke(null, new object[] { liste });
        Func<int, int, bool> chuteNette = (ici, enLigne) => (bool)chute.Invoke(null, new object[] { ici, enLigne });

        var complet = new List<string>(indispensables) { "LISEZ-MOI.txt", "app/ui/jeux/minecraft.png" };
        Cas("dossier complet : rien ne manque", appel(manquants, complet).Count == 0);
        Cas("la casse des chemins ne compte pas", appel(manquants, complet.ConvertAll(c => c.ToUpperInvariant())).Count == 0);
        foreach (var absent in indispensables)
        {
            var sans = complet.FindAll(c => c != absent);
            var m = appel(manquants, sans);
            Cas("sans " + absent + " : publication refusée", m.Count == 1 && m[0] == absent);
        }
        Cas("dossier vide : tout manque", appel(manquants, new List<string>()).Count == indispensables.Length);

        Cas("version du cloud complète : installée", appel(pourInstaller, complet).Count == 0);
        Cas("version du cloud vide : refusée", appel(pourInstaller, new List<string>()).Count == 2);
        Cas("version du cloud sans l'interface : refusée", appel(pourInstaller, complet.FindAll(c => c != "app/ui/index.html")).Count == 1);
        Cas("version du cloud sans Java : installée (seuls l'exe et l'interface sont exigés)",
            appel(pourInstaller, complet.FindAll(c => c != "app/java/bin/java.exe")).Count == 0);

        Cas("première publication (rien en ligne) : pas de chute", !chuteNette(5, 0));
        Cas("autant de fichiers : pas de chute", !chuteNette(600, 600));
        Cas("quelques fichiers en moins (600 -> 560) : pas de chute", !chuteNette(560, 600));
        Cas("un fichier sur cinq en moins (600 -> 480) : chute", chuteNette(480, 600));
        Cas("dossier presque vide (600 -> 9) : chute", chuteNette(9, 600));
        Cas("plus de fichiers : pas de chute", !chuteNette(700, 600));

        Nettoyer(maj);

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
