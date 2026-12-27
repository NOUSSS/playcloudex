// Mon compte > Stockage. Stockage : ce que les serveurs prennent chez Cloudflare, pour l'admin d'une installation guidée
// (la place de chaque serveur est comptée par le Worker, /admin/stockage ; la part gratuite et les prix sont dans
// app/ui/index.html). Place : ce qu'ils prennent sur ce PC, pour tout le monde.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cloudex
{
    // La place des serveurs sur ce PC, et de quoi la rendre : le monde revient du cloud au prochain « Héberger ».
    static class Place
    {
        public const string JeuPalworld = "jeu:palworld", Cache = "cache:";   // jamais l'identifiant d'un serveur (Creation.IdValide)
        public const int JoursSansHeberger = 14;

        public static List<Dictionary<string, object>> SurCePc()
        {
            var ids = new[] { Chemins.Serveurs, Chemins.Sauvegardes }.Where(Directory.Exists).SelectMany(d => Directory.GetDirectories(d)).Select(d => Path.GetFileName(d))
                .Where(id => Creation.IdValide.IsMatch(id)).Distinct(StringComparer.OrdinalIgnoreCase);
            var liste = ids.Select(id =>
            {
                var s = MesServeurs.Trouver(id);
                var ici = ServeurLocal.Pour(id);
                return new Dictionary<string, object>
                {
                    { "id", id }, { "nom", s == null ? id : s.Nom }, { "jeu", s == null ? null : s.Palworld ? "palworld" : "minecraft" }, { "connu", s != null },
                    { "monde", Stockage.Taille(ici.Dossier) - Archives(ici.Dossier).Sum(f => f.Length) + Stockage.Taille(Path.GetDirectoryName(ici.EtatLocal)) }, { "sauvegardes", Stockage.Taille(SauvegardesLocales.Objets(ici.Sauvegardes)) },
                    { "misesDeCote", SauvegardesLocales.Lister(ici.Sauvegardes).Count(p => p.Sorte != "auto") }
                };
            }).ToList();
            if (Directory.Exists(Palworld.Dossier))
                liste.Add(new Dictionary<string, object> { { "id", JeuPalworld }, { "nom", "Serveur dédié de Palworld" }, { "jeu", "palworld" }, { "connu", true }, { "monde", Stockage.Taille(Palworld.Dossier) + Stockage.Taille(Palworld.DossierSteamCmd) } });
            liste.Add(new Dictionary<string, object> { { "id", Cache }, { "nom", "Cache" }, { "connu", true }, { "monde", Stockage.Taille(Chemins.Cache) } });
            return liste.Where(l => Json.Nombre(l, "monde") + Json.Nombre(l, "sauvegardes") >= 1 << 20).ToList();
        }

        // Pourquoi le monde de ce PC ne peut pas partir, ou null : le cloud doit l'avoir, entier.
        public static string Refus(SynchroServeur sync, string code)
        {
            if (sync.EnvoiEnAttente) return "ta dernière partie n'est pas encore dans le cloud. Laisse Cloudex ouvert, il l'envoie";
            var fichiers = sync.Analyser();
            if (!SynchroServeur.AUnMonde(fichiers)) return null;
            if (sync.ChangementsLocaux(fichiers) && !sync.IgnorerChangements) return "le monde de ce PC a des changements que le cloud n'a pas. Héberge ce serveur une fois pour les envoyer";
            var r = Nuage.Appeler("GET", "/etat", null, null, null, 15000, code);
            if (!r.Ok) return "le cloud ne répond pas. Réessaie dans un instant";
            long ici = sync.Local == null ? 0 : sync.Local.Generation, cloud = Json.Nombre(r.Donnees, "generation");
            bool abime = cloud <= 0 || cloud < ici || Json.Nombre(r.Donnees, "manques") > 0;
            // Compté chaque nuit seulement : recompté ici, ce PC a peut-être la dernière copie.
            if (!abime) try { abime = Reparation.Compter(Reparation.Demander(null, code)) > 0; } catch (ReparationAbsenteException) { }
            return abime ? "il manque des fichiers à ce monde dans le cloud, et celui de ce PC peut servir à le réparer" : null;
        }

        // Posées à la main dans le dossier du monde : ni comptées, ni effacées.
        static IEnumerable<FileInfo> Archives(string dossier)
        {
            return Directory.Exists(dossier) ? new DirectoryInfo(dossier).GetFiles().Where(f => SynchroServeur.EstArchive(f.Name)) : new FileInfo[0];
        }

        // Le monde de ce PC, et les parties mises de côté si « tout ».
        public static void Effacer(SynchroServeur sync, bool tout)
        {
            var ici = sync.Ici;
            sync.Oublier();   // d'abord : coupé au milieu, ce qui reste du monde ne partirait pas au cloud
            foreach (var d in Directory.GetDirectories(ici.Dossier)) Directory.Delete(d, true);
            foreach (var f in Directory.GetFiles(ici.Dossier).Where(f => !SynchroServeur.EstArchive(Path.GetFileName(f)))) File.Delete(f);
            var restes = new List<string> { ici.Envoi, ici.Envoi + "-reception", Path.Combine(Path.GetDirectoryName(ici.EtatLocal), "aot") };
            if (tout) restes.AddRange(new[] { SauvegardesLocales.Points(ici.Sauvegardes), SauvegardesLocales.Objets(ici.Sauvegardes) });
            foreach (var d in restes.Where(Directory.Exists)) Directory.Delete(d, true);
        }

        static string Marque(ServeurLocal ici) { return Path.Combine(Path.GetDirectoryName(ici.EtatLocal), "heberge.txt"); }

        public static void NoterHeberge(ServeurLocal ici)
        {
            try { File.WriteAllText(Marque(ici), "Dernier hébergement sur ce PC : la date de ce fichier.\n"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Ce PC n'héberge plus ce serveur : ni monde reçu d'avance, ni monde gardé (LibererInutile). Sans marque (appli
        // d'avant), les jours se comptent à partir d'aujourd'hui.
        public static bool Delaisse(ServeurLocal ici)
        {
            string marque = Marque(ici);
            if (!File.Exists(marque)) { NoterHeberge(ici); return false; }
            return DateTime.UtcNow - File.GetLastWriteTimeUtc(marque) > TimeSpan.FromDays(JoursSansHeberger);
        }
    }

    static class Stockage
    {
        // Octets gardés chez Cloudflare, tous seaux du compte confondus : c'est là-dessus que porte la part
        // gratuite. Null tant que pas lu.
        public static long? Octets;

        const long Gratuit = 10000000000;   // GRATUIT dans app/ui/index.html

        // Avertit une fois quand la part gratuite est atteinte, puis de nouveau si la place est redescendue
        // nettement entre-temps. La marque (un fichier) survit à un redémarrage.
        public static bool DoitAvertir(long octets, string marque)
        {
            if (octets < Gratuit * 8 / 10) File.Delete(marque);
            if (octets < Gratuit || File.Exists(marque)) return false;
            File.WriteAllText(marque, "");
            return true;
        }

        // Opérations que R2 compte comme des écritures (classe A) ; celles-ci ne coûtent rien. Le reste : des lectures.
        static readonly HashSet<string> Envois = new HashSet<string> { "ListBuckets", "PutBucket", "ListObjects", "PutObject", "CopyObject",
            "CompleteMultipartUpload", "CreateMultipartUpload", "LifecycleStorageTierTransition", "ListMultipartUploads", "UploadPart",
            "UploadPartCopy", "ListParts", "PutBucketEncryption", "PutBucketCors", "PutBucketLifecycleConfiguration" };
        static readonly HashSet<string> Gratuites = new HashSet<string> { "DeleteObject", "DeleteObjects", "DeleteBucket", "AbortMultipartUpload" };

        const string Requete = "query($c:String!,$mois:Time!,$jour:Time!,$fin:Time!){viewer{accounts(filter:{accountTag:$c}){"
            + "r2:r2OperationsAdaptiveGroups(limit:1000,filter:{datetime_geq:$mois,datetime_leq:$fin}){sum{requests} dimensions{actionType}}"
            + " appels:workersInvocationsAdaptive(limit:1000,filter:{datetime_geq:$jour,datetime_leq:$fin}){sum{requests}}}}}";

        public static long LireOctets()
        {
            var d = Json.Dico(CompteCloudflare.Appeler("GET", "/accounts/" + CompteCloudflare.Compte + "/r2/metrics"), "result");
            long total = 0;
            foreach (var classe in new[] { "standard", "infrequentAccess" })
                foreach (var etat in new[] { "published", "uploaded" })
                {
                    var t = Json.Dico(Json.Dico(d, classe), etat);
                    if (t != null) total += Json.Nombre(t, "payloadSize") + Json.Nombre(t, "metadataSize");
                }
            Octets = total;
            return total;
        }

        // Compteurs du compte : mondes (octets), envois et lectures depuis le début du mois, appels des Workers
        // depuis minuit UTC (l'heure où Cloudflare les remet à zéro). Sans les statistiques, les mondes seuls.
        public static Dictionary<string, object> Compteurs()
        {
            var r = new Dictionary<string, object> { { "mondes", LireOctets() } };
            try
            {
                var t = DateTime.UtcNow;
                Func<DateTime, string> iso = x => x.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
                var d = CompteCloudflare.Interroger(Requete, new Dictionary<string, object>
                {
                    { "c", CompteCloudflare.Compte }, { "mois", iso(new DateTime(t.Year, t.Month, 1)) }, { "jour", iso(t.Date) }, { "fin", iso(t) }
                });
                var compte = Json.Dicos(Json.Dico(d, "viewer"), "accounts").First();
                Func<Dictionary<string, object>, long> nombre = g => Json.Nombre(Json.Dico(g, "sum"), "requests");
                long envois = 0, lectures = 0;
                foreach (var g in Json.Dicos(compte, "r2"))
                {
                    string action = Json.Texte(Json.Dico(g, "dimensions"), "actionType");
                    if (Envois.Contains(action)) envois += nombre(g);
                    else if (!Gratuites.Contains(action)) lectures += nombre(g);
                }
                r["envois"] = envois;
                r["lectures"] = lectures;
                r["appels"] = Json.Dicos(compte, "appels").Sum(nombre);
            }
            catch (CloudflareException) { }
            catch (InvalidOperationException) { }
            return r;
        }

        // Place de chaque serveur dans le cloud. Null si le Worker de l'installation est d'avant cette page.
        public static Dictionary<string, object> Serveurs()
        {
            var r = Demander("GET", null);
            // Jamais compté : le ménage de la nuit n'est pas encore passé.
            if (r != null && Json.Nombre(r, "date") == 0) r = Demander("POST", new Dictionary<string, object>());
            return r;
        }

        static Dictionary<string, object> Demander(string methode, object corps)
        {
            var r = Nuage.Appeler(methode, "/admin/stockage", corps, null, Admin.Cle, 180000, "");
            if (r.Code == 404) return null;
            Creation.Verifier(r);
            return r.Donnees;
        }

        // Octets sur le disque de ce PC.
        public static Dictionary<string, object> Disque()
        {
            var disque = new DriveInfo(Path.GetPathRoot(Chemins.Racine));
            return new Dictionary<string, object>
            {
                { "disque", disque.Name.TrimEnd('\\') }, { "total", disque.TotalSize }, { "libre", disque.AvailableFreeSpace },
                { "mondes", Taille(Chemins.Serveurs) }, { "sauvegardes", Taille(Chemins.Sauvegardes) }, { "cache", Taille(Chemins.Cache) }
            };
        }

        // Fichier par fichier : un dossier illisible ou effacé entre-temps ne fait pas tout perdre.
        public static long Taille(string dossier)
        {
            long total = 0;
            try
            {
                var d = new DirectoryInfo(dossier);
                if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return 0;
                foreach (var f in d.EnumerateFiles()) try { total += f.Length; } catch (IOException) { }
                foreach (var s in d.EnumerateDirectories()) total += Taille(s.FullName);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return total;
        }

        // Tout s'y retélécharge. Un fichier dont l'appli se sert reste.
        public static void ViderCache()
        {
            var d = new DirectoryInfo(Chemins.Cache);
            if (!d.Exists) return;
            foreach (var f in d.EnumerateFiles().ToList()) try { f.Delete(); } catch (Exception) { }
            foreach (var s in d.EnumerateDirectories().ToList()) try { s.Delete(true); } catch (Exception) { }
        }
    }
}
