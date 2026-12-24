// Modpacks de Modrinth (.mrpack) : un zip dont modrinth.index.json nomme les fichiers à prendre, avec leurs empreintes, et
// dont « overrides » apporte les réglages. Le serveur et chaque joueur lisent le même.
// Format : https://support.modrinth.com/en/articles/8802351-modrinth-modpack-format-mrpack
//
// Côté serveur, les mods entrent dans la liste (Mods.cs, DuPack) ; les réglages posés sont notés dans
// cloudex-modpack.json, qui voyage avec le monde.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SurvieGifi
{
    class Modpack
    {
        public string Projet, Version, Numero, Titre, Url, Sha512;
        public long Taille;
        public string Joueurs;         // « requis », « envie » ou « non », comme un mod

        public static Modpack Depuis(Dictionary<string, object> d)
        {
            if (d == null || Json.Texte(d, "projet") == null) return null;
            return new Modpack
            {
                Projet = Json.Texte(d, "projet"), Version = Json.Texte(d, "version"), Numero = Json.Texte(d, "numero"), Titre = Json.Texte(d, "titre"),
                Url = Json.Texte(d, "url"), Sha512 = Json.Texte(d, "sha512"), Taille = Json.Nombre(d, "taille"), Joueurs = Json.Texte(d, "joueurs") ?? "requis"
            };
        }

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "projet", Projet }, { "version", Version }, { "numero", Numero }, { "titre", Titre }, { "url", Url }, { "sha512", Sha512 },
                { "taille", Taille }, { "joueurs", Joueurs }
            };
        }

        // Le .mrpack, pris une fois par PC. Rangé comme un mod, sous son empreinte.
        public string Telecharger(Action<long, long> progression, CancellationToken annulation)
        {
            return Modrinth.Telecharger(new ModServeur { Titre = Titre, Url = Url, Sha512 = Sha512 }, progression, annulation);
        }
    }

    class FichierPack
    {
        public string Chemin, Url, Sha1, Sha512;
        public long Taille;
        public bool Client, Serveur;

        public bool EstMod { get { return Chemin.StartsWith("mods/") && Modrinth.NomSur(Chemin.Substring(5)); } }
    }

    // Un .mrpack ouvert. Tout chemin qui sortirait du dossier du jeu, et toute adresse hors de la liste de Modrinth, le font refuser.
    class ContenuPack : IDisposable
    {
        public const string Index = "modrinth.index.json";
        static readonly Regex Hotes = new Regex(@"^https://(cdn\.modrinth\.com|github\.com|raw\.githubusercontent\.com|gitlab\.com)/");

        readonly ZipArchive zip;
        public string Minecraft, Logiciel, Chargeur;
        public List<FichierPack> Fichiers = new List<FichierPack>();

        public ContenuPack(string mrpack)
        {
            zip = ZipFile.OpenRead(mrpack);
            try { LireIndex(); }
            catch { zip.Dispose(); throw; }
        }

        public void Dispose() { zip.Dispose(); }

        void LireIndex()
        {
            var e = zip.GetEntry(Index);
            if (e == null) throw new Exception("ce modpack est illisible");
            var d = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(PaquetPvp.Contenu(e))) as Dictionary<string, object>;
            if (d == null || Json.Nombre(d, "formatVersion") != 1 || Json.Texte(d, "game") != "minecraft") throw new Exception("ce modpack est d'un format inconnu");
            var dep = Json.Dico(d, "dependencies");
            Minecraft = Json.Texte(dep, "minecraft");
            Logiciel = Json.Texte(dep, "fabric-loader") != null ? "fabric" : Json.Texte(dep, "neoforge") != null ? "neoforge" : null;
            if (Logiciel == null) throw new Exception("ce modpack n'est ni pour Fabric ni pour NeoForge");
            Chargeur = Json.Texte(dep, Logiciel == "fabric" ? "fabric-loader" : "neoforge");
            if (!Paper.VersionFinale.IsMatch(Minecraft ?? "") || Paper.Comparer(Minecraft, Modpacks.Minimum) < 0) throw new Exception("ce modpack est pour Minecraft " + Minecraft + ", Cloudex commence à la " + Modpacks.Minimum);
            if (!Regex.IsMatch(Chargeur, @"^[0-9A-Za-z.+-]{1,40}$")) throw new Exception("ce modpack est illisible");
            foreach (var f in Json.Dicos(d, "files"))
            {
                var h = Json.Dico(f, "hashes");
                var env = Json.Dico(f, "env");
                var p = new FichierPack
                {
                    Chemin = Json.Texte(f, "path"), Url = Json.Textes(f, "downloads").FirstOrDefault(u => Hotes.IsMatch(u)), Taille = Json.Nombre(f, "fileSize"),
                    Sha1 = (Json.Texte(h, "sha1") ?? "").ToLowerInvariant(), Sha512 = (Json.Texte(h, "sha512") ?? "").ToLowerInvariant(),
                    Client = Json.Texte(env, "client") != "unsupported", Serveur = Json.Texte(env, "server") != "unsupported"
                };
                if (!CheminSur(p.Chemin) || p.Url == null || !Regex.IsMatch(p.Sha512, "^[0-9a-f]{128}$")) throw new Exception("ce modpack a un fichier refusé (" + p.Chemin + ")");
                Fichiers.Add(p);
            }
        }

        public static bool AdresseSure(string url) { return url != null && Hotes.IsMatch(url); }

        // Relatif, sans remonter, et sans rien que Windows lirait autrement (« C: », « con », point ou espace final).
        public static bool CheminSur(string c)
        {
            return !string.IsNullOrEmpty(c) && c.Length <= 220 && !Regex.IsMatch(c, "[\\\\:*?\"<>|\\x00-\\x1f]")
                && c.Split('/').All(p => p != "" && !p.EndsWith(".") && !p.EndsWith(" ") && !Regex.IsMatch(p, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase));
        }

        // Les fichiers apportés par le zip lui-même : « overrides », puis ceux de ce côté, qui l'emportent. Un nom que Windows refuse est laissé.
        public Dictionary<string, ZipArchiveEntry> Apportes(bool serveur)
        {
            var r = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (string racine in new[] { "overrides/", serveur ? "server-overrides/" : "client-overrides/" })
                foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith(racine) && !e.FullName.EndsWith("/")))
                {
                    string c = e.FullName.Substring(racine.Length);
                    if (CheminSur(c)) r[c] = e;
                }
            return r;
        }

        public static string Empreinte(byte[] octets)
        {
            using (var sha = SHA256.Create()) return Nuage.Hex(sha.ComputeHash(octets)).ToLowerInvariant();
        }
    }

    static class Modpacks
    {
        public const string Fichier = "cloudex-modpack.json";
        public const string Minimum = "1.21";

        // Rien de tout ça ne sert à un serveur : images, menus, et le monde d'exemple de Cobblemon (100 Mo) dans config/yosbr.
        static readonly string[] DuClient =
        {
            "resourcepacks/", "shaderpacks/", "screenshots/", "saves/", "logs/", "cache/", "dynamic-resource-pack-cache/", "mods/", "world/", "libraries/", "versions/",
            "config/fancymenu/", "config/yosbr/", "config/defaultoptions/", "config/modpack_defaults/", "config/customsplashscreen/", "configureddefaults/"
        };

        // Un réglage du pack posé chez le serveur ? Jamais à la racine : c'est là que sont ceux de Cloudex (server.properties…).
        public static bool PourServeur(string chemin)
        {
            return chemin.Contains("/") && chemin.Length <= 150 && !DuClient.Any(d => chemin.StartsWith(d, StringComparison.OrdinalIgnoreCase));
        }

        // La version d'un pack chez Modrinth, relue d'après les seuls identifiants reçus du site.
        public static Modpack Lire(string projet, string version)
        {
            if (!Modrinth.IdentifiantSur(projet) || !Modrinth.IdentifiantSur(version)) throw new Exception("modpack inconnu");
            var v = Modrinth.Appel("v2/version/" + version) as Dictionary<string, object>;
            var p = Modrinth.Appel("v2/project/" + projet) as Dictionary<string, object>;
            if (v == null || p == null || Json.Texte(v, "project_id") != projet || Json.Texte(p, "project_type") != "modpack") throw new Exception("modpack introuvable chez Modrinth");
            var fichiers = Json.Dicos(v, "files").Where(x => (Json.Texte(x, "filename") ?? "").EndsWith(".mrpack")).ToList();
            var f = fichiers.FirstOrDefault(x => Json.Vrai(x, "primary")) ?? fichiers.FirstOrDefault();
            var m = new Modpack
            {
                Projet = projet, Version = version, Numero = Json.Texte(v, "version_number"), Titre = Json.Texte(p, "title"),
                Url = Json.Texte(f, "url"), Taille = Json.Nombre(f, "size"), Sha512 = (Json.Texte(Json.Dico(f, "hashes"), "sha512") ?? "").ToLowerInvariant()
            };
            if (!Regex.IsMatch(m.Sha512, "^[0-9a-f]{128}$")) throw new Exception(m.Titre + " n'a pas de fichier utilisable");
            string cote = Json.Texte(Modrinth.Appel("v3/version/" + version) as Dictionary<string, object>, "environment");
            if (cote == "client_only") throw new Exception(m.Titre + " ne sert que chez les joueurs, pas sur un serveur");
            m.Joueurs = cote == "server_only" || cote == "dedicated_server_only" ? "non" : null;   // sinon : d'après ses mods (Changer)
            return m;
        }

        // La liste du serveur avec ce pack. Les mods ajoutés à côté restent s'ils existent là ; ceux d'un pack d'avant partent.
        public static ListeMods Changer(ListeMods avant, Modpack pack, ContenuPack contenu, ICollection<string> presents, List<string> perdus)
        {
            var l = avant.Copie();
            var ajoutes = avant.Mods.Where(m => m.Demande).Select(m => m.Projet).ToList();
            l.Logiciel = contenu.Logiciel;
            l.Minecraft = contenu.Minecraft;
            l.Chargeur = contenu.Chargeur;
            l.Modpack = pack;
            l.Mods.Clear();
            l.Mods.AddRange(ModsDuPack(pack, contenu));
            foreach (var p in ajoutes.Where(p => l.Mods.All(m => m.Projet != p)))
                l = Modrinth.AjouterSiPossible(l, p, presents, perdus);
            return l;
        }

        // Met sur le serveur, parmi les mods du pack, ce dont ceux-là ont besoin.
        public static void AvecBesoins(List<ModServeur> mods, IEnumerable<ModServeur> depuis)
        {
            var aVoir = new Queue<ModServeur>(depuis.ToList());
            while (aVoir.Count > 0)
            {
                var besoins = aVoir.Dequeue().Besoins;
                foreach (var m in mods.Where(m => m.DuPack && !m.Serveur && besoins.Contains(m.Projet))) { m.Serveur = true; aVoir.Enqueue(m); }
            }
        }

        static List<ModServeur> ModsDuPack(Modpack pack, ContenuPack contenu)
        {
            var mods = contenu.Fichiers.Where(f => f.EstMod).ToList();
            var connus = Modrinth.ParEmpreinte(mods.Select(f => f.Sha512));
            var r = new List<ModServeur>();
            foreach (var f in mods)
            {
                Dictionary<string, object> v;
                connus.TryGetValue(f.Sha512, out v);
                string cote = Json.Texte(v, "environment"), nom = f.Chemin.Substring(5);
                var m = new ModServeur
                {
                    Projet = Json.Texte(v, "project_id") ?? "pack:" + nom, Version = Json.Texte(v, "id"), Numero = Json.Texte(v, "version_number"),
                    Titre = Path.GetFileNameWithoutExtension(nom), Fichier = nom, Url = f.Url, Taille = f.Taille, Sha1 = f.Sha1, Sha512 = f.Sha512, DuPack = true,
                    // Bien des packs disent tous leurs mods « serveur », même Sodium : la fiche du mod tranche.
                    Serveur = f.Serveur && cote != "client_only", Joueurs = !f.Client ? "non" : cote == "client_and_server" ? "requis" : "option",
                    Besoins = Json.Dicos(v, "dependencies").Where(d => Json.Texte(d, "dependency_type") == "required").Select(d => Json.Texte(d, "project_id")).Where(p => p != null).ToList()
                };
                r.Add(m);
            }
            // Fabric refuse de démarrer sans ce dont un mod du serveur a besoin, même marqué « client » (Athena dans Cobbleverse), et
            // ignore seul un mod du client. NeoForge ne l'ignore pas : Sodium l'arrêterait.
            if (contenu.Logiciel == "fabric") AvecBesoins(r, r.Where(m => m.Serveur));
            foreach (var e in contenu.Apportes(true).Where(e => e.Key.StartsWith("mods/") && Modrinth.NomSur(e.Key.Substring(5))))
            {
                byte[] jar = PaquetPvp.Contenu(e.Value);
                string sha;
                using (var s = SHA512.Create()) sha = Nuage.Hex(s.ComputeHash(jar)).ToLowerInvariant();
                string nom = e.Key.Substring(5);
                r.RemoveAll(m => string.Equals(m.Fichier, nom, StringComparison.OrdinalIgnoreCase));
                r.Add(new ModServeur { Projet = "pack:" + nom, Titre = Path.GetFileNameWithoutExtension(nom), Fichier = nom, Taille = jar.Length, Sha512 = sha, Joueurs = "requis", DuPack = true });
                Modrinth.Ranger(sha, jar);
            }
            if (pack.Joueurs == "non") foreach (var m in r) m.Joueurs = "non";
            else pack.Joueurs = r.Any(m => m.Serveur && m.Joueurs == "requis") ? "requis" : "envie";
            if (!r.Any(m => m.Serveur)) throw new Exception(pack.Titre + " ne sert que chez les joueurs, pas sur un serveur");
            return r;
        }

        // Un mod apporté par le zip n'a pas d'adresse : sur un PC qui ne l'a plus, il est repris dans le .mrpack.
        public static void Reprendre(ListeMods l, CancellationToken annulation)
        {
            if (l.Modpack == null || l.Mods.All(m => m.Url != null || !m.Serveur || Modrinth.EnReserve(m.Sha512))) return;
            using (var contenu = new ContenuPack(l.Modpack.Telecharger((a, b) => { }, annulation)))
                foreach (var e in contenu.Apportes(true).Where(e => l.Mods.Any(m => m.Url == null && "mods/" + m.Fichier == e.Key)))
                {
                    byte[] jar = PaquetPvp.Contenu(e.Value);
                    using (var s = SHA512.Create()) Modrinth.Ranger(Nuage.Hex(s.ComputeHash(jar)).ToLowerInvariant(), jar);
                }
        }

        // ---------- réglages ----------

        // Les réglages du pack pour ce côté : ceux du zip, et les fichiers de l'index qui ne sont pas des mods (datapacks).
        // Écrits dans « temp » : chemin → fichier.
        public static Dictionary<string, string> Extraire(ContenuPack contenu, bool serveur, string temp, Action<string, long, long> suivre, CancellationToken annulation)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var autres = contenu.Fichiers.Where(f => !f.EstMod && (serveur ? f.Serveur && PourServeur(f.Chemin) : f.Client)).ToList();
            long fait = 0, total = autres.Sum(f => f.Taille);
            foreach (var f in autres)
            {
                long debut = fait;
                r[f.Chemin] = Modrinth.Telecharger(new ModServeur { Titre = Path.GetFileName(f.Chemin), Url = f.Url, Sha512 = f.Sha512 }, (a, b) => suivre("Fichiers du modpack", debut + a, total), annulation);
                fait += f.Taille;
            }
            int n = 0;
            foreach (var e in contenu.Apportes(serveur))
            {
                annulation.ThrowIfCancellationRequested();
                if (e.Key.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) || (serveur && !PourServeur(e.Key))) continue;
                string vers = Path.Combine(temp, "p" + n++);   // nom court : le chemin complet peut dépasser ce que Windows accepte
                File.WriteAllBytes(vers, PaquetPvp.Contenu(e.Value));
                r[e.Key] = vers;
            }
            return r;
        }

        // Ce qui change entre deux versions du pack : fichier à poser, ou null à retirer. Un réglage que le pack n'a pas
        // changé reste comme le serveur ou le joueur l'a laissé.
        public static Dictionary<string, string> Changements(Dictionary<string, string> avant, Dictionary<string, string> fichiers, out Dictionary<string, string> notes)
        {
            notes = fichiers.ToDictionary(f => f.Key, f => ContenuPack.Empreinte(File.ReadAllBytes(f.Value)), StringComparer.OrdinalIgnoreCase);
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string h;
            foreach (var f in fichiers) if (!avant.TryGetValue(f.Key, out h) || h != notes[f.Key]) r[f.Key] = f.Value;
            foreach (var a in avant.Keys) if (!fichiers.ContainsKey(a) && ContenuPack.CheminSur(a)) r[a] = null;
            return r;
        }

        public static Dictionary<string, string> Notes(byte[] octets)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var d = octets == null ? null : Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)) as Dictionary<string, object>;
            foreach (var f in Json.Dico(d, "fichiers") ?? new Dictionary<string, object>()) r[f.Key] = f.Value as string;
            return r;
        }

        public static byte[] EcrireNotes(Modpack pack, Dictionary<string, string> notes)
        {
            return new UTF8Encoding(false).GetBytes(Json.Serialiseur.Serialize(new Dictionary<string, object>
            {
                { "projet", pack.Projet }, { "version", pack.Version }, { "fichiers", notes.ToDictionary(n => n.Key, n => (object)n.Value) }
            }));
        }

        // Un serveur neuf : le pack entier dans « dossier », avant son premier lancement.
        public static ListeMods Installer(string dossier, Modpack pack, ContenuPack contenu, Action<string, long, long> suivre, CancellationToken annulation)
        {
            var perdus = new List<string>();
            var l = Changer(new ListeMods { Minecraft = contenu.Minecraft }, pack, contenu, new string[0], perdus);
            Logiciels.Telecharger(l, dossier, (fait, total) => suivre(Logiciels.Noms[l.Logiciel] + " " + l.Minecraft + "…", fait, total), annulation);
            Modrinth.Poser(dossier, l, suivre, annulation);
            string temp = Path.Combine(Chemins.Cache, "modpack-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            try
            {
                Dictionary<string, string> notes;
                foreach (var f in Changements(new Dictionary<string, string>(), Extraire(contenu, true, temp, suivre, annulation), out notes))
                    Copier(f.Value, Path.Combine(dossier, f.Key.Replace('/', Path.DirectorySeparatorChar)));
                File.WriteAllBytes(Path.Combine(dossier, Fichier), EcrireNotes(pack, notes));
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
            l.MondeCommun = true;
            l.Enregistrer(dossier);
            return l;
        }

        // Faux : chemin trop long pour Windows.
        public static bool Copier(string de, string vers)
        {
            if (vers.Length >= 248) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(vers));
            File.Copy(de, vers, true);
            return true;
        }
    }

    // Java 21 pour les mods d'avant Minecraft 26.1 : avec le Java 25 de l'appli, Cobblemon refuse de démarrer et les gros packs plantent.
    static class Java21
    {
        const string Url = "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.zip";
        const string Sha256 = "e15ee1e54a5a3b38027a09cedfa87bc3348d7dd3ce50866dd3d9671d7fffc6c1";

        static string Dossier { get { return Path.Combine(Chemins.Racine, "app", "java21"); } }
        static string Exe { get { return Path.Combine(Dossier, "bin", "java.exe"); } }

        static bool Faut(ListeMods l) { return l != null && l.Modde && l.Minecraft != null && Paper.Comparer(l.Minecraft, "26.1") < 0; }

        public static string Pour(ListeMods l) { return Faut(l) && (l.Modpack != null || File.Exists(Exe)) ? Exe : Chemins.Java; }

        // Une fois par PC (50 Mo), à la création ou au premier hébergement d'un tel serveur.
        public static void Preparer(ListeMods l, Action<string, long, long> suivre, CancellationToken annulation)
        {
            if (!Faut(l) || File.Exists(Exe)) return;
            string zip = Path.Combine(Chemins.Cache, "java21.zip"), temp = Dossier + ".neuf";
            Directory.CreateDirectory(Chemins.Cache);
            try { Web.Fichier(Url, zip, Sha256, (fait, total) => suivre("Java 21, une seule fois…", fait, total), annulation); }
            catch (Exception ex)
            {
                // Sans modpack, il tournait déjà avec le Java de l'appli.
                if (l.Modpack != null || annulation.IsCancellationRequested) throw;
                Program.JournalFichier("[Appli] Java 21 pas téléchargé, le serveur garde Java 25 : " + ex.Message);
                return;
            }
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            ZipFile.ExtractToDirectory(zip, temp);
            string dedans = Directory.GetDirectories(temp).Single();
            if (Directory.Exists(Dossier)) Directory.Delete(Dossier, true);
            Directory.Move(dedans, Dossier);
            Directory.Delete(temp, true);
            File.Delete(zip);
        }
    }
}
