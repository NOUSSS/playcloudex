// Essai des optimisations d'office (14/12/2026), sur l'exe compilé par mcs, sans fenêtre ni réseau :
// - régions .mca : la copie partagée est complétée à 4 Ko comme Paper le fait à l'arrêt, et garde
//   la même empreinte avant et après que Paper l'a complétée lui-même (Nuage, Arbre) ;
// - démarrage rapide de Paper : enregistrement, puis cache, puis lancement habituel après deux
//   échecs ou si paperclip n'a pas encore extrait sa version (DemarrageRapide) ;
// - entonnoirs : « disable-move-event » seulement avec nos plugins (Performances.Regler) ;
// - mesure du serveur Palworld : lignes du journal et bilan (MesurePalworld) ;
// - pré-génération du monde : version de Paper, réglages de Chunky, état de sa tâche, liste des
//   chunks d'avant (PreGeneration).
// Usage : mcs -codepage:utf8 -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Web.Extensions.dll -out:/tmp/build/essai-optimisation.exe essai-optimisation.cs
//         mono /tmp/build/essai-optimisation.exe <Cloudex.exe>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

static class EssaiOptimisation
{
    static int ok, ko;
    static Assembly appli;

    static void Cas(string nom, bool bon, object detail = null)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom + (bon || detail == null ? "" : " : " + detail));
        if (bon) ok++; else ko++;
    }

    static Type T(string nom) { return appli.GetType("SurvieGifi." + nom, true); }
    static object Appel(Type t, string nom, params object[] args)
    {
        return t.GetMethod(nom, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
    }
    static string Sha(byte[] o) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(o)).Replace("-", "").ToLowerInvariant(); }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        appli = Assembly.LoadFrom(args[0]);
        string tmp = Path.Combine(Path.GetTempPath(), "essai-optim-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(tmp);
        try
        {
            Regions(tmp);
            Demarrage(tmp);
            Entonnoirs(tmp);
            Mesure();
            PreGen(tmp);
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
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
        Cas("première fois : enregistrement, sans paperclip", a1 != null && a1.Contains("-XX:AOTMode=record") && a1.Contains("-Xlog:aot*=off")
            && a1.EndsWith(" org.bukkit.craftbukkit.Main") && a1.Contains("-cp versions" + Path.DirectorySeparatorChar + "26.2"), a1);
        string conf = champ(l1, "Configuration"), cache = champ(l1, "Cache");
        File.WriteAllText(conf, "x");
        var l2 = preparer();
        Cas("enregistrement fait, cache pas encore fabriqué : lancement direct, cache à fabriquer après",
            champ(l2, "Arguments") != null && !champ(l2, "Arguments").Contains("AOT") && champ(l2, "Cache") == cache);
        var note = (string)Appel(dr, "Fabriquer", srv, java, "-Xmx4G", l2);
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
        Cas("marque : carré de 3000 blocs autour de 0, 0, pas finie", m != null && Convert.ToInt32(m["rayon"]) == 3000 && !(bool)m["finie"]
            && ((object[])m["centre"]).Select(Convert.ToInt32).SequenceEqual(new[] { 0, 0 }));
        string premiere = File.ReadAllText(marque);
        File.WriteAllBytes(Path.Combine(regions, "r.5.5.mca"), tete);
        Appel(pg, "Photographier", srv);
        Cas("liste des chunks d'avant jamais refaite", File.ReadAllText(marque) == premiere);

        string tache = Path.Combine(srv, "plugins", "Chunky", "tasks", "minecraft", "overworld.properties");
        Directory.CreateDirectory(Path.GetDirectoryName(tache));
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=false\ncenter-x=0.0\ncenter-z=0.0\nradius=3000.0\nshape=square\n");
        Cas("tâche de Chunky en cours : à reprendre", (string)Appel(pg, "Etat", srv) == "en-pause");
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=false\nradius=600.0\n");
        Cas("tâche d'un autre rayon : la nôtre à lancer", (string)Appel(pg, "Etat", srv) == "a-lancer");
        File.WriteAllText(tache, "world=minecraft:overworld\ncancelled=true\nradius=3000.0\n");
        Cas("tâche finie sans que l'appli l'ait vu : finie", (string)Appel(pg, "Etat", srv) == "finie");
        File.WriteAllText(tache, "cancelled=false\nradius=3000.0\n");
        Appel(pg, "NoterFin", srv);
        Cas("fin notée : finie pour tous les PC", (string)Appel(pg, "Etat", srv) == "finie" && File.ReadAllText(marque).Contains("\"fin\""));
        var reprise = (string[])Appel(pg, "Commandes", "en-pause");
        var debut = (string[])Appel(pg, "Commandes", "a-lancer");
        Cas("commandes : reprise, ou carré de 3000 autour de 0, 0", reprise.SequenceEqual(new[] { "chunky continue" })
            && debut.Contains("chunky center 0 0") && debut.Contains("chunky radius 3000") && debut.Contains("chunky pattern region")
            && debut.Last() == "chunky start", string.Join(" | ", debut));

        // Chunky compte parmi nos plugins : l'événement des entonnoirs reste coupé.
        string yml = Path.Combine(srv, @"config\paper-world-defaults.yml");
        File.WriteAllText(yml, "_version: 31\nhopper:\n  cooldown-when-full: true\n  disable-move-event: false\n");
        File.WriteAllText(Path.Combine(srv, "plugins", "Geyser-Spigot.jar"), "");
        Appel(T("Performances"), "Regler", srv);
        Cas("Chunky avec nos plugins : entonnoirs toujours allégés", File.ReadAllText(yml).Contains("  disable-move-event: true"));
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
        Cas("Java : en-têtes d'objets compacts", ((string)perf.GetField("ArgumentsJava").GetValue(null)).Contains("-XX:+UseCompactObjectHeaders"));
    }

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
