// Ordres du site pour les joueurs d'un serveur (voir Canal.cs) : la liste, expulser, bannir, nommer opérateur. Il tourne ici :
// par sa console, vérifié dans ses fichiers avant de dire que c'est fait. Éteint : dans les listes du monde gardé au cloud.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    // Ce que Minecraft note de ses joueurs, dans le dossier du serveur. Même forme de la 1.8 à la 26.
    static class ListesMinecraft
    {
        // Un nom que la console prend pour un seul joueur : ni sélecteur (@a), ni espace, ni guillemet.
        public static readonly Regex NomPossible = new Regex(@"^[^\s@""'\\\x00-\x1f\x7f]{1,32}\z");
        // La console prend un UUID pour un joueur : bannir par UUID bannirait quelqu'un qui n'existe pas.
        static readonly Regex Uuid = new Regex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.IgnoreCase);

        // null : le serveur est en train d'écrire ce fichier.
        public static List<Dictionary<string, object>> Lire(byte[] contenu)
        {
            if (contenu == null || contenu.Length == 0) return new List<Dictionary<string, object>>();
            try
            {
                var l = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF')) as object[];
                return l == null ? null : l.OfType<Dictionary<string, object>>().Where(j => Json.Texte(j, "uuid") != null && !string.IsNullOrEmpty(Json.Texte(j, "name"))).ToList();
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        public static List<Dictionary<string, object>> Reunir(List<Dictionary<string, object>> connus, List<Dictionary<string, object>> operateurs, List<Dictionary<string, object>> bannis)
        {
            var tous = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            Func<Dictionary<string, object>, Dictionary<string, object>> un = j =>
            {
                string id = Json.Texte(j, "uuid").ToLowerInvariant();
                Dictionary<string, object> r;
                if (!tous.TryGetValue(id, out r)) tous[id] = r = new Dictionary<string, object> { { "id", id }, { "nom", Json.Texte(j, "name") } };
                return r;
            };
            foreach (var j in connus.Where(j => !Uuid.IsMatch(Json.Texte(j, "name"))).Take(500)) un(j);
            foreach (var j in operateurs) un(j)["op"] = true;
            foreach (var j in bannis)
            {
                var r = un(j);
                r["banni"] = true;
                DateTimeOffset quand;
                if (DateTimeOffset.TryParse(Json.Texte(j, "created"), CultureInfo.InvariantCulture, DateTimeStyles.None, out quand))
                    r["quand"] = (long)(quand.UtcDateTime - new DateTime(1970, 1, 1)).TotalMilliseconds;
                string motif = Json.Texte(j, "reason");
                if (motif != null && motif != "Banned by an operator.") r["motif"] = motif;
            }
            return tous.Values.ToList();
        }

        static readonly Regex NiveauOp = new Regex(@"^\s*op-permission-level\s*=\s*([1-4])\s*$", RegexOptions.Multiline);

        // Ce que la commande du jeu écrirait, serveur éteint : { fichier, contenu }. Vide : c'était déjà fait.
        public static Dictionary<string, byte[]> Changer(Func<string, byte[]> lire, string action, string nom, string id, string motif)
        {
            bool ban = action == "bannir" || action == "debannir", ajouter = action == "bannir" || action == "operateur";
            if (!ban && action != "operateur" && action != "retirer") throw new OrdreRefuse("Allume le serveur pour ça.");
            string fichier = ban ? "banned-players.json" : "ops.json";
            byte[] contenu = lire(fichier);
            var faits = new Dictionary<string, byte[]>();
            // Lire écarte les lignes qu'il ne comprend pas : ici elles restent.
            object[] avant = new object[0];
            if (contenu != null && Encoding.UTF8.GetString(contenu).Trim('\uFEFF', '\0', ' ', '\r', '\n', '\t') != "")
            {
                if (Lire(contenu) == null) throw new Exception(fichier + " est illisible");
                avant = (object[])Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF'));
            }
            bool connu = Uuid.IsMatch(id);
            Func<object, bool> lui = o =>
            {
                var j = o as Dictionary<string, object>;
                return j != null && (connu ? string.Equals(Json.Texte(j, "uuid"), id, StringComparison.OrdinalIgnoreCase) : string.Equals(Json.Texte(j, "name"), nom, StringComparison.OrdinalIgnoreCase));
            };
            if (avant.Any(lui) == ajouter) return faits;
            var apres = avant.Where(o => !lui(o)).ToList();
            if (ajouter)
            {
                if (!connu) throw new OrdreRefuse("Ce joueur n'est pas connu du serveur.");
                var j = new Dictionary<string, object> { { "uuid", id.ToLowerInvariant() }, { "name", nom } };
                if (ban)
                {
                    j["created"] = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture).Remove(23, 1);   // +0100, comme le jeu
                    j["source"] = "Server";
                    j["expires"] = "forever";
                    j["reason"] = motif == "" ? "Banned by an operator." : motif;
                }
                else
                {
                    var niveau = NiveauOp.Match(Encoding.UTF8.GetString(lire("server.properties") ?? new byte[0]));
                    j["level"] = niveau.Success ? int.Parse(niveau.Groups[1].Value) : 4;
                    j["bypassesPlayerLimit"] = false;
                }
                apres.Add(j);
            }
            faits[fichier] = new UTF8Encoding(false).GetBytes(Json.Serialiseur.Serialize(apres));
            return faits;
        }
    }

    partial class FenetrePrincipale
    {
        bool gesteJoueur;   // un à la fois : le résultat se lit dans les fichiers

        void OrdresJoueurs()
        {
            ordres["joueursLire"] = async a =>
            {
                if (Mode() == "libre") return Joueurs(await LireJoueursCloud());
                ExigerEnLigne();
                return Joueurs(await LireJoueurs());
            };
            ordres["joueurGerer"] = async a =>
            {
                bool eteint = Mode() == "libre" || reglagesEnCours;
                if (!eteint) ExigerEnLigne();
                for (int i = 0; gesteJoueur && i < 60; i++) await Task.Delay(200);
                if (gesteJoueur) throw new OrdreRefuse("Le serveur finit autre chose…", OrdreRefuse.Attend);
                gesteJoueur = true;
                try
                {
                    if (!eteint) ExigerEnLigne();
                    string action = Json.Texte(a, "action"), nom = Json.Texte(a, "joueur") ?? "", id = Json.Texte(a, "joueurId") ?? "";
                    string motif = Regex.Replace(Json.Texte(a, "motif") ?? "", @"[\x00-\x1f\x7f§]+", " ").Trim();
                    if (motif.Length > 100) motif = motif.Substring(0, 100);
                    object partage = null;
                    if (eteint) return await GererEteint(action, nom, id, motif);
                    if (EstPalworld) await GererPalworld(action, nom, id, motif);
                    else
                    {
                        await GererMinecraft(action, nom, id, motif);
                        if (action == "bannir" || action == "debannir") partage = await PrevenirGarde(nom, action);
                    }
                    var r = Joueurs(await LireJoueurs());
                    if (partage != null) r["partage"] = partage;
                    return r;
                }
                finally { gesteJoueur = false; }
            };
        }

        async Task<List<Dictionary<string, object>>> LireJoueursCloud()
        {
            long generation = Json.Nombre(distant, "generation");
            if (generation <= 0) return new List<Dictionary<string, object>>();
            var sync = synchro;
            var connu = pluginsManifeste;
            bool palworld = EstPalworld;
            string cache = Path.Combine(Chemins.Cache, "reglages", actuel.Id);
            return await Task.Run(() => JoueursDuMonde(FichesJoueurs.LecteurCloud(ManifesteDe(generation, sync, connu), sync.Arbre, cache, new HashSet<string>()), palworld));
        }

        static List<Dictionary<string, object>> JoueursDuMonde(Func<string, byte[]> lire, bool palworld)
        {
            if (palworld) return BannisPalworld.Lire(lire(BannisPalworld.Fichier)).Select(b => new Dictionary<string, object>(b) { { "banni", true } }).ToList();
            var l = new[] { "usercache.json", "ops.json", "banned-players.json" }.Select(f => ListesMinecraft.Lire(lire(f))).ToList();
            if (l.Contains(null)) throw new OrdreRefuse("La liste des joueurs de ce monde est illisible.");
            return ListesMinecraft.Reunir(l[0], l[1], l[2]);
        }

        // Personne n'héberge : le changement part dans une nouvelle version du monde, que le prochain hôte lancera.
        async Task<Dictionary<string, object>> GererEteint(string action, string nom, string id, string motif)
        {
            bool palworld = EstPalworld;
            if (action == "expulser") throw new OrdreRefuse(nom + " n'est plus en jeu.");
            if (palworld && action != "debannir") throw new OrdreRefuse("Sur Palworld, un joueur se bannit quand il est en jeu.");
            if (palworld ? IdJoueurPalworld(id) != id : !ListesMinecraft.NomPossible.IsMatch(nom)) throw new OrdreRefuse("Joueur inconnu.");
            ExigerMondeLibre();
            ExigerPseudo();
            List<Dictionary<string, object>> liste = null;
            Manifeste publie;
            string temp = Ici.Envoi + "-bannis";
            reglagesEnCours = true;        // même place que les réglages : personne d'autre n'héberge pendant ce temps
            try
            {
                publie = await RemplacerAuCloud("joueurs", "Changement des joueurs…", (base_, lire) =>
                {
                    var faits = palworld ? BannisPalworld.Debannir(lire(BannisPalworld.Fichier), id, temp) : ListesMinecraft.Changer(lire, action, nom, id, motif);
                    liste = JoueursDuMonde(f => faits.ContainsKey(f) ? faits[f] : lire(f), palworld);
                    return faits;
                }, () => "Le changement n'a pas été fait", "Recharge la page pour voir ce qui est passé.");
            }
            finally { reglagesEnCours = false; EnvoyerEtat(); FinMajPlugins(); }
            if (publie != null) Journal("[Appli] " + nom + " : " + action + ", serveur éteint (génération " + publie.Generation + ").");
            var r = Joueurs(liste);
            object partage = !palworld && (action == "bannir" || action == "debannir") ? await PrevenirGarde(nom, action) : null;
            if (partage != null) r["partage"] = partage;
            return r;
        }

        static Dictionary<string, object> Joueurs(List<Dictionary<string, object>> liste)
        {
            return new Dictionary<string, object> { { "liste", liste } };
        }

        void ExigerEnLigne()
        {
            if (etat != Etat.EnLigne || serveur == null || serveur.HasExited) throw new OrdreRefuse("Le serveur n'est pas en ligne sur ce PC.");
        }

        async Task<List<Dictionary<string, object>>> LireJoueurs()
        {
            string dossier = Ici.Dossier;
            if (EstPalworld)
            {
                var bannis = BannisPalworld.Lire(dossier);
                var l = joueursPalworld.Where(j => !string.IsNullOrEmpty(Json.Texte(j, "userId")) && !bannis.Any(b => Json.Texte(b, "id") == Json.Texte(j, "userId")))
                    .Select(j => new Dictionary<string, object> { { "id", Json.Texte(j, "userId") }, { "nom", Json.Texte(j, "name") }, { "enJeu", true } }).ToList();
                foreach (var b in bannis) l.Add(new Dictionary<string, object>(b) { { "banni", true } });
                return l;
            }
            return ListesMinecraft.Reunir(await ListeMinecraft(dossier, "usercache.json"), await ListeMinecraft(dossier, "ops.json"), await ListeMinecraft(dossier, "banned-players.json"));
        }

        static async Task<List<Dictionary<string, object>>> ListeMinecraft(string dossier, string fichier)
        {
            for (int i = 0; i < 15; i++)
            {
                List<Dictionary<string, object>> l = null;
                try { l = ListesMinecraft.Lire(LirePartage(Path.Combine(dossier, fichier))); }
                catch (IOException) { }
                if (l != null) return l;
                await Task.Delay(200);
            }
            throw new OrdreRefuse("La liste des joueurs n'a pas pu être lue. Réessaie dans un instant.");
        }

        async Task GererMinecraft(string action, string nom, string id, string motif)
        {
            if (!ListesMinecraft.NomPossible.IsMatch(nom)) throw new OrdreRefuse("Ce pseudo ne peut pas être géré d'ici. Passe par la console.");
            string dossier = Ici.Dossier, suite = motif == "" ? "" : " " + motif;
            if (action == "expulser")
            {
                if (!joueurs.Contains(nom)) throw new OrdreRefuse(nom + " n'est plus en jeu.");
                EnvoyerCommande("kick " + nom + suite);
                if (!await Attendre(() => Task.FromResult(!joueurs.Contains(nom)))) throw new OrdreRefuse("Le serveur n'a pas expulsé " + nom + ". La console dit pourquoi.");
                return;
            }
            string fichier = action == "bannir" || action == "debannir" ? "banned-players.json" : action == "operateur" || action == "retirer" ? "ops.json" : null;
            if (fichier == null) throw new OrdreRefuse("Mets Cloudex à jour sur ce PC.", "version");
            bool ajouter = action == "bannir" || action == "operateur";
            string faire = action == "bannir" ? "ban " : "op ", defaire = action == "bannir" || action == "debannir" ? "pardon " : "deop ";
            Func<Dictionary<string, object>, bool> lui = j => string.Equals(Json.Texte(j, "uuid"), id, StringComparison.OrdinalIgnoreCase);
            Func<Dictionary<string, object>, bool> sonNom = j => string.Equals(Json.Texte(j, "name"), nom, StringComparison.OrdinalIgnoreCase);
            var avant = await ListeMinecraft(dossier, fichier);
            if (avant.Any(lui) == ajouter) return;
            // Un autre UUID du même nom, apparu avec cette commande (comptes vérifiés ou non : le même joueur en a deux).
            Func<Dictionary<string, object>, bool> neuf = j => sonNom(j) && !lui(j) && !avant.Any(v => Json.Texte(v, "uuid") == Json.Texte(j, "uuid"));
            if (!ajouter)
            {
                if (await RetirerMinecraft(dossier, fichier, defaire + nom, lui, avant.Count(sonNom))) return;
                throw new OrdreRefuse("Le serveur n'a pas pris ce changement. La console dit pourquoi.");
            }
            EnvoyerCommande(faire + nom + (action == "bannir" ? suite : ""));
            // Un joueur que le serveur a oublié (un mois sans venir) : sans compte vérifié, la commande vise un autre UUID du même nom.
            bool autre = false;
            await Attendre(async () =>
            {
                var l = await ListeMinecraft(dossier, fichier);
                autre = !l.Any(lui) && l.Any(neuf);
                return autre || l.Any(lui);
            });
            if (autre)
            {
                await RetirerMinecraft(dossier, fichier, defaire + nom, neuf, avant.Count(sonNom) + 1);
                throw new OrdreRefuse("Le serveur ne reconnaît plus " + nom + ", après trop de temps sans venir.");
            }
            if ((await ListeMinecraft(dossier, fichier)).Any(lui)) return;
            throw new OrdreRefuse("Le serveur n'a pas pris ce changement. La console dit pourquoi.");
        }

        // La garde à l'entrée (Worker) tient sa propre liste : elle suit le bannissement. Rend les pseudos de ceux qui jouent sur
        // la même connexion que le banni (elle reste ouverte pour eux), ou null.
        async Task<object> PrevenirGarde(string nom, string decision)
        {
            var s = actuel;
            string pourquoi;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/acces/decider", new Dictionary<string, object>
                    { { "pseudo", nom }, { "decision", decision }, { "par", moi.Pseudo } }, null, null, 15000, s.Code));
                if (r.Code == 200)
                {
                    var acces = Json.Dico(r.Donnees, "acces");
                    if (acces != null && s == actuel && distant != null) { distant["acces"] = acces; EnvoyerEtat(); }
                    object partage;
                    return r.Donnees.TryGetValue("partage", out partage) ? partage : null;
                }
                pourquoi = "réponse " + r.Code;
            }
            catch (Exception ex) { pourquoi = ex.Message; }
            Journal("[Appli] " + nom + " : le serveur a pris le changement, pas encore la liste d'entrée du cloud (" + pourquoi + "). Elle suivra au prochain envoi du monde.");
            return null;
        }

        // Deux UUID du même nom : la 1.8 retire le premier venu, la commande se refait jusqu'au bon.
        async Task<bool> RetirerMinecraft(string dossier, string fichier, string commande, Func<Dictionary<string, object>, bool> vise, int fois)
        {
            for (int i = 0; i < Math.Max(1, Math.Min(fois, 5)); i++)
            {
                int combien = (await ListeMinecraft(dossier, fichier)).Count;
                EnvoyerCommande(commande);
                if (!await Attendre(async () => (await ListeMinecraft(dossier, fichier)).Count < combien)) return false;
                if (!(await ListeMinecraft(dossier, fichier)).Any(vise)) return true;
            }
            return false;
        }

        static async Task<bool> Attendre(Func<Task<bool>> fait)
        {
            for (int i = 0; i < 40; i++)
            {
                if (await fait()) return true;
                await Task.Delay(200);
            }
            return false;
        }

        async Task GererPalworld(string action, string nom, string id, string motif)
        {
            string verbe = action == "expulser" ? "kick" : action == "bannir" ? "ban" : action == "debannir" ? "unban" : null;
            if (verbe == null) throw new OrdreRefuse("Pas pour ce jeu.");
            if (IdJoueurPalworld(id) != id) throw new OrdreRefuse("Joueur inconnu.");
            if (verbe != "unban" && !joueursPalworld.Any(j => Json.Texte(j, "userId") == id)) throw new OrdreRefuse(nom + " n'est plus en jeu.");
            if (!await SanctionPalworld(verbe, id, nom, motif)) throw new OrdreRefuse("Le serveur a refusé. Réessaie dans un instant.");
        }

        // Expulser, bannir ou débannir, depuis le site ou la console. Un bannissement est noté dans le monde.
        async Task<bool> SanctionPalworld(string verbe, string id, string nom, string motif)
        {
            var api = apiPalworld;
            string dossier = Ici.Dossier;
            if (api == null) return false;
            var corps = new Dictionary<string, object> { { "userid", id } };
            if (verbe != "unban") corps["message"] = !string.IsNullOrEmpty(motif) ? motif : verbe == "ban" ? "Banni du serveur." : "Expulsé du serveur.";
            if (!await Task.Run(() => api.Envoyer(verbe, corps, 15000)))
            {
                Journal("[Appli] Le serveur a refusé : " + verbe + " " + nom + ".");
                return false;
            }
            Journal("[Palworld] " + verbe + " : " + nom + ".");
            if (verbe != "kick")
                try { BannisPalworld.Noter(dossier, id, verbe == "ban" ? nom : null, motif); }
                catch (Exception ex) { Journal("[Appli] Bannissement pas noté dans le monde : " + ex.Message + ". Un autre hôte ne l'aura pas."); }
            if (verbe != "unban")
            {
                joueursPalworld = joueursPalworld.Where(j => Json.Texte(j, "userId") != id).ToList();
                prochainPalworld = DateTime.Now.AddSeconds(2);
            }
            return true;
        }
    }

    // Le serveur dédié garde ses bannis sur le PC de l'hôte (SaveGames\banlist.txt, une ligne « identifiant,UID »), pour tous ses
    // mondes. Cette liste-ci voyage avec le monde et la remplace à chaque lancement.
    static class BannisPalworld
    {
        public const string Fichier = "cloudex-bannis.json";

        public static List<Dictionary<string, object>> Lire(string dossier)
        {
            string f = Path.Combine(dossier, Fichier);
            return File.Exists(f) ? Lire(File.ReadAllBytes(f)) : new List<Dictionary<string, object>>();
        }

        public static List<Dictionary<string, object>> Lire(byte[] contenu)
        {
            return contenu == null ? new List<Dictionary<string, object>>()
                : Json.Dicos(Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF')) as Dictionary<string, object>, "bannis").Where(b => !string.IsNullOrEmpty(Json.Texte(b, "id"))).ToList();
        }

        // Serveur éteint : { fichier, contenu } sans lui. Vide : il n'était pas banni.
        public static Dictionary<string, byte[]> Debannir(byte[] contenu, string id, string temp)
        {
            var faits = new Dictionary<string, byte[]>();
            if (!Lire(contenu).Any(b => Json.Texte(b, "id") == id)) return faits;
            Directory.CreateDirectory(temp);
            try
            {
                string f = Path.Combine(temp, Fichier);
                File.WriteAllBytes(f, contenu);
                Noter(temp, id, null, null);
                faits[Fichier] = File.ReadAllBytes(f);
            }
            finally { Directory.Delete(temp, true); }
            return faits;
        }

        // Les bannis de ce PC avant que Cloudex ne tienne une liste par monde, mis de côté une fois.
        static List<Dictionary<string, object>> DuPc()
        {
            string cote = Palworld.ListeBannis + ".avant-cloudex";
            if (!File.Exists(cote))
            {
                if (File.Exists(Palworld.ListeBannis)) File.Copy(Palworld.ListeBannis, cote);
                else File.WriteAllText(cote, "");
            }
            return File.ReadAllLines(cote).Select(l => l.Split(',')[0].Trim()).Where(id => id != "").Distinct()
                .Select(id => new Dictionary<string, object> { { "id", id }, { "nom", id } }).ToList();
        }

        // Débannis d'ici : la liste d'un PC (Poser) ne les remet pas.
        static List<string> Debannis(string dossier)
        {
            string f = Path.Combine(dossier, Fichier);
            return File.Exists(f) ? Json.Textes(Json.Lire(f), "debannis") : new List<string>();
        }

        // nom null : débanni.
        public static void Noter(string dossier, string id, string nom, string motif)
        {
            var debannis = Debannis(dossier).Where(x => x != id).ToList();
            if (nom == null) debannis.Add(id);
            var l = Lire(dossier).Where(b => Json.Texte(b, "id") != id).ToList();
            if (nom != null) l.Add(new Dictionary<string, object> { { "id", id }, { "nom", nom }, { "motif", motif }, { "quand", (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds } });
            Ecrire(dossier, l, debannis);
        }

        static void Ecrire(string dossier, List<Dictionary<string, object>> bannis, List<string> debannis)
        {
            Json.Ecrire(Path.Combine(dossier, Fichier), new Dictionary<string, object> { { "bannis", bannis }, { "debannis", debannis } });
        }

        // Avant de lancer le serveur. Chaque hôte ajoute au monde les bannis que son PC avait d'avant, une seule fois : verse le note
        // sur ce PC (hors du monde, qui voyage). dejaHeberge : ce monde a déjà tourné ici, sa liste fait foi. Rend combien sont nouveaux.
        public static int Poser(string dossier, string verse, bool dejaHeberge)
        {
            var bannis = Lire(dossier);
            var debannis = Debannis(dossier);
            dejaHeberge &= File.Exists(Palworld.ListeBannis + ".avant-cloudex");   // sans elle, ce PC n'a jamais donné ses bannis
            var duPc = DuPc();   // toujours : met la liste de ce PC de côté avant de la remplacer
            bool fait = File.Exists(Path.Combine(dossier, Fichier)) && (dejaHeberge || File.Exists(verse));
            var ajouts = duPc.Where(p => !fait && !debannis.Contains(Json.Texte(p, "id")) && !bannis.Any(b => Json.Texte(b, "id") == Json.Texte(p, "id"))).ToList();
            if (ajouts.Count > 0 || !File.Exists(Path.Combine(dossier, Fichier))) Ecrire(dossier, bannis.Concat(ajouts).ToList(), debannis);
            File.WriteAllLines(Palworld.ListeBannis, Lire(dossier).Select(b => Json.Texte(b, "id")).ToArray(), new UTF8Encoding(false));
            if (!File.Exists(verse)) { Directory.CreateDirectory(Path.GetDirectoryName(verse)); File.WriteAllText(verse, ""); }
            return ajouts.Count;
        }
    }
}
