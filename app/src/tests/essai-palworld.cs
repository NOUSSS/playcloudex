// Essai de Palworld.Installer quand le serveur dédié est déjà là : Steam muet ne doit pas retenir le
// lancement. SteamCMD est un petit script sh. Linux seulement, dans un dossier à part avec une copie de
// Cloudex.exe : mono essai-palworld.exe Avec le vrai SteamCMD : mono essai-palworld.exe <dossier de
// steamcmd.sh> (dit ce que l'appli en comprend).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

static class EssaiPalworld
{
    static int ok, ko;
    static string appels, manifeste, steamcmd;
    static MethodInfo installer;
    static readonly List<string> journal = new List<string>();

    static void Cas(string nom, bool bon, string detail)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom + (bon ? "" : " : " + detail));
        if (bon) ok++; else ko++;
    }

    static void Script(string corps)
    {
        File.WriteAllText(steamcmd, "#!/bin/sh\necho \"$*\" >> '" + appels + "'\n" + corps + "\n", new UTF8Encoding(false));
        Process.Start("chmod", "+x '" + steamcmd + "'").WaitForExit();
        File.Delete(appels);
    }

    static void Installee(string version, string etat)
    {
        File.WriteAllText(manifeste, "\"AppState\"\n{\n\t\"appid\"\t\t\"2394010\"\n\t\"StateFlags\"\t\t\"" + etat + "\"\n\t\"buildid\"\t\t\"" + version + "\"\n\t\"TargetBuildID\"\t\t\"0\"\n}\n");
    }

    // Secondes prises, ou -1 si l'appel n'a pas fini en « max » secondes ; l'erreur levée dans « erreur ».
    static double Lancer(int max, out string erreur)
    {
        string e = null;
        journal.Clear();
        Action<string> noter = l => { lock (journal) journal.Add(l); };
        Action<string, long, long> progression = (t, f, n) => { };
        var fil = new Thread(() => { try { installer.Invoke(null, new object[] { noter, progression }); } catch (TargetInvocationException ex) { e = ex.InnerException.Message; } });
        fil.IsBackground = true;
        var duree = Stopwatch.StartNew();
        fil.Start();
        bool fini = fil.Join(max * 1000);
        erreur = e;
        return fini ? duree.Elapsed.TotalSeconds : -1;
    }

    static string Vu(double s, string erreur)
    {
        lock (journal) return s + " s, erreur " + erreur + ", journal : " + string.Join(" | ", journal.ToArray());
    }

    static bool MiseAJourDemandee() { return File.Exists(appels) && File.ReadAllText(appels).Contains("+app_update"); }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string racine = AppDomain.CurrentDomain.BaseDirectory;
        var type = Assembly.LoadFrom(Path.Combine(racine, "Cloudex.exe")).GetType("Cloudex.Palworld");
        installer = type.GetMethod("Installer");
        steamcmd = (string)type.GetField("SteamCmd").GetValue(null);
        string exe = (string)type.GetField("Exe").GetValue(null), dossier = (string)type.GetField("Dossier").GetValue(null);
        appels = Path.Combine(racine, "appels.txt");
        manifeste = Path.Combine(Path.Combine(dossier, "steamapps"), "appmanifest_2394010.acf");
        Directory.CreateDirectory(Path.GetDirectoryName(steamcmd));
        Directory.CreateDirectory(Path.GetDirectoryName(manifeste));
        File.WriteAllText(exe, "");
        string erreur;
        double s;

        if (args.Length == 1)
        {
            Script("cd '" + args[0] + "' && exec ./steamcmd.sh \"$@\"");
            Installee("0", "4");
            var derniere = type.GetMethod("DerniereVersion", BindingFlags.NonPublic | BindingFlags.Static);
            Action<string> noter = Console.WriteLine;
            var p = new object[] { noter, false };
            var duree = Stopwatch.StartNew();
            Console.WriteLine("Version chez Steam : " + derniere.Invoke(null, p) + ", répondu : " + p[1] + ", " + duree.Elapsed.TotalSeconds + " s");
            return 0;
        }

        var limite = type.GetField("SecondesVersion", BindingFlags.NonPublic | BindingFlags.Static);
        if (limite != null) limite.SetValue(null, 2);
        // Forme relevée sur le vrai SteamCMD (les depots, avec leur propre « public », viennent avant).
        const string INFOS = "printf '\"2394010\"\\n{\\n\\t\"depots\"\\n\\t{\\n\\t\\t\"1004\"\\n\\t\\t{\\n\\t\\t\\t\"manifests\"\\n\\t\\t\\t{\\n\\t\\t\\t\\t\"public\"\\n\\t\\t\\t\\t{\\n\\t\\t\\t\\t\\t\"gid\"\\t\\t\"76043\"\\n\\t\\t\\t\\t}\\n\\t\\t\\t}\\n\\t\\t}\\n"
            + "\\t\\t\"branches\"\\n\\t\\t{\\n\\t\\t\\t\"public\"\\n\\t\\t\\t{\\n\\t\\t\\t\\t\"buildid\"\\t\\t\"200\"\\n\\t\\t\\t}\\n\\t\\t}\\n\\t}\\n}\\n'";
        const string REPOND = "case \"$*\" in *app_info_print*) " + INFOS + ";; *) echo \"Success! App '2394010' fully installed.\";; esac";

        Installee("100", "4");
        Script("exec sleep 60");
        s = Lancer(12, out erreur);
        Cas("Steam muet : le serveur installé se lance quand même, vite", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("while true; do echo 'Retrying...'; sleep 1; done");
        s = Lancer(12, out erreur);
        Cas("Steam injoignable, SteamCMD qui réessaie sans fin : pareil", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("echo 'FAILED (No Connection)'; exit 5");
        s = Lancer(12, out erreur);
        Cas("Steam refuse la connexion : pareil", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Script("cd '" + Path.GetDirectoryName(steamcmd) + "'; case \"$*\" in *app_info_print*) mkdir -p package; echo un > package/tmp$$; sleep 5; " + INFOS + ";; *) echo \"Success! App '2394010' fully installed.\";; esac");
        s = Lancer(20, out erreur);
        Cas("SteamCMD se met à jour lentement : on le laisse finir", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("nouvelle version : elle s'installe", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        Installee("200", "4");
        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("déjà à jour : rien ne se télécharge", s >= 0 && erreur == null && !MiseAJourDemandee(), Vu(s, erreur));

        Installee("200", "1026");
        Script(REPOND);
        s = Lancer(12, out erreur);
        Cas("mise à jour restée en plan : elle reprend", s >= 0 && erreur == null && MiseAJourDemandee(), Vu(s, erreur));

        // Bannis : deux hôtes, chacun avec les siens d'avant, et un monde qui passe de l'un à l'autre.
        var bannis = type.Assembly.GetType("Cloudex.BannisPalworld");
        string liste = (string)type.GetField("ListeBannis").GetValue(null), monde = Path.Combine(racine, "monde");
        Directory.CreateDirectory(Path.GetDirectoryName(liste));
        Directory.CreateDirectory(monde);
        string verse = null;
        bool deja = false;
        Action<string> autrePc = l => { File.Delete(liste + ".avant-cloudex"); File.WriteAllText(liste, l); verse = Path.Combine(racine, "pc" + Guid.NewGuid().ToString("N"), "verse.txt"); };
        Func<string> poser = () => { bannis.GetMethod("Poser").Invoke(null, new object[] { monde, verse, deja }); return string.Join(" ", File.ReadAllLines(liste)); };
        autrePc("steam_1,A\nsteam_2,B\n");
        poser();
        autrePc("steam_2,B\nsteam_3,C\n");
        string reunis = poser();
        Cas("bannis d'avant : ceux du second hôte s'ajoutent à ceux du premier", reunis == "steam_1 steam_2 steam_3", reunis);
        bannis.GetMethod("Noter").Invoke(null, new object[] { monde, "steam_3", null, null });
        reunis = poser();
        Cas("débanni : la liste d'avant du PC ne le remet pas", reunis == "steam_1 steam_2", reunis);
        // L'appli d'avant réécrit la liste sans dire qui est débanni.
        Action<string> ancienne = id => File.WriteAllText(Path.Combine(monde, "cloudex-bannis.json"), "{\"bannis\":[{\"id\":\"" + id + "\",\"nom\":\"x\"}]}");
        ancienne("steam_1");
        reunis = poser();
        Cas("débanni avec l'appli d'avant : le PC qui a déjà versé sa liste ne le remet pas", reunis == "steam_1", reunis);
        autrePc("steam_1,A\nsteam_2,B\n");
        File.Copy(liste, liste + ".avant-cloudex");
        deja = true;
        reunis = poser();
        deja = false;
        reunis += " / " + poser();
        Cas("monde déjà hébergé ici avant cette règle : sa liste compte comme versée", reunis == "steam_1 / steam_1", reunis);
        autrePc("steam_4,D\n");
        deja = true;
        reunis = poser();
        deja = false;
        Cas("monde hébergé ici avant toute liste par monde : ses bannis s'ajoutent", reunis == "steam_1 steam_4", reunis);

        File.Delete(exe);
        Script("echo \"Error! App '2394010' state is 0x202 after update job.\"");
        s = Lancer(12, out erreur);
        Cas("première installation ratée : l'erreur remonte", s >= 0 && erreur != null && erreur.Contains("0x202"), Vu(s, erreur));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko > 0 ? 1 : 0;
    }
}
