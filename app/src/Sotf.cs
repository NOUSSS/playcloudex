// Sons of the Forest : un serveur de l'appli peut être une partie de Sons of the Forest au lieu
// d'un serveur Minecraft. Rien à lancer ni de tunnel : celui qui héberge charge la partie dans le
// jeu (Multijoueur → Héberger → Continuer, liste « Charger le jeu »), les autres le rejoignent
// par Steam. L'appli ne fait voyager que la sauvegarde, avec le même verrou et les mêmes
// générations que pour Minecraft.
//
// Ce que le jeu range dans %USERPROFILE%\AppData\LocalLow\Endnight\SonsOfTheForest\Saves\<compte> :
// - Multiplayer\<n°>\SaveData.zip : une partie hébergée, avec le personnage de l'hôte
//   (PlayerInventory, PlayerState… et HeldOnlyItems dans SaveData.json) ;
// - MultiplayerClient\<n°>\SaveData.zip : le personnage d'un joueur qui a rejoint la partie d'un
//   autre (les mêmes fichiers « joueur », 3 Ko), gardé sur son PC à lui. Le monde de l'hôte ne
//   contient rien des autres joueurs.
// Chaque sauvegarde fait un nouveau dossier numéroté ; GameStateSaveData.json donne la partie
// (GameId) et l'heure de la sauvegarde (SaveTime). Vu sur le jeu du 03/10/2025 (20/10/2026).
//
// Dans le dossier du serveur (serveurs\<id>, synchronisé avec le cloud) :
// - monde\SaveData.zip (+ miniature) : la dernière sauvegarde de la partie, telle que le jeu l'a écrite ;
// - personnages\<pseudo>.zip : le personnage de chaque joueur qui a hébergé, au format « client » ;
// - partie.json : GameId, nom et date de la sauvegarde, pseudo de celui dont le personnage est
//   dans le monde.
//
// Héberger : le personnage du joueur (le plus récent de ses sauvegardes « client » de la partie, de
// personnages\<pseudo>.zip et du monde s'il l'a hébergé en dernier) remplace celui du monde, et
// la partie devient une nouvelle sauvegarde « Multiplayer » de ce PC. À la fin, la dernière
// sauvegarde de la partie revient dans le dossier du serveur, le personnage de l'hôte en est tiré,
// et une sauvegarde « client » lui est écrite : il garde son personnage quand un autre héberge.
// Dans le jeu, l'appli ne garde que les 3 sauvegardes les plus récentes de la partie (Ranger).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SurvieGifi
{
    // Une sauvegarde du jeu (ou un zip au même format) : sa partie et son heure.
    class SauvegardeSotf
    {
        public string Dossier, Zip, GameId, Nom;
        public DateTimeOffset Date;
    }

    static class Sotf
    {
        public const string Processus = "SonsOfTheForest";

        // --sotf-saves=<dossier> : un autre dossier « Saves » (tests, sans toucher à celui du jeu).
        public static string Saves = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @"AppData\LocalLow\Endnight\SonsOfTheForest\Saves");

        // Le personnage dans une sauvegarde ; tout le reste est le monde partagé.
        static readonly string[] FichiersJoueur =
        {
            "PlayerInventorySaveData.json", "PlayerStateSaveData.json", "PlayerArmourSystemSaveData.json",
            "PlayerClothingSystemSaveData.json", "HotkeysSaveData.json", "PlayerRetrieveDroppedInventoryActionSaveData.json"
        };
        const string FichierEtat = "GameStateSaveData.json", FichierDonnees = "SaveData.json";
        public const string Miniature = "SaveDataThumbnail.png";

        public static bool JeuLance()
        {
            var p = Process.GetProcessesByName(Processus);
            foreach (var x in p) x.Dispose();
            return p.Length > 0;
        }

        // Chemin de l'exe du jeu qui tourne (pour le relancer depuis l'appli), ou null.
        public static string CheminJeu()
        {
            foreach (var p in Process.GetProcessesByName(Processus))
            {
                try { return p.MainModule.FileName; }
                catch { }
                finally { p.Dispose(); }
            }
            return null;
        }

        // Le dossier du compte (SteamID, ou celui de l'émulateur) : le plus récemment utilisé.
        public static string Compte()
        {
            if (!Directory.Exists(Saves)) return null;
            return new DirectoryInfo(Saves).GetDirectories()
                .Where(d => d.Name.Length > 0 && d.Name.All(char.IsDigit))
                .OrderByDescending(d => DerniereEcriture(d))
                .Select(d => d.FullName).FirstOrDefault();
        }

        static DateTime DerniereEcriture(DirectoryInfo d)
        {
            var t = d.LastWriteTimeUtc;
            foreach (var s in d.GetDirectories())
                if (s.LastWriteTimeUtc > t) t = s.LastWriteTimeUtc;
            return t;
        }

        // Les sauvegardes « Multiplayer » (parties hébergées) ou « MultiplayerClient » (personnages)
        // d'un compte, de la plus récente à la plus ancienne. Celles qu'on ne peut pas lire (en
        // cours d'écriture, abîmées) sont sautées.
        public static List<SauvegardeSotf> Lister(string compte, bool client)
        {
            var liste = new List<SauvegardeSotf>();
            string dossier = Path.Combine(compte, client ? "MultiplayerClient" : "Multiplayer");
            if (!Directory.Exists(dossier)) return liste;
            foreach (var d in Directory.GetDirectories(dossier))
            {
                string zip = Path.Combine(d, "SaveData.zip");
                if (!File.Exists(zip)) continue;
                try
                {
                    var s = Lire(zip);
                    s.Dossier = d;
                    liste.Add(s);
                }
                catch { }
            }
            return liste.OrderByDescending(s => s.Date).ToList();
        }

        public static SauvegardeSotf Lire(string zip)
        {
            using (var archive = OuvrirLecture(zip))
            {
                var etat = Interne(LireTexte(archive, FichierEtat), "GameState");
                if (etat == null || Json.Texte(etat, "GameId") == null) throw new InvalidDataException("sauvegarde sans GameState");
                return new SauvegardeSotf { Zip = zip, GameId = Json.Texte(etat, "GameId"), Nom = Json.Texte(etat, "GameName"), Date = Date(Json.Texte(etat, "SaveTime")) };
            }
        }

        // Une heure de sauvegarde (SaveTime du jeu, ou écrite par l'appli : heure locale avec son
        // décalage, « 2026-10-20T18:39:44.0577655+02:00 ») ; MinValue si illisible.
        public static DateTimeOffset Date(string texte)
        {
            DateTimeOffset date;
            return DateTimeOffset.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ? date : DateTimeOffset.MinValue;
        }

        static ZipArchive OuvrirLecture(string zip)
        {
            var flux = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try { return new ZipArchive(flux, ZipArchiveMode.Read); }
            catch { flux.Dispose(); throw; }
        }

        static string LireTexte(ZipArchive archive, string nom)
        {
            var e = archive.GetEntry(nom);
            if (e == null) return null;
            using (var lecteur = new StreamReader(e.Open(), Encoding.UTF8)) return lecteur.ReadToEnd();
        }

        // Les fichiers du jeu : {"Version":…,"Data":{"<Nom>":"<du JSON, en texte>"}}.
        static Dictionary<string, object> Interne(string texte, string cle)
        {
            if (texte == null) return null;
            var d = Json.Serialiseur.DeserializeObject(texte) as Dictionary<string, object>;
            string interne = Json.Texte(Json.Dico(d, "Data"), cle);
            return interne == null ? null : Json.Serialiseur.DeserializeObject(interne) as Dictionary<string, object>;
        }

        // Écrit un zip à côté puis le met en place : jamais de zip à moitié écrit.
        static void EcrireZip(string destination, Action<ZipArchive> remplir)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string partiel = destination + ".partiel";
            using (var flux = new FileStream(partiel, FileMode.Create, FileAccess.Write))
            using (var sortie = new ZipArchive(flux, ZipArchiveMode.Create))
                remplir(sortie);
            Nuage.Remplacer(partiel, destination);
        }

        static void Copier(ZipArchiveEntry e, ZipArchive sortie, string nom)
        {
            var copie = sortie.CreateEntry(nom, CompressionLevel.Optimal);
            copie.LastWriteTime = e.LastWriteTime;
            using (var de = e.Open())
            using (var vers = copie.Open())
                de.CopyTo(vers);
        }

        // Le jeu écrit ses JSON en UTF-8 sans BOM.
        static void Ecrire(ZipArchive sortie, string nom, string texte)
        {
            var e = sortie.CreateEntry(nom, CompressionLevel.Optimal);
            e.LastWriteTime = DateTimeOffset.Now;
            byte[] octets = new UTF8Encoding(false).GetBytes(texte);
            using (var vers = e.Open()) vers.Write(octets, 0, octets.Length);
        }

        // Dans SaveData.json, la valeur (du JSON en texte) d'une clé de « Data » : null si absente.
        static string Valeur(string donnees, string cle, out int debut, out int fin)
        {
            debut = fin = -1;
            if (donnees == null) return null;
            string marque = "\"" + cle + "\":\"";
            int i = donnees.IndexOf(marque, StringComparison.Ordinal);
            if (i < 0) return null;
            debut = i + marque.Length - 1;   // le guillemet ouvrant
            int j = debut + 1;
            while (j < donnees.Length && donnees[j] != '"') j += donnees[j] == '\\' ? 2 : 1;
            if (j >= donnees.Length) { debut = -1; return null; }
            fin = j + 1;
            return Json.Serialiseur.Deserialize<string>(donnees.Substring(debut, fin - debut));
        }

        const string AucunObjetTenu = "{\"Version\":\"0.0.0\"}";

        // Objets tenus à deux mains (bûche, pierre…) : rangés dans SaveData.json, pas dans
        // l'inventaire. Ceux du personnage remplacent ceux de l'ancien hôte. Le reste du fichier
        // (tout le monde, 700 Ko) est gardé tel quel, octet pour octet.
        static string AvecObjetsTenus(string donneesMonde, string tenus)
        {
            int debut, fin;
            Valeur(donneesMonde, "HeldOnlyItems", out debut, out fin);
            string valeur = Json.Serialiseur.Serialize(tenus ?? AucunObjetTenu);
            if (debut >= 0) return donneesMonde.Substring(0, debut) + valeur + donneesMonde.Substring(fin);
            int data = donneesMonde.IndexOf("\"Data\":{", StringComparison.Ordinal);
            if (data < 0) return donneesMonde;
            data += "\"Data\":{".Length;
            bool vide = donneesMonde.Length > data && donneesMonde[data] == '}';
            return donneesMonde.Substring(0, data) + "\"HeldOnlyItems\":" + valeur + (vide ? "" : ",") + donneesMonde.Substring(data);
        }

        static readonly Regex HeureSauvegarde = new Regex(@"(\\""SaveTime\\"":\\"")[^\\""]*(\\"")");

        // L'heure de sauvegarde mise à maintenant : la partie installée est la première de la liste
        // « Charger le jeu », et la plus récente de ce PC pour l'appli.
        static string AvecHeure(string etat, DateTimeOffset quand)
        {
            return HeureSauvegarde.Replace(etat, m => m.Groups[1].Value + quand.ToString("o", CultureInfo.InvariantCulture) + m.Groups[2].Value, 1);
        }

        // Le personnage de l'hôte d'une partie, au format d'une sauvegarde « client ».
        public static void ExtrairePersonnage(string zipMonde, string destination)
        {
            EcrireZip(destination, sortie =>
            {
                using (var monde = OuvrirLecture(zipMonde))
                {
                    foreach (var nom in FichiersJoueur.Concat(new[] { FichierEtat }))
                    {
                        var e = monde.GetEntry(nom);
                        if (e != null) Copier(e, sortie, nom);
                    }
                    int debut, fin;
                    string tenus = Valeur(LireTexte(monde, FichierDonnees), "HeldOnlyItems", out debut, out fin);
                    Ecrire(sortie, FichierDonnees, "{\"Version\":\"0.0.0\",\"Data\":{\"HeldOnlyItems\":" +
                        Json.Serialiseur.Serialize(tenus ?? AucunObjetTenu) + "}}");
                }
            });
        }

        // La partie avec le personnage donné à la place de celui de l'hôte (zipPersonnage null :
        // on garde celui du monde), et l'heure de sauvegarde mise à « quand ».
        public static void Composer(string zipMonde, string zipPersonnage, string destination, DateTimeOffset quand)
        {
            EcrireZip(destination, sortie =>
            {
                using (var monde = OuvrirLecture(zipMonde))
                using (var perso = zipPersonnage == null ? null : OuvrirLecture(zipPersonnage))
                {
                    foreach (var e in monde.Entries)
                    {
                        string nom = e.FullName;
                        if (perso != null && FichiersJoueur.Contains(nom))
                            Copier(perso.GetEntry(nom) ?? e, sortie, nom);
                        else if (perso != null && nom == FichierDonnees)
                        {
                            int debut, fin;
                            string tenus = Valeur(LireTexte(perso, FichierDonnees), "HeldOnlyItems", out debut, out fin);
                            Ecrire(sortie, nom, AvecObjetsTenus(LireTexte(monde, nom), tenus));
                        }
                        else if (nom == FichierEtat) Ecrire(sortie, nom, AvecHeure(LireTexte(monde, nom), quand));
                        else Copier(e, sortie, nom);
                    }
                    if (perso != null)
                        foreach (var nom in FichiersJoueur.Where(n => monde.GetEntry(n) == null))
                        {
                            var e = perso.GetEntry(nom);
                            if (e != null) Copier(e, sortie, nom);
                        }
                }
            });
        }

        // Un nouveau dossier de sauvegarde, numéroté comme ceux du jeu.
        public static string NouveauDossier(string compte, bool client)
        {
            string parent = Path.Combine(compte, client ? "MultiplayerClient" : "Multiplayer");
            Directory.CreateDirectory(parent);
            var hasard = new Random();
            for (;;)
            {
                string d = Path.Combine(parent, hasard.Next(0, int.MaxValue).ToString("D10"));
                if (Directory.Exists(d)) continue;
                Directory.CreateDirectory(d);
                return d;
            }
        }

        // Chaque hébergement ajoute une sauvegarde à la liste « Charger le jeu » (et une « client ») :
        // d'une partie, on n'en garde que les « garder » plus récentes, sans jamais effacer celles de
        // « protegees » (dossiers) ni celles des autres parties. Renvoie le nombre effacé.
        public static int Ranger(string compte, bool client, string gameId, int garder, ICollection<string> protegees)
        {
            int effacees = 0;
            foreach (var s in Lister(compte, client).Where(s => s.GameId == gameId).Skip(garder)
                         .Where(s => !protegees.Contains(s.Dossier, StringComparer.OrdinalIgnoreCase)))
            {
                try
                {
                    Directory.Delete(s.Dossier, true);
                    effacees++;
                }
                catch { }   // ouverte par le jeu : ce sera pour la prochaine fois
            }
            return effacees;
        }

        // Le fichier vide qui nomme une sauvegarde : « Normal_0_Days_15_01_02.name » pour une
        // partie, « MultiplayerClient.name » pour un personnage.
        public static void Nommer(string dossier, string nom)
        {
            string fichier = Regex.Replace(nom ?? "Partie", @"[\s:\\/*?""<>|]", "_") + ".name";
            File.WriteAllBytes(Path.Combine(dossier, fichier), new byte[0]);
        }
    }

    // La partie d'un serveur « Sons of the Forest » dans son dossier (synchronisé avec le cloud).
    class PartieSotf
    {
        public readonly string Dossier;
        // Sur ce PC seulement (app\serveurs\<id>) : l'heure à laquelle Installer a mis la partie dans
        // le jeu, puis celle de la dernière sauvegarde reprise. Seules les sauvegardes plus récentes
        // ont été faites en jeu depuis : ni la partie installée, ni une partie jouée avant sans
        // l'appli ne repartent au cloud. Toutes ces heures viennent de l'horloge de ce PC, comme
        // celles des sauvegardes de son jeu : celle du dernier hôte ne compte pas. Il note aussi les
        // sauvegardes de la partie que l'appli n'a pas vues passer (jouées sans elle, pas reprises,
        // ou d'avant sa première installation ici) : elles ne s'effacent jamais.
        readonly string fichierInstallee;
        // Sauvegardes de la partie gardées dans le jeu de ce PC (Multiplayer, et MultiplayerClient).
        const int AGarder = 3;

        public PartieSotf(string dossier, string fichierInstallee)
        {
            Dossier = dossier;
            this.fichierInstallee = fichierInstallee;
        }

        public string Monde { get { return Path.Combine(Dossier, @"monde\SaveData.zip"); } }
        string Miniature { get { return Path.Combine(Dossier, @"monde\" + Sotf.Miniature); } }
        string Infos { get { return Path.Combine(Dossier, "partie.json"); } }

        public string Personnage(string pseudo)
        {
            return Path.Combine(Dossier, @"personnages\" + pseudo + ".zip");
        }

        public Dictionary<string, object> LireInfos()
        {
            try { return Json.Lire(Infos) ?? new Dictionary<string, object>(); }
            catch { return new Dictionary<string, object>(); }
        }

        static DateTimeOffset Date(Dictionary<string, object> infos)
        {
            return Sotf.Date(Json.Texte(infos, "date"));
        }

        // Les sauvegardes du jeu plus récentes que cette heure sont à reprendre (MinValue : partie
        // jamais installée sur ce PC). Jusqu'à la version 17, le fichier donnait l'heure de chaque
        // sauvegarde installée (sans « seuil ») : la plus récente sert alors de seuil.
        DateTimeOffset Seuil()
        {
            var installee = LireInstallee();
            string seuil = Json.Texte(installee, "seuil");
            if (seuil != null) return Sotf.Date(seuil);
            return installee.Values.OfType<string>().Select(t => Sotf.Date(t)).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        }

        // Les dossiers des sauvegardes à ne jamais effacer.
        List<string> Protegees()
        {
            return Json.Textes(LireInstallee(), "gardees");
        }

        Dictionary<string, object> LireInstallee()
        {
            try { return Json.Lire(fichierInstallee) ?? new Dictionary<string, object>(); }
            catch { return new Dictionary<string, object>(); }
        }

        void NoterSeuil(DateTimeOffset date)
        {
            Noter(date, Protegees());
        }

        void Noter(DateTimeOffset seuil, IEnumerable<string> protegees)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fichierInstallee));
                Json.Ecrire(fichierInstallee, new Dictionary<string, object>
                {
                    { "seuil", seuil.ToString("o", CultureInfo.InvariantCulture) },
                    { "gardees", protegees.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList() }
                });
            }
            catch { }   // au pire, la partie installée repart une fois au cloud, telle quelle
        }

        // Les parties (GameId) des autres serveurs Sons of the Forest de ce PC.
        HashSet<string> PartiesDesAutres()
        {
            var ids = new HashSet<string>();
            string parent = Path.GetDirectoryName(Dossier);
            if (!Directory.Exists(parent)) return ids;
            foreach (var d in Directory.GetDirectories(parent))
            {
                if (string.Equals(d, Dossier, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(d, "partie.json"))) continue;
                try
                {
                    string id = Json.Texte(Json.Lire(Path.Combine(d, "partie.json")), "gameId");
                    if (id != null) ids.Add(id);
                }
                catch { }
            }
            return ids;
        }

        Dictionary<string, object> resume;
        DateTime resumeDe = DateTime.MinValue;

        // Nom de la partie et date de sa sauvegarde, pour l'interface (null : pas encore de partie).
        // Gardé tant que partie.json ne change pas : l'interface le redemande à chaque état.
        public Dictionary<string, object> Resume()
        {
            var ecrit = File.GetLastWriteTimeUtc(Infos);
            if (ecrit == resumeDe) return resume;
            resumeDe = ecrit;
            var infos = LireInfos();
            if (Json.Texte(infos, "gameId") == null) return resume = null;
            var date = Date(infos);
            return resume = new Dictionary<string, object>
            {
                { "nom", Json.Texte(infos, "nom") }, { "hote", Json.Texte(infos, "hote") },
                { "date", date == DateTimeOffset.MinValue ? 0 : date.ToUnixTimeMilliseconds() }
            };
        }

        // Ramène dans le dossier du serveur la dernière sauvegarde de la partie faite sur ce PC,
        // si elle est plus récente que celle qu'il a, avec le personnage de l'hôte (ce PC) à part.
        // « premiere » : le cloud est vide, la partie la plus récente de ce PC devient celle du
        // serveur. Renvoie vrai si quelque chose a changé.
        public bool Importer(string pseudo, bool premiere, Action<string> journal)
        {
            string compte = Sotf.Compte();
            if (compte == null)
            {
                if (premiere) throw new Exception("Sons of the Forest n'a encore rien sauvegardé sur ce PC");
                return false;
            }
            var infos = LireInfos();
            string gameId = Json.Texte(infos, "gameId");
            if (gameId == null && !premiere) return false;
            var parties = Sotf.Lister(compte, false);
            // Première partie du serveur : pas celle d'un autre serveur de l'appli (sa partie
            // installée est souvent la plus récente du jeu).
            int toutes = parties.Count;
            if (premiere)
            {
                var autres = PartiesDesAutres();
                parties = parties.Where(p => !autres.Contains(p.GameId)).ToList();
            }
            var derniere = gameId == null ? parties.FirstOrDefault() : parties.FirstOrDefault(p => p.GameId == gameId);
            if (derniere == null)
            {
                if (premiere) throw new Exception("aucune partie multijoueur sur ce PC" + (toutes > 0 ? " (à part celles des autres serveurs de l'appli)" : "") +
                    " : crée-la dans le jeu (Multijoueur → Héberger), sauvegarde, puis réessaie");
                return false;
            }
            // Seulement une sauvegarde faite en jeu depuis l'installation de la partie (ou la dernière
            // reprise) sur ce PC ; sans installation notée, plus récente que celle du serveur.
            var seuil = premiere ? DateTimeOffset.MinValue : Seuil();
            if (File.Exists(Monde) && derniere.Date <= (seuil != DateTimeOffset.MinValue ? seuil : Date(infos))) return false;
            // Jeu lancé : la sauvegarde peut être en train de s'écrire, on attend qu'elle soit posée.
            if ((DateTime.Now - File.GetLastWriteTime(derniere.Zip)).TotalSeconds < 5 && Sotf.JeuLance()) return false;

            Directory.CreateDirectory(Path.GetDirectoryName(Monde));
            string copie = Monde + ".partiel";
            File.Copy(derniere.Zip, copie, true);
            var lue = Sotf.Lire(copie);   // relue : la copie est bien un zip entier, de la même partie
            if (lue.GameId != derniere.GameId) throw new Exception("la sauvegarde a changé pendant la copie");
            Nuage.Remplacer(copie, Monde);
            string miniature = Path.Combine(derniere.Dossier, Sotf.Miniature);
            if (File.Exists(miniature)) File.Copy(miniature, Miniature, true);
            Sotf.ExtrairePersonnage(Monde, Personnage(pseudo));
            Json.Ecrire(Infos, new Dictionary<string, object>
            {
                { "gameId", derniere.GameId }, { "nom", derniere.Nom }, { "hote", pseudo },
                { "date", derniere.Date.ToString("o", CultureInfo.InvariantCulture) }
            });
            // Première partie du serveur : toutes ses sauvegardes sur ce PC (parties et personnages)
            // ont été jouées sans l'appli, elles ne s'effacent jamais.
            if (premiere)
                Noter(derniere.Date, Protegees().Concat(parties.Concat(Sotf.Lister(compte, true))
                    .Where(s => s.GameId == derniere.GameId).Select(s => s.Dossier)));
            else NoterSeuil(derniere.Date);
            journal("[Appli] Partie reprise du jeu : « " + (derniere.Nom ?? "?") + " », sauvegardée le " +
                derniere.Date.ToLocalTime().ToString("dd/MM à HH:mm:ss") + (premiere ? " (première partie du serveur)" : "") + ".");
            return true;
        }

        // Met la partie du serveur dans les sauvegardes du jeu, avec le personnage de ce joueur.
        // Renvoie le nom de la partie, tel que le jeu l'affiche dans « Charger le jeu ».
        public string Installer(string pseudo, Action<string> journal)
        {
            string compte = Sotf.Compte();
            if (compte == null)
                throw new Exception("Sons of the Forest n'a encore rien sauvegardé sur ce PC : lance le jeu et rejoins une fois un pote qui héberge la partie");
            if (!File.Exists(Monde)) throw new Exception("la partie n'est pas encore dans le cloud");
            var monde = Sotf.Lire(Monde);
            var infos = LireInfos();

            // Son personnage : le plus récent de ses sauvegardes « client » de cette partie, de celui
            // gardé dans le cloud, et du monde s'il est le dernier à l'avoir hébergé.
            var candidats = Sotf.Lister(compte, true).Where(s => s.GameId == monde.GameId).ToList();
            string garde = Personnage(pseudo);
            if (File.Exists(garde))
            {
                try { candidats.Add(Sotf.Lire(garde)); }
                catch { }
            }
            if (string.Equals(Json.Texte(infos, "hote"), pseudo, StringComparison.OrdinalIgnoreCase)) candidats.Add(monde);
            // À égalité (le même, gardé à plusieurs endroits), celui du monde : rien à recomposer.
            var choisi = candidats.OrderByDescending(c => c.Date).ThenBy(c => c.Zip == Monde ? 0 : 1).FirstOrDefault();
            if (choisi == null)
                throw new Exception("tu n'as pas encore de personnage dans cette partie : rejoins d'abord un pote qui l'héberge (et qu'il sauvegarde pendant que tu es là), puis tu pourras l'héberger à ton tour");
            journal("[Appli] Ton personnage : " + (choisi.Zip == Monde ? "celui du monde (tu l'as hébergé en dernier)"
                : choisi.Zip == garde ? "celui gardé dans le cloud" : "celui de tes sauvegardes du jeu sur ce PC") +
                ", sauvegardé le " + choisi.Date.ToLocalTime().ToString("dd/MM à HH:mm") + ".");

            // Une partie de ce PC plus récente que celle du serveur et que la dernière installée ou
            // reprise ici : jouée sans l'appli. Elle reste dans le jeu, mais ce n'est pas elle qu'on reprend.
            var avant = Seuil();
            var locales = Sotf.Lister(compte, false).Where(s => s.GameId == monde.GameId).ToList();
            var locale = locales.FirstOrDefault();
            if (locale != null && locale.Date > (avant > monde.Date ? avant : monde.Date).AddSeconds(2))
                journal("[Appli] Attention : ce PC a une sauvegarde de la partie plus récente que celle du cloud (" +
                    locale.Date.ToLocalTime().ToString("dd/MM à HH:mm") + "), sans doute jouée sans l'appli. Ce n'est pas elle qui est reprise : charge bien la partie installée maintenant (la première de la liste).");
            // Celles que l'appli n'a pas vues passer restent dans le jeu pour de bon.
            var protegees = Protegees();
            protegees.AddRange(locales.Where(s => s.Date > avant).Select(s => s.Dossier));
            // Première installation ici : ses personnages « client » d'avant l'appli restent aussi.
            if (avant == DateTimeOffset.MinValue) protegees.AddRange(candidats.Where(c => c.Dossier != null).Select(c => c.Dossier));

            string dossier = Sotf.NouveauDossier(compte, false);
            var quand = DateTimeOffset.Now;
            try
            {
                string zip = Path.Combine(dossier, "SaveData.zip");
                Sotf.Composer(Monde, choisi.Zip == Monde ? null : choisi.Zip, zip, quand);
                if (File.Exists(Miniature)) File.Copy(Miniature, Path.Combine(dossier, Sotf.Miniature), true);
                Sotf.Nommer(dossier, monde.Nom);
            }
            catch
            {
                try { Directory.Delete(dossier, true); }
                catch { }
                throw;
            }
            Noter(quand, protegees);
            // Les vieilles sauvegardes de la partie, déjà passées par l'appli (installées, reprises,
            // ou dépassées par une reprise) : le cloud a plus récent.
            int effacees = Sotf.Ranger(compte, false, monde.GameId, AGarder, protegees);
            if (effacees > 0)
                journal("[Appli] " + (effacees == 1 ? "Une vieille sauvegarde" : effacees + " vieilles sauvegardes") + " de la partie " +
                    (effacees == 1 ? "retirée" : "retirées") + " du jeu : « Charger le jeu » en garde " + AGarder + ".");
            return monde.Nom ?? "?";
        }

        // Après avoir hébergé : une sauvegarde « client » avec son personnage, pour le retrouver en
        // rejoignant la partie quand un autre l'héberge.
        public void PreparerClient(string pseudo, Action<string> journal)
        {
            string compte = Sotf.Compte();
            if (compte == null || !File.Exists(Monde)) return;
            if (!string.Equals(Json.Texte(LireInfos(), "hote"), pseudo, StringComparison.OrdinalIgnoreCase)) return;
            var monde = Sotf.Lire(Monde);
            if (!Sotf.Lister(compte, true).Any(s => s.GameId == monde.GameId && s.Date >= monde.Date))
            {
                string dossier = Sotf.NouveauDossier(compte, true);
                Sotf.ExtrairePersonnage(Monde, Path.Combine(dossier, "SaveData.zip"));
                Sotf.Nommer(dossier, "MultiplayerClient");
                journal("[Appli] Ton personnage est prêt pour rejoindre la partie chez un autre.");
            }
            // Les vieux personnages de la partie : le plus récent suffit, on en garde quelques-uns
            // (jamais ceux d'avant l'appli, notés comme les sauvegardes de la partie).
            Sotf.Ranger(compte, true, monde.GameId, AGarder, Protegees());
        }
    }

    // Le personnage de ce joueur dans les parties qu'il rejoint sans les héberger : le jeu ne le
    // sauvegarde que sur son PC (MultiplayerClient), le monde de l'hôte n'en sait rien. Après chaque
    // sauvegarde, l'appli l'envoie au cloud (/personnages, à côté des générations : pas besoin du
    // verrou) pour que l'onglet Joueurs le montre chez tout le monde. Pour chaque serveur Sons of the
    // Forest de la liste, le plus récent de sa partie, s'il l'est plus que le dernier envoyé d'ici
    // (app\serveurs\<id>\personnage-envoye.json).
    static class EnvoiPersonnages
    {
        static readonly Dictionary<string, string> parties = new Dictionary<string, string>();   // serveur → GameId de sa partie
        static string vu;   // dernière écriture vue dans MultiplayerClient, et serveurs de la liste
        static bool aRefaire;
        static DateTime partieAttendue = DateTime.MaxValue;   // un serveur n'a pas encore de partie dans le cloud : on y revient à cette heure
        static readonly Dictionary<string, string> erreurs = new Dictionary<string, string>();   // dernière dite, par serveur

        // Hors du fil de l'interface. journal(serveur, ligne).
        public static void Verifier(List<InfosServeur> serveurs, string pseudo, Action<InfosServeur, string> journal)
        {
            string compte = Sotf.Compte();
            if (compte == null || string.IsNullOrEmpty(pseudo) || serveurs.Count == 0) return;
            var dossier = new DirectoryInfo(Path.Combine(compte, "MultiplayerClient"));
            if (!dossier.Exists) return;
            // Rien de nouveau depuis le dernier tour : ni dossier ni fichier écrit (une sauvegarde peut
            // réécrire un dossier existant, ce qui ne change pas la date du dossier).
            DateTime ecrit = dossier.LastWriteTimeUtc;
            foreach (var d in dossier.GetDirectories("*", SearchOption.AllDirectories)) if (d.LastWriteTimeUtc > ecrit) ecrit = d.LastWriteTimeUtc;
            foreach (var f in dossier.GetFiles("*", SearchOption.AllDirectories)) if (f.LastWriteTimeUtc > ecrit) ecrit = f.LastWriteTimeUtc;
            string signature = ecrit.Ticks + "|" + string.Join(",", serveurs.Select(s => s.Id));
            if (signature == vu && !aRefaire && DateTime.Now < partieAttendue) return;
            vu = signature;
            aRefaire = false;
            partieAttendue = DateTime.MaxValue;
            var clients = Sotf.Lister(compte, true);
            foreach (var s in serveurs)
            {
                try
                {
                    string gameId = Partie(s);
                    // Partie pas encore dans le cloud (personne n'a hébergé) : on redemande dans 10 min, pas à chaque tour.
                    if (gameId == null) { partieAttendue = DateTime.Now.AddMinutes(10); continue; }
                    var dernier = clients.FirstOrDefault(c => c.GameId == gameId);
                    if (dernier == null) continue;
                    // Le jeu est peut-être encore en train de l'écrire : au prochain tour.
                    if ((DateTime.Now - File.GetLastWriteTime(dernier.Zip)).TotalSeconds < 5) { aRefaire = true; continue; }
                    var ici = ServeurLocal.Pour(s.Id);
                    Dictionary<string, object> note = null;
                    try { if (File.Exists(ici.PersonnageEnvoye)) note = Json.Lire(ici.PersonnageEnvoye); }
                    catch { }
                    if (dernier.Date <= Sotf.Date(Json.Texte(note, "date"))) continue;
                    Envoyer(s, ici, dernier, pseudo);
                    erreurs.Remove(s.Id);
                    journal(s, "[Appli] Ton personnage de « " + s.Nom + " » (sauvegardé le " + dernier.Date.ToLocalTime().ToString("dd/MM à HH:mm") +
                        ") est dans le cloud : l'onglet Joueurs le montre à tout le monde.");
                }
                catch (ServeurSupprimeException) { }
                catch (AccesRefuseException) { }
                catch (Exception ex)
                {
                    aRefaire = true;
                    string avant;
                    if (erreurs.TryGetValue(s.Id, out avant) && avant == ex.Message) continue;   // déjà dit
                    erreurs[s.Id] = ex.Message;
                    journal(s, "[Appli] Personnage de « " + s.Nom + " » pas encore envoyé au cloud (" + ex.Message + ") : nouvel essai dans un moment.");
                }
            }
        }

        // La partie (GameId) d'un serveur : son partie.json, sur ce PC s'il l'a déjà, sinon dans la
        // dernière génération du cloud. null : le cloud n'a pas encore de partie.
        static string Partie(InfosServeur s)
        {
            string id;
            if (parties.TryGetValue(s.Id, out id)) return id;
            string local = Path.Combine(ServeurLocal.Pour(s.Id).Dossier, "partie.json");
            try { if (File.Exists(local)) id = Json.Texte(Json.Lire(local), "gameId"); }
            catch { }
            if (id == null)
            {
                long generation = Json.Nombre(Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code).Donnees, "generation");
                if (generation <= 0) return null;
                var m = Nuage.Appeler("GET", "/monde?generation=" + generation, null, null, null, 15000, s.Code);
                string h = Json.Texte(Json.Dico(Json.Dico(m.Donnees, "fichiers"), "partie.json"), "h");
                if (h == null || !Regex.IsMatch(h, "^[0-9a-f]{64}$")) return null;
                string fichier = Path.Combine(Path.GetTempPath(), "survie-gifi-partie-" + h + ".json");
                try
                {
                    Nuage.RecupererObjet(h, fichier, null, s.Code);
                    id = Json.Texte(Json.Lire(fichier), "gameId");
                }
                finally { try { File.Delete(fichier); } catch { } }
            }
            if (id != null) parties[s.Id] = id;
            return id;
        }

        static void Envoyer(InfosServeur s, ServeurLocal ici, SauvegardeSotf sauvegarde, string pseudo)
        {
            string temp = Path.Combine(Path.GetTempPath(), "survie-gifi-personnage-" + s.Id);
            Directory.CreateDirectory(temp);
            string copie = Path.Combine(temp, "SaveData.zip"), gz = copie + ".gz";
            try
            {
                File.Copy(sauvegarde.Zip, copie, true);
                var lue = Sotf.Lire(copie);   // relue : la copie est bien un zip entier, du même personnage
                if (lue.GameId != sauvegarde.GameId || lue.Date != sauvegarde.Date) throw new Exception("la sauvegarde a changé pendant la copie");
                byte[] contenu = File.ReadAllBytes(copie);
                string h;
                using (var sha = SHA256.Create()) h = Nuage.Hex(sha.ComputeHash(contenu));
                using (var sortie = new FileStream(gz, FileMode.Create, FileAccess.Write))
                using (var compression = new GZipStream(sortie, CompressionLevel.Optimal))
                    compression.Write(contenu, 0, contenu.Length);
                Nuage.EnvoyerObjet(h, gz, null, null, s.Code);
                var r = Nuage.Appeler("POST", "/personnages", new Dictionary<string, object>
                {
                    { "pseudo", pseudo }, { "h", h }, { "date", sauvegarde.Date.ToUnixTimeMilliseconds() }
                }, null, null, 15000, s.Code);
                if (!r.Ok) throw new Exception("refusé par le cloud : " + r.Brut);
                Directory.CreateDirectory(Path.GetDirectoryName(ici.PersonnageEnvoye));
                Json.Ecrire(ici.PersonnageEnvoye, new Dictionary<string, object>
                {
                    { "date", sauvegarde.Date.ToString("o", CultureInfo.InvariantCulture) }, { "h", h }
                });
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }
    }
}
