// Essai de l'envoi des régions par différence (Nuage.EnvoyerDifference, SynchroServeur.Preparer et
// Envoyer) sur l'exe compilé par mcs, contre le vrai Worker servi en local (worker-local.mjs, R2 en
// mémoire). Rien du vrai cloud ni du vrai monde n'est touché.
// Vérifie : une région déjà dans le cloud ne part que par ses secteurs changés ; une région refaite
// presque entière, une petite région, une version d'avant absente, un fichier refait faux (refusé
// par le Worker) ou un Worker d'avant cette route : le fichier part en entier. Dans tous les cas,
// chaque objet du cloud redonne exactement le fichier de ce PC.
// Usage (verifier.sh) : mono essai-envoi-difference.exe <Cloudex.exe> <port du Worker local> <dossier de travail>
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
using System.Web.Script.Serialization;

static class EssaiEnvoiDifference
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

    // Comme Nuage.Completer : une région part complétée de zéros à un multiple de 4 Kio.
    static byte[] Complete(string rel, byte[] o)
    {
        if (!rel.EndsWith(".mca") || o.Length < 8192 || o.Length % 4096 == 0) return o;
        var c = new byte[(o.Length + 4095) / 4096 * 4096];
        Buffer.BlockCopy(o, 0, c, 0, o.Length);
        return c;
    }

    static string url;
    static Dictionary<string, object> Local(string methode, string chemin)
    {
        var req = (HttpWebRequest)WebRequest.Create(url + chemin);
        req.Method = methode;
        if (methode == "POST") req.ContentLength = 0;
        using (var rep = req.GetResponse())
        using (var l = new StreamReader(rep.GetResponseStream()))
            return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(l.ReadToEnd());
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var asm = Assembly.LoadFrom(args[0]);
        string travail = args[2];
        url = "http://127.0.0.1:" + args[1];
        Func<string, Type> T = n => asm.GetType("SurvieGifi." + n, true);
        ServicePointManager.DefaultConnectionLimit = 16;   // comme Program.Main
        ServicePointManager.Expect100Continue = false;
        var connexion = T("Connexion");
        connexion.GetField("Url").SetValue(null, url);
        connexion.GetField("Code").SetValue(null, "ESSAI");   // remplacé par le vrai code chez le Worker local

        // Sous Linux, racine finie par « \ » : les chemins de l'appli (« world\a.mca ») restent dedans.
        bool windows = Path.DirectorySeparatorChar == '\\';
        string racine = Path.Combine(travail, "monde") + (windows ? "" : "\\");
        string etat = Path.Combine(travail, "etat");
        Directory.CreateDirectory(racine);
        Directory.CreateDirectory(etat);
        Func<string, string> chemin = rel => windows ? Path.Combine(racine, rel.Replace('/', '\\'))
            : racine.TrimEnd('\\') + "\\/" + rel.Replace('/', '\\');

        var fichier = T("Fichier");
        var typeDico = typeof(Dictionary<,>).MakeGenericType(typeof(string), fichier);
        var ici = Activator.CreateInstance(T("ServeurLocal"));
        Action<string, string> champ = (n, v) => ici.GetType().GetField(n).SetValue(ici, v);
        champ("Id", "essai"); champ("Dossier", racine); champ("Sauvegardes", Path.Combine(travail, "sauvegardes"));
        champ("Index", Path.Combine(etat, "index.json")); champ("Manifeste", Path.Combine(etat, "manifeste.json"));
        champ("EtatLocal", Path.Combine(etat, "etat.json")); champ("Envoi", Path.Combine(etat, "envoi"));
        var synchroType = T("SynchroServeur");
        var synchro = Activator.CreateInstance(synchroType, ici);
        var journal = new List<string>();
        synchroType.GetField("Journal").SetValue(synchro, (Action<string>)(t => { lock (journal) journal.Add(t); }));
        var nuage = T("Nuage");
        var appeler = nuage.GetMethod("Appeler");
        var reponse = (object)appeler.Invoke(null, new object[] { "POST", "/prendre", new Dictionary<string, object> { { "machine", "pc-essai" }, { "pseudo", "Essai" } }, null, null, 20000, null });
        var donnees = (Dictionary<string, object>)reponse.GetType().GetField("Donnees").GetValue(reponse);
        string jeton = (string)donnees["jeton"];
        Cas("verrou pris sur le Worker local", jeton != null);

        var monde = new Dictionary<string, byte[]>();
        long generation = 0;
        // Envoie le monde comme l'envoi en jeu : Preparer (fichiers à hacher), puis Publier.
        Func<string, object> envoyer = titre =>
        {
            foreach (var e in monde)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(chemin(e.Key)));
                File.WriteAllBytes(chemin(e.Key), e.Value);
            }
            var fichiers = (IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
            foreach (var e in monde)
            {
                var x = Activator.CreateInstance(fichier);
                fichier.GetField("T").SetValue(x, (long)e.Value.Length);
                fichiers[e.Key] = x;
            }
            var local = synchroType.GetField("Local").GetValue(synchro);
            var connus = local == null ? new HashSet<string>() : (HashSet<string>)local.GetType().GetMethod("Hashes").Invoke(local, null);
            var envoi = synchroType.GetMethod("Preparer").Invoke(synchro, new object[] { fichiers, connus });
            object m;
            try { m = synchroType.GetMethod("Publier").Invoke(synchro, new object[] { envoi, jeton, generation, "Essai", true }); }
            catch (TargetInvocationException ex) { Cas(titre + " : publié (" + ex.InnerException.Message + ")", false); return envoi; }
            generation = (long)m.GetType().GetField("Generation").GetValue(m);
            // Chaque fichier, relu dans le cloud, redonne exactement celui de ce PC (complété).
            bool pareil = monde.All(e =>
            {
                string h = Sha(Complete(e.Key, e.Value));
                var req = (HttpWebRequest)WebRequest.Create(url + "/objet/" + h);
                try
                {
                    using (var rep = req.GetResponse())
                    using (var gz = new GZipStream(rep.GetResponseStream(), CompressionMode.Decompress))
                    using (var mem = new MemoryStream())
                    {
                        gz.CopyTo(mem);
                        return Sha(mem.ToArray()) == h;
                    }
                }
                catch (WebException) { return false; }
            });
            Cas(titre + " : génération " + generation + ", chaque fichier du cloud est celui de ce PC", pareil);
            Cas(titre + " : rien ne traîne dans le dossier d'envoi", !Directory.Exists(Path.Combine(etat, "envoi")));
            return envoi;
        };
        Func<Dictionary<string, object>> compte = () => Local("GET", "/essai/compte");
        Func<Dictionary<string, object>, Dictionary<string, object>, string, long> ecart = (a, b, n) => Convert.ToInt64(b[n]) - Convert.ToInt64(a[n]);

        // 1. Premier envoi : rien dans le cloud, tout part en entier.
        string grande = "world/entities/r.0.0.mca", refaite = "world/poi/r.0.0.mca", petite = "world/entities/r.1.0.mca";
        monde["world/level.dat"] = Hasard(600, 1);
        monde[grande] = Hasard(300000, 2);
        monde[refaite] = Hasard(200000, 3);
        monde[petite] = Hasard(40000, 4);
        var avant = compte();
        envoyer("premier envoi");
        var apres = compte();
        Cas("premier envoi : quatre fichiers entiers, aucune différence", ecart(avant, apres, "entiers") == 4 && ecart(avant, apres, "empreintes") == 0);

        // 2. Quelques secteurs changés et un bout ajouté : seule la différence part.
        var g = (byte[])monde[grande].Clone();
        Array.Copy(Hasard(4096, 5), 0, g, 4096 * 3, 4096);
        Array.Copy(Hasard(100, 6), 0, g, 4096 * 40 + 7, 100);
        monde[grande] = g.Concat(Hasard(5000, 7)).ToArray();
        monde[refaite] = Hasard(200000, 8);
        monde[petite] = Hasard(40000, 9);
        monde["world/level.dat"] = Hasard(600, 10);
        avant = compte();
        var envoi2 = envoyer("secteurs changés");
        apres = compte();
        var bases = (IDictionary)envoi2.GetType().GetField("Bases").GetValue(envoi2);
        Cas("secteurs changés : les deux grandes régions déjà dans le cloud sont tentées par différence (" + bases.Count + ")", bases.Count == 2);
        Cas("secteurs changés : une seule refaite par différence, la région refaite entière et les petits fichiers partent entiers",
            ecart(avant, apres, "empreintes") == 2 && ecart(avant, apres, "morceaux") == 1 && ecart(avant, apres, "entiers") == 3);
        long octets = ecart(avant, apres, "octets"), entiers = 200704 + 40000 + 600;   // région refaite (complétée), petite, level.dat
        Cas("secteurs changés : la grande région envoie bien moins que son poids (" + (octets - entiers) + " octets au-delà des fichiers entiers)",
            octets - entiers < 60000);
        string ligne = journal.LastOrDefault(l => l.StartsWith("[Appli] Régions envoyées")) ?? "";
        Cas("secteurs changés : le journal le dit (" + ligne + ")", ligne.StartsWith("[Appli] Régions envoyées par différence : 1 (1 envoyée(s) en entier), "));

        // 3. Version d'avant absente du cloud : la région part entière.
        var h2 = Sha(Complete(grande, monde[grande]));
        Local("POST", "/essai/effacer?h=" + h2);
        monde[grande] = monde[grande].Take(4096 * 60).Concat(Hasard(4096, 11)).Concat(monde[grande].Skip(4096 * 61)).ToArray();
        avant = compte();
        envoyer("version d'avant absente");
        apres = compte();
        Cas("version d'avant absente : refusé par le Worker, la région part entière", ecart(avant, apres, "empreintes") == 1 && ecart(avant, apres, "morceaux") == 0 && ecart(avant, apres, "entiers") == 1);

        // 4. Fichier refait faux (un octet changé en route) : le Worker le refuse, la région part entière.
        Local("POST", "/essai/mode?m=corrompre");
        monde[grande] = monde[grande].Take(4096 * 20).Concat(Hasard(4096, 12)).Concat(monde[grande].Skip(4096 * 21)).ToArray();
        avant = compte();
        envoyer("fichier refait faux");
        apres = compte();
        Cas("fichier refait faux : refusé par le Worker, la région part entière", ecart(avant, apres, "morceaux") == 1 && ecart(avant, apres, "entiers") == 1);

        // 5. Worker d'avant cette route : la région part entière, et plus d'essai ensuite.
        Local("POST", "/essai/mode?m=ancien");
        monde[grande] = monde[grande].Take(4096 * 30).Concat(Hasard(4096, 13)).Concat(monde[grande].Skip(4096 * 31)).ToArray();
        avant = compte();
        envoyer("Worker d'avant");
        monde[grande] = monde[grande].Take(4096 * 31).Concat(Hasard(4096, 14)).Concat(monde[grande].Skip(4096 * 32)).ToArray();
        envoyer("Worker d'avant, envoi suivant");
        apres = compte();
        Cas("Worker d'avant : régions entières, une seule tentative de différence", ecart(avant, apres, "entiers") == 2 && ecart(avant, apres, "morceaux") == 0);

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
