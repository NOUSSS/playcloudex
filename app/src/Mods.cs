// Mods et plugins d'un serveur Minecraft, pris chez Modrinth, et son logiciel (Paper, Fabric ou NeoForge).
//
// La liste voulue, cloudex-mods.json, voyage avec le monde et décide seule de ce qui est lancé ; le registre
// du cloud ne sert qu'à prévenir les applis et le site. Sans ce fichier : un Paper d'avant, rien ne change
// pour lui.
//
// Le site ne donne que des identifiants : l'appli relit chaque version chez Modrinth (adresse, empreinte,
// dépendances).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cloudex
{
    class ModServeur
    {
        public string Projet, Version, Numero, Titre, Fichier, Url, Sha1, Sha512;
        public long Taille;
        // Ce que les joueurs doivent avoir : « requis » (sinon ils n'entrent pas), « envie » (n'agit que chez
        // celui qui l'installe), « option » (le serveur suffit) ou « non ». Serveur faux : mod seulement dans
        // le pack des joueurs.
        public string Joueurs;
        public bool Serveur = true;
        public bool DuPack;                                    // vient du modpack : ni retiré ni changé seul
        public bool Demande;                                   // choisi par quelqu'un ; sinon là parce qu'un autre en a besoin
        public List<string> Besoins = new List<string>();      // projets dont il a besoin

        public static ModServeur Depuis(Dictionary<string, object> d)
        {
            return new ModServeur
            {
                Projet = Json.Texte(d, "projet"), Version = Json.Texte(d, "version"), Numero = Json.Texte(d, "numero"), Titre = Json.Texte(d, "titre"),
                Fichier = Json.Texte(d, "fichier"), Url = Json.Texte(d, "url"), Sha1 = Json.Texte(d, "sha1"), Sha512 = Json.Texte(d, "sha512"),
                Taille = Json.Nombre(d, "taille"), Joueurs = Json.Texte(d, "joueurs") ?? "option", Serveur = Json.Vrai(d, "serveur"),
                Demande = Json.Vrai(d, "demande"), DuPack = Json.Vrai(d, "duPack"), Besoins = Json.Textes(d, "besoins")
            };
        }

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "projet", Projet }, { "version", Version }, { "numero", Numero }, { "titre", Titre }, { "fichier", Fichier }, { "url", Url },
                { "sha1", Sha1 }, { "sha512", Sha512 }, { "taille", Taille }, { "joueurs", Joueurs }, { "serveur", Serveur },
                { "demande", Demande }, { "duPack", DuPack }, { "besoins", Besoins.ToArray() }
            };
        }
    }

    class ListeMods
    {
        public const string Fichier = "cloudex-mods.json";

        public string Logiciel = "paper", Minecraft, Chargeur;
        public List<ModServeur> Mods = new List<ModServeur>();
        public Modpack Modpack;                                // celui d'où viennent les mods DuPack (Modpacks.cs), ou null
        // Jars que l'appli a mis elle-même (« mods/x.jar » : sha512) : les seuls qu'elle remplace ou retire.
        public Dictionary<string, string> Poses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Fichiers mis à la main que quelqu'un a retirés pendant que le serveur tournait.
        public List<string> ARetirer = new List<string>();
        // Mods choisis avec un autre logiciel : repris si le serveur y revient.
        public Dictionary<string, List<string>> Ranges = new Dictionary<string, List<string>>();
        public bool MondeCommun;                               // le monde a tourné en dernier avec Fabric ou NeoForge (PreparerMonde)
        public string LogicielPose;                            // « fabric 26.3 0.20.1 » : le jar du serveur mis en place

        public string Dossier { get { return Logiciel == "paper" ? "plugins" : "mods"; } }
        public bool Modde { get { return Logiciel != "paper"; } }
        public string Cle { get { return Logiciel + " " + Minecraft + " " + Chargeur; } }

        public static ListeMods Lire(byte[] octets)
        {
            var l = new ListeMods();
            if (octets == null) return l;
            var d = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)) as Dictionary<string, object>;
            if (d == null) throw new Exception(Fichier + " illisible");
            string logiciel = Json.Texte(d, "logiciel");
            // Un logiciel d'une appli plus récente : lancer Paper à la place abîmerait le monde.
            if (!Logiciels.Noms.ContainsKey(logiciel ?? "")) throw new Exception("ce serveur demande une version plus récente de Cloudex");
            l.Logiciel = logiciel;
            l.Minecraft = Json.Texte(d, "minecraft");
            l.Chargeur = Json.Texte(d, "chargeur");
            l.LogicielPose = Json.Texte(d, "logicielPose");
            l.MondeCommun = Json.Vrai(d, "mondeCommun");
            l.Modpack = Modpack.Depuis(Json.Dico(d, "modpack"));
            l.Mods = Json.Dicos(d, "mods").Select(ModServeur.Depuis).Where(m => m.Projet != null && Modrinth.NomSur(m.Fichier) && Modrinth.EmpreinteSure(m.Sha512)).ToList();
            foreach (var p in Json.Dico(d, "poses") ?? new Dictionary<string, object>()) l.Poses[p.Key] = p.Value as string;
            l.ARetirer = Json.Textes(d, "aRetirer").Where(Modrinth.NomSur).ToList();
            var ranges = Json.Dico(d, "ranges");
            foreach (var nom in Logiciels.Noms.Keys)
            {
                var r = Json.Textes(ranges, nom);
                if (r.Count > 0) l.Ranges[nom] = r;
            }
            return l;
        }

        public static ListeMods Du(string dossier)
        {
            string f = Path.Combine(dossier, Fichier);
            return Lire(File.Exists(f) ? File.ReadAllBytes(f) : null);
        }

        public byte[] Ecrire()
        {
            return new UTF8Encoding(false).GetBytes(Json.Serialiseur.Serialize(new Dictionary<string, object>
            {
                { "logiciel", Logiciel }, { "minecraft", Minecraft }, { "chargeur", Chargeur }, { "logicielPose", LogicielPose }, { "mondeCommun", MondeCommun },
                { "modpack", Modpack == null ? null : Modpack.VersJson() }, { "mods", Mods.Select(m => m.VersJson()).ToArray() }, { "poses", Poses.ToDictionary(p => p.Key, p => (object)p.Value) },
                { "aRetirer", ARetirer.ToArray() }, { "ranges", Ranges.ToDictionary(r => r.Key, r => (object)r.Value.ToArray()) }
            }));
        }

        public void Enregistrer(string dossier)
        {
            string f = Path.Combine(dossier, Fichier);
            File.WriteAllBytes(f + ".tmp", Ecrire());
            if (File.Exists(f)) File.Delete(f);
            File.Move(f + ".tmp", f);
        }

        public ListeMods Copie() { return Lire(Ecrire()); }

        // Les jars que le dossier du serveur doit avoir : « mods/x.jar » : le mod.
        public Dictionary<string, ModServeur> Voulus()
        {
            var v = new Dictionary<string, ModServeur>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in Mods.Where(m => m.Serveur)) v[Dossier + "/" + m.Fichier] = m;
            return v;
        }

        // Ce qui n'est plus voulu parmi nos jars, dans le dossier de ce logiciel : les plugins d'un serveur
        // passé à Fabric restent là, sans être lus, pour un retour à Paper.
        public List<string> EnTrop()
        {
            var v = Voulus();
            return Poses.Keys.Where(f => f.StartsWith(Dossier + "/", StringComparison.OrdinalIgnoreCase) && !v.ContainsKey(f))
                .Concat(ARetirer.Select(f => Dossier + "/" + f).Where(f => !v.ContainsKey(f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Un changement attend-il le prochain démarrage ?
        public bool EnAttente
        {
            get { string h; return EnTrop().Count > 0 || Voulus().Any(v => !Poses.TryGetValue(v.Key, out h) || h != v.Value.Sha512); }
        }

        // Le pack des potes : tout ce qui sert aux joueurs, aux versions du serveur. Sans les mods du modpack, qu'ils lisent
        // eux-mêmes dans le sien.
        public List<ModServeur> Pack()
        {
            if (!Modde || !Mods.Any(m => m.Joueurs == "requis" || m.Joueurs == "envie")) return new List<ModServeur>();
            return Mods.Where(m => m.Joueurs != "non" && !m.DuPack).ToList();
        }

        // Dépendances que plus personne ne demande.
        public void Nettoyer()
        {
            var utiles = new HashSet<string>();
            var aVoir = new Queue<ModServeur>(Mods.Where(m => m.Demande || m.DuPack));
            while (aVoir.Count > 0)
            {
                var m = aVoir.Dequeue();
                if (!utiles.Add(m.Projet)) continue;
                foreach (var b in Mods.Where(x => m.Besoins.Contains(x.Projet))) aVoir.Enqueue(b);
            }
            Mods.RemoveAll(m => !utiles.Contains(m.Projet));
        }
    }

    // Un mode fun de la création (MODES_FUN, site/gestion.html).
    class ModeFun { public string Projet, Version, Sha512; }

    static class Modrinth
    {
        const string Api = "https://api.modrinth.com/";
        const string Cdn = "https://cdn.modrinth.com/";
        static readonly Regex Identifiant = new Regex("^[A-Za-z0-9]{8}$");
        const int ModsMax = 300;

        // Plugins que Cloudex installe et tient à jour lui-même sur un serveur Paper (Plugins) : leur projet
        // chez Modrinth, pour ne pas en mettre un second à côté.
        public static readonly Dictionary<string, string> Geres = new Dictionary<string, string>
        {
            { "wKkoqHrH", "Geyser-Spigot.jar" }, { "bWrNNfkb", "floodgate-spigot.jar" }, { "P1OZGk5p", "ViaVersion.jar" },
            { "NpvuJQoq", "ViaBackwards.jar" }, { "fALzjamp", "Chunky.jar" }
        };

        // Fabric API : presque tous les mods Fabric en ont besoin, et beaucoup ne le disent pas à Modrinth
        // (LuckPerms). Sans elle, le serveur refuse de démarrer.
        const string FabricApi = "P7dR8mSH";

        public static bool NomSur(string nom)
        {
            return nom != null && Regex.IsMatch(nom, "^[^\\\\/:*?\"<>|\\x00-\\x1f.][^\\\\/:*?\"<>|\\x00-\\x1f]{0,140}\\.jar$", RegexOptions.IgnoreCase);
        }

        // L'empreinte nomme aussi le fichier de la réserve.
        public static bool EmpreinteSure(string sha512) { return Regex.IsMatch(sha512 ?? "", @"\A[0-9a-f]{128}\z"); }

        public static bool IdentifiantSur(string id) { return Identifiant.IsMatch(id ?? ""); }

        public static object Appel(string chemin)
        {
            for (int essai = 1; ; essai++)
            {
                try { return Json.Serialiseur.DeserializeObject(Web.Texte(Api + chemin)); }
                catch (WebException ex)
                {
                    var r = ex.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null;
                    if (essai >= 3) throw new Exception("Modrinth ne répond pas (" + ex.Message + ")");
                }
                Thread.Sleep(1500 * essai);
            }
        }

        static string[] Chargeurs(string logiciel) { return logiciel == "paper" ? new[] { "paper", "spigot", "bukkit", "purpur" } : new[] { logiciel }; }

        static bool Va(Dictionary<string, object> version, ListeMods l)
        {
            return Json.Textes(version, "loaders").Any(Chargeurs(l.Logiciel).Contains) && Json.Textes(version, "game_versions").Contains(l.Minecraft);
        }

        static string Tableau(IEnumerable<string> valeurs) { return Uri.EscapeDataString(Json.Serialiseur.Serialize(valeurs.ToArray())); }

        // La meilleure version d'un projet pour ce serveur (stable d'abord, la plus récente), ou null.
        static Dictionary<string, object> Derniere(string projet, ListeMods l)
        {
            var versions = Val.Liste(Appel("v2/project/" + projet + "/version?include_changelog=false&loaders=" + Tableau(Chargeurs(l.Logiciel))
                + "&game_versions=" + Tableau(new[] { l.Minecraft }))).OfType<Dictionary<string, object>>().Where(v => Va(v, l)).ToList();
            return versions.FirstOrDefault(v => Json.Texte(v, "version_type") == "release") ?? versions.FirstOrDefault();
        }

        // « environment » (API v3) dit de quel côté va une version ; client_side, plus ancien, se trompe
        // souvent (Create : « optional », alors qu'il est obligatoire).
        static void Cote(ModServeur m, Dictionary<string, object> projet)
        {
            string cote = Json.Texte(Appel("v3/version/" + m.Version) as Dictionary<string, object>, "environment");
            switch (cote)
            {
                case "client_and_server": m.Joueurs = "requis"; break;
                case "client_only": m.Joueurs = "envie"; m.Serveur = false; break;
                case "client_only_server_optional": m.Joueurs = "envie"; break;
                case "server_only": case "dedicated_server_only": m.Joueurs = "non"; break;
                case "server_only_client_optional": case "client_or_server": case "client_or_server_prefers_both": m.Joueurs = "option"; break;
                case "singleplayer_only": throw new Exception(m.Titre + " ne marche qu'en solo");
                default:
                    string client = Json.Texte(projet, "client_side");
                    m.Joueurs = client == "required" ? "requis" : client == "unsupported" ? "non" : "option";
                    m.Serveur = Json.Texte(projet, "server_side") != "unsupported";
                    if (!m.Serveur && m.Joueurs != "non") m.Joueurs = "envie";   // absent du serveur : il ne peut pas l'exiger
                    break;
            }
        }

        static ModServeur Lire(Dictionary<string, object> version, ListeMods l, out List<Dictionary<string, object>> dependances)
        {
            var projet = Appel("v2/project/" + Json.Texte(version, "project_id")) as Dictionary<string, object>;
            if (projet == null) throw new Exception("mod introuvable chez Modrinth");
            string titre = Json.Texte(projet, "title");
            var fichiers = Json.Dicos(version, "files");
            var f = fichiers.FirstOrDefault(x => Json.Vrai(x, "primary")) ?? fichiers.FirstOrDefault();
            var h = Json.Dico(f, "hashes");
            var m = new ModServeur
            {
                Projet = Json.Texte(version, "project_id"), Version = Json.Texte(version, "id"), Numero = Json.Texte(version, "version_number"), Titre = titre,
                Fichier = Json.Texte(f, "filename"), Url = Json.Texte(f, "url"), Taille = Json.Nombre(f, "size"),
                Sha1 = (Json.Texte(h, "sha1") ?? "").ToLowerInvariant(), Sha512 = (Json.Texte(h, "sha512") ?? "").ToLowerInvariant()
            };
            if (!NomSur(m.Fichier) || m.Url == null || !m.Url.StartsWith(Cdn) || !Regex.IsMatch(m.Sha512, "^[0-9a-f]{128}$") || !Regex.IsMatch(m.Sha1, "^[0-9a-f]{40}$"))
                throw new Exception(titre + " n'a pas de fichier utilisable");
            if (l.Modde) Cote(m, projet);
            else m.Joueurs = "option";                         // plugin Paper : les joueurs n'ont rien à installer
            dependances = Json.Dicos(version, "dependencies");
            return m;
        }

        // La liste après un changement, dépendances comprises. « presents » : les jars déjà dans le dossier du
        // serveur (noms seuls). Rien n'est écrit ici. Une erreur, et rien ne change.
        public static ListeMods Changer(ListeMods avant, IEnumerable<KeyValuePair<string, string>> ajouter, IEnumerable<string> retirer, ICollection<string> presents)
        {
            var l = avant.Copie();
            if (l.Minecraft == null) throw new Exception("la version de Minecraft de ce serveur est inconnue. Héberge-le une fois d'abord");
            foreach (var r in retirer)
            {
                // Un jar mis à la main n'a pas de projet : « fichier:<nom> », seulement s'il est vraiment là.
                if (r.StartsWith("fichier:"))
                {
                    string nom = presents.FirstOrDefault(p => string.Equals(p, r.Substring(8), StringComparison.OrdinalIgnoreCase));
                    if (nom == null || !NomSur(nom) || Reserve(l, nom)) throw new Exception("ce fichier ne se retire pas");
                    if (!l.ARetirer.Contains(nom)) l.ARetirer.Add(nom);
                    continue;
                }
                var m = l.Mods.FirstOrDefault(x => x.Projet == r);
                if (m != null && m.DuPack) throw new Exception(m.Titre + " fait partie du modpack");
                if (m != null) m.Demande = false;
            }
            var file = new Queue<Demande>();
            foreach (var a in ajouter)
            {
                if (!Identifiant.IsMatch(a.Key ?? "") || (a.Value != null && !Identifiant.IsMatch(a.Value))) throw new Exception("mod inconnu");
                file.Enqueue(new Demande { Projet = a.Key, Version = a.Value });
            }
            var faits = new HashSet<string>();
            var ennemis = new List<Tuple<ModServeur, string>>();
            while (file.Count > 0)
            {
                var d = file.Dequeue();
                var deja = l.Mods.FirstOrDefault(m => m.Projet == d.Projet);
                if (faits.Contains(d.Projet) || (d.Pour != null && deja != null))
                {
                    if (d.Pour == null && deja != null) deja.Demande = true;
                    continue;
                }
                if (deja != null && deja.DuPack) throw new Exception(deja.Titre + " est déjà dans le modpack");
                string gere;
                if (!l.Modde && Geres.TryGetValue(d.Projet, out gere) && presents.Contains(gere, StringComparer.OrdinalIgnoreCase))
                {
                    if (d.Pour != null) continue;              // la dépendance est déjà là, tenue à jour par Cloudex
                    throw new Exception("Cloudex l'installe déjà et le tient à jour");
                }
                var v = d.Version != null ? Appel("v2/version/" + d.Version) as Dictionary<string, object> : null;
                if (v != null && Json.Texte(v, "project_id") != d.Projet) throw new Exception("mod inconnu");
                // Une dépendance qui nomme une version d'un autre logiciel ou d'un autre Minecraft : la bonne à la place.
                if (v == null || (d.Pour != null && !Va(v, l))) v = Derniere(d.Projet, l);
                if (v == null || !Va(v, l))
                {
                    if (d.Facultatif) continue;
                    string titre = Titre(d.Projet);
                    throw new Exception(d.Pour == null ? titre + " n'existe pas pour " + Logiciels.Noms[l.Logiciel] + " " + l.Minecraft
                        : d.Pour + " a besoin de " + titre + ", qui n'existe pas pour " + Logiciels.Noms[l.Logiciel] + " " + l.Minecraft);
                }
                List<Dictionary<string, object>> dependances;
                var mod = Lire(v, l, out dependances);
                mod.Demande = d.Pour == null || (deja != null && deja.Demande);
                if (deja != null) l.Mods.Remove(deja);
                faits.Add(mod.Projet);
                Doublon(l, mod, presents);
                l.Mods.Add(mod);
                if (l.Mods.Count(m => !m.DuPack) > ModsMax) throw new Exception("pas plus de " + ModsMax + " mods");
                foreach (var dep in dependances)
                {
                    string p = Json.Texte(dep, "project_id"), sorte = Json.Texte(dep, "dependency_type");
                    if (p == null && Json.Texte(dep, "version_id") != null)
                        p = Json.Texte(Appel("v2/version/" + Json.Texte(dep, "version_id")) as Dictionary<string, object>, "project_id");
                    if (p == null) continue;
                    if (sorte == "incompatible") ennemis.Add(Tuple.Create(mod, p));
                    if (sorte != "required") continue;
                    mod.Besoins.Add(p);
                    file.Enqueue(new Demande { Projet = p, Version = Json.Texte(dep, "version_id"), Pour = mod.Titre });
                }
                if (l.Logiciel == "fabric" && mod.Projet != FabricApi && !mod.Besoins.Contains(FabricApi))
                {
                    mod.Besoins.Add(FabricApi);
                    file.Enqueue(new Demande { Projet = FabricApi, Pour = mod.Titre, Facultatif = true });
                }
            }
            l.Nettoyer();
            Modpacks.AvecBesoins(l.Mods, l.Mods.Where(m => m.Serveur && !m.DuPack));
            foreach (var e in ennemis)
            {
                var autre = l.Mods.FirstOrDefault(m => m.Projet == e.Item2);
                if (autre != null) throw new Exception(e.Item1.Titre + " ne marche pas avec " + autre.Titre);
            }
            foreach (var r in retirer)
            {
                var reste = l.Mods.FirstOrDefault(m => m.Projet == r);
                if (reste == null) continue;
                var qui = l.Mods.FirstOrDefault(m => m.Besoins.Contains(r));
                throw new Exception((qui == null ? "un autre mod" : qui.Titre) + " a besoin de " + reste.Titre);
            }
            return l;
        }

        // Le datapack d'un mode fun, dans world/datapacks : ce début de nom dit que Cloudex l'a mis à la création.
        public const string DebutMode = "world/datapacks/cloudex-";

        // Les modes fun d'un serveur neuf, avant son premier lancement : datapacks dans le monde, plugins dans la liste des
        // mods. La version et l'empreinte sont celles que le site nomme, essayées : jamais une autre, même plus récente.
        public static void PoserModes(string dossier, string minecraft, List<ModeFun> modes, Action<string, long, long> progression, CancellationToken annulation)
        {
            var plugins = new List<KeyValuePair<string, string>>();
            foreach (var mode in modes)
            {
                if (!Identifiant.IsMatch(mode.Projet ?? "") || !Identifiant.IsMatch(mode.Version ?? "")) throw new Exception("mode de jeu inconnu");
                var v = Appel("v2/version/" + mode.Version) as Dictionary<string, object>;
                if (v == null || Json.Texte(v, "project_id") != mode.Projet) throw new Exception("mode de jeu introuvable chez Modrinth");
                if (!Json.Textes(v, "game_versions").Contains(minecraft)) throw new Exception("ce mode de jeu n'existe pas pour Minecraft " + minecraft);
                if (!Json.Textes(v, "loaders").Contains("datapack")) { plugins.Add(new KeyValuePair<string, string>(mode.Projet, mode.Version)); continue; }
                var projet = Appel("v2/project/" + mode.Projet) as Dictionary<string, object>;
                var fichiers = Json.Dicos(v, "files");
                var f = fichiers.FirstOrDefault(x => Json.Vrai(x, "primary")) ?? fichiers.FirstOrDefault();
                string slug = Json.Texte(projet, "slug") ?? "";
                var m = new ModServeur { Titre = Json.Texte(projet, "title"), Url = Json.Texte(f, "url"), Sha512 = (Json.Texte(Json.Dico(f, "hashes"), "sha512") ?? "").ToLowerInvariant() };
                if (!Regex.IsMatch(slug, "^[a-z0-9_-]{1,64}$") || !Regex.IsMatch(m.Sha512, "^[0-9a-f]{128}$")) throw new Exception(m.Titre + " n'a pas de fichier utilisable");
                Verifier(mode, m);
                string chemin = Path.Combine(dossier, (DebutMode + slug + ".zip").Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                File.Copy(Telecharger(m, (fait, total) => progression(m.Titre + "…", fait, total), annulation), chemin, true);
            }
            if (plugins.Count == 0) return;
            string d = Path.Combine(dossier, "plugins");
            var presents = Directory.Exists(d) ? Directory.GetFiles(d, "*.jar").Select(Path.GetFileName).ToList() : new List<string>();
            var l = Changer(new ListeMods { Minecraft = minecraft }, plugins, new string[0], presents);
            foreach (var mode in modes)
                foreach (var m in l.Mods.Where(m => m.Projet == mode.Projet)) Verifier(mode, m);
            // Avec des empreintes, seuls les plugins nommés dans l'ordre se posent : une dépendance s'y nomme aussi.
            var autre = modes.Any(x => x.Sha512 != null) ? l.Mods.FirstOrDefault(m => modes.All(x => x.Projet != m.Projet)) : null;
            if (autre != null) throw new Exception("ce mode de jeu demande " + autre.Titre + ", qui n'a pas été essayé");
            Poser(dossier, l, progression, annulation);
            l.Enregistrer(dossier);
        }

        // Sans empreinte : un site d'avant n'en donne pas.
        static void Verifier(ModeFun mode, ModServeur m)
        {
            if (mode.Sha512 != null && mode.Sha512 != m.Sha512) throw new Exception("le fichier de " + m.Titre + " n'est plus celui qui a été essayé");
        }

        class Demande { public string Projet, Version, Pour; public bool Facultatif; }

        static string Titre(string projet)
        {
            return Json.Texte(Appel("v2/project/" + projet) as Dictionary<string, object>, "title") ?? "ce mod";
        }

        // Le jar de Cloudex et ceux qu'il tient à jour ne se retirent pas d'ici.
        public static bool Reserve(ListeMods l, string fichier)
        {
            return !l.Modde && (string.Equals(fichier, "Cloudex.jar", StringComparison.OrdinalIgnoreCase) || Geres.Values.Contains(fichier, StringComparer.OrdinalIgnoreCase));
        }

        // Le même plugin déjà mis à la main (« EssentialsX-2.21.jar ») : deux exemplaires empêcheraient l'un
        // des deux de se charger, ou le serveur de démarrer. Le nouveau prend sa place.
        static void Doublon(ListeMods l, ModServeur m, IEnumerable<string> presents)
        {
            string racine = Racine(m.Fichier);
            if (racine.Length < 3) return;
            foreach (var p in presents)
                if (Racine(p) == racine && !l.Poses.ContainsKey(l.Dossier + "/" + p) && !Reserve(l, p) && NomSur(p) && !l.ARetirer.Contains(p)) l.ARetirer.Add(p);
        }

        static string Racine(string fichier) { return Regex.Replace(Path.GetFileNameWithoutExtension(fichier), @"[-_+ .]*v?\d.*$", "").ToLowerInvariant(); }

        // Le même choix de mods avec un autre logiciel ou une autre version du jeu. « perdus » : ceux qui n'y
        // existent pas.
        public static ListeMods Convertir(ListeMods avant, string logiciel, string minecraft, string chargeur, ICollection<string> presents, List<string> perdus)
        {
            var l = avant.Copie();
            var projets = avant.Mods.Where(m => m.Demande).Select(m => m.Projet).ToList();
            if (logiciel != avant.Logiciel)
            {
                l.Ranges[avant.Logiciel] = projets;
                List<string> ranges;
                if (l.Ranges.TryGetValue(logiciel, out ranges)) projets = ranges.Concat(projets).Distinct().ToList();
                l.Ranges.Remove(logiciel);
                l.ARetirer.Clear();
            }
            l.Logiciel = logiciel;
            l.Minecraft = minecraft;
            l.Chargeur = chargeur;
            l.Mods.Clear();
            foreach (var p in projets)
            {
                // Un par un : un mod qui n'existe pas là n'emporte pas les autres.
                if (Derniere(p, l) == null) { perdus.Add(Titre(p)); continue; }
                l = AjouterSiPossible(l, p, presents, perdus);
            }
            return l;
        }

        // Un mod qui n'existe pas là va dans « perdus ».
        public static ListeMods AjouterSiPossible(ListeMods l, string projet, ICollection<string> presents, List<string> perdus)
        {
            try { return Changer(l, new[] { new KeyValuePair<string, string>(projet, null) }, new string[0], presents); }
            catch (Exception ex)
            {
                if (ex.Message.StartsWith("Modrinth ne répond pas")) throw;
                perdus.Add(Titre(projet));
                return l;
            }
        }

        // Les versions Modrinth de ces jars, d'un seul appel : sha512 → version (API v3). Un jar inconnu n'y est pas.
        public static Dictionary<string, Dictionary<string, object>> ParEmpreinte(IEnumerable<string> sha512)
        {
            var corps = new Dictionary<string, object> { { "hashes", sha512.ToArray() }, { "algorithm", "sha512" } };
            for (int essai = 1; ; essai++)
            {
                try
                {
                    var d = Json.Serialiseur.DeserializeObject(Web.Envoyer(Api + "v3/version_files", Json.Serialiseur.Serialize(corps))) as Dictionary<string, object>;
                    return d.Where(v => v.Value is Dictionary<string, object>).ToDictionary(v => v.Key.ToLowerInvariant(), v => (Dictionary<string, object>)v.Value);
                }
                catch (WebException ex) { if (essai >= 3) throw new Exception("Modrinth ne répond pas (" + ex.Message + ")"); }
                Thread.Sleep(1500 * essai);
            }
        }

        // ---------- fichiers ----------

        static string Reserve_ { get { return Path.Combine(Chemins.Cache, "mods"); } }

        static string DansReserve(string sha512)
        {
            if (!EmpreinteSure(sha512)) throw new Exception("empreinte de fichier illisible");
            return Path.Combine(Reserve_, sha512 + ".jar");
        }

        public static bool EnReserve(string sha512) { return File.Exists(DansReserve(sha512)); }

        // Un jar apporté par un modpack, sans adresse à lui.
        public static void Ranger(string sha512, byte[] jar)
        {
            Directory.CreateDirectory(Reserve_);
            File.WriteAllBytes(DansReserve(sha512), jar);
        }

        // Le jar d'un mod, téléchargé dans la réserve de ce PC s'il n'y est pas (une par empreinte).
        public static string Telecharger(ModServeur m, Action<long, long> progression, CancellationToken annulation)
        {
            string f = DansReserve(m.Sha512);
            if (File.Exists(f) && Sha512(f) == m.Sha512) { File.SetLastWriteTime(f, DateTime.Now); return f; }
            if (!ContenuPack.AdresseSure(m.Url)) throw new Exception("adresse de " + m.Titre + " refusée");
            Directory.CreateDirectory(Reserve_);
            string partiel = f + "." + Guid.NewGuid().ToString("N") + ".partiel";
            try
            {
                Web.Copier(m.Url, partiel, progression, annulation);
                if (Sha512(partiel) != m.Sha512) throw new Exception(m.Titre + " abîmé pendant le téléchargement (empreinte différente)");
                if (File.Exists(f)) File.Delete(f);
                File.Move(partiel, f);
            }
            finally { try { File.Delete(partiel); } catch { } }
            return f;
        }

        public static string Sha512(string fichier)
        {
            using (var sha = SHA512.Create())
            using (var flux = File.OpenRead(fichier)) return Nuage.Hex(sha.ComputeHash(flux)).ToLowerInvariant();
        }

        // La réserve ne garde pas plus de 30 jours un jar qui ne sert plus.
        public static void Menage()
        {
            if (!Directory.Exists(Reserve_)) return;
            foreach (var f in Directory.GetFiles(Reserve_))
                if (DateTime.Now - File.GetLastWriteTime(f) > TimeSpan.FromDays(30))
                    try { File.Delete(f); } catch { }
        }

        // Tous les jars de la liste dans la réserve : après, les poser ne demande plus le réseau.
        public static void Precharger(ListeMods l, Action<string, long, long> progression, CancellationToken annulation)
        {
            string h;
            if (l.Voulus().Any(v => v.Value.Url == null && (!l.Poses.TryGetValue(v.Key, out h) || h != v.Value.Sha512))) Modpacks.Reprendre(l, annulation);
            var liste = l.Voulus().Where(v => !l.Poses.TryGetValue(v.Key, out h) || h != v.Value.Sha512).Select(v => v.Value).ToList();
            for (int i = 0; i < liste.Count; i++)
            {
                string texte = (liste.Count > 1 ? (i + 1) + "/" + liste.Count + " : " : "") + liste[i].Titre + "…";
                Telecharger(liste[i], (fait, total) => progression(texte, fait, total), annulation);
            }
        }

        // Met les jars du dossier d'accord avec la liste, juste avant de lancer. Renvoie ce qui a changé.
        public static List<string> Poser(string dossier, ListeMods l, Action<string, long, long> progression, CancellationToken annulation)
        {
            var faits = new List<string>();
            Precharger(l, progression, annulation);
            foreach (var f in l.EnTrop())
            {
                string chemin = Path.Combine(dossier, f.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(chemin)) { File.Delete(chemin); faits.Add(Path.GetFileName(f) + " retiré"); }
                l.Poses.Remove(f);
            }
            l.ARetirer.Clear();
            foreach (var v in l.Voulus())
            {
                string chemin = Path.Combine(dossier, v.Key.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(chemin) && new FileInfo(chemin).Length == v.Value.Taille && Sha512(chemin) == v.Value.Sha512) { l.Poses[v.Key] = v.Value.Sha512; continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(chemin));
                File.Copy(Telecharger(v.Value, (fait, total) => { }, annulation), chemin + ".tmp", true);
                if (File.Exists(chemin)) File.Delete(chemin);
                File.Move(chemin + ".tmp", chemin);
                l.Poses[v.Key] = v.Value.Sha512;
                faits.Add(v.Value.Titre + " " + v.Value.Numero);
            }
            return faits;
        }
    }

    // Les logiciels de serveur : où les prendre, comment les installer et les lancer.
    static class Logiciels
    {
        public static readonly Dictionary<string, string> Noms = new Dictionary<string, string> { { "paper", "Paper" }, { "fabric", "Fabric" }, { "neoforge", "NeoForge" } };
        const string Fabric = "https://meta.fabricmc.net/v2/versions/";
        const string Neo = "https://maven.neoforged.net/";
        // NeoForge s'installe sur chaque PC : son installateur voyage avec le monde, pas ce qu'il installe.
        public const string InstalleurNeo = "neoforge-installer.jar";
        public const string Garde = "libraries/cloudex-garde.jar";
        const string DebutMin = "1.21";                        // comme Paper.Versions

        // Version du jeu d'une version de NeoForge : « 21.1.268 » est pour la 1.21.1, « 26.3.0.119 » pour la 26.3.
        public static string MinecraftDeNeo(string v)
        {
            var c = v.Split('.');
            if (c.Length == 3) return "1." + c[0] + (c[1] == "0" ? "" : "." + c[1]);
            return c.Length == 4 ? c[0] + "." + c[1] + (c[2] == "0" ? "" : "." + c[2]) : null;
        }

        static List<string> VersionsNeo()
        {
            return Json.Textes(Web.LireJson(Neo + "api/maven/versions/releases/net/neoforged/neoforge"), "versions").Where(v => Regex.IsMatch(v, @"^\d+(\.\d+){2,3}$")).ToList();
        }

        // Versions de Minecraft que ce logiciel sait faire tourner, la plus récente d'abord.
        public static List<string> Versions(string logiciel)
        {
            List<string> l;
            if (logiciel == "paper") return Paper.Versions();
            if (logiciel == "fabric")
                l = Val.Liste(Json.Serialiseur.DeserializeObject(Web.Texte(Fabric + "game"))).OfType<Dictionary<string, object>>()
                    .Where(v => Json.Vrai(v, "stable")).Select(v => Json.Texte(v, "version")).ToList();
            else l = VersionsNeo().Select(MinecraftDeNeo).ToList();
            l = l.Where(v => v != null && Paper.VersionFinale.IsMatch(v) && Paper.Comparer(v, DebutMin) >= 0).Distinct().ToList();
            l.Sort((a, b) => Paper.Comparer(b, a));
            return l;
        }

        // Dernière version stable du chargeur pour cette version du jeu (null pour Paper).
        public static string Chargeur(string logiciel, string minecraft)
        {
            string c = null;
            if (logiciel == "paper") return null;
            if (logiciel == "fabric")
            {
                var liste = Val.Liste(Json.Serialiseur.DeserializeObject(Web.Texte(Fabric + "loader/" + minecraft))).OfType<Dictionary<string, object>>().Select(v => Json.Dico(v, "loader")).ToList();
                c = Json.Texte(liste.FirstOrDefault(v => Json.Vrai(v, "stable")) ?? liste.FirstOrDefault(), "version");
            }
            else c = VersionsNeo().Where(v => MinecraftDeNeo(v) == minecraft).OrderBy(v => int.Parse(v.Substring(v.LastIndexOf('.') + 1))).LastOrDefault();
            if (c == null) throw new Exception(Noms[logiciel] + " n'existe pas pour Minecraft " + minecraft);
            return c;
        }

        // Le jar du serveur, téléchargé dans « dossier ». Renvoie les fichiers du serveur qui changent
        // (null : à retirer), pour PublierRemplacements.
        public static Dictionary<string, string> Telecharger(ListeMods l, string dossier, Action<long, long> progression, CancellationToken annulation)
        {
            var f = new Dictionary<string, string>();
            string jar = Path.Combine(dossier, "server.jar"), neo = Path.Combine(dossier, InstalleurNeo);
            Directory.CreateDirectory(dossier);
            if (l.Logiciel == "paper")
            {
                var b = Paper.Build(l.Minecraft);
                Web.Fichier(b[0], jar, b[1], progression, annulation);
            }
            else if (l.Logiciel == "fabric")
            {
                var i = Val.Liste(Json.Serialiseur.DeserializeObject(Web.Texte(Fabric + "installer"))).OfType<Dictionary<string, object>>().First(v => Json.Vrai(v, "stable"));
                // Fabric ne publie pas d'empreinte pour ce petit lanceur, fait à la demande. Il vérifie
                // lui-même ce qu'il télécharge.
                Web.Copier(Fabric + "loader/" + l.Minecraft + "/" + l.Chargeur + "/" + Json.Texte(i, "version") + "/server/jar", jar, progression, annulation);
            }
            else
            {
                string url = Neo + "releases/net/neoforged/neoforge/" + l.Chargeur + "/neoforge-" + l.Chargeur + "-installer.jar";
                Web.Fichier(url, neo, Web.Texte(url + ".sha256").Trim(), progression, annulation);
            }
            bool estNeo = l.Logiciel == "neoforge";
            f["server.jar"] = estNeo ? null : jar;
            f[InstalleurNeo] = estNeo ? neo : null;
            l.LogicielPose = l.Cle;
            return f;
        }

        static string ArgumentsNeo(ListeMods l)
        {
            return "libraries/net/neoforged/neoforge/" + l.Chargeur + "/" + (Path.DirectorySeparatorChar == '\\' ? "win" : "unix") + "_args.txt";
        }

        // Marque posée à la fin de l'installation de NeoForge : coupée en route, elle est refaite.
        static string MarqueNeo(string dossier, ListeMods l) { return Path.Combine(dossier, "libraries", "cloudex-neoforge-" + l.Chargeur + ".txt"); }

        public static bool AInstaller(string dossier, ListeMods l)
        {
            return l.Logiciel == "neoforge" && !(File.Exists(MarqueNeo(dossier, l)) && File.Exists(Path.Combine(dossier, ArgumentsNeo(l).Replace('/', Path.DirectorySeparatorChar))));
        }

        // Une fois par PC et par version (10 à 60 s) : NeoForge télécharge le jeu et le prépare.
        public static void Installer(string dossier, ListeMods l, CancellationToken annulation)
        {
            LancerInstalleur(dossier, "--installServer .", annulation);
            // Scripts de lancement de l'installateur : l'appli lance le serveur elle-même.
            foreach (var f in new[] { "run.bat", "run.sh", "user_jvm_args.txt" })
                try { File.Delete(Path.Combine(dossier, f)); } catch { }
            File.WriteAllText(MarqueNeo(dossier, l), "ok");
        }

        public static void LancerInstalleur(string dossier, string options, CancellationToken annulation)
        {
            var infos = new ProcessStartInfo(Chemins.Java, "-jar " + InstalleurNeo + " " + options)
            {
                WorkingDirectory = dossier, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            var fin = new Queue<string>();
            DataReceivedEventHandler lire = (o, a) => { if (!string.IsNullOrWhiteSpace(a.Data)) lock (fin) { fin.Enqueue(a.Data.Trim()); if (fin.Count > 3) fin.Dequeue(); } };
            using (var p = new Process { StartInfo = infos })
            {
                p.OutputDataReceived += lire;
                p.ErrorDataReceived += lire;
                p.Start();
                GroupeProcessus.Rattacher(p);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                var limite = DateTime.Now.AddMinutes(15);
                while (!p.WaitForExit(300))
                    if (annulation.IsCancellationRequested || DateTime.Now > limite)
                    {
                        try { p.Kill(); } catch { }
                        annulation.ThrowIfCancellationRequested();
                        throw new Exception("l'installation de NeoForge est trop longue");
                    }
                p.WaitForExit();
                if (p.ExitCode != 0) lock (fin) throw new Exception("NeoForge ne s'est pas installé (" + string.Join(" | ", fin) + ")");
            }
        }

        // Après les réglages de mémoire, à la place de « -jar server.jar ».
        public static string Arguments(ListeMods l) { return l.Logiciel == "neoforge" ? "@" + ArgumentsNeo(l) : "-jar server.jar"; }

        // La garde à l'entrée (garde/Garde.java) écoute le port du serveur, qui passe au suivant sur 127.0.0.1.
        public static bool PoserGarde(string dossier)
        {
            byte[] jar = Ressources.Lire("Garde.jar");
            if (jar == null) return false;
            string chemin = Path.Combine(dossier, Garde.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(jar)) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllBytes(chemin, jar);
            return true;
        }

        public static string ArgumentsGarde(int port) { return "-javaagent:" + Garde + "=0.0.0.0:" + port + ":" + (port + 1) + " "; }

        public static string ArgumentsGardeSeule(int port) { return "-Xmx64M -cp " + Garde + " Garde 0.0.0.0:" + port + ":" + (port + 1); }

        // ---------- un monde de Paper pour Fabric et NeoForge ----------

        // Paper garde ces fichiers par dimension et ne relit pas ceux du monde s'il a déjà les siens : ce qui a
        // changé sous Fabric (règles du jeu, heure…) lui est rendu. Jamais passé par Paper : il convertit seul.
        static void RendreAPaper(string dossier, List<string> faits)
        {
            string commun = Path.Combine(dossier, "world", "data", "minecraft");
            foreach (var dimension in new[] { "overworld", "the_nether", "the_end" })
                foreach (var nom in new[] { "game_rules.dat", "world_clocks.dat", "weather.dat", "scheduled_events.dat" })
                {
                    if (dimension != "overworld" && (nom == "weather.dat" || nom == "scheduled_events.dat")) continue;
                    string f = Path.Combine(commun, nom), g = Path.Combine(dossier, "world", "dimensions", "minecraft", dimension, "data", "minecraft", nom);
                    if (!File.Exists(f) || !File.Exists(g)) continue;
                    File.Copy(f, g, true);
                    faits.Add(dimension + "/" + nom);
                }
        }

        static readonly string[][] Voisins = { new[] { "world_nether", "DIM-1" }, new[] { "world_the_end", "DIM1" } };

        // Paper range le monde autrement que le jeu. Avant chaque lancement, car un retour à une sauvegarde
        // peut ramener un monde de Paper. L'autre sens, Paper le fait seul.
        // Depuis la 26.1 : réglages du monde recopiés là où le jeu les cherche, sinon il refuse de démarrer
        // (« Overworld settings missing »). Avant : Nether et End remis dans le monde, sinon le jeu en crée
        // de neufs ; et ressortis pour un Paper de ces versions, qui ne le fait pas si les dossiers d'à côté
        // existent encore.
        public static List<string> PreparerMonde(string dossier, ListeMods l)
        {
            var faits = new List<string>();
            bool avant = l.MondeCommun;
            l.MondeCommun = l.Modde;
            if (!l.Modde)
            {
                if (avant) RendreAPaper(dossier, faits);
                if (l.Minecraft == null || Paper.Comparer(l.Minecraft, "26.1") >= 0) return faits;
                foreach (var d in Voisins)
                {
                    string f = Path.Combine(dossier, "world", d[1]), g = Path.Combine(dossier, d[0], d[1]);
                    if (!Directory.Exists(Path.Combine(f, "region")) || Directory.Exists(Path.Combine(g, "region"))) continue;
                    if (Directory.Exists(g)) Directory.Delete(g, true);
                    Directory.CreateDirectory(Path.GetDirectoryName(g));
                    Directory.Move(f, g);
                    faits.Add(d[0]);
                }
                return faits;
            }
            string monde = Path.Combine(dossier, "world");
            string de = Path.Combine(monde, "dimensions", "minecraft", "overworld", "data", "minecraft"), vers = Path.Combine(monde, "data", "minecraft");
            // Déjà passé par Fabric avant ce Paper : les règles, l'heure et la météo de Paper sont les plus récentes.
            foreach (var nom in new[] { "world_gen_settings.dat", "game_rules.dat", "world_clocks.dat", "weather.dat", "scheduled_events.dat" })
            {
                string f = Path.Combine(de, nom), g = Path.Combine(vers, nom);
                if (!File.Exists(f) || (avant && File.Exists(g))) continue;
                Directory.CreateDirectory(vers);
                File.Copy(f, g, true);
                faits.Add(nom);
            }
            foreach (var d in Voisins)
            {
                string f = Path.Combine(dossier, d[0], d[1]), g = Path.Combine(monde, d[1]);
                if (!Directory.Exists(f) || Directory.Exists(Path.Combine(g, "region"))) continue;
                if (Directory.Exists(g)) Directory.Delete(g, true);   // dossier sans terrain
                Directory.Move(f, g);
                faits.Add(d[0]);
            }
            return faits;
        }
    }
}
