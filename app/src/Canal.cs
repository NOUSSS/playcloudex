// Lien permanent (WebSocket) entre ce PC et le Worker : état et console vers le site, ordres du site vers ce
// PC. Contrat des messages : en tête de worker/canal.js.
// Ordres en liste fermée, jamais un chemin, une commande ni une adresse venus du site. Ce PC revérifie tout :
// le site peut avoir du retard. Le lien coupé n'arrête jamais un serveur de jeu.
// Ajouter un ordre : dans OrdresGestion, OrdresDroits, OrdresJoueurs, OrdresMods ou OrdresPoste, et dans ORDRES de canal.js. Une réponse
// n'emploie pas t, n, pc, ok, erreur ni texte pour ses données : ces noms portent le message.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Threading.Timer;

namespace Cloudex
{
    // Le lien lui-même, sans rien savoir de l'appli : il s'ouvre, reçoit, envoie, et dit quand il se ferme.
    class Canal
    {
        const int SecondesPing = 45, SecondesMuet = 100, TailleMax = 1024 * 1024;
        readonly ClientWebSocket ws = new ClientWebSocket();
        readonly SemaphoreSlim tour = new SemaphoreSlim(1, 1);
        long dernier;   // Environment.TickCount du dernier signe de vie

        public bool Ouvert { get { return ws.State == WebSocketState.Open; } }
        public bool FiniNormalement { get { return ws.CloseStatus == WebSocketCloseStatus.NormalClosure; } }

        // Le site a fermé ce compte : sa phrase a été changée (4005 sur un lien ouvert, 410 à l'ouverture, « fermer » dans canal.js).
        public static bool CompteFerme(Exception ex)
        {
            for (; ex != null; ex = ex.InnerException)
            {
                if (ex is CompteFermeException) return true;
                var web = ex as WebException;
                var rep = web == null ? null : web.Response as HttpWebResponse;
                if (rep != null) return rep.StatusCode == HttpStatusCode.Gone;
            }
            return false;
        }

        // Empreinte de la phrase de compte : le même calcul que canal.js (empreintePhrase). null : pas 4 mots.
        public static string Empreinte(string phrase)
        {
            string sans = (phrase ?? "");
            int arobase = sans.IndexOf('@');
            if (arobase >= 0) sans = sans.Substring(0, arobase);
            var lettres = new StringBuilder();
            foreach (char c in sans.Normalize(NormalizationForm.FormD))
                if (c < '\u0300' || c > '\u036f') lettres.Append(char.ToLowerInvariant(c));
            var mots = Regex.Matches(lettres.ToString(), "[a-z]+").Cast<Match>().Select(m => m.Value).ToArray();
            if (mots.Length != 4) return null;
            return Nuage.Sha("cloudex-site:" + string.Join(" ", mots));
        }

        // Vit jusqu'à la coupure (exception ou fermeture en face). « pret » : le lien est ouvert.
        // code null : pas encore de serveur, la clé d'admin de ce cloud le remplace.
        public async Task Vivre(string url, string code, string compte, Action pret, Action<Dictionary<string, object>> recu)
        {
            if (code != null) ws.Options.SetRequestHeader("X-Code", code); else ws.Options.SetRequestHeader("X-Admin", Admin.Cle);
            ws.Options.SetRequestHeader("X-Compte", compte);
            using (var delai = new CancellationTokenSource(20000))
                await ws.ConnectAsync(new Uri(Regex.Replace(url.TrimEnd('/'), "^http", "ws") + "/canal"), delai.Token).ConfigureAwait(false);
            dernier = Environment.TickCount;
            pret();
            using (var battement = new Timer(o => Battre(), null, SecondesPing * 1000, SecondesPing * 1000))
            {
                var morceau = new byte[16384];
                var message = new System.IO.MemoryStream();
                while (ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(new ArraySegment<byte>(morceau), CancellationToken.None).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        if (r.CloseStatus != null && (int)r.CloseStatus.Value == 4005) throw new CompteFermeException();
                        return;
                    }
                    message.Write(morceau, 0, r.Count);
                    if (message.Length > TailleMax) throw new InvalidOperationException("message trop long");
                    if (!r.EndOfMessage) continue;
                    dernier = Environment.TickCount;
                    string texte = Encoding.UTF8.GetString(message.ToArray());
                    message.SetLength(0);
                    if (texte == "pong") continue;
                    Dictionary<string, object> m = null;
                    try { m = Json.Serialiseur.DeserializeObject(texte) as Dictionary<string, object>; }
                    catch (ArgumentException) { }
                    if (m != null) recu(m);
                }
            }
        }

        void Battre()
        {
            // Rien reçu depuis deux pings (PC sorti de veille, réseau changé) : la prise est morte sans le dire.
            if (unchecked(Environment.TickCount - (int)dernier) > SecondesMuet * 1000) { Couper(); return; }
            var t = Dire("ping");
        }

        public Task Envoyer(Dictionary<string, object> m) { return Dire(Json.Serialiseur.Serialize(m)); }

        // Un envoi à la fois : ClientWebSocket refuse deux envois en même temps.
        async Task Dire(string texte)
        {
            await tour.WaitAsync().ConfigureAwait(false);
            try
            {
                if (Ouvert) await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(texte)), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) { Couper(); }   // la boucle de réception le voit et le lien se rouvre
            finally { tour.Release(); }
        }

        public void Couper()
        {
            try { ws.Abort(); }
            catch (ObjectDisposedException) { }
        }
    }

    class CompteFermeException : Exception { }

    // Un ordre refusé, avec la phrase montrée sur le site.
    class OrdreRefuse : Exception
    {
        public const string Attend = "attend";   // rien n'est fait, et ça ne durera pas : le site redonne l'ordre tout seul (pilote.html, ordreA)
        public readonly string Cle;
        public OrdreRefuse(string texte, string cle = "refus") : base(texte) { Cle = cle; }
    }

    partial class FenetrePrincipale
    {
        delegate Task<Dictionary<string, object>> Ordre(Dictionary<string, object> arguments);
        Dictionary<string, Ordre> ordres;
        readonly HashSet<string> ordresSansServeur = new HashSet<string>();
        // Ordres que ce PC n'annonce au site que s'il les accepterait (clé d'admin…) : le site ne montre pas le reste.
        readonly Dictionary<string, Func<bool>> ordresSi = new Dictionary<string, Func<bool>>();

        Canal canal;
        bool canalPret, siteRegarde, siteEtatChange;
        bool regardDit;   // le site a répondu au bonjour : siteRegarde est sûr
        DateTime regardDitLe;
        int essaisCanal;
        DateTime prochainCanal = DateTime.MinValue;
        string canalDe;   // installation et phrase du lien ouvert
        string canalCode;
        bool departEnCours;
        string phraseRemplacee;   // installation et phrase que le site n'accepte plus : changée depuis un autre PC
        bool PhraseRemplacee { get { return phraseRemplacee != null && phraseRemplacee == Connexion.Url + "|" + moi.Phrase; } }
        DateTime prochainDepart;
        string bonjourDit, etatDit;
        Dictionary<string, object> etatSite;
        readonly List<string> consoleSite = new List<string>();
        readonly Dictionary<string, Action<string>> ticketsAttendus = new Dictionary<string, Action<string>>();
        readonly Dictionary<string, Dictionary<string, object>> ordresFaits = new Dictionary<string, Dictionary<string, object>>();
        readonly Queue<string> ordresVus = new Queue<string>();
        readonly Random hasardCanal = new Random();
        System.Windows.Forms.Timer minuteurSite;
        const int LignesPourSite = 300;

        static Task<Dictionary<string, object>> Fait(Dictionary<string, object> donnees = null)
        {
            return Task.FromResult(donnees ?? new Dictionary<string, object>());
        }

        // ---------------------------------------------------------------- le lien

        // Appelé chaque seconde (TicNuage) : ouvre le lien, le rouvre après une coupure, et redit bonjour quand
        // les serveurs ou le pseudo de ce PC ont changé.
        void SuivreCanal(DateTime t)
        {
            // Autre phrase de compte, ou autre installation : l'ancien compte ne doit plus rien pouvoir sur ce PC.
            if (canal != null && canalDe != Connexion.Url + "|" + moi.Phrase)
            {
                var c = canal;
                Dire(MessageDepart(moi.QuitteChange && moi.Quitte == Canal.Empreinte(canalDe.Substring(canalDe.LastIndexOf('|') + 1))));
                canalPret = false;
                canalDe = null;
                PlusTard(3, c.Couper);
                return;
            }
            bool vide = MesServeurs.Liste.Count == 0;
            if (Compte.Base == null || (vide && !(siteVide && EstAdmin))) return;
            if (moi.Phrase == null)
            {
                // Le compte se crée tout seul : c'est lui qui relie ce PC au site.
                if (!CompteEnCours && t >= prochainCompte) SynchroCompte();
                return;
            }
            if (canal != null)
            {
                if (canalPret && Bonjour() != bonjourDit) DireBonjour();
                if (canalPret && moi.Quitte != null && !departEnCours && t >= prochainDepart) DireDepart(canalCode, moi.Quitte);
                return;
            }
            if (t < prochainCanal) return;
            string compte = Canal.Empreinte(moi.Phrase);
            var codes = MesServeurs.Liste.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s => s.Code).ToArray();
            if (compte == null || (codes.Length == 0 && !vide)) { prochainCanal = t.AddMinutes(10); return; }
            // Un code refusé (changé par l'admin) n'empêche pas les autres serveurs : le suivant au prochain essai.
            OuvrirCanal(vide ? null : codes[essaisCanal % codes.Length], compte);
        }

        async void OuvrirCanal(string code, string compte)
        {
            var c = new Canal();
            canal = c;
            canalDe = Connexion.Url + "|" + moi.Phrase;
            canalCode = code;
            string rate = null, url = Connexion.Url;
            try { await Task.Run(() => c.Vivre(url, code, compte, () => Ui(() => { if (canal == c) CanalOuvert(); }), m => Ui(() => { if (canal == c && canalDe == Connexion.Url + "|" + moi.Phrase) MessageDuSite(m); }))); }
            catch (Exception ex)
            {
                rate = ex.Message;
                if (Canal.CompteFerme(ex) && url + "|" + moi.Phrase == canalDe) PhraseChangeeAilleurs(canalDe);
            }
            c.Couper();
            bool etaitPret = canalPret;
            canal = null;
            canalPret = siteRegarde = false;
            if (minuteurSite != null) minuteurSite.Stop();
            foreach (var attendu in ticketsAttendus.Values.ToArray()) attendu(null);
            essaisCanal = etaitPret ? 1 : essaisCanal + 1;
            // 2 s, 4 s, 8 s… une minute au plus, cinq après une dizaine d'échecs ; avec du hasard, pour que les PC ne
            // reviennent pas tous ensemble après un déploiement du Worker.
            double attente = essaisCanal > 10 ? 300 : Math.Min(60, Math.Pow(2, essaisCanal));
            prochainCanal = DateTime.Now.AddSeconds(attente * (0.75 + hasardCanal.NextDouble() / 2));
            if (rate != null && essaisCanal == 3) Program.JournalFichier("[Appli] Lien avec le site pas ouvert, nouvel essai plus tard : " + rate);
        }

        // Ce PC a gardé l'ancienne phrase : le site ne le voit plus, et la nouvelle se tape dans l'interface locale.
        void PhraseChangeeAilleurs(string pour)
        {
            if (phraseRemplacee == pour) return;
            phraseRemplacee = pour;
            Journal("[Appli] La phrase de ton compte Cloudex a changé. Tape la nouvelle dans Mon compte.");
            ecranVoulu = "phrase";
            if (pageprete) PosterEcran();
        }

        static Dictionary<string, object> MessageDepart(bool change)
        {
            return new Dictionary<string, object> { { "t", "quitter" }, { "phraseChangee", change } };
        }

        // Le compte d'avant apprend que ce PC l'a quitté, même si le lien était coupé à ce moment-là : par un lien à son nom,
        // juste le temps de le dire. Redit jusqu'à ce qu'il réponde.
        async void DireDepart(string code, string compte)
        {
            bool dit = false;
            departEnCours = true;
            prochainDepart = DateTime.Now.AddMinutes(10);
            var c = new Canal();
            string url = Connexion.Url;
            bool change = moi.QuitteChange;
            var bonjour = MessageBonjour();
            bonjour["codes"] = bonjour["sait"] = new string[0];
            PlusTard(20, c.Couper);
            try
            {
                await Task.Run(() => c.Vivre(url, code, compte, () =>
                {
                    c.Envoyer(bonjour);
                    c.Envoyer(MessageDepart(change));
                }, m => { }));
                dit = c.FiniNormalement;
            }
            catch (Exception ex) { dit = Canal.CompteFerme(ex); }   // sinon, redit plus tard
            c.Couper();
            departEnCours = false;
            if (!dit || moi.Quitte != compte) return;
            moi.Quitte = null;
            moi.QuitteChange = false;
            moi.Enregistrer();
        }

        void CanalOuvert()
        {
            canalPret = true;
            regardDit = false;
            etatDit = null;
            DireBonjour();
        }

        string[] Annonces() { return LesOrdres().Keys.Where(k => !ordresSi.ContainsKey(k) || ordresSi[k]()).ToArray(); }

        string Bonjour() { return SignatureCodes() + "|" + moi.Pseudo + "|" + moi.PseudoPalworld + "|" + string.Join(",", Annonces()) + "|" + moi.Distance; }

        void DireBonjour()
        {
            bonjourDit = Bonjour();
            Dire(MessageBonjour());
        }

        Dictionary<string, object> MessageBonjour()
        {
            return new Dictionary<string, object>
            {
                { "t", "bonjour" },
                // Tiré de l'identifiant de ce PC, sans le donner : il sert de preuve à celui qui héberge.
                { "pc", Nuage.Sha("canal:" + moi.Machine).Substring(0, 32) },
                { "nom", Environment.MachineName }, { "pseudo", moi.Pseudo }, { "pseudoPalworld", moi.PseudoPalworld }, { "version", MajAppli.VersionLocale().ToString() },
                { "sait", Annonces() }, { "codes", Compte.Codes() }, { "distance", moi.Distance }
            };
        }

        void Dire(Dictionary<string, object> m)
        {
            var c = canal;
            if (c != null && canalPret) { var t = c.Envoyer(m); }
        }

        // Pourquoi ce PC ne répondra plus (« quitte », « extinction », « session », « veille », « maj ») : le site le dit à qui
        // voudrait y lancer son serveur. Coupé net, il ne dit rien, et le site le sait aussi.
        void DirePourquoi(string raison, int attente)
        {
            var c = canal;
            if (c == null || !canalPret) return;
            try { c.Envoyer(new Dictionary<string, object> { { "t", "parti" }, { "raison", raison } }).Wait(attente); }
            catch (AggregateException) { }
        }

        // Une page attend ce PC et ne le voit pas : le lien est coupé, peut-être sans le savoir, ou attend son prochain
        // essai (plusieurs minutes après des échecs). Un essai déjà en route continue.
        void RelierMaintenant()
        {
            essaisCanal = 0;
            prochainCanal = DateTime.MinValue;
            if (canal != null && canalPret) canal.Couper();
        }

        // Réveil du PC : l'ancien lien est mort sans le savoir.
        void RefaireLien()
        {
            essaisCanal = 0;
            if (canal != null) canal.Couper(); else prochainCanal = DateTime.Now.AddSeconds(3);
        }

        void MessageDuSite(Dictionary<string, object> m)
        {
            switch (Json.Texte(m, "t"))
            {
                case "regarde":
                    siteRegarde = Json.Vrai(m, "oui");
                    if (!regardDit) regardDitLe = DateTime.Now;
                    regardDit = true;
                    if (siteRegarde) SortirDuSommeil();
                    if (minuteurSite == null)
                    {
                        minuteurSite = new System.Windows.Forms.Timer { Interval = 300 };
                        minuteurSite.Tick += (o, e) => EnvoyerAuSite();
                    }
                    minuteurSite.Enabled = siteRegarde;
                    consoleSite.Clear();
                    if (!siteRegarde) break;
                    etatDit = null;
                    EnvoyerEtat();
                    Dire(new Dictionary<string, object> { { "t", "console" }, { "debut", true }, { "lignes", historique.Skip(Math.Max(0, historique.Count - LignesPourSite)).Where(l => LignesPermises(new[] { l }).Any()).Select(Courte).ToArray() } });
                    break;
                case "ticket":
                    Action<string> recu;
                    if (ticketsAttendus.TryGetValue(Json.Texte(m, "n") ?? "", out recu)) recu(Json.Texte(m, "ticket"));
                    break;
                case "ordre":
                    SortirDuSommeil();
                    ExecuterOrdre(m);
                    break;
            }
        }

        static string Courte(string ligne) { return ligne.Length > 1000 ? ligne.Substring(0, 1000) + "…" : ligne; }

        // La console et l'état, trois fois par seconde au plus, et seulement quand quelqu'un a le site ouvert.
        void EnvoyerAuSite()
        {
            if (siteEtatChange)
            {
                siteEtatChange = false;
                string neuf = Json.Serialiseur.Serialize(etatSite);
                if (neuf != etatDit) { etatDit = neuf; Dire(new Dictionary<string, object> { { "t", "etat" }, { "etat", etatSite } }); }
            }
            if (consoleSite.Count == 0) return;
            Dire(new Dictionary<string, object> { { "t", "console" }, { "lignes", consoleSite.ToArray() } });
            consoleSite.Clear();
        }

        void ConsolePourSite(string ligne)
        {
            if (!siteRegarde || !LignesPermises(new[] { ligne }).Any()) return;
            consoleSite.Add(Courte(ligne));
            if (consoleSite.Count > LignesPourSite) consoleSite.RemoveRange(0, consoleSite.Count - LignesPourSite);
        }

        // Ce que le site reçoit de l'état de ce PC : seulement ces champs. Jamais les codes d'accès ni la phrase. « consoles »
        // porte le code qui relie le compte Xbox du serveur, seulement chez l'admin : le lien ne va qu'à son compte.
        static readonly string[] ChampsPourSite = { "etat", "mode", "detail", "joueurs", "maxJoueurs", "debut", "hebergeur", "passage", "reserve", "coupure", "relais", "annulable",
            "arretAuto", "garderAllume", "fermeture", "pseudo", "progression", "alerte", "souciAdresse", "direct", "directPropose", "box", "antivirus", "envoiRate", "maj", "majPlugins", "reglages", "retour", "peutChanger", "codeRefuse",
            "gestion", "mods", "consoles", "reparation", "cloudPerdu", "cloudPerduAdmin" };

        void EtatPourSite(Dictionary<string, object> etat)
        {
            if (!siteRegarde) return;
            var d = new Dictionary<string, object>();
            object v;
            foreach (string k in ChampsPourSite) if (etat.TryGetValue(k, out v)) d[k] = v;
            d["serveur"] = actuel == null ? null : new Dictionary<string, object> { { "id", actuel.Id }, { "nom", actuel.Nom }, { "jeu", actuel.Jeu ?? "minecraft" } };
            // La liste d'entrée du cloud, pour la page Joueurs : refus récents, bannis, pseudos peut-être changés.
            var acces = EstPalworld ? null : Json.Dico(distant, "acces");
            d["entrees"] = acces == null ? null : new Dictionary<string, object> { { "essais", Json.Dicos(acces, "essais") }, { "refuses", Json.Dicos(acces, "refuses") },
                { "peutEtre", Json.Dicos(acces, "joueurs").Where(j => Json.Texte(j, "peutEtre") != null).Select(j => new Dictionary<string, object> { { "nouveau", Json.Texte(j, "pseudo") }, { "ancien", Json.Texte(j, "peutEtre") } }).ToList() } };
            // Palworld : le mot de passe du serveur, que le joueur tape en jeu. La page publique ne le montre jamais.
            d["motDePasse"] = EstPalworld ? actuel.MotDePasse : null;
            etatSite = d;
            siteEtatChange = true;
        }

        // La fenêtre Cloudex ouvre le site déjà connecté : un ticket à usage unique, ou null (lien coupé).
        void TicketDuSite(Action<string> recu)
        {
            if (canal == null || !canalPret) { recu(null); return; }
            string n = Guid.NewGuid().ToString("N");
            Action<string> une = v => { if (ticketsAttendus.Remove(n)) recu(v); };
            ticketsAttendus[n] = une;
            PlusTard(8, () => une(null));
            Dire(new Dictionary<string, object> { { "t", "ticket" }, { "n", n } });
        }


        // ---------------------------------------------------------------- les ordres

        Dictionary<string, Ordre> LesOrdres()
        {
            if (ordres != null) return ordres;
            ordres = new Dictionary<string, Ordre>();
            ordres["heberger"] = async a =>
            {
                // L'état lu ici a jusqu'à 10 s : relu avant de dire que la place est prise.
                if (PrisParUnAutre()) MajDistant((await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000))).Donnees);
                return await OrdreHeberger(a);
            };
            ordres["arreter"] = a =>
            {
                if (demarrageEnCours && !Annulable()) throw new OrdreRefuse("Le démarrage vient de commencer.", OrdreRefuse.Attend);
                if (demarrageEnCours) AnnulerDemarrage();
                else if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
                else throw new OrdreRefuse("Ce PC n'héberge pas ce serveur en ce moment.");
                return Fait();
            };
            ordres["laisserTourner"] = a => { if (a.ContainsKey("toujours")) GarderAllume(Json.Vrai(a, "toujours")); LaisserTourner(); return Fait(); };
            ordres["passer"] = a =>
            {
                if (jeton == null || etat != Etat.EnLigne) throw new OrdreRefuse("Le serveur n'est pas en ligne sur ce PC.");
                LancerPassage();
                return Fait();
            };
            ordres["annulerPassage"] = a => { AnnulerPassage(); return Fait(); };
            ordres["prendre"] = a =>
            {
                if (etat != Etat.Arrete || jeton != null || majEnCours) throw new OrdreRefuse("Ce PC finit autre chose…", OrdreRefuse.Attend);
                ExigerPseudo();
                PrendreRelais();
                return Fait();
            };
            ordres["renoncer"] = a => { Renoncer(); return Fait(); };
            ordres["commande"] = a =>
            {
                string texte = (Json.Texte(a, "texte") ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (texte == "" || texte.Length > 1000) throw new OrdreRefuse("Commande vide ou trop longue.");
                if (serveur == null || serveur.HasExited) throw new OrdreRefuse("Le serveur n'est pas lancé sur ce PC.");
                EnvoyerCommande(texte);
                return Fait();
            };
            OrdresGestion();
            OrdresDroits();
            OrdresJoueurs();
            OrdresMods();
            OrdresPoste();
            OrdresGroupes();
            return ordres;
        }

        // Créer, supprimer, changer de logiciel ou de mods : réservé à l'admin. Le compte ne pilote que ses propres
        // PC, donc c'est la clé d'admin de CE PC qui compte.
        void ExigerAdmin()
        {
            if (!EstAdmin) throw new OrdreRefuse("Seul l'admin du serveur peut faire ça.", "admin");
        }

        // Le serveur d'un pote, sur son cloud à lui : ses plugins et ses mods ne se lancent ici qu'après un oui donné sur ce PC,
        // une fois par serveur. Demarrer, PrendreRelais, RevenirA et Reparer le vérifient ; ces ordres le demandent d'abord, pour que le
        // site ait la réponse. Un nouvel ordre qui lance ou pose quelque chose d'un serveur s'ajoute ici.
        static readonly HashSet<string> OrdresAvecAccord = new HashSet<string> { "heberger", "prendre", "packInstaller", "sauvegardeRevenir", "reparer" };

        readonly HashSet<string> confianceDonnee = new HashSet<string>();
        string NoteConfiance { get { return NoteConfianceDe(actuel.Id); } }
        static string NoteConfianceDe(string id) { return Path.Combine(Chemins.EtatsServeurs, id, "confiance.txt"); }

        // La note porte l'adresse du cloud : le même identifiant ailleurs est un autre serveur.
        bool ConfianceAFaire()
        {
            if (actuel == null || EstAdmin || Connexion.DOrigine) return false;
            string pour = actuel.Id + "|" + Connexion.Url;
            if (confianceDonnee.Contains(pour)) return false;
            try { if (!File.Exists(NoteConfiance) || File.ReadAllText(NoteConfiance).Trim() != Connexion.Url) return true; }
            catch (IOException) { return true; }
            confianceDonnee.Add(pour);
            return false;
        }

        // Dernier barrage, au moment de lancer le jeu : un chemin qui aurait oublié la question s'arrête ici.
        bool LancementRefuse()
        {
            if (!ConfianceAFaire()) return false;
            Journal("[Appli] Lancement arrêté : personne n'a accepté ce serveur sur ce PC.");
            RendreSansLancer();
            return true;
        }

        async void RendreSansLancer()
        {
            await Liberer(false);
            ChangerEtat(Etat.Arrete, "Clique sur Héberger pour accepter de lancer ce serveur sur ce PC.");
        }

        // Serveurs déjà pris sur ce PC avant que la question existe : pas reposée. Une seule fois, au lancement.
        static void ReprendreConfiance()
        {
            string fait = Path.Combine(Chemins.EtatsServeurs, "confiance-reprise.txt");
            try
            {
                if (File.Exists(fait)) return;
                foreach (var s in MesServeurs.Liste)
                {
                    string dossier = Path.Combine(Chemins.EtatsServeurs, s.Id);
                    if (File.Exists(Path.Combine(dossier, "manifeste.json"))) File.WriteAllText(Path.Combine(dossier, "confiance.txt"), Connexion.Url);
                }
                Directory.CreateDirectory(Chemins.EtatsServeurs);
                File.WriteAllText(fait, "");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Pour ce qui part de l'interface de ce PC : la question reste jusqu'à la réponse.
        async void AvecConfiance(Action suite, Action<string> refus = null)
        {
            try { await ExigerConfiance(Timeout.Infinite); }
            catch (OrdreRefuse ex)
            {
                if (refus != null) refus(ex.Message);
                return;
            }
            suite();
        }

        async Task ExigerConfiance(int attente = 15000)
        {
            if (!ConfianceAFaire()) return;
            var s = actuel;
            string note = NoteConfiance, cloud = Connexion.Url;
            await ExigerAccordIci("Faire confiance à « " + NomCourt(s.Nom ?? s.Id) + " » ?\n\nSon monde, ses plugins et ses mods vont se lancer sur ce PC. "
                + "Réponds oui si tu connais la personne qui l'a créé.", () =>
                {
                    confianceDonnee.Add(s.Id + "|" + cloud);
                    NoterConfiance(note, cloud);
                }, attente);
            if (actuel != s) throw new OrdreRefuse("Ce PC est passé à un autre serveur. Réessaie.");
        }

        // Pourquoi ce PC refuse un changement (PeutChanger) : l'ordre ne repart tout seul que si c'est l'affaire d'un instant.
        OrdreRefuse RefusOccupe()
        {
            if (envoiRate) return new OrdreRefuse("Le monde n'est pas encore dans le cloud. Cloudex réessaie tout seul : laisse-le ouvert sur ce PC.");
            if (relais) return new OrdreRefuse("Ce PC attend de reprendre le serveur de quelqu'un.");
            return new OrdreRefuse("Ce PC finit autre chose…", OrdreRefuse.Attend);
        }

        static void NoterConfiance(string note, string cloud)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(note)); File.WriteAllText(note, cloud); }
            catch (IOException) { }   // redemandé au prochain lancement
            catch (UnauthorizedAccessException) { }
        }

        // Un nom venu d'un cloud, dans une question de Cloudex : une ligne, jamais plus.
        static string NomCourt(string nom)
        {
            nom = Regex.Replace(nom, @"[\s\p{C}]+", " ").Trim();
            return nom.Length > 40 ? nom.Substring(0, 40) + "…" : nom;
        }

        bool accordDemande;
        int refusAccord;            // « Non » de suite : au troisième, le site attend avant de reposer la question
        DateTime accordRefuse;

        // Un oui donné sur ce PC même, jamais par le site. Sans réponse à temps, l'ordre est refusé, mais le oui compte encore
        // pour l'essai suivant (retenir).
        async Task ExigerAccordIci(string question, Action retenir, int attente)
        {
            if (accordDemande) throw new OrdreRefuse("Réponds à la question posée par Cloudex sur ce PC.", OrdreRefuse.Attend);
            if (attente != Timeout.Infinite && DateTime.Now < accordRefuse) throw new OrdreRefuse("Refusé sur ce PC il y a peu. Réessaie dans quelques minutes.", "accord");
            accordDemande = true;
            var reponse = new TaskCompletionSource<bool>();
            Ui(() =>
            {
                bool oui = false;
                try
                {
                    // Devant le navigateur (MB_TOPMOST, MB_SETFOREGROUND), et « Non » si une touche part toute seule.
                    oui = MessageBox.Show(this, question, Chemins.NomAppli, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, (MessageBoxOptions)0x50000) == DialogResult.Yes;
                    refusAccord = oui ? 0 : Math.Min(5, refusAccord + 1);
                    accordRefuse = DateTime.Now.AddMinutes(refusAccord < 3 ? 0 : refusAccord * refusAccord);
                    if (oui) retenir();
                }
                finally { accordDemande = false; reponse.TrySetResult(oui); }
            });
            if (await Task.WhenAny(reponse.Task, Task.Delay(attente)) != reponse.Task) throw new OrdreRefuse("Réponds à la question posée par Cloudex sur ce PC.", OrdreRefuse.Attend);
            if (!reponse.Task.Result) throw new OrdreRefuse("Refusé sur ce PC.", "accord");
        }

        // Personne n'est forcément devant ce PC : ce qui ouvrirait une question dans sa fenêtre est dit au site.
        void ExigerPseudo() { ExigerPseudo(EstPalworld); }

        void ExigerPseudo(bool palworld)
        {
            if (AvoirPseudo(palworld)) return;
            throw new OrdreRefuse("Cloudex ne connaît pas encore ton pseudo" + (palworld ? "" : " Minecraft") + ". Tape-le dans Cloudex, sur ce PC.", "pseudo");
        }

        bool PrisParUnAutre() { var h = Hebergeur(); return h != null && !EstMoi(h); }

        Task<Dictionary<string, object>> OrdreHeberger(Dictionary<string, object> a)
        {
            if (etat != Etat.Arrete || jeton != null || relais) throw new OrdreRefuse("Ce PC s'occupe déjà d'un serveur.");
            if (majEnCours) throw new OrdreRefuse("Cloudex se met à jour sur ce PC…", OrdreRefuse.Attend);
            if (creationEnCours) throw new OrdreRefuse("Un serveur est en cours de création sur ce PC.");
            ExigerPseudo();
            if (PrisParUnAutre()) throw new OrdreRefuse((Json.Texte(Hebergeur(), "pseudo") ?? "Quelqu'un") + " héberge déjà ce serveur.");
            var cp = Json.Dico(distant, "coupure");
            bool malgre = Json.Vrai(a, "malgreCoupure");
            if (cp != null && !EstMoi(cp) && !malgre) throw new OrdreRefuse(Json.Texte(cp, "pseudo") + " n'a pas envoyé son monde.", "coupure");
            Journal("[Appli] Hébergement demandé depuis le site.");
            malgreCoupure = malgre;
            if (DirectPropose())
            {
                DemarrerAvecAccord();
                AttirerAttention("Windows demande ton accord pour laisser entrer tes potes.");
                return Fait(new Dictionary<string, object> { { "accord", true } });
            }
            Demarrer();
            if (etat == Etat.Arrete && jeton == null && box == null && !reglageDirectEnCours) throw new OrdreRefuse(detail ?? "Le serveur n'a pas pu démarrer.");
            return Fait();
        }

        async void ExecuterOrdre(Dictionary<string, object> m)
        {
            string n = Json.Texte(m, "n"), nom = Json.Texte(m, "nom"), id = Json.Texte(m, "id");
            if (n == null || nom == null) return;
            // Renvoyé après une coupure du lien : jamais refait, sa réponse est redite.
            Dictionary<string, object> reponse;
            if (ordresFaits.TryGetValue(n, out reponse)) { if (reponse != null) Dire(reponse); return; }
            ordresFaits[n] = null;
            ordresVus.Enqueue(n);
            while (ordresVus.Count > 100) ordresFaits.Remove(ordresVus.Dequeue());
            reponse = new Dictionary<string, object>();
            try
            {
                Ordre ordre;
                if (!LesOrdres().TryGetValue(nom, out ordre)) throw new OrdreRefuse("Mets Cloudex à jour sur ce PC.", "version");
                bool affiche = !ordresSansServeur.Contains(nom);
                if (affiche ? PeutChanger() : nom == "inviter") await RelirePourOrdre(id);   // « inviter » marche aussi pendant une partie
                if (affiche) await AfficherPourOrdre(id);
                string droit;
                if (DroitsDesOrdres.TryGetValue(nom, out droit)) ExigerDroit(droit);
                if (OrdresAvecAccord.Contains(nom)) await ExigerConfiance();
                var donnees = await ordre(m);
                if (donnees != null) foreach (var kv in donnees) reponse[kv.Key] = kv.Value;
                reponse["ok"] = true;
            }
            catch (OrdreRefuse ex) { reponse["ok"] = false; reponse["erreur"] = ex.Cle; reponse["texte"] = ex.Message; }
            catch (Exception ex)
            {
                Journal("[Appli] Ordre du site « " + nom + " » raté : " + ex.Message);
                reponse["ok"] = false; reponse["erreur"] = "rate"; reponse["texte"] = ex.Message;
            }
            reponse["t"] = "reponse";
            reponse["n"] = n;
            if (ordresFaits.ContainsKey(n)) ordresFaits[n] = reponse;
            Dire(reponse);
        }

        readonly Dictionary<string, Task> relectures = new Dictionary<string, Task>();   // id → dernière lecture ; en cours, ses ordres la partagent

        // Liste cachée, l'état d'un autre serveur peut dater (AutresARelire) : relu avant de l'afficher, pour que deux ordres
        // au même moment ne se gênent pas. Cloud muet : AfficherPourOrdre fait avec ce qu'il sait.
        async Task RelirePourOrdre(string id)
        {
            var s = MesServeurs.Trouver(id);
            Tuple<DateTime, Dictionary<string, object>> connu;
            if (s == null || (actuel != null && actuel.Id == id)) return;
            if (derniersEtats.TryGetValue(id, out connu) && DateTime.Now - connu.Item1 < TimeSpan.FromSeconds(30)) return;
            Task lecture;
            if (!relectures.TryGetValue(id, out lecture) || lecture.IsCompleted) relectures[id] = lecture = LirePourOrdre(s);
            await lecture;
            if (MesServeurs.Trouver(id) == null) throw new OrdreRefuse("Ce serveur a été supprimé.");
        }

        async Task LirePourOrdre(InfosServeur s)
        {
            string cloud = Connexion.Url;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 5000, s.Code));
                if (cloud == Connexion.Url) RetenirEtat(s.Id, r.Donnees);
            }
            catch (ServeurSupprimeException ex) { ServeurSupprime(s, ex.Nom); }
            catch (Exception ex) { Program.JournalFichier("[Appli] État de « " + s.Nom + " » pas relu avant un ordre : " + ex.Message); }
        }

        // L'appli ne s'occupe que d'un serveur à la fois : celui de l'ordre est affiché d'abord, une fois son état lu.
        async Task AfficherPourOrdre(string id)
        {
            var s = MesServeurs.Trouver(id);
            if (s == null) throw new OrdreRefuse("Ce PC ne connaît pas ce serveur.");
            if (actuel == null || actuel.Id != id)
            {
                if (!PeutChanger()) throw new OrdreRefuse("Ce PC s'occupe déjà d'un autre serveur" + (actuel != null ? " (" + actuel.Nom + ")" : "") + ".");
                ChoisirServeur(s);
            }
            for (int i = 0; distant == null && i < 50; i++) await Task.Delay(200);
            if (actuel == null || actuel.Id != id) throw new OrdreRefuse("Un autre serveur a été ouvert sur ce PC entre-temps. Recommence.");
            if (distant == null) throw new OrdreRefuse("Le cloud ne répond pas à ce PC. Réessaie dans un instant.");
        }
    }
}
