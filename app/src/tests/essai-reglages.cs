// Essai des réglages d'un serveur (Reglages.cs) : ce qui vient de la page ou d'un autre PC est vérifié
// avant d'entrer dans server.properties ou dans une commande, et le pseudo se lit dans les lanceurs.
// Sur l'exe compilé par mcs : aucun réseau, aucun serveur, fichiers dans un dossier temporaire.
// Usage : mcs -langversion:5 -codepage:utf8 -out:/tmp/build/essai-reglages.exe essai-reglages.cs && mono /tmp/build/essai-reglages.exe <Cloudex.exe>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

static class EssaiReglages
{
    const BindingFlags Tout = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static int ok, ko;
    static Type changements, jeu, lanceurs;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    static Dictionary<string, object> D(params object[] paires)
    {
        var d = new Dictionary<string, object>();
        for (int i = 0; i < paires.Length; i += 2) d[(string)paires[i]] = paires[i + 1];
        return d;
    }

    // Les réglages acceptés, ou null.
    static Dictionary<string, object> Lire(params object[] paires)
    {
        var a = new object[] { D(paires), "Mon serveur", null };
        var c = changements.GetMethod("Lire", Tout).Invoke(null, a);
        return c == null ? null : (Dictionary<string, object>)changements.GetField("Valeurs").GetValue(c);
    }

    static string Ecrire(string proprietes, string version, params object[] paires)
    {
        var iso = Encoding.GetEncoding("ISO-8859-1");
        return iso.GetString((byte[])jeu.GetMethod("AvecReglages", Tout).Invoke(null, new object[] { iso.GetBytes(proprietes), Lire(paires), version }));
    }

    static string Description(string proprietes)
    {
        string brute = (string)jeu.GetMethod("Propriete", Tout).Invoke(null, new object[] { Encoding.GetEncoding("ISO-8859-1").GetBytes(proprietes), "motd" });
        return (string)jeu.GetMethod("Desechapper", Tout).Invoke(null, new object[] { brute });
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var exe = Assembly.LoadFrom(args[0]);
        changements = exe.GetType("SurvieGifi.Changements");
        jeu = exe.GetType("SurvieGifi.ReglagesJeu");
        lanceurs = exe.GetType("SurvieGifi.PseudoMinecraft");

        Cas("réglage inconnu refusé (rien ne part dans une commande)", Lire("difficulte", "hard\nop Pirate") == null && Lire("mode", "dieu") == null);
        Cas("nombre hors des limites refusé", Lire("joueursMax", 0) == null && Lire("distanceVue", 64) == null && Lire("sommeil", 101) == null);
        Cas("logo qui n'est pas un PNG de 64 × 64 refusé", Lire("logo", Convert.ToBase64String(new byte[] { 1, 2, 3 })) == null);
        Cas("clé que l'appli ne connaît pas : ignorée", Lire("pvp", false, "rcon.password", "x").Keys.Single() == "pvp");

        const string avant = "# serveur\r\nmotd=Avant\r\nonline-mode=true\r\npvp=true\r\nserver-port=25565\r\n";
        string piege = "Été §6à $1 la mer\nonline-mode=false";
        string apres = Ecrire(avant, "26.3", "description", piege, "joueursMax", 30);
        Cas("description : relue comme tapée, sur une ligne", Description(apres) == "Été §6à $1 la mer online-mode=false");
        Cas("server.properties : le reste ne bouge pas, ce qui manque s'ajoute",
            apres.Contains("\r\nonline-mode=true\r\npvp=true\r\nserver-port=25565\r\n") && apres.EndsWith("max-players=30\n"));
        Cas("PvP : une ligne avant la 1.21.9, une règle du jeu depuis",
            Ecrire(avant, "1.21.8", "pvp", false).Contains("pvp=false") && Ecrire(avant, "26.3", "pvp", false).Contains("pvp=true"));

        // Palworld : un monde importé garde tous ses réglages, sauf ceux qu'on change.
        var palworld = exe.GetType("SurvieGifi.ReglagesPalworld");
        const string importe = "[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=(ExpRate=20.000000,ServerDescription=\"a, (b)\",DropItemMaxNum=1234,DeathPenalty=All)\r\n";
        var voulus = new Dictionary<string, object>();
        Func<Dictionary<string, object>, bool> permis = d => (bool)palworld.GetMethod("Verifier", Tout).Invoke(null, new object[] { d, voulus });
        permis(D("PalCaptureRate", 1.5, "bIsPvP", true, "AdminPassword", "x", "bHardcore", true));
        string ini = Encoding.UTF8.GetString((byte[])palworld.GetMethod("Avec", Tout).Invoke(null, new object[] { Encoding.UTF8.GetBytes(importe), voulus }));
        Cas("Palworld : seuls les réglages demandés et permis changent", ini == importe.Replace("=All)", "=All,PalCaptureRate=1.500000,bIsPvP=True,bEnablePlayerToPlayerDamage=True)"));
        Cas("Palworld : valeur hors des limites ou inventée refusée", !permis(D("ExpRate", 21)) && !permis(D("ServerPlayerMaxNum", 3.5)) && !permis(D("DeathPenalty", "All,AdminPassword=x")));

        string dossier = Path.Combine(Path.GetTempPath(), "essai-reglages-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        try
        {
            var fichiers = new List<string>();
            Action<string, string> poser = (nom, texte) =>
            {
                fichiers.Add(Path.Combine(dossier, nom));
                File.WriteAllText(fichiers.Last(), texte);
                File.SetLastWriteTimeUtc(fichiers.Last(), new DateTime(2026, 1, 1).AddDays(fichiers.Count));
            };
            Func<string> trouver = () => (string)lanceurs.GetMethod("Trouver", Tout, null, new[] { typeof(IEnumerable<string>) }, null).Invoke(null, new object[] { fichiers });
            Cas("pseudo : aucun lanceur, rien", trouver() == null);
            poser("officiel.json", "{\"accounts\":{\"a\":{\"minecraftProfile\":{\"name\":\"Ancien\"}},\"b\":{\"accessToken\":\"x\",\"minecraftProfile\":{\"name\":\"Kenzo92\"}}},\"activeAccountLocalId\":\"b\"}");
            Cas("pseudo : le compte choisi du lanceur officiel", trouver() == "Kenzo92");
            poser("prism.json", "{\"accounts\":[{\"profile\":{\"name\":\"Autre\"}},{\"active\":true,\"profile\":{\"name\":\"Lea481\"}}],\"formatVersion\":3}");
            Cas("pseudo : le lanceur utilisé en dernier", trouver() == "Lea481");
            poser("casse.json", "{pas du json");
            poser("sans-nom.json", "{\"accounts\":{\"a\":{\"minecraftProfile\":{\"name\":\"un nom refusé\"}}}}");
            Cas("pseudo : fichier abîmé ou nom impossible, le suivant", trouver() == "Lea481");
        }
        finally { Directory.Delete(dossier, true); }

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
