// Les mods d'un serveur Fabric ou NeoForge chez un joueur : une version de Minecraft à part, « cloudex-<serveur> », avec son
// propre dossier de jeu. Le Minecraft normal et ses mods ne sont pas touchés.
//
// La version est écrite sans « inheritsFrom », dossier du jeu en dur : TLauncher n'a pas de dossier par
// version. Le lanceur officiel ne la montre que si elle est aussi dans launcher_profiles*.json.
//
// La liste vient du cloud (/public/pack) ; un jar n'est posé que si Modrinth reconnaît son empreinte dans le projet annoncé.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Cloudex
{
    class PackJoueur
    {
        public string Id, Nom, Logiciel, Minecraft, Chargeur;
        public List<ModServeur> Mods = new List<ModServeur>();
        public Modpack Modpack;           // en plus : le modpack du serveur, lu ici dans son .mrpack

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
            p.Modpack = Modpack.Depuis(Json.Dico(d, "modpack"));
            if (p.Modpack != null && !Modrinth.EmpreinteSure(p.Modpack.Sha512)) throw new Exception("la liste des mods est illisible");
            foreach (var m in Json.Dicos(d, "pack"))
            {
                string fichier = (Json.Texte(m, "chemin") ?? "").StartsWith("mods/") ? Json.Texte(m, "chemin").Substring(5) : null;
                if (!Modrinth.NomSur(fichier) || !Modrinth.EmpreinteSure(Json.Texte(m, "sha512"))) throw new Exception("la liste des mods est illisible");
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
        // Renvoie les mods laissés, que Modrinth ne reconnaît pas.
        public List<string> Installer(string jeu, ICollection<string> sans, string cle, Action<string, long, long> suivre, CancellationToken annulation)
        {
            if (!Directory.Exists(jeu)) throw new Exception("Minecraft n'a jamais été lancé sur ce PC. Lance-le une fois, puis réessaie");
            string dossier = Dossier(jeu, Id), mods = Path.Combine(dossier, "mods");
            var avant = Etat(jeu, Id);
            var facultatifs = Mods.Where(m => m.Joueurs == "envie" && m.Projet != null).Select(m => m.Projet).ToList();
            if (sans == null) sans = Json.Textes(avant, "sans").Concat(facultatifs.Except(Json.Textes(avant, "vus"))).Distinct().ToList();
            string moteur = Logiciel + " " + Minecraft + " " + Chargeur;
            var voulus = Mods.Where(m => m.Joueurs != "envie" || m.Projet == null || !sans.Contains(m.Projet)).ToList();
            var laisses = NonReconnus(mods, voulus, Json.Texte(avant, "modpackSha512"));
            voulus.RemoveAll(laisses.Contains);

            string temp = Path.Combine(Chemins.Cache, "modpack-joueur-" + Id);
            try
            {
                // Tout est téléchargé avant de toucher à quoi que ce soit.
                var jars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> notes = Json.Dico(avant, "fichiers") == null ? new Dictionary<string, string>() : Json.Dico(avant, "fichiers").ToDictionary(f => f.Key, f => f.Value as string),
                    reglages = new Dictionary<string, string>();
                string options = null;
                if (Modpack != null) reglages = LireModpack(temp, voulus, jars, ref notes, out options, suivre, annulation);
                else if (notes.Count > 0) reglages = Modpacks.Changements(notes, new Dictionary<string, string>(), out notes);   // le serveur n'a plus de modpack
                long total = voulus.Sum(m => m.Taille), fait = 0;
                foreach (var m in voulus)
                {
                    long debut = fait;
                    jars[m.Fichier] = Modrinth.Telecharger(m, (f, t) => suivre("Mods du serveur", debut + f, total), annulation);
                    fait += m.Taille;
                }
                var version = Installe(jeu, Id) && Json.Texte(avant, "moteur") == moteur ? null : Fabriquer(jeu, dossier, suivre, annulation);

                try
                {
                    Poser(jeu, dossier, mods, avant, jars, version, reglages, options);
                    Json.Ecrire(Path.Combine(dossier, FichierEtat), new Dictionary<string, object>
                    {
                        { "nom", Nom }, { "cloud", Connexion.Url }, { "moteur", moteur }, { "cle", cle }, { "jars", jars.Keys.ToArray() }, { "sans", sans.ToArray() }, { "vus", facultatifs.ToArray() }, { "modpack", Modpack == null ? null : Modpack.Version },
                        { "modpackSha512", Modpack == null ? null : Modpack.Sha512 },
                        { "fichiers", notes.ToDictionary(n => n.Key, n => (object)n.Value) }
                    });
                    Inscrire(jeu, Id, Nom);
                }
                catch (IOException ex) { throw new Exception("ferme Minecraft, puis réessaie (" + ex.Message.TrimEnd('.') + ")"); }
                catch (UnauthorizedAccessException ex) { throw new Exception("ferme Minecraft, puis réessaie (" + ex.Message.TrimEnd('.') + ")"); }
            }
            finally { try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { } }
            return laisses.Select(m => m.Titre + " (" + m.Fichier + ")").ToList();
        }

        // Les mods dont l'empreinte n'est pas celle d'une version publiée de leur projet, d'un seul appel à Modrinth. Un jar
        // déjà posé n'est pas redemandé. Modpack inconnu ou Modrinth muet : erreur, avant d'avoir rien changé.
        List<ModServeur> NonReconnus(string mods, List<ModServeur> voulus, string modpackPose)
        {
            var neufs = voulus.Where(m => { string f = Path.Combine(mods, m.Fichier); return !File.Exists(f) || Modrinth.Sha512(f) != m.Sha512; }).ToList();
            bool modpackNeuf = Modpack != null && Modpack.Sha512 != modpackPose;
            if (neufs.Count == 0 && !modpackNeuf) return neufs;
            var connus = Modrinth.ParEmpreinte(neufs.Select(m => m.Sha512).Concat(modpackNeuf ? new[] { Modpack.Sha512 } : new string[0]).Distinct());
            Func<string, string, bool> reconnu = (projet, sha512) => projet != null && connus.ContainsKey(sha512) && Json.Texte(connus[sha512], "project_id") == projet;
            if (modpackNeuf && !reconnu(Modpack.Projet, Modpack.Sha512)) throw new Exception("Modrinth ne reconnaît pas le modpack " + Modpack.Titre + ", rien n'est changé");
            return neufs.Where(m => !reconnu(m.Projet, m.Sha512)).ToList();
        }

        // Où les modpacks rangent les options du jeu proposées à la première ouverture.
        static readonly string[] OptionsDuPack = { "options.txt", "config/yosbr/options.txt", "config/defaultoptions/options.txt", "configureddefaults/options.txt" };

        // Les mods du modpack vont dans « voulus » et « jars » ; renvoie les autres fichiers à poser ou à retirer (null).
        Dictionary<string, string> LireModpack(string temp, List<ModServeur> voulus, Dictionary<string, string> jars, ref Dictionary<string, string> notes, out string options,
            Action<string, long, long> suivre, CancellationToken annulation)
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            using (var contenu = new ContenuPack(Modpack.Telecharger((f, t) => suivre(Modpack.Titre, f, t), annulation)))
            {
                foreach (var f in contenu.Fichiers.Where(f => f.EstMod && f.Client))
                {
                    string nom = f.Chemin.Substring(5);
                    if (voulus.Any(m => string.Equals(m.Fichier, nom, StringComparison.OrdinalIgnoreCase))) continue;
                    voulus.Add(new ModServeur { Titre = nom, Fichier = nom, Url = f.Url, Sha512 = f.Sha512, Taille = f.Taille });
                }
                int n = 0;
                foreach (var e in contenu.Apportes(false).Where(e => e.Key.StartsWith("mods/") && Modrinth.NomSur(e.Key.Substring(5))))
                {
                    string nom = e.Key.Substring(5), vers = Path.Combine(temp, "m" + n++);
                    voulus.RemoveAll(m => string.Equals(m.Fichier, nom, StringComparison.OrdinalIgnoreCase));
                    File.WriteAllBytes(vers, PaquetPvp.Contenu(e.Value));
                    jars[nom] = vers;
                }
                var fichiers = Modpacks.Extraire(contenu, false, temp, suivre, annulation);
                options = OptionsDuPack.Where(fichiers.ContainsKey).Select(o => fichiers[o]).FirstOrDefault();
                // Ses options et sa liste de serveurs sont au joueur ; notre état n'est à personne d'autre.
                foreach (string f in new[] { "options.txt", "servers.dat", FichierEtat }) fichiers.Remove(f);
                // Un monde solo du pack serait écrasé, partie du joueur comprise, à la version suivante.
                foreach (string f in fichiers.Keys.Where(k => k.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)).ToList()) fichiers.Remove(f);
                return Modpacks.Changements(notes, fichiers, out notes);
            }
        }

        void Poser(string jeu, string dossier, string mods, Dictionary<string, object> avant, Dictionary<string, string> jars, Dictionary<string, object> version,
            Dictionary<string, string> reglages, string options)
        {
            Directory.CreateDirectory(mods);
            if (options != null && !File.Exists(Path.Combine(dossier, "options.txt"))) OptionsDuJoueur(Path.Combine(jeu, "options.txt"), options, Path.Combine(dossier, "options.txt"));
            if (avant.Count == 0) Reprendre(jeu, dossier);
            // Coupé en route, l'essai suivant sait quand même quels jars sont à nous, et refait tout.
            Json.Ecrire(Path.Combine(dossier, FichierEtat), new Dictionary<string, object>
            {
                { "nom", Nom }, { "cloud", Connexion.Url }, { "jars", Json.Textes(avant, "jars").Union(jars.Keys).ToArray() }, { "sans", Json.Textes(avant, "sans").ToArray() }, { "vus", Json.Textes(avant, "vus").ToArray() },
                { "fichiers", Json.Dico(avant, "fichiers") }
            });
            int longs = 0;
            foreach (var r in reglages)
            {
                string chemin = Path.Combine(dossier, r.Key.Replace('/', Path.DirectorySeparatorChar));
                if (r.Value != null) { if (!Modpacks.Copier(r.Value, chemin)) longs++; }
                else if (chemin.Length < 248 && File.Exists(chemin)) File.Delete(chemin);
            }
            if (longs > 0) Program.JournalFichier("[Appli] Modpack de " + Nom + " : " + longs + " fichiers laissés, leur chemin est trop long pour Windows.");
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
        }

        // Les options du modpack (packs de textures, réglages de ses mods), avec la langue, les touches de base, la souris et le son du joueur.
        static readonly Regex AuJoueur = new Regex(@"^(lang|mouseSensitivity|invertYMouse|mainHand|guiScale|fov|soundCategory_\w+|key_key\.(forward|left|back|right|jump|sneak|sprint|inventory|drop|chat|swapOffhand|hotbar\.\d)):");
        static void OptionsDuJoueur(string siennes, string pack, string vers)
        {
            var l = File.ReadAllLines(pack, Encoding.UTF8).ToList();
            if (File.Exists(siennes))
                foreach (string ligne in File.ReadAllLines(siennes, Encoding.UTF8).Where(x => AuJoueur.IsMatch(x)))
                {
                    string cle = ligne.Substring(0, ligne.IndexOf(':') + 1);
                    l.RemoveAll(x => x.StartsWith(cle));
                    l.Add(ligne);
                }
            File.WriteAllLines(vers, l, new UTF8Encoding(false));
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
            if (!File.Exists(Chemins.Java)) throw new Exception("Cloudex finit de s'installer. Réessaie dans un instant");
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

        // Les 2 Go du lanceur ne suffisent pas à un modpack. Un choix du joueur reste.
        public static void Inscrire(string jeu, string id, string nom)
        {
            var etat = Etat(jeu, id);
            int mods = Json.Texte(etat, "modpack") == null ? 0 : Json.Textes(etat, "jars").Count;
            foreach (var f in Profils(jeu))
            {
                var d = Json.Lire(f);
                if (d == null) throw new Exception("la liste du lanceur Minecraft est illisible. Ouvre-le une fois, puis réessaie");
                var p = Json.Dico(d, "profiles");
                if (p == null) d["profiles"] = p = new Dictionary<string, object>();
                var moi = Json.Dico(p, Version(id)) ?? new Dictionary<string, object> { { "created", Maintenant() }, { "lastUsed", Maintenant() }, { "icon", "Grass" } };
                moi["name"] = nom;
                moi["type"] = "custom";
                moi["lastVersionId"] = Version(id);
                moi["gameDir"] = Dossier(jeu, id);
                if (mods > 0 && Json.Texte(moi, "javaArgs") == null) moi["javaArgs"] = "-Xmx" + (mods > 100 ? 6 : 4) + "G";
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
                r[id] = new Dictionary<string, object> { { "cle", Json.Texte(e, "cle") }, { "modpack", Json.Texte(e, "modpack") }, { "sans", Json.Textes(e, "sans").ToArray() } };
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
            var m = actuel == null || EstPalworld || apercu ? null : Json.Dico(distant, "mods");
            return m != null && Json.Nombre(m, "pack") > 0 ? m : null;
        }

        async Task<Dictionary<string, object>> PackInstaller(Dictionary<string, object> args)
        {
            var s = actuel;
            // Ce PC vient peut-être de changer de serveur : son état arrive.
            for (int i = 0; i < 50 && distant == null; i++) await Task.Delay(200);
            if (PackDuCloud() == null) return Reponse("ce serveur n'a pas de mods à installer");
            if (majEnCours) return Reponse("Cloudex se met à jour sur ce PC. Réessaie dans une minute");
            // Une mise à jour toute seule vient de partir : le choix du joueur passe juste après.
            for (int i = 0; i < 1500 && packEnCours; i++) await Task.Delay(200);
            if (actuel != s || ConfianceAFaire()) return Reponse("ce PC est passé à un autre serveur. Réessaie");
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
                var laisses = await Task.Run(() =>
                {
                    var r = Nuage.Appeler("GET", "/public/pack?id=" + Uri.EscapeDataString(id));
                    if (!r.Ok) throw new Exception("la liste des mods n'a pas pu être lue (réponse " + r.Code + ")");
                    var p = PackJoueur.Lire(id, r.Donnees);
                    p.Nom = nom;
                    int dit = -1;
                    return p.Installer(jeu, sans, cle, (texte, fait, total) =>
                    {
                        int part = total > 0 ? (int)(100 * fait / total) : 0;
                        if (part == dit && total > 0) return;
                        dit = part;
                        string t = texte + (total > 0 ? " " + part + " %" : "");
                        Ui(() => { packTexte = t; EnvoyerEtat(); });
                    }, CancellationToken.None);
                });
                Journal("[Appli] Mods de " + nom + " installés dans Minecraft (version cloudex-" + id + ").");
                if (laisses.Count == 0) return null;
                string phrase = "Modrinth ne reconnaît pas " + string.Join(", ", laisses) + " : pas installé. Le reste est en place";
                Journal("[Appli] " + phrase + ".");
                return phrase;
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
                // Le même identifiant dans un autre cloud est un autre serveur : ses mods attendent « Installer ».
                // Posés par une appli d'avant, sans cloud noté : la confiance décide.
                string chez = Json.Texte(PackJoueur.Etat(PackJoueur.Jeu, actuel.Id), "cloud");
                if (chez == null ? ConfianceAFaire() : !Connexion.MemeCloud(chez)) return;
                string cle = actuel.Id + Json.Texte(m, "cle");
                // Une appli d'avant notait la même clé sans poser le modpack.
                if (Json.Texte(e, "cle") == Json.Texte(m, "cle") && (Json.Dico(m, "modpack") == null || Json.Texte(e, "modpack") != null))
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
