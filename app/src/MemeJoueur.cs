// Un joueur qui change de pseudo devient un autre joueur pour Minecraft : son personnage reste à l'ancien.
// Ordre du site : memeJoueur { de: uuid, vers: uuid }, serveur éteint. Le nouveau pseudo reprend le personnage de
// l'ancien ; celui qu'il avait est remplacé. Les originaux partent d'abord dans un zip (sauvegardes/<id>/transferts/).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    // Le calcul seul : lit des fichiers du monde, rend ceux à écrire. Ne publie rien.
    class TransfertJoueur
    {
        public string Ancien, Nouveau;                       // pseudos
        public readonly List<string> Repris = new List<string>();
        public readonly Dictionary<string, byte[]> Ecrits = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);   // null : à retirer
        public readonly Dictionary<string, byte[]> Avant = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);    // contenus d'origine

        static readonly Encoding Octets = Encoding.GetEncoding("ISO-8859-1");
        const string Uuid = "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}";
        const string FichesPvp = "plugins/PVP/joueurs/", CombatsPvp = "plugins/PVP/combats/";

        // Les deux rangements de Minecraft : world/playerdata… et, depuis la 26, world/players/data…
        static readonly Regex DuJoueur = new Regex("^(?<debut>[^/]+/(?:players/)?(?<sorte>playerdata|data|stats|advancements)/)(?<uuid>" + Uuid + ")(?<fin>\\.dat|\\.dat_old|\\.json)$", RegexOptions.IgnoreCase);

        Func<string, byte[]> lire;
        string de, vers;

        public static TransfertJoueur Calculer(IEnumerable<string> fichiers, Func<string, byte[]> lire, string de, string vers)
        {
            de = (de ?? "").Trim().ToLowerInvariant();
            vers = (vers ?? "").Trim().ToLowerInvariant();
            if (!Regex.IsMatch(de, "^" + Uuid + "$") || !Regex.IsMatch(vers, "^" + Uuid + "$"))
                throw new OrdreRefuse("Choisis l'ancien et le nouveau pseudo dans la liste des joueurs.", "arguments");
            if (de == vers) throw new OrdreRefuse("L'ancien et le nouveau pseudo sont le même joueur. Choisis-en deux différents.", "meme");
            var t = new TransfertJoueur { lire = lire, de = de, vers = vers };
            t.Tout(fichiers.ToList());
            return t;
        }

        void Tout(List<string> fichiers)
        {
            var connus = Liste("usercache.json");
            Ancien = NomDe(connus, de);
            Nouveau = NomDe(connus, vers);
            if (Ancien == null) throw new OrdreRefuse("L'ancien pseudo n'est pas connu de ce serveur. Recharge la liste des joueurs et choisis-le à nouveau.", "inconnu");
            if (Nouveau == null) throw new OrdreRefuse("Le nouveau pseudo n'est jamais venu sur ce serveur. Entre une fois en jeu avec, éteins le serveur, puis recommence.", "inconnu");
            foreach (var b in Liste("banned-players.json"))
                foreach (var j in new[] { new[] { de, Ancien }, new[] { vers, Nouveau } })
                    if (!BanFini(b) && (Est(b, j[0]) || string.Equals(Json.Texte(b, "name"), j[1], StringComparison.OrdinalIgnoreCase)))
                        throw new OrdreRefuse(j[1] + " est banni de ce serveur. Débannis-le, puis recommence.", "banni");

            var joueur = fichiers.Select(f => DuJoueur.Match(f)).Where(m => m.Success && Sorte(m) != null).OrderBy(m => Array.IndexOf(Sortes, Sorte(m))).ToList();
            string fiche = fichiers.FirstOrDefault(f => string.Equals(f, FichesPvp + de + ".json", StringComparison.OrdinalIgnoreCase));
            if (fiche == null && !joueur.Any(m => Meme(m.Groups["uuid"].Value, de)))
                throw new OrdreRefuse(Ancien + " n'a pas de personnage dans ce monde. Rien n'a changé.", "vide");

            // Le personnage en entier : ce que le nouveau avait et que l'ancien n'a pas s'en va aussi.
            foreach (var m in joueur.Where(m => Meme(m.Groups["uuid"].Value, vers))) Poser(m.Value, null);
            foreach (var m in joueur.Where(m => Meme(m.Groups["uuid"].Value, de)))
            {
                string sorte = Sorte(m);
                byte[] contenu = Lire(m.Value);
                Poser(m.Groups["debut"].Value + vers + m.Groups["fin"].Value.ToLowerInvariant(), sorte == "personnage" ? Personnage(m.Value, contenu) : contenu);
                Poser(m.Value, null);
                Noter(sorte);
            }
            if (Droits("ops.json")) Noter("opérateur");
            if (Droits("whitelist.json")) Noter("liste blanche");
            if (fiche != null)
            {
                var f = Objet(fiche);
                f["nom"] = Nouveau;
                Poser(FichesPvp + vers + ".json", Texte(f));
                Poser(fiche, null);
                Noter("fiche PvP");
            }
            // Même longueur : aucune ligne ne bouge, même abîmée. Les scores se recalculent d'après ce journal.
            foreach (var f in fichiers.Where(f => f.StartsWith(CombatsPvp, StringComparison.OrdinalIgnoreCase) && f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)))
            {
                string avant = Octets.GetString(Lire(f)), apres = avant.Replace(de, vers);
                if (apres == avant) continue;
                Poser(f, Octets.GetBytes(apres));
                Noter("combats PvP");
            }
        }

        static readonly string[] Sortes = { "personnage", "stats", "progrès" };

        // « data » ne contient des joueurs que sous players/.
        static string Sorte(Match m)
        {
            string s = m.Groups["sorte"].Value.ToLowerInvariant();
            bool json = m.Groups["fin"].Value.ToLowerInvariant() == ".json";
            if (s == "stats") return json ? "stats" : null;
            if (s == "advancements") return json ? "progrès" : null;
            bool range = m.Groups["debut"].Value.IndexOf("/players/", StringComparison.OrdinalIgnoreCase) >= 0;
            return !json && range == (s == "data") ? "personnage" : null;
        }

        static bool Meme(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Est(Dictionary<string, object> d, string uuid) { return Meme(Json.Texte(d, "uuid"), uuid); }
        void Noter(string quoi) { if (!Repris.Contains(quoi)) Repris.Add(quoi); }

        static string NomDe(List<Dictionary<string, object>> connus, string uuid)
        {
            return connus.Where(c => Est(c, uuid)).Select(c => Json.Texte(c, "name")).FirstOrDefault(n => !string.IsNullOrEmpty(n));
        }

        // Une date qu'on ne sait pas lire compte comme un bannissement en cours.
        static bool BanFini(Dictionary<string, object> b)
        {
            DateTimeOffset fin;
            string t = Regex.Replace(Json.Texte(b, "expires") ?? "", "([+-]\\d\\d)(\\d\\d)$", "$1:$2");
            return DateTimeOffset.TryParseExact(t, "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out fin) && fin < DateTimeOffset.UtcNow;
        }

        byte[] Lire(string nom)
        {
            byte[] c;
            if (Avant.TryGetValue(nom, out c)) return c;
            c = lire(nom);
            if (c == null) throw new Exception(nom + " n'a pas pu être lu");
            return Avant[nom] = c;
        }

        void Poser(string nom, byte[] contenu)
        {
            byte[] c;
            if (!Avant.ContainsKey(nom) && (c = lire(nom)) != null) Avant[nom] = c;
            Ecrits[nom] = contenu;
        }

        static object Deserialiser(string nom, byte[] contenu)
        {
            try { return Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF')); }
            catch (Exception) { throw new Exception(nom + " est illisible"); }
        }

        static byte[] Texte(object o) { return new UTF8Encoding(false).GetBytes(Json.Serialiseur.Serialize(o)); }

        Dictionary<string, object> Objet(string nom)
        {
            var d = Deserialiser(nom, Lire(nom)) as Dictionary<string, object>;
            if (d == null) throw new Exception(nom + " est illisible");
            return d;
        }

        // Une liste de Minecraft ; absente ou vide : personne.
        List<Dictionary<string, object>> Liste(string nom)
        {
            byte[] c = lire(nom);
            if (c == null || c.All(o => o == 0 || o == ' ' || o == '\r' || o == '\n')) return new List<Dictionary<string, object>>();
            var l = Deserialiser(nom, c) as object[];
            if (l == null) throw new Exception(nom + " est illisible");
            return l.OfType<Dictionary<string, object>>().ToList();
        }

        // ops.json, whitelist.json : l'ancien laisse sa place au nouveau, qui garde le plus haut des deux niveaux.
        bool Droits(string nom)
        {
            var l = Liste(nom);
            var a = l.FirstOrDefault(d => Est(d, de));
            if (a == null) return false;
            long niveau = l.Where(d => Est(d, de) || Est(d, vers)).Max(d => Json.Nombre(d, "level"));
            a["uuid"] = vers;
            a["name"] = Nouveau;
            if (a.ContainsKey("level")) a["level"] = niveau;
            Poser(nom, Texte(l.Where(d => d == a || !Est(d, vers) && !Est(d, de)).ToArray()));
            return true;
        }

        // L'identité écrite dans le fichier du personnage : son uuid, celui du maître de sa monture ou de ses perroquets,
        // et le dernier pseudo connu. Le reste est recopié octet pour octet.
        byte[] Personnage(string nom, byte[] contenu)
        {
            string t;
            try
            {
                using (var gz = new GZipStream(new MemoryStream(contenu), CompressionMode.Decompress))
                using (var m = new MemoryStream()) { gz.CopyTo(m); t = Octets.GetString(m.ToArray()); }
            }
            catch (Exception) { throw new Exception("le personnage de " + Ancien + " (" + nom + ") est illisible"); }
            if (t.Length == 0 || t[0] != '\n') throw new Exception("le personnage de " + Ancien + " (" + nom + ") est illisible");
            string a = Brut(de), b = Brut(vers);
            t = t.Replace(a, b).Replace(de, vers)
                .Replace("Most" + a.Substring(0, 8), "Most" + b.Substring(0, 8)).Replace("Least" + a.Substring(8), "Least" + b.Substring(8));
            t = t.Replace(Etiquette("lastKnownName", Ancien), Etiquette("lastKnownName", Nouveau));
            using (var m = new MemoryStream())
            {
                using (var gz = new GZipStream(m, CompressionLevel.Optimal, true)) { byte[] o = Octets.GetBytes(t); gz.Write(o, 0, o.Length); }
                return m.ToArray();
            }
        }

        // Les 16 octets de l'uuid, dans l'ordre où Minecraft les écrit.
        static string Brut(string uuid)
        {
            string h = uuid.Replace("-", "");
            return new string(Enumerable.Range(0, 16).Select(i => (char)Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray());
        }

        // Un texte NBT nommé : type 8, nom et valeur précédés de leur longueur.
        static string Etiquette(string nom, string valeur)
        {
            string v = Octets.GetString(Encoding.UTF8.GetBytes(valeur));
            return "\x08\0" + (char)nom.Length + nom + (char)(v.Length >> 8) + (char)(v.Length & 255) + v;
        }

        // Les originaux de tout ce qui change, avec de quoi savoir ce que c'est. Rend le chemin du zip.
        public string Sauvegarder(string dossier, long generation)
        {
            Directory.CreateDirectory(dossier);
            string nom = Regex.Replace(Ancien + "-vers-" + Nouveau, "[^A-Za-z0-9_.-]", "_") + "-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".zip";
            string chemin = Path.Combine(dossier, nom);
            using (var zip = ZipFile.Open(chemin, ZipArchiveMode.Create))
            {
                Action<string, byte[]> ranger = (n, c) => { using (var f = zip.CreateEntry(n).Open()) f.Write(c, 0, c.Length); };
                var neufs = Ecrits.Keys.Where(k => !Avant.ContainsKey(k)).ToList();
                ranger("a-lire.txt", Encoding.UTF8.GetBytes("Transfert du personnage de " + Ancien + " (" + de + ") à " + Nouveau + " (" + vers + ").\r\n"
                    + "Ce zip a les fichiers d'avant le transfert (génération " + generation + " du monde).\r\n"
                    + (neufs.Count > 0 ? "Fichiers ajoutés par le transfert, à retirer pour revenir en arrière :\r\n" + string.Join("\r\n", neufs) + "\r\n" : "")));
                foreach (var e in Ecrits.Keys.Where(Avant.ContainsKey)) ranger(e, Avant[e]);
            }
            return chemin;
        }
    }

    partial class FenetrePrincipale
    {
        async Task<Dictionary<string, object>> OrdreMemeJoueur(Dictionary<string, object> a)
        {
            ExigerAdmin();
            string de = Json.Texte(a, "de"), vers = Json.Texte(a, "vers"), mode = Mode();
            if (apercu || actuel == null || EstPalworld) throw new OrdreRefuse("Seul un serveur Minecraft sait transférer un personnage.", "jeu");
            if (mode == "autre") throw new OrdreRefuse((Json.Texte(Hebergeur(), "pseudo") ?? "Quelqu'un") + " héberge le serveur. Le transfert se fait quand il est éteint.", "heberge");
            if (mode == "moi") throw new OrdreRefuse("Le serveur tourne sur ce PC. Éteins-le, puis recommence.", "heberge");
            ExigerMondeLibre();
            ExigerPseudo();
            var s = actuel;
            Dictionary<string, object> r;
            reglagesEnCours = true;        // même place que les réglages : personne d'autre n'héberge pendant ce temps
            try { r = await TransfererCloud(de, vers); }
            finally { reglagesEnCours = false; EnvoyerEtat(); FinMajPlugins(); }
            r["acces"] = await RenommerAcces(s, Json.Texte(r, "ancien"), Json.Texte(r, "nouveau"));
            return r;
        }

        async Task<Dictionary<string, object>> TransfererCloud(string de, string vers)
        {
            string sauvegardes = Path.Combine(Ici.Sauvegardes, "transferts"), zip = null;
            long generation = 0;
            TransfertJoueur t = null;
            var publie = await RemplacerAuCloud("reglages", "Transfert d'un personnage…", (base_, lire) =>
            {
                generation = base_.Generation;
                t = TransfertJoueur.Calculer(base_.Fichiers.Keys, lire, de, vers);
                zip = t.Sauvegarder(sauvegardes, generation);
                return t.Ecrits;
            }, () => (t == null ? "Le personnage" : "Le personnage de " + t.Ancien) + " n'a pas été transféré", "Vérifie les fiches des deux joueurs avant de recommencer.");
            Journal("[Appli] " + t.Nouveau + " a repris le personnage de " + t.Ancien + " (génération " + publie.Generation + ") : " + string.Join(", ", t.Repris) + ". Fichiers d'avant : " + zip);
            return new Dictionary<string, object>
            {
                { "ancien", t.Ancien }, { "nouveau", t.Nouveau }, { "repris", t.Repris.ToArray() },
                { "sauvegarde", new Dictionary<string, object> { { "fichier", Path.GetFileName(zip) }, { "generation", generation } } }
            };
        }

        // Le monde du cloud peut être changé sans le lancer : personne n'héberge et ce PC n'a rien d'autre en cours.
        void ExigerMondeLibre()
        {
            if (synchro.EnvoiEnAttente) throw new OrdreRefuse("Ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois, éteins-le, puis recommence.", "occupe");
            if (modsEnCours || reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                throw RefusOccupe();
        }

        // Change des fichiers du monde dans le cloud, serveur éteint. calculer rend les fichiers à écrire (null : à retirer) ; aucun :
        // rien n'est publié, et null est rendu. rate et verifier : ce que dit l'erreur. L'appelant tient reglagesEnCours.
        async Task<Manifeste> RemplacerAuCloud(string pour, string titre, Func<Manifeste, Func<string, byte[]>, Dictionary<string, byte[]>> calculer, Func<string> rate, string verifier)
        {
            long generation = await Reserver(pour);
            if (generation < 0) throw new OrdreRefuse((detail ?? "Le serveur n'a pas pu être réservé.") + " Rien n'a changé.", "occupe");
            prochainSignal = DateTime.Now;     // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            var connu = pluginsManifeste;
            string j = jeton, pseudo = PseudoIci, dossier = Ici.Envoi + "-joueur", cache = dossier + "-lus";
            Exception raison = null;
            Manifeste publie = null;
            bool parti = false, rien = false;
            ChangerEtat(Etat.Synchro, titre);
            try
            {
                Manifeste base_ = null;
                var nouveaux = await Task.Run(() =>
                {
                    if (generation == 0) throw new OrdreRefuse("Ce serveur n'a pas encore de monde. Héberge-le une fois d'abord.", "vide");
                    base_ = ManifesteDe(generation, sync, connu);
                    foreach (var d in new[] { dossier, cache })
                    {
                        if (Directory.Exists(d)) Directory.Delete(d, true);
                        Directory.CreateDirectory(d);
                    }
                    var n = new Dictionary<string, string>();
                    foreach (var e in calculer(base_, FichesJoueurs.LecteurCloud(base_, sync.Arbre, cache, new HashSet<string>())))
                    {
                        n[e.Key] = e.Value == null ? null : Path.Combine(dossier, n.Count.ToString());
                        if (e.Value != null) File.WriteAllBytes(n[e.Key], e.Value);
                    }
                    return n;
                });
                rien = nouveaux.Count == 0;
                if (!rien && !perdu && jeton != null)
                {
                    ChangerEtat(Etat.Envoi, titre);
                    await verrouEnvoi.WaitAsync();
                    parti = true;
                    try { publie = await Task.Run(() => sync.PublierRemplacements(base_, nouveaux, j, pseudo)); }
                    finally { verrouEnvoi.Release(); }
                }
            }
            catch (VerrouPerduException) { VerrouPerdu(); }
            catch (Exception ex) { raison = ex; }
            finally
            {
                Progression(null, 0, 0);
                foreach (var d in new[] { dossier, cache })
                    try { if (Directory.Exists(d)) Directory.Delete(d, true); }
                    catch { }
            }
            if (publie == null && VerrouLache())
            {
                if (rien) return null;
                throw new OrdreRefuse("Quelqu'un a repris le serveur entre-temps. " + rate() + ".", "repris");
            }
            await Liberer(false);
            ChangerEtat(Etat.Arrete, DetailRepos);
            if (publie == null && !rien)
            {
                string dit = raison is OrdreRefuse ? raison.Message : rate() + " : " + (raison == null ? "le serveur a été repris entre-temps" : raison.Message.TrimEnd('.')) + "."
                    + (parti ? " " + verifier : " Rien n'a changé.");
                Journal("[Appli] " + dit);
                throw raison is OrdreRefuse ? (OrdreRefuse)raison : new OrdreRefuse(dit, parti ? "envoi" : "rate");
            }
            if (publie != null) pluginsManifeste = publie;
            return publie;
        }

        // La liste des joueurs suit. Faux : elle garde l'ancien pseudo, le personnage est transféré quand même.
        async Task<bool> RenommerAcces(InfosServeur s, string ancien, string nouveau)
        {
            string rate;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/acces/decider", new Dictionary<string, object>
                    { { "pseudo", nouveau }, { "ancien", ancien }, { "decision", "renommer" }, { "par", moi.Pseudo } }, null, null, 15000, s.Code));
                if (r.Code == 200)
                {
                    if (s == actuel && jeton == null) MajDistant(r.Donnees);
                    EnvoyerEtat();
                    return true;
                }
                rate = Json.Texte(r.Donnees, "erreur") ?? r.Code.ToString();
            }
            catch (Exception ex) { rate = ex.Message; }
            Journal("[Appli] Liste des joueurs pas mise à jour : " + ancien + " y reste, " + nouveau + " est à accepter à la main (" + rate + ").");
            return false;
        }
    }
}
