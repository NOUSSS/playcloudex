// Serveur PvP : Minecraft 1.8 (PandaSpigot) et le plugin maison de app/src/pvp. Le même pour tout le monde : personne n'y
// change un plugin, une version ou un réglage du jeu, et ce que ce dépôt y change arrive partout.
//
// PVP.jar voyage dans l'exe et contient tout le reste : le plugin, les réglages du serveur (cloudex/reglages), quel
// PandaSpigot prendre (cloudex/serveur.json) et le Lanceur. Avant chaque lancement, l'appli met le serveur d'accord avec
// lui. Entre celui de l'exe et celui du monde, le plus récent gagne (sa version est sa date de fabrication) : une appli en
// retard ne ramène pas un vieux plugin, qui effacerait des fiches ce qu'il ne connaît pas.
// Jamais touchés : plugins/PVP/ (fiches, combats, ELO, recul), le logo, la description et le nombre de places.
// PandaSpigot vient de son site, jamais du dépôt : il télécharge lui-même Minecraft chez Mojang au premier lancement.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cloudex
{
    class PaquetPvp
    {
        public byte[] Jar;
        public long Version;
        public string Lanceur;                                 // sa classe : « com.x.pvp.Lanceur »
        public Dictionary<string, byte[]> Fichiers = new Dictionary<string, byte[]>();

        // null : pas un jar, ou pas notre plugin (n'importe qui peut appeler le sien « PVP »).
        public static PaquetPvp Lire(byte[] jar)
        {
            if (jar == null) return null;
            try
            {
                var p = new PaquetPvp { Jar = jar };
                using (var zip = new ZipArchive(new MemoryStream(jar), ZipArchiveMode.Read))
                {
                    string plugin = Encoding.UTF8.GetString(Contenu(zip.GetEntry("plugin.yml")));
                    var main = Regex.Match(plugin, @"(?m)^main:\s*(com\.\w+\.pvp)\.Pvp\s*$");
                    if (!main.Success) return null;
                    p.Lanceur = main.Groups[1].Value + ".Lanceur";
                    long.TryParse(Regex.Match(plugin, "(?m)^version:\\s*\"?(\\d{12})\"?\\s*$").Groups[1].Value, out p.Version);
                    foreach (var e in zip.Entries)
                        if (e.FullName.StartsWith("cloudex/") && e.Name != "" || e.FullName == p.EntreeLanceur) p.Fichiers[e.FullName] = Contenu(e);
                }
                return p;
            }
            catch (Exception) { return null; }
        }

        public string EntreeLanceur { get { return Lanceur.Replace('.', '/') + ".class"; } }

        public Dictionary<string, object> Serveur
        {
            get { return Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(Fichiers["cloudex/serveur.json"])) as Dictionary<string, object>; }
        }

        // « spigot.yml » : son contenu.
        public IEnumerable<KeyValuePair<string, byte[]>> Reglages
        {
            get { return Fichiers.Where(f => f.Key.StartsWith("cloudex/reglages/")).Select(f => new KeyValuePair<string, byte[]>(f.Key.Substring(17), f.Value)); }
        }

        public static byte[] Contenu(ZipArchiveEntry e)
        {
            using (var flux = e.Open())
            using (var m = new MemoryStream()) { flux.CopyTo(m); return m.ToArray(); }
        }
    }

    static class ServeurPvp
    {
        public const string Genre = "pvp", Minecraft = "1.8.8", Plugin = "plugins/PVP.jar";
        // Dans server.jar : de quoi il est fait. Un autre PandaSpigot ou un autre Lanceur, et il est refait.
        const string Marque = "cloudex.txt";
        // Au choix de chaque groupe. Tout le reste de server.properties est à nous.
        static readonly string[] Libres = { "motd", "max-players", "server-ip", "server-port" };
        public static readonly string[] ReglagesLibres = { "description", "joueursMax" };

        public static PaquetPvp DeLExe() { return PaquetPvp.Lire(Ressources.Lire("PVP.jar")); }

        static string Chemin(string dossier, string relatif) { return Path.Combine(dossier, relatif.Replace('/', Path.DirectorySeparatorChar)); }

        static PaquetPvp Pose(string dossier)
        {
            string f = Chemin(dossier, Plugin);
            return File.Exists(f) ? PaquetPvp.Lire(File.ReadAllBytes(f)) : null;
        }

        public static bool Est(string dossier) { return Pose(dossier) != null; }

        public static void Ecrire(string chemin, byte[] octets)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllBytes(chemin + ".tmp", octets);
            if (File.Exists(chemin)) File.Delete(chemin);
            File.Move(chemin + ".tmp", chemin);
        }

        // Avant un lancement. Renvoie ce qui a changé ; « plusTard » : le PandaSpigot à télécharger pendant la partie, mis
        // au démarrage suivant (null : rien). Un lancement n'attend jamais un téléchargement.
        public static List<string> MettreAJour(string dossier, out PaquetPvp plusTard)
        {
            var faits = new List<string>();
            plusTard = null;
            var pose = Pose(dossier);
            if (pose == null) return faits;
            var paquet = DeLExe();
            if (paquet == null || paquet.Version <= pose.Version) paquet = pose;
            else
            {
                Ecrire(Chemin(dossier, Plugin), paquet.Jar);
                faits.Add("plugin du " + Date(paquet.Version));
            }
            if (!paquet.Fichiers.ContainsKey("cloudex/serveur.json")) return faits;   // plugin d'avant : seul
            Regler(dossier, paquet, faits);
            if (MarqueDe(Path.Combine(dossier, "server.jar")) != MarqueVoulue(paquet))
            {
                if (File.Exists(EnReserve(paquet)) && PoserServeur(dossier, paquet)) faits.Add("PandaSpigot " + Json.Texte(paquet.Serveur, "build"));
                else plusTard = paquet;
            }
            return faits;
        }

        // Un serveur neuf, avant son premier lancement.
        public static void Installer(string dossier, string nom, Action<string, long, long> progression, CancellationToken annulation)
        {
            var paquet = DeLExe();
            if (paquet == null) throw new Exception("cette version de Cloudex ne sait pas créer un serveur PvP");
            Telecharger(paquet, (fait, total) => progression("Serveur Minecraft " + Minecraft + "…", fait, total), annulation);
            if (!PoserServeur(dossier, paquet)) throw new Exception("PandaSpigot abîmé pendant le téléchargement");
            Ecrire(Chemin(dossier, Plugin), paquet.Jar);
            foreach (var r in paquet.Reglages) Ecrire(Path.Combine(dossier, r.Key), r.Value);
            string proprietes = Path.Combine(dossier, "server.properties");
            File.WriteAllBytes(proprietes, ReglagesJeu.AvecPropriete(File.ReadAllBytes(proprietes), "motd", Creation.Propriete(nom)));
        }

        static string Date(long version)
        {
            string v = version.ToString();
            return v.Substring(6, 2) + "/" + v.Substring(4, 2) + "/" + v.Substring(0, 4);
        }

        // Nos réglages, valeur par valeur : le serveur réécrit ces fichiers à sa façon à chaque démarrage.
        static void Regler(string dossier, PaquetPvp paquet, List<string> faits)
        {
            foreach (var r in paquet.Reglages)
            {
                string f = Path.Combine(dossier, r.Key);
                byte[] avant = File.Exists(f) ? File.ReadAllBytes(f) : new byte[0], apres;
                if (r.Key == "server.properties")
                {
                    apres = avant;
                    foreach (Match m in Regex.Matches(ReglagesJeu.Iso.GetString(r.Value), @"(?m)^([a-z0-9.-]+)=(.*?)\r?$"))
                    {
                        string cle = m.Groups[1].Value, valeur = m.Groups[2].Value, la = ReglagesJeu.Propriete(apres, cle);
                        if (la != valeur && (la == null || !Libres.Contains(cle))) apres = ReglagesJeu.AvecPropriete(apres, cle, valeur);
                    }
                }
                else
                {
                    var y = new ConfigYaml(Encoding.UTF8.GetString(avant));
                    apres = y.Reprendre(new ConfigYaml(Encoding.UTF8.GetString(r.Value))) ? new UTF8Encoding(false).GetBytes(y.Texte()) : avant;
                }
                if (apres.SequenceEqual(avant)) continue;
                Ecrire(f, apres);
                faits.Add(r.Key);
            }
        }

        // ---------- server.jar ----------

        static string Sha(PaquetPvp p) { return (Json.Texte(p.Serveur, "sha256") ?? "").ToLowerInvariant(); }

        static string EnReserve(PaquetPvp p) { return Path.Combine(Chemins.Cache, "pvp", Sha(p) + ".jar"); }

        static string MarqueVoulue(PaquetPvp p) { return Sha(p) + " " + Nuage.Hex(System.Security.Cryptography.SHA256.Create().ComputeHash(p.Fichiers[p.EntreeLanceur])).ToLowerInvariant(); }

        static string MarqueDe(string jar)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(jar))
                {
                    var e = zip.GetEntry(Marque);
                    return e == null ? null : Encoding.UTF8.GetString(PaquetPvp.Contenu(e));
                }
            }
            catch (Exception) { return null; }
        }

        public static void Telecharger(PaquetPvp p, Action<long, long> progression, CancellationToken annulation)
        {
            string f = EnReserve(p), url = Json.Texte(p.Serveur, "url") ?? "";
            if (File.Exists(f)) return;
            if (!url.StartsWith("https://") || !Regex.IsMatch(Sha(p), "^[0-9a-f]{64}$")) throw new Exception("PandaSpigot sans adresse ou sans empreinte");
            Web.Fichier(url, f, Sha(p), progression, annulation);
            foreach (var vieux in Directory.GetFiles(Path.GetDirectoryName(f)))
                if (vieux != f) try { File.Delete(vieux); } catch { }
        }

        // PandaSpigot tel que téléchargé, avec Lanceur devant (voir Lanceur.java). Faux : réserve abîmée, effacée.
        public static bool PoserServeur(string dossier, PaquetPvp p)
        {
            string reserve = EnReserve(p), jar = Path.Combine(dossier, "server.jar"), tmp = jar + ".tmp";
            if (!string.Equals(Nuage.HacherFichier(reserve), Sha(p), StringComparison.OrdinalIgnoreCase)) { File.Delete(reserve); return false; }
            File.Copy(reserve, tmp, true);
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Update))
            {
                var e = zip.GetEntry("META-INF/MANIFEST.MF");
                string manifeste = Encoding.UTF8.GetString(PaquetPvp.Contenu(e));
                e.Delete();
                Ajouter(zip, "META-INF/MANIFEST.MF", Encoding.UTF8.GetBytes(Regex.Replace(manifeste, @"(?m)^Main-Class:.*?(\r?)$", "Main-Class: " + p.Lanceur + "$1")));
                Ajouter(zip, p.EntreeLanceur, p.Fichiers[p.EntreeLanceur]);
                Ajouter(zip, Marque, Encoding.UTF8.GetBytes(MarqueVoulue(p)));
            }
            if (File.Exists(jar)) File.Delete(jar);
            File.Move(tmp, jar);
            return true;
        }

        static void Ajouter(ZipArchive zip, string nom, byte[] octets)
        {
            var e = zip.CreateEntry(nom);
            e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using (var flux = e.Open()) flux.Write(octets, 0, octets.Length);
        }
    }
}
