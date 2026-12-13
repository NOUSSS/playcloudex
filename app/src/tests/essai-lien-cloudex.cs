// Essai de LienCloudex.SeulLeLien (Cloudex.cs) : quand l'appli est lancée par un lien cloudex://,
// aucune option glissée à côté du lien n'est gardée. Sur l'exe compilé par mcs : ni fenêtre, ni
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

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
