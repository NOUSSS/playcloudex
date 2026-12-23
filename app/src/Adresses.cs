// Adresse d'un serveur sur une installation guidée : à la création, un domaine du compte Cloudflare ou
// une adresse gratuite deSEC (<nom>.dedyn.io), sans rien à copier (choix de nouss, 21/12/2026).
// - Adresses : les domaines proposés, et leur accord. Cloudflare : une seconde connexion, au DNS
//   seulement, demandée au premier domaine choisi. Le Worker garde les jetons (survie-gifi.js,
//   relierDomaine) : lui seul change le DNS, même quand ce PC est éteint.
// - Desec : le compte se crée d'ici (captcha, clic dans un mail) avec un mot de passe tiré au hasard,
//   oublié dès que le Worker a son propre jeton, limité à ce domaine. Pour y retourner, desec.io
//   renvoie un mot de passe par mail.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SurvieGifi
{
    static class Adresses
    {
        // Ce que montre le menu : les domaines déjà reliés (prêts), puis les autres du compte Cloudflare.
        // reconnecter : la connexion à Cloudflare a expiré, ses autres domaines sont inconnus.
        public static Dictionary<string, object> Liste()
        {
            var liste = new List<Dictionary<string, object>>();
            var relies = Nuage.Appeler("GET", "/admin/domaines", null, null, Admin.Cle, 15000, "");
            Creation.Verifier(relies);
            foreach (var d in Json.Dicos(relies.Donnees, "domaines"))
                liste.Add(new Dictionary<string, object> { { "nom", Json.Texte(d, "nom") }, { "chez", Json.Texte(d, "chez") }, { "zone", null }, { "pret", !Json.Vrai(d, "perdu") } });
            bool reconnecter = !CompteCloudflare.Relie;
            if (!reconnecter)
                try
                {
                    foreach (var z in CompteCloudflare.Domaines())
                    {
                        string nom = Json.Texte(z, "name");
                        var deja = liste.FirstOrDefault(d => (string)d["nom"] == nom);
                        if (deja == null) liste.Add(new Dictionary<string, object> { { "nom", nom }, { "chez", "cloudflare" }, { "zone", Json.Texte(z, "id") }, { "pret", false } });
                        else deja["zone"] = Json.Texte(z, "id");
                    }
                }
                catch (CloudflareException) { reconnecter = true; }
            var attente = Desec.EnAttente();
            if (attente != null && Json.Vrai(attente, "annule")) attente = null;
            return new Dictionary<string, object>
            {
                { "domaines", liste.ToArray() }, { "reconnecter", reconnecter },
                { "attenteDesec", attente == null ? null : new Dictionary<string, object> { { "nom", Json.Texte(attente, "nom") }, { "mail", Json.Texte(attente, "mail") } } }
            };
        }

        // Un domaine du compte Cloudflare. ouvrir : la page d'accord, seulement si le Worker n'a pas déjà le
        // DNS de ce compte ; attend : dit à la page ce qu'on attend de la personne.
        public static string RelierCloudflare(string nom, string zone, Action<string> ouvrir, Action<string> attend, CancellationToken arret)
        {
            attend("travail");
            if (Relier(nom, "cloudflare", zone, null) == "connexion")
            {
                attend("navigateur");
                string jeton = CompteCloudflare.AutoriserDns(ouvrir, arret);
                attend("travail");
                if (Relier(nom, "cloudflare", zone, jeton) != null)
                    throw new Exception("Cet accord n'ouvre pas " + nom + " : recommence, et choisis sur la page de Cloudflare le compte où est ce domaine.");
            }
            return nom;
        }

        // null : relié. « connexion » : il faut l'accord de la personne ; « domaine-refus » : ce jeton n'ouvre pas ce domaine.
        public static string Relier(string nom, string chez, string zone, string jeton)
        {
            var corps = new Dictionary<string, object> { { "domaine", nom }, { "chez", chez } };
            if (zone != null) corps["zone"] = zone;
            if (jeton != null) { corps["jeton"] = jeton; corps["client"] = CompteCloudflare.Client; }
            var r = Nuage.Appeler("POST", "/admin/domaine", corps, null, Admin.Cle, 60000, "");
            string erreur = Json.Texte(r.Donnees, "erreur");
            if (erreur == "connexion" || erreur == "domaine-refus") return erreur;
            Creation.Verifier(r);
            return null;
        }
    }

    // L'adresse du site d'une installation guidée : celle de workers.dev, ou un sous-domaine d'un domaine du
    // compte Cloudflare (choix de la personne). Cloudflare branche le nom sur le Worker du site, écrit son DNS
    // et fait son certificat, avec l'accord déjà donné à l'installation : le DNS n'est pas demandé. workers.dev
    // marche toujours à côté. Le registre (/admin/site) ne change qu'une fois la nouvelle adresse vue
    // répondre : c'est lui que suivent les applis de tout le monde.
    static class AdresseSite
    {
        const string Worker = "cloudex-web";   // installation.json
        public static string Forme = "https://{0}/api/serveurs";   // changée par les essais
        public static int Pause = 5000;

        static string Api { get { return "/accounts/" + CompteCloudflare.Compte + "/workers"; } }

        // null : un cloud d'avant cette fonction (il se met à jour tout seul). reconnecter : la connexion à
        // Cloudflare a expiré, ses domaines sont inconnus.
        public static Dictionary<string, object> Infos()
        {
            var d = Demander("GET", null);
            if (d == null) return null;
            var domaines = new object[0];
            bool reconnecter = !CompteCloudflare.Relie;
            if (!reconnecter)
                try { domaines = CompteCloudflare.Domaines().Select(z => (object)new Dictionary<string, object> { { "nom", Json.Texte(z, "name") }, { "zone", Json.Texte(z, "id") } }).ToArray(); }
                catch (CloudflareException) { if (CompteCloudflare.Relie) throw; reconnecter = true; }
            return new Dictionary<string, object> { { "site", Json.Texte(d, "site") }, { "origine", Json.Texte(d, "origine") }, { "domaines", domaines }, { "reconnecter", reconnecter } };
        }

        static Dictionary<string, object> Demander(string methode, object corps)
        {
            var r = Nuage.Appeler(methode, "/admin/site", corps, null, Admin.Cle, 30000, "");
            if (r.Code == 404) return null;
            if (Json.Texte(r.Donnees, "erreur") == "domaine") throw new Exception("cette adresse n'est pas valable");
            Creation.Verifier(r);
            return r.Donnees;
        }

        static Dictionary<string, object> Noter(string site, bool essai)
        {
            var r = Demander("POST", new Dictionary<string, object> { { "site", site }, { "essai", essai } });
            if (r == null) throw new Exception("ton cloud n'est pas encore à jour : réessaie dans un moment");
            return r;
        }

        // Le nom chez Cloudflare, ou null si aucun Worker ne le porte.
        static Dictionary<string, object> Branche(string nom)
        {
            return Json.Dicos(CompteCloudflare.Appeler("GET", Api + "/domains?hostname=" + Uri.EscapeDataString(nom)), "result").FirstOrDefault(d => Json.Texte(d, "hostname") == nom);
        }

        // Une fois le registre changé, l'adresse l'est aussi : un nom qui n'a pas pu être rendu n'est pas un échec
        // (il montre encore le site), mais le journal le dit.
        public static string ResteBranche;
        static void Rendre(string nom)
        {
            try { Debrancher(nom); }
            catch (Exception ex) { ResteBranche = nom + " (" + ex.Message + ")"; }
        }

        // Seulement s'il mène à notre site.
        static void Debrancher(string nom)
        {
            var d = Branche(nom);
            if (d != null && Json.Texte(d, "service") == Worker) CompteCloudflare.Appeler("DELETE", Api + "/domains/" + Json.Texte(d, "id"));
        }

        static Exception Pris(string nom) { return new Exception("quelque chose utilise déjà " + nom + " : choisis un autre nom"); }

        public static string Mettre(string sousDomaine, string domaine, string zone, Action<string> attend, CancellationToken arret)
        {
            if (!Regex.IsMatch(sousDomaine ?? "", "^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")) throw new Exception("le nom : lettres sans accent, chiffres ou tirets");
            attend("travail");
            Installation.RetrouverCompte(Connexion.Installation);
            string nom = sousDomaine + "." + domaine, avant = Json.Texte(Noter(nom, true), "site");
            var place = Branche(nom);
            if (place != null && Json.Texte(place, "service") != Worker) throw Pris(nom);
            bool neuf = place == null;
            if (neuf)
            {
                // Sans « override » : Cloudflare refuse un nom qui a déjà une adresse (A, CNAME) ou un autre Worker
                // (409, codes 100117 et 100116, vus en vrai le 23/12/2026). C'est ce refus qui protège le nom :
                // son « changeset » ne signale pas ces entrées-là.
                try { CompteCloudflare.Appeler("PUT", Api + "/domains", new Dictionary<string, object> { { "hostname", nom }, { "zone_id", zone }, { "service", Worker }, { "environment", "production" } }); }
                catch (CloudflareException ex) { if (ex.Statut == 409) throw Pris(nom); throw; }
            }
            try
            {
                attend("certificat");
                Attendre(nom, arret);
                Noter(nom, false);
            }
            catch (Exception)
            {
                // Rien à moitié : le nom redevient libre, le site n'a pas bougé. Sauf si le registre l'a noté
                // (réponse perdue en route) ou ne répond pas : on le laisse branché.
                if (neuf) try { if (Json.Texte(Demander("GET", null), "site") != nom) Debrancher(nom); } catch (Exception) { }
                throw;
            }
            if (avant != null && avant != nom) Rendre(avant);
            return nom;
        }

        // Le certificat met de quelques secondes à quelques minutes.
        static void Attendre(string nom, CancellationToken arret)
        {
            var fin = DateTime.UtcNow.AddMilliseconds(Pause * 180.0);
            string raison;
            int refus = 0;   // réponses qui ne viendront pas du site, même en attendant le certificat
            do
            {
                // D'abord la pause : demandé trop tôt, « ce nom n'existe pas » serait retenu en route.
                arret.WaitHandle.WaitOne(Pause);
                arret.ThrowIfCancellationRequested();
                Installation.OublierNoms();
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(string.Format(Forme, nom));
                    req.UserAgent = "Cloudex";
                    req.Timeout = req.ReadWriteTimeout = 15000;
                    using (var rep = (HttpWebResponse)req.GetResponse())
                    using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                    {
                        var d = Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object>;
                        if (d != null && d.ContainsKey("serveurs")) return;
                    }
                    raison = "autre chose répond à sa place";
                    refus++;
                }
                catch (WebException ex)
                {
                    var rep = ex.Response as HttpWebResponse;
                    raison = ex.Message;
                    // Règle de sécurité que la personne a mise sur son domaine (robots, pays…).
                    if (rep != null && rep.StatusCode == HttpStatusCode.Forbidden) { raison = "une protection de ce domaine chez Cloudflare le bloque"; refus++; }
                }
                catch (ArgumentException) { raison = "autre chose répond à sa place"; refus++; }
            }
            while (DateTime.UtcNow < fin && refus < 12);
            throw new Exception("ton site ne répond pas encore à " + nom + " (" + raison + "). Rien n'a changé : réessaie plus tard");
        }

        // Retour à l'adresse de workers.dev. Le registre d'abord : coupé en route, le site a toujours une adresse qui marche.
        public static string Retirer()
        {
            Installation.RetrouverCompte(Connexion.Installation);
            var d = Demander("GET", null);
            string site = Json.Texte(d, "site");
            if (site == null) return null;
            Noter(null, false);
            Rendre(site);
            return Json.Texte(d, "origine");
        }

        // Le nom a été débranché chez Cloudflare, ou le domaine a quitté le compte : le site revient à
        // workers.dev, dont l'adresse est rendue (null : rien à changer). Seulement si Cloudflare l'affirme pour
        // le bon compte : une panne n'apprend rien.
        public static string Verifier()
        {
            var d = Demander("GET", null);
            string site = Json.Texte(d, "site");
            if (site == null || Installation.NomDe(CompteCloudflare.Compte) != Connexion.Installation) return null;
            var place = Branche(site);
            string domaine = site.Substring(site.IndexOf('.') + 1);
            if (place != null && Json.Texte(place, "service") == Worker
                && Json.Dicos(CompteCloudflare.Appeler("GET", "/zones?status=active&account.id=" + CompteCloudflare.Compte + "&name=" + Uri.EscapeDataString(domaine)), "result").Count > 0) return null;
            // avant : un autre PC de l'admin a pu le changer entre-temps.
            var r = Demander("POST", new Dictionary<string, object> { { "site", null }, { "avant", site } });
            return r.ContainsKey("site") && r["site"] == null ? Json.Texte(d, "origine") : null;
        }
    }

    static class Desec
    {
        public static string Api = "https://desec.io/api/v1";   // changée par les essais
        public static int Pause = 8000;                          // entre deux regards sur le mail cliqué (600 par heure au plus)
        const string Fin = ".dedyn.io";
        static readonly TimeSpan Validite = TimeSpan.FromHours(12);   // du lien reçu par mail

        class Reponse
        {
            public int Statut;
            public object Donnees;
            public Dictionary<string, object> Dico { get { return Donnees as Dictionary<string, object>; } }
        }

        static string Fichier { get { return Path.Combine(Chemins.App, "desec.json"); } }

        static Reponse Appeler(string methode, string chemin, object corps, string jeton)
        {
            var req = (HttpWebRequest)WebRequest.Create(Api + chemin);
            req.Method = methode;
            req.UserAgent = "Cloudex";
            req.Timeout = req.ReadWriteTimeout = 30000;
            if (jeton != null) req.Headers["Authorization"] = "Token " + jeton;
            if (corps != null || methode == "POST")
            {
                byte[] octets = Encoding.UTF8.GetBytes(corps == null ? "" : Json.Serialiseur.Serialize(corps));
                req.ContentType = "application/json";
                req.ContentLength = octets.Length;
                using (var flux = req.GetRequestStream()) flux.Write(octets, 0, octets.Length);
            }
            HttpWebResponse rep;
            try { rep = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                if (ex.Response == null) throw new Exception("deSEC ne répond pas : vérifie ta connexion à Internet.");
                rep = (HttpWebResponse)ex.Response;
            }
            using (rep)
            using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
            {
                var r = new Reponse { Statut = (int)rep.StatusCode };
                try { r.Donnees = Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()); }
                catch (ArgumentException) { }
                if (r.Statut == 429) throw new Exception("deSEC demande d'attendre un peu : réessaie dans quelques minutes.");
                if (r.Statut >= 500) throw new Exception("deSEC est en panne pour l'instant (erreur " + r.Statut + ") : réessaie plus tard.");
                return r;
            }
        }

        // { id, image } : l'image (PNG en base64) dont recopier les lettres. Ne sert qu'une fois.
        public static Dictionary<string, object> Captcha()
        {
            var r = Appeler("POST", "/captcha/", null, null);
            if (Json.Texte(r.Dico, "challenge") == null) throw new Exception("deSEC n'a pas donné d'image à recopier : réessaie.");
            return new Dictionary<string, object> { { "id", Json.Texte(r.Dico, "id") }, { "image", Json.Texte(r.Dico, "challenge") } };
        }

        static void VerifierNom(string nom)
        {
            if (!Regex.IsMatch(nom ?? "", "^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")) throw new Exception("Le nom : lettres minuscules, chiffres ou tirets.");
        }

        // Demande de compte en cours (mail envoyé, lien pas encore cliqué) : gardée pour survivre à une
        // appli fermée entre-temps, le mot de passe chiffré par Windows. null : aucune.
        public static Dictionary<string, object> EnAttente()
        {
            try
            {
                var d = Json.Lire(Fichier);
                return DateTime.UtcNow - new DateTime(Json.Nombre(d, "depuis"), DateTimeKind.Utc) < Validite ? d : null;
            }
            catch { return null; }
        }

        static void Oublier() { try { File.Delete(Fichier); } catch { } }

        // La personne n'attend plus ce mail. Le mot de passe reste : si elle redonne la même adresse mail,
        // deSEC garde le premier compte (et son lien) sans le dire.
        public static void Annuler()
        {
            var d = EnAttente();
            if (d == null) return;
            d["annule"] = true;
            Json.Ecrire(Fichier, d);
        }

        // Crée le compte et son domaine ; deSEC envoie un mail dont le lien les active (voir AttendreMail).
        public static void Inscrire(string nom, string mail, string captcha, string lettres)
        {
            VerifierNom(nom);
            // Même adresse redemandée : deSEC garde le premier mot de passe, sans le dire.
            var avant = EnAttente();
            var motsDePasse = (avant == null ? null : Json.Dico(avant, "motsDePasse")) ?? new Dictionary<string, object>();
            string motDePasse;
            if (motsDePasse.ContainsKey(mail)) motDePasse = MotDePasse(avant, mail);
            else
            {
                motDePasse = CompteCloudflare.Hasard(24);
                motsDePasse = new Dictionary<string, object>(motsDePasse);
                motsDePasse[mail] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(motDePasse), null, DataProtectionScope.CurrentUser));
            }
            Json.Ecrire(Fichier, new Dictionary<string, object> { { "nom", nom }, { "mail", mail }, { "depuis", DateTime.UtcNow.Ticks }, { "motsDePasse", motsDePasse } });
            // Réponse perdue en route : la demande reste gardée, le compte existe peut-être.
            var r = Appeler("POST", "/auth/", new Dictionary<string, object>
            {
                { "email", mail }, { "password", motDePasse }, { "domain", nom + Fin }, { "outreach_preference", false },
                { "captcha", new Dictionary<string, object> { { "id", captcha }, { "solution", (lettres ?? "").Trim() } } }
            }, null);
            if (r.Statut == 202) return;
            // Refusée : la demande d'avant revient, avec le mot de passe du compte qu'elle a peut-être créé.
            if (avant == null) Oublier(); else Json.Ecrire(Fichier, avant);
            if (r.Dico != null && r.Dico.ContainsKey("captcha")) throw new Exception("Les lettres ne correspondent pas à l'image : essaie avec celle-ci.");
            if (r.Dico != null && r.Dico.ContainsKey("domain")) throw new Exception(nom + Fin + " est déjà pris : choisis un autre nom.");
            if (r.Dico != null && r.Dico.ContainsKey("email")) throw new Exception("deSEC refuse cette adresse mail : vérifie-la.");
            throw new Exception("deSEC refuse l'inscription (" + (Json.Texte(r.Dico, "detail") ?? "erreur " + r.Statut) + ").");
        }

        static string MotDePasse(Dictionary<string, object> attente, string mail)
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Json.Texte(Json.Dico(attente, "motsDePasse"), mail)), null, DataProtectionScope.CurrentUser));
        }

        // Attend le clic dans le mail, puis relie le domaine : le compte n'ouvre qu'après. Rend le domaine.
        public static string AttendreMail(CancellationToken arret)
        {
            while (true)
            {
                arret.ThrowIfCancellationRequested();
                var attente = EnAttente();
                if (attente == null) { Oublier(); throw new Exception("Le lien du mail n'est plus valable : recommence."); }
                string session = null;
                string mail = Json.Texte(attente, "mail");
                try { session = Ouvrir(mail, MotDePasse(attente, mail)); }
                catch (CryptographicException) { Oublier(); throw new Exception("La demande de compte deSEC n'est plus lisible sur ce PC : recommence."); }
                catch (Exception) { }   // réseau coupé un instant
                if (session != null)
                {
                    arret.ThrowIfCancellationRequested();   // une autre demande a pris la suite
                    string domaine = Terminer(session, Json.Texte(attente, "nom"));
                    Oublier();
                    return domaine;
                }
                arret.WaitHandle.WaitOne(Pause);
            }
        }

        // Un compte deSEC déjà là : son adresse dedyn.io, ou une neuve s'il n'en a pas (une par compte).
        public static string Connecter(string nom, string mail, string motDePasse)
        {
            string session = Ouvrir(mail, motDePasse);
            if (session == null) throw new Exception("deSEC refuse ce mail ou ce mot de passe.");
            string domaine = Terminer(session, nom);
            Oublier();
            return domaine;
        }

        static string Ouvrir(string mail, string motDePasse)
        {
            var r = Appeler("POST", "/auth/login/", new Dictionary<string, object> { { "email", mail }, { "password", motDePasse } }, null);
            return r.Statut == 200 ? Json.Texte(r.Dico, "token") : null;
        }

        static string Terminer(string session, string nom)
        {
            try
            {
                var r = Appeler("GET", "/domains/", null, session);
                if (r.Statut == 403) throw new Exception("Ce compte deSEC demande un second code à la connexion : Cloudex ne sait pas encore le faire. Prends une autre adresse mail.");
                var domaines = (r.Donnees as object[] ?? new object[0]).Select(d => Json.Texte(d as Dictionary<string, object>, "name")).ToArray();
                string domaine = domaines.FirstOrDefault(d => d == nom + Fin) ?? domaines.FirstOrDefault(d => d != null && d.EndsWith(Fin));
                if (domaine == null)
                {
                    VerifierNom(nom);
                    domaine = nom + Fin;
                    r = Appeler("POST", "/domains/", new Dictionary<string, object> { { "name", domaine } }, session);
                    if (r.Statut == 400) throw new Exception(domaine + " est déjà pris : choisis un autre nom.");
                    if (r.Statut != 201) throw new Exception("deSEC refuse de créer " + domaine + " (" + (Json.Texte(r.Dico, "detail") ?? "erreur " + r.Statut) + ").");
                }
                // Jeton du Worker : il n'écrit que dans ce domaine, et ne peut rien d'autre sur le compte.
                r = Appeler("POST", "/auth/tokens/", new Dictionary<string, object> { { "name", "Cloudex" } }, session);
                string jeton = Json.Texte(r.Dico, "token"), id = Json.Texte(r.Dico, "id");
                if (jeton == null) throw new Exception("deSEC n'a pas donné d'accès au domaine (erreur " + r.Statut + ").");
                bool relie = false;
                try
                {
                    foreach (string pour in new[] { null, domaine })
                    {
                        r = Appeler("POST", "/auth/tokens/" + id + "/policies/rrsets/", new Dictionary<string, object>
                            { { "domain", pour }, { "subname", null }, { "type", null }, { "perm_write", pour != null } }, session);
                        if (r.Statut != 201) throw new Exception("deSEC n'a pas limité l'accès au domaine (erreur " + r.Statut + ").");
                    }
                    if (Adresses.Relier(domaine, "desec", null, jeton) != null) throw new Exception("Ton cloud n'arrive pas à lire " + domaine + " chez deSEC : réessaie.");
                    relie = true;
                }
                finally
                {
                    if (!relie) try { Appeler("DELETE", "/auth/tokens/" + id + "/", null, session); } catch { }
                }
                return domaine;
            }
            finally { try { Appeler("POST", "/auth/logout/", null, session); } catch { } }
        }
    }
}
