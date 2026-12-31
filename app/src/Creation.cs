// Palworld : un monde importé est copié, jamais déplacé.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Cloudex
{
    static class Admin
    {
        public static string Cle;

        public static void Charger()
        {
            Cle = null;
            if (Connexion.Installation != null) { Cle = CleInstallee.Lire(Connexion.Installation); return; }
            if (Chemins.Groupe != null) return;   // le cloud d'un pote : cette clé est celle du cloud de la racine
            try { if (File.Exists(Chemins.CleAdmin)) Cle = File.ReadAllText(Chemins.CleAdmin).Trim(); }
            catch { }
            if (Cle == "") Cle = null;
        }
    }

    static class Web
    {
        static readonly string[][] Services =
        {
            new[] { "geysermc.org", "GeyserMC" }, new[] { "papermc.io", "PaperMC" }, new[] { "modrinth.com", "Modrinth" }, new[] { "github.com", "GitHub" },
            new[] { "githubusercontent.com", "GitHub" }, new[] { "fabricmc.net", "Fabric" }, new[] { "neoforged.net", "NeoForge" }, new[] { "mojang.com", "Mojang" }
        };

        public static string Service(string url)
        {
            string hote = new Uri(url).Host;
            var s = Services.FirstOrDefault(x => hote == x[0] || hote.EndsWith("." + x[0]));
            return s != null ? s[1] : hote;
        }

        static WebException Dire(string url, WebException ex)
        {
            var r = ex.Response as HttpWebResponse;
            int code = r == null ? 0 : (int)r.StatusCode;
            string texte = ex.Status == WebExceptionStatus.NameResolutionFailure ? Service(url) + " est introuvable : panne temporaire chez eux, ou connexion à Internet coupée"
                : code == 0 || code >= 500 || code == 429 || code == 408 ? "panne temporaire chez " + Service(url) + ", réessaie plus tard"
                : new Uri(url).Host + " : " + ex.Message;
            Program.JournalFichier("[Appli] " + url + " : " + ex.Message);
            return new WebException(texte, ex, ex.Status, ex.Response);
        }

        static void Chez(string url, Action demande)
        {
            try { demande(); }
            catch (WebException ex) { throw Dire(url, ex); }
        }

        static HttpWebRequest Requete(string url, int delai)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Cloudex/7";
            req.Timeout = delai;
            req.ReadWriteTimeout = delai;
            return req;
        }

        public static string Texte(string url, int delai = 20000)
        {
            string texte = null;
            Chez(url, () =>
            {
                using (var rep = Requete(url, delai).GetResponse())
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8)) texte = lecteur.ReadToEnd();
            });
            return texte;
        }

        public static Dictionary<string, object> LireJson(string url)
        {
            var d = Json.Serialiseur.DeserializeObject(Texte(url)) as Dictionary<string, object>;
            if (d == null) throw new Exception("réponse illisible de " + new Uri(url).Host);
            return d;
        }

        public static string Envoyer(string url, string json)
        {
            var req = Requete(url, 60000);
            req.Method = "POST";
            req.ContentType = "application/json";
            byte[] corps = Encoding.UTF8.GetBytes(json);
            string recu = null;
            Chez(url, () =>
            {
                using (var flux = req.GetRequestStream()) flux.Write(corps, 0, corps.Length);
                using (var rep = req.GetResponse())
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8)) recu = lecteur.ReadToEnd();
            });
            return recu;
        }

        // Sans vérifier : à qui l'appelle de contrôler ce qu'il a reçu (Mods.cs, sha512 de Modrinth).
        public static void Copier(string url, string destination, Action<long, long> progression, CancellationToken annulation)
        {
            Chez(url, () => Recevoir(url, destination, progression, annulation));
        }

        static void Recevoir(string url, string destination, Action<long, long> progression, CancellationToken annulation)
        {
            using (var rep = Requete(url, 60000).GetResponse())
            using (var entree = rep.GetResponseStream())
            using (var sortie = new FileStream(destination, FileMode.Create, FileAccess.Write))
            {
                long total = rep.ContentLength, fait = 0;
                var tampon = new byte[81920];
                int n;
                while ((n = entree.Read(tampon, 0, tampon.Length)) > 0)
                {
                    annulation.ThrowIfCancellationRequested();
                    sortie.Write(tampon, 0, n);
                    fait += n;
                    progression(fait, total);
                }
                if (total > 0 && fait != total) throw new IOException("téléchargement coupé en route");
            }
        }

        public static void Fichier(string url, string destination, string sha256, Action<long, long> progression, CancellationToken annulation)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(sha256)) throw new Exception("adresse ou empreinte manquante pour " + Path.GetFileName(destination));
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporaire = destination + ".telechargement";
            Chez(url, () => Recevoir(url, temporaire, progression, annulation));
            string obtenu = Nuage.HacherFichier(temporaire);
            if (!string.Equals(obtenu, sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temporaire);
                throw new Exception(Path.GetFileName(destination) + " abîmé pendant le téléchargement (sha256 différent)");
            }
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(temporaire, destination);
        }
    }

    static class Paper
    {
        const string Api = "https://fill.papermc.io/v3/projects/paper";
        public static readonly Regex VersionFinale = new Regex(@"^\d+(\.\d+){1,2}$");

        // Depuis la 1.21 seulement : le Java 25 de l'appli ne fait pas forcément tourner les plus anciennes.
        public static List<string> Versions()
        {
            var groupes = Json.Dico(Web.LireJson(Api), "versions");
            var liste = new List<string>();
            if (groupes != null)
                foreach (var groupe in groupes.Values)
                {
                    var versions = groupe as IEnumerable;
                    if (versions == null) continue;
                    foreach (var v in versions)
                    {
                        string s = v as string;
                        if (s != null && VersionFinale.IsMatch(s) && Comparer(s, Modpacks.Minimum) >= 0) liste.Add(s);
                    }
                }
            liste.Sort((a, b) => Comparer(b, a));
            return liste;
        }

        public static int Comparer(string a, string b)
        {
            var x = a.Split('.').Select(int.Parse).ToArray();
            var y = b.Split('.').Select(int.Parse).ToArray();
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p.CompareTo(q);
            }
            return 0;
        }

        // Pas la plus récente tout court : Geyser met des semaines à la suivre et plante d'ici là (ViaVersion laisse entrer
        // les Minecraft plus récents).
        public static string Conseillee(List<string> versions)
        {
            var duree = Stopwatch.StartNew();   // l'écran de création attend cette réponse : 40 s au plus en tout
            foreach (var v in versions.Take(8))
                for (int essai = 0; essai < 2; essai++)
                {
                    if (duree.Elapsed.TotalSeconds > 8) return null;
                    try
                    {
                        if (LireBuilds(v) != null) return v;
                        break;
                    }
                    catch (Exception ex) { Program.JournalFichier("[Appli] Builds de Paper " + v + " pas lus : " + ex.Message); }
                }
            return null;
        }

        public static string[] Build(string version)
        {
            var v = Web.LireJson(Api + "/versions/" + version);
            long javaMin = Json.Nombre(Json.Dico(Json.Dico(Json.Dico(v, "version"), "java"), "version"), "minimum");
            if (javaMin > 25) throw new Exception("Minecraft " + version + " demande Java " + javaMin + ", l'appli a Java 25");
            var b = Web.LireJson(Api + "/versions/" + version + "/builds/latest");
            var jar = Json.Dico(Json.Dico(b, "downloads"), "server:default");
            return new[] { Json.Texte(jar, "url"), Json.Texte(Json.Dico(jar, "checksums"), "sha256"), Json.Texte(b, "id"), Json.Texte(b, "channel") };
        }

        // Jamais une autre version (le monde n'est pas converti). Seul un server.jar reconnu comme un build plus ancien
        // est remplacé : ni un alpha mis à la main, ni un autre logiciel ; ni « test » ni un serveur marqué Plugins.Garder.
        public class DernierBuild
        {
            public Plugins.AFaire Jar;        // null : pas de build stable, ou Fill injoignable
            public List<string> Suite;        // sha256 des builds de la version, du premier à celui-là
            public List<DateTime> Sorties;
            public DateTime Lu;
        }

        static readonly Dictionary<string, DernierBuild> derniers = new Dictionary<string, DernierBuild>();
        static readonly object verrou = new object();

        // Un échec est retenu aussi (Jar null) : pas de nouvel essai avant la vérification de l'heure suivante (Relire).
        public static DernierBuild Lire(string version)
        {
            DernierBuild d;
            try { d = LireBuilds(version); }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] Dernier build de Paper " + version + " pas lu : " + ex.Message);
                d = null;
            }
            if (d == null) d = new DernierBuild { Lu = DateTime.Now };
            lock (verrou) derniers[version] = d;
            return d;
        }

        static DernierBuild LireBuilds(string version)
        {
            var builds = Json.Serialiseur.DeserializeObject(Web.Texte(Api + "/versions/" + version + "/builds", 5000));
            Dictionary<string, object> stable = null;
            var tous = new List<Dictionary<string, object>>();
            foreach (var x in Val.Liste(builds))
            {
                var b = x as Dictionary<string, object>;
                if (b == null) continue;
                tous.Add(b);
                if (Json.Texte(b, "channel") == "STABLE" && (stable == null || Val.Entier(b, "id") > Val.Entier(stable, "id"))) stable = b;
            }
            if (stable == null) return null;
            Func<Dictionary<string, object>, string> sha = b => (Json.Texte(Json.Dico(Json.Dico(Json.Dico(b, "downloads"), "server:default"), "checksums"), "sha256") ?? "").ToLowerInvariant();
            var jar = Json.Dico(Json.Dico(stable, "downloads"), "server:default");
            var suite = tous.Where(b => Val.Entier(b, "id") <= Val.Entier(stable, "id")).OrderBy(b => Val.Entier(b, "id")).ToList();
            var d = new DernierBuild
            {
                Jar = new Plugins.AFaire
                {
                    Nom = "Paper " + version + " build " + Val.Entier(stable, "id"),
                    Url = Json.Texte(jar, "url"),
                    Sha256 = sha(stable),
                    Fichier = "server.jar"
                },
                Suite = suite.Select(sha).ToList(),
                Sorties = suite.Select(b => { DateTime t; DateTime.TryParse(Json.Texte(b, "time"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out t); return t; }).ToList(),
                Lu = DateTime.Now
            };
            return string.IsNullOrEmpty(d.Jar.Url) || d.Jar.Sha256.Length != 64 ? null : d;
        }

        public static string Retrouver(string version, string sha256, string destination, CancellationToken annulation)
        {
            foreach (var b in Val.Liste(Json.Serialiseur.DeserializeObject(Web.Texte(Api + "/versions/" + version + "/builds"))).OfType<Dictionary<string, object>>())
            {
                var jar = Json.Dico(Json.Dico(b, "downloads"), "server:default");
                if (!string.Equals(Json.Texte(Json.Dico(jar, "checksums"), "sha256"), sha256, StringComparison.OrdinalIgnoreCase)) continue;
                Web.Fichier(Json.Texte(jar, "url"), destination, sha256, (f, t) => { }, annulation);
                return destination;
            }
            var d = LireBuilds(version);
            if (d == null) throw new Exception("Paper n'a pas de build stable pour Minecraft " + version);
            Web.Fichier(d.Jar.Url, destination, d.Jar.Sha256, (f, t) => { }, annulation);
            return destination;
        }

        public static Plugins.AFaire MiseAJour(string dossier)
        {
            string version = PreGeneration.VersionPaper(dossier);
            if (version == null || !VersionFinale.IsMatch(version)) return null;
            DernierBuild d;
            lock (verrou) derniers.TryGetValue(version, out d);
            if (d == null) d = Lire(version);
            if (d.Jar == null) return null;
            int ici = d.Suite.IndexOf(Empreinte(dossier));
            return ici >= 0 && ici < d.Suite.Count - 1 ? d.Jar : null;
        }

        static readonly Dictionary<string, string> empreintes = new Dictionary<string, string>();

        public static string Empreinte(string dossier)
        {
            var jar = new FileInfo(Path.Combine(dossier, "server.jar"));
            if (!jar.Exists) return "";
            string cle = jar.FullName + "|" + jar.Length + "|" + jar.LastWriteTimeUtc.Ticks, h;
            lock (empreintes) if (empreintes.TryGetValue(cle, out h)) return h;
            h = Nuage.HacherFichier(jar.FullName).ToLowerInvariant();
            lock (empreintes) empreintes[cle] = h;
            return h;
        }

        // null : PaperMC pas lu.
        public static bool? Convient(string dossier, string build)
        {
            DernierBuild d;
            lock (verrou) derniers.TryGetValue(PreGeneration.VersionPaper(dossier) ?? "", out d);
            string h = Empreinte(dossier);
            if (h == build) return true;
            if (d == null || d.Jar == null) return null;
            int ici = d.Suite.IndexOf(h);
            return ici >= 0 && d.Suite.IndexOf(build) > ici;
        }

        public static double HeuresDeRetard(string dossier)
        {
            DernierBuild d;
            lock (verrou) d = derniers[PreGeneration.VersionPaper(dossier)];
            return (DateTime.UtcNow - d.Sorties[d.Suite.IndexOf(Empreinte(dossier)) + 1]).TotalHours;
        }

        public static void Relire()
        {
            List<string> versions;
            lock (verrou) versions = derniers.Where(p => DateTime.Now - p.Value.Lu > TimeSpan.FromMinutes(50)).Select(p => p.Key).ToList();
            foreach (var v in versions) Lire(v);
            try { Menage(); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Réserve de Paper pas rangée : " + ex.Message); }
        }

        // À part de la réserve des plugins, dont le ménage ne sait pas quels builds de Paper servent encore.
        public static string Reserve { get { return Path.Combine(Chemins.Cache, "paper"); } }

        public static void Menage()
        {
            if (!Directory.Exists(Reserve)) return;
            HashSet<string> gardes;
            lock (verrou) gardes = new HashSet<string>(derniers.Values.Where(d => d.Jar != null).Select(d => d.Jar.Sha256 + ".jar"));
            foreach (var f in Directory.GetFiles(Reserve))
                if (!gardes.Contains(Path.GetFileName(f).ToLowerInvariant()) && DateTime.Now - File.GetLastWriteTime(f) > TimeSpan.FromDays(7))
                    try { File.Delete(f); } catch { }
        }
    }

    // Tout est vérifié ici : rien de ce qui vient de la page n'entre tel quel dans server.properties ni dans la console.
    class ReglagesServeur
    {
        public string Mode = "survival", Difficulte = "normal", TypeMonde = "normal", Graine = "", Description = "", Sol = "classic_flat";
        public bool Hardcore, Structures = true, Pvp = true, GarderInventaire, ListeBlanche,
            Monstres = true, Nether = true, Phantoms = true, BlocsCommande, Vol, JourFixe, BeauTemps;
        public int JoueursMax = 20, DistanceVue = 10, DistanceSimulation = Performances.Simulation, ProtectionSpawn = 0, Sommeil = 100;
        public List<string> Operateurs = new List<string>(), Autorises = new List<string>();

        static readonly Regex Pseudo = new Regex("^[A-Za-z0-9_]{3,16}$");

        // Sols d'un monde plat, copiés du jeu (flat_level_generator_preset) ; sans rien, il fait de l'herbe.
        static readonly Dictionary<string, string> Sols = new Dictionary<string, string>
        {
            { "classic_flat", null },
            { "desert", Plat("desert", true, "\"minecraft:villages\",\"minecraft:desert_pyramids\",\"minecraft:mineshafts\",\"minecraft:strongholds\"", "bedrock", 1, "stone", 3, "sandstone", 52, "sand", 8) },
            { "snowy_kingdom", Plat("snowy_plains", false, "\"minecraft:villages\",\"minecraft:igloos\"", "bedrock", 1, "stone", 59, "dirt", 3, "grass_block", 1, "snow", 1) },
            { "redstone_ready", Plat("desert", false, "", "bedrock", 1, "stone", 3, "sandstone", 116) },
            { "the_void", Plat("the_void", true, "", "air", 1) }
        };

        static string Plat(string biome, bool decor, string structures, params object[] couches)
        {
            var l = new List<string>();
            for (int i = 0; i < couches.Length; i += 2) l.Add("{\"block\":\"minecraft:" + couches[i] + "\",\"height\":" + couches[i + 1] + "}");
            return "{\"biome\":\"minecraft:" + biome + "\",\"features\":" + Bool(decor) + ",\"lakes\":false,\"layers\":[" + string.Join(",", l) + "],\"structure_overrides\":[" + structures + "]}";
        }

        public static ReglagesServeur Depuis(Dictionary<string, object> d)
        {
            var r = new ReglagesServeur();
            if (d == null) return r;
            r.Mode = Choix(d, "mode", r.Mode, "survival", "creative", "adventure", "spectator");
            r.Difficulte = Choix(d, "difficulte", r.Difficulte, "peaceful", "easy", "normal", "hard");
            r.TypeMonde = Choix(d, "typeMonde", r.TypeMonde, "normal", "flat", "amplified", "large_biomes");
            r.Sol = Choix(d, "sol", r.Sol, Sols.Keys.ToArray());
            r.Graine = Texte(d, "graine", 64);
            r.Description = Texte(d, "description", 100);
            r.Hardcore = Oui(d, "hardcore", r.Hardcore);
            if (r.Hardcore) r.Difficulte = "hard";
            r.Structures = Oui(d, "structures", r.Structures);
            r.Pvp = Oui(d, "pvp", r.Pvp);
            r.GarderInventaire = Oui(d, "garderInventaire", r.GarderInventaire);
            r.ListeBlanche = Oui(d, "listeBlanche", r.ListeBlanche);
            r.Monstres = Oui(d, "monstres", r.Monstres);
            r.Nether = Oui(d, "nether", r.Nether);
            r.Phantoms = Oui(d, "phantoms", r.Phantoms);
            r.BlocsCommande = Oui(d, "blocsCommande", r.BlocsCommande);
            r.Vol = Oui(d, "vol", r.Vol);
            r.JourFixe = Oui(d, "jourFixe", r.JourFixe);
            r.BeauTemps = Oui(d, "beauTemps", r.BeauTemps);
            r.JoueursMax = Entier(d, "joueursMax", r.JoueursMax, 1, 200);
            r.DistanceVue = Entier(d, "distanceVue", r.DistanceVue, 3, 32);
            r.DistanceSimulation = Entier(d, "distanceSimulation", r.DistanceSimulation, 3, 32);
            r.ProtectionSpawn = Entier(d, "protectionSpawn", r.ProtectionSpawn, 0, 64);
            r.Sommeil = Entier(d, "sommeil", r.Sommeil, 0, 100);
            r.Operateurs = Pseudos(d, "operateurs");
            r.Autorises = Pseudos(d, "autorises");
            return r;
        }

        static string Choix(Dictionary<string, object> d, string cle, string defaut, params string[] valeurs)
        {
            string v = Json.Texte(d, cle);
            return v != null && valeurs.Contains(v) ? v : defaut;
        }

        static string Texte(Dictionary<string, object> d, string cle, int max)
        {
            string v = (Json.Texte(d, cle) ?? "").Trim();
            return v.Length > max ? v.Substring(0, max) : v;
        }

        static bool Oui(Dictionary<string, object> d, string cle, bool defaut)
        {
            string v = Json.Texte(d, cle);
            return v == null ? defaut : string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        }

        static int Entier(Dictionary<string, object> d, string cle, int defaut, int min, int max)
        {
            int n;
            return int.TryParse(Json.Texte(d, cle), out n) ? Math.Max(min, Math.Min(max, n)) : defaut;
        }

        static List<string> Pseudos(Dictionary<string, object> d, string cle)
        {
            object v;
            IEnumerable<string> brut = d.TryGetValue(cle, out v) && v is string
                ? (IEnumerable<string>)((string)v).Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                : Json.Textes(d, cle);
            return brut.Select(x => x.Trim()).Where(x => Pseudo.IsMatch(x))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        }

        static string Bool(bool b) { return b ? "true" : "false"; }

        // Depuis Minecraft 1.21.9, pvp, blocs de commande, monstres et Nether sont des règles de
        // jeu, plus des lignes de server.properties.
        static bool ReglesDepuis1219(string version) { return Paper.Comparer(version, "1.21.9") >= 0; }

        public string Proprietes(string nomServeur, string version)
        {
            var lignes = new List<string>
            {
                "motd=" + Creation.Propriete(Description.Length > 0 ? Description : nomServeur),
                "gamemode=" + Mode, "difficulty=" + Difficulte, "hardcore=" + Bool(Hardcore),
                "level-type=minecraft\\:" + TypeMonde, "level-seed=" + Creation.Propriete(Graine),
                "generate-structures=" + Bool(Structures), "max-players=" + JoueursMax,
                "white-list=" + Bool(ListeBlanche), "enforce-whitelist=" + Bool(ListeBlanche),
                "view-distance=" + DistanceVue, "simulation-distance=" + DistanceSimulation,
                "spawn-protection=" + ProtectionSpawn, "allow-flight=" + Bool(Vol)
            };
            if (TypeMonde == "flat" && Sols[Sol] != null) lignes.Add("generator-settings=" + Creation.Propriete(Sols[Sol]));
            if (!ReglesDepuis1219(version))
                lignes.AddRange(new[]
                {
                    "pvp=" + Bool(Pvp), "enable-command-block=" + Bool(BlocsCommande),
                    "spawn-monsters=" + Bool(Monstres), "allow-nether=" + Bool(Nether)
                });
            return string.Join("\n", lignes) + "\n";
        }

        // snake_case depuis 1.21.11. Les quatre de 1.21.9 sont toujours données : leur défaut n'est pas celui de
        // server.properties.
        public List<string[]> Regles(string version)
        {
            bool snake = Paper.Comparer(version, "1.21.11") >= 0;
            var r = new List<string[]>();
            Action<string, string, string> regle = (nom, ancienNom, valeur) => r.Add(new[] { snake ? nom : ancienNom, valeur });
            if (ReglesDepuis1219(version))
            {
                regle("pvp", "pvp", Bool(Pvp));
                regle("command_blocks_work", "commandBlocksEnabled", Bool(BlocsCommande));
                regle("spawn_monsters", "spawnMonsters", Bool(Monstres));
                regle("allow_entering_nether_using_portals", "allowEnteringNetherUsingPortals", Bool(Nether));
            }
            if (GarderInventaire) regle("keep_inventory", "keepInventory", "true");
            if (JourFixe) regle("advance_time", "doDaylightCycle", "false");
            if (BeauTemps) regle("advance_weather", "doWeatherCycle", "false");
            if (!Phantoms) regle("spawn_phantoms", "doInsomnia", "false");
            if (Sommeil != 100) regle("players_sleeping_percentage", "playersSleepingPercentage", Sommeil.ToString());
            return r;
        }
    }

    class Creation
    {
        public string Id, Nom, Version;
        public string Jeu;
        public string SourcePalworld;
        public string MondePalworld;
        public string SourceMinecraft;
        string origine;                                        // … son empreinte, gardée au registre : le même monde n'est pas importé deux fois
        public bool Joignable;
        public bool Bedrock = true;
        public List<ModeFun> Modes = new List<ModeFun>();
        public string ModpackProjet, ModpackVersion;
        public string Domaine;                                 // null : celui des réglages
        public string Adresse { get { return Domaine != null ? Id + "." + Domaine : Instance.Adresse(Id); } }
        public ReglagesServeur Reglages = new ReglagesServeur();
        public Dictionary<string, object> ReglagesPartie;      // null : ceux du jeu
        public readonly List<string> Remarques = new List<string>();
        public string Code;
        public Action<string, string, long, long> Etape;       // étape, texte, fait, total
        public CancellationToken Annulation;
        public Action<ConversionCoop, Dictionary<string, object>> Conversion;

        public const int PortLocal = 25005;   // Le même pour tous : un PC n'héberge qu'un serveur à la fois.
        public static readonly Regex IdValide = new Regex(@"^[a-z0-9]([a-z0-9-]{0,30}[a-z0-9])?\z");

        // Identifiant de serveur donné par un cloud : il nomme des dossiers de ce PC. Null s'il n'a pas la bonne forme.
        public static string IdRecu(Dictionary<string, object> d)
        {
            string id = Json.Texte(d, "id");
            return id != null && IdValide.IsMatch(id) ? id : null;
        }

        public bool Palworld { get { return Jeu == "palworld"; } }
        public bool Pvp;

        string Dossier { get { return Path.Combine(Chemins.Serveurs, Id); } }

        public Dictionary<string, object> Lancer()
        {
            if (Admin.Cle == null) throw new Exception("seul l'admin peut créer un serveur");
            if (!IdValide.IsMatch(Id ?? "") || Id.Length < 2)
                throw new Exception("adresse invalide : lettres minuscules, chiffres et tirets");
            if (!Palworld && ModpackVersion == null && !Paper.VersionFinale.IsMatch(Version ?? "")) throw new Exception("version de Minecraft invalide");
            if (Directory.Exists(Dossier) && Directory.EnumerateFileSystemEntries(Dossier).Any())
                throw new Exception("le dossier serveurs\\" + Id + " existe déjà sur ce PC");
            if (Palworld) return CreerPalworld();

            Modpack pack = null;
            ContenuPack contenu = null;
            try
            {
                if (ModpackVersion != null)
                {
                    Etape("telechargement", "Recherche du modpack…", 0, 0);
                    pack = Modpacks.Lire(ModpackProjet, ModpackVersion);
                    contenu = new ContenuPack(pack.Telecharger((fait, total) => Etape("telechargement", pack.Titre + "…", fait, total), Annulation));
                    Version = contenu.Minecraft;
                    Bedrock = false;
                    SourceMinecraft = null;
                    Modes.Clear();
                }
                return LancerMinecraft(pack, contenu);
            }
            finally { if (contenu != null) contenu.Dispose(); }
        }

        Dictionary<string, object> LancerMinecraft(Modpack pack, ContenuPack contenu)
        {
            ListeMods mods = null;
            if (Pvp) { Bedrock = false; SourceMinecraft = null; Modes.Clear(); }
            Etape("verif", SourceMinecraft != null ? "Vérification du monde et de l'adresse…" : "Vérification du nom et de l'adresse…", 0, 0);
            if (SourceMinecraft != null)
            {
                var monde = MondesSolo.Verifier(SourceMinecraft, Version, Annulation);
                SourceMinecraft = Json.Texte(monde, "chemin");
                origine = Json.Texte(monde, "origine");
                MondesSolo.Regler(SourceMinecraft, Reglages);
            }
            var corps = Corps();
            corps["essai"] = true;
            var essai = Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, "");
            Verifier(essai);
            if (pack != null && !Json.Vrai(essai.Donnees, "modpacks")) throw new Exception("le cloud n'est pas encore prêt pour les modpacks");

            string temp = Dossier + ".creation";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                if (Pvp) PreparerPvp(temp);
                else if (pack != null)
                {
                    Preparer(temp);
                    mods = Modpacks.Installer(temp, pack, contenu, (texte, fait, total) => Etape("telechargement", texte, fait, total), Annulation);
                    Java21.Preparer(mods, (texte, fait, total) => Etape("telechargement", texte, fait, total), Annulation);
                    if (Logiciels.AInstaller(temp, mods))
                    {
                        Etape("telechargement", "Installation de NeoForge…", 0, 0);
                        Logiciels.Installer(temp, mods, Annulation);
                    }
                }
                else
                {
                    Telecharger(temp);
                    Preparer(temp);
                }
                if (SourceMinecraft == null && Modes.Count > 0) Modrinth.PoserModes(temp, Version, Modes, (texte, fait, total) => Etape("telechargement", texte, fait, total), Annulation);
                if (SourceMinecraft != null)
                    MondesSolo.Copier(SourceMinecraft, temp, (fait, total) => Etape("lancement", "Copie du monde (l'original n'est pas touché)…", fait, total), Annulation);
                PremierLancement(temp, mods);
                if (mods == null) ReglerGeyser(temp, null);
            }
            catch
            {
                try { Directory.Delete(temp, true); }
                catch { }
                throw;
            }

            Etape("enregistrement", "Enregistrement du serveur…", 0, 0);
            corps = Corps();
            foreach (var vieux in new[] { "logs", "crash-reports" })
            {
                try { Directory.Delete(Path.Combine(temp, vieux), true); }
                catch { }
            }
            ReponseNuage r = null;
            PlacerPuisEnregistrer(temp, Dossier, () =>
            {
                r = Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, "");
                Verifier(r);
            });
            Code = Json.Texte(r.Donnees, "code");
            if (Joignable && string.IsNullOrEmpty(Json.Texte(r.Donnees, "relais")))
                Remarques.Add("le cloud ne lui a pas donné d'adresse. Dans Cloudex, « Lui donner une adresse » le rattrape");
            return r.Donnees;
        }

        // Le dossier prend sa place avant l'enregistrement : sinon un déplacement raté rendrait le serveur impossible à recréer.
        // Si l'enregistrement échoue, le dossier retourne de côté.
        public static void PlacerPuisEnregistrer(string temp, string dossier, Action enregistrer)
        {
            MettreEnPlace(temp, dossier);
            try { enregistrer(); }
            catch
            {
                try { Directory.Move(dossier, temp); }
                catch { }
                throw;
            }
        }

        // Un antivirus ou une fenêtre de l'Explorateur peut tenir un fichier un instant : cinq essais.
        static void MettreEnPlace(string temp, string dossier)
        {
            for (int essai = 1; ; essai++)
            {
                string raison = null;
                try
                {
                    if (Directory.Exists(dossier)) Directory.Delete(dossier, false);   // vide (vérifié au début de Lancer)
                    Directory.Move(temp, dossier);
                    return;
                }
                catch (IOException ex) { raison = ex.Message; }
                catch (UnauthorizedAccessException ex) { raison = ex.Message; }
                if (essai >= 5)
                    throw new Exception("le dossier serveurs\\" + Path.GetFileName(dossier) + " n'a pas pu être mis en place ("
                        + raison + "). Ferme ce qui l'utilise et recommence, rien n'a été enregistré");
                Thread.Sleep(500);
            }
        }

        Dictionary<string, object> CreerPalworld()
        {
            Joignable = true;
            string compteSteam = null;
            var partie = new Dictionary<string, object>();
            if (SourcePalworld == null && ReglagesPartie != null && !ReglagesPalworld.Verifier(ReglagesPartie, partie)) throw new Exception("réglage hors des limites");
            Etape("verif", "Vérification du nom et de l'adresse…", 0, 0);
            if (SourcePalworld != null)
            {
                var monde = global::Cloudex.Palworld.DecrireMonde(SourcePalworld);
                if (monde == null) throw new Exception("pas de monde Palworld (Level.sav) dans " + SourcePalworld);
                if (Json.Vrai(monde, "coop"))
                {
                    compteSteam = Json.Texte(monde, "steam");
                    if (compteSteam == null)
                        throw new Exception("le compte Steam de l'hôte est inconnu. Choisis la partie dans son dossier d'origine, SaveGames\\<compte Steam>");
                }
                MondePalworld = Json.Texte(monde, "monde");
            }
            // Un monde sans identifiant valable (dossier renommé) en reçoit un neuf : seule la carte
            // découverte des joueurs, rangée sous l'ancien nom, ne suivrait pas.
            if (MondePalworld == null) MondePalworld = Guid.NewGuid().ToString("N").ToUpperInvariant();
            var corps = Corps();
            corps["essai"] = true;
            Verifier(Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));

            Etape("telechargement", global::Cloudex.Palworld.Installe() ? "Mise à jour du serveur dédié Palworld…" : "Installation du serveur dédié Palworld (plusieurs Go)…", 0, 0);
            global::Cloudex.Palworld.Installer(Program.JournalFichier, (texte, fait, total) => { if (texte != null) Etape("telechargement", texte, fait, total); });
            Annulation.ThrowIfCancellationRequested();

            string temp = Dossier + ".creation";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            try
            {
                if (SourcePalworld != null)
                {
                    Etape("lancement", "Copie du monde (l'original n'est pas touché)…", 0, 0);
                    global::Cloudex.Palworld.Importer(SourcePalworld, temp);
                    if (compteSteam != null)
                    {
                        Etape("lancement", "Reprise du personnage de l'hôte, de ses pals et de sa guilde…", 0, 0);
                        var conversion = new ConversionCoop(temp, compteSteam);
                        conversion.Lancer(m => Conversion(conversion, m), Annulation);
                    }
                }
                else
                {
                    Etape("lancement", "Premier lancement du serveur dédié (création du monde)…", 0, 0);
                    global::Cloudex.Palworld.PremierLancement(temp, MondePalworld, Nom, t => { }, Annulation);
                    if (partie.Count > 0) File.WriteAllBytes(Path.Combine(temp, ReglagesPalworld.Fichier), ReglagesPalworld.Avec(null, partie));
                }
                if (!File.Exists(Path.Combine(temp, "Level.sav"))) throw new Exception("pas de Level.sav dans le monde créé");
            }
            catch
            {
                try { Directory.Delete(temp, true); }
                catch { }
                throw;
            }

            Etape("enregistrement", "Enregistrement du serveur…", 0, 0);
            try { Directory.Delete(Path.Combine(temp, "backup"), true); }
            catch { }
            ReponseNuage r = null;
            PlacerPuisEnregistrer(temp, Dossier, () =>
            {
                r = Nuage.Appeler("POST", "/admin/serveur", Corps(), null, Admin.Cle, 30000, "");
                Verifier(r);
            });
            Code = Json.Texte(r.Donnees, "code");
            if (string.IsNullOrEmpty(Json.Texte(r.Donnees, "relais")))
                Remarques.Add("le cloud ne lui a pas donné d'adresse, on ne pourra pas le rejoindre tant qu'il n'en a pas");
            return r.Donnees;
        }

        Dictionary<string, object> Corps()
        {
            var corps = new Dictionary<string, object> { { "id", Id }, { "nom", Nom }, { "nouveau", true }, { "adresses", new Dictionary<string, object>() } };
            if (Palworld)
            {
                corps["jeu"] = "palworld";
                corps["palworld"] = new Dictionary<string, object> { { "monde", MondePalworld } };
            }
            if (origine != null) corps["origine"] = origine;
            if (!Bedrock && !Palworld) corps["bedrock"] = false;
            else if (bedrockPlusTard) corps["bedrock"] = true;
            if (Pvp) corps["genre"] = ServeurPvp.Genre;
            if (Joignable) corps["dns"] = Id;
            if (Joignable && Domaine != null) corps["domaine"] = Domaine;
            if (Joignable) corps["relais"] = "libre";
            return corps;
        }

        public static void Verifier(ReponseNuage r)
        {
            if (r.Ok) return;
            string erreur = Json.Texte(r.Donnees, "erreur");
            switch (erreur)
            {
                case "deja-adresse": throw new Exception("ce serveur a déjà une adresse");
                case "relais-plein": throw new Exception("plus aucune adresse libre. Rouvre la fenêtre pour voir ce qui reste");
                case "route": throw new Exception("ton cloud n'est pas à jour. Redéploie-le (worker\\deployer.ps1)");
                case "absent": throw new Exception("ce serveur n'existe plus");
                case "monde-pris": throw new Exception("ce monde est déjà ton serveur « " + Json.Texte(r.Donnees, "nom") + " »");
                case "existe": throw new Exception("un serveur porte déjà cette adresse");
                case "dns-pris": throw new Exception(Json.Texte(r.Donnees, "nom") + " est déjà utilisé. Choisis une autre adresse");
                case "sous-domaine": case "id": throw new Exception("cette adresse est réservée ou invalide");
                case "dns": throw new Exception("l'adresse n'a pas pu être vérifiée : " + Json.Texte(r.Donnees, "detail"));
                case "domaine": throw new Exception("ce domaine ne peut pas servir d'adresse");
                case "jeton-dns": if (Connexion.Installation != null) throw new Exception("choisis d'abord un domaine pour l'adresse du serveur");
                    throw new Exception("ton cloud n'a pas de jeton DNS Cloudflare (secret CF_DNS)");
                case "nom": throw new Exception("il faut un nom au serveur");
                case "jeu": throw new Exception("ton cloud ne connaît pas ce jeu. Redéploie-le (worker\\deployer.ps1)");
                case "monde": throw new Exception("identifiant du monde Palworld invalide");
                case "admin": throw new Exception("la clé d'admin de ce PC est refusée");
                default: throw new Exception("le cloud refuse : " + (erreur ?? r.Code.ToString()));
            }
        }

        void Insister(Action action)
        {
            Nuage.Reessayer(() =>
            {
                Annulation.ThrowIfCancellationRequested();
                try { action(); }
                catch (Exception ex)
                {
                    if (ex is WebException || ex is IOException) Program.JournalFichier("[Appli] Création, téléchargement raté : " + ex.Message);
                    throw;
                }
            });
        }

        void Telecharger(string temp)
        {
            Etape("telechargement", "Recherche de Paper " + Version + " et des plugins…", 0, 0);
            var liste = new List<Plugins.AFaire>();
            string[] paper = null;
            Insister(() => paper = Paper.Build(Version));
            liste.Add(new Plugins.AFaire { Nom = "Paper " + Version + " build " + paper[2] + (paper[3] == "STABLE" ? "" : " (" + paper[3] + ")"), Url = paper[0], Sha256 = paper[1], Fichier = "server.jar" });
            var plugins = ChercherPlugins(f => Bedrock || !(Plugins.DeBedrock(f) || f == Consoles.Fichier));
            liste.AddRange(plugins.Where(p => p.Fichier != PreGeneration.Plugin || (p.VersionsPaper != null && p.VersionsPaper.Contains(Version))));
            var manquants = new List<string>(plugins.Muets);
            for (int i = 0; i < liste.Count; i++)
            {
                var f = liste[i];
                string texte = (i + 1) + "/" + liste.Count + " : " + f.Nom + "…";
                if (f.Fichier == "server.jar") Insister(() => Web.Fichier(f.Url, Path.Combine(temp, f.Fichier), f.Sha256, (fait, total) => Etape("telechargement", texte, fait, total), Annulation));
                else if (!PrendrePlugin(temp, f, texte)) manquants.Add(f.Fichier);
            }
            RemettreAPlusTard(temp, manquants);
        }

        Plugins.Releve ChercherPlugins(Func<string, bool> voulu)
        {
            var r = Plugins.Demander(voulu);
            Annulation.ThrowIfCancellationRequested();
            if (r.Muets.Count == 0) return r;
            var suite = Plugins.Demander(f => r.Muets.Contains(f));
            Annulation.ThrowIfCancellationRequested();
            suite.InsertRange(0, r);
            return suite;
        }

        readonly HashSet<string> sitesEnPanne = new HashSet<string>();

        bool PrendrePlugin(string temp, Plugins.AFaire p, string texte)
        {
            string chemin = Path.Combine(temp, p.Fichier), site = null;
            for (int essai = 1; ; essai++)
                try
                {
                    site = new Uri(p.Url ?? "").Host;
                    if (sitesEnPanne.Contains(site)) return false;
                    Web.Fichier(p.Url, chemin, p.Sha256, (fait, total) => Etape("telechargement", texte, fait, total), Annulation);
                    return true;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    Program.JournalFichier("[Appli] Création, " + p.Nom + " pas téléchargé : " + ex.Message);
                    try { File.Delete(chemin + ".telechargement"); } catch { }
                    if (essai < 2) continue;
                    if (site != null) sitesEnPanne.Add(site);
                    return false;
                }
        }

        bool bedrockPlusTard;   // … noté au registre : Plugins.ReglerBedrock les met dès que leur site répond

        void RemettreAPlusTard(string temp, List<string> manquants)
        {
            if (manquants.Any(Plugins.DeBedrock))
            {
                bedrockPlusTard = true;
                Plugins.RetirerBedrock(temp);
                Remarques.Add(Plugins.SansBedrockEnPanne);
            }
            var via = manquants.Where(Plugins.DeVia).ToList();
            Plugins.NoterAAjouter(temp, via);
            if (via.Contains(@"plugins\ViaVersion.jar")) Remarques.Add(Plugins.SansVia(Version));
        }

        void PreparerPvp(string temp)
        {
            Etape("telechargement", "Recherche du serveur PvP…", 0, 0);
            var plugins = ChercherPlugins(f => f == @"plugins\ViaVersion.jar");
            AccepterEula(temp);
            Insister(() => ServeurPvp.Installer(temp, Nom, (texte, fait, total) => Etape("telechargement", texte, fait, total), Annulation));
            RemettreAPlusTard(temp, plugins.Muets.Concat(plugins.Where(p => !PrendrePlugin(temp, p, p.Nom + "…")).Select(p => p.Fichier)).ToList());
            Performances.MarquerSimulation(temp);
        }

        static void AccepterEula(string temp)
        {
            File.WriteAllText(Path.Combine(temp, "eula.txt"),
                "# EULA de Minecraft (https://aka.ms/MinecraftEULA) acceptée par l'admin en créant le serveur.\neula=true\n");
        }

        void Preparer(string temp)
        {
            AccepterEula(temp);
            // N'écoute que sur ce PC ; l'appli ouvre le réseau au lancement si les joueurs peuvent entrer (Direct.cs).
            File.WriteAllText(Path.Combine(temp, "server.properties"),
                "server-ip=127.0.0.1\nserver-port=" + PortLocal + "\nenable-query=false\nenable-rcon=false\n" +
                Reglages.Proprietes(Nom, Version), new UTF8Encoding(false));
            Performances.MarquerSimulation(temp);
            if (Bedrock) PoserConfigGeyser(temp);
        }

        public static void PoserConfigGeyser(string dossier)
        {
            // Jamais sur toutes les adresses (fenêtre du pare-feu). Premier lancement en RakNet, pour ne pas s'inscrire chez
            // Warden d'ici.
            string geyser = Path.Combine(dossier, @"plugins\Geyser-Spigot");
            Directory.CreateDirectory(geyser);
            File.WriteAllText(Path.Combine(geyser, "config.yml"),
                "bedrock:\n  address: 127.0.0.1\n  clone-remote-port: true\njava:\n  auth-type: floodgate\n", new UTF8Encoding(false));
        }

        // server.properties est lu en ISO-8859-1 : les autres caractères s'écrivent en \uXXXX.
        public static string Propriete(string texte)
        {
            var sb = new StringBuilder();
            foreach (char c in texte)
            {
                if (c == '\\' || c == '\n' || c == '\r') continue;
                if (c < 32 || c > 126) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        void PremierLancement(string temp, ListeMods mods)
        {
            bool importe = SourceMinecraft != null;
            Etape("lancement", mods != null ? "Premier lancement du modpack (quelques minutes)…" : importe ? "Paper ouvre le monde…" : Pvp ? "Premier lancement du serveur (création des cartes)…" : "Premier lancement de Paper (création du monde)…", 0, 0);
            var infos = new ProcessStartInfo(Java21.Pour(mods),
                "-Xms1G -Xmx" + (mods == null ? 2 : FenetrePrincipale.MemoireJavaGo(mods)) + "G -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -Dterminal.jline=false -Dterminal.ansi=false "
                    // Paper laisse 30 s pour couper avant de convertir un monde sans copie : ici, c'est déjà une copie.
                    + (importe ? "-Dpaper.disableMigrationDelay=true " : "")
                    + (mods == null ? "-jar server.jar" : Logiciels.Arguments(mods)) + " --nogui")
            {
                WorkingDirectory = temp,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var pret = new ManualResetEventSlim();
            var dernieres = new Queue<string>();
            var reponses = new List<string>();
            bool sansBedrock = false;
            using (var p = new Process { StartInfo = infos })
            {
                DataReceivedEventHandler lire = (o, a) =>
                {
                    if (a.Data == null) return;
                    lock (dernieres)
                    {
                        dernieres.Enqueue(a.Data);
                        if (dernieres.Count > 6) dernieres.Dequeue();
                        if (pret.IsSet) reponses.Add(a.Data);
                        if (Plugins.GeyserEnPanne(a.Data)) sansBedrock = true;
                    }
                    if (a.Data.Contains("]: Done (")) pret.Set();
                };
                p.OutputDataReceived += lire;
                p.ErrorDataReceived += lire;
                p.Start();
                GroupeProcessus.Rattacher(p);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                var entree = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                // Ligne vide : absorbe un éventuel BOM, sinon « stop » ne serait pas reconnu.
                try { entree.WriteLine(); }
                catch { }
                // Un monde importé peut être à convertir d'abord, sur un disque lent.
                var limite = DateTime.Now.AddMinutes(importe ? 30 : mods != null ? 20 : 5);
                while (!pret.IsSet && !p.HasExited && DateTime.Now < limite && !Annulation.IsCancellationRequested) pret.Wait(500);
                bool ok = pret.IsSet;
                // Les règles de jeu d'un monde importé sont les siennes.
                if (ok && !importe && !Pvp && !p.HasExited && !Annulation.IsCancellationRequested) AppliquerReglages(entree, reponses, dernieres);
                if (!p.HasExited)
                {
                    try { entree.WriteLine("stop"); }
                    catch { }
                }
                if (!p.WaitForExit(120000))
                {
                    try { p.Kill(); }
                    catch { }
                }
                Annulation.ThrowIfCancellationRequested();
                if (!ok)
                {
                    string fin;
                    lock (dernieres) fin = string.Join(" | ", dernieres);
                    if (mods != null)
                    {
                        Program.JournalFichier("[Appli] Le modpack " + mods.Modpack.Titre + " " + mods.Modpack.Numero + " n'a pas démarré : " + fin);
                        throw new Exception("ce modpack ne démarre pas sur un serveur, choisis-en un autre");
                    }
                    throw new Exception((Pvp ? "le serveur" : "Paper") + " n'a pas démarré (" + fin + ")");
                }
                if (sansBedrock) Remarques.Add(Plugins.SansBedrock(Version));
            }
        }

        static readonly Regex ReponseConsole = new Regex(
            "Game ?rule |Unknown dimension|Incorrect argument for command|Unknown or incomplete command|a server operator|Nothing changed|" +
            "That player does not exist|to the whitelist|already whitelisted");

        void AppliquerReglages(StreamWriter entree, List<string> reponses, object verrou)
        {
            var regles = Reglages.Regles(Version);
            var joueurs = Reglages.ListeBlanche
                ? Reglages.Operateurs.Concat(Reglages.Autorises).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>();
            var commandes = new List<string>();
            foreach (var r in regles) commandes.AddRange(ReglagesJeu.Regle(r[0], r[1]));
            foreach (var o in Reglages.Operateurs) commandes.Add("op " + o);
            foreach (var j in joueurs) commandes.Add("whitelist add " + j);
            if (commandes.Count == 0) return;

            // Le jour figé l'est à midi, pas à l'aube où commence un monde neuf.
            if (Reglages.JourFixe)
                try { entree.WriteLine("time set noon"); }
                catch { }
            Etape("lancement", "Réglages du monde : règles du jeu, opérateurs, liste blanche…", 0, 0);
            // Paper traite la console dans l'ordre : tout part d'un coup.
            foreach (var c in commandes)
            {
                try { entree.WriteLine(c); }
                catch { }
            }
            // Paper vérifie les pseudos chez Mojang un par un : on attend tant que les réponses arrivent.
            int recues, avant = -1;
            var calme = DateTime.Now;
            var plafond = DateTime.Now.AddMinutes(5);
            while (DateTime.Now < plafond && !Annulation.IsCancellationRequested)
            {
                lock (verrou) recues = reponses.Count(l => ReponseConsole.IsMatch(l));
                if (recues >= commandes.Count) break;
                if (recues != avant) { avant = recues; calme = DateTime.Now; }
                else if ((DateTime.Now - calme).TotalSeconds > 20) break;
                Thread.Sleep(300);
            }
            string tout;
            lock (verrou) tout = string.Join("\n", reponses);
            foreach (var r in regles)
                if (!Regex.IsMatch(tout, "Game ?rule " + r[0] + " is (now|already) set to:? ?" + r[1]))
                    Remarques.Add("la règle « " + r[0] + " » n'a pas pris. Règle-la en jeu avec /gamerule");
            foreach (var o in Reglages.Operateurs)
                if (!Regex.IsMatch(tout, "Made " + o + " a server operator", RegexOptions.IgnoreCase))
                    Remarques.Add(o + " n'est pas opérateur (pseudo inconnu chez Mojang ?)");
            foreach (var j in joueurs)
                if (!Regex.IsMatch(tout, "Added " + j + " to the whitelist", RegexOptions.IgnoreCase))
                    Remarques.Add(j + " n'est pas dans la liste blanche (pseudo inconnu chez Mojang ?)");
        }

        // annonce : « ip:port » UDP de la box, null garde celle écrite. portBedrock : signalisation TCP (elle ne peut pas
        // partager le port de Java) et jeu UDP ; Warden reste (hybrid) pour qui a l'ancienne adresse.
        // reseau : écoute aussi le réseau de la box, sinon seulement ce PC.
        public static bool ReglerGeyser(string dossier, string annonce, int portBedrock = 0, bool reseau = false)
        {
            string f = Path.Combine(dossier, @"plugins\Geyser-Spigot\config.yml");
            if (!File.Exists(f)) return false;
            string avant = File.ReadAllText(f, Encoding.UTF8);
            var y = new ConfigYaml(avant);
            bool propre = portBedrock > 0;
            y.Regler("bedrock/address", propre && reseau ? "0.0.0.0" : "127.0.0.1");
            y.Regler("bedrock/clone-remote-port", propre ? "false" : "true");
            if (propre) y.Regler("bedrock/port", portBedrock.ToString());
            // Depuis Bedrock 26.60, les clients ne parlent plus que NetherNet.
            y.Regler("bedrock/transport", "nethernet");
            y.Regler("bedrock/webrtc-port", "0");   // NetherNet sur le port du jeu
            // Sans port de l'emplacement, les consoles (Consoles.cs) exigent une signalisation locale (port de Java + 1).
            y.Regler("bedrock/signaling/mode", propre || Consoles.Installee(dossier) ? "hybrid" : "nxs");
            // Sans adresse annoncée, Geyser prendrait par STUN celle de la box sans savoir si le port y est ouvert.
            y.Regler("bedrock/signaling/stun-discovery", "false");
            y.Regler("advanced/nxs/stun-discovery", "false");
            if (annonce != null)
            {
                var liste = annonce.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                // Une seule liste depuis Geyser 2.12.1, sous signaling ; l'ancienne (signaling > nxs)
                // reste pour un Geyser plus vieux.
                y.ReglerListe("bedrock/signaling/advertise-addresses", liste);
                y.ReglerListe("bedrock/signaling/nxs/advertise-addresses", liste);
            }
            string apres = y.Texte();
            if (apres == avant) return false;
            File.WriteAllText(f, apres, new UTF8Encoding(false));
            return true;
        }
    }

    static class Performances
    {
        // Flags d'Aikar sans G1RSetUpdatingPauseIntervalMillis (retiré de Java 25) ni AlwaysPreTouch (prendrait toute la RAM).
        // IgnoreUnrecognizedVMOptions : un réglage retiré par un Java futur n'empêche pas le lancement.
        // Tas petit au départ et rendu au repos (864 Mo au lieu de 2430) ; ZGC et Shenandoah montent à 5 et 6 Go.
        public const string ArgumentsJava = "-XX:+IgnoreUnrecognizedVMOptions -XX:+UseG1GC -XX:+ParallelRefProcEnabled " +
            "-XX:MaxGCPauseMillis=200 -XX:+UnlockExperimentalVMOptions -XX:+DisableExplicitGC -XX:G1NewSizePercent=30 " +
            "-XX:G1MaxNewSizePercent=40 -XX:G1HeapRegionSize=8M -XX:G1ReservePercent=20 -XX:G1HeapWastePercent=5 " +
            "-XX:G1MixedGCCountTarget=4 -XX:InitiatingHeapOccupancyPercent=15 -XX:G1MixedGCLiveThresholdPercent=90 " +
            "-XX:SurvivorRatio=32 -XX:+PerfDisableSharedMem -XX:MaxTenuringThreshold=1 -XX:+UseCompactObjectHeaders " +
            "-XX:MinHeapFreeRatio=10 -XX:MaxHeapFreeRatio=30 -XX:G1PeriodicGCInterval=30000";

        public const int Simulation = 8;

        // Voyage avec le monde : la distance de simulation est déjà choisie ou ramenée, l'appli n'y touche plus.
        public const string Marque = "cloudex-simulation.txt";

        // Pas les perles de l'Ender : une chambre de stase en garde beaucoup au même endroit.
        static readonly string[][] LimitesEntites =
        {
            new[] { "arrow", "16" }, new[] { "experience_orb", "16" }, new[] { "snowball", "8" },
            new[] { "fireball", "8" }, new[] { "small_fireball", "8" }
        };

        // Jamais plus de 32767 : l'âge s'enregistre sur 16 bits (-32768 = objet éternel).
        // Une valeur plus grande mise à la main est gardée.
        public const int DisparitionObjets = 30000;

        // En ticks : 2 min, contre 5 par défaut.
        public const int EcritureMonde = 2400;

        // Les défauts de Paper (100 et 75) font attendre 7,6 s en arrivant (2,6 s ici). Pas sans limite : une connexion ADSL
        // ou 4G sature. Des valeurs mises à la main sont gardées.
        static readonly string[][] DebitTroncons =
        {
            new[] { "chunk-loading-basic/player-max-chunk-send-rate", "75", "300" },
            new[] { "chunk-loading-basic/player-max-chunk-load-rate", "100", "400" }
        };

        static bool ReglerTroncons(ConfigYaml y)
        {
            bool change = false;
            foreach (var d in DebitTroncons)
            {
                double v;
                if (!double.TryParse(y.Valeur(d[0]) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)
                    || v != double.Parse(d[1])) continue;
                y.Regler(d[0], d[2] + ".0");
                change = true;
            }
            return change;
        }

        static readonly string[] NosPlugins = { "geyser", "floodgate", "viaversion", "viabackwards", "viarewind", "chunky" };

        static bool SeulementNosPlugins(string dossier)
        {
            string plugins = Path.Combine(dossier, "plugins");
            if (!Directory.Exists(plugins)) return true;
            return Directory.GetFiles(plugins, "*.jar").Select(f => Path.GetFileName(f).ToLowerInvariant())
                .All(n => NosPlugins.Any(p => n.StartsWith(p)));
        }

        public static void MarquerSimulation(string dossier)
        {
            File.WriteAllText(Path.Combine(dossier, Marque),
                "Distance de simulation réglée par Cloudex (" + DateTime.Now.ToString("yyyy-MM-dd") + ") ; l'appli n'y touche plus.\n",
                new UTF8Encoding(false));
        }

        // Une clé absente (autre version de Paper) n'est pas ajoutée.
        static bool ReglerEntites(ConfigYaml y, string disparition, string activation, List<string> faits)
        {
            bool change = false;
            int actuel;
            string v = y.Valeur(disparition);
            if (v != null && (!int.TryParse(v, out actuel) || actuel < DisparitionObjets || actuel > 32767))
            {
                y.Regler(disparition, DisparitionObjets.ToString());
                change = true;
                faits.Add("objets au sol gardés " + (DisparitionObjets / 1200) + " min au lieu de " +
                    (int.TryParse(v, out actuel) && actuel > 0 ? Math.Round(actuel / 1200.0, 1) + " min" : v));
            }
            // 0 = toujours actifs : avec le défaut de Paper (32 blocs), les fermes s'arrêtent loin des joueurs.
            foreach (var type in new[] { "villagers", "animals" })
            {
                string a = y.Valeur(activation + type);
                if (a != null && (!int.TryParse(a, out actuel) || actuel > 0))
                {
                    y.Regler(activation + type, "0");
                    change = true;
                    faits.Add((type == "villagers" ? "villageois" : "animaux") + " actifs partout où le serveur simule (au lieu de " + a + " blocs)");
                }
            }
            return change;
        }

        // Les options de Paper n'existent qu'après son premier lancement (config\paper-world-defaults.yml).
        public static List<string> Regler(string dossier)
        {
            var faits = new List<string>();
            string proprietes = Path.Combine(dossier, "server.properties");
            if (!File.Exists(Path.Combine(dossier, Marque)) && File.Exists(proprietes))
            {
                var iso = Encoding.GetEncoding("ISO-8859-1");
                string texte = iso.GetString(File.ReadAllBytes(proprietes));
                var re = new Regex(@"(?m)^[ \t]*simulation-distance[ \t]*=[ \t]*(\d+)[ \t]*(?=\r?$)");
                var m = re.Match(texte);
                int actuelle;
                if (!m.Success || (int.TryParse(m.Groups[1].Value, out actuelle) && actuelle > Simulation))
                {
                    texte = m.Success
                        ? re.Replace(texte, "simulation-distance=" + Simulation, 1)
                        : texte + (texte.Length == 0 || texte.EndsWith("\n") ? "" : "\n") + "simulation-distance=" + Simulation + "\n";
                    File.WriteAllBytes(proprietes, iso.GetBytes(texte));
                    faits.Add("distance de simulation ramenée à " + Simulation + " tronçons");
                }
                MarquerSimulation(dossier);
            }

            string f = Path.Combine(dossier, @"config\paper-world-defaults.yml");
            if (File.Exists(f))
            {
                string avant = File.ReadAllText(f, Encoding.UTF8);
                var y = new ConfigYaml(avant);
                foreach (var l in LimitesEntites) y.Regler("chunks/entity-per-chunk-save-limit/" + l[0], l[1]);
                y.Regler("chunks/prevent-moving-into-unloaded-chunks", "true");
                y.Regler("environment/optimize-explosions", "true");
                // true coupe l'événement de chaque objet déplacé (gros gain), dont les plugins de protection ou de registre ont
                // besoin : seulement avec les nôtres.
                y.Regler("hopper/disable-move-event", SeulementNosPlugins(dossier) ? "true" : "false");
                ReglerEntites(y, "entities/spawning/item-despawn-rate", "entities/activation-range/", faits);
                string apres = y.Texte();
                // Paper écrit l'en-tête en CRLF et le reste en LF, ConfigYaml tout pareil : seules
                // les valeurs comptent, sinon le fichier serait réécrit à chaque lancement.
                if (apres.Replace("\r\n", "\n") != avant.Replace("\r\n", "\n"))
                {
                    File.WriteAllText(f, apres, new UTF8Encoding(false));
                    faits.Add("options de performance de Paper réglées");
                }
            }
            string global = Path.Combine(dossier, @"config\paper-global.yml");
            if (File.Exists(global))
            {
                var y = new ConfigYaml(File.ReadAllText(global, Encoding.UTF8));
                if (ReglerTroncons(y))
                {
                    File.WriteAllText(global, y.Texte(), new UTF8Encoding(false));
                    faits.Add("terrain envoyé quatre fois plus vite aux joueurs qui arrivent");
                }
            }
            // Paper 26.2 : spigot.yml ; les versions suivantes ont repris ces options dans
            // paper-world-defaults.yml (entities/…) et n'écrivent plus spigot.yml.
            string spigot = Path.Combine(dossier, "spigot.yml");
            if (File.Exists(spigot))
            {
                string avant = File.ReadAllText(spigot, Encoding.UTF8);
                var y = new ConfigYaml(avant);
                if (ReglerEntites(y, "world-settings/default/item-despawn-rate", "world-settings/default/entity-activation-range/", faits))
                    File.WriteAllText(spigot, y.Texte(), new UTF8Encoding(false));
            }
            // Une valeur plus courte mise à la main est gardée.
            string bukkit = Path.Combine(dossier, "bukkit.yml");
            if (File.Exists(bukkit))
            {
                string avant = File.ReadAllText(bukkit, Encoding.UTF8);
                var y = new ConfigYaml(avant);
                const string cle = "ticks-per/autosave";
                int actuel;
                string v = y.Valeur(cle);
                if (v != null && (!int.TryParse(v, out actuel) || actuel <= 0 || actuel > EcritureMonde))
                {
                    y.Regler(cle, EcritureMonde.ToString());
                    File.WriteAllText(bukkit, y.Texte(), new UTF8Encoding(false));
                    faits.Add("monde écrit sur le disque toutes les " + (EcritureMonde / 1200) + " min");
                }
            }
            if (PreGeneration.Regler(dossier)) faits.Add("Chunky réglé pour la pré-génération du monde");
            return faits;
        }
    }

    // Seulement quand personne n'est connecté. La tâche de Chunky et Marque (chunks d'avant, cachés de la carte du site)
    // voyagent avec le monde. Petit carré d'abord (un monde neuf prenait 1,3 des 10 Go gratuits de Cloudflare), le grand
    // quand un joueur arrive au bord (AuBord) ; un monde commencé avant garde le grand, noté dans sa marque.
    static class PreGeneration
    {
        public const string Projet = "Chunky";
        public const string Plugin = @"plugins\Chunky.jar";
        public const int Rayon = 3000;
        public const int RayonNeuf = 1500;
        // Chunky laisse des chunks à moitié faits jusqu'à une dizaine de chunks dehors : au-delà, et par
        // dizaines, c'est un joueur.
        const int Marge = 256, ChunksAuBord = 64;
        public const string Marque = "cloudex-pregeneration.json";
        const string Tache = @"plugins\Chunky\tasks\minecraft\overworld.properties";

        static string Chemin(string dossier, string relatif)
        {
            return Path.Combine(dossier, relatif.Replace('\\', Path.DirectorySeparatorChar));
        }

        public static bool Installe(string dossier)
        {
            string plugins = Path.Combine(dossier, "plugins");
            return Directory.Exists(plugins) && Directory.GetFiles(plugins, "*.jar")
                .Any(f => Path.GetFileName(f).StartsWith("chunky", StringComparison.OrdinalIgnoreCase));
        }

        public static string VersionPaper(string dossier)
        {
            try
            {
                // Fabric et NeoForge n'ont pas cette liste dans leur jar : la version du jeu est dans celle des mods.
                var mods = ListeMods.Du(dossier);
                if (mods.Modde) return mods.Minecraft;
                using (var zip = ZipFile.OpenRead(Path.Combine(dossier, "server.jar")))
                {
                    string versions = DemarrageRapide.Lire(zip, "META-INF/versions.list");
                    if (versions == null) return null;
                    var c = versions.Split('\n')[0].Trim().Split('\t');
                    return c.Length >= 3 && c[2].Contains("/") ? c[2].Substring(0, c[2].IndexOf('/')) : null;
                }
            }
            catch { return null; }
        }

        // En anglais : l'appli lit les messages de Chunky.
        public static bool Regler(string dossier)
        {
            if (!Installe(dossier)) return false;
            string f = Chemin(dossier, @"plugins\Chunky\config.yml");
            string avant = File.Exists(f) ? File.ReadAllText(f, Encoding.UTF8) : "version: 2\n";
            var y = new ConfigYaml(avant);
            y.Regler("language", "en");
            y.Regler("continue-on-restart", "false");
            y.Regler("silent", "true");
            string apres = y.Texte();
            if (apres == avant && File.Exists(f)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, apres, new UTF8Encoding(false));
            return true;
        }

        public static string Etat(string dossier)
        {
            var m = LireMarque(dossier);
            int voulu = RayonDe(m);
            string tache = m == null ? null : EtatTache(dossier, voulu);
            if (m != null && (Json.Vrai(m, "finie") || tache == "finie")) return voulu < Rayon && AuBord(dossier, voulu) ? "a-lancer" : "finie";
            return tache ?? "a-lancer";
        }

        static string EtatTache(string dossier, int voulu)
        {
            string t = Chemin(dossier, Tache);
            if (!File.Exists(t)) return null;
            var p = File.ReadAllLines(t).Select(l => l.Split(new[] { '=' }, 2)).Where(c => c.Length == 2)
                .GroupBy(c => c[0].Trim()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
            string annulee, rayon;
            p.TryGetValue("cancelled", out annulee);
            p.TryGetValue("radius", out rayon);
            double r;
            if (!double.TryParse(rayon, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r) || (int)r != voulu) return null;
            // Chunky marque « cancelled » une tâche finie : finie sans que l'appli l'ait vu (arrêt juste après).
            return annulee == "false" ? "en-pause" : "finie";
        }

        static Dictionary<string, object> LireMarque(string dossier)
        {
            try { return Json.Lire(Path.Combine(dossier, Marque)); }
            catch { return null; }
        }

        static string DossierRegions(string dossier)
        {
            string monde = Path.Combine(dossier, "world");
            string neuf = Path.Combine(monde, "dimensions", "minecraft", "overworld", "region");
            return Directory.Exists(neuf) ? neuf : Path.Combine(monde, "region");
        }

        static int RayonDe(Dictionary<string, object> marque)
        {
            int r = marque == null ? 0 : (int)Json.Nombre(marque, "rayon");
            return r > 0 ? r : RayonNeuf;
        }

        public static int RayonDe(string dossier)
        {
            return RayonDe(LireMarque(dossier));
        }

        // Les chunks présents de chaque région (« x.z » : 1 bit par chunk, d'après l'en-tête du
        // fichier), seulement ceux à plus de « dehors » blocs du centre (0 : tous).
        static Dictionary<string, byte[]> Chunks(string dossier, int dehors)
        {
            var liste = new Dictionary<string, byte[]>();
            string regions = DossierRegions(dossier);
            if (!Directory.Exists(regions)) return liste;
            foreach (var f in Directory.GetFiles(regions, "r.*.mca"))
            {
                var x = Regex.Match(Path.GetFileName(f), @"^r\.(-?\d+)\.(-?\d+)\.mca$");
                if (!x.Success) continue;
                int rx = int.Parse(x.Groups[1].Value), rz = int.Parse(x.Groups[2].Value);
                var tete = new byte[4096];
                int lu = 0;
                using (var e = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    while (lu < tete.Length)
                    {
                        int n = e.Read(tete, lu, tete.Length - lu);
                        if (n <= 0) break;
                        lu += n;
                    }
                var bits = new byte[128];
                bool un = false;
                for (int k = 0; k < 1024 && k * 4 + 3 < lu; k++)
                {
                    if (tete[k * 4] == 0 && tete[k * 4 + 1] == 0 && tete[k * 4 + 2] == 0) continue;
                    if (dehors > 0 && !Dehors(rx * 32 + (k & 31), dehors) && !Dehors(rz * 32 + (k >> 5), dehors)) continue;
                    bits[k >> 3] |= (byte)(1 << (k & 7));
                    un = true;
                }
                if (un) liste[rx + "." + rz] = bits;
            }
            return liste;
        }

        static bool Dehors(int chunk, int rayon)
        {
            return chunk * 16 + 15 < -rayon || chunk * 16 > rayon;
        }

        static bool AuBord(string dossier, int rayon)
        {
            int n = 0;
            foreach (var bits in Chunks(dossier, rayon + Marge).Values)
                foreach (var o in bits)
                    for (int b = o; b != 0; b &= b - 1) n++;
            return n >= ChunksAuBord;
        }

        // Un agrandissement n'ajoute que ce qui est hors du premier carré et de sa marge. Un monde déjà exploré au-delà du
        // petit carré a le grand tout de suite.
        public static void Photographier(string dossier)
        {
            var m = LireMarque(dossier);
            if (m != null && m.ContainsKey("avant"))
            {
                int fait = RayonDe(m);
                if (fait >= Rayon || !(Json.Vrai(m, "finie") || EtatTache(dossier, fait) == "finie") || !AuBord(dossier, fait)) return;
                var vus = Json.Dico(m, "avant") ?? new Dictionary<string, object>();
                foreach (var r in Chunks(dossier, fait + Marge))
                {
                    object deja;
                    if (vus.TryGetValue(r.Key, out deja) && deja is string)
                    {
                        var b = Convert.FromBase64String((string)deja);
                        for (int i = 0; i < b.Length && i < 128; i++) r.Value[i] |= b[i];
                    }
                    vus[r.Key] = Convert.ToBase64String(r.Value);
                }
                m["avant"] = vus;
                m["rayon"] = Rayon;
                m["finie"] = false;
                Json.Ecrire(Path.Combine(dossier, Marque), m);
                return;
            }
            Json.Ecrire(Path.Combine(dossier, Marque), new Dictionary<string, object>
            {
                { "version", 1 }, { "centre", new[] { 0, 0 } }, { "rayon", AuBord(dossier, RayonNeuf) ? Rayon : RayonNeuf },
                { "debut", DateTime.UtcNow.ToString("s") + "Z" }, { "finie", false },
                { "avant", Chunks(dossier, 0).ToDictionary(r => r.Key, r => (object)Convert.ToBase64String(r.Value)) }
            });
        }

        public static void NoterFin(string dossier)
        {
            var m = LireMarque(dossier);
            if (m == null) return;
            m["finie"] = true;
            Json.Ecrire(Path.Combine(dossier, Marque), m);
        }

        // Motif « region » : l'anneau par défaut laisse à chaque arrêt des dizaines de régions à moitié faites, renvoyées au cloud.
        public static string[] Commandes(string etat, int rayon)
        {
            return etat == "en-pause" ? new[] { "chunky continue" }
                : new[] { "chunky center 0 0", "chunky shape square", "chunky radius " + rayon, "chunky pattern region", "chunky start" };
        }
    }

    // Cache AOT de Java 25, fabriqué serveur arrêté avec un serveur jetable : pendant un hébergement, l'enregistrement
    // triple le lancement et échoue. Reste sur ce PC (app\serveurs\<id>\aot), jamais dans le cloud. Paper est lancé sans
    // paperclip (sinon le gain tombe de moitié), une fois sa version extraite (versions\, libraries\).
    static class DemarrageRapide
    {
        public class Lancement
        {
            public string Arguments;
            public string Configuration;   // null : rien à faire
            public string Cache;
            public string Classpath;
            public string Note;
            public string Cle, DossierAot;
            public Dictionary<string, string> Empreintes;   // jars de versions\ et libraries\ : leur sha256, noté dans server.jar
        }

        const string Silence = "-Xlog:aot*=off -Xlog:cds*=off ";
        const string ErreursSeules = "-Xlog:aot*=error -Xlog:cds*=error ";
        const int EchecsMax = 2;
        // « 3 » : ni les échecs ni les enregistrements des noms d'avant ne comptent.
        const string FinEchecs = ".echecs3", FinEnregistrement = ".aotconf3";

        public static string Lire(ZipArchive zip, string nom)
        {
            var e = zip.GetEntry(nom);
            if (e == null) return null;
            using (var flux = e.Open()) return new UTF8Encoding(false).GetString(Flux.Lire(flux, 1 << 20)).TrimStart('\uFEFF');
        }

        // Même nom d'une version de Paper à l'autre : son sha256 est noté à côté du cache, pour ne pas relire 50 Mo à
        // chaque lancement.
        static bool JarAJour(string chemin, string attendu, string dossierAot)
        {
            var info = new FileInfo(chemin);
            if (!info.Exists) return false;
            string memo = Path.Combine(dossierAot, "version-paper.txt");
            string cle = info.Length + " " + info.LastWriteTimeUtc.Ticks + " ";
            try
            {
                if (File.Exists(memo) && File.ReadAllText(memo) == cle + attendu) return true;
            }
            catch { }
            if (!string.Equals(Nuage.HacherFichier(chemin), attendu, StringComparison.OrdinalIgnoreCase)) return false;
            try { File.WriteAllText(memo, cle + attendu); }
            catch { }
            return true;
        }

        // « jvm » : les mêmes à l'enregistrement, à la fabrication du cache et à son usage. null : « -jar server.jar ».
        public static Lancement Preparer(string dossier, string dossierAot, string java, string jvm)
        {
            string jar = Path.Combine(dossier, "server.jar");
            if (!File.Exists(jar) || !File.Exists(java)) return null;
            string versions, bibliotheques, principale;
            using (var zip = ZipFile.OpenRead(jar))
            {
                versions = Lire(zip, "META-INF/versions.list");
                bibliotheques = Lire(zip, "META-INF/libraries.list");
                principale = (Lire(zip, "META-INF/main-class") ?? "").Trim();
            }
            if (versions == null || bibliotheques == null || !Regex.IsMatch(principale, @"^[A-Za-z0-9_.$]+$")) return null;
            var chemins = new List<string>();
            var empreintes = new Dictionary<string, string>();
            string shaVersion = null;
            foreach (var l in versions.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var c = l.Split('\t');
                if (c.Length < 3) return null;
                chemins.Add("versions/" + c[2]);
                empreintes["versions/" + c[2]] = c[0];
                shaVersion = c[0];
            }
            foreach (var l in bibliotheques.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var c = l.Split('\t');
                if (c.Length < 3) return null;
                chemins.Add("libraries/" + c[2]);
                empreintes["libraries/" + c[2]] = c[0];
            }
            if (chemins.Count < 2 || shaVersion == null || chemins.Any(c => c.Contains("..") || c.Contains(" ") || c.Contains(";"))) return null;
            if (chemins.Any(c => !File.Exists(Path.Combine(dossier, c.Replace('/', Path.DirectorySeparatorChar))))) return null;
            Directory.CreateDirectory(dossierAot);
            if (!JarAJour(Path.Combine(dossier, chemins[0].Replace('/', Path.DirectorySeparatorChar)), shaVersion, dossierAot)) return null;

            string classpath = string.Join(Path.PathSeparator.ToString(), chemins.Select(c => c.Replace('/', Path.DirectorySeparatorChar)));
            string racineJava = Path.GetDirectoryName(Path.GetDirectoryName(java));
            string release = "", modules = "";
            try { release = File.ReadAllText(Path.Combine(racineJava, "release")); }
            catch { }
            try { modules = new FileInfo(Path.Combine(racineJava, "lib", "modules")).Length.ToString(); }
            catch { }
            string cle = Nuage.Sha(versions + "|" + bibliotheques + "|" + principale + "|" + release + "|" + modules + "|" + jvm).Substring(0, 16);
            if (Echecs(dossierAot, cle) >= EchecsMax) return null;
            var lancement = new Lancement { Classpath = classpath, Cle = cle, DossierAot = dossierAot, Empreintes = empreintes };
            lancement.Cache = Path.Combine(dossierAot, "paper-" + cle + ".aot");
            lancement.Configuration = Path.Combine(dossierAot, "paper-" + cle + FinEnregistrement);
            string cp = "-cp " + classpath + " " + principale;
            if (File.Exists(lancement.Cache))
            {
                lancement.Arguments = Silence + "-XX:AOTCache=\"" + lancement.Cache + "\" " + cp;
                lancement.Configuration = lancement.Cache = null;
                lancement.Note = "démarrage rapide (cache de Java)";
                return lancement;
            }
            lancement.Arguments = cp;
            return lancement;
        }

        static int Echecs(string dossierAot, string cle)
        {
            try { return File.ReadAllLines(Path.Combine(dossierAot, "paper-" + cle + FinEchecs)).Length; }
            catch { return 0; }
        }

        public static void NoterEchec(Lancement l, string detail)
        {
            try { File.AppendAllText(Path.Combine(l.DossierAot, "paper-" + l.Cle + FinEchecs), DateTime.Now.ToString("s") + " " + detail + "\n"); }
            catch { }
        }

        static bool Creer(string dossier, string java, string jvm, Lancement l, string partiel, string options, CancellationToken annul, out string detail)
        {
            detail = "";
            try { File.Delete(partiel); }
            catch { }
            var infos = new ProcessStartInfo(java, jvm + " " + ErreursSeules + options + "-XX:AOTMode=create -XX:AOTConfiguration=\"" + l.Configuration +
                "\" -XX:AOTCache=\"" + partiel + "\" -cp " + l.Classpath)
            {
                WorkingDirectory = dossier,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(infos))
            {
                EnFond(p);
                var erreurs = p.StandardError.ReadToEndAsync();
                var sortie = p.StandardOutput.ReadToEndAsync();
                if (!Attendre(p, () => p.HasExited, 600, annul))
                {
                    detail = "trop long";
                    return false;
                }
                p.WaitForExit();
                var f = new FileInfo(partiel);
                if (p.ExitCode == 0 && f.Exists && f.Length > (10 << 20)) return true;
                // La dernière ligne d'erreur de Java (il les écrit sur sa sortie standard).
                string ligne = ((sortie.Result ?? "") + "\n" + (erreurs.Result ?? "")).Split('\n').Select(x => x.Trim())
                    .LastOrDefault(x => x.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0) ?? "";
                detail = ("Java a répondu " + p.ExitCode + " " + (ligne.Length > 200 ? ligne.Substring(0, 200) : ligne)).Trim();
                return false;
            }
        }

        // Un jeu ouvert que JeuOuvert ne reconnaît pas doit garder le processeur : au-dessus d'Idle, les fils internes de Java le lui prennent.
        public static void EnFond(Process p)
        {
            GroupeProcessus.Rattacher(p);
            try { p.PriorityClass = ProcessPriorityClass.Idle; }
            catch { }
        }

        public static bool Attendre(Process p, Func<bool> fini, int secondes, CancellationToken annul)
        {
            var limite = DateTime.UtcNow.AddSeconds(secondes);
            while (!fini())
            {
                if (!annul.IsCancellationRequested && DateTime.UtcNow < limite) { Thread.Sleep(100); continue; }
                try { p.Kill(); p.WaitForExit(5000); }
                catch { }
                annul.ThrowIfCancellationRequested();
                return false;
            }
            return true;
        }

        public static void Copier(string de, string vers)
        {
            using (var e = new FileStream(de, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var s = File.Create(vers)) e.CopyTo(s);
            File.SetLastWriteTimeUtc(vers, File.GetLastWriteTimeUtc(de));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateHardLink(string lien, string fichier, IntPtr securite);

        // Lien physique (copie hors NTFS). Java compare taille et date des jars à l'enregistrement : la copie garde la date.
        public static void Lier(string de, string vers)
        {
            Directory.CreateDirectory(vers);
            foreach (var f in Directory.GetFiles(de)) LierFichier(f, Path.Combine(vers, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(de)) Lier(d, Path.Combine(vers, Path.GetFileName(d)));
        }

        public static void LierFichier(string de, string vers)
        {
            bool lie = false;
            try { lie = CreateHardLink(vers, de, IntPtr.Zero); }
            catch { }
            if (!lie) Copier(de, vers);
        }

        // De Geyser, seule la configuration est reprise, sans rien qui l'identifie (ni clé Floodgate, ni inscription Warden,
        // ni extensions) ; bStats coupé.
        public static void MonterEssai(string dossier, string essai, string vrais = null)
        {
            if (Directory.Exists(essai)) Directory.Delete(essai, true);
            string plugins = Path.Combine(essai, "plugins");
            Directory.CreateDirectory(plugins);
            Lier(Path.Combine(dossier, "versions"), Path.Combine(essai, "versions"));
            Lier(Path.Combine(dossier, "libraries"), Path.Combine(essai, "libraries"));
            File.WriteAllText(Path.Combine(essai, "eula.txt"), "eula=true\n");
            Directory.CreateDirectory(Path.Combine(plugins, "bStats"));
            File.WriteAllText(Path.Combine(plugins, "bStats", "config.yml"),
                "enabled: false\nserverUuid: " + Guid.NewGuid() + "\nlogFailedRequests: false\n");
            if (vrais == null) vrais = Path.Combine(dossier, "plugins");
            string geyser = Path.Combine(vrais, "Geyser-Spigot", "config.yml");
            // Sans ce réglage (Geyser jamais lancé ici, ou trop ancien), Geyser s'inscrirait chez Warden.
            bool avecGeyser = File.Exists(geyser) && new ConfigYaml(File.ReadAllText(geyser, Encoding.UTF8)).Valeur("bedrock/signaling/mode") != null;
            if (Directory.Exists(vrais))
                foreach (var f in Directory.GetFiles(vrais, "*.jar"))
                    if (avecGeyser || !Path.GetFileName(f).StartsWith("geyser", StringComparison.OrdinalIgnoreCase))
                        Copier(f, Path.Combine(plugins, Path.GetFileName(f)));
            if (!avecGeyser) return;
            Directory.CreateDirectory(Path.Combine(plugins, "Geyser-Spigot"));
            Copier(geyser, Path.Combine(plugins, "Geyser-Spigot", "config.yml"));
            // Les textes du jeu, que Geyser retéléchargerait.
            string locales = Path.Combine(vrais, "Geyser-Spigot", "locales");
            if (Directory.Exists(locales))
            {
                Directory.CreateDirectory(Path.Combine(plugins, "Geyser-Spigot", "locales"));
                foreach (var f in Directory.GetFiles(locales)) Copier(f, Path.Combine(plugins, "Geyser-Spigot", "locales", Path.GetFileName(f)));
            }
        }

        // server.jar et plugins du dernier hébergement sur ce PC, par sha256 : hors hébergement, rien d'autre n'est lancé.
        public const string FichierHeberges = "jars-heberges.txt";

        static IEnumerable<string> Jars(string dossier)
        {
            string plugins = Path.Combine(dossier, "plugins");
            return new[] { Path.Combine(dossier, "server.jar") }.Where(File.Exists)
                .Concat(Directory.Exists(plugins) ? Directory.GetFiles(plugins, "*.jar") : new string[0]).Select(Nuage.HacherFichier);
        }

        public static void NoterHeberges(string dossier, string dossierAot)
        {
            try
            {
                var jars = Jars(dossier).ToArray();
                Directory.CreateDirectory(dossierAot);
                File.WriteAllLines(Path.Combine(dossierAot, FichierHeberges), jars);
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Jars de cet hébergement pas notés, le démarrage rapide attendra le prochain : " + ex.Message); }
        }

        public static bool DejaHeberges(string dossier, string dossierAot)
        {
            string f = Path.Combine(dossierAot, FichierHeberges);
            if (!File.Exists(f)) return false;
            var connus = new HashSet<string>(File.ReadAllLines(f));
            return Jars(dossier).All(connus.Contains);
        }

        // À chaque tour : des ports libres, sur 127.0.0.1 seulement (pas de fenêtre du pare-feu).
        public static void ReglerEssai(string essai)
        {
            File.WriteAllText(Path.Combine(essai, "server.properties"),
                "server-ip=127.0.0.1\nserver-port=" + Palworld.PortLibre() + "\nonline-mode=false\nwhite-list=true\nlevel-type=minecraft\\:flat\n" +
                "generate-structures=false\nspawn-monsters=false\nview-distance=2\nsimulation-distance=2\nmotd=Cloudex\n");
            string f = Path.Combine(essai, "plugins", "Geyser-Spigot", "config.yml");
            if (!File.Exists(f)) return;
            var y = new ConfigYaml(File.ReadAllText(f, Encoding.UTF8));
            string port = Palworld.PortLibre().ToString();
            y.Regler("bedrock/address", "127.0.0.1");
            y.Regler("bedrock/port", port);
            y.Regler("bedrock/clone-remote-port", "false");
            y.Regler("bedrock/signaling/mode", "builtin");
            y.Regler("bedrock/signaling/stun-discovery", "false");
            y.ReglerListe("bedrock/signaling/advertise-addresses", new[] { "127.0.0.1:" + port });
            if (y.Liste("bedrock/signaling/nxs/advertise-addresses") != null)
                y.ReglerListe("bedrock/signaling/nxs/advertise-addresses", new[] { "127.0.0.1:" + port });
            File.WriteAllText(f, y.Texte(), new UTF8Encoding(false));
        }

        static bool Tour(string essai, string java, string arguments, CancellationToken annul, out string detail)
        {
            detail = "";
            ReglerEssai(essai);
            var infos = new ProcessStartInfo(java, arguments)
            {
                WorkingDirectory = essai,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var pret = new ManualResetEventSlim(false);
            using (var p = new Process { StartInfo = infos })
            {
                p.OutputDataReceived += (o, a) => { if (a.Data != null && a.Data.Contains("Done (")) pret.Set(); };
                p.Start();
                EnFond(p);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!Attendre(p, () => pret.IsSet || p.HasExited, 600, annul)) { detail = "serveur d'essai trop long à démarrer"; return false; }
                if (!pret.IsSet) { detail = "serveur d'essai arrêté tout seul (code " + p.ExitCode + ")"; return false; }
                // Ligne vide d'abord : un éventuel BOM écrit par .NET rendrait « stop » méconnaissable.
                var entree = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                try { entree.WriteLine(); entree.WriteLine("stop"); }
                catch (IOException) { }
                if (!Attendre(p, () => p.HasExited, 300, annul)) { detail = "serveur d'essai trop long à s'arrêter"; return false; }
                if (p.ExitCode != 0) { detail = "serveur d'essai arrêté avec le code " + p.ExitCode; return false; }
                return true;
            }
        }

        static string MonterVerifie(string dossier, string essai, Lancement l, string plugins)
        {
            MonterEssai(dossier, essai, plugins);
            // Relu sur les copies : la synchro peut remplacer ceux du serveur pendant ce temps.
            if (!DejaHeberges(essai, l.DossierAot))
            {
                Directory.Delete(essai, true);
                return "cache de démarrage rapide remis au prochain hébergement sur ce PC : les plugins ont changé";
            }
            string faux = JarFaux(essai, l);
            if (faux == null) return null;
            Directory.Delete(essai, true);
            throw new InvalidDataException(faux + " n'est pas celui de Paper");
        }

        public static string JarFaux(string dossier, Lancement l)
        {
            return l.Empreintes.Where(e => !string.Equals(Nuage.HacherFichier(Path.Combine(dossier, e.Key.Replace('/', Path.DirectorySeparatorChar))), e.Value, StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Key).FirstOrDefault();
        }

        // « on » : Java refuse de partir si le cache ne va pas, au lieu de s'en passer.
        public static string Essayer(string dossier, string java, string jvm, Lancement l, CancellationToken annul, string plugins)
        {
            string essai = Path.Combine(l.DossierAot, "essai"), detail;
            string change = MonterVerifie(dossier, essai, l, plugins);
            if (change != null) return change;
            bool reussi = Tour(essai, java, jvm + " -Dterminal.jline=false -Dterminal.ansi=false -XX:AOTMode=on " + l.Arguments + " --nogui", annul, out detail);
            try { Directory.Delete(essai, true); }
            catch { }
            if (reussi) return null;
            NoterEchec(l, detail);
            return PasFabrique(l, detail);
        }

        // Un cache abîmé (courant coupé) ferait planter Java en plein lancement.
        public static bool CacheSain(string dossier, string java, string jvm, Lancement l)
        {
            using (var p = Process.Start(new ProcessStartInfo(java, jvm + " -XX:AOTMode=on -XX:+VerifySharedSpaces " + l.Arguments + " --version") { WorkingDirectory = dossier, UseShellExecute = false, CreateNoWindow = true }))
            {
                GroupeProcessus.Rattacher(p);
                return Attendre(p, () => p.HasExited, 20, CancellationToken.None) && p.ExitCode == 0;
            }
        }

        // plugins : ceux du serveur, quand « dossier » n'a que Paper (ProchainPaper).
        public static string Entrainer(string dossier, string java, string jvm, Lancement l, CancellationToken annul, string plugins = null)
        {
            if (File.Exists(l.Configuration)) return null;
            string essai = Path.Combine(l.DossierAot, "essai"), monte = Path.Combine(essai, "monte.txt"), detail;
            string partiel = l.Configuration + ".partiel";
            foreach (var f in Directory.GetFiles(l.DossierAot, "paper-*.aotconf*"))
                try { File.Delete(f); } catch { }
            string commun = jvm + " -Dterminal.jline=false -Dterminal.ansi=false ";
            bool reussi = true;
            detail = "";
            if (!File.Exists(monte) || File.ReadAllText(monte) != l.Cle || !DejaHeberges(essai, l.DossierAot))
            {
                string change = MonterVerifie(dossier, essai, l, plugins);
                if (change != null) return change;
                annul.ThrowIfCancellationRequested();
                reussi = Tour(essai, java, commun + l.Arguments + " --nogui", annul, out detail);
                if (reussi) File.WriteAllText(monte, l.Cle);
            }
            if (reussi)
                reussi = Tour(essai, java, commun + Silence + "-XX:AOTMode=record -XX:AOTConfiguration=\"" + partiel + "\" " + l.Arguments + " --nogui", annul, out detail);
            var conf = new FileInfo(partiel);
            if (reussi && (!conf.Exists || conf.Length < (1 << 20))) { reussi = false; detail = "enregistrement incomplet"; }
            if (reussi) File.Move(partiel, l.Configuration);
            else { try { File.Delete(partiel); } catch { } }
            try { Directory.Delete(essai, true); }
            catch { }
            if (reussi) return null;
            NoterEchec(l, detail);
            return PasFabrique(l, detail);
        }

        static string PasFabrique(Lancement l, string detail)
        {
            return "cache de démarrage rapide pas fabriqué (" + detail + ")" +
                (Echecs(l.DossierAot, l.Cle) >= EchecsMax ? " : plus d'essai pour cette version de Paper" : " : nouvel essai plus tard");
        }

        public static string Fabriquer(string dossier, string java, string jvm, Lancement l, CancellationToken annul)
        {
            var conf = new FileInfo(l.Configuration);
            string partiel = l.Cache + ".partiel";
            try { File.Delete(partiel); }
            catch { }
            bool reussi = false;
            string detail = "";
            if (conf.Length < (1 << 20)) detail = "enregistrement incomplet";
            else
            {
                // Second essai : la table de types déborde parfois avec la liaison d'avance des classes. Sans elle, c'est plus lent.
                reussi = Creer(dossier, java, jvm, l, partiel, "", annul, out detail)
                    || Creer(dossier, java, jvm, l, partiel, "-XX:-AOTClassLinking ", annul, out detail);
            }
            if (reussi)
            {
                Compression.Compacter(partiel, Compression.Lzx);
                File.Move(partiel, l.Cache);
                foreach (var f in Directory.GetFiles(l.DossierAot, "paper-*"))
                    if (!string.Equals(f, l.Cache, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(f); }
                        catch { }
                    }
                return "démarrage rapide de Paper prêt pour les prochains lancements (cache de " + (Compression.SurDisque(l.Cache) >> 20) + " Mo sur ce PC)";
            }
            try { File.Delete(partiel); }
            catch { }
            try { File.Delete(l.Configuration); }
            catch { }
            NoterEchec(l, detail);
            return PasFabrique(l, detail);
        }
    }

    // Un nouveau build est préparé à part (aot\prochain) pendant que l'appli ne fait rien ; celui d'ici sert en
    // attendant, jamais plus de HeuresAttente après la sortie du suivant : il corrige des failles.
    static class ProchainPaper
    {
        const int HeuresAttente = 24;
        const long PlaceLibre = 3L << 30;
        static readonly object verrou = new object();

        static string Serveur(string dossierAot) { return Path.Combine(dossierAot, "prochain", "serveur"); }
        static string Aot(string dossierAot) { return Path.Combine(dossierAot, "prochain", "aot"); }
        static string Essaye(string dossierAot) { return Path.Combine(Aot(dossierAot), "essaye.txt"); }

        static bool Pret(DemarrageRapide.Lancement l, string dossierAot)
        {
            string f = Essaye(dossierAot);
            return l != null && l.Note != null && File.Exists(f) && File.ReadAllLines(f).FirstOrDefault() == l.Cle;
        }

        // Fait-il avancer ce serveur ? PaperMC muet : oui si le server.jar est encore celui qu'il devait remplacer.
        static bool Avance(string dossier, string dossierAot)
        {
            return Paper.Convient(dossier, Paper.Empreinte(Serveur(dossierAot)))
                ?? File.ReadAllLines(Essaye(dossierAot)).Skip(1).FirstOrDefault() == Paper.Empreinte(dossier);
        }

        static void Effacer(string dossierAot)
        {
            string d = Path.Combine(dossierAot, "prochain");
            if (Directory.Exists(d)) Directory.Delete(d, true);
        }

        // occupe : un nouveau build est là, le cache de celui d'ici ne vaut plus la peine.
        public static string Preparer(string dossier, string dossierAot, string java, string jvm, CancellationToken annul, out bool occupe)
        {
            occupe = false;
            lock (verrou)
            {
                string serveur = Serveur(dossierAot), aot = Aot(dossierAot), pret = Paper.Empreinte(serveur);
                bool suivi = Plugins.AMettreAJour(dossier), deja = pret != "" && Pret(DemarrageRapide.Preparer(serveur, aot, java, jvm), dossierAot);
                var paper = suivi ? Paper.MiseAJour(dossier) : null;
                if (paper == null)
                {
                    if (pret != "" && (!suivi || Paper.Convient(dossier, pret) == false
                        || (pret == Paper.Empreinte(dossier) && DemarrageRapide.Preparer(dossier, dossierAot, java, jvm) != null))) Effacer(dossierAot);
                    else occupe = deja && Avance(dossier, dossierAot);
                    return null;
                }
                if (occupe = deja && pret == paper.Sha256) return null;
                string reserve = Plugins.EnReserve(paper);
                // Hors hébergement, seulement les plugins déjà hébergés ici.
                if (!File.Exists(reserve) || !DemarrageRapide.DejaHeberges(dossier, dossierAot)) return null;
                if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dossierAot))).AvailableFreeSpace < PlaceLibre)
                {
                    // Un build prêt reste, même si un autre est sorti depuis.
                    if (!(occupe = deja && Avance(dossier, dossierAot))) Effacer(dossierAot);
                    return null;
                }
                if (pret != paper.Sha256)
                {
                    Effacer(dossierAot);
                    Directory.CreateDirectory(serveur);
                    Directory.CreateDirectory(aot);
                    DemarrageRapide.LierFichier(reserve, Path.Combine(serveur, "server.jar"));
                    if (!string.Equals(Nuage.HacherFichier(reserve), paper.Sha256, StringComparison.OrdinalIgnoreCase)) { Effacer(dossierAot); throw new InvalidDataException(paper.Nom + " abîmé dans la réserve"); }
                }
                var l = DemarrageRapide.Preparer(serveur, aot, java, jvm);
                if (l == null)
                {
                    ExtrairePaper(dossier, serveur, java, annul);
                    l = DemarrageRapide.Preparer(serveur, aot, java, jvm);
                    if (l == null) return null;
                }
                occupe = true;
                Program.JournalFichier("[Appli] " + paper.Nom + " : démarrage rapide préparé avant de le mettre.");
                // Ce Paper n'a jamais été hébergé ici : PaperMC donne son empreinte.
                File.WriteAllLines(Path.Combine(aot, DemarrageRapide.FichierHeberges), File.ReadAllLines(Path.Combine(dossierAot, DemarrageRapide.FichierHeberges)).Concat(new[] { paper.Sha256 }));
                string plugins = Path.Combine(dossier, "plugins"), rate;
                if (l.Configuration != null)
                {
                    rate = DemarrageRapide.Entrainer(serveur, java, jvm, l, annul, plugins);
                    if (rate != null) return rate;
                    string dit = DemarrageRapide.Fabriquer(serveur, java, jvm, l, annul);
                    l = DemarrageRapide.Preparer(serveur, aot, java, jvm);
                    if (l == null || l.Note == null) return dit;
                }
                rate = DemarrageRapide.Essayer(serveur, java, jvm, l, annul, plugins);
                if (rate != null) return rate;
                File.WriteAllLines(Essaye(dossierAot), new[] { l.Cle, Paper.Empreinte(dossier) });
                try
                {
                    foreach (var f in Directory.GetFiles(dossierAot, "paper-*.aot")) File.Delete(f);
                    string essai = Path.Combine(dossierAot, "essai");
                    if (Directory.Exists(essai)) Directory.Delete(essai, true);
                }
                catch { }
                return paper.Nom + " prêt avec son démarrage rapide, mis au prochain lancement";
            }
        }

        // Bibliothèques reprises à la bonne empreinte seulement : paperclip récrirait les autres, qui sont aussi celles du serveur.
        static void ExtrairePaper(string dossier, string serveur, string java, CancellationToken annul)
        {
            string cache = Path.Combine(serveur, "cache"), liste;
            Directory.CreateDirectory(cache);
            if (Directory.Exists(Path.Combine(dossier, "cache")))
                foreach (var f in Directory.GetFiles(Path.Combine(dossier, "cache"), "*.jar")) DemarrageRapide.Copier(f, Path.Combine(cache, Path.GetFileName(f)));
            using (var zip = ZipFile.OpenRead(Path.Combine(serveur, "server.jar"))) liste = DemarrageRapide.Lire(zip, "META-INF/libraries.list") ?? "";
            foreach (var c in liste.Split('\n').Select(x => x.Trim().Split('\t')).Where(c => c.Length == 3 && !c[2].Contains("..")))
            {
                string rel = Path.Combine("libraries", c[2].Replace('/', Path.DirectorySeparatorChar)), ici = Path.Combine(dossier, rel), la = Path.Combine(serveur, rel);
                if (File.Exists(la) || !File.Exists(ici) || !string.Equals(Nuage.HacherFichier(ici), c[0], StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(la));
                DemarrageRapide.LierFichier(ici, la);
            }
            using (var p = Process.Start(new ProcessStartInfo(java, "-Dpaperclip.patchonly=true -jar server.jar") { WorkingDirectory = serveur, UseShellExecute = false, CreateNoWindow = true }))
            {
                DemarrageRapide.EnFond(p);
                DemarrageRapide.Attendre(p, () => p.HasExited, 300, annul);
            }
            Directory.Delete(cache, true);
        }

        // Les jars sont repris tels quels (le cache retient leur date), server.jar en dernier : coupé avant, paperclip
        // réextrait l'ancien.
        public static string Poser(string dossier, string dossierAot, string java, string jvm)
        {
            if (!Monitor.TryEnter(verrou)) return null;
            try
            {
                string serveur = Serveur(dossierAot), aot = Aot(dossierAot);
                if (!File.Exists(Essaye(dossierAot)) || !Avance(dossier, dossierAot)) return null;
                var l = DemarrageRapide.Preparer(serveur, aot, java, jvm);
                if (!Pret(l, dossierAot)) return null;
                var jars = Task.Run(() => DemarrageRapide.JarFaux(serveur, l));
                if (!DemarrageRapide.CacheSain(serveur, java, jvm, l) | jars.Result != null)
                {
                    Program.JournalFichier("[Appli] Nouveau Paper préparé abîmé sur ce disque : effacé, il sera refait.");
                    Effacer(dossierAot);
                    return null;
                }
                foreach (var d in new[] { "versions", "libraries" })
                {
                    string ici = Path.Combine(dossier, d);
                    if (Directory.Exists(ici)) Directory.Delete(ici, true);
                    DemarrageRapide.Lier(Path.Combine(serveur, d), ici);
                }
                foreach (var f in Directory.GetFiles(dossierAot, "paper-*")) File.Delete(f);
                foreach (var f in Directory.GetFiles(aot, "paper-*.aot").Concat(Directory.GetFiles(aot, "version-paper.txt")))
                    Nuage.Remplacer(f, Path.Combine(dossierAot, Path.GetFileName(f)));
                string partiel = Path.Combine(dossier, "server.jar.partiel");
                File.Copy(Path.Combine(serveur, "server.jar"), partiel, true);
                Nuage.Remplacer(partiel, Path.Combine(dossier, "server.jar"));
                Effacer(dossierAot);
                return "Paper " + PreGeneration.VersionPaper(dossier) + ", nouveau build avec son démarrage rapide";
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] Nouveau Paper préparé pas mis en place : " + ex.Message);
                return null;
            }
            finally { Monitor.Exit(verrou); }
        }

        public static bool Attendre(string dossier, string dossierAot, string java, string jvm)
        {
            double heures = Paper.HeuresDeRetard(dossier);
            if (heures < 0 || heures >= HeuresAttente) return false;
            var l = DemarrageRapide.Preparer(dossier, dossierAot, java, jvm);
            return l != null && l.Note != null;
        }
    }

    // ViaBackwards : Geyser en a besoin quand il vise une version de Java plus récente que Paper.
    static class Plugins
    {
        public class AFaire
        {
            public string Nom, Url, Sha256, Fichier;
            public List<string> VersionsPaper;   // null : pas vérifié
        }

        static readonly string[][] Geyser = { new[] { "geyser", "Geyser-Spigot.jar" }, new[] { "floodgate", "floodgate-spigot.jar" } };
        static readonly string[] Via = { "ViaVersion", "ViaBackwards" };

        // Geyser pas encore fait pour cette version de Minecraft : Paper le désactive et continue
        // sans lui, dans le flot du démarrage.
        public static bool GeyserEnPanne(string ligne)
        {
            return ligne != null && ligne.Contains("Error occurred while enabling Geyser-Spigot");
        }

        public const string SansBedrockEnPanne = "panne temporaire chez GeyserMC : les joueurs Bedrock ne peuvent pas encore entrer"
            + ". Ça se réglera tout seul à un prochain hébergement";

        public static string SansVia(string version)
        {
            return "panne temporaire chez PaperMC, qui fournit ViaVersion : il faut Minecraft " + version + " pour entrer"
                + ". Ça se réglera tout seul à un prochain hébergement";
        }

        public static string SansBedrock(string version)
        {
            return "les joueurs Bedrock ne peuvent pas encore entrer : Geyser ne marche pas avec Minecraft " + version
                + " ; ça se réglera tout seul à un prochain hébergement, dès qu'il sera mis à jour";
        }

        public const string Garder = "NE-PAS-METTRE-A-JOUR.txt";

        // 50 min : moins que l'heure entre deux vérifications, pour que chacune relise.
        static Releve enCache;
        static DateTime cacheDu;
        static readonly object verrouCache = new object();

        public static Releve DerniersEnCache(bool memeVieux = false)
        {
            lock (verrouCache)
                if (enCache != null && (memeVieux || DateTime.Now - cacheDu < TimeSpan.FromMinutes(enCache.Muets.Count > 0 ? 9 : 50))) return enCache;
            return Derniers(memeVieux ? SecondesSitesAuLancement : SecondesSites);
        }

        public static List<AFaire> EnRetard(Func<string, string> empreinte, List<AFaire> derniers)
        {
            var liste = new List<AFaire>();
            if (empreinte(@"plugins\" + Garder) != null) return liste;
            foreach (var p in derniers)
            {
                string h = empreinte(p.Fichier);
                if (h != null && !string.Equals(h, p.Sha256, StringComparison.OrdinalIgnoreCase)) liste.Add(p);
            }
            return liste;
        }

        public class Releve : List<AFaire>
        {
            public readonly List<string> Muets = new List<string>();
            public bool SansGeyser { get { return this.Count(DeBedrock) < Geyser.Length; } }
            public List<AFaire> Frais { get { return this.Where(p => !Muets.Contains(p.Fichier)).ToList(); } }
        }

        const int SecondesSites = 25, SecondesSitesAuLancement = 10;

        public static Releve Derniers(int secondes = SecondesSites)
        {
            var liste = Demander(f => true, secondes, Paper.Relire);
            lock (verrouCache)
            {
                // Un site muet : ce qu'il disait avant sert encore, et c'est peut-être déjà téléchargé.
                if (enCache != null) liste.AddRange(enCache.Where(p => liste.Muets.Contains(p.Fichier)).ToList());
                enCache = liste;
                cacheDu = DateTime.Now;
            }
            return liste;
        }

        public static Releve Demander(Func<string, bool> voulu, int secondes = SecondesSites, Action aussi = null)
        {
            var sources = new List<KeyValuePair<string, Func<AFaire>>>();
            foreach (var g in Geyser) { var p = g; sources.Add(new KeyValuePair<string, Func<AFaire>>(@"plugins\" + p[1], () => ChezGeyser(p))); }
            // Chunky (PreGeneration) : installé d'office par MettreAJour, les autres seulement mis à jour.
            foreach (var v in Via.Concat(new[] { PreGeneration.Projet })) { var p = v; sources.Add(new KeyValuePair<string, Func<AFaire>>(@"plugins\" + p + ".jar", () => ChezHangar(p))); }
            sources.Add(new KeyValuePair<string, Func<AFaire>>(Consoles.Fichier, Consoles.Derniere));
            sources.RemoveAll(s => !voulu(s.Key));

            var demandes = sources.Select(s => Task.Run(s.Value)).ToList();
            var toutes = demandes.Cast<Task>().ToList();
            if (aussi != null) toutes.Add(Task.Run(aussi));
            try { Task.WaitAll(toutes.ToArray(), secondes * 1000); }
            catch (AggregateException) { }   // lu demande par demande
            var releve = new Releve();
            for (int i = 0; i < sources.Count; i++)
            {
                if (demandes[i].Status == TaskStatus.RanToCompletion) { releve.Add(demandes[i].Result); continue; }
                releve.Muets.Add(sources[i].Key);
                Program.JournalFichier("[Appli] Dernière version de " + Path.GetFileName(sources[i].Key) + " pas lue : "
                    + (demandes[i].IsFaulted ? demandes[i].Exception.InnerException.Message : "pas de réponse en " + secondes + " s"));
            }
            return releve;
        }

        static AFaire ChezGeyser(string[] p)
        {
            string api = "https://download.geysermc.org/v2/projects/" + p[0];
            var b = Web.LireJson(api + "/versions/latest/builds/latest");
            string version = Json.Texte(b, "version"), build = Json.Texte(b, "build");
            return new AFaire
            {
                Nom = Json.Texte(b, "project_name") + " " + version + " (build " + build + ")",
                Url = api + "/versions/" + version + "/builds/" + build + "/downloads/spigot",
                Sha256 = Json.Texte(Json.Dico(Json.Dico(b, "downloads"), "spigot"), "sha256"),
                Fichier = @"plugins\" + p[1]
            };
        }

        static AFaire ChezHangar(string p)
        {
            string api = "https://hangar.papermc.io/api/v1/projects/" + p;
            string version = Web.Texte(api + "/latestrelease").Trim();
            var v = Web.LireJson(api + "/versions/" + Uri.EscapeDataString(version));
            var jar = Json.Dico(Json.Dico(v, "downloads"), "PAPER");
            return new AFaire
            {
                Nom = p + " " + version,
                Url = Json.Texte(jar, "downloadUrl"),
                Sha256 = Json.Texte(Json.Dico(jar, "fileInfo"), "sha256Hash"),
                Fichier = @"plugins\" + p + ".jar",
                VersionsPaper = VersionsPaper(v)
            };
        }

        // Voyage avec le monde : un par ligne, les ViaVersion et ViaBackwards pas pris à la création (Geyser et Floodgate :
        // au registre, ReglerBedrock).
        public const string AAjouter = "cloudex-a-ajouter.txt";

        public static void NoterAAjouter(string dossier, IEnumerable<string> fichiers)
        {
            string f = Path.Combine(dossier, "plugins", AAjouter);
            var noms = fichiers.Select(x => x.Substring(x.LastIndexOf('\\') + 1)).ToArray();
            if (noms.Length == 0) { File.Delete(f); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllLines(f, noms);
        }

        static List<string> LireAAjouter(string dossier)
        {
            string f = Path.Combine(dossier, "plugins", AAjouter);
            var noms = File.Exists(f) ? File.ReadAllLines(f) : new string[0];
            return Via.Select(v => v + ".jar").Where(v => noms.Contains(v)).Select(v => @"plugins\" + v).ToList();
        }

        // DeserializeObject rend les tableaux en object[], jamais en ArrayList.
        public static List<string> VersionsPaper(Dictionary<string, object> version)
        {
            var plateformes = Json.Dico(version, "platformDependencies");
            object paper;
            if (plateformes == null || !plateformes.TryGetValue("PAPER", out paper)) return null;
            return Val.Liste(paper).Select(x => Convert.ToString(x)).ToList();
        }

        public static bool AMettreAJour(string dossier)
        {
            string plugins = Path.Combine(dossier, "plugins");
            if (File.Exists(Path.Combine(plugins, Garder))) return false;
            if (File.Exists(Path.Combine(plugins, AAjouter))) return true;
            var connus = Geyser.Select(p => p[1]).Concat(Via.Select(p => p + ".jar"));
            return connus.Any(n => File.Exists(Path.Combine(plugins, n)));
        }

        static readonly object verrouPrecharge = new object();

        public static string EnReserve(AFaire p)
        {
            return Path.Combine(p.Fichier == "server.jar" ? Paper.Reserve : Path.Combine(Chemins.Cache, "plugins"), p.Sha256.ToLowerInvariant() + ".jar");
        }

        public static List<string> Precharger(IEnumerable<AFaire> aPrendre, Releve derniers)
        {
            var rates = new List<string>();
            lock (verrouPrecharge)
            {
                foreach (var p in aPrendre)
                {
                    if (string.IsNullOrEmpty(p.Sha256) || File.Exists(EnReserve(p))) continue;
                    try
                    {
                        Web.Fichier(p.Url, EnReserve(p), p.Sha256, (fait, total) => { }, CancellationToken.None);
                        Program.JournalFichier("[Appli] " + p.Nom + " téléchargé d'avance : il sera mis au prochain démarrage.");
                    }
                    catch (Exception ex)
                    {
                        rates.Add(p.Nom);
                        Program.JournalFichier("[Appli] " + p.Nom + " pas téléchargé d'avance (nouvel essai plus tard) : " + ex.Message);
                    }
                }
                string dossier = Path.Combine(Chemins.Cache, "plugins");
                // Un site muet : on ne sait pas lesquels de ses fichiers servent encore.
                if (derniers.Muets.Count > 0 || !Directory.Exists(dossier)) return rates;
                var gardes = new HashSet<string>(derniers.Where(p => !string.IsNullOrEmpty(p.Sha256))
                    .Select(p => Path.GetFileName(EnReserve(p))), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(dossier))
                    if (!gardes.Contains(Path.GetFileName(f)))
                        try { File.Delete(f); } catch { }
            }
            return rates;
        }

        // Sans le verrou du préchargement, qui peut être en plein téléchargement : une copie ratée attend, sans .tmp dans
        // le monde.
        static bool DepuisReserve(AFaire p, string chemin)
        {
            if (string.IsNullOrEmpty(p.Sha256)) return false;
            string r = EnReserve(p), tmp = chemin + ".tmp";
            try
            {
                if (!File.Exists(r)) return false;
                if (!string.Equals(Nuage.HacherFichier(r), p.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(r);
                    return false;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                File.Copy(r, tmp, true);
                if (File.Exists(chemin)) File.Delete(chemin);
                File.Move(tmp, chemin);
                return true;
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] " + p.Nom + " pas copié depuis la réserve : " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        public static bool DeBedrock(string fichier) { return Geyser.Any(g => fichier == @"plugins\" + g[1]); }
        public static bool DeBedrock(AFaire p) { return DeBedrock(p.Fichier); }
        public static bool DeVia(string fichier) { return Via.Any(v => fichier == @"plugins\" + v + ".jar"); }

        public static bool RetirerBedrock(string dossier)
        {
            var la = Geyser.Select(g => Path.Combine(dossier, "plugins", g[1])).Where(File.Exists).ToList();
            foreach (string f in la) File.Delete(f);
            return la.Count > 0;
        }

        // Retirés, leurs réglages et leurs clés restent : les joueurs Bedrock retrouvent tout si on les remet.
        public static List<string> ReglerBedrock(string dossier, bool? voulu, List<AFaire> plusTard)
        {
            var faits = new List<string>();
            string plugins = Path.Combine(dossier, "plugins");
            if (voulu == null || File.Exists(Path.Combine(plugins, Garder))) return faits;
            var la = Geyser.Select(g => Path.Combine(plugins, g[1])).Where(File.Exists).ToList();
            if (voulu == false)
            {
                if (RetirerBedrock(dossier)) faits.Add("Geyser et Floodgate retirés");
                return faits;
            }
            if (la.Count == Geyser.Length) return faits;
            var derniers = DerniersEnCache(true);
            if (derniers.SansGeyser) throw new Exception("panne temporaire chez GeyserMC, nouvel essai au prochain démarrage");
            var aPoser = derniers.Where(p => DeBedrock(p) && !File.Exists(Path.Combine(dossier, p.Fichier))).ToList();
            var poses = aPoser.TakeWhile(p => DepuisReserve(p, Path.Combine(dossier, p.Fichier))).ToList();
            if (poses.Count < aPoser.Count)
            {
                foreach (var p in poses) File.Delete(Path.Combine(dossier, p.Fichier));
                plusTard.AddRange(aPoser);
                return faits;
            }
            if (!File.Exists(Path.Combine(plugins, @"Geyser-Spigot\config.yml"))) Creation.PoserConfigGeyser(dossier);
            faits.Add(string.Join(" et ", poses.Select(p => p.Nom)) + " mis");
            return faits;
        }

        // Seulement ce qui est déjà dans la réserve : le lancement n'attend pas, le reste (plusTard) vient pendant la partie.
        public static List<string> MettreAJour(string dossier, List<AFaire> plusTard, string dossierAot = null, string jvm = null)
        {
            var faits = new List<string>();
            if (!AMettreAJour(dossier)) return faits;
            // Même vieilles de plus de 50 min : ce sont celles de la réserve.
            var derniers = DerniersEnCache(true);
            foreach (var p in derniers)
            {
                string chemin = Path.Combine(dossier, p.Fichier);
                if (!File.Exists(chemin) || string.Equals(Nuage.HacherFichier(chemin), p.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
                if (DepuisReserve(p, chemin)) faits.Add(p.Nom);
                else plusTard.Add(p);
            }
            var attendus = LireAAjouter(dossier);
            foreach (string f in attendus.ToList())
            {
                string chemin = Path.Combine(dossier, f);
                var p = derniers.FirstOrDefault(x => x.Fichier == f);
                bool la = File.Exists(chemin);
                if (!la && p == null) continue;
                if (!la && !DepuisReserve(p, chemin)) { plusTard.Add(p); continue; }
                if (!la) faits.Add(p.Nom);
                attendus.Remove(f);
            }
            NoterAAjouter(dossier, attendus);
            var chunky = derniers.FirstOrDefault(p => p.Fichier == PreGeneration.Plugin);
            if (chunky != null && !PreGeneration.Installe(dossier) && chunky.VersionsPaper != null
                && chunky.VersionsPaper.Contains(PreGeneration.VersionPaper(dossier) ?? ""))
            {
                if (DepuisReserve(chunky, Path.Combine(dossier, chunky.Fichier))) faits.Add(chunky.Nom + " (pré-génération du monde)");
                else plusTard.Add(chunky);
            }
            try
            {
                var paper = Paper.MiseAJour(dossier);
                if (dossierAot != null)
                {
                    string pret = ProchainPaper.Poser(dossier, dossierAot, Chemins.Java, jvm);
                    if (pret != null)
                    {
                        faits.Add(pret);
                        paper = Paper.MiseAJour(dossier);
                    }
                }
                if (paper != null && dossierAot != null && File.Exists(EnReserve(paper)) && ProchainPaper.Attendre(dossier, dossierAot, Chemins.Java, jvm))
                    Program.JournalFichier("[Appli] " + paper.Nom + " attend son démarrage rapide, préparé quand l'appli ne fait rien.");
                else if (paper != null)
                {
                    if (DepuisReserve(paper, Path.Combine(dossier, paper.Fichier))) faits.Add(paper.Nom);
                    else plusTard.Add(paper);
                }
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Dernier build de Paper pas vérifié : " + ex.Message); }
            return faits;
        }
    }

    // Le code du serveur arrive au plugin par Variables, jamais écrit dans le monde, qui voyage chez chacun.
    static class PluginCloudex
    {
        public const string Fichier = @"plugins\Cloudex.jar";

        // toujours : même sur un serveur que l'appli ne tient pas à jour (connexion directe : la garde).
        public static bool Installer(string dossier, bool toujours = false)
        {
            if (!toujours && !Plugins.AMettreAJour(dossier)) return false;
            byte[] jar = Ressources.Lire("Cloudex.jar");
            if (jar == null) return false;
            string chemin = Path.Combine(dossier, Fichier.Replace('\\', Path.DirectorySeparatorChar));
            if (File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(jar)) return false;
            ServeurPvp.Ecrire(chemin, jar);
            return true;
        }

        // Le code pour la garde d'un serveur déjà lancé, s'il change. Dans app\serveurs\<id>, qui ne voyage pas avec le monde.
        static string FichierCode(string id) { return Path.Combine(Path.GetDirectoryName(ServeurLocal.Pour(id).Ports), "code-garde.txt"); }

        public static void RangerCode(InfosServeur s)
        {
            try
            {
                string f = FichierCode(s.Id);
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, s.Code);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Variables(ProcessStartInfo infos, InfosServeur s, string jeton = null)
        {
            if (s == null || string.IsNullOrEmpty(s.Code) || string.IsNullOrEmpty(Connexion.Url)) return;
            infos.EnvironmentVariables["CLOUDEX_WORKER"] = Connexion.Url;
            infos.EnvironmentVariables["CLOUDEX_CODE"] = s.Code;
            infos.EnvironmentVariables["CLOUDEX_CODE_FICHIER"] = FichierCode(s.Id);
            RangerCode(s);
            if (jeton != null) infos.EnvironmentVariables["CLOUDEX_JETON"] = jeton;   // preuve que c'est l'hôte : lien des agents (Ia.java)
            infos.EnvironmentVariables["CLOUDEX_SERVEUR"] = s.Id;
            infos.EnvironmentVariables["CLOUDEX_NOM"] = s.Nom ?? s.Id;
            string adresse = Json.Texte(s.Adresses, "java");
            if (!string.IsNullOrEmpty(adresse)) infos.EnvironmentVariables["CLOUDEX_ADRESSE"] = adresse;
            string site = Instance.PageSite(s.Id);
            if (site != null) infos.EnvironmentVariables["CLOUDEX_SITE"] = site;
        }
    }

    // Sans bibliothèque YAML. Retrait de 2 espaces depuis la config v10 de Geyser, 4 avant. Geyser réécrit le fichier à
    // sa façon : seules les valeurs comptent.
    class ConfigYaml
    {
        readonly List<string> lignes;
        readonly string finDeLigne;
        static readonly Regex Cle = new Regex(@"^( *)([A-Za-z0-9_-]+):(?:[ \t]+(.*?))?[ \t]*$");

        public ConfigYaml(string texte)
        {
            finDeLigne = texte.Contains("\r\n") ? "\r\n" : "\n";
            lignes = texte.Replace("\r\n", "\n").Split('\n').ToList();
        }

        public string Texte()
        {
            return string.Join(finDeLigne, lignes);
        }

        public void Regler(string chemin, string valeur)
        {
            if (Valeur(chemin) != valeur) Ecrire(chemin, valeur);
        }

        public void ReglerListe(string chemin, string[] valeurs)
        {
            var l = Liste(chemin);
            if (l == null || !l.SequenceEqual(valeurs))
                Ecrire(chemin, "[" + string.Join(", ", valeurs.Select(v => "\"" + v + "\"")) + "]");
        }

        public string Valeur(string chemin)
        {
            int i = Trouver(chemin);
            return i < 0 ? null : SansGuillemets(Cle.Match(lignes[i]).Groups[3].Value);
        }

        public List<string> Liste(string chemin)
        {
            int i = Trouver(chemin);
            if (i < 0) return null;
            string v = Cle.Match(lignes[i]).Groups[3].Value.Trim();
            if (v.StartsWith("["))
                return v.Trim('[', ']').Split(',').Select(SansGuillemets).Where(x => x != "").ToList();
            if (v != "") return new List<string> { SansGuillemets(v) };
            var l = new List<string>();
            for (int j = i + 1; j < FinBloc(i); j++)
            {
                string t = lignes[j].Trim();
                if (t.StartsWith("-")) l.Add(SansGuillemets(t.Substring(1)));
            }
            return l;
        }

        public bool Reprendre(ConfigYaml modele)
        {
            bool change = false;
            var pile = new List<KeyValuePair<int, string>>();
            foreach (var l in modele.lignes)
            {
                var m = Cle.Match(l);
                if (Vide(l) || !m.Success) continue;
                while (pile.Count > 0 && pile[pile.Count - 1].Key >= m.Groups[1].Length) pile.RemoveAt(pile.Count - 1);
                pile.Add(new KeyValuePair<int, string>(m.Groups[1].Length, m.Groups[2].Value));
                string chemin = string.Join("/", pile.Select(p => p.Value)), valeur = m.Groups[3].Value;
                if (valeur == "" || Valeur(chemin) == SansGuillemets(valeur)) continue;
                Ecrire(chemin, valeur);
                change = true;
            }
            return change;
        }

        static string SansGuillemets(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[s.Length - 1] == s[0]) s = s.Substring(1, s.Length - 2);
            return s;
        }

        static bool Vide(string l)
        {
            string t = l.Trim();
            return t.Length == 0 || t.StartsWith("#");
        }

        static int Retrait(string l)
        {
            int i = 0;
            while (i < l.Length && l[i] == ' ') i++;
            return i;
        }

        int Trouver(string chemin)
        {
            var pile = new List<KeyValuePair<int, string>>();
            for (int i = 0; i < lignes.Count; i++)
            {
                var m = Cle.Match(lignes[i]);
                if (!m.Success) continue;
                int r = m.Groups[1].Length;
                while (pile.Count > 0 && pile[pile.Count - 1].Key >= r) pile.RemoveAt(pile.Count - 1);
                pile.Add(new KeyValuePair<int, string>(r, m.Groups[2].Value));
                if (string.Join("/", pile.Select(p => p.Value)) == chemin) return i;
            }
            return -1;
        }

        int FinBloc(int i)
        {
            int r = Retrait(lignes[i]), fin = i + 1;
            for (int j = i + 1; j < lignes.Count; j++)
            {
                if (Vide(lignes[j])) continue;
                int rj = Retrait(lignes[j]);
                if (rj > r || (rj == r && lignes[j].TrimStart().StartsWith("-"))) fin = j + 1;
                else break;
            }
            return fin;
        }

        void Ecrire(string chemin, string valeur)
        {
            int i = Trouver(chemin);
            if (i >= 0)
            {
                var m = Cle.Match(lignes[i]);
                lignes.RemoveRange(i + 1, FinBloc(i) - i - 1);
                lignes[i] = m.Groups[1].Value + m.Groups[2].Value + ": " + valeur;
                return;
            }
            var parties = chemin.Split('/');
            int k = parties.Length - 1, parent = -1;
            for (; k > 0; k--)
                if ((parent = Trouver(string.Join("/", parties.Take(k)))) >= 0) break;
            int pas = lignes.Where(l => !Vide(l)).Select(Retrait).Where(r => r > 0).DefaultIfEmpty(2).Min();
            int retrait = 0, ou = lignes.Count;
            if (parent >= 0)
            {
                var m = Cle.Match(lignes[parent]);
                if (m.Groups[3].Value == "{}") lignes[parent] = m.Groups[1].Value + m.Groups[2].Value + ":";
                retrait = Retrait(lignes[parent]) + pas;
                ou = FinBloc(parent);
            }
            else
                while (ou > 0 && lignes[ou - 1].Trim() == "") ou--;
            var nouvelles = new List<string>();
            for (int s = k; s < parties.Length; s++)
                nouvelles.Add(new string(' ', retrait + (s - k) * pas) + parties[s] + ":" + (s == parties.Length - 1 ? " " + valeur : ""));
            lignes.InsertRange(ou, nouvelles);
        }
    }
}
