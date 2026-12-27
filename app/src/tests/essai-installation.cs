// Essai de l'installation guidée (Installation.cs, Adresses.cs) sur l'exe compilé par mcs, contre un faux
// Cloudflare (essai-installation.mjs) où tourne le vrai Worker : connexion, coupure et reprise, second PC du
// même compte, Worker d'un autre laissé tranquille, adresses des serveurs.
// Usage (verifier.sh) : mono essai-installation.exe <port du faux Cloudflare> <dépôt>, dans un dossier à lui avec
// Cloudex.exe : l'appli écrit dans « app » à côté.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class EssaiInstallation : EssaiCommun
{
    const BindingFlags Tout = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    static string faux, app;
    static Type installation, compte, cleInstallee;


    static string Demander(string methode, string url, string corps = null, string admin = null, string code = null)
    {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = methode;
        if (admin != null) { req.Headers["X-Admin"] = admin; req.Headers["X-Salon"] = "appli"; }
        if (code != null) req.Headers["X-Code"] = code;
        if (corps != null)
        {
            var o = Encoding.UTF8.GetBytes(corps);
            req.ContentType = "application/json"; req.ContentLength = o.Length;
            using (var f = req.GetRequestStream()) f.Write(o, 0, o.Length);
        }
        try { using (var rep = req.GetResponse()) using (var l = new StreamReader(rep.GetResponseStream())) return l.ReadToEnd(); }
        catch (WebException ex) { return "REFUS " + (ex.Response == null ? ex.Message : ((int)((HttpWebResponse)ex.Response).StatusCode).ToString()); }
    }
    static string DuSite(string cloud, string cle)
    {
        using (var c = new WebClient()) { c.Headers["X-Site-Cle"] = cle; try { return c.DownloadString(cloud + "/site/serveurs"); } catch (WebException ex) { return "REFUS " + ex.Message; } }
    }
    static Dictionary<string, object> Lire(string texte) { return (Dictionary<string, object>)json.DeserializeObject(texte); }
    static Dictionary<string, object> Etat() { return Lire(Demander("GET", faux + "/essai/etat")); }
    static void Regler(string j) { Demander("POST", faux + "/essai/regler", j); }
    static object De(object d, params string[] cles) { foreach (var c in cles) { object v; d = d is Dictionary<string, object> && ((Dictionary<string, object>)d).TryGetValue(c, out v) ? v : null; } return d; }

    class Passage { public string Erreur; public Dictionary<string, object> Fin; public List<string> Vues = new List<string>(), Pages = new List<string>(); }

    // Une installation comme la mène Cloudex.cs. navigateur : ce que fait la personne sur la page de
    // Cloudflare ; annulerA : revient en arrière quand cette attente s'affiche.
    static Passage Lancer(string machine, Action<string> navigateur, string annulerA = null)
    {
        var p = new Passage();
        var arret = new CancellationTokenSource();
        object i = null;
        Action change = () =>
        {
            var v = (Dictionary<string, object>)installation.GetMethod("Vue", Tout).Invoke(i, null);
            p.Vues.Add(v["etape"] + (v["attend"] == null ? "" : "/" + v["attend"]));
            if ((string)v["attend"] == "compte") ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(50); installation.GetMethod("Choisir", Tout).Invoke(i, new object[] { "c2" }); });
            if (annulerA != null && (string)v["attend"] == annulerA) arret.CancelAfter(200);
        };
        Action<string> ouvrir = url => { p.Pages.Add(url); ThreadPool.QueueUserWorkItem(_ => navigateur(url)); };
        i = Activator.CreateInstance(installation, machine, change, ouvrir, arret.Token);
        try { installation.GetMethod("Lancer", Tout).Invoke(i, null); }
        catch (TargetInvocationException ex) { p.Erreur = ex.InnerException is OperationCanceledException ? "annulée" : ex.InnerException.Message; }
        p.Fin = (Dictionary<string, object>)installation.GetMethod("Vue", Tout).Invoke(i, null);
        return p;
    }

    static Dictionary<string, string> Parametres(string url)
    {
        return url.Substring(url.IndexOf('?') + 1).Split('&').Select(x => x.Split('=')).ToDictionary(x => x[0], x => Uri.UnescapeDataString(x[1]));
    }

    static string reponseFausse, reponseBonne;
    static void Accepter(string url)
    {
        var q = Parametres(url);
        // Une page quelconque du navigateur tente sa chance d'abord : son code ne doit pas être pris.
        reponseFausse = Demander("GET", q["redirect_uri"] + "?code=code-du-pirate&state=devine");
        string code = (string)Lire(Demander("GET", url))["code"];
        reponseBonne = Demander("GET", q["redirect_uri"] + "?code=" + code + "&state=" + q["state"]);
    }

    static string Cle(string cloud) { return (string)cleInstallee.GetMethod("Lire", Tout).Invoke(null, new object[] { cloud }); }

    static void Statique(Type t, string champ, object valeur) { t.GetField(champ, Tout).SetValue(null, valeur); }

    static int Main(string[] args)
    {
        faux = "http://127.0.0.1:" + args[0];
        string depot = args[1], ici = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        app = Path.Combine(ici, "app");
        Directory.CreateDirectory(app);
        var exe = Assembly.LoadFrom(Path.Combine(ici, "Cloudex.exe"));
        installation = exe.GetType("Cloudex.Installation"); compte = exe.GetType("Cloudex.CompteCloudflare"); cleInstallee = exe.GetType("Cloudex.CleInstallee");
        Statique(compte, "Client", "client-essai");
        Statique(compte, "Autorisation", faux + "/oauth2/auth"); Statique(compte, "Jetons", faux + "/oauth2/token"); Statique(compte, "Api", faux + "/api");
        Statique(installation, "Pause", 50); Statique(installation, "FormeCloud", faux + "/w/{0}/{1}");
        string connexion = Path.Combine(app, "connexion.txt"), cleAdmin = Path.Combine(app, "cle-admin.json"), jeton = Path.Combine(app, "cloudflare.json");

        // ---- refus et retour en arrière sur la page de Cloudflare
        var p = Lancer("pc-1", url => { var q = Parametres(url); Demander("GET", q["redirect_uri"] + "?error=access_denied&state=" + q["state"]); });
        Cas("accès refusé : dit en clair", p.Erreur != null && p.Erreur.Contains("refusé l'accès"));
        p = Lancer("pc-1", url => { }, "navigateur");
        Cas("retour en arrière pendant la connexion : arrêt net", p.Erreur == "annulée");

        Regler("{\"comptes\":[]}");
        p = Lancer("pc-1", Accepter);
        Cas("aucun compte accordé : la relance repasse par la page de Cloudflare", p.Erreur != null && Lancer("pc-1", Accepter).Pages.Count == 1);

        // ---- compte neuf, avec toutes les embûches, coupé à l'envoi du site
        Regler("{\"r2\":2,\"mail\":2,\"panne\":\"cloudex-web\",\"comptes\":[{\"id\":\"c1\",\"name\":\"Kenzo\"},{\"id\":\"c2\",\"name\":\"Le club\"}]}");
        p = Lancer("pc-1", Accepter);
        Cas("compte neuf : navigateur, choix du compte, carte, mail, dans l'ordre (" + string.Join(" ", p.Vues) + ")",
            string.Join(" ", p.Vues) == "compte/navigateur compte compte/compte stockage stockage/carte cloud cloud/mail cloud site");
        Cas("réponse d'une autre page ignorée, la vraie acceptée", reponseFausse.Contains("plus valable") && reponseBonne.Contains("bon"));
        Cas("coupure à l'envoi du site : erreur montrée, pas de connexion.txt", p.Erreur != null && p.Erreur.Contains("unknown error") && !File.Exists(connexion));
        var avant = Etat();
        Cas("jeton gardé, illisible dans son fichier", File.Exists(jeton) && !File.ReadAllText(jeton).Contains((string)avant["renouvellement"]));

        // ---- reprise, comme après un redémarrage de l'appli : le jeton est relu, sans navigateur
        compte.GetField("renouvellement", Tout).SetValue(null, null); compte.GetField("acces", Tout).SetValue(null, null);
        compte.GetMethod("Charger", Tout).Invoke(null, null);
        p = Lancer("pc-1", Accepter);
        var e = Etat();
        Cas("reprise : va au bout sans rouvrir le navigateur" + (p.Erreur == null ? "" : " (" + p.Erreur + ")"), p.Erreur == null && p.Pages.Count == 0 && (bool)p.Fin["fini"]);
        string sous = (string)e["sousDomaine"], cloud = faux + "/w/cloudex/" + sous;
        Cas("adresse du cloud écrite à la fin", File.Exists(connexion) && File.ReadAllText(connexion).Trim() == "url=" + cloud);
        Cas("nom workers.dev sans rien de la personne", System.Text.RegularExpressions.Regex.IsMatch(sous, "^cloudex-[a-z0-9]{6}$"));
        Cas("le secret des comptes n'est pas refait à la reprise", (string)De(avant, "scripts", "cloudex-agents", "secrets", "POIVRE") == (string)De(e, "scripts", "cloudex-agents", "secrets", "POIVRE"));
        string cleSite = (string)De(e, "scripts", "cloudex", "secrets", "CLE_SITE");
        Cas("le cloud reconnaît le site, pas un autre", !string.IsNullOrEmpty(cleSite) && !DuSite(cloud, (string)De(e, "scripts", "cloudex-web", "secrets", "CLE_SITE")).StartsWith("REFUS") && DuSite(cloud, "autre").StartsWith("REFUS"));
        Cas("ménage programmé, seau créé", ((object[])De(e, "crons", "cloudex")).Length == 1 && ((object[])e["seaux"]).Cast<string>().SequenceEqual(new[] { "cloudex-mondes" }));
        var changes = new List<string>();
        int modules = 0;
        foreach (var w in new[] { new[] { "cloudex", "app/src/worker" }, new[] { "cloudex-agents", "app/src/worker" }, new[] { "cloudex-web", "site" } })
            foreach (var m in (Dictionary<string, object>)De(e, "scripts", w[0], "modules"))
            {
                modules++;
                using (var s = SHA256.Create())
                    if (string.Concat(s.ComputeHash(File.ReadAllBytes(Path.Combine(depot, w[1], m.Key))).Select(b => b.ToString("x2"))) != (string)De(m.Value, "sha")) changes.Add(m.Key);
            }
        Cas(modules + " fichiers arrivés tels quels " + string.Join(" ", changes), modules > 10 && changes.Count == 0);
        string cle1 = Cle(sous);
        Cas("clé d'admin : illisible dans son fichier, et rien pour le cloud d'un autre", !File.ReadAllText(cleAdmin).Contains(cle1) && Cle("cloudex-autre1") == null);
        Demander("POST", cloud + "/admin/serveur", "{\"id\":\"survie\",\"nom\":\"Survie\",\"nouveau\":true}", cle1);
        Cas("la clé de ce PC administre le cloud, une autre non", Demander("GET", cloud + "/admin/serveurs", null, cle1).Contains("survie") && Demander("GET", cloud + "/admin/serveurs", null, "fausse") == "REFUS 401");

        // ---- second PC du même compte
        compte.GetMethod("Oublier", Tout).Invoke(null, null);
        Cas("compte oublié : plus de jeton sur le PC", !File.Exists(jeton));
        File.Delete(connexion); File.Delete(cleAdmin);
        int ecritures = ((object[])e["ecritures"]).Length;
        p = Lancer("pc-2", Accepter);
        e = Etat();
        string cle2 = Cle(sous);
        var neuves = ((object[])e["ecritures"]).Cast<string>().Skip(ecritures).ToList();
        Cas("second PC : retrouve l'installation et ses serveurs", p.Erreur == null && (int)p.Fin["serveurs"] == 1);
        Cas("second PC : aucun Worker renvoyé, aucun secret partagé changé", !neuves.Any(x => System.Text.RegularExpressions.Regex.IsMatch(x, "^PUT /workers/scripts/[a-z-]+$")) && cleSite == (string)De(e, "scripts", "cloudex", "secrets", "CLE_SITE"));
        Cas("les deux PC administrent", cle1 != cle2 && Demander("GET", cloud + "/admin/serveurs", null, cle1).Contains("survie") && Demander("GET", cloud + "/admin/serveurs", null, cle2).Contains("survie"));

        // ---- domaines du compte Cloudflare : l'accord DNS, demandé une fois, part au Worker
        var adresses = exe.GetType("Cloudex.Adresses"); var desec = exe.GetType("Cloudex.Desec");
        Statique(exe.GetType("Cloudex.Admin"), "Cle", cle2); Statique(desec, "Api", faux + "/desec"); Statique(desec, "Pause", 50);
        Func<Type, string, object[], object> appeler = (t, m, a) =>
        {
            try { return t.GetMethod(m, Tout).Invoke(null, a); }
            catch (TargetInvocationException ex) { return "ERREUR " + ex.InnerException.Message; }
        };
        Func<string> menu = () => string.Join(" ", ((object[])((Dictionary<string, object>)appeler(adresses, "Liste", new object[0]))["domaines"]).Cast<Dictionary<string, object>>().Select(d => d["nom"] + ((bool)d["pret"] ? "+" : "-")));
        Cas("menu : les domaines du compte, pas encore reliés", menu() == "kenzo-jeux.com- exemple.fr-");
        var pages = new List<string>(); var attentes = new List<string>();
        Action<string> ouvrir = url => { pages.Add(url); ThreadPool.QueueUserWorkItem(_ => Accepter(url)); };
        Func<string, string, object> relier = (nom, zone) => appeler(adresses, "RelierCloudflare", new object[] { nom, zone, ouvrir, (Action<string>)attentes.Add, CancellationToken.None });
        object rendu = relier("exemple.fr", new string('b', 32));
        Cas("premier domaine : accord demandé, au DNS seulement (" + rendu + ")", (string)rendu == "exemple.fr" && pages.Count == 1 && Parametres(pages[0])["scope"] == "dns.write zone.read offline_access"
            && string.Join(" ", attentes) == "travail navigateur travail");
        rendu = relier("kenzo-jeux.com", new string('a', 32));
        Cas("second domaine : rien à redemander", (string)rendu == "kenzo-jeux.com" && pages.Count == 1 && menu() == "exemple.fr+ kenzo-jeux.com+");
        e = Etat();
        string jetonDns = (string)De(e, "dns", "renouvellement");
        Cas("le jeton DNS n'est ni sur ce PC ni dans le registre", !((string)e["registre"]).Contains(jetonDns) && !Directory.GetFiles(app).Any(f => File.ReadAllText(f).Contains(jetonDns)));

        // ---- connexion à Cloudflare expirée, appli relancée : se reconnecter ramène les domaines du même compte
        Statique(compte, "renouvellement", "trop-vieux"); Statique(compte, "acces", null);
        bool expire = (bool)((Dictionary<string, object>)appeler(adresses, "Liste", new object[0]))["reconnecter"];
        Statique(compte, "Compte", null);
        appeler(compte, "Charger", new object[0]);
        appeler(compte, "Connecter", new object[] { (Action<string>)(url => ThreadPool.QueueUserWorkItem(_ => Accepter(url))), CancellationToken.None });
        var reconnu = (Dictionary<string, object>)appeler(adresses, "Liste", new object[0]);
        Cas("connexion expirée puis refaite : les domaines du même compte", expire && !(bool)reconnu["reconnecter"] && ((object[])reconnu["domaines"]).All(d => De(d, "zone") != null));

        // ---- deSEC : compte créé d'ici, activé par le mail
        string attente = Path.Combine(app, "desec.json");
        Func<string> captcha = () => (string)((Dictionary<string, object>)appeler(desec, "Captcha", new object[0]))["id"];
        rendu = appeler(desec, "Inscrire", new object[] { "kenzo", "kenzo@exemple.fr", captcha(), "FAUX" });
        Cas("deSEC : mauvaises lettres dites, rien de gardé", ("" + rendu).Contains("lettres") && !File.Exists(attente));
        rendu = appeler(desec, "Inscrire", new object[] { "pris", "kenzo@exemple.fr", captcha(), "K7F2Q" });
        Cas("deSEC : nom déjà pris, dit", ("" + rendu).Contains("pris.dedyn.io est déjà pris"));
        rendu = appeler(desec, "Inscrire", new object[] { "kenzo", "kenzo@exemple.fr", captcha(), " K7F2Q " });
        string secret = (string)De(Etat(), "desec", "comptes", "kenzo@exemple.fr", "motDePasse");
        Cas("deSEC : demande gardée, mot de passe illisible", rendu == null && File.Exists(attente) && !File.ReadAllText(attente).Contains(secret)
            && (string)De(appeler(adresses, "Liste", new object[0]), "attenteDesec", "mail") == "kenzo@exemple.fr");
        // Annuler, se tromper de lettres, changer de mail : le premier compte garde son mot de passe, il doit resservir.
        appeler(desec, "Annuler", new object[0]);
        bool lache = ((Dictionary<string, object>)appeler(adresses, "Liste", new object[0]))["attenteDesec"] == null;
        appeler(desec, "Inscrire", new object[] { "kenzo", "kenzo@exemple.fr", captcha(), "FAUX" });
        appeler(desec, "Inscrire", new object[] { "kenzo", "autre@exemple.fr", captcha(), "FAUX" });
        rendu = appeler(desec, "Inscrire", new object[] { "kenzo", "kenzo@exemple.fr", captcha(), "K7F2Q" });
        Cas("deSEC : annulé puis redemandé, attendu de nouveau", lache && rendu == null && ((Dictionary<string, object>)appeler(adresses, "Liste", new object[0]))["attenteDesec"] != null);
        ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(150); Regler("{\"clic\":true}"); });   // délai : plusieurs refus avant le clic
        using (var limite = new CancellationTokenSource(10000)) rendu = appeler(desec, "AttendreMail", new object[] { limite.Token });
        e = Etat();
        var jetons = (Dictionary<string, object>)De(e, "desec", "jetons");
        var regles = jetons.Count == 1 ? (object[])De(jetons.Values.First(), "regles") : new object[0];
        Cas("deSEC : lien cliqué, domaine relié (" + rendu + ")", (string)rendu == "kenzo.dedyn.io" && menu() == "exemple.fr+ kenzo-jeux.com+ kenzo.dedyn.io+");
        Cas("deSEC : jeton limité à ce domaine, session fermée, mot de passe oublié", regles.Length == 2 && De(regles[0], "domain") == null && !(bool)De(regles[0], "perm_write")
            && (string)De(regles[1], "domain") == "kenzo.dedyn.io" && (bool)De(regles[1], "perm_write") && ((Dictionary<string, object>)De(e, "desec", "sessions")).Count == 0 && !File.Exists(attente));
        rendu = appeler(desec, "Connecter", new object[] { "autre", "kenzo@exemple.fr", "faux" });
        Cas("deSEC : compte déjà là, mauvais mot de passe dit", ("" + rendu).Contains("refuse"));
        rendu = appeler(desec, "Connecter", new object[] { "autre", "kenzo@exemple.fr", secret });
        Cas("deSEC : compte déjà là, son adresse est reprise", (string)rendu == "kenzo.dedyn.io");

        // ---- écran Stockage : les compteurs du compte, la place comptée par le Worker
        var stockage = exe.GetType("Cloudex.Stockage");
        Func<string> compteurs = () => { var d = appeler(stockage, "Compteurs", new object[0]) as Dictionary<string, object>; return d == null ? null : string.Join(" ", d.Select(x => x.Key + "=" + x.Value)); };
        string complet = compteurs();
        Cas("stockage : place, envois, lectures et appels du compte (" + complet + ")", complet == "mondes=9501000000 envois=7 lectures=43 appels=77");
        Regler("{\"muet\":true}");
        Cas("stockage : sans les statistiques, la place seule", compteurs() == "mondes=9501000000");
        Statique(exe.GetType("Cloudex.Connexion"), "Url", cloud);

        // ---- Worker neuf, où Cloudflare répond encore parfois à sa place
        var nuage = exe.GetType("Cloudex.Nuage"); Statique(nuage, "PauseNeuf", 10);
        Func<string> creer = () => appeler(nuage, "Appeler", new object[] { "POST", "/admin/serveur", new Dictionary<string, object> { { "id", "neuf" }, { "nom", "Neuf" }, { "nouveau", true }, { "essai", true } }, null, cle2, 20000, "", null }) as string ?? "créé";
        Cas("l'installation laisse deux minutes à son cloud", (DateTime)nuage.GetField("NeufJusqua", Tout).GetValue(null) > DateTime.UtcNow.AddSeconds(30));
        Regler("{\"pasEncore\":3}");
        string cree = creer();
        Cas("Worker neuf : la demande est refaite (" + cree + ")", cree == "créé" && (int)De(Etat(), "pasEncore") == 0);
        Statique(nuage, "NeufJusqua", DateTime.UtcNow);
        Regler("{\"pasEncore\":1000}");
        string muet = creer();
        Cas("cloud qui ne répond toujours pas : dit clairement (" + muet + ")", muet.StartsWith("ERREUR ton cloud ne répond pas encore"));
        Regler("{\"pasEncore\":0}");
        rendu = appeler(stockage, "Serveurs", new object[0]);
        Cas("stockage : jamais compté, compté tout de suite", De(rendu, "date") != null);

        // ---- le site sur un domaine de la personne (AdresseSite)
        var adresseSite = exe.GetType("Cloudex.AdresseSite");
        Statique(adresseSite, "Forme", faux + "/nom/{0}"); Statique(adresseSite, "Pause", 20);
        // Une installation guidée se reconnaît à son adresse workers.dev, que le faux cloud n'a pas : essayée sans.
        var guidee = exe.GetType("Cloudex.Connexion").GetField("Guidee", Tout);
        guidee.SetValue(null, new System.Text.RegularExpressions.Regex("/w/cloudex/([a-z0-9-]+)$"));
        string codeSite = (string)De(Lire(Demander("GET", cloud + "/admin/serveurs", null, cle2)), "serveurs", "survie", "code");
        Func<string> siteVu = () => (string)Lire(Demander("GET", cloud + "/etat", null, null, codeSite))["site"];
        Func<string> noms = () => string.Join(" ", ((object[])Etat()["branches"]).Select(b => De(b, "hostname") + ">" + De(b, "service")));
        Func<string, CancellationToken, object> mettre = (nom, stop) => appeler(adresseSite, "Mettre", new object[] { nom, "exemple.fr", new string('b', 32), (Action<string>)(a => { }), stop });
        string depart = siteVu();
        Demander("POST", cloud + "/admin/serveur", "{\"id\":\"survie\",\"nom\":\"Survie\",\"dns\":\"jeux\",\"domaine\":\"exemple.fr\"}", cle2);
        object jeu = mettre("jeux", CancellationToken.None), mailPris = mettre("mail", CancellationToken.None), autreSite = mettre("autre", CancellationToken.None);
        Cas("site : adresse d'un serveur, nom déjà utilisé, autre site qui répond : refusés, rien de branché ni de changé",
            ("" + jeu).Contains("déjà utilisé") && ("" + mailPris).Contains("utilise déjà mail.exemple.fr") && ("" + autreSite).Contains("autre chose répond") && noms() == "" && siteVu() == depart);
        using (var stop = new CancellationTokenSource()) { stop.Cancel(); mettre("cloudex", stop.Token); }
        Cas("site : annulé, rien ne reste branché", noms() == "" && siteVu() == depart);
        rendu = mettre("cloudex", CancellationToken.None);
        Cas("site : sur le domaine, vu par les applis (" + rendu + ")", (string)rendu == "cloudex.exemple.fr" && siteVu() == "cloudex.exemple.fr" && noms() == "cloudex.exemple.fr>cloudex-web");
        Cas("site : toujours branché, rien à changer", appeler(adresseSite, "Verifier", new object[0]) == null && siteVu() == "cloudex.exemple.fr");
        rendu = mettre("parties", CancellationToken.None);
        Cas("site : changé de nom, l'ancien est rendu", (string)rendu == "parties.exemple.fr" && siteVu() == "parties.exemple.fr" && noms() == "parties.exemple.fr>cloudex-web");
        rendu = appeler(adresseSite, "Retirer", new object[0]);
        Cas("site : retour à l'adresse de départ (" + rendu + ")", "https://" + rendu == depart && siteVu() == depart && noms() == "");
        mettre("cloudex", CancellationToken.None);
        Regler("{\"debrancher\":1}");
        rendu = appeler(adresseSite, "Retirer", new object[0]);
        Cas("site : revenu même si Cloudflare ne rend pas le nom, et c'est noté", "https://" + rendu == depart && siteVu() == depart && ("" + adresseSite.GetField("ResteBranche", Tout).GetValue(null)).Contains("cloudex.exemple.fr"));
        mettre("cloudex", CancellationToken.None);
        Regler("{\"debranche\":true}");
        mettre("cloudex", CancellationToken.None);
        Cas("site : effacé chez Cloudflare puis redemandé, il est rebranché", noms() == "cloudex.exemple.fr>cloudex-web");
        Regler("{\"debranche\":true}");
        rendu = appeler(adresseSite, "Verifier", new object[0]);
        Cas("site : débranché chez Cloudflare, il revient tout seul", "https://" + rendu == depart && siteVu() == depart);
        mettre("cloudex", CancellationToken.None);   // la mise à jour des Workers, plus bas, ne doit pas le perdre

        // ---- l'appli se met à jour : ses Workers suivent, sans perdre un secret ni refaire une classe
        var instance = exe.GetType("Cloudex.Instance"); var versions = exe.GetType("Cloudex.Versions");
        Func<bool> retard = () => { Statique(instance, "Cloud", (string)Lire(Demander("GET", cloud + "/etat", null, null, codeSite))["version"]); return (bool)appeler(installation, "CloudEnRetard", new[] { instance.GetField("Cloud", Tout).GetValue(null) }); };
        bool pareil = retard();
        Statique(versions, "DeLExe", 202701010000L);
        Cas("appli plus récente mais mêmes Workers : rien à faire", !pareil && !retard());
        Statique(installation, "empreinte", "abcdefabcdef");
        var secrets = json.Serialize(((Dictionary<string, object>)De(Etat(), "scripts")).Select(s => De(s.Value, "secrets")).ToArray());
        ecritures = ((object[])Etat()["ecritures"]).Length;
        Cas("Workers changés : vu par la réponse du cloud", retard());
        Func<object> heberge = () => appeler(installation, "QuelquunHeberge", new object[0]);
        object libre = heberge();
        string prise = Demander("POST", cloud + "/prendre", "{\"pseudo\":\"Kenzo\",\"machine\":\"pc-3\"}", null, codeSite);
        Cas("un pote héberge : vu, la mise à jour attend (" + libre + ")", false.Equals(libre) && true.Equals(heberge()));
        Demander("POST", cloud + "/liberer", "{\"jeton\":\"" + Lire(prise)["jeton"] + "\"}", null, codeSite);
        rendu = appeler(installation, "MettreAJour", new object[] { sous });
        e = Etat();
        neuves = ((object[])e["ecritures"]).Cast<string>().Skip(ecritures).Where(x => x.StartsWith("PUT /workers/scripts/") && x.Count(c => c == '/') == 3).Distinct().ToList();
        Cas("mise à jour : les trois Workers, le cloud en dernier (" + (rendu ?? string.Join(" ", neuves)) + ")", rendu == null && string.Join(" ", neuves.Select(x => x.Substring(21))) == "cloudex-agents cloudex-web cloudex");
        Cas("mise à jour : secrets gardés, l'admin entre toujours", secrets == json.Serialize(((Dictionary<string, object>)De(e, "scripts")).Select(s => De(s.Value, "secrets")).ToArray()) && Demander("GET", cloud + "/admin/serveurs", null, cle2).Contains("survie"));
        Cas("mise à jour : le site garde son domaine", siteVu() == "cloudex.exemple.fr");
        ecritures = ((object[])e["ecritures"]).Length;
        rendu = appeler(installation, "MettreAJour", new object[] { sous });
        Cas("mise à jour : faite une seule fois, même si le cloud répond encore l'ancienne version", !retard() && rendu == null && ((object[])Etat()["ecritures"]).Length == ecritures);
        Regler("{\"sansSeau\":true}");
        rendu = appeler(installation, "RefaireSeau", new object[] { sous });
        Cas("stockage effacé : recréé sous son nom, et laissé tel quel s'il est là", rendu == null && appeler(installation, "RefaireSeau", new object[] { sous }) == null
            && ((object[])Etat()["seaux"]).Cast<string>().SequenceEqual(new[] { "cloudex-mondes" }) && ((object[])Etat()["ecritures"]).Length == ecritures + 1);
        e = Etat();
        rendu = appeler(installation, "MettreAJour", new object[] { "cloudex-autre1" });
        Cas("mauvais compte Cloudflare : dit, rien d'écrit, reconnexion possible", ("" + rendu).Contains("n'est pas celui") && ((object[])Etat()["ecritures"]).Length == ((object[])e["ecritures"]).Length
            && !(bool)compte.GetProperty("Relie", Tout).GetValue(null, null));
        // ---- le site effacé chez Cloudflare, sous un cloud d'avant : refait, les comptes gardent leur nom (nomCompte, canal.js)
        Statique(versions, "DeLExe", 202702010000L); Statique(installation, "empreinte", "cccccccccccc");
        Regler("{\"effacer\":\"cloudex-web\"}");
        ecritures = ((object[])Etat()["ecritures"]).Length;
        p = Lancer("pc-2", Accepter);
        e = Etat();
        neuves = ((object[])e["ecritures"]).Cast<string>().Skip(ecritures).ToList();
        Cas("site refait : le cloud garde la clé qui nomme les comptes" + (p.Erreur == null ? "" : " (" + p.Erreur + ")"), p.Erreur == null && cleSite == (string)De(e, "scripts", "cloudex", "secrets", "CLE_SITE"));
        Cas("site refait : le cloud, d'abord mis à jour, le reconnaît", neuves.Contains("PUT /workers/scripts/cloudex") && !DuSite(cloud, (string)De(e, "scripts", "cloudex-web", "secrets", "CLE_SITE")).StartsWith("REFUS"));
        Cas("site refait : la mise à jour des autres Workers reste à faire, et passe", retard() && appeler(installation, "MettreAJour", new object[] { sous }) == null && !retard()
            && ((object[])Etat()["ecritures"]).Skip(((object[])e["ecritures"]).Length).Contains("PUT /workers/scripts/cloudex-agents") && !DuSite(cloud, (string)De(Etat(), "scripts", "cloudex-web", "secrets", "CLE_SITE")).StartsWith("REFUS"));

        Statique(versions, "DeLExe", 202601010000L); Statique(installation, "empreinte", "bbbbbbbbbbbb");
        Cas("autre PC de l'admin, appli plus vieille : pas de retour en arrière", !retard());

        // ---- l'appli elle-même, par les versions de GitHub
        Statique(versions, "Depot", faux);
        Cas("rien de publié : pas une panne", appeler(versions, "Derniere", new object[0]) == null);
        var publies = new Dictionary<string, byte[]> { { "Cloudex.exe", Encoding.ASCII.GetBytes("nouvel exe") }, { "app/ui/index.html", Encoding.ASCII.GetBytes("nouvelle interface") } };
        Action<string> publier = abime =>
        {
            var fichiers = new Dictionary<string, object>();
            using (var m = new MemoryStream())
            {
                using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
                    foreach (var f in publies)
                    {
                        using (var s = SHA256.Create()) fichiers[f.Key] = new { h = string.Concat(s.ComputeHash(f.Value).Select(b => b.ToString("x2"))), t = f.Value.Length };
                        using (var sortie = zip.CreateEntry("Cloudex/" + f.Key).Open()) sortie.Write(f.Value, 0, f.Key == abime ? f.Value.Length - 1 : f.Value.Length);
                    }
                using (var client = new WebClient()) client.UploadData(faux + "/essai/publier?nom=maj.zip", m.ToArray());
            }
            Demander("POST", faux + "/essai/publier?nom=version.json", json.Serialize(new { version = 202701010000L, etiquette = "v2027.01.01-0000", fichiers = fichiers }));
        };
        string racine = Path.Combine(ici, "installee"), interfaceAppli = Path.Combine(racine, "app", "ui", "index.html"), numero = Path.Combine(app, "version-appli.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(interfaceAppli)); Statique(exe.GetType("Cloudex.Chemins"), "Racine", racine); File.WriteAllText(interfaceAppli, "ancienne"); File.WriteAllText(numero, "202612220000");
        var maj = exe.GetType("Cloudex.MajAppli");
        Func<object> installer = () => appeler(maj, "Appliquer", new[] { appeler(versions, "Derniere", new object[0]), (Action<string, long, long>)((t, f, n) => { }) });
        publier("app/ui/index.html");
        rendu = installer();
        Cas("fichier abîmé en route : l'ancien reste, version pas notée (" + rendu + ")", ("" + rendu).StartsWith("ERREUR") && File.ReadAllText(interfaceAppli) == "ancienne" && File.ReadAllText(numero).Trim() == "0");
        publier(null);
        rendu = installer();
        Cas("mise à jour par GitHub : fichiers en place, appli à relancer (" + rendu + ")", rendu is bool && (bool)rendu && File.ReadAllText(interfaceAppli) == "nouvelle interface"
            && File.ReadAllText(Path.Combine(racine, "Cloudex.exe")) == "nouvel exe" && File.ReadAllText(numero).Trim() == "202701010000" && Directory.GetFiles(Path.Combine(app, "cache"), "maj-*").Length == 0);

        // ---- un Worker de quelqu'un d'autre porte un de nos noms
        File.Delete(connexion);
        Regler("{\"etranger\":\"cloudex-web\"}");
        p = Lancer("pc-1", Accepter);
        Cas("Worker étranger du même nom : refus sans rien écrire", p.Erreur != null && p.Erreur.Contains("cloudex-web") && ((object[])Etat()["ecritures"]).Length == 0 && !File.Exists(connexion));

        Console.WriteLine("\n" + ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
