// Essai de la récupération du monde en deux temps (SynchroServeur.Recuperer, Nuage.cs) et de son
// annulation (« Annuler » pendant un démarrage), sur l'exe compilé par mcs, contre un faux Worker
// local (essai-reception.mjs). Rien du vrai cloud ni du vrai monde n'est touché.
// Vérifie : une annulation en plein téléchargement laisse le monde de ce PC tel quel, rien de
// « .telechargement » ne traîne, ce qui est reçu resservira ; puis une récupération complète met
// tout en place (contenu en double compris), efface ce qui n'est plus dans le cloud et vide le
// dossier de réception. Et la réception d'avance (RecevoirDAvance), quand personne n'héberge : tout
// arrive dans le dossier de réception, sans toucher au monde, et la récupération s'en sert.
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

static class EssaiReception
{
    static int ok, ko;
    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    static string Sha(byte[] o) { using (var s = SHA256.Create()) return string.Concat(s.ComputeHash(o).Select(b => b.ToString("x2"))); }

    static byte[] Hasard(int taille, int graine)
    {
        var o = new byte[taille];
        new Random(graine).NextBytes(o);
        return o;
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var asm = Assembly.LoadFrom(args[0]);
        string port = args[1], travail = args[2];
        Func<string, Type> T = n => asm.GetType("SurvieGifi." + n, true);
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

        var ici = Activator.CreateInstance(T("ServeurLocal"));
        Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
        champ("Id", "essai"); champ("Dossier", racine); champ("Sauvegardes", Path.Combine(travail, "sauvegardes"));
        champ("Index", Path.Combine(etat, "index.json")); champ("Manifeste", Path.Combine(etat, "manifeste.json"));
        champ("EtatLocal", Path.Combine(etat, "etat.json")); champ("Envoi", Path.Combine(etat, "envoi"));
        var synchroType = T("SynchroServeur");
        var synchro = Activator.CreateInstance(synchroType, ici);
        var recuperer = synchroType.GetMethod("Recuperer", new[] { typeDico, manifeste, typeof(CancellationToken) });
        string reception = Path.Combine(etat, "envoi") + "-reception";
        Func<bool> mondeAncien = () => ancien.All(e => File.Exists(chemin(e.Key)) && Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value))
            && !File.Exists(chemin("world/region/r.2.0.mca"));

        // 1. Annulation en plein téléchargement (l'objet lent est en cours).
        var annul = new CancellationTokenSource();
        // Clic sur « Annuler » au bout de 4 s : les petits fichiers sont arrivés, le gros est en route
        // (mono met plus d'une seconde à ouvrir ses premières connexions).
        annul.CancelAfter(4000);
        var chrono = Stopwatch.StartNew();
        Exception erreur = null;
        try { recuperer.Invoke(synchro, new object[] { locaux, nouveauManifeste(), annul.Token }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        chrono.Stop();
        Cas("annulation : la récupération s'arrête (" + (erreur == null ? "aucune erreur" : erreur.GetType().Name) + ")", erreur is OperationCanceledException);
        Cas("annulation : arrêt en moins de 2 s après le clic (" + (chrono.ElapsedMilliseconds - 4000) + " ms)", chrono.ElapsedMilliseconds < 6000);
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
        erreur = null;
        try { recuperer.Invoke(synchro, new object[] { presents, nouveauManifeste(), CancellationToken.None }); }
        catch (TargetInvocationException ex) { erreur = ex.InnerException; }
        Cas("d'avance : la récupération ne redemande rien au cloud" + (erreur == null ? "" : " (" + erreur.Message + ")"), erreur == null
            && nouveau.All(e => Sha(File.ReadAllBytes(chemin(e.Key))) == Sha(e.Value)));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
