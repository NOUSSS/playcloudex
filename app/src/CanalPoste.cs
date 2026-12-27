// Ordres du site pour ce PC et le compte (voir Canal.cs). Ce qui ouvre un accès (code, phrase, ticket) ne
// sort que dans la réponse à l'ordre qui le demande, jamais dans l'état envoyé en continu.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    partial class FenetrePrincipale
    {
        Action<string> codeAttendu;   // le site attend l'issue du code qu'il a donné (ResultatCode)
        string relierVers;            // lien cloudex://relier/<id> : page à ouvrir déjà connectée, dès que le lien avec le site est là
        DateTime relierFin;

        void OrdresPoste()
        {
            // ---------- premier hébergement
            ordres["parefeu"] = a =>
            {
                ReglerParefeuDirect();
                AttirerAttention("Windows demande ton accord pour laisser entrer tes potes.");
                return Fait();
            };
            ordres["boxRevoir"] = a => { RevoirBox(); return Fait(); };
            ordres["boxOuvrir"] = a => { OuvrirPageBox(); return Fait(); };
            ordres["boxAnnuler"] = a => { if (box != null) FermerBox(); return Fait(); };
            ordres["boxPasser"] = a => { PasserOutre(); return Fait(); };
            ordres["diagnostic"] = a => { if (diagnostiquerAdresse != null) diagnostiquerAdresse(); return Fait(); };

            // ---------- compte
            ordres["pseudo"] = a =>
            {
                string texte = (Json.Texte(a, "texte") ?? "").Trim();
                if (!Regex.IsMatch(texte, "^[A-Za-z0-9_]{3,16}$")) throw new OrdreRefuse("3 à 16 caractères : lettres, chiffres ou _.");
                ChangerPseudo(texte, Json.Vrai(a, "palworld"));
                return Fait();
            };
            ordres["distance"] = a =>
            {
                ReglerDistance(Json.Vrai(a, "oui"));
                DireBonjour();   // avant la réponse : la page relit ce réglage dans la liste des PC
                // Le premier « Héberger » demande un accord (Windows, ou ExigerConfiance), que personne ne donnerait à distance.
                return Fait(new Dictionary<string, object> { { "accordAFaire", moi.Distance && (DirectPropose() || ConfianceAFaire()) } });
            };
            ordres["codeAjouter"] = OrdreCodeAjouter;
            ordres["compteLire"] = async a => VueCompte(await RangerCompte());
            ordres["compteRejoindre"] = OrdreCompteRejoindre;
            ordres["compteCouper"] = async a =>
            {
                string agent = Json.Texte(a, "agent");
                if (string.IsNullOrEmpty(agent) || moi.Phrase == null) throw new OrdreRefuse("Cet agent n'est plus relié.");
                var corps = new Dictionary<string, object> { { "phrase", moi.Phrase }, { "agent", agent } };
                return VueCompte(await Task.Run(() => Compte.Appeler("couper", corps)));
            };
            ordres["ticketAppareil"] = a =>
            {
                var attente = new TaskCompletionSource<Dictionary<string, object>>();
                TicketDuSite(t =>
                {
                    if (t == null) attente.TrySetException(new OrdreRefuse("Le lien avec le site vient de se couper. Réessaie."));
                    else attente.TrySetResult(new Dictionary<string, object> { { "ticket", t } });
                });
                return attente.Task;
            };
            foreach (var nom in new[] { "pseudo", "distance", "codeAjouter", "compteLire", "compteRejoindre", "compteCouper", "ticketAppareil", "phraseMontrer", "phraseChanger" }) ordresSansServeur.Add(nom);

            // ---------- sécurité : la phrase ne part vers le site qu'après un oui sur ce PC
            ordres["phraseMontrer"] = async a =>
            {
                await ExigerAccordDuSite("phraseMontrer", "Montrer ta phrase de compte sur le site ?", 60000);
                if (moi.Phrase == null || moi.Graine != null) VueCompte(await RangerCompte());
                return VuePhrase();
            };
            ordres["phraseChanger"] = async a =>
            {
                await ExigerAccordDuSite("phraseChanger", "Changer ta phrase de compte ?", 60000);
                VueCompte(await ChangerPhrase());
                return VuePhrase();
            };
            ordres["adminsLire"] = a => LireAdmins();
            ordres["adminRetirer"] = async a =>
            {
                ExigerAdmin();
                string qui = Json.Texte(a, "qui") ?? "", sous = Connexion.Installation;
                if (sous == null || !Regex.IsMatch(qui, "^[0-9A-F]{12}$")) throw new OrdreRefuse("Ce PC n'est plus dans la liste.");
                if (qui == Installation.IdAdmin(moi.Machine)) throw new OrdreRefuse("Ce PC ne peut pas se retirer lui-même.");
                if (!CompteCloudflare.Relie) throw new OrdreRefuse("La connexion à Cloudflare a expiré. Refais-la dans Mon compte, Stockage.");
                await Task.Run(() => Installation.RetirerAdmin(sous, qui));
                adminsRetires.Add(qui);
                Journal("[Appli] Un PC n'est plus admin (Mon compte).");
                return await LireAdmins();
            };
            ordres["lienChanger"] = OrdreLienChanger;
            foreach (var nom in new[] { "adminsLire", "adminRetirer", "lienChanger" }) ordresSansServeur.Add(nom);
            ordresSi["adminsLire"] = ordresSi["adminRetirer"] = () => EstAdmin && Connexion.Installation != null;
            ordresSi["lienChanger"] = () => EstAdmin;

            // ---------- annoncé seulement par un PC qui le peut (Annonces)
            ordres["inviter"] = a =>
            {
                // Sans l'afficher ici : inviter marche aussi pendant que ce PC héberge un autre serveur.
                var s = MesServeurs.Trouver(Json.Texte(a, "id"));
                if (s == null || string.IsNullOrEmpty(s.Code)) throw new OrdreRefuse("Ce PC ne connaît pas ce serveur.");
                if (!PeutSur(s.Id, "inviter")) throw new OrdreRefuse(Interdit("inviter"), "droit");
                return Fait(new Dictionary<string, object> { { "code", s.Code }, { "motDePasse", s.MotDePasse } });
            };
            ordresSansServeur.Add("inviter");
            ordresSi["inviter"] = () => MesServeurs.Liste.Any(s => PeutSur(s.Id, "inviter"));
            ordres["stockageLire"] = a => LireStockage(null);
            ordres["stockageJours"] = a =>
            {
                long jours = Json.Nombre(a, "jours");
                if (jours < 1 || jours > 365) throw new OrdreRefuse("Nombre de jours pas valable.");
                return LireStockage((int)jours);
            };
            ordres["stockageReconnecter"] = async a =>
            {
                ExigerStockage();
                if (reconnexionEnCours) throw new OrdreRefuse("La connexion à Cloudflare est déjà ouverte dans le navigateur de ce PC.");
                string rate = await ReconnecterCloudflare();
                if (rate != null) throw new OrdreRefuse(rate);
                return null;
            };
            ordres["stockageVider"] = async a =>
            {
                ExigerStockage();
                if (!CacheLibre) throw new OrdreRefuse("Cloudex se sert du cache. Réessaie dans un moment.");
                await Task.Run(() => Stockage.ViderCache());
                return new Dictionary<string, object> { { "disque", await Task.Run(() => Stockage.Disque()) } };
            };
            // Pour tout le monde : la place prise sur ce PC.
            ordres["placeLire"] = a => VuePlace();
            ordres["placeLiberer"] = async a =>
            {
                Refuser(await Liberer(Json.Texte(a, "id") ?? "", true, Json.Vrai(a, "malgre")));
                return await VuePlace();
            };
            foreach (var nom in new[] { "placeLire", "placeLiberer" }) ordresSansServeur.Add(nom);
            // Ce que seule l'interface locale sait faire : relier un domaine, changer l'adresse du site.
            ordres["ouvrirIci"] = a =>
            {
                ExigerStockage();
                string ecran = Json.Texte(a, "quoi");
                if (ecran != "domaine" && ecran != "site") throw new OrdreRefuse("Cet écran n'existe pas.");
                // La réponse part d'abord : la page qui l'attend va disparaître.
                PlusTard(1, () => MontrerLocale(ecran));
                return Fait();
            };
            foreach (var nom in new[] { "stockageLire", "stockageJours", "stockageReconnecter", "stockageVider", "ouvrirIci" })
            {
                ordresSansServeur.Add(nom);
                ordresSi[nom] = () => StockageVisible;
            }
        }

        // ---------------------------------------------------------------- compte

        // Le code d'un serveur, tapé sur le site : ce PC l'ajoute comme s'il avait été tapé ici.
        async Task<Dictionary<string, object>> OrdreCodeAjouter(Dictionary<string, object> a)
        {
            string code = (Json.Texte(a, "code") ?? "").Trim();
            if (code == "" || code.Length > 200) throw new OrdreRefuse("Colle le lien d'invitation.");
            // Une phrase changerait de compte : le site perdrait ce PC en route.
            var parties = Connexion.Separer(code);
            if (parties[0].IndexOf('@') >= 0) throw new OrdreRefuse("Ce lien est mal écrit. Recopie-le en entier.");
            if (Compte.EstPhrase(parties[0])) throw new OrdreRefuse("C'est une phrase de compte. Il faut le lien d'invitation du serveur.");
            if (parties[1] != null && !Connexion.Ici(parties[1]))
            {
                bool ouvrir = Json.Vrai(a, "ouvrir");
                if (ouvrir) await ExigerAccordDuSite(code, "Ajouter un serveur de « " + NomCourt(parties[1]) + " » et l'ouvrir sur ce PC ?", 15000);
                return await OrdreAilleurs(parties, ouvrir);
            }
            if (codeAttendu != null) throw new OrdreRefuse("Un lien est déjà en cours d'essai.");
            var attente = new TaskCompletionSource<string>();
            codeAttendu = e => attente.TrySetResult(e);
            string rate;
            try
            {
                AjouterCode(parties[0]);
                if (await Task.WhenAny(attente.Task, Task.Delay(18000)) != attente.Task) throw new OrdreRefuse("Le cloud ne répond pas à ce PC. Réessaie dans un instant.");
                rate = attente.Task.Result;
            }
            finally { codeAttendu = null; }
            if (rate != null) throw new OrdreRefuse(rate);
            DireBonjour();   // avant la réponse : la page de ce serveur s'ouvre juste après
            var s = MesServeurs.Liste.FirstOrDefault(x => string.Equals(x.Code, parties[0], StringComparison.OrdinalIgnoreCase));
            return new Dictionary<string, object> { { "serveur", s == null ? null : s.Id } };
        }

        string siteAccepte;   // demande déjà acceptée sur ce PC, après la fin de l'attente du site
        DateTime siteAccepteFin;

        // Le site pilotera ce PC depuis ce compte ou ce cloud : la demande doit venir de quelqu'un qui est devant.
        async Task ExigerAccordDuSite(string pour, string question, int attente)
        {
            if (siteAccepte != pour || DateTime.Now > siteAccepteFin)
                await ExigerAccordIci(question + "\n\nLa demande vient du site. Réponds oui si c'est toi.", () => { siteAccepte = pour; siteAccepteFin = DateTime.Now.AddMinutes(10); }, attente);
            siteAccepte = null;
        }

        // « J'ai déjà une phrase » : ce PC passe dans ce compte. Le lien se rouvre sous le nouveau (SuivreCanal),
        // et la page s'y connecte avec la même phrase.
        async Task<Dictionary<string, object>> OrdreCompteRejoindre(Dictionary<string, object> a)
        {
            var parties = Connexion.Separer(Json.Texte(a, "phrase"));
            if (!Compte.EstPhrase(parties[0])) throw new OrdreRefuse("Il faut les 4 mots de ta phrase.");
            await ExigerAccordDuSite(parties[0] + "@" + parties[1], "Passer ce PC dans un autre compte Cloudex" + (parties[1] == null ? "" : ", chez « " + NomCourt(parties[1]) + " »") + " ?", 30000);
            if (parties[1] != null && !Connexion.Ici(parties[1])) return await OrdreAilleurs(parties, true);
            var r = await EntrerDansCompte(parties[0]);
            if (!r.Ok) throw new OrdreRefuse(Json.Texte(r.Donnees, "erreur"));
            RamenerApres(r.Donnees);   // jusqu'à 15 s par serveur : la réponse doit partir avant que le lien change de compte
            return null;
        }

        // Un serveur (ou un compte) d'une autre installation. « ouvre » : Cloudex s'y relance, la page perd ce PC.
        async Task<Dictionary<string, object>> OrdreAilleurs(string[] parties, bool ouvrir)
        {
            var r = await AjouterAilleurs(parties[0], parties[1], false, ouvrir);
            if (r.Item1 != null) throw new OrdreRefuse(r.Item1);
            var ici = MesServeurs.Liste.FirstOrDefault(x => string.Equals(x.Code, parties[0], StringComparison.OrdinalIgnoreCase));
            if (ici != null) { DireBonjour(); return new Dictionary<string, object> { { "serveur", ici.Id } }; }   // c'était le cloud d'ici
            return new Dictionary<string, object> { { "ailleurs", true }, { "ouvre", r.Item2 } };
        }

        async void RamenerApres(Dictionary<string, object> compte)
        {
            try { await RamenerServeurs(compte); }
            catch (Exception ex) { Journal("[Appli] Serveurs de ce compte pas tous revenus : " + ex.Message); }
        }

        static Dictionary<string, object> VueCompte(ReponseNuage r)
        {
            if (!r.Ok) throw new OrdreRefuse(Json.Texte(r.Donnees, "erreur"));
            var d = new Dictionary<string, object>();
            object v;
            foreach (string k in new[] { "mcp", "agents", "exemples" }) if (r.Donnees.TryGetValue(k, out v)) d[k] = v;
            return d;
        }

        Dictionary<string, object> VuePhrase() { return new Dictionary<string, object> { { "phrase", Connexion.Complet(moi.Phrase) } }; }

        // ---------------------------------------------------------------- admin d'une installation guidée

        readonly HashSet<string> adminsRetires = new HashSet<string>();   // le Worker met quelques secondes à le savoir

        async Task<Dictionary<string, object>> LireAdmins()
        {
            ExigerAdmin();
            var r = await Task.Run(() => Nuage.Appeler("GET", "/admin/cles", null, null, Admin.Cle, 15000, ""));
            // Cloud pas encore à jour : pas de liste.
            var admins = r.Ok ? Json.Dicos(r.Donnees, "admins").Where(x => !adminsRetires.Contains(Json.Texte(x, "id") ?? "")).ToArray() : new Dictionary<string, object>[0];
            return new Dictionary<string, object> { { "admins", admins } };
        }

        // Un lien d'invitation neuf : l'ancien n'ouvre plus rien. Jamais pendant qu'un pote héberge, son PC ne pourrait plus
        // envoyer le monde.
        async Task<Dictionary<string, object>> OrdreLienChanger(Dictionary<string, object> a)
        {
            ExigerAdmin();
            var s = MesServeurs.Trouver(Json.Texte(a, "id"));
            if (s == null) throw new OrdreRefuse("Ce PC ne connaît pas ce serveur.");
            var e = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, s.Id, Admin.Cle, 15000, ""));
            if (!e.Ok) throw new OrdreRefuse("Le cloud ne répond pas à ce PC. Réessaie dans un instant.");
            var pris = Json.Dico(e.Donnees, "hebergeur") ?? Json.Dico(e.Donnees, "reserve");
            if (pris != null && !EstMoi(pris)) throw new OrdreRefuse((Json.Texte(pris, "pseudo") ?? "Quelqu'un") + " héberge ce serveur. Change le lien quand sa partie sera finie.");
            var coupe = Json.Dico(e.Donnees, "coupure");
            if (coupe != null && !EstMoi(coupe) && Json.Nombre(coupe, "quand") > DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeMilliseconds())
                throw new OrdreRefuse((Json.Texte(coupe, "pseudo") ?? "Quelqu'un") + " a été coupé et n'a pas encore renvoyé sa partie. Change le lien après.");
            var corps = new Dictionary<string, object> { { "id", s.Id }, { "nouveauCode", true } };
            var r = await Task.Run(() => Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));
            string code = Json.Texte(r.Donnees, "code");
            if (!r.Ok || string.IsNullOrEmpty(code)) throw new OrdreRefuse("Le cloud n'a pas changé le lien (" + r.Code + "). Réessaie.");
            var neuf = InfosServeur.Depuis(s.VersJson());
            neuf.Code = code;
            MesServeurs.Ajouter(neuf);   // tout de suite : l'ancien est déjà refusé, même à ce PC s'il héberge
            if (actuel != null && actuel.Id == neuf.Id) { actuel = neuf; Connexion.Code = code; codeRefuse = false; }
            var infos = await Task.Run(() => { try { return Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code); } catch (Exception) { return null; } });
            if (infos != null && infos.Ok) { neuf.MajDepuis(infos.Donnees); MesServeurs.Ajouter(neuf); }
            Journal("[Appli] Lien d'invitation de « " + neuf.Nom + " » changé. L'ancien ne marche plus.");
            DireBonjour();   // le site vérifie les serveurs de ce PC par leur code
            EnvoyerEtat();
            return null;
        }

        // ---------------------------------------------------------------- relier un navigateur

        // cloudex://relier/<id> : « Ouvrir Cloudex » sur la page d'un serveur. La page se rouvre avec un
        // ticket, toujours à l'adresse du site de l'installation.
        void RelierNavigateur(string id)
        {
            relierVers = id;
            relierFin = DateTime.Now.AddMinutes(5);
        }

        void SuivreRelier(DateTime t)
        {
            if (relierVers == null) return;
            if (t > relierFin)
            {
                LienRefuse();
                Journal("[Appli] Le site n'a pas pu être ouvert déjà connecté : le lien avec lui ne se fait pas.");
                if (rangee) Bulle("Cloudex n'arrive pas à joindre le site. Clique ici pour ouvrir sa fenêtre.");
                return;
            }
            string id = relierVers;
            // Serveur tout juste ajouté : son code doit être dans le compte avant d'ouvrir sa page.
            if (!canalPret || Instance.Site == null || Instance.Site != Instance.SiteConfirme || MesServeurs.Trouver(id) == null || Bonjour() != bonjourDit) return;
            relierVers = null;
            TicketDuSite(ticket =>
            {
                if (ticket == null) { if (relierVers == null) relierVers = id; return; }
                if (!Regex.IsMatch(ticket, "^[0-9a-f.]{1,200}$")) return;
                try { Process.Start(new ProcessStartInfo(Instance.PageSite("entrer#" + ticket + "/" + id)) { UseShellExecute = true }); }
                catch (Exception ex) { Journal("[Appli] Site pas ouvert : " + ex.Message); return; }
                // Fenêtre montrée seulement pour demander d'ajouter ce serveur : la suite est dans l'onglet.
                if (rangerApresLien) { RangerPresDeLHorloge(); AttendreOnglet("cloudex://fond/" + id); }
            });
        }

        // ---------------------------------------------------------------- stockage

        async Task<Dictionary<string, object>> VuePlace()
        {
            bool cache = EstAdmin && StockageVisible;
            return await Task.Run(() => new Dictionary<string, object> { { "disque", Stockage.Disque() }, { "serveurs", Place.SurCePc().ToArray() }, { "cacheSeVide", cache } });
        }

        bool liberationEnCours;
        DateTime prochaineLiberation = DateTime.Now.AddMinutes(20);

        // Rend la place d'un serveur sur ce PC ; l'erreur, ou null. tout : ses parties mises de côté aussi. malgre : un serveur
        // que ce PC ne connaît plus, dont le cloud ne dit rien.
        async Task<string> Liberer(string id, bool tout, bool malgre)
        {
            bool jeu = id == Place.JeuPalworld;
            if (!jeu && !Creation.IdValide.IsMatch(id)) return "ce serveur n'est pas sur ce PC";
            if (!PeutChanger() || serveur != null || majPluginsEnCours || retourEnCours || reglagesEnCours) return "Cloudex est occupé. Réessaie quand ce PC n'héberge pas";
            var s = MesServeurs.Trouver(id);
            if (!jeu && s == null && !malgre) return "ce PC ne connaît plus ce serveur";
            liberationEnCours = true;
            try
            {
                await ArreterAvance();
                ArreterCacheJava();
                while (cacheJavaEnCours || (allegement != null && !allegement.IsCompleted)) await Task.Delay(100);
                await verrouEnvoi.WaitAsync();
                try
                {
                    var sync = jeu ? null : actuel != null && actuel.Id == id ? synchro : new SynchroServeur(ServeurLocal.Pour(id));
                    string refus = await Task.Run(() =>
                    {
                        if (jeu)
                        {
                            foreach (var d in new[] { Palworld.Dossier, Palworld.DossierSteamCmd }) if (Directory.Exists(d)) Directory.Delete(d, true);
                            return null;
                        }
                        string non = s == null ? null : Place.Refus(sync, s.Code);
                        if (non == null) Place.Effacer(sync, tout);
                        return non;
                    });
                    if (refus != null) return refus;
                }
                finally { verrouEnvoi.Release(); }
                Journal("[Appli] Place libérée sur ce PC : " + (jeu ? "serveur dédié de Palworld" : s == null ? id : s.Nom) + ".");
                return null;
            }
            catch (IOException ex) { return "un fichier est encore ouvert. Ferme ce qui s'en sert et réessaie (" + ex.Message + ")"; }
            catch (UnauthorizedAccessException ex) { return "Windows refuse d'effacer un fichier (" + ex.Message + ")"; }
            catch (Exception ex) { return ex.Message; }
            finally
            {
                liberationEnCours = false;
                if (actuel != null) MajDerniereSauvegarde();
                EnvoyerEtat();
            }
        }

        // Un monde que ce PC n'héberge plus : un autre l'a hébergé depuis, le cloud l'a. Jamais chez le dernier hôte.
        async void LibererInutile(DateTime t)
        {
            if (!PeutChanger() || serveur != null || fermetureDemandee || apercu) return;
            if (JeuOuvert.Maintenant()) { prochaineLiberation = t.AddMinutes(5); return; }
            prochaineLiberation = t.AddHours(12);
            foreach (var s in MesServeurs.Liste.ToList())
            {
                var ici = ServeurLocal.Pour(s.Id);
                if (!File.Exists(ici.Manifeste) || !Place.Delaisse(ici)) continue;
                try
                {
                    var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                    string par = Json.Texte(r.Donnees, "parQui");
                    if (!r.Ok || par == null || par == moi.PseudoPour(s.Palworld)) continue;
                    string refus = await Liberer(s.Id, false, false);
                    if (refus != null) Program.JournalFichier("[Appli] " + s.Nom + " gardé sur ce PC : " + refus + ".");
                }
                catch (Exception ex) { Program.JournalFichier("[Appli] Place pas libérée : " + ex.Message); }
            }
        }

        void ExigerStockage()
        {
            ExigerAdmin();
            if (!StockageVisible) throw new OrdreRefuse("Le stockage se suit seulement sur une installation à toi.");
        }

        // Les trois lectures de Mon compte > Stockage, en une réponse ; chacune dit elle-même si elle a raté.
        async Task<Dictionary<string, object>> LireStockage(int? jours)
        {
            ExigerStockage();
            if (jours != null && joursEnCours) throw new OrdreRefuse("Un changement est déjà en cours.");
            var d = new Dictionary<string, object>();
            if (jours != null) joursEnCours = true;
            try
            {
                var disque = Task.Run(() => Stockage.Disque());
                var place = Task.Run(() => Stockage.Serveurs(jours));
                bool rate = false;
                try { d["serveurs"] = await place; if (jours != null) Journal("[Appli] Versions des mondes gardées " + jours + " jours."); }
                catch (AccesRefuseException) { d["erreurServeurs"] = "la clé d'admin de ce PC est refusée par le cloud"; }
                catch (Exception ex) { d["erreurServeurs"] = ex.Message; rate = jours != null; }
                // Changement peut-être fait quand même (réponse perdue) : relu, comme LireServeurs.
                if (rate) try { d["serveurs"] = await Task.Run(() => Stockage.Serveurs(null)); } catch (Exception) { }
                // Après le changement : Cloudflare compte ce qui reste.
                try { d["cloudflare"] = await Task.Run(() => Stockage.Compteurs()); }
                catch (Exception ex) { d["cloudflare"] = new Dictionary<string, object> { { "erreur", CompteCloudflare.Relie ? ex.Message : null } }; }
                try { d["disque"] = await disque; }   // « pc » est pris : le Worker y met le PC qui répond
                catch (Exception ex) { Journal("[Appli] Place sur ce PC illisible : " + ex.Message); }
            }
            finally { if (jours != null) joursEnCours = false; }
            return d;
        }
    }
}
