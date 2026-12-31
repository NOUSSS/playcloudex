// Compilation : app\src\compiler.ps1. Options (toutes pour l'admin ou les essais) :
// --serveur=<id> : serveur affiché au lancement. S'il est inconnu de ce PC, --auto, --synchro-seule et
//     --maj-plugins ne font rien.
// cloudex://serveur/<id>[@<installation>][?code=<code>] : lien du site (voir LienCloudex)
// --creer=<id>:<version>[:adresse][:cle=valeur…] : crée « Essai <id> », ex. :mode=creative:operateurs=Kenzo92
// --synchro-seule : met ce PC et le cloud d'accord sur le monde, puis ferme
// --maj-plugins : met à jour les plugins du serveur nommé par --serveur, dans le monde du cloud
// --publier-appli : envoie cette version à tous ; --moins-de-fichiers : accepte qu'elle en ait nettement moins
// --sans-adresse (injoignable d'Internet), --auto, --auto-arret=N, --fermer-apres
// --test-auto : --sans-adresse --auto --auto-arret=8 --fermer-apres
// --test-envoi=N : envoi toutes les N s
// --apercu : interface remplie d'exemples, sans rien lancer (--apercu-sans-adresse, ou --serveur=creatif)
// --interface=locale ou =site : force l'une ou l'autre (les options de test montrent sinon la locale)
// --site-essai=<port> : le site servi par ce PC ; --port-vue=<port> : fenêtre pilotable (essai-windows.mjs)

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Cloudex")]
[assembly: AssemblyProduct("Cloudex")]
[assembly: AssemblyVersion("4.0.0.0")]
// Les DLL de Windows viennent de Windows, jamais du dossier de l'exe.
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace Cloudex
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            // Lancé par un lien cloudex:// : seul le lien est lu, aucune option (voir LienCloudex.SeulLeLien).
            var args = LienCloudex.Recus;
            // Lancé sous l'ancien nom de l'exe alors que le nouveau est là (vieux raccourci) : on passe dessus.
            if (MajAppli.SousAncienNom() && File.Exists(Chemins.Exe))
            {
                Process.Start(Chemins.Exe, Arguments(args.Skip(1)));
                return;
            }
            var options = new Options(args);

            // UnsafeLoadFrom : LoadFrom refuse un fichier marqué « venu d'Internet ».
            AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
            {
                string chemin = Path.Combine(Chemins.Bin, new AssemblyName(a.Name).Name + ".dll");
                return File.Exists(chemin) ? Assembly.UnsafeLoadFrom(chemin) : null;
            };
            // Sur le fil de l'interface, l'appli continue ; sur un autre, .NET la ferme : le serveur de jeu est d'abord
            // arrêté proprement (ArretUrgence).
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Incident(e.Exception, "interface", false);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Incident(e.ExceptionObject, "autre fil", e.IsTerminating);
            TaskScheduler.UnobservedTaskException += (s, e) => { e.SetObserved(); Incident(e.Exception, "tâche", false); };
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // Les transferts du monde ne doivent pas faire attendre les appels courts (signal du verrou, sondages), ni pour
            // une connexion ni pour un fil : .NET n'en ajoute qu'un ou deux par seconde au-delà du minimum.
            ServicePointManager.DefaultConnectionLimit = Nuage.Transferts * 3;   // deux par fichier quand la ligne se tait (RecevoirObjet)
            int fils, filsEs;
            ThreadPool.GetMinThreads(out fils, out filsEs);
            ThreadPool.SetMinThreads(Math.Max(fils, Nuage.Transferts * 3), filsEs);
            ServicePointManager.Expect100Continue = false;
            // Sinon le corps d'un POST attendrait l'accusé de réception de l'en-tête (≈ 50 ms par appel).
            ServicePointManager.UseNagleAlgorithm = false;
            Connexion.Charger();
            Instance.Charger();
            CompteCloudflare.Charger();

            if (args.Contains("--publier-appli"))
            {
                try
                {
                    MajAppli.Publier(Program.JournalFichier, args.Contains("--moins-de-fichiers"));
                }
                catch (Exception ex)
                {
                    JournalFichier("Publication de l'appli ratée : " + ex.Message);
                    Environment.ExitCode = 1;
                }
                return;
            }

            // --sortir-sauvegarde=<serveur>:<sorte>-<date>:<dossier> : une sauvegarde de ce PC, en fichiers.
            string sortir = args.FirstOrDefault(a => a.StartsWith("--sortir-sauvegarde="));
            if (sortir != null)
            {
                var quoi = sortir.Substring("--sortir-sauvegarde=".Length).Split(new[] { ':' }, 3);
                try
                {
                    if (quoi.Length < 3) throw new Exception("il faut <serveur>:<sorte>-<date>:<dossier>");
                    int n = SauvegardesLocales.Sortir(Path.Combine(Chemins.Sauvegardes, quoi[0]), quoi[1], Path.GetFullPath(quoi[2]));
                    JournalFichier("[Appli] Sauvegarde " + quoi[1] + " sortie : " + n + " fichiers dans " + quoi[2] + ".");
                }
                catch (Exception ex)
                {
                    JournalFichier("[Appli] Sauvegarde pas sortie : " + ex.Message);
                    Environment.ExitCode = 1;
                }
                return;
            }

            // Avant d'enregistrer cloudex:// : le lien viserait un dossier bientôt effacé.
            if (Chemins.DansUneArchive(Chemins.Racine, Path.GetTempPath()))
            {
                if (Arrivee.DepuisLeZip()) return;
                MessageBox.Show("Cloudex ne marche pas depuis son zip.\n\nDézippe tout le dossier, par exemple dans Documents, puis ouvre Cloudex.exe depuis ce dossier.",
                    Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Un mutex par dossier : deux copies de l'appli dans deux dossiers sont deux « PC » différents.
            // Son nom ne change pas : une mise à jour ouvrirait la nouvelle à côté de l'ancienne.
            string nomMutex = "SurvieGIFI-" + Nuage.Sha(Chemins.Racine.ToLowerInvariant()).Substring(0, 16)
                + (options.Apercu ? "-apercu" : "");
            bool cree;
            using (var mutex = new Mutex(true, nomMutex, out cree))
            {
                if (!cree && args.Contains("--redemarrage"))
                {
                    // Redémarrage après une mise à jour : on attend que l'ancienne fenêtre se ferme.
                    try { cree = mutex.WaitOne(20000); }
                    catch (AbandonedMutexException) { cree = true; }
                }
                if (!cree && !options.Apercu && !options.Test && LienCloudex.Transmettre(nomMutex, options.Lien ?? LienCloudex.Devant)) return;
                if (!cree)
                {
                    MessageBox.Show("L'appli est déjà ouverte.", Chemins.NomAppli,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                NomMutex = nomMutex;
                if (!options.Apercu && !options.Test) LienCloudex.Enregistrer();
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!options.Apercu && !options.Test) Plantage.Ouvrir();
                Lancer(options);
                Plantage.Fermer();
            }
        }

        // Sinon le job object coupe Java sans qu'il enregistre le monde.
        public static Action ArretUrgence;

        static void Incident(object erreur, string ou, bool fatal)
        {
            JournalFichier("[Appli] Erreur " + (fatal ? "fatale" : "inattendue") + " (" + ou + ") : " + erreur);
            if (!fatal) return;
            Plantage.Appli();
            var arret = ArretUrgence;
            if (arret == null) return;
            JournalFichier("[Appli] L'appli va se fermer : arrêt du serveur de jeu pour qu'il enregistre le monde.");
            try { arret(); }
            catch { }
        }

        public static string NomMutex;

        // Méthode séparée : les types WebView2 ne doivent être chargés qu'après AssemblyResolve.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Lancer(Options options)
        {
            Application.Run(new FenetrePrincipale(options));
        }

        public static string Arguments(IEnumerable<string> args)
        {
            return string.Join(" ", args.Select(a => Citer(a)));
        }

        // Règles de CommandLineToArgvW : les \ juste avant un " ou le guillemet de fin sont doublés.
        static string Citer(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var s = new StringBuilder("\"");
            int barres = 0;
            foreach (char c in a)
            {
                if (c == '\\') { barres++; continue; }
                s.Append('\\', c == '"' ? barres * 2 + 1 : barres).Append(c);
                barres = 0;
            }
            return s.Append('\\', barres * 2).Append('"').ToString();
        }

        public static void JournalFichier(string ligne)
        {
            try
            {
                File.AppendAllText(Chemins.JournalAppli,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + ligne + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    class Options
    {
        public bool Apercu, SansAdresse, Auto, FermerApres, SynchroSeule, MajPlugins;
        public int AutoArret;
        public int TestEnvoi;
        public string Serveur;
        public string CreationTest;
        public bool Rangee;                             // --rangee : sans fenêtre, après une mise à jour pendant le sommeil (Fenetre.cs)
        public string Lien, CodeLien;
        public bool InterfaceLocale, InterfaceSite;
        public string Ecran;
        public bool CreerSite;
        public string SiteEssai;
        public int PortVue;
        public bool Test;                               // lancement de test : ne prend pas les liens cloudex:// à l'appli installée

        public Options(string[] args)
        {
            Apercu = args.Any(a => a.StartsWith("--apercu"));
            bool test = args.Contains("--test-auto");
            SansAdresse = test || args.Contains("--sans-adresse");
            Auto = test || args.Contains("--auto");
            FermerApres = test || args.Contains("--fermer-apres");
            AutoArret = test ? 8 : Nombre(args, "--auto-arret=");
            TestEnvoi = Nombre(args, "--test-envoi=");
            SynchroSeule = args.Contains("--synchro-seule");
            MajPlugins = args.Contains("--maj-plugins");
            var s = args.FirstOrDefault(x => x.StartsWith("--serveur="));
            if (s != null) Serveur = s.Substring("--serveur=".Length);
            var cr = args.FirstOrDefault(x => x.StartsWith("--creer="));
            if (cr != null) CreationTest = cr.Substring("--creer=".Length);
            Rangee = args.Contains("--rangee");
            InterfaceLocale = args.Contains("--interface=locale");
            InterfaceSite = args.Contains("--interface=site");
            int portSite = Nombre(args, "--site-essai=");
            if (portSite > 0) SiteEssai = "127.0.0.1:" + portSite;
            PortVue = Nombre(args, "--port-vue=");
            Ecran = new[] { "connexion", "creation" }.FirstOrDefault(e => args.Contains("--ecran=" + e));
            CreerSite = args.Contains("--creer-site");
            Test = Auto || SynchroSeule || MajPlugins || CreationTest != null;
            Lien = args.Skip(1).FirstOrDefault(a => LienCloudex.Lire(a) != null);
            if (Lien != null)
            {
                var l = LienCloudex.Lire(Lien);
                if (l[0] != null) Serveur = l[0];
                CodeLien = l[1];
            }
        }

        static int Nombre(string[] args, string prefixe)
        {
            var a = args.FirstOrDefault(x => x.StartsWith(prefixe));
            int n;
            return a != null && int.TryParse(a.Substring(prefixe.Length), out n) ? n : 0;
        }

        // Jamais sur le serveur affiché à la place de --serveur=<id> quand ce PC ne le connaît pas : ce serait
        // peut-être un vrai monde.
        public static bool ActionPermise(string demande, string affiche, bool majPlugins)
        {
            if (demande == null) return !majPlugins;
            return string.Equals(demande, affiche, StringComparison.OrdinalIgnoreCase);
        }
    }

    // <installation ou site> (Connexion.Ici) : deux groupes peuvent avoir un serveur du même nom.
    // Appli déjà ouverte : le lien lui passe par app\lien-a-ouvrir.txt.
    static class LienCloudex
    {
        const string Schema = "cloudex";
        public const string Devant = Schema + ":";
        static readonly Regex Forme = new Regex(@"^cloudex:/*(?:serveur|fond|(relier))/([a-z0-9-]{1,40})(?:@([a-z0-9-]{1,63}(?:\.[a-z0-9-]{1,63}){0,5}))?/?(?:\?code=([0-9A-Za-z-]{4,40}))?$", RegexOptions.IgnoreCase);
        static string Boite { get { return Path.Combine(Chemins.App, "lien-a-ouvrir.txt"); } }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processus);

        // { serveur, code, installation } ; serveur null : forme mauvaise. null au lieu du tableau : pas un lien cloudex://.
        public static string[] Lire(string lien)
        {
            if (lien == null || !lien.StartsWith(Schema + ":", StringComparison.OrdinalIgnoreCase)) return null;
            var m = Forme.Match(lien.Trim());
            if (!m.Success) return new string[] { null, null, null };
            return new[]
            {
                m.Groups[2].Value.ToLowerInvariant(),
                m.Groups[4].Success ? m.Groups[4].Value.ToUpperInvariant() : null,
                m.Groups[3].Success ? m.Groups[3].Value.ToLowerInvariant() : null
            };
        }

        public static bool Relie(string lien) { var m = Forme.Match((lien ?? "").Trim()); return m.Success && m.Groups[1].Success; }

        public static bool SansFenetre(string lien) { return Relie(lien) || (Forme.IsMatch((lien ?? "").Trim()) && Regex.IsMatch(lien.Trim(), "^cloudex:/*fond/", RegexOptions.IgnoreCase)); }

        // Les arguments de ce lancement, lus ici et nulle part ailleurs.
        public static string[] Recus { get { return SeulLeLien(Environment.GetCommandLineArgs()); } }

        // Si un argument est un lien cloudex://, rien d'autre n'est lu, sauf « --redemarrage » : Windows met le lien tel quel
        // à la place de « %1 », un guillemet dedans pouvait ajouter des options (--publier-appli…) chez qui clique.
        public static string[] SeulLeLien(string[] args)
        {
            string lien = args.Skip(1).FirstOrDefault(a => a.StartsWith(Schema + ":", StringComparison.OrdinalIgnoreCase));
            if (lien == null) return args;
            var gardes = new List<string> { args[0], lien };
            if (args.Contains("--redemarrage")) gardes.Add("--redemarrage");
            return gardes.ToArray();
        }

        public static void Enregistrer()
        {
            try
            {
                using (var cle = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Schema))
                {
                    cle.SetValue("", "URL:" + Chemins.NomAppli);
                    cle.SetValue("URL Protocol", "");
                    using (var icone = cle.CreateSubKey("DefaultIcon")) icone.SetValue("", "\"" + Chemins.Exe + "\",0");
                    using (var commande = cle.CreateSubKey(@"shell\open\command")) commande.SetValue("", "\"" + Chemins.Exe + "\" \"%1\"");
                }
            }
            catch (Exception ex)
            {
                Program.JournalFichier("Lien cloudex:// non enregistré : " + ex.Message);
            }
        }

        // Faux si l'appli ouverte ne l'écoute pas (ancienne version).
        public static bool Transmettre(string nomMutex, string lien)
        {
            try
            {
                EventWaitHandle evenement;
                if (!EventWaitHandle.TryOpenExisting(nomMutex + "-lien", out evenement)) return false;
                using (evenement)
                {
                    File.WriteAllText(Boite, lien, Encoding.UTF8);
                    AllowSetForegroundWindow(-1);   // ASFW_ANY
                    evenement.Set();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void Ecouter(string nomMutex, Action<string> recu)
        {
            EventWaitHandle evenement;
            try { evenement = new EventWaitHandle(false, EventResetMode.AutoReset, nomMutex + "-lien"); }
            catch { return; }
            new Thread(() =>
            {
                while (evenement.WaitOne())
                {
                    string lien = null;
                    try
                    {
                        lien = File.ReadAllText(Boite, Encoding.UTF8).Trim();
                        File.Delete(Boite);
                    }
                    catch { }
                    if (Lire(lien) != null) recu(lien);
                }
            }) { IsBackground = true, Name = "Liens cloudex://" }.Start();
        }
    }

    static class Chemins
    {
        public const string NomAppli = "Cloudex";   // et de l'exe (MajAppli.NomExe)
        public static readonly string Racine = Path.GetDirectoryName(Application.ExecutablePath);
        public static readonly string Exe = Path.Combine(Racine, MajAppli.NomExe);
        public static readonly string App = Path.Combine(Racine, "app");
        // Déclaré avant les chemins qui s'en servent.
        public static readonly string Groupe = Groupes.Depart(Racine, LienCloudex.Recus);
        public static readonly string RacineGroupe = Groupes.Dossier(Racine, Groupe);
        public static readonly string AppGroupe = Path.Combine(RacineGroupe, "app");
        public static readonly string Serveurs = Path.Combine(RacineGroupe, "serveurs");
        public static readonly string Java = Path.Combine(App, @"java\bin\java.exe");
        public static readonly string Bin = Path.Combine(App, "bin");
        public static readonly string Ui = Path.Combine(App, "ui");
        public static readonly string DonneesWebView = Path.Combine(App, "webview2");
        public static readonly string JournalAppli = Path.Combine(App, "journal-appli.txt");
        public static readonly string Sauvegardes = Path.Combine(RacineGroupe, "sauvegardes");
        public static readonly string Connexion = Path.Combine(AppGroupe, "connexion.txt");
        public static readonly string Invitation = Path.Combine(AppGroupe, "invitation.txt");
        public static readonly string Instance = Path.Combine(AppGroupe, "instance.txt");
        public static readonly string Moi = Path.Combine(AppGroupe, "moi.json");
        public static readonly string ListeServeurs = Path.Combine(AppGroupe, "serveurs.json");
        public static readonly string EtatsServeurs = Path.Combine(AppGroupe, "serveurs");
        public static readonly string IndexAppli = Path.Combine(App, "index-appli.json");
        public static readonly string VersionAppli = Path.Combine(App, "version-appli.txt");
        public static readonly string CleAdmin = Path.Combine(App, "src", "cle-admin.txt");
        public static readonly string CleAdminInstallee = Path.Combine(AppGroupe, "cle-admin.json");
        public static readonly string Cache = Path.Combine(App, "cache");

        // Exe ouvert depuis le zip sans l'extraire : Windows, WinRAR ou 7-Zip le mettent dans un dossier temporaire à eux.
        static readonly Regex Archive = new Regex(@"^(rar\$|7z[a-z]*[0-9a-f]{4}|temp\d+_|[^/\\]*\.(zip|rar|7z)([._]|[/\\]|$))", RegexOptions.IgnoreCase);
        public static bool DansUneArchive(string racine, string temp)
        {
            // GetFullPath : %TEMP% est parfois en nom court (PRENOM~1).
            if (Path.DirectorySeparatorChar == '\\') { racine = Path.GetFullPath(racine); temp = Path.GetFullPath(temp); }
            temp = temp.TrimEnd('/', '\\');
            return racine.StartsWith(temp, StringComparison.OrdinalIgnoreCase) && racine.Length > temp.Length + 1
                && (racine[temp.Length] == '\\' || racine[temp.Length] == '/') && Archive.IsMatch(racine.Substring(temp.Length + 1));
        }
    }

    static class Arrivee
    {
        const string Dans = "Cloudex/";   // tout le zip est sous ce dossier (paquet.ps1, publier-github.ps1)

        public static bool DepuisLeZip()
        {
            try
            {
                string profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string zip = Trouver(Application.ExecutablePath, new[] { Telechargements(profil), Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) });
                if (zip == null) return false;
                string[] range = null;
                using (var seul = new Mutex(false, "Cloudex-installation"))
                {
                    // Pas dans Documents : OneDrive y enverrait le monde pendant la partie.
                    Montrer(() =>
                    {
                        try { seul.WaitOne(); } catch (AbandonedMutexException) { }
                        try { range = Ranger(zip, Path.Combine(profil, Chemins.NomAppli), Installe()); }
                        finally { seul.ReleaseMutex(); }
                    });
                }
                Raccourci(range[0]);
                Process.Start(range[0], range[1] == null ? "" : "--groupe=" + range[1]);
                return true;
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Pas installé depuis le zip : " + ex.Message); return false; }
        }

        public static string Trouver(string exe, IEnumerable<string> dossiers)
        {
            string sha = null;
            var zips = dossiers.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase)
                .SelectMany(d => { try { return Directory.GetFiles(d, "*.zip"); } catch (UnauthorizedAccessException) { return new string[0]; } })
                .OrderByDescending(z => exe.IndexOf(Path.GetFileName(z), StringComparison.OrdinalIgnoreCase) >= 0).ThenByDescending(File.GetLastWriteTimeUtc);
            foreach (string z in zips)
            {
                try
                {
                    using (var zip = ZipFile.OpenRead(z))
                    {
                        var e = zip.GetEntry(Dans + MajAppli.NomExe);
                        if (e == null || e.Length != new FileInfo(exe).Length) continue;
                        if (sha == null) using (var f = File.OpenRead(exe)) sha = Empreinte(f);
                        using (var f = e.Open()) if (Empreinte(f) == sha) return z;
                    }
                }
                catch (InvalidDataException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        static string Empreinte(Stream f)
        {
            using (var s = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(s.ComputeHash(f));
        }

        public static string[] Ranger(string zip, string dossier, string installe)
        {
            string cloud = null, invitation, voulu = dossier;
            using (var z = ZipFile.OpenRead(zip))
            {
                foreach (string l in (Lire(z, "app/connexion.txt") ?? "").Split('\n')) if (l.StartsWith("url=")) cloud = l.Substring(4).Trim().TrimEnd('/');
                invitation = Lire(z, "app/invitation.txt");
            }
            string partiel = voulu + ".partiel";
            if (Directory.Exists(partiel)) Directory.Delete(partiel, true);
            if (installe != null && !Entiere(Path.GetDirectoryName(installe))) installe = null;
            for (int n = 2; ; n++)
            {
                foreach (string racine in new[] { installe == null ? null : Path.GetDirectoryName(installe), dossier })
                {
                    if (racine == null || !File.Exists(Path.Combine(racine, MajAppli.NomExe))) continue;
                    var tous = Groupes.Tous(racine);
                    // Sans cloud, le zip va à tous. Un cloud inconnu d'ici : chacun son dossier.
                    var g = cloud == null ? tous[0] : tous.FirstOrDefault(x => x.Url != null && Connexion.MemeCloud(x.Url, cloud));
                    if (g == null) continue;
                    if (!Entiere(racine)) Completer(zip, partiel, racine);
                    if (invitation != null) File.WriteAllText(Path.Combine(Groupes.Dossier(racine, g.Nom), "app", "invitation.txt"), invitation);
                    return new[] { Path.Combine(racine, MajAppli.NomExe), invitation == null ? null : g.Nom ?? "" };
                }
                if (!Directory.Exists(dossier)) break;
                dossier = voulu + " " + n;
            }
            ZipFile.ExtractToDirectory(zip, partiel);
            for (int essai = 1; ; essai++)
            {
                // L'antivirus lit encore ce qui vient d'arriver.
                try { Directory.Move(Path.Combine(partiel, Dans.TrimEnd('/')), dossier); break; }
                catch (IOException) { if (essai == 20) throw; Thread.Sleep(250); }
                catch (UnauthorizedAccessException) { if (essai == 20) throw; Thread.Sleep(250); }
            }
            Directory.Delete(partiel, true);
            return new[] { Path.Combine(dossier, MajAppli.NomExe), null };
        }

        // L'exe seul, posé sur le Bureau, n'est pas une installation.
        static bool Entiere(string racine)
        {
            return new[] { @"app/ui/index.html", @"app/bin/WebView2Loader.dll", @"app/bin/Microsoft.Web.WebView2.Core.dll", @"app/bin/Microsoft.Web.WebView2.WinForms.dll" }
                .All(f => File.Exists(Path.Combine(racine, f)));
        }

        // Ne remet que ce qui manque : les mondes et les réglages sont dans le même dossier.
        static void Completer(string zip, string partiel, string racine)
        {
            ZipFile.ExtractToDirectory(zip, partiel);
            string neuf = Path.Combine(partiel, Dans.TrimEnd('/'));
            foreach (string f in Directory.GetFiles(neuf, "*", SearchOption.AllDirectories))
            {
                string vers = Path.Combine(racine, f.Substring(neuf.Length + 1));
                if (File.Exists(vers)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(vers));
                File.Move(f, vers);
            }
            Directory.Delete(partiel, true);
        }

        static string Lire(ZipArchive zip, string nom)
        {
            var e = zip.GetEntry(Dans + nom);
            if (e == null) return null;
            using (var l = new StreamReader(e.Open())) return l.ReadToEnd();
        }

        static string Installe()
        {
            using (var cle = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\cloudex\shell\open\command"))
            {
                var m = Regex.Match(cle == null ? "" : cle.GetValue("") as string ?? "", "^\"([^\"]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
        }

        // Déplacé par la personne (autre disque) : Windows le note ici.
        static string Telechargements(string profil)
        {
            using (var cle = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
            {
                string d = cle == null ? null : cle.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                return string.IsNullOrEmpty(d) ? Path.Combine(profil, "Downloads") : Environment.ExpandEnvironmentVariables(d);
            }
        }

        static void Montrer(Action travail)
        {
            Exception rate = null;
            using (var f = new Form { Text = Chemins.NomAppli, FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(320, 84) })
            {
                f.Controls.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, Left = 20, Top = 46, Width = 280, Height = 14 });
                f.Controls.Add(new Label { Text = "Cloudex s'installe…", Left = 18, Top = 18, AutoSize = true });
                f.Shown += async (s, e) => { try { await Task.Run(travail); } catch (Exception ex) { rate = ex; } f.Close(); };
                f.ShowDialog();
            }
            if (rate != null) throw rate;
        }

        static void Raccourci(string exe)
        {
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(type);
                object lien = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Path.GetFileName(Path.GetDirectoryName(exe)) + ".lnk") });
                lien.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, lien, new object[] { exe });
                lien.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lien, new object[] { Path.GetDirectoryName(exe) });
                lien.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, lien, null);
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Raccourci pas posé : " + ex.Message); }
        }
    }

    // Les dossiers du monde, avant Minecraft 26.1 (world_nether et world_the_end à côté de world) et depuis
    // (world/dimensions/).
    static class MondeMinecraft
    {
        public static readonly string[] Dossiers = { "world/", "world_nether/", "world_the_end/" };

        public static string Dossier(string relatif)
        {
            return Dossiers.FirstOrDefault(d => relatif.StartsWith(d, StringComparison.OrdinalIgnoreCase));
        }

        // Un dossier du monde que la sauvegarde n'a pas (Nether et End des vieilles) reste celui du monde actuel.
        public static bool Remis(string relatif, IEnumerable<string> sauvegarde)
        {
            string dossier = Dossier(relatif);
            return dossier != null && sauvegarde.Any(k => k.StartsWith(dossier, StringComparison.OrdinalIgnoreCase));
        }

        // Un monde Fabric ouvert par Paper, ou sans ses mods, perdrait leurs blocs.
        public static bool DuLogiciel(string relatif)
        {
            return new[] { ListeMods.Fichier, Modpacks.Fichier, "server.jar", Logiciels.InstalleurNeo }.Contains(relatif, StringComparer.OrdinalIgnoreCase)
                || Regex.IsMatch(relatif, "^(mods|plugins)/[^/]+\\.jar$", RegexOptions.IgnoreCase);
        }

        public static string VersionDuMonde(Func<string, byte[]> lire)
        {
            var lus = ReglagesJeu.Lire(lire);
            return lus == null ? null : lus.Version;
        }

        // Oui dès que l'un des deux est moddé ou que la version du jeu change ; sinon les plugins d'aujourd'hui restent.
        public static bool LogicielRevient(Dictionary<string, Fichier> actuels, Func<string, byte[]> lireActuel,
            Dictionary<string, Fichier> sauves, Func<string, byte[]> lireSauve)
        {
            if (!actuels.ContainsKey(ListeMods.Fichier) && !sauves.ContainsKey(ListeMods.Fichier)) return false;
            var a = ListeMods.Lire(lireActuel(ListeMods.Fichier));
            var s = ListeMods.Lire(lireSauve(ListeMods.Fichier));
            if (!a.Modde && !s.Modde)
            {
                // Pas de liste avant le premier plugin choisi sur le site : la version se lit alors dans le monde.
                string avant = s.Minecraft ?? VersionDuMonde(lireSauve), ici = a.Minecraft ?? VersionDuMonde(lireActuel);
                if (avant == null || ici == null || avant == ici) return false;
            }
            if (sauves.Keys.Any(DuLogiciel)) return true;
            // Sauvegarde de ce PC d'avant la liste : elle n'a pas son Paper. Celui d'aujourd'hui sait l'ouvrir, pas Fabric.
            if (a.Modde) throw new Exception("cette sauvegarde est d'un serveur Paper. Repasse d'abord le serveur à Paper");
            return false;
        }
    }

    // Entrée texte du serveur : une ligne écrite, une commande, quoi que contiennent les noms dedans.
    class EntreeConsole : StreamWriter
    {
        public EntreeConsole(Stream flux) : base(flux, new UTF8Encoding(false)) { AutoFlush = true; NewLine = "\n"; }
        public override void WriteLine(string ligne) { base.WriteLine(Regex.Replace(ligne ?? "", "[\r\n]+", " ")); }
    }

    // Si l'appli plante, Windows ferme aussi les processus lancés (Java, serveur Palworld).
    static class GroupeProcessus
    {
#pragma warning disable 0649, 0169
        [StructLayout(LayoutKind.Sequential)]
        struct LimiteBase
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CompteursIo
        {
            public ulong a, b, c, d, e, f;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LimiteEtendue
        {
            public LimiteBase Base;
            public CompteursIo Io;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }
#pragma warning restore 0649, 0169

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateJobObject(IntPtr attributs, string nom);

        [DllImport("kernel32.dll")]
        static extern bool SetInformationJobObject(IntPtr job, int type, IntPtr info, uint taille);

        [DllImport("kernel32.dll")]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processus);

        static IntPtr job = IntPtr.Zero;

        public static void Rattacher(Process p)
        {
            try
            {
                if (job == IntPtr.Zero)
                {
                    job = CreateJobObject(IntPtr.Zero, null);
                    var info = new LimiteEtendue();
                    info.Base.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    int taille = Marshal.SizeOf(typeof(LimiteEtendue));
                    IntPtr ptr = Marshal.AllocHGlobal(taille);
                    Marshal.StructureToPtr(info, ptr, false);
                    SetInformationJobObject(job, 9, ptr, (uint)taille);
                    Marshal.FreeHGlobal(ptr);
                }
                AssignProcessToJobObject(job, p.Handle);
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct EtatEconomie
        {
            public uint Version, ControlMask, StateMask;
        }

        [DllImport("kernel32.dll")]
        static extern bool SetProcessInformation(IntPtr processus, int classe, ref EtatEconomie info, uint taille);

        // L'hôte joue souvent sur le même PC : son jeu ne doit pas faire attendre les autres joueurs. Pas
        // « Haute », qui passerait aussi devant Windows.
        public static void Prioriser(Process p)
        {
            try { p.PriorityClass = ProcessPriorityClass.AboveNormal; }
            catch { }
            SansEconomie(p);
        }

        // Windows 11 ralentit d'office un programme sans fenêtre ni son (EcoQoS, horloge fine ignorée) : un serveur
        // Palworld restait à 32 images/s au lieu de 60.
        static void SansEconomie(Process p)
        {
            try
            {
                // ProcessPowerThrottling (4) ; EXECUTION_SPEED (1) et IGNORE_TIMER_RESOLUTION (4)
                // coupés. Avant Windows 11, seul le premier existe.
                var e = new EtatEconomie { Version = 1, ControlMask = 0x5, StateMask = 0 };
                uint taille = (uint)Marshal.SizeOf(typeof(EtatEconomie));
                if (!SetProcessInformation(p.Handle, 4, ref e, taille))
                {
                    e.ControlMask = 0x1;
                    SetProcessInformation(p.Handle, 4, ref e, taille);
                }
            }
            catch { }
        }
    }

    static class DiagnosticAdresse
    {
        public class Resultat
        {
            public string Code, Probleme, Raison, Solution;
            public Dictionary<string, object> Vue()
            {
                return new Dictionary<string, object> { { "code", Code }, { "probleme", Probleme }, { "raison", Raison }, { "solution", Solution } };
            }
        }

        public static readonly Dictionary<string, string> PourLesAutres = new Dictionary<string, string>
        {
            { "box", "box fermée" }, { "parefeu", "pare-feu de Windows" },
        };

        static readonly Regex NomVpn = new Regex("(?i)vpn|wireguard|nordlynx|openvpn|tap-windows|wintun|warp|mullvad|surfshark|cyberghost|windscribe|hide\\.me|proton");

        public static string VpnActif()
        {
            try
            {
                foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (NomVpn.IsMatch(n.Description ?? "") || NomVpn.IsMatch(n.Name ?? ""))
                        return string.IsNullOrEmpty(n.Name) ? n.Description : n.Name;
                }
            }
            catch { }
            return null;
        }
    }

    static class Corrections
    {
        public static readonly string Fait = Path.Combine(Chemins.App, "antivirus-corrige.txt");

        // Le dossier de Cloudex, sauf s'il est un dossier commun (exe lancé depuis le Bureau ou
        // Téléchargements, racine d'un disque) : alors seulement app\.
        static string Dossier()
        {
            string r = Chemins.Racine.TrimEnd('\\', '/');
            var communs = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") };
            bool commun = Path.GetPathRoot(Chemins.Racine).TrimEnd('\\', '/') == r
                || communs.Any(d => !string.IsNullOrEmpty(d) && string.Equals(d.TrimEnd('\\', '/'), r, StringComparison.OrdinalIgnoreCase));
            return commun ? Chemins.App : Chemins.Racine;
        }

        public static string[] AExclure()
        {
            string d = Dossier();
            return d == Chemins.Racine ? new[] { d } : new[] { d, Application.ExecutablePath };
        }

        // Entre apostrophes pour PowerShell, qui prend aussi ‘ ’ ‚ ‛ pour des apostrophes.
        public static string Guillemets(string t)
        {
            return "'" + Regex.Replace(t, "['\u2018\u2019\u201A\u201B]", m => m.Value + m.Value) + "'";
        }

        // $av = 4 : Windows refuse l'exception.
        public static string Script()
        {
            return "$av = 0\ntry { Add-MpPreference -ExclusionPath " + Guillemets(Dossier()) + " } catch { $av = 4 }\n";
        }

        public static void Noter(string quoi)
        {
            try { File.WriteAllText(Fait, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " : " + quoi + "\r\n"); }
            catch { }
        }

    }

    static class Protections
    {
        // null : aucun, ou Windows ne le dit pas.
        public static string Antivirus(Action<string> journal) { return Actif("AntiVirusProduct", journal); }
        public static string Parefeu(Action<string> journal) { return Actif("FirewallProduct", journal); }

        static string Actif(string classe, Action<string> journal)
        {
            try
            {
                object localisateur = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true));
                object service = ConnexionDirecte.Appeler(localisateur, "ConnectServer", ".", @"root\SecurityCenter2");
                foreach (object p in (IEnumerable)ConnexionDirecte.Appeler(service, "ExecQuery", "SELECT displayName, productState FROM " + classe))
                {
                    string nom = ConnexionDirecte.Lire(p, "displayName") as string;
                    if (Autre(nom, Convert.ToInt64(ConnexionDirecte.Lire(p, "productState")))) return nom.Trim();
                }
            }
            catch (Exception ex) { journal("antivirus de ce PC illisible (" + classe + ") : " + (ex.InnerException ?? ex).Message); }
            return null;
        }

        // Actif : quatrième chiffre hexadécimal de l'état à 1 (0 : coupé, 2 : en pause, 3 : expiré). « Bitdefender » n'est pas Defender.
        public static bool Autre(string nom, long etat)
        {
            return !string.IsNullOrWhiteSpace(nom) && !Regex.IsMatch(nom, @"\bDefender\b", RegexOptions.IgnoreCase) && ((etat >> 12) & 0xF) == 1;
        }
    }

    // Sans règle du pare-feu pour Java, Paper reste sur 127.0.0.1 : Windows ouvrirait sinon sa fenêtre à chaque lancement.
    static class ConnexionDirecte
    {
        static string[][] Regles()
        {
            return new[] {
                new[] { "Cloudex Java (connexion directe)", Chemins.Java },
                new[] { "Cloudex Palworld (connexion directe)", Palworld.Exe },
                new[] { "Cloudex (sonde de la connexion directe)", Application.ExecutablePath } };
        }

        public static bool ParefeuPret(bool palworld)
        {
            return ParefeuOuvert(palworld ? Palworld.Exe : Chemins.Java, palworld ? 17 : 6) && ParefeuOuvert(Application.ExecutablePath, 6);
        }
        const string Description = "Cloudex (connexion directe)";

        internal static object Lire(object o, string nom) { return o.GetType().InvokeMember(nom, BindingFlags.GetProperty, null, o, null); }
        internal static object Appeler(object o, string nom, params object[] args) { return o.GetType().InvokeMember(nom, BindingFlags.InvokeMethod, null, o, args); }

        // Les objets COM de Windows (pare-feu, UPnP) veulent un appartement unique (STA).
        static T EnSta<T>(Func<T> f)
        {
            T r = default(T);
            Exception erreur = null;
            var fil = new Thread(() => { try { r = f(); } catch (Exception ex) { erreur = ex; } });
            fil.SetApartmentState(ApartmentState.STA);
            fil.IsBackground = true;
            fil.Start();
            if (!fil.Join(60000)) throw new TimeoutException("Windows n'a pas répondu à temps.");
            if (erreur != null) throw erreur is TargetInvocationException && erreur.InnerException != null ? erreur.InnerException : erreur;
            return r;
        }

        // Une règle de blocage l'emporte sur celles qui autorisent.
        public static bool ParefeuOuvert(string programme, int protocoleVoulu)
        {
            try
            {
                return EnSta(() =>
                {
                    var t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                    if (t == null) return false;
                    object politique = Activator.CreateInstance(t);
                    // Profils du réseau en cours (Privé, Public…) : une règle faite pour « Privé » seulement
                    // ne laisse rien entrer quand Windows classe le câble en « Public ».
                    int profils = 0x7FFFFFFF;
                    try { profils = Convert.ToInt32(Lire(politique, "CurrentProfileTypes")); }
                    catch { }
                    bool permis = false;
                    foreach (object regle in (IEnumerable)Lire(politique, "Rules"))
                    {
                        string app = Lire(regle, "ApplicationName") as string;
                        if (string.IsNullOrEmpty(app)) continue;
                        try { if (!string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(app)), Path.GetFullPath(programme), StringComparison.OrdinalIgnoreCase)) continue; }
                        catch { continue; }
                        if (!(bool)Lire(regle, "Enabled") || Convert.ToInt32(Lire(regle, "Direction")) != 1) continue;
                        if ((Convert.ToInt32(Lire(regle, "Profiles")) & profils) == 0) continue;
                        int protocole = Convert.ToInt32(Lire(regle, "Protocol"));
                        if (protocole != protocoleVoulu && protocole != 256) continue;
                        if (Convert.ToInt32(Lire(regle, "Action")) == 0) return false;
                        permis = true;
                    }
                    return permis;
                });
            }
            catch { return false; }
        }

        // null : fait ; sinon ce qu'il faut dire.
        // Le même accord pose l'exception de l'antivirus (Corrections.Script) : un seul « Oui ».
        public static string OuvrirParefeu()
        {
            var script = new StringBuilder("$ErrorActionPreference='Stop'\n" + Corrections.Script() + "try {");
            // Les règles « Bloquer », posées par Windows quand on ferme sa fenêtre d'accès, l'emportent sur « Autoriser ».
            // Le nom de règle est commun à toutes les copies de Cloudex : ne remplacer que celle de cette copie, ou d'une
            // copie disparue.
            foreach (var r in Regles())
                script.Append(" Get-NetFirewallApplicationFilter -Program " + Corrections.Guillemets(r[1]) + " -ErrorAction SilentlyContinue | Get-NetFirewallRule |" +
                              " Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Block' } | Remove-NetFirewallRule;")
                      .Append(" Get-NetFirewallRule -DisplayName " + Corrections.Guillemets(r[0]) + " -ErrorAction SilentlyContinue | Where-Object {" +
                              " $p = [Environment]::ExpandEnvironmentVariables(($_ | Get-NetFirewallApplicationFilter).Program);" +
                              " $p -eq " + Corrections.Guillemets(r[1]) + " -or -not (Test-Path -LiteralPath $p) } | Remove-NetFirewallRule;")
                      .Append(" New-NetFirewallRule -DisplayName " + Corrections.Guillemets(r[0]) + " -Direction Inbound -Program " + Corrections.Guillemets(r[1]) +
                              " -Action Allow -Profile Any | Out-Null;");
            script.Append(" } catch { exit 3 }\nexit $av\n");
            var infos = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script.ToString())))
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                using (var p = Process.Start(infos))
                {
                    if (p == null) return "Windows n'a pas lancé le réglage.";
                    if (!p.WaitForExit(60000)) return "Le réglage n'a pas répondu à temps.";
                    // 4 : pare-feu réglé, exception de l'antivirus refusée (autre antivirus) : pas redemandée.
                    if (p.ExitCode == 4) Corrections.Noter("exception refusée par Windows (autre antivirus ?)");
                    else if (p.ExitCode != 0) return "Windows a refusé la règle du pare-feu (code " + p.ExitCode + ").";
                    else Corrections.Noter("exception ajoutée avec l'accord du premier hébergement");
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return ex.NativeErrorCode == 1223 ? "Tu as refusé l'accord de Windows. Rien n'a changé." : "Le réglage n'a pas pu se lancer : " + ex.Message;
            }
            catch (Exception ex) { return "Le réglage n'a pas pu se lancer : " + ex.Message; }
            return null;
        }

        public static string IpLocale()
        {
            using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp))
            {
                s.Connect("1.1.1.1", 53);
                return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
            }
        }

        static object Redirections(Func<bool> continuer)
        {
            var t = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
            if (t == null) return null;
            object nat = Activator.CreateInstance(t);
            // Windows cherche la box en arrière-plan : la liste peut manquer au premier appel.
            for (var montre = Stopwatch.StartNew(); montre.ElapsedMilliseconds < Box.DureeLente && (continuer == null || continuer()); Thread.Sleep(250))
            {
                object c = Lire(nat, "StaticPortMappingCollection");
                if (c != null) return c;
            }
            return null;
        }

        static object Redirection(object liste, int externe, string proto)
        {
            // Item est une propriété à paramètres : propget, pas un appel de méthode.
            try { return liste.GetType().InvokeMember("Item", BindingFlags.GetProperty | BindingFlags.InvokeMethod, null, liste, new object[] { externe, proto }); }
            catch { return null; }
        }

        // Tout cherche en même temps, mais un seul ouvre à la fois. Le message de l'exception est la raison montrée à l'hôte.
        public static Box.Ouverture Ouvrir(string proto, int externe, int interne, string ipLocale, Action<string> journal, string passerelle = null)
        {
            var attente = new TaskCompletionSource<bool>();
            Task<bool> aOuvrir = attente.Task;   // Box a-t-elle renoncé ?
            passerelle = passerelle ?? Box.Passerelle(ipLocale);
            var windows = Task.Run(() => OuvrirWindows(proto, externe, interne, ipLocale, aOuvrir));
            var tardives = Task.Run(() => passerelle == null || ServieVite(aOuvrir) ? new List<string>() : Box.Chercher(ipLocale, passerelle, Box.DureeLente));
            // Une erreur de celle dont on se passe n'est pas un plantage.
            Task.WhenAll(windows, tardives).ContinueWith(t => t.Exception);
            try { return Box.Ouvrir(proto, externe, interne, ipLocale, passerelle, journal); }
            catch (InvalidOperationException ex)
            {
                if (ex.Message != "upnp") throw;
                attente.SetResult(true);
            }
            finally { attente.TrySetResult(false); }
            Func<string, Func<Box.Ouverture>, Box.Ouverture> par = (nom, ouvrir) =>
            {
                try
                {
                    var o = ouvrir();
                    if (journal != null) journal(nom + " : port " + proto + " " + externe + " ouvert");
                    return o;
                }
                catch (Exception ex)
                {
                    if (journal != null) journal(nom + " : " + ex.Message);
                    if (ex is InvalidOperationException && (ex.Message == "port-pris" || ex.Message == "ip")) throw;
                    return null;
                }
            };
            var faite = par("Windows", () =>
            {
                string ip = windows.GetAwaiter().GetResult() ?? OuvrirWindows(proto, externe, interne, ipLocale, null);
                if (Box.Privee(ip)) { FermerWindows(proto, externe, ipLocale); throw new InvalidOperationException("ip"); }
                return new Box.Ouverture { Methode = "windows", Proto = proto, Externe = externe, Interne = interne, IpLocale = ipLocale, IpExterne = ip };
            }) ?? par("UPnP, réponse tardive", () => Box.OuvrirUpnp(proto, externe, interne, ipLocale, passerelle, tardives.GetAwaiter().GetResult(), false));
            if (faite == null) throw new InvalidOperationException("upnp");
            return faite;
        }

        static bool ServieVite(Task<bool> aOuvrir) { return aOuvrir.Wait(1000) && !aOuvrir.Result; }

        // Pour les jeux qui ne lisent pas le SRV. Null si la box refuse (port déjà pris…) ou donne une autre IP.
        public static Box.Ouverture Ouvrir25565(int interne, Box.Ouverture principale, string ipLocale, Action<string> journal)
        {
            if (principale.Externe == 25565) return null;
            // PCP et NAT-PMP rangent une redirection par port interne : une seconde vers Paper remplacerait
            // (et sa fermeture supprimerait) celle de l'emplacement. UPnP seulement (box ou Windows).
            if (principale.Methode != "upnp" && principale.Methode != "main" && principale.Methode != "windows") return null;
            Box.Ouverture o;
            try { o = Ouvrir("TCP", 25565, interne, ipLocale, null); }
            catch (Exception ex) { journal("[Appli] Connexion directe : port 25565 pas ouvert sur la box (" + ex.Message + ")."); return null; }
            if (o.IpExterne == principale.IpExterne) return o;
            try { Fermer(o); } catch { }
            return null;
        }

        // [0] en TCP (signalisation), [1] en UDP (jeu). Null si la box en refuse un ou donne une autre IP.
        public static Box.Ouverture[] OuvrirBedrock(int port, Box.Ouverture principale, string ipLocale, Action<string> journal)
        {
            var faites = new List<Box.Ouverture>();
            try
            {
                foreach (var proto in new[] { "TCP", "UDP" })
                {
                    var o = Ouvrir(proto, port, port, ipLocale, null);
                    faites.Add(o);
                    if (o.IpExterne != principale.IpExterne) throw new InvalidOperationException("ip");
                }
                return faites.ToArray();
            }
            catch (Exception ex)
            {
                journal("[Appli] Connexion directe : port Bedrock " + port + " pas ouvert sur la box (" + ex.Message + "), les joueurs Bedrock ne peuvent pas entrer.");
                foreach (var o in faites) try { Fermer(o); } catch { }
                return null;
            }
        }

        public static Box.Ouverture Renouveler(Box.Ouverture o)
        {
            if (o.Methode != "windows") return Box.Renouveler(o);
            string ip = OuvrirWindows(o.Proto, o.Externe, o.Interne, o.IpLocale, null);
            return new Box.Ouverture { Methode = o.Methode, Proto = o.Proto, Externe = o.Externe, Interne = o.Interne, IpLocale = o.IpLocale, IpExterne = ip };
        }

        public static void Fermer(Box.Ouverture o)
        {
            if (o.Methode == "windows") FermerWindows(o.Proto, o.Externe, o.IpLocale);
            else Box.Fermer(o);
        }

        static string OuvrirWindows(string proto, int externe, int interne, string ipLocale, Task<bool> aOuvrir)
        {
            return EnSta(() =>
            {
                if (aOuvrir != null && ServieVite(aOuvrir)) return null;
                object liste = Redirections(aOuvrir == null ? (Func<bool>)null : () => !aOuvrir.IsCompleted || aOuvrir.Result);
                if (aOuvrir != null && !(aOuvrir.Wait(40000) && aOuvrir.Result)) return null;
                if (liste == null) throw new Exception("la box ne répond pas");
                object deja = Redirection(liste, externe, proto);
                if (deja != null)
                {
                    if (!string.Equals(Lire(deja, "InternalClient") as string, ipLocale, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("port-pris");
                    Appeler(liste, "Remove", externe, proto);
                }
                object r = Appeler(liste, "Add", externe, proto, interne, ipLocale, true, Description);
                string ip = r != null ? Lire(r, "ExternalIPAddress") as string : null;
                if (string.IsNullOrEmpty(ip)) throw new InvalidOperationException("ip");
                return ip;
            });
        }

        // Referme le port, s'il mène toujours à ce PC et vient de Cloudex.
        static void FermerWindows(string proto, int externe, string ipLocale)
        {
            try
            {
                EnSta(() =>
                {
                    object liste = Redirections(null);
                    object r = liste != null ? Redirection(liste, externe, proto) : null;
                    if (r != null && string.Equals(Lire(r, "InternalClient") as string, ipLocale, StringComparison.OrdinalIgnoreCase)
                        && Lire(r, "Description") as string == Description)
                        Appeler(liste, "Remove", externe, proto);
                    return true;
                });
            }
            catch { }
        }

        public static string Texte(string raison)
        {
            switch (raison)
            {
                case "upnp": return "ta box n'ouvre pas de port toute seule";
                case "port-pris": return "le port est déjà ouvert vers un autre appareil de ta box";
                case "ip": return "ta box n'a pas d'adresse IPv4 à elle (adresse partagée ou deuxième box)";
                case "injoignable": return "ton PC ne répond pas depuis Internet";
                case "parefeu": return "Windows ne laisse pas entrer les joueurs";
                case "pas-de-dns": return "l'adresse de ce serveur est faite à la main";
                case "adresse-locale": return "ta box remplace l'adresse de tes potes par une adresse locale";
                case "garde": return "le serveur n'était pas encore prêt pour ça, Cloudex le prépare pour la prochaine fois";
                default: return "un petit souci passager (" + raison + "), Cloudex réessaiera";
            }
        }
    }

    partial class FenetrePrincipale : Form
    {
        enum Etat { Arrete, Synchro, Demarrage, EnLigne, Arret, Envoi }

        static readonly string[] NomsEtats = { "arrete", "synchro", "demarrage", "enligne", "arret", "envoi" };
        static readonly Color Fond = Color.FromArgb(14, 15, 17);
        static readonly Regex Ansi = new Regex(@"\x1B\[[0-9;?]*[A-Za-z]");
        // Les détections lisent depuis la fin de l'en-tête (jamais « [Not Secure] ») : le chat (« <Bob> … ») n'y ressemble jamais.
        static readonly Regex EnTete = new Regex(@"^[>\s]*\[(?:[^\]\s]{1,16} )?\d\d:\d\d:\d\d(?:\.\d{3})?(?: |\] \[[^\]]{1,100}/)(?:INFO|WARN|ERROR)\](?: \[[A-Za-z0-9_.$/-]{1,80}\])?: (?:\[(?!Not Secure\])[A-Za-z0-9_.-]{1,32}(?: [A-Za-z0-9_.-]{1,32})?\] ){0,3}");
        // « System chat: » depuis Paper 26.3. Au-delà de l'ASCII : un pseudo Xbox s'écrit dans tous les alphabets.
        static readonly Regex Rejoint = new Regex(@"^(?:System chat: )?([A-Za-z0-9_.\u00c0-\uffff]{1,16}) joined the game$");
        static readonly Regex Quitte = new Regex(@"^(?:System chat: )?([A-Za-z0-9_.\u00c0-\uffff]{1,16}) left the game$");
        static readonly Regex Pret = new Regex(@"^Done \(");
        static readonly Regex Sauvegardee = new Regex(@"^(?:System chat: )?Saved the game$");
        // Geyser inscrit chez Warden (NetherNet) : « Registered with the external signaling service. Players
        // can join at https://… (instance …). ».
        static readonly Regex AdresseWarden = new Regex(@"^(?:Registered with the external signaling service\. )?Players can join at (?:https://)?([A-Za-z0-9.-]+)(?::(\d+))?/? \(instance");
        static readonly Regex LienWarden = new Regex(@"https://panel\.warden\.cloud/claim/\S+");
        const int MaxHistorique = 800;
        const int MinutesEntreEnvois = 2;
        // Plus long ne sert à rien : le jeu change vite d'autres tronçons.
        const int SecondesAvantFlush = 5;
        const int MinutesPourReprendre = 3;
        const int MinutesServeurVide = 10;
        const int MinutesAvantHoteParti = 3;
        int departsHote;
        const int SecondesAvantArretAuto = 120;
        const int MinutesAttenteRepreneur = 4;

        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint drapeaux);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr fenetre, int attribut, ref int valeur, int taille);

        [StructLayout(LayoutKind.Sequential)]
        struct EtatMemoire
        {
            public uint Taille, Charge;
            public ulong TotalPhys, DispoPhys, TotalPagination, DispoPagination, TotalVirtuel, DispoVirtuel, DispoEtendu;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref EtatMemoire etat);

        readonly Options options;
        readonly bool apercu;
        WebView2 vue;
        readonly System.Windows.Forms.Timer minuteurConsole, minuteurNuage;
        bool pageprete, initialise;

        Etat etat = Etat.Arrete;
        string detail = "Clique sur « Héberger chez moi » pour lancer le serveur sur ce PC.";
        string bedrockHote, bedrockPort;
        string annonceBedrock;
        int portBedrock;
        bool bedrockReseau;
        int lancement;           // numéro du lancement du serveur : les minuteurs d'un lancement passé ne font rien
        bool nxsOccupe;
        DateTime nxsDepuis;
        bool nxsEchec;
        bool annonceDonnee;
        bool annonceEnAttente, nxsRessaye;
        string adresseEtat = "";   // connexion, ok, erreur ou desactive
        string derniereSauvegarde;
        long debutEnLigne;
        int maxJoueurs = 20;
        readonly SortedSet<string> joueurs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> historique = new List<string>();
        readonly List<string> aEnvoyer = new List<string>();

        Process serveur;
        DiagnosticAdresse.Resultat souciAdresse;
        Action diagnostiquerAdresse;
        bool directPrevu, reglageDirectEnCours, gardeDirect;
        string directEtat = "", directRaison;
        string directEtape;
        DateTime dernierEssaiDirect;
        // null : règle du pare-feu pas encore lue. Refusée : plus redemandée au clic sur « Héberger » jusqu'à la fermeture
        // de l'appli.
        bool? parefeuJava, parefeuPal;
        bool parefeuRefuse;
        Box.Ouverture directOuverture;
        Box.Ouverture direct25565;
        Box.Ouverture[] directBedrock;
        bool directBedrockVerifie;
        StreamWriter entreeServeur;
        bool aEteEnLigne, fermetureDemandee, fermetureForcee;
        int port = 25005;

        InfosServeur actuel;
        SynchroServeur synchro;
        ServeurLocal Ici { get { return synchro != null ? synchro.Ici : ServeurLocal.Pour(actuel.Id); } }
        bool codeRefuse;
        string reprise;
        bool invitation;
        bool migration;
        bool migrationEnCours, autresEnCours, autoLance;
        DateTime prochaineMigration, prochainesInfos, autresLus, prochainSignalAcces;
        int serveursSignales;
        bool accesEnCours;
        readonly HashSet<string> demandesVues = new HashSet<string>();
        readonly Dictionary<string, object> etatsAutres = new Dictionary<string, object>();
        readonly Dictionary<string, Tuple<DateTime, Dictionary<string, object>>> derniersEtats = new Dictionary<string, Tuple<DateTime, Dictionary<string, object>>>();
        bool suppressionEnCours;

        readonly Moi moi = Moi.Charger();
        readonly SemaphoreSlim verrouEnvoi = new SemaphoreSlim(1, 1);
        Task premierEnvoi;
        Task avance;
        CancellationTokenSource annulAvance;
        long avanceGeneration = -1;
        DateTime prochaineAvance;
        readonly List<string> dureesLancement = new List<string>();
        readonly System.Diagnostics.Stopwatch chronoLancement = new System.Diagnostics.Stopwatch();
        bool cacheJavaEnCours;
        CancellationTokenSource annulCacheJava;
        string cacheJavaVu;
        DateTime prochainCacheJava = DateTime.Now.AddMinutes(1);
        Dictionary<string, object> distant;
        string erreurNuage;
        string jeton;
        bool perdu;
        bool passage, transfert, passageExpire, fermerApresPassage;
        long passageDepuis;
        bool attentePret;
        bool relais;
        DateTime relaisDepuis;
        string relaisAvancee;
        DateTime prochainBattement;
        bool prechargeEnCours;
        bool prechargeImpossible;
        bool renoncementDit, renoncementEnCours;
        long pretAnnonce = -1;
        bool envoiRate;
        bool passerApresEnvoi;
        // « Annuler » n'apparaît qu'au bout de 2 s : un double clic sur « Héberger chez moi » annulerait aussitôt.
        bool demarrageEnCours, demarrageAnnule;
        DateTime debutDemarrage, finAnnulation;
        CancellationTokenSource annulDemarrage;
        const int SecondesAvantAnnuler = 2;
        bool majEnCours, rattrapageFait, premierSondage = true, autoEnAttente;
        DateTime prochainRattrapage;
        int essaisRattrapage;
        bool malgreCoupure, partieMiseDeCote, repriseDite;   // malgreCoupure : lu (et remis à faux) au début de Demarrer
        const int SecondesHoteMuet = 60;        // l'hébergeur donne signe toutes les 20 s
        string alerte;
        string progTexte;
        long progFait, progTotal;
        DateTime derniereProg;
        DateTime prochainSignal, prochainSondage, prochaineSynchro, prochaineMaj, prochainEssaiEnvoi;
        bool signalEnCours, sondageEnCours, synchroEnCours, activite;
        TaskCompletionSource<bool> attenteSauvegarde;

        List<string> pluginsEnRetard;
        long pluginsGeneration = -1;
        DateTime prochainsPlugins;
        bool pluginsEnCours, majPluginsEnCours;
        bool reglagesEnCours;
        bool retourEnCours;
        bool retourDemande, garderApresRetour;
        string retourApres;
        int pluginsVerification;
        Manifeste pluginsManifeste;

        bool consolesInstallees;
        string consoleCompte;
        Dictionary<string, object> consoleConnexion;
        string consoleAlerte;
        bool ouvrirConsoles;
        CancellationTokenSource arretConsoles;

        bool creationEnCours;
        CancellationTokenSource annulCreation;
        bool adresseEnCours;

        DateTime videDepuis = DateTime.MinValue;
        long arretAutoA;
        bool arretAutoFait;
        ApiPalworld apiPalworld;
        List<Dictionary<string, object>> joueursPalworld = new List<Dictionary<string, object>>();
        DateTime prochainPalworld, palworldDepuis;
        bool palworldEnCours;
        MesurePalworld mesurePalworld;
        DemarrageRapide.Lancement demarrageRapide;
        string DossierAot { get { return Path.Combine(Path.GetDirectoryName(Ici.Manifeste), "aot"); } }
        DateTime prochaineMesurePalworld;
        // null tant que pas lue pour ce lancement, puis « absente », « a-lancer », « en-pause », « en-cours » ou « finie ».
        string pregen;
        DateTime pregenReponse = DateTime.MinValue;
        bool EstPalworld { get { return actuel != null && actuel.Palworld; } }

        string DetailRepos { get { return "Clique sur « Héberger chez moi » pour lancer le serveur sur ce PC."; } }

        public FenetrePrincipale(Options options)
        {
            this.options = options;
            apercu = options.Apercu;
            MesServeurs.Apercu = apercu;
            float echelle = DeviceDpi / 96f;
            Text = Chemins.NomAppli;
            // L'icône complète (ressource de compiler.ps1) : Windows y prend le 16 px dessiné à part, pas le 32 px réduit.
            try
            {
                byte[] icone = Ressources.Lire("icone.ico");
                Icon = icone != null ? new Icon(new MemoryStream(icone)) : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }
            BackColor = Fond;
            ClientSize = new Size((int)(1000 * echelle), (int)(820 * echelle));
            MinimumSize = new Size((int)(560 * echelle), (int)(560 * echelle));
            StartPosition = FormStartPosition.CenterScreen;

            Program.ArretUrgence = ArretUrgence;
            Plantage.Joueurs = () => joueurs;
            Resize += (o, e) => SuivreFenetre();

            minuteurConsole = new System.Windows.Forms.Timer { Interval = 120 };
            minuteurConsole.Tick += (o, e) => EnvoyerConsole();
            minuteurConsole.Start();
            minuteurNuage = new System.Windows.Forms.Timer { Interval = 1000 };
            minuteurNuage.Tick += (o, e) => TicNuage();
            Nuage.Absent = () => Ui(() => { var t = ChercherManques(); });
            minuteurNuage.Tick += (o, e) => { SuivreSite(DateTime.Now); SuivreHorloge(DateTime.Now); };

            Admin.Charger();
            if (!apercu && Program.NomMutex != null) LienCloudex.Ecouter(Program.NomMutex, lien => Ui(() => LienDuSite(lien)));
            if (!apercu)
            {
                MajAppli.Nettoyer();
                Migration.Locale(Journal);
                MesServeurs.Charger();
                ReprendreConfiance();
                migration = MesServeurs.Liste.Count == 0 && !string.IsNullOrEmpty(Connexion.Cle);
            }
            ecranVoulu = options.Ecran;
            rangee = !apercu && (SuiviDansLOnglet(options.Lien) || (options.Rangee && ResteEnSommeil));
            rangerApresLien = !rangee && LienCloudex.Relie(options.Lien);
            if (!rangee) CreerVue();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int oui = 1, couleur = 0x00110F0E, texte = 0x00F1EEEC;
            DwmSetWindowAttribute(Handle, 20, ref oui, 4);
            DwmSetWindowAttribute(Handle, 35, ref couleur, 4);
            DwmSetWindowAttribute(Handle, 36, ref texte, 4);
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ReglerChargeurVue();
            if (vue != null) await OuvrirVue();
        }

        // Une seule fois : WebView2 refuse ce réglage une fois son chargeur chargé. Sans fenêtre aussi : la conversion
        // d'une partie Palworld ouvre sa propre vue.
        bool chargeurRegle;
        void ReglerChargeurVue()
        {
            if (chargeurRegle) return;
            chargeurRegle = true;
            try { CoreWebView2Environment.SetLoaderDllFolderPath(Chemins.Bin); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Dossier des DLL de WebView2 refusé : " + ex.Message); }
        }

        async Task OuvrirVue()
        {
            int n = ++numeroVue;
            try
            {
                await PreparerVue();
                dossiersMontres = false;
                if (n != numeroVue || IsDisposed) return;
                var coeur = vue.CoreWebView2;
                coeur.Settings.AreDefaultContextMenusEnabled = false;
                coeur.Settings.AreDevToolsEnabled = false;
                coeur.Settings.IsZoomControlEnabled = false;
                coeur.Settings.IsStatusBarEnabled = false;
                coeur.Settings.AreBrowserAcceleratorKeysEnabled = false;
                coeur.WebMessageReceived += MessageRecu;
                coeur.NewWindowRequested += (o, a) => { a.Handled = true; LienSuivi(a.Uri, a.IsUserInitiated); };
                coeur.NavigationStarting += NavigationDemandee;
                coeur.NavigationCompleted += NavigationFinie;
                coeur.FrameNavigationStarting += (o, a) =>
                {
                    if (!PageDuSite(a.Uri)) { a.Cancel = true; LienSuivi(a.Uri, a.IsUserInitiated); }
                };
                coeur.ProcessFailed += VueEnPanne;
                await ChargerVue();
            }
            catch (Exception ex)
            {
                if (n != numeroVue || IsDisposed) return;
                Program.JournalFichier("[Appli] WebView2 n'a pas pu s'ouvrir : " + ex);
                MessageBox.Show(this, "Impossible d'afficher l'interface (WebView2) :\n" + ex.Message,
                    Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Juste après une mise à jour, WebView2 refuse tant que l'ancienne appli n'a pas fermé la sienne (autres options) : on
        // réessaie, puis sans options. Le port de pilotage passe par ici : en administrateur, l'appli ne le reçoit pas autrement.
        string OptionsVue
        {
            get { return "--disk-cache-size=20971520 --disable-component-update" + (options.PortVue > 0 ? " --remote-debugging-port=" + options.PortVue : ""); }
        }
        async Task PreparerVue()
        {
            // Restes d'avant ces options. Tenus par une appli qui finit de se fermer : au prochain lancement.
            foreach (var reste in new[] { "component_crx_cache", "Subresource Filter" })
                try { Directory.Delete(Path.Combine(Chemins.DonneesWebView, "EBWebView", reste), true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            for (int essai = 1; ; essai++)
            {
                try
                {
                    var environnement = await CoreWebView2Environment.CreateAsync(null, Chemins.DonneesWebView, essai <= 15 ? new CoreWebView2EnvironmentOptions(OptionsVue) : null);
                    await vue.EnsureCoreWebView2Async(environnement);
                    return;
                }
                catch (COMException ex)
                {
                    if (ex.ErrorCode != unchecked((int)0x8007139F) || essai >= 18) throw;   // ERROR_INVALID_STATE
                }
                await Task.Delay(300);
                var refusee = vue;
                vue = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Fond, Visible = refusee.Visible };
                Controls.Add(vue);
                Controls.Remove(refusee);
                refusee.Dispose();
            }
        }

        DateTime derniereRelanceVue = DateTime.MinValue;
        int relancesVue;
        void VueEnPanne(object sender, CoreWebView2ProcessFailedEventArgs a)
        {
            // Par le nom : la version des DLL de WebView2 de app\bin n'a peut-être pas toutes les sortes.
            string sorte = a.ProcessFailedKind.ToString();
            Program.JournalFichier("[Appli] WebView2 en panne : " + sorte + ".");
            bool navigateur = sorte == "BrowserProcessExited";
            bool page = sorte == "RenderProcessExited" || sorte == "RenderProcessUnresponsive" || sorte == "FrameRenderProcessExited";
            if (!navigateur && !page) return;
            Ui(() => RelancerVue(navigateur));
        }

        async void RelancerVue(bool navigateur)
        {
            if (IsDisposed || vue == null) return;
            if ((DateTime.Now - derniereRelanceVue).TotalMinutes >= 1) relancesVue = 0;
            if (++relancesVue > 3) return;
            derniereRelanceVue = DateTime.Now;
            pageprete = false;
            try
            {
                if (!navigateur && vue.CoreWebView2 != null) { vue.Reload(); return; }
                var ancienne = vue;
                vue = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Fond, Visible = ancienne.Visible };
                Controls.Add(vue);
                Controls.Remove(ancienne);
                try { ancienne.Dispose(); } catch { }
                await OuvrirVue();
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Interface pas relancée : " + ex.Message); }
        }

        void MessageRecu(object sender, CoreWebView2WebMessageReceivedEventArgs a)
        {
            if (!a.Source.StartsWith(FenetreSite.Locale)) { MessageDuSite(a); return; }
            dernierGeste = DateTime.Now;
            Dictionary<string, object> message;
            try { message = Json.Serialiseur.DeserializeObject(a.WebMessageAsJson) as Dictionary<string, object>; }
            catch { return; }
            string action = Json.Texte(message, "action");
            string texte = Json.Texte(message, "texte");
            // Action préparée pour un autre serveur que celui affiché (changé sans la page) : refusée.
            string pour = Json.Texte(message, "pour");
            if (pour != null && (actuel == null || actuel.Id != pour))
            {
                RefuserAutreServeur(action);
                return;
            }
            switch (action)
            {
                case "pret":
                    bool premiere = !initialise;
                    initialise = pageprete = true;
                    vueEndormie = false;
                    EnvoyerEtat();
                    Poster(new Dictionary<string, object> { { "type", "console" }, { "lignes", LignesPermises(historique).ToArray() } });
                    aEnvoyer.Clear();
                    if (apercu) { RemplirApercu(); break; }
                    PosterEcran();
                    MontrerRapport();
                    if (!premiere) { if (installation != null) Poster(installation.Vue()); break; }
                    Initialiser();
                    break;
                case "rapport":
                    RepondreRapport(Json.Vrai(message, "oui"));
                    break;
                case "code":
                    AjouterCode(texte);
                    break;
                case "reparer":
                    Reparer(texte);
                    break;
                case "reparerCloud":
                    ReparerCloud();
                    break;
                case "ouvrirAilleurs":
                    string pasOuvert = OuvrirAilleurs(Json.Texte(message, "groupe"), Json.Texte(message, "id"));
                    if (pasOuvert != null) MontrerRefus(pasOuvert);
                    break;
                case "creerChezMoi":
                    string pasCree = CreerChezMoi();
                    if (pasCree != null) MontrerRefus(pasCree);
                    break;
                case "premierServeur":
                    CreerPremier(Json.Texte(message, "domaine"));
                    break;
                case "premierAnnuler":
                    AnnulerPremier();
                    break;
                case "revenirAuGroupe":
                    RevenirAuGroupe();
                    break;
                case "installer":
                    Installer();
                    break;
                case "installerAnnuler":
                    demandeInstallation++;
                    if (arretInstallation != null) arretInstallation.Cancel();
                    else if (installation != null && !installation.Finie) CompteCloudflare.Oublier();
                    installation = null;
                    break;
                case "installerInscription":
                    OuvrirCloudflare("https://dash.cloudflare.com/sign-up");
                    break;
                case "installerPage":
                    if (installation != null) installation.OuvrirPage();
                    break;
                case "installerCompte":
                    if (installation != null) installation.Choisir(Json.Texte(message, "id"));
                    break;
                case "majCloud":
                    MettreCloudAJour(true);
                    break;
                case "compte":
                    OuvrirCompte();
                    break;
                case "stockage":
                    OuvrirStockage();
                    break;
                case "stockageReconnecter":
                    ReconnecterStockage();
                    break;
                case "viderCache":
                    ViderCache();
                    break;
                case "compteUtiliser":
                    UtiliserPhrase(texte);
                    break;
                case "compteCouper":
                    CouperAgent(Json.Texte(message, "agent"));
                    break;
                case "lienServeur":
                    var propose = lienEnAttente;
                    lienEnAttente = null;
                    if (propose != null && Json.Vrai(message, "ok")) { NoterConfiance(NoteConfianceDe(propose.Id), Connexion.Url); AjouterServeur(propose); }
                    else LienRefuse();
                    break;
                case "supprimerServeur":
                    SupprimerServeur();
                    break;
                case "choisir":
                    var choisi = MesServeurs.Trouver(Json.Texte(message, "id"));
                    if (choisi != null && (actuel == null || choisi.Id != actuel.Id) && PeutChanger()) ChoisirServeur(choisi);
                    break;
                case "demarrer":
                    malgreCoupure = Json.Vrai(message, "malgreCoupure");
                    if (Json.Vrai(message, "direct") && DirectPropose()) DemarrerAvecAccord();
                    else Demarrer();
                    break;
                case "arreter":
                    if (demarrageEnCours) AnnulerDemarrage();
                    else if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
                    break;
                case "laisserTourner":
                    LaisserTourner();
                    break;
                case "passer":
                    LancerPassage();
                    break;
                case "annulerPassage":
                    AnnulerPassage();
                    break;
                case "relais":
                    PrendreRelais();
                    break;
                case "renoncer":
                    Renoncer();
                    break;
                case "acces":
                    DeciderAcces(Json.Texte(message, "pseudo"), Json.Texte(message, "decision"));
                    break;
                case "boxOuvrir":
                    OuvrirPageBox();
                    break;
                case "boxAnnuler":
                    if (box != null) FermerBox();
                    break;
                case "boxPasser":
                    PasserOutre();
                    break;
                case "reessayerEnvoi":
                    ReessayerEnvoi();
                    break;
                case "majPlugins":
                    MajPluginsSeule();
                    break;
                case "reglages":
                    LireReglages();
                    break;
                case "reglagesOuverts":
                    if (Mode() == "autre") PrevenirHote();
                    break;
                case "changerReglages":
                    ChangerReglages(message);
                    break;
                case "ouvrirConsoles":
                    if (!EstAdmin || actuel == null || !actuel.Joignable || consolesInstallees) break;
                    ouvrirConsoles = true;
                    MajPluginsSeule();
                    break;
                case "pseudo":
                    ChangerPseudo(texte, Json.Vrai(message, "palworld"));
                    break;
                case "changerPseudo":
                    DemanderPseudo(actuel == null ? moi.Pseudo == null && moi.PseudoPalworld != null : EstPalworld);
                    break;
                case "alerteOk":
                    alerte = null;
                    EnvoyerEtat();
                    break;
                case "diagnostic":
                    if (diagnostiquerAdresse != null) diagnostiquerAdresse();
                    break;
                case "directParefeu":
                    ReglerParefeuDirect();
                    break;
                case "commande":
                    if (Peut("console")) EnvoyerCommande(texte);
                    else Journal("[Appli] " + Interdit("console"));
                    break;
                case "copier":
                    if (!string.IsNullOrEmpty(texte))
                    {
                        try { Clipboard.SetText(texte); }
                        catch { }
                    }
                    break;
                case "ouvrir":
                    if (actuel == null) break;
                    string dossier = Json.Texte(message, "cible") == "sauvegardes" ? Ici.Sauvegardes : Ici.Dossier;
                    Directory.CreateDirectory(dossier);
                    Process.Start("explorer.exe", "\"" + dossier + "\"");
                    break;
                case "lien":
                    OuvrirLien(Json.Texte(message, "url"));
                    break;
                case "infosCreation":
                    siteDansSecondes = 0;
                    InfosCreation();
                    break;
                case "domaine":
                    ActionDomaine(message);
                    break;
                case "site":
                    ActionSite(message);
                    break;
                case "creer":
                    Creer(message);
                    break;
                case "choisirMonde":
                    ChoisirMonde();
                    break;
                case "ouvrirServeur":
                    OuvrirServeur(Json.Texte(message, "id"));
                    break;
                case "annulerCreation":
                    if (annulCreation != null) annulCreation.Cancel();
                    break;
                case "donnerAdresse":
                    DonnerAdresse();
                    break;
                case "sauvegardes":
                    ListerSauvegardes();
                    break;
                case "revenir":
                    RevenirA(Json.Texte(message, "id"));
                    break;
                case "fermer":
                    FermerProprement();
                    break;
                case "fermerPasser":
                    fermerApresPassage = true;
                    LancerPassage();
                    break;
                case "fermerForce":
                    fermetureForcee = true;
                    Close();
                    break;
            }
        }

        void Initialiser()
        {
            initialise = true;
            string tenu = new[] { Chemins.Moi, Chemins.ListeServeurs }.FirstOrDefault(Json.Illisible);
            if (tenu != null) PlusTard(3, () => Bulle("Un autre programme bloque " + Path.GetFileName(tenu) + ". Rien n'est perdu : quitte Cloudex, puis relance-le."));
            if (!Connexion.Prete)
            {
                VerifierMaj();
                if (options.Lien != null) LienDAilleurs(LienCloudex.Lire(options.Lien), options.Lien);
                return;
            }
            if (options.Lien != null && LienDAilleurs(LienCloudex.Lire(options.Lien), options.Lien)) options.Serveur = options.CodeLien = null;
            var depart = (options.Serveur != null ? MesServeurs.Trouver(options.Serveur) : null)
                ?? MesServeurs.Trouver(MesServeurs.Dernier) ?? MesServeurs.Liste.FirstOrDefault();
            if (depart != null) ChoisirServeur(depart);
            if (options.Serveur != null && LienCloudex.Relie(options.Lien)) RelierNavigateur(options.Serveur);
            if (options.CodeLien != null && options.Serveur != null && MesServeurs.Trouver(options.Serveur) == null) { lienAjoute = options.Lien; AjouterCode(options.CodeLien, true); }
            DemarrerNuage();
            ReprendreCompte();
            if (options.CreationTest != null)
            {
                var p = options.CreationTest.Split(':');
                var reglages = new Dictionary<string, object>();
                foreach (var kv in p.Skip(2).Where(x => x.IndexOf('=') > 0))
                    reglages[kv.Substring(0, kv.IndexOf('='))] = kv.Substring(kv.IndexOf('=') + 1);
                PlusTard(5, () => Creer(new Dictionary<string, object>
                {
                    { "id", p[0] }, { "nom", "Essai " + p[0] }, { "version", p.Length > 1 ? p[1] : null },
                    { "avecAdresse", p.Skip(2).Contains("adresse") },
                    { "reglages", reglages }
                }));
            }
        }

        static bool PageDuSite(string url)
        {
            return url != null && (url == "about:blank" || (Instance.Site != null && url.StartsWith("https://" + Instance.Site + "/")));
        }

        void OuvrirLien(string url)
        {
            // Seuls le CLUF de Minecraft, la connexion du compte console et la page d'un serveur sur le domaine de
            // l'installation s'ouvrent dans le navigateur.
            bool duDomaine = Instance.Domaine != null && Regex.IsMatch(url ?? "", @"^https://([a-z0-9-]+\.)?" + Regex.Escape(Instance.Domaine)
                + @"(/[a-z0-9-]*)?(#joueur/[A-Za-z0-9_.~%-]{1,120})?$");
            // Installation guidée : le site est sur workers.dev ou sur un domaine de l'admin (AdresseSite).
            if (!duDomaine && Connexion.Installation != null && Instance.Site != null)
                duDomaine = Regex.IsMatch(url ?? "", "^https://" + Regex.Escape(Instance.Site) + @"(/[a-z0-9-]*)?(#joueur/[A-Za-z0-9_.~%-]{1,120})?$");
            if (url == null || !(url == "https://aka.ms/MinecraftEULA"
                || url == "https://www.microsoft.com/link" || duDomaine)) return;
            try { Process.Start(url); }
            catch { }
        }

        // La fenêtre montre peut-être le site, dort ou est rangée : l'interface locale s'ouvre à part, cachée.
        WebView2 vueCoop;
        async void ConvertirCoop(ConversionCoop conversion, Dictionary<string, object> demande)
        {
            Action<string> rater = pourquoi => conversion.Recevoir(new Dictionary<string, object> { { "jeton", conversion.Jeton }, { "erreur", pourquoi } });
            FermerVueCoop();
            var cachee = vueCoop = new WebView2 { Visible = false };
            try
            {
                Controls.Add(cachee);
                var environnement = vue != null && vue.CoreWebView2 != null ? vue.CoreWebView2.Environment
                    : await CoreWebView2Environment.CreateAsync(null, Chemins.DonneesWebView, new CoreWebView2EnvironmentOptions(OptionsVue));
                if (cachee.Handle == IntPtr.Zero) return;   // la lire crée la fenêtre du contrôle, qu'un contrôle caché n'a pas encore
                await cachee.EnsureCoreWebView2Async(environnement);
                if (vueCoop != cachee) return;
                var coeur = cachee.CoreWebView2;
                coeur.SetVirtualHostNameToFolderMapping("appli.survie", Chemins.Ui, CoreWebView2HostResourceAccessKind.Allow);
                coeur.SetVirtualHostNameToFolderMapping("cache.survie", Chemins.Cache, CoreWebView2HostResourceAccessKind.Allow);
                coeur.ProcessFailed += (o, a) =>
                {
                    string sorte = a.ProcessFailedKind.ToString();
                    if (sorte == "BrowserProcessExited" || sorte.StartsWith("RenderProcess")) rater("sa page s'est arrêtée");
                };
                coeur.WebMessageReceived += (o, a) =>
                {
                    if (!a.Source.StartsWith(FenetreSite.Locale)) return;
                    var m = Json.Serialiseur.DeserializeObject(a.WebMessageAsJson) as Dictionary<string, object>;
                    string action = Json.Texte(m, "action");
                    if (action == "pret") coeur.PostWebMessageAsJson(Json.Serialiseur.Serialize(demande));
                    else if (action == "conversionCoop") conversion.Recevoir(m);
                };
                coeur.Navigate(FenetreSite.Locale + "index.html");
            }
            catch (Exception ex) { rater(ex.Message); }
        }

        void FermerVueCoop()
        {
            var ancienne = vueCoop;
            vueCoop = null;
            if (ancienne == null) return;
            Controls.Remove(ancienne);
            try { ancienne.Dispose(); }
            catch (InvalidOperationException) { }
        }

        void Poster(Dictionary<string, object> message)
        {
            if (PourLeSite(message)) return;
            if (!pageprete || surSite || vue == null || vue.CoreWebView2 == null || (vueEndormie && Json.Texte(message, "type") == "etat")) return;
            try { vue.CoreWebView2.PostWebMessageAsJson(Json.Serialiseur.Serialize(message)); }
            catch { }
        }

        Dictionary<string, object> Hebergeur()
        {
            return Json.Dico(distant, "hebergeur");
        }

        bool EstMoi(Dictionary<string, object> d)
        {
            return d != null && Json.Texte(d, "machine") == moi.Machine;
        }

        string Mode()
        {
            if (etat != Etat.Arrete || jeton != null) return "moi";
            var h = Hebergeur();
            return h != null && !EstMoi(h) ? "autre" : "libre";
        }

        void EnvoyerEtat()
        {
            string mode = Mode();
            if (directEtape != null && mode != "moi" && !reglageDirectEnCours && !demarrageEnCours && box == null) directEtape = null;
            var h = Hebergeur();
            object hebergeur = null, passageVue = null, reserveVue = null;
            string[] listeJoueurs = joueurs.ToArray();
            long debut = debutEnLigne;
            if (mode == "autre")
            {
                long signal = Json.Nombre(h, "signal");
                hebergeur = new Dictionary<string, object> { { "pseudo", Json.Texte(h, "pseudo") }, { "etat", Json.Texte(h, "etat") }, { "avancement", Json.Dico(h, "avancement") }, { "souci", Json.Dico(h, "souci") },
                    { "reglages", Json.Dico(h, "reglages") },
                    { "muet", signal > 0 && Json.Nombre(distant, "maintenant") - signal > SecondesHoteMuet * 1000 } };
                listeJoueurs = Json.Textes(h, "joueurs").ToArray();
                debut = Json.Texte(h, "etat") == "enligne" ? Json.Nombre(h, "depuis") : 0;
            }
            var p = Json.Dico(h, "passage");
            if (p != null && (mode == "autre" || passage))
            {
                var c = Json.Dico(p, "candidat");
                passageVue = new Dictionary<string, object>
                {
                    { "moi", passage }, { "depuis", passage ? passageDepuis : Json.Nombre(p, "depuis") },
                    { "candidat", c != null ? Json.Texte(c, "pseudo") : null }, { "candidatMoi", EstMoi(c) },
                    { "delai", MinutesPourReprendre * 60000 }, { "attente", passage && attentePret }
                };
            }
            var r = Json.Dico(distant, "reserve");
            if (r != null && h == null)
                reserveVue = new Dictionary<string, object> { { "pseudo", Json.Texte(r, "pseudo") }, { "moi", EstMoi(r) } };
            var cp = Json.Dico(distant, "coupure");
            object coupureVue = mode == "libre" && h == null && cp != null && !EstMoi(cp)
                ? new Dictionary<string, object> { { "pseudo", Json.Texte(cp, "pseudo") }, { "quand", Json.Nombre(cp, "quand") }, { "envoi", Json.Nombre(cp, "envoi") } }
                : null;

            var message = new Dictionary<string, object>
            {
                { "type", "etat" },
                { "etat", NomsEtats[(int)etat] },
                { "mode", mode },
                { "detail", detail },
                { "bedrockHote", bedrockHote },
                { "bedrockPort", bedrockPort },
                { "joueurs", listeJoueurs },
                { "maxJoueurs", maxJoueurs },
                { "debut", debut },
                { "adresseEtat", options.SansAdresse ? "desactive" : adresseEtat },
                { "sauvegarde", derniereSauvegarde },
                { "hebergeur", hebergeur },
                { "passage", passageVue },
                { "reserve", reserveVue },
                { "coupure", coupureVue },
                { "relais", relais },
                { "precharge", prechargeEnCours },
                { "annulable", Annulable() },
                { "arretAuto", arretAutoA > 0 ? (object)arretAutoA : null }, { "garderAllume", garderAllume },
                // Jamais d'IP.
                { "acces", EstPalworld ? null : Json.Dico(distant, "acces") },
                // La page demande de ne pas tuer l'appli avant la fin de l'arrêt ou de l'envoi (monde à moitié envoyé, place gardée).
                { "fermeture", (fermetureDemandee || fermerApresPassage || options.FermerApres)
                               && (etat == Etat.Arret || etat == Etat.Envoi) },
                { "pseudo", actuel == null ? moi.PseudoPour(moi.Pseudo == null) : PseudoIci },
                { "site", Instance.Site }, { "domaine", Instance.Domaine },
                { "compte", !apercu && Compte.Base != null },
                { "stockage", StockageVisible ? (object)(Stockage.Octets ?? 0) : null },
                { "nuage", new Dictionary<string, object>
                    {
                        { "pret", !SansAttache }, { "installable", CompteCloudflare.Client != "" }, { "guidee", Connexion.Installation != null }, { "erreur", erreurNuage },
                        { "majMonde", Json.Nombre(distant, "majMonde") }, { "parQui", Json.Texte(distant, "parQui") }
                    } },
                { "progression", progTexte == null ? null : new Dictionary<string, object> { { "texte", progTexte }, { "fait", progFait }, { "total", progTotal } } },
                { "alerte", alerte },
                { "souciAdresse", mode == "moi" && souciAdresse != null ? souciAdresse.Vue() : null },
                { "direct", (mode == "moi" && directEtat != "") || directEtape != null ? new Dictionary<string, object> {
                    { "etat", directEtat }, { "raison", directRaison }, { "texte", directRaison == null ? null : ConnexionDirecte.Texte(directRaison) },
                    { "etape", directEtape } } : null },
                { "directPropose", DirectPropose() },
                { "box", BoxPourPage() },
                { "antivirus", AntivirusPourPage() },
                { "envoiRate", envoiRate },
                { "maj", majEnCours },
                { "plugins", pluginsEnRetard == null ? null : pluginsEnRetard.ToArray() },
                { "majPlugins", majPluginsEnCours },
                { "reglages", reglagesEnCours },
                { "mods", EtatPacks() },
                { "retour", retourEnCours }, { "reparation", VueReparation() }, { "cloudPerdu", cloudPerdu }, { "cloudPerduAdmin", EstAdmin },
                { "consoles", new Dictionary<string, object>
                    {
                        { "installees", consolesInstallees }, { "compte", consoleCompte }, { "alerte", consoleAlerte },
                        { "connexion", EstAdmin ? consoleConnexion : null }, { "ajout", ouvrirConsoles && majPluginsEnCours }
                    } },
                { "serveur", actuel == null ? null : new Dictionary<string, object>
                    {
                        { "id", actuel.Id }, { "nom", actuel.Nom }, { "adresses", actuel.Adresses }, { "joignable", actuel.Joignable },
                        { "jeu", actuel.Jeu ?? "minecraft" },
                        { "code", Peut("inviter") ? Connexion.CodeComplet(actuel.Code) : null }
                    } },
                { "palworld", !EstPalworld ? null : new Dictionary<string, object>
                    {
                        { "motDePasse", actuel.MotDePasse }, { "adresse", AdressePalworld() },
                        { "installe", apercu || Palworld.Installe() }
                    } },
                { "serveurs", MesServeurs.Liste.Select(s => new Dictionary<string, object>
                    {
                        { "id", s.Id }, { "nom", s.Nom }, { "jeu", s.Jeu ?? "minecraft" },
                        { "resume", etatsAutres.ContainsKey(s.Id) ? etatsAutres[s.Id] : null }
                    }).ToArray() },
                { "ailleurs", ServeursAilleurs() }, { "chezMoi", CreeChezMoi },
                { "peutChanger", PeutChanger() },
                { "codeRefuse", codeRefuse },
                { "migration", migration }, { "invitation", invitation }, { "reprise", reprise },
                { "admin", EstAdmin },
                { "creation", creationEnCours },
                { "gestion", EtatGestion() }
            };
            Poster(message);
            EtatPourSite(message);
        }

        // La page attend une réponse à certaines actions : chaque refus en donne une, par les messages d'erreur qu'elle connaît.
        void RefuserAutreServeur(string action)
        {
            const string raison = "ce n'est plus le serveur affiché, recommence";
            Journal("[Appli] Action « " + action + " » ignorée : elle visait un serveur qui n'est plus affiché.");
            switch (action)
            {
                case "supprimerServeur":
                    Poster(new Dictionary<string, object> { { "type", "suppression" }, { "erreur", raison } });
                    break;
                case "donnerAdresse":
                    PosterAdresse(new Dictionary<string, object> { { "erreur", raison } });
                    break;
                case "revenir":
                    Poster(new Dictionary<string, object> { { "type", "retour" }, { "erreur", raison } });
                    break;
                case "reparer":
                    Poster(new Dictionary<string, object> { { "type", "reparation" }, { "erreur", raison } });
                    break;
                case "changerReglages":
                    Poster(new Dictionary<string, object> { { "type", "reglagesChanges" }, { "erreur", raison } });
                    break;
            }
        }

        bool PeutChanger()
        {
            return etat == Etat.Arrete && jeton == null && !relais && !prechargeEnCours && !envoiRate && !majEnCours && !synchroEnCours && !creationEnCours && !reparationEnCours && !liberationEnCours;
        }

        void ChoisirServeur(InfosServeur s)
        {
            if (annulAvance != null) annulAvance.Cancel();
            avanceGeneration = -1;
            prochaineAvance = DateTime.MinValue;
            actuel = s;
            Connexion.Code = s.Code;
            MesServeurs.Dernier = s.Id;
            MesServeurs.Enregistrer();
            if (!apercu) Groupes.Retenir(Chemins.Racine, Chemins.Groupe);
            synchro = new SynchroServeur(ServeurLocal.Pour(s.Id));
            synchro.Progression = (texte, fait, total) => Ui(() => Progression(texte, fait, total));
            synchro.Journal = JournalUi;
            distant = null;
            erreurNuage = alerte = null;
            detail = DetailRepos;
            codeRefuse = perdu = passage = transfert = passageExpire = relais = envoiRate = passerApresEnvoi = false;
            prechargeImpossible = renoncementDit = false;
            pretAnnonce = -1;
            premierSondage = true;
            rattrapageFait = repriseDite = malgreCoupure = false;
            essaisRattrapage = 0;
            prochainRattrapage = DateTime.MinValue;
            joueurs.Clear();
            bedrockHote = bedrockPort = null;
            adresseEtat = "";
            souciAdresse = null;
            pluginsEnRetard = null;
            consolesInstallees = false;
            consoleCompte = consoleAlerte = null;
            consoleConnexion = null;
            pluginsGeneration = -1;
            pluginsManifeste = null;
            port = LirePropriete("server-port", 25005);
            maxJoueurs = LirePropriete("max-players", 20);
            MajDerniereSauvegarde();
            Text = Chemins.NomAppli + " – " + s.Nom;
            prochainSondage = prochainesInfos = DateTime.Now;
            Journal("[Appli] Serveur affiché : " + s.Nom + ".");
            if (siteDansSecondes == 0) AvoirPseudo();
            else TrouverPseudo(s.Palworld);
            Tuple<DateTime, Dictionary<string, object>> connu;
            if (!apercu && derniersEtats.TryGetValue(s.Id, out connu) && DateTime.Now - connu.Item1 < TimeSpan.FromMinutes(2))
                MajDistant(connu.Item2);
            EnvoyerEtat();
        }

        void RetenirEtat(string id, Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("generation")) return;
            Instance.Retenir(d);
            RetenirDroits(id, d);
            derniersEtats[id] = Tuple.Create(DateTime.Now, d);
            etatsAutres[id] = Resume(d);
        }

        InfosServeur lienEnAttente;

        void DemarrerNuage()
        {
            prochainSondage = prochaineMaj = prochaineMigration = DateTime.Now;
            autresLus = DateTime.MinValue;
            bool deja = minuteurNuage.Enabled;
            minuteurNuage.Start();
            TicNuage();
            if (!deja) PlusTard(60, ConvertirAnciennesSauvegardes);
        }

        bool PeutChangerDeCloud { get { return !Connexion.Prete || (MesServeurs.Liste.Count == 0 && Admin.Cle == null); } }
        bool SansAttache { get { return !Connexion.Prete || (Connexion.Installation != null && PeutChangerDeCloud); } }

        // Ce que ce PC sait du cloud d'avant ne vaut pas dans le nouveau, et la phrase de compte de l'un
        // n'a pas à être envoyée à l'autre.
        void QuitterCloud(string avant)
        {
            if (string.IsNullOrEmpty(avant) || avant == Connexion.Url) return;
            moi.Avant = moi.Graine = moi.Phrase = moi.Quitte = null;
            moi.AQuitter.Clear();
            moi.Enregistrer();
            compteTache = null;
            Instance.Oublier();
            RangerMondes(avant);
        }

        Installation installation;
        CancellationTokenSource arretInstallation;
        int demandeInstallation;
        bool entreeEnCours;

        async void Installer()
        {
            if (apercu || CompteCloudflare.Client == "") return;
            int demande = ++demandeInstallation;
            // Une installation annulée peut encore finir son dernier appel à Cloudflare.
            while (majEnCours || entreeEnCours || (arretInstallation != null && arretInstallation.IsCancellationRequested)) await Task.Delay(100);
            if (demande != demandeInstallation) return;
            if (!SansAttache)
            {
                if (installation != null && installation.Finie) RamenerInstallation(installation);
                else EnvoyerEtat();
                return;
            }
            if (arretInstallation != null) { Poster(installation.Vue()); return; }
            var arret = arretInstallation = new CancellationTokenSource();
            string avant = Connexion.Url;
            Installation i = null;
            i = installation = new Installation(moi.Machine, () => Ui(() => { if (installation == i) Poster(i.Vue()); }), OuvrirCloudflare, arret.Token);
            string erreur = null;
            Poster(i.Vue());
            try { await Task.Run(() => i.Lancer()); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { erreur = ex.Message; }
            arretInstallation = null;
            if (arret.IsCancellationRequested && !i.Finie)
            {
                CompteCloudflare.Oublier();
                return;
            }
            if (erreur != null)
            {
                Journal("[Appli] Installation arrêtée (" + i.Etape + ") : " + erreur);
                i.Erreur = erreur;
                Poster(i.Vue());
                return;
            }
            QuitterCloud(avant);
            Admin.Charger();
            Journal("[Appli] Installation prête : " + i.Site + ".");
            EnvoyerEtat();
            DemarrerNuage();
            AttirerAttention("Tes serveurs sont prêts.");
            if (i.Codes.Length > 0) RamenerInstallation(i);
        }

        async void RamenerInstallation(Installation i)
        {
            i.Erreur = null;
            Poster(i.Vue());
            i.Erreur = (await RamenerServeurs(new Dictionary<string, object> { { "codes", i.Codes } })).Item2;
            if (i.Erreur != null) Poster(i.Vue());
            if (actuel == null && MesServeurs.Liste.Count > 0 && PeutChanger()) ChoisirServeur(MesServeurs.Liste[0]);
        }

        static void OuvrirCloudflare(string url)
        {
            if (!url.StartsWith("https://dash.cloudflare.com/", StringComparison.Ordinal)) return;
            try { Process.Start(url); }
            catch { }
        }

        async Task<Tuple<string, ReponseNuage>> PhraseDeCePc()
        {
            if (Compte.Base == null || Compte.IdPc() == null) return Tuple.Create((string)null, (ReponseNuage)null);
            var corps = new Dictionary<string, object> { { "id", Compte.IdPc() } };
            var r = await Task.Run(() => Compte.Appeler("reprendre", corps));
            string phrase = r.Ok ? Compte.OuvrirBoite(Json.Texte(r.Donnees, "boite")) : null;
            if (r.Ok && phrase == null) Journal("[Appli] Ce PC a un compte, mais sa phrase est illisible.");
            if (r.Ok || r.Code == 404 || r.Code == 400) return Tuple.Create(phrase, (ReponseNuage)null);   // 400 : cloud d'avant
            Journal("[Appli] Impossible de savoir si ce PC a déjà un compte, nouvel essai bientôt. " + Json.Texte(r.Donnees, "erreur"));
            return Tuple.Create((string)null, r);
        }

        // Le compte avant l'invitation du téléchargement : sinon elle ouvrirait un deuxième compte.
        async void ReprendreCompte()
        {
            try
            {
                if (!apercu && moi.Phrase == null && MesServeurs.Liste.Count == 0 && Compte.Base != null && Compte.IdPc() != null)
                {
                    invitation = true;
                    reprise = "cherche";
                    EnvoyerEtat();
                    string phrase = (await PhraseDeCePc()).Item1;
                    if (phrase != null && moi.Phrase == null && MesServeurs.Liste.Count == 0)
                    {
                        var r = await EntrerDansCompte(phrase);
                        if (r.Ok) reprise = "retour";
                        var bilan = r.Ok ? await RamenerServeurs(r.Donnees) : Tuple.Create(0, Json.Texte(r.Donnees, "erreur"));
                        Journal("[Appli] PC reconnu : " + bilan.Item1 + " serveur(s) de retour." + (bilan.Item2 == null ? "" : " " + bilan.Item2));
                    }
                }
            }
            catch (Exception ex) { Journal("[Appli] Compte de ce PC pas retrouvé : " + ex.Message); }
            if (File.Exists(Chemins.Invitation)) LireInvitation();
            else if (MesServeurs.Liste.Count > 0) PlusTard(20, FinInvitation); else FinInvitation();
        }

        async void LireInvitation()
        {
            if (apercu || !File.Exists(Chemins.Invitation)) return;
            try
            {
                var lignes = File.ReadAllLines(Chemins.Invitation);
                string code = lignes.Length == 0 ? "" : lignes[0].Trim();
                if (code != "heberger" && (MesServeurs.Liste.Count == 0 || code != ""))
                {
                    invitation = true;
                    reprise = null;
                    EnvoyerEtat();
                    if (lignes.Length > 0) await EntrerCode(code, false);
                    var invite = MesServeurs.Liste.FirstOrDefault(s => string.Equals(s.Code, Connexion.Separer(code)[0], StringComparison.OrdinalIgnoreCase));
                    if (invite == null && MesServeurs.Liste.Count > 0)
                    {
                        if (DateTime.Now > File.GetCreationTime(Chemins.Invitation).AddDays(1)) OublierInvitation();
                        PlusTard(20, FinInvitation);
                        return;
                    }
                    if (invite != null && (actuel == null || actuel.Id != invite.Id)) { MesServeurs.Dernier = invite.Id; MesServeurs.Enregistrer(); }
                    // Gardé dans le fichier jusqu'au site : Cloudex se relance souvent à son premier lancement (mise à jour).
                    if (MesServeurs.Liste.Count > 0) File.WriteAllText(Chemins.Invitation, lignes.Skip(1).Any(l => l.Trim() == "heberger") ? "heberger" : "");
                }
                if (MesServeurs.Liste.Count > 0)
                {
                    if (File.ReadAllText(Chemins.Invitation).Trim() == "heberger" && (actuel == null || actuel.Id == MesServeurs.Dernier)) hebergerAvant = File.GetLastWriteTime(Chemins.Invitation).AddMinutes(30);
                    if (DateTime.Now >= hebergerAvant && (actuel == null || actuel.Id == MesServeurs.Dernier)) OublierInvitation();
                }
            }
            catch (IOException ex) { Journal("[Appli] Invitation pas lue : " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Journal("[Appli] Invitation pas lue : " + ex.Message); }
            if (MesServeurs.Liste.Count > 0) PlusTard(20, FinInvitation); else FinInvitation();
        }

        void OublierInvitation()
        {
            hebergerAvant = DateTime.MinValue;
            try { File.Delete(Chemins.Invitation); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void FinInvitation()
        {
            if (!invitation) return;
            invitation = false;
            EnvoyerEtat();
        }

        // duLien : un lien cloudex://, que n'importe quelle page peut fabriquer, demande un oui du joueur. Même sur un Cloudex
        // neuf, son cloud reste dans son groupe, jamais à la racine, d'où viennent les mises à jour de ce PC (Groupes.UrlAppli).
        async void AjouterCode(string texte, bool duLien = false)
        {
            if (duLien && lienEnCours) return;
            if (duLien) lienEnCours = true;
            try { await EntrerCode(texte, duLien); }
            finally { if (duLien) lienEnCours = false; }
        }

        bool lienEnCours;

        async Task EntrerCode(string texte, bool duLien)
        {
            if (apercu) return;
            var parties = Connexion.Separer(texte);
            texte = parties[0];
            string code = texte.ToUpperInvariant();
            if (code.Length == 0) return;
            if (parties[1] == null && !Connexion.Prete) { ResultatCode(Compte.EstPhrase(texte) ? "Il manque la fin de ta phrase, à partir de @. Copie-la en entier sur ton autre PC, dans Mon compte, Sécurité." : "Il faut le lien d'invitation complet. Demande-le à ton pote."); return; }
            bool ailleurs = parties[1] != null && !Connexion.Ici(parties[1]);
            // À l'ouverture, Cloudex cherche sa nouvelle version pendant quelques secondes : le code l'attend.
            for (var fin = DateTime.Now.AddSeconds(15); majEnCours && ailleurs && (duLien || DateTime.Now < fin); ) await Task.Delay(100);
            if (ailleurs)
            {
                if (entreeEnCours) return;
                if (arretInstallation != null) { ResultatCode("Une installation est en cours. Attends sa fin."); return; }
                if (majEnCours) { ResultatCode("Cloudex se met à jour. Réessaie dans un instant."); return; }
                // Un site ne va jamais à la racine, d'où viennent les mises à jour de ce PC (Groupes.UrlAppli). Cloud ou groupe
                // déjà là : le nouveau va dans son groupe à lui, mondes, clés et phrase restent séparés.
                if (duLien || Connexion.Prete || Chemins.Groupe != null || Connexion.EstSite(parties[1]) || AutresGroupes().Any(g => g.Installation == parties[1]))
                {
                    var ajout = await AjouterAilleurs(texte, parties[1], duLien);
                    if (ajout.Item1 != null || !duLien) ResultatCode(ajout.Item1);
                    return;
                }
                // Cloud gardé seulement si le code y ouvre quelque chose. Les clés de celui d'avant ne partent pas chez lui.
                string avant = Connexion.Url, phrase = moi.Phrase, cle = Connexion.Cle, cleAdmin = Admin.Cle;
                bool aMigrer = migration;
                Connexion.Cle = Admin.Cle = moi.Phrase = null;
                migration = false;
                Connexion.Url = Connexion.AdresseDe(parties[1]);
                entreeEnCours = true;
                bool ouvert = false;
                try { ouvert = await EntrerChez(code, texte); }
                finally
                {
                    if (!ouvert) { Connexion.Url = avant; moi.Phrase = phrase; Connexion.Cle = cle; Admin.Cle = cleAdmin; migration = aMigrer; }
                    entreeEnCours = false;
                }
                if (!ouvert) return;
                compteTache = null;
                moi.AQuitter.Clear();
                moi.Graine = null;
                if (moi.Phrase == null) moi.Avant = moi.Quitte = null;
                Connexion.Enregistrer();
                moi.Enregistrer();
                Admin.Charger();
                DemarrerNuage();
            }
            if (!duLien && Compte.EstPhrase(texte)) { RetrouverServeurs(texte); return; }
            ReponseNuage r;
            try { r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code)); }
            catch (ServeurSupprimeException ex) { ResultatCode("« " + (ex.Nom ?? "Ce serveur") + " » a été supprimé par l'admin."); return; }
            catch (AccesRefuseException) { ResultatCode(Connexion.Refusee); return; }
            catch (Exception ex) { ResultatCode("Impossible de joindre le cloud : " + ex.Message); return; }
            string id = Creation.IdRecu(r.Donnees);
            if (!r.Ok || id == null) { ResultatCode(Connexion.Refusee); return; }
            var s = new InfosServeur { Id = id, Code = code };
            s.MajDepuis(r.Donnees);
            if (!s.JeuConnu) { ResultatCode("Cloudex ne fait plus tourner le jeu de ce serveur."); return; }
            if (duLien)
            {
                if (surSite || rangee)
                {
                    if (MessageBox.Show(this, "Ajouter « " + NomCourt(s.Nom) + " » à tes serveurs ?" + (EstAdmin || Connexion.DOrigine ? "" : "\n\nSon monde, ses plugins et ses mods pourront se lancer sur ce PC. Réponds oui si tu connais la personne qui t'a invité."), Chemins.NomAppli, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { NoterConfiance(NoteConfianceDe(s.Id), Connexion.Url); AjouterServeur(s); }
                    else LienRefuse();
                    return;
                }
                lienEnAttente = s;
                Poster(new Dictionary<string, object> { { "type", "lienServeur" }, { "nom", s.Nom }, { "lancera", !EstAdmin && !Connexion.DOrigine } });
                return;
            }
            AjouterServeur(s);
        }

        void LienRefuse() { relierVers = null; rangerApresLien = false; }

        async Task<bool> EntrerChez(string code, string texte)
        {
            if (Compte.EstPhrase(texte))
            {
                var r = await EntrerDansCompte(texte);
                if (!r.Ok) ResultatCode(Json.Texte(r.Donnees, "erreur"));
                return r.Ok;
            }
            string erreur;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code));
                if (r.Ok && Creation.IdRecu(r.Donnees) != null) return true;
                erreur = Connexion.Refusee;
            }
            catch (AccesRefuseException) { erreur = Connexion.Refusee; }
            catch (Exception ex) { erreur = "Impossible de joindre le cloud de ton pote : " + ex.Message; }
            ResultatCode(erreur);
            return false;
        }

        void AjouterServeur(InfosServeur s)
        {
            MesServeurs.Ajouter(s);
            migration = false;
            siteDansSecondes = MesServeurs.Liste.Count == 1 || invitation ? 3 : 0;
            Journal("[Appli] Serveur ajouté : " + s.Nom + ".");
            ResultatCode(null);
            if (actuel != null && actuel.Id == s.Id)
            {
                actuel = s;
                Connexion.Code = s.Code;
                codeRefuse = false;
                NuageOk();
                EnvoyerEtat();
            }
            else if (PeutChanger()) ChoisirServeur(s);
            else EnvoyerEtat();
        }

        void ResultatCode(string erreur, int? serveurs = null)
        {
            if (codeAttendu != null) { codeAttendu(erreur); return; }
            if (surSite && erreur != null) { MessageBox.Show(this, erreur, Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Poster(new Dictionary<string, object> { { "type", "codeResultat" }, { "ok", erreur == null }, { "erreur", erreur }, { "serveurs", serveurs } });
        }

        async void RetrouverServeurs(string phrase)
        {
            if (Compte.Base == null) { ResultatCode("La phrase de compte ne marche pas avec cette installation de Cloudex. Colle le lien d'invitation d'un serveur."); return; }
            var r = await EntrerDansCompte(phrase);
            if (!r.Ok) { ResultatCode(Json.Texte(r.Donnees, "erreur")); return; }
            var bilan = await RamenerServeurs(r.Donnees);
            ResultatCode(bilan.Item2, bilan.Item1);
        }

        async Task<Tuple<int, string>> RamenerServeurs(Dictionary<string, object> donnees)
        {
            var codes = Json.Textes(donnees, "codes").Where(c => !string.IsNullOrEmpty(c)).ToList();
            if (codes.Count == 0) return Tuple.Create(0, "Ce compte n'a encore aucun serveur.");
            int revenus = 0, manques = 0;
            foreach (var code in codes)
            {
                if (MesServeurs.Liste.Any(x => x.Code == code)) continue;
                ReponseNuage r;
                try { r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code)); }
                catch (ServeurSupprimeException) { continue; }
                catch (Exception) { manques++; continue; }
                string id = Creation.IdRecu(r.Donnees);
                if (!r.Ok || id == null) { manques++; continue; }
                var s = new InfosServeur { Id = id, Code = code };
                s.MajDepuis(r.Donnees);
                if (!s.JeuConnu) continue;
                bool affiche = actuel != null && actuel.Id == id;
                MesServeurs.Ajouter(s);
                revenus++;
                if (affiche) { actuel = s; Connexion.Code = code; codeRefuse = false; NuageOk(); }
            }
            if (revenus > 0)
            {
                migration = false;
                if (MesServeurs.Liste.Count == revenus) siteDansSecondes = 3;
                Journal("[Appli] Serveurs retrouvés avec la phrase de compte : " + revenus + ".");
                if (actuel == null && PeutChanger()) ChoisirServeur(MesServeurs.Liste[0]);
                else EnvoyerEtat();
            }
            return Tuple.Create(revenus, manques == 0 ? null : manques + (manques > 1 ? " serveurs n'ont pas pu revenir" : " serveur n'a pas pu revenir") + ". Réessaie dans un moment.");
        }

        Task<ReponseNuage> compteTache;
        DateTime prochainCompte;     // chaque jour : une appli muette 180 jours ne compte plus
        string codesCompte;
        bool compteEntier;

        static string SignatureCodes()
        {
            return string.Join(",", Compte.Codes().Select(c => (string)c).OrderBy(c => c, StringComparer.Ordinal));
        }

        Dictionary<string, object> CorpsCompte(string phrase)
        {
            return new Dictionary<string, object>
            {
                { "phrase", phrase }, { "appli", Compte.Appli(moi) }, { "pseudo", moi.PseudoPour(moi.Pseudo == null) }, { "codes", Compte.Codes() },
                { "pc", Compte.BoitePc(phrase) }
            };
        }

        void PosterCompte(Dictionary<string, object> d)
        {
            d["type"] = "compte";
            string phrase = Json.Texte(d, "phrase");
            if (phrase != null && phrase.IndexOf('@') < 0) d["phrase"] = Connexion.Complet(phrase);
            Poster(d);
        }

        bool CompteEnCours { get { return compteTache != null && !compteTache.IsCompleted; } }

        Task<ReponseNuage> RangerCompte()
        {
            if (!CompteEnCours) compteTache = moi.Graine != null && moi.Phrase != null ? RemplacerPhrase() : RangerCompte(moi.Phrase);
            return compteTache;
        }

        async Task<ReponseNuage> ChangerPhrase()
        {
            if (CompteEnCours) await compteTache;
            if (moi.Phrase == null) return new ReponseNuage { Donnees = new Dictionary<string, object> { { "erreur", "Ce PC n'a pas encore de compte Cloudex." } } };
            if (moi.Graine == null) moi.Graine = Guid.NewGuid().ToString("N");
            // Sans la graine sur le disque, une réponse perdue emporterait le compte.
            if (!moi.Enregistrer())
            {
                moi.Graine = null;
                return new ReponseNuage { Donnees = new Dictionary<string, object> { { "erreur", "Cloudex n'arrive pas à écrire sur ce PC. Ta phrase n'a pas changé." } } };
            }
            return await RangerCompte();
        }

        async Task<ReponseNuage> RemplacerPhrase()
        {
            string ancienne = moi.Phrase, cloud = Connexion.Url;
            var corps = CorpsCompte(ancienne);
            corps["graine"] = moi.Graine;
            var r = await Task.Run(() => Compte.Appeler("changer", corps));
            if (cloud != Connexion.Url || moi.Phrase != ancienne) return new ReponseNuage { Donnees = new Dictionary<string, object> { { "erreur", "Ce PC est passé à un autre compte. Réessaie." } } };
            if (r.Ok && Compte.EstPhrase(Json.Texte(r.Donnees, "phrase")))
            {
                moi.Quitte = moi.Avant = Canal.Empreinte(ancienne);
                moi.QuitteChange = true;
                moi.Graine = null;
                moi.Phrase = Json.Texte(r.Donnees, "phrase");
                moi.Enregistrer();
                codesCompte = null;
                compteEntier = true;  // sans retirer les serveurs des autres PC, pas encore revenus ici
                prochainCompte = DateTime.Now.AddDays(1);
                Journal("[Appli] Phrase du compte Cloudex changée (Mon compte).");
                RelierComptes();
                RamenerApres(new Dictionary<string, object>(r.Donnees));
                r.Donnees.Remove("codes");
                return r;
            }
            // Refus net : rien n'a changé. Pas de réponse claire : repris avec la même graine, qui donne la même phrase.
            if (r.Code >= 400 && r.Code < 500 && r.Code != 429 && (r.Brut ?? "").TrimStart().StartsWith("{"))
            {
                moi.Graine = null;
                moi.Enregistrer();
                if (Json.Texte(r.Donnees, "erreur") == "Action inconnue.") r.Donnees["erreur"] = "Ton cloud n'est pas encore à jour. Réessaie plus tard.";
            }
            else r.Donnees["erreur"] = "Le cloud n'a pas répondu. Cloudex réessaie tout seul. Regarde ta phrase ici dans quelques minutes.";
            prochainCompte = DateTime.Now.AddMinutes(1);
            return r;
        }

        async Task<ReponseNuage> RangerCompte(string phrase)
        {
            // Jamais un deuxième compte pour un PC qui en a déjà un : le sien d'abord, et rien tant que le cloud ne sait pas dire.
            if (phrase == null)
            {
                string ici = Connexion.Url;
                var sien = await PhraseDeCePc();
                prochainCompte = DateTime.Now.AddSeconds(30);
                if (sien.Item2 != null || ici != Connexion.Url || moi.Phrase != null) return sien.Item2 ?? new ReponseNuage { Donnees = new Dictionary<string, object> { { "erreur", "Ton compte vient de changer. Réessaie." } } };
                if (sien.Item1 != null)
                {
                    var repris = await EntrerDansCompte(sien.Item1);
                    if (repris.Ok) { Journal("[Appli] PC reconnu : son compte est repris."); RamenerApres(new Dictionary<string, object>(repris.Donnees)); }
                    if (repris.Donnees != null) repris.Donnees.Remove("codes");
                    if (repris.Code != 404) return repris;
                }
            }
            string codes = SignatureCodes();
            var corps = CorpsCompte(phrase);
            // serveurs.json perdu : « retrouver » garde ce que le compte avait, « synchro » l'effacerait avant qu'elle soit retapée.
            bool perdue = phrase != null && MesServeurs.Perdue;
            string action = phrase == null ? "creer" : perdue || compteEntier || codes == "" && codesCompte == null ? "retrouver" : "synchro";
            string admin = action == "creer" && codes == "" && EstAdmin ? Admin.Cle : null;
            string cloud = Connexion.Url;
            var r = await Task.Run(() => Compte.Appeler(action, corps, admin));
            var rendus = r.Ok && perdue && cloud == Connexion.Url ? new Dictionary<string, object>(r.Donnees) : null;
            if (r.Donnees != null) r.Donnees.Remove("codes");
            if (cloud != Connexion.Url) return r;
            if (rendus != null) RamenerPerdus(rendus);
            if (r.Ok && phrase == null && moi.Phrase == null)
            {
                moi.Phrase = Json.Texte(r.Donnees, "phrase");
                moi.Enregistrer();
                Journal("[Appli] Compte Cloudex créé (Mon compte).");
            }
            if (r.Ok) compteEntier = false;
            codesCompte = phrase == null && r.Ok ? null : codes;
            prochainCompte = DateTime.Now + (r.Ok ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(10));
            if (r.Ok) RelierComptes();
            return r;
        }

        async void RelierComptes()
        {
            string url = Connexion.Url, phrase = moi.Phrase;
            bool chezMoi = EstAdmin;
            var autres = AutresGroupes();
            if (phrase == null || autres.Count == 0) return;
            string rate = await Task.Run(() =>
            {
                try
                {
                    var comptes = autres.Select(g => new CompteDeGroupe { Url = g.Url, Phrase = Moi.PhraseDe(Groupes.Dossier(Chemins.Racine, g.Nom)), ChezMoi = g.ChezMoi }).Where(c => c.Phrase != null).ToList();
                    comptes.Insert(0, new CompteDeGroupe { Url = url, Phrase = phrase, ChezMoi = chezMoi });
                    return Compte.Relier(Moi.AppliCommune(), comptes);
                }
                catch (Exception ex) { return ex.Message; }
            });
            if (rate == null) return;
            Journal("[Appli] Agent IA : tes comptes ne sont pas encore reliés entre eux (" + rate + "). Nouvel essai dans une heure.");
            if (prochainCompte > DateTime.Now.AddHours(1)) prochainCompte = DateTime.Now.AddHours(1);
        }

        // Tant que tout n'est pas revenu, le compte garde ce qu'il avait (« retrouver ») et la demande repart.
        async void RamenerPerdus(Dictionary<string, object> compte)
        {
            try
            {
                if (Json.Textes(compte, "codes").Any() && (await RamenerServeurs(compte)).Item2 != null) prochainCompte = DateTime.Now.AddMinutes(10);
                else { MesServeurs.Perdue = false; MesServeurs.Enregistrer(); }
            }
            catch (Exception ex) { Journal("[Appli] Serveurs de ce compte pas tous revenus : " + ex.Message); }
        }

        DateTime prochainLien;

        // Lien changé depuis un autre PC : repris du compte (celui d'un PC à jour, jamais du cloud), seulement pour les
        // serveurs encore ici : un serveur enlevé ne revient pas.
        async void ReprendreLien()
        {
            if (moi.Phrase == null || Compte.Base == null || PhraseRemplacee || CompteEnCours || DateTime.Now < prochainLien) return;
            prochainLien = DateTime.Now.AddMinutes(5);
            try
            {
                string phrase = moi.Phrase, cloud = Connexion.Url;
                var corps = CorpsCompte(phrase);
                var r = await Task.Run(() => Compte.Appeler("retrouver", corps));
                if (!r.Ok || cloud != Connexion.Url || phrase != moi.Phrase) return;
                var codes = Json.Textes(r.Donnees, "codes").ToList();
                var ids = Json.Dicos(r.Donnees, "serveurs").Select(s => Json.Texte(s, "id")).ToList();
                if (codes.Count != ids.Count) return;
                var neufs = codes.Where((c, i) => MesServeurs.Trouver(ids[i]) != null && MesServeurs.Trouver(ids[i]).Code != c).ToArray();
                if (neufs.Length == 0) return;
                Journal("[Appli] Lien d'invitation changé depuis un autre PC de ce compte : repris ici.");
                await RamenerServeurs(new Dictionary<string, object> { { "codes", neufs } });
            }
            catch (Exception ex) { Journal("[Appli] Nouveau lien d'invitation pas repris : " + ex.Message); }
        }

        async void SynchroCompte()
        {
            if (Compte.Base == null) { prochainCompte = DateTime.Now.AddDays(1); codesCompte = SignatureCodes(); return; }
            await RangerCompte();
        }

        async void OuvrirCompte()
        {
            if (apercu) return;
            if (Compte.Base == null)
            {
                PosterCompte(new Dictionary<string, object> { { "erreur", "Mon compte n’est pas prêt pour cette installation de Cloudex." } });
                return;
            }
            if (moi.Phrase == null && MesServeurs.Liste.Count == 0)
            {
                PosterCompte(new Dictionary<string, object> { { "erreur", "Rejoins d’abord un serveur, ton compte se crée avec lui." } });
                return;
            }
            if (PhraseRemplacee)
            {
                PosterCompte(new Dictionary<string, object> { { "erreur", "Ta phrase de compte a été changée depuis un autre PC. Tape la nouvelle." } });
                return;
            }
            PosterCompte((await RangerCompte()).Donnees);
        }

        async void UtiliserPhrase(string texte)
        {
            if (apercu || Compte.Base == null || string.IsNullOrWhiteSpace(texte)) return;
            var parties = Connexion.Separer(texte);
            if (parties[1] != null && !Connexion.Ici(parties[1]))
            {
                string refus = Compte.EstPhrase(parties[0]) ? (await AjouterAilleurs(parties[0], parties[1], false)).Item1 : "Il faut les 4 mots de ta phrase.";
                if (refus != null) Poster(new Dictionary<string, object> { { "type", "compte" }, { "erreurPhrase", refus } });
                return;
            }
            var r = await EntrerDansCompte(parties[0]);
            if (!r.Ok)
            {
                Poster(new Dictionary<string, object> { { "type", "compte" }, { "erreurPhrase", Json.Texte(r.Donnees, "erreur") } });
                return;
            }
            await RamenerServeurs(r.Donnees);
            r.Donnees.Remove("codes");
            r.Donnees["phraseChangee"] = true;
            PosterCompte(r.Donnees);
        }

        async Task<ReponseNuage> EntrerDansCompte(string texte)
        {
            string ancienne = moi.Phrase, cloud = Connexion.Url;
            var corps = CorpsCompte(texte.Trim());
            var r = await Task.Run(() => Compte.Appeler("retrouver", corps));
            if (!r.Ok) return r;
            if (cloud != Connexion.Url) return new ReponseNuage { Donnees = new Dictionary<string, object> { { "erreur", "Ce PC est passé à un autre cloud. Réessaie." } } };
            moi.Graine = moi.Avant = null;
            moi.Phrase = Json.Texte(r.Donnees, "phrase");
            if (ancienne != null && ancienne != moi.Phrase) { moi.Quitte = Canal.Empreinte(ancienne); moi.QuitteChange = false; }
            if (ancienne != null && !moi.AQuitter.Contains(ancienne)) moi.AQuitter.Add(ancienne);
            moi.AQuitter.Remove(moi.Phrase);
            moi.Enregistrer();
            codesCompte = SignatureCodes();
            prochainCompte = DateTime.Now.AddDays(1);
            Journal(ancienne == null ? "[Appli] Compte Cloudex ouvert sur ce PC." : "[Appli] Cette appli passe dans un autre compte Cloudex (Mon compte).");
            RelierComptes();
            QuitterComptes();
            essaisCanal = 0;
            prochainCanal = DateTime.MinValue;
            return r;
        }

        DateTime prochainQuitter;
        async void QuitterComptes()
        {
            prochainQuitter = DateTime.Now.AddHours(1);
            string cloud = Connexion.Url;
            if (CompteEnCours) await compteTache;   // un rangement en route y remettrait cette appli
            foreach (var phrase in moi.AQuitter.ToList())
            {
                var corps = new Dictionary<string, object> { { "phrase", phrase }, { "appli", Compte.Appli(moi) } };
                if (cloud != Connexion.Url) return;
                var r = await Task.Run(() => Compte.Appeler("quitter", corps));
                if (cloud != Connexion.Url) return;
                // 404 : ce compte n'existe plus.
                if (!r.Ok && r.Code != 404) { Journal("[Appli] L'ancien compte n'est pas encore quitté (" + Json.Texte(r.Donnees, "erreur") + "). Nouvel essai dans une heure."); continue; }
                moi.AQuitter.Remove(phrase);
                moi.Enregistrer();
            }
        }

        async void CouperAgent(string agent)
        {
            if (apercu || Compte.Base == null || moi.Phrase == null || string.IsNullOrEmpty(agent)) return;
            var corps = new Dictionary<string, object> { { "phrase", moi.Phrase }, { "agent", agent } };
            var r = await Task.Run(() => Compte.Appeler("couper", corps));
            PosterCompte(r.Donnees);
        }

        bool EstAdmin { get { return apercu || Admin.Cle != null; } }

        // Jamais donné tel quel à la page (codes des serveurs).
        Dictionary<string, object> serveursRegistre = new Dictionary<string, object>();

        Dictionary<string, object> AvecDeja(Dictionary<string, object> m)
        {
            string monde = Json.Texte(m, "monde"), origine = Json.Texte(m, "origine");
            string chemin = Json.Texte(m, "chemin") ?? "", racine = Chemins.Serveurs + Path.DirectorySeparatorChar;
            string ici = chemin.StartsWith(racine, StringComparison.OrdinalIgnoreCase) ? chemin.Substring(racine.Length).Split(Path.DirectorySeparatorChar)[0] : null;
            foreach (var x in serveursRegistre)
            {
                var s = x.Value as Dictionary<string, object>;
                if (x.Key == ici || monde != null && Json.Texte(Json.Dico(s, "palworld"), "monde") == monde || origine != null && Json.Texte(s, "origine") == origine)
                    m["deja"] = new Dictionary<string, object> { { "id", x.Key }, { "nom", Json.Texte(s, "nom") ?? x.Key } };
            }
            return m;
        }

        void OuvrirServeur(string id)
        {
            var s = MesServeurs.Trouver(id ?? "");
            if (s != null) { if ((actuel == null || actuel.Id != s.Id) && PeutChanger()) ChoisirServeur(s); return; }
            if (EstAdmin) AjouterCode(Json.Texte(Json.Dico(serveursRegistre, id ?? ""), "code"));
        }

        async void InfosCreation()
        {
            if (!EstAdmin) return;
            var reponse = new Dictionary<string, object> { { "type", "infosCreation" } };
            if (apercu)
            {
                reponse["versionConseillee"] = "26.3";
                reponse["versions"] = new[] { "26.4.1", "26.4", "26.3", "26.2", "26.1.2", "1.21.11", "1.21.10" };
                reponse["ids"] = MesServeurs.Liste.Select(s => s.Id).ToArray();
                reponse["mondes"] = MondesApercu();
                Poster(reponse);
                return;
            }
            var versions = Task.Run(() =>
            {
                var v = Paper.Versions();
                return new { Toutes = v.ToArray(), Conseillee = Paper.Conseillee(v) };
            });
            var mondes = Task.Run(() => Palworld.MondesTrouves().Concat(MondesSolo.Trouves()).OrderByDescending(m => (long)m["date"]).ToList());
            var registre = Task.Run(() => Nuage.Appeler("GET", "/admin/serveurs", null, null, Admin.Cle, 15000, ""));
            try
            {
                var r = await registre;
                var serveurs = Json.Dico(r.Donnees, "serveurs") ?? new Dictionary<string, object>();
                // Ceux d'un serveur supprimé restent pris (le Worker les refuse, -Restaurer peut le remettre).
                var supprimes = Json.Dico(r.Donnees, "supprimes") ?? new Dictionary<string, object>();
                reponse["ids"] = serveurs.Keys.Concat(supprimes.Keys).ToArray();
                serveursRegistre = serveurs;
            }
            catch (Exception ex) { reponse["erreur"] = RaisonAdmin(ex); }
            try
            {
                var v = await versions;
                reponse["versions"] = v.Toutes;
                reponse["versionConseillee"] = v.Conseillee;
            }
            catch (Exception ex) { reponse["erreurVersions"] = ex.Message; }
            Poster(reponse);
            if (Connexion.Installation != null) InfosDomaines();
            reponse = new Dictionary<string, object> { { "type", "mondesTrouves" } };
            try { reponse["mondes"] = (await mondes).Select(AvecDeja).ToArray(); }
            catch { reponse["mondes"] = new object[0]; }
            Poster(reponse);
        }

        CancellationTokenSource arretDomaine;
        string pageDomaine;

        void PosterDomaine(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "domaine" }, { cle, valeur } });
        }

        async void InfosDomaines()
        {
            try
            {
                var infos = await Task.Run(() => Adresses.Liste());
                PosterDomaine("infos", infos);
                if (infos["attenteDesec"] != null && arretDomaine == null) RelierDomaine(AttendreDesec);
            }
            catch (Exception ex) { PosterDomaine("erreur", RaisonAdmin(ex)); }
        }

        async void RelierDomaine(Func<CancellationToken, string> travail)
        {
            if (apercu || !EstAdmin || Connexion.Installation == null) return;
            if (arretDomaine != null) arretDomaine.Cancel();
            var arret = arretDomaine = new CancellationTokenSource();
            string pret = null, erreur = null;
            try { pret = await Task.Run(() => travail(arret.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { erreur = RaisonAdmin(ex); }
            if (arret != arretDomaine) return;
            arretDomaine = null;
            if (arret.IsCancellationRequested) return;
            if (erreur != null) Journal("[Appli] Domaine pas relié : " + erreur);
            else Journal("[Appli] Domaine relié : " + pret + ".");
            PosterDomaine(erreur != null ? "erreur" : "pret", erreur ?? pret);
            if (erreur == null) InfosDomaines();
        }

        string AttendreDesec(CancellationToken arret)
        {
            Ui(() => { if (!arret.IsCancellationRequested) PosterDomaine("attend", "mail"); });
            return Desec.AttendreMail(arret);
        }

        void RelierCloudflare(string nom, string zone)
        {
            RelierDomaine(arret => Adresses.RelierCloudflare(nom, zone, OuvrirPageDomaine, a => Ui(() => { if (!arret.IsCancellationRequested) PosterDomaine("attend", a); }), arret));
        }

        void OuvrirPageDomaine(string url)
        {
            pageDomaine = url;
            OuvrirCloudflare(url);
        }

        async void Captcha()
        {
            try { PosterDomaine("captcha", await Task.Run(() => Desec.Captcha())); }
            catch (Exception ex) { PosterDomaine("erreur", ex.Message); }
        }

        CancellationTokenSource arretSite;

        void PosterSite(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "site" }, { cle, valeur } });
        }

        static string RaisonAdmin(Exception ex)
        {
            return ex is AccesRefuseException ? "la clé d'admin de ce PC est refusée par le cloud" : ex.Message;
        }

        async void InfosSite()
        {
            try { PosterSite("infos", await Task.Run(() => AdresseSite.Infos())); }
            catch (Exception ex) { PosterSite("erreur", RaisonAdmin(ex)); }
        }

        async void ChangerSite(Func<CancellationToken, string> travail)
        {
            if (arretSite != null) return;
            var arret = arretSite = new CancellationTokenSource();
            string cloud = Connexion.Url, site = null, erreur = null;
            try { site = await Task.Run(() => travail(arret.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { erreur = RaisonAdmin(ex); }
            arretSite = null;
            if (Connexion.Url != cloud) return;
            if (erreur != null) Journal("[Appli] Adresse du site : " + erreur);
            if (site != null)
            {
                Journal("[Appli] Le site est maintenant à " + site + ".");
                if (AdresseSite.ResteBranche != null) Journal("[Appli] Resté branché chez Cloudflare : " + AdresseSite.ResteBranche + ".");
                AdresseSite.ResteBranche = null;
                Instance.ChangerSite(site);
                EnvoyerEtat();
                PosterSite("pret", site);
                if (SiteVoulu) siteDansSecondes = 20;
            }
            if (erreur != null) PosterSite("erreur", erreur);
            else InfosSite();
        }

        void ActionSite(Dictionary<string, object> m)
        {
            if (apercu || !EstAdmin || Connexion.Installation == null) return;
            string nom = Json.Texte(m, "nom"), domaine = Json.Texte(m, "domaine"), zone = Json.Texte(m, "zone");
            Action<string> attend = a => Ui(() => PosterSite("attend", a));
            switch (Json.Texte(m, "faire"))
            {
                case "infos": if (arretSite == null) InfosSite(); break;
                case "mettre": ChangerSite(arret => AdresseSite.Mettre(nom, domaine, zone, attend, arret)); break;
                case "retirer": ChangerSite(arret => AdresseSite.Retirer()); break;
                case "arreter": if (arretSite != null) arretSite.Cancel(); break;
                case "page": if (pageDomaine != null) OuvrirCloudflare(pageDomaine); break;
                case "reconnecter":
                    string sous = Connexion.Installation;
                    ChangerSite(arret =>
                    {
                        attend("navigateur");
                        CompteCloudflare.Connecter(OuvrirPageDomaine, arret);
                        Installation.RetrouverCompte(sous);
                        return Json.Texte(m, "puis") == "retirer" ? AdresseSite.Retirer() : null;
                    });
                    break;
            }
        }

        void ActionDomaine(Dictionary<string, object> m)
        {
            if (apercu || !EstAdmin || Connexion.Installation == null) return;
            string nom = Json.Texte(m, "nom"), mail = (Json.Texte(m, "mail") ?? "").Trim();
            switch (Json.Texte(m, "faire"))
            {
                case "cloudflare": RelierCloudflare(nom, Json.Texte(m, "zone")); break;
                case "reconnecter":
                    RelierDomaine(arret =>
                    {
                        Ui(() => PosterDomaine("attend", "navigateur"));
                        CompteCloudflare.Connecter(OuvrirPageDomaine, arret);
                        return null;
                    });
                    break;
                case "page": if (pageDomaine != null) OuvrirCloudflare(pageDomaine); break;
                case "acheter": OuvrirCloudflare("https://dash.cloudflare.com/?to=/:account/domains/register"); break;
                case "conditions": try { Process.Start("https://desec.io/terms"); } catch { } break;
                case "motdepasse": try { Process.Start("https://desec.io/reset-password"); } catch { } break;
                case "infos": InfosDomaines(); break;
                case "captcha": Captcha(); break;
                case "inscrire":
                    RelierDomaine(arret => { Desec.Inscrire(nom, mail, Json.Texte(m, "captcha"), Json.Texte(m, "lettres")); return AttendreDesec(arret); });
                    break;
                case "attendre": RelierDomaine(AttendreDesec); break;
                case "compte": RelierDomaine(arret => Desec.Connecter(nom, mail, Json.Texte(m, "motDePasse"))); break;
                case "arreter":
                    if (arretDomaine != null) arretDomaine.Cancel();
                    arretDomaine = null;
                    if (Json.Vrai(m, "oublier")) Desec.Annuler();
                    break;
            }
        }

        static object[] MondesApercu()
        {
            long maintenant = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
            return new object[]
            {
                new Dictionary<string, object> { { "jeu", "minecraft" }, { "chemin", @"C:\Users\Moi\AppData\Roaming\.minecraft\saves\Survie solo" }, { "nom", "Survie solo" },
                    { "version", "26.2" }, { "date", maintenant - 80000000L }, { "taille", 312000000L }, { "refus", null } },
                new Dictionary<string, object> { { "jeu", "palworld" }, { "chemin", @"C:\Cloudex\app\palserver\Pal\Saved\SaveGames\0\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F" },
                    { "monde", "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F" }, { "date", maintenant - 3600000L }, { "taille", 2741310L }, { "joueurs", 2 }, { "coop", false } },
                new Dictionary<string, object> { { "jeu", "palworld" }, { "chemin", @"C:\Users\Moi\AppData\Local\Pal\Saved\SaveGames\76561190000000000\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5E" },
                    { "monde", "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5E" }, { "date", maintenant - 9000000000L }, { "taille", 1650000L }, { "joueurs", 2 }, { "coop", true }, { "steam", "76561190000000001" } }
            };
        }

        void ChoisirMonde()
        {
            if (!EstAdmin) return;
            var reponse = new Dictionary<string, object> { { "type", "mondeChoisi" } };
            using (var d = new FolderBrowserDialog { Description = "Dossier du monde (celui qui contient level.dat, ou Level.sav pour Palworld)", ShowNewFolderButton = false })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var monde = Palworld.DecrireMonde(d.SelectedPath) ?? MondesSolo.Decrire(d.SelectedPath);
                    if (monde == null) reponse["erreur"] = "pas de monde Minecraft ni Palworld dans ce dossier";
                    else reponse["monde"] = AvecDeja(monde);
                }
                catch (Exception ex) { reponse["erreur"] = ex.Message; }
            }
            Poster(reponse);
        }

        async void Creer(Dictionary<string, object> m)
        {
            if (!EstAdmin || creationEnCours) return;
            bool pal = Json.Texte(m, "jeu") == "palworld", pvp = !pal && Json.Texte(m, "genre") == ServeurPvp.Genre;
            if (!apercu && (!PeutChanger() || serveur != null))
            {
                const string occupe = "ce PC est occupé. Arrête d'abord le serveur qu'il héberge, ou réessaie dans un instant";
                Journal("[Appli] Création impossible pour l'instant : " + occupe + ".");
                PosterCreation(new Dictionary<string, object> { { "erreur", occupe } });
                return;
            }
            // Un serveur neuf y ferait une liste sans les autres : leurs codes seraient refusés pour de bon.
            if (!apercu && cloudPerdu != null)
            {
                PosterCreation(new Dictionary<string, object> { { "erreur", "la liste des serveurs a été effacée chez Cloudflare. Répare-la d'abord depuis la fenêtre de Cloudex" } });
                return;
            }
            var c = new Creation
            {
                Id = Json.Texte(m, "id"), Nom = (Json.Texte(m, "nom") ?? "").Trim(), Jeu = pal ? "palworld" : null,
                Pvp = pvp, Version = pvp ? ServeurPvp.Minecraft : Json.Texte(m, "version"), Joignable = pal || Json.Vrai(m, "avecAdresse"), Domaine = Json.Texte(m, "domaine"),
                SourcePalworld = pal ? Json.Texte(m, "source") : null, SourceMinecraft = pal ? null : Json.Texte(m, "source"),
                Reglages = ReglagesServeur.Depuis(pal ? null : Json.Dico(m, "reglages")), ReglagesPartie = pal ? Json.Dico(m, "reglages") : null, Bedrock = !m.ContainsKey("bedrock") || Json.Vrai(m, "bedrock"),
                ModpackProjet = pal || pvp ? null : Json.Texte(Json.Dico(m, "modpack"), "projet"), ModpackVersion = pal || pvp ? null : Json.Texte(Json.Dico(m, "modpack"), "version"),
                Modes = Json.Dicos(m, "modes").Select(x => new ModeFun { Projet = Json.Texte(x, "projet"), Version = Json.Texte(x, "version"), Sha512 = Json.Texte(x, "sha512") }).ToList()
            };
            annulCreation = new CancellationTokenSource();
            c.Annulation = annulCreation.Token;
            var derniere = DateTime.MinValue;
            c.Etape = (etape, texte, fait, total) =>
            {
                if (total > 0 && fait < total && (DateTime.Now - derniere).TotalMilliseconds < 250) return;
                derniere = DateTime.Now;
                Ui(() => PosterCreation(new Dictionary<string, object> { { "etape", etape }, { "texte", texte }, { "fait", fait }, { "total", total } }));
            };
            c.Conversion = (conversion, demande) => Ui(() => ConvertirCoop(conversion, demande));
            creationEnCours = true;
            EnvoyerEtat();
            if (c.Palworld) Journal("[Appli] Création du serveur « " + c.Nom + " » (Palworld, " + c.Adresse + ", "
                + (c.SourcePalworld != null ? "monde importé de " + c.SourcePalworld : "nouveau monde") + ")…");
            else Journal("[Appli] Création du serveur « " + c.Nom + " » (" + (c.Pvp ? "PvP, " : "") + (c.ModpackVersion != null ? "modpack" : "Minecraft " + c.Version) +
                (c.SourceMinecraft != null ? ", monde importé de " + c.SourceMinecraft : "") +
                (c.Joignable ? ", " + c.Adresse : ", sans adresse") + ")…");

            Dictionary<string, object> d = null;
            string erreur = null;
            bool annule = false;
            try { d = apercu ? await SimulerCreation(c) : await Task.Run(() => c.Lancer()); }
            catch (OperationCanceledException) { annule = true; }
            catch (Exception ex) { erreur = RaisonAdmin(ex); }
            creationEnCours = false;
            annulCreation = null;
            FermerVueCoop();
            if (annule || erreur != null)
            {
                Journal("[Appli] Création du serveur « " + c.Nom + " » " + (annule ? "annulée." : "ratée : " + erreur));
                if (annule) PosterCreation(new Dictionary<string, object> { { "annule", true } });
                else PosterCreation(new Dictionary<string, object> { { "erreur", erreur } });
                EnvoyerEtat();
                return;
            }

            Journal("[Appli] Serveur « " + c.Nom + " » créé.");
            foreach (var remarque in c.Remarques) Journal("[Appli] À noter : " + remarque + ".");
            PosterCreation(new Dictionary<string, object>
            {
                { "fini", true }, { "code", Connexion.CodeComplet(c.Code) }, { "nom", c.Nom }, { "adresse", c.Joignable ? c.Adresse : null },
                // <id>.<domaine> est l'adresse de jeu (box de l'hôte), pas la page du serveur.
                { "site", Instance.PageSite(c.Id) },
                { "remarques", c.Remarques.ToArray() }
            });
            if (apercu) { EnvoyerEtat(); return; }
            var s = new InfosServeur { Id = c.Id, Code = c.Code };
            s.MajDepuis(d);
            // La réponse de l'admin ne donne que le nom de l'emplacement : le détail vient de /serveur, relu avant d'héberger.
            if (c.Joignable && !string.IsNullOrEmpty(Json.Texte(d, "relais"))) s.Joignable = true;
            MesServeurs.Ajouter(s);
            if (MesServeurs.Liste.Count == 1) siteDansSecondes = 60;
            if (PeutChanger())
            {
                ChoisirServeur(s);
                Demarrer();
            }
            else EnvoyerEtat();
        }

        void PosterCreation(Dictionary<string, object> m)
        {
            m["type"] = "creation";
            Poster(m);
        }

        async Task<Dictionary<string, object>> SimulerCreation(Creation c)
        {
            long taille = c.Palworld ? 5400000000L : 64000000L;
            foreach (var e in new[]
            {
                new[] { "verif", "Vérification du nom et de l'adresse…" },
                new[] { "telechargement", c.Palworld ? "Installation du serveur dédié Palworld…" : "1/5 : Paper " + c.Version + " build 12…" },
                new[] { "lancement", c.SourcePalworld != null ? "Copie du monde (l'original n'est pas touché)…" : "Premier lancement " + (c.Palworld ? "du serveur dédié" : "de Paper") + " (création du monde)…" },
                new[] { "enregistrement", "Enregistrement du serveur…" }
            })
            {
                c.Etape(e[0], e[1], 0, 0);
                if (e[0] == "telechargement")
                    for (int i = 1; i <= 20; i++)
                    {
                        await Task.Delay(100, c.Annulation);
                        c.Etape(e[0], e[1], i * taille / 20, taille);
                    }
                await Task.Delay(1500, c.Annulation);
            }
            c.Code = "ABCD-EFGH-JKMN";
            return new Dictionary<string, object>();
        }

        async void DonnerAdresse()
        {
            var s = actuel;
            if (!EstAdmin || s == null || adresseEnCours) return;
            // Donnée entre-temps depuis un autre PC : la fenêtre de la page attend quand même une réponse.
            if (s.Joignable) { PosterAdresse(new Dictionary<string, object> { { "fini", true } }); return; }
            adresseEnCours = true;
            Journal("[Appli] « " + s.Nom + " » reçoit son adresse…");
            string erreur = null;
            try
            {
                if (apercu) await Task.Delay(1500);
                else await Task.Run(() => DonnerAdresseCloud(s));
            }
            catch (Exception ex) { erreur = RaisonAdmin(ex); }
            adresseEnCours = false;
            if (erreur != null)
            {
                Journal("[Appli] Adresse de « " + s.Nom + " » pas changée : " + erreur);
                PosterAdresse(new Dictionary<string, object> { { "erreur", erreur } });
                return;
            }
            Journal("[Appli] « " + s.Nom + " » a maintenant une adresse. Elle marchera dès son prochain démarrage.");
            PosterAdresse(new Dictionary<string, object> { { "fini", true } });
            if (apercu) { s.Joignable = true; EnvoyerEtat(); return; }
            await RafraichirInfos(s);
        }

        void DonnerAdresseCloud(InfosServeur s)
        {
            var r = Nuage.Appeler("GET", "/admin/serveurs", null, null, Admin.Cle, 15000, "");
            var enregistre = Json.Dico(Json.Dico(r.Donnees, "serveurs"), s.Id);
            if (enregistre == null) throw new Exception("ce serveur n'est pas dans le registre du cloud");
            string dns = Json.Texte(enregistre, "dns");
            var corps = new Dictionary<string, object>
            {
                { "id", s.Id }, { "relais", "libre" },
                { "dns", dns != null && Instance.Domaine != null && dns.EndsWith("." + Instance.Domaine) ? dns.Substring(0, dns.Length - Instance.Domaine.Length - 1) : s.Id }
            };
            Creation.Verifier(Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, ""));
        }

        void PosterAdresse(Dictionary<string, object> m)
        {
            m["type"] = "adresse";
            Poster(m);
        }

        async void MigrerConnexion()
        {
            if (migrationEnCours) return;
            migrationEnCours = true;
            prochaineMigration = DateTime.Now.AddSeconds(30);
            try
            {
                // Code vide : l'appel part avec l'ancienne clé, même si un autre code a été entré entre-temps.
                string cloud = Connexion.Url;
                var r = await Task.Run(() => Nuage.Appeler("POST", "/migration", new Dictionary<string, object>(), null, null, 15000, ""));
                if (cloud != Connexion.Url) return;
                string id = Creation.IdRecu(r.Donnees), code = Json.Texte(r.Donnees, "code");
                if (r.Ok && id != null && code != null)
                {
                    var s = MesServeurs.Trouver(id) ?? new InfosServeur { Id = id, Code = code };
                    s.MajDepuis(r.Donnees);
                    MesServeurs.Ajouter(s);
                    Journal("[Appli] Ton serveur « " + s.Nom + " » est maintenant dans ta liste de serveurs.");
                    migration = false;
                    if (actuel == null) ChoisirServeur(s);
                }
                else if (r.Code == 404) migration = false;
            }
            catch (AccesRefuseException) { migration = false; }
            catch (Exception ex) { NuageKo(ex); }
            finally
            {
                migrationEnCours = false;
                EnvoyerEtat();
            }
        }

        async Task<bool> RafraichirInfos(InfosServeur s = null)
        {
            s = s ?? actuel;
            if (s == null) return false;
            if (s == actuel) prochainesInfos = DateTime.Now.AddMinutes(10);
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, s.Code));
                if (!r.Ok) return false;
                s.MajDepuis(r.Donnees);
                MesServeurs.Enregistrer();
                if (s == actuel) Text = Chemins.NomAppli + " – " + s.Nom;
                EnvoyerEtat();
                return true;
            }
            catch (AccesRefuseException ex)
            {
                if (s == actuel) NuageKo(ex);
                return false;
            }
            catch { return false; }
        }

        bool ListeVue { get { return pageprete && !rangee && WindowState != FormWindowState.Minimized; } }

        // Chaque appel compte dans le quota gratuit de Cloudflare. 100 s au plus : un ordre du site se contente d'un état
        // de moins de 2 minutes (ChoisirServeur).
        bool AutresARelire(DateTime t)
        {
            var autres = MesServeurs.Liste.Where(s => actuel == null || s.Id != actuel.Id).ToList();
            if (autres.Count == 0) return false;
            object resume;
            bool manque = autres.Any(s => !etatsAutres.TryGetValue(s.Id, out resume) || Json.Texte(resume as Dictionary<string, object>, "erreur") == "reseau");
            return t >= autresLus.AddSeconds(ListeVue || manque ? 20 : Math.Max(20, Math.Min(100, 10 * autres.Count)));
        }

        async void SonderAutres()
        {
            if (autresEnCours) return;
            autresEnCours = true;
            autresLus = DateTime.Now;
            try
            {
                foreach (var s in MesServeurs.Liste.ToList())
                {
                    if (actuel != null && s.Id == actuel.Id) continue;
                    Dictionary<string, object> resume;
                    try
                    {
                        string cloud = Connexion.Url;
                        var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                        if (cloud != Connexion.Url) return;
                        resume = Resume(r.Donnees);
                        RetenirEtat(s.Id, r.Donnees);
                        if (!s.Palworld) SignalerDemandes(s.Id, r.Donnees);
                    }
                    catch (ServeurSupprimeException ex) { ServeurSupprime(s, ex.Nom); continue; }
                    catch (AccesRefuseException) { resume = new Dictionary<string, object> { { "erreur", "code" } }; ReprendreLien(); }
                    catch { resume = new Dictionary<string, object> { { "erreur", "reseau" } }; }
                    etatsAutres[s.Id] = resume;
                }
            }
            finally
            {
                autresEnCours = false;
                EnvoyerEtat();
            }
        }

        bool ServeurSupprime(InfosServeur s, string nom)
        {
            if (MesServeurs.Trouver(s.Id) == null) return false;
            bool affiche = actuel != null && actuel.Id == s.Id;
            if (affiche && !apercu && !PeutChanger()) return false;
            MesServeurs.Liste.RemoveAll(x => x.Id == s.Id);
            etatsAutres.Remove(s.Id);
            derniersEtats.Remove(s.Id);
            autresLus = DateTime.MinValue;
            Journal("[Appli] « " + (nom ?? s.Nom) + " » a été supprimé par l'admin : il n'est plus dans la liste.");
            if (affiche)
            {
                var autre = MesServeurs.Liste.FirstOrDefault();
                if (autre != null) ChoisirServeur(autre);
                else
                {
                    actuel = null;
                    Connexion.Code = null;
                    MesServeurs.Dernier = null;
                    synchro = null;
                    distant = null;
                    erreurNuage = cloudPerdu = alerte = null;
                    codeRefuse = false;
                    joueurs.Clear();
                    bedrockHote = bedrockPort = null;
                    pluginsEnRetard = null;
                    pluginsManifeste = null;
                    Text = Chemins.NomAppli;
                }
            }
            MesServeurs.Enregistrer();
            Poster(new Dictionary<string, object> { { "type", "serveurSupprime" }, { "id", s.Id }, { "nom", nom ?? s.Nom } });
            EnvoyerEtat();
            return true;
        }

        // Rien n'est effacé (serveurs.ps1 -Restaurer le remet).
        async void SupprimerServeur()
        {
            var s = actuel;
            if (!EstAdmin || s == null || suppressionEnCours) return;
            string refus = s.Id == "principal" ? "Ce serveur ne se supprime pas"
                : !apercu && (!PeutChanger() || Mode() != "libre") ? "personne ne doit l'héberger. Attends qu'il soit libre" : null;
            if (refus != null)
            {
                Poster(new Dictionary<string, object> { { "type", "suppression" }, { "erreur", refus } });
                return;
            }
            suppressionEnCours = true;
            Journal("[Appli] Suppression de « " + s.Nom + " »…");
            string erreur = null;
            try
            {
                if (apercu) await Task.Delay(1000);
                else
                {
                    var r = await Task.Run(() => Nuage.Appeler("POST", "/admin/supprimer",
                        new Dictionary<string, object> { { "id", s.Id } }, null, Admin.Cle, 30000, ""));
                    if (!r.Ok) erreur = RefusSuppression(r.Donnees);
                }
            }
            catch (Exception ex) { erreur = RaisonAdmin(ex); }
            suppressionEnCours = false;
            if (erreur != null)
            {
                Journal("[Appli] « " + s.Nom + " » pas supprimé : " + erreur);
                Poster(new Dictionary<string, object> { { "type", "suppression" }, { "erreur", erreur } });
                return;
            }
            // D'abord la liste (serveurSupprime ferme la fenêtre d'attente), puis la fin. « retire » faux : ce PC ne
            // l'a pas retiré lui-même (déjà fait par un sondage, ou plus libre).
            bool retire = ServeurSupprime(s, s.Nom);
            Poster(new Dictionary<string, object> { { "type", "suppression" }, { "fini", true }, { "retire", retire } });
        }

        static string RefusSuppression(Dictionary<string, object> d)
        {
            switch (Json.Texte(d, "erreur"))
            {
                case "heberge": return Json.Texte(d, "pseudo") + " l'héberge. Attends qu'il soit libre";
                case "principal": return "Ce serveur ne se supprime pas";
                case "absent": return "il n'est déjà plus dans le cloud";
                case "synchro": return "son adresse n'a pas pu être retirée (" + Json.Texte(d, "detail") + ")";
                default: return "refusé par le cloud (" + (Json.Texte(d, "erreur") ?? "?") + ")";
            }
        }

        string NomServeur(string id)
        {
            var s = MesServeurs.Trouver(id);
            return s != null ? s.Nom : id;
        }

        static Dictionary<string, object> Resume(Dictionary<string, object> d)
        {
            var h = Json.Dico(d, "hebergeur");
            var demande = Json.Dicos(Json.Dico(d, "acces"), "demandes").FirstOrDefault();
            string qui = demande != null ? Json.Texte(demande, "pseudo") : null;
            if (h == null) return new Dictionary<string, object> { { "hebergeur", null }, { "demande", qui } };
            var p = Json.Dico(h, "passage");
            return new Dictionary<string, object>
            {
                { "hebergeur", new Dictionary<string, object> { { "pseudo", Json.Texte(h, "pseudo") }, { "etat", Json.Texte(h, "etat") } } },
                { "joueurs", Json.Textes(h, "joueurs").Count },
                { "relais", p != null && Json.Dico(p, "candidat") == null },
                { "demande", qui }
            };
        }

        void SignalerDemandes(string id, Dictionary<string, object> d)
        {
            bool nouvelle = false;
            foreach (var e in Json.Dicos(Json.Dico(d, "acces"), "demandes"))
            {
                string pseudo = Json.Texte(e, "pseudo");
                if (string.IsNullOrEmpty(pseudo) || !demandesVues.Add(id + "|" + pseudo.ToLowerInvariant() + "|" + Json.Nombre(e, "quand"))) continue;
                nouvelle = true;
                bool endroit = Json.Texte(e, "sorte") == "endroit";
                Journal("[Appli] " + pseudo + (endroit ? " se connecte à " + NomServeur(id) + " depuis un nouvel endroit"
                    : " demande à entrer sur " + NomServeur(id)) + " : accepte ou refuse en haut de la page du serveur.");
                if (actuel != null && actuel.Id == id && jeton != null && serveur != null && !serveur.HasExited && entreeServeur != null)
                {
                    string texte = endroit ? pseudo + " se connecte depuis un nouvel endroit. " : pseudo + " demande à entrer sur le serveur. ";
                    string tellraw = "tellraw @a [\"\",{\"text\":\"[Cloudex] \",\"color\":\"gold\"},{\"text\":" + JsonAscii(texte)
                        + "},{\"text\":" + JsonAscii("Accepte-le ou refuse-le dans l'appli Cloudex.") + ",\"color\":\"gray\"}]";
                    try { entreeServeur.WriteLine(tellraw); } catch { }
                }
            }
            if (nouvelle) Clignoter();
        }

        // Sans caractère hors ASCII : la console du serveur le lit quel que soit l'encodage.
        static string JsonAscii(string texte)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in texte)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32 || c > 126) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        async void DeciderAcces(string pseudo, string decision)
        {
            var s = actuel;
            if (s == null || string.IsNullOrEmpty(pseudo)) return;
            if (apercu) { Journal("[Appli] Aperçu : " + decision + " " + pseudo + " (rien n'est envoyé)."); return; }
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/acces/decider", new Dictionary<string, object>
                    { { "pseudo", pseudo }, { "decision", decision }, { "par", moi.Pseudo } }, null, null, 15000, s.Code));
                if (Json.Texte(r.Donnees, "refusDroit") != null) { Journal("[Appli] " + Interdit("joueurs")); return; }
                if (r.Code != 200) { Journal("[Appli] Le cloud n'a pas pris en compte ce choix (" + r.Code + ")."); return; }
                if (s != actuel) return;
                Journal("[Appli] " + pseudo + (decision == "accepter" ? " peut entrer sur " : decision == "refuser" ? " est refusé sur " : " est retiré de la liste de ") + s.Nom + ".");
                if (decision != "accepter" && jeton != null && serveur != null && !serveur.HasExited && entreeServeur != null
                    && joueurs.Any(j => string.Equals(j, pseudo, StringComparison.OrdinalIgnoreCase)))
                    try { entreeServeur.WriteLine("kick " + pseudo + " Tu n'es plus sur la liste de ce serveur."); } catch { }
                if (jeton == null) MajDistant(r.Donnees);
                else { var a = Json.Dico(r.Donnees, "acces"); if (a != null && distant != null) distant["acces"] = a; }
                EnvoyerEtat();
            }
            catch (Exception ex) { Journal("[Appli] Choix non envoyé : " + ex.Message); }
        }

        async void SignalerConnexion()
        {
            if (accesEnCours || apercu) return;
            accesEnCours = true;
            prochainSignalAcces = DateTime.Now.AddMinutes(5);
            serveursSignales = MesServeurs.Liste.Count;
            try
            {
                string lu = await Task.Run(() => PseudoMinecraft.Trouver()), avant = moi.Pseudo;
                if (moi.SuivreLanceur(lu))
                {
                    Journal("[Appli] Ton launcher est passé au pseudo " + lu + " : Cloudex le suit" + (avant == null ? "." : " (avant : " + avant + "). Pour Minecraft c'est un nouveau joueur, sans ton ancien personnage : l'admin peut le lui transférer."));
                    EnvoyerEtat();
                }
                foreach (var s in MesServeurs.Liste.ToList())
                {
                    try
                    {
                        string pseudo = moi.PseudoPour(s.Palworld);
                        await Task.Run(() => Nuage.Appeler("POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, null, null, 15000, s.Code));
                        // En IPv4 aussi : l'adresse d'où ce joueur arrivera chez l'hôte.
                        await Task.Run(() => Nuage.AppelerPar(System.Net.Sockets.AddressFamily.InterNetwork, "POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, 15000, s.Code));
                    }
                    catch { }
                }
            }
            finally { accesEnCours = false; }
        }

        // Bedrock et serveurs sans adresse ne passent pas par la garde du plugin : l'appli qui héberge compare à la liste.
        async void VerifierEntree(string nom)
        {
            var s = actuel;
            if (s == null || s.Palworld || string.IsNullOrEmpty(nom) || apercu) return;
            if (!nom.StartsWith(".") && s.Joignable) return;   // Java : vérifié par le plugin ; du réseau de l'hôte, retenu au signal
            if (string.Equals(nom, moi.Pseudo, StringComparison.OrdinalIgnoreCase)) return;
            Dictionary<string, object> acces;
            try { acces = Json.Dico((await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code))).Donnees, "acces"); }
            catch { acces = Json.Dico(distant, "acces"); }
            if (s != actuel || acces == null || !Json.Vrai(acces, "actif")) return;
            Func<string, bool> dans = cle => Json.Dicos(acces, cle).Any(j => string.Equals(Json.Texte(j, "pseudo"), nom, StringComparison.OrdinalIgnoreCase));
            if (dans("joueurs")) return;
            bool refuse = dans("refuses");
            if (!refuse)
            {
                Dictionary<string, object> r;
                try { r = (await Task.Run(() => Nuage.Appeler("POST", "/acces/demande", new Dictionary<string, object> { { "pseudo", nom } }, null, null, 15000, s.Code))).Donnees; }
                catch { return; }   // cloud injoignable : on laisse jouer
                if (s == actuel && jeton != null && Json.Dico(r, "acces") != null && distant != null) { distant["acces"] = Json.Dico(r, "acces"); EnvoyerEtat(); }
                if (Json.Vrai(r, "accepte")) { Journal("[Appli] " + nom + " arrive pour la première fois sur " + s.Nom + "."); return; }
                refuse = Json.Vrai(r, "refuse");
                if (!refuse) { Journal("[Appli] " + nom + " joue sans être noté dans la liste des joueurs : le cloud n'a pas pris son pseudo."); return; }
            }
            if (jeton != null && serveur != null && !serveur.HasExited && entreeServeur != null)
                try { entreeServeur.WriteLine("kick " + nom + " Tu es banni de " + s.Nom + ". Pour revenir, demande à l'hôte de te débannir."); } catch { }
            Journal("[Appli] " + nom + " est refusé sur " + s.Nom + " : expulsé.");
        }

        void EnvoyerConsole()
        {
            if (aEnvoyer.Count == 0 || !pageprete || vueEndormie) return;
            Poster(new Dictionary<string, object> { { "type", "console" }, { "lignes", LignesPermises(aEnvoyer).ToArray() } });
            aEnvoyer.Clear();
        }

        void Ui(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        void Journal(string ligne)
        {
            // Gardé d'un serveur à l'autre : une ligne interdite ici se montrerait sur un serveur où la console est permise.
            historique.AddRange(LignesPermises(new[] { ligne }));
            if (historique.Count > MaxHistorique) historique.RemoveRange(0, historique.Count - MaxHistorique);
            aEnvoyer.Add(ligne);
            ConsolePourSite(ligne);
            if (aEnvoyer.Count > MaxHistorique) aEnvoyer.RemoveRange(0, aEnvoyer.Count - MaxHistorique);
            if (!apercu && (ligne.StartsWith("[Appli]") || ligne.StartsWith("> ")))
                Program.JournalFichier(ligne);
        }

        void JournalUi(string ligne)
        {
            Ui(() => Journal(ligne));
        }

        void ChangerEtat(Etat nouvel, string nouveauDetail)
        {
            etat = nouvel;
            if (nouveauDetail != null) detail = nouveauDetail;
            if (nouvel == Etat.EnLigne && debutEnLigne == 0) debutEnLigne = Epoque();
            if (nouvel == Etat.Arrete) { debutEnLigne = 0; consoleConnexion = null; }
            EnvoyerEtat();
        }

        void Progression(string texte, long fait, long total)
        {
            if (texte != null && texte != progTexte && jeton != null && prochainSignal > DateTime.Now.AddSeconds(3))
                prochainSignal = DateTime.Now.AddSeconds(1);
            progTexte = texte;
            progFait = fait;
            progTotal = total;
            if (texte == null || fait >= total || (DateTime.Now - derniereProg).TotalMilliseconds > 250)
            {
                derniereProg = DateTime.Now;
                EnvoyerEtat();
            }
        }

        void InfoAdresse(string nouvelEtat, string message)
        {
            Ui(() =>
            {
                adresseEtat = nouvelEtat;
                Journal("[Appli] " + message);
                if (etat == Etat.Demarrage || etat == Etat.EnLigne) detail = message;
                EnvoyerEtat();
            });
        }

        static long Epoque()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        void MajDerniereSauvegarde()
        {
            try
            {
                var local = synchro.Local;
                derniereSauvegarde = local == null || local.Date <= 0 ? null : Quand(local.Date).Substring(3);
            }
            catch { derniereSauvegarde = null; }
        }

        int LirePropriete(string cle, int defaut)
        {
            try
            {
                foreach (var ligne in File.ReadAllLines(Path.Combine(Ici.Dossier, "server.properties")))
                    if (ligne.StartsWith(cle + "=")) return int.Parse(ligne.Substring(cle.Length + 1).Trim());
            }
            catch { }
            return defaut;
        }

        void EmpecherVeille(bool oui)
        {
            // ES_CONTINUOUS (+ ES_SYSTEM_REQUIRED)
            SetThreadExecutionState(oui ? 0x80000001u : 0x80000000u);
        }

        static int MemoireLibreGo()
        {
            var m = new EtatMemoire { Taille = (uint)Marshal.SizeOf(typeof(EtatMemoire)) };
            return GlobalMemoryStatusEx(ref m) ? (int)(m.DispoPhys / (1024UL * 1024 * 1024)) : 0;
        }

        // 6 Go au plus : il faut en laisser à Minecraft quand l'hébergeur joue sur le même PC.
        // Gros modpack : Better MC (200 mods) occupe déjà 2,8 Go sans personne.
        public static int MemoireJavaGo(ListeMods l = null)
        {
            var m = new EtatMemoire { Taille = (uint)Marshal.SizeOf(typeof(EtatMemoire)) };
            if (!GlobalMemoryStatusEx(ref m)) return 4;
            int go = (int)(m.TotalPhys / (1024UL * 1024 * 1024));
            bool gros = l != null && l.Modpack != null;
            return gros ? Math.Max(3, Math.Min(6, go / 3)) : Math.Max(2, Math.Min(6, go / 4));
        }

        bool AvoirPseudo() { return AvoirPseudo(EstPalworld); }
        string PseudoIci { get { return moi.PseudoPour(EstPalworld); } }

        bool AvoirPseudo(bool palworld)
        {
            if (TrouverPseudo(palworld)) return true;
            DemanderPseudo(palworld);
            return false;
        }

        bool TrouverPseudo(bool palworld)
        {
            if (moi.PseudoPour(palworld) != null) return true;
            if (apercu) return false;
            string minecraft = PseudoMinecraft.Trouver(), trouve = minecraft ?? (palworld ? PseudoSteam.Trouver() : null);
            if (trouve == null) return false;
            ChangerPseudo(trouve, minecraft == null);
            return true;
        }

        void DemanderPseudo(bool palworld)
        {
            Poster(new Dictionary<string, object> { { "type", "pseudo" }, { "actuel", moi.PseudoPour(palworld) }, { "palworld", palworld } });
        }

        void ChangerPseudo(string texte, bool palworld)
        {
            texte = (texte ?? "").Trim();
            if (!Regex.IsMatch(texte, "^[A-Za-z0-9_]{3,16}$")) { DemanderPseudo(palworld); return; }
            moi.Nommer(texte, palworld);
            moi.Enregistrer();
            Journal("[Appli] Pseudo de ce PC : " + texte + ".");
            EnvoyerEtat();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Clignotement
        {
            public uint Taille;
            public IntPtr Fenetre;
            public uint Drapeaux, Nombre, Delai;
        }

        [DllImport("user32.dll")]
        static extern bool FlashWindowEx(ref Clignotement c);

        void Clignoter()
        {
            if (rangee) { Bulle("Quelqu'un demande à entrer sur ton serveur."); return; }
            try
            {
                if (ContainsFocus || !IsHandleCreated) return;
                var c = new Clignotement { Taille = (uint)Marshal.SizeOf(typeof(Clignotement)), Fenetre = Handle, Drapeaux = 3 | 12 };   // FLASHW_ALL | FLASHW_TIMERNOFG
                FlashWindowEx(ref c);
            }
            catch { }
        }

        bool InvitationArrivee()
        {
            Func<string, bool> vient = nom => { string f = Path.Combine(Groupes.Dossier(Chemins.Racine, nom), "app", "invitation.txt"); return File.Exists(f) && File.GetLastWriteTime(f) > DateTime.Now.AddMinutes(-1); };
            if (vient(Chemins.Groupe)) { LireInvitation(); return true; }
            var g = AutresGroupes().FirstOrDefault(x => vient(x.Nom));
            if (g == null) return false;
            string refus = OuvrirGroupe(g.Nom);
            if (refus != null) MontrerRefus(refus);
            return true;
        }

        void LienDuSite(string lien, bool dansLaFenetre = false)
        {
            bool onglet = !dansLaFenetre && initialise && SuiviDansLOnglet(lien);
            // relier/ vient d'une page pas connectée, qui ne voit jamais ce PC : son lien peut être bon.
            if (!canalPret || (onglet && !LienCloudex.Relie(lien))) RelierMaintenant();
            if (onglet)
            {
                finRangee = DateTime.MinValue;
                SortirDuSommeil();
                if (rangee) AttendreOnglet(lien);
                if (!extinction) fermetureDemandee = false;
            }
            else
            {
                rangerApresLien = rangee && LienCloudex.Relie(lien);
                RouvrirFenetre();
            }
            if (lien == LienCloudex.Devant && initialise && InvitationArrivee()) return;
            var l = LienCloudex.Lire(lien);
            if (!initialise && !Connexion.Prete) options.Lien = lien;
            if (l == null || l[0] == null || !initialise || LienDAilleurs(l, lien) || !Connexion.Prete) return;
            if (LienCloudex.Relie(lien)) RelierNavigateur(l[0]);
            var s = MesServeurs.Trouver(l[0]);
            if (s == null)
            {
                if (l[1] != null) { if (!lienEnCours) lienAjoute = lien; AjouterCode(l[1], true); }
                return;
            }
            if (surSite && sitePret && !dansLaFenetre && !onglet) vue.CoreWebView2.Navigate(FenetreSite.Adresse(siteAffiche, null, s.Id));
            if (actuel != null && actuel.Id == s.Id) return;
            if (PeutChanger()) ChoisirServeur(s);
            else Journal("[Appli] « " + s.Nom + " » (lien du site) s'affichera quand ce PC aura fini avec « " + actuel.Nom + " ».");
        }

        // Un code ne part que vers Connexion.Ici.
        static bool LienDIci(string[] lien) { return Connexion.Ici(lien[2]) || (lien[2] != null && lien[2] == Instance.Site && MesServeurs.Trouver(lien[0]) != null); }

        bool LienDAilleurs(string[] lien, string brut)
        {
            if (lien == null || lien[0] == null || (Connexion.Prete && LienDIci(lien))) return false;
            var g = Groupes.PourLien(AutresGroupes(), null, lien);
            if (g != null)
            {
                string refus = OuvrirGroupe(g.Nom, brut);
                if (refus != null) MontrerRefus(refus);
            }
            else if (lien[1] != null && lien[2] != null) { if (!lienEnCours) lienAjoute = brut; AjouterCode(lien[1] + "@" + lien[2], true); }
            else if (!SansAttache) MontrerRefus(Inconnu);
            return true;
        }

        void AttirerAttention(string bulle)
        {
            if (surSite || rangee) { Bulle(bulle); return; }
            DevantTout();
        }

        void RemplirApercu()
        {
            var args = LienCloudex.Recus;
            if (args.Contains("--apercu-vide")) { EnvoyerEtat(); return; }
            var lagon = new InfosServeur
            {
                Id = "principal", Nom = "Survie Lagon", Joignable = true,
                Adresses = new Dictionary<string, object>
                {
                    { "java", "minecraft.exemple.fr" }, { "bedrock", "minecraft.exemple.fr" }, { "portBedrock", "19201" }
                }
            };
            MesServeurs.Liste.Add(lagon);
            MesServeurs.Liste.Add(new InfosServeur
            {
                Id = "creatif", Nom = "Créatif", Joignable = true,
                Adresses = new Dictionary<string, object>
                {
                    { "java", "creatif.exemple.fr" }, { "bedrock", "creatif.wdn.gg" }, { "portBedrock", "443" }, { "nethernet", true }
                }
            });
            MesServeurs.Liste.Add(new InfosServeur { Id = "test", Nom = "Test" });
            etatsAutres["creatif"] = Resume(new Dictionary<string, object>
            {
                { "hebergeur", new Dictionary<string, object> { { "pseudo", "lucas889" }, { "etat", "enligne" }, { "joueurs", new[] { "lucas889", "Tom" } } } }
            });
            etatsAutres["test"] = Resume(new Dictionary<string, object>());
            if (args.Contains("--apercu-sans-adresse") || options.Serveur != null)
            {
                actuel = (options.Serveur != null ? MesServeurs.Trouver(options.Serveur) : null) ?? MesServeurs.Trouver("test");
                Text = Chemins.NomAppli + " – " + actuel.Nom;
                detail = DetailRepos;
                Journal("[Appli] Prêt. " + DetailRepos);
                EnvoyerEtat();
                return;
            }
            actuel = lagon;
            Text = Chemins.NomAppli + " – " + lagon.Nom;
            pluginsEnRetard = new List<string> { "Geyser 2.12.0 (build 1265)", "ViaVersion 5.12.1", "ViaBackwards 5.12.1" };
            {
                long t = Epoque();
                Func<string, string, long, Dictionary<string, object>> demande = (pseudo, sorte, minutes) =>
                    new Dictionary<string, object> { { "pseudo", pseudo }, { "sorte", sorte }, { "quand", t - minutes * 60000 } };
                Func<string, int, bool, string, Dictionary<string, object>> joueur = (pseudo, endroits, appli, par) =>
                    new Dictionary<string, object> { { "pseudo", pseudo }, { "bedrock", pseudo.StartsWith(".") }, { "endroits", endroits }, { "appli", appli }, { "par", par }, { "quand", t - 3600000 } };
                if (distant == null) distant = new Dictionary<string, object>();
                distant["acces"] = new Dictionary<string, object>
                {
                    { "actif", true },
                    { "demandes", new object[] { demande("Kevin_92", "nouveau", 1), demande("Tom", "endroit", 4) } },
                    { "joueurs", new object[] { joueur(".lucas889", 0, false, "déjà venu"), joueur("Kenzo92", 2, true, "appli"), joueur("Tom", 1, false, "déjà venu"), joueur("Lucas_mc", 2, false, "Kenzo92") } },
                    { "refuses", new object[] { new Dictionary<string, object> { { "pseudo", "xX_Raider_Xx" }, { "par", "Kenzo92" }, { "quand", t - 86400000 } } } },
                };
            }
            consolesInstallees = true;
            consoleCompte = "Survie Lagon";
            joueurs.Add("Kenzo92");
            joueurs.Add(".lucas889");
            adresseEtat = "ok";
            debutEnLigne = Epoque() - (72 * 60 + 14) * 1000L;
            Journal("[Appli] Adresse prête, tes potes peuvent se connecter.");
            Journal("> say salut tout le monde");
            ChangerEtat(Etat.EnLigne, "Adresse prête, tes potes peuvent se connecter.");
        }

        void TicNuage()
        {
            if (apercu || !Connexion.Prete) return;
            var t = DateTime.Now;
            if (enSommeil)
            {
                SuivreCanal(t);
                if (t >= prochaineMaj) VerifierMaj();
                return;
            }
            CederAuJeu(t);
            if (migration && t >= prochaineMigration) MigrerConnexion();
            if (AutresARelire(t)) SonderAutres();
            if (t >= prochainSignalAcces || MesServeurs.Liste.Count != serveursSignales) SignalerConnexion();
            SuivreCanal(t);
            SuivreRelier(t);
            if (moi.Phrase != null && !PhraseRemplacee && !CompteEnCours && (t >= prochainCompte || SignatureCodes() != codesCompte)) SynchroCompte();
            if (moi.AQuitter.Count > 0 && t >= prochainQuitter && !entreeEnCours && Compte.Base != null) QuitterComptes();
            if (actuel == null)
            {
                if ((!string.IsNullOrEmpty(Groupes.CleAppli) || Versions.Suivies || Chemins.Groupe != null) && etat == Etat.Arrete && t >= prochaineMaj) VerifierMaj();
                return;
            }
            if (t >= prochainesInfos && jeton == null) { var i = RafraichirInfos(); }
            if (jeton != null) { if (t >= prochainSignal) Signal(); }
            else if (t >= prochainSondage) Sonder();
            // Pas pendant une synchro : dossier et plugins sont en train de changer.
            if (!EstPalworld && !pluginsEnCours && !majPluginsEnCours && etat != Etat.Synchro && distant != null
                && (t >= prochainsPlugins || (Mode() != "autre" && Json.Nombre(distant, "generation") != pluginsGeneration)))
                VerifierPlugins();

            if (EstPalworld && serveur != null && apiPalworld != null && !palworldEnCours && t >= prochainPalworld) SurveillerPalworld();
            SurveillerVide(t);
            SuivrePreGeneration(t);
            if (etat == Etat.EnLigne && jeton != null && !passage && t >= prochaineSynchro) SynchroPeriodique();
            if (envoiRate && etat == Etat.Arrete && jeton != null && t >= prochainEssaiEnvoi) ReessayerEnvoi();
            if (etat == Etat.Arrete && jeton == null && !relais && !prechargeEnCours && t >= prochaineMaj) VerifierMaj();
            if (t >= prochainStockage && StockageVisible && CompteCloudflare.Relie) SurveillerStockage();
            if (etat == Etat.Arrete && jeton == null && (t >= prochaineMajCloud || cloudExpire && CompteCloudflare.Relie) && Connexion.Installation != null && EstAdmin) MettreCloudAJour();
            if (autoEnAttente && etat == Etat.Arrete && jeton == null && !majEnCours)
            {
                autoEnAttente = false;
                if (options.Auto) Demarrer();
                else if (options.MajPlugins) MajPluginsSeule();
                else SynchroSeule();
            }
            if (passage && !transfert && !passageExpire && Epoque() - passageDepuis > MinutesPourReprendre * 60000L)
            {
                passageExpire = true;
                Journal("[Appli] Personne n'a pris la main.");
                Poster(new Dictionary<string, object> { { "type", "passageExpire" } });
                AttirerAttention("Personne n'a pris la main. Le serveur reste chez toi.");
            }
            RecevoirDAvance(t);
            AllegerEnAttente(t);
            if (t >= prochaineLiberation) LibererInutile(t);
            if (t >= prochainCacheJava)
            {
                prochainCacheJava = t.AddMinutes(1);
                CacheJavaEnAttente();
            }
            if (relais && t >= prochainBattement) Battement();
            if (relais && !prechargeEnCours && (t - relaisDepuis).TotalMinutes > 10)
            {
                alerte = "Le passage de main n'a pas abouti. L'autre PC n'a pas fini d'envoyer le monde.";
                Renoncer();   // sinon la place nous resterait réservée alors qu'on ne démarre plus
            }
        }

        void NuageOk()
        {
            if (erreurNuage == null && cloudPerdu == null) return;
            if (cloudPerdu != null) siteDansSecondes = 3;
            erreurNuage = cloudPerdu = null;
            codeRefuse = false;
            Journal("[Appli] Connexion au cloud rétablie.");
            EnvoyerEtat();
        }

        void NuageKo(Exception ex)
        {
            var supprime = ex as ServeurSupprimeException;
            if (supprime != null && actuel != null && ServeurSupprime(actuel, supprime.Nom)) return;
            if (ex is AccesRefuseException)
            {
                if (!codeRefuse) Journal("[Appli] L'invitation de ce serveur ne marche plus : l'admin l'a peut-être changée.");
                codeRefuse = true;
                ReprendreLien();
            }
            else if (erreurNuage == null) Journal("[Appli] Le cloud ne répond pas : " + ex.Message);
            var perte = ex as CloudPerduException;
            if (perte != null) { cloudPerdu = perte.Quoi; codeRefuse = false; }
            else if (ex is AccesRefuseException) cloudPerdu = null;
            erreurNuage = ex.Message;
            EnvoyerEtat();
        }

        async void Sonder()
        {
            if (sondageEnCours) return;
            sondageEnCours = true;
            prochainSondage = DateTime.Now.AddSeconds(relais ? 3 : 10);
            var s = actuel;
            try
            {
                string cloud = Connexion.Url;
                var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                if (cloud != Connexion.Url) return;
                RetenirEtat(s.Id, r.Donnees);
                if (s != actuel) return;
                NuageOk();
                if (jeton == null) MajDistant(r.Donnees);
                if (premierSondage)
                {
                    premierSondage = false;
                    var h = Hebergeur();
                    Journal(h == null ? "[Appli] Personne n'héberge " + s.Nom + " en ce moment."
                        : "[Appli] " + s.Nom + " est hébergé par " + Json.Texte(h, "pseudo") + ".");
                    bool actionDemandee = options.Auto || options.SynchroSeule || options.MajPlugins;
                    if (!autoLance && actionDemandee && !Options.ActionPermise(options.Serveur, s.Id, options.MajPlugins))
                    {
                        string option = options.Auto ? "--auto" : options.MajPlugins ? "--maj-plugins" : "--synchro-seule";
                        bool inconnu = options.Serveur != null && MesServeurs.Trouver(options.Serveur) == null;
                        Journal("[Appli] " + option + " ne vise que le serveur donné par --serveur=<id>"
                            + (options.Serveur == null ? "" : " (« " + options.Serveur + " » n'est pas "
                                + (inconnu ? "connu de ce PC)" : "celui affiché)"))
                            + " : rien n'est fait sur " + s.Nom + ".");
                        if (options.FermerApres && inconnu && options.CodeLien == null
                            && etat == Etat.Arrete && jeton == null)
                        {
                            fermetureForcee = true;
                            Close();
                        }
                    }
                    else if (!autoLance)
                    {
                        autoEnAttente = actionDemandee;
                        autoLance = true;
                    }
                }
            }
            catch (Exception ex) { if (s == actuel) NuageKo(ex); }
            finally { sondageEnCours = false; }
        }

        string palsLus;
        async void ChargerPalsJoueurs()
        {
            var s = actuel;
            long generation = Json.Nombre(distant, "generation");
            if (s == null || !s.Palworld || generation <= 0) return;
            string cle = s.Id + "/" + generation;
            if (palsLus == cle) return;
            palsLus = cle;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/public/joueurs?id=" + Uri.EscapeDataString(s.Id), null, null, null, 60000, s.Code));
                var pals = new Dictionary<string, object>();
                foreach (var j in Json.Dicos(r.Donnees, "joueurs"))
                {
                    string nom = Json.Texte(j, "nom");
                    var meilleurs = Json.Dicos(j, "meilleurs");
                    string espece = meilleurs.Count > 0 ? Json.Texte(meilleurs[0], "espece") : null;
                    if (!string.IsNullOrEmpty(nom) && espece != null && Regex.IsMatch(espece, "^[A-Za-z][A-Za-z0-9_]{0,60}$"))
                        pals[nom.ToLowerInvariant()] = espece;
                }
                if (s == actuel) Poster(new Dictionary<string, object> { { "type", "palsJoueurs" }, { "serveur", s.Id }, { "pals", pals } });
            }
            catch (Exception) { if (palsLus == cle) palsLus = null; }
        }

        void MajDistant(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("generation")) return;
            if (EstPalworld && distant != null && Json.Nombre(Json.Dico(d, "hebergeur"), "depuis") != Json.Nombre(Json.Dico(distant, "hebergeur"), "depuis")) prochainesInfos = DateTime.MinValue;
            ExpulserRefuses(Refuses(distant), Refuses(d));
            distant = d;
            if (actuel != null) RetenirDroits(actuel.Id, d);
            if (actuel != null && !actuel.Palworld) SignalerDemandes(actuel.Id, d);
            if (actuel != null && actuel.Palworld) ChargerPalsJoueurs();
            SuivrePack();
            var h = Hebergeur();
            if (relais)
            {
                string avancee = Json.Texte(h, "etat") + "/" + Json.Nombre(d, "generation");
                if (avancee != relaisAvancee) { relaisAvancee = avancee; relaisDepuis = DateTime.Now; }
                var r = Json.Dico(d, "reserve");
                var p = Json.Dico(h, "passage");
                if (h == null && EstMoi(r))
                {
                    if (etat == Etat.Arrete && jeton == null && !majEnCours)
                    {
                        relais = false;
                        Journal("[Appli] Le monde est envoyé : démarrage du serveur sur ce PC.");
                        DemarrerApresPassage();
                    }
                }
                else if (h == null || p == null || !EstMoi(Json.Dico(p, "candidat")))
                {
                    relais = false;
                    alerte = "Le passage de main a été annulé.";
                    OublierBox();
                }
                else Precharger();
            }
            if (!rattrapageFait && jeton == null && etat == Etat.Arrete && !majEnCours && !reparationEnCours && synchro.EnvoiEnAttente && DateTime.Now >= prochainRattrapage) Rattraper();
            EnvoyerEtat();
        }

        static List<string> Refuses(Dictionary<string, object> d)
        {
            var acces = Json.Dico(d, "acces");
            return acces == null ? null : Json.Dicos(acces, "refuses").Select(j => Json.Texte(j, "pseudo")).ToList();
        }

        void ExpulserRefuses(List<string> avant, List<string> maintenant)
        {
            if (avant == null || maintenant == null || EstPalworld || jeton == null || serveur == null || serveur.HasExited || entreeServeur == null) return;
            foreach (var nom in joueurs.Where(j => maintenant.Contains(j, StringComparer.OrdinalIgnoreCase) && !avant.Contains(j, StringComparer.OrdinalIgnoreCase)
                && !string.Equals(j, moi.Pseudo, StringComparison.OrdinalIgnoreCase)))
            {
                try { entreeServeur.WriteLine("kick " + nom + " Tu n'es plus sur la liste de ce serveur."); } catch { }
                Journal("[Appli] " + nom + " est refusé sur " + actuel.Nom + " : expulsé.");
            }
        }

        async void Signal()
        {
            if (signalEnCours || jeton == null) return;
            signalEnCours = true;
            prochainSignal = DateTime.Now.AddSeconds(passage || transfert || progTexte != null ? 3 : 20);
            string j = jeton;
            var faits = reglagesFaits;
            // « plugins », « reglages », « retour » : les autres PC ne doivent pas croire que le serveur démarre.
            var corps = new Dictionary<string, object>
            {
                { "jeton", j }, { "etat", majPluginsEnCours ? "plugins" : reglagesEnCours ? "reglages" : retourEnCours ? "retour" : NomsEtats[(int)etat] },
                { "joueurs", joueurs.ToArray() }
            };
            if (raisonArret != null) corps["raison"] = raisonArret;
            if (progTexte != null)
                corps["avancement"] = new Dictionary<string, object> {
                    { "texte", progTexte.TrimEnd('…', '.', ' ') },
                    { "part", progTotal > 0 ? Math.Round(Math.Min(100.0, progFait * 100.0 / progTotal)) : 0.0 } };
            if (souciAdresse != null)
                corps["souci"] = new Dictionary<string, object> { { "code", souciAdresse.Code }, { "texte", DiagnosticAdresse.PourLesAutres[souciAdresse.Code] } };
            corps["reglages"] = ReglagesVifs();
            if (faits != null) corps["reglagesFaits"] = faits;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/signal", corps, null, null, 15000));
                NuageOk();
                if (jeton != j) return;
                if (reglagesFaits == faits) reglagesFaits = null;
                var bientot = DateTime.Now.AddSeconds(2);
                if (Json.Vrai(r.Donnees, "reglagesOuverts") && prochainSignal > bientot) prochainSignal = bientot;
                RecevoirReglages(r.Donnees);
                MajDistant(r.Donnees);
                if (Json.Vrai(r.Donnees, "perdu")) VerrouPerdu();
                else VerifierPassage();
            }
            catch (Exception ex) { NuageKo(ex); }
            finally { signalEnCours = false; }
        }

        // Le Worker refuse un serveur Fabric ou NeoForge à l'appli qui ne le dit pas : elle ouvrirait son monde avec Paper.
        static readonly string[] SaitLancer = { "logiciel", "modpack" };

        // Génération du monde dans le cloud, ou -1. « pour » : POUR dans cloudex-serveurs.js (permission).
        async Task<long> Prendre(string texte, string pour, bool malgre = false)
        {
            ChangerEtat(Etat.Synchro, texte);
            ReponseNuage r;
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", PseudoIci }, { "ancien", synchro.DernierJeton },
                { "coupureConnue", true }, { "malgreCoupure", malgre }, { "sait", SaitLancer }, { "pour", pour } };
            try { r = await Task.Run(() => Nuage.Appeler("POST", "/prendre", corps)); }
            catch (Exception ex)
            {
                NuageKo(ex);
                ChangerEtat(Etat.Arrete, "Impossible de joindre le cloud : " + ex.Message);
                return -1;
            }
            NuageOk();
            MajDistant(r.Donnees);
            if (!r.Ok)
            {
                string refus = Json.Texte(r.Donnees, "refusDroit");
                if (refus != null) { ChangerEtat(Etat.Arrete, Interdit(refus)); return -1; }
                var h = Hebergeur();
                var reserve = Json.Dico(distant, "reserve");
                var coupure = Json.Dico(distant, "coupure");
                if (Json.Vrai(r.Donnees, "refusCoupure") && coupure != null)
                {
                    // L'hébergeur d'avant a été coupé sans envoyer son monde : pour héberger, la page fait
                    // confirmer ; le reste (plugins, réglages, rattrapage de ce PC) attend son retour.
                    ChangerEtat(Etat.Arrete, Json.Texte(coupure, "pseudo") + " a été coupé sans envoyer son monde. Attends qu'il rouvre Cloudex.");
                    if (pour == "heberger") Poster(new Dictionary<string, object> { { "type", "confirmerCoupure" } });
                    return -1;
                }
                ChangerEtat(Etat.Arrete, h != null ? Json.Texte(h, "pseudo") + " héberge déjà le serveur."
                    : "La place est réservée à " + Json.Texte(reserve, "pseudo") + " (passage de main en cours).");
                return -1;
            }
            jeton = Json.Texte(r.Donnees, "jeton");
            raisonArret = null;
            synchro.DernierJeton = jeton;
            synchro.SauverEtat();
            perdu = false;
            prochainSignal = DateTime.Now.AddSeconds(20);
            return Json.Nombre(r.Donnees, "generation");
        }

        async Task Liberer(bool passer, bool ajour = false)
        {
            // Place rendue avant la fin du premier envoi : le serveur n'existerait que sur ce PC.
            if (premierEnvoi != null) await premierEnvoi;
            string j = jeton;
            jeton = null;
            passage = false;
            if (j == null) return;
            var corps = new Dictionary<string, object> { { "jeton", j }, { "passer", passer }, { "ajour", ajour } };
            if (raisonArret != null) corps["raison"] = raisonArret;
            // Sans cet appel, le cloud ne libère qu'au bout de 3 min, sans rien réserver au repreneur.
            for (int essai = 1; ; essai++)
            {
                string erreur;
                try
                {
                    var r = await Task.Run(() => Nuage.Appeler("POST", "/liberer", corps));
                    MajDistant(r.Donnees);
                    return;
                }
                catch (Exception ex) { erreur = ex.Message; }
                if (essai >= 3)
                {
                    Journal("[Appli] Le cloud n'a pas pu être prévenu (il libérera le serveur tout seul dans 3 min) : " + erreur);
                    return;
                }
                await Task.Delay(3000 * essai);
            }
        }

        void VerrouPerdu()
        {
            if (perdu) return;
            perdu = true;
            jeton = null;
            passage = false;
            var h = Hebergeur();
            string qui = h != null ? Json.Texte(h, "pseudo") : "Quelqu'un d'autre";
            alerte = qui + " a repris le serveur pendant que ce PC n'arrivait plus à joindre le cloud. " + (majPluginsEnCours
                ? "La mise à jour des plugins n'a pas été envoyée. Elle se fera à son démarrage."
                : reglagesEnCours ? "Les réglages n'ont pas été changés. Refais-le quand le serveur sera libre."
                : reparationEnCours ? "Le monde n'est pas encore réparé. Refais-le quand le serveur sera libre."
                : retourEnCours ? "Le monde n'est pas revenu à la sauvegarde. Refais-le quand le serveur sera libre."
                : "Ce PC arrête d'héberger ; ta partie depuis le dernier envoi est gardée dans le dossier « sauvegardes ».");
            Journal("[Appli] " + alerte);
            if (serveur != null && !serveur.HasExited && etat != Etat.Arret)
            {
                var t = Arreter(qui + " a repris le serveur. Reconnecte-toi, même adresse.");
            }
            // Plus de jeton, donc plus de nouvel essai d'envoi : le monde de ce PC est mis de côté tout de suite.
            else if (envoiRate && etat == Etat.Arrete) MettreDeCoteApresPerte(alerte);
            EnvoyerEtat();
        }

        async void MettreDeCoteApresPerte(string fin)
        {
            ChangerEtat(Etat.Envoi, "Le monde de ce PC est gardé dans « sauvegardes »…");
            try { await MettreDeCote(true); }
            catch (Exception ex) { Journal("[Appli] Le monde de ce PC n'a pas pu être mis de côté : " + ex.Message); }
            ChangerEtat(Etat.Arrete, fin);
            if (fermetureDemandee) Close();
        }

        async void Demarrer()
        {
            bool malgre = malgreCoupure;
            malgreCoupure = false;
            if (etat != Etat.Arrete || jeton != null || majEnCours || creationEnCours || reparationEnCours || apercu) return;
            if (!Connexion.Prete || actuel == null) return;
            if (liberationEnCours) { ChangerEtat(Etat.Arrete, "Cloudex libère de la place sur ce PC. Réessaie dans un instant."); return; }
            if (hebergerAvant != DateTime.MinValue) OublierInvitation();
            if ((DateTime.Now - finAnnulation).TotalSeconds < SecondesAvantAnnuler) return;
            if (!AvoirPseudo()) return;
            if (!MajAppli.Installee())
            {
                ChangerEtat(Etat.Arrete, "L'appli n'a pas fini de s'installer (Java). Attends la fin de la mise à jour.");
                prochaineMaj = DateTime.Now;
                return;
            }
            if (!Peut("heberger")) { ChangerEtat(Etat.Arrete, Interdit("heberger")); return; }
            ArreterCacheJava();
            if (ConfianceAFaire()) { AvecConfiance(() => { malgreCoupure = malgre; Demarrer(); }); return; }
            // La box d'abord, avant de réserver le serveur et de récupérer le monde.
            if (BoxAVerifier()) { VerifierBox(() => { malgreCoupure = malgre; Demarrer(); }); return; }
            relais = false;
            passage = transfert = passageExpire = false;
            demarrageEnCours = true;
            demarrageAnnule = false;
            debutDemarrage = DateTime.Now;
            var annulation = new CancellationTokenSource();
            annulDemarrage = annulation;
            PlusTard(SecondesAvantAnnuler, () => { if (demarrageEnCours) EnvoyerEtat(); });
            dureesLancement.Clear();
            chronoLancement.Restart();
            try
            {
                long generation = await Reserver("heberger", malgre);
                if (generation < 0) return;
                NoterDuree("réservation");
                while (prechargeEnCours) await Task.Delay(500);
                if (await DemarrageAbandonne()) return;
                bool neuf = generation == 0 && !EstPalworld && synchro.Local == null;
                if (!(neuf && await CommencerPremierEnvoi()) && !await SynchroniserAvant(generation, annulation.Token)) return;
                if (VerrouLache() || await DemarrageAbandonne()) return;
                NoterDuree("monde");
                if (EstPalworld)
                {
                    if (!await InstallerPalworld() || VerrouLache() || await DemarrageAbandonne()) return;
                    directEtat = "";
                    directRaison = null;
                    directPrevu = AvecAdresse && await Task.Run(() => ConnexionDirecte.ParefeuOuvert(Palworld.Exe, 17));
                    if (VerrouLache() || await DemarrageAbandonne()) return;
                    // Le mot de passe est la seule porte : relu place prise, il a pu changer.
                    infosLues = await RafraichirInfos() || infosLues;
                    if (VerrouLache() || await DemarrageAbandonne()) return;
                    if (codeRefuse || !infosLues)
                    {
                        Journal("[Appli] Mot de passe du serveur pas relu : il n'est pas lancé.");
                        await Liberer(false);
                        ChangerEtat(Etat.Arrete, codeRefuse ? "Le code d'accès de ce serveur est refusé. Demande le nouveau code à l'admin."
                            : "Le cloud n'a pas donné le mot de passe du serveur. Réessaie dans un moment.");
                        return;
                    }
                    NoterDuree("mise à jour");
                    demarrageEnCours = false;
                    LancerPalworld();
                    return;
                }
                if (!await PoserVersionPubliee(annulation.Token) || VerrouLache()) return;
                if (!await PreparerMods(annulation.Token) || VerrouLache() || await DemarrageAbandonne()) return;
                if (modsLances == null || !modsLances.Modde) await MettreAJourPlugins();
                if (VerrouLache() || await DemarrageAbandonne()) return;
                NoterDuree("plugins");
                demarrageEnCours = false;
                LancerServeur();
            }
            finally
            {
                demarrageEnCours = demarrageAnnule = false;
                if (annulDemarrage == annulation) annulDemarrage = null;
                annulation.Dispose();
                if (serveur == null) { FermerDirect(); garderAllume = false; }
            }
        }

        void NoterDuree(string etape)
        {
            dureesLancement.Add(etape + " " + (chronoLancement.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
            chronoLancement.Restart();
        }

        void DireDurees(string derniere)
        {
            NoterDuree(derniere);
            Journal("[Appli] Durées du lancement : " + string.Join(", ", dureesLancement) + ".");
            dureesLancement.Clear();
        }

        void RecevoirDAvance(DateTime t)
        {
            if (etat != Etat.Arrete || jeton != null || relais || majEnCours || creationEnCours || envoiRate
                || prechargeEnCours || synchroEnCours || liberationEnCours || fermetureDemandee || distant == null || Hebergeur() != null) return;
            if (t < prochaineAvance || (avance != null && !avance.IsCompleted)) return;
            var sync = synchro;
            long generation = Json.Nombre(distant, "generation");
            if (sync == null || sync.Local == null || sync.EnvoiEnAttente || generation <= sync.Local.Generation || generation == avanceGeneration || Place.Delaisse(sync.Ici)) return;
            avanceGeneration = generation;
            if (ConfianceAFaire()) return;
            var annulation = annulAvance = new CancellationTokenSource();
            avance = Task.Run(() =>
            {
                try
                {
                    Manifeste m;
                    long recus = sync.RecevoirDAvance(generation, annulation.Token, out m);
                    if (verrouEnvoi.Wait(0))
                        try { sync.MettreEnPlaceDAvance(m, annulation.Token); }
                        finally { verrouEnvoi.Release(); }
                    if (recus > 0) JournalUi("[Appli] Monde reçu d'avance (génération " + generation + ", " + (recus >> 20) + " Mo) : prêt pour le prochain hébergement.");
                }
                catch (Exception ex)
                {
                    if (annulation.IsCancellationRequested) return;
                    Program.JournalFichier("[Appli] Monde pas reçu d'avance (nouvel essai plus tard) : " + ex.Message);
                    Ui(() => { if (annulAvance == annulation) { avanceGeneration = -1; prochaineAvance = DateTime.Now.AddMinutes(10); } });
                }
            });
        }

        // Avant toute récupération du monde : deux à la fois écriraient dans le même dossier de réception.
        async Task ArreterAvance()
        {
            await ArreterAllegement();
            if (annulAvance != null) annulAvance.Cancel();
            avanceGeneration = -1;
            if (avance != null) await avance;
        }

        // L'étape en cours finit (coupée, elle laisserait un monde à moitié à jour).
        void AnnulerDemarrage()
        {
            if (!Annulable()) return;
            demarrageAnnule = true;
            if (annulDemarrage != null) annulDemarrage.Cancel();
            Journal("[Appli] Démarrage annulé.");
            ChangerEtat(Etat.Synchro, "Annulation du démarrage…");
        }

        bool Annulable()
        {
            return demarrageEnCours && !demarrageAnnule && etat == Etat.Synchro
                && (DateTime.Now - debutDemarrage).TotalSeconds >= SecondesAvantAnnuler - 0.1;
        }

        async Task<bool> DemarrageAbandonne()
        {
            if (!demarrageAnnule) return false;
            await Liberer(false);
            finAnnulation = DateTime.Now;
            Journal("[Appli] Démarrage annulé, place rendue : rien n'a été envoyé au cloud.");
            ChangerEtat(Etat.Arrete, "Démarrage annulé. Rien n'a changé.");
            return true;
        }

        bool infosLues;
        async Task<long> Reserver(string pour, bool malgre = false)
        {
            alerte = null;
            ChangerEtat(Etat.Synchro, "Réservation du serveur…");
            infosLues = await RafraichirInfos();
            if (codeRefuse)
            {
                ChangerEtat(Etat.Arrete, "Ton invitation pour ce serveur ne marche plus. Demande un nouveau lien à l'admin.");
                return -1;
            }
            return await Prendre("Réservation du serveur…", pour, malgre);
        }

        bool VerrouLache()
        {
            if (!perdu && jeton != null) return false;
            ChangerEtat(Etat.Arrete, alerte ?? "Le serveur a été repris par quelqu'un d'autre.");
            return true;
        }

        // Avant les plugins : la version publiée peut contenir la marque Plugins.Garder.
        async Task<bool> PoserVersionPubliee(CancellationToken annulation)
        {
            var sync = synchro;
            try
            {
                var faits = await Task.Run(() => VersionPubliee.Poser(sync, annulation));
                if (faits.Count > 0) Journal("[Appli] Version publiée du serveur mise en place : " + string.Join(", ", faits.Take(8))
                    + (faits.Count > 8 ? " et " + (faits.Count - 8) + " autres" : "") + ".");
            }
            catch (Exception ex)
            {
                if (!annulation.IsCancellationRequested) Journal("[Appli] Version publiée du serveur pas mise en place en entier (nouvel essai au prochain lancement) : " + ex.Message);
            }
            return !await DemarrageAbandonne();
        }

        async Task MettreAJourPlugins()
        {
            string dossier = Ici.Dossier;
            ChangerEtat(Etat.Synchro, "Mise à jour de Paper et des plugins…");
            await MettreAJourPvp(dossier);
            var plusTard = new List<Plugins.AFaire>();
            bool? bedrock = actuel == null ? null : actuel.Bedrock;
            string aot = DossierAot, jvm = ReglagesJvm();
            try { foreach (string fait in await Task.Run(() => Plugins.ReglerBedrock(dossier, bedrock, plusTard))) Journal("[Appli] Joueurs Bedrock : " + fait + "."); }
            catch (Exception ex) { Journal("[Appli] Joueurs Bedrock : choix pas appliqué cette fois : " + ex.Message); }
            try
            {
                var muets = new List<string>();
                var faits = await Task.Run(() =>
                {
                    var f = Plugins.MettreAJour(dossier, plusTard, aot, jvm);
                    if (Plugins.AMettreAJour(dossier)) muets = Plugins.DerniersEnCache(true).Muets.Where(m => File.Exists(Path.Combine(dossier, m))).Select(Path.GetFileNameWithoutExtension).ToList();
                    return f;
                });
                if (faits.Count > 0) Journal("[Appli] Plugins mis à jour : " + string.Join(", ", faits) + ".");
                if (muets.Count > 0) Journal("[Appli] Panne temporaire : la dernière version de " + string.Join(", ", muets) + " n'a pas pu être vérifiée. Le serveur part avec celle qu'il a.");
                else if (plusTard.Count == 0) PluginsAJour();
            }
            catch (Exception ex) { Journal("[Appli] Plugins pas mis à jour pour l'instant (lancement avec ceux du monde) : " + ex.Message); }
            if (plusTard.Count > 0) PrechargerPlugins(plusTard);
        }

        async Task MettreAJourPvp(string dossier)
        {
            PaquetPvp plusTard = null;
            try
            {
                var faits = await Task.Run(() => ServeurPvp.MettreAJour(dossier, out plusTard));
                if (faits.Count > 0) Journal("[Appli] Serveur PvP mis à jour : " + string.Join(", ", faits) + ".");
            }
            catch (Exception ex) { Journal("[Appli] Serveur PvP pas mis à jour cette fois : " + ex.Message); }
            if (plusTard == null) return;
            Journal("[Appli] Nouveau PandaSpigot téléchargé pendant la partie, mis au prochain démarrage.");
            var rien = Task.Run(() =>
            {
                try { ServeurPvp.Telecharger(plusTard, (fait, total) => { }, CancellationToken.None); }
                catch (Exception ex) { Program.JournalFichier("[Appli] PandaSpigot pas téléchargé d'avance (nouvel essai au prochain lancement) : " + ex.Message); }
            });
        }

        void PrechargerPlugins(List<Plugins.AFaire> aPrendre)
        {
            Journal("[Appli] Nouvelles versions téléchargées pendant la partie, mises au prochain démarrage : "
                + string.Join(", ", aPrendre.Select(p => p.Nom)) + ".");
            Task.Run(() =>
            {
                try { Plugins.Precharger(aPrendre, Plugins.DerniersEnCache()); }
                catch (Exception ex) { Program.JournalFichier("[Appli] Plugins pas téléchargés d'avance (nouvel essai plus tard) : " + ex.Message); }
            });
        }

        void PluginsAJour()
        {
            pluginsEnRetard = null;
            pluginsVerification++;
        }

        // Tout change dans le monde du cloud : ce PC peut avoir des générations de retard.
        async void MajPluginsSeule()
        {
            bool consoles = ouvrirConsoles;
            ouvrirConsoles = false;
            if (etat != Etat.Arrete || jeton != null || majEnCours || majPluginsEnCours || retourEnCours || reparationEnCours || creationEnCours || relais || envoiRate || apercu) return;
            if (!Connexion.Prete || actuel == null) return;
            if (!AvoirPseudo()) return;
            if (synchro.EnvoiEnAttente)
            {
                // Une génération publiée maintenant passerait devant la partie que ce PC n'a pas encore envoyée.
                Journal(consoles ? "[Appli] Consoles pas ouvertes : ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord."
                    : "[Appli] Plugins pas mis à jour : ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord.");
                FinMajPlugins();
                return;
            }
            if (Mode() != "libre")
            {
                Journal(consoles ? "[Appli] Consoles pas ouvertes : le serveur est occupé. Réessaie quand personne ne l'héberge."
                    : "[Appli] Plugins pas mis à jour : le serveur est occupé (ils le seront au démarrage de celui qui héberge).");
                FinMajPlugins();
                return;
            }
            ouvrirConsoles = consoles;
            majPluginsEnCours = true;
            arretConsoles = consoles ? new CancellationTokenSource() : null;
            try { await MajPluginsEtapes(consoles, consoles ? arretConsoles.Token : CancellationToken.None); }
            finally { majPluginsEnCours = false; ouvrirConsoles = false; arretConsoles = null; }
            EnvoyerEtat();
            FinMajPlugins();
        }

        async Task MajPluginsEtapes(bool consoles, CancellationToken arret)
        {
            long generation = await Reserver("plugins");
            if (generation < 0) return;
            prochainSignal = DateTime.Now;
            var sync = synchro;
            string j = jeton, pseudo = PseudoIci;
            string dossier = Ici.Envoi + "-plugins";
            Manifeste base_ = null, publie = null;
            var nouveaux = new Dictionary<string, string>();
            List<string> faits = null, muets = null;
            string erreur = null;
            ChangerEtat(Etat.Synchro, consoles ? "Ajout de MCXboxBroadcast au serveur…" : "Recherche de mises à jour des plugins (Geyser, ViaVersion)…");
            try
            {
                faits = await Task.Run(() =>
                {
                    var noms = new List<string>();
                    if (generation <= 0)
                    {
                        if (consoles) throw new Exception("le serveur n'a pas encore de monde dans le cloud. Héberge-le une fois d'abord");
                        return noms;
                    }
                    base_ = sync.Telecharger(generation);
                    if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
                    var derniers = Plugins.Derniers();
                    muets = derniers.Muets.Where(f => base_.Empreinte(f) != null).Select(Path.GetFileNameWithoutExtension).ToList();
                    var retard = Plugins.EnRetard(base_.Empreinte, derniers.Frais);
                    // L'extension des consoles n'est pas encore dans le monde : EnRetard l'ignore.
                    if (consoles && !base_.Fichiers.ContainsKey(Consoles.Fichier.Replace('\\', '/')))
                    {
                        var ext = derniers.Frais.FirstOrDefault(p => p.Fichier == Consoles.Fichier);
                        if (ext == null) throw new Exception("panne temporaire chez GitHub");
                        retard.Add(ext);
                    }
                    if (consoles && base_.Empreinte(Consoles.Annule) != null)
                    {
                        nouveaux[Consoles.Annule.Replace('\\', '/')] = null;
                        noms.Add("MCXboxBroadcast");
                    }
                    foreach (var p in retard)
                    {
                        string texte = "Téléchargement de " + p.Nom + "…";
                        string chemin = Path.Combine(dossier, Path.GetFileName(p.Fichier));
                        Web.Fichier(p.Url, chemin, p.Sha256, (fait, total) => Ui(() => Progression(texte, fait, total)), arret);
                        nouveaux[p.Fichier.Replace('\\', '/')] = chemin;
                        noms.Add(p.Nom);
                    }
                    return noms;
                });
                arret.ThrowIfCancellationRequested();
                if (faits.Count > 0 && !perdu && jeton != null)
                {
                    ChangerEtat(Etat.Envoi, "Envoi des plugins vers le cloud…");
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
            if (VerrouLache()) return;
            await Liberer(false);
            if (arret.IsCancellationRequested && publie == null)
            {
                Journal("[Appli] Ouverture aux consoles annulée avant l'ajout.");
                ChangerEtat(Etat.Arrete, DetailRepos);
                return;
            }
            if (erreur != null)
            {
                Journal((consoles ? "[Appli] Consoles pas ouvertes : " : "[Appli] Plugins pas mis à jour : ") + erreur);
                ChangerEtat(Etat.Arrete, (consoles ? "MCXboxBroadcast n'a pas pu être ajouté (" : "Les plugins n'ont pas pu être mis à jour (")
                    + erreur + "). Réessaie dans un moment.");
                return;
            }
            if (muets == null || muets.Count == 0) PluginsAJour();
            if (consoles && publie != null)
            {
                consolesInstallees = true;
                pluginsManifeste = publie;
                Journal("[Appli] MCXboxBroadcast ajouté au serveur (génération " + publie.Generation + "). Héberge-le pour connecter son compte console.");
                ChangerEtat(Etat.Arrete, "Serveur ouvert aux consoles. Héberge-le maintenant pour connecter son compte Microsoft.");
                return;
            }
            if (faits.Count == 0 && muets != null && muets.Count > 0)
            {
                string panne = "Panne temporaire : la dernière version de " + string.Join(", ", muets) + " n'a pas pu être vérifiée. Les plugins restent comme ils sont.";
                Journal("[Appli] " + panne);
                ChangerEtat(Etat.Arrete, panne);
                return;
            }
            if (faits.Count == 0)
            {
                Journal("[Appli] Plugins déjà à leur dernière version.");
                ChangerEtat(Etat.Arrete, "Les plugins sont déjà à leur dernière version.");
                return;
            }
            pluginsManifeste = publie;
            Journal("[Appli] Plugins mis à jour pour tout le monde (génération " + publie.Generation + ") : " + string.Join(", ", faits) + ".");
            ChangerEtat(Etat.Arrete, "Plugins mis à jour pour tout le monde : " + string.Join(", ", faits) + ".");
        }

        void FinMajPlugins()
        {
            if (etat != Etat.Arrete || jeton != null || envoiRate) return;
            if (fermetureDemandee || (options.MajPlugins && options.FermerApres)) { fermetureForcee = true; Close(); }
        }

        void ConvertirAnciennesSauvegardes()
        {
            Task.Run(() =>
            {
                try
                {
                    if (!Directory.Exists(Chemins.Sauvegardes)) return;
                    foreach (var d in Directory.GetDirectories(Chemins.Sauvegardes))
                        SauvegardesLocales.ConvertirZips(d, JournalUi);
                }
                catch (Exception ex) { JournalUi("[Appli] Anciennes sauvegardes pas converties pour l'instant : " + ex.Message); }
                Ui(() => { MajDerniereSauvegarde(); EnvoyerEtat(); });
            });
        }

        // Palworld : sans les réglages du monde (PalWorldSettings.ini) ni ses bannis.
        static bool DuMondePalworld(string relatif)
        {
            return !relatif.Equals("PalWorldSettings.ini", StringComparison.OrdinalIgnoreCase) && relatif != BannisPalworld.Fichier;
        }

        static string Quand(long ms)
        {
            var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime();
            return "du " + t.ToString("dd/MM/yyyy à HH:mm");
        }

        // Le Worker ne montre qu'une partie des générations du cloud (generationsAGarder).
        async void ListerSauvegardes()
        {
            if (actuel == null) return;
            string id = actuel.Id, dossier = Ici.Sauvegardes;
            if (apercu) { PosterSauvegardesApercu(id); return; }
            long actuelle = Json.Nombre(distant, "generation");
            bool desactives = actuel.Retours == 0;
            string erreur = null;
            long taille = 0;
            var liste = new List<Dictionary<string, object>>();
            await Task.Run(() =>
            {
                var points = new List<PointSauvegarde>();
                try { points = SauvegardesLocales.Lister(dossier); taille = Stockage.Taille(dossier); }
                catch { }
                var dansLeCloud = new HashSet<long>();
                try
                {
                    var r = Nuage.Appeler("GET", "/mondes", null, null, null, 30000);
                    if (!r.Ok) throw new Exception("le cloud ne répond pas");
                    foreach (var g in Json.Dicos(r.Donnees, "generations"))
                    {
                        long n = Json.Nombre(g, "generation");
                        if (n <= 0) continue;
                        dansLeCloud.Add(n);
                        liste.Add(new Dictionary<string, object>
                        {
                            { "id", "g:" + n }, { "date", Json.Nombre(g, "date") }, { "par", Json.Texte(g, "par") },
                            { "cloud", true }, { "pc", points.Any(p => p.Generation == n) }, { "actuelle", n == actuelle }
                        });
                    }
                }
                catch (Exception ex) { erreur = ex.Message; }
                foreach (var p in points.Where(p => !(desactives && p.Sorte == "auto") && (p.Generation <= 0 || !dansLeCloud.Contains(p.Generation))))
                    liste.Add(new Dictionary<string, object>
                    {
                        { "id", "p:" + p.Nom }, { "date", p.Date }, { "par", p.Par }, { "cloud", false }, { "pc", true },
                        { "actuelle", false }, { "sorte", p.Sorte }
                    });
            });
            if (actuel == null || actuel.Id != id) return;
            Poster(new Dictionary<string, object>
            {
                { "type", "sauvegardes" }, { "serveur", id }, { "erreur", erreur }, { "taillePc", taille },
                { "liste", liste.OrderByDescending(e => (long)e["date"]).ToArray() }
            });
        }

        void PosterSauvegardesApercu(string id)
        {
            long t = Epoque();
            var liste = new List<Dictionary<string, object>>();
            string[] qui = { "Kenzo92", "Alex", "Kenzo92", "Sam" };
            for (int i = 0; i < 14; i++)
                liste.Add(new Dictionary<string, object>
                {
                    { "id", "g:" + (60 - i) }, { "date", t - (i < 6 ? i * 900000L : i * 30000000L) }, { "par", i == 9 ? null : qui[i % 4] },
                    { "cloud", true }, { "pc", i % 3 == 0 }, { "actuelle", i == 0 }
                });
            liste.Add(new Dictionary<string, object>
            {
                { "id", "p:auto-2026-10-17_22-21-34" }, { "date", t - 50L * 86400000 }, { "par", "Kenzo92" }, { "cloud", false }, { "pc", true },
                { "actuelle", false }, { "sorte", "auto" }
            });
            Poster(new Dictionary<string, object>
            {
                { "type", "sauvegardes" }, { "serveur", id }, { "erreur", null }, { "taillePc", 231L * 1024 * 1024 }, { "liste", liste.ToArray() }
            });
        }

        // Rien n'est effacé : la génération d'avant reste dans la liste.
        async void RevenirA(string id)
        {
            if (!Peut("sauvegardes")) PosterRetour(SansDroit("sauvegardes"));
            else if (actuel != null && actuel.Retours == 0 && (id ?? "").StartsWith("g:")) PosterRetour("les retours en arrière sont désactivés sur ce serveur");
            else if (ConfianceAFaire()) AvecConfiance(() => RevenirA(id), PosterRetour);
            else if (actuel != null && !apercu && !string.IsNullOrEmpty(id) && Mode() == "moi") RevenirEnHebergeant(id);
            else PosterRetour(await FaireRetour(id));
        }

        void PosterRetour(string erreur)
        {
            Poster(new Dictionary<string, object> { { "type", "retour" }, { "erreur", erreur } });
        }

        string RefusEnHebergeant()
        {
            return etat != Etat.EnLigne || jeton == null || perdu || serveur == null || serveur.HasExited ? "attends que le serveur soit en ligne"
                : passage || transfert ? "tu passes la main. Garde-la d'abord" : null;
        }

        async void RevenirEnHebergeant(string id)
        {
            string erreur = retourDemande || retourApres != null ? "un retour à une sauvegarde est déjà en cours" : RefusEnHebergeant();
            if (erreur == null)
            {
                // La sauvegarde est lue avant de couper la partie de tout le monde.
                retourDemande = true;
                var sync = synchro;
                string sauvegardes = Ici.Sauvegardes;
                try { await Task.Run(() => { if (!SynchroServeur.AUnMonde(FichiersSauvegarde(id, sync, sauvegardes))) throw new Exception("cette sauvegarde n'a pas de monde"); }); }
                catch (Exception ex) { erreur = ex.Message; }
                finally { retourDemande = false; }
                if (erreur == null) erreur = RefusEnHebergeant();
            }
            if (erreur != null) { PosterRetour(erreur); return; }
            retourApres = id;
            garderApresRetour = garderAllume;
            Journal("[Appli] Retour à une sauvegarde : le serveur s'arrête, puis redémarre avec elle.");
            await Arreter("Retour à une sauvegarde : le serveur redémarre, reviens dans une minute ou deux.");
        }

        async Task RevenirPuisRelancer()
        {
            string erreur;
            if (Partante) erreur = "Cloudex se ferme";
            else if (envoiRate) erreur = "ta partie n'a pas encore pu partir au cloud. Cloudex réessaie tout seul, recommence ensuite";
            else erreur = await FaireRetour(retourApres);
            retourApres = null;
            if (!Partante && !envoiRate && Mode() == "libre")
            {
                garderAllume = garderApresRetour;
                // La box n'est pas réessayée : l'essai laisserait le temps à une mise à jour de l'appli.
                boxPassee = true;
                try { Demarrer(); }
                finally { boxPassee = false; }
                if (erreur != null && etat != Etat.Arrete) erreur += ". Le serveur redémarre avec le monde qu'il avait";
            }
            PosterRetour(erreur);
        }

        bool Partante { get { return IsDisposed || extinction || fermetureDemandee || options.FermerApres; } }

        static Dictionary<string, Fichier> FichiersSauvegarde(string id, SynchroServeur sync, string sauvegardes)
        {
            long n;
            if (id.StartsWith("g:") && long.TryParse(id.Substring(2), out n) && n > 0) return sync.Telecharger(n).Fichiers;
            if (!id.StartsWith("p:")) throw new Exception("sauvegarde inconnue");
            var p = SauvegardesLocales.Lire(sauvegardes, id.Substring(2));
            if (p == null) throw new Exception("cette sauvegarde n'est plus sur ce PC");
            return p.Fichiers;
        }

        async Task<string> FaireRetour(string id)
        {
            string erreur = null, mode = Mode();
            if (actuel == null || apercu || string.IsNullOrEmpty(id)) erreur = "pas pour ce serveur";
            else if (mode == "moi") erreur = "ce PC s'occupe encore du serveur, réessaie dans un instant";
            else if (mode == "autre") erreur = "quelqu'un héberge le serveur. Attends qu'il soit libre";
            else if (synchro.EnvoiEnAttente) erreur = "ce PC a encore une partie à envoyer au cloud. Héberge le serveur une fois d'abord";
            else if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                erreur = "l'appli est occupée, réessaie dans un instant";
            else if (!AvoirPseudo()) erreur = "choisis d'abord ton pseudo";
            if (erreur == null)
            {
                retourEnCours = true;
                try { erreur = await RevenirEtapes(id); }
                finally { retourEnCours = false; }
                EnvoyerEtat();
                FinMajPlugins();
            }
            return erreur;
        }

        async Task<string> RevenirEtapes(string id)
        {
            await ArreterAllegement();   // elle range les sauvegardes relues ici
            long generation = await Reserver("sauvegardes");
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;
            var sync = synchro;
            bool pal = EstPalworld;
            string j = jeton, pseudo = PseudoIci, sauvegardes = Ici.Sauvegardes, serveurId = actuel.Id;
            string erreur = null, quand = null;
            Manifeste publie = null;
            ChangerEtat(Etat.Synchro, "Retour à la sauvegarde…");
            try
            {
                var envoi = await Task.Run(() =>
                {
                    if (generation <= 0) throw new Exception("le serveur n'a pas encore de monde dans le cloud");
                    var base_ = sync.Telecharger(generation);
                    Func<Manifeste, Func<string, byte[]>> lireCloud = x => FichesJoueurs.LecteurCloud(x, sync.Arbre, Path.Combine(Chemins.Cache, "reglages", serveurId), new HashSet<string>());
                    Dictionary<string, Fichier> monde;
                    string objets = null;
                    Func<string, byte[]> lire;
                    if (id.StartsWith("g:"))
                    {
                        long n;
                        if (!long.TryParse(id.Substring(2), out n) || n <= 0) throw new Exception("sauvegarde inconnue");
                        if (n == generation) throw new Exception("c'est déjà le monde actuel");
                        var m = sync.Telecharger(n);
                        monde = m.Fichiers;
                        lire = lireCloud(m);
                        quand = Quand(m.Date);
                    }
                    else if (id.StartsWith("p:"))
                    {
                        var p = SauvegardesLocales.Lire(sauvegardes, id.Substring(2));
                        if (p == null) throw new Exception("cette sauvegarde n'est plus sur ce PC");
                        monde = p.Fichiers;
                        lire = k => SauvegardesLocales.LireUn(sauvegardes, p, k);
                        quand = Quand(p.Date);
                        objets = SauvegardesLocales.Objets(sauvegardes);
                    }
                    else throw new Exception("sauvegarde inconnue");
                    // Minecraft : seuls les dossiers du monde que la sauvegarde contient sont remplacés.
                    var gardes = monde.Keys.ToList();
                    bool logiciel = !pal && MondeMinecraft.LogicielRevient(base_.Fichiers, lireCloud(base_), monde, lire);
                    Func<string, bool> remis = k => pal ? DuMondePalworld(k) : MondeMinecraft.Remis(k, gardes) || (logiciel && MondeMinecraft.DuLogiciel(k));
                    var fichiers = base_.Fichiers.Where(e => !remis(e.Key)).ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
                    foreach (var e in monde.Where(e => remis(e.Key))) fichiers[e.Key] = e.Value;
                    if (!SynchroServeur.AUnMonde(fichiers)) throw new Exception("cette sauvegarde n'a pas de monde");
                    if (Manifeste.Identiques(fichiers, base_.Fichiers)) throw new Exception("le monde est déjà celui de cette sauvegarde");
                    var r = new Envoi { Fichiers = fichiers, Dossier = objets };
                    if (objets != null)
                    {
                        r.Objets.AddRange(fichiers.Values.Select(f => f.H).Distinct().Where(h => SauvegardesLocales.Range(sauvegardes, h)));
                        r.AvantEnvoi = absents => SauvegardesLocales.RendreEntiers(sauvegardes, absents);
                    }
                    return r;
                });
                if (!perdu && jeton != null)
                {
                    ChangerEtat(Etat.Envoi, "Retour à la sauvegarde " + quand + "…");
                    await verrouEnvoi.WaitAsync();
                    try { publie = await Task.Run(() => sync.Publier(envoi, j, generation, pseudo, false)); }
                    finally { verrouEnvoi.Release(); }
                }
            }
            catch (VerrouPerduException) { VerrouPerdu(); }
            catch (Exception ex) { erreur = ex.Message; }
            finally { Progression(null, 0, 0); }
            if (VerrouLache()) return "quelqu'un a repris le serveur entre-temps";
            await Liberer(false);
            if (erreur != null)
            {
                Journal("[Appli] Monde pas remis à la sauvegarde : " + erreur);
                ChangerEtat(Etat.Arrete, DetailRepos);
                return erreur;
            }
            pluginsManifeste = publie;
            Journal("[Appli] Monde revenu à la sauvegarde " + quand + " pour tout le monde (génération " + publie.Generation + ").");
            ChangerEtat(Etat.Arrete, "Monde revenu à la sauvegarde " + quand + " pour tout le monde.");
            return null;
        }

        async void VerifierPlugins()
        {
            if (pluginsEnCours || distant == null || apercu || actuel == null) return;
            long generation = Json.Nombre(distant, "generation");
            var s = actuel;
            var sync = synchro;
            bool dossierLocal = jeton != null;
            var connu = pluginsManifeste;
            Manifeste lu = null;
            int numero = pluginsVerification;
            pluginsEnCours = true;
            pluginsGeneration = generation;
            prochainsPlugins = DateTime.Now.AddHours(1);
            bool consoles = false, muet = false;
            try
            {
                var retard = await Task.Run(() =>
                {
                    var derniers = Plugins.DerniersEnCache();
                    Func<string, string> empreinte;
                    if (dossierLocal) empreinte = rel => sync.Arbre.Empreinte(rel.Replace('\\', '/'));
                    else
                    {
                        if (generation <= 0) return new List<Plugins.AFaire>();
                        lu = ManifesteDe(generation, sync, connu);
                        empreinte = lu.Empreinte;
                    }
                    consoles = Consoles.Installee(empreinte);
                    var enRetard = Plugins.EnRetard(empreinte, derniers);
                    var aPrendre = enRetard.ToList();
                    var chunky = derniers.FirstOrDefault(p => p.Fichier == PreGeneration.Plugin);
                    if (chunky != null && empreinte(@"plugins\" + Plugins.Garder) == null && empreinte(PreGeneration.Plugin) == null
                        && (empreinte(@"plugins\Geyser-Spigot.jar") != null || empreinte(@"plugins\ViaVersion.jar") != null))
                        aPrendre.Add(chunky);
                    if (s.Bedrock == true) aPrendre.AddRange(derniers.Where(p => Plugins.DeBedrock(p) && empreinte(p.Fichier) == null));
                    if (empreinte(@"plugins\" + Plugins.AAjouter) != null) aPrendre.AddRange(derniers.Where(p => Plugins.DeVia(p.Fichier) && empreinte(p.Fichier) == null));
                    muet = derniers.Muets.Count > 0;
                    if (aPrendre.Count > 0)
                        Task.Run(() =>
                        {
                            try { Plugins.Precharger(aPrendre, derniers); }
                            catch (Exception ex) { Program.JournalFichier("[Appli] Plugins pas téléchargés d'avance (nouvel essai plus tard) : " + ex.Message); }
                        });
                    return enRetard;
                });
                if (s != actuel || numero != pluginsVerification) return;
                if (muet) prochainsPlugins = DateTime.Now.AddMinutes(10);
                consolesInstallees = dossierLocal ? Consoles.Installee(Ici.Dossier) : consoles;
                if (lu != null && lu != sync.Local) pluginsManifeste = lu;
                var avant = pluginsEnRetard;
                pluginsEnRetard = retard.Count == 0 ? null : retard.Select(p => p.Nom).ToList();
                if (pluginsEnRetard != null && (avant == null || !avant.SequenceEqual(pluginsEnRetard)))
                    Journal("[Appli] Nouvelles versions des plugins : " + string.Join(", ", pluginsEnRetard) + ".");
                EnvoyerEtat();
            }
            catch
            {
                if (s == actuel) prochainsPlugins = DateTime.Now.AddMinutes(10);
            }
            finally { pluginsEnCours = false; }
        }

        // « annulation » coupe la récupération du monde (démarrage seulement), jamais un envoi.
        async Task<bool> SynchroniserAvant(long generation, CancellationToken annulation = default(CancellationToken))
        {
            string erreur = null;
            bool absent = false;
            await ArreterAvance();
            try
            {
                await verrouEnvoi.WaitAsync();
                try { await Task.Run(() => SynchroniserAvantDemarrage(generation, annulation)); }
                finally { verrouEnvoi.Release(); }
                return true;
            }
            catch (VerrouPerduException)
            {
                VerrouPerdu();
                ChangerEtat(Etat.Arrete, "Le serveur a été repris par quelqu'un d'autre.");
                return false;
            }
            catch (Exception ex) { erreur = annulation.IsCancellationRequested ? null : ex.Message; absent = ex is FichierAbsentException; }
            finally { Progression(null, 0, 0); }

            if (erreur == null)
            {
                // Récupération coupée par « Annuler » : le monde de ce PC n'a pas été touché.
                await DemarrageAbandonne();
                return false;
            }

            Journal("[Appli] Synchro avec le cloud impossible : " + erreur);
            await Liberer(false);
            ChangerEtat(Etat.Arrete, absent && await ChercherManques() ? "Il manque des fichiers à ce monde : clique sur Réparer."
                : "La synchro avec le cloud a échoué (" + erreur + "). Réessaie dans un moment.");
            return false;
        }

        // Rien n'est publié avant que tout soit arrivé : la génération reste 0, et aucun autre PC, même d'une appli d'avant,
        // ne lance un serveur incomplet.
        async Task<bool> CommencerPremierEnvoi()
        {
            var sync = synchro;
            string j = jeton;
            Envoi envoi = null;
            await ArreterAvance();
            await verrouEnvoi.WaitAsync();
            try
            {
                envoi = await Task.Run(() =>
                {
                    // Fabric et NeoForge : les joueurs, l'hôte aussi, n'ont les mods à installer qu'une fois le serveur publié.
                    if (ListeMods.Du(sync.Ici.Dossier).Modde) return null;
                    var fichiers = sync.Analyser();
                    if (!SynchroServeur.AUnMonde(fichiers)) return null;
                    // Le Worker réserve les pseudos des opérateurs à la publication : d'ici là, un autre joueur pourrait les prendre.
                    string ops = Path.Combine(sync.Ici.Dossier, "ops.json");
                    var operateurs = ListesMinecraft.Lire(File.Exists(ops) ? File.ReadAllBytes(ops) : null);
                    if (operateurs == null) throw new Exception("ops.json illisible");
                    foreach (var o in operateurs)
                    {
                        var r = Nuage.Appeler("POST", "/acces/demande", new Dictionary<string, object> { { "pseudo", Json.Texte(o, "name") } });
                        if (!r.Ok) throw new Exception("opérateur pas réservé (" + r.Brut + ")");
                    }
                    return sync.Preparer(fichiers, new HashSet<string>());
                });
            }
            catch (Exception ex) { Journal("[Appli] Premier envoi pas préparé, il se fera avant de lancer le serveur : " + ex.Message); }
            if (envoi == null)
            {
                verrouEnvoi.Release();
                Progression(null, 0, 0);
                return false;
            }
            Nuage.Cadence.Oublier();
            Nuage.Cadence.Joueurs = () => sync.Local == null && etat == Etat.EnLigne && !transfert ? Math.Max(1, joueurs.Count) : 0;
            premierEnvoi = FinirPremierEnvoi(sync, envoi, j);
            return true;
        }

        async Task FinirPremierEnvoi(SynchroServeur sync, Envoi envoi, string j)
        {
            synchroEnCours = true;
            Journal("[Appli] Premier envoi du serveur vers le cloud (ça peut prendre quelques minutes).");
            try
            {
                await Task.Run(() => sync.Publier(envoi, j, 0, PseudoIci));
                Journal("[Appli] Serveur envoyé au cloud.");
            }
            catch (VerrouPerduException) { if (jeton == j) VerrouPerdu(); }
            catch (Exception ex) { Journal("[Appli] Envoi du monde raté : " + ex.Message); }
            finally
            {
                synchroEnCours = false;
                verrouEnvoi.Release();
                Progression(null, 0, 0);
            }
        }

        void SynchroniserAvantDemarrage(long generation, CancellationToken annulation = default(CancellationToken))
        {
            synchro.Reconnaitre(generation);
            var fichiers = synchro.Analyser();
            var local = synchro.Local;
            bool changements = synchro.ChangementsLocaux(fichiers);
            string j = jeton;
            // Palworld arrêté en pleine écriture : ce monde ne part pas, il est gardé dans les sauvegardes et le cloud repasse devant.
            if (changements && generation > 0 && SynchroServeur.AUnMonde(fichiers) && File.Exists(Path.Combine(synchro.Ici.Dossier, "Level.sav"))
                && !Palworld.SavesEntiers(synchro.Ici.Dossier))
            {
                SauvegarderMonde("conflit", fichiers);
                JournalUi("[Appli] Le monde Palworld de ce PC a un fichier incomplet (arrêt en pleine écriture) : gardé dans ses sauvegardes, le monde du cloud passe devant.");
                synchro.IgnorerChangements = true;
                synchro.Recuperer(fichiers, synchro.Telecharger(generation), annulation);
                return;
            }

            if (generation == 0)
            {
                if (!SynchroServeur.AUnMonde(fichiers)) throw new Exception("il n'y a de monde ni dans le cloud ni sur ce PC");
                JournalUi("[Appli] Premier envoi du serveur vers le cloud (ça peut prendre quelques minutes).");
                synchro.EnvoyerTout(j, 0, null, PseudoIci);
                JournalUi("[Appli] Serveur envoyé au cloud.");
                return;
            }
            if (local != null && local.Generation >= generation)
            {
                if (!changements && local.Generation == generation) return;
                // Changements déjà mis de côté ou sans valeur (lancement ou récupération coupés) : le cloud repasse devant.
                if (synchro.IgnorerChangements && local.Generation == generation)
                {
                    JournalUi("[Appli] Monde de ce PC remis comme dans le cloud (changements sans partie jouée).");
                    synchro.Recuperer(fichiers, synchro.Telecharger(generation), annulation);
                    return;
                }
                // Monde disparu de ce PC (dossier supprimé, antivirus) : ne pas l'envoyer, chaque autre PC effacerait le sien.
                if (!SynchroServeur.AUnMonde(fichiers) && SynchroServeur.AUnMonde(local.Fichiers))
                {
                    JournalUi("[Appli] Le dossier du serveur sur ce PC n'a plus de monde : il est repris dans le cloud.");
                    synchro.Recuperer(fichiers, synchro.Telecharger(generation), annulation);
                    return;
                }
                var base_ = local.Generation == generation ? local : synchro.Telecharger(generation);
                JournalUi("[Appli] Ce PC a des changements qui ne sont pas encore dans le cloud (dernière partie interrompue) : envoi.");
                synchro.EnvoyerTout(j, generation, base_, PseudoIci);
                return;
            }
            if (changements && !synchro.IgnorerChangements && SynchroServeur.AUnMonde(fichiers))
            {
                SauvegarderMonde("avant-synchro", fichiers);
                partieMiseDeCote = true;
                JournalUi("[Appli] Ce PC avait des changements qui ne sont pas dans le cloud : gardés dans ses sauvegardes.");
            }
            var m = synchro.Telecharger(generation);
            synchro.Recuperer(fichiers, m, annulation);
            JournalUi("[Appli] Monde à jour (dernière version envoyée par " + (m.Par ?? "?") + ").");
        }

        void RattraperPlusTard()
        {
            essaisRattrapage++;
            prochainRattrapage = DateTime.Now.AddMinutes(Math.Min(15, 2 * essaisRattrapage));
            rattrapageFait = false;
        }

        async void Rattraper()
        {
            rattrapageFait = true;
            if (ConfianceAFaire())
            {
                if (essaisRattrapage == 0) Journal("[Appli] La dernière partie hébergée ici partira au cloud quand tu auras accepté de lancer ce serveur sur ce PC (« Héberger »).");
                RattraperPlusTard();
                return;
            }
            var h = Hebergeur();
            if (h != null && !EstMoi(h))
            {
                if (!repriseDite)
                {
                    repriseDite = true;
                    alerte = Json.Texte(h, "pseudo") + " héberge depuis ta coupure. Ce que tu as joué depuis ton dernier envoi n'est pas dans son monde. Ce PC le garde dans ses sauvegardes.";
                }
                RattraperPlusTard();
                return;
            }
            if (PseudoIci == null) return;
            Journal("[Appli] La dernière partie hébergée ici ne s'est pas terminée normalement : envoi du monde au cloud.");
            partieMiseDeCote = false;
            long generation = await Prendre("Envoi du monde de ta dernière partie…", "rattrapage");
            if (generation < 0) { RattraperPlusTard(); return; }
            if (!await SynchroniserAvant(generation)) { RattraperPlusTard(); return; }
            synchro.EnvoiEnAttente = false;
            synchro.SauverEtat();
            await Liberer(false, true);
            if (partieMiseDeCote)
                alerte = (synchro.Local != null && synchro.Local.Par != null ? synchro.Local.Par : "Quelqu'un") + " a hébergé pendant ta coupure. Ce que tu as joué depuis ton dernier envoi n'est pas dans le monde. Il est gardé dans l'onglet Sauvegardes.";
            Journal("[Appli] Ce PC et le cloud ont le même monde (génération " + synchro.Local.Generation + ").");
            ChangerEtat(Etat.Arrete, "Le monde de ta dernière partie est dans le cloud.");
        }

        async void SynchroSeule()
        {
            long generation = await Prendre("Synchro du monde avec le cloud…", synchro.EnvoiEnAttente ? "rattrapage" : "heberger");
            if (generation >= 0 && await SynchroniserAvant(generation))
            {
                await Liberer(false);
                Journal("[Appli] Synchro seule terminée : ce PC et le cloud ont le même monde (génération " + synchro.Local.Generation + ").");
            }
            fermetureForcee = true;
            Close();
        }

        static string ReglagesJvm(ListeMods l = null)
        {
            int go = MemoireJavaGo(l);
            return "-Xms512M -Xmx" + go + "G " + Performances.ArgumentsJava;
        }

        void LancerServeur()
        {
            if (LancementRefuse()) return;
            ReglagesAuLancement();
            port = LirePropriete("server-port", 25005);
            maxJoueurs = LirePropriete("max-players", 20);
            joueurs.Clear();
            bedrockHote = bedrockPort = null;
            annonceBedrock = null;
            portBedrock = 0;
            bedrockReseau = false;
            bool modde = modsLances != null && modsLances.Modde;
            if (AvecAdresse && !modde && actuel.Bedrock != false)
            {
                portBedrock = PortEmplacement("bedrock");
                if (portBedrock < 1024 || portBedrock > 65535) portBedrock = 0;
                else if (boxIp != null) annonceBedrock = boxIp + ":" + portBedrock;
                // Geyser n'écoute le réseau de la box que si Windows laisse entrer Java (sinon sa fenêtre à chaque lancement).
                bedrockReseau = portBedrock > 0
                    && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 6) && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 17);
            }
            lancement++;
            nxsOccupe = true;
            nxsDepuis = DateTime.Now;
            annonceEnAttente = nxsRessaye = nxsEchec = annonceDonnee = false;
            adresseEtat = "";
            souciAdresse = null;
            aEteEnLigne = false;
            debutEnLigne = 0;
            activite = false;
            synchro.EnvoiEnAttente = true;
            synchro.IgnorerChangements = false;   // ce qui se jouera ici est à garder (CouperLancement)
            synchro.SauverEtat();
            Journal("[Appli] Démarrage du serveur…");
            ChangerEtat(Etat.Demarrage, "Lancement du serveur…");
            FinirAnnulationConsoles();
            // Réglages Bedrock (NetherNet) remis à chaque lancement, même sur un monde d'avant.
            if (!modde) try { Creation.ReglerGeyser(Ici.Dossier, portBedrock > 0 ? annonceBedrock : null, portBedrock, bedrockReseau); }
            catch (Exception ex) { Journal("[Appli] Réglages de Geyser pas vérifiés : " + ex.Message); }
            if (!modde) try { foreach (var fait in Performances.Regler(Ici.Dossier)) Journal("[Appli] Performances : " + fait + "."); }
            catch (Exception ex) { Journal("[Appli] Réglages de performance pas vérifiés : " + ex.Message); }
            consoleConnexion = null;
            consoleAlerte = null;
            consolesInstallees = !modde && Consoles.Installee(Ici.Dossier);
            if (!modde) try { Consoles.Regler(Ici.Dossier); }
            catch (Exception ex) { Journal("[Appli] Réglages de MCXboxBroadcast pas vérifiés : " + ex.Message); }
            if (!modde) try { if (PluginCloudex.Installer(Ici.Dossier)) Journal("[Appli] Plugin Cloudex (repères en jeu) mis dans le serveur."); }
            catch (Exception ex) { Journal("[Appli] Plugin Cloudex pas installé : " + ex.Message); }

            string jvm = ReglagesJvm(modsLances), java = Java21.Pour(modsLances);
            demarrageRapide = null;
            if (!modde) try { demarrageRapide = DemarrageRapide.Preparer(Ici.Dossier, DossierAot, Chemins.Java, jvm); }
            catch (Exception ex) { Journal("[Appli] Démarrage rapide pas préparé : " + ex.Message); }
            if (demarrageRapide != null && demarrageRapide.Note != null) Journal("[Appli] Lancement de Paper : " + demarrageRapide.Note + ".");
            directEtat = "";
            directRaison = null;
            directPrevu = gardeDirect = false;
            if (AvecAdresse)
            {
                if (!ConnexionDirecte.ParefeuOuvert(Chemins.Java, 6)) { parefeuJava = false; directEtat = directRaison = "parefeu"; }
                else if (modde)
                {
                    try { directPrevu = Logiciels.PoserGarde(Ici.Dossier); }
                    catch (Exception ex) { Journal("[Appli] Garde à l'entrée pas installée : " + ex.Message); }
                    if (!directPrevu) { directEtat = "bloque"; directRaison = "garde"; }
                }
                else
                {
                    // Sans le plugin Cloudex (garde à l'entrée), Paper reste sur 127.0.0.1 : posé même sur un serveur sans autres plugins.
                    try { if (PluginCloudex.Installer(Ici.Dossier, true)) Journal("[Appli] Plugin Cloudex mis dans le serveur (garde à l'entrée)."); }
                    catch (Exception ex) { Journal("[Appli] Plugin Cloudex pas installé : " + ex.Message); }
                    if (File.Exists(Path.Combine(Ici.Dossier, PluginCloudex.Fichier))) directPrevu = true;
                    else { directEtat = "bloque"; directRaison = "garde"; }
                }
                // La garde ne verrait pas d'où viennent les joueurs : le serveur reste sur 127.0.0.1.
                if (directPrevu && boxLocale) { directPrevu = false; directEtat = "bloque"; directRaison = "adresse-locale"; }
                if (!directPrevu && jeton != null)
                {
                    string jd = jeton;
                    Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", jd }, { "fin", true } }); } catch { } });
                }
            }
            if (directEtape != null)
            {
                if (directPrevu) { directEtape = "demarrage"; directEtat = "essai"; }
                else directEtape = null;
            }
            var infos = new ProcessStartInfo(java,
                jvm + " -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 " +
                (modde ? "" : Consoles.ArgumentsJava(Ici.Dossier, port, portBedrock)) + (modde && directPrevu && java == Chemins.Java ? Logiciels.ArgumentsGarde(port) : "") +
                "-Dterminal.jline=false -Dterminal.ansi=false " + (modde ? Logiciels.Arguments(modsLances) : demarrageRapide != null ? demarrageRapide.Arguments : "-jar server.jar") + " --nogui" +
                // Sans la garde (plugin Cloudex), seulement 127.0.0.1 (server.properties). Fabric et NeoForge restent sur
                // 127.0.0.1, au port d'après : la garde écoute à leur place.
                (!directPrevu ? "" : modde ? " --port " + (port + 1) : " --host 0.0.0.0"))
            {
                WorkingDirectory = Ici.Dossier,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            PluginCloudex.Variables(infos, actuel, jeton);
            var p = new Process { StartInfo = infos, EnableRaisingEvents = true };
            p.OutputDataReceived += (o, a) => { if (a.Data != null) LigneServeur(a.Data); };
            p.ErrorDataReceived += (o, a) => { if (a.Data != null) LigneServeur(a.Data); };
            p.Exited += (o, a) => Ui(() => FinServeur(p));
            try { p.Start(); }
            catch (Exception ex)
            {
                Journal("[Appli] Impossible de lancer Java : " + ex.Message);
                synchro.EnvoiEnAttente = false;
                synchro.SauverEtat();
                var t = Liberer(false);
                ChangerEtat(Etat.Arrete, "Le serveur n'a pas pu démarrer.");
                return;
            }
            serveur = p;
            // Windows n'a donné son accord qu'à l'autre Java : la garde tourne alors à part, avec lui.
            if (modde && directPrevu && java != Chemins.Java) LancerGarde(p);
            pregen = null;
            pregenReponse = DateTime.MinValue;
            GroupeProcessus.Rattacher(p);
            GroupeProcessus.Prioriser(p);
            entreeServeur = new EntreeConsole(p.StandardInput.BaseStream);
            // Ligne vide : absorbe un BOM de Process.StandardInput, sinon la première commande (« stop ») n'est pas reconnue.
            try { entreeServeur.WriteLine(); }
            catch { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            EmpecherVeille(true);
            debutServeur = DateTime.UtcNow;
            Plantage.Jeu(JeuPourRapport());

            if (options.SansAdresse) return;
            if (AvecAdresse) PreparerAdresse();
            else InfoAdresse("desactive", "Ce serveur n'a pas d'adresse. On ne peut s'y connecter que depuis ce PC (localhost:" + port + ").");
        }

        void LigneServeur(string ligne)
        {
            ligne = Ansi.Replace(ligne, "");
            Ui(() => TraiterLigne(ligne));
        }

        void TraiterLigne(string ligne)
        {
            // Le lien pour réclamer l'instance Warden donne la main sur l'adresse Bedrock : admin seulement.
            if (Admin.Cle == null) ligne = LienWarden.Replace(ligne, "(lien réservé à l'admin)");
            // Ce que le serveur a écrit, sans l'en-tête du journal : la seule base des détections.
            var tete = EnTete.Match(ligne);
            string corps = tete.Success ? ligne.Substring(tete.Length) : "";
            // Le code de connexion relierait au serveur le compte Microsoft de qui le tape : toute ligne qui y ressemble est
            // cachée à qui n'est pas l'admin, mais le bandeau ne croit qu'une ligne écrite par le serveur.
            var cc = Consoles.CodeConnexion.Match(consolesInstallees && Consoles.Dit(tete.Value) ? corps : "");
            if (Admin.Cle == null)
            {
                if (cc.Success || Consoles.CodeAMasquer.IsMatch(ligne))
                    ligne = "[Appli] Le compte console du serveur n'est pas connecté : l'admin doit héberger une fois pour le connecter.";
            }
            else if (cc.Success && (consoleConnexion == null || Json.Texte(consoleConnexion, "code") != cc.Groups[2].Value))
            {
                consoleConnexion = new Dictionary<string, object> { { "lien", cc.Groups[1].Value }, { "code", cc.Groups[2].Value } };
                EnvoyerEtat();
            }
            Journal(ligne);
            if (Consoles.Dit(tete.Value)) TraiterLigneConsoles(corps);
            var w = AdresseWarden.Match(corps);
            bool nxsFini = w.Success
                || corps.StartsWith("Could not start the external signaling service") || corps.StartsWith("Could not register with the external signaling service");
            if (nxsFini)
            {
                nxsOccupe = false;
                nxsEchec = !w.Success;
                if (nxsEchec && !AvecAdresse)
                    Journal("[Appli] Sans adresse, pas de NetherNet : les joueurs Bedrock ne peuvent pas entrer sur ce serveur.");
                else if (nxsEchec && !annonceDonnee)
                    Journal("[Appli] NetherNet pas démarré pour l'instant : Geyser attend l'adresse de la box, puis l'appli le recharge.");
                else if (nxsEchec)
                    Journal("[Appli] Geyser n'a pas pu s'inscrire chez Warden : les joueurs Bedrock ne peuvent pas entrer pour l'instant (les joueurs Java, si).");
            }
            if (etat == Etat.Demarrage && corps == "Garde de la connexion directe active.") gardeDirect = true;
            if (corps.StartsWith("Error occurred while enabling ") && Plugins.GeyserEnPanne(corps)) Journal("[Appli] À noter : " + Plugins.SansBedrock(PreGeneration.VersionPaper(Ici.Dossier) ?? "de ce serveur") + ".");
            // Port Bedrock à lui : l'adresse Warden ne sert plus qu'à qui l'a gardée, on ne la montre plus.
            if (w.Success && portBedrock == 0) NoterAdresseWarden(w.Groups[1].Value.ToLowerInvariant(), w.Groups[2].Success ? w.Groups[2].Value : "443");
            if (nxsFini) AppliquerAnnonce();
            bool change = false;
            if (etat == Etat.Demarrage && Pret.IsMatch(corps))
            {
                aEteEnLigne = true;
                DireDurees("Paper");
                string heberge = Ici.Dossier, aot = DossierAot;
                Task.Run(() => DemarrageRapide.NoterHeberges(heberge, aot));
                prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
                ChangerEtat(Etat.EnLigne, options.SansAdresse ? "Serveur prêt (sans adresse : test)." : AvecAdresse ? "Serveur prêt. Ouverture de l'adresse…" : detail);
                AppliquerAnnonce();
                ReglagesAuPret();
                // Sans la garde du plugin (ancien plugin gardé, pas de code), le serveur ne s'ouvre pas à Internet.
                if (AvecAdresse) OuvrirAuxJoueurs(directPrevu && gardeDirect);
                if (options.AutoArret > 0) PlusTard(options.AutoArret, () => { if (etat == Etat.EnLigne) { var t = Arreter(null); } });
            }
            if (attenteSauvegarde != null && Sauvegardee.IsMatch(corps)) attenteSauvegarde.TrySetResult(true);
            var m = Rejoint.Match(corps);
            if (m.Success)
            {
                change = joueurs.Add(m.Groups[1].Value);
                activite = true;
                prochainSignal = DateTime.Now;
                VerifierEntree(m.Groups[1].Value);
                if (pregen == "en-cours") PauserPreGeneration(m.Groups[1].Value + " s'est connecté");
            }
            if (corps.StartsWith("[Chunky] "))
            {
                pregenReponse = DateTime.MinValue;
                // Réponse en retard (serveur figé un moment) : il tourne, à surveiller comme les autres.
                if (pregen == "absente" && (corps.StartsWith("[Chunky] Task started ") || corps.StartsWith("[Chunky] Task continuing ")))
                {
                    pregen = "en-cours";
                    try { serveur.PriorityClass = ProcessPriorityClass.BelowNormal; }
                    catch { }
                    Journal("[Appli] Chunky a fini par répondre : la pré-génération du monde tourne.");
                }
                if (corps.StartsWith("[Chunky] Task finished for ")) FinirPreGeneration();
                else if (corps.StartsWith("[Chunky] No tasks to continue") && pregen == "en-cours") pregen = "a-lancer";
                else if (corps.StartsWith("[Chunky] A task was already started for this world") && pregen == "en-cours") EnvoyerCommande("chunky continue");
            }
            m = Quitte.Match(corps);
            if (m.Success)
            {
                string nom = m.Groups[1].Value;
                change = joueurs.Remove(nom) || change;
                if (etat == Etat.EnLigne && !passage && !string.IsNullOrEmpty(PseudoIci)
                    && string.Equals(nom, PseudoIci, StringComparison.OrdinalIgnoreCase))
                {
                    int n = lancement, depart = ++departsHote;
                    PlusTard(MinutesAvantHoteParti * 60, () =>
                    {
                        if (n != lancement || depart != departsHote || etat != Etat.EnLigne || passage || joueurs.Contains(PseudoIci)) return;
                        int minutes = videDepuis == DateTime.MinValue ? MinutesServeurVide
                            : Math.Max(1, (int)Math.Ceiling(MinutesServeurVide - (DateTime.Now - videDepuis).TotalMinutes));
                        Poster(new Dictionary<string, object> { { "type", "hoteParti" }, { "restants", joueurs.Count }, { "minutes", minutes } });
                        if (!garderAllume) AttirerAttention(joueurs.Count > 0 ? "Tu as quitté la partie, le serveur reste allumé pour les autres."
                            : "Tu as quitté la partie. Sans joueur, le serveur s'arrête dans " + minutes + " min.");
                    });
                }
            }
            if (change) EnvoyerEtat();
            if (corps.StartsWith("**** FAILED TO BIND"))
                Journal("[Appli] Le port " + port + " est déjà utilisé : un autre serveur tourne peut-être déjà sur ce PC.");
        }

        // Geyser annonce l'« ip:port » de la box. Il réécrit sa config en se chargeant : on la règle donc une
        // fois le serveur prêt, puis on recharge Geyser.
        void AppliquerAnnonce()
        {
            if (annonceBedrock == null || etat != Etat.EnLigne || serveur == null || serveur.HasExited) return;
            // Rechargé pendant qu'il s'inscrit, Geyser échoue (« State directory is already active ») : on attend, 1 min au plus.
            int attente = 61 - (int)(DateTime.Now - nxsDepuis).TotalSeconds;
            if (nxsOccupe && attente > 0)
            {
                if (annonceEnAttente) return;
                annonceEnAttente = true;
                int n = lancement;
                PlusTard(attente, () => { if (n != lancement) return; annonceEnAttente = false; AppliquerAnnonce(); });
                return;
            }
            bool modifie;
            try { modifie = Creation.ReglerGeyser(Ici.Dossier, annonceBedrock, portBedrock, bedrockReseau); }
            catch (Exception ex) { Journal("[Appli] Adresse Bedrock pas donnée à Geyser : " + ex.Message); return; }
            annonceDonnee = true;
            if (modifie)
            {
                Journal("[Appli] Adresse Bedrock (" + annonceBedrock + ") donnée à Geyser : rechargement de Geyser.");
                RechargerGeyser();
            }
            else if (nxsEchec && !nxsRessaye)
            {
                // Bonne adresse mais inscription ratée (Warden injoignable, ou Geyser rechargé trop tôt) : un seul essai de plus.
                nxsRessaye = true;
                int n = lancement;
                Journal("[Appli] Nouvel essai d'inscription de Geyser chez Warden dans 30 s.");
                PlusTard(30, () => { if (n == lancement && nxsEchec && !nxsOccupe) RechargerGeyser(); });
            }
        }

        void MajAnnonceBedrock()
        {
            var d = directBedrock;
            if (portBedrock == 0 || d == null || !directBedrockVerifie) return;
            string a = d[1].IpExterne + ":" + d[1].Externe;
            if (a == annonceBedrock) return;
            annonceBedrock = a;
            AppliquerAnnonce();
        }

        void RechargerGeyser()
        {
            if (etat != Etat.EnLigne || serveur == null || serveur.HasExited) return;
            nxsOccupe = true;
            nxsDepuis = DateTime.Now;
            EnvoyerCommande("geyser reload");
        }

        void NoterAdresseWarden(string hote, string portWarden)
        {
            if (hote == bedrockHote && portWarden == bedrockPort) return;
            bedrockHote = hote;
            bedrockPort = portWarden;
            EnvoyerEtat();
            if (actuel == null) return;
            object connue, portConnu;
            var a = actuel.Adresses;
            if (a != null && a.TryGetValue("bedrock", out connue) && a.TryGetValue("portBedrock", out portConnu)
                && Convert.ToString(connue) == hote && Convert.ToString(portConnu) == portWarden) return;
            string code = actuel.Code;
            Task.Run(() => SynchroDns(code, hote + ":" + portWarden));
        }

        void TraiterLigneConsoles(string ligne)
        {
            if (!consolesInstallees) return;
            var m = Consoles.Connecte.Match(ligne);
            if (m.Success)
            {
                string compte = m.Groups[1].Value.Trim();
                consoleConnexion = null;
                consoleCompte = compte;
                EnvoyerEtat();
                Journal("[Appli] Compte console connecté : les joueurs PS5, Xbox et Switch ajoutent " + compte + " en ami dans Minecraft.");
                if (actuel == null) return;
                object connu;
                var a = actuel.Adresses;
                if (a != null && a.TryGetValue("console", out connu) && Convert.ToString(connu) == compte) return;
                string code = actuel.Code;
                Task.Run(() => SynchroDns(code, null, compte));
                return;
            }
            if (Consoles.Invisible.IsMatch(ligne))
            {
                consoleAlerte = "invisible";
                Journal("[Appli] Le compte console cache qu'il est en ligne : ses amis ne voient pas le serveur. "
                    + "Sur xbox.com, Confidentialité, « Les autres peuvent voir si vous êtes en ligne » : mettre « Tout le monde ».");
                EnvoyerEtat();
            }
            else if (Consoles.AgeAVerifier.IsMatch(ligne))
            {
                consoleAlerte = "age";
                Journal("[Appli] Le compte console doit faire vérifier son âge sur xbox.com avant de pouvoir publier la partie.");
                EnvoyerEtat();
            }
        }

        void PlusTard(int secondes, Action action)
        {
            var minuteur = new System.Windows.Forms.Timer { Interval = secondes * 1000 };
            minuteur.Tick += (o, e) => { minuteur.Dispose(); action(); };
            minuteur.Start();
        }

        void EnvoyerCommande(string commande)
        {
            if (string.IsNullOrWhiteSpace(commande)) return;
            commande = commande.Trim();
            if (commande.StartsWith("/")) commande = commande.Substring(1);
            if (serveur == null || serveur.HasExited || (entreeServeur == null && !EstPalworld))
            {
                Journal("[Appli] Le serveur n'est pas lancé.");
                return;
            }
            Journal("> " + commande);
            if (EstPalworld) { CommandePalworld(commande); return; }
            try { entreeServeur.WriteLine(commande); }
            catch (Exception ex) { Journal("[Appli] Commande non envoyée : " + ex.Message); }
        }

        string AdressePalworld()
        {
            if (actuel == null || actuel.Adresses == null) return null;
            return Json.Texte(actuel.Adresses, "palworld");
        }

        // Mise à jour impossible (Steam en panne) : le serveur se lance dans sa version actuelle.
        async Task<bool> InstallerPalworld()
        {
            bool deja = Palworld.Installe();
            ChangerEtat(Etat.Synchro, deja ? "Mise à jour du serveur dédié Palworld…" : "Installation du serveur dédié Palworld (plusieurs Go, une seule fois)…");
            string erreur;
            try
            {
                await Task.Run(() => Palworld.Installer(JournalUi, (t, f, n) => Ui(() => Progression(t, f, n))));
                return true;
            }
            catch (Exception ex) { erreur = ex.Message; }
            finally { Progression(null, 0, 0); }
            // Hors du catch : C# 5 (csc du .NET Framework) n'y permet pas d'await.
            Journal("[Appli] Le serveur dédié Palworld n'a pas pu s'installer : " + erreur);
            await Liberer(false);
            ChangerEtat(Etat.Arrete, "Le serveur dédié Palworld n'a pas pu s'installer (" + erreur + "). Réessaie dans un moment.");
            return false;
        }

        void LancerPalworld()
        {
            if (LancementRefuse()) return;
            port = Palworld.PortJeu;
            maxJoueurs = 32;
            joueurs.Clear();
            joueursPalworld = new List<Dictionary<string, object>>();
            bedrockHote = bedrockPort = null;
            lancement++;
            adresseEtat = "";
            souciAdresse = null;
            aEteEnLigne = false;
            debutEnLigne = 0;
            activite = false;
            synchro.EnvoiEnAttente = true;
            synchro.IgnorerChangements = false;   // ce qui se jouera ici est à garder (CouperLancement)
            synchro.SauverEtat();
            Journal("[Appli] Démarrage du serveur dédié Palworld…");
            ChangerEtat(Etat.Demarrage, "Lancement du serveur…");

            // L'IP de la box et le port UDP sont l'adresse annoncée à la liste communautaire (la PS5 n'entre que par là).
            string ipPublique = AvecAdresse ? boxIp ?? "" : "";
            int portPublic = AvecAdresse && PortEmplacement("bedrock") > 0 ? PortEmplacement("bedrock") : Palworld.PortJeu;
            string motAdmin = Palworld.NouveauMotDePasse();
            int portApi;
            Process p;
            try
            {
                if (string.IsNullOrEmpty(actuel.Monde) || string.IsNullOrEmpty(actuel.MotDePasse))
                    throw new Exception("le cloud n'a pas donné l'identifiant du monde ni le mot de passe. Il n'est peut-être pas à jour");
                portApi = Palworld.PortLibre();
                bool dejaHeberge = Palworld.DejaBranche(actuel.Monde);
                Palworld.Brancher(Ici.Dossier, actuel.Monde, Journal);
                try
                {
                    int ajoutes = BannisPalworld.Poser(Ici.Dossier, Path.Combine(Chemins.EtatsServeurs, actuel.Id, "bannis-verses.txt"), dejaHeberge);
                    if (ajoutes > 0) Journal("[Appli] Bannis d'avant de ce PC ajoutés à ce monde : " + ajoutes + ".");
                }
                catch (Exception ex) { Journal("[Appli] Liste des bannis pas remise : " + ex.Message); }
                var laisses = Palworld.Regler(Ici.Dossier, actuel.Monde, actuel.Nom, actuel.MotDePasse, motAdmin, portApi, ipPublique, portPublic);
                if (laisses.Count > 0) Journal("[Appli] Réglages du monde laissés de côté : " + string.Join(", ", laisses.Take(10)) + ".");
                reglagesPalworld = ReglagesPalworld.Lire(LirePartage(Path.Combine(Ici.Dossier, ReglagesPalworld.Fichier)));
                maxJoueurs = (int)Val.Reel(reglagesPalworld, "ServerPlayerMaxNum", 32);
                p = Palworld.Lancer(true, l => { string x = Ansi.Replace(l, ""); Ui(() => Journal("[Palworld] " + x)); });
                p.Exited += (o, a) => Ui(() => FinServeur(p));
                p.Start();
            }
            catch (Exception ex)
            {
                Journal("[Appli] Le serveur dédié Palworld n'a pas pu démarrer : " + ex.Message);
                FermerDirect();
                directPrevu = false;
                synchro.EnvoiEnAttente = false;
                synchro.SauverEtat();
                var t = Liberer(false);
                ChangerEtat(Etat.Arrete, "Le serveur n'a pas pu démarrer (" + ex.Message + ").");
                return;
            }
            serveur = p;
            entreeServeur = null;
            GroupeProcessus.Rattacher(p);
            GroupeProcessus.Prioriser(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            EmpecherVeille(true);
            debutServeur = DateTime.UtcNow;
            Plantage.Jeu(JeuPourRapport());
            apiPalworld = new ApiPalworld(portApi, motAdmin);
            palworldDepuis = DateTime.Now;
            prochainPalworld = DateTime.Now.AddSeconds(2);

            if (options.SansAdresse) return;
            if (AvecAdresse) PreparerAdresse();
            else InfoAdresse("desactive", "Ce monde n'a pas encore d'adresse. On ne peut le rejoindre que depuis ce PC (127.0.0.1:" + Palworld.PortJeu + ").");
        }

        async void SurveillerPalworld()
        {
            palworldEnCours = true;
            var api = apiPalworld;
            int n = lancement;
            try
            {
                if (etat == Etat.Demarrage)
                {
                    var info = await Task.Run(() => api.Lire("info", 3000));
                    if (n != lancement || etat != Etat.Demarrage || serveur == null) return;
                    if (info == null)
                    {
                        prochainPalworld = DateTime.Now.AddSeconds(2);
                        if ((DateTime.Now - palworldDepuis).TotalMinutes > 10)
                        {
                            Journal("[Appli] Le serveur dédié ne répond toujours pas après 10 minutes : arrêt.");
                            var t = Arreter(null);
                        }
                        return;
                    }
                    Journal("[Appli] Serveur Palworld prêt (version " + (Json.Texte(info, "version") ?? "?") + ").");
                    DireDurees("serveur dédié");
                    mesurePalworld = new MesurePalworld();
                    prochaineMesurePalworld = DateTime.Now.AddSeconds(MesurePalworld.SecondesEntreMesures);
                    aEteEnLigne = true;
                    prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
                    prochainPalworld = DateTime.Now.AddSeconds(5);
                    ChangerEtat(Etat.EnLigne, options.SansAdresse ? "Serveur prêt (sans adresse : test)." : AvecAdresse ? "Serveur prêt. Ouverture de l'adresse…" : detail);
                    if (AvecAdresse) OuvrirAuxJoueurs(directPrevu);
                    if (options.AutoArret > 0) PlusTard(options.AutoArret, () => { if (etat == Etat.EnLigne) { var t = Arreter(null); } });
                    return;
                }
                prochainPalworld = DateTime.Now.AddSeconds(10);
                if (etat != Etat.EnLigne) return;
                var mesure = mesurePalworld;
                if (mesure != null && DateTime.Now >= prochaineMesurePalworld)
                {
                    prochaineMesurePalworld = DateTime.Now.AddSeconds(MesurePalworld.SecondesEntreMesures);
                    var metriques = await Task.Run(() => api.Lire("metrics", 3000));
                    if (n != lancement || serveur == null) return;
                    string ligne = metriques == null ? null : mesure.Noter(metriques);
                    if (ligne != null) Journal("[Appli] " + ligne);
                }
                var liste = await Task.Run(() => api.Joueurs());
                if (liste == null || n != lancement || serveur == null) return;
                joueursPalworld = liste;
                var noms = new SortedSet<string>(liste.Select(j => Json.Texte(j, "name")).Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.OrdinalIgnoreCase);
                bool change = false;
                foreach (var nom in noms.Where(x => !joueurs.Contains(x)).ToList())
                {
                    joueurs.Add(nom);
                    Journal("[Palworld] " + nom + " a rejoint la partie.");
                    change = true;
                }
                foreach (var nom in joueurs.Where(x => !noms.Contains(x)).ToList())
                {
                    joueurs.Remove(nom);
                    Journal("[Palworld] " + nom + " a quitté la partie.");
                    change = true;
                }
                if (joueurs.Count > 0) activite = true;
                if (change) EnvoyerEtat();
            }
            catch (Exception ex) { Journal("[Appli] Serveur Palworld pas relu : " + ex.Message); }
            finally { palworldEnCours = false; }
        }

        async void CommandePalworld(string commande)
        {
            var api = apiPalworld;
            if (api == null) { Journal("[Appli] Le serveur n'est pas encore prêt."); return; }
            int espace = commande.IndexOf(' ');
            string verbe = (espace < 0 ? commande : commande.Substring(0, espace)).ToLowerInvariant();
            string reste = espace < 0 ? "" : commande.Substring(espace + 1).Trim();
            switch (verbe)
            {
                case "save-off":
                case "save-on":
                    return;
                case "say":
                case "annonce":
                case "announce":
                case "broadcast":
                    if (reste.Length == 0) { Journal("[Appli] say <message>"); return; }
                    if (!await Task.Run(() => api.Envoyer("announce", new Dictionary<string, object> { { "message", reste } }, 15000)))
                        Journal("[Appli] Message pas envoyé : le serveur ne répond pas.");
                    return;
                case "save":
                case "save-all":
                case "sauvegarder":
                    Journal(await Task.Run(() => api.Envoyer("save", null)) ? "[Palworld] Monde sauvegardé." : "[Appli] Le serveur n'a pas pu sauvegarder.");
                    return;
                case "players":
                case "joueurs":
                case "showplayers":
                    var liste = await Task.Run(() => api.Joueurs());
                    if (liste == null) { Journal("[Appli] Le serveur ne répond pas."); return; }
                    if (liste.Count == 0) Journal("[Palworld] Personne en ligne.");
                    foreach (var j in liste)
                        Journal("[Palworld] " + Json.Texte(j, "name") + " : niveau " + Json.Nombre(j, "level") + ", " + Json.Texte(j, "userId"));
                    return;
                case "kick":
                case "ban":
                case "unban":
                    string id = IdJoueurPalworld(reste);
                    if (id == null) { Journal("[Appli] " + verbe + " <pseudo ou identifiant> (« joueurs » donne les identifiants)."); return; }
                    await SanctionPalworld(verbe, id, reste, null);
                    return;
                case "stop":
                    var t = Arreter(null);
                    return;
                default:
                    Journal("[Appli] Commandes du serveur Palworld : say <message>, save, joueurs, kick <pseudo>, ban <pseudo>, unban <identifiant>, stop.");
                    return;
            }
        }

        string IdJoueurPalworld(string texte)
        {
            texte = (texte ?? "").Trim();
            if (texte.Length == 0) return null;
            var j = joueursPalworld.FirstOrDefault(x => string.Equals(Json.Texte(x, "name"), texte, StringComparison.OrdinalIgnoreCase));
            if (j != null) return Json.Texte(j, "userId");
            return Regex.IsMatch(texte, "^[A-Za-z0-9_-]{3,64}$") ? texte : null;
        }

        // Pas de « save-off » chez Palworld : si un .sav a bougé pendant la copie, on recommence.
        async Task<Envoi> PreparerPalworld(HashSet<string> connus)
        {
            string dossier = Ici.Dossier;
            for (int essai = 1; essai <= 3; essai++)
            {
                var api = apiPalworld;
                if (api == null || serveur == null || serveur.HasExited) return null;
                if (!await Task.Run(() => api.Envoyer("save", null)))
                    Journal("[Appli] Le serveur n'a pas répondu à la demande de sauvegarde : envoi de sa dernière sauvegarde automatique.");
                bool stable = await Task.Run(() => Palworld.AttendreSauvegardeStable(dossier, 60000));
                var avant = Palworld.EtatSav(dossier);
                var envoi = await Task.Run(() => synchro.Preparer(synchro.Analyser(false), connus));
                var apres = Palworld.EtatSav(dossier);
                bool inchange = avant.Count == apres.Count && apres.All(e => avant.ContainsKey(e.Key) && avant[e.Key] == e.Value);
                if (stable && inchange && Palworld.SavesEntiers(dossier)) return envoi;
                Journal("[Appli] Le serveur écrivait le monde pendant la copie : nouvel essai (" + essai + "/3).");
                await Task.Delay(2000);
            }
            Journal("[Appli] Monde pas envoyé cette fois : le serveur l'écrivait sans arrêt.");
            return null;
        }

        async Task ArreterPalworld(Process p, string message)
        {
            var api = apiPalworld;
            bool demande = false;
            if (api != null)
            {
                demande = await Task.Run(() =>
                {
                    api.Envoyer("save", null);
                    return api.Envoyer("shutdown", new Dictionary<string, object>
                        { { "waittime", message != null ? 10 : 1 }, { "message", message ?? "Le serveur s'arrête, à bientôt." } }, 15000);
                });
            }
            if (!demande) Journal("[Appli] Le serveur ne répond pas à la demande d'arrêt.");
            bool fini = demande && await Task.Run(() => p.WaitForExit(120000));
            if (!fini && api != null && !p.HasExited)
            {
                await Task.Run(() => api.Envoyer("stop", null, 5000));
                fini = await Task.Run(() => p.WaitForExit(20000));
            }
            if (!fini && !p.HasExited)
            {
                Journal("[Appli] Le serveur ne répond plus, arrêt forcé.");
                try { p.Kill(); }
                catch { }
            }
        }

        async void SynchroPeriodique()
        {
            if (synchroEnCours) return;
            prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
            if (!activite && joueurs.Count == 0 && options.TestEnvoi == 0 && synchro.Local != null) return;
            if (!await EnvoyerEnJeu() && etat == Etat.EnLigne && serveur != null && jeton != null)
                Journal("[Appli] Nouvel essai d'envoi dans " + MinutesEntreEnvois + " min.");
        }

        async Task<bool> EnvoyerEnJeu()
        {
            if (synchroEnCours) return false;
            synchroEnCours = true;
            if (pregen == "en-cours") PauserPreGeneration("envoi du monde au cloud");
            bool ecritureCoupee = false, aEnvoyer = activite, parti = false;
            try
            {
                await verrouEnvoi.WaitAsync();
                try
                {
                    if (etat != Etat.EnLigne || jeton == null) return false;
                    activite = joueurs.Count > 0;
                    var connus = synchro.Local == null ? new HashSet<string>() : synchro.Local.Hashes();   // null : premier envoi raté
                    Envoi envoi;
                    if (EstPalworld)
                    {
                        envoi = await PreparerPalworld(connus);
                        if (envoi == null) return false;
                    }
                    else
                    {
                    EnvoyerCommande("save-off");
                    ecritureCoupee = true;
                    // « flush » fige le jeu jusqu'à la dernière écriture ; « save-all » seul répond avant d'avoir fini. Il passe donc
                    // d'abord, pour que « flush » attende moins.
                    bool enregistre = await Enregistrer("save-all");
                    for (int i = 0; enregistre && i < SecondesAvantFlush * 10 && etat == Etat.EnLigne; i++) await Task.Delay(100);
                    if (etat != Etat.EnLigne || serveur == null) return false;
                    if (!enregistre || !await Enregistrer("save-all flush"))
                    {
                        // Pas de « Saved the game » : les fichiers sont peut-être encore en écriture, ils ne partent pas.
                        if (etat == Etat.EnLigne && serveur != null) Journal("[Appli] Le serveur n'a pas fini d'enregistrer le monde en 2 minutes : rien n'est envoyé cette fois.");
                        return false;
                    }
                    // Sans hacher pendant l'analyse : Preparer lit et hache une seule fois ce qui a changé.
                    try { envoi = await Task.Run(() => synchro.Preparer(synchro.Analyser(false), connus)); }
                    finally
                    {
                        if (serveur != null && !serveur.HasExited) EnvoyerCommande("save-on");
                        ecritureCoupee = false;
                    }
                    }
                    string j = jeton;
                    long generationBase = synchro.Local == null ? 0 : synchro.Local.Generation;
                    if (j == null) return false;
                    envoi.EnJeu = true;
                    await Task.Run(() => synchro.Publier(envoi, j, generationBase, PseudoIci));
                    Journal("[Appli] Monde envoyé au cloud (" + envoi.Objets.Count + " fichier(s) modifié(s)).");
                    parti = true;
                    return true;
                }
                finally { verrouEnvoi.Release(); }
            }
            catch (VerrouPerduException) { VerrouPerdu(); return false; }
            catch (Exception ex)
            {
                Journal("[Appli] Envoi du monde raté : " + ex.Message);
                return false;
            }
            finally
            {
                if (ecritureCoupee && serveur != null && !serveur.HasExited) EnvoyerCommande("save-on");
                if (!parti && aEnvoyer) activite = true;   // la fin de la partie reste à envoyer, même serveur vide
                synchroEnCours = false;
                Progression(null, 0, 0);
            }
        }

        async Task<bool> Enregistrer(string commande)
        {
            var attente = new TaskCompletionSource<bool>();
            attenteSauvegarde = attente;
            EnvoyerCommande(commande);
            var finie = await Task.WhenAny(attente.Task, Task.Delay(120000));
            attenteSauvegarde = null;
            return finie == attente.Task && attente.Task.Result;
        }

        TimeSpan IntervalleEnvois()
        {
            return options.TestEnvoi > 0 ? TimeSpan.FromSeconds(options.TestEnvoi) : TimeSpan.FromMinutes(MinutesEntreEnvois);
        }

        async Task<bool> EnvoyerFinal()
        {
            await verrouEnvoi.WaitAsync();
            try
            {
                for (int essai = 1; essai <= 3; essai++)
                {
                    string j = jeton;
                    if (j == null) return false;
                    try
                    {
                        var base_ = synchro.Local;
                        await Task.Run(() => synchro.EnvoyerTout(j, base_ == null ? 0 : base_.Generation, base_, PseudoIci));
                        synchro.EnvoiEnAttente = false;
                        synchro.SauverEtat();
                        envoiRate = false;
                        return true;
                    }
                    catch (VerrouPerduException) { VerrouPerdu(); return false; }
                    catch (Exception ex)
                    {
                        Journal("[Appli] Envoi du monde raté (essai " + essai + "/3) : " + ex.Message);
                    }
                    if (essai < 3) await Task.Delay(5000 * essai);
                }
                return false;
            }
            finally
            {
                verrouEnvoi.Release();
                Progression(null, 0, 0);
            }
        }

        async void ReessayerEnvoi()
        {
            if (!envoiRate || etat != Etat.Arrete || jeton == null) return;
            prochainEssaiEnvoi = DateTime.Now.AddMinutes(2);
            ChangerEtat(Etat.Envoi, "Nouvel essai d'envoi du monde…");
            bool ok = await EnvoyerFinal();
            if (ok)
            {
                Journal("[Appli] Monde envoyé au cloud (génération " + synchro.Local.Generation + ").");
                await Liberer(passerApresEnvoi);
                passerApresEnvoi = false;
                ChangerEtat(Etat.Arrete, "Monde envoyé au cloud.");
                if (fermetureDemandee) Close();
            }
            else if (perdu)
            {
                await MettreDeCote(true);
                ChangerEtat(Etat.Arrete, alerte ?? detail);
            }
            else ChangerEtat(Etat.Arrete, "Le monde n'a toujours pas pu être envoyé. Nouvel essai dans 2 minutes (laisse l'appli ouverte).");
        }

        // Verrou perdu : le monde de ce PC n'est plus la bonne version, jamais envoyé.
        async Task MettreDeCote(bool sauvegarder)
        {
            envoiRate = passerApresEnvoi = false;
            bool gardee = !sauvegarder || await SauvegardeLocale("conflit");
            synchro.EnvoiEnAttente = false;
            // Sans copie dans « sauvegardes », le prochain démarrage gardera lui-même ces changements
            // (« avant-synchro ») avant de reprendre le monde du cloud.
            synchro.IgnorerChangements = gardee;
            if (!gardee) Journal("[Appli] Le monde de ce PC reste dans le dossier du serveur : il sera gardé dans « sauvegardes » avant la prochaine synchro.");
            synchro.SauverEtat();
        }

        async void LancerPassage()
        {
            if (jeton == null || etat != Etat.EnLigne || passage || transfert) return;
            string j = jeton;
            ReponseNuage r;
            try { r = await Task.Run(() => Nuage.Appeler("POST", "/passer", new Dictionary<string, object> { { "jeton", j }, { "actif", true } })); }
            catch (Exception ex)
            {
                Journal("[Appli] Passage de main impossible (cloud injoignable) : " + ex.Message);
                return;
            }
            MajDistant(r.Donnees);
            if (Json.Vrai(r.Donnees, "perdu")) { VerrouPerdu(); return; }
            passage = true;
            passageExpire = false;
            passageDepuis = Epoque();
            prochainSignal = DateTime.Now.AddSeconds(3);
            Journal("[Appli] Passage de main proposé : en attente de quelqu'un pour reprendre le serveur…");
            EnvoyerCommande("say " + PseudoIci + " arrête d'héberger. Pour garder le serveur allumé, ouvre l'appli " + Chemins.NomAppli + " et clique sur « Prendre la main ».");
            EnvoyerEtat();
        }

        async void AnnulerPassage()
        {
            if (!passage || transfert || jeton == null) return;
            string j = jeton;
            passage = false;
            passageExpire = false;
            fermerApresPassage = false;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/passer", new Dictionary<string, object> { { "jeton", j }, { "actif", false } }));
                MajDistant(r.Donnees);
            }
            catch { }
            Journal("[Appli] Passage de main annulé : ce PC continue d'héberger.");
            EnvoyerCommande("say Finalement, " + PseudoIci + " continue d'héberger.");
            EnvoyerEtat();
        }

        Dictionary<string, object> Candidat()
        {
            return Json.Dico(Json.Dico(Hebergeur(), "passage"), "candidat");
        }

        void VerifierPassage()
        {
            if (!passage || transfert || etat != Etat.EnLigne) return;
            var c = Candidat();
            if (c == null) return;
            transfert = true;
            PasserLaMain(Json.Texte(c, "machine"), Json.Texte(c, "pseudo"));
            EnvoyerEtat();
        }

        // Arrêt seulement quand le repreneur a le monde (les applis d'avant ne le récupèrent pas en avance).
        async void PasserLaMain(string machine, string qui)
        {
            Journal("[Appli] " + qui + " prend la main : envoi du monde pendant que les joueurs continuent…");
            EnvoyerCommande("say " + qui + " prend la main. Continuez à jouer : le monde part d'abord vers son PC.");
            attentePret = true;
            EnvoyerEtat();
            try
            {
                while (synchroEnCours) await Task.Delay(500);
                if (etat != Etat.EnLigne || !transfert) return;
                await EnvoyerEnJeu();
                long generation = synchro.Local != null ? synchro.Local.Generation : 0;
                var limite = DateTime.Now.AddMinutes(MinutesAttenteRepreneur);
                while (etat == Etat.EnLigne && transfert)
                {
                    var c = Candidat();
                    if (c == null || Json.Texte(c, "machine") != machine)
                    {
                        transfert = false;
                        passageDepuis = Epoque();
                        Journal("[Appli] " + qui + " ne prend plus la main : ce PC continue d'héberger en attendant quelqu'un d'autre.");
                        EnvoyerCommande("say " + qui + " ne prend finalement pas la main.");
                        return;
                    }
                    if (!Json.Vrai(c, "precharge") || Json.Nombre(c, "pret") >= generation) break;
                    if (DateTime.Now > limite)
                    {
                        Journal("[Appli] " + qui + " n'a pas fini de récupérer le monde : arrêt quand même, il le finira au démarrage.");
                        break;
                    }
                    await Task.Delay(1000);
                }
            }
            finally
            {
                attentePret = false;
                EnvoyerEtat();
            }
            if (etat != Etat.EnLigne || !transfert) return;
            Journal("[Appli] Arrêt du serveur pour " + qui + ", puis envoi des dernières minutes.");
            EnvoyerCommande("say Le serveur passe chez " + qui + ". Reconnectez-vous dans une minute, même adresse.");
            PlusTard(5, () =>
            {
                if (etat == Etat.EnLigne && transfert) { var t = Arreter("Le serveur passe chez " + qui + ". Reconnecte-toi dans une minute, même adresse."); }
            });
        }

        async void PrendreRelais()
        {
            if (relais || etat != Etat.Arrete || jeton != null || majEnCours || actuel == null) return;
            if (liberationEnCours) { alerte = "Cloudex libère de la place sur ce PC. Réessaie dans un instant."; EnvoyerEtat(); return; }
            if (!AvoirPseudo()) return;
            if (!Peut("heberger")) { alerte = Interdit("heberger"); EnvoyerEtat(); return; }
            if (!MajAppli.Installee()) { alerte = "Attends la fin de la mise à jour de l'appli avant de prendre la main."; EnvoyerEtat(); return; }
            if (ConfianceAFaire()) { AvecConfiance(PrendreRelais); return; }
            // Ne pas couper la partie des potes pour une box où ils ne pourraient pas entrer.
            if (BoxAVerifier()) { VerifierBox(PrendreRelais, true); return; }
            ReponseNuage r;
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", PseudoIci }, { "precharge", true }, { "battement", true }, { "sait", SaitLancer } };
            try { r = await Task.Run(() => Nuage.Appeler("POST", "/candidater", corps)); }
            catch (Exception ex) { OublierBox(); NuageKo(ex); return; }
            if (!r.Ok)
            {
                OublierBox();
                string raison = Json.Texte(r.Donnees, "raison");
                alerte = raison == "droit" ? Interdit("heberger") : raison == "deja-pris" ? "Quelqu'un d'autre a déjà pris la main." : "Le passage de main n'est plus d'actualité.";
                MajDistant(r.Donnees);
                return;
            }
            relais = true;
            relaisDepuis = DateTime.Now;
            relaisAvancee = null;
            prochainBattement = DateTime.Now.AddSeconds(10);
            prechargeImpossible = renoncementDit = false;
            pretAnnonce = -1;
            alerte = null;
            prochainSondage = DateTime.Now;
            var h = Json.Dico(r.Donnees, "hebergeur");
            Journal("[Appli] Tu prends la main : le monde arrive sur ce PC pendant que " + Json.Texte(h, "pseudo") + " héberge encore…");
            MajDistant(r.Donnees);
        }

        async void Precharger()
        {
            if (!relais || prechargeEnCours || jeton != null || liberationEnCours) return;
            if (prechargeImpossible) { DireRenoncement(); return; }
            var sync = synchro;
            long generation = Json.Nombre(distant, "generation");
            if (sync.EnvoiEnAttente) { RenoncerPrecharge("ce PC a hébergé sans finir d'envoyer le monde"); return; }
            if (generation > 0 && (sync.Local == null || sync.Local.Generation < generation))
            {
                prechargeEnCours = true;
                EnvoyerEtat();
                string refus = null;
                await ArreterAvance();
                try
                {
                    refus = await Task.Run(() =>
                    {
                        var fichiers = sync.Analyser();
                        // Des changements pas encore mis de côté le seront au démarrage, sous le verrou : on n'y touche pas ici.
                        if (sync.ChangementsLocaux(fichiers) && !sync.IgnorerChangements && SynchroServeur.AUnMonde(fichiers))
                            return "ce PC a des changements qui ne sont pas dans le cloud";
                        // Une récupération coupée ne laisse que des fichiers du cloud, pas des changements de ce PC.
                        sync.IgnorerChangements = true;
                        sync.SauverEtat();
                        sync.Recuperer(fichiers, sync.Telecharger(generation));
                        return null;
                    });
                }
                catch (Exception ex) { refus = ex.Message; }
                finally
                {
                    prechargeEnCours = false;
                    Progression(null, 0, 0);
                }
                if (sync != synchro) return;
                if (refus != null) { RenoncerPrecharge(refus); return; }
                Journal("[Appli] Monde récupéré en avance (génération " + generation + ").");
            }
            if (relais && sync.Local != null && sync.Local.Generation > pretAnnonce)
            {
                long pret = sync.Local.Generation;
                pretAnnonce = pret;
                // Pas arrivé (réseau) : redit au prochain sondage, sinon l'hébergeur attendrait pour rien.
                if (!await DireAuPasseur(new Dictionary<string, object> { { "pret", pret } }) && pretAnnonce == pret) pretAnnonce = -1;
            }
        }

        void RenoncerPrecharge(string raison)
        {
            prechargeImpossible = true;
            Journal("[Appli] Monde pas récupéré en avance (" + raison + ") : il arrivera au démarrage.");
            DireRenoncement();
        }

        async void DireRenoncement()
        {
            if (renoncementDit || renoncementEnCours) return;
            renoncementEnCours = true;
            try { renoncementDit = await DireAuPasseur(new Dictionary<string, object> { { "precharge", false } }); }
            finally { renoncementEnCours = false; }
        }

        async Task<bool> DireAuPasseur(Dictionary<string, object> champs)
        {
            if (!relais) return true;
            champs["machine"] = moi.Machine;
            champs["pseudo"] = PseudoIci;
            champs["maj"] = true;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/candidater", champs));
                if (relais) MajDistant(r.Donnees);
                return true;
            }
            catch (Exception ex)
            {
                Journal("[Appli] L'hébergeur n'a pas pu être prévenu (nouvel essai dans un moment) : " + ex.Message);
                return false;
            }
        }

        // Sans nouvelles pendant une minute, l'hébergeur garde son serveur allumé.
        async void Battement()
        {
            prochainBattement = DateTime.Now.AddSeconds(10);
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", PseudoIci }, { "maj", true }, { "battement", true } };
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/candidater", corps, null, null, 15000));
                if (relais) MajDistant(r.Donnees);
            }
            catch { }
        }

        async void Renoncer()
        {
            if (!relais) return;
            relais = false;
            OublierBox();
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/renoncer", new Dictionary<string, object> { { "machine", moi.Machine } }));
                MajDistant(r.Donnees);
            }
            catch { }
            Journal("[Appli] Prise de main annulée.");
            EnvoyerEtat();
        }

        void SurveillerVide(DateTime t)
        {
            bool vide = etat == Etat.EnLigne && jeton != null && !perdu && !passage && !transfert
                && !garderAllume && serveur != null && !serveur.HasExited && joueurs.Count == 0;
            if (!vide)
            {
                videDepuis = DateTime.MinValue;
                if (arretAutoA > 0)
                {
                    arretAutoA = 0;
                    if (joueurs.Count > 0) Journal("[Appli] " + string.Join(", ", joueurs) + " s'est connecté : arrêt automatique annulé, le serveur reste allumé.");
                    EnvoyerEtat();
                }
                return;
            }
            if (videDepuis == DateTime.MinValue) { videDepuis = t; return; }
            // Réglé pour rester allumé sur ce PC : videDepuis tourne quand même, la pré-génération du monde s'en sert.
            if (File.Exists(Ici.ResteAllume))
            {
                if (arretAutoA > 0) { arretAutoA = 0; EnvoyerEtat(); }
                return;
            }
            double reste = MinutesServeurVide * 60 - (t - videDepuis).TotalSeconds;
            if (reste > SecondesAvantArretAuto) return;
            if (arretAutoA == 0)
            {
                arretAutoA = Epoque() + (long)(reste * 1000);
                Journal("[Appli] Personne sur le serveur depuis " + (MinutesServeurVide - SecondesAvantArretAuto / 60)
                    + " minutes : il s'arrêtera tout seul dans " + (int)Math.Ceiling(reste / 60) + " minutes si personne ne vient.");
                EnvoyerEtat();
                AttirerAttention("Personne sur le serveur. Il s'arrête dans " + (int)Math.Ceiling(reste / 60) + " min. Clic droit ici pour le laisser allumé.");
            }
            if (reste > 0) return;
            videDepuis = DateTime.MinValue;
            arretAutoA = 0;
            Journal("[Appli] Personne sur le serveur depuis " + MinutesServeurVide + " minutes : arrêt automatique (le monde est enregistré puis envoyé au cloud).");
            arretAutoFait = true;
            raisonArret = "vide";
            var a = Arreter("Le serveur s'arrête tout seul, personne n'y jouait. Relance-le depuis Cloudex.");
        }

        void SuivrePreGeneration(DateTime t)
        {
            if (EstPalworld || serveur == null || serveur.HasExited) return;
            if (etat != Etat.EnLigne || jeton == null)
            {
                if (pregen == "en-cours") PauserPreGeneration("serveur plus en ligne ici");
                return;
            }
            if (pregen == null)
            {
                try { pregen = PreGeneration.Installe(Ici.Dossier) ? PreGeneration.Etat(Ici.Dossier) : "absente"; }
                catch (Exception ex)
                {
                    pregen = "absente";
                    Journal("[Appli] Pré-génération du monde pas lue : " + ex.Message);
                }
            }
            if (pregen == "absente" || pregen == "finie") return;
            if (pregenReponse != DateTime.MinValue && (t - pregenReponse).TotalSeconds > 20)
            {
                pregen = "absente";
                pregenReponse = DateTime.MinValue;
                GroupeProcessus.Prioriser(serveur);
                Journal("[Appli] Chunky ne répond pas : pas de pré-génération du monde pendant cet hébergement.");
                return;
            }
            bool occupe = joueurs.Count > 0 || perdu || passage || transfert || synchroEnCours;
            if (pregen == "en-cours")
            {
                if (occupe) PauserPreGeneration(joueurs.Count > 0 ? string.Join(", ", joueurs) + " sur le serveur" : "serveur occupé");
                return;
            }
            if (occupe || videDepuis == DateTime.MinValue || (t - videDepuis).TotalSeconds < 60) return;
            bool nouvelle = pregen == "a-lancer";
            try { if (nouvelle) PreGeneration.Photographier(Ici.Dossier); }
            catch (Exception ex)
            {
                pregen = "absente";
                Journal("[Appli] Pré-génération du monde pas lancée : " + ex.Message);
                return;
            }
            int rayon = PreGeneration.RayonDe(Ici.Dossier);
            foreach (var c in PreGeneration.Commandes(pregen, rayon)) EnvoyerCommande(c);
            pregen = "en-cours";
            pregenReponse = t;
            try { serveur.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch { }
            Journal(nouvelle
                ? "[Appli] Personne sur le serveur : pré-génération du monde (" + rayon + " blocs autour du centre), en pause dès que quelqu'un se connecte."
                : "[Appli] Personne sur le serveur : la pré-génération du monde reprend.");
        }

        void PauserPreGeneration(string raison)
        {
            if (pregen != "en-cours") return;
            pregen = "en-pause";
            if (serveur != null && !serveur.HasExited)
            {
                EnvoyerCommande("chunky pause");
                GroupeProcessus.Prioriser(serveur);
            }
            Journal("[Appli] Pré-génération du monde en pause (" + raison + ").");
        }

        void FinirPreGeneration()
        {
            pregen = "finie";
            try { PreGeneration.NoterFin(Ici.Dossier); }
            catch (Exception ex) { Journal("[Appli] Fin de la pré-génération pas notée : " + ex.Message); }
            if (serveur != null && !serveur.HasExited) GroupeProcessus.Prioriser(serveur);
            Journal("[Appli] Pré-génération du monde terminée : plus de terrain à générer pendant le jeu à moins de " + PreGeneration.RayonDe(Ici.Dossier) + " blocs du centre.");
        }

        void LaisserTourner()
        {
            if (arretAutoA == 0) return;
            arretAutoA = 0;
            videDepuis = DateTime.Now;
            Journal("[Appli] Arrêt automatique repoussé : le serveur reste allumé (" + MinutesServeurVide + " minutes de plus s'il reste vide).");
            EnvoyerEtat();
        }

        // « coupable » : arrêt demandé par l'hôte, qui coupe un lancement pas prêt ; jamais les arrêts automatiques.
        async Task Arreter(string messageExpulsion, bool coupable = false)
        {
            var p = serveur;
            if (p == null || p.HasExited) return;
            if (coupable && CouperLancement(p)) return;
            if (raisonArret == null) raisonArret = transfert ? "passage" : "arret";
            if (coupable && messageExpulsion == null && etat == Etat.EnLigne && joueurs.Count > 0) messageExpulsion = MotifPourJoueurs();
            Journal("[Appli] Arrêt du serveur…");
            ChangerEtat(Etat.Arret, "Enregistrement du monde et arrêt…");
            if (EstPalworld)
            {
                await ArreterPalworld(p, messageExpulsion);
                return;
            }
            if (messageExpulsion != null)
            {
                try { entreeServeur.WriteLine("kick @a " + messageExpulsion); }
                catch { }
            }
            try { entreeServeur.WriteLine("stop"); }
            catch { }
            bool fini = await Task.Run(() => p.WaitForExit(120000));
            if (!fini)
            {
                Journal("[Appli] Le serveur ne répond plus, arrêt forcé.");
                try { p.Kill(); }
                catch { }
            }
        }

        // Paper ne lit « stop » qu'à la fin de son chargement : on le coupe et on remet ce qu'il a écrit. Jamais si un joueur
        // est entré.
        bool lancementCoupe;

        bool CouperLancement(Process p)
        {
            var local = synchro != null ? synchro.Local : null;
            if (etat != Etat.Demarrage || aEteEnLigne || jeton == null || perdu || joueurs.Count > 0 || activite
                || (premierEnvoi != null && !premierEnvoi.IsCompleted) || local == null || !SynchroServeur.AUnMonde(local.Fichiers)) return false;
            lancementCoupe = true;
            // Noté avant de tuer le serveur : même si l'appli se ferme avant la remise, rien n'est envoyé.
            synchro.EnvoiEnAttente = false;
            synchro.IgnorerChangements = true;
            synchro.SauverEtat();
            Journal("[Appli] Arrêt avant la fin du lancement : serveur coupé tout de suite, rien à enregistrer.");
            ChangerEtat(Etat.Arret, "Arrêt du lancement…");
            try { p.Kill(); }
            catch { }
            return true;
        }

        async Task<bool> RemettreCommeAvant()
        {
            var sync = synchro;
            var local = sync.Local;
            ChangerEtat(Etat.Arret, "Remise du monde comme avant le lancement…");
            try
            {
                int remis = await Task.Run(() =>
                {
                    var fichiers = sync.Analyser();
                    if (!sync.ChangementsLocaux(fichiers)) return 0;
                    int n = fichiers.Count(e => { Fichier f; return !local.Fichiers.TryGetValue(e.Key, out f) || f.H != e.Value.H; })
                        + local.Fichiers.Keys.Count(k => !fichiers.ContainsKey(k));
                    sync.Recuperer(fichiers, local);
                    return n;
                });
                Journal("[Appli] Monde remis comme avant le lancement (" + remis + " fichier" + (remis > 1 ? "s" : "") + " repris du cloud) : rien n'est envoyé.");
                return true;
            }
            catch (Exception ex)
            {
                Journal("[Appli] Monde pas remis comme avant le lancement (" + ex.Message + ") : rien n'est envoyé, le prochain démarrage reprendra le monde du cloud.");
                return false;
            }
            finally { Progression(null, 0, 0); }
        }

        void LancerGarde(Process jeu)
        {
            try
            {
                var infos = new ProcessStartInfo(Chemins.Java, Logiciels.ArgumentsGardeSeule(port))
                {
                    WorkingDirectory = Ici.Dossier, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
                };
                PluginCloudex.Variables(infos, actuel);
                var g = new Process { StartInfo = infos };
                g.OutputDataReceived += (o, a) => { if (a.Data != null) LigneServeur(a.Data); };
                g.Start();
                GroupeProcessus.Rattacher(g);
                g.BeginOutputReadLine();
                jeu.Exited += (o, a) => { try { g.Kill(); } catch { } };
                if (jeu.HasExited) g.Kill();
            }
            catch (Exception ex) { Journal("[Appli] Garde à l'entrée pas lancée : " + ex.Message); }
        }

        async void FinServeur(Process p)
        {
            if (p != serveur) return;
            finServeurEnCours = true;
            try { await FinServeur2(p); }
            finally { finServeurEnCours = false; }
            if (retourApres != null) await RevenirPuisRelancer();
        }

        void FinirAnnulationConsoles()
        {
            try { if (!EstPalworld && Consoles.FinirAnnulation(Ici.Dossier)) Journal("[Appli] MCXboxBroadcast retiré du serveur."); }
            catch (Exception ex) { Journal("[Appli] MCXboxBroadcast pas encore retiré (nouvel essai au prochain lancement) : " + ex.Message); }
        }

        async Task FinServeur2(Process p)
        {
            bool prevu = etat == Etat.Arret;
            int code = 0;
            try { code = p.ExitCode; }
            catch { }
            if (!prevu) raisonArret = "plantage";
            garderAllume = false;
            serveur = null;
            entreeServeur = null;
            if (attenteSauvegarde != null) attenteSauvegarde.TrySetResult(false);   // l'envoi final attendrait cet envoi-là
            NoterBoxOuverte();
            FermerDirect();
            directEtat = "";
            directPrevu = false;
            directEtape = null;
            diagnostiquerAdresse = null;
            EmpecherVeille(false);
            var presents = joueurs.ToArray();
            joueurs.Clear();
            bedrockHote = bedrockPort = null;
            adresseEtat = "";
            souciAdresse = null;
            Journal(prevu ? "[Appli] Serveur arrêté." : "[Appli] Le serveur s'est arrêté tout seul (code " + code + ").");
            if (!prevu && Plantage.EstUn(code, Ici.Dossier, debutServeur)) Plantage.Serveur(presents);
            Plantage.Jeu(null);
            if (!prevu && !aEteEnLigne && demarrageRapide != null)
                DemarrageRapide.NoterEchec(demarrageRapide, "arrêté avant d'être prêt (code " + code + ")");
            demarrageRapide = null;   // sinon l'échec d'un serveur Palworld lancé ensuite serait noté contre ce Paper

            string fin = !prevu ? "Le serveur s'est arrêté tout seul. Regarde la console."
                : arretAutoFait ? "Arrêté tout seul, personne n'y jouait depuis " + MinutesServeurVide + " minutes."
                : "Serveur arrêté.";
            arretAutoFait = false;
            apiPalworld = null;
            if (mesurePalworld != null)
            {
                string bilan = mesurePalworld.Bilan();
                if (bilan != null) Journal("[Appli] " + bilan);
                mesurePalworld = null;
            }
            bool coupe = lancementCoupe;
            lancementCoupe = false;
            bool consolesAnnulees = !EstPalworld && File.Exists(Path.Combine(Ici.Dossier, Consoles.Annule));
            if (coupe && jeton != null && !perdu)
            {
                await RemettreCommeAvant();
                await Liberer(false);
                transfert = passage = false;
                ChangerEtat(Etat.Arrete, "Lancement arrêté. Rien n'a changé.");
                if (consolesAnnulees)   // le monde remis est celui d'avant l'annulation
                {
                    string rate = extinction ? "le PC s'éteint" : await RetirerConsoles();
                    if (rate != null) Journal("[Appli] MCXboxBroadcast est resté dans le serveur (" + rate + "). « Annuler », dans « Ouvrir aux consoles », le retire.");
                }
                if (extinction) FermerPourExtinction();
                else if (fermetureDemandee || fermerApresPassage || options.FermerApres) Close();
                return;
            }
            if (EstPalworld && jeton != null && !perdu && !Palworld.SavesEntiers(Ici.Dossier))
            {
                // Un .sav tronqué ne doit jamais remplacer le monde du cloud.
                alerte = "Le serveur Palworld s'est arrêté pendant qu'il écrivait le monde. Rien n'est envoyé au cloud, qui garde le dernier envoi. Le monde de ce PC est gardé dans « sauvegardes », et le serveur dédié a les siennes dans son dossier backup.";
                Journal("[Appli] " + alerte);
                await MettreDeCote(true);
                await Liberer(false);
                transfert = passage = false;
                ChangerEtat(Etat.Arrete, alerte);
                if (extinction) FermerPourExtinction();
                else if (fermetureDemandee || fermerApresPassage || options.FermerApres) Close();
                return;
            }
            if (consolesAnnulees) FinirAnnulationConsoles();
            if (jeton != null && !perdu)
            {
                bool passer = transfert;
                ChangerEtat(Etat.Envoi, "Envoi du monde vers le cloud…");
                if (await EnvoyerFinal())
                {
                    var c = Json.Dico(Json.Dico(Hebergeur(), "passage"), "candidat");
                    Journal("[Appli] Monde envoyé au cloud (génération " + synchro.Local.Generation + ").");
                    await Liberer(passer);
                    fin += passer && c != null ? " Monde envoyé : " + Json.Texte(c, "pseudo") + " prend la main." : " Monde envoyé au cloud.";
                }
                else if (!perdu)
                {
                    envoiRate = true;
                    passerApresEnvoi = passer;
                    prochainEssaiEnvoi = DateTime.Now.AddMinutes(2);
                    fin = "Le monde n'a pas pu être envoyé au cloud. Laisse l'appli ouverte, elle réessaie toute seule.";
                }
            }
            transfert = passage = false;
            if (perdu)
            {
                await MettreDeCote(aEteEnLigne);
                ChangerEtat(Etat.Arrete, alerte ?? "Serveur arrêté, quelqu'un d'autre l'a repris.");
            }
            else
            {
                if (aEteEnLigne) Place.NoterHeberge(Ici);
                MajDerniereSauvegarde();
                ChangerEtat(Etat.Arrete, fin);
            }
            if (extinction) { FermerPourExtinction(); return; }
            cacheJavaVu = null;
            if ((fermetureDemandee || fermerApresPassage || options.FermerApres) && !envoiRate) Close();
        }

        async void CacheJavaEnAttente()
        {
            if (cacheJavaEnCours || actuel == null || EstPalworld || synchro == null || etat != Etat.Arrete || jeton != null || relais || apercu
                || majEnCours || synchroEnCours || liberationEnCours || creationEnCours || fermetureDemandee || finServeurEnCours || (avance != null && !avance.IsCompleted)
                || (allegement != null && !allegement.IsCompleted) || ConfianceAFaire()) return;
            string dossier = Ici.Dossier, aot = DossierAot, jvm = ReglagesJvm(), cle;
            try { cle = dossier + "|" + jvm + "|" + File.GetLastWriteTimeUtc(Path.Combine(dossier, "server.jar")).Ticks + "|" + Directory.GetLastWriteTimeUtc(Paper.Reserve).Ticks; }
            catch { return; }
            if (cle == cacheJavaVu || MemoireLibreGo() < MemoireJavaGo() + 1 || JeuOuvert.Maintenant()) return;
            cacheJavaEnCours = true;
            var annul = annulCacheJava = new CancellationTokenSource();
            try
            {
                string note = await Task.Factory.StartNew(() =>
                {
                    Thread.CurrentThread.Priority = ThreadPriority.Lowest;
                    bool occupe;
                    string prochain = ProchainPaper.Preparer(dossier, aot, Chemins.Java, jvm, annul.Token, out occupe);
                    if (occupe) return prochain;
                    var l = DemarrageRapide.Preparer(dossier, aot, Chemins.Java, jvm);
                    if (l == null || l.Configuration == null) return null;
                    if (!DemarrageRapide.DejaHeberges(dossier, aot))
                    {
                        Program.JournalFichier("[Appli] Démarrage rapide de Paper : cache fait après le prochain hébergement sur ce PC.");
                        return null;
                    }
                    // Avant l'enregistrement : le cache retient la date des jars.
                    long gagnes = Allegement.Jumeler(dossier, Directory.GetDirectories(Chemins.Serveurs).Where(d => !string.Equals(d, dossier, StringComparison.OrdinalIgnoreCase)));
                    if (gagnes > 0) Program.JournalFichier("[Appli] Jars de Paper partagés avec un autre serveur de ce PC : " + (gagnes >> 20) + " Mo de moins.");
                    Program.JournalFichier("[Appli] Démarrage rapide de Paper : cache en préparation (environ une minute, une fois par version de Paper).");
                    return DemarrageRapide.Entrainer(dossier, Chemins.Java, jvm, l, annul.Token)
                        ?? DemarrageRapide.Fabriquer(dossier, Chemins.Java, jvm, l, annul.Token);
                }, TaskCreationOptions.LongRunning);
                if (note != null) Journal("[Appli] " + char.ToUpper(note[0]) + note.Substring(1) + ".");
                else cacheJavaVu = cle;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                cacheJavaVu = cle;
                Journal("[Appli] Cache de démarrage rapide pas fabriqué : " + ex.Message);
            }
            finally { cacheJavaEnCours = false; }
        }

        void ArreterCacheJava()
        {
            if (cacheJavaEnCours && annulCacheJava != null) annulCacheJava.Cancel();
        }

        async Task<bool> SauvegardeLocale(string prefixe)
        {
            ChangerEtat(etat, "Sauvegarde du monde sur ce PC…");
            bool faite = false;
            try
            {
                await Task.Run(() => SauvegarderMonde(prefixe));
                faite = true;
                Journal("[Appli] Monde sauvegardé sur ce PC.");
            }
            catch (Exception ex) { Journal("[Appli] La sauvegarde locale du monde a échoué : " + ex.Message); }
            MajDerniereSauvegarde();
            return faite;
        }

        PointSauvegarde SauvegarderMonde(string prefixe, Dictionary<string, Fichier> fichiers = null)
        {
            if (fichiers == null) fichiers = synchro.Analyser();
            var racines = new[] { "server.properties", "ops.json", "whitelist.json", "banned-players.json", "banned-ips.json", "usercache.json" };
            bool pal = EstPalworld, liste = !pal && fichiers.ContainsKey(ListeMods.Fichier);
            var choisis = fichiers.Where(e => pal || (liste && MondeMinecraft.DuLogiciel(e.Key)) || MondeMinecraft.Dossiers.Any(d => e.Key.StartsWith(d, StringComparison.OrdinalIgnoreCase))
                    || racines.Contains(e.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
            if (!SynchroServeur.AUnMonde(choisis)) throw new Exception("pas de monde dans le dossier du serveur");
            var local = synchro.Local;
            long generation = local != null && !synchro.ChangementsLocaux(fichiers) ? local.Generation : 0;
            return SauvegardesLocales.Creer(Ici.Sauvegardes, prefixe, Ici.Dossier, choisis, generation, PseudoIci, JournalUi);
        }

        // Extinction de Windows : on répond « pas encore » à WM_QUERYENDSESSION le temps d'arrêter et d'envoyer le monde.
        // « Arrêter quand même » passe par OnFormClosing (ArretUrgence).
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool ShutdownBlockReasonCreate(IntPtr fenetre, string raison);
        [DllImport("user32.dll")]
        static extern bool ShutdownBlockReasonDestroy(IntPtr fenetre);
        const int WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16;
        bool extinction;
        bool finServeurEnCours;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_QUERYENDSESSION) finDeSession = (m.LParam.ToInt64() & ENDSESSION_LOGOFF) != 0;
            if (m.Msg == WM_QUERYENDSESSION && RetenirExtinction((m.LParam.ToInt64() & ENDSESSION_LOGOFF) != 0))
            {
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_ENDSESSION && m.WParam != IntPtr.Zero) Plantage.Fermer();   // Windows peut tuer l'appli juste après
            if (m.Msg == WM_ENDSESSION && extinction)
            {
                if (m.WParam != IntPtr.Zero)
                {
                    // « Arrêter quand même » : Windows Forms ne lève pas FormClosing pour ce message, et le
                    // serveur mourrait avec l'appli (GroupeProcessus) : on le laisse enregistrer d'abord.
                    Journal("[Appli] Extinction forcée : monde enregistré sur ce PC, envoyé au prochain lancement.");
                    ArretUrgence();
                }
                else
                {
                    extinction = fermetureDemandee = false;
                    ExtinctionAnnulee();
                    ShutdownBlockReasonDestroy(Handle);
                    EnvoyerEtat();
                }
            }
            if (m.Msg == WM_POWERBROADCAST && !apercu)
            {
                if (m.WParam.ToInt64() == PBT_APMSUSPEND) MiseEnVeille();
                else if (m.WParam.ToInt64() == PBT_APMRESUMEAUTOMATIC) FinDeVeille();
            }
            base.WndProc(ref m);
        }

        bool RetenirExtinction(bool session)
        {
            if (apercu || fermetureForcee) return false;
            if (extinction) return true;
            // Les autres envois (nouvel essai, rattrapage) laissent Windows s'éteindre : le monde reste sur
            // ce PC, rattrapé au lancement.
            if (serveur == null && !finServeurEnCours) return false;
            extinction = true;
            fermetureDemandee = true;
            if (raisonArret == null) raisonArret = session ? "session" : "extinction";
            MontrerExtinction();
            ShutdownBlockReasonCreate(Handle, "Cloudex enregistre le monde et l'envoie au cloud. L'ordinateur s'éteint tout seul juste après.");
            Journal("[Appli] Windows s'éteint : arrêt du serveur et envoi du monde au cloud d'abord.");
            if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
            else EnvoyerEtat();
            return true;
        }

        void FermerPourExtinction()
        {
            try { ShutdownBlockReasonDestroy(Handle); }
            catch { }
            fermetureForcee = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool occupe = Occupe;
            if (occupe && !apercu && !fermetureForcee)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
                {
                    ArretUrgence();
                    base.OnFormClosing(e);
                    return;
                }
                e.Cancel = true;
                if (e.CloseReason == CloseReason.UserClosing && !fermetureDemandee && !options.Test)
                {
                    // Le serveur va redémarrer sur une sauvegarde : fenêtre rangée, il continue.
                    if (retourApres == null && (etat == Etat.Arret || etat == Etat.Envoi || reglagesEnCours || retourEnCours)) fermetureDemandee = !ResteEnSommeil;
                    RangerPresDeLHorloge();
                    return;
                }
                if (etat == Etat.Arret || etat == Etat.Envoi || reglagesEnCours || retourEnCours) { fermetureDemandee = true; EnvoyerEtat(); return; }
                int autres = joueurs.Count(n => !string.Equals(n, PseudoIci, StringComparison.OrdinalIgnoreCase));
                if (pageprete)
                    Poster(new Dictionary<string, object>
                    {
                        { "type", "fermeture" }, { "etat", NomsEtats[(int)etat] }, { "autres", autres },
                        { "envoiRate", envoiRate }, { "relais", relais }, { "plugins", majPluginsEnCours }
                    });
                else if (MessageBox.Show(this, "Le serveur tourne encore. L'arrêter proprement puis fermer ?", "Fermer",
                             MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    fermetureDemandee = true;
                    var t = Arreter(null, true);
                }
                return;
            }
            if (!occupe && !rangee && e.CloseReason == CloseReason.UserClosing && !fermetureForcee && !fermetureDemandee && !fermerApresPassage && ResteEnSommeil)
            {
                e.Cancel = true;
                RangerPresDeLHorloge();
                return;
            }
            if (etat == Etat.Synchro && jeton != null)
            {
                string j = jeton;
                jeton = null;
                try { Nuage.Appeler("POST", "/liberer", new Dictionary<string, object> { { "jeton", j } }, null, null, 5000); }
                catch { }
            }
            if (relais)
            {
                try { Nuage.Appeler("POST", "/renoncer", new Dictionary<string, object> { { "machine", moi.Machine } }, null, null, 5000); }
                catch { }
            }
            Box.Ouverture ouvert = directOuverture;
            directOuverture = null;
            if (ouvert != null) try { Task.Run(() => ConnexionDirecte.Fermer(ouvert)).Wait(3000); } catch (AggregateException) { }
            base.OnFormClosing(e);
        }

        // Aussi appelée sur le fil qui plante : le monde est enregistré ici, envoyé au cloud au lancement suivant.
        void ArretUrgence()
        {
            try
            {
                if (serveur != null && !serveur.HasExited && EstPalworld && apiPalworld != null)
                {
                    apiPalworld.Envoyer("save", null, 10000);
                    apiPalworld.Envoyer("shutdown", new Dictionary<string, object> { { "waittime", 1 }, { "message", "Le PC de l'hôte s'éteint." } }, 5000);
                    serveur.WaitForExit(20000);
                }
                else if (serveur != null && !serveur.HasExited)
                {
                    entreeServeur.WriteLine("save-on");   // un envoi en jeu l'a peut-être coupé
                    entreeServeur.WriteLine("stop");
                    serveur.WaitForExit(25000);
                }
            }
            catch { }
        }

        async void VerifierMaj()
        {
            prochaineMaj = DateTime.Now.AddMinutes(30);
            if (majEnCours || creationEnCours || packEnCours || reparationEnCours || etat != Etat.Arrete || jeton != null || relais || apercu) return;
            // Le code tapé choisit le cloud : l'appli elle-même ne doit pas en venir, sinon un code
            // envoyé par un inconnu suffirait à lancer son programme sur ce PC (voir Versions.cs).
            bool github = Versions.Suivies;
            if (!github && !Versions.ParLeCloud) return;
            if (arretInstallation != null || entreeEnCours || arretDomaine != null || majCloudEnCours) return;
            majEnCours = true;
            bool relancee = false;
            try
            {
                var donnees = await Task.Run(() =>
                {
                    if (github) return Versions.Derniere();
                    var r = Nuage.Appeler("GET", "/appli", null, "appli");
                    return r.Ok ? r.Donnees : null;
                });
                long version = donnees == null ? 0 : Json.Nombre(donnees, "version"), ici = MajAppli.VersionLocale();
                // Cloudex.zip de GitHub dézippé par-dessus une appli que le Worker sert : son numéro est une
                // date, bien au-dessus de ceux du Worker (1, 2, 3…), qui ne passeraient plus jamais.
                if (!github && ici > 100000000000) ici = 0;
                if (version <= ici) return;
                Journal("[Appli] Mise à jour de l'appli (version " + version + ")…");
                EnvoyerEtat();
                bool redemarrer = await Task.Run(() => MajAppli.Appliquer(donnees, (t, f, n) => Ui(() => Progression(t, f, n))));
                bool aReprendre = lienEnCours && lienAjoute != null, endormie = rangee && lienOnglet == null && ResteEnSommeil && !aReprendre;
                if (redemarrer && rangee && lienOnglet == null && !endormie && !aReprendre)
                {
                    Journal("[Appli] Mise à jour installée, fenêtre fermée : Cloudex se ferme.");
                    relancee = true;
                    fermetureForcee = true;
                    Close();
                    return;
                }
                if (redemarrer)
                {
                    Journal("[Appli] Mise à jour installée : redémarrage de l'appli.");
                    var args = LienCloudex.Recus.Skip(1).Where(a => a != "--redemarrage" && a != "--rangee" && !Groupes.Passage(a) && !(endormie && LienCloudex.Lire(a) != null))
                        .Where(a => !LienCloudex.SansFenetre(a) || (!rangee && relierVers != null))
                        .Where(a => !aReprendre || LienCloudex.Lire(a) == null).Concat(aReprendre ? new[] { lienAjoute } : new string[0])
                        .Concat(rangee && lienOnglet != null && !aReprendre ? new[] { relierVers == null ? Regex.Replace(lienOnglet, "relier/", "fond/", RegexOptions.IgnoreCase) : lienOnglet } : new string[0])
                        .Concat(endormie ? new[] { "--rangee", "--redemarrage" } : new[] { "--redemarrage" });
                    // L'exe du nouveau nom s'il est là : c'est par ici que l'ancien nom passe au nouveau.
                    Process.Start(File.Exists(Chemins.Exe) ? Chemins.Exe : Application.ExecutablePath, Program.Arguments(args));
                    relancee = relanceMaj = true;
                    fermetureForcee = true;
                    Close();
                    return;
                }
                Journal("[Appli] Mise à jour installée.");
                if (surSite || vue == null) return;
                pageprete = false;
                vue.Reload();
            }
            catch (AccesRefuseException ex) { Groupes.CodeAppliRefuse(); Journal("[Appli] Mise à jour impossible pour l'instant : " + ex.Message); }
            catch (Exception ex) { Journal("[Appli] Mise à jour impossible pour l'instant : " + ex.Message); }
            finally
            {
                majEnCours = false;
                Progression(null, 0, 0);
                if (!relancee) EnvoyerEtat();
            }
        }

        DateTime prochaineMajCloud = DateTime.MinValue;
        bool majCloudEnCours, reconnexionProposee;
        bool cloudExpire;

        // Les Workers ne sont envoyés que si personne n'héberge à ce moment-là.
        async void MettreCloudAJour(bool connecter = false)
        {
            if (majCloudEnCours || majEnCours || creationEnCours || etat != Etat.Arrete || jeton != null || relais || apercu || arretDomaine != null || arretInstallation != null
                || !EstAdmin || !Installation.CloudEnRetard(Instance.Cloud))
            {
                // Pas un essai : l'échéance ne bouge pas (l'appli se met à jour dans le même tic, ou /etat n'est pas lu).
                if (connecter) reconnexionProposee = false;
                return;
            }
            prochaineMajCloud = DateTime.Now.AddMinutes(30);
            majCloudEnCours = true;
            string refus = null;
            string cloud = Connexion.Url, sous = Connexion.Installation;
            bool expiree = false;
            try
            {
                if (connecter)
                    using (var arret = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
                        await Task.Run(() => CompteCloudflare.Connecter(OuvrirCloudflare, arret.Token));
                expiree = !CompteCloudflare.Relie;
                if (!expiree && await Task.Run(() => Installation.QuelquunHeberge())) prochaineMajCloud = DateTime.Now.AddMinutes(5);
                else if (!expiree)
                {
                    Journal("[Appli] Mise à jour de ton cloud…");
                    await Task.Run(() => Installation.MettreAJour(sous));
                    if (Connexion.Url == cloud) Instance.Cloud = Installation.Marque;
                    Journal("[Appli] Ton cloud est à jour.");
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                expiree = !CompteCloudflare.Relie;
                if (connecter) refus = ex.Message;
                if (!expiree || connecter) Journal("[Appli] Ton cloud n'a pas pu être mis à jour : " + ex.Message);
            }
            finally { majCloudEnCours = false; }
            if (cloudExpire != expiree) { cloudExpire = expiree; EnvoyerEtat(); }
            if (!expiree || surSite || (reconnexionProposee && refus == null)) return;   // site affiché : sa page le demande
            reconnexionProposee = true;
            Poster(new Dictionary<string, object> { { "type", "cloudEnRetard" }, { "refus", refus } });
        }

        DateTime prochainStockage = DateTime.MinValue;
        bool reconnexionEnCours;

        bool StockageVisible { get { return !apercu && Connexion.Installation != null && EstAdmin; } }

        void PosterStockage(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "stockage" }, { cle, valeur } });
        }

        async void SurveillerStockage()
        {
            prochainStockage = DateTime.Now.AddHours(6);
            try
            {
                bool avertir = await Task.Run(() => Stockage.DoitAvertir(Stockage.LireOctets(), Path.Combine(Chemins.AppGroupe, "stockage-averti.txt")));
                if (avertir)
                {
                    Journal("[Appli] Les 10 Go gratuits de Cloudflare sont atteints.");
                    Bulle("Ton stockage Cloudflare a atteint ses 10 Go gratuits. Tu peux libérer de la place dans Mon compte, Stockage.");
                }
            }
            catch (Exception) { return; }
            EnvoyerEtat();
            if (Connexion.Installation == null || arretSite != null) return;
            string cloud = Connexion.Url;
            try
            {
                string origine = await Task.Run(() => AdresseSite.Verifier());
                if (origine == null || Connexion.Url != cloud) return;
                Journal("[Appli] Le site n'est plus branché sur ton domaine : il revient à " + origine + ".");
                Instance.ChangerSite(origine);
                EnvoyerEtat();
            }
            catch (Exception ex) { Journal("[Appli] Adresse du site pas vérifiée : " + ex.Message); }
        }

        async void OuvrirStockage()
        {
            if (!StockageVisible) return;
            string cloud = Connexion.Url;
            LireDisque();
            LireServeurs();
            try
            {
                var compteurs = await Task.Run(() => Stockage.Compteurs());
                if (Connexion.Url != cloud) return;
                PosterStockage("cloudflare", compteurs);
                EnvoyerEtat();
            }
            catch (Exception ex)
            {
                PosterStockage("cloudflare", new Dictionary<string, object> { { "erreur", CompteCloudflare.Relie ? ex.Message : null } });
            }
        }

        async void LireServeurs()
        {
            try { PosterStockage("serveurs", await Task.Run(() => Stockage.Serveurs())); }
            catch (Exception ex) { PosterStockage("erreurServeurs", RaisonAdmin(ex)); }
        }

        async void LireDisque()
        {
            try { PosterStockage("pc", await Task.Run(() => Stockage.Disque())); }
            catch (Exception ex) { Journal("[Appli] Place sur ce PC illisible : " + ex.Message); }
        }

        async void ReconnecterStockage()
        {
            if (!StockageVisible || reconnexionEnCours) return;
            string erreur = await ReconnecterCloudflare();
            if (erreur == null) OuvrirStockage();
            else PosterStockage("cloudflare", new Dictionary<string, object> { { "erreur", erreur }, { "reconnecter", !CompteCloudflare.Relie } });
        }

        async Task<string> ReconnecterCloudflare()
        {
            reconnexionEnCours = true;
            string sous = Connexion.Installation, erreur = null;
            try
            {
                using (var arret = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
                    await Task.Run(() => { CompteCloudflare.Connecter(OuvrirCloudflare, arret.Token); Installation.RetrouverCompte(sous); });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { erreur = ex.Message; }
            reconnexionEnCours = false;
            EnvoyerEtat();
            return erreur;
        }

        bool CacheLibre { get { return etat == Etat.Arrete && jeton == null && !majEnCours && !creationEnCours && !synchroEnCours && !prechargeEnCours && !packEnCours && !liberationEnCours; } }

        async void ViderCache()
        {
            if (!StockageVisible) return;
            if (CacheLibre) await Task.Run(() => Stockage.ViderCache());
            else Journal("[Appli] Cache pas vidé : l'appli s'en sert, réessaie dans un moment.");
            LireDisque();
        }

        // Le Worker range l'adresse de lui-même à /liberer.
        void FermerDirect()
        {
            Box.Ouverture o25565 = direct25565;
            direct25565 = null;
            if (o25565 != null) Task.Run(() => ConnexionDirecte.Fermer(o25565));
            FermerBedrockDirect();
            Box.Ouverture o = directOuverture;
            if (o == null) return;
            directOuverture = null;
            Task.Run(() => ConnexionDirecte.Fermer(o));
        }

        void FermerBedrockDirect()
        {
            Box.Ouverture[] ob = directBedrock;
            directBedrock = null;
            directBedrockVerifie = false;
            if (ob != null) foreach (var x in ob) { var y = x; Task.Run(() => ConnexionDirecte.Fermer(y)); }
        }

        bool DirectPropose()
        {
            if (Mode() != "libre" || !AvecAdresse || parefeuRefuse) return false;
            bool pal = EstPalworld;
            bool? connu = pal ? parefeuPal : parefeuJava;
            if (connu == null)
            {
                // Lu une fois en arrière-plan (objet COM du pare-feu) : l'état suivant en tiendra compte.
                if (pal) parefeuPal = true; else parefeuJava = true;
                Task.Run(() => { bool o = ConnexionDirecte.ParefeuPret(pal); Ui(() => { if (pal) parefeuPal = o; else parefeuJava = o; if (!o) EnvoyerEtat(); }); });
                return false;
            }
            // Exception de l'antivirus pas encore posée : le même accord de Windows la pose.
            return connu == false || !File.Exists(Corrections.Fait);
        }

        void DemarrerAvecAccord()
        {
            if (reglageDirectEnCours) return;
            reglageDirectEnCours = true;
            directEtape = "windows";
            directEtat = "essai";
            directRaison = null;
            EnvoyerEtat();
            bool pal = EstPalworld;
            Task.Run(() =>
            {
                string erreur = ConnexionDirecte.OuvrirParefeu();
                bool ouvert = erreur == null && ConnexionDirecte.ParefeuPret(pal);
                Ui(() =>
                {
                    reglageDirectEnCours = false;
                    if (pal) parefeuPal = ouvert; else parefeuJava = ouvert;
                    // Les règles de tous les jeux sont posées ensemble : l'autre est relu au besoin.
                    if (ouvert) { if (pal) parefeuJava = null; else parefeuPal = null; }
                    if (!ouvert)
                    {
                        parefeuRefuse = true;
                        directEtat = "bloque";
                        directRaison = "parefeu";
                        Journal("[Appli] Connexion directe : " + (erreur ?? "Windows n'a pas ajouté la règle."));
                    }
                    else directEtat = "";
                    Demarrer();
                    // box non nul : l'essai de la box tourne encore et lancera après.
                    if (!demarrageEnCours && etat == Etat.Arrete && box == null) directEtape = null;
                    EnvoyerEtat();
                });
            });
        }

        void ReglerParefeuDirect()
        {
            if (reglageDirectEnCours) return;
            reglageDirectEnCours = true;
            EnvoyerEtat();
            Task.Run(() =>
            {
                string erreur = ConnexionDirecte.OuvrirParefeu();
                Ui(() =>
                {
                    reglageDirectEnCours = false;
                    if (erreur != null) { alerte = erreur; Journal("[Appli] Connexion directe : " + erreur); }
                    else
                    {
                        Journal("[Appli] Windows laisse entrer les joueurs.");
                        parefeuJava = parefeuPal = null;
                    }
                    EnvoyerEtat();
                });
            });
        }

        // bedrock : adresse Warden lue dans le journal de Geyser (serveur sans port Bedrock).
        // bedrockIntegre : Geyser répond aussi sur le port Bedrock du serveur, à la même adresse que Java.
        void SynchroDns(string code, string bedrock = null, string console = null, bool bedrockIntegre = false)
        {
            try
            {
                var corps = new Dictionary<string, object>();
                if (bedrock != null) corps["bedrock"] = bedrock;
                if (bedrockIntegre) corps["bedrockIntegre"] = true;
                if (console != null) corps["console"] = console;
                var r = Nuage.Appeler("POST", "/dns", corps, null, null, 30000, code);
                string erreur = Json.Texte(r.Donnees, "erreur");
                bool note = Json.Vrai(r.Donnees, "bedrockNote") || Json.Vrai(r.Donnees, "consoleNote");
                if (Json.Vrai(r.Donnees, "bedrockNote")) JournalUi("[Appli] Adresse Bedrock " + bedrock + " notée dans le cloud : tous les joueurs la voient.");
                if (Json.Vrai(r.Donnees, "consoleNote")) JournalUi("[Appli] Compte console " + console + " noté dans le cloud : tous les joueurs le voient.");
                if (note || Json.Vrai(r.Donnees, "ok")) Ui(() => { var t = RafraichirInfos(); });
                if (Json.Vrai(r.Donnees, "ok"))
                {
                    if (Json.Nombre(r.Donnees, "ecrites") > 0)
                        JournalUi("[Appli] Adresse " + Json.Texte(Json.Dico(r.Donnees, "adresses"), "java") + " mise à jour : elle marchera partout d'ici quelques minutes.");
                }
                else if (erreur == "dns-pris")
                    JournalUi("[Appli] L'adresse " + Json.Texte(r.Donnees, "nom") + " est prise par une autre entrée DNS : préviens l'admin.");
                else if (erreur == "synchro" || erreur == "jeton-dns")
                    JournalUi("[Appli] Adresse du serveur pas mise à jour pour l'instant (" + (Json.Texte(r.Donnees, "detail") ?? erreur) + ").");
            }
            catch { }
        }
    }
}
