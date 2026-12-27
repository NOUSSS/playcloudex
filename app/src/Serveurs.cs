// Plusieurs serveurs dans la même appli :
// - InfosServeur / MesServeurs : ceux que ce PC connaît, un par code entré (app\serveurs.json) ;
// - ServeurLocal : où vivent leurs fichiers sur ce PC ;
// - Migration : passage de l'ancien rangement (un seul serveur, clé partagée) à celui-ci.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cloudex
{
    class InfosServeur
    {
        public string Id, Nom, Code;
        public Dictionary<string, object> Adresses = new Dictionary<string, object>();
        // Il a une adresse : celui qui héberge y reçoit les joueurs chez lui (Direct.cs). Sinon, il n'est
        // joignable que depuis le PC qui héberge. Clé « relais » de serveurs.json, son nom d'origine.
        public bool Joignable;
        public string Jeu;    // « palworld » (Palworld.cs) ; sinon Minecraft
        // Palworld : identifiant du monde (le même sur tous les PC) et mot de passe que les joueurs tapent en
        // entrant.
        public string Monde, MotDePasse;
        // Joueurs Bedrock, choisi sur le site : faux retire Geyser et Floodgate au démarrage, vrai les met, null laisse comme c'est.
        public bool? Bedrock;
        // Retours en arrière : 0, désactivés ; sinon les jours de versions que le cloud garde (1 : les dernières heures). null : cloud d'avant.
        public int? Retours;
        public string Genre;   // « pvp » dès la création (Pvp.cs) ; un serveur PvP d'avant ne l'a que dans son état

        public bool Palworld { get { return Jeu == "palworld"; } }
        // Un jeu que Cloudex ne fait plus tourner : jamais dans la liste, sinon il serait lancé comme un Minecraft.
        public bool JeuConnu { get { return Jeu == null || Jeu == "minecraft" || Palworld; } }

        public static InfosServeur Depuis(Dictionary<string, object> d)
        {
            var pw = Json.Dico(d, "palworld");
            return new InfosServeur
            {
                Id = Json.Texte(d, "id"),
                Nom = Json.Texte(d, "nom"),
                Code = Json.Texte(d, "code"),
                Adresses = Json.Dico(d, "adresses") ?? new Dictionary<string, object>(),
                Joignable = Json.Vrai(d, "relais"),
                Jeu = Json.Texte(d, "jeu"),
                Bedrock = OuiNonOuRien(d, "bedrock"),
                Retours = NombreOuRien(d, "retours"),
                Genre = Json.Texte(d, "genre"),
                Monde = Json.Texte(pw, "monde"),
                MotDePasse = Json.Texte(pw, "motDePasse")
            };
        }

        static bool? OuiNonOuRien(Dictionary<string, object> d, string cle)
        {
            object v;
            return d.TryGetValue(cle, out v) && v is bool ? (bool?)v : null;
        }

        static int? NombreOuRien(Dictionary<string, object> d, string cle)
        {
            return d.ContainsKey(cle) && d[cle] != null ? (int?)Json.Nombre(d, cle) : null;
        }

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "id", Id }, { "nom", Nom }, { "code", Code }, { "adresses", Adresses }, { "relais", Joignable }, { "jeu", Jeu }, { "bedrock", Bedrock }, { "retours", Retours }, { "genre", Genre },
                { "palworld", Monde == null ? null : new Dictionary<string, object> { { "monde", Monde }, { "motDePasse", MotDePasse } } }
            };
        }

        // Réponse du Worker (/serveur ou /migration) : nom, jeu, adresses et ports à jour.
        public void MajDepuis(Dictionary<string, object> d)
        {
            Nom = Json.Texte(d, "nom") ?? Nom ?? Id;
            Jeu = Json.Texte(d, "jeu") ?? Jeu;
            Bedrock = OuiNonOuRien(d, "bedrock");
            Retours = NombreOuRien(d, "retours");
            Genre = Json.Texte(d, "genre");
            Adresses = Json.Dico(d, "adresses") ?? new Dictionary<string, object>();
            var pw = Json.Dico(d, "palworld");
            if (pw != null)
            {
                Monde = Json.Texte(pw, "monde") ?? Monde;
                MotDePasse = Json.Texte(pw, "motDePasse") ?? MotDePasse;
            }
            var ports = Json.Dico(d, "relais");
            Joignable = ports != null;
            var local = ServeurLocal.Pour(Id);
            try
            {
                if (ports != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(local.Ports));
                    string contenu = Json.Serialiseur.Serialize(ports);
                    if (!File.Exists(local.Ports) || File.ReadAllText(local.Ports) != contenu) File.WriteAllText(local.Ports, contenu);
                }
                else if (File.Exists(local.Ports)) File.Delete(local.Ports);
            }
            catch { }
        }
    }

    static class MesServeurs
    {
        public static readonly List<InfosServeur> Liste = new List<InfosServeur>();
        public static string Dernier;   // serveur affiché à la fermeture : rouvert au lancement suivant
        public static bool Apercu;      // --apercu : liste d'exemples, jamais écrite sur la vraie
        public static bool Perdue;      // fichier absent, abîmé ou tenu : le compte rend les serveurs (RangerCompte)

        public static void Charger()
        {
            Liste.Clear();
            var d = Json.LirePrecieux(Chemins.ListeServeurs);
            Perdue = d == null;
            Dernier = Json.Texte(d, "dernier");
            foreach (var s in Json.Dicos(d, "serveurs"))
            {
                if (Creation.IdRecu(s) == null || Json.Texte(s, "code") == null) continue;
                var infos = InfosServeur.Depuis(s);
                if (infos.JeuConnu) Liste.Add(infos);
            }
        }

        public static void Enregistrer()
        {
            if (Apercu || Perdue && Liste.Count == 0) return;   // une liste vide écrite passerait pour des serveurs quittés
            try
            {
                Json.Ecrire(Chemins.ListeServeurs, new Dictionary<string, object>
                {
                    { "dernier", Dernier }, { "serveurs", Liste.Select(s => s.VersJson()).ToArray() }
                });
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] La liste des serveurs n'a pas pu être enregistrée : " + ex.Message); }
        }

        public static InfosServeur Trouver(string id)
        {
            return Liste.FirstOrDefault(s => s.Id == id);
        }

        // Un code pour un serveur déjà connu (code changé par l'admin) remplace l'ancien.
        public static void Ajouter(InfosServeur s)
        {
            int i = Liste.FindIndex(x => x.Id == s.Id);
            if (i >= 0)
            {
                bool neuf = Liste[i].Code != s.Code;
                Liste[i] = s;
                if (neuf) PluginCloudex.RangerCode(s);   // la garde du serveur en marche
            }
            else Liste.Add(s);
            Enregistrer();
        }
    }

    // Les fichiers d'un serveur sur ce PC : serveurs\<id> (le serveur Paper, synchronisé avec le
    // cloud), app\serveurs\<id> (état propre à ce PC) et sauvegardes\<id>.
    class ServeurLocal
    {
        public string Id, Dossier, Sauvegardes, Index, Manifeste, EtatLocal, Envoi, Ports, ResteAllume;

        public static ServeurLocal Pour(string id)
        {
            if (!Creation.IdValide.IsMatch(id)) throw new ArgumentException("identifiant de serveur refusé : " + id);
            string etat = Path.Combine(Chemins.EtatsServeurs, id);
            var l = new ServeurLocal
            {
                Id = id,
                Dossier = Path.Combine(Chemins.Serveurs, id),
                Sauvegardes = Path.Combine(Chemins.Sauvegardes, id),
                Index = Path.Combine(etat, "index.json"),
                Manifeste = Path.Combine(etat, "manifeste.json"),
                EtatLocal = Path.Combine(etat, "etat.json"),
                Envoi = Path.Combine(etat, "envoi"),
                Ports = Path.Combine(etat, "relais.json"),   // ses deux ports (java, bedrock), donnés par le Worker
                ResteAllume = Path.Combine(etat, "reste-allume.txt")   // là : pas d'arrêt automatique du serveur vide sur ce PC
            };
            // Ancien rangement pas encore déplacé (voir Migration) : on travaille dessus tel quel.
            if (Migration.AncienRangement(id))
            {
                l.Dossier = Migration.AncienServeur;
                l.Sauvegardes = Chemins.Sauvegardes;
                l.Index = Path.Combine(Chemins.AppGroupe, "index-serveur.json");
                l.Manifeste = Path.Combine(Chemins.AppGroupe, "manifeste-serveur.json");
                l.EtatLocal = Path.Combine(Chemins.AppGroupe, "etat-local.json");
                l.Envoi = Path.Combine(Chemins.AppGroupe, "envoi");
            }
            return l;
        }

        public void CreerDossiers()
        {
            Directory.CreateDirectory(Dossier);
            Directory.CreateDirectory(Path.GetDirectoryName(Index));
        }
    }

    static class Migration
    {
        public static readonly string AncienServeur = Path.Combine(Chemins.RacineGroupe, "serveur");

        // Avant les codes d'accès, le seul serveur de ce PC (celui de « salon= » dans
        // app\connexion.txt) était dans « serveur », et son état dans app\*.json.
        public static bool AncienRangement(string id)
        {
            return id == Connexion.Salon && Directory.Exists(AncienServeur) && !Directory.Exists(Path.Combine(Chemins.Serveurs, id));
        }

        // Le dossier est seulement renommé, rien n'est recopié. Si Windows refuse (fichier ouvert), on
        // réessaie au prochain lancement.
        public static void Locale(Action<string> journal)
        {
            string id = Connexion.Salon;
            if (!AncienRangement(id)) return;
            string etat = Path.Combine(Chemins.EtatsServeurs, id);
            var deplaces = new List<string[]>
            {
                new[] { Path.Combine(Chemins.AppGroupe, "index-serveur.json"), Path.Combine(etat, "index.json") },
                new[] { Path.Combine(Chemins.AppGroupe, "manifeste-serveur.json"), Path.Combine(etat, "manifeste.json") },
                new[] { Path.Combine(Chemins.AppGroupe, "etat-local.json"), Path.Combine(etat, "etat.json") }
            };
            try
            {
                Directory.CreateDirectory(etat);
                Directory.CreateDirectory(Chemins.Serveurs);
                // L'état d'abord, en copie : si le dossier refuse de bouger, on efface juste les copies.
                foreach (var d in deplaces) if (File.Exists(d[0])) File.Copy(d[0], d[1], true);
                try { Directory.Move(AncienServeur, Path.Combine(Chemins.Serveurs, id)); }
                catch
                {
                    foreach (var d in deplaces) { try { File.Delete(d[1]); } catch { } }
                    throw;
                }
                foreach (var d in deplaces) { try { File.Delete(d[0]); } catch { } }
                string envoi = Path.Combine(Chemins.AppGroupe, "envoi");
                try { if (Directory.Exists(envoi)) Directory.Move(envoi, Path.Combine(etat, "envoi")); }
                catch { }
                // Les sauvegardes du monde suivent leur serveur.
                string sauvegardes = Path.Combine(Chemins.Sauvegardes, id);
                if (Directory.Exists(Chemins.Sauvegardes))
                {
                    Directory.CreateDirectory(sauvegardes);
                    foreach (var zip in Directory.GetFiles(Chemins.Sauvegardes, "*.zip"))
                    {
                        try { File.Move(zip, Path.Combine(sauvegardes, Path.GetFileName(zip))); }
                        catch { }
                    }
                    // Sauvegardes sans doublons (SauvegardesLocales) faites avant le rangement.
                    foreach (var sous in new[] { "points", "objets" })
                    {
                        string de = Path.Combine(Chemins.Sauvegardes, sous);
                        if (!Directory.Exists(de)) continue;
                        Directory.CreateDirectory(Path.Combine(sauvegardes, sous));
                        foreach (var f in Directory.GetFiles(de))
                        {
                            string vers = Path.Combine(sauvegardes, sous, Path.GetFileName(f));
                            try { if (File.Exists(vers)) File.Delete(f); else File.Move(f, vers); }
                            catch { }
                        }
                    }
                }
                journal("[Appli] Fichiers du serveur rangés dans « serveurs\\" + id + " ».");
            }
            catch (Exception ex)
            {
                journal("[Appli] Le dossier « serveur » n'a pas pu être rangé (" + ex.Message + ") : nouvel essai au prochain lancement.");
            }
        }
    }
}
