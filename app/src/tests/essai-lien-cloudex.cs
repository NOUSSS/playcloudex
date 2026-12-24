// Essai de LienCloudex.SeulLeLien : lancée par un lien cloudex://, l'appli ne garde aucune option glissée à
// côté.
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
        var type = Assembly.LoadFrom(args[0]).GetType("Cloudex.LienCloudex");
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
        Cas("option placée avant le lien : elle tombe aussi", lu(new[] { exe, "--serveur=test", lien }) == exe + " | " + lien);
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
        Cas("relier : site d'une installation faite avec les scripts", parts("cloudex://relier/lagon@cloudex.exemple.fr?code=abcd-efgh") == "lagon | ABCD-EFGH | cloudex.exemple.fr");
        Cas("fond et relier : sans fenêtre", cachee("cloudex://fond/lagon@cloudex-7f3k2p") && cachee("cloudex://relier/lagon") && parts("cloudex://fond/lagon") == "lagon | - | -");
        Cas("serveur, lien vide ou mal formé : avec sa fenêtre", !cachee(lien) && !cachee(null) && !cachee("cloudex:") && !cachee("cloudex://fond/a b"));

        // Seule une appli lancée normalement se déclare à Windows pour les liens (Program.Main).
        var options = type.Assembly.GetType("Cloudex.Options");
        Func<string[], bool> essai = a => (bool)options.GetField("Test").GetValue(Activator.CreateInstance(options, new object[] { a }));
        Cas("lancement normal : l'appli prend les liens du site", !essai(new[] { exe }) && !essai(new[] { exe, lien }));
        Cas("lancement d'essai : elle les laisse à l'appli installée", essai(new[] { exe, "--auto" }) && essai(new[] { exe, "--synchro-seule" }));

        // Plusieurs groupes sur ce PC (Groupes.cs) : au départ, celui demandé, celui du lien, sinon le dernier affiché.
        string racine = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "groupes-" + Guid.NewGuid().ToString("N"));
        Action<string, string, string> groupe = (nom, url, serveur) =>
        {
            string app = System.IO.Path.Combine(nom == null ? racine : System.IO.Path.Combine(racine, "groupes", nom), "app");
            System.IO.Directory.CreateDirectory(app);
            if (url != null) System.IO.File.WriteAllText(System.IO.Path.Combine(app, "connexion.txt"), "url=" + url);
            if (serveur != null) System.IO.File.WriteAllText(System.IO.Path.Combine(app, "serveurs.json"), "{\"serveurs\":[{\"id\":\"" + serveur + "\",\"nom\":\"x\",\"code\":\"ABCD\"}]}");
        };
        groupe(null, "https://jeux.exemple.workers.dev", "lagon");
        groupe("cloudex-7f3k2p", "https://cloudex.cloudex-7f3k2p.workers.dev", "bande");
        groupe("mien", null, null);
        var depart = type.Assembly.GetType("Cloudex.Groupes").GetMethod("Depart");
        Func<string[], string> part = a => (string)depart.Invoke(null, new object[] { racine, new[] { exe }.Concat(a).ToArray() }) ?? "-";
        string dernier = System.IO.Path.Combine(racine, "app", "groupe.txt");
        Cas("groupes : la racine sans rien d'autre", part(new string[0]) == "-");
        Cas("groupes : celui demandé, jamais un dossier inventé", part(new[] { "--groupe=mien" }) == "mien" && part(new[] { "--groupe=../x" }) == "-" && part(new[] { "--groupe=absent" }) == "-");
        Cas("groupes : le lien choisit celui qui a ce serveur", part(new[] { "cloudex://serveur/bande@cloudex-7f3k2p" }) == "cloudex-7f3k2p" && part(new[] { lien }) == "-");
        // Un site dit par un lien ou noté par un groupe ne choisit pas où va un code (AjouterAilleurs demande au site son cloud).
        System.IO.File.WriteAllText(System.IO.Path.Combine(racine, "groupes", "cloudex-7f3k2p", "app", "instance.txt"), "site=cloudex.exemple.fr");
        Cas("groupes : un site retrouve un serveur déjà là, jamais où envoyer un code", part(new[] { "cloudex://serveur/bande@cloudex.exemple.fr" }) == "cloudex-7f3k2p"
            && part(new[] { "cloudex://serveur/lagon@cloudex.exemple.fr?code=ABCD-EFGH" }) == "-");
        var libre = type.Assembly.GetType("Cloudex.Groupes").GetMethod("NomLibre");
        Func<string, string> dossier = chez => (string)libre.Invoke(null, new object[] { racine, chez });
        Cas("groupes : un cloud nouveau n'a jamais le dossier d'un autre", dossier("cloudex-7f3k2p") == "cloudex-7f3k2p-2" && dossier("mien") == "mien-2" && dossier("a.b") == "a-b");
        // Le sien : « mien », sauf si ce dossier a déjà un cloud. Celui qui n'en a pas encore ressert.
        var mien = type.Assembly.GetType("Cloudex.Groupes").GetMethod("NomMien");
        Func<string> sien = () => (string)mien.Invoke(null, new object[] { racine });
        string libreMien = sien(), prise = System.IO.Path.Combine(racine, "groupes", "mien", "app", "connexion.txt");
        System.IO.File.WriteAllText(prise, "url=https://cloudex.mien.workers.dev");
        Cas("groupes : son propre cloud ne s'installe jamais dans le dossier d'un autre", libreMien == "mien" && sien() == "mien-2");
        System.IO.File.Delete(prise);
        var guidee = type.Assembly.GetType("Cloudex.Connexion").GetMethod("InstallationDe");
        Cas("installation guidée, même à nom à point : l'appli n'en vient pas", guidee.Invoke(null, new object[] { "https://cloudex.x.1abc.workers.dev" }) != null);
        System.IO.File.WriteAllText(dernier, "cloudex-7f3k2p");
        Cas("groupes : le dernier affiché, sauf lien ou demande", part(new string[0]) == "cloudex-7f3k2p" && part(new[] { lien }) == "-" && part(new[] { "--groupe=" }) == "-");
        Cas("groupes : une publication part toujours de la racine", part(new[] { "--publier-appli" }) == "-");
        System.IO.File.WriteAllText(dernier, "mien");
        Cas("groupes : un groupe encore vide ne se rouvre pas tout seul", part(new string[0]) == "-");
        System.IO.Directory.Delete(racine, true);

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
