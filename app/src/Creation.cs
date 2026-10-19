// Création d'un serveur depuis l'appli, réservée à l'admin (sa clé n'est que sur son PC,
// dans app\src\cle-admin.txt, jamais distribuée) :
// 1. le Worker vérifie l'identifiant et le sous-domaine (rien n'est encore enregistré) ;
// 2. l'admin valide un nouvel agent playit sur playit.gg : on en récupère la clé ;
// 3. Paper et les plugins de tous les serveurs (Geyser, Floodgate, ViaVersion,
//    ViaBackwards) sont téléchargés dans serveurs\<id>.creation, sha256 vérifiés ;
// 4. un premier lancement de Paper crée le monde et les réglages : s'il échoue, rien
//    n'est enregistré ;
// 5. le Worker enregistre le serveur (code d'accès, clé playit, sous-domaine) et le
//    dossier prend sa place dans serveurs\<id>. L'appli l'héberge ensuite pour l'envoyer
//    au cloud ; le Worker crée le DNS dès que les tunnels playit existent.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

        public static void Charger()
        {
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

        public static string Texte(string url)
        {
            using (var rep = Requete(url, 20000).GetResponse())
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
    }

    // Réglages choisis dans le dialogue de création. Tout est vérifié ici : rien de ce qui vient
    // de la page n'entre tel quel dans server.properties ni dans une commande de la console.
    class ReglagesServeur
    {
        public string Mode = "survival", Difficulte = "normal", TypeMonde = "normal", Graine = "", Description = "";
        public bool Hardcore, Structures = true, Pvp = true, GarderInventaire, ListeBlanche,
            Monstres = true, Nether = true, Phantoms = true, BlocsCommande, Vol;
        public int JoueursMax = 20, DistanceVue = 10, DistanceSimulation = 10, ProtectionSpawn = 0, Sommeil = 100;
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
        public bool Tunnel;
        public ReglagesServeur Reglages = new ReglagesServeur();
        public readonly List<string> Remarques = new List<string>();   // réglages qui n'ont pas pris
        public string Code;                                    // code d'accès, une fois enregistré
        public Action<string, string, long, long> Etape;       // étape, texte, fait, total
        public Action<string> LienPlayit;                      // page playit.gg à ouvrir
        public CancellationToken Annulation;

        public const int PortLocal = 25005;   // comme Survie Lagon ; un PC n'héberge qu'un serveur à la fois
        public static readonly Regex IdValide = new Regex("^[a-z0-9]([a-z0-9-]{0,30}[a-z0-9])?$");

        string Dossier { get { return Path.Combine(Chemins.Serveurs, Id); } }

        // Tout se passe ici, hors de la fenêtre. Renvoie la réponse du Worker (serveur enregistré).
        public Dictionary<string, object> Lancer()
        {
            if (Admin.Cle == null) throw new Exception("seul l'admin peut créer un serveur");
            if (!IdValide.IsMatch(Id ?? "") || Id.Length < 2) throw new Exception("adresse invalide : lettres minuscules, chiffres et tirets");
            if (!Paper.VersionFinale.IsMatch(Version ?? "")) throw new Exception("version de Minecraft invalide");
            if (Directory.Exists(Dossier) && Directory.EnumerateFileSystemEntries(Dossier).Any())
                throw new Exception("le dossier serveurs\\" + Id + " existe déjà sur ce PC");

            Etape("verif", "Vérification du nom et de l'adresse…", 0, 0);
            var corps = Corps();
            corps["essai"] = true;
            Verifier(Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));

            string clePlayit = null;
            if (Tunnel) clePlayit = ClePlayit();

            string temp = Dossier + ".creation";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            try
            {
                Telecharger(temp);
                Preparer(temp);
                PremierLancement(temp);
                ReglerGeyser(temp);
            }
            catch
            {
                try { Directory.Delete(temp, true); }
                catch { }
                throw;
            }

            Etape("enregistrement", "Enregistrement du serveur…", 0, 0);
            corps = Corps();
            if (clePlayit != null) corps["playit"] = clePlayit;
            var r = Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, "");
            Verifier(r);
            Code = Json.Texte(r.Donnees, "code");
            foreach (var vieux in new[] { "logs", "crash-reports" })
            {
                try { Directory.Delete(Path.Combine(temp, vieux), true); }
                catch { }
            }
            if (Directory.Exists(Dossier)) Directory.Delete(Dossier, false);   // vide (vérifié au début)
            Directory.Move(temp, Dossier);
            return r.Donnees;
        }

        // Clé playit gardée dès qu'elle est obtenue, là où l'appli la range pour héberger : si la
        // création échoue plus loin, un nouvel essai la reprend au lieu de créer un autre agent
        // (playit gratuit n'en permet que deux).
        string FichierPlayit { get { return ServeurLocal.Pour(Id).Playit; } }

        Dictionary<string, object> Corps()
        {
            var corps = new Dictionary<string, object> { { "id", Id }, { "nom", Nom }, { "nouveau", true }, { "adresses", new Dictionary<string, object>() } };
            if (Tunnel) corps["dns"] = Id;
            return corps;
        }

        static void Verifier(ReponseNuage r)
        {
            if (r.Ok) return;
            string erreur = Json.Texte(r.Donnees, "erreur");
            switch (erreur)
            {
                case "existe": throw new Exception("un serveur porte déjà cette adresse");
                case "dns-pris": throw new Exception(Json.Texte(r.Donnees, "nom") + " est déjà utilisé : choisis une autre adresse");
                case "sous-domaine": throw new Exception("cette adresse est réservée ou invalide");
                case "jeton-dns": throw new Exception("le Worker n'a pas de jeton DNS Cloudflare (secret CF_DNS)");
                case "id": throw new Exception("cette adresse est réservée ou invalide");
                case "nom": throw new Exception("il faut un nom au serveur");
                case "admin": throw new Exception("la clé d'admin de ce PC est refusée");
                default: throw new Exception("le cloud refuse : " + (erreur ?? r.Code.ToString()));
            }
        }

        string ClePlayit()
        {
            string gardee = null;
            try
            {
                var m = File.Exists(FichierPlayit) ? Regex.Match(File.ReadAllText(FichierPlayit), "secret_key\\s*=\\s*\"([0-9a-fA-F]+)\"") : null;
                if (m != null && m.Success) gardee = m.Groups[1].Value;
            }
            catch { }
            if (gardee != null)
            {
                Etape("playit", "Vérification du tunnel obtenu lors d'un essai précédent…", 0, 0);
                if (Playit.Appeler("/agents/rundata", new Dictionary<string, object>(), gardee).Statut == "success") return gardee;
            }
            string cle = NouvelAgent();
            Directory.CreateDirectory(Path.GetDirectoryName(FichierPlayit));
            File.WriteAllText(FichierPlayit, "secret_key = \"" + cle + "\"\n");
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

        class AFaire
        {
            public string Nom, Url, Sha256, Fichier;
        }

        void Telecharger(string temp)
        {
            Etape("telechargement", "Recherche de Paper " + Version + " et des plugins…", 0, 0);
            var liste = new List<AFaire>();
            var paper = Paper.Build(Version);
            liste.Add(new AFaire { Nom = "Paper " + Version + " build " + paper[2] + (paper[3] == "STABLE" ? "" : " (" + paper[3] + ")"), Url = paper[0], Sha256 = paper[1], Fichier = "server.jar" });
            // Les mêmes plugins sur tous les serveurs : Bedrock (Geyser + Floodgate) et les autres versions de Java (Via*).
            foreach (var p in new[] { new[] { "geyser", "Geyser-Spigot.jar" }, new[] { "floodgate", "floodgate-spigot.jar" } })
            {
                string api = "https://download.geysermc.org/v2/projects/" + p[0];
                var b = Web.LireJson(api + "/versions/latest/builds/latest");
                string version = Json.Texte(b, "version"), build = Json.Texte(b, "build");
                liste.Add(new AFaire
                {
                    Nom = Json.Texte(b, "project_name") + " " + version,
                    Url = api + "/versions/" + version + "/builds/" + build + "/downloads/spigot",
                    Sha256 = Json.Texte(Json.Dico(Json.Dico(b, "downloads"), "spigot"), "sha256"),
                    Fichier = @"plugins\" + p[1]
                });
            }
            foreach (var p in new[] { "ViaVersion", "ViaBackwards" })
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
                    Fichier = @"plugins\" + p + ".jar"
                });
            }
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
            // Écrit avant le premier lancement : Geyser complète le reste lui-même, et n'écoute
            // jamais sur toutes les adresses (pas de fenêtre du pare-feu Windows).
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
            Etape("lancement", "Premier lancement de Paper (création du monde)…", 0, 0);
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
                var limite = DateTime.Now.AddMinutes(5);
                while (!pret.IsSet && !p.HasExited && DateTime.Now < limite && !Annulation.IsCancellationRequested) pret.Wait(500);
                bool ok = pret.IsSet;
                if (ok && !p.HasExited && !Annulation.IsCancellationRequested) AppliquerReglages(entree, reponses, dernieres);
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
            "Gamerule |Incorrect argument for command|Unknown or incomplete command|a server operator|Nothing changed|" +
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
            foreach (var r in regles) commandes.Add("gamerule " + r[0] + " " + r[1]);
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
                if (!Regex.IsMatch(tout, "Gamerule " + r[0] + " is now set to"))
                    Remarques.Add("la règle « " + r[0] + " » n'a pas pris : règle-la en jeu avec /gamerule");
            foreach (var o in Reglages.Operateurs)
                if (!Regex.IsMatch(tout, "Made " + o + " a server operator", RegexOptions.IgnoreCase))
                    Remarques.Add(o + " n'est pas opérateur (pseudo inconnu chez Mojang ?)");
            foreach (var j in joueurs)
                if (!Regex.IsMatch(tout, "Added " + j + " to the whitelist", RegexOptions.IgnoreCase))
                    Remarques.Add(j + " n'est pas dans la liste blanche (pseudo inconnu chez Mojang ?)");
        }

        // Geyser comme sur Survie Lagon : Bedrock sur 127.0.0.1 (seul le tunnel playit y
        // accède), au port de Java (le tunnel Bedrock vise ce port), comptes via Floodgate.
        public static void ReglerGeyser(string dossier)
        {
            string f = Path.Combine(dossier, @"plugins\Geyser-Spigot\config.yml");
            if (!File.Exists(f)) return;
            string avant = File.ReadAllText(f, Encoding.UTF8);
            string t = Regex.Replace(avant, @"(?m)^([ \t]+address:[ \t]*)""?0\.0\.0\.0""?[ \t]*$", "${1}127.0.0.1");
            t = Regex.Replace(t, @"(?m)^([ \t]+clone-remote-port:[ \t]*)false\b", "${1}true");
            if (t != avant) File.WriteAllText(f, t, new UTF8Encoding(false));
        }
    }
}
