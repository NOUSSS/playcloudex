// Ordres du site pour créer et régler un serveur (voir Canal.cs). Ils appellent les fonctions de la fenêtre,
// qui répondent par un message à la page : Reponse l'attend et le rend au site.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    partial class FenetrePrincipale
    {
        readonly List<Tuple<string, TaskCompletionSource<Dictionary<string, object>>>> reponsesAttendues = new List<Tuple<string, TaskCompletionSource<Dictionary<string, object>>>>();
        // Création lancée depuis le site : où elle en est (jamais le code d'accès), et les mondes de ce PC à importer.
        // Le site n'en connaît qu'une empreinte : leur chemin reste ici.
        Dictionary<string, object> creationSite;
        bool creationDuSite, mondesPourSite;
        object[] mondesSite;
        readonly Dictionary<string, string> cheminsMondes = new Dictionary<string, string>();

        static readonly Regex IdSauvegarde = new Regex(@"^(g:\d{1,12}|p:[A-Za-z0-9_-]{1,80})$");

        void OrdresGestion()
        {
            ordres["reglagesLire"] = OrdreReglagesLire;
            ordres["reglagesChanger"] = OrdreReglagesChanger;
            ordres["memeJoueur"] = OrdreMemeJoueur;
            ordresSi["memeJoueur"] = () => EstAdmin;
            ordres["bedrock"] = OrdreBedrock;
            ordres["retours"] = OrdreRetours;
            ordres["consolesLire"] = OrdreConsolesLire;
            ordres["consolesOuvrir"] = OrdreConsolesOuvrir;
            ordres["consolesAnnuler"] = OrdreConsolesAnnuler;
            ordresSi["consolesLire"] = ordresSi["consolesOuvrir"] = ordresSi["consolesAnnuler"] = () => EstAdmin;
            ordres["arretVide"] = a =>
            {
                string f = Ici.ResteAllume;
                if (Json.Vrai(a, "actif")) { File.Delete(f); garderAllume = false; }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllText(f, "Ce serveur reste allumé sur ce PC même quand personne n'y joue (choisi dans ses réglages).\n");
                }
                Journal(Json.Vrai(a, "actif") ? "[Appli] Le serveur s'arrêtera tout seul quand il sera vide." : "[Appli] Le serveur restera allumé même vide.");
                EnvoyerEtat();
                return Fait();
            };
            ordres["sauvegardesLire"] = async a =>
            {
                string id = actuel.Id;
                var r = await Reponse("sauvegardes", ListerSauvegardes, 60);
                if (Json.Texte(r, "serveur") != id) throw new OrdreRefuse("Un autre serveur a été ouvert sur ce PC entre-temps. Recommence.");
                // « erreur » est le nom du champ des refus : le cloud muet n'en est pas un, les sauvegardes de ce PC sont là.
                return new Dictionary<string, object> { { "liste", r["liste"] }, { "taillePc", r["taillePc"] }, { "cloudMuet", r["erreur"] != null }, { "retours", actuel.Retours } };
            };
            ordres["sauvegardeRevenir"] = async a =>
            {
                string sauvegarde = Json.Texte(a, "sauvegarde") ?? "";
                if (!IdSauvegarde.IsMatch(sauvegarde)) throw new OrdreRefuse("Sauvegarde inconnue.");
                ExigerPseudo();
                // Ici, pas dans RevenirA : son refus répondrait au premier des deux clics (Reponse).
                if (retourDemande || retourApres != null) throw new OrdreRefuse("Un retour à une sauvegarde est déjà en cours.");
                Journal("[Appli] Retour à une sauvegarde demandé depuis le site.");
                Refuser(Json.Texte(await Reponse("retour", () => RevenirA(sauvegarde), Mode() == "moi" ? 580 : 280), "erreur"));
                return null;
            };
            ordres["reparer"] = async a =>
            {
                string accord = Json.Texte(a, "accord");
                ExigerPseudo();
                // Ici, pas dans Reparer : son refus répondrait au premier des deux clics (Reponse).
                if (reparationEnCours) throw new OrdreRefuse("La réparation est déjà en cours.");
                var r = await Reponse("reparation", () => Reparer(accord), 280);
                Refuser(Json.Texte(r, "erreur"));
                return r.Where(v => v.Key != "type" && v.Key != "erreur").ToDictionary(v => v.Key, v => v.Value);
            };
            ordres["serveurSupprimer"] = async a =>
            {
                ExigerAdmin();
                if (suppressionEnCours) throw new OrdreRefuse("La suppression est déjà en cours.");
                Refuser(Json.Texte(await Reponse("suppression", SupprimerServeur, 60), "erreur"));
                return null;
            };
            ordres["creationInfos"] = OrdreCreationInfos;
            ordres["creer"] = OrdreCreer;
            ordres["creerAnnuler"] = a => { if (annulCreation != null) annulCreation.Cancel(); return Fait(); };
            foreach (var sans in new[] { "creationInfos", "creer", "creerAnnuler" }) ordresSansServeur.Add(sans);
        }

        // Les erreurs de l'appli sont des bouts de phrase (« le serveur est occupé ») : le site montre une phrase.
        static void Refuser(string erreur)
        {
            if (string.IsNullOrEmpty(erreur)) return;
            throw new OrdreRefuse(char.ToUpper(erreur[0]) + erreur.Substring(1) + (".!?".IndexOf(erreur[erreur.Length - 1]) >= 0 ? "" : "."));
        }

        // Le message de ce type que « lancer » fera poster à la page.
        async Task<Dictionary<string, object>> Reponse(string type, Action lancer, int secondes)
        {
            var attendue = Tuple.Create(type, new TaskCompletionSource<Dictionary<string, object>>());
            reponsesAttendues.Add(attendue);
            try
            {
                lancer();
                var finie = await Task.WhenAny(attendue.Item2.Task, Task.Delay(secondes * 1000));
                if (finie == attendue.Item2.Task) return attendue.Item2.Task.Result;
            }
            finally { reponsesAttendues.Remove(attendue); }
            throw new OrdreRefuse("Ça prend plus de temps que prévu. Regarde dans un instant si c'est fait.", "delai");
        }

        // Appelé par Poster : vrai si ce message répond au site, la page de Cloudex n'a alors rien à montrer.
        bool PourLeSite(Dictionary<string, object> message)
        {
            string type = Json.Texte(message, "type");
            if (type == "creation" && creationDuSite) { SuivreCreationSite(message); return true; }
            if (type == "mondesTrouves" && mondesPourSite) { mondesPourSite = false; MondesPourSite(message); return true; }
            var attendue = reponsesAttendues.FirstOrDefault(r => r.Item1 == type);
            if (attendue == null) return false;
            reponsesAttendues.Remove(attendue);
            attendue.Item2.TrySetResult(message);
            return true;
        }

        // Champ « gestion » de l'état de ce PC.
        Dictionary<string, object> EtatGestion()
        {
            return new Dictionary<string, object>
            {
                { "admin", EstAdmin }, { "droits", MesDroits() }, { "peutCreer", EstAdmin && PeutChanger() && serveur == null },
                { "arretVide", actuel == null || !ResteAllume },
                { "majMonde", Json.Nombre(distant, "majMonde") }, { "retourEnMarche", true },   // l'hôte revient à une sauvegarde sans arrêter lui-même
                { "joueursEteint", true },   // liste, bannis et opérateurs serveur éteint
                { "creation", creationSite }, { "mondes", mondesSite },
                { "cloudExpire", cloudExpire && !CompteCloudflare.Relie && Installation.CloudEnRetard(Instance.Cloud) }
            };
        }

        // ---------------------------------------------------------------- réglages

        void ExigerMinecraft()
        {
            if (EstPalworld) throw new OrdreRefuse("Pas pour ce jeu.");
        }

        async Task<Dictionary<string, object>> OrdreReglagesLire(Dictionary<string, object> a)
        {
            var s = actuel;
            bool resteAllume = ResteAllume;
            string mode = Mode();
            if (mode == "autre") PrevenirHote();   // un changement partira vite
            var r = await Reponse("reglages", LireReglages, 60);
            if (Json.Texte(r, "serveur") != s.Id) throw new OrdreRefuse("Un autre serveur a été ouvert sur ce PC entre-temps. Recommence.");
            Refuser(Json.Texte(r, "erreur"));
            var rendu = new Dictionary<string, object> { { "arretVide", !resteAllume }, { "retours", s.Retours } };
            object v;
            foreach (string k in new[] { "vide", "valeurs", "defauts", "logo", "redemarrage", "enDirect", "plugins" }) if (r.TryGetValue(k, out v)) rendu[k] = v;
            if (EstPalworld || ServeurModde || EstPvp) return rendu;
            var plugins = Json.Textes(r, "plugins");
            bool present = plugins.Any(p => p.StartsWith("Geyser-Spigot", StringComparison.OrdinalIgnoreCase));
            rendu["bedrock"] = s.Bedrock ?? present;
            rendu["bedrockAttend"] = mode != "libre" && s.Bedrock != null && s.Bedrock != present;
            rendu["bedrockFige"] = Json.Vrai(r, "fige");
            return rendu;
        }

        // Serveur PvP (Pvp.cs) : le même partout, seuls son logo, sa description et ses places se changent.
        bool EstPvp { get { return actuel != null && (actuel.Genre == ServeurPvp.Genre || Json.Texte(distant, "genre") == ServeurPvp.Genre); } }

        // Fabric ou NeoForge : ni Geyser ni Floodgate.
        bool ServeurModde { get { return (Json.Texte(Json.Dico(distant, "mods"), "logiciel") ?? "paper") != "paper"; } }

        // Ce serveur garde ses plugins (Plugins.Garder) : Cloudex n'en ajoute ni n'en retire aucun.
        Task<bool> PluginsFiges() { return DansLeMonde("plugins/" + Plugins.Garder); }

        // Ce fichier du monde existe-t-il ? Chez l'hôte dans son dossier, sinon dans la dernière génération du cloud.
        async Task<bool> DansLeMonde(string fichier)
        {
            if (Mode() == "moi") return File.Exists(Path.Combine(Ici.Dossier, fichier.Replace('/', '\\')));
            long generation = Json.Nombre(distant, "generation");
            var sync = synchro;
            var connu = pluginsManifeste;
            return generation > 0 && await Task.Run(() => ManifesteDe(generation, sync, connu).Fichiers.ContainsKey(fichier));
        }

        async Task<Dictionary<string, object>> OrdreReglagesChanger(Dictionary<string, object> a)
        {
            ExigerPseudo();
            var m = new Dictionary<string, object>(Json.Dico(a, "valeurs") ?? new Dictionary<string, object>());
            if (a.ContainsKey("logo")) m["logo"] = a["logo"];
            var r = await Reponse("reglagesChanges", () => ChangerReglages(m), 150);
            Refuser(Json.Texte(r, "erreur"));
            return new Dictionary<string, object> { { "enMarche", r["enMarche"] }, { "redemarrage", r["redemarrage"] } };
        }

        // Bedrock au choix : noté au registre pour tous les PC, fait au prochain démarrage (Plugins.ReglerBedrock). Les plugins
        // sont téléchargés tout de suite : le démarrage ne les attendra pas.
        async Task<Dictionary<string, object>> OrdreBedrock(Dictionary<string, object> a)
        {
            ExigerMinecraft();
            if (EstPvp) throw new OrdreRefuse("Les joueurs Bedrock ne peuvent pas entrer sur un serveur PvP.");
            bool actif = Json.Vrai(a, "actif");
            var s = actuel;
            if (ServeurModde) throw new OrdreRefuse("Les joueurs Bedrock ne peuvent pas entrer sur un serveur Fabric ou NeoForge.");
            if (await PluginsFiges()) throw new OrdreRefuse("Ce serveur garde ses plugins tels quels.");
            var r = await Task.Run(() => Nuage.Appeler("POST", "/bedrock", new Dictionary<string, object> { { "actif", actif } }, null, null, 15000, s.Code));
            if (Json.Texte(r.Donnees, "refusDroit") != null) throw new OrdreRefuse(Interdit("reglages"), "droit");
            if (!r.Ok) throw new OrdreRefuse("Le cloud n'a pas pris en compte ce choix (" + r.Code + ").");
            s.MajDepuis(r.Donnees);
            MesServeurs.Enregistrer();
            Journal("[Appli] " + s.Nom + (actif ? " : les joueurs Bedrock pourront entrer au prochain démarrage." : " : sans joueurs Bedrock au prochain démarrage."));
            bool pret = true, panne = false;
            if (actif)
            {
                var prise = Task.Run(() =>
                {
                    try { var derniers = Plugins.DerniersEnCache(); panne = derniers.SansGeyser || Plugins.Precharger(derniers.Where(Plugins.DeBedrock), derniers).Count > 0; return !panne; }
                    catch (Exception ex) { Program.JournalFichier("[Appli] Geyser et Floodgate pas téléchargés d'avance : " + ex.Message); return false; }
                });
                pret = await Task.WhenAny(prise, Task.Delay(45000)) == prise && prise.Result;
            }
            EnvoyerEtat();
            return new Dictionary<string, object> { { "enMarche", Mode() != "libre" }, { "pret", pret }, { "panne", panne } };
        }

        // Combien de versions du monde le cloud garde, pour tous les PC. En choisir moins efface les autres tout de suite.
        async Task<Dictionary<string, object>> OrdreRetours(Dictionary<string, object> a)
        {
            var s = actuel;
            if (!a.ContainsKey("retours")) throw new OrdreRefuse("Ce choix n'existe pas.");
            var r = await Task.Run(() => Nuage.Appeler("POST", "/retours", new Dictionary<string, object> { { "retours", Json.Nombre(a, "retours") } }, null, null, 15000, s.Code));
            string droit = Json.Texte(r.Donnees, "refusDroit");
            if (droit != null) throw new OrdreRefuse(Interdit(droit), "droit");
            if (!r.Ok) throw new OrdreRefuse("Le cloud n'a pas pris en compte ce choix (" + r.Code + ").");
            s.MajDepuis(r.Donnees);
            MesServeurs.Enregistrer();
            Journal("[Appli] " + s.Nom + (s.Retours == 0 ? " : retours en arrière désactivés." : " : retours en arrière sur " + (s.Retours == 1 ? "les 6 dernières heures de jeu." : s.Retours + " jours.")));
            EnvoyerEtat();
            return null;
        }

        // Ouvrir aux consoles (Consoles.cs) : où en est ce serveur, et ce qui l'empêche.
        async Task<Dictionary<string, object>> OrdreConsolesLire(Dictionary<string, object> a)
        {
            ExigerAdmin();
            string non = await ConsolesImpossibles();
            bool installees = non == null && await DansLeMonde(Consoles.Fichier.Replace('\\', '/')) && !await DansLeMonde(Consoles.Annule.Replace('\\', '/'));
            return new Dictionary<string, object> { { "impossible", non }, { "installees", installees } };
        }

        const string BedrockDAbord = "Active d'abord « Joueurs Bedrock » dans les réglages.";
        async Task<string> ConsolesImpossibles()
        {
            if (EstPalworld) return "Pas pour ce jeu.";
            if (EstPvp) return "Les joueurs console ne peuvent pas entrer sur un serveur PvP.";
            if (ServeurModde) return "Les joueurs console ne peuvent pas entrer sur un serveur Fabric ou NeoForge.";
            if (actuel.Bedrock == false) return BedrockDAbord;
            if (!actuel.Joignable) return "Ce serveur n'a pas encore d'adresse.";
            if (Mode() != "moi" && Json.Nombre(distant, "generation") <= 0) return "Héberge d'abord ce serveur une fois.";
            bool choisi = actuel.Bedrock == true;
            if (await PluginsFiges()) return "Ce serveur garde ses plugins tels quels.";
            // Jamais choisi (Paper sans plugins) : sans Geyser, l'extension ne se charge pas et le code n'arrive jamais.
            return choisi || await DansLeMonde("plugins/Geyser-Spigot.jar") ? null : BedrockDAbord;
        }

        // Rend la main dès que c'est lancé : la page suit « consoles.ajout » dans l'état.
        async Task<Dictionary<string, object>> OrdreConsolesOuvrir(Dictionary<string, object> a)
        {
            ExigerAdmin();
            ExigerPseudo();
            var s = actuel;
            string non = await ConsolesImpossibles();
            if (non != null) throw new OrdreRefuse(non);
            if (s != actuel) throw new OrdreRefuse("Un autre serveur a été ouvert sur ce PC entre-temps. Recommence.");
            if (Mode() != "libre") throw new OrdreRefuse("Possible seulement quand personne n'héberge le serveur.");
            if (!PeutChanger() || majPluginsEnCours || retourEnCours) throw RefusOccupe();
            if (synchro.EnvoiEnAttente) throw new OrdreRefuse("Ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord.");
            ouvrirConsoles = true;
            MajPluginsSeule();
            if (!majPluginsEnCours) throw new OrdreRefuse(detail ?? "Ce PC est occupé. Réessaie dans un instant.");
            EnvoyerEtat();
            return new Dictionary<string, object>();
        }

        // Tant qu'aucun compte n'est relié. « arret » : le serveur tourne, l'extension part quand il s'arrête.
        async Task<Dictionary<string, object>> OrdreConsolesAnnuler(Dictionary<string, object> a)
        {
            ExigerAdmin();
            ExigerPseudo();
            var s = actuel;
            if (consoleCompte != null || (s.Adresses != null && s.Adresses.ContainsKey("console"))) throw new OrdreRefuse("Le compte console de ce serveur est déjà relié.");
            if (arretConsoles != null)   // l'ajout est en cours : il s'arrête, et ce qui serait déjà parti est retiré ensuite
            {
                arretConsoles.Cancel();
                while (majPluginsEnCours) await Task.Delay(200);
                if (s != actuel) throw new OrdreRefuse("Un autre serveur a été ouvert sur ce PC entre-temps. Recommence.");
            }
            string mode = Mode();
            if (mode == "autre") throw new OrdreRefuse("Quelqu'un d'autre héberge le serveur. Réessaie quand il aura fini.");
            if (mode == "moi")
            {
                if (serveur == null) throw RefusOccupe();
                Consoles.Annuler(Ici.Dossier);
                consolesInstallees = false;
                consoleConnexion = null;
                consoleAlerte = null;
                Journal("[Appli] Ouverture aux consoles annulée : MCXboxBroadcast sera retiré à l'arrêt du serveur.");
                EnvoyerEtat();
                return new Dictionary<string, object> { { "arret", true } };
            }
            if (!PeutChanger() || majPluginsEnCours || retourEnCours) throw RefusOccupe();
            if (synchro.EnvoiEnAttente) throw new OrdreRefuse("Ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord.");
            string erreur = await RetirerConsoles();
            if (erreur != null) throw new OrdreRefuse("L'ouverture aux consoles n'a pas pu être annulée (" + erreur + "). Réessaie dans un moment.");
            return new Dictionary<string, object>();
        }

        // Quand personne n'héberge : l'extension quitte le monde du cloud. Rend l'erreur, ou null.
        async Task<string> RetirerConsoles()
        {
            majPluginsEnCours = true;
            try
            {
                long generation = await Reserver("plugins");
                if (generation < 0) return detail ?? "le serveur est occupé";
                prochainSignal = DateTime.Now;
                var sync = synchro;
                string j = jeton, pseudo = PseudoIci, erreur = null;
                Manifeste publie = null;
                ChangerEtat(Etat.Envoi, "Retrait de MCXboxBroadcast…");
                await verrouEnvoi.WaitAsync();
                try
                {
                    publie = await Task.Run(() =>
                    {
                        if (generation == 0) return null;
                        var base_ = sync.Telecharger(generation);
                        var traces = Consoles.Traces(base_.Fichiers.Keys);
                        return traces.Count == 0 ? base_ : sync.PublierRemplacements(base_, traces.ToDictionary(t => t, t => (string)null), j, pseudo);
                    });
                }
                catch (VerrouPerduException) { VerrouPerdu(); }
                catch (Exception ex) { erreur = ex.Message; }
                finally { verrouEnvoi.Release(); }
                if (VerrouLache()) return "quelqu'un a repris le serveur entre-temps";
                await Liberer(false);
                if (erreur == null)
                {
                    consolesInstallees = false;
                    if (publie != null) pluginsManifeste = publie;
                    pluginsVerification++;   // une vérification partie avant le croirait encore là
                }
                Journal(erreur == null ? "[Appli] Ouverture aux consoles annulée : MCXboxBroadcast retiré du serveur." : "[Appli] Ouverture aux consoles pas annulée : " + erreur);
                ChangerEtat(Etat.Arrete, DetailRepos);
                return erreur;
            }
            finally
            {
                majPluginsEnCours = false;
                EnvoyerEtat();
                FinMajPlugins();
            }
        }

        // ---------------------------------------------------------------- création

        async Task<Dictionary<string, object>> OrdreCreationInfos(Dictionary<string, object> a)
        {
            ExigerAdmin();
            mondesPourSite = true;
            mondesSite = null;
            if (!creationEnCours) creationSite = null;
            var r = await Reponse("infosCreation", InfosCreation, 40);
            Refuser(Json.Texte(r, "erreur"));
            TrouverPseudo(false);   // la page en fait l'opérateur d'un serveur Minecraft
            string[] domaines = null;
            if (Connexion.Installation != null)
                try { domaines = await Task.Run(() => Json.Dicos(Adresses.Liste(), "domaines").Where(d => Json.Vrai(d, "pret")).Select(d => Json.Texte(d, "nom")).ToArray()); }
                catch (Exception ex) { Refuser(ex.Message); }
            else if (Instance.Domaine != null) domaines = new[] { Instance.Domaine };
            if (domaines != null && domainePrefere != null) domaines = domaines.OrderBy(d => d == domainePrefere ? 0 : 1).ToArray();
            return new Dictionary<string, object>
            {
                { "versions", Json.Textes(r, "versions").ToArray() }, { "conseillee", Json.Texte(r, "versionConseillee") }, { "erreurVersions", Json.Texte(r, "erreurVersions") }, { "ids", Json.Textes(r, "ids").ToArray() },
                { "domaines", domaines ?? new string[0] }, { "pseudo", moi.Pseudo }, { "modesFun", true }, { "modpacks", true }, { "mondePlat", true }, { "pvp", ServeurPvp.DeLExe() != null }
            };
        }

        void MondesPourSite(Dictionary<string, object> message)
        {
            cheminsMondes.Clear();
            var liste = new List<object>();
            foreach (var m in Json.Dicos(message, "mondes").Take(60))
            {
                string chemin = Json.Texte(m, "chemin"), id;
                if (chemin == null) continue;
                id = Nuage.Sha(moi.Machine + "|" + chemin).Substring(0, 24);
                cheminsMondes[id] = chemin;
                var d = new Dictionary<string, object> { { "id", id } };
                object v;
                foreach (string k in new[] { "jeu", "nom", "version", "date", "taille", "joueurs", "coop" }) if (m.TryGetValue(k, out v)) d[k] = v;
                var deja = Json.Dico(m, "deja");
                if (deja != null) d["deja"] = Json.Texte(deja, "nom");
                string refus = Json.Texte(m, "refus");
                if (refus == null && Json.Vrai(m, "coop") && Json.Texte(m, "steam") == null) refus = "le compte Steam de son hôte est inconnu";
                if (refus != null) d["refus"] = refus;
                liste.Add(d);
            }
            mondesSite = liste.ToArray();
            EnvoyerEtat();
        }

        // « serveur » : { id, nom, jeu, version, bedrock, modes, modpack: { projet, version }, monde, domaine, reglages } ; { id, nom, genre: « pvp », domaine } pour un PvP. La réponse part dès que la création est
        // lancée ; la suite se lit dans « gestion.creation ».
        Task<Dictionary<string, object>> OrdreCreer(Dictionary<string, object> a)
        {
            ExigerAdmin();
            ExigerPseudo(Json.Texte(Json.Dico(a, "serveur"), "jeu") == "palworld");
            if (creationEnCours) throw new OrdreRefuse("Un serveur est déjà en cours de création sur ce PC.");
            if (!PeutChanger() || serveur != null) throw new OrdreRefuse("Ce PC est occupé. Arrête d'abord le serveur qu'il héberge.");
            var s = Json.Dico(a, "serveur") ?? new Dictionary<string, object>();
            string id = Json.Texte(s, "id") ?? "", nom = (Json.Texte(s, "nom") ?? "").Trim(), monde = Json.Texte(s, "monde"), source = null, domaine = Json.Texte(s, "domaine");
            bool pal = Json.Texte(s, "jeu") == "palworld";
            if (nom == "" || nom.Length > 40) throw new OrdreRefuse("Donne un nom au serveur.");
            if (id.Length < 2 || !Creation.IdValide.IsMatch(id)) throw new OrdreRefuse("Adresse : des lettres minuscules, des chiffres ou des tirets.");
            if (domaine != null && !Regex.IsMatch(domaine, @"^[a-z0-9.-]{3,80}$")) throw new OrdreRefuse("Domaine inconnu.");
            if (monde != null && !cheminsMondes.TryGetValue(monde, out source)) throw new OrdreRefuse("Ce monde n'est plus sur ce PC. Recommence.");
            // Pseudo trouvé ou tapé seulement au clic : la page n'a pas pu mettre son créateur opérateur.
            var reglages = Json.Dico(s, "reglages");
            if (reglages != null && reglages.ContainsKey("operateurs") && !Json.Textes(reglages, "operateurs").Any()) reglages["operateurs"] = new object[] { moi.Pseudo };
            creationSite = new Dictionary<string, object> { { "id", id }, { "nom", nom }, { "etape", "verif" } };
            creationDuSite = true;
            Creer(new Dictionary<string, object>
            {
                { "id", id }, { "nom", nom }, { "jeu", pal ? "palworld" : null }, { "genre", pal ? null : Json.Texte(s, "genre") }, { "version", Json.Texte(s, "version") }, { "avecAdresse", true },
                { "domaine", Connexion.Installation != null ? domaine : null }, { "source", source }, { "reglages", reglages }, { "bedrock", s.ContainsKey("bedrock") ? s["bedrock"] : true },
                { "modes", Json.Dicos(s, "modes").Take(5).ToArray() }, { "modpack", pal ? null : Json.Dico(s, "modpack") }
            });
            return Fait();
        }

        void SuivreCreationSite(Dictionary<string, object> m)
        {
            var d = new Dictionary<string, object> { { "id", creationSite["id"] }, { "nom", creationSite["nom"] } };
            object v;
            foreach (string k in new[] { "etape", "texte", "fait", "total", "annule", "fini", "remarques", "erreur" }) if (m.TryGetValue(k, out v)) d[k] = v;
            creationSite = d;
            if (d.ContainsKey("fini") || d.ContainsKey("annule") || d.ContainsKey("erreur"))
            {
                creationDuSite = false;
                PlusTard(120, () => { if (creationSite == d) { creationSite = null; EnvoyerEtat(); } });
            }
            EnvoyerEtat();
        }
    }
}
