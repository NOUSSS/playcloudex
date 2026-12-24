// Les mods d'un serveur Fabric ou NeoForge chez un joueur, sans dossier à ouvrir : une version de Minecraft à part,
// « cloudex-<serveur> », avec son propre dossier de jeu. Le Minecraft normal et ses mods ne sont pas touchés.
//
// La version est un fichier complet dans .minecraft/versions, sans « inheritsFrom », où le dossier du jeu est écrit en dur :
// TLauncher n'a pas de dossier par version et mettrait les mods de tout le monde ensemble. Le lanceur officiel en a
// besoin aussi dans ses profils (launcher_profiles*.json), sinon il ne la montre pas.
//
// La liste vient du cloud (/public/pack) ; chaque jar est pris chez Modrinth, et vérifié.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SurvieGifi
{
    class PackJoueur
    {
        public string Id, Nom, Logiciel, Minecraft, Chargeur;
        public List<ModServeur> Mods = new List<ModServeur>();

        const string Versions = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        const string FichierEtat = "cloudex-pack.json";

        public static string Jeu
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft"); }
        }

        static string Version(string id) { return "cloudex-" + id; }
        static string Json_(string jeu, string id) { return Path.Combine(jeu, "versions", Version(id), Version(id) + ".json"); }
        public static string Dossier(string jeu, string id) { return Path.Combine(jeu, "cloudex", id); }

        public static bool Installe(string jeu, string id) { return File.Exists(Json_(jeu, id)) && File.Exists(Path.Combine(Dossier(jeu, id), FichierEtat)); }

        public static Dictionary<string, object> Etat(string jeu, string id)
        {
            string f = Path.Combine(Dossier(jeu, id), FichierEtat);
            return (File.Exists(f) ? Json.Lire(f) : null) ?? new Dictionary<string, object>();
        }

        public static PackJoueur Lire(string id, Dictionary<string, object> d)
        {
            var p = new PackJoueur
            {
                Id = id, Nom = Json.Texte(d, "nom") ?? id, Logiciel = Json.Texte(d, "logiciel"), Minecraft = Json.Texte(d, "minecraft"), Chargeur = Json.Texte(d, "chargeur")
            };
            if (p.Logiciel != "fabric" && p.Logiciel != "neoforge") throw new Exception("ce serveur demande une version plus récente de Cloudex");
            // Ces deux-là vont dans des adresses et des noms de fichiers.
            if (!Paper.VersionFinale.IsMatch(p.Minecraft ?? "") || !Regex.IsMatch(p.Chargeur ?? "", @"^[0-9A-Za-z.+-]{1,40}$")) throw new Exception("la liste des mods est illisible");
            foreach (var m in Json.Dicos(d, "pack"))
            {
                string fichier = (Json.Texte(m, "chemin") ?? "").StartsWith("mods/") ? Json.Texte(m, "chemin").Substring(5) : null;
                if (!Modrinth.NomSur(fichier)) throw new Exception("la liste des mods est illisible");
                p.Mods.Add(new ModServeur
                {
                    Projet = Json.Texte(m, "projet"), Titre = Json.Texte(m, "titre") ?? fichier, Fichier = fichier, Url = Json.Texte(m, "url"),
                    Sha512 = Json.Texte(m, "sha512"), Taille = Json.Nombre(m, "taille"), Joueurs = Json.Texte(m, "joueurs")
                });
            }
            return p;
        }

        // sans : projets que ce joueur ne veut pas, parmi ceux qui n'agissent que chez lui (« envie ») ; null : la liste a
        // changé sans lui, ses choix restent et un mod facultatif jamais vu attend qu'il le demande. cle : version de la liste.
        public void Installer(string jeu, ICollection<string> sans, string cle, Action<string, long, long> suivre, CancellationToken annulation)
        {
            if (!Directory.Exists(jeu)) throw new Exception("Minecraft n'a jamais été lancé sur ce PC : lance-le une fois, puis réessaie");
            string dossier = Dossier(jeu, Id), mods = Path.Combine(dossier, "mods");
            var avant = Etat(jeu, Id);
            var facultatifs = Mods.Where(m => m.Joueurs == "envie" && m.Projet != null).Select(m => m.Projet).ToList();
            if (sans == null) sans = Json.Textes(avant, "sans").Concat(facultatifs.Except(Json.Textes(avant, "vus"))).Distinct().ToList();
            string moteur = Logiciel + " " + Minecraft + " " + Chargeur;
            var voulus = Mods.Where(m => m.Joueurs != "envie" || m.Projet == null || !sans.Contains(m.Projet)).ToList();

            // Tout est téléchargé avant de toucher à quoi que ce soit.
            long total = voulus.Sum(m => m.Taille), fait = 0;
            var jars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in voulus)
            {
                long debut = fait;
                jars[m.Fichier] = Modrinth.Telecharger(m, (f, t) => suivre("Mods du serveur", debut + f, total), annulation);
                fait += m.Taille;
            }
            var version = Installe(jeu, Id) && Json.Texte(avant, "moteur") == moteur ? null : Fabriquer(jeu, dossier, suivre, annulation);

            try { Poser(jeu, dossier, mods, avant, jars, version); }
            catch (IOException ex) { throw new Exception("ferme Minecraft, puis réessaie (" + ex.Message.TrimEnd('.') + ")"); }
            catch (UnauthorizedAccessException ex) { throw new Exception("ferme Minecraft, puis réessaie (" + ex.Message.TrimEnd('.') + ")"); }
            Json.Ecrire(Path.Combine(dossier, FichierEtat), new Dictionary<string, object>
            {
                { "nom", Nom }, { "moteur", moteur }, { "cle", cle }, { "jars", jars.Keys.ToArray() }, { "sans", sans.ToArray() }, { "vus", facultatifs.ToArray() }
            });
        }

        void Poser(string jeu, string dossier, string mods, Dictionary<string, object> avant, Dictionary<string, string> jars, Dictionary<string, object> version)
        {
            Directory.CreateDirectory(mods);
            if (avant.Count == 0) Reprendre(jeu, dossier);
            // Coupé en route, l'essai suivant sait quand même quels jars sont à nous, et refait tout.
            Json.Ecrire(Path.Combine(dossier, FichierEtat), new Dictionary<string, object>
            {
                { "nom", Nom }, { "jars", Json.Textes(avant, "jars").Union(jars.Keys).ToArray() }, { "sans", Json.Textes(avant, "sans").ToArray() }, { "vus", Json.Textes(avant, "vus").ToArray() }
            });
            // Nos jars d'avant partent, ceux que le joueur a ajoutés restent.
            foreach (var f in Json.Textes(avant, "jars").Where(f => Modrinth.NomSur(f) && !jars.ContainsKey(f))) File.Delete(Path.Combine(mods, f));
            foreach (var j in jars)
            {
                string chemin = Path.Combine(mods, j.Key);
                var info = new FileInfo(chemin);
                if (info.Exists && info.Length == new FileInfo(j.Value).Length && Modrinth.Sha512(chemin) == Modrinth.Sha512(j.Value)) continue;
                File.Copy(j.Value, chemin + ".tmp", true);
                if (File.Exists(chemin)) File.Delete(chemin);
                File.Move(chemin + ".tmp", chemin);
            }
            if (version != null)
            {
                string f = Json_(jeu, Id);
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                // Le jar du jeu d'une autre version : le lanceur le reprend.
                File.Delete(Path.ChangeExtension(f, ".jar"));
                File.WriteAllText(f, Json.Serialiseur.Serialize(version), new UTF8Encoding(false));
            }
            Inscrire(jeu, Id, Nom);
        }

        // Première fois : ses touches, ses réglages et sa liste de serveurs, comme dans son Minecraft normal.
        static void Reprendre(string jeu, string dossier)
        {
            foreach (var f in new[] { "options.txt", "servers.dat" })
                if (File.Exists(Path.Combine(jeu, f)) && !File.Exists(Path.Combine(dossier, f))) File.Copy(Path.Combine(jeu, f), Path.Combine(dossier, f));
        }

        // La version complète : celle de Mojang, et par-dessus ce que le chargeur de mods ajoute.
        Dictionary<string, object> Fabriquer(string jeu, string dossier, Action<string, long, long> suivre, CancellationToken annulation)
        {
            suivre("Minecraft " + Minecraft + " avec " + Logiciels.Noms[Logiciel], 0, 0);
            var liste = Json.Dicos(Web.LireJson(Versions), "versions").FirstOrDefault(v => Json.Texte(v, "id") == Minecraft);
            if (liste == null) throw new Exception("Minecraft " + Minecraft + " est introuvable chez Mojang");
            var base_ = Web.LireJson(Json.Texte(liste, "url"));
            var plus = Logiciel == "fabric"
                ? Web.LireJson("https://meta.fabricmc.net/v2/versions/loader/" + Minecraft + "/" + Chargeur + "/profile/json")
                : InstallerNeo(jeu, annulation);
            return Fusionner(base_, plus, Version(Id), dossier);
        }

        public static Dictionary<string, object> Fusionner(Dictionary<string, object> base_, Dictionary<string, object> plus, string id, string dossier)
        {
            var v = new Dictionary<string, object>(base_);
            v["id"] = id;
            v["type"] = "release";
            v["mainClass"] = Json.Texte(plus, "mainClass");
            // La même bibliothèque des deux côtés : celle du chargeur, Fabric refuse d'en voir deux.
            var ajoutees = Json.Dicos(plus, "libraries");
            var noms = new HashSet<string>(ajoutees.Select(SansVersion));
            v["libraries"] = ajoutees.Concat(Json.Dicos(base_, "libraries").Where(l => !noms.Contains(SansVersion(l)))).ToArray();
            var a = Json.Dico(base_, "arguments") ?? new Dictionary<string, object>();
            var b = Json.Dico(plus, "arguments") ?? new Dictionary<string, object>();
            var jeu = Val.Liste(ValeurDe(a, "game")).Concat(Val.Liste(ValeurDe(b, "game")))
                .Select(x => x as string == "${game_directory}" ? dossier : x).ToArray();
            if (!jeu.Contains(dossier)) throw new Exception("cette version de Minecraft ne se range pas à part");
            var arguments = new Dictionary<string, object>(a);
            arguments["game"] = jeu;
            arguments["jvm"] = Val.Liste(ValeurDe(a, "jvm")).Concat(Val.Liste(ValeurDe(b, "jvm"))).ToArray();
            v["arguments"] = arguments;
            return v;
        }

        static object ValeurDe(Dictionary<string, object> d, string cle) { object v; return d.TryGetValue(cle, out v) ? v : null; }

        // « org.ow2.asm:asm:9.10 » et « org.ow2.asm:asm:9.6 » : la même. « …:natives-windows » reste à part.
        static string SansVersion(Dictionary<string, object> l)
        {
            var c = (Json.Texte(l, "name") ?? "").Split(':');
            return c.Length < 3 ? string.Join(":", c) : c[0] + ":" + c[1] + ":" + string.Join(":", c.Skip(3)) + (l.ContainsKey("rules") ? Json.Serialiseur.Serialize(l["rules"]) : "");
        }

        // L'installateur de NeoForge prépare ses bibliothèques. Il travaille dans un dossier à lui : dans .minecraft, il
        // ajouterait son propre profil au lanceur.
        Dictionary<string, object> InstallerNeo(string jeu, CancellationToken annulation)
        {
            if (!File.Exists(Chemins.Java)) throw new Exception("Cloudex finit de s'installer : réessaie dans un instant");
            string t = Path.Combine(Chemins.Cache, "neoforge-joueur");
            if (Directory.Exists(t)) Directory.Delete(t, true);
            Directory.CreateDirectory(t);
            try
            {
                File.WriteAllText(Path.Combine(t, "launcher_profiles.json"), "{\"profiles\":{}}");
                var l = new ListeMods { Logiciel = "neoforge", Minecraft = Minecraft, Chargeur = Chargeur };
                Logiciels.Telecharger(l, t, (a, b) => { }, annulation);
                Logiciels.LancerInstalleur(t, "--installClient .", annulation);
                string nom = Directory.GetDirectories(Path.Combine(t, "versions")).Select(Path.GetFileName).FirstOrDefault(n => n.StartsWith("neoforge-"));
                if (nom == null) throw new Exception("NeoForge ne s'est pas installé");
                string de = Path.Combine(t, "libraries");
                foreach (var f in Directory.GetFiles(de, "*", SearchOption.AllDirectories))
                {
                    string vers = Path.Combine(jeu, "libraries", f.Substring(de.Length + 1));
                    if (File.Exists(vers) && new FileInfo(vers).Length == new FileInfo(f).Length) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(vers));
                    File.Copy(f, vers, true);
                }
                return Json.Lire(Path.Combine(t, "versions", nom, nom + ".json"));
            }
            finally { try { Directory.Delete(t, true); } catch { } }
        }

        // Les listes de profils du lanceur officiel (site de Minecraft, Microsoft Store). Il réécrit la sienne en se
        // fermant : un profil disparu est remis au passage suivant (Inscrit).
        static IEnumerable<string> Profils(string jeu)
        {
            return new[] { "launcher_profiles.json", "launcher_profiles_microsoft_store.json" }.Select(f => Path.Combine(jeu, f)).Where(File.Exists);
        }

        public static bool Inscrit(string jeu, string id)
        {
            try { return Profils(jeu).All(f => { var p = Json.Dico(Json.Lire(f), "profiles"); return p != null && p.ContainsKey(Version(id)); }); }
            catch { return true; }   // illisible : le lanceur est en train d'écrire
        }

        public static void Inscrire(string jeu, string id, string nom)
        {
            foreach (var f in Profils(jeu))
            {
                var d = Json.Lire(f);
                if (d == null) throw new Exception("la liste du lanceur Minecraft est illisible : ouvre-le une fois, puis réessaie");
                var p = Json.Dico(d, "profiles");
                if (p == null) d["profiles"] = p = new Dictionary<string, object>();
                var moi = Json.Dico(p, Version(id)) ?? new Dictionary<string, object> { { "created", Maintenant() }, { "lastUsed", Maintenant() }, { "icon", "Grass" } };
                moi["name"] = nom;
                moi["type"] = "custom";
                moi["lastVersionId"] = Version(id);
                moi["gameDir"] = Dossier(jeu, id);
                p[Version(id)] = moi;
                string tmp = f + ".cloudex";
                File.WriteAllText(tmp, Json.Serialiseur.Serialize(d), new UTF8Encoding(false));
                Nuage.Remplacer(tmp, f);
            }
        }

        static string Maintenant() { return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fff") + "Z"; }

        // Le lanceur que ce joueur utilise, d'après les comptes écrits en dernier.
        public static string Lanceur(string jeu)
        {
            Func<string, DateTime> quand = f => File.Exists(Path.Combine(jeu, f)) ? File.GetLastWriteTimeUtc(Path.Combine(jeu, f)) : DateTime.MinValue;
            var officiel = new[] { "launcher_accounts.json", "launcher_accounts_microsoft_store.json" }.Max(quand);
            var t = quand("TlauncherProfiles.json");
            return t == DateTime.MinValue && officiel == DateTime.MinValue ? null : t > officiel ? "tlauncher" : "officiel";
        }
    }

    partial class FenetrePrincipale
    {
        bool packEnCours;
        string packTexte;                 // étape, montrée par le site
        string packErreurDe;              // mise à jour ratée de cette liste : réessayée plus tard, pas à chaque sondage
        DateTime packReessai;

        Dictionary<string, object> packs;   // ceux installés sur ce PC : serveur -> { cle, sans } ; relus à chaque sondage

        Dictionary<string, object> LirePacks()
        {
            string jeu = PackJoueur.Jeu, racine = Path.Combine(jeu, "cloudex");
            var r = new Dictionary<string, object>();
            if (apercu || !Directory.Exists(racine)) return r;
            foreach (string id in Directory.GetDirectories(racine).Select(Path.GetFileName).Where(i => PackJoueur.Installe(jeu, i)))
            {
                var e = PackJoueur.Etat(jeu, id);
                r[id] = new Dictionary<string, object> { { "cle", Json.Texte(e, "cle") }, { "sans", Json.Textes(e, "sans").ToArray() } };
            }
            return r;
        }

        // Ce que le site montre au joueur de ce PC.
        Dictionary<string, object> EtatPacks()
        {
            if (packs == null) try { packs = LirePacks(); } catch { packs = new Dictionary<string, object>(); }
            return new Dictionary<string, object> { { "packs", packs }, { "enCours", packEnCours }, { "etape", packTexte }, { "lanceur", apercu ? null : PackJoueur.Lanceur(PackJoueur.Jeu) } };
        }

        // Le pack du serveur affiché, d'après le cloud : null s'il n'en a pas.
        Dictionary<string, object> PackDuCloud()
        {
            var m = actuel == null || EstPalworld || EstSotf || apercu ? null : Json.Dico(distant, "mods");
            return m != null && Json.Nombre(m, "pack") > 0 ? m : null;
        }

        async Task<Dictionary<string, object>> PackInstaller(Dictionary<string, object> args)
        {
            // Ce PC vient peut-être de changer de serveur : son état arrive.
            for (int i = 0; i < 50 && distant == null; i++) await Task.Delay(200);
            if (PackDuCloud() == null) return Reponse("ce serveur n'a pas de mods à installer");
            if (majEnCours) return Reponse("Cloudex se met à jour sur ce PC : réessaie dans une minute");
            // Une mise à jour toute seule vient de partir : le choix du joueur passe juste après.
            for (int i = 0; i < 1500 && packEnCours; i++) await Task.Delay(200);
            if (packEnCours || PackDuCloud() == null) return Reponse("l'installation est déjà en cours");
            return Reponse(await PoserPack(Json.Textes(args, "sans").Take(300).ToList()));
        }

        async Task<string> PoserPack(List<string> sans)
        {
            string id = actuel.Id, nom = actuel.Nom, cle = Json.Texte(PackDuCloud(), "cle"), jeu = PackJoueur.Jeu;
            packEnCours = true;
            packTexte = null;
            EnvoyerEtat();
            try
            {
                await Task.Run(() =>
                {
                    var r = Nuage.Appeler("GET", "/public/pack?id=" + Uri.EscapeDataString(id));
                    if (!r.Ok) throw new Exception("la liste des mods n'a pas pu être lue (réponse " + r.Code + ")");
                    var p = PackJoueur.Lire(id, r.Donnees);
                    p.Nom = nom;
                    int dit = -1;
                    p.Installer(jeu, sans, cle, (texte, fait, total) =>
                    {
                        int part = total > 0 ? (int)(100 * fait / total) : 0;
                        if (part == dit && total > 0) return;
                        dit = part;
                        string t = texte + (total > 0 ? " " + part + " %" : "");
                        Ui(() => { packTexte = t; EnvoyerEtat(); });
                    }, CancellationToken.None);
                });
                Journal("[Appli] Mods de " + nom + " installés dans Minecraft (version cloudex-" + id + ").");
                return null;
            }
            catch (Exception ex)
            {
                Journal("[Appli] Mods de " + nom + " pas installés : " + ex.Message);
                return ex.Message;
            }
            finally { packEnCours = false; packTexte = null; packs = null; EnvoyerEtat(); }
        }

        // Le serveur a changé de mods : ceux de ce PC suivent, s'il les avait. À chaque sondage du cloud.
        async void SuivrePack()
        {
            if (packEnCours || actuel == null) return;
            try
            {
                packs = LirePacks();
                var m = PackDuCloud();
                var e = Json.Dico(packs, actuel.Id);
                if (m == null || e == null) return;
                string cle = actuel.Id + Json.Texte(m, "cle");
                if (Json.Texte(e, "cle") == Json.Texte(m, "cle"))
                {
                    if (!PackJoueur.Inscrit(PackJoueur.Jeu, actuel.Id)) PackJoueur.Inscrire(PackJoueur.Jeu, actuel.Id, actuel.Nom);
                    return;
                }
                if (majEnCours) return;
                if (packErreurDe == cle && DateTime.Now < packReessai) return;
                packErreurDe = cle;
                packReessai = DateTime.Now.AddMinutes(5);
                await PoserPack(null);
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Mods du joueur pas vérifiés : " + ex.Message); }
        }
    }
}
