// Essai des réglages d'un serveur (Reglages.cs) : ce qui vient de la page ou d'un autre PC est vérifié avant
// d'entrer dans server.properties ou dans une commande, et le pseudo se lit dans les lanceurs.
// Usage : mcs -langversion:5 -codepage:utf8 -out:/tmp/build/essai-reglages.exe essai-reglages.cs && mono /tmp/build/essai-reglages.exe <Cloudex.exe>
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

class EssaiReglages : EssaiCommun
{
    const BindingFlags Tout = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type changements, jeu, lanceurs;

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

    // Le pseudo suit le launcher, pas l'inverse.
    static void Lanceur(Assembly exe)
    {
        var type = exe.GetType("Cloudex.Moi");
        object moi = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        Action<string> taper = p => type.GetField("Pseudo").SetValue(moi, p);
        Func<string, bool, string, bool> lu = (nom, change, reste) => (bool)type.GetMethod("SuivreLanceur").Invoke(moi, new object[] { nom }) == change && (string)type.GetField("Pseudo").GetValue(moi) == reste;
        taper("AlaMain");
        Cas("pseudo : première lecture du launcher seulement notée", lu("Kenzo92", false, "AlaMain") && lu("Kenzo92", false, "AlaMain") && lu(null, false, "AlaMain"));
        Cas("pseudo : le launcher en change, Cloudex suit, majuscules comprises", lu("Kenzo93", true, "Kenzo93") && lu("kenzo93", true, "kenzo93"));
        taper("AlaMain");
        Cas("pseudo : retapé à la main, il tient", lu("kenzo93", false, "AlaMain"));

        // Joueur Palworld : son nom Steam ne passe jamais pour un pseudo Minecraft.
        Func<bool, string> pour = palworld => (string)type.GetMethod("PseudoPour").Invoke(moi, new object[] { palworld });
        Action<string, bool> nommer = (nom, palworld) => type.GetMethod("Nommer").Invoke(moi, new object[] { nom, palworld });
        Cas("pseudo : celui de Minecraft vaut aussi pour Palworld", pour(false) == "AlaMain" && pour(true) == "AlaMain");
        nommer(null, false);
        nommer("Lea_du_31", true);
        Cas("pseudo : pris pour Palworld, il reste à trouver pour Minecraft", pour(true) == "Lea_du_31" && pour(false) == null);
        nommer("Lea481", false);
        Cas("pseudo : Minecraft ajouté ensuite, chaque jeu garde le sien", pour(false) == "Lea481" && pour(true) == "Lea_du_31");
        Func<string, string> steam = vdf => (string)exe.GetType("Cloudex.PseudoSteam").GetMethod("Lire").Invoke(null, new object[] { vdf });
        Func<string, string, string> compte = (nom, dernier) => "\t\"76561190000000001\"\n\t{\n\t\t\"AccountName\"\t\t\"secret\"\n\t\t\"PersonaName\"\t\t\"" + nom + "\"\n\t\t\"MostRecent\"\t\t\"" + dernier + "\"\n\t}\n";
        Cas("Steam : le compte utilisé en dernier, aux règles d'un pseudo", steam("\"users\"\n{\n" + compte("Autre", "0") + compte("Léa du 31 ♥", "1") + "}\n") == "Lea_du_31");
        Cas("Steam : nom sans lettre latine, deux comptes sans dernier, aucun : rien", steam(compte("龙猫", "1")) == null && steam(compte("Tom", "0") + compte("Lina", "0")) == null && steam("") == null);
    }

    // Un joueur passe sous un nouveau pseudo (MemeJoueur.cs).
    static void Transfert(Assembly exe)
    {
        const string A = "0a1b2c3d-1111-3222-8333-444455556666", B = "f0e0d0c0-7777-3888-9999-aaaabbbbcccc", C = "12345678-1234-3234-8234-123456789012";
        var latin = Encoding.GetEncoding("ISO-8859-1");
        Func<string, string> brut = u => { string h = u.Replace("-", ""); return new string(Enumerable.Range(0, 16).Select(i => (char)Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray()); };
        Func<string, byte[]> gz = x => { using (var m = new MemoryStream()) { using (var g = new GZipStream(m, CompressionMode.Compress)) g.Write(latin.GetBytes(x), 0, x.Length); return m.ToArray(); } };
        Func<byte[], string> degz = o => { using (var g = new GZipStream(new MemoryStream(o), CompressionMode.Decompress)) using (var m = new MemoryStream()) { g.CopyTo(m); return latin.GetString(m.ToArray()); } };
        Func<string, string, string> perso = (u, nom) => "\n\0\0" + "\x0b\0\u0004UUID\0\0\0\u0004" + brut(u) + "\u0004\0\bUUIDMost" + brut(u).Substring(0, 8) + "\u0004\0\tUUIDLeast" + brut(u).Substring(8)
            + "\b\0\rlastKnownName\0" + (char)nom.Length + nom + "\u0001\0\u0001x\u00ff\0";
        Func<string, byte[]> texte = x => Encoding.UTF8.GetBytes(x);
        const string combats = "{\"id\":\"1\",\"joueurs\":[{\"uuid\":\"" + A + "\"},{\"uuid\":\"" + C + "\"}]}\nligne abîmée " + A + "\n\n{\"id\":\"2\"";
        var monde = new Dictionary<string, byte[]>
        {
            { "usercache.json", texte("[{\"name\":\"Ancien\",\"uuid\":\"" + A + "\"},{\"name\":\"NouveauNom\",\"uuid\":\"" + B + "\"},{\"name\":\"Autre\",\"uuid\":\"" + C + "\"}]") },
            { "banned-players.json", texte("[]") },
            { "ops.json", texte("[{\"uuid\":\"" + A + "\",\"name\":\"Ancien\",\"level\":4},{\"uuid\":\"" + C + "\",\"name\":\"Autre\",\"level\":2},{\"uuid\":\"" + B + "\",\"name\":\"NouveauNom\",\"level\":1}]") },
            { "world/players/data/" + A + ".dat", gz(perso(A, "Ancien")) }, { "world/players/data/" + B + ".dat", gz(perso(B, "NouveauNom")) }, { "world/players/data/" + B + ".dat_old", gz(perso(B, "NouveauNom")) },
            { "world/playerdata/" + A + ".dat", gz(perso(A, "Ancien")) }, { "world/stats/" + A + ".json", texte("{\"s\":1}") }, { "world/players/advancements/" + B + ".json", texte("{}") },
            { "world/data/" + A + ".dat", new byte[] { 1 } }, { "world/players/data/" + C + ".dat", gz(perso(C, "Autre")) },
            { "plugins/PVP/joueurs/" + A + ".json", texte("{\"nom\":\"Ancien\",\"global\":1234,\"kits\":{\"uhc\":[0,-1]}}") }, { "plugins/PVP/combats/2026-12.jsonl", texte(combats) }
        };
        var type = exe.GetType("Cloudex.TransfertJoueur");
        Func<string, string, object> calculer = (de, vers) => type.GetMethod("Calculer").Invoke(null, new object[] { monde.Keys.ToList(), (Func<string, byte[]>)(n => monde.ContainsKey(n) ? monde[n] : null), de, vers });
        Func<string, string, string> refus = (de, vers) =>
        {
            try { calculer(de, vers); return null; }
            catch (TargetInvocationException ex) { return ex.InnerException.GetType().Name == "OrdreRefuse" ? (string)ex.InnerException.GetType().GetField("Cle").GetValue(ex.InnerException) : ex.InnerException.Message; }
        };
        object t = calculer(A, B);
        var e = (Dictionary<string, byte[]>)type.GetField("Ecrits").GetValue(t);
        Cas("transfert : le personnage prend l'uuid et le nom du nouveau, dans les deux rangements", new[] { "world/players/data/", "world/playerdata/" }.All(d => degz(e[d + B + ".dat"]) == perso(B, "NouveauNom") && e[d + A + ".dat"] == null));
        Cas("transfert : ce que le nouveau avait en plus s'en va, le reste du monde ne bouge pas", e["world/players/data/" + B + ".dat_old"] == null && e["world/players/advancements/" + B + ".json"] == null
            && latin.GetString(e["world/stats/" + B + ".json"]) == "{\"s\":1}" && !e.Keys.Any(k => k.Contains(C)) && !e.ContainsKey("world/data/" + A + ".dat") && !e.ContainsKey("whitelist.json"));
        Cas("transfert : opérateur au plus haut niveau, une seule fois", latin.GetString(e["ops.json"]) == "[{\"uuid\":\"" + B + "\",\"name\":\"NouveauNom\",\"level\":4},{\"uuid\":\"" + C + "\",\"name\":\"Autre\",\"level\":2}]");
        Cas("transfert : fiche PvP renommée, journal des combats sans une ligne perdue", latin.GetString(e["plugins/PVP/joueurs/" + B + ".json"]) == "{\"nom\":\"NouveauNom\",\"global\":1234,\"kits\":{\"uhc\":[0,-1]}}"
            && Encoding.UTF8.GetString(e["plugins/PVP/combats/2026-12.jsonl"]) == combats.Replace(A, B));
        string dossier = Path.Combine(Path.GetTempPath(), "essai-transfert-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var zip = ZipFile.OpenRead((string)type.GetMethod("Sauvegarder").Invoke(t, new object[] { dossier, 7L })))
                Cas("transfert : tout ce qui change est d'abord dans le zip, tel quel", e.Keys.Where(monde.ContainsKey).All(k =>
                {
                    using (var m = new MemoryStream()) using (var f = zip.GetEntry(k).Open()) { f.CopyTo(m); return m.ToArray().SequenceEqual(monde[k]); }
                }));
        }
        finally { if (Directory.Exists(dossier)) Directory.Delete(dossier, true); }
        monde["banned-players.json"] = texte("[{\"uuid\":\"" + C + "\",\"name\":\"Autre\",\"expires\":\"forever\"},{\"uuid\":\"" + A + "\",\"name\":\"Ancien\",\"expires\":\"2020-01-01 00:00:00 +0000\"}]");
        Cas("transfert : un banni ne passe dans aucun sens, un bannissement fini ne compte plus", refus(A, C) == "banni" && refus(C, A) == "banni" && refus(A, B) == null);
        Cas("transfert : même joueur, inconnu ou sans personnage refusés", refus(A, A) == "meme" && refus(A, C.Replace('1', '9')) == "inconnu" && refus("../x", B) == "arguments");
        monde["world/players/data/" + A + ".dat"] = new byte[] { 1, 2, 3 };
        Cas("transfert : personnage illisible, rien n'est rendu", (refus(A, B) ?? "").Contains("illisible"));
    }

    // Bannir et nommer opérateur, serveur éteint (CanalJoueurs.cs) : ce qui part dans le monde du cloud.
    static void JoueursEteint(Assembly exe)
    {
        const string A = "0a1b2c3d-1111-3222-8333-444455556666", B = "f0e0d0c0-7777-3888-9999-aaaabbbbcccc";
        var type = exe.GetType("Cloudex.ListesMinecraft");
        var monde = new Dictionary<string, string> { { "server.properties", "pvp=true\nop-permission-level=3\n" }, { "ops.json", "[{\"uuid\":\"" + A + "\",\"name\":\"Tom\",\"level\":4,\"bypassesPlayerLimit\":true}]" } };
        Func<string, string, string, string, string> changer = (action, nom, id, motif) =>
        {
            var faits = (Dictionary<string, byte[]>)type.GetMethod("Changer").Invoke(null, new object[] { (Func<string, byte[]>)(f => monde.ContainsKey(f) ? Encoding.UTF8.GetBytes(monde[f]) : null), action, nom, id, motif });
            foreach (var f in faits) monde[f.Key] = Encoding.UTF8.GetString(f.Value);
            return string.Join(" ", faits.Keys);
        };
        Cas("serveur éteint : opérateur au niveau du serveur, les autres gardent le leur", changer("operateur", "Lina", B, "") == "ops.json" && monde["ops.json"] == "[{\"uuid\":\"" + A + "\",\"name\":\"Tom\",\"level\":4,\"bypassesPlayerLimit\":true},{\"uuid\":\"" + B + "\",\"name\":\"Lina\",\"level\":3,\"bypassesPlayerLimit\":false}]", monde["ops.json"]);
        Cas("serveur éteint : déjà fait, rien n'est publié", changer("operateur", "Lina", B, "") == "" && changer("debannir", "Lina", B, "") == "");
        changer("bannir", "Lina", B, "Il a \"tout\" cassé");
        Cas("serveur éteint : bannissement écrit comme le jeu", System.Text.RegularExpressions.Regex.IsMatch(monde["banned-players.json"], "^\\[\\{\"uuid\":\"" + B + "\",\"name\":\"Lina\",\"created\":\"\\d{4}-\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d [+-]\\d{4}\",\"source\":\"Server\",\"expires\":\"forever\",\"reason\":"), monde["banned-players.json"]);
        Cas("serveur éteint : débannir, sans UUID aussi (banni de la liste d'entrée)", changer("debannir", "lina", "entree:Lina", "") == "banned-players.json" && monde["banned-players.json"] == "[]", monde["banned-players.json"]);
        monde["ops.json"] = "[{\"uuid\":";
        bool refuse = false;
        try { changer("operateur", "Lina", B, ""); } catch (TargetInvocationException) { refuse = true; }
        Cas("serveur éteint : liste illisible, elle n'est pas remplacée", refuse && monde["ops.json"] == "[{\"uuid\":");
    }

    // Mise à jour d'un serveur PvP (Pvp.cs) : le plugin le plus récent gagne, ce que le groupe a choisi reste.
    static void Pvp(Assembly exe)
    {
        var pvp = exe.GetType("Cloudex.ServeurPvp");
        object paquet = pvp.GetMethod("DeLExe").Invoke(null, null);
        Cas("PvP : le PVP.jar de l'appli est complet et daté (construire.sh)", paquet != null && (long)paquet.GetType().GetField("Version").GetValue(paquet) > 202612000000
            && ((Dictionary<string, byte[]>)paquet.GetType().GetField("Fichiers").GetValue(paquet)).ContainsKey("cloudex/serveur.json"));
        if (paquet == null) return;
        byte[] jar = (byte[])paquet.GetType().GetField("Jar").GetValue(paquet);
        string d = Path.Combine(Path.GetTempPath(), "cloudex-pvp-" + Guid.NewGuid().ToString("N")), plugin = Path.Combine(d, "plugins", "PVP.jar"), fiche = Path.Combine(d, "plugins", "PVP", "config.yml");
        Directory.CreateDirectory(Path.GetDirectoryName(fiche));
        try
        {
            Func<List<string>> maj = () => (List<string>)pvp.GetMethod("MettreAJour").Invoke(null, new object[] { d, null });
            Action<string> poser = version => File.WriteAllBytes(plugin, Dater(jar, version));
            File.WriteAllText(fiche, "recul: 1\n");
            File.WriteAllText(Path.Combine(d, "server.properties"), "motd=Les potes\nmax-players=12\nonline-mode=true\n");
            File.WriteAllText(Path.Combine(d, "spigot.yml"), "settings:\n  restart-on-crash: true\n  autre: 3\n");
            poser("1.0");
            maj();
            string p = File.ReadAllText(Path.Combine(d, "server.properties")), y = File.ReadAllText(Path.Combine(d, "spigot.yml"));
            Cas("PvP : un vieux plugin est remplacé, les réglages du jeu remis", File.ReadAllBytes(plugin).SequenceEqual(jar) && p.Contains("online-mode=false") && y.Contains("restart-on-crash: false"));
            Cas("PvP : description, places, recul et autres réglages gardés", p.Contains("motd=Les potes") && p.Contains("max-players=12") && y.Contains("autre: 3") && File.ReadAllText(fiche) == "recul: 1\n");
            Cas("PvP : au lancement suivant, plus rien à faire", maj().Count == 0);
            poser("209901010000");
            byte[] neuf = File.ReadAllBytes(plugin);
            maj();
            Cas("PvP : une appli en retard ne ramène pas son vieux plugin", File.ReadAllBytes(plugin).SequenceEqual(neuf));
            File.WriteAllBytes(plugin, Dater(jar, "1.0", "main: fr.quelqu.un.PVP"));
            byte[] autre = File.ReadAllBytes(plugin);
            Cas("PvP : le plugin « PVP » de quelqu'un d'autre n'est pas touché", maj().Count == 0 && File.ReadAllBytes(plugin).SequenceEqual(autre));
        }
        finally { Directory.Delete(d, true); }
    }

    static byte[] Dater(byte[] jar, string version, string main = null)
    {
        var m = new MemoryStream();
        m.Write(jar, 0, jar.Length);
        using (var zip = new ZipArchive(m, ZipArchiveMode.Update, true))
        {
            string texte;
            using (var l = new StreamReader(zip.GetEntry("plugin.yml").Open())) texte = l.ReadToEnd();
            texte = Regex.Replace(texte, "(?m)^version:.*$", "version: \"" + version + "\"");
            if (main != null) texte = Regex.Replace(texte, "(?m)^main:.*$", main);
            zip.GetEntry("plugin.yml").Delete();
            using (var e = new StreamWriter(zip.CreateEntry("plugin.yml").Open())) e.Write(texte);
        }
        return m.ToArray();
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var exe = Assembly.LoadFrom(args[0]);
        changements = exe.GetType("Cloudex.Changements");
        jeu = exe.GetType("Cloudex.ReglagesJeu");
        lanceurs = exe.GetType("Cloudex.PseudoMinecraft");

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
        var palworld = exe.GetType("Cloudex.ReglagesPalworld");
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

        Lanceur(exe);
        Transfert(exe);
        JoueursEteint(exe);
        Pvp(exe);

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
