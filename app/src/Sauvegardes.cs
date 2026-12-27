// Sauvegardes du monde sur ce PC, sans doublons : chaque fichier est gardé une fois, rangé par son contenu
// (objets\<sha256>.gz), et une sauvegarde n'est que la liste de ses fichiers (points\<sorte>-<date>.json).
//
// Quand l'appli ne fait rien (Allegement.cs), une région qui a une version plus récente n'est gardée que
// comme sa différence avec elle (Regions.cs, objets\<sha256>.dif). La plus récente reste entière : une
// sauvegarde qui se fait ou se relit n'attend jamais ce calcul.
//
// Les zips que l'appli faisait avant (auto-, conflit-, avant-synchro-) sont convertis puis effacés. Les
// autres (original-cloudnord-…, ceux posés à la main) ne sont jamais touchés.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Cloudex
{
    class PointSauvegarde
    {
        public string Nom;          // « auto-2026-12-11_21-14-03 » : la sorte, puis l'heure
        public string Sorte;        // auto (fin de partie), conflit, avant-synchro
        public long Date;           // ms depuis 1970
        public long Generation;     // génération du cloud qui a le même monde, 0 si aucune connue
        public string Par;          // pseudo de ce PC quand la sauvegarde a été faite
        public Dictionary<string, Fichier> Fichiers = new Dictionary<string, Fichier>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "sorte", Sorte }, { "date", Date }, { "generation", Generation }, { "par", Par },
                { "fichiers", Manifeste.FichiersJson(Fichiers) }
            };
        }

        public static PointSauvegarde Depuis(string nom, Dictionary<string, object> d)
        {
            var m = Manifeste.Depuis(d);   // même forme de « fichiers » que les manifestes du cloud
            return new PointSauvegarde
            {
                Nom = nom, Sorte = Json.Texte(d, "sorte"), Date = Json.Nombre(d, "date"),
                Generation = Json.Nombre(d, "generation"), Par = Json.Texte(d, "par"), Fichiers = m.Fichiers
            };
        }
    }

    static class SauvegardesLocales
    {
        public const int GarderAuto = 10, GarderAutres = 5;
        public static readonly string[] Sortes = { "auto", "conflit", "avant-synchro" };
        const string FormatDate = "yyyy-MM-dd_HH-mm-ss";

        // Un verrou par dossier : la sauvegarde de fin de partie et la conversion des anciens zips
        // (au lancement de l'appli) ne s'y croisent jamais.
        static readonly Dictionary<string, object> verrous = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        static object Verrou(string dossier)
        {
            string cle = Path.GetFullPath(dossier);
            lock (verrous)
            {
                object v;
                if (!verrous.TryGetValue(cle, out v)) verrous[cle] = v = new object();
                return v;
            }
        }

        public static string Points(string dossier) { return Path.Combine(dossier, "points"); }
        public static string Objets(string dossier) { return Path.Combine(dossier, "objets"); }
        public static string CheminObjet(string dossier, string h) { return Path.Combine(Objets(dossier), h + ".gz"); }
        static string CheminDifference(string dossier, string h) { return Path.Combine(Objets(dossier), h + ".dif"); }
        public static bool Range(string dossier, string h) { return File.Exists(CheminObjet(dossier, h)) || File.Exists(CheminDifference(dossier, h)); }

        static string SorteDe(string nom)
        {
            return Sortes.FirstOrDefault(s => nom.StartsWith(s + "-", StringComparison.OrdinalIgnoreCase)
                && nom.Length == s.Length + 1 + FormatDate.Length);
        }

        static bool DateDuNom(string nom, out DateTime date)
        {
            string sorte = SorteDe(nom);
            date = DateTime.MaxValue;
            return sorte != null && DateTime.TryParseExact(nom.Substring(sorte.Length + 1), FormatDate,
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out date);
        }

        static long Epoque(DateTime local)
        {
            return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        // Range un contenu s'il n'y est pas déjà : écrit à côté puis renommé, jamais à moitié.
        static void Ranger(string dossier, string h, byte[] contenu)
        {
            if (Range(dossier, h)) return;
            RangerEntier(dossier, h, contenu);
        }

        static void RangerEntier(string dossier, string h, byte[] contenu)
        {
            string chemin = CheminObjet(dossier, h);
            string temporaire = chemin + ".partiel";
            Nuage.Compresser(temporaire, contenu);
            if (File.Exists(chemin)) File.Delete(temporaire);
            else File.Move(temporaire, chemin);
        }

        static void Ecrire(string dossier, PointSauvegarde p)
        {
            Directory.CreateDirectory(Points(dossier));
            Json.Ecrire(Path.Combine(Points(dossier), p.Nom + ".json"), p.VersJson());
        }

        // Chemins en « / », relatifs à « racine ». Seuls les contenus absents sont lus et rangés.
        // « generation » : celle du cloud qui a le même monde, ou 0.
        public static PointSauvegarde Creer(string dossier, string sorte, string racine, Dictionary<string, Fichier> fichiers,
            long generation, string par, Action<string> journal)
        {
            lock (Verrou(dossier))
            {
                ConvertirZips(dossier, journal);
                Directory.CreateDirectory(Objets(dossier));
                var p = new PointSauvegarde { Sorte = sorte, Date = Epoque(DateTime.Now), Generation = generation, Par = par };
                var pris = new HashSet<string>();
                Nuage.EnParallele(fichiers.ToList(), Nuage.Preparations, e =>
                {
                    if (e.Value.H != null && Range(dossier, e.Value.H)) { lock (p) p.Fichiers[e.Key] = e.Value; return; }
                    byte[] contenu;
                    try { contenu = Nuage.LireFichier(Path.Combine(racine, e.Key.Replace('/', '\\'))); }
                    catch (FileNotFoundException) { return; }
                    catch (DirectoryNotFoundException) { return; }
                    // Régions complétées comme dans le cloud (Nuage.ACompleter) : pas de doublon pour quelques zéros.
                    contenu = Nuage.Completer(e.Key, contenu);
                    string h = Nuage.Sha(contenu);
                    bool aRanger;
                    lock (p)
                    {
                        p.Fichiers[e.Key] = new Fichier { H = h, T = contenu.Length };
                        aRanger = pris.Add(h);   // un même contenu sous deux chemins : rangé une fois
                    }
                    if (aRanger) Ranger(dossier, h, contenu);
                });
                string nom = sorte + "-" + DateTime.Now.ToString(FormatDate, CultureInfo.InvariantCulture);
                while (File.Exists(Path.Combine(Points(dossier), nom + ".json"))) { System.Threading.Thread.Sleep(1000); nom = sorte + "-" + DateTime.Now.ToString(FormatDate, CultureInfo.InvariantCulture); }
                p.Nom = nom;
                Ecrire(dossier, p);
                Trier(dossier);
                return p;
            }
        }

        // Un zip n'est effacé qu'une fois sa sauvegarde écrite et tous ses contenus rangés ; illisible, il
        // reste tel quel.
        public static void ConvertirZips(string dossier, Action<string> journal)
        {
            if (!Directory.Exists(dossier)) return;
            lock (Verrou(dossier))
            {
                int convertis = 0;
                foreach (var zip in Directory.GetFiles(dossier, "*.zip").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string nom = Path.GetFileNameWithoutExtension(zip);
                    DateTime date;
                    if (!DateDuNom(nom, out date)) continue;
                    try
                    {
                        Directory.CreateDirectory(Objets(dossier));
                        var p = new PointSauvegarde { Nom = nom, Sorte = SorteDe(nom), Date = Epoque(date) };
                        using (var archive = ZipFile.OpenRead(zip))
                            foreach (var entree in archive.Entries)
                            {
                                if (entree.FullName.EndsWith("/") || entree.FullName.EndsWith("\\")) continue;
                                byte[] contenu;
                                using (var flux = entree.Open())
                                    contenu = Flux.Lire(flux, long.MaxValue);
                                string h = Nuage.Sha(contenu);
                                Ranger(dossier, h, contenu);
                                p.Fichiers[entree.FullName.Replace('\\', '/')] = new Fichier { H = h, T = contenu.Length };
                            }
                        if (p.Fichiers.Count == 0 || p.Fichiers.Values.Any(f => !Range(dossier, f.H)))
                            throw new Exception("contenu incomplet");
                        Ecrire(dossier, p);
                        File.Delete(zip);
                        convertis++;
                    }
                    catch (Exception ex)
                    {
                        if (journal != null) journal("[Appli] Ancienne sauvegarde " + Path.GetFileName(zip) + " gardée en zip (" + ex.Message + ").");
                    }
                }
                if (convertis > 0)
                {
                    Trier(dossier);
                    if (journal != null) journal("[Appli] " + convertis + " ancienne" + (convertis > 1 ? "s sauvegardes converties" : " sauvegarde convertie")
                        + " sans doublons (" + Path.GetFileName(dossier) + ").");
                }
            }
        }

        // Les sauvegardes de ce PC, la plus récente d'abord (celles qu'on ne sait pas lire sont ignorées).
        public static List<PointSauvegarde> Lister(string dossier)
        {
            var liste = new List<PointSauvegarde>();
            if (!Directory.Exists(Points(dossier))) return liste;
            foreach (var f in Directory.GetFiles(Points(dossier), "*.json"))
            {
                try { liste.Add(PointSauvegarde.Depuis(Path.GetFileNameWithoutExtension(f), Json.Lire(f))); }
                catch { }
            }
            return liste.OrderByDescending(p => p.Date).ToList();
        }

        public static PointSauvegarde Lire(string dossier, string nom)
        {
            if (string.IsNullOrEmpty(nom) || SorteDe(nom) == null) return null;
            string f = Path.Combine(Points(dossier), nom + ".json");
            return File.Exists(f) ? PointSauvegarde.Depuis(nom, Json.Lire(f)) : null;
        }

        // Un petit fichier d'une sauvegarde de ce PC (null : elle ne l'a pas).
        public static byte[] LireUn(string dossier, PointSauvegarde p, string relatif)
        {
            Fichier f;
            if (!p.Fichiers.TryGetValue(relatif, out f)) return null;
            bool exact;
            lock (Verrou(dossier)) return Contenu(dossier, f.H, out exact);
        }

        // Le contenu de cette empreinte exactement, gardé entier ou par différence ; null s'il n'est pas là ou abîmé.
        public static byte[] LireExact(string dossier, string h)
        {
            if (!Range(dossier, h)) return null;
            try
            {
                bool exact;
                byte[] contenu;
                lock (Verrou(dossier)) contenu = Contenu(dossier, h, out exact);
                return exact ? contenu : null;
            }
            catch (IOException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // Au-delà, refaire une région demande plus de calcul que la télécharger sur une bonne ligne.
        const int DifferencesReprises = 2;

        // Pose dans « destination » le contenu de cette empreinte, s'il est ici intact ; faux sinon, sans rien y laisser.
        // Sans verrou : une sauvegarde en cours ne fait pas attendre un lancement, et ce qu'elle efface ou change
        // entre-temps donne une erreur ou un autre sha256.
        public static bool Poser(string dossier, string h, string destination, System.Threading.CancellationToken annulation)
        {
            if (!Range(dossier, h)) return false;
            string temporaire = destination + ".partiel";
            try
            {
                int differences = Chaine(dossier, h).Count - 1;
                if (differences > DifferencesReprises) return false;
                if (differences == 0)
                    using (var gz = File.OpenRead(CheminObjet(dossier, h))) Nuage.Deballer(gz, h, temporaire, annulation, long.MaxValue);
                else
                {
                    bool exact;
                    byte[] contenu = Contenu(dossier, h, out exact);
                    if (!exact) return false;
                    File.WriteAllBytes(temporaire, contenu);
                }
                File.Move(temporaire, destination);
                return true;
            }
            catch (Exception)
            {
                try { File.Delete(temporaire); }
                catch { }
                return false;
            }
        }

        // Garde les 10 dernières sauvegardes de fin de partie (5 des autres sortes), puis efface les
        // contenus que plus aucune sauvegarde ne cite. Si une sauvegarde ne se lit pas, aucun
        // contenu n'est effacé : on ne sait pas lesquels elle cite.
        static void Trier(string dossier)
        {
            if (!Directory.Exists(Points(dossier))) return;
            var noms = Directory.GetFiles(Points(dossier), "*.json").Select(Path.GetFileNameWithoutExtension).ToList();
            foreach (var sorte in Sortes)
                foreach (var ancien in noms.Where(n => SorteDe(n) == sorte).OrderByDescending(n => n, StringComparer.Ordinal)
                             .Skip(sorte == "auto" ? GarderAuto : GarderAutres).ToList())
                {
                    try { File.Delete(Path.Combine(Points(dossier), ancien + ".json")); }
                    catch { }
                }
            var cites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(Points(dossier), "*.json"))
            {
                try { foreach (var x in PointSauvegarde.Depuis("", Json.Lire(f)).Fichiers.Values) cites.Add(x.H); }
                catch { return; }
            }
            if (!Directory.Exists(Objets(dossier))) return;
            // Et ceux dont une différence citée a besoin.
            try { foreach (var c in cites.ToList()) cites.UnionWith(Chaine(dossier, c)); }
            catch { return; }
            foreach (var f in Directory.GetFiles(Objets(dossier)))
            {
                string extension = Path.GetExtension(f).ToLowerInvariant(), h = Path.GetFileNameWithoutExtension(f);
                // Une différence dont le contenu est aussi là en entier (rendu pour un envoi) ne sert plus.
                if (cites.Contains(h) && (extension == ".gz" || (extension == ".dif" && !File.Exists(CheminObjet(dossier, h))))) continue;
                try { File.Delete(f); }
                catch { }
            }
        }

        // ---------------------------------------------------------------- régions par différence

        const int TailleHash = 64;   // en hexadécimal

        // Le contenu demandé, celui d'après lequel il est écrit, et ainsi de suite jusqu'à un contenu entier
        // (ou absent : le dernier de la liste n'est alors pas rangé). Un contenu entier l'emporte.
        static List<string> Chaine(string dossier, string h)
        {
            var liste = new List<string>();
            while (true)
            {
                liste.Add(h);
                if (File.Exists(CheminObjet(dossier, h)) || !File.Exists(CheminDifference(dossier, h))) return liste;
                var tete = new byte[TailleHash];
                using (var f = File.OpenRead(CheminDifference(dossier, h)))
                    if (f.Read(tete, 0, TailleHash) != TailleHash) throw new InvalidDataException("différence coupée : " + h);
                h = System.Text.Encoding.ASCII.GetString(tete);
                if (liste.Contains(h)) throw new InvalidDataException("différences en boucle : " + h);
            }
        }

        // Le contenu rangé, vérifié. « exact » à false : la même région, mais rangée autrement (Regions.Appliquer).
        static byte[] Contenu(string dossier, string h, out bool exact)
        {
            var chaine = Chaine(dossier, h);
            for (exact = true; ; exact = false)
            {
                byte[] contenu;
                using (var source = new GZipStream(File.OpenRead(CheminObjet(dossier, chaine[chaine.Count - 1])), CompressionMode.Decompress))
                using (var memoire = new MemoryStream()) { source.CopyTo(memoire); contenu = memoire.ToArray(); }
                if (Nuage.Sha(contenu) != chaine[chaine.Count - 1]) throw new InvalidDataException("contenu abîmé : " + chaine[chaine.Count - 1]);
                try
                {
                    for (int i = chaine.Count - 2; i >= 0; i--) contenu = Regions.Appliquer(contenu, Difference(CheminDifference(dossier, chaine[i])), exact);
                    if (!exact || Nuage.Sha(contenu) == h) return contenu;
                }
                catch (ArgumentException) { if (!exact) throw; }   // un tronçon recompressé n'a plus la même taille
            }
        }

        static byte[] Difference(string fichier)
        {
            byte[] tout = File.ReadAllBytes(fichier), difference = tout.Skip(2 * TailleHash).ToArray();
            if (tout.Length < 2 * TailleHash || System.Text.Encoding.ASCII.GetString(tout, TailleHash, TailleHash) != Nuage.Sha(difference))
                throw new InvalidDataException("différence abîmée : " + Path.GetFileName(fichier));
            return difference;
        }

        // Pour l'envoi au cloud (Envoyer lit objets\<sha256>.gz) : range en entier les contenus demandés.
        // Renvoie ceux qui ont changé d'empreinte : l'ancienne, puis le fichier qui la remplace.
        public static Dictionary<string, Fichier> RendreEntiers(string dossier, IEnumerable<string> hashes)
        {
            var changes = new Dictionary<string, Fichier>();
            lock (Verrou(dossier))
                Nuage.EnParallele(hashes.Distinct().Where(h => !File.Exists(CheminObjet(dossier, h)) && File.Exists(CheminDifference(dossier, h))).ToList(), Nuage.Preparations, h =>
                {
                    bool exact;
                    byte[] contenu = Contenu(dossier, h, out exact);
                    string vrai = exact ? h : Nuage.Sha(contenu);
                    if (!File.Exists(CheminObjet(dossier, vrai))) RangerEntier(dossier, vrai, contenu);
                    if (!exact) lock (changes) changes[h] = new Fichier { H = vrai, T = contenu.Length };
                });
            return changes;
        }

        // À la main (--sortir-sauvegarde) : tous les fichiers d'une sauvegarde, tels quels, dans un dossier neuf.
        public static int Sortir(string dossier, string nom, string vers)
        {
            var p = Lire(dossier, nom);
            if (p == null) throw new Exception("sauvegarde inconnue : " + nom);
            if (Directory.Exists(vers) && Directory.EnumerateFileSystemEntries(vers).Any()) throw new Exception("le dossier n'est pas vide : " + vers);
            lock (Verrou(dossier))
                Nuage.EnParallele(p.Fichiers.ToList(), Nuage.Preparations, f =>
                {
                    string chemin = Path.Combine(vers, f.Key.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                    bool exact;
                    File.WriteAllBytes(chemin, Contenu(dossier, f.Value.H, out exact));
                });
            return p.Fichiers.Count;
        }

        // L'entière n'est effacée qu'une fois la différence relue du disque et vérifiée. Renvoie les octets
        // gagnés ; annulé : s'arrête à la région en cours.
        public static long Reduire(string dossier, System.Threading.CancellationToken annul)
        {
            long gagnes = 0;
            if (!Directory.Exists(Objets(dossier))) return 0;
            // De la plus récente à la plus ancienne, les versions de chaque région.
            var versions = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var cites = new HashSet<string>();
            lock (Verrou(dossier))
                foreach (var p in Lister(dossier))
                    foreach (var f in p.Fichiers)
                    {
                        cites.Add(f.Value.H);
                        if (!f.Key.EndsWith(".mca", StringComparison.OrdinalIgnoreCase)) continue;
                        List<string> liste;
                        if (!versions.TryGetValue(f.Key, out liste)) versions[f.Key] = liste = new List<string>();
                        if (!liste.Contains(f.Value.H)) liste.Add(f.Value.H);
                    }
            foreach (var liste in versions.Values)
            {
                var lu = new KeyValuePair<string, byte[]>();   // la version d'avant sert à la suivante
                for (int i = 1; i < liste.Count; i++)
                {
                    if (annul.IsCancellationRequested) return gagnes;
                    // Un contenu à la fois : une sauvegarde de fin de partie n'attend pas.
                    lock (Verrou(dossier)) gagnes += Reduire1(dossier, liste[i], liste[i - 1], cites, ref lu);
                }
            }
            lock (Verrou(dossier)) Trier(dossier);
            return gagnes;
        }

        // Rien à y gagner (région presque refaite) : pas recalculé avant le prochain lancement de l'appli.
        static readonly HashSet<string> sansGain = new HashSet<string>();

        static long Reduire1(string dossier, string h, string recent, HashSet<string> cites, ref KeyValuePair<string, byte[]> lu)
        {
            string entier = CheminObjet(dossier, h), dif = CheminDifference(dossier, h), partiel = dif + ".partiel";
            try
            {
                lock (sansGain) if (sansGain.Contains(h + recent)) return 0;
                if (!Range(dossier, h) || !Range(dossier, recent)) return 0;
                bool dejaDif = !File.Exists(entier);
                // Déjà une différence : refaite seulement si celle dont elle dépend n'est plus dans aucune
                // sauvegarde (sinon une vieille sauvegarde retiendrait toutes les versions depuis).
                if (dejaDif && cites.Contains(Chaine(dossier, h)[1])) return 0;
                long avant = new FileInfo(dejaDif ? dif : entier).Length;
                if ((!dejaDif && avant < 4096) || Chaine(dossier, recent).Contains(h)) return 0;
                bool exact, exactRecent = true;
                byte[] contenu = Contenu(dossier, h, out exact), base_ = lu.Key == recent ? lu.Value : Contenu(dossier, recent, out exactRecent);
                if (!exact || !exactRecent) return 0;
                lu = new KeyValuePair<string, byte[]>(h, contenu);
                byte[] difference = Regions.Difference(base_, contenu);
                if (difference == null || (!dejaDif && difference.Length > avant / 2)) { lock (sansGain) sansGain.Add(h + recent); return 0; }
                using (var f = new FileStream(partiel, FileMode.Create, FileAccess.Write))
                {
                    f.Write(System.Text.Encoding.ASCII.GetBytes(recent + Nuage.Sha(difference)), 0, 2 * TailleHash);
                    f.Write(difference, 0, difference.Length);
                    f.Flush(true);
                }
                if (Nuage.Sha(Regions.Appliquer(base_, Difference(partiel), true)) != h) { File.Delete(partiel); return 0; }
                // D'un coup : l'ancienne différence est peut-être le seul exemplaire de ce contenu.
                if (File.Exists(dif)) File.Replace(partiel, dif, null, true);
                else File.Move(partiel, dif);
                if (!dejaDif) File.Delete(entier);
                return avant - new FileInfo(dif).Length;
            }
            catch (IOException) { return 0; }
            catch (InvalidDataException) { return 0; }   // un contenu abîmé reste tel quel
            catch (UnauthorizedAccessException) { return 0; }
        }

        // Heure de la dernière sauvegarde de ce PC (sauvegarde sans doublons ou zip), ou null. Appelée sur le fil de la
        // fenêtre : ne décode pas les listes dont le nom (l'heure de fin) dit déjà qu'elles sont plus anciennes.
        public static DateTime? Derniere(string dossier)
        {
            DateTime? d = null;
            var noms = new List<KeyValuePair<DateTime, string>>();
            if (Directory.Exists(Points(dossier)))
                foreach (var f in Directory.GetFiles(Points(dossier), "*.json"))
                {
                    DateTime fin;
                    noms.Add(new KeyValuePair<DateTime, string>(DateDuNom(Path.GetFileNameWithoutExtension(f), out fin) ? fin : DateTime.MaxValue, f));
                }
            foreach (var n in noms.OrderByDescending(n => n.Key))
            {
                if (n.Key <= d) break;
                try
                {
                    var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(PointSauvegarde.Depuis(null, Json.Lire(n.Value)).Date).ToLocalTime();
                    if (d == null || t > d) d = t;
                }
                catch { }
            }
            if (Directory.Exists(dossier))
                foreach (var z in new DirectoryInfo(dossier).GetFiles("*.zip"))
                    if (d == null || z.LastWriteTime > d) d = z.LastWriteTime;
            return d;
        }
    }
}
