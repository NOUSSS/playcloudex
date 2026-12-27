// Essai des optimisations d'office : régions complétées à 4 Ko, démarrage rapide de Paper, réglages de
// Performances, place sur le disque (Allegement, sous Windows seulement), sauvegardes par différence, mesure
// de Palworld, pré-génération, appels au cloud d'une appli qui ne fait rien ; et un site de plugins en panne pendant
// une création ou un lancement.
// Usage : mcs -codepage:utf8 -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Web.Extensions.dll -out:/tmp/build/essai-optimisation.exe essai-optimisation.cs
//         mono /tmp/build/essai-optimisation.exe <Cloudex.exe>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

static class EssaiOptimisation
{
    static int ok, ko;
    static Assembly appli;

    static void Cas(string nom, bool bon, object detail = null)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom + (bon || detail == null ? "" : " : " + detail));
        if (bon) ok++; else ko++;
    }

    static Type T(string nom) { return appli.GetType("Cloudex." + nom, true); }
    static object Appel(Type t, string nom, params object[] args)
    {
        var m = Methode(t, nom, args.Length);
        return m.Invoke(null, args.Concat(m.GetParameters().Skip(args.Length).Select(p => p.DefaultValue)).ToArray());
    }
    static MethodInfo Methode(Type t, string nom, int parametres)
    {
        return t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).First(m => m.Name == nom && m.GetParameters().Length >= parametres && m.GetParameters().Skip(parametres).All(p => p.IsOptional));
    }
    static string Sha(byte[] o) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(o)).Replace("-", "").ToLowerInvariant(); }

    static int Main(string[] args)
    {
        // Lancé à la place de Java (NouveauPaper).
        if (args.Contains("-XX:+VerifySharedSpaces")) return File.ReadAllText(args.First(a => a.StartsWith("-XX:AOTCache=")).Substring(13)) == "cache" ? 0 : 1;
        Console.OutputEncoding = new UTF8Encoding(false);
        appli = Assembly.LoadFrom(args[0]);
        ThreadPool.SetMinThreads(24, 24);   // comme l'appli (Program.Main)
        string tmp = Path.Combine(Path.GetTempPath(), "essai-optim-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(tmp);
        try
        {
            Regions(tmp);
            Demarrage(tmp);
            Sauvegardes(tmp);
            Entonnoirs(tmp);
            Mesure();
            PreGen(tmp);
            Pannes(tmp);
            Appels();
            Place(tmp);
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }

    static void Place(string tmp)
    {
        Func<string, bool> jeu = c => (bool)Appel(T("JeuOuvert"), "EstJeu", c);
        var jeux = new[] { @"C:\Users\x\.lunarclient\jre\bin\javaw.exe", @"D:\SteamLibrary\steamapps\common\Palworld\Pal\Binaries\Win64\Palworld-Win64-Shipping.exe",
            @"C:\XboxGames\Minecraft for Windows\Content\Minecraft.Windows.exe", @"C:\Program Files\Epic Games\Fortnite\FortniteGame.exe" };
        var autres = new[] { "", @"C:\Program Files (x86)\Steam\steam.exe", @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
            @"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe" };
        Cas("travaux de fond : un jeu ouvert est reconnu, ni les lanceurs ni le navigateur", jeux.All(jeu) && !autres.Any(jeu),
            string.Join(", ", jeux.Where(c => !jeu(c)).Concat(autres.Where(jeu))));
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;   // wofutil.dll et liens de NTFS
        var hasard = new Random(3);
        string serveurs = Path.Combine(tmp, "deux"), a = Path.Combine(serveurs, "a"), b = Path.Combine(serveurs, "b");
        foreach (var d in new[] { a, b }) Directory.CreateDirectory(Path.Combine(d, "libraries"));

        // Une région : un tiers de vide, comme les vraies.
        var region = new byte[3 << 20];
        for (int i = 0; i < region.Length; i += 12288) { var plein = new byte[8192]; hasard.NextBytes(plein); Array.Copy(plein, 0, region, i, 8192); }
        string froide = Path.Combine(a, "r.0.0.mca"), chaude = Path.Combine(a, "r.0.1.mca");
        File.WriteAllBytes(froide, region);
        File.WriteAllBytes(chaude, region);
        var date = DateTime.UtcNow.AddDays(-3);
        File.SetLastWriteTimeUtc(froide, date);
        long gagnes = (long)Appel(T("Allegement"), "Passer", Path.Combine(tmp, "app"), serveurs, CancellationToken.None);
        Func<string, long> surDisque = f => (long)Appel(T("Compression"), "SurDisque", f);
        Cas("région froide compressée, celle du jour laissée", gagnes > 0 && surDisque(froide) < region.Length * 3 / 4 && surDisque(chaude) >= region.Length, gagnes);
        Cas("région compressée : même contenu, même taille, même date", Sha(File.ReadAllBytes(froide)) == Sha(region)
            && new FileInfo(froide).Length == region.Length && File.GetLastWriteTimeUtc(froide) == date);
        using (var f = new FileStream(froide, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            f.Position = 5000;
            f.WriteByte(42);
            f.SetLength(region.Length + 4096);
        }
        Array.Resize(ref region, region.Length + 4096);
        region[5000] = 42;
        Cas("région compressée puis modifiée par le serveur : rien de perdu", Sha(File.ReadAllBytes(froide)) == Sha(region));

        var jar = new byte[50000];
        hasard.NextBytes(jar);
        string ja = Path.Combine(a, "libraries", "x.jar"), jb = Path.Combine(b, "libraries", "x.jar"), autre = Path.Combine(b, "libraries", "y.jar");
        File.WriteAllBytes(ja, jar);
        File.SetLastWriteTimeUtc(ja, date);
        File.WriteAllBytes(jb, jar);
        File.WriteAllBytes(Path.Combine(a, "libraries", "y.jar"), new byte[100]);
        File.WriteAllBytes(autre, Enumerable.Repeat((byte)1, 100).ToArray());
        Cas("jar commun à deux serveurs : gardé une fois, avec la date de l'autre", (long)Appel(T("Allegement"), "Jumeler", b, new[] { a }) == jar.Length
            && File.GetLastWriteTimeUtc(jb) == date && File.ReadAllBytes(jb).SequenceEqual(jar) && File.ReadAllBytes(autre)[0] == 1);
        // paperclip réécrit sur place le jar de versions\ : jumelé, il changerait aussi celui de l'autre.
        foreach (var d in new[] { a, b }) { Directory.CreateDirectory(Path.Combine(d, "versions")); File.WriteAllBytes(Path.Combine(d, "versions", "paper.jar"), jar); }
        Appel(T("Allegement"), "Jumeler", b, new[] { a });
        using (var f = new FileStream(Path.Combine(b, "versions", "paper.jar"), FileMode.Open, FileAccess.Write)) f.WriteByte((byte)(jar[0] ^ 1));
        Cas("jar de Paper réécrit sur place dans un serveur : l'autre garde le sien", File.ReadAllBytes(Path.Combine(a, "versions", "paper.jar")).SequenceEqual(jar));
        string neuf = jb + ".neuf";
        File.WriteAllText(neuf, "nouvelle version");
        Appel(T("Nuage"), "Remplacer", neuf, jb);
        Cas("jar remplacé dans un serveur : l'autre garde le sien", File.ReadAllBytes(ja).SequenceEqual(jar) && File.ReadAllText(jb) == "nouvelle version");
    }

    static void Regions(string tmp)
    {
        var nuage = T("Nuage");
        var hasard = new Random(7);
        var region = new byte[8192 + 3000];
        hasard.NextBytes(region);
        var complete = new byte[12288];
        Array.Copy(region, complete, region.Length);
        string dossier = Path.Combine(tmp, "arbre");
        Directory.CreateDirectory(dossier);
        File.WriteAllBytes(Path.Combine(dossier, "r.0.0.mca"), region);
        File.WriteAllBytes(Path.Combine(dossier, "level.dat"), region);

        var c = (byte[])Appel(nuage, "Completer", "world/region/r.0.0.mca", region);
        Cas("région complétée à 4 Ko par des zéros", c.Length == 12288 && Sha(c) == Sha(complete));
        Cas("autre fichier jamais complété", ((byte[])Appel(nuage, "Completer", "world/level.dat", region)).Length == region.Length);
        Cas("région déjà complète ou trop courte : telle quelle", ((byte[])Appel(nuage, "Completer", "a/r.1.1.mca", complete)).Length == 12288
            && ((byte[])Appel(nuage, "Completer", "a/r.1.1.mca", new byte[100])).Length == 100);
        Cas("empreinte d'une région sur le disque = celle de sa copie complétée",
            (string)Appel(nuage, "HacherPartage", Path.Combine(dossier, "r.0.0.mca")) == Sha(complete));
        Cas("empreinte d'un autre fichier = son sha256", (string)Appel(nuage, "HacherPartage", Path.Combine(dossier, "level.dat")) == Sha(region));

        // L'index du dossier : même empreinte avant et après que Paper a complété la région lui-même.
        var arbreType = T("Arbre");
        Func<string, bool> tout = x => true;
        var arbre = Activator.CreateInstance(arbreType, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object[] { dossier, Path.Combine(tmp, "index.json"), tout, tout }, null);
        var analyser = arbreType.GetMethod("Analyser");
        var avant = (IDictionary)analyser.Invoke(arbre, new object[] { null, true });
        var fichier = avant["r.0.0.mca"];
        string h1 = (string)fichier.GetType().GetField("H").GetValue(fichier);
        long t1 = (long)fichier.GetType().GetField("T").GetValue(fichier);
        File.WriteAllBytes(Path.Combine(dossier, "r.0.0.mca"), complete);
        File.SetLastWriteTimeUtc(Path.Combine(dossier, "r.0.0.mca"), DateTime.UtcNow.AddMinutes(1));
        var apres = (IDictionary)analyser.Invoke(arbre, new object[] { null, true });
        var f2 = apres["r.0.0.mca"];
        Cas("région : même empreinte avant et après l'arrêt de Paper (rien à renvoyer)",
            h1 == Sha(complete) && (string)f2.GetType().GetField("H").GetValue(f2) == h1 && t1 == 12288, h1);
    }

    static void Zip(string chemin, Dictionary<string, string> entrees)
    {
        using (var z = ZipFile.Open(chemin, ZipArchiveMode.Create))
            foreach (var e in entrees)
                using (var w = new StreamWriter(z.CreateEntry(e.Key).Open(), new UTF8Encoding(false))) w.Write(e.Value);
    }

    static void Demarrage(string tmp)
    {
        var dr = T("DemarrageRapide");
        string srv = Path.Combine(tmp, "srv"), aot = Path.Combine(tmp, "aot"), java = Path.Combine(tmp, "java", "bin", "java");
        Directory.CreateDirectory(Path.GetDirectoryName(java));
        File.WriteAllText(java, "");
        File.WriteAllText(Path.Combine(tmp, "java", "release"), "JAVA_VERSION=\"25.0.5\"\n");
        Directory.CreateDirectory(Path.Combine(srv, "versions", "26.2"));
        Directory.CreateDirectory(Path.Combine(srv, "libraries", "a", "b"));
        byte[] paper = Encoding.UTF8.GetBytes("le jar de paper");
        Zip(Path.Combine(srv, "server.jar"), new Dictionary<string, string> {
            { "META-INF/versions.list", Sha(paper) + "\t26.2\t26.2/paper-26.2.jar\n" },
            { "META-INF/libraries.list", "00\ta:b:1\ta/b/b-1.jar\n" },
            { "META-INF/main-class", "org.bukkit.craftbukkit.Main" } });
        Func<object> preparer = () => Appel(dr, "Preparer", srv, aot, java, "-Xmx4G");
        Func<object, string, string> champ = (l, n) => l == null ? null : (string)l.GetType().GetField(n).GetValue(l);

        Cas("paperclip pas encore extrait : lancement habituel", preparer() == null);
        File.WriteAllBytes(Path.Combine(srv, "versions", "26.2", "paper-26.2.jar"), paper);
        File.WriteAllText(Path.Combine(srv, "libraries", "a", "b", "b-1.jar"), "lib");
        var l1 = preparer();
        string a1 = champ(l1, "Arguments");
        Cas("pas de cache : lancement direct, sans paperclip et sans rien enregistrer pendant la partie", a1 != null && !a1.Contains("AOT")
            && a1.EndsWith(" org.bukkit.craftbukkit.Main") && a1.Contains("-cp versions" + Path.DirectorySeparatorChar + "26.2"), a1);
        string conf = champ(l1, "Configuration"), cache = champ(l1, "Cache");
        File.WriteAllText(conf, "x");
        var l2 = preparer();
        Cas("enregistrement déjà fait : pas refait", Appel(dr, "Entrainer", srv, java, "-Xmx4G", l2, CancellationToken.None) == null && champ(l2, "Cache") == cache);
        var note = (string)Appel(dr, "Fabriquer", srv, java, "-Xmx4G", l2, CancellationToken.None);
        Cas("enregistrement incomplet : pas de cache, un échec noté", note != null && note.Contains("pas fabriqué") && !File.Exists(conf) && !File.Exists(cache), note);
        File.WriteAllBytes(cache, new byte[16]);
        var l3 = preparer();
        Cas("cache présent : démarrage rapide", champ(l3, "Arguments") != null && champ(l3, "Arguments").Contains("-XX:AOTCache=\"" + cache + "\"")
            && champ(l3, "Configuration") == null, champ(l3, "Arguments"));
        Cas("autres réglages de Java : autre cache", champ(Appel(dr, "Preparer", srv, aot, java, "-Xmx6G"), "Cache") != cache);
        File.Delete(cache);
        Appel(dr, "NoterEchec", l3, "essai");
        Cas("deux échecs pour cette version : lancement habituel", preparer() == null);
        File.WriteAllBytes(Path.Combine(srv, "versions", "26.2", "paper-26.2.jar"), Encoding.UTF8.GetBytes("un autre build"));
        Cas("jar extrait d'une autre version de Paper : lancement habituel", Appel(dr, "Preparer", srv, aot, java, "-Xmx5G") == null);
        ServeurJetable(dr, srv, Path.Combine(aot, "essai"));
    }

    static void ServeurJetable(Type dr, string srv, string essai)
    {
        string plugins = Path.Combine(srv, "plugins"), geyser = Path.Combine(plugins, "Geyser-Spigot"), config = Path.Combine(geyser, "config.yml");
        foreach (var d in new[] { "nethernet", "extensions", "locales" }) Directory.CreateDirectory(Path.Combine(geyser, d));
        Directory.CreateDirectory(Path.Combine(plugins, "floodgate"));
        File.WriteAllText(Path.Combine(geyser, "nethernet", "identite.json"), "secret");
        File.WriteAllText(Path.Combine(geyser, "extensions", "MCXboxBroadcast.jar"), "comptes");
        File.WriteAllText(Path.Combine(geyser, "locales", "fr_fr.json"), "{}");
        File.WriteAllText(Path.Combine(plugins, "floodgate", "key.pem"), "secret");
        File.WriteAllText(Path.Combine(srv, "ops.json"), "[]");
        foreach (var n in new[] { "Geyser-Spigot.jar", "floodgate-spigot.jar" }) File.WriteAllText(Path.Combine(plugins, n), "jar");
        File.WriteAllText(config, "bedrock:\n  address: 0.0.0.0\n  port: 19201\n  signaling:\n    mode: hybrid\n    advertise-addresses: [\"82.65.1.2:19201\"]\n    nxs:\n      advertise-addresses: [\"82.65.1.2:19201\"]\n");
        string avant = File.ReadAllText(config);
        Appel(dr, "MonterEssai", srv, essai);
        Appel(dr, "ReglerEssai", essai);
        var tous = Directory.GetFiles(essai, "*", SearchOption.AllDirectories).Select(f => f.Substring(essai.Length + 1).Replace('\\', '/')).ToList();
        Cas("serveur jetable : les jars et les textes du jeu", tous.Contains("versions/26.2/paper-26.2.jar") && tous.Contains("libraries/a/b/b-1.jar")
            && tous.Contains("plugins/Geyser-Spigot.jar") && tous.Contains("plugins/Geyser-Spigot/locales/fr_fr.json"), string.Join(" ", tous));
        Cas("serveur jetable : ni clé, ni inscription, ni comptes, ni monde", !tous.Any(f => f.Contains("nethernet") || f.Contains("extensions") || f.EndsWith("key.pem") || f.EndsWith("ops.json") || f.StartsWith("world")), string.Join(" ", tous));
        string y = File.ReadAllText(Path.Combine(essai, "plugins", "Geyser-Spigot", "config.yml")), p = File.ReadAllText(Path.Combine(essai, "server.properties"));
        Cas("serveur jetable : rien vers Warden ni vers Internet", y.Contains("mode: builtin") && y.Contains("address: 127.0.0.1") && !y.Contains("82.65.1.2") && !y.Contains("19201")
            && p.Contains("server-ip=127.0.0.1\n") && File.ReadAllText(Path.Combine(essai, "plugins", "bStats", "config.yml")).Contains("enabled: false"), y);
        Cas("le vrai serveur n'est pas touché", File.ReadAllText(config) == avant);
        // Un Geyser jamais lancé ici s'inscrirait chez Warden avec ses réglages par défaut.
        File.WriteAllText(config, "bedrock:\n  port: 19132\n");
        Appel(dr, "MonterEssai", srv, essai);
        Cas("Geyser sans réglage de signalisation : laissé de côté", !File.Exists(Path.Combine(essai, "plugins", "Geyser-Spigot.jar")) && File.Exists(Path.Combine(essai, "plugins", "floodgate-spigot.jar")));
        Directory.Delete(essai, true);
        // Sans hébergement, seulement ce que ce PC a déjà lancé.
        string aot = Path.GetDirectoryName(essai);
        Func<bool> deja = () => (bool)Appel(dr, "DejaHeberges", srv, aot);
        bool jamais = deja();
        Appel(dr, "NoterHeberges", srv, aot);
        bool apres = deja();
        File.WriteAllText(Path.Combine(plugins, "recu.jar"), "reçu d'un autre PC");
        Cas("serveur jetable : seulement les jars déjà hébergés sur ce PC", !jamais && apres && !deja(), jamais + " " + apres);
        object l = Activator.CreateInstance(dr.GetNestedType("Lancement", BindingFlags.Public | BindingFlags.NonPublic), true);
        foreach (var c in new[] { new[] { "DossierAot", aot }, new[] { "Cle", "x" }, new[] { "Configuration", Path.Combine(aot, "paper-x.aotconf3") } }) l.GetType().GetField(c[0]).SetValue(l, c[1]);
        string refus;
        try { refus = (string)Appel(dr, "Entrainer", srv, "java-absent", "", l, CancellationToken.None); }
        catch (TargetInvocationException ex) { refus = "lancé : " + ex.InnerException.Message; }
        Cas("serveur jetable : pas lancé avec un plugin jamais hébergé ici", refus != null && refus.Contains("prochain hébergement") && !Directory.Exists(essai), refus);
        Cas("effacer le serveur jetable ne touche pas aux jars du vrai", File.Exists(Path.Combine(srv, "libraries", "a", "b", "b-1.jar")));
    }

    static void PreGen(string tmp)
    {
        var pg = T("PreGeneration");
        string srv = Path.Combine(tmp, "pregen");
        Directory.CreateDirectory(Path.Combine(srv, "plugins"));
        Zip(Path.Combine(srv, "server.jar"), new Dictionary<string, string> { { "META-INF/versions.list", "00\t26.2\t26.2/paper-26.2.jar\n" } });
        Cas("pré-génération : version de Paper lue dans server.jar", (string)Appel(pg, "VersionPaper", srv) == "26.2");
        // Réponse de Hangar telle que l'appli la lit (DeserializeObject : tableaux en object[]).
        var hangar = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(
            "{\"name\":\"1.5.120\",\"platformDependencies\":{\"PAPER\":[\"26.1\",\"26.2\",\"26.3\"]}}") as Dictionary<string, object>;
        var versions = Appel(T("Plugins"), "VersionsPaper", hangar) as List<string>;
        Cas("Chunky : versions de Paper lues dans la réponse de Hangar", versions != null && versions.Contains("26.2") && versions.Count == 3,
            versions == null ? "null" : string.Join(",", versions));
        Cas("pré-génération : rien sans Chunky", !(bool)Appel(pg, "Installe", srv) && !(bool)Appel(pg, "Regler", srv));
        File.WriteAllText(Path.Combine(srv, "plugins", "Chunky.jar"), "");
        string conf = Path.Combine(srv, "plugins", "Chunky", "config.yml");
        bool fait = (bool)Appel(pg, "Regler", srv);
        string texte = File.Exists(conf) ? File.ReadAllText(conf) : "";
        Cas("Chunky : réglages écrits avant son premier lancement", fait && texte.Contains("silent: true") && texte.Contains("continue-on-restart: false") && texte.Contains("language: en"), texte);
        File.WriteAllText(conf, "# Chunky Configuration\nversion: 2\nlanguage: en\ncontinue-on-restart: false\nforce-load-existing-chunks: false\nsilent: false\nupdate-interval: 1\n");
        fait = (bool)Appel(pg, "Regler", srv);
        texte = File.ReadAllText(conf);
        Cas("Chunky : sa configuration gardée, progression coupée", fait && texte.Contains("silent: true") && texte.Contains("update-interval: 1") && texte.StartsWith("# Chunky"), texte);
        Cas("Chunky : déjà réglé, rien de réécrit", !(bool)Appel(pg, "Regler", srv));

        Cas("pré-génération : à lancer au début", (string)Appel(pg, "Etat", srv) == "a-lancer");
        string regions = Path.Combine(srv, "world", "dimensions", "minecraft", "overworld", "region");
        Directory.CreateDirectory(regions);
        var tete = new byte[8192];
        tete[0 * 4 + 2] = 2; tete[0 * 4 + 3] = 1; tete[900 * 4 + 1] = 1; tete[900 * 4 + 3] = 1;
        File.WriteAllBytes(Path.Combine(regions, "r.0.0.mca"), tete);
        File.WriteAllBytes(Path.Combine(regions, "r.-1.2.mca"), new byte[8192]);
        Appel(pg, "Photographier", srv);
        string marque = Path.Combine(srv, "cloudex-pregeneration.json");
        var m = File.Exists(marque) ? (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(marque)) : null;
        var avant = m == null ? null : (Dictionary<string, object>)m["avant"];
        byte[] bits = avant != null && avant.ContainsKey("0.0") ? Convert.FromBase64String((string)avant["0.0"]) : new byte[0];
        Cas("liste des chunks d'avant : un bit par chunk présent", bits.Length == 128 && bits[0] == 1 && (bits[900 >> 3] & (1 << (900 & 7))) != 0
            && bits.Sum(b => Convert.ToString(b, 2).Count(c => c == '1')) == 2 && !avant.ContainsKey("-1.2"), m == null ? "pas de marque" : File.ReadAllText(marque));
        Cas("monde neuf : carré de 1500 blocs autour de 0, 0, pas fini", m != null && Convert.ToInt32(m["rayon"]) == 1500 && !(bool)m["finie"]
            && ((object[])m["centre"]).Select(Convert.ToInt32).SequenceEqual(new[] { 0, 0 }));
        string premiere = File.ReadAllText(marque);
        File.WriteAllBytes(Path.Combine(regions, "r.5.5.mca"), tete);
        Appel(pg, "Photographier", srv);
        Cas("liste des chunks d'avant jamais refaite", File.ReadAllText(marque) == premiere);

        string tache = Path.Combine(srv, "plugins", "Chunky", "tasks", "minecraft", "overworld.properties");
        Directory.CreateDirectory(Path.GetDirectoryName(tache));
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=false\ncenter-x=0.0\ncenter-z=0.0\nradius=1500.0\nshape=square\n");
        Cas("tâche de Chunky en cours : à reprendre", (string)Appel(pg, "Etat", srv) == "en-pause");
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=false\nradius=600.0\n");
        Cas("tâche d'un autre rayon : la nôtre à lancer", (string)Appel(pg, "Etat", srv) == "a-lancer");
        // Un joueur arrive au bord du petit carré : le grand, sans dévoiler ce que personne n'a vu.
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=true\nradius=1500.0\n");
        Cas("tâche finie sans que l'appli l'ait vu : finie", (string)Appel(pg, "Etat", srv) == "finie");
        var plein = new byte[8192];
        for (int k = 0; k < 1024; k++) plein[k * 4 + 2] = 2;
        File.WriteAllBytes(Path.Combine(regions, "r.2.0.mca"), plein);
        Cas("chunks de Chunky juste dehors (1024 à 1535) : toujours finie", (string)Appel(pg, "Etat", srv) == "finie");
        File.WriteAllBytes(Path.Combine(regions, "r.3.0.mca"), plein);   // 1536 à 2047 : dehors à partir de 1757
        Cas("un joueur au bord : le grand carré à lancer", (string)Appel(pg, "Etat", srv) == "a-lancer");
        Appel(pg, "Photographier", srv);
        m = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(marque));
        avant = (Dictionary<string, object>)m["avant"];
        bits = avant.ContainsKey("3.0") ? Convert.FromBase64String((string)avant["3.0"]) : new byte[128];
        Cas("agrandi : 3000, à refaire, et seuls les chunks loin du petit carré ajoutés à la carte", Convert.ToInt32(m["rayon"]) == 3000 && !(bool)m["finie"]
            && !avant.ContainsKey("2.0") && bits[0] == 0 && bits[1] == 0xC0 && bits[2] == 0xFF && bits[3] == 0xFF && avant.ContainsKey("0.0"), File.ReadAllText(marque));
        Cas("agrandi : pas repris par l'ancienne tâche", (string)Appel(pg, "Etat", srv) == "a-lancer");
        File.WriteAllText(tache, "cancelled=false\nradius=3000.0\n");
        Cas("grand carré en cours : à reprendre", (string)Appel(pg, "Etat", srv) == "en-pause");
        Appel(pg, "NoterFin", srv);
        Cas("fin notée : finie pour tous les PC", (string)Appel(pg, "Etat", srv) == "finie");
        premiere = File.ReadAllText(marque);
        Appel(pg, "Photographier", srv);
        Cas("monde au grand carré (tous ceux d'avant) : plus rien ne change", File.ReadAllText(marque) == premiere);
        File.Delete(marque);
        File.Delete(tache);
        Appel(pg, "Photographier", srv);
        Cas("monde déjà exploré, jamais pré-généré : le grand carré tout de suite", File.ReadAllText(marque).Contains("\"rayon\":3000"), File.ReadAllText(marque));
        var reprise = (string[])Appel(pg, "Commandes", "en-pause", 1500);
        var debut = (string[])Appel(pg, "Commandes", "a-lancer", 1500);
        Cas("commandes : reprise, ou carré autour de 0, 0", reprise.SequenceEqual(new[] { "chunky continue" })
            && debut.Contains("chunky center 0 0") && debut.Contains("chunky radius 1500") && debut.Contains("chunky pattern region")
            && debut.Last() == "chunky start", string.Join(" | ", debut));
    }

    // Le fil de la fenêtre, tenu par l'essai : la suite de chaque « await » attend Tourner.
    class Fil : SynchronizationContext
    {
        readonly System.Collections.Concurrent.BlockingCollection<Action> suites = new System.Collections.Concurrent.BlockingCollection<Action>();
        public override void Post(SendOrPostCallback d, object etat) { suites.Add(() => d(etat)); }
        public void Tourner(Func<bool> encore)
        {
            Action suite;
            while (encore()) { if (!suites.TryTake(out suite, 30000)) throw new Exception("l'appli attend sans fin"); suite(); }
        }
    }

    // Chaque appel compte dans le quota gratuit de Cloudflare, partagé par tout le groupe. La vraie minuterie (TicNuage) d'une
    // fenêtre jamais montrée, dont l'essai recule les heures notées au lieu d'attendre.
    static void Appels()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) return;   // la fenêtre demande WebView2 à côté de l'essai
        const BindingFlags tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var type = T("FenetrePrincipale");
        var tic = type.GetMethod("TicNuage", tout);
        object f = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
        var champs = type.GetFields(tout).Where(c => !c.IsStatic).ToList();
        foreach (var c in champs.Where(c => c.GetValue(f) == null && c.FieldType.Namespace == "System.Collections.Generic" && c.FieldType.GetConstructor(Type.EmptyTypes) != null)) c.SetValue(f, Activator.CreateInstance(c.FieldType));
        Action<string, object> mettre = (nom, v) => type.GetField(nom, tout).SetValue(f, v);
        mettre("moi", Activator.CreateInstance(T("Moi")));
        mettre("options", Activator.CreateInstance(T("Options"), new object[] { new[] { "x" } }));
        mettre("ordres", null);   // LesOrdres les range
        mettre("prochainSignalAcces", DateTime.MaxValue);   // il cherche le pseudo sur ce PC

        var libre = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        libre.Start();
        string url = "http://127.0.0.1:" + ((IPEndPoint)libre.LocalEndpoint).Port;
        libre.Stop();
        int appels = 0;
        var cloud = new HttpListener();
        cloud.Prefixes.Add(url + "/");
        cloud.Start();
        new Thread(() =>
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = cloud.GetContext(); } catch (Exception) { return; }
                Interlocked.Increment(ref appels);
                var corps = Encoding.UTF8.GetBytes("{\"generation\":1}");
                c.Response.OutputStream.Write(corps, 0, corps.Length);
                c.Response.Close();
            }
        }) { IsBackground = true }.Start();
        var urlDe = T("Connexion").GetField("Url", tout);
        object avant = urlDe.GetValue(null);
        var liste = (IList)T("MesServeurs").GetField("Liste", tout).GetValue(null);
        var fil = new Fil();
        var filAvant = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(fil);
        try
        {
            urlDe.SetValue(null, url);
            Action<int> remplir = n =>
            {
                liste.Clear();
                for (int i = 0; i < n; i++)
                {
                    object s = Activator.CreateInstance(T("InfosServeur"));
                    foreach (string c in new[] { "Id", "Nom", "Code" }) s.GetType().GetField(c).SetValue(s, "s" + i);
                    liste.Add(s);
                }
            };
            Action<int> passer = secondes =>
            {
                Func<DateTime, DateTime> recule = d => d.Year < 2000 || d.Year > 9000 ? d : d.AddSeconds(-secondes);
                foreach (var c in champs)
                {
                    if (c.FieldType == typeof(DateTime)) c.SetValue(f, recule((DateTime)c.GetValue(f)));
                    var lus = c.GetValue(f) as Dictionary<string, Tuple<DateTime, Dictionary<string, object>>>;
                    if (lus != null) foreach (string k in lus.Keys.ToList()) lus[k] = Tuple.Create(recule(lus[k].Item1), lus[k].Item2);
                }
            };
            Func<int, int> minutes = n =>
            {
                int debut = appels;
                for (int i = 0; i < n * 12; i++)
                {
                    tic.Invoke(f, null);
                    fil.Tourner(() => (bool)type.GetField("autresEnCours", tout).GetValue(f));
                    passer(5);
                }
                return appels - debut;
            };
            var compte = new Dictionary<string, int>();
            foreach (int n in new[] { 2, 12 })
                foreach (bool vue in new[] { false, true })
                {
                    remplir(n);
                    mettre("pageprete", vue);
                    compte[n + (vue ? " à l'écran" : " cachés")] = minutes(20);
                }
            Cas("appels au cloud : liste cachée, autant qu'à l'écran pour 2 serveurs, au plus le quart pour 12",
                compte["2 cachés"] >= 2 && compte["2 cachés"] == compte["2 à l'écran"] && compte["12 cachés"] >= 12 && compte["12 cachés"] * 4 <= compte["12 à l'écran"],
                string.Join(", ", compte.Select(c => c.Key + " : " + c.Value)) + " appels en 20 min, voir AutresARelire (Cloudex.cs)");

            // Liste lue moins souvent : un ordre du site ne se contente pas de ce qu'elle savait.
            Func<int> deuxOrdres = () =>
            {
                int debut = appels;
                var ordres = new[] { 0, 1 }.Select(i => (System.Threading.Tasks.Task)type.GetMethod("RelirePourOrdre", tout).Invoke(f, new object[] { "s3" })).ToArray();
                var tous = System.Threading.Tasks.Task.WhenAll(ordres);
                tous.ContinueWith(x => { }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());   // réveille Tourner
                fil.Tourner(() => !tous.IsCompleted);
                return appels - debut;
            };
            deuxOrdres();
            int frais = deuxOrdres();
            passer(60);
            int vieux = deuxOrdres();
            Cas("ordre du site : l'état de son serveur, vieux d'une minute, est relu une fois avant", frais == 0 && vieux == 1, frais + " puis " + vieux + " lectures, voir RelirePourOrdre (Canal.cs)");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(filAvant);
            urlDe.SetValue(null, avant);
            liste.Clear();
            cloud.Close();
        }
    }

    // Les sites des plugins, joués ici : chaque adresse https:// de l'appli mène à ce PC.
    class Sites : IWebRequestCreate
    {
        public string Builds;   // la liste des builds de Paper
        public readonly HashSet<string> EnPanne = new HashSet<string>(), Muets = new HashSet<string>(), Vus = new HashSet<string>();
        readonly HttpListener ecoute = new HttpListener();
        readonly string racine;
        public static readonly byte[] Jar = Encoding.ASCII.GetBytes("un jar");

        public Sites()
        {
            var libre = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            libre.Start();
            racine = "http://127.0.0.1:" + ((IPEndPoint)libre.LocalEndpoint).Port + "/";
            libre.Stop();
            ecoute.Prefixes.Add(racine);
            ecoute.Start();
            foreach (var h in new[] { "download.geysermc.org", "hangar.papermc.io", "fill.papermc.io", "api.github.com" }) WebRequest.RegisterPrefix("https://" + h + "/", this);
            new Thread(() => { while (true) { var c = ecoute.GetContext(); ThreadPool.QueueUserWorkItem(o => Repondre(c)); } }) { IsBackground = true }.Start();
        }

        public WebRequest Create(Uri u) { return WebRequest.Create(racine + u.Host + u.PathAndQuery); }

        void Repondre(HttpListenerContext c)
        {
            string chemin = c.Request.Url.AbsolutePath.Substring(1), hote = chemin.Split('/')[0];
            lock (Vus) Vus.Add(hote);
            if (Muets.Contains(hote)) return;
            byte[] corps = Jar;
            string jar = "\"sha256\":\"" + Sha(Jar) + "\"", https = "https://" + hote;
            if (EnPanne.Contains(hote)) c.Response.StatusCode = 503;
            else if (chemin.EndsWith("/latestrelease")) corps = Encoding.UTF8.GetBytes("5.0.0");
            else if (chemin.EndsWith("/latest") && hote == "download.geysermc.org") corps = Encoding.UTF8.GetBytes("{\"project_name\":\"X\",\"version\":\"2\",\"build\":3,\"downloads\":{\"spigot\":{" + jar + "}}}");
            else if (chemin.EndsWith("/versions/5.0.0")) corps = Encoding.UTF8.GetBytes("{\"downloads\":{\"PAPER\":{\"downloadUrl\":\"" + https + "/jar\",\"fileInfo\":{\"sha256Hash\":\"" + Sha(Jar) + "\"}}},\"platformDependencies\":{\"PAPER\":[\"26.3\"]}}");
            else if (chemin.EndsWith("/builds/latest")) corps = Encoding.UTF8.GetBytes("{\"id\":7,\"channel\":\"STABLE\",\"downloads\":{\"server:default\":{\"url\":\"" + https + "/jar\",\"checksums\":{" + jar + "}}}}");
            else if (chemin.EndsWith("/builds")) corps = Encoding.UTF8.GetBytes(Builds);
            else if (hote == "fill.papermc.io" && !chemin.EndsWith("/jar")) corps = Encoding.UTF8.GetBytes("{\"version\":{\"java\":{\"version\":{\"minimum\":25}}}}");
            else if (hote == "api.github.com") c.Response.StatusCode = 403;
            try { c.Response.OutputStream.Write(corps, 0, corps.Length); c.Response.Close(); } catch (Exception) { }
        }
    }

    static void Pannes(string tmp)
    {
        const BindingFlags tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        ServicePointManager.DefaultConnectionLimit = 50;   // tous les sites sont ici la même adresse
        var sites = new Sites();
        Type creation = T("Creation"), plugins = T("Plugins");
        // Les chemins de l'appli sont ceux de Windows : ici « plugins\\x.jar » est un nom de fichier.
        Func<string, string, bool> la = (d, f) => File.Exists(Path.Combine(d, @"plugins\" + f + ".jar"));
        string remarques = null;
        Func<string, bool, object> telecharger = (d, bedrock) =>
        {
            Directory.CreateDirectory(Path.Combine(d, "plugins"));
            var c = Activator.CreateInstance(creation);
            foreach (var v in new Dictionary<string, object> { { "Id", "x" }, { "Nom", "x" }, { "Version", "26.3" }, { "Bedrock", bedrock }, { "Etape", new Action<string, string, long, long>((a, b, e, g) => { }) } })
                creation.GetField(v.Key, tout).SetValue(c, v.Value);
            creation.GetMethod("Telecharger", tout).Invoke(c, new object[] { d });
            remarques = string.Join(" | ", (List<string>)creation.GetField("Remarques", tout).GetValue(c));
            object choix;
            ((Dictionary<string, object>)creation.GetMethod("Corps", tout).Invoke(c, null)).TryGetValue("bedrock", out choix);
            return choix;
        };

        sites.EnPanne.Add("download.geysermc.org");
        string srv = Path.Combine(tmp, "panne-geyser");
        object note = telecharger(srv, true);
        Cas("GeyserMC en panne : le serveur se crée, Bedrock est noté pour plus tard et la panne est dite", File.Exists(Path.Combine(srv, "server.jar")) && la(srv, "ViaVersion") && la(srv, "Chunky")
            && !la(srv, "Geyser-Spigot") && !la(srv, "floodgate-spigot") && true.Equals(note) && remarques.StartsWith("panne temporaire chez GeyserMC"), note + ", " + remarques);

        sites.EnPanne.Clear();
        sites.Vus.Clear();
        srv = Path.Combine(tmp, "sans-bedrock");
        note = telecharger(srv, false);
        Cas("sans Bedrock : GeyserMC n'est pas interrogé", la(srv, "ViaVersion") && false.Equals(note) && !sites.Vus.Contains("download.geysermc.org") && remarques == "", remarques);

        sites.EnPanne.Add("hangar.papermc.io");
        srv = Path.Combine(tmp, "panne-hangar");
        telecharger(srv, true);
        bool sans = File.Exists(Path.Combine(srv, "server.jar")) && la(srv, "Geyser-Spigot") && !la(srv, "ViaVersion") && remarques.StartsWith("panne temporaire chez PaperMC");
        sites.EnPanne.Clear();
        var releve = Appel(plugins, "Derniers", 25);
        Appel(plugins, "Precharger", releve, releve);
        var faits = (List<string>)Appel(plugins, "MettreAJour", srv, Activator.CreateInstance(typeof(List<>).MakeGenericType(plugins.GetNestedType("AFaire"))));
        Cas("Hangar en panne : ViaVersion et ViaBackwards arrivent à un lancement suivant", sans && la(srv, "ViaVersion") && la(srv, "ViaBackwards")
            && !File.Exists(Path.Combine(srv, "plugins", "cloudex-a-ajouter.txt")), remarques + " / " + string.Join(", ", faits));

        NouveauPaper(tmp, sites);

        sites.Muets.Add("download.geysermc.org");
        var duree = System.Diagnostics.Stopwatch.StartNew();
        releve = Appel(plugins, "Derniers", 3);
        srv = Path.Combine(tmp, "panne-lancement");
        Directory.CreateDirectory(Path.Combine(srv, "plugins"));
        Appel(plugins, "ReglerBedrock", srv, (bool?)true, Activator.CreateInstance(typeof(List<>).MakeGenericType(plugins.GetNestedType("AFaire"))));
        Cas("GeyserMC muet : ce qui était déjà téléchargé se pose quand même", la(srv, "Geyser-Spigot") && la(srv, "floodgate-spigot"));
        var muets = (List<string>)plugins.GetNestedType("Releve").GetField("Muets").GetValue(releve);
        Cas("GeyserMC muet : les autres plugins sont lus, sans l'attendre longtemps", muets.Count == 3 && duree.Elapsed.TotalSeconds < 8, "muets : " + string.Join(", ", muets) + ", en " + duree.Elapsed.TotalSeconds + " s");

        sites.EnPanne.Add("fill.papermc.io");
        string erreur = null;
        try { Appel(T("Paper"), "Versions"); } catch (TargetInvocationException ex) { erreur = ex.InnerException.Message; }
        Cas("PaperMC en panne : l'erreur nomme le service", erreur == "panne temporaire chez PaperMC, réessaie plus tard", erreur);
    }

    // Un nouveau build de Paper : jamais un lancement sans cache tant que l'appli peut encore le préparer, ni un correctif retenu plus d'un jour.
    static void NouveauPaper(string tmp, Sites sites)
    {
        Type dr = T("DemarrageRapide"), plugins = T("Plugins");
        // Cet essai joue Java : il refuse un cache abîmé (voir Main).
        string java = Path.Combine(tmp, "java", "bin", "faux-java.exe"), version = Path.Combine("versions", "26.5", "paper-26.5.jar"), biblio = Path.Combine("libraries", "b-1.jar"), modele = Path.Combine(tmp, "modeles");
        Directory.CreateDirectory(Path.GetDirectoryName(java));
        File.Copy(Assembly.GetExecutingAssembly().Location, java, true);
        T("Chemins").GetField("Java").SetValue(null, java);
        // Le jar d'un build ; « extrait » : ce que paperclip en tire.
        Action<string, string, bool> build = (d, nom, extrait) =>
        {
            byte[] paper = Encoding.UTF8.GetBytes("paper " + nom), lib = Encoding.UTF8.GetBytes("lib");
            Directory.CreateDirectory(d);
            if (File.Exists(Path.Combine(modele, nom))) File.Copy(Path.Combine(modele, nom), Path.Combine(d, "server.jar"));
            else Zip(Path.Combine(d, "server.jar"), new Dictionary<string, string> { { "META-INF/versions.list", Sha(paper) + "\t26.5\t26.5/paper-26.5.jar\n" },
                { "META-INF/libraries.list", Sha(lib) + "\ta:b:1\tb-1.jar\n" }, { "META-INF/main-class", "Main" } });
            if (!extrait) return;
            foreach (var x in new[] { version, biblio }) Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(d, x)));
            File.WriteAllBytes(Path.Combine(d, version), paper);
            File.WriteAllBytes(Path.Combine(d, biblio), lib);
        };
        Directory.CreateDirectory(modele);
        var shas = new List<string>();
        foreach (var nom in new[] { "1", "2" })
        {
            build(Path.Combine(tmp, "build" + nom), nom, false);
            File.Move(Path.Combine(tmp, "build" + nom, "server.jar"), Path.Combine(modele, nom));
            shas.Add(Sha(File.ReadAllBytes(Path.Combine(modele, nom))));
        }
        // PaperMC : le build 1, et le 2 sorti il y a tant d'heures (négatif : retiré).
        Action<double> sorti = heures =>
        {
            sites.Builds = "[" + string.Join(",", shas.Take(heures < 0 ? 1 : 2).Select((h, i) => "{\"id\":" + (i + 1) + ",\"channel\":\"STABLE\",\"time\":\"" + DateTime.UtcNow.AddHours(i == 0 ? -500 : -heures).ToString("s")
                + "Z\",\"downloads\":{\"server:default\":{\"url\":\"https://fill.papermc.io/jar\",\"checksums\":{\"sha256\":\"" + h + "\"}}}}")) + "]";
            Appel(T("Paper"), "Lire", "26.5");
        };
        string reserve = (string)T("Paper").GetProperty("Reserve").GetValue(null, null);
        Directory.CreateDirectory(reserve);
        File.Copy(Path.Combine(modele, "2"), Path.Combine(reserve, shas[1] + ".jar"), true);
        Func<object, string, string> champ = (l, n) => l == null ? null : (string)l.GetType().GetField(n).GetValue(l);
        Func<string, string, object> preparer = (d, a) => Appel(dr, "Preparer", d, a, java, "-Xmx4G");
        var date = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc);
        // Un serveur au build 1 avec son cache ; « prepare » : le build 2 l'attend, avec ce cache-là. Rend le build qu'il a une fois lancé.
        Func<string, string, Action<string, string>, string> lancer = (nom, prepare, avant) =>
        {
            string d = Path.Combine(tmp, nom), a = Path.Combine(tmp, nom + "-aot"), s = Path.Combine(a, "prochain", "serveur"), sa = Path.Combine(a, "prochain", "aot");
            build(d, "1", true);
            Directory.CreateDirectory(Path.Combine(d, "plugins"));
            File.WriteAllText(Path.Combine(d, "plugins", "Chunky.jar"), "");
            File.WriteAllText(Path.Combine(d, "plugins", "ViaVersion.jar"), "");
            File.WriteAllText(champ(preparer(d, a), "Cache"), "cache");
            if (prepare != null)
            {
                build(s, "2", true);
                foreach (var f in new[] { version, biblio }) File.SetLastWriteTimeUtc(Path.Combine(s, f), date);
                File.WriteAllText(champ(preparer(s, sa), "Cache"), prepare);
                File.WriteAllLines(Path.Combine(sa, "essaye.txt"), new[] { champ(preparer(s, sa), "Cle"), shas[0] });
                foreach (var f in Directory.GetFiles(a, "*.aot")) File.Delete(f);   // un seul cache sur le disque
            }
            if (avant != null) avant(d, a);
            Appel(plugins, "MettreAJour", d, Activator.CreateInstance(typeof(List<>).MakeGenericType(plugins.GetNestedType("AFaire"))), a, "-Xmx4G");
            return (shas.IndexOf(Sha(File.ReadAllBytes(Path.Combine(d, "server.jar")))) + 1) + ((champ(preparer(d, a), "Arguments") ?? "").Contains("-XX:AOTCache=") ? ", cache" : ", sans cache")
                + (Directory.Exists(Path.Combine(a, "prochain")) ? ", prochain" : "");
        };
        sorti(23);
        string r = lancer("paper-garde", null, null);
        Cas("nouveau build de Paper, pas encore préparé : celui d'ici sert encore, avec son cache", r == "1, cache", r);
        r = lancer("paper-sans", null, (d, a) => { foreach (var f in Directory.GetFiles(a, "*.aot")) File.Delete(f); });
        Cas("nouveau build et pas de cache à perdre : mis tout de suite", r == "2, sans cache", r);
        r = lancer("paper-pret", "cache", null);
        // Java refuse un cache dont les jars n'ont plus la même date.
        Cas("nouveau build préparé : mis avec son cache, à la date de ses jars", r == "2, cache"
            && File.GetLastWriteTimeUtc(Path.Combine(tmp, "paper-pret", version)) == date && File.GetLastWriteTimeUtc(Path.Combine(tmp, "paper-pret", biblio)) == date, r);
        r = lancer("paper-abime", "abîmé", null);
        Cas("nouveau build préparé, cache abîmé depuis : effacé, le build est mis sans lui", r == "2, sans cache", r);
        r = lancer("paper-recu", "cache", (d, a) => File.Copy(Path.Combine(modele, "2"), Path.Combine(d, "server.jar"), true));
        Cas("nouveau build préparé ici, mais mis par un pote : son cache sert aussi", r == "2, cache", r);
        sorti(25);
        r = lancer("paper-tard", null, null);
        Cas("nouveau build pas préparé un jour après sa sortie : mis quand même", r == "2, sans cache", r);
        sorti(-1);
        r = lancer("paper-retire", "cache", null);
        Cas("build préparé puis retiré par PaperMC : pas mis", r == "1, sans cache, prochain", r);
        sites.EnPanne.Add("fill.papermc.io");
        Appel(T("Paper"), "Lire", "26.5");
        r = lancer("paper-muet", "cache", null);
        Cas("nouveau build préparé, PaperMC muet au lancement : mis avec son cache", r == "2, cache", r);
        r = lancer("paper-muet-autre", "cache", (d, a) => File.AppendAllText(Path.Combine(d, "server.jar"), " "));
        Cas("PaperMC muet, et le serveur n'a plus le même Paper : pas mis", r == "0, sans cache, prochain", r);
        sites.EnPanne.Remove("fill.papermc.io");
    }

    static void Entonnoirs(string tmp)
    {
        var perf = T("Performances");
        string srv = Path.Combine(tmp, "mc");
        Directory.CreateDirectory(Path.Combine(srv, "config"));
        Directory.CreateDirectory(Path.Combine(srv, "plugins"));
        // Même chemin que l'appli (écrit pour Windows : sous Linux, un fichier dont le nom contient « \ »).
        string yml = Path.Combine(srv, @"config\paper-world-defaults.yml");
        File.WriteAllText(yml, "_version: 31\nhopper:\n  cooldown-when-full: true\n  disable-move-event: false\n  ignore-occluding-blocks: false\n");
        foreach (var n in new[] { "Geyser-Spigot.jar", "floodgate-spigot.jar", "ViaVersion.jar", "ViaBackwards.jar" })
            File.WriteAllText(Path.Combine(srv, "plugins", n), "");
        Appel(perf, "Regler", srv);
        Cas("seulement nos plugins : événement des entonnoirs coupé", File.ReadAllText(yml).Contains("  disable-move-event: true"));
        File.WriteAllText(Path.Combine(srv, "plugins", "CoreProtect-23.jar"), "");
        Appel(perf, "Regler", srv);
        Cas("un plugin de plus (CoreProtect) : événement remis", File.ReadAllText(yml).Contains("  disable-move-event: false"));
        string global = Path.Combine(srv, @"config\paper-global.yml");
        File.WriteAllText(global, "chunk-loading-basic:\n  player-max-chunk-generate-rate: -1.0\n  player-max-chunk-load-rate: 100.0\n  player-max-chunk-send-rate: 75.0\nproxies:\n  velocity:\n    enabled: false\n");
        Appel(perf, "Regler", srv);
        string g = File.ReadAllText(global);
        Cas("terrain : chargé et envoyé quatre fois plus vite", g.Contains("  player-max-chunk-load-rate: 400.0\n") && g.Contains("  player-max-chunk-send-rate: 300.0\n")
            && g.Contains("  player-max-chunk-generate-rate: -1.0\n") && g.Contains("    enabled: false\n"), g);
        File.WriteAllText(global, "chunk-loading-basic:\n  player-max-chunk-load-rate: 60.0\n  player-max-chunk-send-rate: 40.0\n");
        Appel(perf, "Regler", srv);
        Cas("terrain : valeurs mises à la main gardées", File.ReadAllText(global).Contains("load-rate: 60.0") && File.ReadAllText(global).Contains("send-rate: 40.0"));
        // Écriture du monde : bukkit.yml tel que Paper l'écrit (ticks-per sous la racine).
        string bukkit = Path.Combine(srv, "bukkit.yml");
        File.WriteAllText(bukkit, "settings:\n  allow-end: true\nticks-per:\n  animal-spawns: 400\n  autosave: 6000\naliases: now-in-commands.yml\n");
        Appel(perf, "Regler", srv);
        string b = File.ReadAllText(bukkit);
        Cas("monde écrit toutes les 2 min (bukkit.yml)", b.Contains("  autosave: 2400\n") && b.Contains("  animal-spawns: 400\n") && b.Contains("aliases: now-in-commands.yml"), b);
        File.WriteAllText(bukkit, "ticks-per:\n  autosave: 1200\n");
        Appel(perf, "Regler", srv);
        Cas("valeur plus courte mise à la main : gardée", File.ReadAllText(bukkit).Contains("autosave: 1200"));
        // Fermes : villageois et animaux toujours actifs (spigot.yml tel que Paper l'écrit, extrait).
        string spigot = Path.Combine(srv, "spigot.yml");
        File.WriteAllText(spigot, "world-settings:\n  default:\n    item-despawn-rate: 30000\n    entity-activation-range:\n      animals: 32\n      monsters: 32\n      villagers: 32\n      wake-up-inactive:\n        villagers-every: 600\n      tick-inactive-villagers: true\n    merge-radius:\n      item: 0.5\n");
        Appel(perf, "Regler", srv);
        string s = File.ReadAllText(spigot);
        Cas("fermes : villageois et animaux actifs, monstres inchangés", s.Contains("      animals: 0\n") && s.Contains("      villagers: 0\n")
            && s.Contains("      monsters: 32\n") && s.Contains("        villagers-every: 600\n") && s.Contains("      item: 0.5\n"), s);
        File.SetLastWriteTimeUtc(spigot, DateTime.UtcNow.AddHours(-1));
        Appel(perf, "Regler", srv);
        Cas("fermes : déjà réglé, spigot.yml pas réécrit", DateTime.UtcNow - File.GetLastWriteTimeUtc(spigot) > TimeSpan.FromMinutes(30));
        // Paper plus récent (26.4) : plus de spigot.yml, les mêmes options dans paper-world-defaults.yml.
        File.WriteAllText(yml, "_version: 33\nentities:\n  activation-range:\n    animals: 32\n    misc: 16\n    villagers: 32\n    wake-up-inactive:\n      animals-every: 1200\n  spawning:\n    item-despawn-rate: 6000\nhopper:\n  disable-move-event: false\n");
        Appel(perf, "Regler", srv);
        string w = File.ReadAllText(yml);
        Cas("fermes, Paper 26.4 : réglages dans paper-world-defaults.yml", w.Contains("    animals: 0\n") && w.Contains("    villagers: 0\n")
            && w.Contains("    misc: 16\n") && w.Contains("    item-despawn-rate: 30000\n"), w);
    }

    // Une région : 60 tronçons mêlés dans le fichier, dont un compressé autrement et un dans son .mcc.
    static byte[] Region(byte[][] bruts, int melange, int dates)
    {
        var r = new MemoryStream(); var entete = new byte[8192]; r.Write(entete, 0, 8192);
        var ordre = Enumerable.Range(0, bruts.Length).OrderBy(i => (i * 7919 + melange) % 61).ToArray();
        foreach (int i in ordre)
        {
            byte[] c = (byte[])Appel(T("Regions"), "Compresser", bruts[i]);
            if (i == 5)
                using (var m = new MemoryStream()) { m.Write(c, 0, 7); using (var z = new DeflateStream(m, CompressionLevel.NoCompression, true)) z.Write(bruts[i], 0, bruts[i].Length); m.Write(c, c.Length - 4, 4); c = m.ToArray(); Gros(c, 0, c.Length - 4); }
            if (i == 9) { c = new byte[5]; c[3] = 1; c[4] = 130; }
            int n = (c.Length + 4095) / 4096;
            Gros(entete, 4 * i, (int)(r.Length / 4096) << 8 | n); Gros(entete, 4096 + 4 * i, dates + i);
            r.Write(c, 0, c.Length); r.Write(new byte[n * 4096 - c.Length], 0, n * 4096 - c.Length);
        }
        byte[] fini = r.ToArray(); Buffer.BlockCopy(entete, 0, fini, 0, 8192); return fini;
    }
    static void Gros(byte[] b, int p, int v) { b[p] = (byte)(v >> 24); b[p + 1] = (byte)(v >> 16); b[p + 2] = (byte)(v >> 8); b[p + 3] = (byte)v; }

    static void Sauvegardes(string tmp)
    {
        var s = T("SauvegardesLocales"); var hasard = new Random(7);
        string racine = Path.Combine(tmp, "monde"), dossier = Path.Combine(tmp, "sauvegardes"), objets = Path.Combine(dossier, "objets"), cle = "world/region/r.0.0.mca";
        Directory.CreateDirectory(Path.Combine(racine, "world", "region"));
        var bruts = new byte[60][];
        for (int i = 0; i < 60; i++) { bruts[i] = new byte[9000 + 200 * i]; for (int k = 0; k < bruts[i].Length; k++) bruts[i][k] = (byte)(hasard.Next(3) == 0 ? hasard.Next(256) : k / 90); }
        var versions = new List<byte[]>();
        Action<byte[]> sauver = v =>
        {
            versions.Add(v); File.WriteAllBytes(Path.Combine(racine, cle.Replace('/', '\\')), v);
            var fichiers = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), T("Fichier")));
            ((IDictionary)fichiers)[cle] = Activator.CreateInstance(T("Fichier"));
            Appel(s, "Creer", dossier, "conflit", racine, fichiers, 0L, "essai", null);
        };
        Func<long> reduire = () => (long)Appel(s, "Reduire", dossier, CancellationToken.None);
        Func<byte[], object[]> relire = v => { var a = new object[] { dossier, Sha(v), null }; return new[] { Methode(s, "Contenu", 3).Invoke(null, a), a[2] }; };
        Func<byte[], bool> fidele = v => { try { return ((byte[])relire(v)[0]).SequenceEqual(v); } catch (TargetInvocationException) { return false; } };
        for (int v = 0; v < 3; v++)
        {
            sauver(Region(bruts, v * 13, 1000 * v));
            foreach (int i in new[] { 1, 5, 20, 40 + v }) { bruts[i] = (byte[])bruts[i].Clone(); bruts[i][300 + v] ^= 85; bruts[i] = bruts[i].Take(4000).Concat(new byte[] { 1, 2, 3 }).Concat(bruts[i].Skip(4000)).ToArray(); }
        }
        long avant = Directory.GetFiles(objets).Sum(f => new FileInfo(f).Length), gagnes = reduire(), apres = Directory.GetFiles(objets).Sum(f => new FileInfo(f).Length);
        Cas("sauvegardes : trois versions d'une région, seule la dernière reste entière", gagnes == avant - apres && apres < avant * 0.45 && Directory.GetFiles(objets, "*.gz").Length == 1
            && File.Exists(Path.Combine(objets, Sha(versions[2]) + ".gz")), avant + " -> " + apres);
        Cas("sauvegardes : les anciennes se relisent à l'octet près", versions.All(fidele));
        Cas("sauvegardes : rien à refaire à la passe suivante", reduire() == 0 && versions.All(fidele));

        string point2 = Directory.GetFiles(Path.Combine(dossier, "points")).OrderBy(f => f, StringComparer.Ordinal).ElementAt(1);
        File.Delete(point2);
        reduire();
        Cas("sauvegardes : celle du milieu disparue, la plus vieille se relit et n'en retient rien", fidele(versions[0]) && !File.Exists(Path.Combine(objets, Sha(versions[1]) + ".dif")));

        sauver(versions[0]);   // on est revenu à la plus vieille : la plus récente dépend maintenant d'elle
        reduire();
        Cas("sauvegardes : retour à une ancienne version, pas de boucle", fidele(versions[0]) && fidele(versions[2]));

        var niveau = T("Regions").GetField("niveau", BindingFlags.NonPublic | BindingFlags.Static);
        byte[] vieille = versions[0], rangee = null; object exact = null;
        niveau.SetValue(null, CompressionLevel.Fastest);
        try { var r = relire(vieille); rangee = (byte[])r[0]; exact = r[1]; }
        finally { niveau.SetValue(null, CompressionLevel.Optimal); }
        var places = (Array)Appel(T("Regions"), "Places", vieille); var autres = (Array)Appel(T("Regions"), "Places", rangee);
        // Mono compresse toujours au même niveau : rien à essayer.
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) Cas("sauvegardes : Windows compresse autrement, la région garde ses tronçons et leurs dates", false.Equals(exact) && !rangee.SequenceEqual(vieille)
            && vieille.Skip(4096).Take(4096).SequenceEqual(rangee.Skip(4096).Take(4096))
            && Enumerable.Range(0, 1024).All(i => ((byte[])Appel(T("Regions"), "Decompresser", vieille, places.GetValue(i))).SequenceEqual((byte[])Appel(T("Regions"), "Decompresser", rangee, autres.GetValue(i)))
                && Longueur(places, i) == 0 == (Longueur(autres, i) == 0)) && rangee[Debut(autres, 9) + 4] == 130);

        string point1 = Path.GetFileNameWithoutExtension(Directory.GetFiles(Path.Combine(dossier, "points")).OrderBy(f => f, StringComparer.Ordinal).First()), sortie = Path.Combine(tmp, "sortie");
        Cas("sauvegardes : sortie à la main dans un dossier neuf", 1.Equals(Appel(s, "Sortir", dossier, point1, sortie)) && File.ReadAllBytes(Path.Combine(sortie, cle.Replace('/', '\\'))).SequenceEqual(versions[0]));

        Appel(s, "RendreEntiers", dossier, versions.Select(Sha).ToArray());
        Cas("sauvegardes : rendues entières pour l'envoi", new[] { versions[0], versions[2] }.All(v => File.Exists(Path.Combine(objets, Sha(v) + ".gz"))));
        reduire();
        string dif = Directory.GetFiles(objets, "*.dif").Single(); byte[] abimee = File.ReadAllBytes(dif); abimee[abimee.Length / 2] ^= 1; File.WriteAllBytes(dif, abimee);
        Cas("sauvegardes : une différence abîmée est refusée, jamais rendue fausse", versions.Count(v => Path.GetFileName(dif).StartsWith(Sha(v)) && !fidele(v)) > 0);

        // Piège : les plus anciennes portent une date bien plus tardive, que la réponse prendrait si leur liste était lue.
        string points = Path.Combine(tmp, "date", "points"); var debut = new DateTime(2026, 11, 10, 12, 59, 0, DateTimeKind.Local);
        Action<string, DateTime> poser = (nom, date) => File.WriteAllText(Path.Combine(points, nom + ".json"), "{\"date\":" + (long)(date.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds + ",\"fichiers\":{}}");
        Directory.CreateDirectory(points);
        File.WriteAllText(Path.Combine(points, "auto-2026-11-11_20-00-00.json"), "{");
        poser("auto-2026-11-10_13-00-00", debut);
        foreach (var nom in new[] { "conflit-2026-11-10_12-58-00", "auto-2026-11-09_22-00-00", "avant-synchro-2026-10-01_08-00-00" }) poser(nom, debut.AddYears(9));
        object derniere = Appel(s, "Derniere", Path.GetDirectoryName(points));
        Cas("sauvegardes : la date de la dernière se lit dans la plus récente lisible, sans ouvrir les plus anciennes", debut.Equals(derniere),
            (derniere ?? "aucune") + " : Derniere tourne sur le fil de la fenêtre, trie les listes par leur nom et s'arrête à la première qui suffit");
    }
    static int Longueur(Array places, int i) { var p = places.GetValue(i); return (int)p.GetType().GetField("Longueur").GetValue(p); }
    static int Debut(Array places, int i) { var p = places.GetValue(i); return (int)p.GetType().GetField("Debut").GetValue(p); }

    static void Mesure()
    {
        var t = T("MesurePalworld");
        var m = Activator.CreateInstance(t, true);
        var noter = t.GetMethod("Noter");
        Func<double, double, int, int, Dictionary<string, object>> d = (f, i, j, b) => new Dictionary<string, object> {
            { "serverfps", (int)f }, { "serverframetime", (decimal)i }, { "currentplayernum", j }, { "basecampnum", b } };
        Cas("une mesure : pas encore de ligne", noter.Invoke(m, new object[] { d(60, 16.7, 2, 4) }) == null);
        noter.Invoke(m, new object[] { d(41, 24.4, 3, 4) });
        // Fin de période avancée à la main : la ligne sort à la mesure suivante.
        t.GetField("finPeriode", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(m, DateTime.Now.AddSeconds(-1));
        var ligne = (string)noter.Invoke(m, new object[] { d(58, 17.2, 3, 4) });
        Cas("ligne des 5 minutes : moyenne, plus bas, pire image, joueurs, bases",
            ligne == "Serveur Palworld, 5 dernières minutes : 53 images/s (au plus bas 41), image de 19 ms (au pire 24 ms), 3 joueurs, 4 bases.", ligne);
        var bilan = (string)t.GetMethod("Bilan").Invoke(m, null);
        Cas("bilan de l'hébergement", bilan != null && bilan.Contains("58 images/s en médiane, 41 au plus bas") && bilan.Contains("17 ms en médiane, 24 ms au pire")
            && bilan.Contains("jusqu'à 3 joueurs, 4 bases"), bilan);
        Cas("sans mesure : pas de bilan", t.GetMethod("Bilan").Invoke(Activator.CreateInstance(t, true), null) == null);
    }
}
