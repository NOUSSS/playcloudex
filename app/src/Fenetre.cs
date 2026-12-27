// La fenêtre de Cloudex montre le site (Instance.Site). L'interface locale (app\ui) reste le secours : pas
// encore de serveur, site muet, trop ancien, ou /api/fenetre à false (retour en arrière de tous les PC sans
// rien republier). Le site ne parle au PC que par les ordres du canal ; la fenêtre n'écoute de lui que
// « prete » et « ticket ». Fermée pendant un hébergement, elle se range près de l'horloge et la page est
// fermée avec ses processus.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Cloudex
{
    static class FenetreSite
    {
        public const string Locale = "https://appli.survie/";

        // En https, sauf un site d'essai de ce PC (--site-essai), que le cloud ne peut pas donner (Instance.Propre).
        public static string Racine(string site) { return (site.StartsWith("127.0.0.1:") ? "http://" : "https://") + site + "/"; }

        // Le site sait-il s'afficher dans la fenêtre ? Muet, plus ancien ou « false » : non.
        public static bool Repond(string site, bool admin)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Racine(site) + "api/fenetre");
                req.UserAgent = "Cloudex/4";
                req.Timeout = req.ReadWriteTimeout = 4000;
                req.AllowAutoRedirect = false;
                using (var rep = (HttpWebResponse)req.GetResponse())
                using (var flux = rep.GetResponseStream())
                    return rep.StatusCode == HttpStatusCode.OK && Accepte(Nuage.LireTexte(flux, 4096, 8), admin);
            }
            catch (WebException) { return false; }
            catch (IOException) { return false; }
        }

        // « admin » : seulement sur le PC de l'admin, pour essayer le site avant les autres.
        public static bool Accepte(string reponse, bool admin)
        {
            try
            {
                var r = Json.Serialiseur.DeserializeObject(reponse) as Dictionary<string, object>;
                return Json.Vrai(r, "fenetre") || (admin && Json.Vrai(r, "admin"));
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        // Page à ouvrir : avec un ticket, le site connecte ce PC sans rien demander.
        // heberger : demandé sur le site avant l'installation, la page le fait en arrivant (pilote.html, partirDici).
        public static string Adresse(string site, string ticket, string serveur, bool heberger = false, bool creer = false)
        {
            // Forme du ticket : worker/canal.js. Seulement de quoi rester dans l'adresse.
            if (ticket != null && Regex.IsMatch(ticket, "^[A-Za-z0-9._~-]{8,400}$"))
                return Racine(site) + "entrer#" + ticket + (serveur == null && !creer ? "" : "/" + serveur + (heberger ? "/heberger" : creer ? "/creer" : ""));
            return Racine(site) + serveur;
        }

        public static bool EstDuSite(string url, string site)
        {
            return url != null && site != null && url.StartsWith(Racine(site), StringComparison.OrdinalIgnoreCase);
        }

        // Un lien cliqué vers ailleurs : dans le navigateur habituel, en https seulement.
        public static bool Dehors(string url)
        {
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.UserInfo == "" && u.Host != "appli.survie" && u.Host != "cache.survie";
        }

        // Avant le prochain essai du site, après n échecs de suite.
        public static int MinutesAvantEssai(int echecs)
        {
            return echecs <= 1 ? 1 : echecs == 2 ? 5 : echecs == 3 ? 15 : 60;
        }

        // Texte d'une icône près de l'horloge : au-delà de 63 caractères, Windows Forms lève une exception.
        public static string Court(string texte)
        {
            return texte.Length <= 63 ? texte : texte.Substring(0, 62) + "…";
        }
    }

    partial class FenetrePrincipale
    {
        const int SecondesPourSite = 20;          // le site doit dire « prete » d'ici là
        const int SecondesTicket = 3, SecondesConfirme = 5, SecondesCanal = 5, SecondesCompte = 12;   // compte : créé au premier lancement
        const int SecondesSansCanal = 60;         // hébergement : le site ne commande plus ce PC, interface locale
        const int SecondesPremier = 30;           // premier serveur : le compte, le lien et le site d'un cloud tout neuf
        const int MinutesSansGeste = 10;          // interface locale : jamais remplacée sous les doigts
        const int MinutesApresHebergement = 10;   // rangée et plus rien à faire : le temps de relancer depuis le site
        const int SecondesAvantSommeil = 30, SecondesTicSommeil = 5;
        const int SecondesAutreCompte = 8, SecondesPourLOnglet = 20, SecondesPageRamenee = 5;   // moins que PATIENCE (poste.html) : la fenêtre est là quand la page le dit

        bool surSite;                 // la vue montre le site (pageprete reste faux : Poster ne lui envoie rien)
        bool sitePret, passageAuSite;
        string siteAffiche;
        int numeroVue;                // change dès qu'une vue s'ouvre ou se ferme : ce qui l'attendait s'arrête
        int echecsSite;
        DateTime attenteSite = DateTime.MaxValue, prochainSite, dernierGeste = DateTime.Now, dernierTicket, canalPerdu;
        DateTime hebergerAvant;       // « Héberger » demandé sur le site avant l'installation : fait d'ici là, ou jamais
        int siteDansSecondes;         // premier serveur sur ce PC : le site prend la suite après ce calme (0 : non)
        bool dossiersMontres;         // app\ui servi à la vue
        int essaiPremier;             // augmente à chaque « Créer mon premier serveur » et à « Retour » : l'attente d'avant s'arrête
        bool siteVide;                // le site s'ouvre sans aucun serveur, pour créer le premier
        string domainePrefere;        // choisi sur l'accueil : proposé d'abord par le site
        string ecranVoulu;            // demandé sur le site : l'interface locale s'ouvre sur cet écran (MontrerLocale)

        string SiteFenetre { get { return options.SiteEssai ?? Instance.Site; } }

        // Sans compte (Compte.Base), pas de canal : le site ne piloterait rien. Le site d'essai s'en passe.
        bool AvecCanal { get { return options.SiteEssai != null || Compte.Base != null; } }
        bool SiteJointCePc { get { return options.SiteEssai != null || canalPret; } }

        // Les essais lancés en ligne de commande pilotent l'interface locale.
        bool SiteVoulu
        {
            get
            {
                return !apercu && !options.InterfaceLocale && (!options.Test || options.InterfaceSite)
                    && Connexion.Prete && SiteFenetre != null && AvecCanal && (MesServeurs.Liste.Count > 0 || siteVide)
                    && !PhraseRemplacee && cloudPerdu == null;   // le site ne connaît plus aucun serveur non plus
            }
        }

        // ---------------------------------------------------------------- site ou interface locale

        async Task ChargerVue()
        {
            int n = numeroVue;
            if (rapport == null) await PreparerRapport();
            if (n != numeroVue || IsDisposed) return;
            // Cloud installé, compte créé, mais toujours aucun serveur : le site le dit (« Ton Cloudex est prêt »).
            if (MesServeurs.Liste.Count == 0 && Admin.Cle != null && Connexion.Installation != null && moi.Phrase != null && !File.Exists(Chemins.Invitation))
            {
                var lecture = LireSiteVide();
                bool lue = await Task.WhenAny(lecture, Task.Delay(6000)) == lecture;
                if (n != numeroVue || IsDisposed) return;
                siteVide = lue && Instance.SiteConfirme != null;
            }
            string site = SiteFenetre;
            bool voulu = SiteVoulu, admin = EstAdmin;
            bool repond = voulu && ecranVoulu == null && rapport == null && await Task.Run(() => FenetreSite.Repond(site, admin));
            if (n != numeroVue || IsDisposed) return;
            if (repond && ecranVoulu == null && rapport == null) { siteDansSecondes = 0; await AfficherSite(); return; }
            if (voulu && ecranVoulu == null && rapport == null)
            {
                Program.JournalFichier("[Appli] Le site ne répond pas pour la fenêtre, ou ne la remplace pas encore : interface locale.");
                NoterEchecSite();
            }
            // Mise à jour d'une appli qui ne connaissait pas encore l'adresse du site : le cloud la donne dans la seconde.
            if (SiteFenetre == null && MesServeurs.Liste.Count > 0) siteDansSecondes = 3;
            AfficherLocale();
        }

        async Task AfficherSite()
        {
            int n = numeroVue;
            surSite = true;
            pageprete = sitePret = false;
            siteAffiche = SiteFenetre;
            string cloud = Connexion.Url;
            attenteSite = DateTime.MaxValue;
            canalPerdu = DateTime.MinValue;
            // Le site n'a rien à lire dans les fichiers de l'appli.
            if (dossiersMontres)
            {
                vue.CoreWebView2.ClearVirtualHostNameToFolderMapping("appli.survie");
                dossiersMontres = false;
            }
            if (!initialise) Initialiser();
            string serveurVu = actuel == null ? null : actuel.Id;
            var fin = DateTime.Now.AddSeconds(options.SiteEssai != null ? 0 : moi.Phrase == null ? SecondesCompte : SecondesCanal);
            while (!canalPret && DateTime.Now < fin)
            {
                await Task.Delay(100);
                if (n != numeroVue || !surSite || IsDisposed) return;
            }
            var ticket = new TaskCompletionSource<string>();
            dernierTicket = DateTime.Now;
            TicketDuSite(t => ticket.TrySetResult(t));
            bool recu = await Task.WhenAny(ticket.Task, Task.Delay(SecondesTicket * 1000)) == ticket.Task && ticket.Task.Result != null;
            // Le ticket ne part que vers le site donné par le cloud pendant ce lancement. /etat est demandé en même temps que le
            // lien : d'ordinaire, il a déjà répondu.
            fin = DateTime.Now.AddSeconds(SecondesConfirme);
            while (recu && options.SiteEssai == null && Instance.SiteConfirme == null && DateTime.Now < fin && n == numeroVue && surSite && !IsDisposed) await Task.Delay(50);
            if (n != numeroVue || !surSite || IsDisposed) return;
            siteAffiche = SiteFenetre ?? siteAffiche;
            // Le ticket d'un cloud ne s'ouvre jamais sur le site d'un autre.
            if (cloud != Connexion.Url || (options.SiteEssai == null && siteAffiche != Instance.SiteConfirme)) recu = false;
            attenteSite = DateTime.Now.AddSeconds(SecondesPourSite);
            if (options.SiteEssai == null && !recu) Program.JournalFichier("[Appli] Pas de ticket pour ouvrir le site : la connexion d'avant sert encore si elle est bonne.");
            bool heberger = DateTime.Now < hebergerAvant;
            if (heberger && recu && serveurVu != null) OublierInvitation(); else heberger = false;
            invitation = false;
            if (siteVide && options.CreerSite)
            {
                vue.CoreWebView2.PostWebMessageAsJson("{\"type\":\"versSite\"}");   // l'accueil s'efface avant de laisser la place
                await Task.Delay(260);
                if (n != numeroVue || !surSite || IsDisposed) return;
            }
            vue.CoreWebView2.Navigate(FenetreSite.Adresse(siteAffiche, recu ? ticket.Task.Result : null, serveurVu, heberger, options.CreerSite));
            options.CreerSite = false;
        }

        // Sans serveur, aucun /etat ne donne l'adresse du site.
        async Task LireSiteVide()
        {
            if (Instance.SiteConfirme != null || apercu) return;
            string url = Connexion.Url, site = null;
            try { site = await Task.Run(() => AdresseSite.Lire()); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Adresse du site pas lue : " + ex.Message); }
            if (site != null && url == Connexion.Url) Instance.Retenir(new Dictionary<string, object> { { "site", site } });
        }

        // Le premier serveur se crée sur le site, comme les suivants. Sans lui, le formulaire de l'interface locale.
        async void CreerPremier(string domaine)
        {
            if (!EstAdmin) return;
            int essai = ++essaiPremier;
            siteVide = passageAuSite = true;
            domainePrefere = domaine;
            prochainCanal = DateTime.MinValue;
            int n = numeroVue;
            bool pret = false;
            try
            {
                await LireSiteVide();
                string site = SiteFenetre;
                for (var fin = DateTime.Now.AddSeconds(SecondesPremier); SiteVoulu && !pret && DateTime.Now < fin; )
                {
                    if (moi.Phrase == null && !CompteEnCours) prochainCompte = DateTime.MinValue;   // Worker à peine créé : pas 10 min d'attente
                    pret = canalPret && await Task.Run(() => FenetreSite.Repond(site, true));
                    if (!pret) await Task.Delay(1000);
                    if (essai != essaiPremier || n != numeroVue || IsDisposed) return;
                }
                if (essai != essaiPremier) return;
                if (pret) { options.CreerSite = true; await AfficherSite(); return; }
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Site pas affiché : " + ex.Message); }
            finally { if (essai == essaiPremier) passageAuSite = false; }
            if (essai != essaiPremier) return;
            siteVide = false;
            prochainCompte = DateTime.MinValue;   // refusé pendant l'attente : le premier serveur, lui, crée le compte aussitôt
            Program.JournalFichier("[Appli] Premier serveur créé depuis l'interface locale : le site ne répond pas.");
            Poster(new Dictionary<string, object> { { "type", "ecran" }, { "nom", "creationIci" } });
        }

        void AnnulerPremier()
        {
            essaiPremier++;
            siteVide = passageAuSite = false;
        }

        void AfficherLocale()
        {
            surSite = pageprete = false;
            attenteSite = DateTime.MaxValue;
            dernierGeste = DateTime.Now;
            var coeur = vue.CoreWebView2;
            coeur.SetVirtualHostNameToFolderMapping("appli.survie", Chemins.Ui, CoreWebView2HostResourceAccessKind.Allow);
            // Pas app\cache : cette vue contient aussi la page du site. Seule la conversion d'une partie l'a (ConvertirCoop).
            dossiersMontres = true;
            coeur.Navigate(FenetreSite.Locale + "index.html");
        }

        // Le site ne sait ni relier un domaine ni changer son adresse : l'interface locale s'ouvre sur ce qu'il faut
        // (index.html, « ecran »). Il revient comme après un secours (SuivreSite).
        void MontrerLocale(string ecran)
        {
            ecranVoulu = ecran;
            siteDansSecondes = 0;
            dernierGeste = DateTime.Now;
            bool neuve = vue == null;
            RouvrirFenetre();
            if (neuve || vue == null || vue.CoreWebView2 == null) return;   // en train de s'ouvrir : ChargerVue
            if (surSite) { numeroVue++; AfficherLocale(); }
            else if (pageprete) PosterEcran();
        }

        void PosterEcran()
        {
            if (ecranVoulu == null) return;
            Poster(new Dictionary<string, object> { { "type", "ecran" }, { "nom", ecranVoulu } });
            ecranVoulu = null;
        }

        void Secours(string raison, bool echec = true)
        {
            if (!surSite || vue == null || vue.CoreWebView2 == null) return;
            Program.JournalFichier("[Appli] Interface locale à la place du site : " + raison + ".");
            if (echec) NoterEchecSite();
            numeroVue++;
            AfficherLocale();
        }

        void NoterEchecSite()
        {
            prochainSite = DateTime.Now.AddMinutes(FenetreSite.MinutesAvantEssai(++echecsSite));
        }

        void MessageDuSite(CoreWebView2WebMessageReceivedEventArgs a)
        {
            if (!surSite || !FenetreSite.EstDuSite(a.Source, siteAffiche)) return;
            Dictionary<string, object> m;
            try { m = Json.Serialiseur.DeserializeObject(a.WebMessageAsJson) as Dictionary<string, object>; }
            catch (ArgumentException) { return; }
            string quoi = Json.Texte(m, "fenetre");
            if (quoi == "prete")
            {
                sitePret = true;
                attenteSite = DateTime.MaxValue;
                echecsSite = 0;
                Nettoyage.NoterSite();
                DireAilleurs();
            }
            else if (quoi == "ouvrirAilleurs")
            {
                string refus = OuvrirAilleurs(Json.Texte(m, "groupe"), Json.Texte(m, "serveur"));
                if (refus != null) MontrerRefus(refus);
            }
            else if (quoi == "clic") NoterClic(Json.Texte(m, "ordre"), Json.Texte(m, "numero"));
            // Une fois par minute au plus : un site qui refuse chaque ticket finirait par recharger sans arrêt.
            else if (quoi == "ticket" && (DateTime.Now - dernierTicket).TotalSeconds > 60) { var t = AfficherSite(); }
        }

        void NavigationDemandee(object sender, CoreWebView2NavigationStartingEventArgs a)
        {
            if (surSite ? FenetreSite.EstDuSite(a.Uri, siteAffiche) : a.Uri.StartsWith(FenetreSite.Locale)) return;
            a.Cancel = true;
            LienSuivi(a.Uri, a.IsUserInitiated);
        }

        void LienSuivi(string url, bool clic)
        {
            if (!surSite) { OuvrirLien(url); return; }
            if (!clic) return;
            if (LienCloudex.Lire(url) != null) { Ui(() => LienDuSite(url, true)); return; }
            if (!FenetreSite.Dehors(url)) return;
            try { Process.Start(new Uri(url).AbsoluteUri); }
            catch (System.ComponentModel.Win32Exception) { }
        }

        void NavigationFinie(object sender, CoreWebView2NavigationCompletedEventArgs a)
        {
            if (!surSite) return;
            // Un téléchargement ou un lien parti dans le navigateur « échouent » aussi : seulement les pannes.
            string erreur = a.WebErrorStatus.ToString();
            bool panne = !a.IsSuccess && new[] { "HostNameNotResolved", "CannotConnect", "Timeout", "Disconnected", "ConnectionReset", "ServerUnreachable" }.Contains(erreur);
            if (panne || a.HttpStatusCode >= 500) Ui(() => Secours("le site répond " + (panne ? erreur : "une erreur " + a.HttpStatusCode)));
        }

        // Chaque seconde.
        async void SuivreSite(DateTime t)
        {
            if (vue == null || vue.CoreWebView2 == null || passageAuSite || vueEndormie) return;
            if (surSite)
            {
                if (!SiteVoulu) { Secours(cloudPerdu != null ? "le cloud est à réparer" : PhraseRemplacee ? "la phrase du compte a changé" : "plus de serveur sur ce PC", cloudPerdu == null && !PhraseRemplacee); return; }
                if (t >= attenteSite) { Secours("le site ne voit pas ce PC"); return; }
                if (siteAffiche != SiteFenetre)
                {
                    Program.JournalFichier("[Appli] Le site a changé d'adresse : " + SiteFenetre + ".");
                    await AfficherSite();
                    return;
                }
                if (jeton == null || SiteJointCePc) canalPerdu = DateTime.MinValue;
                else if (canalPerdu == DateTime.MinValue) canalPerdu = t;
                else if ((t - canalPerdu).TotalSeconds > SecondesSansCanal) Secours("le site ne joint plus ce PC");
                return;
            }
            // Interface locale : le site revient quand personne ne s'en sert et que rien ne s'y passe. Taper ou
            // lire ne se voit pas d'ici : fenêtre réduite, ou laissée derrière une autre depuis longtemps.
            // Sinon, à la prochaine ouverture.
            if (!SiteVoulu || !pageprete || rapport != null || t < prochainSite || creationEnCours || demarrageEnCours || majEnCours || reparationEnCours || box != null || directEtape != null
                || arretInstallation != null || entreeEnCours || arretDomaine != null || arretSite != null || majCloudEnCours || lienEnAttente != null || !SiteJointCePc) return;
            var geste = dernierGeste;
            if (!(siteDansSecondes > 0 && (t - geste).TotalSeconds >= siteDansSecondes) && WindowState != FormWindowState.Minimized
                && (ActiveForm == this || (t - geste).TotalMinutes < MinutesSansGeste)) return;
            bool occupe = Occupe;
            passageAuSite = true;
            try
            {
                int n = numeroVue;
                string site = SiteFenetre;
                bool admin = EstAdmin;
                bool repond = await Task.Run(() => FenetreSite.Repond(site, admin));
                if (n != numeroVue || IsDisposed) return;
                if (!repond) { NoterEchecSite(); FinInvitation(); return; }
                if (geste != dernierGeste || Occupe != occupe) return;
                siteDansSecondes = 0;
                await AfficherSite();
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] Site pas affiché : " + ex.Message);
                NoterEchecSite();
            }
            finally { passageAuSite = false; }
        }

        // ---------------------------------------------------------------- près de l'horloge

        NotifyIcon horloge;
        ToolStripMenuItem menuGarder;
        bool rangee;                  // pas de fenêtre (fermée en hébergeant, ou lancée par un onglet) : l'icône près de l'horloge la rouvre
        string lienOnglet;            // un onglet attend Cloudex, sans fenêtre : une mise à jour relance avec ce lien au lieu de fermer
        bool rangerApresLien;         // fenêtre ouverte par un lien relier/ : rangée dès que l'onglet a la suite
        bool etaitOccupe;
        DateTime finRangee, finBulle;
        bool garderAllume;            // jusqu'à la fin de cet hébergement : pas d'arrêt tout seul s'il est vide

        // Un lien qui laisse la personne dans son navigateur, et ce PC a tout pour suivre : serveur connu, compte.
        bool SuiviDansLOnglet(string lien)
        {
            if (!LienCloudex.SansFenetre(lien) || !Connexion.Prete || !AvecCanal || PhraseRemplacee) return false;
            var l = LienCloudex.Lire(lien);
            return LienDIci(l) && MesServeurs.Trouver(l[0]) != null;
        }

        // Lancée sans fenêtre : Application.Run la montre quand même, sauf ici. La poignée suffit aux minuteurs et à Ui().
        protected override void SetVisibleCore(bool visible)
        {
            if (!visible || !rangee || IsHandleCreated) { base.SetVisibleCore(visible); return; }
            if (!options.Rangee) AttendreOnglet(options.Lien);
            CreateHandle();
            ReglerChargeurVue();
            Ui(() =>
            {
                if (options.Rangee) { Initialiser(); return; }   // mise à jour pendant le sommeil : personne ne regarde
                Program.JournalFichier("[Appli] Lancée par le site, sans fenêtre : tout se suit dans l'onglet.");
                Initialiser();
                Bulle("Cloudex travaille ici, près de l'horloge. Continue dans ton navigateur.");
            });
        }

        // guetter : faux quand la page vient d'être rouverte connectée, rien d'autre à réparer.
        void AttendreOnglet(string lien, bool guetter = true)
        {
            rangerApresLien = false;
            lienOnglet = lien;
            PlusTard(300, () => { if (ReferenceEquals(lienOnglet, lien)) lienOnglet = null; });
            if (guetter) GuetterOnglet(lien);
        }

        // La page qui attend ce PC ne le voit pas. Relié au site sans page qui regarde : elle est sur un autre compte (vu le
        // 2026-12-27), le navigateur se rouvre sur celui de ce PC. Pas de lien avec le site : la fenêtre s'ouvre.
        void GuetterOnglet(string lien, bool encore = false, int dans = 0)
        {
            PlusTard(dans > 0 ? dans : encore ? SecondesPourLOnglet - SecondesAutreCompte : SecondesAutreCompte, () =>
            {
                if (IsDisposed || !ReferenceEquals(lienOnglet, lien) || !rangee || siteRegarde || Occupe) return;
                if (majEnCours) { GuetterOnglet(lien, encore); return; }
                if (canalPret && regardDit)
                {
                    // Le site peut avoir à ramener la page au compte de ce PC (canal.js, retrouverCompte) : lui en laisser le temps.
                    var reste = regardDitLe.AddSeconds(SecondesPageRamenee) - DateTime.Now;
                    if (reste > TimeSpan.Zero && !LienCloudex.Relie(lien)) { GuetterOnglet(lien, encore, (int)Math.Ceiling(reste.TotalSeconds)); return; }
                    if (LienCloudex.Relie(lien)) return;   // RelierNavigateur a déjà ouvert la page
                    Journal("[Appli] La page du site est sur un autre compte que ce PC : elle se rouvre sur le bon.");
                    RelierNavigateur(LienCloudex.Lire(lien)[0]);
                    return;
                }
                if (!encore) { GuetterOnglet(lien, true); return; }
                Journal("[Appli] Le lien avec le site ne se fait pas : la fenêtre s'ouvre.");
                RouvrirFenetre();
            });
        }

        bool Occupe { get { return etat != Etat.Arrete || jeton != null || relais || creationEnCours; } }

        void SuivreHorloge(DateTime t)
        {
            if (apercu) return;
            bool occupe = Occupe;
            bool voulue = occupe || rangee || t < finBulle;
            if (voulue && horloge == null) CreerHorloge();
            if (horloge != null)
            {
                if (horloge.Visible != voulue) horloge.Visible = voulue;
                if (voulue)
                {
                    string texte = FenetreSite.Court(enSommeil ? "Cloudex attend une demande du site" : "Cloudex" + (actuel == null ? "" : " : " + actuel.Nom + (etat == Etat.EnLigne ? " est en ligne" : "")));
                    if (horloge.Text != texte) horloge.Text = texte;
                    menuGarder.Visible = etat == Etat.EnLigne;
                    string quitter = occupe ? "Arrêter et quitter" : "Quitter";
                    if (menuQuitter.Text != quitter) menuQuitter.Text = quitter;
                    bool reste = menuGarder.Visible && ResteAllume;
                    if (menuGarder.Checked != reste) menuGarder.Checked = reste;
                }
            }
            if (enSommeil && (!rangee || occupe)) SortirDuSommeil();
            if (rangee && !enSommeil)
            {
                if (vue != null && !creationEnCours) FermerVue();   // l'interface locale suit sa création
                if (occupe) finRangee = DateTime.MinValue;
                else if (finRangee == DateTime.MinValue)
                {
                    finRangee = ResteEnSommeil && !etaitOccupe ? t.AddSeconds(SecondesAvantSommeil) : t.AddMinutes(MinutesApresHebergement);
                    if (etaitOccupe) { etaitOccupe = false; Bulle(alerte ?? detail); }
                }
                else if (t >= finRangee && !majEnCours && !synchroEnCours && !majCloudEnCours && !packEnCours)
                {
                    if (ResteEnSommeil) { EntrerEnSommeil(); return; }
                    Program.JournalFichier("[Appli] Plus rien à héberger, fenêtre fermée : Cloudex se ferme.");
                    fermetureForcee = true;
                    Close();
                }
            }
            etaitOccupe = occupe;
        }

        // ---------- lancement à distance

        // Réglage de ce PC (Mon compte, sur le site) : fenêtre fermée et rien à héberger, Cloudex ne se ferme plus, il
        // s'endort. Endormi, il ne garde que le lien avec le site et les mises à jour ; une page ouverte ou un ordre
        // le réveille. Jamais lancé avec Windows, et rien d'autre ne tourne pendant ce temps.
        bool enSommeil, sommeilDit;
        bool relanceMaj, relanceGroupe, finDeSession;   // pourquoi Cloudex se ferme (DirePourquoi)
        ToolStripMenuItem menuQuitter;

        bool ResteEnSommeil { get { return moi.Distance && !apercu && !options.Test && !options.FermerApres && Connexion.Prete && AvecCanal && MesServeurs.Liste.Count > 0; } }

        void ReglerDistance(bool oui)
        {
            if (moi.Distance == oui) return;
            moi.Distance = oui;
            moi.Enregistrer();
            finRangee = DateTime.MinValue;
            Journal(oui ? "[Appli] Lancement à distance autorisé : fenêtre fermée, Cloudex reste près de l'horloge."
                : "[Appli] Lancement à distance désactivé : Cloudex se ferme avec sa fenêtre.");
        }

        void EntrerEnSommeil()
        {
            // Un travail de fond finit d'abord ; une page ouverte sur le site veut un état à jour.
            if (enSommeil || siteRegarde || prechargeEnCours || pluginsEnCours || cacheJavaEnCours || sondageEnCours || (avance != null && !avance.IsCompleted)
                || (allegement != null && !allegement.IsCompleted)) return;
            enSommeil = true;
            minuteurConsole.Stop();
            if (minuteurVeille != null) minuteurVeille.Stop();
            minuteurNuage.Interval = SecondesTicSommeil * 1000;
            Program.JournalFichier("[Appli] Rien à héberger : Cloudex attend une demande du site.");
            GC.Collect();
            try { using (var moiMeme = Process.GetCurrentProcess()) EmptyWorkingSet(moiMeme.Handle); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Mémoire pas rendue : " + ex.Message); }
        }

        void SortirDuSommeil()
        {
            if (!enSommeil) return;
            enSommeil = false;
            finRangee = DateTime.MinValue;
            distant = null;   // d'avant le sommeil : un ordre attend l'état d'aujourd'hui (AfficherPourOrdre)
            prochainSondage = DateTime.Now;
            minuteurConsole.Start();
            minuteurNuage.Interval = 1000;
            TicNuage();
        }

        void CreerHorloge()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            menu.Items.Add("Ouvrir Cloudex", null, (o, e) => RouvrirFenetre());
            menuGarder = new ToolStripMenuItem("Laisser allumé même vide");
            menuGarder.Click += (o, e) => BasculerResteAllume();
            menu.Items.Add(menuGarder);
            menuQuitter = new ToolStripMenuItem("Arrêter et quitter", null, (o, e) => QuitterDepuisHorloge());
            menu.Items.Add(menuQuitter);
            horloge = new NotifyIcon { Icon = Icon, ContextMenuStrip = menu };
            horloge.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) RouvrirFenetre(); };
            horloge.BalloonTipClicked += (o, e) => RouvrirFenetre();
        }

        void Bulle(string texte)
        {
            if (apercu || string.IsNullOrEmpty(texte)) return;
            finBulle = DateTime.Now.AddSeconds(12);   // sans icône, pas de bulle
            SuivreHorloge(DateTime.Now);
            horloge.ShowBalloonTip(10000, Chemins.NomAppli, texte.Length <= 250 ? texte : texte.Substring(0, 249) + "…", ToolTipIcon.None);
        }

        void RangerPresDeLHorloge()
        {
            if (rangee) return;
            rangee = true;
            finRangee = DateTime.MinValue;
            // Cacher puis fermer la page laissent passer les messages de Windows : une extinction reçue là
            // vient de remontrer la fenêtre (MontrerExtinction), elle ne doit pas rester cachée.
            Hide();
            if (rangee) SuivreHorloge(DateTime.Now);
            if (!rangee) { Show(); return; }
            if (!Occupe && ResteEnSommeil)
            {
                if (!sommeilDit) Bulle("Cloudex reste ici, près de l'horloge. Tu peux lancer ton serveur depuis ton téléphone.");
                sommeilDit = true;
                return;
            }
            Bulle(etat == Etat.Arret || etat == Etat.Envoi ? "Cloudex envoie le monde" + (fermetureDemandee ? ", puis se ferme tout seul." : ".")
                : etat == Etat.EnLigne ? "Le serveur reste allumé. Cloudex est ici, près de l'horloge." : "Cloudex continue ici, près de l'horloge.");
        }

        // La page et tous ses processus : rien ne tourne pour une fenêtre que personne ne regarde.
        void FermerVue()
        {
            numeroVue++;
            surSite = pageprete = vueEndormie = false;
            attenteSite = DateTime.MaxValue;
            var ancienne = vue;
            vue = null;
            Controls.Remove(ancienne);
            try { ancienne.Dispose(); }
            catch (InvalidOperationException) { }   // navigateur de WebView2 déjà arrêté
            GC.Collect();
        }

        async void RouvrirFenetre()
        {
            if (IsDisposed) return;
            if (!rangee) { DevantTout(); return; }
            rangee = false;
            SortirDuSommeil();
            // Rouverte pendant l'arrêt : on veut s'en servir, elle ne se ferme plus toute seule après.
            if (!extinction) fermetureDemandee = false;
            Show();
            DevantTout();
            if (vue != null) return;
            CreerVue();
            await OuvrirVue();
        }

        void CreerVue()
        {
            vue = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Fond };
            Controls.Add(vue);
        }

        void DevantTout()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        void QuitterDepuisHorloge()
        {
            int autres = joueurs.Count(n => !string.Equals(n, PseudoIci, StringComparison.OrdinalIgnoreCase));
            string question = envoiRate ? "Le monde n'est pas encore envoyé. Il partira au prochain lancement de Cloudex. Quitter quand même ?"
                : etat == Etat.EnLigne && autres > 0 ? (autres == 1 ? "Quelqu'un joue" : autres + " personnes jouent") + " encore. Arrêter le serveur et quitter ?"
                : ResteEnSommeil ? (Occupe ? "Arrêter le serveur et quitter ? " : "Quitter Cloudex ? ") + "Tu ne pourras plus lancer ton serveur à distance tant que tu ne l'auras pas rouvert sur ce PC." : null;
            if (question != null && MessageBox.Show(question, Chemins.NomAppli, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            FermerProprement();
        }

        void FermerProprement()
        {
            if (annulCreation != null) annulCreation.Cancel();
            fermetureDemandee = true;
            if (reglagesEnCours || retourEnCours) { EnvoyerEtat(); return; }   // quelques secondes, puis FinMajPlugins ferme
            if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
            else if (apercu || etat == Etat.Arrete || etat == Etat.Synchro) { fermetureForcee = true; Close(); }
        }

        // Coché aussi quand les réglages du serveur le gardent allumé sur ce PC (reste-allume.txt).
        bool ResteAllume { get { return garderAllume || actuel != null && File.Exists(Ici.ResteAllume); } }

        // Décoché, il s'éteint vraiment : le réglage du serveur est retiré aussi.
        void BasculerResteAllume()
        {
            if (!ResteAllume) { GarderAllume(true); return; }
            if (File.Exists(Ici.ResteAllume))
            {
                try { File.Delete(Ici.ResteAllume); }
                catch (Exception ex) { Journal("[Appli] Le réglage « rester allumé » n'a pas pu être retiré : " + ex.Message); return; }
                garderAllume = true;   // GarderAllume ne dit et n'envoie qu'un changement
            }
            GarderAllume(false);
        }

        void GarderAllume(bool oui)
        {
            if (garderAllume == oui) return;
            garderAllume = oui;
            Journal(oui ? "[Appli] Le serveur reste allumé même vide, jusqu'à ce que tu l'arrêtes."
                : "[Appli] Le serveur s'arrêtera de nouveau tout seul après " + MinutesServeurVide + " minutes sans personne.");
            EnvoyerEtat();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DirePourquoi(extinction || e.CloseReason == CloseReason.WindowsShutDown ? (finDeSession || raisonArret == "session" ? "session" : "extinction") : relanceMaj ? "maj" : relanceGroupe ? "groupe" : "quitte", 800);
            Plantage.Fermer();
            if (horloge != null) horloge.Dispose();   // sinon l'icône reste jusqu'au passage de la souris
            base.OnFormClosed(e);
        }

        // ---------------------------------------------------------------- PC éteint ou mis en veille

        const int WM_POWERBROADCAST = 0x218, PBT_APMSUSPEND = 4, PBT_APMRESUMEAUTOMATIC = 0x12;
        const long ENDSESSION_LOGOFF = 0x80000000;

        // Pourquoi l'hébergement s'arrête, dit au cloud avec /signal et /liberer : « arret » (l'hôte),
        // « passage », « vide », « extinction », « session », « plantage ». null tant qu'il tourne.
        string raisonArret;

        // Lu par ceux qui jouent, au moment d'être déconnectés.
        string MotifPourJoueurs()
        {
            string qui = string.IsNullOrEmpty(PseudoIci) ? "L'hôte" : PseudoIci;
            return raisonArret == "extinction" ? qui + " éteint son PC : le serveur s'arrête. Le monde est enregistré."
                : raisonArret == "session" ? qui + " ferme sa session Windows : le serveur s'arrête. Le monde est enregistré."
                : qui + " a arrêté le serveur. Le monde est enregistré.";
        }

        // Windows ne laisse retenir l'extinction qu'à un programme dont une fenêtre est visible : rangée,
        // elle revient, avec une phrase à la place de la page.
        Label phraseExtinction;

        void MontrerExtinction()
        {
            if (!rangee) return;
            rangee = false;
            if (vue == null)
                Controls.Add(phraseExtinction = new Label
                {
                    Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(236, 238, 241), BackColor = Fond,
                    Font = new Font("Segoe UI", 12f), Text = "Cloudex enregistre le monde et l'envoie.\nLe PC s'éteint tout seul juste après."
                });
            Show();
            DevantTout();
        }

        // « Annuler » sur l'écran de Windows : la page revient à la place de la phrase.
        async void ExtinctionAnnulee()
        {
            if (phraseExtinction == null) return;
            Controls.Remove(phraseExtinction);
            phraseExtinction.Dispose();
            phraseExtinction = null;
            if (vue != null) return;
            CreerVue();
            await OuvrirVue();
        }

        // Windows laisse deux secondes avant de figer les programmes : le monde est écrit sur le disque, et
        // les joueurs savent pourquoi ils sont déconnectés au lieu d'attendre devant un serveur figé.
        void MiseEnVeille()
        {
            DirePourquoi("veille", 300);
            if (serveur == null || serveur.HasExited || etat != Etat.EnLigne || jeton == null) return;
            Journal("[Appli] Le PC se met en veille : monde enregistré, joueurs prévenus.");
            string texte = (string.IsNullOrEmpty(PseudoIci) ? "L'hôte" : PseudoIci) + " a mis son PC en veille : le serveur est en pause.";
            var corps = new Dictionary<string, object> { { "jeton", jeton }, { "etat", NomsEtats[(int)etat] }, { "joueurs", new string[0] }, { "veille", true } };
            var dire = Task.Run(() =>
            {
                try { Nuage.Appeler("POST", "/signal", corps, null, null, 1500); }
                catch (Exception ex) { Program.JournalFichier("[Appli] Veille pas dite au cloud : " + ex.Message); }
            });
            try
            {
                if (EstPalworld) { var api = apiPalworld; if (api != null) Task.Run(() => { api.Envoyer("announce", new Dictionary<string, object> { { "message", texte } }, 700); api.Envoyer("save", null, 1500); }).Wait(1500); }
                else
                {
                    entreeServeur.WriteLine("save-all");
                    entreeServeur.WriteLine("kick @a " + texte);
                }
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Veille : " + ex.Message); }
            dire.Wait(1600);
        }

        void FinDeVeille()
        {
            RefaireLien();
            if (jeton == null) return;
            Journal("[Appli] Le PC sort de veille : le serveur reprend.");
            prochainSignal = DateTime.Now.AddSeconds(3);   // le temps que le réseau revienne
        }
    }
}
