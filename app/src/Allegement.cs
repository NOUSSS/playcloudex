// Place et mémoire prises sur ce PC, sans rien changer à ce que l'appli et les jeux y lisent
// (22/12/2026). Quand l'appli ne fait rien et qu'aucun jeu n'est ouvert (JeuOuvert) :
// - compression transparente de Windows (Compression) sur Java, son cache de démarrage, le serveur
//   Palworld et les régions du monde où l'on n'est pas passé depuis un jour ;
// - les jars de Paper que deux serveurs ont en commun ne sont gardés qu'une fois (Jumeler) ;
// - les anciennes versions des régions, dans les sauvegardes, ne gardent que leurs différences (Reduire).
// Et la page de la fenêtre réduite s'endort (EndormirVue), réveillée dès qu'elle revient.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace SurvieGifi
{
    // Le « compact /exe » de Windows 10 et suivants : le fichier garde sa taille, sa date et son contenu
    // pour tous les programmes, Windows le décompresse à la lecture. Le premier qui l'ouvre en écriture le
    // remet tel quel (16 ms pour une région de 12 Mo) : rien à défaire avant de lancer un serveur.
    // Mesuré le 22/12/2026 : Java 179 → 54 Mo et cache de Paper 189 → 37 Mo, même durée de lancement à
    // froid comme à chaud ; régions 190 → 120 Mo (Minecraft y laisse un tiers de vide).
    static class Compression
    {
        public const uint Lzx = 1, Xpress16K = 3;   // Lzx : le plus petit ; Xpress16K : deux fois plus rapide à faire
        const uint FournisseurFichier = 2;

        [StructLayout(LayoutKind.Sequential)]
        struct Reglage { public uint Algorithme, Options; }

        [DllImport("wofutil.dll")]
        static extern int WofSetFileDataLocation(Microsoft.Win32.SafeHandles.SafeFileHandle fichier, uint fournisseur, ref Reglage reglage, uint taille);

        [DllImport("wofutil.dll", CharSet = CharSet.Unicode)]
        static extern int WofIsExternalFile(string chemin, out bool externe, IntPtr fournisseur, IntPtr reglage, IntPtr taille);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string chemin, out uint haut);

        // Fichiers que Windows n'a pas su réduire (déjà compressés, tenus par un autre programme) : pas
        // réessayés avant le prochain lancement de l'appli.
        static readonly HashSet<string> refuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Place vraiment prise sur le disque.
        public static long SurDisque(string chemin)
        {
            uint haut, bas = GetCompressedFileSizeW(chemin, out haut);
            if (bas == uint.MaxValue && Marshal.GetLastWin32Error() != 0) return new FileInfo(chemin).Length;
            return ((long)haut << 32) | bas;
        }

        // Compresse un fichier ; renvoie les octets gagnés (0 : déjà fait, refusé, ou pas de NTFS).
        public static long Compacter(string chemin, uint algorithme)
        {
            try
            {
                var f = new FileInfo(chemin);
                string cle = chemin + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
                bool deja;
                lock (refuses) if (refuses.Contains(cle)) return 0;
                if ((WofIsExternalFile(chemin, out deja, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0) && deja) return 0;
                long avant = SurDisque(chemin);
                var reglage = new Reglage { Algorithme = algorithme };
                int r;
                // Partagé en tout : un programme qui en a besoin pendant ce temps n'est pas refusé.
                using (var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    r = WofSetFileDataLocation(flux.SafeFileHandle, FournisseurFichier, ref reglage, (uint)Marshal.SizeOf(typeof(Reglage)));
                if (r != 0) { lock (refuses) refuses.Add(cle); return 0; }
                return Math.Max(0, avant - SurDisque(chemin));
            }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
            catch (DllNotFoundException) { return 0; }
            catch (EntryPointNotFoundException) { return 0; }
        }
    }

    // Ce que l'exe embarque (Workers et site de l'installation guidée, plugin, convertisseur) y est en
    // gzip (compiler.ps1) : 3,3 Mo → 0,8.
    static class Ressources
    {
        // null si cette version de l'exe ne l'a pas.
        public static byte[] Lire(string nom)
        {
            using (var flux = typeof(Ressources).Assembly.GetManifestResourceStream(nom + ".gz"))
            {
                if (flux == null) return null;
                using (var gz = new GZipStream(flux, CompressionMode.Decompress))
                using (var m = new MemoryStream()) { gz.CopyTo(m); return m.ToArray(); }
            }
        }
    }

    // Un jeu ouvert sur ce PC : les travaux de fond attendent qu'il soit fermé. La priorité basse ne suffit
    // pas : c'est Windows qui compresse, sur 3 à 4 cœurs, sans tenir compte de celle de l'appli (mesuré le
    // 22/12/2026).
    static class JeuOuvert
    {
        delegate bool Fenetre(IntPtr fenetre, IntPtr rien);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(Fenetre f, IntPtr rien);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr fenetre);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr fenetre, out uint processus);

        [DllImport("shell32.dll")]
        static extern int SHQueryUserNotificationState(out int etat);

        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(uint droits, bool herite, uint processus);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr poignee);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageNameW(IntPtr processus, uint format, System.Text.StringBuilder chemin, ref int taille);

        // Un programme avec une fenêtre. Java : Minecraft et ses lanceurs (un serveur n'a pas de fenêtre).
        // Wallpaper Engine est rangé avec les jeux de Steam et reste ouvert toute la journée.
        public static bool EstJeu(string chemin)
        {
            string c = chemin.Replace('/', '\\').ToLowerInvariant(), nom = c.Substring(c.LastIndexOf('\\') + 1);
            if (nom == "javaw.exe" || nom == "java.exe" || nom.StartsWith("minecraft.")) return true;
            return !nom.StartsWith("wallpaper")
                && new[] { "\\steamapps\\common\\", "\\epic games\\", "\\xboxgames\\", "\\riot games\\", "\\gog galaxy\\games\\", "\\gog games\\", "\\ubisoft game launcher\\games\\", "\\ea games\\" }.Any(c.Contains)
                && !c.Contains("\\epic games\\launcher\\");
        }

        static string Chemin(uint processus)
        {
            IntPtr p = OpenProcess(0x1000, false, processus);   // le droit de lire son nom, même lancé en administrateur
            if (p == IntPtr.Zero) return "";
            try
            {
                var chemin = new System.Text.StringBuilder(1024);
                int taille = chemin.Capacity;
                return QueryFullProcessImageNameW(p, 0, chemin, ref taille) ? chemin.ToString() : "";
            }
            finally { CloseHandle(p); }
        }

        public static bool Maintenant()
        {
            try
            {
                int etat;   // 2 : un programme en plein écran (jeu ou vidéo), 3 : un jeu en plein écran exclusif
                if (SHQueryUserNotificationState(out etat) == 0 && (etat == 2 || etat == 3)) return true;
                var processus = new HashSet<uint>();
                EnumWindows((f, rien) =>
                {
                    uint p;
                    if (IsWindowVisible(f) && GetWindowThreadProcessId(f, out p) != 0) processus.Add(p);
                    return true;
                }, IntPtr.Zero);
                return processus.Any(p => EstJeu(Chemin(p)));
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }

    // Restes de l'interface locale, une fois que le site l'a remplacée pour de bon. Liste fermée : rien
    // d'autre n'est jamais effacé ici. Les images de app\ui, elles, partent avec la mise à jour qui ne les a
    // plus (MajAppli.Appliquer).
    static class Nettoyage
    {
        const int JoursTenus = 3;
        static readonly string[] Caches = { "joueurs", "minecraft", "skins" };
        static string jourNote;

        static string Marque(string app) { return Path.Combine(app, "site-affiche.txt"); }

        // Le site s'est affiché aujourd'hui dans la fenêtre, et il voit ce PC.
        public static void NoterSite(string app = null, DateTime? quand = null)
        {
            string jour = (quand ?? DateTime.Now).ToString("yyyy-MM-dd");
            if (jour == jourNote) return;
            jourNote = jour;
            try
            {
                string marque = Marque(app ?? Chemins.App);
                var jours = File.Exists(marque) ? File.ReadAllLines(marque).ToList() : new List<string>();
                if (jours.Count < JoursTenus && !jours.Contains(jour)) File.AppendAllText(marque, jour + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Passer(string app)
        {
            try
            {
                string marque = Marque(app);
                if (!File.Exists(marque) || File.ReadAllLines(marque).Length < JoursTenus) return;
                foreach (var c in Caches) Effacer(Path.Combine(app, "cache", c));
                string ui = Path.Combine(app, "ui");
                if (Directory.Exists(ui))
                    foreach (var d in Directory.GetDirectories(ui))
                        if (!Lien(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Un dossier déplacé ailleurs par un lien (disque plein) : ce qu'il y a au bout n'est pas à nous.
        static bool Lien(string dossier) { return (File.GetAttributes(dossier) & FileAttributes.ReparsePoint) != 0; }

        static void Effacer(string dossier)
        {
            if (!Directory.Exists(dossier) || Lien(dossier) || Lien(Path.GetDirectoryName(dossier))) return;
            Directory.Delete(dossier, true);
        }
    }

    static class Allegement
    {
        // Une région où l'on joue serait décompressée puis recompressée à chaque partie.
        const int HeuresRegionFroide = 24;
        const long TailleMin = 16 << 10, TailleMax = 1L << 30;   // le .pak de Palworld (4,9 Go) n'y gagne que 5 %
        static readonly string[] DejaCompresses = { ".jar", ".zip", ".gz", ".png", ".jpg", ".partiel", ".telechargement" };

        static IEnumerable<string> Fichiers(string dossier, string motif)
        {
            if (!Directory.Exists(dossier)) return new string[0];
            return Directory.EnumerateFiles(dossier, motif, SearchOption.AllDirectories);
        }

        // Tout ce qui se compresse dans cette installation, avec sa méthode.
        public static IEnumerable<KeyValuePair<string, uint>> ACompacter(string app, string serveurs, DateTime maintenant)
        {
            foreach (var d in new[] { "java", "palserver", "steamcmd" })
                foreach (var f in Fichiers(Path.Combine(app, d), "*"))
                {
                    long t = new FileInfo(f).Length;
                    if (t >= TailleMin && t < TailleMax && !DejaCompresses.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        yield return new KeyValuePair<string, uint>(f, Compression.Lzx);
                }
            foreach (var f in Fichiers(Path.Combine(app, "serveurs"), "paper-*.aot"))
                yield return new KeyValuePair<string, uint>(f, Compression.Lzx);
            foreach (var f in Fichiers(serveurs, "*.mca"))
                if (maintenant - File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(HeuresRegionFroide))
                    yield return new KeyValuePair<string, uint>(f, Compression.Xpress16K);
        }

        // Octets gagnés. Annulé : s'arrête au fichier en cours. Trois fois plus de pause que de travail :
        // 2 min au lieu de 30 s, un cœur en moyenne au lieu de 3 ou 4 (23/12/2026). Un gros fichier en prend
        // encore plusieurs pendant 1 à 3 s : Windows le compresse d'un coup.
        public static long Passer(string app, string serveurs, CancellationToken annul)
        {
            long gagnes = 0;
            foreach (var f in ACompacter(app, serveurs, DateTime.UtcNow))
            {
                if (annul.IsCancellationRequested) break;
                var duree = System.Diagnostics.Stopwatch.StartNew();
                gagnes += Compression.Compacter(f.Key, f.Value);   // refusé : Windows a pu calculer quand même
                annul.WaitHandle.WaitOne((int)Math.Min(10000, 3 * duree.ElapsedMilliseconds));
            }
            return gagnes;
        }

        // Les jars de Paper de ce serveur qu'un autre serveur de ce PC a déjà : un seul fichier sur le
        // disque pour les deux (lien physique), avec la date de l'autre. Seulement tant que ce serveur n'a pas son
        // cache de démarrage : Java y a noté la date des jars et l'ignorerait. Pas versions\ : paperclip y
        // réécrit sur place le jar d'une nouvelle version de Paper, donc celui des deux serveurs. Les
        // autres sont remplacés par un fichier neuf, ou (Mojang) les mêmes pour tous. Renvoie les octets gagnés.
        public static long Jumeler(string dossier, IEnumerable<string> autres)
        {
            long gagnes = 0;
            var ici = new[] { "cache", "libraries" }.SelectMany(d => Fichiers(Path.Combine(dossier, d), "*.jar"))
                .Concat(new[] { Path.Combine(dossier, "server.jar") }.Where(File.Exists)).ToList();
            foreach (var f in ici)
            {
                string relatif = f.Substring(dossier.TrimEnd('\\', '/').Length + 1), h = null;
                foreach (var autre in autres)
                {
                    string g = Path.Combine(autre, relatif);
                    if (!File.Exists(g) || new FileInfo(g).Length != new FileInfo(f).Length) continue;
                    if (h == null) h = Nuage.HacherFichier(f);
                    if (h == null || Nuage.HacherFichier(g) != h) continue;
                    if (File.GetLastWriteTimeUtc(f) == File.GetLastWriteTimeUtc(g)) break;   // déjà le même fichier
                    string lien = f + ".partiel";
                    try
                    {
                        File.Delete(lien);
                        if (!DemarrageRapide.CreateHardLink(lien, g, IntPtr.Zero)) return gagnes;   // pas de NTFS
                        Nuage.Remplacer(lien, f);
                        gagnes += new FileInfo(f).Length;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    break;
                }
            }
            return gagnes;
        }
    }

    partial class FenetrePrincipale
    {
        const int HeuresEntreAllegements = 6;
        DateTime prochainAllegement = DateTime.Now.AddMinutes(3);
        CancellationTokenSource annulAllegement;
        Task allegement;
        DateTime prochainJeuOuvert;

        // Un jeu s'ouvre pendant un travail de fond : il s'arrête, et reprendra une fois le jeu fermé.
        void CederAuJeu(DateTime t)
        {
            bool allege = allegement != null && !allegement.IsCompleted;
            if ((!allege && !cacheJavaEnCours) || t < prochainJeuOuvert) return;
            prochainJeuOuvert = t.AddSeconds(3);
            if (!JeuOuvert.Maintenant()) return;
            if (allege) annulAllegement.Cancel();
            ArreterCacheJava();
        }

        void AllegerEnAttente(DateTime t)
        {
            if (t < prochainAllegement || etat != Etat.Arrete || jeton != null || relais || majEnCours || synchroEnCours || creationEnCours
                || prechargeEnCours || fermetureDemandee || cacheJavaEnCours || (avance != null && !avance.IsCompleted)
                || (allegement != null && !allegement.IsCompleted)) return;
            if (JeuOuvert.Maintenant()) { prochainAllegement = t.AddMinutes(5); return; }
            prochainAllegement = t.AddHours(HeuresEntreAllegements);
            var annul = annulAllegement = new CancellationTokenSource();
            allegement = Task.Factory.StartNew(() =>
            {
                Thread.CurrentThread.Priority = ThreadPriority.Lowest;
                try
                {
                    Nettoyage.Passer(Chemins.App);
                    long gagnes = Allegement.Passer(Chemins.App, Chemins.Serveurs, annul.Token);
                    if (Directory.Exists(Chemins.Sauvegardes))
                        foreach (var d in Directory.GetDirectories(Chemins.Sauvegardes)) gagnes += SauvegardesLocales.Reduire(d, annul.Token);
                    if (gagnes > 10 << 20) JournalUi("[Appli] Place gagnée sur ce PC : " + (gagnes >> 20) + " Mo.");
                }
                catch (Exception ex) { Program.JournalFichier("[Appli] Allègement interrompu : " + ex.Message); }
                GC.Collect();   // les régions relues : jusqu'à 200 Mo
                if (annul.IsCancellationRequested) Ui(() => prochainAllegement = DateTime.Now.AddMinutes(10));
            }, TaskCreationOptions.LongRunning);
        }

        // Avant de toucher au monde ou de lancer un serveur. Une région finit en 60 ms ; un gros fichier de
        // Palworld en 2 s, qu'on n'attend pas.
        async Task ArreterAllegement()
        {
            if (allegement == null || allegement.IsCompleted) return;
            annulAllegement.Cancel();
            if (await Task.WhenAny(allegement, Task.Delay(500)) != allegement) Program.JournalFichier("[Appli] Allègement : dernier fichier encore en cours, pas attendu.");
        }

        // ---------------------------------------------------------------- fenêtre réduite

        // Réduite : la page n'est plus dessinée, puis elle s'endort (scripts et minuteries arrêtés) et
        // Windows reprend la mémoire de ses processus : 146 → 8 à 15 Mo occupés le 22/12/2026, page du
        // site affichée. Le C# continue d'héberger. Elle se réveille telle quelle, en 10 à 20 ms (la
        // fermer rendait 6 Mo de plus, mais la rouvrir prenait 2,2 s). Pendant qu'elle dort, « etat » et la
        // console, incessants, l'attendent ici ; les autres messages, rares, attendent chez WebView2.
        const int SecondesAvantVeille = 10;
        System.Windows.Forms.Timer minuteurVeille;
        bool vueEndormie;

        [DllImport("psapi.dll")]
        static extern bool EmptyWorkingSet(IntPtr processus);

        void SuivreFenetre()
        {
            bool reduite = WindowState == FormWindowState.Minimized;
            if (minuteurVeille == null)
            {
                minuteurVeille = new System.Windows.Forms.Timer { Interval = SecondesAvantVeille * 1000 };
                minuteurVeille.Tick += (o, e) => EndormirVue();
            }
            minuteurVeille.Enabled = reduite;
            if (vue == null) return;   // rangée près de l'horloge (Fenetre.cs)
            if (vue.Visible == reduite) vue.Visible = !reduite;   // visible : WebView2 la réveille
            if (reduite || !vueEndormie) return;
            vueEndormie = false;
            EnvoyerEtat();
            EnvoyerConsole();
        }

        // À chaque tour du minuteur tant qu'elle est réduite : rechargée ou relancée entre-temps, elle se
        // rendort. Pas pendant une création, que la page suit.
        async void EndormirVue()
        {
            if (vueEndormie || vue == null || !(pageprete || sitePret) || creationEnCours) return;
            try
            {
                var coeur = vue.CoreWebView2;
                if (!await coeur.TrySuspendAsync() || WindowState != FormWindowState.Minimized) return;
                vueEndormie = true;
                await Task.Delay(1000);
                if (!vueEndormie) return;
                foreach (var info in coeur.Environment.GetProcessInfos())
                    using (var p = System.Diagnostics.Process.GetProcessById(info.ProcessId)) EmptyWorkingSet(p.Handle);
                GC.Collect();
                using (var moiMeme = System.Diagnostics.Process.GetCurrentProcess()) EmptyWorkingSet(moiMeme.Handle);
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Page pas endormie : " + ex.Message); }
        }
    }
}
