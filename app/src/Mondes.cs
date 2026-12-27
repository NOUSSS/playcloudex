// Survies Minecraft de ce PC, à importer comme serveur : les trouver, les décrire, les copier. L'original
// n'est jamais ouvert en écriture.
//
// Paper convertit lui-même un monde du jeu et garde les personnages : un compte a le même UUID en solo et sur
// un serveur. Un monde ne revient jamais à une version plus ancienne.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cloudex
{
    static class Flux
    {
        // Tout le contenu d'un flux ; au-delà de « maxi » octets, c'est un fichier abîmé.
        public static byte[] Lire(Stream source, long maxi)
        {
            using (var m = new MemoryStream())
            {
                var tampon = new byte[81920];
                int n;
                while ((n = source.Read(tampon, 0, tampon.Length)) > 0)
                {
                    if (m.Length + n > maxi) throw new InvalidDataException("contenu trop gros");
                    m.Write(tampon, 0, n);
                }
                return m.ToArray();
            }
        }
    }

    // Les fichiers d'un dossier apporté par quelqu'un. Un lien (jonction, lien symbolique) mène hors du monde : jamais
    // suivi, seulement noté dans « liens ».
    static class DossierApporte
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindFirstFileW(string chemin, byte[] infos);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);

        // Un fichier de OneDrive ou compressé par Windows a aussi cet attribut : son étiquette dit si c'est un lien.
        static bool Lien(FileSystemInfo f)
        {
            if ((f.Attributes & FileAttributes.ReparsePoint) == 0) return false;
            var infos = new byte[592];   // WIN32_FIND_DATAW, étiquette à l'octet 36
            try
            {
                IntPtr h = FindFirstFileW(f.FullName, infos);
                if (h == new IntPtr(-1)) return true;
                FindClose(h);
                return (BitConverter.ToUInt32(infos, 36) & 0x20000000) != 0;
            }
            catch (DllNotFoundException) { return true; }
            catch (EntryPointNotFoundException) { return true; }
        }

        public static List<string> Fichiers(string dossier, List<string> liens = null)
        {
            var liste = new List<string>();
            var aVoir = new Stack<string>();
            var racine = new DirectoryInfo(dossier);
            if (Lien(racine))
            {
                if (liens != null) liens.Add(racine.Name);
                return liste;
            }
            aVoir.Push(dossier);
            while (aVoir.Count > 0)
            {
                string d = aVoir.Pop();
                foreach (var f in new DirectoryInfo(d).GetFileSystemInfos())
                {
                    string chemin = Path.Combine(d, f.Name);
                    if (Lien(f)) { if (liens != null) liens.Add(chemin.Substring(dossier.Length).TrimStart('\\', '/')); }
                    else if ((f.Attributes & FileAttributes.Directory) != 0) aVoir.Push(chemin);
                    else liste.Add(chemin);
                }
            }
            return liste;
        }

        public static void SansLien(List<string> liens)
        {
            if (liens.Count > 0) throw new Exception(Refus(liens));
        }

        public static string Refus(List<string> liens) { return "« " + liens[0] + " » est un lien vers un autre dossier : mets le vrai à la place"; }
    }

    // Lecture d'un petit fichier NBT (level.dat) : dictionnaires, listes, nombres, textes. Les
    // tableaux de nombres sont sautés (null).
    class Nbt
    {
        const int TailleMax = 64 << 20, ValeursMax = 2000000;
        readonly byte[] b;
        int p, valeurs;

        Nbt(byte[] octets) { b = octets; }

        public static Dictionary<string, object> Lire(string fichier)
        {
            using (var f = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                try { return Lire(Flux.Lire(f, TailleMax)); }
                catch (InvalidDataException ex) { throw new InvalidDataException(ex.Message + " (" + Path.GetFileName(fichier) + ")"); }
            }
        }

        public static Dictionary<string, object> Lire(byte[] octets)
        {
            if (octets.Length > 2 && octets[0] == 0x1f && octets[1] == 0x8b)
                using (var z = new GZipStream(new MemoryStream(octets), CompressionMode.Decompress)) octets = Flux.Lire(z, TailleMax);
            var n = new Nbt(octets);
            if (n.b.Length < 3 || n.b[n.p++] != 10) throw new InvalidDataException("NBT illisible");
            n.Texte();
            return (Dictionary<string, object>)n.Valeur(10, 0);
        }

        long Entier(int taille)
        {
            long v = (sbyte)b[p++];
            for (int i = 1; i < taille; i++) v = v << 8 | b[p++];
            return v;
        }

        string Texte()
        {
            int n = (int)Entier(2) & 0xffff;
            string s = Encoding.UTF8.GetString(b, p, n);
            p += n;
            return s;
        }

        object Sauter(int taille)
        {
            long n = Entier(4) * taille;
            if (n < 0 || p + n > b.Length) throw new InvalidDataException("NBT coupé");
            p += (int)n;
            return null;
        }

        object Valeur(int type, int profondeur)
        {
            if (profondeur > 64) throw new InvalidDataException("NBT trop profond");
            if (++valeurs > ValeursMax) throw new InvalidDataException("NBT trop gros");
            switch (type)
            {
                case 1: return Entier(1);
                case 2: return Entier(2);
                case 3: return Entier(4);
                case 4: return Entier(8);
                case 5: return (double)BitConverter.ToSingle(BitConverter.GetBytes((int)Entier(4)), 0);
                case 6: return BitConverter.Int64BitsToDouble(Entier(8));
                case 7: return Sauter(1);
                case 8: return Texte();
                case 9:
                    int t = b[p++];
                    long nombre = Entier(4);
                    var liste = new List<object>();
                    if (t != 0) for (long i = 0; i < nombre; i++) liste.Add(Valeur(t, profondeur + 1));
                    return liste;
                case 10:
                    var d = new Dictionary<string, object>();
                    int x;
                    while ((x = b[p++]) != 0)
                    {
                        string nom = Texte();
                        d[nom] = Valeur(x, profondeur + 1);
                    }
                    return d;
                case 11: return Sauter(4);
                case 12: return Sauter(8);
                default: throw new InvalidDataException("NBT inconnu : " + type);
            }
        }
    }

    static class MondesSolo
    {
        // Dossiers « saves » du jeu et des lanceurs connus.
        static IEnumerable<string> DossiersSaves()
        {
            string donnees = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string jeu = Path.Combine(donnees, ".minecraft");
            yield return Path.Combine(jeu, "saves");
            // Profils du lanceur officiel rangés ailleurs.
            var profils = new List<string>();
            try
            {
                var p = Json.Dico(Json.Lire(Path.Combine(jeu, "launcher_profiles.json")), "profiles");
                if (p != null)
                    foreach (var x in p.Values)
                    {
                        string d = Json.Texte(x as Dictionary<string, object>, "gameDir");
                        if (!string.IsNullOrEmpty(d)) profils.Add(Path.Combine(d, "saves"));
                    }
            }
            catch { }
            foreach (var d in profils) yield return d;
            var instances = new[]
            {
                Path.Combine(donnees, @"PrismLauncher\instances"), Path.Combine(donnees, @"ModrinthApp\profiles"),
                Path.Combine(profil, @"curseforge\minecraft\Instances")
            };
            foreach (var racine in instances)
            {
                string[] sous;
                try { sous = Directory.Exists(racine) ? Directory.GetDirectories(racine) : new string[0]; }
                catch { continue; }
                foreach (var i in sous)
                    foreach (var milieu in new[] { "", ".minecraft", "minecraft" }) yield return Path.Combine(i, milieu, "saves");
            }
        }

        // Survies de ce PC, la plus récente d'abord.
        public static List<Dictionary<string, object>> Trouves()
        {
            var liste = new List<Dictionary<string, object>>();
            var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var saves in DossiersSaves())
            {
                string[] mondes;
                try { mondes = Directory.Exists(saves) ? Directory.GetDirectories(saves) : new string[0]; }
                catch { continue; }
                foreach (var d in mondes)
                {
                    try
                    {
                        if (!vus.Add(Path.GetFullPath(d))) continue;
                        var m = Decrire(d);
                        if (m != null) liste.Add(m);
                    }
                    catch { }   // level.dat illisible : pas proposé
                }
            }
            return liste.OrderByDescending(m => (long)m["date"]).ToList();
        }

        // Un dossier de monde (ou celui d'un serveur, qui contient world\) ; null si ce n'en est pas un.
        // « refus » : pourquoi il ne s'importe pas.
        public static Dictionary<string, object> Decrire(string dossier)
        {
            dossier = dossier.TrimEnd('\\', '/');
            if (!File.Exists(Path.Combine(dossier, "level.dat")))
            {
                dossier = Path.Combine(dossier, "world");
                if (!File.Exists(Path.Combine(dossier, "level.dat"))) return null;
            }
            var d = Json.Dico(Nbt.Lire(Path.Combine(dossier, "level.dat")), "Data");
            if (d == null) return null;
            var v = Json.Dico(d, "Version");
            string version = Json.Texte(v, "Name"), nom = Json.Texte(d, "LevelName");
            string mods = Mods(d), refus = null;
            if (string.IsNullOrEmpty(version)) refus = "Monde d'avant Minecraft 1.9";
            else if (!Paper.VersionFinale.IsMatch(version)) refus = "Version d'essai de Minecraft (" + version + ")";
            else if (mods != null && BlocDeMod(dossier, 400, CancellationToken.None) != null) refus = "Mods " + mods + " : il perdrait ses blocs";
            var liens = new List<string>();
            var fichiers = Fichiers(dossier, liens);
            if (refus == null && liens.Count > 0) refus = DossierApporte.Refus(liens);
            long date = Val.Entier(d, "LastPlayed");
            if (date <= 0) date = (long)(File.GetLastWriteTimeUtc(Path.Combine(dossier, "level.dat")) - new DateTime(1970, 1, 1)).TotalMilliseconds;
            return new Dictionary<string, object>
            {
                { "jeu", "minecraft" }, { "chemin", dossier }, { "nom", string.IsNullOrWhiteSpace(nom) ? Path.GetFileName(dossier) : SansCouleurs(nom) },
                { "version", version }, { "date", date }, { "taille", fichiers.Sum(f => new FileInfo(f).Length) }, { "refus", refus }, { "origine", Origine(dossier, d) }
            };
        }

        static string SansCouleurs(string nom) { return Regex.Replace(nom, "\u00a7.", "").Trim(); }

        static List<string> Fichiers(string dossier, List<string> liens)
        {
            return DossierApporte.Fichiers(dossier, liens).Where(f => !string.Equals(Path.GetFileName(f), "session.lock", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Le monde a-t-il déjà tourné avec des mods ? « Fabric » ne veut pas dire que le monde en dépend
        // (Sodium et les autres mods d'affichage n'y laissent rien) : ses blocs tranchent (BlocDeMod).
        static string Mods(Dictionary<string, object> d)
        {
            var marques = Json.Textes(d, "ServerBrands").Select(x => x.ToLowerInvariant()).ToList();
            foreach (var m in new[] { "NeoForge", "Forge", "Fabric", "Quilt" })
                if (marques.Any(x => x.Contains(m.ToLowerInvariant()))) return m;
            return d.ContainsKey("fml") || d.ContainsKey("FML") ? "Forge" : null;
        }

        // Empreinte du monde, la même après une réinstallation : sa graine et le nom de son dossier.
        // null si la graine n'est pas lisible.
        static string Origine(string dossier, Dictionary<string, object> level)
        {
            var g = Json.Dico(level, "WorldGenSettings");
            if (g == null)
                foreach (var chemin in new[] { @"data\minecraft", @"dimensions\minecraft\overworld\data\minecraft" })
                {
                    string f = Path.Combine(dossier, chemin.Replace('\\', Path.DirectorySeparatorChar), "world_gen_settings.dat");
                    if (!File.Exists(f)) continue;
                    try { g = Json.Dico(Nbt.Lire(f), "data"); }
                    catch { }
                    break;
                }
            object graine;
            if ((g == null || !g.TryGetValue("seed", out graine)) && !level.TryGetValue("RandomSeed", out graine)) return null;
            return Nuage.Sha("minecraft:" + graine + ":" + Path.GetFileName(dossier).ToLowerInvariant()).Substring(0, 32);
        }

        // ---------------------------------------------------------------- blocs de mods

        static readonly byte[] MarqueNom = { 8, 0, 4, (byte)'N', (byte)'a', (byte)'m', (byte)'e' };
        static readonly Regex NomDeBloc = new Regex("^[a-z0-9_.-]+:[a-z0-9_./-]+$");

        // Premier bloc qui n'est pas de Minecraft dans les tronçons du monde (« create:cogwheel »), ou
        // null. maxi : tronçons lus au plus (0 : tous) ; un monde moddé en montre un dès les premiers.
        public static string BlocDeMod(string dossier, int maxi, CancellationToken annulation)
        {
            var regions = DossierApporte.Fichiers(dossier)
                .Where(f => f.EndsWith(".mca", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "region", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => new FileInfo(f).Length);
            int lus = 0;
            var tete = new byte[4096];
            foreach (var r in regions)
                using (var f = new FileStream(r, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (!Remplir(f, tete, 4096)) continue;
                    for (int i = 0; i < 1024; i++)
                    {
                        long debut = (tete[i * 4] << 16 | tete[i * 4 + 1] << 8 | tete[i * 4 + 2]) * 4096L;
                        if (debut == 0) continue;
                        annulation.ThrowIfCancellationRequested();
                        if (maxi > 0 && ++lus > maxi) return null;
                        string bloc = null;
                        try { bloc = BlocDeMod(f, debut); }
                        catch (InvalidDataException) { }   // tronçon abîmé : le jeu le refera
                        if (bloc != null) return bloc;
                    }
                }
            return null;
        }

        static bool Remplir(Stream f, byte[] t, int n)
        {
            int lu = 0, k;
            while (lu < n && (k = f.Read(t, lu, n - lu)) > 0) lu += k;
            return lu == n;
        }

        static string BlocDeMod(FileStream f, long debut)
        {
            var e = new byte[5];
            f.Position = debut;
            if (!Remplir(f, e, 5)) return null;
            int longueur = (e[0] << 24 | e[1] << 16 | e[2] << 8 | e[3]) - 1;
            if (longueur <= 2 || longueur > f.Length - debut) return null;
            var brut = new byte[longueur];
            if (!Remplir(f, brut, longueur)) return null;
            if (e[4] == 1 || e[4] == 2)
                using (var entree = e[4] == 1 ? new MemoryStream(brut) : new MemoryStream(brut, 2, longueur - 2))
                using (var z = e[4] == 1 ? (Stream)new GZipStream(entree, CompressionMode.Decompress) : new DeflateStream(entree, CompressionMode.Decompress))
                    brut = Flux.Lire(z, 16 << 20);
            else if (e[4] != 3) return null;   // LZ4 (réglage de serveur) ou tronçon rangé à part
            for (int i = 0; i + 9 < brut.Length; i++)
            {
                if (brut[i] != 8) continue;
                int j = 1;
                while (j < 7 && brut[i + j] == MarqueNom[j]) j++;
                if (j < 7) continue;
                int n = brut[i + 7] << 8 | brut[i + 8];
                if (n < 3 || n > 200 || i + 9 + n > brut.Length) continue;
                string nom = Encoding.UTF8.GetString(brut, i + 9, n);
                if (!nom.StartsWith("minecraft:", StringComparison.Ordinal) && NomDeBloc.IsMatch(nom)) return nom;
                i += 8 + n;
            }
            return null;
        }

        // ---------------------------------------------------------------- import

        // Ouvert dans Minecraft : le jeu tient un verrou sur session.lock, et une copie serait à moitié écrite.
        const string OuvertAilleurs = "ce monde est ouvert dans Minecraft. Quitte-le d'abord";

        static bool Ouvert(string source)
        {
            string verrou = Path.Combine(source, "session.lock");
            if (!File.Exists(verrou)) return false;
            try
            {
                using (var f = new FileStream(verrou, FileMode.Open, FileAccess.Read, FileShare.None)) f.ReadByte();
                return false;
            }
            catch (IOException) { return true; }
            catch { return false; }   // droits : la copie le dira
        }

        // Refus avant de télécharger quoi que ce soit. Rend la description du monde.
        public static Dictionary<string, object> Verifier(string source, string version, CancellationToken annulation)
        {
            var m = Decrire(source);
            if (m == null) throw new Exception("pas de monde Minecraft (level.dat) dans " + source);
            string sienne = Json.Texte(m, "version");
            if (Json.Texte(m, "refus") != null) throw new Exception("ce monde ne s'importe pas : " + Json.Texte(m, "refus"));
            if (Paper.Comparer(version, sienne) < 0)
                throw new Exception("ce monde a été joué en " + sienne + " : il ne revient pas à une version plus ancienne (" + version + ")");
            if (Ouvert(Json.Texte(m, "chemin"))) throw new Exception(OuvertAilleurs);
            if (Mods(Json.Dico(Nbt.Lire(Path.Combine(Json.Texte(m, "chemin"), "level.dat")), "Data")) != null)
            {
                string bloc = BlocDeMod(Json.Texte(m, "chemin"), 0, annulation);
                if (bloc != null) throw new Exception("ce monde a des blocs de mods (" + bloc + ") : il les perdrait");
            }
            return m;
        }

        // Mode, difficulté et hardcore du monde, dans les réglages du serveur ; ses règles de jeu sont
        // dans le monde et le suivent toutes seules.
        public static void Regler(string source, ReglagesServeur r)
        {
            var d = Json.Dico(Nbt.Lire(Path.Combine(source, "level.dat")), "Data");
            var modes = new[] { "survival", "creative", "adventure", "spectator" };
            var difficultes = new[] { "peaceful", "easy", "normal", "hard" };
            r.Mode = modes[(int)Math.Max(0, Math.Min(3, Val.Entier(d, "GameType")))];
            var depuis261 = Json.Dico(d, "difficulty_settings");
            string dif = Json.Texte(depuis261, "difficulty");
            r.Difficulte = difficultes.Contains(dif) ? dif : difficultes[(int)Math.Max(0, Math.Min(3, Val.Entier(d, "Difficulty", 2)))];
            r.Hardcore = Val.Entier(depuis261 ?? d, "hardcore") != 0;
            if (r.Hardcore) r.Difficulte = "hard";
        }

        // Copie le monde dans <serveur>\world, avec le Nether et l'End rangés à côté avant la 26.1. Refusé
        // s'il a été rouvert dans Minecraft depuis la vérification ou pendant la copie.
        const long RegionNettoyee = 64 << 20;   // tient en mémoire
        public static void Copier(string source, string serveur, Action<long, long> progression, CancellationToken annulation)
        {
            if (Ouvert(source)) throw new Exception(OuvertAilleurs);
            var dossiers = new List<string[]> { new[] { source, "world" } };
            foreach (var suite in new[] { "_nether", "_the_end" })
                if (Directory.Exists(source + suite) && File.Exists(Path.Combine(source + suite, "level.dat"))) dossiers.Add(new[] { source + suite, "world" + suite });
            var copies = new List<string[]>();
            var liens = new List<string>();
            foreach (var d in dossiers)
                foreach (var f in Fichiers(d[0], liens)) copies.Add(new[] { f, Path.Combine(serveur, d[1], f.Substring(d[0].Length + 1)) });
            DossierApporte.SansLien(liens);
            var dates = copies.Select(c => File.GetLastWriteTimeUtc(c[0])).ToArray();
            long total = copies.Sum(c => new FileInfo(c[0]).Length), fait = 0;
            var disque = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(serveur)));
            if (disque.AvailableFreeSpace < total + 1073741824L)
                throw new Exception("pas assez de place sur le disque : il faut " + Math.Ceiling(total / 1073741824.0 + 1) + " Go libres");
            foreach (var c in copies)
            {
                annulation.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(c[1]));
                if (c[0].EndsWith(".mca", StringComparison.OrdinalIgnoreCase) && new FileInfo(c[0]).Length <= RegionNettoyee) File.WriteAllBytes(c[1], Regions.SansRestes(File.ReadAllBytes(c[0])));
                else File.Copy(c[0], c[1], false);
                File.SetAttributes(c[1], FileAttributes.Normal);
                long taille = new FileInfo(c[1]).Length;
                fait += taille;
                progression(fait, total);
            }
            for (int i = 0; i < copies.Count; i++)
                if (File.GetLastWriteTimeUtc(copies[i][0]) != dates[i] || new FileInfo(copies[i][0]).Length != new FileInfo(copies[i][1]).Length)
                    throw new Exception("le monde a changé pendant la copie. Ferme Minecraft et recommence");
            if (Ouvert(source)) throw new Exception(OuvertAilleurs);
        }
    }
}
