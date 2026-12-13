// Essai des gardes de la publication et de la mise à jour de l'appli (MajAppli, Nuage.cs), sur
// l'exe compilé par mcs : aucune fenêtre, aucun réseau, aucun fichier touché.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-majappli.exe essai-majappli.cs && mono /tmp/build/essai-majappli.exe <Cloudex.exe>
using System;
using System.Collections.Generic;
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
        Cas("version du cloud sans rathole.exe : installée (seuls l'exe et l'interface sont exigés)",
            appel(pourInstaller, complet.FindAll(c => c != "app/playit/rathole.exe")).Count == 0);

        Cas("première publication (rien en ligne) : pas de chute", !chuteNette(5, 0));
        Cas("autant de fichiers : pas de chute", !chuteNette(600, 600));
        Cas("quelques fichiers en moins (600 -> 560) : pas de chute", !chuteNette(560, 600));
        Cas("un fichier sur cinq en moins (600 -> 480) : chute", chuteNette(480, 600));
        Cas("dossier presque vide (600 -> 9) : chute", chuteNette(9, 600));
        Cas("plus de fichiers : pas de chute", !chuteNette(700, 600));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
