// « Réparer » : des fichiers effacés à la main dans R2 (le stockage Cloudflare) sont remis, ou remplacés au mieux.
// - Reparation : le calcul, sans fenêtre (tests/essai-reparer.cs). D'abord les fichiers exacts retrouvés sur ce PC,
//   renvoyés sans verrou ; puis un manifeste qui se passe du reste. Rien n'est effacé dans R2.
// - FenetrePrincipale : réserver, publier, rendre la place ; et la liste des serveurs effacée (ReparerCloud).
// Le Worker dit ce qui manque (/monde/manques) ; un Worker d'avant répond 404 et tout reste comme avant.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Cloudex
{
    class ReparationAbsenteException : Exception
    {
        public ReparationAbsenteException() : base("le cloud n'est pas encore à jour. Réessaie plus tard") { }
    }

    class Reparation
    {
        // Ce que le cloud a encore. Base : la liste de fichiers d'où repartir, null s'il n'y en a plus nulle part.
        public class Examen
        {
            public long Generation;
            public bool Manifeste;        // la liste de la génération courante est lisible
            public Manifeste Base;
            public Dictionary<string, Manquant> Manquants = new Dictionary<string, Manquant>(StringComparer.OrdinalIgnoreCase);
            public Manifeste Complete;    // Palworld : la plus récente partie entière du cloud
            public bool EnOrdre { get { return Generation == 0 || (Manifeste && Manquants.Count == 0); } }
        }

        public class Manquant
        {
            public string H;
            public long T;
            public Fichier Ancienne;
            public long Date;             // celle d'Ancienne
        }

        // Le monde réparé, et ce qu'il y perd. Accord : l'empreinte de ces pertes, que la page renvoie pour les accepter.
        public class Plan
        {
            public Dictionary<string, Fichier> Fichiers;
            public readonly Dictionary<string, Func<byte[]>> AEnvoyer = new Dictionary<string, Func<byte[]>>();   // par empreinte
            public readonly List<Dictionary<string, object>> Reculs = new List<Dictionary<string, object>>(), Perdus = new List<Dictionary<string, object>>();
            public Dictionary<string, object> Monde;
            public string Impossible, Accord;
            public readonly List<string> Notes = new List<string>();
            public readonly List<string> Pertes = new List<string>();
            public bool SansPerte { get { return Pertes.Count == 0; } }
        }

        class Copie
        {
            public Fichier F;
            public long Date;
            public Func<byte[]> Lire;     // null : déjà dans le cloud
        }

        readonly SynchroServeur sync;
        readonly string sauvegardes;
        readonly bool palworld;
        // Fichiers retéléchargés chez leur auteur, pas à l'octet près : même version du jeu, rien n'est perdu.
        readonly Dictionary<string, Copie> refaits = new Dictionary<string, Copie>(StringComparer.OrdinalIgnoreCase);
        bool telecharge;
        string refus;                     // pourquoi un fichier indispensable n'a pas pu être retéléchargé
        List<PointSauvegarde> points;
        public bool Pvp;                  // serveur PvP (Pvp.cs) : son plugin et son server.jar viennent de l'appli
        public string Coupe;              // hôte coupé dont la fin de partie n'est pas arrivée : publier la laisse de côté
        public int Exacts;                // chemins retrouvés à l'identique et renvoyés
        public CancellationToken Annulation = CancellationToken.None;

        public Reparation(SynchroServeur sync, string sauvegardes, bool palworld)
        {
            this.sync = sync; this.sauvegardes = sauvegardes; this.palworld = palworld;
        }

        string Travail { get { return sync.Ici.Envoi + "-reparation"; } }

        // ---------------------------------------------------------------- ce qui manque

        public static Dictionary<string, object> Demander(Dictionary<string, Fichier> fichiers, string code = null)
        {
            var corps = new Dictionary<string, object>();
            if (fichiers != null) corps["fichiers"] = Manifeste.FichiersJson(fichiers);
            var r = Nuage.Appeler("POST", "/monde/manques", corps, null, null, 120000, code);
            if (r.Code == 404) throw new ReparationAbsenteException();
            if (!r.Ok) throw new Exception("le cloud n'a pas pu chercher ce qui manque (" + r.Code + ")");
            return r.Donnees;
        }

        // Combien de fichiers manquent, d'après la réponse sans « fichiers » : 1 au moins si la liste elle-même manque.
        public static int Compter(Dictionary<string, object> r)
        {
            if (Json.Nombre(r, "generation") == 0) return 0;
            var m = Json.Dico(r, "manquants");
            return Math.Max(m == null ? 0 : m.Count, Json.Vrai(r, "manifeste") ? 0 : 1);
        }

        public Examen Examiner()
        {
            var r = Demander(null);
            var e = new Examen { Generation = Json.Nombre(r, "generation"), Manifeste = Json.Vrai(r, "manifeste") };
            var base_ = Json.Dico(r, "base");
            if (base_ != null) e.Base = Manifeste.Depuis(base_);
            var local = sync.Local;
            if (e.Generation > 0 && !e.Manifeste && local != null && SynchroServeur.AUnMonde(local.Fichiers) && (e.Base == null || local.Generation >= e.Base.Generation))
            {
                e.Base = local;
                r = Demander(local.Fichiers);
            }
            foreach (var m in Json.Dico(r, "manquants") ?? new Dictionary<string, object>())
            {
                var d = m.Value as Dictionary<string, object>;
                var a = Json.Dico(d, "ancienne");
                e.Manquants[m.Key] = new Manquant
                {
                    H = Json.Texte(d, "h"), T = Json.Nombre(d, "t"), Date = Json.Nombre(a, "date"),
                    Ancienne = a == null ? null : new Fichier { H = Json.Texte(a, "h"), T = Json.Nombre(a, "t") }
                };
            }
            var c = Json.Dico(r, "complete");
            if (c != null) e.Complete = Manifeste.Depuis(c);
            return e;
        }

        // ---------------------------------------------------------------- fichiers exacts

        // Renvoie tout ce que ce PC a encore à l'identique, puis redemande au cloud ce qui manque.
        public Examen RendreExacts()
        {
            var e = Examiner();
            if (e.EnOrdre || e.Base == null) return e;
            try
            {
                Directory.CreateDirectory(Travail);
                int rendus = Rendre(e);
                if (rendus > 0)
                {
                    Exacts += rendus;
                    sync.Journal("[Appli] Réparation : " + rendus + (rendus > 1 ? " fichiers retrouvés à l'identique sur ce PC et renvoyés." : " fichier retrouvé à l'identique sur ce PC et renvoyé."));
                    e = Examiner();
                }
                return e;
            }
            finally { Nettoyer(); }
        }

        void Nettoyer()
        {
            try { Directory.Delete(Travail, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        int Rendre(Examen e)
        {
            var restent = new HashSet<string>(e.Manquants.Values.Select(m => m.H), StringComparer.OrdinalIgnoreCase);
            var tailles = new HashSet<long>(e.Manquants.Values.Select(m => m.T));
            long total = e.Manquants.Values.GroupBy(m => m.H).Sum(g => g.First().T), fait = 0;
            var rendus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Prend ce contenu s'il manque : chaque empreinte n'est renvoyée qu'une fois. Vérifié sur les octets lus.
            Action<string, Func<byte[]>> proposer = (h, lire) =>
            {
                Annulation.ThrowIfCancellationRequested();
                lock (restent) if (!restent.Remove(h)) return;
                byte[] contenu = null;
                try { contenu = lire(); }
                catch (IOException) { }
                catch (InvalidDataException) { }
                catch (UnauthorizedAccessException) { }
                if (contenu == null || Sha(contenu) != h) { lock (restent) restent.Add(h); return; }
                Envoyer(h, contenu);
                lock (rendus) rendus.Add(h);
                sync.Progression("Réparation du monde…", Interlocked.Add(ref fait, contenu.Length), total);
            };
            sync.Progression("Recherche des fichiers sur ce PC…", 0, total);

            // Le dossier du serveur : tout fichier de la bonne taille est relu, l'index peut se tromper.
            var candidats = sync.Arbre.Lister().Where(k =>
            {
                try { return tailles.Contains(Nuage.TaillePartagee(k, new FileInfo(sync.Arbre.Chemin(k)).Length)); }
                catch (IOException) { return false; }
            }).ToList();
            Nuage.EnParallele(candidats, Nuage.Preparations, k =>
            {
                string h;
                try { h = Nuage.HacherPartage(sync.Arbre.Chemin(k)); }
                catch (IOException) { return; }
                catch (UnauthorizedAccessException) { return; }
                proposer(h, () => LireDossier(k));
            });
            Nuage.EnParallele(restent.ToList(), Nuage.Preparations, h => proposer(h, () => SauvegardesLocales.LireExact(sauvegardes, h)));
            // Restes d'un envoi ou d'une réception coupés, et réserves : des fichiers nommés par leur empreinte.
            string envoi = sync.Ici.Envoi, cache = Chemins.Cache;
            foreach (var h in restent.ToList())
                foreach (var f in new[] { Path.Combine(envoi, h + ".gz"), Path.Combine(envoi, h + ".brut"), Path.Combine(envoi + "-reception", h), Path.Combine(envoi + "-publiee", h),
                    Path.Combine(cache, "reglages", sync.Ici.Id, h), Path.Combine(cache, "paper", h + ".jar"), Path.Combine(cache, "plugins", h + ".jar") }.Where(File.Exists))
                    proposer(h, () => f.EndsWith(".gz") ? Decompresser(f) : File.ReadAllBytes(f));
            if (!palworld && !telecharge) Retelecharger(e, proposer);
            return e.Manquants.Values.Count(m => rendus.Contains(m.H));
        }

        byte[] LireDossier(string relatif)
        {
            using (var flux = new FileStream(sync.Arbre.Chemin(relatif), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var memoire = new MemoryStream())
            {
                flux.CopyTo(memoire);
                return Nuage.Completer(relatif, memoire.ToArray());
            }
        }

        static byte[] Decompresser(string fichier)
        {
            using (var gz = new GZipStream(File.OpenRead(fichier), CompressionMode.Decompress))
            using (var memoire = new MemoryStream())
            {
                gz.CopyTo(memoire);
                return memoire.ToArray();
            }
        }

        static string Sha(byte[] contenu)
        {
            using (var sha = SHA256.Create()) return Nuage.Hex(sha.ComputeHash(contenu));
        }

        void Envoyer(string h, byte[] contenu)
        {
            Directory.CreateDirectory(Travail);
            string gz = Path.Combine(Travail, h + ".gz");
            using (var sortie = new FileStream(gz, FileMode.Create, FileAccess.Write))
            using (var compression = new GZipStream(sortie, CompressionLevel.Fastest))
                compression.Write(contenu, 0, contenu.Length);
            Nuage.EnvoyerObjet(h, gz, null, null);
            File.Delete(gz);
        }

        // ---------------------------------------------------------------- ce qui se retélécharge chez son auteur

        const string Jar = "server.jar";

        // Le logiciel du serveur et les mods choisis sur le site : au même octet près si possible (« proposer »), sinon
        // le même logiciel pour la même version du jeu (« refaits »). Une seule fois par réparation.
        void Retelecharger(Examen e, Action<string, Func<byte[]>> proposer)
        {
            telecharge = true;
            bool neo = e.Manquants.ContainsKey(Logiciels.InstalleurNeo), jar = e.Manquants.ContainsKey(Jar);
            var jars = e.Manquants.Keys.Where(k => Regex.IsMatch(k, "^(mods|plugins)/[^/]+\\.jar$", RegexOptions.IgnoreCase)).ToList();
            if (!neo && !jar && jars.Count == 0) return;
            if (Pvp) { RetelechargerPvp(e, proposer, jar); return; }
            ListeMods liste;
            try { liste = ListeMods.Lire(LireBase(e, ListeMods.Fichier)); }
            catch (Exception ex) { refus = ex.Message; return; }
            if (e.Manquants.ContainsKey(ListeMods.Fichier)) return;   // logiciel inconnu : Planifier le dira
            sync.Progression("Téléchargement de ce qui manque…", 0, 0);
            Action<string, string> recu = (chemin, fichier) => Recu(e, proposer, chemin, File.ReadAllBytes(fichier));
            var voulus = liste.Voulus();
            try { if (jars.Count > 0) Modpacks.Reprendre(liste, Annulation); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { refus = ex.Message; }
            foreach (var k in jars)
            {
                ModServeur m;
                if (!voulus.TryGetValue(k, out m)) continue;
                try { recu(k, Modrinth.Telecharger(m, (f, t) => { }, Annulation)); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { refus = ex.Message; }
            }
            if (!neo && !jar) return;
            try
            {
                if (liste.Modde)
                    foreach (var f in Logiciels.Telecharger(liste, Travail, (a, b) => { }, Annulation).Where(f => f.Value != null && e.Manquants.ContainsKey(f.Key))) recu(f.Key, f.Value);
                else if (jar)
                {
                    string version = liste.Minecraft ?? MondeMinecraft.VersionDuMonde(k => LireBase(e, k) ?? LireBase(e, k + "_old") ?? (k == Proprietes ? new byte[0] : null));
                    if (version == null) throw new Exception("la version de Minecraft de ce monde est illisible");
                    recu(Jar, Paper.Retrouver(version, e.Manquants[Jar].H, Path.Combine(Travail, Jar), Annulation));
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { refus = ex.Message; }
        }

        void RetelechargerPvp(Examen e, Action<string, Func<byte[]>> proposer, bool jar)
        {
            try
            {
                var paquet = (e.Base.Fichiers.ContainsKey(ServeurPvp.Plugin) ? PaquetPvp.Lire(LireBase(e, ServeurPvp.Plugin)) : null) ?? ServeurPvp.DeLExe();
                if (paquet == null) throw new Exception("cette version de Cloudex n'a pas le plugin PvP");
                if (e.Manquants.ContainsKey(ServeurPvp.Plugin)) Recu(e, proposer, ServeurPvp.Plugin, paquet.Jar);
                if (!jar) return;
                if (!paquet.Fichiers.ContainsKey("cloudex/serveur.json")) paquet = ServeurPvp.DeLExe();   // plugin d'avant
                sync.Progression("Téléchargement de ce qui manque…", 0, 0);
                ServeurPvp.Telecharger(paquet, (f, t) => { }, Annulation);
                if (!ServeurPvp.PoserServeur(Travail, paquet)) throw new Exception("PandaSpigot abîmé pendant le téléchargement");
                Recu(e, proposer, Jar, File.ReadAllBytes(Path.Combine(Travail, Jar)));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { refus = ex.Message; }
        }

        void Recu(Examen e, Action<string, Func<byte[]>> proposer, string chemin, byte[] contenu)
        {
            string h = Sha(contenu);
            if (h == e.Manquants[chemin].H) proposer(h, () => contenu);
            else refaits[chemin] = new Copie { F = new Fichier { H = h, T = contenu.Length }, Lire = () => contenu };
        }

        // Un petit fichier de la base, sur ce PC ou dans le cloud ; null s'il manque.
        byte[] LireBase(Examen e, string relatif)
        {
            Fichier f;
            if (!e.Base.Fichiers.TryGetValue(relatif, out f)) return null;
            try
            {
                byte[] ici = LireDossier(relatif);
                if (Sha(ici) == f.H) return ici;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (e.Manquants.ContainsKey(relatif)) return null;
            string recu = Path.Combine(Travail, f.H);
            Nuage.RecupererObjet(f.H, recu, null, null, Math.Min(Math.Max(0, f.T), 64 << 20));
            return File.ReadAllBytes(recu);
        }

        // ---------------------------------------------------------------- se passer du reste

        const string Proprietes = "server.properties", Niveau = "world/level.dat";
        static readonly Regex Region = new Regex(@"^(.*/)(region|entities|poi)/([rc])\.(-?\d{1,8})\.(-?\d{1,8})\.(mca|mcc)$", RegexOptions.IgnoreCase);
        static readonly Regex Joueur = new Regex(@"^world/(?:players/)?(?:data|playerdata|stats|advancements)/([0-9a-f]{8}-[0-9a-f-]{27})\.(?:dat|json)$", RegexOptions.IgnoreCase);
        // Refaits tout seuls par le serveur ou par l'appli à chaque lancement : ni recul ni perte.
        static readonly Regex Refait = new Regex(@"(\.dat_old|/poi/[^/]+)$|^(usercache\.json|version_history\.json|\.console_history|plugins/Cloudex\.jar)$", RegexOptions.IgnoreCase);

        static bool EstSav(string relatif) { return relatif.EndsWith(".sav", StringComparison.OrdinalIgnoreCase); }
        static bool DuMondePalworld(string relatif) { return !relatif.Equals("PalWorldSettings.ini", StringComparison.OrdinalIgnoreCase); }

        // Ne change rien : calcule le monde à publier et ce qu'il perd.
        public Plan Planifier(Examen e)
        {
            var p = new Plan();
            if (e.Base == null)
            {
                p.Impossible = "Il ne reste aucun monde, ni dans le cloud ni sur ce PC. Essaie depuis le PC de quelqu'un qui l'a déjà hébergé.";
                return p;
            }
            p.Fichiers = new Dictionary<string, Fichier>(e.Base.Fichiers, StringComparer.OrdinalIgnoreCase);
            var restent = new Dictionary<string, Manquant>(e.Manquants, StringComparer.OrdinalIgnoreCase);
            // La liste courante a disparu et aucune copie n'est aussi récente : tout le monde revient à la base.
            if (!e.Manifeste && e.Base.Generation < e.Generation) Revenir(p, e.Base.Date, e.Base.Par, "g" + e.Base.Generation);
            if (palworld && restent.Keys.Any(EstSav))
            {
                PartieEntiere(e, p, restent);
                if (p.Impossible != null) return p;
            }
            if (Coupe != null)
            {
                p.Pertes.Add("coupe|" + Coupe);
                p.Perdus.Add(new Dictionary<string, object> { { "sorte", "partie" }, { "nom", Coupe } });
            }
            try
            {
                foreach (var m in restent.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    Remplacer(e, p, m.Key, m.Value);
                    if (p.Impossible != null) return p;
                }
            }
            finally { Nettoyer(); }
            if (!SynchroServeur.AUnMonde(p.Fichiers)) { p.Impossible = "Il ne reste rien du monde de ce serveur."; return p; }
            p.Accord = Sha(Encoding.UTF8.GetBytes(string.Join("\n", p.Pertes.OrderBy(x => x, StringComparer.Ordinal)))).Substring(0, 32);
            return p;
        }

        static void Revenir(Plan p, long date, string par, string marque)
        {
            p.Monde = new Dictionary<string, object> { { "date", date }, { "par", par } };
            p.Pertes.RemoveAll(x => x.StartsWith("monde|"));
            p.Pertes.Add("monde|" + marque);
        }

        void Remplacer(Examen e, Plan p, string chemin, Manquant m)
        {
            Copie copie;
            if (!palworld)
            {
                if (refaits.TryGetValue(chemin, out copie))
                {
                    Poser(p, chemin, copie);
                    p.Notes.Add(chemin + " retéléchargé");
                    return;
                }
                if (Refait.IsMatch(chemin))
                {
                    p.Fichiers.Remove(chemin);
                    p.Notes.Add(chemin + " laissé au serveur, qui le refait");
                    return;
                }
                // Minecraft lit lui-même level.dat_old quand level.dat manque : c'est l'enregistrement juste avant.
                if (chemin.Equals(Niveau, StringComparison.OrdinalIgnoreCase) && Presente(e, Niveau + "_old"))
                {
                    p.Fichiers[chemin] = e.Base.Fichiers[Niveau + "_old"];
                    p.Notes.Add("level.dat repris de level.dat_old");
                    return;
                }
                if (chemin.Equals("eula.txt", StringComparison.OrdinalIgnoreCase))
                {
                    Ecrire(p, chemin, "eula=true\n");
                    p.Notes.Add("eula.txt réécrit");
                    return;
                }
            }
            copie = MeilleureCopie(e, chemin, m);
            // Le .dat_old d'un joueur est son enregistrement juste avant : plus récent que toute génération d'avant.
            if ((copie == null || copie.Date < e.Base.Date) && Joueur.IsMatch(chemin) && Presente(e, chemin + "_old"))
                copie = new Copie { F = e.Base.Fichiers[chemin + "_old"], Date = e.Base.Date };
            if (copie != null)
            {
                Poser(p, chemin, copie);
                p.Pertes.Add(chemin + "|" + copie.F.H);
                Noter(p.Reculs, Quoi(e, chemin), copie.Date);
            }
            else
            {
                p.Impossible = Indispensable(e, chemin);
                if (p.Impossible != null) return;
                p.Fichiers.Remove(chemin);
                p.Pertes.Add(chemin + "|");
                Noter(p.Perdus, Quoi(e, chemin), 0);
                // Sans lui, Paper choisirait un autre port que celui où l'appli l'attend.
                if (!palworld && chemin.Equals(Proprietes, StringComparison.OrdinalIgnoreCase))
                    Ecrire(p, chemin, "server-ip=127.0.0.1\nserver-port=" + Creation.PortLocal + "\nenable-query=false\nenable-rcon=false\n");
            }
            // Minecraft refait un « poi » absent d'après les blocs, mais croit celui qui est là, même d'une autre époque.
            var zone = Region.Match(chemin);
            if (zone.Success && zone.Groups[2].Value.ToLowerInvariant() == "region")
                p.Fichiers.Remove(zone.Groups[1].Value + "poi/r." + Zone(zone, 4) + "." + Zone(zone, 5) + ".mca");
        }

        static bool Presente(Examen e, string chemin) { return e.Base.Fichiers.ContainsKey(chemin) && !e.Manquants.ContainsKey(chemin); }

        static void Poser(Plan p, string chemin, Copie copie)
        {
            p.Fichiers[chemin] = copie.F;
            if (copie.Lire != null) p.AEnvoyer[copie.F.H] = copie.Lire;
        }

        static void Ecrire(Plan p, string chemin, string texte)
        {
            byte[] octets = Encoding.ASCII.GetBytes(texte);
            Poser(p, chemin, new Copie { F = new Fichier { H = Sha(octets), T = octets.Length }, Lire = () => octets });
        }

        // La phrase à montrer si le serveur ne peut pas repartir sans ce fichier, sinon null.
        string Indispensable(Examen e, string chemin)
        {
            if (palworld) return null;
            string suite = refus == null ? "." : " (" + refus.TrimEnd('.') + ").";
            bool modde = e.Base.Fichiers.Keys.Any(k => k.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) || k.Equals(Logiciels.InstalleurNeo, StringComparison.OrdinalIgnoreCase));
            if (chemin.Equals(Niveau, StringComparison.OrdinalIgnoreCase)) return "Il manque level.dat, le cœur du monde, et il n'en reste aucune copie.";
            if (chemin.Equals(Jar, StringComparison.OrdinalIgnoreCase) || chemin.Equals(Logiciels.InstalleurNeo, StringComparison.OrdinalIgnoreCase))
                return "Il manque " + chemin + ", et il n'a pas pu être retéléchargé" + suite;
            if (Pvp && chemin.Equals(ServeurPvp.Plugin, StringComparison.OrdinalIgnoreCase)) return "Il manque le plugin PvP" + suite;
            if (modde && chemin.Equals(ListeMods.Fichier, StringComparison.OrdinalIgnoreCase)) return "Il manque la liste des mods. Sans elle, le monde perdrait leurs blocs.";
            if (modde && chemin.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) && chemin.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                return "Il manque le mod " + chemin.Substring(5) + ". Sans lui, le monde perdrait ses blocs" + suite;
            return null;
        }

        // La copie la plus récente de ce chemin : celle du cloud, celle du dossier de ce PC, ou sa dernière sauvegarde.
        Copie MeilleureCopie(Examen e, string chemin, Manquant m)
        {
            var c = m.Ancienne == null ? null : new Copie { F = m.Ancienne, Date = m.Date };
            var local = sync.Local;
            Fichier f;
            if (local != null && (c == null || local.Date > c.Date) && local.Fichiers.TryGetValue(chemin, out f) && Dossier(chemin, f))
                c = new Copie { F = f, Date = local.Date, Lire = () => LireDossier(chemin) };
            foreach (var s in Points())
            {
                if (c != null && s.Date <= c.Date) break;
                if (!s.Fichiers.ContainsKey(chemin)) continue;
                byte[] contenu = LirePoint(s, chemin);
                if (contenu == null) continue;
                var point = s;
                return new Copie { F = new Fichier { H = Sha(contenu), T = contenu.Length }, Date = s.Date, Lire = () => LirePoint(point, chemin) };
            }
            return c;
        }

        // Le dossier de ce PC a ce fichier, tel que sa génération le dit (une partie pas envoyée ne se mélange pas).
        bool Dossier(string chemin, Fichier f)
        {
            try
            {
                var info = new FileInfo(sync.Arbre.Chemin(chemin));
                return info.Exists && Nuage.TaillePartagee(chemin, info.Length) == f.T && Nuage.HacherPartage(info.FullName) == f.H;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Fins de partie seulement : les autres sortes sont des parties mises de côté, que le cloud n'a jamais eues.
        List<PointSauvegarde> Points()
        {
            return points ?? (points = SauvegardesLocales.Lister(sauvegardes).Where(p => p.Sorte == "auto").ToList());
        }

        byte[] LirePoint(PointSauvegarde s, string chemin)
        {
            try { return SauvegardesLocales.LireUn(sauvegardes, s, chemin); }
            catch (IOException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // Palworld : les .sav se citent entre eux. La partie entière la plus récente les remplace tous, du cloud ou de ce PC.
        void PartieEntiere(Examen e, Plan p, Dictionary<string, Manquant> restent)
        {
            long date = 0;
            string par = null;
            Dictionary<string, Copie> monde = null;
            if (e.Complete != null)
            {
                date = e.Complete.Date;
                par = e.Complete.Par;
                monde = e.Complete.Fichiers.Where(f => DuMondePalworld(f.Key)).ToDictionary(f => f.Key, f => new Copie { F = f.Value });
            }
            var local = sync.Local;
            if (local != null && (monde == null || local.Date > date) && SynchroServeur.AUnMonde(local.Fichiers) && Palworld.SavesEntiers(sync.Ici.Dossier)
                && local.Fichiers.Where(f => DuMondePalworld(f.Key)).All(f => Dossier(f.Key, f.Value)))
            {
                date = local.Date;
                par = local.Par;
                monde = local.Fichiers.Where(f => DuMondePalworld(f.Key)).ToDictionary(f => f.Key, f => new Copie { F = f.Value, Lire = () => LireDossier(f.Key) });
            }
            foreach (var s in Points())
            {
                if (monde != null && s.Date <= date) break;
                var point = s;
                var lus = s.Fichiers.Keys.Where(DuMondePalworld).ToDictionary(k => k, k => LirePoint(point, k));
                if (!SynchroServeur.AUnMonde(s.Fichiers) || lus.Values.Any(o => o == null)) continue;
                date = s.Date;
                par = s.Par;
                monde = lus.ToDictionary(o => o.Key, o => new Copie { F = new Fichier { H = Sha(o.Value), T = o.Value.Length }, Lire = () => o.Value });
                break;
            }
            if (monde == null)
            {
                p.Impossible = "Il manque un morceau de la partie, et il n'en reste aucune sauvegarde entière.";
                return;
            }
            foreach (var k in p.Fichiers.Keys.Where(DuMondePalworld).ToList()) { p.Fichiers.Remove(k); restent.Remove(k); }
            foreach (var f in monde) Poser(p, f.Key, f.Value);
            Revenir(p, date, par, Sha(Encoding.UTF8.GetBytes(string.Join("\n", monde.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key + "|" + f.Value.F.H)))));
        }

        // ---------------------------------------------------------------- dire ce qui recule ou se perd

        static int Zone(Match m, int groupe)
        {
            int n = int.Parse(m.Groups[groupe].Value, CultureInfo.InvariantCulture);
            return m.Groups[3].Value.ToLowerInvariant() == "c" ? n >> 5 : n;   // « c » : un tronçon trop gros pour sa région
        }

        static string Dimension(string dossier)
        {
            string d = dossier.ToLowerInvariant();
            var m = Regex.Match(d, "/dimensions/([^/]+)/(.+)/$");
            if (m.Success) return m.Groups[1].Value == "minecraft" ? m.Groups[2].Value : m.Groups[1].Value + ":" + m.Groups[2].Value;
            return d.StartsWith("world_nether/") || d.Contains("/dim-1/") ? "the_nether" : d.StartsWith("world_the_end/") || d.Contains("/dim1/") ? "the_end" : "overworld";
        }

        Dictionary<string, object> Quoi(Examen e, string chemin)
        {
            var z = Region.Match(chemin);
            if (!palworld && z.Success)
                return new Dictionary<string, object>
                {
                    { "sorte", z.Groups[2].Value.ToLowerInvariant() == "entities" ? "creatures" : "zone" }, { "dimension", Dimension(z.Groups[1].Value) },
                    { "x", Zone(z, 4) * 512 }, { "z", Zone(z, 5) * 512 }
                };
            var j = Joueur.Match(chemin);
            if (!palworld && j.Success) return new Dictionary<string, object> { { "sorte", "joueur" }, { "nom", Nom(e, j.Groups[1].Value) } };
            if (!palworld && chemin.Equals(Niveau, StringComparison.OrdinalIgnoreCase)) return new Dictionary<string, object> { { "sorte", "monde" } };
            return new Dictionary<string, object> { { "sorte", "fichier" }, { "nom", chemin } };
        }

        Dictionary<string, string> noms;
        string Nom(Examen e, string uuid)
        {
            if (noms == null)
            {
                noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    byte[] cache = LireBase(e, "usercache.json");
                    if (cache != null)
                        foreach (var j in Val.Liste(Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(cache))).OfType<Dictionary<string, object>>())
                            noms[Json.Texte(j, "uuid") ?? ""] = Json.Texte(j, "name");
                }
                catch (Exception ex) { sync.Journal("[Appli] Réparation : noms des joueurs pas lus (" + ex.Message + ")."); }
            }
            string nom;
            return noms.TryGetValue(uuid, out nom) ? nom : null;
        }

        // Un joueur a plusieurs fichiers, une zone aussi : dite une fois, à la date la plus ancienne.
        static void Noter(List<Dictionary<string, object>> liste, Dictionary<string, object> quoi, long date)
        {
            Func<Dictionary<string, object>, string> cle = q => string.Join("|", q.Where(v => v.Key != "date").Select(v => Convert.ToString(v.Value, CultureInfo.InvariantCulture)));
            // Sans nom, deux joueurs se ressemblent : chacun compte.
            var deja = Json.Texte(quoi, "sorte") == "joueur" && Json.Texte(quoi, "nom") == null ? null : liste.FirstOrDefault(q => cle(q) == cle(quoi));
            if (date > 0) quoi["date"] = date;
            if (deja == null) liste.Add(quoi);
            else if (date > 0 && date < Json.Nombre(deja, "date")) deja["date"] = date;
        }

        public Dictionary<string, object> Bilan(Plan p, int exacts)
        {
            return new Dictionary<string, object>
            {
                { "exacts", exacts }, { "reculs", p == null ? new object[0] : p.Reculs.ToArray() }, { "perdus", p == null ? new object[0] : p.Perdus.ToArray() },
                { "monde", p == null ? null : p.Monde }
            };
        }

        // ---------------------------------------------------------------- publier

        // Ce PC doit tenir le verrou. Son dossier ne change pas : il recevra la génération réparée comme les autres.
        public Manifeste Publier(Plan p, string jeton, long generation, string pseudo)
        {
            try
            {
                foreach (var f in p.AEnvoyer)
                {
                    byte[] contenu = f.Value();
                    if (contenu == null || Sha(contenu) != f.Key) throw new Exception("un fichier de ce PC a changé pendant la réparation. Recommence");
                    Envoyer(f.Key, contenu);
                }
            }
            finally { Nettoyer(); }
            foreach (var note in p.Notes.Take(20)) sync.Journal("[Appli] Réparation : " + note + ".");
            if (p.Notes.Count > 20) sync.Journal("[Appli] Réparation : et " + (p.Notes.Count - 20) + " autres.");
            foreach (var perte in p.Pertes.Where(x => !x.StartsWith("monde|") && !x.StartsWith("coupe|")).Take(50))
                sync.Journal("[Appli] Réparation : " + (perte.EndsWith("|") ? "perdu, " : "revenu à une version d'avant, ") + perte.Substring(0, perte.LastIndexOf('|')) + ".");
            return sync.Publier(new Envoi { Fichiers = p.Fichiers }, jeton, generation, pseudo, false);
        }

        // Ce PC a une partie jamais envoyée, qui continue le monde du cloud : la publier, entière, vaut mieux que réparer
        // autour, car le cloud passerait ensuite devant elle. Sinon elle reste là : le rattrapage la mettra de côté.
        public bool PartieAEnvoyer(long generation)
        {
            return sync.EnvoiEnAttente && !sync.IgnorerChangements && sync.Local != null && sync.Local.Generation >= generation
                && SynchroServeur.AUnMonde(sync.Arbre.Lister().ToDictionary(k => k, k => (Fichier)null, StringComparer.OrdinalIgnoreCase))
                && (!palworld || Palworld.SavesEntiers(sync.Ici.Dossier));
        }

        // ---------------------------------------------------------------- liste des serveurs effacée

        // Refaite avec ce que ce PC sait de ses serveurs. Refusée par le Worker s'il en a déjà une.
        public static Dictionary<string, object> RefaireRegistre(IEnumerable<InfosServeur> serveurs, string site)
        {
            var liste = serveurs.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s =>
            {
                var d = s.VersJson();
                d["jeu"] = s.Jeu ?? "minecraft";
                string ports = ServeurLocal.Pour(s.Id).Ports;
                d["relais"] = File.Exists(ports) ? Json.Lire(ports) : null;
                return d;
            }).ToArray();
            var r = Nuage.Appeler("POST", "/admin/registre/refaire", new Dictionary<string, object> { { "serveurs", liste }, { "site", site } }, null, Admin.Cle, 60000, "");
            if (r.Code == 409 && Json.Texte(r.Donnees, "erreur") == "present") return new Dictionary<string, object> { { "ok", true } };
            Creation.Verifier(r);
            return r.Donnees;
        }
    }

    partial class FenetrePrincipale
    {
        bool reparationEnCours;
        Task recherche;
        DateTime prochaineRecherche;   // des centaines de téléchargements ratent à la fois
        string cloudPerdu;             // « registre » ou « seau » effacé : l'interface locale propose à l'admin de le refaire

        object VueReparation()
        {
            long n = Json.Nombre(distant, "manques");
            return n <= 0 && !reparationEnCours ? null : new Dictionary<string, object> { { "manques", n }, { "enCours", reparationEnCours } };
        }

        void NoterManques(long n)
        {
            if (distant == null) return;
            if (n > 0) distant["manques"] = n; else distant.Remove("manques");
            EnvoyerEtat();
        }

        // Un téléchargement a buté sur un fichier absent : sans attendre le ménage de nuit, le cloud compte ce qui manque.
        async Task<bool> ChercherManques()
        {
            if (recherche == null || (recherche.IsCompleted && DateTime.Now >= prochaineRecherche)) recherche = CompterManques(actuel);
            await recherche;
            return Json.Nombre(distant, "manques") > 0;
        }

        async Task CompterManques(InfosServeur s)
        {
            if (s == null) return;
            prochaineRecherche = DateTime.Now.AddMinutes(1);
            try
            {
                int n = Reparation.Compter(await Task.Run(() => Reparation.Demander(null, s.Code)));
                if (s != actuel) return;
                if (n > 0 && Json.Nombre(distant, "manques") == 0) Journal("[Appli] " + (n > 1 ? n + " fichiers manquent" : "Un fichier manque") + " à ce monde dans le cloud : « Réparer » cherche de quoi le remettre.");
                NoterManques(n);
            }
            catch (ReparationAbsenteException) { }
            catch (Exception ex) { Program.JournalFichier("[Appli] Fichiers manquants pas comptés : " + ex.Message); }
        }

        static Dictionary<string, object> Reponse_(bool fait, Dictionary<string, object> bilan)
        {
            return new Dictionary<string, object>
            {
                { "type", "reparation" }, { "fait", fait }, { "impossible", null }, { "aConfirmer", false }, { "bilan", bilan }, { "accord", null },
                { "occupe", null }, { "dernierHote", null }, { "erreur", null }
            };
        }

        // Réponse « reparation ». accord : le bilan que le joueur vient d'accepter, ou null.
        async void Reparer(string accord)
        {
            // Une réparation peut envoyer les sauvegardes de ce PC dans ce cloud.
            if (ConfianceAFaire())
            {
                AvecConfiance(() => Reparer(accord), texte => { var non = Reponse_(false, null); non["erreur"] = texte; Poster(non); });
                return;
            }
            string refus = null;
            if (actuel == null || apercu) refus = "pas pour ce serveur";
            else if (reparationEnCours) refus = "la réparation est déjà en cours";
            else if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || suppressionEnCours
                || (etat != Etat.Arrete && etat != Etat.EnLigne)) refus = "l'appli est occupée, réessaie dans un instant";
            else if (!AvoirPseudo()) refus = "choisis d'abord ton pseudo";
            Dictionary<string, object> r = null;
            if (refus == null)
            {
                var s = actuel;
                reparationEnCours = true;
                EnvoyerEtat();
                try { r = await ReparerEtapes(accord); }
                catch (Exception ex)
                {
                    refus = ex.Message;
                    Journal("[Appli] Réparation pas finie : " + ex.Message);
                }
                finally { reparationEnCours = retourEnCours = false; Progression(null, 0, 0); }
                if (s == actuel && r != null && Json.Vrai(r, "fait"))
                {
                    NoterManques(0);
                    if (etat == Etat.Arrete) detail = DetailRepos;
                }
                prochainSondage = DateTime.Now;
                EnvoyerEtat();
                FinMajPlugins();
            }
            if (r == null) r = Reponse_(false, null);
            r["erreur"] = refus;
            Poster(r);
        }

        async Task<Dictionary<string, object>> ReparerEtapes(string accord)
        {
            var sync = synchro;
            string id = actuel.Id;
            var rep = new Reparation(sync, Ici.Sauvegardes, EstPalworld) { Pvp = EstPvp };
            Journal("[Appli] Réparation du monde…");
            await ArreterAllegement();   // elle range les sauvegardes relues ici
            var e = await Task.Run(() => rep.RendreExacts());
            if (!e.EnOrdre && etat == Etat.Arrete && jeton == null && Mode() == "libre" && await Task.Run(() => rep.PartieAEnvoyer(e.Generation)))
            {
                await EnvoyerPartieEnAttente(e.Generation);
                e = await Task.Run(() => rep.RendreExacts());
            }
            if (e.EnOrdre) return Repare(rep, null);
            // Ce PC héberge : ce qui reste a changé depuis le dernier envoi, le prochain le remplace.
            if (jeton != null || etat != Etat.Arrete) { prochaineSynchro = DateTime.Now; return Occupe_(rep, moi.Pseudo); }
            var h = Hebergeur();
            if (h != null) return Occupe_(rep, Json.Texte(h, "pseudo"));
            rep.Coupe = HoteCoupe();
            var plan = await Task.Run(() => rep.Planifier(e));
            var attente = Reponse(rep, e, plan, accord);
            if (attente != null) return attente;

            retourEnCours = true;
            long generation = await Reserver(plan.SansPerte ? "reparation" : "sauvegardes", rep.Coupe != null);
            if (generation < 0)
            {
                if (rep.Coupe == null && HoteCoupe() != null) throw new Exception(HoteCoupe() + " vient d'être coupé. Recommence");
                h = Hebergeur();
                if (h != null && !EstMoi(h)) return Occupe_(rep, Json.Texte(h, "pseudo"));
                throw new Exception("le serveur n'a pas pu être réservé");
            }
            prochainSignal = DateTime.Now;
            string j = jeton, pseudo = moi.Pseudo;
            Exception rate = null;
            Manifeste publie = null;
            ChangerEtat(Etat.Synchro, "Réparation du monde…");
            try
            {
                // Recalculé sous le verrou : quelqu'un a pu jouer pendant que le joueur lisait le bilan.
                e = await Task.Run(() => rep.RendreExacts());
                plan = e.EnOrdre ? null : await Task.Run(() => rep.Planifier(e));
                attente = plan == null ? null : Reponse(rep, e, plan, accord);
                if (plan != null && attente == null && !perdu && jeton != null)
                {
                    await verrouEnvoi.WaitAsync();
                    try { publie = await Task.Run(() => rep.Publier(plan, j, generation, pseudo)); }
                    finally { verrouEnvoi.Release(); }
                }
            }
            catch (VerrouPerduException) { VerrouPerdu(); }
            catch (Exception ex) { rate = ex; }
            finally { Progression(null, 0, 0); }
            if (VerrouLache()) throw new Exception("quelqu'un a repris le serveur entre-temps");
            await Liberer(false);
            ChangerEtat(Etat.Arrete, DetailRepos);
            if (rate != null) throw rate;
            if (attente != null) return attente;
            if (publie != null && actuel.Id == id) pluginsManifeste = publie;
            if (!(await Task.Run(() => rep.Examiner())).EnOrdre) throw new Exception("il manque encore des fichiers. Recommence");
            return Repare(rep, plan);
        }

        Dictionary<string, object> Repare(Reparation rep, Reparation.Plan plan)
        {
            Journal("[Appli] Monde réparé : plus rien ne manque dans le cloud.");
            return Reponse_(true, rep.Bilan(plan, rep.Exacts));
        }

        static Dictionary<string, object> Occupe_(Reparation rep, string pseudo)
        {
            var r = Reponse_(false, rep.Bilan(null, rep.Exacts));
            r["occupe"] = pseudo ?? "quelqu'un";
            return r;
        }

        // L'hôte d'avant, coupé sans avoir envoyé la fin de sa partie, si ce n'est pas ce PC.
        string HoteCoupe()
        {
            var c = Json.Dico(distant, "coupure");
            return c == null || EstMoi(c) ? null : Json.Texte(c, "pseudo") ?? "Quelqu'un";
        }

        // Ce qu'il faut répondre au lieu de publier, null si tout est accepté.
        Dictionary<string, object> Reponse(Reparation rep, Reparation.Examen e, Reparation.Plan plan, string accord)
        {
            // Perdre ou reculer, c'est revenir à une sauvegarde : la même permission.
            if (plan.Impossible == null && !plan.SansPerte && !Peut("sauvegardes")) throw new Exception("ce monde ne se répare pas sans revenir en arrière, et " + SansDroit("sauvegardes"));
            if (plan.Impossible == null && (plan.SansPerte || plan.Accord == accord)) return null;
            var r = Reponse_(false, rep.Bilan(plan, rep.Exacts));
            r["impossible"] = plan.Impossible;
            if (plan.Impossible != null) Journal("[Appli] Réparation impossible : " + plan.Impossible);
            else { r["aConfirmer"] = true; r["accord"] = plan.Accord; }
            string par = Json.Texte(distant, "parQui") ?? (e.Base == null ? null : e.Base.Par);
            if (!string.IsNullOrEmpty(par) && par != moi.Pseudo) r["dernierHote"] = par;
            return r;
        }

        // Une partie jouée ici n'est pas encore partie (coupure) : elle d'abord, le monde d'avant ne la remplace pas.
        async Task EnvoyerPartieEnAttente(long generation)
        {
            Journal("[Appli] Réparation : la dernière partie de ce PC part d'abord au cloud.");
            retourEnCours = true;
            long g = await Reserver("rattrapage");
            if (g != generation)
            {
                if (g >= 0) { await Liberer(false); ChangerEtat(Etat.Arrete, DetailRepos); }
                throw new Exception("le serveur n'a pas pu être réservé");
            }
            if (!await SynchroniserAvant(g)) throw new Exception("la dernière partie de ce PC n'a pas pu être envoyée");
            synchro.EnvoiEnAttente = false;
            synchro.SauverEtat();
            await Liberer(false, true);
            ChangerEtat(Etat.Arrete, DetailRepos);
            retourEnCours = false;
        }

        // ---------------------------------------------------------------- liste des serveurs ou stockage effacés

        // Réponse « cloudRepare » (erreur, ou null). L'admin seul : son PC a sa clé et les codes de ses serveurs.
        async void ReparerCloud()
        {
            string erreur = null;
            if (!EstAdmin || apercu || cloudPerdu == null) erreur = "Rien à réparer ici.";
            else if (reparationEnCours) erreur = "La réparation est déjà en cours.";
            if (erreur == null)
            {
                reparationEnCours = true;
                EnvoyerEtat();
                try { await ReparerCloudEtapes(); }
                catch (Exception ex)
                {
                    erreur = char.ToUpper(ex.Message[0]) + ex.Message.Substring(1);
                    Journal("[Appli] Cloud pas réparé : " + ex.Message);
                }
                finally { reparationEnCours = false; }
                EnvoyerEtat();
            }
            Poster(new Dictionary<string, object> { { "type", "cloudRepare" }, { "erreur", erreur } });
        }

        async Task ReparerCloudEtapes()
        {
            var serveurs = MesServeurs.Liste.ToList();
            string site = Instance.Site == null || Instance.Site.EndsWith(".workers.dev") ? null : Instance.Site;
            Journal("[Appli] Réparation du cloud : la liste des serveurs est refaite avec ceux de ce PC.");
            Dictionary<string, object> r = await RefaireRegistre(serveurs, site);
            if (r == null)
            {
                await RefaireSeau();
                // Le Worker est relié au stockage par son nom : il le retrouve seul, en quelques secondes.
                for (int essai = 0; r == null && essai < 24; essai++)
                {
                    if (essai > 0) await Task.Delay(Installation.Pause);
                    r = await RefaireRegistre(serveurs, site);
                }
                if (r == null) throw new Exception("le stockage est recréé, mais ton cloud ne le voit pas encore. Réessaie dans quelques minutes");
            }
            var inconnus = Json.Textes(r, "inconnus");
            if (inconnus.Count > 0) Journal("[Appli] Le cloud a aussi des mondes que ce PC ne connaît pas, rangés avec les serveurs supprimés : " + string.Join(", ", inconnus) + ".");
            foreach (var d in Json.Dico(r, "domaines") ?? new Dictionary<string, object>())
                if (!(d.Value is bool && (bool)d.Value)) Journal("[Appli] Le domaine " + d.Key + " n'a pas pu être relié : relie-le de nouveau dans les réglages.");
            NuageOk();
            Journal("[Appli] Liste des serveurs refaite. À revoir dans la gestion : la durée des sauvegardes (remise à 90 jours) et, si tu en avais, les pages privées et les joueurs cachés.");
            // Le stockage effacé a pu emporter les mondes : chaque serveur montre alors son propre bouton.
            foreach (var s in serveurs)
            {
                var un = s;
                try { await Task.Run(() => Reparation.Demander(null, un.Code)); }
                catch (Exception ex) { Program.JournalFichier("[Appli] " + un.Nom + " : fichiers manquants pas comptés : " + ex.Message); }
            }
            prochainSondage = prochainesInfos = DateTime.Now;
        }

        // null : le stockage lui-même manque.
        static async Task<Dictionary<string, object>> RefaireRegistre(List<InfosServeur> serveurs, string site)
        {
            try { return await Task.Run(() => Reparation.RefaireRegistre(serveurs, site)); }
            catch (CloudPerduException ex) { if (ex.Quoi != "seau") throw; }
            return null;
        }

        async Task RefaireSeau()
        {
            string sous = Connexion.Installation;
            if (sous == null) throw new Exception("le stockage R2 de tes serveurs a été effacé. Recrée-le, vide et avec le même nom, sur le tableau de bord Cloudflare, puis reclique sur Réparer");
            for (int essai = 0; ; essai++)
            {
                if (!CompteCloudflare.Relie)
                {
                    string rate = await ReconnecterCloudflare();
                    if (rate != null) throw new Exception(rate);
                    if (!CompteCloudflare.Relie) throw new Exception("la connexion à Cloudflare n'est pas allée au bout. Recommence");
                }
                try
                {
                    await Task.Run(() => Installation.RefaireSeau(sous));
                    Journal("[Appli] Stockage recréé sur ton compte Cloudflare.");
                    return;
                }
                catch (CloudflareException) { if (CompteCloudflare.Relie || essai > 0) throw; }   // connexion expirée : une fois encore
            }
        }
    }
}
