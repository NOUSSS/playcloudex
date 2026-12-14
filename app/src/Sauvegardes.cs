// Sauvegardes du monde sur ce PC (sauvegardes\<serveur>), sans doublons : chaque fichier n'y
// est gardé qu'une fois, compressé et rangé par son contenu (objets\<sha256>.gz, même format
// que l'envoi au cloud), et chaque sauvegarde n'est que la liste de ses fichiers
// (points\<sorte>-<date>.json). D'une partie à l'autre, seules les régions où l'on est passé
// changent : dix sauvegardes pèsent à peu près un monde, plus ce qui a bougé.
//
// Jusqu'à la version 46, chaque sauvegarde était un zip du monde entier ; ceux que l'appli a
// faits (auto-, conflit-, avant-synchro-) sont convertis tels quels, puis effacés une fois la
// conversion écrite. Les autres zips (original-cloudnord-…, ceux posés à la main) ne sont
// jamais touchés.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace SurvieGifi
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

        static string SorteDe(string nom)
        {
            return Sortes.FirstOrDefault(s => nom.StartsWith(s + "-", StringComparison.OrdinalIgnoreCase)
                && nom.Length == s.Length + 1 + FormatDate.Length);
        }

        static long Epoque(DateTime local)
        {
            return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        static string Sha(byte[] contenu)
        {
            using (var sha = SHA256.Create()) return Nuage.Hex(sha.ComputeHash(contenu));
        }

        // Range un contenu s'il n'y est pas déjà : écrit à côté puis renommé, jamais à moitié.
        static void Ranger(string dossier, string h, byte[] contenu)
        {
            string chemin = CheminObjet(dossier, h);
            if (File.Exists(chemin)) return;
            string temporaire = chemin + ".partiel";
            using (var sortie = new FileStream(temporaire, FileMode.Create, FileAccess.Write))
            using (var compression = new GZipStream(sortie, CompressionLevel.Fastest))
                compression.Write(contenu, 0, contenu.Length);
            if (File.Exists(chemin)) File.Delete(temporaire);
            else File.Move(temporaire, chemin);
        }

        static byte[] LireFichier(string chemin)
        {
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var memoire = new MemoryStream())
            {
                flux.CopyTo(memoire);
                return memoire.ToArray();
            }
        }

        static void Ecrire(string dossier, PointSauvegarde p)
        {
            Directory.CreateDirectory(Points(dossier));
            Json.Ecrire(Path.Combine(Points(dossier), p.Nom + ".json"), p.VersJson());
        }

        // Nouvelle sauvegarde des fichiers donnés (chemins en « / », relatifs à « racine », le
        // dossier du serveur), avec leur sha256 quand il est connu : seuls les contenus absents
        // sont lus et rangés. « generation » : celle du cloud qui a le même monde, ou 0.
        public static PointSauvegarde Creer(string dossier, string sorte, string racine, Dictionary<string, Fichier> fichiers,
            long generation, string par, Action<string> journal)
        {
            lock (Verrou(dossier))
            {
                ConvertirZips(dossier, journal);
                Directory.CreateDirectory(Objets(dossier));
                var p = new PointSauvegarde { Sorte = sorte, Date = Epoque(DateTime.Now), Generation = generation, Par = par };
                foreach (var e in fichiers)
                {
                    if (e.Value.H != null && File.Exists(CheminObjet(dossier, e.Value.H))) { p.Fichiers[e.Key] = e.Value; continue; }
                    byte[] contenu;
                    try { contenu = LireFichier(Path.Combine(racine, e.Key.Replace('/', '\\'))); }
                    catch (FileNotFoundException) { continue; }
                    catch (DirectoryNotFoundException) { continue; }
                    // Régions complétées comme dans le cloud (Nuage.ACompleter) : pas de doublon pour quelques zéros.
                    contenu = Nuage.Completer(e.Key, contenu);
                    string h = Sha(contenu);
                    Ranger(dossier, h, contenu);
                    p.Fichiers[e.Key] = new Fichier { H = h, T = contenu.Length };
                }
                string nom = sorte + "-" + DateTime.Now.ToString(FormatDate, CultureInfo.InvariantCulture);
                while (File.Exists(Path.Combine(Points(dossier), nom + ".json"))) { System.Threading.Thread.Sleep(1000); nom = sorte + "-" + DateTime.Now.ToString(FormatDate, CultureInfo.InvariantCulture); }
                p.Nom = nom;
                Ecrire(dossier, p);
                Trier(dossier);
                return p;
            }
        }

        // Les zips faits par l'appli jusqu'à la version 46 deviennent des sauvegardes sans doublons.
        // Un zip n'est effacé qu'une fois sa sauvegarde écrite et tous ses contenus rangés ; un zip
        // illisible reste tel quel. Rien d'autre n'est touché. Renvoie le nombre de zips convertis.
        public static int ConvertirZips(string dossier, Action<string> journal)
        {
            if (!Directory.Exists(dossier)) return 0;
            lock (Verrou(dossier))
            {
                int convertis = 0;
                foreach (var zip in Directory.GetFiles(dossier, "*.zip").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string nom = Path.GetFileNameWithoutExtension(zip);
                    string sorte = SorteDe(nom);
                    DateTime date;
                    if (sorte == null || !DateTime.TryParseExact(nom.Substring(sorte.Length + 1), FormatDate,
                        CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out date)) continue;
                    try
                    {
                        Directory.CreateDirectory(Objets(dossier));
                        var p = new PointSauvegarde { Nom = nom, Sorte = sorte, Date = Epoque(date) };
                        using (var archive = ZipFile.OpenRead(zip))
                            foreach (var entree in archive.Entries)
                            {
                                if (entree.FullName.EndsWith("/") || entree.FullName.EndsWith("\\")) continue;
                                byte[] contenu;
                                using (var flux = entree.Open())
                                using (var memoire = new MemoryStream())
                                {
                                    flux.CopyTo(memoire);
                                    contenu = memoire.ToArray();
                                }
                                string h = Sha(contenu);
                                Ranger(dossier, h, contenu);
                                p.Fichiers[entree.FullName.Replace('\\', '/')] = new Fichier { H = h, T = contenu.Length };
                            }
                        if (p.Fichiers.Count == 0 || p.Fichiers.Values.Any(f => !File.Exists(CheminObjet(dossier, f.H))))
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
                return convertis;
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
            foreach (var f in Directory.GetFiles(Objets(dossier)))
            {
                string nom = Path.GetFileName(f);
                bool garder = nom.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) && cites.Contains(nom.Substring(0, nom.Length - 3));
                if (garder) continue;
                try { File.Delete(f); }
                catch { }
            }
        }

        // Place prise sur le disque par les sauvegardes de ce serveur (zips restants compris).
        public static long Taille(string dossier)
        {
            if (!Directory.Exists(dossier)) return 0;
            return new DirectoryInfo(dossier).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }

        // Heure de la dernière sauvegarde de ce PC (sauvegarde sans doublons ou zip), ou null.
        public static DateTime? Derniere(string dossier)
        {
            DateTime? d = null;
            foreach (var p in Lister(dossier))
            {
                var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(p.Date).ToLocalTime();
                if (d == null || t > d) d = t;
            }
            if (Directory.Exists(dossier))
                foreach (var z in new DirectoryInfo(dossier).GetFiles("*.zip"))
                    if (d == null || z.LastWriteTime > d) d = z.LastWriteTime;
            return d;
        }
    }
}
