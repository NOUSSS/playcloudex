// Plusieurs serveurs dans la même appli :
// - InfosServeur / MesServeurs : les serveurs que ce PC connaît, un par code d'accès entré
//   (app\serveurs.json), avec leur nom et leurs adresses ;
// - ServeurLocal : où vivent sur ce PC les fichiers d'un serveur (dossier Paper, index,
//   manifeste, sauvegardes, clé playit) ;
// - Migration : passage d'une installation d'avant les codes d'accès (un seul serveur
//   dans « serveur », clé partagée dans app\connexion.txt) au rangement par serveur.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SurvieGifi
{
    class InfosServeur
    {
        public string Id, Nom, Code;
        public Dictionary<string, object> Adresses = new Dictionary<string, object>();
        public bool Tunnel;   // le serveur a un tunnel playit ou le relais (sinon : joignable seulement depuis le PC qui héberge)
        public bool SurRelais;   // son adresse est un emplacement du relais (VPS) : rien à retirer
        public bool SansVps;     // plus de relais derrière l'emplacement : celui qui héberge reçoit les joueurs chez lui (Direct.cs)
        public string Jeu;    // « sotf » : une partie de Sons of the Forest (voir Sotf.cs), « palworld » (Palworld.cs) ; sinon Minecraft
        // Palworld : identifiant du monde (nom de son dossier pour le serveur dédié, le même sur tous
        // les PC) et mot de passe du jeu, que les joueurs tapent en entrant.
        public string Monde, MotDePasse;

        public bool Sotf { get { return Jeu == "sotf"; } }
        public bool Palworld { get { return Jeu == "palworld"; } }

        public static InfosServeur Depuis(Dictionary<string, object> d)
        {
            var pw = Json.Dico(d, "palworld");
            return new InfosServeur
            {
                Id = Json.Texte(d, "id"),
                Nom = Json.Texte(d, "nom"),
                Code = Json.Texte(d, "code"),
                Adresses = Json.Dico(d, "adresses") ?? new Dictionary<string, object>(),
                Tunnel = Json.Vrai(d, "tunnel"),
                SurRelais = Json.Vrai(d, "relais"),
                SansVps = Json.Vrai(d, "sansVps"),
                Jeu = Json.Texte(d, "jeu"),
                Monde = Json.Texte(pw, "monde"),
                MotDePasse = Json.Texte(pw, "motDePasse")
            };
        }

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object>
            {
                { "id", Id }, { "nom", Nom }, { "code", Code }, { "adresses", Adresses }, { "tunnel", Tunnel }, { "relais", SurRelais }, { "sansVps", SansVps }, { "jeu", Jeu },
                { "palworld", Monde == null ? null : new Dictionary<string, object> { { "monde", Monde }, { "motDePasse", MotDePasse } } }
            };
        }

        // Réponse du Worker (/serveur ou /migration) : nom, jeu, adresses et clé playit à jour.
        // La clé playit n'est pas gardée dans la liste : elle va dans le fichier lu par playitd.
        public void MajDepuis(Dictionary<string, object> d)
        {
            Nom = Json.Texte(d, "nom") ?? Nom ?? Id;
            Jeu = Json.Texte(d, "jeu") ?? Jeu;
            Adresses = Json.Dico(d, "adresses") ?? new Dictionary<string, object>();
            var pw = Json.Dico(d, "palworld");
            if (pw != null)
            {
                Monde = Json.Texte(pw, "monde") ?? Monde;
                MotDePasse = Json.Texte(pw, "motDePasse") ?? MotDePasse;
            }
            string playit = Json.Texte(d, "playit");
            var relais = Json.Dico(d, "relais");
            Tunnel = !string.IsNullOrEmpty(playit) || relais != null;
            SurRelais = relais != null;
            SansVps = relais != null && string.IsNullOrEmpty(Json.Texte(relais, "hote"));
            var local = ServeurLocal.Pour(Id);
            try
            {
                // Le relais (VPS) passe avant playit : son emplacement va dans relais.json.
                if (relais != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(local.Relais));
                    string contenu = Json.Serialiseur.Serialize(relais);
                    if (!File.Exists(local.Relais) || File.ReadAllText(local.Relais) != contenu) File.WriteAllText(local.Relais, contenu);
                }
                else if (File.Exists(local.Relais)) File.Delete(local.Relais);
            }
            catch { }
            try
            {
                if (!string.IsNullOrEmpty(playit))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(local.Playit));
                    string contenu = "secret_key = \"" + playit + "\"\n";
                    if (!File.Exists(local.Playit) || File.ReadAllText(local.Playit) != contenu) File.WriteAllText(local.Playit, contenu);
                }
                else if (File.Exists(local.Playit)) File.Delete(local.Playit);
            }
            catch { }
        }
    }

    static class MesServeurs
    {
        public static readonly List<InfosServeur> Liste = new List<InfosServeur>();
        public static string Dernier;   // serveur affiché à la fermeture : rouvert au lancement suivant
        public static bool Apercu;      // --apercu : liste d'exemples, jamais écrite sur la vraie

        public static void Charger()
        {
            Liste.Clear();
            try
            {
                var d = Json.Lire(Chemins.ListeServeurs);
                Dernier = Json.Texte(d, "dernier");
                object valeur;
                if (d.TryGetValue("serveurs", out valeur) && valeur is System.Collections.IEnumerable)
                    foreach (var e in (System.Collections.IEnumerable)valeur)
                    {
                        var s = e as Dictionary<string, object>;
                        if (s != null && Json.Texte(s, "id") != null && Json.Texte(s, "code") != null) Liste.Add(InfosServeur.Depuis(s));
                    }
            }
            catch { }
        }

        public static void Enregistrer()
        {
            if (Apercu) return;
            try
            {
                Json.Ecrire(Chemins.ListeServeurs, new Dictionary<string, object>
                {
                    { "dernier", Dernier }, { "serveurs", Liste.Select(s => s.VersJson()).ToArray() }
                });
            }
            catch { }
        }

        public static InfosServeur Trouver(string id)
        {
            return Liste.FirstOrDefault(s => s.Id == id);
        }

        // Un code pour un serveur déjà connu (code changé par l'admin) remplace l'ancien.
        public static void Ajouter(InfosServeur s)
        {
            int i = Liste.FindIndex(x => x.Id == s.Id);
            if (i >= 0) Liste[i] = s;
            else Liste.Add(s);
            Enregistrer();
        }
    }

    // Les fichiers d'un serveur sur ce PC : serveurs\<id> (le serveur Paper, synchronisé avec le
    // cloud), app\serveurs\<id> (état propre à ce PC) et sauvegardes\<id>.
    class ServeurLocal
    {
        public string Id, Dossier, Sauvegardes, Index, Manifeste, EtatLocal, Envoi, Playit, Relais, SotfInstallee, PersonnageEnvoye;

        public static ServeurLocal Pour(string id)
        {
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
                Playit = Path.Combine(etat, "playit.toml"),
                Relais = Path.Combine(etat, "relais.json"),   // emplacement du relais (VPS), voir Relais.cs
                SotfInstallee = Path.Combine(etat, "sotf-installee.json"),   // Sons of the Forest, voir PartieSotf
                PersonnageEnvoye = Path.Combine(etat, "personnage-envoye.json")   // Sons of the Forest, voir EnvoiPersonnages
            };
            // Ancien rangement pas encore déplacé (voir Migration) : on travaille dessus tel quel.
            if (Migration.AncienRangement(id))
            {
                l.Dossier = Migration.AncienServeur;
                l.Sauvegardes = Chemins.Sauvegardes;
                l.Index = Path.Combine(Chemins.App, "index-serveur.json");
                l.Manifeste = Path.Combine(Chemins.App, "manifeste-serveur.json");
                l.EtatLocal = Path.Combine(Chemins.App, "etat-local.json");
                l.Envoi = Path.Combine(Chemins.App, "envoi");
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
        public static readonly string AncienServeur = Path.Combine(Chemins.Racine, "serveur");

        // Avant les codes d'accès, le seul serveur de ce PC (celui de « salon= » dans
        // app\connexion.txt) était dans « serveur », et son état dans app\*.json.
        public static bool AncienRangement(string id)
        {
            return id == Connexion.Salon && Directory.Exists(AncienServeur) && !Directory.Exists(Path.Combine(Chemins.Serveurs, id));
        }

        // Range l'ancien serveur à sa nouvelle place. Le dossier est seulement renommé (même
        // disque) : instantané, rien n'est recopié. Si Windows refuse (fichier ouvert), on
        // garde l'ancien rangement et on réessaie au prochain lancement.
        public static void Locale(Action<string> journal)
        {
            string id = Connexion.Salon;
            if (!AncienRangement(id)) return;
            string etat = Path.Combine(Chemins.EtatsServeurs, id);
            var deplaces = new List<string[]>
            {
                new[] { Path.Combine(Chemins.App, "index-serveur.json"), Path.Combine(etat, "index.json") },
                new[] { Path.Combine(Chemins.App, "manifeste-serveur.json"), Path.Combine(etat, "manifeste.json") },
                new[] { Path.Combine(Chemins.App, "etat-local.json"), Path.Combine(etat, "etat.json") }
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
                string envoi = Path.Combine(Chemins.App, "envoi");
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
