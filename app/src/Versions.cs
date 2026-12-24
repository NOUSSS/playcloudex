// Les versions publiées sur GitHub (publier-github.ps1, version.yml) :
// - « Cloudex.zip », l'appli complète avec Java ;
// - « maj.zip », la même sans Java ;
// - « version.json » : numéro, étiquette et sha256 de chaque fichier.
// Une installation faite avec les scripts se met à jour depuis le Worker (/appli) à la place. L'adresse n'est
// que dans l'exe : un code tapé choisit un cloud, jamais le programme qui tourne sur ce PC.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Cloudex
{
    static class Versions
    {
        public static string Depot = "https://github.com/NOUSSS/playcloudex";   // changé par les essais

        // Le numéro de cet exe (date et heure UTC de sa fabrication, aaaaMMjjHHmm), posé par
        // compiler.ps1 -Version. 0 : compilé à la main, il ne se remplace pas et ne touche pas au cloud.
        public static long DeLExe = LireDeLExe();

        static long LireDeLExe()
        {
            long version;
            using (var flux = Assembly.GetExecutingAssembly().GetManifestResourceStream("version.txt"))
                return flux != null && long.TryParse(new StreamReader(flux).ReadToEnd().Trim(), out version) ? version : 0;
        }

        // Cet exe se met à jour par GitHub : pas encore de cloud, ou celui d'une installation guidée (groupe de la racine).
        public static bool Suivies { get { return DeLExe > 0 && !ParLeCloud; } }
        // La racine n'a plus aucun serveur et un autre groupe est suivi : son cloud ne répondrait plus.
        public static bool ParLeCloud
        {
            get
            {
                return !string.IsNullOrEmpty(Groupes.UrlAppli) && Connexion.InstallationDe(Groupes.UrlAppli) == null
                    && (Chemins.Groupe == null || !string.IsNullOrEmpty(Groupes.CodeAppli) || !string.IsNullOrEmpty(Groupes.CleAppli));
            }
        }

        static HttpWebRequest Requete(string chemin)
        {
            var req = (HttpWebRequest)WebRequest.Create(Depot + "/releases/" + chemin);
            req.UserAgent = "Cloudex";
            req.Timeout = req.ReadWriteTimeout = 60000;
            return req;
        }

        // Le contenu de version.json, ou null si rien n'est publié.
        public static Dictionary<string, object> Derniere()
        {
            try
            {
                using (var rep = Requete("latest/download/version.json").GetResponse())
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                {
                    var d = Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object>;
                    if (!Regex.IsMatch(Json.Texte(d, "etiquette") ?? "", "^v[0-9.-]{1,40}$")) throw new Exception("la version publiée est illisible");
                    return d;
                }
            }
            catch (WebException ex)
            {
                var rep = ex.Response as HttpWebResponse;
                if (rep != null && rep.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        // Les fichiers d'une version, dans un zip téléchargé le temps de la mise à jour. complet : avec Java.
        public sealed class Paquet : IDisposable
        {
            readonly string chemin;
            readonly ZipArchive zip;

            public Paquet(string etiquette, bool complet, Action<string, long, long> progression)
            {
                Directory.CreateDirectory(Chemins.Cache);
                chemin = Path.Combine(Chemins.Cache, "maj-" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    // Par l'étiquette et pas « latest » : une version sortie entre-temps n'aurait pas les mêmes fichiers.
                    Nuage.Reessayer(() =>
                    {
                        using (var rep = Requete("download/" + etiquette + "/" + (complet ? "Cloudex.zip" : "maj.zip")).GetResponse())
                        using (var entree = rep.GetResponseStream())
                        using (var sortie = new FileStream(chemin, FileMode.Create, FileAccess.Write))
                        {
                            var tampon = new byte[81920];
                            long fait = 0;
                            int n;
                            while ((n = entree.Read(tampon, 0, tampon.Length)) > 0)
                            {
                                sortie.Write(tampon, 0, n);
                                progression("Mise à jour de l'appli…", fait += n, Math.Max(fait, rep.ContentLength));
                            }
                            if (fait < rep.ContentLength) throw new IOException("téléchargement coupé en route");
                        }
                    });
                    zip = ZipFile.OpenRead(chemin);
                }
                catch { Dispose(); throw; }
            }

            // Met en place un fichier de la version, seulement si c'est bien celui annoncé par version.json.
            public void Extraire(string relatif, string hash, string destination)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                string temporaire = destination + ".telechargement";
                lock (zip)   // un zip ne se lit pas à plusieurs
                {
                    var e = zip.GetEntry("Cloudex/" + relatif);
                    if (e == null) throw new IOException("« " + relatif + " » manque dans la version publiée");
                    using (var entree = e.Open())
                    using (var sortie = new FileStream(temporaire, FileMode.Create, FileAccess.Write)) entree.CopyTo(sortie);
                }
                using (var sha = SHA256.Create())
                using (var f = File.OpenRead(temporaire))
                    if (Nuage.Hex(sha.ComputeHash(f)) != hash) throw new IOException("fichier abîmé pendant le téléchargement");
                Nuage.Remplacer(temporaire, destination);
            }

            public void Dispose()
            {
                if (zip != null) zip.Dispose();
                try { File.Delete(chemin); } catch { }
            }
        }
    }
}
