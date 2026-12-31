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
        // Clé « relais » de serveurs.json, son nom d'origine.
        public bool Joignable;
        public string Jeu;
        public string Monde, MotDePasse;
        // null : laisser comme c'est.
        public bool? Bedrock;
        // 0 : désactivés ; sinon les jours de versions gardés. null : cloud d'avant.
        public int? Retours;
        public string Genre;   // un serveur PvP d'avant ne l'a que dans son état

        public bool Palworld { get { return Jeu == "palworld"; } }
        // Un jeu inconnu serait lancé comme un Minecraft.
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
        public static string Dernier;
        public static bool Apercu;      // exemples : jamais écrits sur la vraie liste
        public static bool Perdue;      // absent, abîmé ou tenu : le compte rend les serveurs (RangerCompte)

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
            if (Apercu || Perdue && Liste.Count == 0) return;   // une liste vide passerait pour des serveurs quittés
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

        public static void Ajouter(InfosServeur s)
        {
            int i = Liste.FindIndex(x => x.Id == s.Id);
            if (i >= 0)
            {
                bool neuf = Liste[i].Code != s.Code;
                Liste[i] = s;
                if (neuf) PluginCloudex.RangerCode(s);
            }
            else Liste.Add(s);
            Enregistrer();
        }
    }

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
                Ports = Path.Combine(etat, "relais.json"),   // java, bedrock
                ResteAllume = Path.Combine(etat, "reste-allume.txt")   // présent : pas d'arrêt automatique
            };
            // Pas encore déplacé (Migration) : on travaille dessus tel quel.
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

        // Avant les codes d'accès, le seul serveur (« salon= » de connexion.txt) était dans « serveur », son état dans app\*.json.
        public static bool AncienRangement(string id)
        {
            return id == Connexion.Salon && Directory.Exists(AncienServeur) && !Directory.Exists(Path.Combine(Chemins.Serveurs, id));
        }

        // Windows peut refuser (fichier ouvert) : nouvel essai au prochain lancement.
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
                string sauvegardes = Path.Combine(Chemins.Sauvegardes, id);
                if (Directory.Exists(Chemins.Sauvegardes))
                {
                    Directory.CreateDirectory(sauvegardes);
                    foreach (var zip in Directory.GetFiles(Chemins.Sauvegardes, "*.zip"))
                    {
                        try { File.Move(zip, Path.Combine(sauvegardes, Path.GetFileName(zip))); }
                        catch { }
                    }
                    // Sauvegardes faites avant ce rangement.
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
