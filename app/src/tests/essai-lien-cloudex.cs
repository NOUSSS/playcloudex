// Essai de LienCloudex.SeulLeLien (Cloudex.cs) : quand l'appli est lancée par un lien cloudex://,
// aucune option glissée à côté du lien n'est gardée ; et des lancements où l'appli se déclare à Windows
// pour ces liens. Sur l'exe compilé par mcs : ni fenêtre, ni
// réseau, ni fichier, ni registre.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-lien-cloudex.exe essai-lien-cloudex.cs && mono /tmp/build/essai-lien-cloudex.exe <Cloudex.exe>
using System;
using System.Linq;
using System.Reflection;
using System.Text;

static class EssaiLienCloudex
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
        var type = Assembly.LoadFrom(args[0]).GetType("SurvieGifi.LienCloudex");
        var methode = type == null ? null : type.GetMethod("SeulLeLien");
        if (methode == null)
        {
            Console.WriteLine("ECHEC LienCloudex.SeulLeLien n'existe pas");
            return 1;
        }
        Func<string[], string> lu = a => string.Join(" | ", (string[])methode.Invoke(null, new object[] { a }));
        const string exe = @"C:\Jeux\Cloudex.exe", lien = "cloudex://serveur/lagon";

        Cas("sans lien, rien ne change", lu(new[] { exe, "--serveur=test", "--auto" }) == exe + " | --serveur=test | --auto");
        Cas("sans argument, rien ne change", lu(new[] { exe }) == exe);
        Cas("un lien seul reste seul", lu(new[] { exe, lien }) == exe + " | " + lien);
        // Ce que donne « "exe" "%1" » quand le lien contient un guillemet : cloudex://serveur/lagon" --publier-appli "
        Cas("lien suivi de --publier-appli : l'option tombe", lu(new[] { exe, lien, "--publier-appli", "" }) == exe + " | " + lien);
        Cas("lien suivi de --creer et --auto : les options tombent", lu(new[] { exe, lien, "--creer=x:26.2", "--auto" }) == exe + " | " + lien);
        Cas("option placée avant le lien : elle tombe aussi", lu(new[] { exe, "--sotf-saves=C:\\x", lien }) == exe + " | " + lien);
        Cas("la casse du schéma ne compte pas", lu(new[] { exe, "CLOUDEX://serveur/lagon", "--auto" }) == exe + " | CLOUDEX://serveur/lagon");
        Cas("--redemarrage (ajouté par l'appli après une mise à jour) est gardé", lu(new[] { exe, lien, "--auto", "--redemarrage" }) == exe + " | " + lien + " | --redemarrage");
        Cas("un lien mal formé reste un lien : pas d'option non plus", lu(new[] { exe, "cloudex:n'importe quoi", "--auto" }) == exe + " | cloudex:n'importe quoi");
        Cas("deux liens : seul le premier est gardé", lu(new[] { exe, lien, "cloudex://serveur/autre?code=ABCD" }) == exe + " | " + lien);

        // Site d'une installation guidée : le lien dit chez qui est le serveur.
        var lire = type.GetMethod("Lire");
        Func<string, string> parts = a => string.Join(" | ", ((string[])lire.Invoke(null, new object[] { a })).Select(x => x ?? "-"));
        Cas("lien d'avant, sans installation", parts(lien) == "lagon | - | -");
        Cas("lien d'une installation guidée", parts("cloudex://serveur/lagon@Cloudex-7f3k2p") == "lagon | - | cloudex-7f3k2p");
        Cas("installation, barre finale et code", parts("cloudex://serveur/lagon@cloudex-7f3k2p/?code=abcd-efgh") == "lagon | ABCD-EFGH | cloudex-7f3k2p");
        Cas("installation mal formée : aucun serveur", parts("cloudex://serveur/lagon@a.b/c") == "- | - | -");

        // « Ouvrir Cloudex » d'un navigateur pas connecté : mêmes morceaux, et lui seul rouvre le site.
        var relie = type.GetMethod("Relie");
        Cas("relier : serveur, installation et code", parts("cloudex://relier/lagon@cloudex-7f3k2p?code=abcd-efgh") == "lagon | ABCD-EFGH | cloudex-7f3k2p");
        Cas("relier ne se confond pas avec serveur", (bool)relie.Invoke(null, new object[] { "cloudex://relier/lagon" }) && !(bool)relie.Invoke(null, new object[] { lien }));

        // Suivi dans l'onglet : pas de fenêtre. Un lien inconnu ou « serveur » en ouvre une.
        var sans = type.GetMethod("SansFenetre");
        Func<string, bool> cachee = l => (bool)sans.Invoke(null, new object[] { l });
        Cas("fond et relier : sans fenêtre", cachee("cloudex://fond/lagon@cloudex-7f3k2p") && cachee("cloudex://relier/lagon") && parts("cloudex://fond/lagon") == "lagon | - | -");
        Cas("serveur, lien vide ou mal formé : avec sa fenêtre", !cachee(lien) && !cachee(null) && !cachee("cloudex:") && !cachee("cloudex://fond/a b"));

        // Seule une appli lancée normalement se déclare à Windows pour les liens (Program.Main).
        var options = type.Assembly.GetType("SurvieGifi.Options");
        Func<string[], bool> essai = a => (bool)options.GetField("Test").GetValue(Activator.CreateInstance(options, new object[] { a }));
        Cas("lancement normal : l'appli prend les liens du site", !essai(new[] { exe }) && !essai(new[] { exe, lien }));
        Cas("lancement d'essai : elle les laisse à l'appli installée", essai(new[] { exe, "--auto" }) && essai(new[] { exe, "--sotf-saves=/tmp/saves" }));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
