// Essai du rapport de plantage (Plantage.Tri) : rien de ce qui désigne quelqu'un ne reste dans les lignes du journal, et
// ce qui sert à comprendre la panne y reste. Usage : essai-plantage.exe <Cloudex.exe> [journal à trier]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

class EssaiPlantage : EssaiCommun
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var type = Assembly.LoadFrom(args[0]).GetType("Cloudex.Plantage");
        var tri = type.GetNestedType("Tri");
        Func<string[], string[], string[]> trie = (noms, lignes) =>
        {
            var t = Activator.CreateInstance(tri, new object[] { noms, lignes });
            return lignes.Select(l => (string)tri.GetMethod("Ligne").Invoke(t, new object[] { l })).ToArray();
        };
        if (args.Length > 1) { foreach (var l in trie(new string[0], File.ReadAllLines(args[1]))) Console.WriteLine(l); return 0; }

        const string h = "2026-12-25 03:12:44 ";
        // Aucun de ces noms n'est donné à l'appli.
        var prives = new[] { "Zorblax_62", "Kévinou", "Lagunéa", "Dupontel", "potesdelagunea", "93.184.21.7", "2a01:cb00:1234:5678::9", "ZK4P-7QXM", "7QXM", "kevin.d@exemple.fr", "exemple.fr", "76561198000000001", "Tom", "Kenzo92", "Survie Lagon" };
        var entrees = new[]
        {
            h + "[Appli] Serveur affiché : Lagunéa.",
            h + "[Appli] Zorblax_62 joue sans être noté dans la liste des joueurs : le cloud n'a pas pris son pseudo.",
            h + "[Appli] Kévinou, Zorblax_62 s'est connecté : arrêt automatique annulé, le serveur reste allumé.",
            h + "[Appli] Création du serveur « Lagunéa » ratée : code ZK4P-7QXM",
            h + "[Appli] Le site est maintenant à jeux.potesdelagunea.fr.",
            h + "[Appli] Site pas affiché : https://jeux.potesdelagunea.fr/entrer#abc et 93.184.21.7:25601, 2a01:cb00:1234:5678::9",
            h + "[Appli] Domaine pas relié : kevin.d@exemple.fr, compte 76561198000000001",
            h + "[Appli] Monde pas envoyé : Impossible d'ouvrir C:\\Users\\Dupontel\\Cloudex\\serveurs\\lagunéa\\world\\level.dat",
            h + "[Appli] Serveur affiché : Survie Lagon.",
            h + "[Appli] Monde pas envoyé : C:\\Users\\Tom\\Cloudex, Kenzo92, Tom",
            h + "> op Zorblax_62",
        };
        string sorti = string.Join("\n", trie(new string[0], entrees));
        foreach (var p in prives) Cas("caché sans être connu : " + p, !Regex.IsMatch(sorti, @"(?<!\w)" + Regex.Escape(p) + @"(?!\w)", RegexOptions.IgnoreCase), sorti);

        // « Monde » et « Serveur » sont aussi des mots de Cloudex : cachés parce que l'appli les connaît, ou que la ligne dit qui c'est.
        Cas("un pseudo connu, même mot courant", !trie(new[] { "Monde" }, new[] { h + "[Appli] Monde est parti." })[0].Contains("Monde"));
        Cas("un pseudo que le journal désigne", !string.Join("", trie(new string[0], new[] { h + "[Appli] Serveur est refusé sur Lagunéa : expulsé.", h + "[Appli] Serveur, Kévinou" })).Contains("Serveur"));

        Func<string, string> seul = l => trie(new string[0], new[] { l })[0];
        foreach (var l in new[]
        {
            h + "[Appli] Le serveur s'est arrêté tout seul (code -1073741819).",
            h + "[Appli] Démarrage du serveur…",
            "   at Cloudex.FenetrePrincipale.FinServeur2 (System.Diagnostics.Process p) [0x00000]",
            "   à Cloudex.FenetrePrincipale.<FinServeur2>d__12.MoveNext()",
        }) Cas("gardé : " + l.Trim(), seul(l).TrimEnd() == l || (l[0] == ' ' && l.StartsWith(seul(l)) && seul(l).EndsWith(")")), seul(l));
        string erreur = seul(h + "[Appli] Erreur fatale (autre fil) : System.IO.IOException: Zorblax_62 0x80070020 ---> System.Net.WebException: x");
        Cas("types d'erreur et codes gardés", erreur.Contains("Erreur fatale (autre fil) : System.IO.IOException") && erreur.Contains("0x80070020") && erreur.Contains("System.Net.WebException") && !erreur.Contains("Zorblax"), erreur);

        var est = type.GetMethod("EstUn");
        string dossier = Path.Combine(Path.GetTempPath(), "plantage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dossier, "crash-reports"));
        Func<int, bool> plante = code => (bool)est.Invoke(null, new object[] { code, dossier, DateTime.UtcNow.AddMinutes(-1) });
        Cas("« /stop » en jeu ou Windows qui ferme : pas un plantage", !plante(0) && !plante(0x40010004) && !plante(unchecked((int)0xC000013A)));
        File.WriteAllText(Path.Combine(dossier, "crash-reports", "crash.txt"), "x");
        Cas("code d'erreur, ou rapport laissé par Minecraft : un plantage", plante(1) && plante(0));
        Directory.Delete(dossier, true);

        if (Environment.OSVersion.Platform == PlatformID.Win32NT) SousWindows(type, seul);

        Console.WriteLine("\n" + ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }

    // Témoin, version de Windows et messages d'erreur : seulement un vrai Windows les donne.
    static void SousWindows(Type type, Func<string, string> seul)
    {
        var chemins = type.Assembly.GetType("Cloudex.Chemins");
        Func<string, object, object> appel = (nom, x) => type.GetMethod(nom).Invoke(null, x == null ? null : new[] { x });
        Func<bool> attend = () => (bool)type.GetProperty("Attend").GetValue(null, null);
        Directory.CreateDirectory((string)chemins.GetField("App").GetValue(null));
        File.WriteAllText((string)chemins.GetField("JournalAppli").GetValue(null), "2026-12-25 03:12:44 [Appli] Démarrage du serveur…\r\n");
        appel("Ouvrir", null);
        appel("Fermer", null);
        appel("Ouvrir", null);
        Cas("fermé normalement : aucun rapport", !attend());
        appel("Jeu", "Palworld");
        appel("Ouvrir", null);
        Cas("arrêté d'un coup : un rapport attend", attend());
        var r = (Dictionary<string, object>)appel("Lire", new string[0]);
        Cas("rapport : jeu, Windows et journal", (string)r["jeu"] == "Palworld" && Regex.IsMatch((string)r["windows"], @"^Windows 1\d .*\(\d+\.\d+\)$") && ((string)r["journal"]).Contains("Démarrage du serveur"), r["windows"] + " / " + r["journal"]);
        type.GetMethod("Oublier").Invoke(null, new object[] { new Dictionary<string, object> { { "quand", 1L } } });
        Cas("répondre à un ancien rapport garde le plus récent", attend());
        type.GetMethod("Oublier").Invoke(null, new object[] { r });
        Cas("répondu : plus rien n'attend", !attend());
        appel("Fermer", null);
        string message = null;
        try { File.ReadAllText(Path.Combine(Path.GetTempPath(), "Zorblax_62", "absent.txt")); }
        catch (IOException ex) { message = seul("2026-12-25 03:12:44 [Appli] Monde pas envoyé : " + ex.Message); }
        Cas("message de Windows gardé, sans le nom", message.Contains("Could not find a part of the path") && !message.Contains("Zorblax"), message);
    }
}
