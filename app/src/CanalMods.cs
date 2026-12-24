// Ordres du site sur les mods, les plugins et le logiciel du serveur (voir Mods.cs) :
// - modsLire {versions?} ;
// - modsChanger { ajouter: [{ projet, version }], retirer: [projet] } ;
// - logicielChanger { logiciel, version } ;
// - modpackChanger { projet, version } : une autre version du modpack du serveur, ou un modpack à la place de ses mods.
// Personne n'héberge : tout change dans le monde du cloud. Le serveur tourne ici : les jars sont téléchargés
// d'avance et mis au prochain démarrage.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SurvieGifi
{
    partial class FenetrePrincipale
    {
        bool modsEnCours;
        ListeMods modsLances;          // la liste du serveur qui tourne ici (null : Paper d'avant)
        Dictionary<string, object> versionsLogiciels;
        DateTime versionsLues;

        partial void OrdresMods()
        {
            ordres["modsLire"] = args => OuRefus(ModsLire(args));
            ordres["modsChanger"] = args => { ExigerAdmin(); return OuRefus(ModsChanger(args)); };
            ordres["modpackChanger"] = args => { ExigerAdmin(); return OuRefus(ModpackChanger(args)); };
            ordres["packInstaller"] = args => OuRefus(PackInstaller(args));   // les mods chez le joueur de ce PC
            ordres["logicielChanger"] = args => { ExigerAdmin(); return OuRefus(LogicielChanger(args)); };
        }

        // « erreur » d'une réponse : montrée telle quelle sur le site, en phrase.
        static async Task<Dictionary<string, object>> OuRefus(Task<Dictionary<string, object>> t)
        {
            var r = await t;
            string e = Json.Texte(r, "erreur");
            if (e != null) throw new OrdreRefuse(char.ToUpper(e[0]) + e.Substring(1) + (e.EndsWith(".") ? "" : "."));
            return r;
        }

        static Dictionary<string, object> Reponse(string erreur)
        {
            return new Dictionary<string, object> { { "ok", erreur == null }, { "erreur", erreur } };
        }

        class EtatMods
        {
            public ListeMods Liste;
            public List<string> Presents;      // jars du dossier de ce logiciel, noms seuls
            public Func<string, List<string>> Jars;   // ceux de « plugins » ou de « mods »
            public bool ModeFun;               // datapack d'un mode fun, fait pour cette version du jeu seulement
            public Manifeste Base;             // monde du cloud dont ils viennent (null : dossier de ce PC)
            public Func<string, byte[]> Lire;
        }

        static EtatMods LireMods(Func<string, byte[]> lire, IEnumerable<string> fichiers, Manifeste base_)
        {
            var l = ListeMods.Lire(lire(ListeMods.Fichier));
            if (l.Minecraft == null) l.Minecraft = MondeMinecraft.VersionDuMonde(lire);
            return new EtatMods { Liste = l, Base = base_, Lire = lire, Jars = d => JarsDe(fichiers, d), Presents = JarsDe(fichiers, l.Dossier),
                ModeFun = fichiers.Any(f => f.StartsWith(Modrinth.DebutMode, StringComparison.OrdinalIgnoreCase)) };
        }

        static List<string> JarsDe(IEnumerable<string> fichiers, string dossier)
        {
            string debut = dossier + "/";
            return fichiers.Where(f => f.StartsWith(debut, StringComparison.OrdinalIgnoreCase) && f.IndexOf('/', debut.Length) < 0
                && f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).Select(f => f.Substring(debut.Length)).ToList();
        }

        static EtatMods ModsDuDossier(string dossier)
        {
            return LireMods(LecteurDossier(dossier), new[] { "plugins", "mods" }.Where(d => Directory.Exists(Path.Combine(dossier, d)))
                .SelectMany(d => Directory.GetFiles(Path.Combine(dossier, d), "*.jar").Select(f => d + "/" + Path.GetFileName(f))), null);
        }

        // connu : manifeste déjà lu de cette génération, ou null.
        static EtatMods ModsDuCloud(SynchroServeur sync, Manifeste connu, long generation, string id)
        {
            if (generation <= 0) throw new Exception("ce serveur n'a pas encore de monde. Héberge-le une fois d'abord");
            var local = sync.Local;
            var m = local != null && local.Generation == generation ? local : connu != null && connu.Generation == generation ? connu : sync.Telecharger(generation);
            // Même dossier de cache que les réglages, sans ménage ici : LireReglages le fait.
            var lire = FichesJoueurs.LecteurCloud(m, sync.Arbre, Path.Combine(Chemins.Cache, "reglages", id), new HashSet<string>());
            return LireMods(lire, m.Fichiers.Keys, m);
        }

        string RefusMods()
        {
            if (apercu) return "pas dans l'aperçu";
            if (actuel == null || EstPalworld) return "ce serveur n'a pas de mods";
            if (EstPvp) return "un serveur PvP ne se modifie pas : Cloudex le tient à jour";
            return null;
        }

        // ---------- lire ----------

        async Task<Dictionary<string, object>> ModsLire(Dictionary<string, object> args)
        {
            string refus = RefusMods();
            if (refus != null) return Reponse(refus);
            var s = actuel;
            bool ici = Mode() == "moi";
            string dossier = Ici.Dossier;
            var sync = synchro;
            var connu = pluginsManifeste;
            long generation = Json.Nombre(distant, "generation");
            bool versions = Json.Vrai(args, "versions");
            var r = Reponse(null);
            try
            {
                var e = await Task.Run(() => ici ? ModsDuDossier(dossier) : ModsDuCloud(sync, connu, generation, s.Id));
                var l = e.Liste;
                var poses = new HashSet<string>(l.Voulus().Keys.Concat(l.EnTrop()), StringComparer.OrdinalIgnoreCase);
                r["admin"] = EstAdmin;
                r["logiciel"] = l.Logiciel;
                r["minecraft"] = l.Minecraft;
                r["chargeur"] = l.Chargeur;
                r["modpack"] = l.Modpack == null ? null : new Dictionary<string, object>
                {
                    { "projet", l.Modpack.Projet }, { "version", l.Modpack.Version }, { "numero", l.Modpack.Numero }, { "titre", l.Modpack.Titre }, { "joueurs", l.Modpack.Joueurs },
                    { "mods", l.Mods.Where(m => m.DuPack).Select(m => new Dictionary<string, object> { { "projet", m.Projet }, { "titre", m.Titre } }).ToArray() }
                };
                r["mods"] = l.Mods.Where(m => !m.DuPack).Select(m => new Dictionary<string, object>
                {
                    { "projet", m.Projet }, { "version", m.Version }, { "numero", m.Numero }, { "titre", m.Titre },
                    { "joueurs", m.Joueurs }, { "serveur", m.Serveur }, { "demande", m.Demande }, { "besoins", m.Besoins.ToArray() }
                }).ToArray();
                // Mis à la main : le site ne connaît que leur nom de fichier.
                r["fichiers"] = e.Presents.Where(p => !poses.Contains(l.Dossier + "/" + p) && !Modrinth.Reserve(l, p)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
                r["geres"] = l.Modde ? new string[0] : Modrinth.Geres.Where(g => e.Presents.Contains(g.Value, StringComparer.OrdinalIgnoreCase)).Select(g => g.Key).ToArray();
                r["pack"] = l.Pack().Count;
                r["attente"] = ici && etat == Etat.EnLigne && l.EnAttente;
                if (versions) r["versions"] = await VersionsPour(l.Minecraft);
            }
            catch (Exception ex) { return Reponse(ex.Message); }
            return r;
        }

        // Versions du jeu possibles par logiciel, jamais sous celle du monde. Gardées une heure.
        async Task<Dictionary<string, object>> VersionsPour(string minecraft)
        {
            if (versionsLogiciels == null || DateTime.Now - versionsLues > TimeSpan.FromHours(1))
            {
                var lues = await Task.WhenAll(Logiciels.Noms.Keys.Select(n => Task.Run(() =>
                {
                    try { return new KeyValuePair<string, List<string>>(n, Logiciels.Versions(n)); }
                    catch (Exception ex)
                    {
                        Program.JournalFichier("[Appli] Versions de " + Logiciels.Noms[n] + " pas lues : " + ex.Message);
                        return new KeyValuePair<string, List<string>>(n, null);
                    }
                })));
                versionsLogiciels = lues.Where(v => v.Value != null).ToDictionary(v => v.Key, v => (object)v.Value);
                versionsLues = lues.All(v => v.Value != null) ? DateTime.Now : DateTime.MinValue;
            }
            return versionsLogiciels.ToDictionary(v => v.Key, v => (object)((List<string>)v.Value)
                .Where(x => minecraft == null || Paper.Comparer(x, minecraft) >= 0).ToArray());
        }

        // ---------- changer ----------

        async Task<Dictionary<string, object>> ModsChanger(Dictionary<string, object> args)
        {
            var ajouter = Json.Dicos(args, "ajouter").Select(a => new KeyValuePair<string, string>(Json.Texte(a, "projet"), Json.Texte(a, "version"))).ToList();
            var retirer = Json.Textes(args, "retirer");
            if (ajouter.Count + retirer.Count == 0) return Reponse("rien à changer");
            if (ajouter.Count + retirer.Count > 100) return Reponse("trop de changements d'un coup");
            return await ChangerMods(e => Modrinth.Changer(e.Liste, ajouter, retirer, e.Presents), "Installation des mods…", false);
        }

        async Task<Dictionary<string, object>> LogicielChanger(Dictionary<string, object> args)
        {
            string logiciel = Json.Texte(args, "logiciel"), version = Json.Texte(args, "version");
            if (!Logiciels.Noms.ContainsKey(logiciel ?? "") || !Paper.VersionFinale.IsMatch(version ?? "")) return Reponse("logiciel ou version inconnus");
            var perdus = new List<string>();
            var r = await ChangerMods(e =>
            {
                var l = e.Liste;
                if (l.Minecraft == null) throw new Exception("la version de Minecraft de ce serveur est inconnue. Héberge-le une fois d'abord");
                if (l.Modpack != null) throw new Exception("la version de Minecraft est celle du modpack " + l.Modpack.Titre);
                if (l.Logiciel == logiciel && l.Minecraft == version) throw new Exception("le serveur est déjà en " + Logiciels.Noms[logiciel] + " " + version);
                // Un datapack d'une autre version peut empêcher le serveur de démarrer ; sans lui, One Block perdrait son vide.
                if (e.ModeFun) throw new Exception("le mode fun de ce serveur ne marche qu'avec Paper " + l.Minecraft);
                if (Paper.Comparer(version, l.Minecraft) < 0) throw new Exception("un monde ne revient pas à une version plus ancienne de Minecraft");
                var n = Modrinth.Convertir(l, logiciel, version, Logiciels.Chargeur(logiciel, version), e.Jars(logiciel == "paper" ? "plugins" : "mods"), perdus);
                // Même logiciel, version plus récente : un mod en moins effacerait ses blocs du monde.
                if (l.Logiciel == logiciel && l.Modde && perdus.Count > 0)
                    throw new Exception(string.Join(", ", perdus) + (perdus.Count > 1 ? " n'existent pas" : " n'existe pas") + " encore pour Minecraft " + version);
                return n;
            }, "Passage à " + Logiciels.Noms[logiciel] + " " + version + "…", true);
            r["perdus"] = perdus.ToArray();
            return r;
        }

        async Task<Dictionary<string, object>> ModpackChanger(Dictionary<string, object> args)
        {
            string projet = Json.Texte(args, "projet"), version = Json.Texte(args, "version");
            var perdus = new List<string>();
            var r = await ChangerMods(e =>
            {
                var l = e.Liste;
                if (l.Minecraft == null) throw new Exception("la version de Minecraft de ce serveur est inconnue. Héberge-le une fois d'abord");
                if (l.Modpack != null && l.Modpack.Projet != projet) throw new Exception("ce serveur a déjà le modpack " + l.Modpack.Titre + ". Crée un autre serveur pour celui-là");
                if (l.Modpack != null && l.Modpack.Version == version) throw new Exception("le serveur a déjà cette version");
                if (e.ModeFun) throw new Exception("le mode fun de ce serveur ne marche qu'avec Paper " + l.Minecraft);
                // Les blocs des mods d'avant disparaîtraient avec eux.
                if (l.Modpack == null && l.Modde) throw new Exception("ce serveur a déjà des mods. Crée un autre serveur pour ce modpack");
                var pack = Modpacks.Lire(projet, version);
                using (var contenu = new ContenuPack(pack.Telecharger((fait, total) => Ui(() => Progression(pack.Titre + "…", fait, total)), CancellationToken.None)))
                {
                    if (Paper.Comparer(contenu.Minecraft, l.Minecraft) < 0) throw new Exception(pack.Titre + " est pour Minecraft " + contenu.Minecraft + ", et un monde ne revient pas à une version plus ancienne");
                    if (l.Modpack != null && contenu.Logiciel != l.Logiciel) throw new Exception("cette version du modpack est passée à " + Logiciels.Noms[contenu.Logiciel]);
                    return Modpacks.Changer(l, pack, contenu, e.Jars("mods"), perdus);
                }
            }, "Installation du modpack…", true);
            r["perdus"] = perdus.ToArray();
            return r;
        }

        // calcul : la nouvelle liste, ou une exception dont le message est montré à celui qui demande.
        async Task<Dictionary<string, object>> ChangerMods(Func<EtatMods, ListeMods> calcul, string titre, bool logiciel)
        {
            string refus = RefusMods();
            if (refus != null) return Reponse(refus);
            string mode = Mode();
            if (modsEnCours) return Reponse("un autre changement est en cours, réessaie dans un instant");
            if (mode == "autre") return Reponse((Json.Texte(Hebergeur(), "pseudo") ?? "quelqu'un") + " héberge le serveur. Réessaie quand il est éteint");
            if (mode == "moi" && logiciel) return Reponse("éteins d'abord le serveur");
            modsEnCours = true;
            try
            {
                if (mode == "moi") return await ModsEnMarche(calcul);
                if (synchro.EnvoiEnAttente) return Reponse("ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord");
                if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                    return Reponse("l'appli est occupée, réessaie dans un instant");
                if (!AvoirPseudo()) return Reponse("choisis d'abord ton pseudo");
                string erreur;
                reglagesEnCours = true;        // même place que les réglages : personne d'autre n'héberge pendant ce temps
                try { erreur = await ModsCloud(calcul, titre); }
                finally { reglagesEnCours = false; }
                EnvoyerEtat();
                FinMajPlugins();
                return Reponse(erreur);
            }
            catch (Exception ex) { return Reponse(ex.Message); }
            finally { modsEnCours = false; }
        }

        async Task<Dictionary<string, object>> ModsEnMarche(Func<EtatMods, ListeMods> calcul)
        {
            if (etat != Etat.EnLigne || jeton == null || passage) return Reponse("attends que le serveur soit en ligne");
            string dossier = Ici.Dossier;
            var lance = serveur;
            var l = await Task.Run(() =>
            {
                var n = calcul(ModsDuDossier(dossier));
                Modrinth.Precharger(n, (texte, fait, total) => { }, CancellationToken.None);
                return n;
            });
            if (serveur != lance || etat != Etat.EnLigne) return Reponse("le serveur s'est arrêté entre-temps");
            l.Enregistrer(dossier);
            Journal("[Appli] Mods changés, en service au prochain démarrage : " + NomsMods(l) + ".");
            var r = Reponse(null);
            r["attente"] = l.EnAttente;
            return r;
        }

        static string NomsMods(ListeMods l)
        {
            return Logiciels.Noms[l.Logiciel] + " " + l.Minecraft + (l.Modpack != null ? ", modpack " + l.Modpack.Titre + " " + l.Modpack.Numero : "") + (l.Mods.Count == 0 ? ", aucun mod" : !l.Mods.Any(m => m.Demande) ? "" : ", " + string.Join(", ", l.Mods.Where(m => m.Demande).Select(m => m.Titre + " " + m.Numero)));
        }

        async Task<string> ModsCloud(Func<EtatMods, ListeMods> calcul, string titre)
        {
            long generation = await Reserver();
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;     // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            var connu = pluginsManifeste;
            string j = jeton, pseudo = moi.Pseudo, id = actuel.Id, dossier = Ici.Envoi + "-mods", erreur = null;
            Manifeste publie = null;
            ListeMods l = null;
            ChangerEtat(Etat.Synchro, titre);
            try
            {
                Manifeste base_ = null;
                bool change = false;
                var nouveaux = await Task.Run(() =>
                {
                    var e = ModsDuCloud(sync, connu, generation, id);
                    base_ = e.Base;
                    l = calcul(e);
                    // Un cloud d'avant laisserait une vieille appli lancer Paper sur ce monde.
                    if (l.Modpack != null && !Json.Vrai(distant, "modpacks")) throw new Exception("le cloud n'est pas encore prêt pour les modpacks");
                    if (l.Modde && !distant.ContainsKey("mods")) throw new Exception("le cloud n'est pas encore prêt pour les mods");
                    if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
                    Directory.CreateDirectory(dossier);
                    var n = new Dictionary<string, string>();
                    change = l.Cle != e.Liste.Cle;
                    if (change)
                        foreach (var f in Logiciels.Telecharger(l, dossier, (fait, total) => Ui(() => Progression(Logiciels.Noms[l.Logiciel] + " " + l.Minecraft + "…", fait, total)), CancellationToken.None)) n[f.Key] = f.Value;
                    foreach (var f in l.EnTrop()) { n[Exact(base_, f)] = null; l.Poses.Remove(f); }
                    l.ARetirer.Clear();
                    Modrinth.Precharger(l, (texte, fait, total) => Ui(() => Progression(texte, fait, total)), CancellationToken.None);
                    foreach (var v in l.Voulus())
                    {
                        string h, ancien = Exact(base_, v.Key);
                        if (l.Poses.TryGetValue(v.Key, out h) && h == v.Value.Sha512 && base_.Fichiers.ContainsKey(ancien)) continue;
                        n[ancien] = Modrinth.Telecharger(v.Value, (fait, total) => { }, CancellationToken.None);
                        l.Poses[v.Key] = v.Value.Sha512;
                    }
                    if (l.Modpack != null && (e.Liste.Modpack == null || e.Liste.Modpack.Version != l.Modpack.Version))
                    {
                        string temp = Path.Combine(dossier, "reglages");
                        Directory.CreateDirectory(temp);
                        Dictionary<string, string> notes;
                        using (var contenu = new ContenuPack(l.Modpack.Telecharger((a, b) => { }, CancellationToken.None)))
                            foreach (var f in Modpacks.Changements(Modpacks.Notes(e.Lire(Modpacks.Fichier)),
                                Modpacks.Extraire(contenu, true, temp, (texte, fait, total) => Ui(() => Progression(texte, fait, total)), CancellationToken.None), out notes)) n[Exact(base_, f.Key)] = f.Value;
                        n[Modpacks.Fichier] = Path.Combine(dossier, Modpacks.Fichier);
                        File.WriteAllBytes(n[Modpacks.Fichier], Modpacks.EcrireNotes(l.Modpack, notes));
                    }
                    n[ListeMods.Fichier] = Path.Combine(dossier, ListeMods.Fichier);
                    File.WriteAllBytes(n[ListeMods.Fichier], l.Ecrire());
                    return n;
                });
                if (!perdu && jeton != null)
                {
                    ChangerEtat(Etat.Envoi, titre);
                    await verrouEnvoi.WaitAsync();
                    try { publie = await Task.Run(() => sync.PublierRemplacements(base_, nouveaux, j, pseudo)); }
                    finally { verrouEnvoi.Release(); }
                }
            }
            catch (VerrouPerduException) { VerrouPerdu(); }
            catch (Exception ex) { erreur = ex.Message; }
            finally
            {
                Progression(null, 0, 0);
                try { if (Directory.Exists(dossier)) Directory.Delete(dossier, true); }
                catch { }
            }
            if (VerrouLache()) return "quelqu'un a repris le serveur entre-temps";
            await Liberer(false);
            if (erreur == null && publie == null) erreur = "le serveur a été repris entre-temps";
            if (erreur != null)
            {
                Journal("[Appli] Mods pas changés : " + erreur);
                ChangerEtat(Etat.Arrete, DetailRepos);
                return erreur;
            }
            pluginsManifeste = publie;
            Journal("[Appli] Mods changés pour tout le monde (génération " + publie.Generation + ") : " + NomsMods(l) + ".");
            ChangerEtat(Etat.Arrete, DetailRepos);
            return null;
        }

        // Le nom exact d'un fichier du monde : Windows ne distingue pas les majuscules, le cloud si.
        static string Exact(Manifeste m, string fichier)
        {
            return m.Fichiers.Keys.FirstOrDefault(k => string.Equals(k, fichier, StringComparison.OrdinalIgnoreCase)) ?? fichier;
        }

        // ---------- lancer ----------

        // Met les jars voulus, monde à jour. Faux : le serveur ne peut pas partir. Si Modrinth ne répond pas,
        // Paper part avec ce qu'il a ; Fabric et NeoForge non : sans un de ses mods, le monde perdrait ses
        // blocs.
        async Task<bool> PreparerMods(CancellationToken annulation)
        {
            modsLances = null;
            string dossier = Ici.Dossier;
            if (!File.Exists(Path.Combine(dossier, ListeMods.Fichier))) return true;
            ListeMods l = null;
            string erreur = null;
            bool mondePret = false;
            try
            {
                l = ListeMods.Du(dossier);
                ChangerEtat(Etat.Synchro, l.Modde ? "Préparation de " + Logiciels.Noms[l.Logiciel] + " et des mods…" : "Préparation des plugins…");
                var faits = await Task.Run(() =>
                {
                    Action<string, long, long> suivre = (texte, fait, total) => Ui(() => Progression(texte, fait, total));
                    // Le monde d'abord : sans sa conversion, rien ne part, même Paper.
                    var monde = Logiciels.PreparerMonde(dossier, l);
                    l.Enregistrer(dossier);
                    mondePret = true;
                    var f = Modrinth.Poser(dossier, l, suivre, annulation);
                    l.Enregistrer(dossier);
                    if (monde.Count > 0) f.Add("monde converti pour " + Logiciels.Noms[l.Logiciel]);
                    if (l.Modde)
                    {
                        Java21.Preparer(l, suivre, annulation);
                        if (l.LogicielPose != l.Cle) throw new Exception("le serveur " + Logiciels.Noms[l.Logiciel] + " " + l.Minecraft + " n'est pas dans le monde");
                        if (Logiciels.AInstaller(dossier, l))
                        {
                            Ui(() => ChangerEtat(Etat.Synchro, "Installation de NeoForge sur ce PC, une seule fois…"));
                            Logiciels.Installer(dossier, l, annulation);
                        }
                    }
                    Modrinth.Menage();
                    return f;
                });
                if (faits.Count > 0) Journal("[Appli] Mods et plugins mis en place : " + string.Join(", ", faits) + ".");
            }
            catch (OperationCanceledException) { }             // « Annuler » : DemarrageAbandonne rend la place
            catch (Exception ex) { erreur = ex.Message; }
            finally { Progression(null, 0, 0); }
            if (erreur != null && mondePret && !l.Modde)
            {
                Journal("[Appli] Plugins pas tous mis en place, nouvel essai au prochain démarrage : " + erreur);
                erreur = null;
            }
            if (erreur != null && !annulation.IsCancellationRequested && jeton != null)
            {
                Journal("[Appli] Le serveur ne peut pas démarrer : " + erreur);
                await Liberer(false);
                ChangerEtat(Etat.Arrete, "Le serveur n'a pas démarré : " + erreur + ".");
                return false;
            }
            modsLances = l;
            return true;
        }
    }
}
