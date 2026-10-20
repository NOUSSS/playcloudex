// Onglet « Joueurs » : ce que le monde sait de chaque joueur (inventaire, équipement,
// vie, position, statistiques, progrès), lu dans les fichiers du monde. Le contenu du coffre
// de l'Ender reste privé : il n'est pas lu.
// - Nbt : le format binaire des fichiers .dat de Minecraft ;
// - Minecraft : les ressources d'une version du jeu, téléchargées une fois chez Mojang dans
//   app\cache\minecraft\<version> (client.jar : modèles, textures, progrès ; fr_fr.json : noms
//   en français) ;
// - Icones : les icônes des objets dessinées comme dans l'inventaire (à plat, ou en 3D pour les
//   blocs), gardées dans app\cache\minecraft\<version>\icones-N ;
// - Skins : tête et corps des joueurs (skin chez Mojang pour Java, chez GeyserMC pour Bedrock) ;
// - FichesJoueurs : rassemble le tout pour la page.
// Quand ce PC héberge, les fichiers sont lus dans le dossier du serveur ; sinon dans la dernière
// génération du monde du cloud (envoyée toutes les 15 min par l'hébergeur), fichier par fichier.
// app\cache est servi à la page sous https://cache.survie/ ; rien n'y est secret.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SurvieGifi
{
    // ---------------------------------------------------------------- format NBT

    static class Nbt
    {
        // Fichier .dat (gzip ou non) → dictionnaire. Octets, courts et entiers en int, flottants en double.
        public static Dictionary<string, object> Lire(byte[] octets)
        {
            if (octets.Length > 2 && octets[0] == 0x1f && octets[1] == 0x8b)
            {
                using (var gz = new GZipStream(new MemoryStream(octets), CompressionMode.Decompress))
                using (var m = new MemoryStream())
                {
                    gz.CopyTo(m);
                    octets = m.ToArray();
                }
            }
            var l = new Lecteur(octets);
            if (l.Octet() != 10) throw new Exception("fichier NBT illisible");
            l.Chaine();
            return (Dictionary<string, object>)l.Valeur(10);
        }

        class Lecteur
        {
            readonly byte[] b;
            int p;

            public Lecteur(byte[] octets) { b = octets; }

            public byte Octet() { return b[p++]; }

            short Court()
            {
                short v = (short)((b[p] << 8) | b[p + 1]);
                p += 2;
                return v;
            }

            int Entier()
            {
                int v = (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
                p += 4;
                return v;
            }

            long Long()
            {
                long haut = (uint)Entier();
                long bas = (uint)Entier();
                return (haut << 32) | bas;
            }

            // Java écrit les chaînes NBT en UTF-8 « modifié » : U+0000 sur deux octets (C0 80), et un
            // caractère hors du plan de base (émoji) en deux demi-codets UTF-16 de trois octets chacun.
            // Un UTF-8 ordinaire sur quatre octets (écrit par un plugin) passe aussi ; une séquence
            // coupée par la fin de la chaîne devient « � ».
            public string Chaine()
            {
                int n = (ushort)Court(), fin = p + n, bout = Math.Min(fin, b.Length);
                var s = new StringBuilder(n);
                while (p < bout)
                {
                    int c = b[p++];
                    int suite = c >= 0xF0 ? 3 : c >= 0xE0 ? 2 : c >= 0xC0 ? 1 : 0;
                    if (p + suite > bout) { s.Append('�'); break; }
                    if (suite == 3)
                    {
                        int u = ((c & 0x07) << 18) | ((b[p] & 0x3F) << 12) | ((b[p + 1] & 0x3F) << 6) | (b[p + 2] & 0x3F);
                        p += 3;
                        s.Append(u >= 0x10000 && u <= 0x10FFFF ? char.ConvertFromUtf32(u) : "�");
                        continue;
                    }
                    if (suite == 2) { c = ((c & 0x0F) << 12) | ((b[p] & 0x3F) << 6) | (b[p + 1] & 0x3F); p += 2; }
                    else if (suite == 1) c = ((c & 0x1F) << 6) | (b[p++] & 0x3F);
                    s.Append((char)c);
                }
                p = fin;
                return s.ToString();
            }

            public object Valeur(byte type)
            {
                switch (type)
                {
                    case 1: return (int)(sbyte)b[p++];
                    case 2: return (int)Court();
                    case 3: return Entier();
                    case 4: return Long();
                    case 5: return (double)BitConverter.ToSingle(BitConverter.GetBytes(Entier()), 0);
                    case 6: return BitConverter.Int64BitsToDouble(Long());
                    case 7:
                    {
                        int n = Entier();
                        var t = new int[n];
                        for (int i = 0; i < n; i++) t[i] = (sbyte)b[p++];
                        return t;
                    }
                    case 8: return Chaine();
                    case 9:
                    {
                        byte tt = Octet();
                        int n = Entier();
                        var l = new List<object>(Math.Max(0, n));
                        for (int i = 0; i < n; i++) l.Add(Valeur(tt));
                        return l;
                    }
                    case 10:
                    {
                        var d = new Dictionary<string, object>();
                        for (;;)
                        {
                            byte tt = Octet();
                            if (tt == 0) break;
                            string cle = Chaine();
                            d[cle] = Valeur(tt);
                        }
                        return d;
                    }
                    case 11:
                    {
                        int n = Entier();
                        var t = new int[n];
                        for (int i = 0; i < n; i++) t[i] = Entier();
                        return t;
                    }
                    case 12:
                    {
                        int n = Entier();
                        var t = new long[n];
                        for (int i = 0; i < n; i++) t[i] = Long();
                        return t;
                    }
                }
                throw new Exception("type NBT inconnu : " + type);
            }
        }
    }

    // Petites lectures communes au NBT et au JSON (nombres de tous types, listes).
    static class Val
    {
        public static double Reel(object v, double defaut = 0)
        {
            if (v == null || v is string || v is bool) return defaut;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return defaut; }
        }

        public static double Reel(Dictionary<string, object> d, string cle, double defaut = 0)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? Reel(v, defaut) : defaut;
        }

        public static long Entier(Dictionary<string, object> d, string cle, long defaut = 0)
        {
            object v;
            if (d == null || !d.TryGetValue(cle, out v) || v == null || v is string || v is bool) return defaut;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return defaut; }
        }

        public static List<object> Liste(object v)
        {
            var l = new List<object>();
            if (v == null || v is string) return l;
            var e = v as IEnumerable;
            if (e == null || v is IDictionary) return l;
            foreach (var x in e) l.Add(x);
            return l;
        }

        public static List<object> Liste(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? Liste(v) : new List<object>();
        }

        public static double[] Reels(object v)
        {
            return Liste(v).Select(x => Reel(x)).ToArray();
        }

        // « minecraft:stone » → « stone »
        public static string Court(string id)
        {
            if (id == null) return null;
            int i = id.IndexOf(':');
            return i >= 0 ? id.Substring(i + 1) : id;
        }

        public static string Complet(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return id.Contains(":") ? id : "minecraft:" + id;
        }
    }

    // ---------------------------------------------------------------- ressources du jeu

    // Une version de Minecraft : son client.jar (modèles, textures, progrès) et ses noms en français.
    class Minecraft
    {
        public readonly string Version, Dossier, Url;   // Url : dossier sous https://cache.survie/
        public readonly Icones Icones;
        readonly ZipArchive jar;
        readonly Dictionary<string, object> fr, en;
        readonly object verrou = new object();
        List<DefProgres> progres;
        bool guiPret;

        static readonly Dictionary<string, Minecraft> charges = new Dictionary<string, Minecraft>();
        static readonly object verrouCharges = new object();

        Minecraft(string version, string dossier)
        {
            Version = version;
            Dossier = dossier;
            Url = "minecraft/" + version + "/";
            jar = ZipFile.OpenRead(Path.Combine(dossier, "client.jar"));
            fr = Json.Lire(Path.Combine(dossier, "fr_fr.json")) ?? new Dictionary<string, object>();
            byte[] anglais = Lire("assets/minecraft/lang/en_us.json");
            en = anglais == null ? new Dictionary<string, object>()
                : Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(anglais)) as Dictionary<string, object> ?? new Dictionary<string, object>();
            Icones = new Icones(this);
        }

        // Ressources de la version, téléchargées chez Mojang la première fois (environ 40 Mo).
        public static Minecraft Charger(string version, Action<string, long, long> progression)
        {
            if (string.IsNullOrEmpty(version) || !Regex.IsMatch(version, @"^[A-Za-z0-9._ -]+$")) throw new Exception("version du monde inconnue");
            lock (verrouCharges)
            {
                Minecraft mc;
                if (charges.TryGetValue(version, out mc)) return mc;
                // Mojang injoignable il y a peu : pas de nouvel essai (et de longue attente) à chaque lecture.
                KeyValuePair<DateTime, string> echec;
                if (echecs.TryGetValue(version, out echec) && (DateTime.Now - echec.Key).TotalMinutes < 10) throw new Exception(echec.Value);
                try
                {
                    mc = Preparer(version, progression);
                }
                catch (Exception ex)
                {
                    echecs[version] = new KeyValuePair<DateTime, string>(DateTime.Now, ex.Message);
                    throw;
                }
                charges[version] = mc;
                return mc;
            }
        }

        static readonly Dictionary<string, KeyValuePair<DateTime, string>> echecs = new Dictionary<string, KeyValuePair<DateTime, string>>();

        static Minecraft Preparer(string version, Action<string, long, long> progression)
        {
            string dossier = Path.Combine(Chemins.Cache, "minecraft", version);
            string client = Path.Combine(dossier, "client.jar"), francais = Path.Combine(dossier, "fr_fr.json");
            if (!File.Exists(client) || !File.Exists(francais))
            {
                progression("Recherche de Minecraft " + version + " chez Mojang…", 0, 0);
                var liste = Web.LireJson("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
                var v = Val.Liste(liste, "versions").OfType<Dictionary<string, object>>().FirstOrDefault(x => Json.Texte(x, "id") == version);
                if (v == null) throw new Exception("Mojang ne connaît pas la version " + version);
                var details = Web.LireJson(Json.Texte(v, "url"));
                var index = Web.LireJson(Json.Texte(Json.Dico(details, "assetIndex"), "url"));
                var langue = Json.Dico(Json.Dico(index, "objects"), "minecraft/lang/fr_fr.json");
                string h = Json.Texte(langue, "hash");
                if (h == null) throw new Exception("noms français introuvables pour " + version);
                Telecharger("https://resources.download.minecraft.net/" + h.Substring(0, 2) + "/" + h, francais, h, null);
                var jarClient = Json.Dico(Json.Dico(details, "downloads"), "client");
                string texte = "Téléchargement des textures de Minecraft " + version + "…";
                Telecharger(Json.Texte(jarClient, "url"), client, Json.Texte(jarClient, "sha1"), (fait, total) => progression(texte, fait, total));
            }
            return new Minecraft(version, dossier);
        }

        static void Telecharger(string url, string destination, string sha1, Action<long, long> progression)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(sha1)) throw new Exception("adresse de téléchargement manquante");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporaire = destination + ".telechargement";
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "ServeurMinecraft-appli (survie-gifi)";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            string obtenu;
            using (var rep = req.GetResponse())
            using (var entree = rep.GetResponseStream())
            using (var sortie = new FileStream(temporaire, FileMode.Create, FileAccess.Write))
            using (var sha = SHA1.Create())
            {
                long total = rep.ContentLength, fait = 0;
                var tampon = new byte[81920];
                int n;
                while ((n = entree.Read(tampon, 0, tampon.Length)) > 0)
                {
                    sortie.Write(tampon, 0, n);
                    sha.TransformBlock(tampon, 0, n, null, 0);
                    fait += n;
                    if (progression != null) progression(fait, total);
                }
                sha.TransformFinalBlock(tampon, 0, 0);
                obtenu = Nuage.Hex(sha.Hash);
            }
            if (!string.Equals(obtenu, sha1, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temporaire);
                throw new Exception(Path.GetFileName(destination) + " abîmé pendant le téléchargement");
            }
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(temporaire, destination);
        }

        public byte[] Lire(string chemin)
        {
            lock (verrou)
            {
                var e = jar.GetEntry(chemin);
                if (e == null) return null;
                using (var flux = e.Open())
                using (var m = new MemoryStream())
                {
                    flux.CopyTo(m);
                    return m.ToArray();
                }
            }
        }

        public bool Existe(string chemin)
        {
            lock (verrou) return jar.GetEntry(chemin) != null;
        }

        public Dictionary<string, object> LireJson(string chemin)
        {
            byte[] o = Lire(chemin);
            if (o == null) return null;
            try { return Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(o)) as Dictionary<string, object>; }
            catch { return null; }
        }

        // Nom traduit (null si la clé n'existe pas).
        public string Traduire(string cle)
        {
            object v;
            if (cle == null) return null;
            if (fr.TryGetValue(cle, out v) && v is string) return (string)v;
            if (en.TryGetValue(cle, out v) && v is string) return (string)v;
            return null;
        }

        // Texte Minecraft (chaîne, ou composant { text / translate + with, extra }) → texte simple.
        public string Texte(object composant)
        {
            if (composant == null) return "";
            var s = composant as string;
            if (s != null) return s;
            var d = composant as Dictionary<string, object>;
            if (d != null)
            {
                var sb = new StringBuilder();
                string cle = Json.Texte(d, "translate");
                if (cle != null)
                {
                    string modele = Traduire(cle) ?? Json.Texte(d, "fallback") ?? cle;
                    var args = Val.Liste(d, "with").Select(a => Texte(a)).ToList();
                    sb.Append(Remplir(modele, args));
                }
                else sb.Append(Json.Texte(d, "text") ?? "");
                foreach (var e in Val.Liste(d, "extra")) sb.Append(Texte(e));
                return sb.ToString();
            }
            return string.Concat(Val.Liste(composant).Select(e => Texte(e)));
        }

        // « %s » et « %1$s » remplis dans l'ordre.
        public static string Remplir(string modele, IList<string> args)
        {
            int suivant = 0;
            return Regex.Replace(modele, @"%(?:(\d+)\$)?s", m =>
            {
                int i = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) - 1 : suivant++;
                return i >= 0 && i < args.Count ? args[i] : "";
            });
        }

        // ------------------------------------------------ images de l'interface (cœurs, faim…)

        static readonly string[,] Gui =
        {
            { "coeur", "hud/heart/full" }, { "coeur-moitie", "hud/heart/half" }, { "coeur-vide", "hud/heart/container" },
            { "coeur-hardcore", "hud/heart/hardcore_full" }, { "coeur-hardcore-moitie", "hud/heart/hardcore_half" },
            { "faim", "hud/food_full" }, { "faim-moitie", "hud/food_half" }, { "faim-vide", "hud/food_empty" },
            { "armure", "hud/armor_full" }, { "armure-moitie", "hud/armor_half" }, { "armure-vide", "hud/armor_empty" },
            { "xp-fond", "hud/experience_bar_background" }, { "xp-barre", "hud/experience_bar_progress" },
            { "case-casque", "container/slot/helmet" }, { "case-plastron", "container/slot/chestplate" },
            { "case-jambieres", "container/slot/leggings" }, { "case-bottes", "container/slot/boots" },
            { "case-bouclier", "container/slot/shield" },
            { "tache", "advancements/task_frame_obtained" }, { "tache-non", "advancements/task_frame_unobtained" },
            { "objectif", "advancements/goal_frame_obtained" }, { "objectif-non", "advancements/goal_frame_unobtained" },
            { "defi", "advancements/challenge_frame_obtained" }, { "defi-non", "advancements/challenge_frame_unobtained" }
        };

        // Copie les images d'interface dans app\cache\minecraft\<version>\gui. Renvoie leur dossier (URL).
        public string PreparerGui()
        {
            string dossier = Path.Combine(Dossier, "gui");
            lock (verrou)
            {
                if (guiPret) return Url + "gui/";
                Directory.CreateDirectory(dossier);
                for (int i = 0; i < Gui.GetLength(0); i++)
                {
                    string dest = Path.Combine(dossier, Gui[i, 0] + ".png");
                    if (File.Exists(dest)) continue;
                    var e = jar.GetEntry("assets/minecraft/textures/gui/sprites/" + Gui[i, 1] + ".png");
                    if (e == null) continue;
                    try { e.ExtractToFile(dest, true); }
                    catch { }
                }
                guiPret = true;
            }
            return Url + "gui/";
        }

        // ------------------------------------------------ définitions des progrès

        public class DefProgres
        {
            public string Id, Categorie, Parent, Titre, Description, Cadre;
            public Dictionary<string, object> Icone;
            public bool Cache;
            public List<List<string>> Exigences = new List<List<string>>();
        }

        public static readonly string[] Categories = { "story", "nether", "end", "adventure", "husbandry" };

        public List<DefProgres> Progres()
        {
            lock (verrou)
            {
                if (progres != null) return progres;
                var liste = new List<DefProgres>();
                const string debut = "data/minecraft/advancement/";
                foreach (var e in jar.Entries)
                {
                    string chemin = e.FullName;
                    if (!chemin.StartsWith(debut) || !chemin.EndsWith(".json")) continue;
                    string id = chemin.Substring(debut.Length, chemin.Length - debut.Length - 5);
                    string categorie = id.Contains("/") ? id.Substring(0, id.IndexOf('/')) : "";
                    if (!Categories.Contains(categorie)) continue;
                    Dictionary<string, object> d;
                    try
                    {
                        using (var flux = e.Open())
                        using (var lecteur = new StreamReader(flux, Encoding.UTF8))
                            d = Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object>;
                    }
                    catch { continue; }
                    var affichage = Json.Dico(d, "display");
                    if (affichage == null) continue;
                    var p = new DefProgres
                    {
                        Id = "minecraft:" + id, Categorie = categorie, Parent = Json.Texte(d, "parent"),
                        Icone = Json.Dico(affichage, "icon"), Cadre = Json.Texte(affichage, "frame") ?? "task",
                        Cache = Json.Vrai(affichage, "hidden"),
                        Titre = null, Description = null
                    };
                    p.Titre = Texte(Valeur(affichage, "title"));
                    p.Description = Texte(Valeur(affichage, "description"));
                    var exigences = Val.Liste(d, "requirements");
                    if (exigences.Count > 0)
                        foreach (var groupe in exigences) p.Exigences.Add(Val.Liste(groupe).Select(x => x.ToString()).ToList());
                    else
                        foreach (var c in (Json.Dico(d, "criteria") ?? new Dictionary<string, object>()).Keys) p.Exigences.Add(new List<string> { c });
                    liste.Add(p);
                }
                progres = liste;
                return progres;
            }
        }

        static object Valeur(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? v : null;
        }
    }

    // ---------------------------------------------------------------- icônes des objets

    // Dessine chaque objet comme dans l'inventaire du jeu, d'après sa définition (items/<id>.json)
    // et ses modèles : à plat (couches de textures) ou en 3D (blocs, vus d'en haut comme dans
    // l'inventaire). Coffres, boîtes de Shulker, têtes, bannières et boucliers ont un rendu à part
    // dans le jeu : ils sont refaits ici simplement. Une icône dessinée est gardée en PNG.
    class Icones
    {
        public const string Version = "1";   // à changer quand le dessin change (le navigateur garde les anciennes)
        const int Cote = 64;                 // taille des icônes enregistrées
        const int Sur = 4;                   // la 3D est dessinée 4 fois plus grande, puis réduite

        readonly Minecraft mc;
        readonly string dossier, url;
        readonly object verrou = new object();
        readonly Dictionary<string, Bitmap> textures = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, Bitmap> morceaux = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, Modele> modeles = new Dictionary<string, Modele>();
        readonly Dictionary<string, string> faites = new Dictionary<string, string>();
        Bitmap herbe;

        public Icones(Minecraft mc)
        {
            this.mc = mc;
            dossier = Path.Combine(mc.Dossier, "icones-" + Version);
            url = mc.Url + "icones-" + Version + "/";
        }

        class Modele
        {
            public Dictionary<string, string> Textures = new Dictionary<string, string>();
            public List<object> Elements;
            public double[] Rotation = { 0, 0, 0 }, Translation = { 0, 0, 0 }, Echelle = { 1, 1, 1 };
            public bool Plat, Face;

            // « #cle » → texture, en suivant les renvois.
            public string Texture(string cle)
            {
                for (int i = 0; i < 10 && cle != null; i++)
                {
                    if (cle.StartsWith("#")) cle = cle.Substring(1);
                    string v;
                    if (!Textures.TryGetValue(cle, out v)) return null;
                    if (!v.StartsWith("#")) return v;
                    cle = v;
                }
                return null;
            }
        }

        class Partie
        {
            public string Modele;
            public List<int> Teintes = new List<int>();
            public double[] Matrice;                     // 4×4 en lignes (null : aucune)
            public Dictionary<string, object> Special;   // rendu à part du jeu (coffre, tête…)
        }

        // Chemin de l'icône sous https://cache.survie/ (null : objet impossible à dessiner).
        public string Pour(string id, Dictionary<string, object> composants)
        {
            string court = Val.Court(id);
            if (string.IsNullOrEmpty(court) || !Regex.IsMatch(court, "^[a-z0-9_./-]+$")) return null;
            lock (verrou)
            {
                try
                {
                    var def = mc.LireJson("assets/minecraft/items/" + court + ".json");
                    if (def == null) return null;
                    var parties = new List<Partie>();
                    Resoudre(Json.Dico(def, "model"), composants ?? new Dictionary<string, object>(), null, parties);
                    if (parties.Count == 0) return null;
                    // La clé suit les teintes (cuir teint, potions…) : une icône par couleur.
                    var teintes = parties.SelectMany(p => p.Teintes).Where(t => t != -1).Distinct().ToList();
                    string cle = court.Replace('/', '_') + (teintes.Count > 0 ? "-" + string.Join("-", teintes.Select(t => (t & 0xFFFFFF).ToString("x6"))) : "");
                    string fait;
                    if (faites.TryGetValue(cle, out fait)) return fait;
                    string fichier = Path.Combine(dossier, cle + ".png");
                    if (!File.Exists(fichier))
                    {
                        using (var image = Dessiner(parties))
                        {
                            if (image == null) { faites[cle] = null; return null; }
                            Directory.CreateDirectory(dossier);
                            image.Save(fichier + ".tmp", ImageFormat.Png);
                            if (File.Exists(fichier)) File.Delete(fichier);
                            File.Move(fichier + ".tmp", fichier);
                        }
                    }
                    faites[cle] = url + cle + ".png";
                    return faites[cle];
                }
                catch { return null; }
            }
        }

        // ------------------------------------------------ définition de l'objet → modèles

        void Resoudre(Dictionary<string, object> n, Dictionary<string, object> comp, double[] matrice, List<Partie> parties)
        {
            if (n == null) return;
            string type = Val.Court(Json.Texte(n, "type"));
            object t;
            if (n.TryGetValue("transformation", out t)) matrice = Produit(matrice, Transformation(t));
            switch (type)
            {
                case "model":
                    var p = new Partie { Modele = Json.Texte(n, "model"), Matrice = matrice };
                    foreach (var teinte in Val.Liste(n, "tints")) p.Teintes.Add(Teinte(teinte as Dictionary<string, object>, comp));
                    parties.Add(p);
                    break;
                case "composite":
                    foreach (var m in Val.Liste(n, "models")) Resoudre(m as Dictionary<string, object>, comp, matrice, parties);
                    break;
                case "select":
                {
                    string propriete = Val.Court(Json.Texte(n, "property"));
                    var cas = Val.Liste(n, "cases").OfType<Dictionary<string, object>>().ToList();
                    Dictionary<string, object> choisi = null;
                    if (propriete == "display_context")
                        choisi = cas.FirstOrDefault(c => Quand(c).Contains("gui"));
                    else if (propriete == "trim_material")
                    {
                        string matiere = Json.Texte(Json.Dico(comp, "minecraft:trim"), "material");
                        if (matiere != null) choisi = cas.FirstOrDefault(c => Quand(c).Contains(Val.Complet(matiere)));
                    }
                    var suite = choisi != null ? Json.Dico(choisi, "model") : Json.Dico(n, "fallback");
                    if (suite == null && cas.Count > 0) suite = Json.Dico(cas[0], "model");
                    Resoudre(suite, comp, matrice, parties);
                    break;
                }
                case "condition":
                    Resoudre(Json.Dico(n, "on_false"), comp, matrice, parties);
                    break;
                case "range_dispatch":
                {
                    var suite = Json.Dico(n, "fallback");
                    if (suite == null)
                    {
                        var premiere = Val.Liste(n, "entries").OfType<Dictionary<string, object>>().FirstOrDefault();
                        suite = Json.Dico(premiere, "model");
                    }
                    Resoudre(suite, comp, matrice, parties);
                    break;
                }
                case "special":
                    parties.Add(new Partie { Modele = Json.Texte(n, "base"), Special = Json.Dico(n, "model") ?? new Dictionary<string, object>(), Matrice = matrice });
                    break;
            }
        }

        static List<string> Quand(Dictionary<string, object> cas)
        {
            object q;
            if (!cas.TryGetValue("when", out q) || q == null) return new List<string>();
            if (q is string) return new List<string> { Val.Complet((string)q), (string)q };
            return Val.Liste(q).Select(x => x.ToString()).SelectMany(x => new[] { x, Val.Complet(x) }).ToList();
        }

        static readonly Dictionary<string, int> CouleursPotions = new Dictionary<string, int>
        {
            { "swiftness", 0x33EBFF }, { "slowness", 0x8BAFE0 }, { "strength", 0xFFC700 }, { "healing", 0xF82423 },
            { "harming", 0xA9656A }, { "leaping", 0xFDFF84 }, { "regeneration", 0xCD5CAB }, { "fire_resistance", 0xFF9900 },
            { "water_breathing", 0x98DAC0 }, { "invisibility", 0xF6F6F6 }, { "night_vision", 0xC2FF66 }, { "weakness", 0x484D48 },
            { "poison", 0x87A363 }, { "slow_falling", 0xF3CFB9 }, { "turtle_master", 0x8E7AE8 }, { "luck", 0x59C106 },
            { "wind_charged", 0xBDC9FF }, { "weaving", 0x78695A }, { "oozing", 0x99FFA3 }, { "infested", 0x8C9B8C },
            { "water", 0x385DC6 }, { "mundane", 0x385DC6 }, { "thick", 0x385DC6 }, { "awkward", 0x385DC6 }
        };

        int Teinte(Dictionary<string, object> t, Dictionary<string, object> comp)
        {
            if (t == null) return -1;
            string type = Val.Court(Json.Texte(t, "type"));
            int defaut = (int)Val.Entier(t, "default", -1);
            object v;
            switch (type)
            {
                case "constant":
                    return (int)Val.Entier(t, "value", -1);
                case "dye":
                    if (comp.TryGetValue("minecraft:dyed_color", out v))
                    {
                        var d = v as Dictionary<string, object>;
                        long rgb = d != null ? Val.Entier(d, "rgb", -1) : (long)Val.Reel(v, -1);
                        if (rgb != -1) return unchecked((int)(0xFF000000 | (rgb & 0xFFFFFF)));
                    }
                    return defaut;
                case "grass":
                    return Herbe(Val.Reel(t, "temperature", 0.5), Val.Reel(t, "downfall", 1));
                case "potion":
                {
                    var pc = Json.Dico(comp, "minecraft:potion_contents");
                    string potion = pc != null ? Json.Texte(pc, "potion") : comp.TryGetValue("minecraft:potion_contents", out v) ? v as string : null;
                    if (pc != null && pc.ContainsKey("custom_color")) return unchecked((int)(0xFF000000 | (Val.Entier(pc, "custom_color") & 0xFFFFFF)));
                    if (potion != null)
                    {
                        string base_ = Regex.Replace(Val.Court(potion), "^(long|strong)_", "");
                        int c;
                        if (CouleursPotions.TryGetValue(base_, out c)) return unchecked((int)(0xFF000000 | (uint)c));
                    }
                    return defaut;
                }
                case "map_color":
                    if (comp.TryGetValue("minecraft:map_color", out v)) return unchecked((int)(0xFF000000 | ((long)Val.Reel(v) & 0xFFFFFF)));
                    return defaut;
                default:
                    return defaut;
            }
        }

        int Herbe(double temperature, double pluie)
        {
            if (herbe == null) herbe = Texture("colormap/grass", false) ?? new Bitmap(1, 1);
            if (herbe.Width < 256) return unchecked((int)0xFF7CBD6B);
            double t = Math.Max(0, Math.Min(1, temperature));
            double d = Math.Max(0, Math.Min(1, pluie)) * t;
            int x = (int)((1 - t) * 255), y = (int)((1 - d) * 255);
            return herbe.GetPixel(x, y).ToArgb();
        }

        // ------------------------------------------------ modèles

        Modele ChargerModele(string nom)
        {
            if (nom == null) return null;
            nom = Val.Court(nom);
            Modele m;
            if (modeles.TryGetValue(nom, out m)) return m;
            var chaine = new List<Dictionary<string, object>>();
            m = new Modele();
            string actuel = nom;
            for (int i = 0; i < 20 && actuel != null; i++)
            {
                actuel = Val.Court(actuel);
                if (actuel == "builtin/generated") { m.Plat = true; break; }
                var d = mc.LireJson("assets/minecraft/models/" + actuel + ".json");
                if (d == null) break;
                chaine.Add(d);
                actuel = Json.Texte(d, "parent");
            }
            bool lumiere = false, gui = false;
            foreach (var d in chaine)
            {
                if (m.Elements == null && d.ContainsKey("elements")) m.Elements = Val.Liste(d, "elements");
                if (!gui)
                {
                    var g = Json.Dico(Json.Dico(d, "display"), "gui");
                    if (g != null)
                    {
                        gui = true;
                        object v;
                        if (g.TryGetValue("rotation", out v)) m.Rotation = Trois(v, 0);
                        if (g.TryGetValue("translation", out v)) m.Translation = Trois(v, 0);
                        if (g.TryGetValue("scale", out v)) m.Echelle = Trois(v, 1);
                    }
                }
                if (!lumiere && d.ContainsKey("gui_light")) { lumiere = true; m.Face = Json.Texte(d, "gui_light") == "front"; }
            }
            for (int i = chaine.Count - 1; i >= 0; i--)
            {
                var t = Json.Dico(chaine[i], "textures");
                if (t == null) continue;
                foreach (var kv in t)
                {
                    // Texture simple, ou { "sprite": …, "force_translucent": true } (verre, vitres…).
                    string nomTex = kv.Value as string ?? Json.Texte(kv.Value as Dictionary<string, object>, "sprite");
                    if (nomTex != null) m.Textures[kv.Key] = nomTex;
                }
            }
            modeles[nom] = m;
            return m;
        }

        static double[] Trois(object v, double defaut)
        {
            var r = Val.Reels(v);
            return new[] { r.Length > 0 ? r[0] : defaut, r.Length > 1 ? r[1] : defaut, r.Length > 2 ? r[2] : defaut };
        }

        // Texture (première image si animée) en 32 bits ; null si absente.
        Bitmap Texture(string nom, bool premiereImage = true)
        {
            if (nom == null) return null;
            nom = Val.Court(nom);
            Bitmap b;
            if (textures.TryGetValue(nom, out b)) return b;
            string chemin = "assets/minecraft/textures/" + nom + ".png";
            byte[] o = mc.Lire(chemin);
            if (o != null)
            {
                using (var m = new MemoryStream(o))
                using (var lue = new Bitmap(m))
                {
                    int h = lue.Height;
                    if (premiereImage && lue.Height > lue.Width && mc.Existe(chemin + ".mcmeta")) h = lue.Width;
                    b = new Bitmap(lue.Width, h, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(lue, new Rectangle(0, 0, lue.Width, h), new Rectangle(0, 0, lue.Width, h), GraphicsUnit.Pixel);
                    }
                }
            }
            textures[nom] = b;
            return b;
        }

        // Morceau de texture découpé à part : la 3D ne déborde jamais sur la case voisine de la texture.
        Bitmap Morceau(string nom, Bitmap tex, int x, int y, int l, int h)
        {
            string cle = nom + "|" + x + "|" + y + "|" + l + "|" + h;
            Bitmap b;
            if (morceaux.TryGetValue(cle, out b)) return b;
            b = new Bitmap(l, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(tex, new Rectangle(0, 0, l, h), new Rectangle(x, y, l, h), GraphicsUnit.Pixel);
            }
            morceaux[cle] = b;
            return b;
        }

        // ------------------------------------------------ dessin

        Bitmap Dessiner(List<Partie> parties)
        {
            // Rendus à part (coffres, têtes…) : modèle refait ici, ou image à plat.
            var speciale = parties.FirstOrDefault(p => p.Special != null);
            if (speciale != null) return Special(speciale);

            var modeles3d = new List<KeyValuePair<Partie, Modele>>();
            Bitmap plat = null;
            foreach (var p in parties)
            {
                var m = ChargerModele(p.Modele);
                if (m == null) continue;
                if (m.Plat || m.Elements == null)
                {
                    if (plat == null && m.Plat) plat = Plat(m, p.Teintes);
                }
                else modeles3d.Add(new KeyValuePair<Partie, Modele>(p, m));
            }
            if (modeles3d.Count > 0)
            {
                if (plat != null) plat.Dispose();
                return Rendu3D(modeles3d);
            }
            return plat;
        }

        static ImageAttributes Attributs(int teinte, float lumiere)
        {
            float r = lumiere, v = lumiere, b = lumiere;
            if (teinte != -1 && (teinte & 0xFFFFFF) != 0xFFFFFF)
            {
                r *= ((teinte >> 16) & 255) / 255f;
                v *= ((teinte >> 8) & 255) / 255f;
                b *= (teinte & 255) / 255f;
            }
            var a = new ImageAttributes();
            a.SetColorMatrix(new ColorMatrix(new float[][]
            {
                new float[] { r, 0, 0, 0, 0 }, new float[] { 0, v, 0, 0, 0 }, new float[] { 0, 0, b, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 }, new float[] { 0, 0, 0, 0, 1 }
            }));
            a.SetWrapMode(WrapMode.TileFlipXY);
            return a;
        }

        // Objet à plat : ses couches (layer0, layer1…) l'une sur l'autre, chacune avec sa teinte.
        Bitmap Plat(Modele m, List<int> teintes)
        {
            var image = new Bitmap(Cote, Cote, PixelFormat.Format32bppArgb);
            bool rien = true;
            using (var g = Graphics.FromImage(image))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                for (int i = 0; i < 8; i++)
                {
                    string nom = m.Texture("layer" + i);
                    if (nom == null) break;
                    var tex = Texture(nom);
                    if (tex == null) continue;
                    using (var a = Attributs(i < teintes.Count ? teintes[i] : -1, 1f))
                        g.DrawImage(tex, new Rectangle(0, 0, Cote, Cote), 0, 0, tex.Width, tex.Height, GraphicsUnit.Pixel, a);
                    rien = false;
                }
            }
            if (rien) { image.Dispose(); return null; }
            return image;
        }

        // Une image posée à plat au milieu de l'icône (bannières, boucliers, rendus inconnus).
        Bitmap Image(Bitmap tex, Rectangle source, int largeur, int hauteur, int teinte = -1, Bitmap dessous = null, Rectangle? sourceDessous = null)
        {
            if (tex == null) return null;
            var image = new Bitmap(Cote, Cote, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(image))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                var dest = new Rectangle((Cote - largeur) / 2, (Cote - hauteur) / 2, largeur, hauteur);
                if (dessous != null)
                {
                    var s = sourceDessous ?? source;
                    g.DrawImage(dessous, dest, s.X, s.Y, s.Width, s.Height, GraphicsUnit.Pixel);
                }
                using (var a = Attributs(teinte, 1f))
                    g.DrawImage(tex, dest, source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel, a);
            }
            return image;
        }

        static readonly Dictionary<string, int> Teintures = new Dictionary<string, int>
        {
            { "white", 0xF9FFFE }, { "orange", 0xF9801D }, { "magenta", 0xC74EBD }, { "light_blue", 0x3AB3DA },
            { "yellow", 0xFED83D }, { "lime", 0x80C71F }, { "pink", 0xF38BAA }, { "gray", 0x474F52 },
            { "light_gray", 0x9D9D97 }, { "cyan", 0x169C9C }, { "purple", 0x8932B8 }, { "blue", 0x3C44AA },
            { "brown", 0x835432 }, { "green", 0x5E7C16 }, { "red", 0xB02E26 }, { "black", 0x1D1D21 }
        };

        Bitmap Special(Partie p)
        {
            string type = Val.Court(Json.Texte(p.Special, "type"));
            var base_ = ChargerModele(p.Modele) ?? new Modele();
            switch (type)
            {
                case "chest":
                {
                    string tex = "entity/chest/" + Val.Court(Json.Texte(p.Special, "texture") ?? "normal");
                    if (Texture(tex) == null) tex = "entity/chest/normal";
                    var m = new Modele { Rotation = base_.Rotation, Translation = base_.Translation, Echelle = base_.Echelle };
                    m.Textures["c"] = tex;
                    // Atlas 64×64 du coffre (UV en seizièmes de la texture) ; les côtés y sont tête en bas.
                    m.Elements = new List<object>
                    {
                        Element(new double[] { 1, 0, 1 }, new double[] { 15, 9, 15 }, "c",
                            "north", new[] { 3.5, 10.5, 7, 8.25 }, "east", new[] { 7, 10.5, 10.5, 8.25 },
                            "south", new[] { 10.5, 10.5, 14, 8.25 }, "west", new[] { 0, 10.5, 3.5, 8.25 }),
                        Element(new double[] { 1, 9, 1 }, new double[] { 15, 14, 15 }, "c",
                            "up", new[] { 7, 0, 10.5, 3.5 }, "north", new[] { 3.5, 4.75, 7, 3.5 }, "east", new[] { 7, 4.75, 10.5, 3.5 },
                            "south", new[] { 10.5, 4.75, 14, 3.5 }, "west", new[] { 0, 4.75, 3.5, 3.5 }),
                        Element(new double[] { 7, 7, 15 }, new double[] { 9, 11, 16 }, "c",
                            "up", new[] { 0.75, 0, 1.25, 0.25 }, "south", new[] { 1, 1.25, 1.5, 0.25 },
                            "east", new[] { 0.75, 1.25, 1, 0.25 }, "west", new[] { 0, 1.25, 0.25, 0.25 })
                    };
                    return Rendu3D(new List<KeyValuePair<Partie, Modele>> { new KeyValuePair<Partie, Modele>(new Partie(), m) });
                }
                case "shulker_box":
                {
                    string tex = "entity/shulker/" + Val.Court(Json.Texte(p.Special, "texture") ?? "shulker");
                    if (Texture(tex) == null) tex = "entity/shulker/shulker";
                    var m = new Modele { Rotation = base_.Rotation, Translation = base_.Translation, Echelle = base_.Echelle };
                    m.Textures["s"] = tex;
                    m.Elements = new List<object>
                    {
                        Element(new double[] { 0, 0, 0 }, new double[] { 16, 4, 16 }, "s",
                            "north", new[] { 4.0, 12, 8, 13 }, "east", new[] { 8.0, 12, 12, 13 },
                            "south", new[] { 12.0, 12, 16, 13 }, "west", new[] { 0.0, 12, 4, 13 }),
                        Element(new double[] { 0, 4, 0 }, new double[] { 16, 16, 16 }, "s",
                            "up", new[] { 4.0, 0, 8, 4 }, "north", new[] { 4.0, 4, 8, 7 }, "east", new[] { 8.0, 4, 12, 7 },
                            "south", new[] { 12.0, 4, 16, 7 }, "west", new[] { 0.0, 4, 4, 7 })
                    };
                    return Rendu3D(new List<KeyValuePair<Partie, Modele>> { new KeyValuePair<Partie, Modele>(new Partie(), m) });
                }
                case "head":
                case "player_head":
                {
                    string genre = type == "player_head" ? "player" : Json.Texte(p.Special, "kind") ?? "skeleton";
                    string tex = genre == "player" ? "entity/player/wide/steve"
                        : genre == "wither_skeleton" ? "entity/skeleton/wither_skeleton"
                        : genre == "skeleton" ? "entity/skeleton/skeleton"
                        : "entity/" + genre + "/" + genre;
                    var t = Texture(tex);
                    if (t == null) break;
                    var m = new Modele { Rotation = base_.Rotation, Translation = base_.Translation, Echelle = base_.Echelle };
                    m.Textures["t"] = tex;
                    m.Elements = new List<object> { Tete(t, 0, new double[] { 4, 0, 4 }, new double[] { 12, 8, 12 }) };
                    if (genre == "player") m.Elements.Add(Tete(t, 32, new double[] { 3.75, -0.25, 3.75 }, new double[] { 12.25, 8.25, 12.25 }));
                    return Rendu3D(new List<KeyValuePair<Partie, Modele>> { new KeyValuePair<Partie, Modele>(new Partie(), m) });
                }
                case "banner":
                {
                    int couleur;
                    if (!Teintures.TryGetValue(Json.Texte(p.Special, "color") ?? "white", out couleur)) couleur = 0xF9FFFE;
                    var source = new Rectangle(1, 1, 20, 40);
                    return Image(Texture("entity/banner/base"), source, 28, 56, unchecked((int)(0xFF000000 | (uint)couleur)), Texture("entity/banner/banner_base"));
                }
                case "shield":
                    return Image(Texture("entity/shield/shield_base_nopattern"), new Rectangle(1, 1, 12, 22), 33, 60);   // face avant, bord en fer compris
            }
            // Rendu inconnu ici : la texture « particle » du modèle, à plat.
            var particule = Texture(base_.Texture("particle"));
            return particule == null ? null : Image(particule, new Rectangle(0, 0, particule.Width, particule.Height), 48, 48);
        }

        // Tête de mob ou de joueur : boîte 8×8×8, visage vers l'avant (sud).
        Dictionary<string, object> Tete(Bitmap t, int decalage, double[] de, double[] a)
        {
            double u = 16.0 / t.Width, v = 16.0 / t.Height;
            Func<int, int, int, int, double[]> r = (x, y, l, h) => new[] { (x + decalage) * u, y * v, (x + decalage + l) * u, (y + h) * v };
            return Element(de, a, "t", "up", r(8, 0, 8, 8), "south", r(8, 8, 8, 8), "west", r(0, 8, 8, 8),
                "east", r(16, 8, 8, 8), "north", r(24, 8, 8, 8));
        }

        static Dictionary<string, object> Element(double[] de, double[] a, string texture, params object[] faces)
        {
            var f = new Dictionary<string, object>();
            for (int i = 0; i + 1 < faces.Length; i += 2)
                f[(string)faces[i]] = new Dictionary<string, object> { { "uv", faces[i + 1] }, { "texture", "#" + texture } };
            return new Dictionary<string, object> { { "from", de }, { "to", a }, { "faces", f } };
        }

        class Face
        {
            public PointF[] P;      // haut-gauche, haut-droite, bas-gauche de la texture, à l'écran
            public double Z;
            public Bitmap Tex;
            public float Lumiere;
            public int Teinte;
        }

        // Rendu 3D façon inventaire : projection orthographique avec la vue « gui » du modèle,
        // faces triées de la plus lointaine à la plus proche, ombrées selon leur orientation.
        Bitmap Rendu3D(List<KeyValuePair<Partie, Modele>> parties)
        {
            int c = Cote * Sur;
            var faces = new List<Face>();
            foreach (var kv in parties)
            {
                var partie = kv.Key;
                var m = kv.Value;
                foreach (var e in m.Elements.OfType<Dictionary<string, object>>())
                {
                    double[] de = Trois(Valeur(e, "from"), 0), a = Trois(Valeur(e, "to"), 16);
                    bool ombre = !e.ContainsKey("shade") || Json.Vrai(e, "shade");
                    var rot = Json.Dico(e, "rotation");
                    var fs = Json.Dico(e, "faces");
                    if (fs == null) continue;
                    foreach (var f in fs)
                    {
                        var face = f.Value as Dictionary<string, object>;
                        if (face == null) continue;
                        double[] uvDefaut;
                        var coins = Coins(f.Key, de, a, out uvDefaut);
                        if (coins == null) continue;
                        // Coins vus de la caméra (x à droite, y en haut, z vers nous).
                        var vus = new double[4][];
                        for (int i = 0; i < 4; i++) vus[i] = Transformer(coins[i], rot, partie.Matrice, m);
                        double[] u1 = Moins(vus[3], vus[0]), u2 = Moins(vus[1], vus[0]);
                        double[] normale = Vectoriel(u1, u2);
                        double longueur = Math.Sqrt(normale[0] * normale[0] + normale[1] * normale[1] + normale[2] * normale[2]);
                        if (longueur < 1e-9 || normale[2] / longueur <= 1e-6) continue;   // face vue de dos
                        for (int i = 0; i < 3; i++) normale[i] /= longueur;

                        string nomTex = m.Texture(Json.Texte(face, "texture"));
                        var tex = Texture(nomTex);
                        if (tex == null) continue;
                        double[] uv = face.ContainsKey("uv") ? Val.Reels(face["uv"]) : uvDefaut;
                        if (uv.Length < 4) uv = uvDefaut;
                        int tour = ((int)Val.Entier(face, "rotation") / 90 % 4 + 4) % 4;
                        // UV de chaque coin (haut-gauche, haut-droite, bas-droite, bas-gauche), tournés.
                        var base_ = new[] { new[] { uv[0], uv[1] }, new[] { uv[2], uv[1] }, new[] { uv[2], uv[3] }, new[] { uv[0], uv[3] } };
                        var uvs = new double[4][];
                        for (int i = 0; i < 4; i++) uvs[i] = base_[(i + 4 - tour) % 4];
                        double umin = Math.Min(uv[0], uv[2]), umax = Math.Max(uv[0], uv[2]);
                        double vmin = Math.Min(uv[1], uv[3]), vmax = Math.Max(uv[1], uv[3]);
                        int iA = Coin(uvs, umin, vmin), iB = Coin(uvs, umax, vmin), iC = Coin(uvs, umin, vmax);
                        if (iA < 0 || iB < 0 || iC < 0 || iA == iB || iA == iC || iB == iC) continue;

                        double kx = tex.Width / 16.0, ky = tex.Height / 16.0;
                        int x0 = (int)Math.Floor(umin * kx + 1e-6), y0 = (int)Math.Floor(vmin * ky + 1e-6);
                        int x1 = Math.Max(x0 + 1, (int)Math.Ceiling(umax * kx - 1e-6)), y1 = Math.Max(y0 + 1, (int)Math.Ceiling(vmax * ky - 1e-6));
                        x0 = Math.Max(0, Math.Min(tex.Width - 1, x0));
                        y0 = Math.Max(0, Math.Min(tex.Height - 1, y0));
                        x1 = Math.Min(tex.Width, x1);
                        y1 = Math.Min(tex.Height, y1);
                        if (x1 <= x0 || y1 <= y0) continue;

                        Func<double[], PointF> ecran = q => new PointF((float)(c / 2.0 + q[0] * c), (float)(c / 2.0 - q[1] * c));
                        PointF pa = ecran(vus[iA]), pb = ecran(vus[iB]), pc = ecran(vus[iC]);
                        Elargir(ref pa, ref pb, ref pc, 0.6f);
                        int tint = (int)Val.Entier(face, "tintindex", -1);
                        faces.Add(new Face
                        {
                            P = new[] { pa, pb, pc },
                            Z = (vus[0][2] + vus[1][2] + vus[2][2] + vus[3][2]) / 4,
                            Tex = Morceau(nomTex, tex, x0, y0, x1 - x0, y1 - y0),
                            Lumiere = m.Face || !ombre ? 1f : (float)Math.Max(0.45, Math.Min(1.0, 0.787 - 0.1414 * normale[0] + 0.246 * normale[1])),
                            Teinte = tint >= 0 && tint < partie.Teintes.Count ? partie.Teintes[tint] : -1
                        });
                    }
                }
            }
            if (faces.Count == 0) return null;
            using (var grand = new Bitmap(c, c, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(grand))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    foreach (var f in faces.OrderBy(x => x.Z))
                        using (var a = Attributs(f.Teinte, f.Lumiere))
                            g.DrawImage(f.Tex, f.P, new RectangleF(0, 0, f.Tex.Width, f.Tex.Height), GraphicsUnit.Pixel, a);
                }
                var image = new Bitmap(Cote, Cote, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(image))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(grand, new Rectangle(0, 0, Cote, Cote));
                }
                return image;
            }
        }

        static object Valeur(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? v : null;
        }

        static int Coin(double[][] uvs, double u, double v)
        {
            for (int i = 0; i < 4; i++)
                if (Math.Abs(uvs[i][0] - u) < 1e-6 && Math.Abs(uvs[i][1] - v) < 1e-6) return i;
            return -1;
        }

        // Agrandit un peu le parallélogramme : pas de fente entre deux faces voisines.
        static void Elargir(ref PointF a, ref PointF b, ref PointF c, float marge)
        {
            float ux = b.X - a.X, uy = b.Y - a.Y, vx = c.X - a.X, vy = c.Y - a.Y;
            float lu = (float)Math.Sqrt(ux * ux + uy * uy), lv = (float)Math.Sqrt(vx * vx + vy * vy);
            if (lu < 1e-3f || lv < 1e-3f) return;
            ux *= marge / lu; uy *= marge / lu; vx *= marge / lv; vy *= marge / lv;
            a = new PointF(a.X - ux - vx, a.Y - uy - vy);
            b = new PointF(b.X + ux - vx, b.Y + uy - vy);
            c = new PointF(c.X - ux + vx, c.Y - uy + vy);
        }

        // Coins d'une face vue de l'extérieur (haut-gauche, haut-droite, bas-droite, bas-gauche)
        // et ses UV par défaut, comme le jeu.
        static double[][] Coins(string dir, double[] a, double[] b, out double[] uv)
        {
            double x1 = a[0], y1 = a[1], z1 = a[2], x2 = b[0], y2 = b[1], z2 = b[2];
            switch (dir)
            {
                case "up":
                    uv = new[] { x1, z1, x2, z2 };
                    return new[] { new[] { x1, y2, z1 }, new[] { x2, y2, z1 }, new[] { x2, y2, z2 }, new[] { x1, y2, z2 } };
                case "down":
                    uv = new[] { x1, 16 - z2, x2, 16 - z1 };
                    return new[] { new[] { x1, y1, z2 }, new[] { x2, y1, z2 }, new[] { x2, y1, z1 }, new[] { x1, y1, z1 } };
                case "north":
                    uv = new[] { 16 - x2, 16 - y2, 16 - x1, 16 - y1 };
                    return new[] { new[] { x2, y2, z1 }, new[] { x1, y2, z1 }, new[] { x1, y1, z1 }, new[] { x2, y1, z1 } };
                case "south":
                    uv = new[] { x1, 16 - y2, x2, 16 - y1 };
                    return new[] { new[] { x1, y2, z2 }, new[] { x2, y2, z2 }, new[] { x2, y1, z2 }, new[] { x1, y1, z2 } };
                case "west":
                    uv = new[] { z1, 16 - y2, z2, 16 - y1 };
                    return new[] { new[] { x1, y2, z1 }, new[] { x1, y2, z2 }, new[] { x1, y1, z2 }, new[] { x1, y1, z1 } };
                case "east":
                    uv = new[] { 16 - z2, 16 - y2, 16 - z1, 16 - y1 };
                    return new[] { new[] { x2, y2, z2 }, new[] { x2, y2, z1 }, new[] { x2, y1, z1 }, new[] { x2, y1, z2 } };
            }
            uv = null;
            return null;
        }

        // Point du modèle (seizièmes de bloc) → vue de la caméra (bloc = 1, centre en 0).
        static double[] Transformer(double[] p, Dictionary<string, object> rotation, double[] matrice, Modele m)
        {
            var q = (double[])p.Clone();
            if (rotation != null)
            {
                var o = Trois(Valeur(rotation, "origin"), 8);
                for (int i = 0; i < 3; i++) q[i] -= o[i];
                string axe = Json.Texte(rotation, "axis");
                if (axe != null) q = Tourner(q, axe, Val.Reel(rotation, "angle"), Json.Vrai(rotation, "rescale"));
                else
                {
                    if (rotation.ContainsKey("x")) q = Tourner(q, "x", Val.Reel(rotation, "x"), false);
                    if (rotation.ContainsKey("y")) q = Tourner(q, "y", Val.Reel(rotation, "y"), false);
                    if (rotation.ContainsKey("z")) q = Tourner(q, "z", Val.Reel(rotation, "z"), false);
                }
                for (int i = 0; i < 3; i++) q[i] += o[i];
            }
            for (int i = 0; i < 3; i++) q[i] /= 16;
            if (matrice != null) q = Appliquer(matrice, q);
            for (int i = 0; i < 3; i++) q[i] = (q[i] - 0.5) * Math.Max(-4, Math.Min(4, m.Echelle[i]));
            // Vue « gui » : rotation X·Y·Z (degrés), puis translation en seizièmes.
            q = Tourner(q, "z", m.Rotation[2], false);
            q = Tourner(q, "y", m.Rotation[1], false);
            q = Tourner(q, "x", m.Rotation[0], false);
            for (int i = 0; i < 3; i++) q[i] += Math.Max(-80, Math.Min(80, m.Translation[i])) / 16;
            return q;
        }

        static double[] Tourner(double[] q, string axe, double degres, bool reechelle)
        {
            if (Math.Abs(degres) < 1e-9) return q;
            double a = degres * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            double x = q[0], y = q[1], z = q[2];
            double k = reechelle && Math.Abs(cos) > 1e-6 ? 1 / Math.Abs(cos) : 1;
            switch (axe)
            {
                case "x": return new[] { x * k, y * cos - z * sin, y * sin + z * cos };
                case "y": return new[] { x * cos + z * sin, y * k, -x * sin + z * cos };
                case "z": return new[] { x * cos - y * sin, x * sin + y * cos, z * k };
            }
            return q;
        }

        static double[] Moins(double[] a, double[] b) { return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }

        static double[] Vectoriel(double[] a, double[] b)
        {
            return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }

        // ------------------------------------------------ transformations des parties (matrices 4×4 en lignes)

        static double[] Transformation(object t)
        {
            var liste = Val.Reels(t);
            if (liste.Length == 16) return liste;
            var d = t as Dictionary<string, object>;
            if (d == null) return null;
            var tr = Trois(Valeur(d, "translation"), 0);
            var ech = Trois(Valeur(d, "scale"), 1);
            var m = Translation(tr);
            m = Produit(m, Quaternion(Valeur(d, "left_rotation")));
            m = Produit(m, new double[] { ech[0], 0, 0, 0, 0, ech[1], 0, 0, 0, 0, ech[2], 0, 0, 0, 0, 1 });
            m = Produit(m, Quaternion(Valeur(d, "right_rotation")));
            return m;
        }

        static double[] Translation(double[] t)
        {
            return new double[] { 1, 0, 0, t[0], 0, 1, 0, t[1], 0, 0, 1, t[2], 0, 0, 0, 1 };
        }

        static double[] Quaternion(object v)
        {
            var q = Val.Reels(v);
            if (q.Length != 4) return null;
            double x = q[0], y = q[1], z = q[2], w = q[3];
            return new double[]
            {
                1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), 0,
                2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w), 0,
                2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y), 0,
                0, 0, 0, 1
            };
        }

        static double[] Produit(double[] a, double[] b)
        {
            if (a == null) return b;
            if (b == null) return a;
            var r = new double[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    double s = 0;
                    for (int k = 0; k < 4; k++) s += a[i * 4 + k] * b[k * 4 + j];
                    r[i * 4 + j] = s;
                }
            return r;
        }

        static double[] Appliquer(double[] m, double[] p)
        {
            return new[]
            {
                m[0] * p[0] + m[1] * p[1] + m[2] * p[2] + m[3],
                m[4] * p[0] + m[5] * p[1] + m[6] * p[2] + m[7],
                m[8] * p[0] + m[9] * p[1] + m[10] * p[2] + m[11]
            };
        }
    }

    // ---------------------------------------------------------------- skins

    // Tête (8×8) et corps de face (16×32) de chaque joueur, agrandis 8 fois, dans app\cache\skins.
    // La skin est demandée à Mojang (Java) ou à GeyserMC (Bedrock, d'après le XUID que Floodgate
    // met dans l'UUID), une fois par jour au plus ; à défaut, Steve.
    static class Skins
    {
        public const string Version = "1";
        const int K = 8;
        static readonly Dictionary<string, DateTime> essais = new Dictionary<string, DateTime>();   // pas de nouvel essai avant une heure

        public static string[] Pour(string uuid, bool bedrock, Minecraft mc)
        {
            string dossier = Path.Combine(Chemins.Cache, "skins");
            string brute = Path.Combine(dossier, uuid + ".png");
            string tete = Path.Combine(dossier, uuid + "-tete-" + Version + ".png"), corps = Path.Combine(dossier, uuid + "-corps-" + Version + ".png");
            string fine = Path.Combine(dossier, uuid + ".fine");
            bool aJour = File.Exists(brute) && (DateTime.Now - File.GetLastWriteTime(brute)).TotalHours < 24;
            DateTime essai;
            lock (essais)
            {
                if (!aJour && essais.TryGetValue(uuid, out essai) && (DateTime.Now - essai).TotalHours < 1) aJour = true;
                if (!aJour) essais[uuid] = DateTime.Now;
            }
            if (!aJour)
            {
                try
                {
                    bool mince;
                    byte[] skin = Telecharger(uuid, bedrock, out mince);
                    if (skin != null)
                    {
                        Directory.CreateDirectory(dossier);
                        File.WriteAllBytes(brute + ".tmp", skin);
                        if (File.Exists(brute)) File.Delete(brute);
                        File.Move(brute + ".tmp", brute);
                        if (mince) File.WriteAllText(fine, "");
                        else if (File.Exists(fine)) File.Delete(fine);
                        if (File.Exists(tete)) File.Delete(tete);
                        if (File.Exists(corps)) File.Delete(corps);
                    }
                    else if (File.Exists(brute)) File.SetLastWriteTime(brute, DateTime.Now);
                }
                catch { }
            }
            string v = "?v=" + (File.Exists(brute) ? File.GetLastWriteTimeUtc(brute).Ticks.ToString() : "0");
            if (File.Exists(tete) && File.Exists(corps))
                return new[] { "skins/" + Path.GetFileName(tete) + v, "skins/" + Path.GetFileName(corps) + v };
            try
            {
                Bitmap source = null;
                if (File.Exists(brute))
                    using (var lue = new Bitmap(brute)) source = new Bitmap(lue);
                else if (mc != null)
                {
                    byte[] steve = mc.Lire("assets/minecraft/textures/entity/player/wide/steve.png");
                    if (steve != null) using (var m = new MemoryStream(steve)) using (var lue = new Bitmap(m)) source = new Bitmap(lue);
                }
                if (source == null) return new string[] { null, null };
                using (source)
                {
                    Directory.CreateDirectory(dossier);
                    using (var b = Tete(source)) b.Save(tete, ImageFormat.Png);
                    using (var b = Corps(source, File.Exists(fine))) b.Save(corps, ImageFormat.Png);
                }
                return new[] { "skins/" + Path.GetFileName(tete) + v, "skins/" + Path.GetFileName(corps) + v };
            }
            catch { return new string[] { null, null }; }
        }

        static byte[] Telecharger(string uuid, bool bedrock, out bool mince)
        {
            mince = false;
            string adresse = null;
            if (bedrock)
            {
                // Floodgate : UUID 00000000-0000-0000-xxxx-xxxxxxxxxxxx, le XUID dans les 64 bits du bas.
                long xuid = long.Parse(uuid.Replace("-", "").Substring(16), NumberStyles.HexNumber);
                var d = LireJson("https://api.geysermc.org/v2/skin/" + xuid);
                string texture = Json.Texte(d, "texture_id");
                if (string.IsNullOrEmpty(texture)) return null;
                adresse = "https://textures.minecraft.net/texture/" + texture;
                mince = d.ContainsKey("is_steve") && !Json.Vrai(d, "is_steve");
            }
            else
            {
                var d = LireJson("https://sessionserver.mojang.com/session/minecraft/profile/" + uuid.Replace("-", ""));
                foreach (var p in Val.Liste(d, "properties").OfType<Dictionary<string, object>>())
                {
                    if (Json.Texte(p, "name") != "textures") continue;
                    var t = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(Json.Texte(p, "value")))) as Dictionary<string, object>;
                    var skin = Json.Dico(Json.Dico(t, "textures"), "SKIN");
                    adresse = Json.Texte(skin, "url");
                    mince = Json.Texte(Json.Dico(skin, "metadata"), "model") == "slim";
                }
                if (adresse == null) return null;
                adresse = adresse.Replace("http://", "https://");
            }
            if (!adresse.StartsWith("https://textures.minecraft.net/")) return null;
            var req = (HttpWebRequest)WebRequest.Create(adresse);
            req.UserAgent = "ServeurMinecraft-appli (survie-gifi)";
            req.Timeout = 10000;
            using (var rep = req.GetResponse())
            using (var flux = rep.GetResponseStream())
            using (var m = new MemoryStream())
            {
                flux.CopyTo(m);
                return m.ToArray();
            }
        }

        static Dictionary<string, object> LireJson(string adresse)
        {
            var req = (HttpWebRequest)WebRequest.Create(adresse);
            req.UserAgent = "ServeurMinecraft-appli (survie-gifi)";
            req.Timeout = 10000;
            using (var rep = req.GetResponse())
            using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                return Json.Serialiseur.DeserializeObject(lecteur.ReadToEnd()) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        static Bitmap Tete(Bitmap s)
        {
            var b = new Bitmap(8 * K, 8 * K, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Preparer(g);
                Coller(g, s, 8, 8, 8, 8, 0, 0, false);
                Coller(g, s, 40, 8, 8, 8, 0, 0, false);
            }
            return b;
        }

        // Corps de face : tête, torse, bras et jambes, avec la seconde couche de la skin (veste, manches…).
        static Bitmap Corps(Bitmap s, bool mince)
        {
            bool ancienne = s.Height < 64;   // skin 64×32 : bras et jambe gauches = droits en miroir
            int bras = mince ? 3 : 4;
            var b = new Bitmap(16 * K, 32 * K, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                Preparer(g);
                Coller(g, s, 8, 8, 8, 8, 4, 0, false);                       // tête
                Coller(g, s, 20, 20, 8, 12, 4, 8, false);                    // torse
                Coller(g, s, 44, 20, bras, 12, 4 - bras, 8, false);          // bras droit (à gauche à l'écran)
                Coller(g, s, 4, 20, 4, 12, 4, 20, false);                    // jambe droite
                if (ancienne)
                {
                    Coller(g, s, 44, 20, bras, 12, 12, 8, true);
                    Coller(g, s, 4, 20, 4, 12, 8, 20, true);
                }
                else
                {
                    Coller(g, s, 36, 52, bras, 12, 12, 8, false);            // bras gauche
                    Coller(g, s, 20, 52, 4, 12, 8, 20, false);               // jambe gauche
                    Coller(g, s, 20, 36, 8, 12, 4, 8, false);                // veste
                    Coller(g, s, 44, 36, bras, 12, 4 - bras, 8, false);      // manches
                    Coller(g, s, 52, 52, bras, 12, 12, 8, false);
                    Coller(g, s, 4, 36, 4, 12, 4, 20, false);                // pantalon
                    Coller(g, s, 4, 52, 4, 12, 8, 20, false);
                }
                Coller(g, s, 40, 8, 8, 8, 4, 0, false);                      // chapeau
            }
            return b;
        }

        static void Preparer(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        static void Coller(Graphics g, Bitmap s, int x, int y, int l, int h, int dx, int dy, bool miroir)
        {
            if (x + l > s.Width || y + h > s.Height) return;
            var dest = miroir ? new Rectangle((dx + l) * K, dy * K, -l * K, h * K) : new Rectangle(dx * K, dy * K, l * K, h * K);
            g.DrawImage(s, dest, x, y, l, h, GraphicsUnit.Pixel);
        }
    }

    // ---------------------------------------------------------------- fiches des joueurs

    static class FichesJoueurs
    {
        static readonly Regex Uuid = new Regex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

        // Les fichiers des joueurs du serveur : dans son dossier sur ce PC (manifeste null), ou
        // dans une génération du cloud (gardés dans app\cache\joueurs\<id> d'après leur sha256).
        public static Dictionary<string, object> Lire(ServeurLocal ici, Arbre arbre, Manifeste m, Action<string, long, long> progression)
        {
            string racine = ici.Dossier;
            string cache = Path.Combine(Chemins.Cache, "joueurs", ici.Id);
            List<string> chemins;
            Func<string, byte[]> lire;
            var utilises = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (m == null)
            {
                chemins = new List<string>();
                if (Directory.Exists(racine))
                {
                    foreach (var dossierMonde in Directory.GetDirectories(racine))
                    {
                        string nom = Path.GetFileName(dossierMonde);
                        if (!File.Exists(Path.Combine(dossierMonde, "level.dat"))) continue;
                        chemins.Add(nom + "/level.dat");
                        foreach (var sous in new[] { "players/data", "players/stats", "players/advancements", "playerdata", "stats", "advancements" })
                        {
                            string d = Path.Combine(dossierMonde, sous.Replace('/', '\\'));
                            if (Directory.Exists(d)) chemins.AddRange(Directory.GetFiles(d).Select(f => nom + "/" + sous + "/" + Path.GetFileName(f)));
                        }
                    }
                    if (File.Exists(Path.Combine(racine, "usercache.json"))) chemins.Add("usercache.json");
                }
                lire = rel =>
                {
                    try
                    {
                        using (var flux = new FileStream(Path.Combine(racine, rel.Replace('/', '\\')), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var mem = new MemoryStream())
                        {
                            flux.CopyTo(mem);
                            return mem.ToArray();
                        }
                    }
                    catch { return null; }
                };
            }
            else
            {
                chemins = m.Fichiers.Keys.ToList();
                lire = LecteurCloud(m, arbre, cache, utilises);
            }

            // Le dossier du monde : celui qui a des joueurs (« world » d'habitude).
            var mondes = chemins.Where(c => c.EndsWith("/level.dat") && c.Count(x => x == '/') == 1).Select(c => c.Substring(0, c.IndexOf('/'))).ToList();
            string monde = mondes.OrderByDescending(x => chemins.Any(c => c.StartsWith(x + "/players/") || c.StartsWith(x + "/playerdata/")))
                .ThenByDescending(x => x == "world").FirstOrDefault();
            var resultat = new Dictionary<string, object>();
            var fiches = new List<object>();
            resultat["joueurs"] = fiches;
            if (monde == null) return resultat;

            Func<string, string, string> chemin = (nouveau, ancien) =>
                chemins.Contains(monde + "/" + nouveau) ? monde + "/" + nouveau : chemins.Contains(monde + "/" + ancien) ? monde + "/" + ancien : null;
            var donnees = chemins.Where(c => c.StartsWith(monde + "/players/data/") || c.StartsWith(monde + "/playerdata/"))
                .Where(c => c.EndsWith(".dat")).Select(c => Path.GetFileNameWithoutExtension(c.Substring(c.LastIndexOf('/') + 1)))
                .Where(u => Uuid.IsMatch(u) && u != "00000000-0000-0000-0000-000000000000").Distinct().ToList();

            // Version du monde : celle des ressources (noms, icônes, progrès).
            string version = null;
            try
            {
                var niveau = Nbt.Lire(lire(monde + "/level.dat"));
                version = Json.Texte(Json.Dico(Json.Dico(niveau, "Data"), "Version"), "Name");
            }
            catch { }
            resultat["version"] = version;
            Minecraft mc = null;
            try { mc = Minecraft.Charger(version, progression); }
            catch (Exception ex) { resultat["sansRessources"] = ex.Message; }
            progression("Lecture des fichiers des joueurs…", 0, 0);
            if (mc != null)
            {
                resultat["ressources"] = mc.Url;
                resultat["gui"] = mc.PreparerGui();
            }

            var noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (chemins.Contains("usercache.json"))
            {
                try
                {
                    var liste = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(lire("usercache.json")));
                    foreach (var e in Val.Liste(liste).OfType<Dictionary<string, object>>())
                        if (Json.Texte(e, "uuid") != null && Json.Texte(e, "name") != null) noms[Json.Texte(e, "uuid")] = Json.Texte(e, "name");
                }
                catch { }
            }

            var objets = new Objets(mc);
            foreach (var uuid in donnees)
            {
                try
                {
                    string fichier = chemin("players/data/" + uuid + ".dat", "playerdata/" + uuid + ".dat");
                    var nbt = Nbt.Lire(lire(fichier));
                    string nom = Json.Texte(Json.Dico(nbt, "bukkit"), "lastKnownName");
                    if (nom == null) noms.TryGetValue(uuid, out nom);
                    if (nom == null) continue;   // fichier sans joueur (créé par un plugin)
                    var fiche = Fiche(uuid, nom, nbt, objets);
                    string stats = chemin("players/stats/" + uuid + ".json", "stats/" + uuid + ".json");
                    if (stats != null) fiche["stats"] = Statistiques(lire(stats), objets);
                    string progres = chemin("players/advancements/" + uuid + ".json", "advancements/" + uuid + ".json");
                    if (progres != null && mc != null) fiche["progres"] = ProgresJoueur(lire(progres), mc);
                    var images = Skins.Pour(uuid, (bool)fiche["bedrock"], mc);
                    fiche["tete"] = images[0];
                    fiche["corps"] = images[1];
                    fiches.Add(fiche);
                }
                catch { }
            }
            if (mc != null) resultat["progresDefs"] = DefinitionsProgres(mc, objets);
            if (m != null) Menage(cache, utilises);
            return resultat;
        }

        // Un fichier d'une génération du cloud (null : absent), gardé dans « cache » d'après son
        // sha256 ; « utilises » note ceux qui servent encore. Aussi pour Sons of the Forest (FichesSotf).
        public static Func<string, byte[]> LecteurCloud(Manifeste m, Arbre arbre, string cache, HashSet<string> utilises)
        {
            return rel =>
            {
                Fichier f;
                if (!m.Fichiers.TryGetValue(rel, out f) || f.H == null || !Regex.IsMatch(f.H, "^[0-9a-f]{64}$")) return null;
                utilises.Add(f.H);
                // Même fichier sur ce PC (monde déjà synchronisé) : pas besoin de le télécharger.
                try
                {
                    if (arbre != null && arbre.Inclus(rel) && arbre.Empreinte(rel) == f.H)
                        return File.ReadAllBytes(arbre.Chemin(rel));
                }
                catch { }
                string fichier = Path.Combine(cache, f.H);
                if (!File.Exists(fichier)) Nuage.RecupererObjet(f.H, fichier, null);
                return File.ReadAllBytes(fichier);
            };
        }

        // Fichiers du cloud qui ne servent plus : on fait le ménage.
        public static void Menage(string cache, HashSet<string> utilises)
        {
            if (!Directory.Exists(cache)) return;
            foreach (var f in Directory.GetFiles(cache))
                if (!utilises.Contains(Path.GetFileName(f)))
                {
                    try { File.Delete(f); }
                    catch { }
                }
        }

        static Dictionary<string, object> Fiche(string uuid, string nom, Dictionary<string, object> nbt, Objets objets)
        {
            var bukkit = Json.Dico(nbt, "bukkit");
            var paper = Json.Dico(nbt, "Paper");
            long derniere = Math.Max(Val.Entier(bukkit, "lastPlayed"), Val.Entier(paper, "LastSeen"));
            double vieMax = 20;
            foreach (var a in Val.Liste(nbt, "attributes").OfType<Dictionary<string, object>>())
                if (Val.Court(Json.Texte(a, "id") ?? Json.Texte(a, "Name")) == "max_health" || Json.Texte(a, "Name") == "generic.max_health")
                    vieMax = Val.Reel(a, "base", Val.Reel(a, "Base", 20));

            // Inventaire : cases 0 à 35 ; armure et seconde main dans « equipment » (ou cases 100-103 et -106 avant 1.21.5).
            var inventaire = new List<object>();
            var equipement = new Dictionary<string, object>();
            foreach (var p in Val.Liste(nbt, "Inventory").OfType<Dictionary<string, object>>())
            {
                int slot = (int)Val.Entier(p, "Slot", -1);
                var o = objets.Decrire(p);
                if (o == null) continue;
                string ancien = slot == 100 ? "feet" : slot == 101 ? "legs" : slot == 102 ? "chest" : slot == 103 ? "head" : slot == -106 ? "offhand" : null;
                if (ancien != null) equipement[ancien] = o;
                else if (slot >= 0 && slot < 36) { o["slot"] = slot; inventaire.Add(o); }
            }
            foreach (var kv in Json.Dico(nbt, "equipment") ?? new Dictionary<string, object>())
            {
                var o = objets.Decrire(kv.Value as Dictionary<string, object>);
                if (o != null) equipement[kv.Key] = o;
            }
            // Le coffre de l'Ender reste privé : son contenu (« EnderItems ») n'est pas lu.
            int armure = 0;
            foreach (var cle in new[] { "head", "chest", "legs", "feet" })
                if (equipement.ContainsKey(cle)) armure += Objets.PointsArmure(Json.Texte((Dictionary<string, object>)equipement[cle], "id"));

            var effets = new List<object>();
            foreach (var e in Val.Liste(nbt, "active_effects").OfType<Dictionary<string, object>>())
            {
                string id = Json.Texte(e, "id");
                effets.Add(new Dictionary<string, object>
                {
                    { "nom", objets.Traduire("effect." + (Val.Complet(id) ?? "").Replace(':', '.')) ?? Val.Court(id) },
                    { "niveau", Val.Entier(e, "amplifier") + 1 }, { "duree", Val.Entier(e, "duration") }
                });
            }

            var fiche = new Dictionary<string, object>
            {
                { "uuid", uuid }, { "nom", nom }, { "bedrock", uuid.StartsWith("00000000-0000-0000-") || nom.StartsWith(".") },
                { "premiere", Val.Entier(bukkit, "firstPlayed") }, { "derniere", derniere },
                { "mode", Val.Entier(nbt, "playerGameType") },
                { "vie", Math.Round(Val.Reel(nbt, "Health", 20), 1) }, { "vieMax", vieMax }, { "absorption", Val.Reel(nbt, "AbsorptionAmount") },
                { "faim", Val.Entier(nbt, "foodLevel", 20) }, { "saturation", Math.Round(Val.Reel(nbt, "foodSaturationLevel"), 1) },
                { "niveau", Val.Entier(nbt, "XpLevel") }, { "xp", Val.Reel(nbt, "XpP") },
                { "armure", armure },
                { "dimension", Json.Texte(nbt, "Dimension") }, { "pos", Val.Reels(Valeur(nbt, "Pos")).Select(x => (object)Math.Floor(x)).ToArray() },
                { "selection", Val.Entier(nbt, "SelectedItemSlot") },
                { "inventaire", inventaire }, { "equipement", equipement }, { "effets", effets }
            };
            var mort = Json.Dico(nbt, "LastDeathLocation");
            if (mort != null) fiche["mort"] = new Dictionary<string, object> { { "dimension", Json.Texte(mort, "dimension") }, { "pos", Val.Reels(Valeur(mort, "pos")) } };
            var lit = Json.Dico(nbt, "respawn");
            if (lit != null) fiche["lit"] = new Dictionary<string, object> { { "dimension", Json.Texte(lit, "dimension") }, { "pos", Val.Reels(Valeur(lit, "pos")) } };
            else if (nbt.ContainsKey("SpawnX"))
                fiche["lit"] = new Dictionary<string, object>
                {
                    { "dimension", Json.Texte(nbt, "SpawnDimension") ?? "minecraft:overworld" },
                    { "pos", new double[] { Val.Entier(nbt, "SpawnX"), Val.Entier(nbt, "SpawnY"), Val.Entier(nbt, "SpawnZ") } }
                };
            return fiche;
        }

        static object Valeur(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? v : null;
        }

        // Statistiques : les compteurs « custom » tels quels, des totaux, et les classements
        // (blocs minés, créatures tuées…) avec noms et icônes.
        static Dictionary<string, object> Statistiques(byte[] octets, Objets objets)
        {
            var d = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)) as Dictionary<string, object>;
            var stats = Json.Dico(d, "stats") ?? new Dictionary<string, object>();
            Func<string, Dictionary<string, long>> groupe = cle =>
            {
                var r = new Dictionary<string, long>();
                foreach (var kv in Json.Dico(stats, "minecraft:" + cle) ?? new Dictionary<string, object>())
                {
                    long n = (long)Val.Reel(kv.Value);
                    if (n > 0) r[kv.Key] = n;
                }
                return r;
            };
            var custom = new Dictionary<string, object>();
            foreach (var kv in groupe("custom")) custom[Val.Court(kv.Key)] = kv.Value;
            var mines = groupe("mined");
            var fabriques = groupe("crafted");
            var utilises = groupe("used");
            var casses = groupe("broken");
            var tues = groupe("killed");
            var tuePar = groupe("killed_by");
            var ramasses = groupe("picked_up");
            Func<Dictionary<string, long>, int, bool, List<object>> classement = (g, n, creature) => g.OrderByDescending(kv => kv.Value).Take(n)
                .Select(kv => (object)new Dictionary<string, object>
                {
                    { "id", kv.Key }, { "n", kv.Value },
                    { "nom", creature ? objets.NomCreature(kv.Key) : objets.NomObjet(kv.Key, null) },
                    { "icone", creature ? objets.Icone(kv.Key + "_spawn_egg") : objets.Icone(kv.Key) }
                }).ToList();
            return new Dictionary<string, object>
            {
                { "custom", custom },
                { "totaux", new Dictionary<string, object>
                    {
                        { "mines", mines.Values.Sum() }, { "fabriques", fabriques.Values.Sum() }, { "utilises", utilises.Values.Sum() },
                        { "casses", casses.Values.Sum() }, { "tues", tues.Values.Sum() }, { "ramasses", ramasses.Values.Sum() },
                        { "distance", custom.Where(kv => kv.Key.EndsWith("_one_cm")).Sum(kv => Convert.ToInt64(kv.Value)) }
                    } },
                { "mines", classement(mines, 9, false) }, { "tues", classement(tues, 9, true) }, { "tuePar", classement(tuePar, 6, true) },
                { "utilises", classement(utilises, 9, false) }, { "fabriques", classement(fabriques, 9, false) }
            };
        }

        // Progrès d'un joueur : id → [fait, date (ms), groupes de critères remplis].
        static Dictionary<string, object> ProgresJoueur(byte[] octets, Minecraft mc)
        {
            var d = Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(octets)) as Dictionary<string, object> ?? new Dictionary<string, object>();
            var r = new Dictionary<string, object>();
            foreach (var def in mc.Progres())
            {
                var p = Json.Dico(d, def.Id);
                if (p == null) continue;
                var criteres = Json.Dico(p, "criteria") ?? new Dictionary<string, object>();
                int remplis = def.Exigences.Count(g => g.Any(c => criteres.ContainsKey(c)));
                long date = 0;
                foreach (var v in criteres.Values)
                {
                    DateTime t;
                    if (DateTime.TryParseExact(v as string, "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out t))
                        date = Math.Max(date, (long)(t - new DateTime(1970, 1, 1)).TotalMilliseconds);
                }
                bool fait = Json.Vrai(p, "done");
                if (!fait && remplis == 0) continue;
                r[def.Id] = new object[] { fait, date, remplis };
            }
            return r;
        }

        // Tous les progrès de la version, par onglet, dans l'ordre de l'arbre du jeu.
        static List<object> DefinitionsProgres(Minecraft mc, Objets objets)
        {
            var defs = mc.Progres();
            var enfants = defs.Where(p => p.Parent != null).GroupBy(p => Val.Complet(p.Parent)).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Titre).ToList());
            var resultat = new List<object>();
            foreach (var categorie in Minecraft.Categories)
            {
                var racine = defs.FirstOrDefault(p => p.Categorie == categorie && p.Parent == null);
                if (racine == null) continue;
                var liste = new List<object>();
                Action<Minecraft.DefProgres, int> ajouter = null;
                ajouter = (p, profondeur) =>
                {
                    liste.Add(new Dictionary<string, object>
                    {
                        { "id", p.Id }, { "titre", p.Titre }, { "description", p.Description }, { "cadre", p.Cadre },
                        { "cache", p.Cache }, { "total", p.Exigences.Count }, { "profondeur", profondeur },
                        { "icone", p.Icone == null ? null : objets.Icone(Json.Texte(p.Icone, "id") ?? Json.Texte(p.Icone, "item"), Json.Dico(p.Icone, "components")) }
                    });
                    List<Minecraft.DefProgres> suite;
                    if (enfants.TryGetValue(p.Id, out suite)) foreach (var e in suite) ajouter(e, profondeur + 1);
                };
                ajouter(racine, 0);
                resultat.Add(new Dictionary<string, object> { { "id", categorie }, { "titre", racine.Titre }, { "progres", liste } });
            }
            return resultat;
        }
    }

    // Description d'une pile d'objets pour la page : nom en français, icône, nombre, usure,
    // enchantements et le reste de l'infobulle (contenu des boîtes de Shulker et des sacs compris).
    class Objets
    {
        readonly Minecraft mc;

        public Objets(Minecraft mc) { this.mc = mc; }

        public string Traduire(string cle) { return mc == null ? null : mc.Traduire(cle); }

        string Texte(object composant)
        {
            if (mc != null) return mc.Texte(composant);
            var s = composant as string;
            return s ?? "";
        }

        public string Icone(string id, Dictionary<string, object> composants = null)
        {
            return mc == null || id == null ? null : mc.Icones.Pour(id, composants);
        }

        static string Humain(string id)
        {
            string s = (Val.Court(id) ?? "?").Replace('_', ' ');
            return s.Length > 0 ? char.ToUpper(s[0]) + s.Substring(1) : s;
        }

        public string NomCreature(string id)
        {
            return Traduire("entity." + Val.Complet(id).Replace(':', '.')) ?? Humain(id);
        }

        public string NomObjet(string id, Dictionary<string, object> comp)
        {
            id = Val.Complet(id);
            string court = Val.Court(id);
            string espace = id.Substring(0, id.IndexOf(':'));
            comp = comp ?? new Dictionary<string, object>();
            object v;
            if (court == "potion" || court == "splash_potion" || court == "lingering_potion" || court == "tipped_arrow")
            {
                var pc = Json.Dico(comp, "minecraft:potion_contents");
                string potion = pc != null ? Json.Texte(pc, "potion") : comp.TryGetValue("minecraft:potion_contents", out v) ? v as string : null;
                if (potion != null)
                {
                    string base_ = Regex.Replace(Val.Court(potion), "^(long|strong)_", "");
                    string n = Traduire("item.minecraft." + court + ".effect." + base_);
                    if (n != null) return n;
                }
            }
            if (court == "player_head")
            {
                var profil = comp.TryGetValue("minecraft:profile", out v) ? v : null;
                string nom = profil is string ? (string)profil : Json.Texte(profil as Dictionary<string, object>, "name");
                if (nom != null) return Minecraft.Remplir(Traduire("block.minecraft.player_head.named") ?? "Tête de %s", new[] { nom });
            }
            if (court == "written_book")
            {
                var livre = Json.Dico(comp, "minecraft:written_book_content");
                if (livre != null)
                {
                    var titre = Valeur(livre, "title");
                    string t = titre is Dictionary<string, object> ? Json.Texte((Dictionary<string, object>)titre, "raw") : titre as string;
                    if (!string.IsNullOrEmpty(t)) return t;
                }
            }
            return Traduire("item." + espace + "." + court) ?? Traduire("block." + espace + "." + court) ?? Humain(id);
        }

        static object Valeur(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? v : null;
        }

        static readonly HashSet<string> NiveauUnique = new HashSet<string>
        {
            "mending", "silk_touch", "infinity", "flame", "channeling", "multishot", "aqua_affinity", "binding_curse", "vanishing_curse"
        };

        static readonly HashSet<string> PeuCommun = new HashSet<string>
        {
            "experience_bottle", "dragon_breath", "totem_of_undying", "enchanted_book", "creeper_head", "zombie_head", "skeleton_skull",
            "wither_skeleton_skull", "player_head", "piglin_head", "dragon_head", "sniffer_egg", "recovery_compass", "echo_shard",
            "disc_fragment_5", "ominous_trial_key", "ominous_bottle", "netherite_upgrade_smithing_template", "heart_of_the_sea"
        };

        static readonly HashSet<string> Rare = new HashSet<string>
        {
            "golden_apple", "beacon", "conduit", "nether_star", "end_crystal", "trident", "music_disc_pigstep", "music_disc_otherside"
        };

        static readonly HashSet<string> Epique = new HashSet<string>
        {
            "enchanted_golden_apple", "dragon_egg", "elytra", "mace", "heavy_core", "command_block", "chain_command_block",
            "repeating_command_block", "command_block_minecart", "structure_block", "structure_void", "jigsaw", "barrier",
            "light", "debug_stick", "knowledge_book"
        };

        static readonly HashSet<string> Brillant = new HashSet<string>
        {
            "enchanted_golden_apple", "experience_bottle", "nether_star", "enchanted_book", "end_crystal", "debug_stick"
        };

        static readonly Dictionary<string, int> Durabilites = new Dictionary<string, int>
        {
            { "bow", 384 }, { "crossbow", 465 }, { "trident", 250 }, { "shield", 336 }, { "fishing_rod", 64 },
            { "flint_and_steel", 64 }, { "shears", 238 }, { "elytra", 432 }, { "carrot_on_a_stick", 25 },
            { "warped_fungus_on_a_stick", 100 }, { "brush", 64 }, { "mace", 500 }, { "turtle_helmet", 275 }, { "wolf_armor", 64 }
        };

        static readonly Dictionary<string, int> Outils = new Dictionary<string, int>
        {
            { "wooden", 59 }, { "stone", 131 }, { "copper", 190 }, { "iron", 250 }, { "golden", 32 }, { "diamond", 1561 }, { "netherite", 2031 }
        };

        static readonly Dictionary<string, int> Armures = new Dictionary<string, int>
        {
            { "leather", 5 }, { "copper", 11 }, { "chainmail", 15 }, { "iron", 15 }, { "golden", 7 }, { "diamond", 33 }, { "netherite", 37 }
        };

        static readonly string[] Pieces = { "helmet", "chestplate", "leggings", "boots" };

        static int DurabiliteMax(string court)
        {
            int n;
            if (Durabilites.TryGetValue(court, out n)) return n;
            int i = court.IndexOf('_');
            if (i < 0) return 0;
            string matiere = court.Substring(0, i), piece = court.Substring(i + 1);
            if (new[] { "sword", "pickaxe", "axe", "shovel", "hoe", "spear" }.Contains(piece) && Outils.TryGetValue(matiere, out n)) return n;
            int k = Array.IndexOf(Pieces, piece);
            if (k >= 0 && Armures.TryGetValue(matiere, out n)) return n * new[] { 11, 16, 15, 13 }[k];
            return 0;
        }

        static readonly Dictionary<string, int[]> PointsParMatiere = new Dictionary<string, int[]>
        {
            { "leather", new[] { 1, 3, 2, 1 } }, { "copper", new[] { 2, 4, 3, 1 } }, { "chainmail", new[] { 2, 5, 4, 1 } },
            { "iron", new[] { 2, 6, 5, 2 } }, { "golden", new[] { 2, 5, 3, 1 } }, { "diamond", new[] { 3, 8, 6, 3 } },
            { "netherite", new[] { 3, 8, 6, 3 } }
        };

        public static int PointsArmure(string id)
        {
            string court = Val.Court(id) ?? "";
            if (court == "turtle_helmet") return 2;
            int i = court.IndexOf('_');
            if (i < 0) return 0;
            int[] points;
            int k = Array.IndexOf(Pieces, court.Substring(i + 1));
            return k >= 0 && PointsParMatiere.TryGetValue(court.Substring(0, i), out points) ? points[k] : 0;
        }

        static string Romain(long n)
        {
            if (n <= 0 || n > 39) return n.ToString();
            var r = new StringBuilder();
            string[] dizaines = { "", "X", "XX", "XXX" }, unites = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
            r.Append(dizaines[n / 10]).Append(unites[n % 10]);
            return r.ToString();
        }

        // Enchantements : { id: niveau }, ou { levels: { … } } (format de 1.20.5 à 1.21.4).
        List<object> Enchantements(object v)
        {
            var lignes = new List<object>();
            var d = v as Dictionary<string, object>;
            if (d == null) return lignes;
            if (d.ContainsKey("levels")) d = Json.Dico(d, "levels") ?? new Dictionary<string, object>();
            foreach (var kv in d)
            {
                string court = Val.Court(kv.Key);
                long niveau = (long)Val.Reel(kv.Value, 1);
                string nom = Traduire("enchantment." + Val.Complet(kv.Key).Replace(':', '.')) ?? Humain(kv.Key);
                if (!(NiveauUnique.Contains(court) && niveau == 1)) nom += " " + (Traduire("enchantment.level." + niveau) ?? Romain(niveau));
                lignes.Add(new Dictionary<string, object> { { "t", nom }, { "c", court.EndsWith("_curse") ? "rouge" : "gris" } });
            }
            return lignes;
        }

        public Dictionary<string, object> Decrire(Dictionary<string, object> pile, int profondeur = 0)
        {
            if (pile == null) return null;
            string id = Val.Complet(Json.Texte(pile, "id"));
            if (string.IsNullOrEmpty(id) || id == "minecraft:air") return null;
            string court = Val.Court(id);
            long n = Val.Entier(pile, "count", Val.Entier(pile, "Count", 1));
            if (n <= 0) n = 1;
            var comp = Json.Dico(pile, "components") ?? new Dictionary<string, object>();
            object v;

            string nom;
            bool italique = false;
            if (comp.TryGetValue("minecraft:custom_name", out v)) { nom = Texte(v); italique = true; }
            else if (comp.TryGetValue("minecraft:item_name", out v)) nom = Texte(v);
            else nom = NomObjet(id, comp);

            var lignes = new List<object>();
            bool enchante = false;
            if (comp.TryGetValue("minecraft:stored_enchantments", out v)) lignes.AddRange(Enchantements(v));
            if (comp.TryGetValue("minecraft:enchantments", out v))
            {
                var ench = Enchantements(v);
                enchante = ench.Count > 0;
                lignes.AddRange(ench);
            }
            var orn = Json.Dico(comp, "minecraft:trim");
            if (orn != null)
            {
                string motif = Json.Texte(orn, "pattern"), matiere = Json.Texte(orn, "material");
                lignes.Add(new Dictionary<string, object> { { "t", Traduire("item.minecraft.smithing_template.upgrade") ?? "Amélioration :" }, { "c", "gris" } });
                if (motif != null) lignes.Add(new Dictionary<string, object> { { "t", " " + (Traduire("trim_pattern." + Val.Complet(motif).Replace(':', '.')) ?? Humain(motif)) }, { "c", "gris" } });
                if (matiere != null) lignes.Add(new Dictionary<string, object> { { "t", " " + (Traduire("trim_material." + Val.Complet(matiere).Replace(':', '.')) ?? Humain(matiere)) }, { "c", "gris" } });
            }
            var livre = Json.Dico(comp, "minecraft:written_book_content");
            if (livre != null && Json.Texte(livre, "author") != null)
                lignes.Add(new Dictionary<string, object> { { "t", Minecraft.Remplir(Traduire("book.byAuthor") ?? "par %1$s", new[] { Json.Texte(livre, "author") }) }, { "c", "gris" } });
            if (comp.TryGetValue("minecraft:map_id", out v))
                lignes.Add(new Dictionary<string, object> { { "t", "#" + (long)Val.Reel(v) }, { "c", "gris" } });
            foreach (var l in Val.Liste(comp, "minecraft:lore"))
                lignes.Add(new Dictionary<string, object> { { "t", Texte(l) }, { "c", "violet" } });
            if (comp.ContainsKey("minecraft:unbreakable"))
                lignes.Add(new Dictionary<string, object> { { "t", Traduire("item.unbreakable") ?? "Incassable" }, { "c", "bleu" } });

            var o = new Dictionary<string, object> { { "id", id }, { "nom", nom }, { "n", n } };
            if (italique) o["italique"] = true;

            // Usure
            int max = (int)Val.Entier(comp, "minecraft:max_damage", DurabiliteMax(court));
            long degats = Val.Entier(comp, "minecraft:damage");
            if (max > 0 && !comp.ContainsKey("minecraft:unbreakable"))
            {
                o["usure"] = new long[] { Math.Max(0, max - degats), max };
                if (degats > 0) lignes.Add(new Dictionary<string, object> { { "t", Minecraft.Remplir(Traduire("item.durability") ?? "Durabilité : %s / %s", new[] { (max - degats).ToString(), max.ToString() }) }, { "c", "blanc" } });
            }

            // Contenu : boîte de Shulker (« container ») ou sac (« bundle_contents »).
            if (profondeur == 0)
            {
                var contenu = new List<object>();
                foreach (var e in Val.Liste(comp, "minecraft:container").OfType<Dictionary<string, object>>())
                {
                    var dedans = Decrire(Json.Dico(e, "item"), 1);
                    if (dedans == null) continue;
                    dedans["slot"] = (int)Val.Entier(e, "slot");
                    contenu.Add(dedans);
                }
                int i = 0;
                foreach (var e in Val.Liste(comp, "minecraft:bundle_contents").OfType<Dictionary<string, object>>())
                {
                    var dedans = Decrire(e, 1);
                    if (dedans == null) continue;
                    dedans["slot"] = i++;
                    contenu.Add(dedans);
                }
                if (contenu.Count > 0 || court.EndsWith("shulker_box") || court.EndsWith("bundle"))
                {
                    o["contenu"] = contenu;
                    if (court.EndsWith("bundle")) o["sac"] = true;
                }
            }

            // Rareté (couleur du nom) et reflet des objets enchantés.
            string rarete = Json.Texte(comp, "minecraft:rarity");
            if (rarete == null)
            {
                rarete = Epique.Contains(court) ? "epic" : Rare.Contains(court) ? "rare"
                    : PeuCommun.Contains(court) || court.StartsWith("music_disc_") ? "uncommon" : "common";
                if (enchante) rarete = rarete == "rare" || rarete == "epic" ? "epic" : "rare";
            }
            o["rarete"] = rarete;
            bool reflet = enchante || comp.ContainsKey("minecraft:stored_enchantments") || Brillant.Contains(court);
            if (comp.TryGetValue("minecraft:enchantment_glint_override", out v)) reflet = v is bool ? (bool)v : Val.Reel(v) != 0;
            if (reflet) o["reflet"] = true;
            if (lignes.Count > 0) o["lignes"] = lignes;
            o["icone"] = Icone(id, comp);
            return o;
        }
    }
}
