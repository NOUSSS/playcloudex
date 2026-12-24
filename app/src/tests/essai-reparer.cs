// Essai de « Réparer » (Reparation.cs) sur l'exe compilé par mcs, contre le vrai Worker servi en local
// (worker-local.mjs, R2 en mémoire) : des fichiers y sont effacés comme à la main, puis réparés.
// Usage (essais-mono.sh) : mono essai-reparer.exe <Cloudex.exe> <port du Worker local> <dossier de travail>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static class EssaiReparer
{
    const BindingFlags Tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static int ok, ko;
    static Assembly appli;
    static string url, travail;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    static Type T(string n) { return appli.GetType("Cloudex." + n, true); }
    static object Lire(object o, string n)
    {
        var f = o.GetType().GetField(n, Tout);
        return f != null ? f.GetValue(o) : o.GetType().GetProperty(n, Tout).GetValue(o, null);
    }
    static object Faire(object o, string n, params object[] a)
    {
        try { return o.GetType().GetMethods(Tout).First(m => m.Name == n && m.GetParameters().Length == a.Length).Invoke(o, a); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    static object Statique(string type, string n, params object[] a)
    {
        try { return T(type).GetMethods(Tout).First(m => m.Name == n && m.GetParameters().Length == a.Length).Invoke(null, a); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }

    static string Sha(byte[] o) { using (var s = SHA256.Create()) return string.Concat(s.ComputeHash(o).Select(b => b.ToString("x2"))); }
    static byte[] Hasard(int taille, int graine) { var o = new byte[taille]; new Random(graine).NextBytes(o); return o; }

    static Dictionary<string, object> Local(string methode, string chemin)
    {
        var req = (HttpWebRequest)WebRequest.Create(url + chemin);
        req.Method = methode;
        if (methode == "POST") req.ContentLength = 0;
        using (var rep = req.GetResponse())
        using (var l = new StreamReader(rep.GetResponseStream()))
            return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(l.ReadToEnd());
    }

    static Dictionary<string, object> Cloud(string methode, string chemin, Dictionary<string, object> corps)
    {
        return (Dictionary<string, object>)Lire(Statique("Nuage", "Appeler", methode, chemin, corps, null, null, 20000, null, null), "Donnees");
    }

    static IDictionary Fichiers(IEnumerable<string> chemins)
    {
        var d = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), T("Fichier")), StringComparer.OrdinalIgnoreCase);
        foreach (var c in chemins) d[c] = Activator.CreateInstance(T("Fichier"));
        return d;
    }

    // Un PC : son dossier, ce qu'il sait de sa dernière génération, ses sauvegardes.
    class Pc
    {
        public string Nom, Racine, Sauvegardes;
        public object Synchro;
        public Pc(string nom, string id)
        {
            Nom = nom;
            string d = Path.Combine(travail, nom);
            Racine = Path.Combine(d, "monde"); Sauvegardes = Path.Combine(d, "sauvegardes");
            Directory.CreateDirectory(Racine); Directory.CreateDirectory(Path.Combine(d, "etat"));
            var ici = Activator.CreateInstance(T("ServeurLocal"));
            Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
            champ("Id", id); champ("Dossier", Racine); champ("Sauvegardes", Sauvegardes);
            champ("Index", Path.Combine(d, "etat", "index.json")); champ("Manifeste", Path.Combine(d, "etat", "manifeste.json"));
            champ("EtatLocal", Path.Combine(d, "etat", "etat.json")); champ("Envoi", Path.Combine(d, "etat", "envoi"));
            Synchro = Activator.CreateInstance(T("SynchroServeur"), ici);
            var arbre = Lire(Synchro, "Arbre");
            arbre.GetType().GetField("Separateur").SetValue(arbre, Path.DirectorySeparatorChar);
        }
        public string Chemin(string rel) { return Path.Combine(Racine, rel.Replace('/', Path.DirectorySeparatorChar)); }
        public void Poser(string rel, byte[] o)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Chemin(rel)));
            File.WriteAllBytes(Chemin(rel), o);
        }
        public string Jeton()
        {
            object j;
            return Cloud("POST", "/prendre", new Dictionary<string, object> { { "machine", Nom }, { "pseudo", Nom }, { "sait", new[] { "logiciel" } } }).TryGetValue("jeton", out j) ? (string)j : null;
        }
        public static void Rendre(string jeton) { Cloud("POST", "/liberer", new Dictionary<string, object> { { "jeton", jeton } }); }
        // Une partie : ces fichiers changent, puis tout le dossier part.
        public long Jouer(Dictionary<string, byte[]> changes)
        {
            foreach (var c in changes) if (c.Value == null) File.Delete(Chemin(c.Key)); else Poser(c.Key, c.Value);
            string j = Jeton();
            long g = Generation();
            Faire(Synchro, "EnvoyerTout", j, g, g == 0 ? null : Faire(Synchro, "Telecharger", g), Nom);
            Rendre(j);
            return Generation();
        }
        public void Recevoir()
        {
            Faire(Synchro, "Recuperer", Faire(Synchro, "Analyser", true), Faire(Synchro, "Telecharger", Generation()));
        }
        // Une sauvegarde de fin de partie du dossier tel qu'il est.
        public void Sauver()
        {
            // Creer écrit ses chemins avec « \ » : sous Linux, une copie à plat le lui donne.
            string source = Racine;
            var chemins = Directory.GetFiles(Racine, "*", SearchOption.AllDirectories).Select(f => f.Substring(Racine.Length + 1).Replace('\\', '/')).ToList();
            if (Path.DirectorySeparatorChar != '\\')
            {
                source = Path.Combine(travail, "plat");
                if (Directory.Exists(source)) Directory.Delete(source, true);
                Directory.CreateDirectory(source);
                foreach (var c in chemins) File.Copy(Chemin(c), Path.Combine(source, c.Replace('/', '\\')));
            }
            Statique("SauvegardesLocales", "Creer", Sauvegardes, "auto", source, Fichiers(chemins), 0L, Nom, null);
            Thread.Sleep(1100);
        }
    }

    static long Generation() { return Convert.ToInt64(Cloud("GET", "/etat", null)["generation"]); }
    static int Manques() { object n; return Cloud("GET", "/etat", null).TryGetValue("manques", out n) ? Convert.ToInt32(n) : 0; }
    static void Effacer(string id, byte[] contenu) { Local("POST", "/essai/effacer?cle=" + id + "/objets/" + Sha(contenu)); }

    // Ce que fait la fenêtre : les exacts, le plan, et la publication si « accepter ».
    static object rep, plan;
    static bool pvp;
    static bool Reparer(Pc pc, bool palworld, bool accepter)
    {
        rep = Activator.CreateInstance(T("Reparation"), pc.Synchro, pc.Sauvegardes, palworld);
        T("Reparation").GetField("Pvp").SetValue(rep, pvp);
        plan = null;
        var e = Faire(rep, "RendreExacts");
        if ((bool)Lire(e, "EnOrdre")) return true;
        plan = Faire(rep, "Planifier", e);
        if (Lire(plan, "Impossible") != null || !((bool)Lire(plan, "SansPerte") || accepter)) return false;
        string j = pc.Jeton();
        Faire(rep, "Publier", plan, j, Convert.ToInt64(Lire(e, "Generation")), pc.Nom);
        Pc.Rendre(j);
        return (bool)Lire(Faire(rep, "Examiner"), "EnOrdre");
    }
    static int Exacts { get { return (int)Lire(rep, "Exacts"); } }
    static string Dit(string liste)
    {
        return string.Join(" ; ", ((IEnumerable<Dictionary<string, object>>)Lire(plan, liste)).Select(q => string.Join(" ", q.Where(v => v.Key != "date").Select(v => Convert.ToString(v.Value)))));
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        appli = Assembly.LoadFrom(args[0]);
        url = "http://127.0.0.1:" + args[1];
        travail = args[2];
        ServicePointManager.DefaultConnectionLimit = 16;   // comme Program.Main
        ServicePointManager.Expect100Continue = false;
        T("Connexion").GetField("Url").SetValue(null, url);
        var codes = Local("GET", "/essai/codes");
        var code = T("Connexion").GetField("Code");
        code.SetValue(null, codes["essai"]);

        const string uuid = "11111111-2222-3333-4444-555555555555";
        const string r0 = "world/region/r.0.0.mca", r1 = "world/region/r.-1.2.mca", poi0 = "world/poi/r.0.0.mca", poi1 = "world/poi/r.-1.2.mca",
            nether = "world/dimensions/minecraft/the_nether/region/r.3.0.mca", niveau = "world/level.dat", joueur = "world/playerdata/" + uuid + ".dat";
        var ancienne = Hasard(40960, 1);
        var v1 = new Dictionary<string, byte[]>
        {
            { niveau, Hasard(600, 2) }, { niveau + "_old", Hasard(600, 3) }, { r0, ancienne }, { poi0, Hasard(8192, 4) }, { joueur, Hasard(500, 5) },
            { "usercache.json", Encoding.UTF8.GetBytes("[{\"name\":\"Alex\",\"uuid\":\"" + uuid + "\"}]") }, { "server.properties", Encoding.ASCII.GetBytes("server-port=25005\n") }
        };
        var hote = new Pc("hote", "essai");
        var pote = new Pc("pote", "essai");
        long g1 = hote.Jouer(v1);
        pote.Recevoir();
        Cas("monde envoyé et reçu, rien ne manque", g1 > 0 && Manques() == 0 && File.Exists(pote.Chemin(r0)));

        // 1. Effacé dans R2, encore dans le dossier de ce PC, sous un index qui dit autre chose.
        Effacer("essai", ancienne);
        File.SetLastWriteTimeUtc(hote.Chemin(r0), DateTime.UtcNow.AddDays(-1));
        Statique("Reparation", "Demander", null, null);
        Cas("fichier effacé : /etat le dit (" + Manques() + ")", Manques() == 1);
        Cas("fichier effacé, présent sur ce PC : remis à l'identique, même génération", Reparer(hote, false, false) && Exacts == 1 && Generation() == g1 && Manques() == 0);

        // 2. Ce PC n'a plus ce contenu que dans une sauvegarde, par différence avec la suivante.
        var regions = T("Regions");
        Func<int, byte[]> region = graine =>
        {
            var octets = new List<byte>(new byte[8192]);
            for (int i = 0; i < 20; i++)
            {
                var brut = Hasard(3000, i).Concat(Encoding.ASCII.GetBytes("tours:" + graine)).Concat(new byte[5000]).ToArray();
                var c = (byte[])regions.GetMethod("Compresser", Tout).Invoke(null, new object[] { brut });
                int n = (c.Length + 4095) / 4096, ou = octets.Count / 4096;
                octets[4 * i + 1] = (byte)(ou >> 8); octets[4 * i + 2] = (byte)ou; octets[4 * i + 3] = (byte)n;
                octets.AddRange(c); octets.AddRange(new byte[n * 4096 - c.Length]);
            }
            return octets.ToArray();
        };
        var a = region(1); var b = region(2);
        long g2 = hote.Jouer(new Dictionary<string, byte[]> { { r0, a } });
        hote.Sauver();
        hote.Poser(r0, b);
        hote.Sauver();
        Statique("SauvegardesLocales", "Reduire", hote.Sauvegardes, CancellationToken.None);
        File.Delete(hote.Chemin(r0));
        bool difference = !File.Exists(Path.Combine(hote.Sauvegardes, "objets", Sha(a) + ".gz"));
        Effacer("essai", a);
        Cas("fichier gardé seulement par différence dans une sauvegarde : remis à l'identique", difference && Reparer(hote, false, false) && Exacts == 1 && Generation() == g2 && Manques() == 0);
        Directory.Delete(hote.Sauvegardes, true);

        // 3. Ce PC ne l'a nulle part, une génération d'avant oui : recul, et le poi de la zone part avec.
        hote.Jouer(new Dictionary<string, byte[]> { { r0, b } });
        Effacer("essai", b);
        long g3 = Generation();
        Cas("recul : rien ne change sans l'accord", !Reparer(pote, false, false) && Generation() == g3 && Dit("Reculs") == "zone overworld 0 0" && Dit("Perdus") == "");
        string accord = (string)Lire(plan, "Accord");
        Reparer(pote, false, false);
        Cas("recul : même bilan, même accord", accord.Length == 32 && accord == (string)Lire(plan, "Accord"));
        Cas("recul accepté : plus rien ne manque", Reparer(pote, false, true) && Manques() == 0 && Generation() == g3 + 1);
        pote.Recevoir();
        Cas("recul accepté : la zone est celle d'avant, son poi est à refaire", File.ReadAllBytes(pote.Chemin(r0)).SequenceEqual(a) && !File.Exists(pote.Chemin(poi0)));

        // 4. Aucune copie nulle part.
        hote.Recevoir();
        var neuve = Hasard(40960, 10); var enfer = Hasard(40960, 11); var fiche = Hasard(500, 12);
        hote.Jouer(new Dictionary<string, byte[]> { { r1, neuve }, { poi1, Hasard(8192, 13) }, { nether, enfer }, { joueur, fiche } });
        foreach (var o in new[] { neuve, enfer, fiche, v1[joueur] }) Effacer("essai", o);
        File.Delete(pote.Chemin(joueur));
        long g4 = Generation();
        Cas("perte : rien ne change sans l'accord", !Reparer(pote, false, false) && Generation() == g4 && Dit("Reculs") == "");
        Cas("perte : dit quoi (" + Dit("Perdus") + ")", Dit("Perdus") == "zone the_nether 1536 0 ; joueur Alex ; zone overworld -512 1024");
        Cas("perte acceptée : plus rien ne manque", Reparer(pote, false, true) && Manques() == 0);
        pote.Recevoir();
        Cas("perte acceptée : le reste du monde est là", !File.Exists(pote.Chemin(r1)) && !File.Exists(pote.Chemin(poi1)) && File.ReadAllBytes(pote.Chemin(r0)).SequenceEqual(a));

        // Une fiche de joueur : son enregistrement juste avant passe devant une génération plus ancienne.
        hote.Recevoir();
        hote.Jouer(new Dictionary<string, byte[]> { { joueur, Hasard(500, 14) } });
        var fiche2 = Hasard(500, 15); var avantFiche = Hasard(500, 16);
        hote.Jouer(new Dictionary<string, byte[]> { { joueur, fiche2 }, { joueur + "_old", avantFiche } });
        Effacer("essai", fiche2);
        bool rendue = Reparer(pote, false, true);
        pote.Recevoir();
        Cas("fiche de joueur : reprise de son .dat_old", rendue && File.ReadAllBytes(pote.Chemin(joueur)).SequenceEqual(avantFiche));

        // 5. Ce que le jeu refait, et level.dat repris de level.dat_old : sans rien demander.
        hote.Recevoir();
        var lvl = Hasard(600, 20); var vieux = Hasard(600, 21); var p2 = Hasard(8192, 22);
        hote.Jouer(new Dictionary<string, byte[]> { { niveau, lvl }, { niveau + "_old", vieux }, { poi0, p2 } });
        Effacer("essai", lvl); Effacer("essai", p2);
        Cas("poi et level.dat manquants : réparé sans rien demander", Reparer(pote, false, false) && Manques() == 0);
        pote.Recevoir();
        Cas("level.dat vient de level.dat_old", File.ReadAllBytes(pote.Chemin(niveau)).SequenceEqual(vieux));

        // 6. La liste de la génération courante effacée.
        hote.Recevoir();
        long g6 = Generation();
        Local("POST", "/essai/effacer?cle=essai/mondes/" + g6 + ".json");
        bool introuvable = false;
        try { Faire(pote.Synchro, "Telecharger", g6); }
        catch (Exception ex) { introuvable = ex.GetType().Name == "FichierAbsentException"; }
        Cas("liste effacée : la récupération dit un fichier absent, pas une panne", introuvable);
        var vide = new Pc("vide", "essai");
        Cas("liste effacée, PC sans monde : le monde entier recule, à accepter", !Reparer(vide, false, false) && Lire(plan, "Monde") != null && Generation() == g6);
        Cas("liste effacée, PC qui l'a encore : republiée sans perte", Reparer(hote, false, false) && Generation() == g6 + 1 && Manques() == 0);

        // Serveur PvP : son plugin est dans l'appli.
        hote.Recevoir();
        var plugin = (byte[])Lire(Statique("ServeurPvp", "DeLExe"), "Jar");
        hote.Jouer(new Dictionary<string, byte[]> { { "plugins/PVP.jar", plugin } });
        Effacer("essai", plugin);
        pvp = true;
        Cas("plugin PvP effacé : remis par l'appli", Reparer(pote, false, false) && Manques() == 0 && Exacts == 1);
        pvp = false;

        // 7. Palworld : les .sav ne se mélangent jamais entre deux parties.
        code.SetValue(null, codes["palm"]);
        var pal = new Pc("pal", "palm");
        var palVide = new Pc("palvide", "palm");
        const string fichePal = "Players/00000000000000000000000000000001.sav";
        var l1 = Hasard(900, 30); var l2 = Hasard(900, 31); var j2 = Hasard(300, 33); var ini = Encoding.ASCII.GetBytes("[/Script]\n");
        pal.Jouer(new Dictionary<string, byte[]> { { "Level.sav", l1 }, { fichePal, Hasard(300, 32) }, { "PalWorldSettings.ini", ini } });
        long date1 = Convert.ToInt64(Lire(Lire(pal.Synchro, "Local"), "Date"));
        long gp = pal.Jouer(new Dictionary<string, byte[]> { { "Level.sav", l2 }, { fichePal, j2 } });
        Effacer("palm", j2);
        Cas("Palworld, une fiche manque : tout le monde recule, à accepter", !Reparer(palVide, true, false) && Generation() == gp
            && Convert.ToInt64(((Dictionary<string, object>)Lire(plan, "Monde"))["date"]) == date1 && Dit("Reculs") == "" && Dit("Perdus") == "");
        Cas("Palworld, présente sur ce PC : remise à l'identique", Reparer(pal, true, false) && Exacts == 1 && Generation() == gp);
        Effacer("palm", j2);
        Cas("Palworld, recul accepté", Reparer(palVide, true, true) && Manques() == 0);
        palVide.Recevoir();
        Cas("Palworld : le monde d'avant, entier", File.ReadAllBytes(palVide.Chemin("Level.sav")).SequenceEqual(l1) && File.ReadAllBytes(palVide.Chemin(fichePal)).SequenceEqual(Hasard(300, 32)));

        // 8. La liste des serveurs effacée, puis refaite avec ceux de ce PC ; puis tout le stockage.
        code.SetValue(null, codes["essai"]);
        T("Admin").GetField("Cle", Tout).SetValue(null, "admin-essai");
        var liste = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("InfosServeur")));
        foreach (var id in new[] { "essai", "palm" })
            liste.Add(Statique("InfosServeur", "Depuis", new Dictionary<string, object> { { "id", id }, { "nom", id }, { "code", codes[id] }, { "jeu", id == "palm" ? "palworld" : null } }));
        Func<string> perte = () =>
        {
            try { Generation(); return null; }
            catch (Exception ex) { return ex.GetType().Name == "CloudPerduException" ? (string)Lire(ex, "Quoi") : ex.ToString(); }
        };
        hote.Recevoir();
        long g8 = Generation();
        Local("POST", "/essai/effacer?cle=registre/serveurs.json");
        for (int i = 0; i < 35 && perte() == null; i++) Thread.Sleep(1000);   // le Worker garde le registre 30 s
        Cas("registre effacé : ni un code refusé ni une panne (" + perte() + ")", perte() == "registre");
        Statique("Reparation", "RefaireRegistre", liste, null);
        Cas("registre refait : les serveurs répondent, le monde n'a pas bougé", perte() == null && Generation() == g8);
        Statique("Reparation", "RefaireRegistre", liste, null);
        Cas("registre déjà là : refait deux fois ne casse rien", Generation() == g8);

        Local("POST", "/essai/seau?la=0");
        for (int i = 0; i < 35 && perte() == null; i++) Thread.Sleep(1000);
        Cas("stockage effacé : dit comme tel (" + perte() + ")", perte() == "seau");
        Local("POST", "/essai/seau?la=1");
        Statique("Reparation", "RefaireRegistre", liste, null);
        Cas("stockage recréé vide, PC sans monde : impossible, et dit", !Reparer(vide, false, true) && Lire(plan, "Impossible") != null);
        Cas("stockage recréé vide : le PC de l'hôte remet son monde entier, sans perte", Reparer(hote, false, false) && Manques() == 0);
        vide.Recevoir();
        Cas("stockage recréé vide : un autre PC le reçoit", File.ReadAllBytes(vide.Chemin(r0)).SequenceEqual(a));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
