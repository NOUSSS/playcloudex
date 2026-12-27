// Partage des serveurs, côté cloud :
// - Connexion : adresse du Worker (app\connexion.txt) et code d'accès du serveur affiché ;
// - Nuage : appels au Worker et transfert des fichiers ;
// - Arbre : un dossier synchronisé et son index (taille, date, sha256), pour ne pas tout relire ;
// - SynchroServeur : le dossier d'un serveur ;
// - MajAppli : la mise à jour de l'appli.
//
// Dans le cloud, chaque fichier est rangé par son sha256, en gzip. Un manifeste liste ceux d'une
// « génération » du monde ; le Worker n'en accepte une que de celui qui tient le verrou.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Cloudex
{
    static class Json
    {
        public static readonly JavaScriptSerializer Serialiseur = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static Dictionary<string, object> Lire(string chemin)
        {
            return Serialiseur.DeserializeObject(Contenu(chemin)) as Dictionary<string, object>;
        }

        // Un antivirus ou une synchro de dossier tient parfois un fichier une fraction de seconde.
        static string Contenu(string chemin)
        {
            for (int essai = 1; ; essai++)
                try { return File.ReadAllText(chemin, Encoding.UTF8); }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException) || Manque(ex) || essai == 10) throw;
                    Thread.Sleep(100);
                }
        }

        static bool Manque(Exception ex) { return ex is FileNotFoundException || ex is DirectoryNotFoundException; }

        // Fichiers que rien ne peut refaire (compte, serveurs, clés). null : il n'y en a pas, ou il n'a pas pu être lu.
        // Pas lu, Ecrire le refuse ensuite : ce que l'appli a en mémoire est vide et l'effacerait. Abîmé : gardé à côté.
        static readonly HashSet<string> illisibles = new HashSet<string>(), abimes = new HashSet<string>();
        public static Dictionary<string, object> LirePrecieux(string chemin)
        {
            Dictionary<string, object> d = null;
            Exception refus = null;
            try { d = Lire(chemin); }
            catch (Exception ex) { if (Manque(ex)) return null; refus = ex; }
            bool tenu = refus is IOException || refus is UnauthorizedAccessException;
            lock (illisibles)
            {
                if (tenu) illisibles.Add(chemin); else illisibles.Remove(chemin);
                if (!tenu && d == null) abimes.Add(chemin); else abimes.Remove(chemin);
            }
            if (d == null) Program.JournalFichier("[Appli] " + Path.GetFileName(chemin) + (tenu ? " est tenu par un autre programme : rien n'y sera écrit avant une lecture réussie (" + refus.Message + ")." : " est abîmé : gardé en « .abime »."));
            return d;
        }

        public static bool Illisible(string chemin) { lock (illisibles) return illisibles.Contains(chemin); }

        // Écrit dans un fichier temporaire puis remplace : un plantage ne laisse jamais un fichier à moitié écrit.
        public static void Ecrire(string chemin, object valeur)
        {
            lock (illisibles)
            {
                if (illisibles.Contains(chemin)) throw new IOException("un autre programme tient " + Path.GetFileName(chemin) + ". Relance Cloudex");
                if (abimes.Remove(chemin) && File.Exists(chemin)) File.Copy(chemin, chemin + ".abime", true);
            }
            string temporaire = chemin + ".tmp";
            File.WriteAllText(temporaire, Serialiseur.Serialize(valeur), new UTF8Encoding(false));
            if (File.Exists(chemin)) File.Replace(temporaire, chemin, null);
            else File.Move(temporaire, chemin);
        }

        public static string Texte(Dictionary<string, object> d, string cle)
        {
            object valeur;
            return d != null && d.TryGetValue(cle, out valeur) && valeur != null ? valeur.ToString() : null;
        }

        public static long Nombre(Dictionary<string, object> d, string cle)
        {
            object valeur;
            if (d == null || !d.TryGetValue(cle, out valeur) || valeur == null) return 0;
            try { return Convert.ToInt64(valeur); }
            catch { return 0; }
        }

        public static bool Vrai(Dictionary<string, object> d, string cle)
        {
            object valeur;
            return d != null && d.TryGetValue(cle, out valeur) && valeur is bool && (bool)valeur;
        }

        public static Dictionary<string, object> Dico(Dictionary<string, object> d, string cle)
        {
            object valeur;
            return d != null && d.TryGetValue(cle, out valeur) ? valeur as Dictionary<string, object> : null;
        }

        // Les objets d'une liste (ce qui n'en est pas un est ignoré).
        public static List<Dictionary<string, object>> Dicos(Dictionary<string, object> d, string cle)
        {
            var resultat = new List<Dictionary<string, object>>();
            object valeur;
            if (d != null && d.TryGetValue(cle, out valeur) && valeur is IEnumerable && !(valeur is string))
                foreach (var e in (IEnumerable)valeur)
                {
                    var dico = e as Dictionary<string, object>;
                    if (dico != null) resultat.Add(dico);
                }
            return resultat;
        }

        public static List<string> Textes(Dictionary<string, object> d, string cle)
        {
            var resultat = new List<string>();
            object valeur;
            if (d != null && d.TryGetValue(cle, out valeur) && valeur is IEnumerable && !(valeur is string))
                foreach (var e in (IEnumerable)valeur)
                    if (e != null) resultat.Add(e.ToString());
            return resultat;
        }
    }

    static class Connexion
    {
        // Cle et Salon : connexion d'avant les codes d'accès, gardée pour la migration (voir Serveurs.cs).
        public static string Url, Cle, Salon = "principal";
        public static string Code;   // code d'accès du serveur affiché (null : aucun serveur)

        public static bool Prete { get { return !string.IsNullOrEmpty(Url); } }

        // Installation guidée (Installation.cs) : le nom workers.dev du compte qui l'héberge, tiré de
        // https://cloudex.<nom>.workers.dev, reconnu même à plusieurs étages : l'appli n'en vient jamais (Versions.ParLeCloud).
        // null : installation faite avec les scripts.
        static readonly System.Text.RegularExpressions.Regex Guidee =
            new System.Text.RegularExpressions.Regex(@"^https://cloudex\.([a-z0-9-]{1,63}(?:\.[a-z0-9-]{1,63})*)\.workers\.dev$");
        public static string Installation { get { return InstallationDe(Url); } }

        public static string InstallationDe(string url)
        {
            var m = Guidee.Match(url ?? "");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Le même cloud, sous l'ancien ou le nouveau nom du Worker des scripts.
        public static bool MemeCloud(string url) { return MemeCloud(url, Url); }
        public static bool MemeCloud(string url, string autre)
        {
            Func<string, string> neuf = u => (u ?? "").Replace("https://" + Compte.Workers[1], "https://" + Compte.Workers[0]);
            return neuf(url) == neuf(autre);
        }

        // Le cloud d'une installation faite avec les scripts : son adresse vient du paquet, jamais d'un code tapé (AdresseDe).
        static readonly System.Text.RegularExpressions.Regex CompteWorkers =
            new System.Text.RegularExpressions.Regex(@"^[a-z0-9-]{1,63}\.workers\.dev$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static bool ParScripts
        {
            get { return Compte.Workers.Any(w => (Url ?? "").StartsWith("https://" + w, StringComparison.OrdinalIgnoreCase) && CompteWorkers.IsMatch(Url.Substring(8 + w.Length))); }
        }

        // Le cloud d'où vient l'appli : lui seul lance ses serveurs ici sans question (ConfianceAFaire).
        public static bool DOrigine { get { return ParScripts && Chemins.Groupe == null; } }

        public static string AdresseDe(string installation) { return "https://cloudex." + installation + ".workers.dev"; }

        // Après l'« @ » d'un code ou d'un lien : l'installation, ou le site d'une installation faite avec les scripts
        // (cloudex.exemple.fr). Vrai si c'est ici. Le site compte pour le cloud d'où vient l'appli ; ailleurs, c'est le
        // site qui dit son cloud (DemanderAdresse).
        public static bool Ici(string chez) { return chez == Installation || (chez != null && Installation == null && Chemins.Groupe == null && chez == Instance.Site); }
        // Un nom à point n'est jamais une installation.
        public static bool EstSite(string chez) { return chez != null && chez.IndexOf('.') >= 0; }

        // Le cloud derrière un site : lui seul le sait, et ne le dit qu'à qui a un bon code. null : code refusé.
        // Jamais l'adresse d'un programme : celui de ce PC ne vient pas de là (Groupes.UrlAppli).
        public static string DemanderAdresse(string site, string code)
        {
            var req = (HttpWebRequest)WebRequest.Create("https://" + site + "/api/cloud");
            req.UserAgent = "cloudex-appli";
            req.Timeout = req.ReadWriteTimeout = 15000;
            req.AllowAutoRedirect = false;
            req.Headers["X-Code"] = code;
            var r = Nuage.Lire(req, 64 << 10, 30);
            if (r.Code == 403) return null;
            if (r.Code == 429) throw new Exception("Trop d'essais. Attends une minute.");
            string url = Json.Texte(r.Donnees, "url");
            if (!r.Ok || url == null || !System.Text.RegularExpressions.Regex.IsMatch(url, @"^https://[a-z0-9-]{1,63}\.[a-z0-9-]{1,63}\.workers\.dev$"))
                throw new Exception(site + " ne répond pas comme un site Cloudex.");
            return url;
        }

        // Ce qu'on donne à un pote : son Cloudex, tout neuf, ne sait pas encore chez qui aller. Le code
        // (ou la phrase de compte) y est donc suivi de l'installation : ABCD-EFGH-JKMN@cloudex-7f3k2p.
        public static string Complet(string code)
        {
            return string.IsNullOrEmpty(code) || Installation == null ? code : code + "@" + Installation;
        }

        // Le code d'un serveur : comme Complet, et suivi du site si l'installation est faite avec les scripts.
        public static string CodeComplet(string code)
        {
            return string.IsNullOrEmpty(code) || Installation != null || Instance.Site == null ? Complet(code) : code + "@" + Instance.Site;
        }

        public const string Refusee = "Cette invitation ne marche pas. Demande un nouveau lien à ton pote.";

        // Le code, et l'installation ou le site (null s'il n'y en a pas) de ce qui a été tapé.
        public static string[] Separer(string texte)
        {
            var m = System.Text.RegularExpressions.Regex.Match((texte ?? "").Trim(), @"^(.*?)\s*@\s*([A-Za-z0-9-]{1,63}(?:\.[A-Za-z0-9-]{1,63}){0,5})$");
            return m.Success ? new[] { m.Groups[1].Value.Trim(), m.Groups[2].Value.ToLowerInvariant() } : new[] { (texte ?? "").Trim(), null };
        }

        public static void Enregistrer()
        {
            File.WriteAllText(Chemins.Connexion, "url=" + Url + "\r\n");
        }

        public static void Charger()
        {
            var c = LireFichier(Chemins.Connexion);
            string v;
            if (c.TryGetValue("url", out v)) Url = v;
            if (c.TryGetValue("cle", out v)) Cle = v;
            if (c.TryGetValue("salon", out v)) Salon = v;
        }

        // Les lignes url, cle et salon d'un connexion.txt (celui de ce groupe ou d'un autre, Groupes.cs).
        public static Dictionary<string, string> LireFichier(string chemin)
        {
            var c = new Dictionary<string, string>();
            try
            {
                foreach (var ligne in File.ReadAllLines(chemin))
                {
                    int i = ligne.IndexOf('=');
                    if (i <= 0) continue;
                    string nom = ligne.Substring(0, i).Trim(), valeur = ligne.Substring(i + 1).Trim();
                    if (nom == "url") c[nom] = valeur.TrimEnd('/');
                    else if (nom == "cle" || nom == "salon" && valeur.Length > 0) c[nom] = valeur;
                }
            }
            catch { }
            return c;
        }
    }

    // Réglages de l'installation, donnés par le Worker dans /etat : Domaine des adresses de jeu
    // (<serveur>.exemple.fr) et nom du Site. Gardés dans app\instance.txt ; null tant que le Worker ne les a
    // jamais donnés.
    static class Instance
    {
        public static string Domaine, Site;
        public static string Cloud;   // installation guidée : la version de ses Workers (Installation.Marque), une fois lue
        static readonly System.Text.RegularExpressions.Regex Nom =
            new System.Text.RegularExpressions.Regex("^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$");

        // Le site noté dans un instance.txt (celui d'un autre groupe, Groupes.cs).
        public static string SiteDe(string fichier)
        {
            try { return File.ReadAllLines(fichier).Where(l => l.StartsWith("site=")).Select(l => Propre(l.Substring(5))).FirstOrDefault(); }
            catch { return null; }
        }

        static string Propre(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            v = v.Trim().ToLowerInvariant();
            if (v.StartsWith("https://")) v = v.Substring(8);
            v = v.TrimEnd('/').Trim('.');
            return v.Length <= 120 && Nom.IsMatch(v) ? v : null;
        }

        public static void Charger()
        {
            try
            {
                foreach (var ligne in File.ReadAllLines(Chemins.Instance))
                {
                    int i = ligne.IndexOf('=');
                    if (i <= 0) continue;
                    string nom = ligne.Substring(0, i).Trim(), valeur = Propre(ligne.Substring(i + 1));
                    if (nom == "domaine") Domaine = valeur;
                    else if (nom == "site") Site = valeur;
                }
            }
            catch { }
        }

        // On passe à une autre installation : son domaine et son site ne sont pas ceux d'avant.
        public static void Oublier()
        {
            Domaine = Site = SiteConfirme = Cloud = null;
            siteSur = DateTime.MinValue;
            try { File.Delete(Chemins.Instance); } catch { }
        }

        // Le site que le cloud a donné pendant ce lancement : le seul à qui un ticket de connexion est confié.
        public static string SiteConfirme;

        // Le site vient de changer d'adresse (AdresseSite) : le cloud peut encore donner l'ancienne une demi-minute.
        static DateTime siteSur;
        public static void ChangerSite(string site)
        {
            siteSur = DateTime.MinValue;
            Retenir(new Dictionary<string, object> { { "site", site }, { "version", Cloud } });
            siteSur = DateTime.UtcNow.AddSeconds(60);
        }

        // Le site d'un autre cloud, d'après lui ; null s'il ne le dit pas.
        public static string SiteDuCloud(string code, string cloud)
        {
            try { return Propre(Json.Texte(Nuage.Appeler("GET", "/etat", null, null, null, 15000, code, cloud).Donnees, "site")); }
            catch (Exception) { return null; }
        }

        // Réponse de /etat : retient ce qu'elle donne (un ancien Worker ne donne rien : on garde ce qu'on a).
        public static void Retenir(Dictionary<string, object> etat)
        {
            Cloud = Json.Texte(etat, "version") ?? Cloud;
            string d = Propre(Json.Texte(etat, "domaine")), s = DateTime.UtcNow < siteSur ? null : Propre(Json.Texte(etat, "site"));
            if (s != null) SiteConfirme = s;
            if ((d == null || d == Domaine) && (s == null || s == Site)) return;
            if (d != null) Domaine = d;
            if (s != null) Site = s;
            try { File.WriteAllText(Chemins.Instance, "domaine=" + (Domaine ?? "") + "\r\nsite=" + (Site ?? "") + "\r\n"); }
            catch { }
        }

        // Adresse de jeu d'un serveur (son sous-domaine) ; sans domaine connu, le sous-domaine seul.
        public static string Adresse(string sousDomaine)
        {
            return Domaine == null ? sousDomaine : sousDomaine + "." + Domaine;
        }

        // Page du site (« petit-bois », « utilitaire »…), ou null sans site connu.
        public static string PageSite(string chemin)
        {
            return Site == null ? null : "https://" + Site + "/" + chemin;
        }
    }

    // Ce PC : un identifiant tiré au hasard au premier lancement, le pseudo Minecraft du joueur et la
    // phrase de son compte Cloudex (Compte.cs), secrète comme les codes.
    class Moi
    {
        public string Machine, Pseudo, Pc;
        public string PseudoPalworld;   // pris de Steam ou tapé pour Palworld : jamais présenté à un serveur Minecraft
        public string Lanceur;       // dernier pseudo lu dans le launcher (null : jamais lu)
        public string Quitte;        // empreinte du compte d'avant, tant que le site ne sait pas que ce PC l'a quitté (Canal.cs)
        public bool QuitteChange;    // ce compte d'avant n'est pas quitté mais remplacé (phrase changée) : le site le ferme pour tout le monde
        public string Graine;        // changement de phrase demandé, sa réponse pas encore reçue (Compte.cs) : repris avec la même
        public string Avant;         // empreinte de la phrase que celle-ci a remplacée : les permissions suivent
        public bool Distance;   // lancement à distance autorisé (Fenetre.cs)
        public List<string> AQuitter = new List<string>();   // phrases des comptes d'avant, tant que le cloud n'a pas confirmé le départ
        string phrase;
        // La phrase du compte dit aussi au Worker qui appelle (Droits.cs).
        public string Phrase { get { return phrase; } set { phrase = value; Nuage.Compte = Canal.Empreinte(value); Nuage.CompteAvant = Avant; } }

        public static Moi Charger()
        {
            var moi = new Moi();
            var d = Json.LirePrecieux(Chemins.Moi);
            if (d != null)
            {
                moi.Machine = Json.Texte(d, "machine");
                moi.Pseudo = Json.Texte(d, "pseudo");
                moi.Pc = Json.Texte(d, "pc");
                moi.Avant = Json.Texte(d, "avant");
                moi.Phrase = Json.Texte(d, "phrase");
                moi.Lanceur = Json.Texte(d, "lanceur");
                moi.PseudoPalworld = Json.Texte(d, "pseudoPalworld");
                moi.Quitte = Json.Texte(d, "quitte");
                moi.QuitteChange = Json.Vrai(d, "quitteChange");
                moi.Graine = Json.Texte(d, "graine");
                moi.Distance = Json.Vrai(d, "distance");
                moi.AQuitter = Json.Textes(d, "aQuitter");
            }
            // Ne vaut que pour ce PC et ce dossier : une copie donnée à un pote en tire un nouveau, sinon
            // elle passerait pour ce PC-ci. La phrase du compte ne la suit pas non plus.
            string ici = Empreinte();
            if (string.IsNullOrEmpty(moi.Machine) || moi.Pc != ici)
            {
                moi.Machine = Guid.NewGuid().ToString("N");
                moi.Pc = ici;
                moi.Avant = moi.Graine = moi.Phrase = moi.Lanceur = moi.Quitte = null;
                moi.Distance = false;
                moi.AQuitter.Clear();
                moi.Enregistrer();
            }
            return moi;
        }

        // Le pseudo suit le launcher quand celui-ci en change ; tapé à la main, il tient jusque-là. La première
        // lecture est seulement notée. Vrai : le pseudo vient de changer.
        public bool SuivreLanceur(string lu)
        {
            if (lu == null || lu == Lanceur) return false;
            bool suivre = Lanceur != null && Pseudo != lu;
            Lanceur = lu;
            if (suivre) Pseudo = lu;
            Enregistrer();
            return suivre;
        }

        // Le pseudo à donner à un serveur de ce jeu ; null s'il reste à trouver.
        public string PseudoPour(bool palworld)
        {
            string nom = palworld && !string.IsNullOrEmpty(PseudoPalworld) ? PseudoPalworld : Pseudo;
            return string.IsNullOrEmpty(nom) ? null : nom;
        }

        public void Nommer(string texte, bool palworld) { if (palworld) PseudoPalworld = texte; else Pseudo = texte; }

        // La phrase d'un autre groupe de ce PC, ou null : pas encore de compte, dossier copié d'un autre PC, ou phrase en train de changer.
        public static string PhraseDe(string dossier)
        {
            var d = Json.Lire(Path.Combine(dossier, "app", "moi.json"));
            return d == null || Json.Texte(d, "pc") != Empreinte() || Json.Texte(d, "graine") != null ? null : Json.Texte(d, "phrase");
        }

        // Ce PC à l'adresse MCP commune, le même dans tous ses groupes. Tiré au hasard et jamais dit à un cloud : qui le connaîtrait
        // lirait ses autres comptes, et Machine se voit dans /etat. Une copie du dossier sur un autre PC en donne un autre.
        public static string AppliCommune()
        {
            string f = Path.Combine(Chemins.Racine, "app", "commun.txt");
            if (!File.Exists(f))
            {
                var hasard = new byte[32];
                using (var r = RandomNumberGenerator.Create()) r.GetBytes(hasard);
                File.WriteAllText(f, BitConverter.ToString(hasard).Replace("-", ""));
            }
            string secret = File.ReadAllText(f).Trim();
            if (secret.Length != 64) { File.Delete(f); throw new IOException("app\\commun.txt illisible, refait au prochain essai"); }
            return Nuage.Sha(secret + "|" + Empreinte());
        }

        static string Empreinte()
        {
            string pc = null;
            try { pc = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string; }
            catch { }
            byte[] octets = Encoding.UTF8.GetBytes((pc ?? Environment.MachineName) + "|" + Chemins.Racine.ToLowerInvariant());
            return Nuage.Sha(octets).Substring(0, 16);
        }

        // Faux : rien n'a été écrit.
        public bool Enregistrer()
        {
            try { Json.Ecrire(Chemins.Moi, new Dictionary<string, object> { { "machine", Machine }, { "pseudo", Pseudo }, { "pseudoPalworld", PseudoPalworld }, { "pc", Pc }, { "phrase", Phrase }, { "lanceur", Lanceur }, { "quitte", Quitte }, { "quitteChange", QuitteChange }, { "graine", Graine }, { "avant", Avant },
                { "distance", Distance }, { "aQuitter", AQuitter.ToArray() } }); return true; }
            catch { return false; }
        }
    }

    // Le verrou n'est plus à nous : quelqu'un d'autre a repris le serveur entre-temps.
    class VerrouPerduException : Exception
    {
        public VerrouPerduException() : base("le serveur a été repris par quelqu'un d'autre") { }
    }

    // Le Worker ne reconnaît pas le code d'accès (changé par l'admin, ou faux).
    class AccesRefuseException : Exception
    {
        public AccesRefuseException() : base("l'invitation de ce serveur ne marche plus") { }
        protected AccesRefuseException(string message) : base(message) { }
    }

    // L'admin a supprimé le serveur de ce code : l'appli le retire de sa liste.
    class ServeurSupprimeException : AccesRefuseException
    {
        public readonly string Nom;
        public ServeurSupprimeException(string nom) : base("ce serveur a été supprimé par l'admin") { Nom = nom; }
    }

    // Un fichier du monde, ou sa liste, n'est plus dans R2 : réessayer n'y changera rien, « Réparer » si (Reparation.cs).
    class FichierAbsentException : Exception
    {
        public FichierAbsentException(string message) : base(message) { }
    }

    // La liste des serveurs (« registre ») ou tout le stockage (« seau ») a été effacé chez Cloudflare : aucun code
    // n'est plus reconnu, et aucun n'est faux.
    class CloudPerduException : Exception
    {
        public readonly string Quoi;
        public CloudPerduException(string quoi) : base(quoi == "seau" ? "le stockage Cloudflare des serveurs a été effacé" : "la liste des serveurs a été effacée chez Cloudflare") { Quoi = quoi; }
    }

    class ReponseNuage
    {
        public int Code;
        public string Brut;
        public Dictionary<string, object> Donnees;
        public bool Ok { get { return Code >= 200 && Code < 300; } }
    }

    // Cloudflare a répondu à la place du Worker : la demande n'y est jamais entrée.
    class PasEncoreException : Exception
    {
        public PasEncoreException() : base("ton cloud ne répond pas encore. S'il vient d'être installé, attends deux minutes et recommence") { }
    }

    // Le débit de la ligne dans un sens : octets passés pendant qu'au moins un gros transfert avance. Il ne sert qu'à choisir
    // entre moins d'octets et moins de calcul.
    class Debit
    {
        const int Gros = 256 << 10, Assez = 1 << 20;   // en dessous, les tampons de Windows feraient croire à une ligne rapide
        readonly long lente;   // octets par seconde
        readonly System.Diagnostics.Stopwatch chrono = new System.Diagnostics.Stopwatch();
        long octets;
        double ms;
        int enCours;
        public Debit(long lente) { this.lente = lente; }

        public class Passage : IDisposable
        {
            readonly Debit ligne;   // null : trop petit pour compter
            public Passage(Debit ligne) { this.ligne = ligne; }
            public void Octets(long n) { if (ligne != null) lock (ligne.chrono) ligne.octets += n; }
            public void Dispose() { if (ligne != null) ligne.Fin(); }
        }

        public Passage Suivre(long taille)
        {
            if (taille < Gros) return new Passage(null);
            lock (chrono) if (enCours++ == 0) chrono.Restart();
            return new Passage(this);
        }

        void Fin()
        {
            lock (chrono)
            {
                if (--enCours > 0) return;
                ms += chrono.Elapsed.TotalMilliseconds;
                while (octets > 8 << 20) { octets /= 2; ms /= 2; }   // la ligne de tout à l'heure compte de moins en moins
            }
        }

        // null : pas encore su.
        public bool? Lente
        {
            get
            {
                lock (chrono)
                {
                    double t = ms + (enCours > 0 ? chrono.Elapsed.TotalMilliseconds : 0);
                    return octets < Assez && t < 1000 ? (bool?)null : octets < lente * t / 1000;
                }
            }
        }
    }

    static class Nuage
    {
        // Chaque objet coûte au Worker un temps fixe, quelle que soit sa taille : c'est leur nombre à la fois
        // qui fait la durée d'un envoi (deux fois plus vite à 8 qu'à 4). Program.Main règle le nombre de
        // connexions en conséquence.
        public const int Transferts = 8;
        // Monde reçu d'avance (RecevoirDAvance) : personne n'attend, le reste du réseau passe avant.
        public const int TransfertsDAvance = 3;

        // Fichiers lus et compressés de front avant l'envoi : la moitié des cœurs au plus, le serveur et le
        // jeu tournent.
        public static readonly int Preparations = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));

        // En Ko, pour toute l'appli : .NET n'a pas de réglage par requête. Windows coupe une réponse d'erreur à 64 Ko, mono
        // jamais, et le 409 de /monde cite chaque fichier qui manque : 67 octets pièce, 100 000 au plus (MANIFESTE_FICHIERS).
        static Nuage() { HttpWebRequest.DefaultMaximumErrorResponseLength = 8192; }

        // Empreinte de la phrase du compte (X-Compte) : à qui sont les permissions. null : pas encore de compte.
        public static volatile string Compte, CompteAvant;

        // Le code d'accès désigne le serveur ; X-Salon ne sert plus qu'à demander l'appli (« appli »).
        // Sans code (installation d'avant les codes, ou admin), l'ancienne clé et le salon.
        // « appli » : toujours le cloud d'où vient ce programme (Groupes.UrlAppli). cloud : celui d'un autre groupe.
        static HttpWebRequest Requete(string methode, string chemin, string salon, int delai, string code = null, string cloud = null)
        {
            bool appli = salon == "appli";
            var req = (HttpWebRequest)WebRequest.Create((cloud ?? (appli ? Groupes.UrlAppli : Connexion.Url)) + chemin);
            req.Method = methode;
            req.UserAgent = "Cloudex/4";
            req.Timeout = delai;
            req.ReadWriteTimeout = delai;
            code = code ?? (appli ? Groupes.CodeAppli : Connexion.Code);
            string cle = cloud != null ? null : appli ? Groupes.CleAppli : Connexion.Cle;
            if (!string.IsNullOrEmpty(code)) req.Headers["X-Code"] = code;
            else if (!string.IsNullOrEmpty(cle)) req.Headers["X-Cle"] = cle;
            req.Headers["X-Salon"] = salon ?? Connexion.Salon;
            return req;
        }

        // Un Worker neuf n'est servi partout qu'au bout de deux minutes au plus (erreur 1042 dans la documentation de
        // Cloudflare) : après une première bonne réponse, certaines tombent encore à côté. Jusque-là, on les refait.
        public static DateTime NeufJusqua;
        public static int PauseNeuf = 500;

        public static ReponseNuage Appeler(string methode, string chemin, object corps = null,
            string salon = null, string admin = null, int delai = 20000, string code = null, string cloud = null)
        {
            while (true)
            {
                try { return Appeler1(methode, chemin, corps, salon, admin, delai, code, cloud); }
                catch (PasEncoreException) { if (DateTime.UtcNow > NeufJusqua) throw; }
                Thread.Sleep(PauseNeuf);
            }
        }

        static ReponseNuage Appeler1(string methode, string chemin, object corps, string salon, string admin, int delai, string code, string cloud)
        {
            var req = Requete(methode, chemin, salon, delai, code, cloud);
            // La clé d'admin et le compte d'ici : jamais dans un autre cloud.
            bool ici = cloud == null && (salon != "appli" || Chemins.Groupe == null);
            if (ici && admin == null && req.Headers["X-Code"] != null) admin = Admin.Cle;   // il a toutes les permissions du serveur
            if (admin != null)
            {
                req.Headers["X-Admin"] = admin;
                req.Headers["X-Pc"] = Uri.EscapeDataString(Environment.MachineName);   // « PC administrateurs », sur le site
            }
            string compte = ici ? Compte : null, avant = CompteAvant;
            if (compte != null) req.Headers["X-Compte"] = compte;
            if (compte != null && avant != null) req.Headers["X-Compte-Avant"] = avant;
            if (corps != null)
            {
                byte[] donnees = Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(corps));
                req.ContentType = "application/json";
                req.ContentLength = donnees.Length;
                using (var flux = req.GetRequestStream()) flux.Write(donnees, 0, donnees.Length);
            }
            return Lire(req, cloud == null ? ReponseMax : 1 << 20);
        }

        const int ReponseMax = 256 << 20;   // la liste des fichiers d'un très gros monde tient largement dedans

        // Une réponse trop longue, ou qui n'en finit pas, est coupée. secondes : pour toute la lecture (0 : sans limite).
        public static string LireTexte(Stream flux, int max, int secondes = 0)
        {
            var fin = DateTime.UtcNow.AddSeconds(secondes);
            var recu = new MemoryStream();
            var tampon = new byte[16384];
            int n;
            while ((n = flux.Read(tampon, 0, tampon.Length)) > 0)
            {
                if (recu.Length + n > max || (secondes > 0 && DateTime.UtcNow > fin)) throw new IOException("réponse trop longue");
                recu.Write(tampon, 0, n);
            }
            recu.Position = 0;
            using (var lecteur = new StreamReader(recu, Encoding.UTF8)) return lecteur.ReadToEnd();
        }

        // La réponse du Worker (JSON), y compris pour un code d'erreur.
        public static ReponseNuage Lire(HttpWebRequest req, int max = ReponseMax, int secondes = 0)
        {
            HttpWebResponse rep;
            try { rep = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                rep = (HttpWebResponse)ex.Response;
            }
            using (rep)
            using (var flux = rep.GetResponseStream())
                return Comprendre((int)rep.StatusCode, LireTexte(flux, max, secondes));
        }

        static ReponseNuage Comprendre(int statut, string brut)
        {
            // 1104 : vu sur un Worker neuf, au milieu des 1042.
            if (Regex.IsMatch(brut, @"^\s*error code: (1042|1104)\s*$")) throw new PasEncoreException();
            var reponse = new ReponseNuage { Code = statut, Brut = brut };
            try { reponse.Donnees = Json.Serialiseur.DeserializeObject(reponse.Brut) as Dictionary<string, object>; }
            catch { }
            if (reponse.Donnees == null) reponse.Donnees = new Dictionary<string, object>();
            if (reponse.Code == 401 && Json.Texte(reponse.Donnees, "erreur") == "supprime")
                throw new ServeurSupprimeException(Json.Texte(reponse.Donnees, "nom"));
            if (reponse.Code == 401) throw new AccesRefuseException();
            string perdu = reponse.Code == 503 ? Json.Texte(reponse.Donnees, "erreur") : null;
            if (perdu == "registre" || perdu == "seau") throw new CloudPerduException(perdu);
            if (reponse.Code >= 500) throw new Exception("le cloud répond une erreur " + reponse.Code);
            return reponse;
        }

        // Même appel, en IPv4 ou en IPv6 au choix : le Worker voit alors l'adresse de ce PC par où les
        // joueurs arriveraient (HttpWebRequest prend celle qu'il veut). null : ce PC n'a pas cette famille.
        public static ReponseNuage AppelerPar(AddressFamily famille, string methode, string chemin, object corps, int delai, string code = null)
        {
            var u = new Uri(Connexion.Url + chemin);
            IPAddress ip = Dns.GetHostAddresses(u.DnsSafeHost).FirstOrDefault(a => a.AddressFamily == famille);
            if (ip == null) return null;
            using (var client = new TcpClient(famille))
            {
                try
                {
                    var connexion = client.BeginConnect(ip, u.Port, null, null);
                    if (!connexion.AsyncWaitHandle.WaitOne(5000)) return null;
                    client.EndConnect(connexion);
                }
                catch (SocketException) { return null; }   // pas de route dans cette famille
                client.ReceiveTimeout = client.SendTimeout = delai;
                Stream flux = client.GetStream();
                if (u.Scheme == "https")
                {
                    var tls = new System.Net.Security.SslStream(flux);
                    tls.AuthenticateAsClient(u.DnsSafeHost, null, System.Security.Authentication.SslProtocols.Tls12, false);
                    flux = tls;
                }
                byte[] donnees = corps == null ? new byte[0] : Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(corps));
                code = code ?? Connexion.Code;
                string tete = methode + " " + u.PathAndQuery + " HTTP/1.1\r\nHost: " + u.Authority + "\r\nUser-Agent: Cloudex/4\r\nConnection: close\r\n" +
                    (string.IsNullOrEmpty(code) ? "" : "X-Code: " + code + "\r\n") + (Compte == null ? "" : "X-Compte: " + Compte + "\r\n") + "X-Salon: " + Connexion.Salon + "\r\n" +
                    "Content-Type: application/json\r\nContent-Length: " + donnees.Length + "\r\n\r\n";
                byte[] envoi = Encoding.ASCII.GetBytes(tete).Concat(donnees).ToArray();
                flux.Write(envoi, 0, envoi.Length);
                flux.Flush();
                var recu = new MemoryStream();
                var tampon = new byte[8192];
                int lu;
                while (recu.Length < 1 << 20 && (lu = flux.Read(tampon, 0, tampon.Length)) > 0) recu.Write(tampon, 0, lu);
                return LireHttp(recu.ToArray());
            }
        }

        // Réponse HTTP/1.1 entière (corps en morceaux ou non).
        static ReponseNuage LireHttp(byte[] octets)
        {
            string latin = Encoding.GetEncoding(28591).GetString(octets);   // un caractère par octet
            int fin = latin.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            var statut = System.Text.RegularExpressions.Regex.Match(latin, "^HTTP/1\\.[01] ([0-9]{3})");
            if (fin < 0 || !statut.Success) throw new IOException("réponse du cloud illisible");
            string corps = latin.Substring(fin + 4);
            if (latin.Substring(0, fin).IndexOf("\r\ntransfer-encoding: chunked", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var entier = new StringBuilder();
                int i = 0;
                while (true)
                {
                    int ligne = corps.IndexOf("\r\n", i, StringComparison.Ordinal);
                    if (ligne < 0) throw new IOException("réponse du cloud coupée");
                    int taille = Convert.ToInt32(corps.Substring(i, ligne - i).Split(';')[0].Trim(), 16);
                    if (taille == 0) break;
                    if (ligne + 2 + taille > corps.Length) throw new IOException("réponse du cloud coupée");
                    entier.Append(corps, ligne + 2, taille);
                    i = ligne + 2 + taille + 2;
                }
                corps = entier.ToString();
            }
            return Comprendre(int.Parse(statut.Groups[1].Value), Encoding.UTF8.GetString(Encoding.GetEncoding(28591).GetBytes(corps)));
        }

        // Durées en ms ; pas « const » : essai-reception.cs les raccourcit.
        static int Patience = 180000, Silence = 20000, SilenceLent = 90000, Insister = 60000;
        static int[] pauses = { 2000, 5000, 12000 };

        // Ni câble ni Wi-Fi : aucune carte n'a de passerelle. GetIsNetworkAvailable compterait celles de VirtualBox ou Hyper-V.
        static Func<bool> SansReseau = () =>
        {
            try { return !NetworkInterface.GetAllNetworkInterfaces().Any(i => i.OperationalStatus == OperationalStatus.Up && i.GetIPProperties().GatewayAddresses.Count > 0); }
            catch (NetworkInformationException) { return true; }   // une carte s'en va pendant la question
        };

        // Réessaie une opération réseau qui a échoué (coupure, délai dépassé…). « insister » : quand le cloud est
        // injoignable, durée (ms) après le premier échec où l'on essaie encore, sauf si ce PC n'a plus de réseau du tout.
        // Une erreur que le cloud répond garde ses quatre essais.
        public static void Reessayer(Action action, int insister = 0, CancellationToken annulation = default(CancellationToken))
        {
            Stopwatch panne = null;
            for (int essai = 0; ; essai++)
            {
                try { action(); return; }
                catch (WebException ex)
                {
                    var rep = ex.Response as HttpWebResponse;
                    bool neuf = rep != null && (int)rep.StatusCode == 404 && DateTime.UtcNow < NeufJusqua;
                    if (rep != null && !neuf && (int)rep.StatusCode < 500 && (int)rep.StatusCode != 408 && (int)rep.StatusCode != 429) throw;
                    if (panne == null) panne = Stopwatch.StartNew();
                    if (essai >= pauses.Length && (rep != null || panne.ElapsedMilliseconds >= insister || SansReseau())) throw;
                }
                catch (IOException)
                {
                    if (panne == null) panne = Stopwatch.StartNew();
                    if (essai >= pauses.Length) throw;
                }
                annulation.WaitHandle.WaitOne(pauses[Math.Min(essai, pauses.Length - 1)]);
            }
        }

        // Le GZipStream de .NET Framework n'écrit rien pour un fichier vide, et le Worker refuse un gzip de 0
        // octet : on envoie ce gzip vide complet.
        static readonly byte[] GzipVide = { 0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0x0b, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        // Le corps d'un objet part par blocs : ReadWriteTimeout vaut alors pour chaque bloc (un envoi
        // qui n'avance plus du tout est coupé au bout d'une minute), pas pour l'objet entier.
        const int BlocEnvoi = 64 * 1024;
        const int DelaiBloc = 60000;

        // Trois minutes, plus le temps d'envoyer à 8 Ko/s, une heure au plus : à délai fixe, un gros fichier
        // de région ne passait jamais sur une ligne lente.
        public static int DelaiEnvoi(long taille)
        {
            return (int)Math.Min(3600000L, 180000L + taille / 8);
        }

        public static void EnvoyerObjet(string hash, string fichierGz, string salon, string admin)
        {
            byte[] gz = File.ReadAllBytes(fichierGz);
            if (gz.Length == 0) gz = GzipVide;
            string sha = Sha(gz);
            Reessayer(() =>
            {
                int delai = DelaiEnvoi(gz.Length);
                var depuis = System.Diagnostics.Stopwatch.StartNew();
                var req = Requete("PUT", "/objet/" + hash, salon, delai);
                req.ReadWriteTimeout = DelaiBloc;
                if (admin != null) req.Headers["X-Admin"] = admin;
                req.Headers["X-Sha256-Gz"] = sha;
                req.ContentType = "application/gzip";
                req.ContentLength = gz.Length;
                req.AllowWriteStreamBuffering = false;
                using (var flux = req.GetRequestStream())
                using (var passage = Montant.Suivre(gz.Length))
                    for (int fait = 0, bloc; fait < gz.Length; fait += bloc)
                    {
                        bloc = Math.Min(Cadence.Bloc, gz.Length - fait);
                        // Sous Windows, ce délai compte aussi l'écriture du corps : à la moitié, l'envoi reprend toute la ligne pour finir à temps.
                        if (depuis.ElapsedMilliseconds < delai / 2) Cadence.Attendre(bloc);
                        flux.Write(gz, fait, bloc);
                        passage.Octets(bloc);
                    }
                using (req.GetResponse()) { }
            });
        }

        // Un envoi qui prend toute la ligne montante fait attendre le jeu derrière lui dans la box. Tant que Joueurs n'est
        // pas 0, il laisse au jeu 30 % de ce que la ligne vient de donner, et au moins Reserve par joueur ; débit pas encore connu : pas de limite.
        public static class Cadence
        {
            public static volatile Func<int> Joueurs = () => 0;
            const double Reserve = 200000, Plancher = 50000;   // octets par seconde : ce que prend un joueur qui explore, et le moins que l'envoi garde (ou 20 %)
            const double Pause = 3;     // secondes sans rien écrire au début de la limite : ce qui attend déjà dans la box finit de partir
            const double Fenetre = 5;   // secondes. Trois avant de limiter ; la première ne compte pas, elle remplit les tampons de Windows.
            static readonly System.Diagnostics.Stopwatch horloge = System.Diagnostics.Stopwatch.StartNew();
            static readonly object verrou = new object();
            static double debut = -1, octets, debit, libre;   // debit : le meilleur vu sans limite, en octets par seconde
            static bool limitee;
            static int fenetres;

            public static int Bloc { get { return Joueurs() > 0 ? 16 * 1024 : BlocEnvoi; } }

            public static void Attendre(int bloc)
            {
                double attente = 0;
                int joueurs = Joueurs();
                bool menager = joueurs > 0;
                lock (verrou)
                {
                    double t = horloge.Elapsed.TotalSeconds, duree = t - debut;
                    if (debut < 0 || duree > 2 * Fenetre) { debut = t; octets = 0; fenetres = 0; }
                    else if (duree >= Fenetre)
                    {
                        if (fenetres++ > 0 && !limitee) debit = Math.Max(debit, octets / duree);
                        debut = t; octets = 0; limitee = false;
                    }
                    menager &= debit > 0 && fenetres > 2;
                    limitee |= menager;
                    octets += bloc;
                    if (!menager) libre = 0;
                    else
                    {
                        if (libre == 0) libre = t + Pause;
                        attente = Math.Max(0, libre - t);
                        libre = Math.Max(libre, t) + bloc / Math.Max(debit - Math.Max(0.3 * debit, joueurs * Reserve), Math.Max(0.2 * debit, Plancher));
                    }
                }
                if (attente > 0) Thread.Sleep((int)(attente * 1000));
            }

            // Un autre envoi, peut-être sur une autre ligne : débit à remesurer.
            public static void Oublier() { lock (verrou) { debut = -1; debit = libre = 0; } }
        }

        static void EcrireCorps(HttpWebRequest req, byte[] corps)
        {
            req.AllowWriteStreamBuffering = false;
            using (var flux = req.GetRequestStream())
            using (var passage = Montant.Suivre(corps.Length))
                for (int fait = 0; fait < corps.Length; fait += BlocEnvoi)
                {
                    int n = Math.Min(BlocEnvoi, corps.Length - fait);
                    flux.Write(corps, fait, n);
                    passage.Octets(n);
                }
        }

        // Au-delà, refaire une région au Worker (et ici, à la réception) prend plus de temps que ses octets.
        static readonly Debit Montant = new Debit(12000000 / 8), Descendant = new Debit(40000000 / 8);
        static volatile bool tronconsAbsents;   // Worker d'avant cette route : plus d'essai jusqu'à la fermeture
        public static int TronconsRefuses { get { return tronconsRefuses; } }
        static int tronconsRefuses, refusDeSuite;   // région refaite fausse, Worker à bout ou muet : après trois de suite, plus d'essai non plus
        static void NoterTroncons(bool bons) { if (bons) refusDeSuite = 0; else { Interlocked.Increment(ref tronconsRefuses); Interlocked.Increment(ref refusDeSuite); } }
        const int RefusTroncons = 3, MoinsTroncons = 64 << 10;
        static bool TronconsUtiles(Debit ligne) { return !tronconsAbsents && refusDeSuite < RefusTroncons && ligne.Lente == true; }
        public static bool GarderRegions { get { return TronconsUtiles(Montant); } }

        // Envoi d'une région par la différence de ses tronçons avec « ancien », la version « base_ » que le cloud a
        // (Regions.PourTrajet) : bien moins d'octets que ses secteurs. Le Worker vérifie le sha256 de la région refaite ; faux s'il ne
        // l'a pas prise, ou si elle n'y gagne rien.
        public static bool EnvoyerTroncons(string hash, string base_, string ancien, string fichier, out long envoyes)
        {
            envoyes = 0;
            if (!TronconsUtiles(Montant) || !File.Exists(ancien)) return false;
            byte[] corps;
            long taille;
            calculs.Wait();
            var priorite = Thread.CurrentThread.Priority;
            try
            {
                byte[] vieux = File.ReadAllBytes(ancien), neuf = File.ReadAllBytes(fichier);
                taille = neuf.Length;
                if (OctetsChanges(vieux, neuf) < MoinsTroncons) return false;
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;   // le jeu tourne
                corps = Regions.PourTrajet(vieux, neuf);
                if (corps == null) return false;
            }
            catch (Exception) { return false; }
            finally
            {
                Thread.CurrentThread.Priority = priorite;
                calculs.Release();
            }
            // Le Worker n'en refait qu'une à la fois, sans aucune autre à côté.
            lock (uneSeule) { differences.Wait(); differences.Wait(); }
            try
            {
                if (!TronconsUtiles(Montant)) return false;   // les régions d'avant, pendant l'attente, ont été refusées
                envoyes = corps.Length;
                var r = Difference("PUT", "troncons", hash, base_, taille, corps);
                if (r.Code != 404 && r.Code != 429) NoterTroncons(r.Ok);
                return r.Ok;
            }
            catch (Exception) { NoterTroncons(false); return false; }
            finally { differences.Release(2); }
        }
        static readonly SemaphoreSlim calculs = new SemaphoreSlim(2);   // une région tient 40 Mo le temps du calcul
        static readonly object uneSeule = new object();

        static long OctetsChanges(byte[] vieux, byte[] neuf)
        {
            long n = 0;
            for (int p = 0; p < neuf.Length; p += Secteur)
            {
                int k = p, fin = Math.Min(p + Secteur, neuf.Length);
                if (fin <= vieux.Length) while (k < fin && vieux[k] == neuf[k]) k++;
                if (k < fin) n += Secteur;
            }
            return n;
        }

        // Une région dont ce PC a une autre version (« fichier », de sha256 « base_ ») : par la différence de leurs tronçons si la ligne
        // est lente, sinon entière. La première part entière pour connaître la ligne, et les autres l'attendent AttenteLigne au plus.
        const int RegionTroncons = 1 << 20, AttenteLigne = 3000;
        static int ligneEssayee;   // 1 : en cours, 2 : une région est arrivée, plus rien n'attend
        public static void RecupererRegion(string hash, string base_, string relatif, string fichier, string destination, long taille, CancellationToken annulation, bool insister)
        {
            if (taille >= RegionTroncons && taille <= Regions.TailleTrajet && !tronconsAbsents && refusDeSuite < RefusTroncons && Descendant.Lente != false)
            {
                if (Descendant.Lente == null && Interlocked.CompareExchange(ref ligneEssayee, 1, 0) == 0)
                    using (var arret = CancellationTokenSource.CreateLinkedTokenSource(annulation))
                    using (new Timer(x => { if (Descendant.Lente == true) try { arret.Cancel(); } catch (ObjectDisposedException) { } }, null, 250, 250))
                    {
                        int fin = 0;   // annulée ou ratée : la suivante essaiera la ligne
                        try { RecupererObjet(hash, destination, null, taille, arret.Token, insister); fin = 2; return; }
                        catch (OperationCanceledException) { annulation.ThrowIfCancellationRequested(); }
                        finally { Volatile.Write(ref ligneEssayee, fin); }
                    }
                for (int t = 0; t < AttenteLigne && Descendant.Lente == null && Volatile.Read(ref ligneEssayee) == 1; t += 50)
                    if (annulation.WaitHandle.WaitOne(50)) annulation.ThrowIfCancellationRequested();
                if (TronconsUtiles(Descendant) && RecupererTroncons(hash, base_, relatif, fichier, destination, taille, annulation)) return;
                annulation.ThrowIfCancellationRequested();
            }
            RecupererObjet(hash, destination, null, taille, annulation, insister);
        }

        // Faux, et rien d'écrit, si le Worker ne donne pas la différence ou si la région refaite n'a pas le bon sha256.
        static readonly SemaphoreSlim receptionsTroncons = new SemaphoreSlim(1);   // comme le Worker (mémoire)
        static bool RecupererTroncons(string hash, string base_, string relatif, string fichier, string destination, long taille, CancellationToken annulation)
        {
            string temporaire = destination + ".telechargement";
            byte[] difference = null;
            receptionsTroncons.Wait(annulation);
            try
            {
                if (!TronconsUtiles(Descendant)) return false;
                for (int essai = 1; difference == null; essai++)
                {
                    var req = Requete("GET", "/objet/" + hash + "/troncons", null, 60000);
                    req.Headers["X-Base"] = base_;
                    try
                    {
                        using (annulation.Register(() => { try { req.Abort(); } catch { } }))
                        using (var rep = req.GetResponse())
                        using (var flux = rep.GetResponseStream()) difference = Flux.Lire(flux, taille + MargeTaille);
                    }
                    catch (WebException ex)
                    {
                        var rep = ex.Response as HttpWebResponse;
                        if (rep == null || (int)rep.StatusCode >= 500) { if (!annulation.IsCancellationRequested) NoterTroncons(false); return false; }
                        string texte;
                        using (var l = new StreamReader(rep.GetResponseStream(), Encoding.UTF8)) texte = l.ReadToEnd();
                        if (rep.StatusCode == HttpStatusCode.NotFound && texte.Contains("\"route\"")) tronconsAbsents = true;
                        if ((int)rep.StatusCode != 429 || essai >= 4 || annulation.WaitHandle.WaitOne(500 * essai)) return false;
                    }
                }
            }
            catch (Exception) { if (!annulation.IsCancellationRequested) NoterTroncons(false); return false; }   // corps coupé
            finally { receptionsTroncons.Release(); }
            bool bonne = false;
            calculs.Wait(annulation);
            try
            {
                byte[] region = Regions.Appliquer(Completer(relatif, LireFichier(fichier)), difference, true);
                bonne = Sha(region) == hash;
                NoterTroncons(bonne);
                if (!bonne) return false;
                File.WriteAllBytes(temporaire, region);
                Remplacer(temporaire, destination);
                return true;
            }
            catch (Exception)
            {
                if (!bonne) NoterTroncons(false);   // la réponse n'est pas une différence
                try { File.Delete(temporaire); }
                catch { }
                return false;
            }
            finally { calculs.Release(); }
        }

        // Envoi par différence d'une région (routeDifference dans le Worker) : seuls les secteurs de 4 Kio qui ont
        // changé partent, et le Worker vérifie le sha256 du fichier refait. Il ne dit lesquels que si ce PC n'a plus les
        // empreintes de la version d'avant. Faux s'il ne l'a pas pris : le fichier part alors en entier.
        public const int Secteur = 4096;
        const int DifferenceMax = 16 << 20;   // DIFFERENCE_MAX du Worker : au-delà, il refuse
        const int Empreinte = 8;   // octets gardés du sha256 de chaque secteur
        static volatile bool differenceAbsente;   // Worker d'avant cette route : plus d'essai jusqu'à la fermeture
        // Deux à la fois, comme le Worker (mémoire) ; les autres transferts continuent pendant ce temps.
        static readonly SemaphoreSlim differences = new SemaphoreSlim(2);
        // sha256 d'une région déjà passée ici → empreintes de ses secteurs, 20 Ko au plus chacune.
        static readonly Dictionary<string, byte[]> empreintesConnues = new Dictionary<string, byte[]>();
        const int EmpreintesGardees = 1000;

        static List<int> SecteursChanges(byte[] avant, byte[] apres)
        {
            var changes = new List<int>();
            for (int p = 0; p < apres.Length; p += Empreinte)
            {
                int k = 0;
                while (k < Empreinte && p + k < avant.Length && avant[p + k] == apres[p + k]) k++;
                if (k < Empreinte) changes.Add(p / Empreinte);
            }
            return changes;
        }

        // « envoyes » : octets partis (empreintes et secteurs), pour le journal.
        public static bool EnvoyerDifference(string hash, string base_, string fichier, out long envoyes)
        {
            envoyes = 0;
            if (differenceAbsente) return false;
            differences.Wait();
            try
            {
                if (new FileInfo(fichier).Length > DifferenceMax) return false;
                byte[] contenu = File.ReadAllBytes(fichier);
                int n = (contenu.Length + Secteur - 1) / Secteur;
                var empreintes = new byte[n * Empreinte];
                using (var sha = SHA256.Create())
                    for (int i = 0; i < n; i++)
                        Buffer.BlockCopy(sha.ComputeHash(contenu, i * Secteur, Math.Min(Secteur, contenu.Length - i * Secteur)), 0, empreintes, i * Empreinte, Empreinte);
                byte[] avant;
                lock (empreintesConnues)
                {
                    empreintesConnues.TryGetValue(base_, out avant);
                    if (empreintesConnues.Count >= EmpreintesGardees) empreintesConnues.Clear();
                    empreintesConnues[hash] = empreintes;
                }
                ReponseNuage r;
                List<int> manquants;
                if (avant != null) manquants = SecteursChanges(avant, empreintes);
                else
                {
                    envoyes = empreintes.Length;
                    r = Difference("POST", "difference", hash, base_, contenu.Length, empreintes);
                    if (!r.Ok) return false;
                    if (Json.Vrai(r.Donnees, "deja")) return true;
                    manquants = new List<int>();
                    foreach (var t in Json.Textes(r.Donnees, "manquants"))
                    {
                        int i;
                        if (!int.TryParse(t, out i) || i < 0 || i >= n || (manquants.Count > 0 && i <= manquants[manquants.Count - 1])) return false;
                        manquants.Add(i);
                    }
                }
                // Plus des trois quarts du fichier à envoyer : autant l'envoyer entier.
                if (manquants.Count * 4L > n * 3L) return false;
                // Nombre de secteurs, leurs numéros (entiers de 4 octets, gros-boutistes), puis leurs octets.
                var tete = new byte[4 + 4 * manquants.Count];
                for (int k = -1; k < manquants.Count; k++)
                {
                    int v = k < 0 ? manquants.Count : manquants[k], p = 4 + 4 * k;
                    tete[p] = (byte)(v >> 24); tete[p + 1] = (byte)(v >> 16); tete[p + 2] = (byte)(v >> 8); tete[p + 3] = (byte)v;
                }
                byte[] corps;
                using (var memoire = new MemoryStream())
                {
                    using (var gz = new GZipStream(memoire, CompressionLevel.Fastest, true))
                    {
                        gz.Write(tete, 0, tete.Length);
                        foreach (int i in manquants) gz.Write(contenu, i * Secteur, Math.Min(Secteur, contenu.Length - i * Secteur));
                    }
                    corps = memoire.ToArray();
                }
                envoyes += corps.Length;
                r = Difference("PUT", "difference", hash, base_, contenu.Length, corps);
                if (r.Ok) lock (empreintesConnues) empreintesConnues.Remove(base_);
                return r.Ok;
            }
            catch (Exception) { return false; }
            finally { differences.Release(); }
        }

        // Le Worker refuse quand il refait déjà deux fichiers (429, « occupe ») : nouvel essai un peu plus tard.
        static ReponseNuage Difference(string methode, string route, string hash, string base_, long taille, byte[] corps)
        {
            for (int essai = 1; ; essai++)
            {
                var r = Difference1(methode, route, hash, base_, taille, corps);
                if (r.Code == 404 && Json.Texte(r.Donnees, "erreur") == "route") { if (route == "troncons") tronconsAbsents = true; else differenceAbsente = true; }
                if (r.Code != 429 || essai >= 4) return r;
                Thread.Sleep(500 * essai);
            }
        }

        static ReponseNuage Difference1(string methode, string route, string hash, string base_, long taille, byte[] corps)
        {
            // Un Worker muet ne retient les tronçons qu'une minute par essai.
            var req = Requete(methode, "/objet/" + hash + "/" + route, null, DelaiEnvoi(corps.Length) - (route == "troncons" ? 120000 : 0));
            req.ReadWriteTimeout = DelaiBloc;
            req.Headers["X-Base"] = base_;
            req.Headers["X-Taille"] = taille.ToString();
            req.ContentType = "application/octet-stream";
            req.ContentLength = corps.Length;
            EcrireCorps(req, corps);
            return Lire(req);
        }

        // Un fichier du serveur affiché vient de manquer dans R2 : la fenêtre va compter ce qui manque.
        public static Action Absent = () => { };

        // « taille » : celle du manifeste (-1 : pas vérifiée). Une région d'avant y est notée sans les zéros qui la
        // complètent : la marge en tient compte.
        const long MargeTaille = 64 << 10;

        // Télécharge un fichier et vérifie son sha256 avant de le mettre en place. « annulation » : le coupe en route ; ce qui
        // est à moitié reçu (« .telechargement ») est effacé, « destination » pas touchée. « insister » : attendre la fin
        // d'une panne d'une minute ; jamais pour ce dont on peut se passer.
        public static void RecupererObjet(string hash, string destination, string salon, long taille = -1, CancellationToken annulation = default(CancellationToken), bool insister = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporaire = destination + ".telechargement", recu = null;
            try
            {
                Reessayer(() =>
                {
                    annulation.ThrowIfCancellationRequested();
                    try { recu = RecevoirObjet(hash, temporaire, salon, annulation, taille < 0 ? long.MaxValue : taille + MargeTaille); }
                    catch (Exception)
                    {
                        // Requête coupée par l'annulation : pas de nouvel essai (Reessayer attendrait).
                        if (annulation.IsCancellationRequested) throw new OperationCanceledException(annulation);
                        throw;
                    }
                }, insister ? Insister : 0, annulation);
            }
            catch (OperationCanceledException)
            {
                try { File.Delete(temporaire); }
                catch { }
                throw;
            }
            Remplacer(recu, destination);
        }

        // Une connexion peut mourir sans le dire (Wi-Fi, box) ou se taire sur une ligne lente. Muette, elle garde sa
        // Patience, et une autre demande aussi le fichier, puis s'efface si elle reprend ; bien plus tard si le reste
        // arrive au compte-gouttes : elle lui prendrait du débit. Rend le fichier arrivé.
        const int OctetsParMsRapide = 100;
        static long octets;   // reçus par toutes les connexions
        static string RecevoirObjet(string hash, string temporaire, string salon, CancellationToken annulation, long maxi)
        {
            string autre = temporaire + ".telechargement";
            int vu = Environment.TickCount, silence = Silence, tour = Silence / 2 + 50;   // un peu plus : TickCount avance par crans
            bool fini = false, arrive = false;
            var verrou = new object();
            Task secours = null;
            long avant = Interlocked.Read(ref octets);
            using (var premiere = CancellationTokenSource.CreateLinkedTokenSource(annulation))
            using (var seconde = CancellationTokenSource.CreateLinkedTokenSource(annulation))
            using (new Timer(o =>
            {
                lock (verrou)
                {
                    long recus = Interlocked.Read(ref octets) - avant;
                    avant += recus;
                    bool lente = recus > 0 && recus < tour * OctetsParMsRapide;
                    if (fini || (secours != null && !secours.IsCompleted) || Environment.TickCount - Volatile.Read(ref vu) < (lente ? SilenceLent : Silence)) return;
                    secours = Task.Factory.StartNew(() =>
                    {
                        int depart = Environment.TickCount;
                        try
                        {
                            RecevoirPar(hash, autre, salon, silence, seconde.Token, maxi, () => { if (Volatile.Read(ref vu) - depart > 0) throw new OperationCanceledException(); });
                            lock (verrou) if (!fini) { arrive = true; premiere.Cancel(); }
                        }
                        catch (Exception) { if (Environment.TickCount - depart >= silence) silence *= 2; }
                        if (!arrive) try { File.Delete(autre); } catch { }
                    }, TaskCreationOptions.LongRunning);
                }
            }, null, tour, tour))
            {
                try { RecevoirPar(hash, temporaire, salon, Patience, premiere.Token, maxi, () => Volatile.Write(ref vu, Environment.TickCount)); }
                catch (Exception) { lock (verrou) if (!arrive) { fini = true; throw; } }
                finally
                {
                    lock (verrou) fini = true;
                    seconde.Cancel();
                    if (secours != null) secours.Wait(1000);   // il tient peut-être encore son fichier
                }
            }
            if (!arrive) return temporaire;
            try { File.Delete(temporaire); }
            catch { }
            return autre;
        }

        // « recoit » : appelé à la réponse, puis à chaque morceau.
        static void RecevoirPar(string hash, string temporaire, string salon, int silence, CancellationToken annulation, long maxi, Action recoit)
        {
            var req = Requete("GET", "/objet/" + hash, salon, silence);
            using (annulation.Register(() => { try { req.Abort(); } catch { } }))
            using (var rep = Repondre(req, salon == null))
            {
                recoit();
                double part = maxi == long.MaxValue ? 0 : (double)rep.ContentLength / Math.Max(1, maxi - MargeTaille);   // octets du réseau par octet décompressé
                using (var passage = Descendant.Suivre(rep.ContentLength))
                    Deballer(rep.GetResponseStream(), hash, temporaire, annulation, maxi, n => { recoit(); Interlocked.Add(ref octets, n); passage.Octets((long)(n * part)); });
            }
        }

        // Décompresse un objet dans « temporaire » ; erreur si le contenu n'a pas cette empreinte.
        public static void Deballer(Stream source, string hash, string temporaire, CancellationToken annulation, long maxi, Action<int> recoit = null)
        {
            string obtenu;
            using (var gz = new GZipStream(source, CompressionMode.Decompress))
            using (var sortie = new FileStream(temporaire, FileMode.Create, FileAccess.Write))
            using (var sha = SHA256.Create())
            {
                using (var crypto = new CryptoStream(sortie, sha, CryptoStreamMode.Write))
                {
                    var tampon = new byte[8192];   // GZipStream ne rend la main que plein : plus grand, une ligne lente a l'air muette
                    int n;
                    long recu = 0;
                    while ((n = gz.Read(tampon, 0, tampon.Length)) > 0)
                    {
                        annulation.ThrowIfCancellationRequested();
                        if (recoit != null) recoit(n);
                        if ((recu += n) > maxi) throw new InvalidDataException("un fichier du cloud est plus gros que prévu");
                        crypto.Write(tampon, 0, n);
                    }
                }
                obtenu = Hex(sha.Hash);
            }
            if (obtenu != hash) throw new IOException("fichier abîmé pendant le téléchargement");
        }

        static WebResponse Repondre(HttpWebRequest req, bool duMonde)
        {
            try { return req.GetResponse(); }
            catch (WebException ex)
            {
                var rep = ex.Response as HttpWebResponse;
                if (rep == null || rep.StatusCode != HttpStatusCode.NotFound) throw;
                rep.Close();
            }
            if (duMonde) Absent();
            throw new FichierAbsentException("il manque un fichier dans le cloud");
        }

        // Met un fichier en place. Si l'ancien est utilisé (l'exe ou une DLL de l'appli qui tourne),
        // Windows refuse de le supprimer mais accepte de le renommer : il part en « .ancien ».
        // Si le nouveau ne prend pas sa place (un antivirus le tient, par exemple), l'ancien y
        // retourne : mieux vaut la version d'avant que plus de fichier du tout (sans l'exe, l'appli
        // ne se relance plus, et MajAppli.Nettoyer efface les « .ancien » au lancement suivant).
        public static void Remplacer(string source, string destination)
        {
            Remplacer(source, destination, File.Delete, File.Move);
        }

        // Le même, avec ses deux gestes en paramètres : l'essai (tests/essai-remplacer.cs) peut ainsi
        // jouer un fichier utilisé ou un déplacement refusé sans Windows.
        public static void Remplacer(string source, string destination, Action<string> supprimer, Action<string, string> deplacer)
        {
            string ancien = null;
            if (File.Exists(destination))
            {
                File.SetAttributes(destination, FileAttributes.Normal);
                try { supprimer(destination); }
                catch (Exception)
                {
                    ancien = destination + "." + DateTime.Now.Ticks + ".ancien";
                    deplacer(destination, ancien);
                }
            }
            try { deplacer(source, destination); }
            catch (Exception)
            {
                if (ancien != null && !File.Exists(destination))
                {
                    try { deplacer(ancien, destination); }
                    catch (Exception) { }
                }
                throw;
            }
        }

        public static string Hex(byte[] octets)
        {
            var sb = new StringBuilder(octets.Length * 2);
            foreach (byte b in octets) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static string Sha(byte[] contenu)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(contenu));
        }

        public static string Sha(string texte) { return Sha(Encoding.UTF8.GetBytes(texte)); }

        public static void Compresser(string gz, byte[] contenu)
        {
            using (var sortie = new FileStream(gz, FileMode.Create, FileAccess.Write))
            using (var compression = new GZipStream(sortie, CompressionLevel.Fastest))
                compression.Write(contenu, 0, contenu.Length);
        }

        // Même quand le serveur tient le fichier ouvert.
        public static byte[] LireFichier(string chemin)
        {
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var memoire = new MemoryStream())
            {
                flux.CopyTo(memoire);
                return memoire.ToArray();
            }
        }

        public static string HacherFichier(string chemin)
        {
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(flux));
        }

        // En se fermant, Paper complète chaque région par des zéros jusqu'à un multiple de 4 Ko, ce qu'il ne
        // fait pas en jeu : toutes repartaient en entier à l'arrêt. La copie partagée est donc toujours
        // complétée. « chemin » : relatif ou complet, seule sa fin compte.
        public static bool ACompleter(string chemin, long taille)
        {
            return taille >= 8192 && taille % 4096 != 0 && chemin.EndsWith(".mca", StringComparison.OrdinalIgnoreCase);
        }

        public static long TaillePartagee(string chemin, long taille)
        {
            return ACompleter(chemin, taille) ? (taille + 4095) / 4096 * 4096 : taille;
        }

        public static byte[] Completer(string chemin, byte[] contenu)
        {
            if (!ACompleter(chemin, contenu.Length)) return contenu;
            var complet = new byte[TaillePartagee(chemin, contenu.Length)];
            Buffer.BlockCopy(contenu, 0, complet, 0, contenu.Length);
            return complet;
        }

        // sha256 de la copie partagée d'un fichier du dossier d'un serveur (voir ACompleter).
        public static string HacherPartage(string chemin)
        {
            using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            using (var sha = SHA256.Create())
            {
                var tampon = new byte[1 << 16];
                long lu = 0;
                int n;
                while ((n = flux.Read(tampon, 0, tampon.Length)) > 0)
                {
                    sha.TransformBlock(tampon, 0, n, null, 0);
                    lu += n;
                }
                var zeros = new byte[TaillePartagee(chemin, lu) - lu];
                sha.TransformFinalBlock(zeros, 0, zeros.Length);
                return Hex(sha.Hash);
            }
        }

        // Lance l'action sur plusieurs éléments à la fois (transferts) ; remonte la première erreur.
        public static void EnParallele<T>(IList<T> elements, int nombre, Action<T> action)
        {
            try
            {
                Parallel.ForEach(elements, new ParallelOptions { MaxDegreeOfParallelism = nombre }, action);
            }
            catch (AggregateException ex)
            {
                throw ex.Flatten().InnerExceptions.First();
            }
        }
    }

    class Fichier
    {
        public string H;   // sha256 du contenu
        public long T;     // taille
    }

    class Manifeste
    {
        public long Generation;
        public long Date;
        public string Par;
        public Dictionary<string, Fichier> Fichiers = new Dictionary<string, Fichier>(StringComparer.OrdinalIgnoreCase);

        public string Empreinte(string relatif)
        {
            Fichier f;
            return Fichiers.TryGetValue(relatif.Replace('\\', '/'), out f) ? f.H : null;
        }

        // Une empreinte nomme un fichier de ce PC et un objet du cloud.
        static bool EstEmpreinte(string h) { return h.Length == 64 && h.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'); }

        public static Manifeste Depuis(Dictionary<string, object> d)
        {
            var m = new Manifeste
            {
                Generation = Json.Nombre(d, "generation"),
                Date = Json.Nombre(d, "date"),
                Par = Json.Texte(d, "par")
            };
            var fichiers = Json.Dico(d, "fichiers");
            if (fichiers != null)
                foreach (var e in fichiers)
                {
                    var f = e.Value as Dictionary<string, object>;
                    string h = Json.Texte(f, "h");
                    if (h == null) continue;
                    if (!EstEmpreinte(h)) throw new InvalidDataException("liste de fichiers illisible (" + e.Key + ")");
                    m.Fichiers[e.Key] = new Fichier { H = h, T = Json.Nombre(f, "t") };
                }
            return m;
        }

        public static Dictionary<string, object> FichiersJson(Dictionary<string, Fichier> fichiers)
        {
            var d = new Dictionary<string, object>();
            foreach (var e in fichiers) d[e.Key] = new Dictionary<string, object> { { "h", e.Value.H }, { "t", e.Value.T } };
            return d;
        }

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "generation", Generation }, { "date", Date }, { "par", Par }, { "fichiers", FichiersJson(Fichiers) }
            };
        }

        public HashSet<string> Hashes()
        {
            return new HashSet<string>(Fichiers.Values.Select(f => f.H));
        }

        public static bool Identiques(Dictionary<string, Fichier> a, Dictionary<string, Fichier> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var e in a)
            {
                Fichier f;
                if (!b.TryGetValue(e.Key, out f) || f.H != e.Value.H) return false;
            }
            return true;
        }
    }

    // Un dossier synchronisé, avec le filtre de ce qui en fait partie et un index local
    // (taille, date, sha256 de chaque fichier) pour ne rehacher que ce qui a changé.
    class Arbre
    {
        public readonly string Racine;
        public char Separateur = '\\';   // celui du système pour l'appli elle-même, publiée aussi depuis Linux (MajAppli.Arbre)
        readonly string fichierIndex;
        readonly Func<string, bool> dossierInclus, fichierInclus;   // chemins relatifs, séparés par « / »
        Dictionary<string, Entree> index;
        readonly object verrou = new object();

        class Entree
        {
            public long T, D;
            public string H;
        }

        public Arbre(string racine, string fichierIndex, Func<string, bool> dossierInclus, Func<string, bool> fichierInclus)
        {
            Racine = racine;
            this.fichierIndex = fichierIndex;
            this.dossierInclus = dossierInclus;
            this.fichierInclus = fichierInclus;
        }

        public string Chemin(string relatif)
        {
            return Path.Combine(Racine, relatif.Replace('/', Separateur));
        }

        public bool Inclus(string relatif)
        {
            if (!fichierInclus(relatif)) return false;
            int i = -1;
            while ((i = relatif.IndexOf('/', i + 1)) >= 0)
                if (!dossierInclus(relatif.Substring(0, i + 1))) return false;
            return true;
        }

        // Chemin venu d'un manifeste du cloud : refusé s'il sortirait du dossier (« .. », chemin absolu), ou si Windows
        // l'écrirait ailleurs (point ou espace final).
        public void Verifier(string relatif)
        {
            bool sur = relatif.Length > 0 && relatif.IndexOfAny(new[] { ':', '\\' }) < 0
                && relatif.Split('/').All(s => s.Length > 0 && !s.EndsWith(".") && !s.EndsWith(" "));
            // Écrit tel quel, jamais sous un autre nom du même fichier (nom court de Windows).
            string ecrit = sur ? Path.GetFullPath(Chemin(relatif)) : "";
            if (!ecrit.StartsWith(Path.GetFullPath(Racine).TrimEnd(Separateur) + Separateur, StringComparison.OrdinalIgnoreCase)
                || !ecrit.EndsWith(relatif.Replace('/', Separateur), StringComparison.OrdinalIgnoreCase))
                throw new Exception("chemin refusé dans le manifeste : " + relatif);
        }

        // Retire d'un manifeste du cloud les chemins que cette version de l'appli ne partage pas
        // (filtre changé depuis l'envoi). Renvoie leur nombre.
        public int Filtrer(Manifeste m)
        {
            foreach (var relatif in m.Fichiers.Keys) Verifier(relatif);
            var exclus = m.Fichiers.Keys.Where(k => !Inclus(k)).ToList();
            foreach (var relatif in exclus) m.Fichiers.Remove(relatif);
            return exclus.Count;
        }

        void ChargerIndex()
        {
            if (index != null) return;
            index = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var e in Json.Lire(fichierIndex))
                {
                    var d = e.Value as Dictionary<string, object>;
                    if (d != null) index[e.Key] = new Entree { T = Json.Nombre(d, "t"), D = Json.Nombre(d, "d"), H = Json.Texte(d, "h") };
                }
            }
            catch { }
        }

        void EnregistrerIndex()
        {
            var d = new Dictionary<string, object>();
            foreach (var e in index) d[e.Key] = new Dictionary<string, object> { { "t", e.Value.T }, { "d", e.Value.D }, { "h", e.Value.H } };
            try { Json.Ecrire(fichierIndex, d); }
            catch { }
        }

        public List<string> Lister()
        {
            var liste = new List<string>();
            Parcourir("", liste);
            return liste;
        }

        void Parcourir(string relatif, List<string> liste)
        {
            string dossier = relatif == "" ? Racine : Chemin(relatif);
            if (!Directory.Exists(dossier)) return;
            foreach (var f in Directory.GetFiles(dossier))
            {
                string r = relatif + Path.GetFileName(f);
                if (fichierInclus(r)) liste.Add(r);
            }
            foreach (var d in Directory.GetDirectories(dossier))
            {
                string r = relatif + Path.GetFileName(d) + "/";
                if (dossierInclus(r)) Parcourir(r, liste);
            }
        }

        // État actuel du dossier : chemin → sha256 et taille. Sans hacher, un fichier modifié
        // depuis l'index a H = null : Preparer le lit de toute façon et calcule son sha256.
        public Dictionary<string, Fichier> Analyser(Action<long, long> progression, bool hacher = true)
        {
            lock (verrou)
            {
                ChargerIndex();
                // La date se demande fichier par fichier : NTFS ne la met à jour dans la liste du dossier (DirectoryInfo.GetFiles)
                // qu'une fois le fichier refermé, et le jeu tient ses régions ouvertes.
                var infos = Lister().Select(r => new KeyValuePair<string, FileInfo>(r, new FileInfo(Chemin(r))))
                    .Where(p => p.Value.Exists).ToList();
                Func<KeyValuePair<string, FileInfo>, bool> aJour = p =>
                {
                    Entree e;
                    return index.TryGetValue(p.Key, out e) && e.T == p.Value.Length && e.D == p.Value.LastWriteTimeUtc.Ticks && e.H != null;
                };
                long total = hacher ? infos.Where(p => !aJour(p)).Sum(p => p.Value.Length) : 0, fait = 0;

                var nouvelIndex = new Dictionary<string, Entree>(StringComparer.OrdinalIgnoreCase);
                var resultat = new Dictionary<string, Fichier>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in infos)
                {
                    Entree e;
                    if (aJour(p)) e = index[p.Key];
                    else if (!hacher)
                    {
                        resultat[p.Key] = new Fichier { H = null, T = p.Value.Length };
                        continue;
                    }
                    else
                    {
                        string h;
                        try { h = Nuage.HacherPartage(p.Value.FullName); }
                        catch (FileNotFoundException) { continue; }
                        e = new Entree { T = p.Value.Length, D = p.Value.LastWriteTimeUtc.Ticks, H = h };
                        fait += p.Value.Length;
                        if (progression != null) progression(fait, total);
                    }
                    nouvelIndex[p.Key] = e;
                    resultat[p.Key] = new Fichier { H = e.H, T = Nuage.TaillePartagee(p.Key, e.T) };
                }
                index = nouvelIndex;
                EnregistrerIndex();
                return resultat;
            }
        }

        // sha256 d'un fichier du dossier (null s'il n'y est pas), repris de l'index tant que sa
        // taille et sa date n'ont pas changé : pas de relecture des gros fichiers inchangés.
        public string Empreinte(string relatif)
        {
            lock (verrou)
            {
                ChargerIndex();
                var info = new FileInfo(Chemin(relatif));
                if (!info.Exists) return null;
                Entree e;
                if (index.TryGetValue(relatif, out e) && e.T == info.Length && e.D == info.LastWriteTimeUtc.Ticks && e.H != null) return e.H;
                string h = Nuage.HacherPartage(info.FullName);
                index[relatif] = new Entree { T = info.Length, D = info.LastWriteTimeUtc.Ticks, H = h };
                return h;
            }
        }

        // Note dans l'index un fichier qu'on vient d'écrire (téléchargement), pour ne pas le rehacher.
        public void Noter(string relatif, string hash)
        {
            lock (verrou)
            {
                ChargerIndex();
                var info = new FileInfo(Chemin(relatif));
                if (info.Exists) index[relatif] = new Entree { T = info.Length, D = info.LastWriteTimeUtc.Ticks, H = hash };
                else index.Remove(relatif);
            }
        }

        public void SauverIndex()
        {
            lock (verrou)
            {
                if (index != null) EnregistrerIndex();
            }
        }
    }

    // Fichiers préparés pour l'envoi : lus et compressés d'un coup (pendant que le serveur
    // n'écrit pas), puis envoyés tranquillement.
    class Envoi
    {
        public Dictionary<string, Fichier> Fichiers;
        public List<string> Objets = new List<string>();   // sha256 à envoyer (préparés dans app\envoi)
        public string Dossier;                             // où sont les <sha256>.gz, si ce n'est pas app\envoi
        // Reçoit ceux que le cloud n'a pas, pour les préparer ; rend ceux dont le contenu a changé d'empreinte.
        public Func<List<string>, Dictionary<string, Fichier>> AvantEnvoi;
        // Régions dont le cloud a la version d'avant : sha256 → celui de cette version. Gardées telles
        // quelles (<sha256>.brut) pour partir par différence (Nuage.EnvoyerDifference).
        public Dictionary<string, string> Bases = new Dictionary<string, string>();
        public bool EnJeu;   // envoi périodique, serveur allumé (tuiles de la carte dessinées moins souvent)
        public long MsPreparation;   // lecture, empreintes et compression (journal des durées)
    }

    // Le dossier d'un serveur : ce qui est partagé (monde, plugins, config) et la
    // génération du cloud avec laquelle ce PC est à jour.
    class SynchroServeur
    {
        public readonly ServeurLocal Ici;
        public readonly Arbre Arbre;
        public Manifeste Local;              // app\serveurs\<id>\manifeste.json
        public bool EnvoiEnAttente;          // ce PC a hébergé sans finir d'envoyer le monde
        public bool IgnorerChangements;      // changements locaux déjà mis de côté (conflit)
        public string DernierJeton;          // dernier verrou pris : le reprendre après un plantage
        bool dernierEnvoiAbouti;             // cette session : rien de préparé n'est donc déjà dans le cloud
        // Mondes que ce PC a voulu publier depuis la dernière réponse du cloud : l'un d'eux y est peut-être, sans qu'il le sache.
        List<string> sansReponse = new List<string>();
        public Action<string, long, long> Progression = (t, f, n) => { };
        public Action<string> Journal = t => { };

        // Re-générés par Paper au démarrage, propres à ce PC ou anciens : pas partagés. Palworld :
        // backup/, les sauvegardes que le serveur dédié fait lui-même, restent sur le PC qui héberge.
        static readonly string[] DossiersExclus =
        {
            "logs/", "crash-reports/", "debug/", "cache/", "libraries/", "versions/", ".cache/", ".paper/", ".fabric/",
            "world_old/", "plugins/.paper-remapped/", "plugins/spark/tmp/", "plugins/geyser-spigot/cache/", "backup/"
        };

        static bool DossierInclus(string relatif)
        {
            return !DossiersExclus.Contains(relatif.ToLowerInvariant());
        }

        static bool FichierInclus(string relatif)
        {
            string nom = Path.GetFileName(relatif).ToLowerInvariant();
            if (nom == "session.lock" || nom == "server copy.jar") return false;
            // .lock : verrous tenus par le serveur qui tourne (session.lock, inscription NetherNet de Geyser).
            foreach (var fin in new[] { ".tmp", ".log", ".log.gz", ".lck", ".lock", ".telechargement", ".ancien", ".partiel" })
                if (nom.EndsWith(fin)) return false;
            return relatif.Contains("/") || !EstArchive(nom);
        }

        // Posée à la main à côté du monde.
        public static bool EstArchive(string nom)
        {
            nom = nom.ToLowerInvariant();
            return nom.StartsWith("archive-") || nom.EndsWith(".zip") || nom.EndsWith(".tar.gz");
        }

        public SynchroServeur(ServeurLocal ici)
        {
            Ici = ici;
            try { ici.CreerDossiers(); }
            catch { }
            Arbre = new Arbre(ici.Dossier, ici.Index, DossierInclus, FichierInclus);
            try { Local = Manifeste.Depuis(Json.Lire(ici.Manifeste)); }
            catch { Local = null; }
            try
            {
                var d = Json.Lire(ici.EtatLocal);
                EnvoiEnAttente = Json.Vrai(d, "envoiEnAttente");
                IgnorerChangements = Json.Vrai(d, "ignorerChangements");
                DernierJeton = Json.Texte(d, "jeton");
                sansReponse = Json.Textes(d, "sansReponse").ToList();
            }
            catch { }
        }

        // La fin d'un envoi l'écrit aussi, hors du fil de la fenêtre : la dernière valeur lue doit être la dernière écrite.
        readonly object verrouEtat = new object();

        public void SauverEtat()
        {
            lock (verrouEtat)
                try
                {
                    Json.Ecrire(Ici.EtatLocal, new Dictionary<string, object>
                    {
                        { "envoiEnAttente", EnvoiEnAttente }, { "ignorerChangements", IgnorerChangements }, { "jeton", DernierJeton }, { "sansReponse", sansReponse.ToArray() }
                    });
                }
                catch { }
        }

        // Ce PC n'a plus de monde à lui : le prochain démarrage reprend celui du cloud (Place).
        public void Oublier()
        {
            IgnorerChangements = true;
            SauverEtat();
            Local = null;
            File.Delete(Ici.Manifeste);
        }

        void SauverLocal(Manifeste m)
        {
            Local = m;
            Json.Ecrire(Ici.Manifeste, m.VersJson());
            // Ce PC et le cloud ont le même monde : plus rien de local à mettre de côté.
            IgnorerChangements = false;
            lock (verrouEtat) sansReponse.Clear();
            SauverEtat();
        }

        static string EmpreinteMonde(Dictionary<string, Fichier> fichiers)
        {
            return Nuage.Sha(string.Join("\n", fichiers.Select(f => f.Key.ToLowerInvariant() + " " + f.Value.H).OrderBy(l => l, StringComparer.Ordinal)));
        }

        // La génération du cloud est peut-être un envoi de ce PC dont la réponse s'est perdue : le monde d'ici la continue.
        // Sans ça, il passerait pour celui d'un autre, et la partie jouée ensuite serait mise de côté.
        public void Reconnaitre(long generation)
        {
            long connue = Local == null ? 0 : Local.Generation;
            if (generation <= connue || generation > connue + sansReponse.Count) return;
            var m = Telecharger(generation);
            if (!sansReponse.Contains(EmpreinteMonde(m.Fichiers))) return;
            bool ignorer = IgnorerChangements;
            SauverLocal(m);
            IgnorerChangements = ignorer;
            SauverEtat();
            Journal("[Appli] La génération " + generation + " du cloud vient de ce PC (sa réponse s'était perdue).");
        }

        public Dictionary<string, Fichier> Analyser(bool hacher = true)
        {
            return Arbre.Analyser((fait, total) => Progression("Vérification des fichiers du serveur…", fait, total), hacher);
        }

        // Un dossier « world » (Minecraft) ou le Level.sav d'un monde Palworld.
        public static bool AUnMonde(Dictionary<string, Fichier> fichiers)
        {
            return fichiers.Keys.Any(k => k.StartsWith("world/", StringComparison.OrdinalIgnoreCase)
                || k.Equals("Level.sav", StringComparison.OrdinalIgnoreCase));
        }

        // Ce PC a-t-il des changements qui ne sont pas dans la génération qu'il a reçue ou envoyée ?
        public bool ChangementsLocaux(Dictionary<string, Fichier> fichiers)
        {
            if (Local == null) return AUnMonde(fichiers);
            return !Manifeste.Identiques(fichiers, Local.Fichiers);
        }

        public Manifeste Telecharger(long generation)
        {
            var r = Nuage.Appeler("GET", "/monde?generation=" + generation, null, null, null, 60000);
            if (r.Code == 404)
            {
                Nuage.Absent();
                throw new FichierAbsentException("la liste des fichiers du monde (génération " + generation + ") manque dans le cloud");
            }
            if (!r.Ok) throw new Exception("manifeste " + generation + " illisible dans le cloud (" + r.Code + ")");
            return Manifeste.Depuis(r.Donnees);
        }

        // Lit et compresse les fichiers que le cloud n'a pas encore. À faire pendant que le
        // serveur n'écrit pas (arrêté, ou après « save-off » + « save-all flush »).
        public Envoi Preparer(Dictionary<string, Fichier> fichiers, HashSet<string> connus)
        {
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            if (Directory.Exists(Ici.Envoi)) Directory.Delete(Ici.Envoi, true);
            Directory.CreateDirectory(Ici.Envoi);
            var envoi = new Envoi { Fichiers = new Dictionary<string, Fichier>(fichiers, StringComparer.OrdinalIgnoreCase) };
            var aLire = fichiers.Where(e => e.Value.H == null || !connus.Contains(e.Value.H)).Select(e => e.Key).ToList();
            long total = aLire.Sum(k => fichiers[k].T), fait = 0;
            var prepares = new HashSet<string>();
            // Plusieurs fichiers à la fois : « envoi » et « prepares » ne se touchent que sous ce verrou.
            var verrou = new object();
            Nuage.EnParallele(aLire, Nuage.Preparations, relatif =>
            {
                byte[] contenu;
                try { contenu = Nuage.LireFichier(Arbre.Chemin(relatif)); }
                catch (FileNotFoundException) { lock (verrou) envoi.Fichiers.Remove(relatif); return; }
                catch (DirectoryNotFoundException) { lock (verrou) envoi.Fichiers.Remove(relatif); return; }
                contenu = Nuage.Completer(relatif, contenu);
                string h = Nuage.Sha(contenu);
                bool aCompresser;
                lock (verrou)
                {
                    // Le fichier a pu changer depuis l'analyse : on garde ce qu'on a vraiment lu.
                    envoi.Fichiers[relatif] = new Fichier { H = h, T = contenu.Length };
                    // Un même contenu sous deux chemins n'est compressé qu'une fois, par le premier qui le lit.
                    aCompresser = !connus.Contains(h) && prepares.Add(h);
                }
                if (aCompresser)
                {
                    string base_ = BaseDifference(relatif, contenu.Length, h, connus);
                    if (base_ != null) File.WriteAllBytes(Path.Combine(Ici.Envoi, h + ".brut"), contenu);
                    else Nuage.Compresser(Path.Combine(Ici.Envoi, h + ".gz"), contenu);
                    lock (verrou)
                    {
                        envoi.Objets.Add(h);
                        if (base_ != null) envoi.Bases[h] = base_;
                    }
                }
                Progression("Préparation de l'envoi…", Interlocked.Add(ref fait, fichiers[relatif].T), total);
            });
            envoi.MsPreparation = chrono.ElapsedMilliseconds;
            return envoi;
        }

        // Le sha256 de la version d'avant d'une région déjà dans le cloud, ou null (fichier entier). Pas les
        // petites : l'aller-retour de plus ne gagnerait presque rien.
        string BaseDifference(string relatif, long taille, string h, HashSet<string> connus)
        {
            Fichier avant;
            if (Local == null || taille < 64 * 1024 || !relatif.EndsWith(".mca", StringComparison.OrdinalIgnoreCase)) return null;
            if (!Local.Fichiers.TryGetValue(relatif, out avant) || avant.H == null || avant.H == h || !connus.Contains(avant.H)) return null;
            return avant.H;
        }

        // Remplace des fichiers dans une génération du cloud sans toucher au dossier de ce PC, qui peut être
        // en retard. « nouveaux » : chemin → fichier préparé à part (null : retiré du monde).
        public Manifeste PublierRemplacements(Manifeste base_, Dictionary<string, string> nouveaux, string jeton, string pseudo)
        {
            if (Directory.Exists(Ici.Envoi)) Directory.Delete(Ici.Envoi, true);
            Directory.CreateDirectory(Ici.Envoi);
            var envoi = new Envoi { Fichiers = new Dictionary<string, Fichier>(base_.Fichiers, StringComparer.OrdinalIgnoreCase) };
            var connus = base_.Hashes();
            foreach (var n in nouveaux)
            {
                if (n.Value == null) { envoi.Fichiers.Remove(n.Key); continue; }
                byte[] contenu = File.ReadAllBytes(n.Value);
                string h = Nuage.Sha(contenu);
                envoi.Fichiers[n.Key] = new Fichier { H = h, T = contenu.Length };
                if (connus.Contains(h) || envoi.Objets.Contains(h)) continue;
                Nuage.Compresser(Path.Combine(Ici.Envoi, h + ".gz"), contenu);
                envoi.Objets.Add(h);
            }
            return Publier(envoi, jeton, base_.Generation, pseudo, false);
        }

        // « bases » : régions à envoyer par différence (<sha256>.brut, voir Envoi.Bases). Si le Worker
        // ne la prend pas, la région est compressée et part en entier, comme les autres.
        void Envoyer(List<string> hashes, string dossier, Dictionary<string, string> bases)
        {
            Func<string, string> fichier = h =>
            {
                string brut = Path.Combine(dossier, h + ".brut");
                return File.Exists(brut) ? brut : Path.Combine(dossier, h + ".gz");
            };
            long fait = 0, total = hashes.Sum(h => new FileInfo(fichier(h)).Length);
            int prises = 0, refusees = 0, refus = Nuage.TronconsRefuses;
            long envoyes = 0, regions = 0;
            Progression("Envoi du monde vers le cloud…", 0, total);
            Nuage.EnParallele(hashes, Nuage.Transferts, h =>
            {
                string chemin = fichier(h), base_;
                long taille = new FileInfo(chemin).Length, octets;
                if (!chemin.EndsWith(".brut")) Nuage.EnvoyerObjet(h, chemin, null, null);
                else if (bases.TryGetValue(h, out base_) && (Nuage.EnvoyerTroncons(h, base_, Path.Combine(DejaEnvoyees, base_), chemin, out octets) || Nuage.EnvoyerDifference(h, base_, chemin, out octets)))
                {
                    Interlocked.Increment(ref prises);
                    Interlocked.Add(ref envoyes, octets);
                    Interlocked.Add(ref regions, taille);
                }
                else
                {
                    Interlocked.Increment(ref refusees);
                    string gz = Path.Combine(dossier, h + ".gz");
                    Nuage.Compresser(gz, File.ReadAllBytes(chemin));
                    File.Delete(chemin);
                    Nuage.EnvoyerObjet(h, gz, null, null);
                }
                Progression("Envoi du monde vers le cloud…", Interlocked.Add(ref fait, taille), total);
            });
            if (prises + refusees > 0)
                Journal("[Appli] Régions envoyées par différence : " + prises + (refusees > 0 ? " (" + refusees + " envoyée(s) en entier)" : "")
                    + ", " + (envoyes >> 10) + " Ko partis pour " + (regions >> 10) + " Ko de régions."
                    + (Nuage.TronconsRefuses > refus ? " Différence des tronçons refusée " + (Nuage.TronconsRefuses - refus) + " fois." : ""));
        }

        // Les régions envoyées par différence, telles que le cloud les a : la prochaine part par la différence de ses tronçons
        // (Nuage.EnvoyerTroncons). Le temps d'une partie, sur une ligne lente seulement, et un dixième de la place libre au plus.
        const long PlaceEnvoyees = 128L << 20;
        string DejaEnvoyees { get { return Ici.Envoi + "-regions"; } }

        void GarderEnvoyees(Envoi envoi, HashSet<string> utiles)
        {
            try
            {
                if (!Nuage.GarderRegions) { OublierEnvoyees(); return; }
                long maxi = Math.Min(PlaceEnvoyees, new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Ici.Envoi))).AvailableFreeSpace / 10), place = 0;
                Directory.CreateDirectory(DejaEnvoyees);
                foreach (var h in envoi.Bases.Keys)
                {
                    string brut = Path.Combine(Ici.Envoi, h + ".brut"), garde = Path.Combine(DejaEnvoyees, h);
                    if (File.Exists(brut) && !File.Exists(garde)) File.Move(brut, garde);
                }
                foreach (var f in new DirectoryInfo(DejaEnvoyees).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc))
                    if (!utiles.Contains(f.Name) || (place += f.Length) > maxi) f.Delete();
            }
            catch (Exception) { }   // elles repartiront par secteurs
        }

        void OublierEnvoyees()
        {
            try { if (Directory.Exists(DejaEnvoyees)) Directory.Delete(DejaEnvoyees, true); }
            catch (Exception) { }
        }

        // Publie la nouvelle génération (aucune si rien n'a changé). Le Worker répond quels fichiers lui manquent : eux seuls
        // partent, puis on republie. Après un envoi abouti, ce sont ceux qu'on a préparés : ils partent d'abord, sans
        // demander. « dossierLocal » faux : le manifeste de ce PC ne change pas.
        public Manifeste Publier(Envoi envoi, string jeton, long generationBase, string pseudo, bool dossierLocal = true)
        {
            if (dossierLocal && Local != null && Local.Generation == generationBase && Manifeste.Identiques(envoi.Fichiers, Local.Fichiers))
                return Local;
            // Jamais une génération sans monde par-dessus un monde : chaque PC effacerait le sien en la recevant.
            if (!AUnMonde(envoi.Fichiers) && Local != null && AUnMonde(Local.Fichiers))
                throw new Exception("le dossier du serveur n'a plus de monde sur ce PC : rien n'est envoyé");
            var corps = new Dictionary<string, object>
            {
                { "jeton", jeton }, { "base", generationBase }, { "fichiers", Manifeste.FichiersJson(envoi.Fichiers) }
            };
            var prepares = new HashSet<string>(envoi.Objets);
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            bool direct = dossierLocal && dernierEnvoiAbouti && envoi.AvantEnvoi == null;
            dernierEnvoiAbouti = false;
            if (direct && envoi.Objets.Count > 0) Envoyer(envoi.Objets, envoi.Dossier ?? Ici.Envoi, envoi.Bases);
            ReponseNuage r;
            for (int essai = 0; ; essai++)
            {
                if (dossierLocal)
                {
                    lock (verrouEtat)
                    {
                        sansReponse.Add(EmpreinteMonde(envoi.Fichiers));
                        if (sansReponse.Count > 200) sansReponse.RemoveAt(0);
                    }
                    SauverEtat();
                }
                r = Nuage.Appeler("POST", "/monde", corps, null, null, 120000);
                if (Json.Vrai(r.Donnees, "perdu") || Json.Vrai(r.Donnees, "conflit")) throw new VerrouPerduException();
                var absents = Json.Textes(r.Donnees, "manquants");
                if (r.Ok || absents.Count == 0 || essai > 0) break;
                if (!absents.All(prepares.Contains))
                {
                    Nuage.Absent();
                    throw new FichierAbsentException("des fichiers du monde manquent dans le cloud");
                }
                var changes = envoi.AvantEnvoi != null ? envoi.AvantEnvoi(absents) : null;
                if (changes != null && changes.Count > 0)
                {
                    foreach (var f in envoi.Fichiers.Where(e => changes.ContainsKey(e.Value.H)).ToList()) envoi.Fichiers[f.Key] = changes[f.Value.H];
                    prepares.UnionWith(changes.Values.Select(f => f.H));
                    corps["fichiers"] = Manifeste.FichiersJson(envoi.Fichiers);
                    essai--;   // le cloud redit ce qui lui manque
                    continue;
                }
                Envoyer(absents, envoi.Dossier ?? Ici.Envoi, envoi.Bases);
            }
            if (!r.Ok) throw new Exception("le cloud a refusé le monde : " + r.Brut);
            // Pour savoir où passe le temps d'un envoi (et d'un arrêt) : à relire dans journal-appli.txt.
            Journal("[Appli] Durées de l'envoi : préparation " + (envoi.MsPreparation / 1000.0).ToString("0.0") + " s, envoi et publication "
                + (chrono.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s (" + envoi.Objets.Count + " fichier(s)).");
            var m = new Manifeste
            {
                Generation = Json.Nombre(r.Donnees, "generation"),
                Date = Json.Nombre(r.Donnees, "majMonde"),
                Par = pseudo,
                Fichiers = envoi.Fichiers
            };
            if (dossierLocal) SauverLocal(m);
            if (dossierLocal && envoi.EnJeu) GarderEnvoyees(envoi, m.Hashes());
            dernierEnvoiAbouti = dossierLocal;
            try { Directory.Delete(Ici.Envoi, true); }
            catch { }
            TuilesCarte.Preparer(Connexion.Code, envoi.Fichiers.Where(e => prepares.Contains(e.Value.H) && TuilesCarte.EstRegion(e.Key)).Select(e => e.Key), envoi.EnJeu);
            return m;
        }

        // Tout en un, serveur arrêté : analyse, prépare, envoie, publie.
        public Manifeste EnvoyerTout(string jeton, long generationBase, Manifeste manifesteBase, string pseudo)
        {
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            var fichiers = Analyser();
            var envoi = Preparer(fichiers, manifesteBase != null ? manifesteBase.Hashes() : new HashSet<string>());
            envoi.MsPreparation = chrono.ElapsedMilliseconds;   // analyse comprise
            var m = Publier(envoi, jeton, generationBase, pseudo);
            OublierEnvoyees();
            return m;
        }

        string Reception { get { return Ici.Envoi + "-reception"; } }

        // Fichiers d'une génération que ce PC n'a pas, et leurs contenus sans doublon.
        static List<KeyValuePair<string, Fichier>> ARecevoir(Dictionary<string, Fichier> fichiers, Manifeste m)
        {
            return m.Fichiers.Where(e =>
            {
                Fichier f;
                return !(fichiers.TryGetValue(e.Key, out f) && f.H == e.Value.H);
            }).ToList();
        }

        static List<Fichier> Objets(List<KeyValuePair<string, Fichier>> aTelecharger)
        {
            return aTelecharger.GroupBy(e => e.Value.H, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(e => e.Value.T).First().Value).ToList();
        }

        // Régions à recevoir dont ce PC a une autre version : sha256 → chemin.
        static Dictionary<string, string> RegionsIci(List<KeyValuePair<string, Fichier>> aRecevoir, Dictionary<string, Fichier> fichiers)
        {
            var ici = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in aRecevoir)
            {
                Fichier f;
                if (e.Key.EndsWith(".mca", StringComparison.OrdinalIgnoreCase) && fichiers.TryGetValue(e.Key, out f) && f.H != null) ici[e.Value.H] = e.Key;
            }
            return ici;
        }

        void RecevoirObjet(Fichier f, string recu, Dictionary<string, string> ici, Dictionary<string, Fichier> fichiers, CancellationToken annulation, bool insister = false)
        {
            string relatif;
            long taille = Math.Max(0, f.T);
            if (ici.TryGetValue(f.H, out relatif)) Nuage.RecupererRegion(f.H, fichiers[relatif].H, relatif, Arbre.Chemin(relatif), recu, taille, annulation, insister);
            else Nuage.RecupererObjet(f.H, recu, null, taille, annulation, insister);
        }

        // Le premier temps de Recuperer seul, pendant que personne n'héberge : le monde n'est pas touché.
        // Renvoie le nombre d'octets reçus ; « m » sert à MettreEnPlaceDAvance.
        public long RecevoirDAvance(long generation, CancellationToken annulation, out Manifeste m)
        {
            m = Telecharger(generation);
            annulation.ThrowIfCancellationRequested();
            var fichiers = Arbre.Analyser(null);
            annulation.ThrowIfCancellationRequested();
            return RecevoirDAvance(fichiers, m, annulation);
        }

        // Le second temps, aussitôt : garder les deux mondes jusqu'au prochain « Héberger » doublait la place
        // prise. Seulement si le monde de ce PC est celui de sa dernière génération. Coupé au milieu,
        // IgnorerChangements dit que ce mélange ne vient que du cloud.
        public bool MettreEnPlaceDAvance(Manifeste m, CancellationToken annulation)
        {
            var fichiers = Arbre.Analyser(null);   // relu : la réception a pu durer
            if (EnvoiEnAttente || Local == null || (ChangementsLocaux(fichiers) && !IgnorerChangements)) return false;
            annulation.ThrowIfCancellationRequested();
            IgnorerChangements = true;
            SauverEtat();
            Recuperer(fichiers, m, annulation, (t, f, n) => { }, false);
            return true;
        }

        // Chaque chemin compte, même quand plusieurs ont le même contenu (copié à chacun, à la plus grande taille annoncée).
        void VerifierPlace(List<KeyValuePair<string, Fichier>> aRecevoir)
        {
            double total = aRecevoir.GroupBy(e => e.Value.H, StringComparer.OrdinalIgnoreCase).Sum(g => (double)g.Count() * Math.Max(0, g.Max(e => e.Value.T)));
            if (Directory.Exists(Reception)) total -= new DirectoryInfo(Reception).GetFiles().Sum(f => f.Length);   // déjà là
            long libre;
            try { libre = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Ici.Dossier))).AvailableFreeSpace; }
            catch (Exception) { return; }   // disque réseau, dossier monté : pas su
            if (total > libre) throw new Exception("pas assez de place sur le disque : il faut " + Math.Ceiling(total / 1073741824.0) + " Go libres");
        }

        public long RecevoirDAvance(Dictionary<string, Fichier> fichiers, Manifeste m, CancellationToken annulation)
        {
            Arbre.Filtrer(m);
            var aRecevoir = ARecevoir(fichiers, m);
            VerifierPlace(aRecevoir);
            var objets = Objets(aRecevoir);
            Directory.CreateDirectory(Reception);
            // Restes d'une génération remplacée depuis : ils ne serviraient plus.
            var utiles = new HashSet<string>(objets.Select(f => f.H), StringComparer.OrdinalIgnoreCase);
            foreach (var chemin in Directory.GetFiles(Reception))
                if (!utiles.Contains(Path.GetFileName(chemin)))
                {
                    try { File.Delete(chemin); }
                    catch { }
                }
            long recus = 0, repris = 0;
            int refus = Nuage.TronconsRefuses;
            var ici = RegionsIci(aRecevoir, fichiers);
            Nuage.EnParallele(objets, Nuage.TransfertsDAvance, f => Obtenir(f, ici, fichiers, annulation, false, ref recus, ref repris));
            DireRefus(refus);
            return recus + repris;
        }

        // Met un contenu dans le dossier de réception, où il n'arrive qu'entier et vérifié : déjà là (essai annulé), repris d'une
        // sauvegarde de ce PC (retour à une sauvegarde), sinon téléchargé.
        void Obtenir(Fichier f, Dictionary<string, string> ici, Dictionary<string, Fichier> fichiers, CancellationToken annulation, bool insister, ref long recus, ref long repris)
        {
            annulation.ThrowIfCancellationRequested();
            string recu = Path.Combine(Reception, f.H);
            if (File.Exists(recu)) return;
            if (SauvegardesLocales.Poser(Ici.Sauvegardes, f.H, recu, annulation)) { Interlocked.Add(ref repris, f.T); return; }
            RecevoirObjet(f, recu, ici, fichiers, annulation, insister);
            Interlocked.Add(ref recus, f.T);
        }

        void DireRefus(int avant)
        {
            if (Nuage.TronconsRefuses > avant) Journal("[Appli] Différence des tronçons refusée " + (Nuage.TronconsRefuses - avant) + " fois : régions reçues en entier.");
        }

        // Met ce PC à jour avec une génération du cloud, en deux temps : tout est téléchargé à part
        // (envoi-reception), ce qu'on peut annuler et reprendre, puis mis en place d'un coup par des
        // renommages, sans annulation possible. Une panne n'est attendue que si « Annuler » peut couper l'attente.
        public void Recuperer(Dictionary<string, Fichier> fichiers, Manifeste m, CancellationToken annulation = default(CancellationToken))
        {
            Recuperer(fichiers, m, annulation, Progression, annulation.CanBeCanceled);
        }

        void Recuperer(Dictionary<string, Fichier> fichiers, Manifeste m, CancellationToken annulation, Action<string, long, long> dire, bool insister)
        {
            // Une génération sans monde n'efface jamais le monde de ce PC.
            if (!AUnMonde(m.Fichiers) && AUnMonde(fichiers))
                throw new Exception("la dernière version du cloud n'a pas de monde. Rien n'est changé sur ce PC (reviens à une sauvegarde dans « Gérer », ou préviens l'admin)");
            Arbre.Filtrer(m);
            var aTelecharger = ARecevoir(fichiers, m);
            VerifierPlace(aTelecharger);
            string reception = Reception;
            Directory.CreateDirectory(reception);
            var objets = Objets(aTelecharger);
            long total = objets.Sum(f => f.T), fait = 0, recus = 0, repris = 0;
            dire("Récupération du monde…", 0, total);
            int refus = Nuage.TronconsRefuses;
            var ici = RegionsIci(aTelecharger, fichiers);
            Nuage.EnParallele(objets, Nuage.Transferts, f =>
            {
                Obtenir(f, ici, fichiers, annulation, insister, ref recus, ref repris);
                dire("Récupération du monde…", Interlocked.Add(ref fait, f.T), total);
            });
            annulation.ThrowIfCancellationRequested();
            DireRefus(refus);
            if (repris > 0) Journal("[Appli] Monde repris en partie des sauvegardes de ce PC : " + (repris >> 10) + " Ko, et " + (recus >> 10) + " Ko du cloud.");

            // Mise en place. Un même contenu à plusieurs chemins : copié, le dernier déplacé.
            foreach (var groupe in aTelecharger.GroupBy(e => e.Value.H, StringComparer.OrdinalIgnoreCase))
            {
                string recu = Path.Combine(reception, groupe.Key);
                var chemins = groupe.ToList();
                for (int i = 0; i < chemins.Count; i++)
                {
                    string destination = Arbre.Chemin(chemins[i].Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    string source = recu;
                    if (i < chemins.Count - 1)
                    {
                        source = destination + ".telechargement";
                        File.Copy(recu, source, true);
                    }
                    Nuage.Remplacer(source, destination);
                    Arbre.Noter(chemins[i].Key, chemins[i].Value.H);
                }
            }
            foreach (var relatif in fichiers.Keys.Where(k => !m.Fichiers.ContainsKey(k)))
            {
                try { File.Delete(Arbre.Chemin(relatif)); }
                catch { }
                Arbre.Noter(relatif, null);
            }
            Arbre.SauverIndex();
            SauverLocal(m);
            OublierEnvoyees();   // il en reste si l'appli s'est fermée en pleine partie
            try { Directory.Delete(reception, true); }
            catch { }
        }
    }

    // Après chaque génération, le Worker dessine d'avance les tuiles des régions envoyées (/tuiles/preparer
    // rend ce qui reste). Un échec n'arrête rien : la page dessine ce qui manque. En jeu, une fois par
    // MinutesEntrePreparations : une région où l'on joue change à chaque envoi.
    static class TuilesCarte
    {
        const int MinutesEntrePreparations = 10;
        static readonly Dictionary<string, DateTime> dernieres = new Dictionary<string, DateTime>();
        static readonly Dictionary<string, HashSet<string>> enAttente = new Dictionary<string, HashSet<string>>();
        static readonly Regex Region = new Regex(@"(^|/)region/r\.-?\d+\.-?\d+\.mca$", RegexOptions.IgnoreCase);
        static readonly object verrou = new object();
        static readonly Queue<KeyValuePair<string, List<string>>> file = new Queue<KeyValuePair<string, List<string>>>();
        static bool enCours;
        const int ParAppel = 32;

        public static bool EstRegion(string relatif) { return Region.IsMatch(relatif); }

        public static void Preparer(string code, IEnumerable<string> regions, bool enJeu = false)
        {
            if (string.IsNullOrEmpty(code)) return;
            List<string> liste;
            lock (verrou)
            {
                HashSet<string> attente;
                if (!enAttente.TryGetValue(code, out attente)) enAttente[code] = attente = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                attente.UnionWith(regions);
                DateTime derniere;
                if (attente.Count == 0) return;
                if (enJeu && dernieres.TryGetValue(code, out derniere) && DateTime.Now - derniere < TimeSpan.FromMinutes(MinutesEntrePreparations)) return;
                liste = attente.ToList();
                attente.Clear();
                dernieres[code] = DateTime.Now;
                file.Enqueue(new KeyValuePair<string, List<string>>(code, liste));
                if (enCours) return;
                enCours = true;
            }
            Task.Run(() => Boucle());
        }

        static void Boucle()
        {
            for (;;)
            {
                KeyValuePair<string, List<string>> travail;
                lock (verrou)
                {
                    if (file.Count == 0) { enCours = false; return; }
                    travail = file.Dequeue();
                }
                int faites = 0;
                var reste = travail.Value;
                try
                {
                    while (reste.Count > 0)
                    {
                        var lot = reste.Take(ParAppel).ToList();
                        var r = Nuage.Appeler("POST", "/tuiles/preparer", new Dictionary<string, object> { { "chemins", lot } }, null, null, 60000, travail.Key);
                        if (!r.Ok) break;
                        int f = (int)Json.Nombre(r.Donnees, "faites");
                        var restants = Json.Textes(r.Donnees, "restants");
                        faites += f;
                        // Aucun progrès sur ce lot (Worker trop occupé) : on laisse la page s'en charger.
                        if (f == 0 && restants.Count >= lot.Count) break;
                        reste = restants.Concat(reste.Skip(ParAppel)).ToList();
                        Thread.Sleep(200);
                    }
                }
                catch (Exception ex) { Program.JournalFichier("[Appli] Tuiles de la carte pas préparées : " + ex.Message); }
                if (faites > 0) Program.JournalFichier("[Appli] Carte du site : " + faites + (faites > 1 ? " tuiles dessinées" : " tuile dessinée") + " d'avance.");
            }
        }
    }

    // L'appli elle-même, publiée dans le cloud (« appli/<version>.json »). L'exe est aussi publié sous ses
    // anciens noms (« Serveur Minecraft.exe », « Serveurs de jeu.exe ») : ces versions-là ne mettent à jour
    // que l'exe de leur nom, puis passent sur l'actuel.
    static class MajAppli
    {
        public const string NomExe = Chemins.NomAppli + ".exe";
        public static readonly string[] AnciensNomsExe = { "Serveurs de jeu.exe", "Serveur Minecraft.exe" };
        // Appliquer efface de chaque PC ce que la version publiée n'a pas : sans l'un d'eux (dossier
        // incomplet, antivirus), l'appli ne se lancerait plus chez personne. Publier refuse une telle
        // version.
        public static readonly string[] Indispensables =
        {
            NomExe, InterfaceAppli, "app/java/bin/java.exe",
            "app/bin/Microsoft.Web.WebView2.Core.dll", "app/bin/Microsoft.Web.WebView2.WinForms.dll", "app/bin/WebView2Loader.dll"
        };
        const string InterfaceAppli = "app/ui/index.html";

        // Les fichiers indispensables absents d'une liste de chemins (« / », casse indifférente).
        public static List<string> Manquants(IEnumerable<string> chemins)
        {
            var presents = new HashSet<string>(chemins, StringComparer.OrdinalIgnoreCase);
            return Indispensables.Where(i => !presents.Contains(i)).ToList();
        }

        // Nettement moins de fichiers que la version en ligne (plus d'un sur dix en moins) : le dossier
        // de ce PC est sans doute incomplet (Java à moitié là, dossier de l'interface vidé…).
        public static bool ChuteNette(int ici, int enLigne)
        {
            return enLigne > 0 && (long)ici * 10 < (long)enLigne * 9;
        }

        // Seulement l'exe et l'interface, qui existeront toujours : une liste plus longue bloquerait les
        // mises à jour le jour où un fichier disparaît pour de bon.
        public static List<string> ManquantsPourInstaller(IEnumerable<string> chemins)
        {
            var presents = new HashSet<string>(chemins, StringComparer.OrdinalIgnoreCase);
            return new[] { NomExe, InterfaceAppli }.Where(i => !presents.Contains(i)).ToList();
        }

        // Cet exe tourne sous un ancien nom (raccourci, ou juste après la mise à jour qui l'a renommé).
        public static bool SousAncienNom()
        {
            string nom = Path.GetFileName(System.Windows.Forms.Application.ExecutablePath);
            return AnciensNomsExe.Any(a => string.Equals(nom, a, StringComparison.OrdinalIgnoreCase));
        }

        public static Arbre Arbre()
        {
            return new Arbre(Chemins.Racine, Chemins.IndexAppli, DossierInclus, FichierInclus) { Separateur = Path.DirectorySeparatorChar };
        }

        static bool DossierInclus(string relatif)
        {
            string r = relatif.ToLowerInvariant();
            return r == "app/" || r.StartsWith("app/bin/") || r.StartsWith("app/ui/") || r.StartsWith("app/java/");
        }

        static bool FichierInclus(string relatif)
        {
            string r = relatif.ToLowerInvariant();
            if (r.EndsWith(".ancien") || r.EndsWith(".telechargement") || r.EndsWith(".tmp")) return false;
            if (!r.Contains("/")) return r == NomExe.ToLowerInvariant() || r == "lisez-moi.txt";
            return r.StartsWith("app/bin/") || r.StartsWith("app/ui/") || r.StartsWith("app/java/");
        }

        public static long VersionLocale()
        {
            try { return long.Parse(File.ReadAllText(Chemins.VersionAppli).Trim()); }
            catch { return 0; }
        }

        static void NoterVersion(long version)
        {
            File.WriteAllText(Chemins.VersionAppli, version.ToString());
        }

        // La dernière mise à jour est allée jusqu'au bout (Java…).
        public static bool Installee()
        {
            return VersionLocale() > 0 && File.Exists(Chemins.Java);
        }

        // Supprime les vieux fichiers renommés lors d'une mise à jour précédente, et l'exe sous ses
        // anciens noms une fois que celui du nom actuel a pris la main.
        public static void Nettoyer()
        {
            foreach (var ancien in AnciensNomsExe)
            {
                string ancienExe = Path.Combine(Chemins.Racine, ancien);
                if (SousAncienNom() || !File.Exists(ancienExe)) continue;
                // Il peut finir de se fermer (redémarrage après la mise à jour) : renommé, il part au prochain lancement.
                try { File.Delete(ancienExe); }
                catch
                {
                    try { File.Move(ancienExe, ancienExe + "." + DateTime.Now.Ticks + ".ancien"); }
                    catch { }
                }
            }
            foreach (var dossier in new[] { Chemins.Racine, Chemins.Bin, Chemins.Ui })
            {
                try
                {
                    foreach (var f in Directory.GetFiles(dossier, "*.ancien"))
                    {
                        try { File.Delete(f); }
                        catch { }
                    }
                }
                catch { }
            }
            // Restes de l'ancien onglet Joueurs (client.jar de chaque version, skins) : plus rien ne les lit.
            foreach (var reste in new[] { "minecraft", "skins" })
            {
                try { Directory.Delete(Path.Combine(Chemins.Cache, reste), true); }
                catch { }
            }
        }

        // L'exe ou une DLL a été remplacé depuis le lancement, même par une mise à jour coupée ensuite.
        static bool programmeChange;

        // Applique la version du cloud, ou celle de GitHub si elle a une étiquette (Versions.cs). Renvoie
        // vrai s'il faut relancer l'appli (exe ou DLL changés).
        public static bool Appliquer(Dictionary<string, object> donnees, Action<string, long, long> progression)
        {
            var m = Manifeste.Depuis(donnees);
            long version = Json.Nombre(donnees, "version");
            // Avant de toucher à quoi que ce soit : une version sans exe ou sans interface viderait ce PC.
            var absents = ManquantsPourInstaller(m.Fichiers.Keys);
            if (absents.Count > 0)
                throw new Exception("la version " + version + " du cloud est incomplète (sans " + string.Join(", ", absents) + ") : rien n'est changé sur ce PC");
            foreach (var ancien in AnciensNomsExe) m.Fichiers.Remove(ancien);   // pour les versions d'avant les changements de nom, voir Publier
            var arbre = Arbre();
            int exclus = arbre.Filtrer(m);
            var locaux = arbre.Analyser((f, t) => progression("Vérification de l'appli…", f, t));
            var aTelecharger = m.Fichiers.Where(e =>
            {
                Fichier f;
                return !(locaux.TryGetValue(e.Key, out f) && f.H == e.Value.H);
            }).ToList();
            string etiquette = Json.Texte(donnees, "etiquette");
            using (var paquet = etiquette == null || aTelecharger.Count == 0 ? null
                : new Versions.Paquet(etiquette, aTelecharger.Any(e => e.Key.StartsWith("app/java/", StringComparison.OrdinalIgnoreCase)), progression))
            {
                // Version 0 tant que tout n'est pas là : on n'héberge pas avec une appli à moitié installée.
                if (aTelecharger.Count > 0) NoterVersion(0);
                long total = aTelecharger.Sum(e => e.Value.T), fait = 0;
                Nuage.EnParallele(aTelecharger, Nuage.Transferts, e =>
                {
                    if (paquet != null) paquet.Extraire(e.Key, e.Value.H, arbre.Chemin(e.Key));
                    else Nuage.RecupererObjet(e.Value.H, arbre.Chemin(e.Key), "appli");
                    arbre.Noter(e.Key, e.Value.H);
                    if (e.Key.Equals(NomExe, StringComparison.OrdinalIgnoreCase) || e.Key.StartsWith("app/bin/", StringComparison.OrdinalIgnoreCase)) programmeChange = true;
                    progression("Mise à jour de l'appli…", Interlocked.Add(ref fait, e.Value.T), total);
                });
            }
            // Jamais l'exe du nom actuel : une version publiée avant un changement de nom ne l'a pas.
            foreach (var relatif in locaux.Keys.Where(k => !m.Fichiers.ContainsKey(k) && !k.Equals(NomExe, StringComparison.OrdinalIgnoreCase)))
            {
                try { File.Delete(arbre.Chemin(relatif)); }
                catch { }
                arbre.Noter(relatif, null);
            }
            arbre.SauverIndex();
            // Des fichiers que cette version ne connaît pas : la nouvelle (relancée) les récupérera.
            if (exclus == 0) NoterVersion(version);
            return programmeChange;
        }

        // « --publier-appli » : demande la clé d'admin (app\src\cle-admin.txt). malgreTout
        // (« --moins-de-fichiers ») accepte nettement moins de fichiers que la version en ligne ; les
        // indispensables restent exigés.
        public static void Publier(Action<string> journal, bool malgreTout = false)
        {
            var arbre = Arbre();
            var fichiers = arbre.Analyser(null);
            // Avant même de lire la clé d'admin : un dossier incomplet ne publie rien.
            var manquants = Manquants(fichiers.Keys);
            if (manquants.Count > 0)
                throw new Exception("il manque " + string.Join(", ", manquants) + " dans ce dossier (antivirus ? étape 7 de docs/installation-manuelle.md ?) : rien n'est publié");
            // Cette clé est celle du cloud d'où vient l'appli, jamais celle d'une installation guidée.
            if (!Versions.ParLeCloud) throw new Exception("ce dossier ne suit pas le cloud qui publie l'appli : rien n'est publié");
            string admin = File.ReadAllText(Chemins.CleAdmin).Trim();
            // Le même exe sous les anciens noms, les seuls que les versions 29 et d'avant mettent à jour.
            Fichier exe;
            if (fichiers.TryGetValue(NomExe, out exe))
                foreach (var ancien in AnciensNomsExe) fichiers[ancien] = exe;
            var distant = Nuage.Appeler("GET", "/appli", null, "appli", admin);
            if (!distant.Ok) throw new Exception("le cloud ne dit pas quelle version est en ligne (" + distant.Brut + ") : rien n'est publié");
            var enLigne = Manifeste.Depuis(distant.Donnees);
            if (!malgreTout && ChuteNette(fichiers.Count, enLigne.Fichiers.Count))
                throw new Exception("ce dossier n'a que " + fichiers.Count + " fichiers, la version en ligne en a " + enLigne.Fichiers.Count
                    + " : rien n'est publié. Si c'est voulu : \"" + NomExe + "\" --publier-appli --moins-de-fichiers");
            var connus = enLigne.Hashes();
            var aEnvoyer = fichiers.Where(e => !connus.Contains(e.Value.H)).GroupBy(e => e.Value.H).Select(g => g.First()).ToList();
            journal("Publication de l'appli : " + fichiers.Count + " fichiers, " + aEnvoyer.Count + " à envoyer.");
            string dossier = Path.Combine(Path.GetTempPath(), "cloudex-publication-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dossier);
            Nuage.EnParallele(aEnvoyer, Nuage.Transferts, e =>
            {
                string gz = Path.Combine(dossier, e.Value.H + ".gz");
                using (var entree = new FileStream(arbre.Chemin(e.Key), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sortie = new FileStream(gz, FileMode.Create, FileAccess.Write))
                using (var compression = new GZipStream(sortie, CompressionLevel.Optimal))
                    entree.CopyTo(compression);
                Nuage.EnvoyerObjet(e.Value.H, gz, "appli", admin);
                File.Delete(gz);
            });
            Directory.Delete(dossier, true);
            var r = Nuage.Appeler("POST", "/appli", new Dictionary<string, object> { { "fichiers", Manifeste.FichiersJson(fichiers) } },
                "appli", admin, 60000);
            if (!r.Ok) throw new Exception("publication refusée : " + r.Brut);
            long version = Json.Nombre(r.Donnees, "version");
            NoterVersion(version);
            journal("Appli publiée : version " + version + ".");
        }
    }
}
