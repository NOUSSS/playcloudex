// Essai de la récupération du monde (SynchroServeur.Recuperer), de son annulation, de la réception d'avance
// (RecevoirDAvance), de la version publiée (VersionPubliee.Poser) et d'une connexion muette ou coupée, contre un faux Worker
// (essai-reception.mjs).
// Usage (verifier.sh) : mono essai-reception.exe <Cloudex.exe> <port du faux Worker> <dossier de travail>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

class EssaiReception : EssaiCommun
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var asm = Assembly.LoadFrom(args[0]);
        string port = args[1], travail = args[2];
        Func<string, Type> T = n => asm.GetType("Cloudex." + n, true);
        System.Net.ServicePointManager.DefaultConnectionLimit = 16;   // comme Program.Main
        var connexion = T("Connexion");
        connexion.GetField("Url").SetValue(null, "http://127.0.0.1:" + port);
        connexion.GetField("Code").SetValue(null, "ESSAI");

        string objets = Path.Combine(travail, "objets");
        // Sous Linux, racine finie par « \ » : les chemins de l'appli (« world\a.mca ») restent dedans.
        bool windows = Path.DirectorySeparatorChar == '\\';
        string racine = Path.Combine(travail, "monde") + (windows ? "" : "\\");
        string etat = Path.Combine(travail, "etat");
        Directory.CreateDirectory(objets);
        Directory.CreateDirectory(racine);
        Directory.CreateDirectory(etat);

        // Monde de ce PC (ancien) et génération du cloud (nouvelle).
        var ancien = new Dictionary<string, byte[]>
        {
            { "world/level.dat", Hasard(500, 1) }, { "world/region/r.0.0.mca", Hasard(200000, 2) },
            { "world/region/r.1.0.mca", Hasard(300000, 3) }, { "world/supprime.dat", Hasard(1000, 4) },
            { "server.properties", Encoding.ASCII.GetBytes("motd=essai\n") }
        };
        var commun = Hasard(150000, 13);
        var nouveau = new Dictionary<string, byte[]>
        {
            { "world/level.dat", Hasard(500, 11) }, { "world/region/r.0.0.mca", Hasard(200000, 12) },
            { "world/region/r.1.0.mca", Hasard(300000, 14) }, { "world/region/r.2.0.mca", commun },
            { "world/region/r.3.0.mca", commun }, { "server.properties", ancien["server.properties"] }
        };
        Func<string, string> chemin = rel => windows ? Path.Combine(racine, rel.Replace('/', '\\'))
            : racine.TrimEnd('\\') + "\\/" + rel.Replace('/', '\\');
        var fichier = T("Fichier");
        var typeDico = typeof(Dictionary<,>).MakeGenericType(typeof(string), fichier);
        Func<string, long, object> f = (h, t) => { var x = Activator.CreateInstance(fichier); fichier.GetField("H").SetValue(x, h); fichier.GetField("T").SetValue(x, t); return x; };
        var locaux = (System.Collections.IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
        foreach (var e in ancien)
        {
            string c = chemin(e.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(c));
            File.WriteAllBytes(c, e.Value);
            locaux[e.Key] = f(Sha(e.Value), e.Value.Length);
        }
        foreach (var e in nouveau) File.WriteAllBytes(Path.Combine(objets, Sha(e.Value)), e.Value);
        string lent = Sha(nouveau["world/region/r.1.0.mca"]);
        File.WriteAllText(Path.Combine(objets, "lents.txt"), lent);

        var manifeste = T("Manifeste");
        Func<object> nouveauManifeste = () =>
        {
            var m = Activator.CreateInstance(manifeste);
            manifeste.GetField("Generation").SetValue(m, 7L);
            var fs = (System.Collections.IDictionary)manifeste.GetField("Fichiers").GetValue(m);
            foreach (var e in nouveau) fs[e.Key] = f(Sha(e.Value), e.Value.Length);
            return m;
        };

        var synchroType = T("SynchroServeur");
        var synchro = Activator.CreateInstance(synchroType, ServeurLocal(asm, "essai", racine, Path.Combine(travail, "sauvegardes"), etat));
        var recuperer = synchroType.GetMethod("Recuperer", new[] { typeDico, manifeste, typeof(CancellationToken) });
        string reception = Path.Combine(etat, "envoi") + "-reception";
        Func<bool> mondeAncien = () => ancien.All(e => File.Exists(chemin(e.Key)) && Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value))
            && !File.Exists(chemin("world/region/r.2.0.mca"));

        // 1. Annulation en plein téléchargement (l'objet lent est en cours).
        var annul = new CancellationTokenSource();
        // Clic sur « Annuler » dès qu'un fichier est arrivé et que le gros est en route : pas de délai fixe.
        var chrono = Stopwatch.StartNew();
        long clic = 0;
        var clique = new Thread(() =>
        {
            Func<bool> enRoute = () => Directory.Exists(reception) && File.Exists(Path.Combine(reception, lent + ".telechargement"))
                && Directory.GetFiles(reception).Any(c => !c.EndsWith(".telechargement"));
            while (chrono.ElapsedMilliseconds < 60000 && !enRoute()) Thread.Sleep(50);
            clic = chrono.ElapsedMilliseconds;
            annul.Cancel();
        });
        clique.IsBackground = true;
        clique.Start();
        Exception erreur = null;
        try { recuperer.Invoke(synchro, new object[] { locaux, nouveauManifeste(), annul.Token }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        chrono.Stop();
        Cas("annulation : la récupération s'arrête (" + (erreur == null ? "aucune erreur" : erreur.GetType().Name) + ")", erreur is OperationCanceledException);
        Cas("annulation : arrêt en moins de 2 s après le clic (" + (chrono.ElapsedMilliseconds - clic) + " ms)", clic > 0 && chrono.ElapsedMilliseconds - clic < 2000);
        Cas("annulation : le monde de ce PC n'a pas changé", mondeAncien());
        Cas("annulation : la génération de ce PC n'a pas changé", synchroType.GetField("Local").GetValue(synchro) == null && !File.Exists(Path.Combine(etat, "manifeste.json")));
        Cas("annulation : aucun fichier à moitié reçu", Directory.GetFiles(reception).All(c => !c.EndsWith(".telechargement"))
            && Directory.GetFiles(racine).All(c => !c.EndsWith(".telechargement")));
        var recus = Directory.Exists(reception) ? Directory.GetFiles(reception).Select(Path.GetFileName).ToList() : new List<string>();
        Cas("annulation : les fichiers déjà reçus sont gardés pour la relance (" + recus.Count + ")", recus.Count > 0);
        Cas("annulation : l'objet coupé n'est pas gardé", !File.Exists(Path.Combine(reception, lent)));

        // 2. Relance : tout arrive (plus de lenteur), puis tout est mis en place.
        File.WriteAllText(Path.Combine(objets, "lents.txt"), "");
        // Un objet déjà reçu est repris tel quel : effacé côté « cloud », la relance doit quand même réussir.
        foreach (var h in recus) File.Delete(Path.Combine(objets, h));
        erreur = null;
        try { recuperer.Invoke(synchro, new object[] { locaux, nouveauManifeste(), CancellationToken.None }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        Cas("relance : récupération complète" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null);
        Cas("relance : chaque fichier a le contenu du cloud", nouveau.All(e => File.Exists(chemin(e.Key)) && Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value)));
        Cas("relance : ce qui n'est plus dans le cloud est effacé", !File.Exists(chemin("world/supprime.dat")));
        Cas("relance : le dossier de réception est vidé", !Directory.Exists(reception));
        var local = synchroType.GetField("Local").GetValue(synchro);
        Cas("relance : ce PC a la génération 7", local != null && (long)manifeste.GetField("Generation").GetValue(local) == 7L);

        // 3. Réception d'avance d'une génération suivante, puis récupération sans plus rien demander au cloud.
        var suivant = new Dictionary<string, byte[]>(nouveau);
        suivant["world/region/r.0.0.mca"] = Hasard(200000, 21);
        suivant["world/region/r.4.0.mca"] = Hasard(120000, 22);
        var precedent = nouveau;
        nouveau = suivant;
        foreach (var e in nouveau) File.WriteAllBytes(Path.Combine(objets, Sha(e.Value)), e.Value);
        // Ce que ce PC a maintenant : la génération 7 mise en place à l'étape 2.
        var presents = (System.Collections.IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
        foreach (var e in precedent) presents[e.Key] = f(Sha(e.Value), e.Value.Length);
        Directory.CreateDirectory(reception);
        File.WriteAllText(Path.Combine(reception, "perime"), "reste d'une autre génération");
        byte[] region = File.ReadAllBytes(chemin("world/region/r.0.0.mca"));
        erreur = null;
        try { synchroType.GetMethod("RecevoirDAvance", new[] { typeDico, manifeste, typeof(CancellationToken) })
            .Invoke(synchro, new object[] { presents, nouveauManifeste(), CancellationToken.None }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        Cas("d'avance : reçu" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null);
        Cas("d'avance : seulement ce qui manque, restes périmés effacés", new HashSet<string>(Directory.GetFiles(reception).Select(Path.GetFileName))
            .SetEquals(new[] { Sha(suivant["world/region/r.0.0.mca"]), Sha(suivant["world/region/r.4.0.mca"]) }));
        Cas("d'avance : le monde de ce PC n'a pas changé", File.ReadAllBytes(chemin("world/region/r.0.0.mca")).SequenceEqual(region)
            && !File.Exists(chemin("world/region/r.4.0.mca")));
        foreach (var e in nouveau) File.Delete(Path.Combine(objets, Sha(e.Value)));
        // Mise en place aussitôt, sauf si ce PC a un changement à lui (il est mis de côté au démarrage). Sous
        // mono, « \ » n'est qu'une lettre : le dossier du monde ne se relit pas, seule la récupération s'essaie.
        var enPlace = synchroType.GetMethod("MettreEnPlaceDAvance");
        if (windows) File.WriteAllText(chemin("world/a-moi.dat"), "changé ici");
        if (windows) Cas("d'avance : un changement de ce PC n'est jamais écrasé", !(bool)enPlace.Invoke(synchro, new object[] { nouveauManifeste(), CancellationToken.None })
            && File.Exists(chemin("world/a-moi.dat")) && File.ReadAllBytes(chemin("world/region/r.0.0.mca")).SequenceEqual(region));
        if (windows) File.Delete(chemin("world/a-moi.dat"));
        erreur = null;
        bool mis = false;
        try
        {
            if (windows) mis = (bool)enPlace.Invoke(synchro, new object[] { nouveauManifeste(), CancellationToken.None });
            else recuperer.Invoke(synchro, new object[] { presents, nouveauManifeste(), CancellationToken.None });
        }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        if (windows) Cas("d'avance : mis en place tout de suite, une seule copie sur le disque", mis && !Directory.Exists(reception));
        Cas("d'avance : la récupération ne redemande rien au cloud" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null
            && nouveau.All(e => Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value)));

        // Retour à une sauvegarde de ce PC : l'intacte n'est pas redemandée (le cloud ne l'a plus), les abîmées viennent du cloud.
        byte[] intacte = Hasard(200000, 41), coupee = Hasard(120000, 42), autre = Hasard(150000, 43);
        var retour = new Dictionary<string, byte[]>(nouveau);
        retour["world/region/r.0.0.mca"] = intacte;
        retour["world/region/r.4.0.mca"] = coupee;
        retour["world/region/r.2.0.mca"] = autre;
        presents.Clear();
        foreach (var e in nouveau) presents[e.Key] = f(Sha(e.Value), e.Value.Length);
        nouveau = retour;
        string gardes = Path.Combine(travail, "sauvegardes", "objets");
        Directory.CreateDirectory(gardes);
        var compresser = T("Nuage").GetMethod("Compresser");
        Action<byte[], byte[]> garder = (sous, contenu) => compresser.Invoke(null, new object[] { Path.Combine(gardes, Sha(sous) + ".gz"), contenu });
        garder(intacte, intacte);
        garder(coupee, coupee);
        using (var c = new FileStream(Path.Combine(gardes, Sha(coupee) + ".gz"), FileMode.Open)) c.SetLength(c.Length / 2);
        garder(autre, Hasard(150000, 44));
        foreach (var x in new[] { coupee, autre }) File.WriteAllBytes(Path.Combine(objets, Sha(x)), x);
        erreur = null;
        try { recuperer.Invoke(synchro, new object[] { presents, nouveauManifeste(), CancellationToken.None }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        Cas("retour : pris dans les sauvegardes de ce PC, sinon dans le cloud" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null
            && nouveau.All(e => Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value)));

        // 4. Version publiée.
        var poser = T("VersionPubliee").GetMethod("Poser");
        Func<List<string>> publie = () =>
        {
            erreur = null;
            try { return (List<string>)poser.Invoke(null, new object[] { synchro, CancellationToken.None }); }
            catch (TargetInvocationException ex) { erreur = ex.InnerException; return null; }
        };
        Func<string> index = () => File.ReadAllText(Path.Combine(etat, "index.json"));
        var ignorer = synchroType.GetField("IgnorerChangements");
        var rien = publie();
        Cas("publiée : serveur ou Worker sans version publiée, rien ne change", erreur == null && rien.Count == 0 && !(bool)ignorer.GetValue(synchro));
        if (windows) Directory.CreateDirectory(chemin("plugins"));
        byte[] jar = Hasard(50000, 31), reglage = Encoding.ASCII.GetBytes("a: 1\n"), vieuxJar = Hasard(2000, 32);
        File.WriteAllBytes(chemin("plugins/PVP-1.0.jar"), vieuxJar);
        File.WriteAllBytes(chemin("plugins/Geyser.jar"), reglage);   // publié avant, mis à jour depuis par l'appli
        File.WriteAllBytes(chemin("spigot.yml"), Encoding.ASCII.GetBytes("a: 0\n"));
        File.WriteAllText(Path.Combine(objets, "publiee.json"), "{\"version\":2,\"fichiers\":{\"plugins/PVP-1.1.jar\":{\"h\":\"" + Sha(jar) + "\",\"t\":50000},\"spigot.yml\":{\"h\":\"" + Sha(reglage)
            + "\",\"t\":5}},\"retires\":[{\"chemin\":\"plugins/PVP-1.0.jar\",\"h\":\"" + Sha(vieuxJar) + "\"},{\"chemin\":\"plugins/jamais-eu.jar\",\"h\":\"" + Sha(vieuxJar)
            + "\"},{\"chemin\":\"plugins/Geyser.jar\",\"h\":\"" + Sha(vieuxJar) + "\"}]}");
        File.WriteAllBytes(Path.Combine(objets, Sha(reglage)), reglage);
        publie();
        Cas("publiée : un fichier manque dans le cloud, le serveur n'est pas touché", erreur != null && File.ReadAllText(chemin("spigot.yml")) == "a: 0\n"
            && File.Exists(chemin("plugins/PVP-1.0.jar")) && !(bool)ignorer.GetValue(synchro));
        File.WriteAllBytes(Path.Combine(objets, Sha(jar)), jar);
        var poses = publie();
        Cas("publiée : fichiers posés, l'ancien jar retiré, un jar mis à jour depuis gardé" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null && poses.Count == 3
            && Sha(File.ReadAllBytes(chemin("plugins/PVP-1.1.jar"))) == Sha(jar) && File.ReadAllText(chemin("spigot.yml")) == "a: 1\n" && !File.Exists(chemin("plugins/PVP-1.0.jar")) && File.Exists(chemin("plugins/Geyser.jar")));
        Cas("publiée : le monde n'a pas bougé", nouveau.All(e => Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value)));
        Cas("publiée : lancement abandonné ensuite, rien n'est « mis de côté »", (bool)ignorer.GetValue(synchro) && File.ReadAllText(Path.Combine(etat, "etat.json")).Contains("\"ignorerChangements\":true"));
        Cas("publiée : au lancement suivant, plus rien à faire", publie().Count == 0 && erreur == null && index().Contains(Sha(jar)));
        File.WriteAllText(Path.Combine(objets, "publiee.json"), "{\"version\":3,\"fichiers\":{},\"retires\":[{\"chemin\":\"../dehors.jar\",\"h\":\"\"}]}");
        publie();
        Cas("publiée : un chemin qui sort du dossier est refusé", erreur != null);

        // 5. Connexion muette, cloud injoignable. Attentes raccourcies ; on compte les demandes, pas le temps.
        var nuage = T("Nuage");
        Action<string, object> regler = (nom, v) =>
        {
            var champ = nuage.GetField(nom, BindingFlags.NonPublic | BindingFlags.Static);
            if (champ != null) champ.SetValue(null, v);
            else Cas("Nuage." + nom + " existe (attente que cet essai raccourcit : suivre son nouveau nom)", false);
        };
        regler("Silence", 200); regler("Patience", 5000); regler("Insister", 5000); regler("pauses", new[] { 20, 20, 20 });
        Action<bool> couperReseau = coupe => regler("SansReseau", (Func<bool>)(() => coupe));
        couperReseau(false);
        var avant = (System.Collections.IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
        foreach (var e in nouveau) avant[e.Key] = f(Sha(e.Value), e.Value.Length);
        int graine = 60;
        suivant = new Dictionary<string, byte[]>(nouveau);   // ce que ce PC a déjà : rien d'autre à demander
        // Reçoit un fichier dont les premières demandes ont ces pannes, et rend ce que le faux Worker a vu.
        Func<string, CancellationToken, string> recevoir = (pannes, jeton) =>
        {
            nouveau = new Dictionary<string, byte[]>(suivant);
            byte[] contenu = nouveau["world/region/r.5.0.mca"] = Hasard(200000, graine++);
            string objet = Path.Combine(objets, Sha(contenu));
            File.WriteAllBytes(objet, contenu);
            File.WriteAllText(objet + ".pannes", pannes);
            erreur = null;
            try { recuperer.Invoke(synchro, new object[] { avant, nouveauManifeste(), jeton }); }
            catch (TargetInvocationException ex) { erreur = ex.InnerException; }
            return File.ReadAllText(objet + ".vues").Trim();
        };
        string vues = recevoir("muette", CancellationToken.None);
        Cas("connexion muette : le fichier arrive par une autre, sans attendre que le réseau la coupe", erreur == null && vues.StartsWith("muette servie"), vues);
        vues = recevoir("tard" + string.Concat(Enumerable.Repeat(" muette", 20)), CancellationToken.None);
        Cas("connexion lente : l'appli ne la coupe pas, le fichier arrive par elle", erreur == null && vues.StartsWith("tard muette") && !vues.Contains("servie"), vues);
        // Un autre fichier arrive au compte-gouttes pendant ce temps : la ligne est lente, pas morte.
        regler("Silence", 800);
        byte[] goutte = suivant["world/region/r.6.0.mca"] = Hasard(80000, 23).Select(o => (byte)(o & 15)).ToArray();   // deux fois plus petit une fois compressé
        File.WriteAllBytes(Path.Combine(objets, Sha(goutte)), goutte);
        File.WriteAllText(Path.Combine(objets, "lents.txt"), Sha(goutte));
        vues = recevoir("tard" + string.Concat(Enumerable.Repeat(" muette", 20)), CancellationToken.None);
        Cas("ligne lente : le fichier qui se tait n'est pas demandé deux fois", erreur == null && vues == "tard", vues);
        suivant.Remove("world/region/r.6.0.mca");
        regler("Silence", 200);
        vues = recevoir(string.Join(" ", Enumerable.Repeat("coupee", 6)), new CancellationTokenSource().Token);
        Cas("cloud injoignable, attente annulable : la récupération insiste jusqu'à son retour", erreur == null && vues.EndsWith(" servie"), vues);
        couperReseau(true);
        vues = recevoir(string.Join(" ", Enumerable.Repeat("coupee", 200)), new CancellationTokenSource().Token);
        Cas("ce PC n'a plus de réseau : la récupération renonce vite", erreur != null && vues.Split(' ').Length < 50, vues.Split(' ').Length + " demandes");
        couperReseau(false);
        vues = recevoir(string.Join(" ", Enumerable.Repeat("coupee", 200)), CancellationToken.None);
        // Quatre essais, mais Windows et mono refont chacun à leur façon une demande coupée : loin des 200 suffit.
        Cas("cloud injoignable, attente que rien n'annule (arrêt, fermeture) : l'appli renonce vite", erreur != null && vues.Split(' ').Length < 50, vues.Split(' ').Length + " demandes");

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
