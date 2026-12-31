// Le jeton de renouvellement change à chaque usage. Chaque étape regarde ce qui est déjà là : relancer reprend.
// app\connexion.txt n'est écrit qu'à la fin.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cloudex
{
    class CloudflareException : Exception
    {
        public readonly int Statut;
        public readonly long[] Codes;
        public CloudflareException(int statut, long[] codes, string message) : base(message) { Statut = statut; Codes = codes; }
    }

    static class CompteCloudflare
    {
        // Pas un secret (PKCE). Vide : « Créer mes serveurs » n'est pas proposé.
        public static string Client = "a53cea7069cdc534cddab6759a954e6e";
        public static string Autorisation = "https://dash.cloudflare.com/oauth2/auth";
        public static string Jetons = "https://dash.cloudflare.com/oauth2/token";
        public static string Api = "https://api.cloudflare.com/client/v4";
        // Sans la création de jetons : Cloudflare la décoche d'office. « admin » et pas « edit » pour les Workers : seul lui
        // choisit le nom workers.dev d'un compte neuf.
        const string Droits = "workers-scripts.admin workers-r2.write zone.read account-settings.read account-analytics.read user-details.read offline_access";
        // Sur 127.0.0.1, Cloudflare accepte n'importe quel port.
        const int PortHabituel = 47600;

        static readonly object verrou = new object();
        static string acces, renouvellement;
        static DateTime finAcces;

        public static string Compte, Mail;

        static string Fichier { get { return Path.Combine(Chemins.AppGroupe, "cloudflare.json"); } }

        public static void Charger()
        {
            try
            {
                var d = Json.Lire(Fichier);
                Compte = Json.Texte(d, "compte");
                Mail = Json.Texte(d, "mail");
                if (Json.Texte(d, "jeton") == null) { renouvellement = null; return; }
                renouvellement = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Json.Texte(d, "jeton")), null, DataProtectionScope.CurrentUser));
            }
            catch { renouvellement = null; }
        }

        public static void Enregistrer()
        {
            if (renouvellement == null) return;
            Json.Ecrire(Fichier, new Dictionary<string, object>
            {
                { "compte", Compte }, { "mail", Mail },
                { "jeton", Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(renouvellement), null, DataProtectionScope.CurrentUser)) }
            });
        }

        public static void Oublier()
        {
            lock (verrou) { acces = renouvellement = null; Compte = Mail = null; }
            try { File.Delete(Fichier); } catch { }
        }

        public static bool Relie { get { return renouvellement != null || acces != null; } }

        public static string Hasard(int octets)
        {
            var o = new byte[octets];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(o);
            return Convert.ToBase64String(o).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static void Connecter(Action<string> ouvrir, CancellationToken jeton)
        {
            var d = Autoriser(Droits, ouvrir, jeton);
            lock (verrou) Garder(d);
        }

        // Le jeton de renouvellement du DNS est confié au Worker (il tient le DNS PC éteint), jamais gardé ici.
        public static string AutoriserDns(Action<string> ouvrir, CancellationToken jeton)
        {
            string r = Json.Texte(Autoriser("dns.write zone.read offline_access", ouvrir, jeton), "refresh_token");
            if (r == null) throw new Exception("Cloudflare n'a pas donné d'accès durable à tes domaines. Recommence.");
            return r;
        }

        public static List<Dictionary<string, object>> Domaines()
        {
            return Json.Dicos(Appeler("GET", "/zones?per_page=50&status=active" + (Compte == null ? "" : "&account.id=" + Compte)), "result");
        }

        static Dictionary<string, object> Autoriser(string droits, Action<string> ouvrir, CancellationToken jeton)
        {
            string verificateur = Hasard(48), etat = Hasard(24), defi;
            using (var sha = SHA256.Create())
                defi = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(verificateur))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var ecoute = Ecouter();
            string code = null, refus = null;
            var recu = new ManualResetEvent(false);
            try
            {
                string retour = "http://127.0.0.1:" + ((IPEndPoint)ecoute.LocalEndpoint).Port + "/retour";
                var fil = new Thread(() =>
                {
                    while (true)
                    {
                        TcpClient client;
                        try { client = ecoute.AcceptTcpClient(); }
                        catch { return; }
                        // Un fil par connexion : un navigateur en ouvre d'avance sans rien y dire.
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try
                            {
                                using (client)
                                {
                                    var p = Requete(client);
                                    if (p == null) return;
                                    string c, e, s;
                                    p.TryGetValue("code", out c); p.TryGetValue("error", out e); p.TryGetValue("state", out s);
                                    bool bon = s == etat && (c != null || e != null);
                                    Repondre(client, bon, c != null);
                                    if (!bon) return;
                                    lock (recu) { if (code == null && refus == null) { code = c; if (c == null) refus = e; } }
                                    recu.Set();
                                }
                            }
                            catch { }
                        });
                    }
                }) { IsBackground = true, Name = "Retour de Cloudflare" };
                fil.Start();
                ouvrir(Autorisation + "?response_type=code&client_id=" + Uri.EscapeDataString(Client) + "&redirect_uri=" + Uri.EscapeDataString(retour)
                    + "&scope=" + Uri.EscapeDataString(droits) + "&state=" + etat + "&code_challenge=" + defi + "&code_challenge_method=S256");
                WaitHandle.WaitAny(new[] { recu, jeton.WaitHandle });
                jeton.ThrowIfCancellationRequested();
                if (code == null) throw new Exception(refus == "access_denied" ? "Tu as refusé l'accès sur la page de Cloudflare." : "Cloudflare a refusé la connexion (" + refus + ").");
                return Echanger(new Dictionary<string, string>
                {
                    { "grant_type", "authorization_code" }, { "code", code }, { "redirect_uri", retour }, { "client_id", Client }, { "code_verifier", verificateur }
                });
            }
            finally { ecoute.Stop(); }
        }

        static TcpListener Ecouter()
        {
            var ecoute = new TcpListener(IPAddress.Loopback, PortHabituel);
            try { ecoute.Start(); return ecoute; }
            catch (SocketException) { }
            ecoute = new TcpListener(IPAddress.Loopback, 0);
            ecoute.Start();
            return ecoute;
        }

        static Dictionary<string, string> Requete(TcpClient client)
        {
            client.ReceiveTimeout = client.SendTimeout = 10000;
            var lecteur = new StreamReader(client.GetStream(), Encoding.ASCII, false, 1024, true);
            string ligne = lecteur.ReadLine();
            string l;
            while (!string.IsNullOrEmpty(l = lecteur.ReadLine())) { }
            var m = Regex.Match(ligne ?? "", @"^GET /retour\?(\S{1,8000}) HTTP/");
            if (!m.Success) return null;
            var p = new Dictionary<string, string>();
            foreach (var kv in m.Groups[1].Value.Split('&'))
            {
                int i = kv.IndexOf('=');
                if (i > 0) p[kv.Substring(0, i)] = Uri.UnescapeDataString(kv.Substring(i + 1).Replace('+', ' '));
            }
            return p;
        }

        static void Repondre(TcpClient client, bool bon, bool accepte)
        {
            string titre = !bon ? "Cette page n'est plus valable" : accepte ? "C'est bon" : "Accès refusé";
            string texte = !bon ? "Recommence depuis Cloudex." : accepte ? "Tu peux fermer cette page et revenir dans Cloudex." : "Reviens dans Cloudex pour recommencer.";
            byte[] corps = Encoding.UTF8.GetBytes("<!doctype html><html lang=\"fr\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>Cloudex</title>"
                + "<style>body{margin:0;height:100vh;display:grid;place-content:center;gap:12px;padding:24px;background:#2b2926;color:#f4f1ea;font:16px/24px 'Segoe UI',system-ui,sans-serif}"
                + "h1{margin:0;font-size:24px;line-height:32px}p{margin:0;color:#b0a99e}</style><h1>" + titre + "</h1><p>" + texte + "</p></html>");
            byte[] tete = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + corps.Length
                + "\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
            var flux = client.GetStream();
            flux.Write(tete, 0, tete.Length);
            flux.Write(corps, 0, corps.Length);
            flux.Flush();
        }

        static Dictionary<string, object> Echanger(Dictionary<string, string> champs)
        {
            byte[] corps = Encoding.ASCII.GetBytes(string.Join("&", champs.Select(c => c.Key + "=" + Uri.EscapeDataString(c.Value))));
            int statut;
            var d = Appel("POST", Jetons, corps, "application/x-www-form-urlencoded", null, out statut);
            if (Json.Texte(d, "access_token") == null)
            {
                // Le compte choisi reste noté : c'est là que sont ses mondes et ses domaines.
                if (champs["grant_type"] == "refresh_token" && Json.Texte(d, "error") == "invalid_grant")
                {
                    acces = renouvellement = null;
                    try { Json.Ecrire(Fichier, new Dictionary<string, object> { { "compte", Compte }, { "mail", Mail } }); } catch { }
                }
                throw new CloudflareException(statut, new long[0], "Cloudflare n'a pas confirmé la connexion (" + (Json.Texte(d, "error") ?? "erreur " + statut) + "). Recommence.");
            }
            return d;
        }

        static void Garder(Dictionary<string, object> d)
        {
            acces = Json.Texte(d, "access_token");
            finAcces = DateTime.UtcNow.AddSeconds(Math.Max(60, Json.Nombre(d, "expires_in")) - 60);
            renouvellement = Json.Texte(d, "refresh_token") ?? renouvellement;
            // Tout de suite : l'ancien jeton de renouvellement ne sert plus.
            Enregistrer();
        }

        static string Acces(bool neuf)
        {
            lock (verrou)
            {
                if (acces != null && !neuf && DateTime.UtcNow < finAcces) return acces;
                if (renouvellement == null) throw new CloudflareException(401, new long[0], "La connexion à Cloudflare a expiré. Reconnecte-toi.");
                Garder(Echanger(new Dictionary<string, string> { { "grant_type", "refresh_token" }, { "refresh_token", renouvellement }, { "client_id", Client } }));
                return acces;
            }
        }

        static Dictionary<string, object> Appel(string methode, string url, byte[] corps, string type, string porteur, out int statut)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = methode;
            req.UserAgent = "Cloudex";
            req.Timeout = req.ReadWriteTimeout = 60000;
            if (porteur != null) req.Headers["Authorization"] = "Bearer " + porteur;
            if (corps != null)
            {
                req.ContentType = type;
                req.ContentLength = corps.Length;
                using (var flux = req.GetRequestStream()) flux.Write(corps, 0, corps.Length);
            }
            HttpWebResponse rep;
            try { rep = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                if (ex.Response == null) throw new Exception("Cloudflare ne répond pas. Vérifie ta connexion à Internet.");
                rep = (HttpWebResponse)ex.Response;
            }
            using (rep)
            using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
            {
                statut = (int)rep.StatusCode;
                try { return Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
                catch (ArgumentException) { return new Dictionary<string, object>(); }
            }
        }

        public static Dictionary<string, object> Appeler(string methode, string chemin, object corps = null)
        {
            return Envoyer(methode, chemin, corps == null ? null : Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(corps)), "application/json");
        }

        public static Dictionary<string, object> Envoyer(string methode, string chemin, byte[] corps, string type)
        {
            int statut;
            var d = Appel(methode, Api + chemin, corps, type, Acces(false), out statut);
            if (statut == 401) d = Appel(methode, Api + chemin, corps, type, Acces(true), out statut);
            if (Json.Vrai(d, "success")) return d;
            var erreurs = Json.Dicos(d, "errors");
            string message = string.Join(" ; ", erreurs.Select(e => Json.Texte(e, "message")).Where(m => !string.IsNullOrEmpty(m)));
            throw new CloudflareException(statut, erreurs.Select(e => Json.Nombre(e, "code")).ToArray(),
                "Cloudflare répond : " + (message == "" ? "erreur " + statut : message));
        }

        public static Dictionary<string, object> Interroger(string requete, Dictionary<string, object> variables)
        {
            byte[] corps = Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(new Dictionary<string, object> { { "query", requete }, { "variables", variables } }));
            int statut;
            var d = Appel("POST", Api + "/graphql", corps, "application/json", Acces(false), out statut);
            if (statut == 401) d = Appel("POST", Api + "/graphql", corps, "application/json", Acces(true), out statut);
            var data = Json.Dico(d, "data");
            if (data == null) throw new CloudflareException(statut, new long[0], "Cloudflare n'a pas donné ses statistiques (erreur " + statut + ").");
            return data;
        }
    }

    // Rangée avec le nom du cloud qu'elle ouvre, pour ne jamais l'envoyer à un autre.
    static class CleInstallee
    {
        public static string Lire(string installation)
        {
            try
            {
                var d = Json.LirePrecieux(Chemins.CleAdminInstallee);
                if (installation == null || Json.Texte(d, "cloud") != installation) return null;
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Json.Texte(d, "cle")), null, DataProtectionScope.CurrentUser));
            }
            catch { return null; }
        }

        // Écrite avant d'être envoyée au Worker : une relance reprend la même.
        public static string LireOuCreer(string installation)
        {
            string cle = Lire(installation);
            if (cle != null) return cle;
            cle = CompteCloudflare.Hasard(32);
            Json.Ecrire(Chemins.CleAdminInstallee, new Dictionary<string, object>
            {
                { "cloud", installation }, { "cle", Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(cle), null, DataProtectionScope.CurrentUser)) }
            });
            return cle;
        }
    }

    class Installation
    {
        public string Etape = "compte", Attend, Erreur;
        public List<Dictionary<string, object>> Comptes = new List<Dictionary<string, object>>();
        public string Site;
        public string[] Codes = new string[0];
        public bool Finie;

        readonly Action change;
        readonly Action<string> ouvrir;
        readonly CancellationToken jeton;
        readonly string machine;
        readonly AutoResetEvent choisi = new AutoResetEvent(false);
        string compte;
        public static int Pause = 5000;
        public static string FormeCloud = "https://{0}.{1}.workers.dev";

        public Installation(string machine, Action change, Action<string> ouvrir, CancellationToken jeton)
        {
            this.machine = machine; this.change = change; this.ouvrir = ouvrir; this.jeton = jeton;
        }

        public Dictionary<string, object> Vue()
        {
            return new Dictionary<string, object>
            {
                { "type", "installation" }, { "etape", Etape }, { "attend", Attend }, { "erreur", Erreur }, { "fini", Finie },
                { "mail", CompteCloudflare.Mail }, { "site", Site }, { "serveurs", Codes.Length },
                { "comptes", Attend == "compte" ? Comptes.Select(c => new Dictionary<string, object> { { "id", Json.Texte(c, "id") }, { "nom", Json.Texte(c, "name") } }).ToArray() : null }
            };
        }

        void Dire(string etape, string attend = null)
        {
            jeton.ThrowIfCancellationRequested();
            if (Etape == etape && Attend == attend) return;
            Etape = etape; Attend = attend;
            change();
        }

        void Patienter(int ms)
        {
            jeton.WaitHandle.WaitOne(ms);
            jeton.ThrowIfCancellationRequested();
        }

        public void Choisir(string id)
        {
            if (Attend != "compte" || !Comptes.Any(c => Json.Texte(c, "id") == id)) return;
            compte = id;
            choisi.Set();
        }

        public void OuvrirPage()
        {
            if (Attend == "carte") ouvrir("https://dash.cloudflare.com/" + compte + "/r2/overview");
            else if (Attend == "mail") ouvrir("https://dash.cloudflare.com/profile");
            else if (Attend == "navigateur" && page != null) ouvrir(page);
        }
        string page;

        public void Lancer()
        {
            if (!CompteCloudflare.Relie)
            {
                Dire("compte", "navigateur");
                CompteCloudflare.Connecter(p => { page = p; ouvrir(p); }, jeton);
            }
            Dire("compte");
            ChoisirCompte();
            string api = "/accounts/" + compte;
            var plan = LirePlan(Ressource("installation.json"));

            Dire("stockage");
            Stockage(api, Json.Texte(plan, "seau"));

            Dire("cloud");
            string sous = SousDomaine(api);
            var presents = new HashSet<string>(Json.Dicos(CompteCloudflare.Appeler("GET", api + "/workers/scripts"), "result").Select(s => Json.Texte(s, "id")));
            var workers = Json.Dicos(plan, "workers");
            // Avant de toucher à quoi que ce soit : un Worker qui porte déjà un de ces noms est bien à Cloudex.
            var enPlace = workers.Where(w => presents.Contains(Json.Texte(w, "nom"))).ToDictionary(w => Json.Texte(w, "nom"), w => Reconnaitre(api, w));
            string admin = CleInstallee.LireOuCreer(sous);
            string cleSite = workers.Where(w => Json.Textes(w, "secrets").Contains("CLE_SITE")).All(w => presents.Contains(Json.Texte(w, "nom"))) ? null : CompteCloudflare.Hasard(32);
            string cloud = null;
            foreach (var w in workers)
            {
                string nom = Json.Texte(w, "nom");
                Dire(Json.Texte(w, "etape"));
                var secrets = new Dictionary<string, string>();
                foreach (var s in Json.Textes(w, "secrets"))
                {
                    if (s == "ADMIN") secrets[NomCleAdmin()] = admin;
                    // Un cloud en place garde sa CLE_SITE : elle nomme ses comptes (canal.js).
                    else if (s == "CLE_SITE") { if (cleSite != null) secrets[Json.Texte(w, "etape") == "cloud" && presents.Contains(nom) ? "PREUVE_SITE" : s] = cleSite; }
                    // POIVRE : tous les comptes en dépendent, jamais refait une fois en ligne.
                    else if (!presents.Contains(nom)) secrets[s] = CompteCloudflare.Hasard(32);
                }
                string script = api + "/workers/scripts/" + nom;
                if (!presents.Contains(nom)) Deployer(script, w, sous, secrets, true);
                // Un cloud plus vieux ne connaît pas PREUVE_SITE. MettreAJour passe ensuite sur tous les Workers.
                else if (secrets.ContainsKey("PREUVE_SITE") && CloudEnRetard(VersionDe(enPlace[nom]))) Deployer(script, w, sous, new Dictionary<string, string>(), false, VersionDe(enPlace[nom]));
                if (presents.Contains(nom)) foreach (var s in secrets)
                    CompteCloudflare.Appeler("PUT", script + "/secrets", new Dictionary<string, object> { { "name", s.Key }, { "text", s.Value }, { "type", "secret_text" } });
                jeton.ThrowIfCancellationRequested();
                Ouvrir(script, w);
                if (cloud == null) cloud = string.Format(FormeCloud, nom, sous);
                if (Json.Texte(w, "etape") == "site") Site = nom + "." + sous + ".workers.dev";
            }
            Codes = AttendreCloud(cloud, admin);   // Site aussi, s'il est sur un domaine de la personne
            jeton.ThrowIfCancellationRequested();
            Nuage.NeufJusqua = DateTime.UtcNow.AddMinutes(2);
            Connexion.Url = cloud;
            Connexion.Enregistrer();
            Finie = true;
            change();
        }

        void ChoisirCompte()
        {
            CompteCloudflare.Mail = Json.Texte(Json.Dico(CompteCloudflare.Appeler("GET", "/user"), "result"), "email");
            Comptes = Json.Dicos(CompteCloudflare.Appeler("GET", "/accounts?per_page=50"), "result");
            if (Comptes.Count == 0) CompteCloudflare.Oublier();
            if (Comptes.Count == 0) throw new Exception("Cloudflare ne donne accès à aucun compte. Recommence, et choisis ton compte sur sa page.");
            compte = Comptes.Any(c => Json.Texte(c, "id") == CompteCloudflare.Compte) ? CompteCloudflare.Compte : null;
            if (compte == null && Comptes.Count == 1) compte = Json.Texte(Comptes[0], "id");
            if (compte == null)
            {
                Dire("compte", "compte");
                WaitHandle.WaitAny(new WaitHandle[] { choisi, jeton.WaitHandle });
            }
            jeton.ThrowIfCancellationRequested();
            CompteCloudflare.Compte = compte;
            CompteCloudflare.Enregistrer();
        }

        // R2 demande un moyen de paiement, même gratuit.
        void Stockage(string api, string seau)
        {
            while (true)
            {
                try
                {
                    CreerSeau(api, seau);
                    return;
                }
                catch (CloudflareException ex)
                {
                    if (!ex.Codes.Contains(10042) && ex.Message.IndexOf("enable R2", StringComparison.OrdinalIgnoreCase) < 0) throw;
                }
                Dire("stockage", "carte");
                Patienter(Pause);
            }
        }

        static void CreerSeau(string api, string seau)
        {
            var seaux = Json.Dicos(Json.Dico(CompteCloudflare.Appeler("GET", api + "/r2/buckets?name_contains=" + seau), "result"), "buckets");
            if (!seaux.Any(s => Json.Texte(s, "name") == seau))
                CompteCloudflare.Appeler("POST", api + "/r2/buckets", new Dictionary<string, object> { { "name", seau } });
        }

        public static void RefaireSeau(string sous)
        {
            RetrouverCompte(sous);
            CreerSeau("/accounts/" + CompteCloudflare.Compte, Json.Texte(LirePlan(Ressource("installation.json")), "seau"));
        }

        // Il se voit dans les codes et l'adresse du site : jamais tiré du nom ou du mail de la personne.
        string SousDomaine(string api)
        {
            for (int essai = 0; ; essai++)
            {
                string sous = null;
                try { sous = Json.Texte(Json.Dico(CompteCloudflare.Appeler("GET", api + "/workers/subdomain"), "result"), "subdomain"); }
                catch (CloudflareException ex) { if (ex.Statut != 404 && !ex.Codes.Contains(10007)) throw; }
                if (!string.IsNullOrEmpty(sous)) return sous;
                try
                {
                    CompteCloudflare.Appeler("PUT", api + "/workers/subdomain", new Dictionary<string, object> { { "subdomain", "cloudex-" + NomAuHasard(6) } });
                    Dire("cloud");
                }
                catch (CloudflareException ex)
                {
                    if (ex.Message.IndexOf("verify your email", StringComparison.OrdinalIgnoreCase) >= 0) { essai = 0; Dire("cloud", "mail"); Patienter(Pause); }
                    else if (essai >= 4) throw;
                }
            }
        }

        static string NomAuHasard(int longueur)
        {
            const string lettres = "23456789abcdefghjkmnpqrstuvwxyz";   // ni 0/o ni 1/i/l : le nom se recopie
            var o = new byte[longueur];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(o);
            return new string(o.Select(b => lettres[b % lettres.Length]).ToArray());
        }

        static List<Dictionary<string, object>> Reconnaitre(string api, Dictionary<string, object> w)
        {
            string nom = Json.Texte(w, "nom"), marque = Json.Texte(w, "marque");
            var liaisons = Json.Dicos(Json.Dico(CompteCloudflare.Appeler("GET", api + "/workers/scripts/" + nom + "/settings"), "result"), "bindings");
            if (!liaisons.Any(l => Json.Texte(l, "name") == marque))
                throw new Exception("Ton compte Cloudflare a déjà un Worker « " + nom + " » qui n'est pas celui de Cloudex. Renomme-le ou supprime-le, puis recommence.");
            return liaisons;
        }

        // Une clé par PC : en relier un autre ne coupe pas le premier.
        string NomCleAdmin() { return "ADMIN_" + IdAdmin(machine); }

        public static string IdAdmin(string machine)
        {
            return Nuage.Sha("admin:" + machine).Substring(0, 12).ToUpperInvariant();
        }

        public static void RetirerAdmin(string sous, string id)
        {
            RetrouverCompte(sous);
            string script = "/accounts/" + CompteCloudflare.Compte + "/workers/scripts/" + Json.Texte(Json.Dicos(LirePlan(Ressource("installation.json")), "workers").First(w => Json.Textes(w, "secrets").Contains("ADMIN")), "nom");
            try { CompteCloudflare.Appeler("DELETE", script + "/secrets/ADMIN_" + id); }
            catch (CloudflareException ex) { if (ex.Statut != 404) throw; }
        }

        // Liaison VERSION de chaque Worker : « <version de l'exe>-<empreinte de ses modules> ».
        static string empreinte;
        public static string Marque
        {
            get
            {
                if (empreinte == null)
                    using (var sha = SHA256.Create())
                    {
                        byte[] plan = Ressource("installation.json");
                        var tout = new StringBuilder(Nuage.Hex(sha.ComputeHash(plan)));
                        foreach (var w in Json.Dicos(LirePlan(plan), "workers"))
                            foreach (var m in Json.Dico(w, "modules").Keys) tout.Append(Nuage.Hex(sha.ComputeHash(Ressource(Json.Texte(w, "dossier") + "/" + m))));
                        empreinte = Nuage.Hex(sha.ComputeHash(Encoding.ASCII.GetBytes(tout.ToString()))).Substring(0, 12);
                    }
                return Versions.DeLExe + "-" + empreinte;
            }
        }

        static Dictionary<string, object> LirePlan(byte[] octets)
        {
            return Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)) as Dictionary<string, object>;
        }

        // Un autre PC de l'admin a pu en mettre de plus récents : jamais de retour en arrière.
        public static bool CloudEnRetard(string marque)
        {
            var m = Regex.Match(marque ?? "", "^([0-9]{1,18})-([0-9a-f]{12})$");
            return m.Success && Versions.DeLExe > long.Parse(m.Groups[1].Value) && !Marque.EndsWith("-" + m.Groups[2].Value);
        }

        static string VersionDe(List<Dictionary<string, object>> liaisons)
        {
            return liaisons.Where(l => Json.Texte(l, "name") == "VERSION").Select(l => Json.Texte(l, "text")).FirstOrDefault();
        }

        public static bool QuelquunHeberge()
        {
            var r = Nuage.Appeler("GET", "/admin/serveurs", null, null, Admin.Cle, 15000, "");
            Creation.Verifier(r);
            foreach (var s in Json.Dico(r.Donnees, "serveurs").Values)
            {
                var e = Nuage.Appeler("GET", "/etat", null, null, null, 15000, Json.Texte(s as Dictionary<string, object>, "code"));
                if (!e.Ok || Json.Dico(e.Donnees, "hebergeur") != null) return true;   // illisible : dans le doute, plus tard
            }
            return false;
        }

        // Le cloud en dernier : sa marque dit que tout est passé. Ne crée ni secret, ni classe, ni Worker : le jour où
        // installation.json en gagne un, l'ajouter ici.
        public static void MettreAJour(string sous)
        {
            RetrouverCompte(sous);
            string api = "/accounts/" + CompteCloudflare.Compte;
            var workers = Json.Dicos(LirePlan(Ressource("installation.json")), "workers");
            // /etat peut encore donner la version d'avant juste après une mise à jour.
            string enPlace = VersionDe(workers.Select(w => Reconnaitre(api, w)).ToList()[0]);
            if (enPlace != null && !CloudEnRetard(enPlace)) return;
            foreach (var w in workers.Skip(1).Concat(workers.Take(1)))
            {
                string script = api + "/workers/scripts/" + Json.Texte(w, "nom");
                Deployer(script, w, sous, new Dictionary<string, string>(), false);
                Ouvrir(script, w);
            }
        }

        public static void RetrouverCompte(string sous)
        {
            string compte = new[] { CompteCloudflare.Compte }.Where(c => c != null)
                .Concat(Json.Dicos(CompteCloudflare.Appeler("GET", "/accounts?per_page=50"), "result").Select(c => Json.Texte(c, "id")))
                .FirstOrDefault(c => NomDe(c) == sous);
            if (compte == null)
            {
                CompteCloudflare.Oublier();   // sinon rien ne proposerait plus de se reconnecter
                throw new Exception("Ce compte Cloudflare n'est pas celui de tes serveurs. Reconnecte-toi avec le bon.");
            }
            if (compte != CompteCloudflare.Compte) { CompteCloudflare.Compte = compte; CompteCloudflare.Enregistrer(); }
        }

        static void Ouvrir(string script, Dictionary<string, object> w)
        {
            CompteCloudflare.Appeler("POST", script + "/subdomain", new Dictionary<string, object> { { "enabled", true }, { "previews_enabled", false } });
            string cron = Json.Texte(w, "cron");
            if (cron != null) CompteCloudflare.Appeler("PUT", script + "/schedules", new object[] { new Dictionary<string, object> { { "cron", cron } } });
        }

        public static string NomDe(string compte)
        {
            try { return Json.Texte(Json.Dico(CompteCloudflare.Appeler("GET", "/accounts/" + compte + "/workers/subdomain"), "result"), "subdomain"); }
            catch (CloudflareException ex)
            {
                if (ex.Statut == 401 || ex.Statut == 429 || ex.Statut >= 500) throw;
                return null;
            }
        }

        // Pas neuf : garder les secrets en place, et ne pas recréer les classes.
        static void Deployer(string script, Dictionary<string, object> w, string sous, Dictionary<string, string> secrets, bool neuf, string marque = null)
        {
            var liaisons = Json.Dicos(w, "liaisons");
            foreach (var l in liaisons.Where(l => Json.Texte(l, "text") != null)) l["text"] = Json.Texte(l, "text").Replace("{{SOUS}}", sous);
            liaisons.AddRange(secrets.Select(s => new Dictionary<string, object> { { "type", "secret_text" }, { "name", s.Key }, { "text", s.Value } }));
            liaisons.Add(new Dictionary<string, object> { { "type", "plain_text" }, { "name", "VERSION" }, { "text", marque ?? Marque } });
            var meta = new Dictionary<string, object>
            {
                { "main_module", Json.Texte(w, "principal") }, { "compatibility_date", "2026-06-01" }, { "bindings", liaisons }
            };
            if (Json.Vrai(w, "node")) meta["compatibility_flags"] = new[] { "nodejs_compat" };
            var classes = Json.Textes(w, "classes");
            if (!neuf) meta["keep_bindings"] = new[] { "secret_text" };
            else if (classes.Count > 0) meta["migrations"] = new Dictionary<string, object> { { "new_tag", "v1" }, { "new_sqlite_classes", classes } };
            long cpu = Json.Nombre(w, "cpu");
            if (cpu > 0) meta["limits"] = new Dictionary<string, object> { { "cpu_ms", cpu } };
            try { EnvoyerScript(script, w, meta); }
            catch (CloudflareException ex)
            {
                // Offre gratuite de Workers : pas de réglage du processeur.
                if (cpu == 0 || !Regex.IsMatch(ex.Message, "cpu|limits|plan", RegexOptions.IgnoreCase)) throw;
                meta.Remove("limits");
                EnvoyerScript(script, w, meta);
            }
        }

        static void EnvoyerScript(string script, Dictionary<string, object> w, Dictionary<string, object> meta)
        {
            string limite = "cloudex-" + CompteCloudflare.Hasard(18);
            using (var corps = new MemoryStream())
            {
                Action<string, string, string, byte[]> partie = (nom, fichier, type, octets) =>
                {
                    byte[] tete = Encoding.UTF8.GetBytes("--" + limite + "\r\nContent-Disposition: form-data; name=\"" + nom + "\""
                        + (fichier == null ? "" : "; filename=\"" + fichier + "\"") + "\r\nContent-Type: " + type + "\r\n\r\n");
                    corps.Write(tete, 0, tete.Length);
                    corps.Write(octets, 0, octets.Length);
                    corps.Write(new byte[] { 13, 10 }, 0, 2);
                };
                partie("metadata", null, "application/json", Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(meta)));
                foreach (var m in Json.Dico(w, "modules"))
                {
                    string sorte = (string)m.Value;
                    partie(m.Key, m.Key, sorte == "js" ? "application/javascript+module" : sorte == "wasm" ? "application/wasm" : sorte == "texte" ? "text/plain" : "application/octet-stream",
                        Ressource(Json.Texte(w, "dossier") + "/" + m.Key));
                }
                byte[] fin = Encoding.ASCII.GetBytes("--" + limite + "--\r\n");
                corps.Write(fin, 0, fin.Length);
                CompteCloudflare.Envoyer("PUT", script, corps.ToArray(), "multipart/form-data; boundary=" + limite);
            }
        }

        static byte[] Ressource(string nom)
        {
            var octets = Ressources.Lire(nom);
            if (octets == null) throw new Exception("il manque « " + nom + " » dans cette version de Cloudex");
            return octets;
        }

        [DllImport("dnsapi.dll")]
        static extern uint DnsFlushResolverCache();

        // Sinon Windows garde « ce nom n'existe pas » un bon moment.
        public static void OublierNoms() { try { DnsFlushResolverCache(); } catch { } }

        // Une adresse workers.dev toute neuve met jusqu'à quelques minutes à répondre.
        string[] AttendreCloud(string url, string admin)
        {
            var fin = DateTime.UtcNow.AddMilliseconds(Pause * 72.0);
            string raison = null;
            while (true)
            {
                jeton.ThrowIfCancellationRequested();
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(url + "/admin/serveurs");
                    req.Timeout = req.ReadWriteTimeout = 15000;
                    req.UserAgent = "Cloudex/4";
                    req.Headers["X-Admin"] = admin;
                    req.Headers["X-Salon"] = "appli";
                    using (var rep = (HttpWebResponse)req.GetResponse())
                    using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                    {
                        var d = Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object>;
                        var serveurs = Json.Dico(d, "serveurs");
                        Site = Json.Texte(d, "site") ?? Site;
                        if (serveurs != null)
                            return serveurs.Values.Select(s => Json.Texte(s as Dictionary<string, object>, "code")).Where(c => !string.IsNullOrEmpty(c)).ToArray();
                    }
                }
                catch (WebException ex) { raison = ex.Message; }
                catch (ArgumentException) { raison = "réponse illisible"; }   // page d'attente de Cloudflare
                if (DateTime.UtcNow > fin) throw new Exception("Ton cloud est en place mais ne répond pas encore (" + raison + "). Recommence dans quelques minutes.");
                OublierNoms();
                Patienter(Pause / 5);
            }
        }
    }
}
