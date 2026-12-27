// Essai de l'envoi des régions par différence, sur l'exe compilé par mcs et le vrai Worker servi en local
// (worker-local.mjs) : seuls les secteurs changés partent, et le fichier entier dans les cas où ça ne vaut
// pas ou que le Worker refuse. Aussi : revenir à une sauvegarde gardée par différence, et un tour d'hôte
// entier entre deux PC, et un premier envoi de 1 500 fichiers.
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

class EssaiEnvoiDifference : EssaiCommun
{
    // Comme Nuage.Completer : une région part complétée de zéros à un multiple de 4 Kio.
    static byte[] Complete(string rel, byte[] o)
    {
        if (!rel.EndsWith(".mca") || o.Length < 8192 || o.Length % 4096 == 0) return o;
        var c = new byte[(o.Length + 4095) / 4096 * 4096];
        Buffer.BlockCopy(o, 0, c, 0, o.Length);
        return c;
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var asm = Assembly.LoadFrom(args[0]);
        string travail = args[2];
        url = "http://127.0.0.1:" + args[1];
        Func<string, Type> T = n => asm.GetType("Cloudex." + n, true);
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
        var synchroType = T("SynchroServeur");
        var ici = ServeurLocal(asm, "essai", racine, Path.Combine(travail, "sauvegardes"), etat);
        var synchro = Activator.CreateInstance(synchroType, ici);
        var journal = new List<string>();
        synchroType.GetField("Journal").SetValue(synchro, (Action<string>)(t => { lock (journal) journal.Add(t); }));
        var nuage = T("Nuage");
        var appeler = nuage.GetMethod("Appeler");
        var reponse = (object)appeler.Invoke(null, new object[] { "POST", "/prendre", new Dictionary<string, object> { { "machine", "pc-essai" }, { "pseudo", "Essai" } }, null, null, 20000, null, null });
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
            envoi.GetType().GetField("EnJeu").SetValue(envoi, true);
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

        // Monde importé : le Worker répond par une erreur qui cite chaque fichier qui manque. Windows la coupe à la limite
        // de .NET (l'envoi échoue) ; mono jamais, d'où la comparaison.
        var importes = Enumerable.Range(0, 1500).Select(i => "world/data/importe-" + i + ".dat").ToList();
        for (int i = 0; i < importes.Count; i++) monde[importes[i]] = Hasard(40, 100 + i);
        avant = compte();
        envoyer("1 500 fichiers neufs");
        apres = compte();
        long limite = HttpWebRequest.DefaultMaximumErrorResponseLength * 1024L, refus = Convert.ToInt64(apres["refusMax"]);
        Cas("1 500 fichiers neufs : tous partis, et la plus longue erreur du Worker (" + refus + " octets) tient dans la limite de .NET (" + limite + ")",
            ecart(avant, apres, "entiers") == 1500 && refus <= limite);
        foreach (var rel in importes) { monde.Remove(rel); File.Delete(chemin(rel)); }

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

        // Paper réécrit chaque tronçon chargé : ses secteurs changent tous pour quelques octets de monde. Ligne lente : c'est la
        // différence des tronçons décompressés qui part, puis, à la moindre anomalie, les secteurs.
        string jouee = "world/region/r.5.0.mca";
        Func<int, byte[]> jouer = tour => Region(T("Regions"), 100 + tour).Concat(Hasard(1 << 20, 99)).ToArray();
        foreach (var sens in new[] { "Montant", "Descendant" })
        {
            var ligneLente = nuage.GetField(sens, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            ligneLente.GetType().GetField("lente", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(ligneLente, long.MaxValue);
            ligneLente.GetType().GetField("ms", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(ligneLente, 1000.0);
        }
        var tours = new[] {   // ce qui arrive, mode du faux Worker, par tronçons, par secteurs
            Tuple.Create("neuve", "", 0, 0), Tuple.Create("sa version d'avant pas gardée ici", "", 0, 1), Tuple.Create("jouée", "", 1, 0),
            Tuple.Create("tronçons abîmés en route, refusés", "corrompre-troncons", 1, 1), Tuple.Create("jouée encore", "", 1, 0),
            Tuple.Create("Worker à court de mémoire", "memoire-troncons", 1, 1), Tuple.Create("encore", "memoire-troncons", 1, 1), Tuple.Create("encore", "memoire-troncons", 1, 1),
            Tuple.Create("trois refus de suite : plus d'essai", "", 0, 1), Tuple.Create("appli relancée", "", 0, 1), Tuple.Create("Worker sans les tronçons", "sans-troncons", 0, 1), Tuple.Create("après lui : plus d'essai", "", 0, 1) };
        for (int tour = 0; tour < tours.Length; tour++)
        {
            string quoi = "région, tronçons sur ligne lente, " + tours[tour].Item1;
            if (tour == 9) nuage.GetField("refusDeSuite", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 0);
            Local("POST", "/essai/mode?m=" + tours[tour].Item2);
            monde[jouee] = jouer(tour);
            avant = compte();
            envoyer(quoi);
            apres = compte();
            Local("POST", "/essai/mode?m=");
            long secteurs = ecart(avant, apres, "morceaux"), troncons = ecart(avant, apres, "troncons"), partis = ecart(avant, apres, "octets");
            if (tour == 0) continue;
            Cas(quoi + " (" + troncons + " par tronçons, " + secteurs + " par secteurs, " + partis + " octets ; voir EnvoyerTroncons et GarderEnvoyees)",
                troncons == tours[tour].Item3 && secteurs == tours[tour].Item4 && ecart(avant, apres, "entiers") == 0 && (secteurs > 0 || partis < 5000));
        }
        nuage.GetField("tronconsAbsents", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false);

        // 3. Version d'avant absente du cloud : la région part entière.
        var h2 = Sha(Complete(grande, monde[grande]));
        Local("POST", "/essai/effacer?h=" + h2);
        monde[grande] = monde[grande].Take(4096 * 60).Concat(Hasard(4096, 11)).Concat(monde[grande].Skip(4096 * 61)).ToArray();
        avant = compte();
        envoyer("version d'avant absente");
        apres = compte();
        Cas("version d'avant absente : refusé par le Worker, la région part entière", ecart(avant, apres, "morceaux") == 1 && ecart(avant, apres, "entiers") == 1);
        Cas("version d'avant connue de ce PC : ni empreintes ni liste des fichiers en trop", ecart(avant, apres, "empreintes") == 0 && ecart(avant, apres, "listes") == 1);

        // 4. Fichier refait faux (un octet changé en route) : le Worker le refuse, la région part entière.
        Local("POST", "/essai/mode?m=corrompre");
        monde[grande] = monde[grande].Take(4096 * 20).Concat(Hasard(4096, 12)).Concat(monde[grande].Skip(4096 * 21)).ToArray();
        avant = compte();
        envoyer("fichier refait faux");
        apres = compte();
        Cas("fichier refait faux : refusé par le Worker, la région part entière", ecart(avant, apres, "morceaux") == 1 && ecart(avant, apres, "entiers") == 1);

        Local("POST", "/essai/mode?m=memoire");
        monde[grande] = monde[grande].Take(4096 * 25).Concat(Hasard(4096, 15)).Concat(monde[grande].Skip(4096 * 26)).ToArray();
        avant = compte();
        envoyer("Worker à court de mémoire");
        apres = compte();
        Cas("Worker à court de mémoire : la région part entière", ecart(avant, apres, "morceaux") == 1 && ecart(avant, apres, "entiers") == 1);

        // 5. Worker d'avant cette route : la région part entière, et plus d'essai ensuite.
        Local("POST", "/essai/mode?m=ancien");
        monde[grande] = monde[grande].Take(4096 * 30).Concat(Hasard(4096, 13)).Concat(monde[grande].Skip(4096 * 31)).ToArray();
        avant = compte();
        envoyer("Worker d'avant");
        monde[grande] = monde[grande].Take(4096 * 31).Concat(Hasard(4096, 14)).Concat(monde[grande].Skip(4096 * 32)).ToArray();
        envoyer("Worker d'avant, envoi suivant");
        apres = compte();
        Cas("Worker d'avant : régions entières, une seule tentative de différence", ecart(avant, apres, "entiers") == 2 && ecart(avant, apres, "morceaux") == 0);

        // 6. Retour à une sauvegarde de ce PC, que le cloud n'a pas : sa région y est gardée par différence.
        Local("POST", "/essai/mode?m=");
        var tout = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var locales = T("SauvegardesLocales"); var regions = T("Regions");
        string dossier = Path.Combine(travail, "retour"), objets = Path.Combine(dossier, "objets");
        var niveau = regions.GetField("niveau", tout);
        foreach (bool autrement in new[] { false, true })
        {
            if (autrement && !windows) break;   // Mono compresse toujours au même niveau
            var versions = new[] { Region(regions, autrement ? 11 : 1), Region(regions, autrement ? 12 : 2) };
            foreach (var v in versions)
            {
                File.WriteAllBytes(chemin(grande), v);
                var f = (IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
                f[grande] = Activator.CreateInstance(fichier);
                locales.GetMethod("Creer", tout).Invoke(null, new object[] { dossier, "conflit", racine, f, 0L, "Essai", null });
            }
            locales.GetMethod("Reduire", tout).Invoke(null, new object[] { dossier, System.Threading.CancellationToken.None });
            string h = Sha(versions[0]);
            bool parDifference = !File.Exists(Path.Combine(objets, h + ".gz"));
            var retour = Activator.CreateInstance(T("Envoi")); var manifeste = synchroType.GetField("Local").GetValue(synchro);
            var fichiers = (IDictionary)Activator.CreateInstance(typeDico, manifeste.GetType().GetField("Fichiers").GetValue(manifeste), StringComparer.OrdinalIgnoreCase);
            var x = Activator.CreateInstance(fichier); fichier.GetField("H").SetValue(x, h); fichier.GetField("T").SetValue(x, (long)versions[0].Length);
            fichiers[grande] = x;
            retour.GetType().GetField("Fichiers").SetValue(retour, fichiers);
            ((List<string>)retour.GetType().GetField("Objets").GetValue(retour)).Add(h);
            retour.GetType().GetField("Dossier").SetValue(retour, objets);
            var avantEnvoi = retour.GetType().GetField("AvantEnvoi");
            var entiers2 = locales.GetMethod("RendreEntiers", tout);
            // absents => SauvegardesLocales.RendreEntiers(dossier, absents), comme RevenirEtapes.
            avantEnvoi.SetValue(retour, Delegate.CreateDelegate(avantEnvoi.FieldType, dossier, entiers2));
            if (autrement) niveau.SetValue(null, CompressionLevel.Fastest);
            object m = null;
            try { m = synchroType.GetMethod("Publier").Invoke(synchro, new object[] { retour, jeton, generation, "Essai", false }); }
            catch (TargetInvocationException ex) { Console.WriteLine(ex.InnerException); }
            finally { niveau.SetValue(null, CompressionLevel.Optimal); }
            byte[] recu = null; string hm = null;
            if (m != null)
            {
                generation = (long)m.GetType().GetField("Generation").GetValue(m);
                hm = (string)fichier.GetField("H").GetValue(((IDictionary)m.GetType().GetField("Fichiers").GetValue(m))[grande]);
                using (var rep = WebRequest.Create(url + "/objet/" + hm).GetResponse())
                using (var gz = new GZipStream(rep.GetResponseStream(), CompressionMode.Decompress))
                using (var mem = new MemoryStream()) { gz.CopyTo(mem); recu = mem.ToArray(); }
            }
            Func<byte[], int, byte[]> brut = (r, i) => (byte[])regions.GetMethod("Decompresser", tout).Invoke(null, new object[] { r, ((Array)regions.GetMethod("Places", tout).Invoke(null, new object[] { r })).GetValue(i) });
            if (!autrement) Cas("retour à une sauvegarde par différence : le cloud reçoit la région exacte", parDifference && hm == h && recu.SequenceEqual(versions[0]));
            else Cas("retour, Windows compresse autrement : même monde, sous une autre empreinte", parDifference && recu != null && hm != h && Sha(recu) == hm
                && Enumerable.Range(0, 20).All(i => brut(recu, i).Length > 0 && brut(recu, i).SequenceEqual(brut(versions[0], i))));
        }

        // 7. Tour d'hôte : ce PC rend la place, un autre reçoit le monde, y joue, le rend, et ce PC le retrouve.
        // Le vrai code des deux côtés, contre le vrai Worker : ce qu'un pote reçoit est ce que l'autre a envoyé.
        Func<string, string, object[], Dictionary<string, object>> demander = (methode, route, corps) =>
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i < corps.Length; i += 2) d[(string)corps[i]] = corps[i + 1];
            var rep = appeler.Invoke(null, new object[] { methode, route, methode == "GET" ? null : d, null, null, 20000, null, null });
            return (Dictionary<string, object>)rep.GetType().GetField("Donnees").GetValue(rep) ?? new Dictionary<string, object>();
        };
        Func<string, string> prendre = pc =>
        {
            object j;
            return demander("POST", "/prendre", new object[] { "machine", pc, "pseudo", pc }).TryGetValue("jeton", out j) ? (string)j : null;
        };
        var recuperer = synchroType.GetMethod("Recuperer", new[] { typeDico, T("Manifeste"), typeof(System.Threading.CancellationToken) });
        var arret = System.Threading.CancellationToken.None;
        // Reçoit la dernière génération sur un PC qui a ces fichiers-là, puis dit si son dossier est ce monde.
        Func<object, string, Dictionary<string, byte[]>, Dictionary<string, byte[]>, bool> recevoir = (s, dossierPc, avantLui, attendu) =>
        {
            var fs = (IDictionary)Activator.CreateInstance(typeDico, StringComparer.OrdinalIgnoreCase);
            foreach (var e in avantLui)
            {
                var x = Activator.CreateInstance(fichier);
                fichier.GetField("H").SetValue(x, Sha(e.Value)); fichier.GetField("T").SetValue(x, (long)e.Value.Length);
                fs[e.Key] = x;
            }
            long derniere = Convert.ToInt64(demander("GET", "/etat", new object[0])["generation"]);
            recuperer.Invoke(s, new object[] { fs, synchroType.GetMethod("Telecharger").Invoke(s, new object[] { derniere }), arret });
            Func<string, string> ou = rel => windows ? Path.Combine(dossierPc, rel.Replace('/', '\\')) : dossierPc.TrimEnd('\\') + "\\/" + rel.Replace('/', '\\');
            return attendu.All(e => File.Exists(ou(e.Key)) && Complete(e.Key, File.ReadAllBytes(ou(e.Key))).SequenceEqual(Complete(e.Key, e.Value)))
                && avantLui.Keys.All(k => attendu.ContainsKey(k) || !File.Exists(ou(k)));
        };
        envoyer("tour d'hôte, dernier envoi");
        Cas("tour d'hôte : un autre PC ne peut pas héberger en même temps", prendre("pc-pote") == null);
        demander("POST", "/liberer", new object[] { "jeton", jeton });
        string jetonPote = prendre("pc-pote");
        Cas("tour d'hôte : la place rendue, l'autre PC la prend", jetonPote != null);

        string racineIci = racine; var synchroIci = synchro; string jetonIci = jeton;
        var mondeIci = monde.ToDictionary(e => e.Key, e => Complete(e.Key, e.Value));
        string racinePote = Path.Combine(travail, "monde-pote") + (windows ? "" : "\\"), etatPote = Path.Combine(travail, "etat-pote");
        Directory.CreateDirectory(racinePote); Directory.CreateDirectory(etatPote);
        ici = ServeurLocal(asm, "essai", racinePote, Path.Combine(travail, "sauvegardes-pote"), etatPote);
        synchro = Activator.CreateInstance(synchroType, ici);
        Cas("tour d'hôte : l'autre PC reçoit le monde exact", recevoir(synchro, racinePote, new Dictionary<string, byte[]>(), monde));

        // Il joue : une région change, une autre apparaît, un fichier s'en va. Les mêmes envois, depuis son dossier.
        racine = racinePote; etat = etatPote; jeton = jetonPote;
        monde[grande] = Complete(grande, monde[grande]).Take(4096 * 12).Concat(Hasard(4096, 21)).Concat(Complete(grande, monde[grande]).Skip(4096 * 13)).ToArray();
        monde["world/region/r.7.0.mca"] = Hasard(90000, 22);
        monde[jouee] = jouer(6);
        monde["world/level.dat"] = Hasard(600, 23);
        monde.Remove(petite);
        File.Delete(chemin(petite));
        envoyer("tour d'hôte, l'autre PC a joué");
        demander("POST", "/liberer", new object[] { "jeton", jetonPote });

        // Une vieille place ne publie plus, et ce PC retrouve la partie de l'autre.
        long finale = generation;
        var vieux = Activator.CreateInstance(T("Envoi"));
        vieux.GetType().GetField("Fichiers").SetValue(vieux, synchroType.GetField("Local").GetValue(synchroIci).GetType().GetField("Fichiers").GetValue(synchroType.GetField("Local").GetValue(synchroIci)));
        bool refuse = false;
        try { synchroType.GetMethod("Publier").Invoke(synchroIci, new object[] { vieux, jetonIci, finale - 1, "Essai", false }); }
        catch (TargetInvocationException ex) { refuse = ex.InnerException.GetType().Name == "VerrouPerduException"; }
        Cas("tour d'hôte : l'ancien hôte ne peut plus écraser la partie de l'autre",
            refuse && Convert.ToInt64(demander("GET", "/etat", new object[0])["generation"]) == finale);
        avant = compte();
        Cas("tour d'hôte : ce PC retrouve le monde joué chez l'autre, fichier disparu compris", recevoir(synchroIci, racineIci, mondeIci, monde));
        apres = compte();
        Cas("tour d'hôte : la région jouée arrive par la différence de ses tronçons (" + ecart(avant, apres, "octetsRendus") + " octets reçus, sans elle 1,1 Mo de plus)",
            ecart(avant, apres, "tronconsRendus") == 1 && ecart(avant, apres, "octetsRendus") < 600000);

        // Personne n'héberge : un fichier changé, un ajouté et un retiré dans le cloud seul (réglages, mods, transfert d'un joueur).
        string jetonHors = prendre("pc-essai"), prepare = Path.Combine(travail, "prepare");
        var avantHors = monde.ToDictionary(e => e.Key, e => Complete(e.Key, e.Value));
        File.WriteAllBytes(prepare, Hasard(700, 31));
        File.WriteAllBytes(prepare + "-region", jouer(7));
        var hors = synchroType.GetMethod("PublierRemplacements").Invoke(synchroIci, new object[] { synchroType.GetMethod("Telecharger").Invoke(synchroIci, new object[] { finale }),
            new Dictionary<string, string> { { "world/level.dat", prepare }, { "world/players/data/a.dat", prepare }, { "world/region/r.7.0.mca", null }, { jouee, prepare + "-region" } }, jetonHors, "Essai" });
        monde["world/level.dat"] = monde["world/players/data/a.dat"] = Hasard(700, 31);
        monde.Remove("world/region/r.7.0.mca");
        monde[jouee] = jouer(7);
        demander("POST", "/liberer", new object[] { "jeton", jetonHors });
        Cas("hors marche : le dossier de ce PC n'a pas bougé", File.Exists(racineIci.TrimEnd('\\') + (windows ? "\\world\\region\\r.7.0.mca" : "\\/world\\region\\r.7.0.mca")));
        Local("POST", "/essai/mode?m=corrompre-troncons");
        avant = compte();
        Cas("hors marche : l'autre PC reçoit le fichier changé et l'ajouté, le retiré disparaît", (long)hors.GetType().GetField("Generation").GetValue(hors) == finale + 1
            && recevoir(synchro, racinePote, avantHors, monde));
        Cas("hors marche : une différence de tronçons abîmée en route ne sert pas, la région arrive entière", ecart(avant, compte(), "tronconsRendus") == 1);

        Local("POST", "/essai/mode?m=page-troncons");
        var refusees = nuage.GetProperty("TronconsRefuses");
        int refusAvant = (int)refusees.GetValue(null, null);
        Cas("hors marche : une page à la place de la différence, la région arrive entière, le refus est compté et noté au journal (voir RecupererTroncons)",
            recevoir(synchroIci, racineIci, avantHors, monde) && (int)refusees.GetValue(null, null) == refusAvant + 1 && journal.Any(t => t.Contains("tronçons refusée 1 fois")));

        Local("POST", "/essai/mode?m=");

        // 8. Ligne pas encore connue : une région de moins de 1 Mo compressée ne suffit pas à la juger. Celles d'après ne l'attendent
        // pas sans fin, ni après une réception annulée puis reprise dans la même appli.
        var prive = BindingFlags.NonPublic | BindingFlags.Static;
        var descente = nuage.GetField("Descendant", prive).GetValue(null);
        Action relancer = () =>   // l'appli relancée : la ligne n'est plus connue
        {
            foreach (var c in new[] { Tuple.Create("lente", (object)5000000L), Tuple.Create("octets", (object)0L), Tuple.Create("ms", (object)0.0) })
                descente.GetType().GetField(c.Item1, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(descente, c.Item2);
            nuage.GetField("ligneEssayee", prive).SetValue(null, 0);
        };
        Func<bool> inconnue = () => descente.GetType().GetProperty("Lente").GetValue(descente, null) == null;
        int graine = 1000;
        Func<int, Dictionary<string, byte[]>> changer = combien =>   // dans le cloud seul ; rend le monde d'avant
        {
            var avantLui = monde.ToDictionary(e => e.Key, e => Complete(e.Key, e.Value));
            var neuves = new Dictionary<string, string>();
            for (int i = 0; i < combien; i++)
            {
                string rel = "world/region/r." + (20 + i) + ".0.mca";
                monde[rel] = Hasard(700 << 10, graine++).Concat(new byte[452 << 10]).ToArray();
                File.WriteAllBytes(neuves[rel] = prepare + "-" + i, monde[rel]);
            }
            string j = prendre("pc-essai");
            long derniere = Convert.ToInt64(demander("GET", "/etat", new object[0])["generation"]);
            synchroType.GetMethod("PublierRemplacements").Invoke(synchroIci, new object[] { synchroType.GetMethod("Telecharger").Invoke(synchroIci, new object[] { derniere }), neuves, j, "Essai" });
            demander("POST", "/liberer", new object[] { "jeton", j });
            return avantLui;
        };
        Func<Dictionary<string, byte[]>, int, string> recevoirEn = (avantLui, delai) =>
        {
            using (var fin = new System.Threading.CancellationTokenSource(delai))
                try { arret = fin.Token; return recevoir(synchro, racinePote, avantLui, monde) ? "exact" : "faux"; }
                catch (TargetInvocationException ex) { return ex.InnerException is OperationCanceledException ? "annulé" : ex.InnerException.Message; }
        };
        string recue = recevoirEn(changer(5), 60000);
        relancer();
        string premiere = recevoirEn(changer(1), 20000);
        Cas("ligne inconnue : une première région de moins de 1 Mo ne la fait pas connaître (" + recue + ", " + premiere + ")", recue == "exact" && premiere == "exact" && inconnue());
        recue = recevoirEn(changer(5), 20000);
        Cas("ligne inconnue : les régions suivantes arrivent, sans attente sans fin (" + recue + " ; voir RecupererRegion)", recue == "exact");
        relancer();
        var avantArret = changer(5);
        Local("POST", "/essai/mode?m=objets-lents");
        string annulee = recevoirEn(avantArret, 400);
        Local("POST", "/essai/mode?m=");
        bool encore = inconnue();
        recue = recevoirEn(avantArret, 20000);
        Cas("ligne inconnue : réception annulée (" + annulee + ") puis reprise dans la même appli (" + recue + ")", annulee == "annulé" && encore && recue == "exact");

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
