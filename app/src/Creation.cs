// Création d'un serveur depuis l'appli, réservée à l'admin (sa clé n'est que sur son PC,
// dans app\src\cle-admin.txt, jamais distribuée) :
// 1. le Worker vérifie l'identifiant et le sous-domaine (rien n'est encore enregistré) ;
// 2. s'il reste un emplacement libre sur le relais (VPS), le Worker le donne à l'étape 5,
//    sans rien à valider. Sinon, l'admin valide un nouvel agent playit sur playit.gg : on en récupère la clé. S'il a
//    retiré d'avance l'adresse d'un serveur, le nouveau la reprend à l'étape 5, sans rien à
//    valider. Quand le compte playit n'en permet pas plus, il choisit plutôt un serveur dont
//    l'adresse (l'agent) passera au nouveau à l'étape 5 : celui-là garde son monde, mais plus
//    d'adresse ;
// 3. Paper et les plugins de tous les serveurs (Geyser, Floodgate, ViaVersion,
//    ViaBackwards) sont téléchargés dans serveurs\<id>.creation, sha256 vérifiés ;
// 4. un premier lancement de Paper crée le monde et les réglages : s'il échoue, rien
//    n'est enregistré ;
// 5. le dossier prend sa place dans serveurs\<id>, puis le Worker enregistre le serveur
//    (code d'accès, clé playit, sous-domaine) ; si l'enregistrement échoue, le dossier
//    retourne dans serveurs\<id>.creation et rien n'est enregistré. L'appli l'héberge ensuite
//    pour l'envoyer au cloud ; le Worker crée le DNS dès que les tunnels playit existent.
// Une partie de Sons of the Forest (Jeu = « sotf ») n'est qu'enregistrée : rien à télécharger
// ni à lancer, ni tunnel. Le premier qui l'héberge y met la partie multijoueur la plus récente
// de son jeu (PartieSotf.Importer, voir Sotf.cs).
// Un monde Palworld (Jeu = « palworld ») passe toujours par le relais : le serveur dédié est
// installé (SteamCMD), puis le monde est soit importé (copie d'un dossier de monde de ce PC,
// jamais déplacé), soit créé par un premier lancement ; le Worker l'enregistre avec son
// identifiant de monde et un mot de passe du jeu tiré au sort.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SurvieGifi
{
    static class Admin
    {
        public static string Cle;   // null : ce PC n'est pas celui de l'admin

        // Installation guidée : la clé de ce PC (Installation.cs) ; sinon celle du dossier des sources.
        public static void Charger()
        {
            Cle = null;
            if (Connexion.Installation != null) { Cle = CleInstallee.Lire(Connexion.Installation); return; }
            try { if (File.Exists(Chemins.CleAdmin)) Cle = File.ReadAllText(Chemins.CleAdmin).Trim(); }
            catch { }
            if (Cle == "") Cle = null;
        }
    }

    // Téléchargements depuis les sites de PaperMC et de GeyserMC.
    static class Web
    {
        static HttpWebRequest Requete(string url, int delai)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "ServeurMinecraft-appli/7 (survie-gifi)";
            req.Timeout = delai;
            req.ReadWriteTimeout = delai;
            return req;
        }

        public static string Texte(string url, int delai = 20000)
        {
            using (var rep = Requete(url, delai).GetResponse())
            using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                return lecteur.ReadToEnd();
        }

        public static Dictionary<string, object> LireJson(string url)
        {
            var d = Json.Serialiseur.DeserializeObject(Texte(url)) as Dictionary<string, object>;
            if (d == null) throw new Exception("réponse illisible de " + new Uri(url).Host);
            return d;
        }

        // Le fichier n'est mis en place que si son sha256 est celui annoncé par le site.
        public static void Fichier(string url, string destination, string sha256, Action<long, long> progression, CancellationToken annulation)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(sha256)) throw new Exception("adresse ou empreinte manquante pour " + Path.GetFileName(destination));
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporaire = destination + ".telechargement";
            string obtenu;
            using (var rep = Requete(url, 60000).GetResponse())
            using (var entree = rep.GetResponseStream())
            using (var sortie = new FileStream(temporaire, FileMode.Create, FileAccess.Write))
            using (var sha = SHA256.Create())
            {
                long total = rep.ContentLength, fait = 0;
                var tampon = new byte[81920];
                int n;
                while ((n = entree.Read(tampon, 0, tampon.Length)) > 0)
                {
                    annulation.ThrowIfCancellationRequested();
                    sortie.Write(tampon, 0, n);
                    sha.TransformBlock(tampon, 0, n, null, 0);
                    fait += n;
                    progression(fait, total);
                }
                sha.TransformFinalBlock(tampon, 0, 0);
                obtenu = Nuage.Hex(sha.Hash);
            }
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

        // Versions finales (ni pré-version ni rc) depuis la 1.21, la plus récente d'abord :
        // le Java 25 de l'appli ne fait pas forcément tourner les plus anciennes.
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
                        if (s != null && VersionFinale.IsMatch(s) && Comparer(s, "1.21") >= 0) liste.Add(s);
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

        // Dernier build de la version : adresse et sha256 du jar, numéro et canal du build.
        public static string[] Build(string version)
        {
            var v = Web.LireJson(Api + "/versions/" + version);
            long javaMin = Json.Nombre(Json.Dico(Json.Dico(Json.Dico(v, "version"), "java"), "version"), "minimum");
            if (javaMin > 25) throw new Exception("Minecraft " + version + " demande Java " + javaMin + ", l'appli a Java 25");
            var b = Web.LireJson(Api + "/versions/" + version + "/builds/latest");
            var jar = Json.Dico(Json.Dico(b, "downloads"), "server:default");
            return new[] { Json.Texte(jar, "url"), Json.Texte(Json.Dico(jar, "checksums"), "sha256"), Json.Texte(b, "id"), Json.Texte(b, "channel") };
        }

        // Paper d'un serveur remis au dernier build STABLE de SA version de Minecraft avant chaque
        // lancement (Plugins.MettreAJour), jamais une autre version : le monde n'est pas converti,
        // les plugins restent compatibles. Les builds corrigent les failles qui font planter ou
        // ramer un serveur (26.3 build 277, 12/12/2026 : cartes qui saturaient le réseau d'un
        // joueur) ; petit-bois tournait encore sur le build 273 du 01/12. Seul un server.jar
        // reconnu comme un build plus ancien de cette version est remplacé : ni un build plus
        // récent (alpha mis à la main), ni un autre serveur que Paper. Comme les plugins : pas sur un
        // serveur sans les plugins de Cloudex (« test ») ni marqué Plugins.Garder.
        public class DernierBuild
        {
            public Plugins.AFaire Jar;        // null : pas de build stable, ou Fill injoignable
            public HashSet<string> Anciens;   // sha256 des builds plus anciens de la version
            public DateTime Lu;
        }

        static readonly Dictionary<string, DernierBuild> derniers = new Dictionary<string, DernierBuild>();
        static readonly object verrou = new object();

        // Au plus 5 s d'attente au démarrage. Un échec est retenu aussi (Jar null) : pas de nouvel
        // essai avant la vérification de l'heure suivante (Relire).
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
            var d = new DernierBuild
            {
                Jar = new Plugins.AFaire
                {
                    Nom = "Paper " + version + " build " + Val.Entier(stable, "id"),
                    Url = Json.Texte(jar, "url"),
                    Sha256 = sha(stable),
                    Fichier = "server.jar"
                },
                Anciens = new HashSet<string>(tous.Where(b => Val.Entier(b, "id") < Val.Entier(stable, "id")).Select(sha).Where(h => h.Length == 64)),
                Lu = DateTime.Now
            };
            return string.IsNullOrEmpty(d.Jar.Url) || d.Jar.Sha256.Length != 64 ? null : d;
        }

        // Le build à mettre dans ce serveur, ou null (déjà au dernier, version inconnue, jar pas
        // reconnu). Ce qui a été lu pendant l'heure (Relire) suffit : le démarrage n'attend Fill
        // qu'au premier lancement de cette version depuis l'ouverture de l'appli.
        public static Plugins.AFaire MiseAJour(string dossier)
        {
            string version = PreGeneration.VersionPaper(dossier);
            if (version == null || !VersionFinale.IsMatch(version)) return null;
            DernierBuild d;
            lock (verrou) derniers.TryGetValue(version, out d);
            if (d == null) d = Lire(version);
            if (d.Jar == null) return null;
            string h = (Nuage.HacherFichier(Path.Combine(dossier, "server.jar")) ?? "").ToLowerInvariant();
            return h != d.Jar.Sha256 && d.Anciens.Contains(h) ? d.Jar : null;
        }

        // Avec la vérification des plugins, toutes les heures : les versions déjà lues sont relues.
        public static void Relire()
        {
            List<string> versions;
            lock (verrou) versions = derniers.Where(p => DateTime.Now - p.Value.Lu > TimeSpan.FromMinutes(50)).Select(p => p.Key).ToList();
            foreach (var v in versions) Lire(v);
            try { Menage(); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Réserve de Paper pas rangée : " + ex.Message); }
        }

        // Réserve des jars de Paper (app\cache\paper), à part de celle des plugins : son ménage
        // (Plugins.Precharger) ne sait pas quels builds de Paper servent encore, l'appli rouverte
        // n'ayant rien relu. Ici, un jar qui n'est plus le dernier part au bout de 7 jours.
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

    // Réglages choisis dans le dialogue de création. Tout est vérifié ici : rien de ce qui vient
    // de la page n'entre tel quel dans server.properties ni dans une commande de la console.
    class ReglagesServeur
    {
        public string Mode = "survival", Difficulte = "normal", TypeMonde = "normal", Graine = "", Description = "";
        public bool Hardcore, Structures = true, Pvp = true, GarderInventaire, ListeBlanche,
            Monstres = true, Nether = true, Phantoms = true, BlocsCommande, Vol;
        public int JoueursMax = 20, DistanceVue = 10, DistanceSimulation = Performances.Simulation, ProtectionSpawn = 0, Sommeil = 100;
        public List<string> Operateurs = new List<string>(), Autorises = new List<string>();

        static readonly Regex Pseudo = new Regex("^[A-Za-z0-9_]{3,16}$");

        public static ReglagesServeur Depuis(Dictionary<string, object> d)
        {
            var r = new ReglagesServeur();
            if (d == null) return r;
            r.Mode = Choix(d, "mode", r.Mode, "survival", "creative", "adventure", "spectator");
            r.Difficulte = Choix(d, "difficulte", r.Difficulte, "peaceful", "easy", "normal", "hard");
            r.TypeMonde = Choix(d, "typeMonde", r.TypeMonde, "normal", "flat", "amplified", "large_biomes");
            r.Graine = Texte(d, "graine", 64);
            r.Description = Texte(d, "description", 100);
            r.Hardcore = Oui(d, "hardcore", r.Hardcore);
            if (r.Hardcore) r.Difficulte = "hard";   // Minecraft l'impose de toute façon
            r.Structures = Oui(d, "structures", r.Structures);
            r.Pvp = Oui(d, "pvp", r.Pvp);
            r.GarderInventaire = Oui(d, "garderInventaire", r.GarderInventaire);
            r.ListeBlanche = Oui(d, "listeBlanche", r.ListeBlanche);
            r.Monstres = Oui(d, "monstres", r.Monstres);
            r.Nether = Oui(d, "nether", r.Nether);
            r.Phantoms = Oui(d, "phantoms", r.Phantoms);
            r.BlocsCommande = Oui(d, "blocsCommande", r.BlocsCommande);
            r.Vol = Oui(d, "vol", r.Vol);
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

        // Booléen de la page, ou « true »/« false » de l'option de test --creer.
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

        // Pseudos Java, en liste ou séparés par des virgules, des espaces ou des retours à la ligne.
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

        // Lignes de server.properties, en plus de l'écoute (fixée par la création).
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
            if (!ReglesDepuis1219(version))
                lignes.AddRange(new[]
                {
                    "pvp=" + Bool(Pvp), "enable-command-block=" + Bool(BlocsCommande),
                    "spawn-monsters=" + Bool(Monstres), "allow-nether=" + Bool(Nether)
                });
            return string.Join("\n", lignes) + "\n";
        }

        // Règles de jeu à régler par la console (elles vivent dans le monde) : nom pour cette
        // version (snake_case depuis Minecraft 1.21.11), valeur. Les quatre règles de 1.21.9 sont
        // toujours données, leur défaut n'étant pas celui de server.properties ; les autres,
        // seulement quand elles diffèrent du défaut.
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
            if (!Phantoms) regle("spawn_phantoms", "doInsomnia", "false");
            if (Sommeil != 100) regle("players_sleeping_percentage", "playersSleepingPercentage", Sommeil.ToString());
            return r;
        }
    }

    class Creation
    {
        public string Id, Nom, Version;
        public string Jeu;                                     // « sotf » : partie de Sons of the Forest ; « palworld » ; sinon Minecraft
        public string SourcePalworld;                          // Palworld : dossier d'un monde à importer (null : monde neuf)
        public string MondePalworld;                           // … son identifiant, une fois choisi
        public string SourceMinecraft;                         // Minecraft : dossier d'une survie à importer (null : monde neuf), voir Mondes.cs
        string origine;                                        // … son empreinte, gardée au registre : le même monde n'est pas importé deux fois
        public bool Tunnel;                                    // joignable d'Internet, à une adresse
        public string Domaine;                                 // … le domaine choisi (installation guidée), null : celui des réglages
        public string Adresse { get { return Domaine != null ? Id + "." + Domaine : Instance.Adresse(Id); } }
        public string PrendreAdresseDe;                        // serveur dont l'adresse passe à celui-ci (null : nouvel agent)
        public bool AdresseLibre;                              // reprend une adresse retirée par l'admin (registre.adressesLibres)
        public bool Relais;                                    // prend un emplacement libre du relais (VPS), sans playit
        public bool SurRelais;                                 // le Worker lui a donné un emplacement du relais (sa page est alors à son adresse)
        public ReglagesServeur Reglages = new ReglagesServeur();
        public readonly List<string> Remarques = new List<string>();   // réglages qui n'ont pas pris
        public string Code;                                    // code d'accès, une fois enregistré
        public Action<string, string, long, long> Etape;       // étape, texte, fait, total
        public Action<string> LienPlayit;                      // page playit.gg à ouvrir
        public CancellationToken Annulation;
        public Action<ConversionCoop, Dictionary<string, object>> Conversion;   // partie en coop : la vue la convertit

        public const int PortLocal = 25005;   // comme Survie Lagon ; un PC n'héberge qu'un serveur à la fois
        public static readonly Regex IdValide = new Regex("^[a-z0-9]([a-z0-9-]{0,30}[a-z0-9])?$");

        public bool Sotf { get { return Jeu == "sotf"; } }
        public bool Palworld { get { return Jeu == "palworld"; } }

        string Dossier { get { return Path.Combine(Chemins.Serveurs, Id); } }

        // Tout se passe ici, hors de la fenêtre. Renvoie la réponse du Worker (serveur enregistré).
        public Dictionary<string, object> Lancer()
        {
            if (Admin.Cle == null) throw new Exception("seul l'admin peut créer un serveur");
            if (!IdValide.IsMatch(Id ?? "") || Id.Length < 2)
                throw new Exception((Sotf ? "identifiant" : "adresse") + " invalide : lettres minuscules, chiffres et tirets");
            if (!Sotf && !Palworld && !Paper.VersionFinale.IsMatch(Version ?? "")) throw new Exception("version de Minecraft invalide");
            // Sons of the Forest aussi : un dossier resté là partirait au cloud comme la partie.
            if (Directory.Exists(Dossier) && Directory.EnumerateFileSystemEntries(Dossier).Any())
                throw new Exception("le dossier serveurs\\" + Id + " existe déjà sur ce PC");
            if (Sotf) return EnregistrerSotf();
            if (Palworld) return CreerPalworld();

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
            Verifier(Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));

            string clePlayit = null;
            if (Tunnel && !Relais && PrendreAdresseDe == null && !AdresseLibre) clePlayit = ClePlayit(FichierPlayit);

            string temp = Dossier + ".creation";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                Telecharger(temp);
                Preparer(temp);
                if (SourceMinecraft != null)
                    MondesSolo.Copier(SourceMinecraft, temp, (fait, total) => Etape("lancement", "Copie du monde (l'original n'est pas touché)…", fait, total), Annulation);
                PremierLancement(temp);
                ReglerGeyser(temp, null);
            }
            catch
            {
                try { Directory.Delete(temp, true); }
                catch { }
                throw;
            }

            Etape("enregistrement", PrendreAdresseDe != null && Tunnel && !Relais
                ? "Enregistrement du serveur (l'adresse de « " + PrendreAdresseDe + " » passe à celui-ci)…"
                : AdresseLibre && Tunnel && !Relais ? "Enregistrement du serveur (il reprend une adresse retirée)…" : "Enregistrement du serveur…", 0, 0);
            corps = Corps();
            if (clePlayit != null) corps["playit"] = clePlayit;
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
            // Un Worker d'avant les adresses retirées ignore adresseLibre : le serveur est alors sans adresse.
            SurRelais = Tunnel && Relais && !string.IsNullOrEmpty(Json.Texte(r.Donnees, "relais"));
            if (Tunnel && Relais && string.IsNullOrEmpty(Json.Texte(r.Donnees, "relais")))
                Remarques.Add("le cloud ne lui a pas donné d'adresse (Worker pas à jour ?) : « Lui donner une adresse » le rattrapera");
            if (Tunnel && AdresseLibre && string.IsNullOrEmpty(Json.Texte(r.Donnees, "playit")))
                Remarques.Add("le cloud ne lui a pas donné l'adresse retirée (Worker pas à jour ?) : il est créé sans adresse, « Lui donner une adresse » le rattrapera");
            return r.Donnees;
        }

        // Les deux derniers gestes d'une création, dans cet ordre : le dossier préparé prend sa place,
        // puis le serveur est enregistré. Dans l'autre sens, un dossier qui ne se déplaçait pas laissait
        // un serveur enregistré sans dossier, impossible à recréer (« un serveur porte déjà cette
        // adresse »). Si l'enregistrement échoue, le dossier retourne de côté : rien n'est enregistré
        // et un nouvel essai repart de zéro.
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
                        + raison + ") : ferme ce qui l'utilise et recommence, rien n'a été enregistré");
                Thread.Sleep(500);
            }
        }

        // Partie de Sons of the Forest : seulement l'enregistrement (code d'accès), sans adresse ni
        // clé playit. Le cloud reste vide jusqu'au premier hébergement.
        Dictionary<string, object> EnregistrerSotf()
        {
            Etape("enregistrement", "Enregistrement de la partie…", 0, 0);
            Annulation.ThrowIfCancellationRequested();
            var r = Nuage.Appeler("POST", "/admin/serveur", Corps(), null, Admin.Cle, 30000, "");
            Verifier(r);
            Code = Json.Texte(r.Donnees, "code");
            return r.Donnees;
        }

        // Monde Palworld : toujours sur le relais (le jeu se joint en UDP, à une adresse fixe).
        Dictionary<string, object> CreerPalworld()
        {
            Tunnel = Relais = true;
            string compteSteam = null;   // partie en coop : celui de l'hôte
            Etape("verif", "Vérification du nom et de l'adresse…", 0, 0);
            if (SourcePalworld != null)
            {
                var monde = global::SurvieGifi.Palworld.DecrireMonde(SourcePalworld);
                if (monde == null) throw new Exception("pas de monde Palworld (Level.sav) dans " + SourcePalworld);
                if (Json.Vrai(monde, "coop"))
                {
                    compteSteam = Json.Texte(monde, "steam");
                    if (compteSteam == null)
                        throw new Exception("le compte Steam de l'hôte est inconnu : choisis la partie dans son dossier d'origine, SaveGames\\<compte Steam>");
                }
                MondePalworld = Json.Texte(monde, "monde");
            }
            // Un monde sans identifiant valable (dossier renommé) en reçoit un neuf : seule la carte
            // découverte des joueurs, rangée sous l'ancien nom, ne suivrait pas.
            if (MondePalworld == null) MondePalworld = NouveauMonde();
            var corps = Corps();
            corps["essai"] = true;
            Verifier(Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));

            Etape("telechargement", global::SurvieGifi.Palworld.Installe() ? "Mise à jour du serveur dédié Palworld…" : "Installation du serveur dédié Palworld (plusieurs Go)…", 0, 0);
            global::SurvieGifi.Palworld.Installer(t => { }, (texte, fait, total) => { if (texte != null) Etape("telechargement", texte, fait, total); });
            Annulation.ThrowIfCancellationRequested();

            string temp = Dossier + ".creation";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                if (SourcePalworld != null)
                {
                    Etape("lancement", "Copie du monde (l'original n'est pas touché)…", 0, 0);
                    Directory.Delete(temp);
                    global::SurvieGifi.Palworld.Importer(SourcePalworld, temp, t => { });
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
                    global::SurvieGifi.Palworld.PremierLancement(temp, MondePalworld, Nom, t => { }, Annulation);
                }
                if (!global::SurvieGifi.Palworld.AUnMonde(temp)) throw new Exception("pas de Level.sav dans le monde créé");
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
            SurRelais = !string.IsNullOrEmpty(Json.Texte(r.Donnees, "relais"));
            if (!SurRelais) Remarques.Add("le cloud ne lui a pas donné d'adresse : on ne pourra pas le rejoindre tant qu'il n'en a pas");
            return r.Donnees;
        }

        static string NouveauMonde()
        {
            var octets = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(octets);
            return BitConverter.ToString(octets).Replace("-", "").ToUpperInvariant();
        }

        // Clé playit gardée dès qu'elle est obtenue, là où l'appli la range pour héberger : si la
        // création échoue plus loin, un nouvel essai la reprend au lieu de créer un autre agent
        // (playit gratuit n'en permet que deux).
        string FichierPlayit { get { return ServeurLocal.Pour(Id).Playit; } }

        Dictionary<string, object> Corps()
        {
            var corps = new Dictionary<string, object> { { "id", Id }, { "nom", Nom }, { "nouveau", true }, { "adresses", new Dictionary<string, object>() } };
            if (Sotf) corps["jeu"] = "sotf";
            if (Palworld)
            {
                corps["jeu"] = "palworld";
                corps["palworld"] = new Dictionary<string, object> { { "monde", MondePalworld } };
            }
            if (origine != null) corps["origine"] = origine;
            if (Tunnel) corps["dns"] = Id;
            if (Tunnel && Domaine != null) corps["domaine"] = Domaine;
            if (Tunnel && Relais) corps["relais"] = "libre";
            else if (Tunnel && PrendreAdresseDe != null) corps["prendreAdresseDe"] = PrendreAdresseDe;
            else if (Tunnel && AdresseLibre) corps["adresseLibre"] = true;
            return corps;
        }

        // Refus du Worker (création, adresse donnée, reprise ou retirée) : le message à afficher.
        public static void Verifier(ReponseNuage r)
        {
            if (r.Ok) return;
            string erreur = Json.Texte(r.Donnees, "erreur");
            string donneur = "« " + Json.Texte(r.Donnees, "donneur") + " »";
            switch (erreur)
            {
                case "heberge": throw new Exception(donneur + " est hébergé par " + Json.Texte(r.Donnees, "pseudo") + " en ce moment : son adresse ne peut pas bouger tant qu'il tourne");
                case "dns-manuel": throw new Exception("l'adresse de " + donneur + " est réglée à la main : elle ne peut ni être retirée ni passer à un autre serveur");
                case "sans-adresse": throw new Exception(donneur + " n'a plus d'adresse");
                case "deja-adresse": throw new Exception("ce serveur a déjà une adresse");
                case "relais-plein": throw new Exception("plus aucune adresse libre : rouvre la fenêtre pour voir ce qui reste");
                case "pas-de-libre": throw new Exception("plus aucune adresse retirée à reprendre : rouvre la fenêtre pour voir ce qui reste");
                case "libre-perimee": throw new Exception("l'adresse retirée de « " + Json.Texte(r.Donnees, "nom") + " » n'existe plus chez playit (agent supprimé sur playit.gg ?) : elle n'est plus proposée, rouvre la fenêtre");
                case "route": throw new Exception("le Worker du cloud n'est pas à jour : redéploie-le (worker\\deployer.ps1)");
                case "absent": throw new Exception("le serveur " + donneur + " n'existe plus");
                case "donneur": throw new Exception("serveur à couper invalide");
                case "synchro": throw new Exception("l'adresse de " + donneur + " n'a pas pu être retirée du DNS : " + Json.Texte(r.Donnees, "detail"));
                case "monde-pris": throw new Exception("ce monde est déjà ton serveur « " + Json.Texte(r.Donnees, "nom") + " »");
                case "existe": throw new Exception("un serveur porte déjà cette adresse");
                case "dns-pris": throw new Exception(Json.Texte(r.Donnees, "nom") + " est déjà utilisé : choisis une autre adresse");
                case "sous-domaine": throw new Exception("cette adresse est réservée ou invalide");
                case "dns": throw new Exception("l'adresse n'a pas pu être vérifiée : " + Json.Texte(r.Donnees, "detail"));
                case "domaine": throw new Exception("ce domaine ne peut pas servir d'adresse");
                case "jeton-dns": if (Connexion.Installation != null) throw new Exception("choisis d'abord un domaine pour l'adresse du serveur");
                    throw new Exception("le Worker n'a pas de jeton DNS Cloudflare (secret CF_DNS)");
                case "id": throw new Exception("cette adresse est réservée ou invalide");
                case "nom": throw new Exception("il faut un nom au serveur");
                case "jeu": throw new Exception("le Worker du cloud ne connaît pas ce jeu : redéploie-le (worker\\deployer.ps1)");
                case "monde": throw new Exception("identifiant du monde Palworld invalide");
                case "palworld-relais": throw new Exception("un monde Palworld ne prend pas d'adresse playit");
                case "admin": throw new Exception("la clé d'admin de ce PC est refusée");
                default: throw new Exception("le cloud refuse : " + (erreur ?? r.Code.ToString()));
            }
        }

        // Clé d'un agent playit tout neuf, rangée dans fichier dès qu'elle est obtenue. Aussi pour
        // donner une adresse à un serveur qui n'en a pas (FenetrePrincipale.DonnerAdresse, dans Cloudex.cs).
        public string ClePlayit(string fichier)
        {
            string gardee = null;
            try
            {
                var m = File.Exists(fichier) ? Regex.Match(File.ReadAllText(fichier), "secret_key\\s*=\\s*\"([0-9a-fA-F]+)\"") : null;
                if (m != null && m.Success) gardee = m.Groups[1].Value;
            }
            catch { }
            if (gardee != null)
            {
                Etape("playit", "Vérification du tunnel obtenu lors d'un essai précédent…", 0, 0);
                if (Playit.Appeler("/agents/rundata", new Dictionary<string, object>(), gardee).Statut == "success") return gardee;
            }
            string cle = NouvelAgent();
            Directory.CreateDirectory(Path.GetDirectoryName(fichier));
            File.WriteAllText(fichier, "secret_key = \"" + cle + "\"\n");
            return cle;
        }

        // Nouvel agent playit, validé par l'admin sur playit.gg (connecté à son compte) :
        // mêmes appels que « playit claim » de l'agent officiel.
        string NouvelAgent()
        {
            var octets = new byte[5];
            using (var hasard = RandomNumberGenerator.Create()) hasard.GetBytes(octets);
            string code = Nuage.Hex(octets);
            string url = "https://playit.gg/claim/" + code;
            Etape("playit", "Valide l'ajout du tunnel sur playit.gg (une page vient de s'ouvrir dans ton navigateur).", 0, 0);
            bool ouvert = false;
            var limite = DateTime.Now.AddMinutes(15);
            while (true)
            {
                if (DateTime.Now > limite) throw new Exception("le tunnel n'a pas été validé sur playit.gg dans les 15 minutes");
                Playit.Reponse r = null;
                try
                {
                    r = Playit.Appeler("/claim/setup", new Dictionary<string, object>
                        { { "code", code }, { "agent_type", "self-managed" }, { "version", Playit.Version } }, null);
                }
                catch (WebException) { }
                if (r != null)
                {
                    if (r.Statut != "success") throw new Exception("playit.gg refuse l'ajout du tunnel : " + r.Brut);
                    string etat = r.Donnees as string;
                    if (etat == "UserAccepted") break;
                    if (etat == "UserRejected") throw new Exception("l'ajout du tunnel a été refusé sur playit.gg");
                    if (!ouvert) { LienPlayit(url); ouvert = true; }
                }
                if (Annulation.WaitHandle.WaitOne(1500)) Annulation.ThrowIfCancellationRequested();
            }
            Etape("playit", "Validé sur playit.gg : récupération de la clé du tunnel…", 0, 0);
            for (int essai = 0; essai < 30; essai++)
            {
                Annulation.ThrowIfCancellationRequested();
                try
                {
                    var r = Playit.Appeler("/claim/exchange", new Dictionary<string, object> { { "code", code } }, null);
                    string cle = Json.Texte(r.Donnees as Dictionary<string, object>, "secret_key");
                    if (r.Statut == "success" && cle != null && Regex.IsMatch(cle, "^[0-9a-fA-F]+$")) return cle;
                }
                catch (WebException) { }
                if (Annulation.WaitHandle.WaitOne(2000)) Annulation.ThrowIfCancellationRequested();
            }
            throw new Exception("playit.gg n'a pas donné la clé du tunnel");
        }

        void Telecharger(string temp)
        {
            Etape("telechargement", "Recherche de Paper " + Version + " et des plugins…", 0, 0);
            var liste = new List<Plugins.AFaire>();
            var paper = Paper.Build(Version);
            liste.Add(new Plugins.AFaire { Nom = "Paper " + Version + " build " + paper[2] + (paper[3] == "STABLE" ? "" : " (" + paper[3] + ")"), Url = paper[0], Sha256 = paper[1], Fichier = "server.jar" });
            // Chunky seulement s'il est fait pour cette version de Paper (les autres suivent Paper de près).
            liste.AddRange(Plugins.Derniers().Where(p => p.Fichier != PreGeneration.Plugin || (p.VersionsPaper != null && p.VersionsPaper.Contains(Version))));
            for (int i = 0; i < liste.Count; i++)
            {
                var f = liste[i];
                string texte = (i + 1) + "/" + liste.Count + " : " + f.Nom + "…";
                Web.Fichier(f.Url, Path.Combine(temp, f.Fichier), f.Sha256, (fait, total) => Etape("telechargement", texte, fait, total), Annulation);
            }
        }

        void Preparer(string temp)
        {
            File.WriteAllText(Path.Combine(temp, "eula.txt"),
                "# EULA de Minecraft (https://aka.ms/MinecraftEULA) acceptée par l'admin en créant le serveur.\neula=true\n");
            // Comme Survie Lagon : n'écoute que sur ce PC, seul le tunnel playit y accède.
            File.WriteAllText(Path.Combine(temp, "server.properties"),
                "server-ip=127.0.0.1\nserver-port=" + PortLocal + "\nenable-query=false\nenable-rcon=false\n" +
                Reglages.Proprietes(Nom, Version), new UTF8Encoding(false));
            Performances.MarquerSimulation(temp);   // choisie par l'admin : l'appli n'y touche plus
            // Écrit avant le premier lancement : Geyser complète le reste lui-même, et n'écoute
            // jamais sur toutes les adresses (pas de fenêtre du pare-feu Windows). Premier lancement
            // en RakNet : ReglerGeyser passe ensuite à NetherNet, sans s'inscrire chez Warden d'ici.
            string geyser = Path.Combine(temp, @"plugins\Geyser-Spigot");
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

        // Paper crée le monde et les réglages des plugins, puis s'arrête : un serveur qui ne
        // démarre pas échoue ici, avant d'être enregistré, plutôt que chez un joueur.
        void PremierLancement(string temp)
        {
            bool importe = SourceMinecraft != null;
            Etape("lancement", importe ? "Paper ouvre le monde…" : "Premier lancement de Paper (création du monde)…", 0, 0);
            var infos = new ProcessStartInfo(Chemins.Java,
                "-Xms1G -Xmx2G -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -Dterminal.jline=false -Dterminal.ansi=false -jar server.jar --nogui")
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
            var reponses = new List<string>();   // ce que dit la console une fois le serveur prêt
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
                // Un monde importé peut être à convertir : Paper attend déjà 30 s avant de s'y mettre.
                var limite = DateTime.Now.AddMinutes(importe ? 30 : 5);
                while (!pret.IsSet && !p.HasExited && DateTime.Now < limite && !Annulation.IsCancellationRequested) pret.Wait(500);
                bool ok = pret.IsSet;
                // Les règles de jeu d'un monde importé sont les siennes.
                if (ok && !importe && !p.HasExited && !Annulation.IsCancellationRequested) AppliquerReglages(entree, reponses, dernieres);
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
                    throw new Exception("Paper n'a pas démarré (" + fin + ")");
                }
            }
        }

        static readonly Regex ReponseConsole = new Regex(
            "Game ?rule |Unknown dimension|Incorrect argument for command|Unknown or incomplete command|a server operator|Nothing changed|" +
            "That player does not exist|to the whitelist|already whitelisted");

        // Règles de jeu, opérateurs et liste blanche passent par la console, Paper lancé. Ce qui
        // n'a pas pris (pseudo inconnu chez Mojang, règle absente de cette version) va dans Remarques.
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

            Etape("lancement", "Réglages du monde : règles du jeu, opérateurs, liste blanche…", 0, 0);
            // Paper traite la console dans l'ordre : tout part d'un coup.
            foreach (var c in commandes)
            {
                try { entree.WriteLine(c); }
                catch { }
            }
            // Les pseudos sont vérifiés chez Mojang, un par un : on attend tant que les réponses
            // arrivent, et on n'abandonne qu'après 20 s sans nouvelle (5 min au plus en tout).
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
                if (!Regex.IsMatch(tout, "Game ?rule " + r[0] + " is now set to"))
                    Remarques.Add("la règle « " + r[0] + " » n'a pas pris : règle-la en jeu avec /gamerule");
            foreach (var o in Reglages.Operateurs)
                if (!Regex.IsMatch(tout, "Made " + o + " a server operator", RegexOptions.IgnoreCase))
                    Remarques.Add(o + " n'est pas opérateur (pseudo inconnu chez Mojang ?)");
            foreach (var j in joueurs)
                if (!Regex.IsMatch(tout, "Added " + j + " to the whitelist", RegexOptions.IgnoreCase))
                    Remarques.Add(j + " n'est pas dans la liste blanche (pseudo inconnu chez Mojang ?)");
        }

        // Transport des joueurs Bedrock. Depuis Bedrock 26.60 (27/10/2026), les clients ne
        // parlent plus que NetherNet ; « raknet » ici remettrait l'ancien partout au lancement
        // suivant (seulement utile avant cette date, si NetherNet par Warden posait problème).
        public const string Transport = "nethernet";

        public static bool NetherNet { get { return Transport != "raknet"; } }

        // Geyser comme sur Survie Lagon : Bedrock sur 127.0.0.1 (seul le tunnel playit y accède,
        // pas de fenêtre du pare-feu Windows), au port de Java (le tunnel UDP vise ce port),
        // comptes via Floodgate. En NetherNet, les joueurs trouvent le serveur par Warden
        // (signalisation externe gratuite, en HTTPS : Geyser s'y inscrit lui-même, rien à ouvrir
        // en TCP, et l'inscription voyage avec le monde, dans plugins\Geyser-Spigot\nethernet),
        // puis jouent en UDP par le tunnel playit, dont Geyser annonce l'adresse publique :
        // annonce (« ip:port », plusieurs séparées par des virgules), ou null pour garder celles déjà
        // écrites. Appelé à la création, à chaque lancement et quand le tunnel est connu. Vrai si le
        // fichier a changé.
        // Serveur sur le relais (portBedrock, 21/12/2026) : depuis Bedrock 26.60, la signalisation de
        // Geyser lui-même (en TCP) ne peut pas partager le port de Java et Geyser se rabattait sur une
        // adresse Warden (xxx.wdn.gg). Geyser écoute donc le port Bedrock de l'emplacement, en TCP
        // (signalisation) et en UDP (jeu) : les joueurs Bedrock tapent la même adresse que Java, avec
        // ce port. Warden reste en plus (mode hybrid) pour qui a gardé l'ancienne adresse. reseau :
        // Windows laisse entrer Java, Geyser écoute aussi le réseau de la box (connexion directe).
        public static bool ReglerGeyser(string dossier, string annonce, int portBedrock = 0, bool reseau = false)
        {
            string f = Path.Combine(dossier, @"plugins\Geyser-Spigot\config.yml");
            if (!File.Exists(f)) return false;
            string avant = File.ReadAllText(f, Encoding.UTF8);
            var y = new ConfigYaml(avant);
            bool propre = portBedrock > 0 && NetherNet;
            y.Regler("bedrock/address", propre && reseau ? "0.0.0.0" : "127.0.0.1");
            y.Regler("bedrock/clone-remote-port", propre ? "false" : "true");
            if (propre) y.Regler("bedrock/port", portBedrock.ToString());
            y.Regler("bedrock/transport", Transport);
            if (NetherNet)
            {
                y.Regler("bedrock/webrtc-port", "0");   // NetherNet sur le port du tunnel UDP
                // Consoles (Consoles.cs) : en plus de Warden, une signalisation locale sur
                // 127.0.0.1, port de Java + 1 (-DgeyserSignalingPort), vers laquelle MCXboxBroadcast
                // relaie les joueurs venus de l'onglet Amis. Avec le port de l'emplacement, la
                // signalisation de Geyser y est déjà, et MCXboxBroadcast y relaie.
                y.Regler("bedrock/signaling/mode", propre || Consoles.Installee(dossier) ? "hybrid" : "nxs");
                // Sans adresse annoncée, Geyser trouverait par STUN celle de la box et la donnerait
                // aux joueurs : ainsi, il attend plutôt celle du tunnel pour démarrer NetherNet.
                y.Regler("bedrock/signaling/stun-discovery", "false");
                y.Regler("advanced/nxs/stun-discovery", "false");
                if (annonce != null)
                {
                    var liste = annonce.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    // Une seule liste depuis Geyser 2.12.1 (b1302, 20/10/2026), sous signaling ;
                    // l'ancienne, sous signaling > nxs, n'est plus lue mais reste pour un Geyser plus ancien.
                    y.ReglerListe("bedrock/signaling/advertise-addresses", liste);
                    y.ReglerListe("bedrock/signaling/nxs/advertise-addresses", liste);
                }
            }
            string apres = y.Texte();
            if (apres == avant) return false;
            File.WriteAllText(f, apres, new UTF8Encoding(false));
            return true;
        }
    }

    // Réglages de performance d'un serveur Minecraft, pour quand le monde grandit (élytres,
    // fermes, grosses constructions). Le serveur tourne sur le PC de l'hébergeur, qui joue en
    // même temps : Paper tient presque tout sur un seul cœur. Le profileur spark est déjà dans
    // Paper (/spark) : rien à installer pour mesurer un lag.
    static class Performances
    {
        // Réglages de G1 recommandés par Paper (« Aikar flags »), sauf
        // G1RSetUpdatingPauseIntervalMillis, retiré de Java (Java 25 refuse alors de démarrer),
        // et AlwaysPreTouch (prendrait d'avance toute la mémoire du PC où l'hébergeur joue).
        // IgnoreUnrecognizedVMOptions : un réglage retiré par un Java futur n'empêche pas le lancement.
        // UseCompactObjectHeaders (Java 25, JEP 519) : des objets plus petits, 9 % de mémoire en moins
        // après le démarrage avec Geyser et Via (253 Mo au lieu de 279, mesuré le 13/12/2026), même durée.
        public const string ArgumentsJava = "-XX:+IgnoreUnrecognizedVMOptions -XX:+UseG1GC -XX:+ParallelRefProcEnabled " +
            "-XX:MaxGCPauseMillis=200 -XX:+UnlockExperimentalVMOptions -XX:+DisableExplicitGC -XX:G1NewSizePercent=30 " +
            "-XX:G1MaxNewSizePercent=40 -XX:G1HeapRegionSize=8M -XX:G1ReservePercent=20 -XX:G1HeapWastePercent=5 " +
            "-XX:G1MixedGCCountTarget=4 -XX:InitiatingHeapOccupancyPercent=15 -XX:G1MixedGCLiveThresholdPercent=90 " +
            "-XX:SurvivorRatio=32 -XX:+PerfDisableSharedMem -XX:MaxTenuringThreshold=1 -XX:+UseCompactObjectHeaders";

        // Distance de simulation (créatures, fermes, redstone) ; la distance de vue reste au choix
        // de l'admin. Défaut d'un nouveau serveur, et plafond donné une fois aux serveurs d'avant.
        public const int Simulation = 8;

        // Dans le dossier du serveur (il voyage avec le monde) : la distance de simulation a déjà
        // été choisie à la création ou ramenée à Simulation ; l'appli n'y touche plus.
        public const string Marque = "cloudex-simulation.txt";

        // Projectiles et orbes d'expérience gardés au plus par tronçon à la sauvegarde (valeurs
        // de la doc de Paper) : un tas oublié ne ralentit plus le chargement. Pas les perles de
        // l'Ender : une chambre de stase en garde beaucoup au même endroit.
        static readonly string[][] LimitesEntites =
        {
            new[] { "arrow", "16" }, new[] { "experience_orb", "16" }, new[] { "snowball", "8" },
            new[] { "fireball", "8" }, new[] { "small_fireball", "8" }
        };

        // Objets au sol (stuff lâché à la mort surtout) : 25 min avant de disparaître au lieu de 5.
        // Le compteur ne tourne que tant qu'un joueur est assez près pour que le tronçon soit
        // simulé. Pas plus de 32767 : l'âge d'un objet s'enregistre sur 16 bits, et au-delà il
        // repartirait en négatif à la sauvegarde (-32768 = objet éternel). Une valeur plus grande
        // déjà mise à la main dans spigot.yml (jusqu'à 32767) est gardée.
        public const int DisparitionObjets = 30000;

        // Écriture automatique du monde par Paper, en ticks (2 min ; 5 min par défaut).
        public const int EcritureMonde = 2400;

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

        // Objets au sol et activité des villageois et animaux, là où cette version de Paper les range.
        // Une clé absente (autre version) n'est pas ajoutée.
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
            // Villageois et animaux actifs dans tout ce que le serveur simule, pas seulement à 32 blocs
            // d'un joueur (défaut de Paper) : au-delà, ils ne bougeaient presque plus, et les fermes
            // (carottes, golems, vaches) s'arrêtaient dès qu'on s'éloignait (19/12/2026). 0 = toujours
            // actifs (doc de Paper). Les fermes notées en repère restent en plus chargées par le plugin
            // Cloudex tant qu'un joueur est connecté.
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

        // Avant chaque lancement. Renvoie ce qui a changé, pour le journal. Les options de Paper
        // n'existent qu'après son premier lancement (config\paper-world-defaults.yml).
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
                // Pas plus vite que le chargement des tronçons, en élytre surtout.
                y.Regler("chunks/prevent-moving-into-unloaded-chunks", "true");
                y.Regler("environment/optimize-explosions", "true");
                // Entonnoirs : Paper ne prévient plus les plugins de chaque objet déplacé (gros gain avec
                // beaucoup d'entonnoirs). Seuls les plugins de protection ou de registre (WorldGuard,
                // CoreProtect…) en ont besoin : coupé tant que le serveur n'a que les plugins de Cloudex,
                // remis dès qu'un autre arrive.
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
            // Écriture automatique du monde toutes les 2 min au lieu de 5 (bukkit.yml, en ticks ; les
            // mondes de Paper suivent cette valeur tant que leur auto-save-interval reste « default »).
            // Une coupure de courant chez l'hôte ne perd plus que les 2 dernières minutes : à la relance,
            // l'appli envoie ce qui est sur le disque. Paper écrit par petits morceaux, sans à-coup ni
            // message dans le chat. Une valeur plus courte déjà mise à la main est gardée.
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

    // Démarrage plus rapide de Paper (cache AOT de Java 25, projet Leyden) : Java garde dans un
    // fichier les classes de Paper déjà chargées et liées, et le profil de ses méthodes. Mesuré le
    // 13/12/2026 avec Geyser et Via : 13,4 s → 7,5 s jusqu'au « Done ». En deux temps : un
    // hébergement enregistre ce qu'il charge (son arrêt prend une dizaine de secondes de plus, une
    // fois), puis l'appli fabrique le cache en tâche de fond, serveur arrêté. Il n'existe que sur ce
    // PC (app\serveurs\<id>\aot, environ 250 Mo), jamais dans le cloud, et se refait seul quand
    // Paper, Java ou les réglages de Java changent ; un cache qui ne colle plus est ignoré par Java,
    // le serveur démarre alors comme avant. Paper est lancé sans paperclip (-cp et sa classe
    // principale, sinon le gain tombe de moitié), seulement quand paperclip a déjà extrait sa
    // version et ses bibliothèques (versions\ et libraries\, pas synchronisés) : la première fois
    // sur un PC, et après une nouvelle version de Paper, le lancement reste « -jar server.jar ».
    // Pré-génération du monde Minecraft (lot 2 de l'optimisation, 14/12/2026) : Chunky génère d'avance
    // le terrain d'un carré autour de 0, 0, seulement quand personne n'est connecté
    // (SuivrePreGeneration dans Cloudex.cs) : explorer ne fait plus générer de chunks pendant le jeu.
    // Chunky garde sa tâche dans plugins\Chunky\tasks, qui voyage avec le monde : un autre PC la
    // reprend où elle en était. La carte du site ne montre pas ces chunks tant que personne n'y est
    // allé : Marque garde la liste des chunks qui existaient avant (Photographier).
    static class PreGeneration
    {
        public const string Projet = "Chunky";
        public const string Plugin = @"plugins\Chunky.jar";
        public const int Rayon = 3000;   // carré de 6 000 blocs de côté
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

        // Version de Paper du server.jar (« 26.2 »), lue dans la liste de paperclip ; null si inconnue.
        public static string VersionPaper(string dossier)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(Path.Combine(dossier, "server.jar")))
                {
                    var e = zip.GetEntry("META-INF/versions.list");
                    if (e == null) return null;
                    using (var l = new StreamReader(e.Open()))
                    {
                        var c = (l.ReadLine() ?? "").Split('\t');
                        return c.Length >= 3 && c[2].Contains("/") ? c[2].Substring(0, c[2].IndexOf('/')) : null;
                    }
                }
            }
            catch { return null; }
        }

        // Avant chaque lancement : Chunky en anglais (l'appli lit ses messages), sans sa progression
        // toutes les secondes dans la console, et sans repartir seul au démarrage.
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

        // « finie », « en-pause » (tâche de Chunky à reprendre) ou « a-lancer ».
        public static string Etat(string dossier)
        {
            var m = LireMarque(dossier);
            if (m != null && Json.Vrai(m, "finie")) return "finie";
            string t = Chemin(dossier, Tache);
            if (m != null && File.Exists(t))
            {
                var p = File.ReadAllLines(t).Select(l => l.Split(new[] { '=' }, 2)).Where(c => c.Length == 2)
                    .GroupBy(c => c[0].Trim()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
                string annulee, rayon;
                p.TryGetValue("cancelled", out annulee);
                p.TryGetValue("radius", out rayon);
                double r;
                bool notre = double.TryParse(rayon, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r) && (int)r == Rayon;
                // Chunky marque « cancelled » une tâche finie : finie sans que l'appli l'ait vu (arrêt juste après).
                if (notre) return annulee == "false" ? "en-pause" : "finie";
            }
            return "a-lancer";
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

        // Juste avant la première tâche : la liste des chunks qui existent déjà (1 bit par chunk de
        // chaque région, d'après l'en-tête du fichier), pour que la carte du site les montre comme
        // avant. Jamais refaite ensuite.
        public static void Photographier(string dossier)
        {
            var m = LireMarque(dossier);
            if (m != null && m.ContainsKey("avant")) return;
            var avant = new Dictionary<string, object>();
            string regions = DossierRegions(dossier);
            if (Directory.Exists(regions))
                foreach (var f in Directory.GetFiles(regions, "r.*.mca"))
                {
                    var x = Regex.Match(Path.GetFileName(f), @"^r\.(-?\d+)\.(-?\d+)\.mca$");
                    if (!x.Success) continue;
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
                        if (tete[k * 4] != 0 || tete[k * 4 + 1] != 0 || tete[k * 4 + 2] != 0) { bits[k >> 3] |= (byte)(1 << (k & 7)); un = true; }
                    if (un) avant[x.Groups[1].Value + "." + x.Groups[2].Value] = Convert.ToBase64String(bits);
                }
            Json.Ecrire(Path.Combine(dossier, Marque), new Dictionary<string, object>
            {
                { "version", 1 }, { "centre", new[] { 0, 0 } }, { "rayon", Rayon },
                { "debut", DateTime.UtcNow.ToString("s") + "Z" }, { "finie", false }, { "avant", avant }
            });
        }

        public static void NoterFin(string dossier)
        {
            var m = LireMarque(dossier);
            if (m == null) return;
            m["finie"] = true;
            m["fin"] = DateTime.UtcNow.ToString("s") + "Z";
            Json.Ecrire(Path.Combine(dossier, Marque), m);
        }

        // Motif « region » : une région (.mca) finie avant la suivante, en partant du centre. À chaque
        // arrêt, une seule région est à moitié faite : les autres ne repartent pas au cloud ni dans les
        // sauvegardes à chaque étape, comme avec l'anneau par défaut de Chunky (des dizaines à la fois).
        public static string[] Commandes(string etat)
        {
            return etat == "en-pause" ? new[] { "chunky continue" }
                : new[] { "chunky center 0 0", "chunky shape square", "chunky radius " + Rayon, "chunky pattern region", "chunky start" };
        }
    }

    static class DemarrageRapide
    {
        public class Lancement
        {
            public string Arguments;       // à la place de « -jar server.jar »
            public string Configuration;   // enregistrement à transformer en cache après l'arrêt (null : rien à faire)
            public string Cache;
            public string Classpath;
            public string Note;            // pour le journal
            public string Cle, DossierAot;
        }

        // Journal de Java sur le cache coupé : un enregistrement écrit des centaines d'avertissements
        // (classes de plugins non retenues) qui noieraient la console.
        const string Silence = "-Xlog:aot*=off -Xlog:cds*=off ";
        // À la fabrication : seulement les erreurs (sur la sortie standard), pour dire au journal ce qui a raté.
        const string ErreursSeules = "-Xlog:aot*=error -Xlog:cds*=error ";
        const int EchecsMax = 2;
        // « .echecs2 » : les échecs d'avant le 21/12/2026 (« .echecs ») ne comptent plus. Ils venaient de
        // l'enregistrement complet, que Java 25 ne sait pas écrire avec beaucoup de plugins (Fabriquer).
        const string FinEchecs = ".echecs2";

        // Enregistrement déjà fait mais cache pas encore fabriqué (PC éteint ou appli fermée juste après
        // la partie) : l'appli le fabrique à tête reposée.
        public static bool EnAttente(string dossierAot)
        {
            try { return Directory.Exists(dossierAot) && Directory.GetFiles(dossierAot, "paper-*.aotconf").Length > 0; }
            catch { return false; }
        }

        static string Lire(ZipArchive zip, string nom)
        {
            var e = zip.GetEntry(nom);
            if (e == null) return null;
            using (var lecteur = new StreamReader(e.Open(), new UTF8Encoding(false))) return lecteur.ReadToEnd();
        }

        static string Sha(string texte)
        {
            using (var sha = SHA256.Create()) return Nuage.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(texte)));
        }

        // Le jar de la version de Paper extrait par paperclip est-il celui de ce server.jar ? Même nom
        // d'une version de Paper à l'autre : son sha256 est noté à côté du cache (taille et date)
        // pour ne pas relire 50 Mo à chaque lancement.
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

        // Comment lancer Paper : null pour le lancement habituel (« -jar server.jar »). « jvm » : les
        // réglages de mémoire et de G1 du lancement, qui doivent être les mêmes à l'enregistrement,
        // à la fabrication du cache et à son usage.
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
            // Pas un paperclip (autre serveur, ou format changé) : lancement habituel.
            if (versions == null || bibliotheques == null || !Regex.IsMatch(principale, @"^[A-Za-z0-9_.$]+$")) return null;
            var chemins = new List<string>();
            string shaVersion = null;
            foreach (var l in versions.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var c = l.Split('\t');
                if (c.Length < 3) return null;
                chemins.Add("versions/" + c[2]);
                shaVersion = c[0];
            }
            foreach (var l in bibliotheques.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var c = l.Split('\t');
                if (c.Length < 3) return null;
                chemins.Add("libraries/" + c[2]);
            }
            if (chemins.Count < 2 || shaVersion == null || chemins.Any(c => c.Contains("..") || c.Contains(" ") || c.Contains(";"))) return null;
            if (chemins.Any(c => !File.Exists(Path.Combine(dossier, c.Replace('/', Path.DirectorySeparatorChar))))) return null;
            Directory.CreateDirectory(dossierAot);
            if (!JarAJour(Path.Combine(dossier, chemins[0].Replace('/', Path.DirectorySeparatorChar)), shaVersion, dossierAot)) return null;

            string classpath = string.Join(Path.PathSeparator.ToString(), chemins.Select(c => c.Replace('/', Path.DirectorySeparatorChar)));
            // Le cache vaut pour ce Paper, ce Java (fichier release et taille de ses modules) et ces réglages.
            string racineJava = Path.GetDirectoryName(Path.GetDirectoryName(java));
            string release = "", modules = "";
            try { release = File.ReadAllText(Path.Combine(racineJava, "release")); }
            catch { }
            try { modules = new FileInfo(Path.Combine(racineJava, "lib", "modules")).Length.ToString(); }
            catch { }
            string cle = Sha(versions + "|" + bibliotheques + "|" + principale + "|" + release + "|" + modules + "|" + jvm).Substring(0, 16);
            // Deux échecs (cache pas fabriqué, ou serveur arrêté avant d'être prêt) : lancement habituel.
            if (Echecs(dossierAot, cle) >= EchecsMax) return null;
            var lancement = new Lancement { Classpath = classpath, Cle = cle, DossierAot = dossierAot };
            lancement.Cache = Path.Combine(dossierAot, "paper-" + cle + ".aot");
            lancement.Configuration = Path.Combine(dossierAot, "paper-" + cle + ".aotconf");
            string cp = "-cp " + classpath + " " + principale;
            if (File.Exists(lancement.Cache))
            {
                lancement.Arguments = Silence + "-XX:AOTCache=\"" + lancement.Cache + "\" " + cp;
                lancement.Configuration = lancement.Cache = null;
                lancement.Note = "démarrage rapide (cache de Java)";
                return lancement;
            }
            if (File.Exists(lancement.Configuration))
            {
                // Enregistrement déjà fait, cache pas encore fabriqué (appli fermée juste après l'arrêt) :
                // lancement direct, le cache sera fabriqué après cet hébergement.
                lancement.Arguments = cp;
                return lancement;
            }
            lancement.Arguments = Silence + "-XX:AOTMode=record -XX:AOTConfiguration=\"" + lancement.Configuration + "\" " + cp;
            lancement.Note = "enregistrement pour le démarrage rapide (l'arrêt prendra quelques secondes de plus, une fois)";
            return lancement;
        }

        static int Echecs(string dossierAot, string cle)
        {
            try { return File.ReadAllLines(Path.Combine(dossierAot, "paper-" + cle + FinEchecs)).Length; }
            catch { return 0; }
        }

        public static void NoterEchec(Lancement l, string detail)
        {
            if (l == null) return;
            try { File.AppendAllText(Path.Combine(l.DossierAot, "paper-" + l.Cle + FinEchecs), DateTime.Now.ToString("s") + " " + detail + "\n"); }
            catch { }
        }

        // Un essai de fabrication ; « detail » : ce que Java a répondu s'il a échoué.
        static bool Creer(string dossier, string java, string jvm, Lancement l, string partiel, string options, out string detail)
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
                GroupeProcessus.Rattacher(p);
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch { }
                var erreurs = p.StandardError.ReadToEndAsync();
                var sortie = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(600000))
                {
                    try { p.Kill(); }
                    catch { }
                    detail = "trop long";
                    return false;
                }
                var f = new FileInfo(partiel);
                if (p.ExitCode == 0 && f.Exists && f.Length > (10 << 20)) return true;
                // La dernière ligne d'erreur de Java (il les écrit sur sa sortie standard).
                string ligne = ((sortie.Result ?? "") + "\n" + (erreurs.Result ?? "")).Split('\n').Select(x => x.Trim())
                    .LastOrDefault(x => x.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0) ?? "";
                detail = ("Java a répondu " + p.ExitCode + " " + (ligne.Length > 200 ? ligne.Substring(0, 200) : ligne)).Trim();
                return false;
            }
        }

        // Après l'hébergement : fabrique le cache depuis l'enregistrement, en tâche de fond et sans
        // passer devant le reste du PC. Renvoie ce qu'il faut dire au journal (null : rien à faire).
        public static string Fabriquer(string dossier, string java, string jvm, Lancement l)
        {
            if (l == null || l.Configuration == null || l.Cache == null || File.Exists(l.Cache)) return null;
            var conf = new FileInfo(l.Configuration);
            if (!conf.Exists) return null;
            string dossierAot = l.DossierAot, cle = l.Cle;
            string partiel = l.Cache + ".partiel";
            try { File.Delete(partiel); }
            catch { }
            bool reussi = false;
            string detail = "";
            if (conf.Length < (1 << 20)) detail = "enregistrement incomplet (serveur arrêté brutalement ?)";
            else
            {
                // Avec beaucoup de plugins (Geyser, SkinsRestorer, consoles), Java 25 échoue : une table de
                // types dépasse les 256 Ko qu'il sait ranger dans le cache (« Cannot archive the sub-graph »).
                // Sans la liaison d'avance des classes, elle n'y va pas, et le gain est presque le même.
                reussi = Creer(dossier, java, jvm, l, partiel, "", out detail)
                    || Creer(dossier, java, jvm, l, partiel, "-XX:-AOTClassLinking ", out detail);
            }
            if (reussi)
            {
                File.Move(partiel, l.Cache);
                foreach (var f in Directory.GetFiles(dossierAot, "paper-*"))
                    if (!string.Equals(f, l.Cache, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(f); }
                        catch { }
                    }
                return "démarrage rapide de Paper prêt pour les prochains lancements (cache de " + (new FileInfo(l.Cache).Length >> 20) + " Mo sur ce PC)";
            }
            try { File.Delete(partiel); }
            catch { }
            try { File.Delete(l.Configuration); }
            catch { }
            NoterEchec(l, detail);
            return "cache de démarrage rapide pas fabriqué (" + detail + ")" + (Echecs(dossierAot, cle) >= EchecsMax ? " : plus d'essai pour cette version de Paper" : " : nouvel essai au prochain hébergement");
        }
    }

    // Les plugins de tous les serveurs, dans leur dernière version, avec l'empreinte donnée
    // par leur site : Bedrock (Geyser + Floodgate) et les autres versions de Java (ViaVersion et
    // ViaBackwards : Geyser en a besoin quand il vise une version de Java plus récente que Paper).
    static class Plugins
    {
        public class AFaire
        {
            public string Nom, Url, Sha256, Fichier;
            public List<string> VersionsPaper;   // versions de Paper annoncées par Hangar (null : pas vérifié)
        }

        static readonly string[][] Geyser = { new[] { "geyser", "Geyser-Spigot.jar" }, new[] { "floodgate", "floodgate-spigot.jar" } };
        static readonly string[] Via = { "ViaVersion", "ViaBackwards" };

        // Dans le dossier plugins d'un serveur : l'appli n'y met plus à jour aucun plugin.
        public const string Garder = "NE-PAS-METTRE-A-JOUR.txt";

        // Dernières versions gardées 50 min : l'appli les compare au monde à chaque nouvelle
        // génération (VerifierPlugins) et avant chaque hébergement sans réinterroger GeyserMC et
        // Hangar à chaque fois. Moins que l'heure entre deux vérifications, que chacune relise.
        static List<AFaire> enCache;
        static DateTime cacheDu;
        static readonly object verrouCache = new object();

        public static List<AFaire> DerniersEnCache()
        {
            lock (verrouCache)
                if (enCache != null && DateTime.Now - cacheDu < TimeSpan.FromMinutes(50)) return enCache;
            return Derniers();
        }

        // Plugins installés qui ne sont pas à leur dernière version. « empreinte » donne le sha256
        // d'un fichier du serveur (chemin en « plugins\x.jar »), ou null s'il n'y est pas. Rien
        // quand le serveur garde ses versions (Garder).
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

        public static List<AFaire> Derniers()
        {
            var liste = new List<AFaire>();
            foreach (var p in Geyser)
            {
                string api = "https://download.geysermc.org/v2/projects/" + p[0];
                var b = Web.LireJson(api + "/versions/latest/builds/latest");
                string version = Json.Texte(b, "version"), build = Json.Texte(b, "build");
                liste.Add(new AFaire
                {
                    Nom = Json.Texte(b, "project_name") + " " + version + " (build " + build + ")",
                    Url = api + "/versions/" + version + "/builds/" + build + "/downloads/spigot",
                    Sha256 = Json.Texte(Json.Dico(Json.Dico(b, "downloads"), "spigot"), "sha256"),
                    Fichier = @"plugins\" + p[1]
                });
            }
            // Chunky (PreGeneration) : installé d'office par MettreAJour, les autres seulement mis à jour.
            foreach (var p in Via.Concat(new[] { PreGeneration.Projet }))
            {
                string api = "https://hangar.papermc.io/api/v1/projects/" + p;
                string version = Web.Texte(api + "/latestrelease").Trim();
                var v = Web.LireJson(api + "/versions/" + Uri.EscapeDataString(version));
                var jar = Json.Dico(Json.Dico(v, "downloads"), "PAPER");
                liste.Add(new AFaire
                {
                    Nom = p + " " + version,
                    Url = Json.Texte(jar, "downloadUrl"),
                    Sha256 = Json.Texte(Json.Dico(jar, "fileInfo"), "sha256Hash"),
                    Fichier = @"plugins\" + p + ".jar",
                    VersionsPaper = VersionsPaper(v)
                });
            }
            // Extension des consoles (Consoles.cs), mise à jour seulement là où elle est installée.
            // GitHub en panne ou limité ne doit pas empêcher la mise à jour des autres.
            try { liste.Add(Consoles.Derniere()); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Version de MCXboxBroadcast pas lue : " + ex.Message); }
            Paper.Relire();
            lock (verrouCache) { enCache = liste; cacheDu = DateTime.Now; }
            return liste;
        }

        // Versions de Paper qu'une version de plugin sur Hangar dit prendre en charge, null si elle
        // n'en dit rien. DeserializeObject rend les tableaux en object[], jamais en ArrayList.
        public static List<string> VersionsPaper(Dictionary<string, object> version)
        {
            var plateformes = Json.Dico(version, "platformDependencies");
            object paper;
            if (plateformes == null || !plateformes.TryGetValue("PAPER", out paper)) return null;
            return Val.Liste(paper).Select(x => Convert.ToString(x)).ToList();
        }

        // Serveur aux plugins de Cloudex (Geyser ou ViaVersion), qui ne garde pas ses versions : ni
        // « test » (Paper seul) ni un serveur marqué Garder.
        public static bool AMettreAJour(string dossier)
        {
            string plugins = Path.Combine(dossier, "plugins");
            if (File.Exists(Path.Combine(plugins, Garder))) return false;
            var connus = Geyser.Select(p => p[1]).Concat(Via.Select(p => p + ".jar"));
            return connus.Any(n => File.Exists(Path.Combine(plugins, n)));
        }

        // Nouvelles versions téléchargées d'avance, en arrière-plan, dans app\cache\plugins (une par
        // empreinte) : la vérification de l'heure (VerifierPlugins) les y met dès qu'elles sortent,
        // et le démarrage n'a plus qu'à les copier. GeyserMC et Hangar sont parfois très lents chez
        // un pote (Geyser à 67 % au bout de plusieurs minutes, 20/12) : le démarrage ne les attend plus.
        static readonly object verrouPrecharge = new object();

        static string EnReserve(AFaire p)
        {
            return Path.Combine(p.Fichier == "server.jar" ? Paper.Reserve : Path.Combine(Chemins.Cache, "plugins"), p.Sha256.ToLowerInvariant() + ".jar");
        }

        // Télécharge dans la réserve les versions données qui n'y sont pas encore, et retire celles
        // qui ne sont plus les dernières. Un seul préchargement à la fois ; une erreur arrête le reste.
        public static void Precharger(IEnumerable<AFaire> aPrendre, List<AFaire> derniers)
        {
            lock (verrouPrecharge)
            {
                foreach (var p in aPrendre)
                {
                    if (string.IsNullOrEmpty(p.Sha256) || File.Exists(EnReserve(p))) continue;
                    Web.Fichier(p.Url, EnReserve(p), p.Sha256, (fait, total) => { }, CancellationToken.None);
                    Program.JournalFichier("[Appli] " + p.Nom + " téléchargé d'avance : il sera mis au prochain démarrage.");
                }
                string dossier = Path.Combine(Chemins.Cache, "plugins");
                if (!Directory.Exists(dossier)) return;
                var gardes = new HashSet<string>(derniers.Where(p => !string.IsNullOrEmpty(p.Sha256))
                    .Select(p => Path.GetFileName(EnReserve(p))), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(dossier))
                    if (!gardes.Contains(Path.GetFileName(f)))
                        try { File.Delete(f); } catch { }
            }
        }

        // Dans la réserve ? Alors copié dans le serveur (une fraction de seconde). Sinon false.
        // Sans le verrou du préchargement, qui peut être en plein téléchargement : un fichier effacé
        // entre-temps ou une copie ratée laisse ce plugin pour plus tard, sans .tmp dans le monde.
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

        // Remet à leur dernière version les plugins déjà installés d'un serveur, avant de le
        // lancer : Geyser doit suivre chaque version de Bedrock (26.60 le 27/10/2026 ; NetherNet
        // par Warden demande aussi un Geyser récent), et ViaVersion la version de Java que vise
        // Geyser. Les nouveaux fichiers partent au cloud avec le monde. Seules les versions déjà
        // dans la réserve sont mises : les autres sont téléchargées pendant que le serveur tourne
        // (« plusTard ») et mises au démarrage suivant. Renvoie les plugins remplacés.
        public static List<string> MettreAJour(string dossier, List<AFaire> plusTard)
        {
            var faits = new List<string>();
            if (!AMettreAJour(dossier)) return faits;
            // Les versions vues à la dernière vérification, même vieilles de plus de 50 min : ce sont
            // celles de la réserve, et le démarrage n'attend pas GeyserMC ni Hangar. Le réseau
            // seulement si l'appli n'a encore rien vérifié.
            List<AFaire> derniers;
            lock (verrouCache) derniers = enCache;
            if (derniers == null) derniers = DerniersEnCache();
            foreach (var p in derniers)
            {
                string chemin = Path.Combine(dossier, p.Fichier);
                if (!File.Exists(chemin) || string.Equals(Nuage.HacherFichier(chemin), p.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
                if (DepuisReserve(p, chemin)) faits.Add(p.Nom);
                else plusTard.Add(p);
            }
            // Chunky, pour pré-générer le monde : ajouté aux serveurs qui ont les plugins de Cloudex, si
            // Hangar le dit fait pour leur version de Paper.
            var chunky = derniers.FirstOrDefault(p => p.Fichier == PreGeneration.Plugin);
            if (chunky != null && !PreGeneration.Installe(dossier) && chunky.VersionsPaper != null
                && chunky.VersionsPaper.Contains(PreGeneration.VersionPaper(dossier) ?? ""))
            {
                if (DepuisReserve(chunky, Path.Combine(dossier, chunky.Fichier))) faits.Add(chunky.Nom + " (pré-génération du monde)");
                else plusTard.Add(chunky);
            }
            // Paper lui-même : dernier build stable de sa version (failles de plantage corrigées).
            // Fill (PaperMC) injoignable : le serveur part avec son Paper, les plugins restent à jour.
            try
            {
                var paper = Paper.MiseAJour(dossier);
                if (paper != null)
                {
                    if (DepuisReserve(paper, Path.Combine(dossier, paper.Fichier))) faits.Add(paper.Nom);
                    else plusTard.Add(paper);
                }
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Dernier build de Paper pas vérifié : " + ex.Message); }
            return faits;
        }
    }

    // Plugin Paper maison (app/src/plugin, compilé par son construire.sh) : les repères du serveur
    // dans le jeu (/reperes, /repere ajouter). Il voyage dans l'exe (ressource « Cloudex.jar ») et
    // part dans plugins\ avant chaque lancement, là où l'appli met à jour les autres plugins. Il
    // parle au Worker avec le code du serveur, que l'appli lui passe au lancement (Variables) :
    // jamais écrit dans le monde, qui voyage chez chacun.
    static class PluginCloudex
    {
        public const string Fichier = @"plugins\Cloudex.jar";

        static byte[] Jar()
        {
            using (var flux = typeof(PluginCloudex).Assembly.GetManifestResourceStream("Cloudex.jar"))
            {
                if (flux == null) return null;
                var m = new MemoryStream();
                flux.CopyTo(m);
                return m.ToArray();
            }
        }

        // Met le plugin de cette version de l'appli dans le serveur. true : fichier posé ou remplacé.
        // toujours : même sur un serveur que l'appli ne tient pas à jour (connexion directe : la garde).
        public static bool Installer(string dossier, bool toujours = false)
        {
            if (!toujours && !Plugins.AMettreAJour(dossier)) return false;
            byte[] jar = Jar();
            if (jar == null) return false;
            string chemin = Path.Combine(dossier, Fichier.Replace('\\', Path.DirectorySeparatorChar));
            if (File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(jar)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllBytes(chemin + ".tmp", jar);
            if (File.Exists(chemin)) File.Delete(chemin);
            File.Move(chemin + ".tmp", chemin);
            return true;
        }

        // Ce que le plugin lit au démarrage (variables d'environnement de Java).
        public static void Variables(ProcessStartInfo infos, InfosServeur s)
        {
            if (s == null || string.IsNullOrEmpty(s.Code) || string.IsNullOrEmpty(Connexion.Url)) return;
            infos.EnvironmentVariables["CLOUDEX_WORKER"] = Connexion.Url;
            infos.EnvironmentVariables["CLOUDEX_CODE"] = s.Code;
            infos.EnvironmentVariables["CLOUDEX_SERVEUR"] = s.Id;
            infos.EnvironmentVariables["CLOUDEX_NOM"] = s.Nom ?? s.Id;
            string site = Instance.PageSite(s.Id);
            if (site != null) infos.EnvironmentVariables["CLOUDEX_SITE"] = site;
        }
    }

    // Quelques clés du config.yml de Geyser, sans bibliothèque YAML : des « clé: valeur »
    // imbriquées par l'indentation (2 espaces depuis la config v10, 4 avant), des listes en
    // « - x » ou « [x, y] », des commentaires « # ». Geyser réécrit le fichier à sa façon au
    // démarrage : seules les valeurs comptent. Chemins de clés en « a/b/c ».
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

        // Valeur d'une clé, sans guillemets ; null si la clé manque.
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

        // Ligne de la clé, ou -1.
        int Trouver(string chemin)
        {
            var pile = new List<KeyValuePair<int, string>>();
            for (int i = 0; i < lignes.Count; i++)
            {
                if (Vide(lignes[i]) || lignes[i].TrimStart().StartsWith("-")) continue;
                var m = Cle.Match(lignes[i]);
                if (!m.Success) continue;
                int r = m.Groups[1].Length;
                while (pile.Count > 0 && pile[pile.Count - 1].Key >= r) pile.RemoveAt(pile.Count - 1);
                pile.Add(new KeyValuePair<int, string>(r, m.Groups[2].Value));
                if (string.Join("/", pile.Select(p => p.Value)) == chemin) return i;
            }
            return -1;
        }

        // Fin (exclue) de ce qui dépend de la clé de la ligne i : les lignes plus en retrait,
        // et les éléments de liste au même retrait.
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
            // Clé absente : sous son plus proche parent présent, à la fin de son bloc.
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
