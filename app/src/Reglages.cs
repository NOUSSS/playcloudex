// Réglages du serveur (description, logo, comptes, réglages de la partie), changés à tout moment :
// - personne n'héberge : dans le monde du cloud ;
// - ce PC héberge : tout de suite, par le plugin Cloudex (Reglages.java) ;
// - un autre PC héberge : la demande passe par le Worker (/reglages) et l'appli de l'hôte l'applique.
//
// Où ils vivent (Paper) :
// - server.properties : description, comptes, joueurs max, distances. Lu au démarrage. Quand la description ou les
//   joueurs max changent en marche, Paper réécrit TOUT le fichier et perd ce qu'on y avait changé d'autre ;
// - level.dat : difficulté et mode par défaut. Ceux de server.properties ne servent qu'à la création ;
// - règles du jeu : game_rules.dat de chaque dimension depuis la 26.1, level.dat avant.
//
// D'où cloudex-reglages.json, qui voyage avec le monde : ce qui reste à mettre au prochain démarrage.
// server.properties est corrigé avant de lancer Paper, le reste passe par le plugin (à défaut la console) dès
// que le serveur est prêt.
//
// Palworld (ReglagesPalworld) : tout est dans PalWorldSettings.ini, lu au démarrage seulement.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    // Un changement demandé par la page (ou par un autre PC), vérifié : rien de ce qui en vient n'entre tel
    // quel dans server.properties ni dans une commande.
    class Changements
    {
        public readonly Dictionary<string, object> Valeurs = new Dictionary<string, object>();   // sans le logo
        public bool ChangeLogo;      // Logo null : retiré
        public byte[] Logo;

        Dictionary<string, string> noms = ReglagesJeu.Noms;

        const int OctetsLogo = 48 * 1024;   // un PNG de 64 × 64 fait 17 Ko au plus sans rien d'autre dedans

        // null : rien d'utilisable, « erreur » dit pourquoi.
        public static Changements Lire(Dictionary<string, object> d, string nomServeur, out string erreur)
        {
            erreur = null;
            var c = new Changements();
            foreach (var cle in ReglagesJeu.Oui)
            {
                object v;
                if (d.TryGetValue(cle, out v) && v is bool) c.Valeurs[cle] = v;
            }
            foreach (var choix in ReglagesJeu.Choix)
            {
                string v = Json.Texte(d, choix.Key);
                if (v == null) continue;
                if (!choix.Value.Contains(v)) { erreur = "réglage inconnu"; return null; }
                c.Valeurs[choix.Key] = v;
            }
            foreach (var borne in ReglagesJeu.Nombres)
            {
                if (!d.ContainsKey(borne.Key)) continue;
                long n = Val.Entier(d, borne.Key, long.MinValue);
                if (n < borne.Value[0] || n > borne.Value[1]) { erreur = "réglage hors des limites"; return null; }
                c.Valeurs[borne.Key] = (int)n;
            }
            if (d.ContainsKey("description"))
            {
                string texte = Regex.Replace(Json.Texte(d, "description") ?? "", @"\s+", " ").Trim();
                if (texte.Length > 100) texte = texte.Substring(0, 100);
                c.Valeurs["description"] = texte.Length == 0 ? nomServeur : texte;   // comme à la création
            }
            if (d.ContainsKey("logo"))
            {
                c.ChangeLogo = true;
                string logo = Json.Texte(d, "logo") ?? "";
                if (logo != "")
                    try
                    {
                        c.Logo = Convert.FromBase64String(logo);
                        using (var image = Image.FromStream(new MemoryStream(c.Logo)))
                            if (c.Logo.Length > OctetsLogo || !image.RawFormat.Equals(System.Drawing.Imaging.ImageFormat.Png) || image.Width != 64 || image.Height != 64)
                                erreur = "le logo doit être une image PNG de 64 × 64";
                    }
                    catch { erreur = "image illisible"; }
            }
            if (erreur == null && c.Valeurs.Count == 0 && !c.ChangeLogo) erreur = "rien à changer";
            return erreur == null ? c : null;
        }

        // Même chose pour Palworld (ReglagesPalworld).
        public static Changements LirePalworld(Dictionary<string, object> d, out string erreur)
        {
            var c = new Changements { noms = ReglagesPalworld.Noms };
            erreur = ReglagesPalworld.Verifier(d, c.Valeurs) ? c.Valeurs.Count == 0 ? "rien à changer" : null : "réglage hors des limites";
            return erreur == null ? c : null;
        }

        // Pour le journal : « Difficulté et logo changés ».
        public string Texte()
        {
            var l = Valeurs.Keys.Select(k => noms[k]).ToList();
            if (ChangeLogo) l.Add("logo");
            if (l.Count > 6) return l.Count + " réglages";
            string t = l.Count == 1 ? l[0] : string.Join(", ", l.Take(l.Count - 1)) + " et " + l.Last();
            return char.ToUpper(t[0]) + t.Substring(1);
        }
    }

    static class ReglagesJeu
    {
        public const string FichierLogo = "server-icon.png", FichierAttente = "cloudex-reglages.json";
        // Écrit par le plugin : { numero, refuses, valeurs }, les vrais réglages du serveur qui tourne.
        public const string FichierVif = "plugins/Cloudex/reglages.json";

        public static readonly string[] Oui = { "verifComptes", "pvp", "garderInventaire", "monstres", "phantoms", "nether", "blocsCommande" };
        public static readonly Dictionary<string, string[]> Choix = new Dictionary<string, string[]>
        {
            { "difficulte", new[] { "peaceful", "easy", "normal", "hard" } }, { "mode", new[] { "survival", "creative", "adventure", "spectator" } }
        };
        public static readonly Dictionary<string, int[]> Nombres = new Dictionary<string, int[]>
        {
            { "joueursMax", new[] { 1, 200 } }, { "distanceVue", new[] { 3, 32 } }, { "distanceSimulation", new[] { 3, 32 } }, { "sommeil", new[] { 0, 100 } }
        };
        public static readonly Dictionary<string, string> Noms = new Dictionary<string, string>
        {
            { "description", "description" }, { "verifComptes", "vérification des comptes" }, { "difficulte", "difficulté" }, { "mode", "mode de jeu" },
            { "joueursMax", "joueurs maximum" }, { "distanceVue", "distance de vue" }, { "distanceSimulation", "distance de simulation" },
            { "sommeil", "sommeil" }, { "pvp", "PvP" }, { "garderInventaire", "inventaire gardé" }, { "monstres", "monstres" },
            { "phantoms", "phantoms" }, { "nether", "portails du Nether" }, { "blocsCommande", "blocs de commande" }
        };

        // Règles du jeu : nom depuis la 1.21.11, nom d'avant.
        static readonly Dictionary<string, string[]> Regles = new Dictionary<string, string[]>
        {
            { "sommeil", new[] { "players_sleeping_percentage", "playersSleepingPercentage" } }, { "garderInventaire", new[] { "keep_inventory", "keepInventory" } },
            { "phantoms", new[] { "spawn_phantoms", "doInsomnia" } }, { "pvp", new[] { "pvp", "pvp" } }, { "monstres", new[] { "spawn_monsters", "spawnMonsters" } },
            { "nether", new[] { "allow_entering_nether_using_portals", "allowEnteringNetherUsingPortals" } }, { "blocsCommande", new[] { "command_blocks_work", "commandBlocksEnabled" } }
        };
        // Lignes de server.properties. Les quatre dernières sont devenues des règles du jeu en 1.21.9.
        static readonly Dictionary<string, string> Lignes = new Dictionary<string, string>
        {
            { "description", "motd" }, { "verifComptes", "online-mode" }, { "joueursMax", "max-players" }, { "distanceVue", "view-distance" },
            { "distanceSimulation", "simulation-distance" }, { "difficulte", "difficulty" }, { "mode", "gamemode" },
            { "pvp", "pvp" }, { "monstres", "spawn-monsters" }, { "nether", "allow-nether" }, { "blocsCommande", "enable-command-block" }
        };
        static readonly string[] DevenuesRegles = { "pvp", "monstres", "nether", "blocsCommande" };

        // Sans version lisible (monde pas encore créé), celle d'aujourd'hui.
        static bool Depuis(string version, string seuil) { return version == null || Paper.Comparer(version, seuil) >= 0; }

        // Vit dans le monde (level.dat ou règles du jeu), pas dans server.properties.
        public static bool DansLeMonde(string cle, string version)
        {
            return cle == "difficulte" || cle == "mode" || (Regles.ContainsKey(cle) && (!DevenuesRegles.Contains(cle) || Depuis(version, "1.21.9")));
        }

        // ---------- server.properties ----------

        public static readonly Encoding Iso = Encoding.GetEncoding("ISO-8859-1");

        const string Blancs = "[ \\t\\f]*";   // sur la même ligne

        public static string Propriete(byte[] proprietes, string cle)
        {
            var m = Regex.Match(Iso.GetString(proprietes), "(?m)^" + Blancs + Regex.Escape(cle) + Blancs + "=(.*)$");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        // Valeur de server.properties telle qu'écrite (\uXXXX, \:, \\…) remise en texte. Paper y écrit aussi
        // de l'UTF-8 tel quel.
        public static string Desechapper(string valeur)
        {
            string texte = Regex.Replace(valeur, @"\\(u[0-9a-fA-F]{4}|.)", m =>
            {
                string e = m.Groups[1].Value;
                if (e.Length == 5) return ((char)Convert.ToInt32(e.Substring(1), 16)).ToString();
                return e == "n" ? "\n" : e == "t" ? "\t" : e == "r" ? "" : e == "f" ? "" : e;
            });
            if (!texte.Any(c => c >= 0x80) || texte.Any(c => c > 0xff)) return texte;
            try { return new UTF8Encoding(false, true).GetString(Iso.GetBytes(texte)); }
            catch (ArgumentException) { return texte; }
        }

        // server.properties avec « cle=valeur » à la place de la ligne existante (ou à la fin).
        public static byte[] AvecPropriete(byte[] proprietes, string cle, string valeur)
        {
            string texte = Iso.GetString(proprietes);
            var re = new Regex("(?m)^" + Blancs + Regex.Escape(cle) + Blancs + "=[^\\r\\n]*");
            if (re.IsMatch(texte)) texte = re.Replace(texte, m => cle + "=" + valeur, 1);   // évaluateur : un « $ » de la valeur reste tel quel
            else texte += (texte.Length == 0 || texte.EndsWith("\n") ? "" : "\n") + cle + "=" + valeur + "\n";
            return Iso.GetBytes(texte);
        }

        static string Ecrit(object v)
        {
            return v is bool ? ((bool)v ? "true" : "false") : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static byte[] AvecReglages(byte[] proprietes, Dictionary<string, object> valeurs, string version)
        {
            foreach (var v in valeurs)
            {
                string ligne;
                if (!Lignes.TryGetValue(v.Key, out ligne) || (DevenuesRegles.Contains(v.Key) && DansLeMonde(v.Key, version))) continue;
                proprietes = AvecPropriete(proprietes, ligne, v.Key == "description" ? Creation.Propriete((string)v.Value) : Ecrit(v.Value));
            }
            return proprietes;
        }

        // ---------- lire ----------

        public class Lus
        {
            public Dictionary<string, object> Valeurs = new Dictionary<string, object>(), Attente;
            public string Version;
        }

        // Réglages d'un serveur éteint, tels qu'il les prendra au prochain démarrage. « lire » donne un
        // fichier du serveur (chemin avec des « / »), ou null. Pas de server.properties : null.
        public static Lus Lire(Func<string, byte[]> lire)
        {
            var proprietes = lire("server.properties");
            if (proprietes == null) return null;
            var lus = new Lus { Attente = LireAttente(lire(FichierAttente)) };
            string monde = Desechapper(Propriete(proprietes, "level-name") ?? "world");
            var niveau = Json.Dico(LireNbt(lire(monde + "/level.dat")), "Data");
            lus.Version = Json.Texte(Json.Dico(niveau, "Version"), "Name");
            if (lus.Version != null && !Regex.IsMatch(lus.Version, @"^\d+(\.\d+)+$")) lus.Version = null;
            var regles = Json.Dico(LireNbt(lire(monde + "/dimensions/minecraft/overworld/data/minecraft/game_rules.dat")), "data")
                ?? Json.Dico(niveau, "GameRules") ?? Json.Dico(niveau, "game_rules");

            var v = lus.Valeurs;
            v["description"] = Desechapper(Propriete(proprietes, "motd") ?? "");
            v["verifComptes"] = Propriete(proprietes, "online-mode") != "false";   // vrai par défaut dans Minecraft
            foreach (var n in new[] { new[] { "joueursMax", "20" }, new[] { "distanceVue", "10" }, new[] { "distanceSimulation", "10" } })
            {
                int lu;
                v[n[0]] = int.TryParse(Propriete(proprietes, Lignes[n[0]]), out lu) ? lu : int.Parse(n[1]);
            }
            var difficultes = Json.Dico(niveau, "difficulty_settings");
            string d = Json.Texte(difficultes, "difficulty");
            if (d == null && niveau != null && niveau.ContainsKey("Difficulty")) d = Choix["difficulte"].ElementAtOrDefault((int)Val.Entier(niveau, "Difficulty"));
            v["difficulte"] = Choix["difficulte"].Contains(d) ? d : "normal";
            v["mode"] = Choix["mode"].ElementAtOrDefault((int)Val.Entier(niveau, "GameType")) ?? "survival";
            v["hardcore"] = Val.Entier(difficultes ?? niveau, "hardcore") != 0;
            foreach (var r in Regles)
            {
                string x = DansLeMonde(r.Key, lus.Version)
                    ? Json.Texte(regles, "minecraft:" + r.Value[0]) ?? Json.Texte(regles, r.Value[0]) ?? Json.Texte(regles, r.Value[1])
                    : Propriete(proprietes, Lignes[r.Key]);
                if (r.Key == "sommeil") { int n; v[r.Key] = int.TryParse(x, out n) ? n : 100; }
                // Défauts du jeu ; les blocs de commande marchent d'office depuis qu'ils sont une règle.
                else v[r.Key] = x == null ? r.Key != "garderInventaire" && (r.Key != "blocsCommande" || DansLeMonde(r.Key, lus.Version)) : x == "1" || x == "true";
            }
            foreach (var a in lus.Attente) v[a.Key] = a.Value;
            return lus;
        }

        // Un fichier abîmé ne cache pas les autres réglages.
        static Dictionary<string, object> LireNbt(byte[] octets)
        {
            if (octets == null) return null;
            try { return Nbt.Lire(octets); }
            catch { return null; }
        }

        // ---------- ce qui attend le prochain démarrage ----------

        public static Dictionary<string, object> LireAttente(byte[] octets)
        {
            if (octets == null) return new Dictionary<string, object>();
            try
            {
                string erreur;
                var c = Changements.Lire((Dictionary<string, object>)Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)), "", out erreur);
                return c == null ? new Dictionary<string, object>() : c.Valeurs;
            }
            catch { return new Dictionary<string, object>(); }
        }

        public static byte[] EcrireAttente(Dictionary<string, object> attente)
        {
            return attente.Count == 0 ? null : new UTF8Encoding(false).GetBytes(Json.Serialiseur.Serialize(attente));
        }

        // Sans le plugin (Paper d'avant la 26.1) : les commandes du jeu. Une règle vaut par dimension.
        public static List<string> Commandes(Dictionary<string, object> valeurs, string version)
        {
            var c = new List<string>();
            foreach (var v in valeurs)
            {
                if (v.Key == "difficulte") c.AddRange(ParDimension("difficulty " + v.Value));
                else if (v.Key == "mode") c.Add("defaultgamemode " + v.Value);
                else if (DansLeMonde(v.Key, version))
                    c.AddRange(Regle(Regles[v.Key][Depuis(version, "1.21.11") ? 0 : 1], Ecrit(v.Value)));
            }
            return c;
        }

        public static IEnumerable<string> Regle(string nom, string valeur) { return ParDimension("gamerule " + nom + " " + valeur); }

        // /gamerule et /difficulty ne changent que la dimension d'où ils sont tapés (la console : l'Overworld).
        static IEnumerable<string> ParDimension(string commande)
        {
            return new[] { "overworld", "the_nether", "the_end" }.Select(d => "execute in minecraft:" + d + " run " + commande);
        }
    }

    // Ceux de la documentation officielle utiles entre potes, pris au démarrage seulement. Volontairement
    // absents : bHardcore, bPalLost et bAutoResetGuildNoOnlinePlayers, qui effacent personnage, Pals ou base,
    // et tout ce que Palworld.Regler fixe.
    static class ReglagesPalworld
    {
        public const string Fichier = "PalWorldSettings.ini";

        // Clé : minimum, maximum, défaut (DefaultPalWorldSettings.ini du serveur 1.1).
        static readonly Dictionary<string, double[]> Nombres = new Dictionary<string, double[]>
        {
            { "ExpRate", new double[] { 0.1, 20, 1 } },
            { "PalCaptureRate", new double[] { 0.1, 10, 1 } },
            { "PalEggDefaultHatchingTime", new double[] { 0, 240, 1 } },
            { "DayTimeSpeedRate", new double[] { 0.1, 10, 1 } },
            { "NightTimeSpeedRate", new double[] { 0.1, 10, 1 } },
            { "WorkSpeedRate", new double[] { 0.1, 10, 1 } },
            { "PalSpawnNumRate", new double[] { 0.1, 3, 1 } },
            { "PlayerDamageRateAttack", new double[] { 0.1, 10, 1 } },
            { "PlayerDamageRateDefense", new double[] { 0.1, 10, 1 } },
            { "PalDamageRateAttack", new double[] { 0.1, 10, 1 } },
            { "PalDamageRateDefense", new double[] { 0.1, 10, 1 } },
            { "PlayerStomachDecreaceRate", new double[] { 0.1, 10, 1 } },
            { "PlayerStaminaDecreaceRate", new double[] { 0.1, 10, 1 } },
            { "PlayerAutoHPRegeneRate", new double[] { 0.1, 10, 1 } },
            { "PlayerAutoHpRegeneRateInSleep", new double[] { 0.1, 10, 1 } },
            { "ItemWeightRate", new double[] { 0.1, 10, 1 } },
            { "EquipmentDurabilityDamageRate", new double[] { 0, 10, 1 } },
            { "PalStomachDecreaceRate", new double[] { 0.1, 10, 1 } },
            { "PalStaminaDecreaceRate", new double[] { 0.1, 10, 1 } },
            { "PalAutoHPRegeneRate", new double[] { 0.1, 10, 1 } },
            { "PalAutoHpRegeneRateInSleep", new double[] { 0.1, 10, 1 } },
            { "MonsterFarmActionSpeedRate", new double[] { 0.1, 10, 1 } },
            { "CollectionDropRate", new double[] { 0.1, 10, 1 } },
            { "CollectionObjectHpRate", new double[] { 0.1, 10, 1 } },
            { "CollectionObjectRespawnSpeedRate", new double[] { 0.1, 10, 1 } },
            { "EnemyDropItemRate", new double[] { 0.1, 10, 1 } },
            { "ItemCorruptionMultiplier", new double[] { 0, 10, 1 } },
            { "FishingDifficultyRate", new double[] { 0.1, 1, 1 } },
            { "BuildObjectHpRate", new double[] { 0.1, 10, 1 } },
            { "BuildObjectDamageRate", new double[] { 0.1, 10, 1 } },
            { "BuildObjectDeteriorationDamageRate", new double[] { 0, 10, 1 } },
            { "SupplyDropSpan", new double[] { 10, 1440, 180 } },
            { "BaseCampMaxNumInGuild", new double[] { 1, 10, 4 } },
            { "BaseCampWorkerMaxNum", new double[] { 1, 50, 15 } },
            { "GuildPlayerMaxNum", new double[] { 1, 100, 20 } },
            { "ServerPlayerMaxNum", new double[] { 1, 32, 32 } }
        };
        static readonly string[] Entiers = { "SupplyDropSpan", "BaseCampMaxNumInGuild", "BaseCampWorkerMaxNum", "GuildPlayerMaxNum", "ServerPlayerMaxNum" };
        static readonly Dictionary<string, bool> Oui = new Dictionary<string, bool>
        {
            { "bEnableInvaderEnemy", true },
            { "EnablePredatorBossPal", true },
            { "bIsPvP", false },
            { "bEnableFriendlyFire", false },
            { "bEnableFastTravel", true },
            { "bEnableFastTravelOnlyBaseCamp", false },
            { "bIsStartLocationSelectByMap", false },
            { "bExistPlayerAfterLogout", false },
            { "bShowPlayerList", false },
            { "bEnableVoiceChat", false },
            { "bAllowGlobalPalboxImport", false },
            { "bIsRandomizerPalLevelRandom", false }
        };
        // Le premier est le défaut.
        static readonly Dictionary<string, string[]> Choix = new Dictionary<string, string[]>
        {
            { "DeathPenalty", new[] { "Item", "None", "ItemAndEquipment", "All" } }, { "RandomizerType", new[] { "None", "Region", "All" } }
        };
        public static readonly Dictionary<string, string> Noms = new Dictionary<string, string>
        {
            { "ExpRate", "expérience" },
            { "PalCaptureRate", "chances de capture" },
            { "PalEggDefaultHatchingTime", "éclosion des œufs" },
            { "DayTimeSpeedRate", "vitesse du jour" },
            { "NightTimeSpeedRate", "vitesse de la nuit" },
            { "WorkSpeedRate", "vitesse de travail" },
            { "PalSpawnNumRate", "nombre de Pals sauvages" },
            { "PlayerDamageRateAttack", "dégâts des joueurs" },
            { "PlayerDamageRateDefense", "dégâts subis par les joueurs" },
            { "PalDamageRateAttack", "dégâts des Pals" },
            { "PalDamageRateDefense", "dégâts subis par les Pals" },
            { "PlayerStomachDecreaceRate", "faim des joueurs" },
            { "PlayerStaminaDecreaceRate", "fatigue des joueurs" },
            { "PlayerAutoHPRegeneRate", "soin des joueurs" },
            { "PlayerAutoHpRegeneRateInSleep", "soin des joueurs qui dorment" },
            { "ItemWeightRate", "poids des objets" },
            { "EquipmentDurabilityDamageRate", "usure de l'équipement" },
            { "PalStomachDecreaceRate", "faim des Pals" },
            { "PalStaminaDecreaceRate", "fatigue des Pals" },
            { "PalAutoHPRegeneRate", "soin des Pals" },
            { "PalAutoHpRegeneRateInSleep", "soin des Pals dans la Palbox" },
            { "MonsterFarmActionSpeedRate", "production du ranch" },
            { "CollectionDropRate", "ressources récoltées" },
            { "CollectionObjectHpRate", "solidité des ressources" },
            { "CollectionObjectRespawnSpeedRate", "retour des ressources" },
            { "EnemyDropItemRate", "butin" },
            { "ItemCorruptionMultiplier", "nourriture qui pourrit" },
            { "FishingDifficultyRate", "difficulté de la pêche" },
            { "BuildObjectHpRate", "solidité des constructions" },
            { "BuildObjectDamageRate", "dégâts aux constructions" },
            { "BuildObjectDeteriorationDamageRate", "usure des constructions" },
            { "SupplyDropSpan", "ravitaillements" },
            { "BaseCampMaxNumInGuild", "bases par guilde" },
            { "BaseCampWorkerMaxNum", "Pals par base" },
            { "GuildPlayerMaxNum", "joueurs par guilde" },
            { "ServerPlayerMaxNum", "joueurs maximum" },
            { "bEnableInvaderEnemy", "raids" },
            { "EnablePredatorBossPal", "Pals prédateurs" },
            { "bIsPvP", "PvP" },
            { "bEnableFriendlyFire", "dégâts entre alliés" },
            { "bEnableFastTravel", "voyage rapide" },
            { "bEnableFastTravelOnlyBaseCamp", "voyage rapide entre bases seulement" },
            { "bIsStartLocationSelectByMap", "départ au choix" },
            { "bExistPlayerAfterLogout", "joueurs déconnectés qui restent là" },
            { "bShowPlayerList", "liste des joueurs" },
            { "bEnableVoiceChat", "chat vocal" },
            { "bAllowGlobalPalboxImport", "Pals d'autres mondes" },
            { "DeathPenalty", "pertes à la mort" },
            { "RandomizerType", "Pals mélangés" },
            { "bIsRandomizerPalLevelRandom", "niveaux des Pals au hasard" }
        };

        public static Dictionary<string, object> Defauts()
        {
            var v = new Dictionary<string, object>();
            foreach (var n in Nombres) v[n.Key] = n.Value[2];
            foreach (var o in Oui) v[o.Key] = o.Value;
            foreach (var c in Choix) v[c.Key] = c.Value[0];
            return v;
        }

        // Les réglages demandés qui existent, dans « valeurs » ; false si l'un d'eux n'est pas permis.
        public static bool Verifier(Dictionary<string, object> d, Dictionary<string, object> valeurs)
        {
            foreach (var n in Nombres)
            {
                if (!d.ContainsKey(n.Key)) continue;
                double x = Val.Reel(d, n.Key, double.NaN);
                if (!(x >= n.Value[0] && x <= n.Value[1]) || (Entiers.Contains(n.Key) && x != Math.Floor(x))) return false;
                valeurs[n.Key] = Math.Round(x, 3);
            }
            foreach (var cle in Oui.Keys)
            {
                object v;
                if (d.TryGetValue(cle, out v) && v is bool) valeurs[cle] = v;
            }
            foreach (var c in Choix)
            {
                string v = Json.Texte(d, c.Key);
                if (v == null) continue;
                if (!c.Value.Contains(v)) return false;
                valeurs[c.Key] = v;
            }
            return true;
        }

        // Tous les réglages d'un monde ; pas de fichier, ou réglage absent : la valeur du jeu.
        public static Dictionary<string, object> Lire(byte[] ini)
        {
            var v = Defauts();
            string options = Palworld.Options(ini == null ? null : Encoding.UTF8.GetString(ini));
            foreach (var cle in v.Keys.ToList())
            {
                string x = Palworld.Valeur(options, cle);
                double n;
                if (x == null) continue;
                if (v[cle] is bool) v[cle] = x.Equals("True", StringComparison.OrdinalIgnoreCase);
                else if (v[cle] is string) v[cle] = Choix[cle].FirstOrDefault(c => c.Equals(x, StringComparison.OrdinalIgnoreCase)) ?? v[cle];
                else if (double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) v[cle] = Math.Round(n, 3);
            }
            return v;
        }

        // Le fichier du monde avec ces réglages : seuls ceux-là changent, un monde qui n'en avait pas n'a que ceux-là.
        public static byte[] Avec(byte[] ini, Dictionary<string, object> valeurs)
        {
            string options = Palworld.Options(ini == null ? null : Encoding.UTF8.GetString(ini));
            foreach (var v in valeurs)
            {
                string x = v.Value is bool ? ((bool)v.Value ? "True" : "False") : v.Value as string
                    ?? Val.Reel(v.Value).ToString(Entiers.Contains(v.Key) ? "0" : "0.000000", CultureInfo.InvariantCulture);
                options = Palworld.Remplacer(options, v.Key, x);
                if (v.Key == "bIsPvP") options = Palworld.Remplacer(options, "bEnablePlayerToPlayerDamage", x);   // sans lui, le PvP ne fait pas de dégâts
            }
            return Palworld.Ini(options);
        }

        // Ceux de « voulus » que le serveur lancé avec « pris » n'a pas encore.
        public static Dictionary<string, object> Attente(Dictionary<string, object> pris, Dictionary<string, object> voulus)
        {
            return voulus.Where(v => !Equals(v.Value, pris[v.Key])).ToDictionary(v => v.Key, v => v.Value);
        }
    }

    // Le pseudo Minecraft de ce PC, lu dans les comptes des lanceurs connus : celui du lanceur utilisé en
    // dernier. Ces fichiers ont aussi les jetons de connexion : seul le nom en est lu.
    static class PseudoMinecraft
    {
        public static string Trouver()
        {
            string donnees = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Trouver(new[]
            {
                Path.Combine(donnees, ".minecraft", "launcher_accounts_microsoft_store.json"),
                Path.Combine(donnees, ".minecraft", "launcher_accounts.json"),
                Path.Combine(profil, ".lunarclient", "settings", "game", "accounts.json"),
                Path.Combine(donnees, "PrismLauncher", "accounts.json"),
                Path.Combine(donnees, ".minecraft", "TlauncherProfiles.json")
            });
        }

        public static string Trouver(IEnumerable<string> fichiers)
        {
            return fichiers.Where(File.Exists).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).Select(Nom).FirstOrDefault(n => n != null);
        }

        static string Nom(string fichier)
        {
            try
            {
                var d = Json.Lire(fichier);
                // Comptes en objet { id: compte } ou en liste ; celui qui sert, sinon le seul qu'il y a.
                var comptes = Json.Dico(d, "accounts");
                var tous = comptes != null ? comptes.Values.OfType<Dictionary<string, object>>().ToList() : Json.Dicos(d, "accounts");
                string choisi = Json.Texte(d, "activeAccountLocalId") ?? Json.Texte(d, "selectedAccountUUID");
                var compte = (comptes != null && !string.IsNullOrEmpty(choisi) ? Json.Dico(comptes, choisi) : null)
                    ?? tous.FirstOrDefault(c => Json.Vrai(c, "active")) ?? (tous.Count == 1 ? tous[0] : null);
                string nom = Json.Texte(Json.Dico(compte, "minecraftProfile") ?? Json.Dico(compte, "profile"), "name") ?? Json.Texte(compte, "displayName") ?? Json.Texte(compte, "username");
                return nom != null && Regex.IsMatch(nom, "^[A-Za-z0-9_]{3,16}$") ? nom : null;
            }
            catch { return null; }
        }
    }

    // Le nom affiché du compte Steam de ce PC, pour qui n'a pas Minecraft.
    static class PseudoSteam
    {
        public static string Trouver()
        {
            try
            {
                string steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                return string.IsNullOrEmpty(steam) ? null : Lire(File.ReadAllText(Path.Combine(steam, "config", "loginusers.vdf")));
            }
            catch { return null; }
        }

        // Le compte utilisé en dernier, sinon le seul qu'il y a.
        public static string Lire(string vdf)
        {
            var noms = new List<string>();
            string dernier = null;
            foreach (string ligne in vdf.Split('\n'))
            {
                var m = Regex.Match(ligne, "^\\s*\"(\\w+)\"\\s+\"(.*)\"\\s*$");
                string cle = m.Groups[1].Value.ToLowerInvariant();
                if (cle == "personaname") noms.Add(m.Groups[2].Value);
                else if (cle == "mostrecent" && m.Groups[2].Value == "1") dernier = noms.LastOrDefault();
            }
            return Propre(dernier ?? (noms.Count == 1 ? noms[0] : ""));
        }

        // Aux règles d'un pseudo : « Léa du 31 » devient « Lea_du_31 » ; null s'il n'en reste pas assez.
        static string Propre(string nom)
        {
            string sans = new string(nom.Normalize(NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
            sans = Regex.Replace(sans, "[^A-Za-z0-9_]+", "_").Trim('_');
            if (sans.Length > 16) sans = sans.Substring(0, 16).TrimEnd('_');
            return sans.Length < 3 ? null : sans;
        }
    }

    partial class FenetrePrincipale
    {
        bool reglagesEnMarche;                               // un changement est en train d'être appliqué au serveur qui tourne ici
        long numeroReglages;                                 // dernière demande faite au plugin
        bool verifEnMarche = true;                           // vérification des comptes avec laquelle le serveur a été lancé ici
        DateTime lancementServeur;                           // FichierVif d'avant : celui d'une autre partie
        Dictionary<string, object> reglagesPalworld;         // ceux avec lesquels le serveur Palworld a été lancé ici
        Dictionary<string, object> reglagesAuPret;           // à donner au serveur dès qu'il est prêt (LancerServeur)
        Dictionary<string, object> reglagesFaits;            // réponse à la demande d'un autre PC, pour le prochain signal
        long reglagesDemande;                                // dernière demande d'un autre PC prise en charge
        // Logo envoyé chez un autre hôte : montré tout de suite, son monde n'arrive au cloud que quelques minutes après.
        Tuple<string, byte[], DateTime> logoEnvoye;

        // Fichier lu même pendant que le serveur l'a ouvert ; null s'il n'existe pas.
        static byte[] LirePartage(string chemin)
        {
            try
            {
                using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var mem = new MemoryStream())
                {
                    flux.CopyTo(mem);
                    return mem.ToArray();
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        // Paper garde server.properties ouvert pendant qu'il tourne : on l'écrit sans exiger d'y être seul.
        static void EcrirePartage(string chemin, byte[] contenu)
        {
            using (var flux = new FileStream(chemin, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                flux.Write(contenu, 0, contenu.Length);
        }

        static void EcrireOuRetirer(string chemin, byte[] contenu)
        {
            if (contenu != null) EcrirePartage(chemin, contenu);
            else if (File.Exists(chemin)) File.Delete(chemin);
        }

        const string ExtensionsGeyser = "plugins/Geyser-Spigot/extensions";   // celle des consoles (Consoles.cs)

        static string CheminServeur(string dossier, string relatif)
        {
            return Path.Combine(dossier, relatif.Replace('/', Path.DirectorySeparatorChar));
        }

        static Func<string, byte[]> LecteurDossier(string dossier)
        {
            return rel => LirePartage(CheminServeur(dossier, rel));
        }

        // ---------- lire ----------

        // Réponse « reglages » : tous les réglages, le logo, les plugins, et « redemarrage » (ce que le
        // serveur qui tourne ne prendra qu'au prochain démarrage).
        // Le monde tel que le cloud l'a : ce PC peut en avoir un plus vieux, ou aucun.
        static Manifeste ManifesteDe(long generation, SynchroServeur sync, Manifeste connu)
        {
            var local = sync.Local;
            return local != null && local.Generation == generation ? local
                : connu != null && connu.Generation == generation ? connu : sync.Telecharger(generation);
        }

        async void LireReglages()
        {
            if (actuel == null) return;
            var s = actuel;
            bool palworld = EstPalworld;
            string mode = Mode();
            bool dossierLocal = apercu || mode == "moi";
            long generation = apercu ? 0 : Json.Nombre(distant, "generation");
            string dossier = Ici.Dossier;
            var sync = synchro;
            var connu = pluginsManifeste;
            var reponse = new Dictionary<string, object> { { "type", "reglages" }, { "serveur", s.Id }, { "generation", generation } };
            try
            {
                byte[] logo = null;
                List<string> plugins = null;
                bool fige = false;   // serveur qui garde ses plugins (Plugins.Garder)
                var lus = await Task.Run(() =>
                {
                    Func<string, byte[]> lire = null;
                    string cache = null;
                    var utilises = new HashSet<string>();
                    if (dossierLocal)
                    {
                        lire = LecteurDossier(dossier);
                        plugins = new[] { "plugins", ExtensionsGeyser }.Select(d => CheminServeur(dossier, d)).Where(Directory.Exists)
                            .SelectMany(d => Directory.GetFiles(d, "*.jar")).Select(Path.GetFileName).ToList();
                        fige = File.Exists(CheminServeur(dossier, "plugins/" + Plugins.Garder));
                    }
                    else
                    {
                        if (generation <= 0) return null;   // pas encore de monde dans le cloud
                        var m = ManifesteDe(generation, sync, connu);
                        cache = Path.Combine(Chemins.Cache, "reglages", s.Id);
                        lire = FichesJoueurs.LecteurCloud(m, sync.Arbre, cache, utilises);
                        plugins = m.Fichiers.Keys.Where(f => Regex.IsMatch(f, "^(plugins|" + ExtensionsGeyser + @")/[^/]+\.jar$", RegexOptions.IgnoreCase))
                            .Select(f => f.Substring(f.LastIndexOf('/') + 1)).ToList();
                        fige = m.Fichiers.ContainsKey("plugins/" + Plugins.Garder);
                    }
                    var l = palworld ? new ReglagesJeu.Lus { Valeurs = ReglagesPalworld.Lire(lire(ReglagesPalworld.Fichier)) } : ReglagesJeu.Lire(lire);
                    logo = lire(ReglagesJeu.FichierLogo);
                    if (cache != null) FichesJoueurs.Menage(cache, utilises);
                    return l;
                });
                if (s != actuel) return;
                if (lus == null) reponse["vide"] = true;
                else
                {
                    var vif = mode == "moi" ? ReglagesVifs() : mode == "autre" ? Json.Dico(Hebergeur(), "reglages") : null;
                    var valeurs = lus.Valeurs;
                    var redemarrage = new List<string>();
                    reponse["enDirect"] = Json.Vrai(vif, "direct");
                    if (vif != null)
                    {
                        var prises = Json.Dico(vif, "valeurs") ?? new Dictionary<string, object>();
                        foreach (var v in prises) valeurs[v.Key] = v.Value;
                        // Un réglage en attente n'est montré comme tel que s'il n'est pas déjà celui du serveur.
                        foreach (var a in Json.Dico(vif, "attente") ?? new Dictionary<string, object>())
                        {
                            object v;
                            if (prises.TryGetValue(a.Key, out v) && Equals(Convert.ToString(v), Convert.ToString(a.Value))) continue;
                            valeurs[a.Key] = a.Value;
                            redemarrage.Add(a.Key);
                        }
                    }
                    if (logoEnvoye != null && (mode != "autre" || logoEnvoye.Item1 != s.Id || DateTime.Now - logoEnvoye.Item3 > TimeSpan.FromMinutes(6))) logoEnvoye = null;
                    if (logoEnvoye != null) logo = logoEnvoye.Item2;
                    reponse["valeurs"] = valeurs;
                    if (palworld) reponse["defauts"] = ReglagesPalworld.Defauts();
                    reponse["logo"] = logo == null ? null : "data:image/png;base64," + Convert.ToBase64String(logo);
                    reponse["plugins"] = plugins.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
                    reponse["redemarrage"] = redemarrage.ToArray();
                    reponse["fige"] = fige;
                }
            }
            catch (Exception ex) { reponse["erreur"] = ex.Message; }
            if (s == actuel) Poster(reponse);
        }

        // Le serveur tourne ici : { valeurs } données par le plugin et vérification des comptes avec laquelle il
        // a été lancé, { direct } si le plugin répond, { attente } pour le prochain démarrage. Envoyé aussi au Worker à chaque signal, pour l'appli des autres.
        Dictionary<string, object> ReglagesVifs()
        {
            if (etat != Etat.EnLigne || actuel == null) return null;
            var attente = new Dictionary<string, object>();
            if (EstPalworld)
            {
                if (reglagesPalworld == null) return null;
                try { attente = ReglagesPalworld.Attente(reglagesPalworld, ReglagesPalworld.Lire(LirePartage(Path.Combine(Ici.Dossier, ReglagesPalworld.Fichier)))); }
                catch (Exception) { }   // rien ne doit empêcher le signal de partir
                return new Dictionary<string, object> { { "valeurs", reglagesPalworld }, { "direct", false }, { "attente", attente } };
            }
            try { attente = ReglagesJeu.LireAttente(LirePartage(Path.Combine(Ici.Dossier, ReglagesJeu.FichierAttente))); }
            catch (Exception) { }   // rien ne doit empêcher le signal de partir
            var vif = Json.Dico(LireVif(), "valeurs");
            var valeurs = vif == null ? new Dictionary<string, object>() : new Dictionary<string, object>(vif);
            valeurs["verifComptes"] = verifEnMarche;
            return new Dictionary<string, object> { { "valeurs", valeurs }, { "direct", vif != null }, { "attente", attente } };
        }

        Dictionary<string, object> LireVif()
        {
            try
            {
                string chemin = CheminServeur(Ici.Dossier, ReglagesJeu.FichierVif);
                if (!File.Exists(chemin) || File.GetLastWriteTime(chemin) < lancementServeur) return null;
                return Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(LirePartage(chemin))) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        // ---------- changer ----------

        // message : les réglages à changer (clés de ReglagesJeu.Noms) et/ou « logo » (PNG en base64, "" pour
        // le retirer). La page attend toujours une réponse « reglagesChanges » : erreur, ou « redemarrage ».
        async void ChangerReglages(Dictionary<string, object> message)
        {
            string erreur, mode = Mode(), serveur_ = actuel == null ? null : actuel.Id;
            var redemarrage = new List<string>();
            Changements c = null;
            if (actuel == null || apercu) erreur = apercu ? "pas dans l'aperçu" : "pas pour ce serveur";
            else if (!Peut("reglages")) erreur = SansDroit("reglages");
            else c = LireChangements(message, out erreur);
            if (erreur == null)
            {
                if (mode == "moi") erreur = await AppliquerEnMarche(c, redemarrage);
                else if (mode == "autre") erreur = await DemanderReglages(c, redemarrage);
                else if (synchro.EnvoiEnAttente) erreur = "ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord";
                else if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                    erreur = "l'appli est occupée, réessaie dans un instant";
                else if (!AvoirPseudo()) erreur = "choisis d'abord ton pseudo";
                else
                {
                    reglagesEnCours = true;
                    try { erreur = await ReglagesCloud(c); }
                    finally { reglagesEnCours = false; }
                    EnvoyerEtat();
                    FinMajPlugins();
                }
            }
            if (erreur == null && actuel != null && actuel.Id == serveur_) LireReglages();
            Poster(new Dictionary<string, object> { { "type", "reglagesChanges" }, { "serveur", serveur_ }, { "erreur", erreur }, { "enMarche", mode != "libre" }, { "redemarrage", redemarrage.ToArray() } });
        }

        Changements LireChangements(Dictionary<string, object> d, out string erreur)
        {
            if (EstPalworld) return Changements.LirePalworld(d, out erreur);
            var c = Changements.Lire(d, actuel.Nom, out erreur);
            if (c == null || !EstPvp || c.Valeurs.Keys.All(ServeurPvp.ReglagesLibres.Contains)) return c;
            erreur = "ce réglage est le même sur tous les serveurs PvP";
            return null;
        }

        // Le serveur tourne ici : le plugin applique tout de suite ce qu'il peut, le reste attend le
        // prochain démarrage. « redemarrage » reçoit ce qui attend.
        async Task<string> AppliquerEnMarche(Changements c, List<string> redemarrage)
        {
            if (etat != Etat.EnLigne || jeton == null || passage) return "attends que le serveur soit en ligne";
            if (reglagesEnMarche) return "un autre changement est en cours, réessaie dans un instant";
            reglagesEnMarche = true;
            try
            {
                string dossier = Ici.Dossier;
                if (EstPalworld)
                {
                    // Le serveur ne lit ses réglages qu'en démarrant ; ceux du monde partent au cloud avec lui.
                    string ini = Path.Combine(dossier, ReglagesPalworld.Fichier);
                    EcrirePartage(ini, ReglagesPalworld.Avec(LirePartage(ini), c.Valeurs));
                    redemarrage.AddRange(reglagesPalworld == null ? c.Valeurs.Keys : ReglagesPalworld.Attente(reglagesPalworld, c.Valeurs).Keys);
                    prochainSignal = DateTime.Now;
                    return null;
                }
                var lancement_ = serveur;
                if (c.ChangeLogo) EcrireOuRetirer(Path.Combine(dossier, ReglagesJeu.FichierLogo), c.Logo);
                var vifs = c.Valeurs.Where(v => v.Key != "verifComptes").ToDictionary(v => v.Key, v => v.Value);
                if (c.ChangeLogo) vifs["logo"] = true;
                var refuses = vifs.Count == 0 ? new List<string>() : await DonnerAuPlugin(vifs);
                if (serveur != lancement_ || etat != Etat.EnLigne) return "le serveur s'est arrêté entre-temps";
                Func<string, bool> pris = cle => refuses != null && !refuses.Contains(cle);

                string proprietes = Path.Combine(dossier, "server.properties"), fichierAttente = Path.Combine(dossier, ReglagesJeu.FichierAttente);
                var attente = ReglagesJeu.LireAttente(LirePartage(fichierAttente));
                foreach (var v in c.Valeurs)
                {
                    bool attend = v.Key == "verifComptes" ? (bool)v.Value != verifEnMarche : !pris(v.Key);
                    if (attend) redemarrage.Add(v.Key);
                    // Distances : prises tout de suite, mais Paper peut encore réécrire server.properties avec les
                    // anciennes (voir en tête). Remises au prochain démarrage.
                    if (attend || v.Key == "distanceVue" || v.Key == "distanceSimulation") attente[v.Key] = v.Value;
                    else attente.Remove(v.Key);
                }
                if (c.ChangeLogo && !pris("logo")) redemarrage.Add("logo");
                var fichier = LirePartage(proprietes);
                if (fichier == null) return "server.properties introuvable dans le dossier du serveur";
                var valeurs = new Dictionary<string, object>(c.Valeurs);
                foreach (var a in attente) valeurs[a.Key] = a.Value;
                EcrireOuRetirer(fichierAttente, ReglagesJeu.EcrireAttente(attente));
                EcrirePartage(proprietes, ReglagesJeu.AvecReglages(fichier, valeurs, PreGeneration.VersionPaper(dossier)));
                if (c.Valeurs.ContainsKey("distanceSimulation")) Performances.MarquerSimulation(dossier);
                if (c.Valeurs.ContainsKey("joueursMax") && pris("joueursMax")) maxJoueurs = (int)c.Valeurs["joueursMax"];
            }
            catch (Exception ex) { return ex.Message; }
            finally { reglagesEnMarche = false; }
            prochainSignal = DateTime.Now;   // les autres voient tout de suite les nouveaux réglages
            EnvoyerEtat();
            return null;
        }

        // Donne des réglages au plugin Cloudex. Renvoie ceux qu'il n'a pas pris, ou null s'il ne répond pas
        // (Paper d'avant la 26.1, qui ne le charge pas).
        async Task<List<string>> DonnerAuPlugin(Dictionary<string, object> valeurs)
        {
            if (LireVif() == null || entreeServeur == null) return null;
            long numero = numeroReglages = Math.Max(numeroReglages + 1, Epoque());
            string corps = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(valeurs)));
            try { entreeServeur.WriteLine("cloudex-reglages " + numero + " " + corps); }
            catch { return null; }
            for (int i = 0; i < 60; i++)
            {
                await Task.Delay(100);
                var vif = LireVif();
                if (vif != null && Json.Nombre(vif, "numero") == numero) return Json.Textes(vif, "refuses");
            }
            return null;
        }

        // Avant de lancer Paper : ce qui attendait ce démarrage. Ce qui vit dans le monde est donné une fois
        // le serveur prêt (ReglagesAuPret).
        void ReglagesAuLancement()
        {
            reglagesAuPret = null;
            lancementServeur = DateTime.Now;
            try
            {
                string dossier = Ici.Dossier, chemin = Path.Combine(dossier, "server.properties");
                var proprietes = LirePartage(chemin);
                if (proprietes == null) return;
                var attente = ReglagesJeu.LireAttente(LirePartage(Path.Combine(dossier, ReglagesJeu.FichierAttente)));
                if (attente.Count > 0)
                {
                    EcrirePartage(chemin, proprietes = ReglagesJeu.AvecReglages(proprietes, attente, PreGeneration.VersionPaper(dossier)));
                    // Le plugin fait suivre les joueurs déjà venus (plugin/Reglages.java) ; sans lui, c'est au jeu de le faire à l'entrée.
                    string paper = PreGeneration.VersionPaper(dossier);
                    bool sansPlugin = (modsLances != null && modsLances.Modde) || (paper != null && Paper.Comparer(paper, "26.1") < 0);
                    if (sansPlugin && attente.ContainsKey("mode")) EcrirePartage(chemin, proprietes = ReglagesJeu.AvecPropriete(proprietes, "force-gamemode", "true"));
                    reglagesAuPret = attente;
                }
                verifEnMarche = ReglagesJeu.Propriete(proprietes, "online-mode") != "false";
            }
            catch (Exception ex) { Journal("[Appli] Réglages en attente pas appliqués : " + ex.Message); }
        }

        async void ReglagesAuPret()
        {
            var attente = reglagesAuPret;
            reglagesAuPret = null;
            if (attente == null) return;
            string dossier = Ici.Dossier, version = PreGeneration.VersionPaper(dossier);
            var monde = attente.Where(a => ReglagesJeu.DansLeMonde(a.Key, version)).ToDictionary(a => a.Key, a => a.Value);
            var lance = serveur;
            reglagesEnMarche = true;
            try
            {
                if (monde.Count > 0 && await DonnerAuPlugin(monde) == null)
                {
                    if (serveur != lance || entreeServeur == null) return;
                    foreach (var commande in ReglagesJeu.Commandes(monde, version)) entreeServeur.WriteLine(commande);
                }
                if (serveur != lance) return;   // arrêté entre-temps : ils attendent le démarrage d'après
                File.Delete(Path.Combine(dossier, ReglagesJeu.FichierAttente));
            }
            catch (Exception ex) { Journal("[Appli] Réglages en attente pas appliqués : " + ex.Message); }
            finally { reglagesEnMarche = false; }
        }

        // ---------- chez un autre hôte (Worker, /reglages) ----------

        // Les réglages sont ouverts ici : l'appli de l'hôte écoute de plus près, un changement partira vite.
        async void PrevenirHote()
        {
            try { await Task.Run(() => Nuage.Appeler("POST", "/reglages", new Dictionary<string, object> { { "regarde", true } }, null, null, 15000)); }
            catch { }
        }

        async Task<string> DemanderReglages(Changements c, List<string> redemarrage)
        {
            string hote = Json.Texte(Hebergeur(), "pseudo") ?? "l'hôte";
            var s = actuel;
            var corps = new Dictionary<string, object> { { "pseudo", moi.Pseudo }, { "valeurs", c.Valeurs } };
            if (c.ChangeLogo) corps["logo"] = c.Logo == null ? "" : Convert.ToBase64String(c.Logo);
            long n;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/reglages", corps, null, null, 15000, s.Code));
                string raison = Json.Texte(r.Donnees, "raison");
                if (!r.Ok)
                    return raison == "droit" ? SansDroit("reglages") : raison == "ancien" ? "le Cloudex de " + hote + " est trop ancien, il se mettra à jour quand il aura fini d'héberger"
                        : raison == "occupe" ? "quelqu'un d'autre change les réglages, réessaie dans un instant"
                        : raison == "eteint" ? "le serveur n'est pas en ligne, réessaie dans un instant" : "le cloud a refusé (" + r.Code + ")";
                n = Json.Nombre(r.Donnees, "n");
            }
            catch (Exception ex) { return ex.Message; }
            // L'hôte signale toutes les 2 s une fois prévenu, toutes les 20 s sinon. Sans réponse, la demande
            // est retirée, pour ne pas s'appliquer plus tard par surprise ; déjà prise par l'hôte, sa réponse
            // arrive.
            Dictionary<string, object> fait = null;
            bool prise = false;
            for (var fin = DateTime.Now.AddSeconds(40); fait == null; )
            {
                bool trop = DateTime.Now > fin;
                await Task.Delay(1000);
                try
                {
                    var r = await Task.Run(() => trop
                        ? Nuage.Appeler("POST", "/reglages", new Dictionary<string, object> { { "annule", n } }, null, null, 15000, s.Code)
                        : Nuage.Appeler("GET", "/reglages?n=" + n, null, null, null, 15000, s.Code));
                    fait = Json.Dico(r.Donnees, "fait");
                    if (trop && !prise && Json.Vrai(r.Donnees, "prise")) { prise = true; trop = false; fin = DateTime.Now.AddSeconds(15); }
                }
                catch (Exception ex) { if (trop) return ex.Message; }
                if (trop && fait == null) return prise ? hote + " n'a pas confirmé, regarde dans un instant si c'est changé" : hote + " ne répond pas, réessaie dans un instant";
            }
            string erreur = Json.Texte(fait, "erreur");
            if (erreur != null) return erreur;
            redemarrage.AddRange(Json.Textes(fait, "redemarrage"));
            if (c.ChangeLogo) logoEnvoye = Tuple.Create(s.Id, c.Logo, DateTime.Now);
            // Ses nouveaux réglages arrivent avec son état (MajDistant) : relu avant de les montrer.
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                if (s == actuel && r.Ok) MajDistant(r.Donnees);
            }
            catch { }
            return null;
        }

        // Réponse à un signal : la demande d'un autre PC, une seule fois.
        async void RecevoirReglages(Dictionary<string, object> reponse)
        {
            var d = Json.Dico(reponse, "demandeReglages");
            if (d == null) return;
            long n = Json.Nombre(d, "n");
            if (n == reglagesDemande) return;
            reglagesDemande = n;
            string erreur, qui = Json.Texte(d, "pseudo");
            var redemarrage = new List<string>();
            var valeurs = new Dictionary<string, object>(Json.Dico(d, "valeurs") ?? new Dictionary<string, object>());
            if (d.ContainsKey("logo")) valeurs["logo"] = d["logo"];
            var c = LireChangements(valeurs, out erreur);
            if (erreur == null) erreur = await AppliquerEnMarche(c, redemarrage);
            Journal("[Appli] " + (qui ?? "Quelqu'un") + " change les réglages (" + (c == null ? "illisibles" : c.Texte()) + ")" + (erreur == null ? "." : " : " + erreur + "."));
            reglagesFaits = new Dictionary<string, object> { { "n", n }, { "erreur", erreur }, { "redemarrage", redemarrage.ToArray() } };
            prochainSignal = DateTime.Now;
            if (erreur == null && Mode() == "moi") LireReglages();
        }

        // ---------- personne n'héberge ----------

        async Task<string> ReglagesCloud(Changements c)
        {
            long generation = await Reserver("reglages");
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;   // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            bool palworld = EstPalworld;
            string j = jeton, pseudo = moi.Pseudo;
            string dossier = Ici.Envoi + "-reglages";
            string cache = Path.Combine(Chemins.Cache, "reglages", actuel.Id);
            string erreur = null;
            Manifeste publie = null;
            ChangerEtat(Etat.Synchro, "Changement des réglages…");
            try
            {
                Manifeste base_ = null;
                var nouveaux = await Task.Run(() =>
                {
                    if (generation <= 0) throw new Exception("le serveur n'a pas encore de monde dans le cloud");
                    base_ = sync.Telecharger(generation);
                    if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
                    Directory.CreateDirectory(dossier);
                    var n = new Dictionary<string, string>();
                    Action<string, byte[]> poser = (nom, contenu) =>
                    {
                        n[nom] = contenu == null ? null : Path.Combine(dossier, nom);   // null : retiré
                        if (contenu != null) File.WriteAllBytes(n[nom], contenu);
                    };
                    if (palworld)
                    {
                        var ini = FichesJoueurs.LecteurCloud(base_, sync.Arbre, cache, new HashSet<string>())(ReglagesPalworld.Fichier);
                        poser(ReglagesPalworld.Fichier, ReglagesPalworld.Avec(ini, c.Valeurs));
                    }
                    else if (c.Valeurs.Count > 0)
                    {
                        var lire = FichesJoueurs.LecteurCloud(base_, sync.Arbre, cache, new HashSet<string>());
                        var lus = ReglagesJeu.Lire(lire);
                        if (lus == null) throw new Exception("server.properties introuvable dans le monde du cloud");
                        foreach (var v in c.Valeurs)
                            if (ReglagesJeu.DansLeMonde(v.Key, lus.Version)) lus.Attente[v.Key] = v.Value;
                            else lus.Attente.Remove(v.Key);
                        poser("server.properties", ReglagesJeu.AvecReglages(lire("server.properties"), c.Valeurs, lus.Version));
                        poser(ReglagesJeu.FichierAttente, ReglagesJeu.EcrireAttente(lus.Attente));
                        if (c.Valeurs.ContainsKey("distanceSimulation"))
                        {
                            Performances.MarquerSimulation(dossier);
                            n[Performances.Marque] = Path.Combine(dossier, Performances.Marque);
                        }
                    }
                    if (c.ChangeLogo) poser(ReglagesJeu.FichierLogo, c.Logo);
                    return n;
                });
                if (!perdu && jeton != null)
                {
                    ChangerEtat(Etat.Envoi, "Envoi des réglages vers le cloud…");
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
                Journal("[Appli] Réglages pas changés : " + erreur);
                ChangerEtat(Etat.Arrete, "Les réglages n'ont pas pu être changés (" + erreur + ").");
                return erreur;
            }
            pluginsManifeste = publie;
            Journal("[Appli] Réglages changés pour tout le monde (génération " + publie.Generation + ") : " + c.Texte() + ".");
            ChangerEtat(Etat.Arrete, DetailRepos);
            return null;
        }
    }
}
