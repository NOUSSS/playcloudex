// Appli « Cloudex » (« Serveur Minecraft » jusqu'à la version 16, « Serveurs de jeu » jusqu'à
// la 29) : Survie Lagon et les autres serveurs du groupe, Minecraft ou Sons of the Forest.
// Chaque serveur est partagé : chacun peut l'héberger sur son PC, un seul à la fois. On y
// accède avec son code d'accès ; l'appli garde la liste des serveurs dont on a le code
// (voir Serveurs.cs). Le Worker « survie-gifi » (Cloudflare) sait qui héberge ; le monde
// voyage par R2 (voir Nuage.cs).
// L'appli lance le serveur Paper du dossier « serveurs\<id> », ouvre le tunnel playit.gg du
// serveur (même adresse quel que soit le PC), envoie le monde au cloud toutes les 2 min et à
// l'arrêt, et permet de passer la main à quelqu'un d'autre sans éteindre le serveur trop longtemps.
// L'interface est une page web (app\ui\index.html) affichée par WebView2.
//
// Compilation : app\src\compiler.ps1 (csc de .NET Framework 4.8, déjà présent sur Windows).
// Options : --apercu (interface remplie d'exemples, sans rien lancer ; --apercu-sans-adresse : le
//               serveur Test, sans adresse, avec « Lui donner une adresse » pour l'admin ;
//               --serveur=creatif : Créatif arrêté, avec « Retirer l'adresse » ; --apercu-joueurs : ouvert sur
//               l'onglet Joueurs d'une partie de Sons of the Forest, lue dans serveurs\foret de ce dossier
//               (avec --serveur=foret ou --apercu-sotf) ; --serveur=foret : une partie
//               de Sons of the Forest libre ; --apercu-sotf : la même, hébergée par ce PC, jeu lancé)
//           --publier-appli (envoie cette version de l'appli dans le cloud : mise à jour pour tous)
//               (refusé si un fichier indispensable manque ou s'il y a nettement moins de fichiers
//               qu'en ligne ; --moins-de-fichiers avec lui : accepte la baisse, quand elle est voulue)
//           --serveur=<id> (serveur affiché au lancement, au lieu du dernier ; avec --auto,
//               --synchro-seule ou --maj-plugins, rien n'est fait si ce serveur n'est pas celui
//               affiché : inconnu de ce PC, l'appli le dit dans son journal et, avec
//               --fermer-apres, se ferme)
//           cloudex://serveur/<id>[@<installation>][?code=<code>] (lien du bouton « Héberger » de la page d'un serveur
//               sur le site : comme --serveur=<id>, et le code s'ajoute si ce PC ne connaît pas
//               encore ce serveur ; appli déjà ouverte : le lien lui est passé, voir LienCloudex)
//           --ajouter-code=<code> (comme si le joueur tapait ce code d'accès : test)
//           --creer=<id>:<version>[:tunnel][:cle=valeur…] (crée le serveur « Essai <id> » comme le
//               dialogue de l'admin, réglages compris, ex. :mode=creative:operateurs=Kenzo92 ;
//               :de=<id> avec :tunnel reprend l'adresse de ce serveur au lieu d'un nouvel agent,
//               :libre avec :tunnel une adresse retirée ; --creer=<id>:sotf : une partie de Sons of the
//               Forest : test)
//           --prendre-adresse=<id> (l'adresse de ce serveur passe au serveur affiché, s'il n'en a pas :
//               comme « Lui donner une adresse » de l'admin, test ; --adresse-libre : il reprend une
//               adresse retirée)
//           --retirer-adresse (retire l'adresse du serveur affiché, comme « Retirer l'adresse » : test)
//           --synchro-seule (réserve le serveur, met ce PC et le cloud d'accord sur le monde, rend la place, ferme)
//           --maj-plugins (avec --serveur=<id>, seul serveur visé ; comme « Mettre à jour les plugins » :
//               réserve le serveur, remplace ses plugins en retard dans le monde du cloud, rend la
//               place ; avec --fermer-apres, ferme ensuite, réussite ou non)
//           --sans-playit, --auto, --auto-arret=N, --auto-passer=N, --auto-relais, --fermer-apres,
//           --test-perte=N (rend le verrou en douce N s après la mise en ligne, pour tester la reprise),
//           --test-envoi=N (envoi périodique toutes les N s au lieu de 2 min),
//           --test-annonce=<ip:port> (adresse donnée à Geyser pour NetherNet comme si c'était le tunnel UDP) : tests
//           --test-auto (= --sans-playit --auto --auto-arret=8 --fermer-apres)
//           --sotf-saves=<dossier> (Sons of the Forest : ce dossier à la place du « Saves » du jeu, pour les
//               essais ; avec --auto et --auto-arret=N, la partie se termine N s après son installation)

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
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Cloudex")]
[assembly: AssemblyProduct("Cloudex")]
[assembly: AssemblyVersion("4.0.0.0")]

namespace SurvieGifi
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            // Lancé par un lien cloudex:// : seul le lien est lu, aucune option (voir LienCloudex.SeulLeLien).
            var args = LienCloudex.SeulLeLien(Environment.GetCommandLineArgs());
            // Lancé sous l'ancien nom de l'exe alors que le nouveau est là (vieux raccourci) : on passe dessus.
            if (MajAppli.SousAncienNom() && File.Exists(Chemins.Exe))
            {
                Process.Start(Chemins.Exe, Arguments(args.Skip(1)));
                return;
            }
            var options = new Options(args);

            // Les DLL WebView2 sont rangées dans app\bin, pas à côté de l'exe.
            // UnsafeLoadFrom : extraites d'un zip téléchargé, elles portent la
            // marque « venu d'Internet » (Zone.Identifier) et LoadFrom les refuse.
            AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
            {
                string chemin = Path.Combine(Chemins.Bin, new AssemblyName(a.Name).Name + ".dll");
                return File.Exists(chemin) ? Assembly.UnsafeLoadFrom(chemin) : null;
            };
            // Une erreur que rien n'attrape ne doit ni fermer l'appli en silence ni couper le serveur :
            // sa trace complète va dans journal-appli.txt. Sur le fil de l'interface, l'appli continue
            // (comme « Continuer » de la fenêtre d'erreur de Windows Forms) ; sur un autre fil, .NET
            // ferme l'appli : le serveur de jeu est d'abord arrêté proprement (ArretUrgence).
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Incident(e.Exception, "interface", false);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Incident(e.ExceptionObject, "autre fil", e.IsTerminating);
            TaskScheduler.UnobservedTaskException += (s, e) => { e.SetObserved(); Incident(e.Exception, "tâche", false); };
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            // Les transferts du monde (Nuage.Transferts à la fois) ne doivent pas faire attendre les
            // appels courts qui passent en même temps (signal du verrou, sondages) : ni pour une
            // connexion, ni pour un fil d'exécution (le .NET n'en ajoute qu'un ou deux par seconde
            // au-delà du minimum, qui vaut le nombre de cœurs).
            ServicePointManager.DefaultConnectionLimit = Nuage.Transferts * 2;
            int fils, filsEs;
            ThreadPool.GetMinThreads(out fils, out filsEs);
            ThreadPool.SetMinThreads(Math.Max(fils, Nuage.Transferts * 3), filsEs);
            ServicePointManager.Expect100Continue = false;
            // Sans l'algorithme de Nagle : l'en-tête et le corps d'un POST partent en deux fois, et
            // le second attendait l'accusé de réception du premier (≈ 50 ms de plus par appel, mesuré).
            ServicePointManager.UseNagleAlgorithm = false;
            Connexion.Charger();
            Instance.Charger();
            CompteCloudflare.Charger();

            if (args.Contains("--publier-appli"))
            {
                try
                {
                    MajAppli.Publier(Program.JournalFichier, args.Contains("--moins-de-fichiers"));
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    JournalFichier("Publication de l'appli ratée : " + ex.Message);
                    Environment.ExitCode = 1;
                }
                return;
            }

            // Un mutex par dossier : deux copies de l'appli dans deux dossiers sont deux « PC » différents.
            string nomMutex = "SurvieGIFI-" + Nuage.Hex(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(Chemins.Racine.ToLowerInvariant()))).Substring(0, 16)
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
                // Lien du site (cloudex://…) alors que l'appli est ouverte : c'est elle qui l'ouvre.
                if (!cree && options.Lien != null && LienCloudex.Transmettre(nomMutex, options.Lien)) return;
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
                Lancer(options);
            }
        }

        // Posée par la fenêtre : arrête proprement le serveur de jeu avant que l'appli ne se ferme sur
        // une erreur (sinon le job object coupe Java sans qu'il enregistre le monde).
        public static Action ArretUrgence;

        static void Incident(object erreur, string ou, bool fatal)
        {
            JournalFichier("[Appli] Erreur " + (fatal ? "fatale" : "inattendue") + " (" + ou + ") : " + erreur);
            if (!fatal) return;
            var arret = ArretUrgence;
            if (arret == null) return;
            JournalFichier("[Appli] L'appli va se fermer : arrêt du serveur de jeu pour qu'il enregistre le monde.");
            try { arret(); }
            catch { }
        }

        public static string NomMutex;   // propre au dossier de l'appli : nomme aussi l'événement des liens (LienCloudex)

        // Méthode séparée : les types WebView2 ne doivent être chargés qu'après AssemblyResolve.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Lancer(Options options)
        {
            Application.Run(new FenetrePrincipale(options));
        }

        // Ligne de commande pour relancer l'appli avec ces options.
        public static string Arguments(IEnumerable<string> args)
        {
            return string.Join(" ", args.Select(a => Citer(a)));
        }

        // Entre guillemets si besoin, lisible tel quel par Windows (CommandLineToArgvW) : les \
        // juste avant un " ou avant le guillemet de fin sont doublés, et le " est échappé.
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
        public bool Apercu, SansPlayit, Auto, AutoRelais, FermerApres, SynchroSeule, MajPlugins;
        public int AutoArret, AutoPasser, TestPerte;   // secondes après la mise en ligne (0 : jamais)
        public int TestEnvoi;                           // envoi périodique toutes les N s, même sans joueur (test)
        public string Serveur;                          // serveur à afficher au lancement
        public string CodeTest;                         // code d'accès tapé tout seul au lancement (test)
        public string CreationTest;                     // « id:version[:tunnel] » : création lancée toute seule (test, admin)
        public string TestAnnonce;                      // « ip:port » donné à Geyser comme si c'était le tunnel UDP (test)
        public string AdresseTest;                      // serveur dont l'adresse passe au serveur affiché (test, admin)
        public bool AdresseLibreTest, RetraitTest;      // le serveur affiché reprend une adresse retirée, ou retire la sienne (test, admin)
        public string Lien, CodeLien;                   // lien cloudex:// reçu (site), et le code d'accès qu'il donne
        public bool Test;                               // lancement de test : ne prend pas les liens cloudex:// à l'appli installée

        public Options(string[] args)
        {
            Apercu = args.Any(a => a.StartsWith("--apercu"));
            bool test = args.Contains("--test-auto");
            SansPlayit = test || args.Contains("--sans-playit");
            Auto = test || args.Contains("--auto");
            AutoRelais = args.Contains("--auto-relais");
            FermerApres = test || args.Contains("--fermer-apres");
            AutoArret = test ? 8 : Nombre(args, "--auto-arret=");
            AutoPasser = Nombre(args, "--auto-passer=");
            TestPerte = Nombre(args, "--test-perte=");
            TestEnvoi = Nombre(args, "--test-envoi=");
            SynchroSeule = args.Contains("--synchro-seule");
            MajPlugins = args.Contains("--maj-plugins");
            var s = args.FirstOrDefault(x => x.StartsWith("--serveur="));
            if (s != null) Serveur = s.Substring("--serveur=".Length);
            var c = args.FirstOrDefault(x => x.StartsWith("--ajouter-code="));
            if (c != null) CodeTest = c.Substring("--ajouter-code=".Length);
            var cr = args.FirstOrDefault(x => x.StartsWith("--creer="));
            if (cr != null) CreationTest = cr.Substring("--creer=".Length);
            var an = args.FirstOrDefault(x => x.StartsWith("--test-annonce="));
            if (an != null) TestAnnonce = an.Substring("--test-annonce=".Length);
            var ad = args.FirstOrDefault(x => x.StartsWith("--prendre-adresse="));
            if (ad != null) AdresseTest = ad.Substring("--prendre-adresse=".Length);
            AdresseLibreTest = args.Contains("--adresse-libre");
            RetraitTest = args.Contains("--retirer-adresse");
            var sv = args.FirstOrDefault(x => x.StartsWith("--sotf-saves="));
            if (sv != null) Sotf.Saves = Path.GetFullPath(sv.Substring("--sotf-saves=".Length));
            Test = Auto || SynchroSeule || MajPlugins || CodeTest != null || CreationTest != null || AdresseTest != null || Sotf.Saves != null;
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

        // Une action lancée toute seule (--auto, --synchro-seule, --maj-plugins) avec --serveur=<id>
        // ne vise que ce serveur : jamais celui que l'appli affiche à sa place quand ce PC ne le
        // connaît pas (le dernier vu, peut-être un vrai monde). Sans --serveur, --auto et
        // --synchro-seule visent le serveur affiché, comme avant ; --maj-plugins exige --serveur.
        public static bool ActionPermise(string demande, string affiche, bool majPlugins)
        {
            if (demande == null) return !majPlugins;
            return string.Equals(demande, affiche, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Liens cloudex://serveur/<id>[@<installation>][?code=<code>] : le bouton « Héberger » de la page
    // d'un serveur sur le site (site/serveur.html). <installation> : celle d'une installation guidée
    // (Connexion.Installation), car deux groupes peuvent avoir un serveur du même nom. Le protocole est enregistré à chaque lancement
    // pour l'utilisateur (HKCU, sans droits d'admin), vers l'exe de ce dossier : le dernier Cloudex
    // lancé reçoit les liens. Appli déjà ouverte : la copie lancée par le lien écrit le lien dans
    // app\lien-a-ouvrir.txt, réveille l'appli ouverte (événement nommé d'après le mutex du dossier)
    // et s'en va.
    static class LienCloudex
    {
        const string Schema = "cloudex";
        static readonly Regex Forme = new Regex(@"^cloudex:/*serveur/([a-z0-9-]{1,40})(?:@([a-z0-9-]{1,63}))?/?(?:\?code=([0-9A-Za-z-]{4,40}))?$", RegexOptions.IgnoreCase);
        static string Boite { get { return Path.Combine(Chemins.App, "lien-a-ouvrir.txt"); } }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processus);

        // { serveur, code, installation } d'un lien cloudex:// (serveur null s'il n'a pas la bonne forme),
        // ou null si ce n'est pas un lien cloudex://.
        public static string[] Lire(string lien)
        {
            if (lien == null || !lien.StartsWith(Schema + ":", StringComparison.OrdinalIgnoreCase)) return null;
            var m = Forme.Match(lien.Trim());
            if (!m.Success) return new string[] { null, null, null };
            return new[]
            {
                m.Groups[1].Value.ToLowerInvariant(),
                m.Groups[3].Success ? m.Groups[3].Value.ToUpperInvariant() : null,
                m.Groups[2].Success ? m.Groups[2].Value.ToLowerInvariant() : null
            };
        }

        // La ligne de commande quand un de ses arguments est un lien cloudex:// : l'exe, ce lien, et
        // « --redemarrage » (que l'appli ajoute elle-même après une mise à jour). Sinon, inchangée.
        // Windows met le lien tel quel à la place de « %1 » : un guillemet dans le lien pouvait ajouter
        // des options à la ligne de commande (--publier-appli, --creer=…) sur le PC de qui clique.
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

        // Passe le lien à l'appli déjà ouverte de ce dossier. Faux si elle ne l'écoute pas (ancienne version).
        public static bool Transmettre(string nomMutex, string lien)
        {
            try
            {
                EventWaitHandle evenement;
                if (!EventWaitHandle.TryOpenExisting(nomMutex + "-lien", out evenement)) return false;
                using (evenement)
                {
                    File.WriteAllText(Boite, lien, Encoding.UTF8);
                    AllowSetForegroundWindow(-1);   // ASFW_ANY : l'appli ouverte peut passer devant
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
        public static readonly string Serveurs = Path.Combine(Racine, "serveurs");   // un dossier Paper par serveur
        public static readonly string App = Path.Combine(Racine, "app");
        public static readonly string Java = Path.Combine(App, @"java\bin\java.exe");
        public static readonly string Bin = Path.Combine(App, "bin");
        public static readonly string Ui = Path.Combine(App, "ui");
        public static readonly string DonneesWebView = Path.Combine(App, "webview2");
        public static readonly string PlayitDir = Path.Combine(App, "playit");
        public static readonly string Playitd = Path.Combine(PlayitDir, "playitd.exe");
        public static readonly string JournalPlayitd = Path.Combine(PlayitDir, "playitd.log");
        public static readonly string Rathole = Path.Combine(PlayitDir, "rathole.exe");   // client du relais (VPS), à la place de playitd
        public static readonly string JournalAppli = Path.Combine(App, "journal-appli.txt");
        public static readonly string Sauvegardes = Path.Combine(Racine, "sauvegardes");
        public static readonly string Connexion = Path.Combine(App, "connexion.txt");
        public static readonly string Instance = Path.Combine(App, "instance.txt");   // domaine et site de l'installation (Nuage.cs, Instance)
        public static readonly string Moi = Path.Combine(App, "moi.json");
        public static readonly string ListeServeurs = Path.Combine(App, "serveurs.json");
        public static readonly string EtatsServeurs = Path.Combine(App, "serveurs");   // état de chaque serveur sur ce PC
        public static readonly string IndexAppli = Path.Combine(App, "index-appli.json");
        public static readonly string VersionAppli = Path.Combine(App, "version-appli.txt");
        public static readonly string CleAdmin = Path.Combine(App, @"src\cle-admin.txt");
        public static readonly string CleAdminInstallee = Path.Combine(App, "cle-admin.json");   // installation guidée : clé d'admin de ce PC
        public static readonly string Cache = Path.Combine(App, "cache");   // onglet Joueurs de Sons of the Forest, réglages lus dans le cloud
        public static readonly string JeuSotf = Path.Combine(App, "sotf-jeu.txt");   // exe de Sons of the Forest vu sur ce PC (bouton « Lancer le jeu »)
        public const string TubePlayitd = @"\\.\pipe\playitd-survie-gifi";
    }

    // Les dossiers du monde d'un serveur Minecraft, dans le dossier du serveur. Avant Minecraft 26.1,
    // Paper range le Nether et l'End à côté de « world » (world_nether, world_the_end) ; depuis, ils
    // sont dans world/dimensions/. Les sauvegardes de ce PC et le retour à une sauvegarde prennent les trois.
    static class MondeMinecraft
    {
        public static readonly string[] Dossiers = { "world/", "world_nether/", "world_the_end/" };

        // Le dossier du monde où se trouve ce fichier (« world_nether/ »…), ou null.
        public static string Dossier(string relatif)
        {
            return Dossiers.FirstOrDefault(d => relatif.StartsWith(d, StringComparison.OrdinalIgnoreCase));
        }

        // Ce fichier est-il remplacé par un retour à cette sauvegarde ? Oui s'il est dans un dossier du
        // monde que la sauvegarde contient. Un dossier qu'elle n'a pas (Nether et End d'un serveur d'avant
        // la 26.1, que les sauvegardes de ce PC ne gardaient pas encore) reste celui du monde actuel.
        public static bool Remis(string relatif, IEnumerable<string> sauvegarde)
        {
            string dossier = Dossier(relatif);
            return dossier != null && sauvegarde.Any(k => k.StartsWith(dossier, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Rattache les processus lancés (Java, playitd) à l'appli : si elle plante,
    // Windows les ferme aussi au lieu de les laisser tourner sans contrôle.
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

        // Le serveur passe devant les programmes ordinaires du PC (priorité « Supérieure à la
        // normale ») : l'hôte joue souvent sur le même PC, et son jeu ne doit pas faire attendre les
        // autres joueurs. Pas « Haute » : elle passerait aussi devant Windows.
        public static void Prioriser(Process p)
        {
            try { p.PriorityClass = ProcessPriorityClass.AboveNormal; }
            catch { }
            SansEconomie(p);
        }

        // Windows 11 ralentit d'office un programme qu'on ne voit ni n'entend, comme le serveur lancé
        // sans fenêtre : il ignore sa demande d'horloge fine et peut le passer en économie (EcoQoS).
        // Essai du 15/12/2026 sur un vrai serveur Palworld : horloge fine ignorée, 32 images/s (une
        // image tous les deux tops de 15,6 ms) ; exempté, 60. Le serveur en est exempté, Minecraft aussi.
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

    // Diagnostic du PC quand l'adresse (relais) ne se connecte pas : l'hôte lit ce qui cloche, pourquoi
    // et quoi faire, sans qu'on fouille son PC. Constat (essais réseau) d'abord, conclusion ensuite :
    // Conclure ne touche pas au réseau (essai mono sans réseau).
    static class DiagnosticAdresse
    {
        public class Constat
        {
            public bool ExePresent = true, ExeVivant = true;
            public int CodeSortie;                          // si l'exe s'est arrêté
            public bool Internet = true;                    // le cloud (HTTPS) répond
            public bool PortControle = true, PortJava = true;   // TCP vers le relais, depuis Cloudex
            public string Vpn;                              // nom d'une carte de VPN active, ou null
            public string Antivirus;                        // antivirus ou pare-feu autre que celui de Windows, ou null
            public bool DejaCorrige;                        // « Corriger » déjà fait sur ce PC : la cause est ailleurs
            public List<string> Lignes = new List<string>();    // dernières lignes de rathole
        }

        public class Resultat
        {
            public string Code, Probleme, Raison, Solution;
            public bool Corrigible;   // l'appli sait le régler seule (bouton « Corriger » : Corrections.Antivirus)
            public Dictionary<string, object> Vue()
            {
                return new Dictionary<string, object> { { "code", Code }, { "probleme", Probleme }, { "raison", Raison }, { "solution", Solution }, { "corrigible", Corrigible } };
            }
        }

        // Où autoriser rathole.exe : l'antivirus installé s'il y en a un autre que celui de Windows.
        // Celui de Windows seul : le bouton « Corriger » le fait (exception pour le dossier de Cloudex).
        static string Autoriser(Constat c)
        {
            return Corrigible(c) ? "Clique sur « Corriger » (Windows demande ton accord)"
                : "Autorise rathole.exe dans " + (c.Antivirus ?? "Sécurité Windows > Historique de protection");
        }

        static bool Corrigible(Constat c)
        {
            return c.Antivirus == null && !c.DejaCorrige;
        }

        // Antivirus en cause et Cloudex sait le régler : celui de Windows, sans autre antivirus.
        static Resultat Av(Constat c, Resultat r)
        {
            r.Corrigible = Corrigible(c);
            return r;
        }

        // Ce que lisent les autres joueurs (appli, tuile de la page du serveur) : la cause, en court.
        public static readonly Dictionary<string, string> PourLesAutres = new Dictionary<string, string>
        {
            { "exe", "antivirus" }, { "internet", "plus d'internet" }, { "vpn", "VPN actif" },
            { "port", "pare-feu ou box" }, { "relais", "connexion filtrée" }, { "refus", "adresse à refaire" },
            { "arret", "rathole.exe arrêté" }, { "filtre", "antivirus ou pare-feu" },
            { "box", "box fermée" }, { "parefeu", "pare-feu de Windows" },
        };

        static Resultat R(string code, string probleme, string raison, string solution)
        {
            return new Resultat { Code = code, Probleme = probleme, Raison = raison, Solution = solution };
        }

        // Du plus sûr au plus probable. Peu de texte : le problème, sa cause, quoi faire.
        public static Resultat Conclure(Constat c, int portControle)
        {
            string av = c.Antivirus ?? "L'antivirus";
            if (!c.ExePresent)
                return Av(c, R("exe", "rathole.exe a disparu.", av + " l'a sans doute mis en quarantaine.",
                    Autoriser(c) + (Corrigible(c) ? "." : ", puis relance le serveur.")));
            if (!c.Internet && !c.PortJava && !c.PortControle)
                return R("internet", "Ce PC n'a plus internet.", "Ni le cloud ni l'adresse ne répondent.",
                    "Vérifie le Wi-Fi ou le câble, puis relance le serveur.");
            if (!c.PortControle)
            {
                if (c.Vpn != null)
                    return R("vpn", "Le VPN bloque l'adresse.", "« " + c.Vpn + " » est actif sur ce PC.",
                        "Coupe le VPN, puis relance le serveur.");
                if (c.PortJava)
                    return R("port", "L'adresse est bloquée sur ce PC (port " + portControle + ").",
                        (c.Antivirus != null ? c.Antivirus + ", un pare-feu" : "Un pare-feu, un antivirus") + " ou ta box bloque ce port.",
                        Autoriser(c) + ", ou teste en partage de connexion du téléphone.");
                return R("relais", "L'adresse ne répond pas depuis ce PC.",
                    c.Internet ? "Internet marche : ta box, ton fournisseur ou un pare-feu la bloque."
                               : "La connexion de ce PC est filtrée.",
                    "Teste en partage de connexion du téléphone : si ça marche, c'est ta box. Sinon, préviens l'admin.");
            }
            string erreur = c.Lignes.LastOrDefault(l => l.Contains(" ERROR ") || l.Contains(" WARN "));
            // Sans l'en-tête de la ligne (date, niveau, module) : « …: Failed to run the control channel… ».
            if (erreur != null)
            {
                int i = erreur.IndexOf("rathole::client: ", StringComparison.Ordinal);
                if (i >= 0) erreur = erreur.Substring(i + 17);
            }
            string detail = erreur != null ? " (« " + Court(erreur, 100) + " »)" : "";
            // Seulement ce que rathole dit d'un jeton ou d'une clé refusés (pas un flux coupé en route).
            bool refus = erreur != null && Regex.IsMatch(erreur, "(?i)decrypt|invalid token|token .*(invalid|mismatch)|service .* (not exist|not found)|unknown service");
            if (refus)
                return R("refus", "L'adresse refuse ce PC.", "Son réglage n'est plus le bon" + detail + ".",
                    "Préviens l'admin : il doit refaire l'adresse de ce serveur.");
            if (!c.ExeVivant)
                return Av(c, R("arret", "rathole.exe s'est arrêté (code " + c.CodeSortie + ").",
                    "L'adresse est joignable : " + av.Substring(0, 1).ToLowerInvariant() + av.Substring(1) + " l'a peut-être fermé" + detail + ".",
                    Corrigible(c) ? Autoriser(c) + "." : "Relance le serveur. Si ça recommence : " + Autoriser(c).Substring(0, 1).ToLowerInvariant() + Autoriser(c).Substring(1) + "."));
            return Av(c, R("filtre", "rathole.exe est bloqué sur ce PC.",
                "L'adresse répond à Cloudex mais pas à rathole.exe : " + (c.Antivirus ?? "un antivirus ou un pare-feu") + " le filtre" + detail + ".",
                Autoriser(c) + (Corrigible(c) ? "." : ", puis relance le serveur, ou teste en partage de connexion du téléphone.")));
        }

        static string Court(string s, int n)
        {
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        // Essais réseau (quelques secondes au plus) : hors du fil de l'interface.
        public static Constat Mesurer(string hote, int portControle, int portJava, string exe, Process p, IEnumerable<string> lignes)
        {
            var c = new Constat();
            c.ExePresent = File.Exists(exe);
            try { c.ExeVivant = p != null && !p.HasExited; if (!c.ExeVivant && p != null) c.CodeSortie = p.ExitCode; }
            catch { c.ExeVivant = false; }
            if (lignes != null) lock (lignes) c.Lignes = lignes.ToList();
            var controle = Task.Run(() => Joindre(hote, portControle));
            var java = Task.Run(() => Joindre(hote, portJava));
            var internet = Task.Run(() => Internet());
            c.PortControle = controle.Result;
            c.PortJava = java.Result;
            c.Internet = internet.Result;
            c.Vpn = VpnActif();
            c.Antivirus = AutresProtections();
            c.DejaCorrige = File.Exists(Corrections.Fait);
            return c;
        }

        public static bool Joindre(string hote, int port)
        {
            try
            {
                using (var t = new System.Net.Sockets.TcpClient())
                {
                    var a = t.BeginConnect(hote, port, null, null);
                    if (!a.AsyncWaitHandle.WaitOne(6000)) return false;
                    t.EndConnect(a);
                    return t.Connected;
                }
            }
            catch { return false; }
        }

        static bool Internet()
        {
            try
            {
                var u = new Uri(Connexion.Url);
                return Joindre(u.Host, u.Port);
            }
            catch { return false; }
        }

        // Antivirus et pare-feu déclarés au Centre de sécurité de Windows, sauf ceux de Microsoft
        // (PowerShell : pas de référence à System.Management). null : aucun, ou lecture impossible.
        public static string AutresProtections()
        {
            try
            {
                var infos = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" +
                    "[Console]::OutputEncoding=[Text.Encoding]::UTF8;foreach($c in 'AntiVirusProduct','FirewallProduct'){Get-CimInstance -Namespace root/SecurityCenter2 -ClassName $c -ErrorAction SilentlyContinue | ForEach-Object displayName}\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (var p = Process.Start(infos))
                {
                    var lecture = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return null; }
                    return AutresQueWindows(lecture.Result);
                }
            }
            catch { return null; }
        }

        public static string AutresQueWindows(string sortie)
        {
            var noms = (sortie ?? "").Split('\r', '\n').Select(l => l.Trim())
                .Where(l => l.Length > 0 && !Regex.IsMatch(l, "(?i)windows|microsoft"))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return noms.Count == 0 ? null : string.Join(", ", noms);
        }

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

    // Ce que l'appli règle seule quand le diagnostic trouve l'antivirus de Windows en cause : une
    // exception de Microsoft Defender pour tout le dossier de Cloudex (rathole.exe, playitd.exe, Java,
    // les mondes), et une règle sortante du pare-feu pour les deux exe d'adresse. Il faut les droits
    // d'administrateur : Windows montre sa fenêtre d'accord (UAC), le joueur n'a qu'à dire oui.
    // Une fois faite, le diagnostic ne la repropose plus (fichier Fait) : la cause est alors ailleurs.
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

        // Entre apostrophes pour PowerShell, qui prend aussi ‘ ’ ‚ ‛ pour des apostrophes.
        public static string Guillemets(string t)
        {
            return "'" + Regex.Replace(t, "['\u2018\u2019\u201A\u201B]", m => m.Value + m.Value) + "'";
        }

        // Morceau de script PowerShell (droits d'admin) : exception de l'antivirus de Windows pour le
        // dossier de Cloudex ($av = 4 si Windows la refuse) et règle sortante du pare-feu pour rathole et
        // playitd. Joué par « Corriger », et d'office avec l'accord de Windows du premier « Héberger »
        // (nouss, 20/12/2026 : que ça se règle tout seul, avant que l'antivirus ne bloque l'adresse).
        public static string Script()
        {
            Func<string, string> q = Guillemets;
            return
                "$av = 0\n" +
                "try { Add-MpPreference -ExclusionPath " + q(Dossier()) + " } catch { $av = 4 }\n" +
                "foreach ($e in @(" + q(Chemins.Rathole) + "," + q(Chemins.Playitd) + ")) {\n" +
                "  $n = 'Cloudex ' + [IO.Path]::GetFileName($e)\n" +
                "  try { Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue | Remove-NetFirewallRule;" +
                " New-NetFirewallRule -DisplayName $n -Direction Outbound -Program $e -Action Allow | Out-Null } catch { }\n" +
                "}\n";
        }

        // Marque : plus reproposé ensuite (ni « Corriger », ni l'accord d'office au premier « Héberger »).
        public static void Noter(string quoi)
        {
            try { File.WriteAllText(Fait, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " : " + quoi + "\r\n"); }
            catch { }
        }

        // null : fait. Sinon ce qu'il faut dire au joueur.
        public static string Antivirus()
        {
            string script = "$ErrorActionPreference='Stop'\n" + Script() + "exit $av\n";
            var infos = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                using (var p = Process.Start(infos))
                {
                    if (p == null) return "Windows n'a pas lancé la correction.";
                    if (!p.WaitForExit(60000)) return "La correction n'a pas répondu à temps.";
                    if (p.ExitCode == 4) return "Windows a refusé l'exception (antivirus de Windows coupé ou géré par une autre protection).";
                    if (p.ExitCode != 0) return "La correction a échoué (code " + p.ExitCode + ").";
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return ex.NativeErrorCode == 1223 ? "Tu as refusé l'accord de Windows : rien n'a changé." : "La correction n'a pas pu se lancer : " + ex.Message;
            }
            catch (Exception ex) { return "La correction n'a pas pu se lancer : " + ex.Message; }
            Noter("exception ajoutée pour " + Dossier());
            return null;
        }
    }

    // Connexion directe (15/12/2026, par défaut depuis le 16/12) : les joueurs arrivent sur ce PC sans passer
    // par le relais (Java : SRV vers j-<nom> ; Palworld : <nom> lui-même), le relais restant en secours.
    // L'appli ouvre le port de l'emplacement sur la box (UPnP, intégré à Windows) vers Paper, puis le
    // Worker vérifie de l'extérieur que Minecraft y répond et fait viser la box par le SRV de l'adresse
    // (route /direct). Le relais reste branché : au moindre souci, rien ne change pour les joueurs.
    // Il faut que Windows laisse entrer Java (règle du pare-feu, faite une fois avec l'accord de
    // Windows) : sans elle, Paper reste sur 127.0.0.1, sinon Windows ouvrirait sa fenêtre à chaque
    // lancement. « Relais seulement » (fichier Coupee) : l'IP de la box n'est jamais donnée.
    static class ConnexionDirecte
    {
        public static readonly string Coupee = Path.Combine(Chemins.App, "connexion-directe-coupee.txt");
        // Règles entrantes posées en une seule fois (un seul accord de Windows pour tous les jeux) :
        // Java (Minecraft, Geyser), le serveur dédié Palworld (UDP) et Cloudex lui-même (il reçoit la
        // sonde UDP du relais avant de lancer Palworld).
        static string[][] Regles()
        {
            return new[] {
                new[] { "Cloudex Java (connexion directe)", Chemins.Java },
                new[] { "Cloudex Palworld (connexion directe)", Palworld.Exe },
                new[] { "Cloudex (sonde de la connexion directe)", Application.ExecutablePath } };
        }

        // Windows laisse-t-il entrer ce qu'il faut pour ce jeu ?
        // sansVps : Cloudex aussi, en TCP (il essaie la box avant de lancer, voir EssaiBox).
        public static bool ParefeuPret(bool palworld, bool sansVps = false)
        {
            if (sansVps) return ParefeuOuvert(palworld ? Palworld.Exe : Chemins.Java, palworld ? 17 : 6) && ParefeuOuvert(Application.ExecutablePath, 6);
            return palworld ? ParefeuOuvert(Palworld.Exe, 17) && ParefeuOuvert(Application.ExecutablePath, 17) : ParefeuOuvert(Chemins.Java, 6);
        }
        const string Description = "Cloudex (connexion directe)";

        public static bool Voulue { get { return !File.Exists(Coupee); } }

        static object Lire(object o, string nom) { return o.GetType().InvokeMember(nom, BindingFlags.GetProperty, null, o, null); }
        static object Appeler(object o, string nom, params object[] args) { return o.GetType().InvokeMember(nom, BindingFlags.InvokeMethod, null, o, args); }

        // Les objets COM de Windows (pare-feu, UPnP) dans un fil à part, en appartement unique.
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

        // Windows laisse-t-il entrer des connexions vers ce programme ? Une règle entrante active qui
        // l'autorise, et aucune qui le bloque (une règle de blocage l'emporte).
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
                        catch { continue; }   // chemin illisible d'une autre règle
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

        // Règle entrante pour Java (fenêtre d'accord de Windows). null : fait ; sinon ce qu'il faut dire.
        // Le même accord pose l'exception de l'antivirus (Corrections.Script) : un seul « Oui ».
        public static string OuvrirParefeu()
        {
            var script = new StringBuilder("$ErrorActionPreference='Stop'\n" + Corrections.Script() + "try {");
            // Les règles « Bloquer » que Windows pose quand on ferme sa propre fenêtre d'accès sans
            // autoriser l'emportent sur toute règle « Autoriser » : on les retire pour ces programmes-là.
            foreach (var r in Regles())
                script.Append(" Get-NetFirewallApplicationFilter -Program " + Corrections.Guillemets(r[1]) + " -ErrorAction SilentlyContinue | Get-NetFirewallRule |" +
                              " Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Block' } | Remove-NetFirewallRule;")
                      .Append(" Get-NetFirewallRule -DisplayName " + Corrections.Guillemets(r[0]) + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule;")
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
                return ex.NativeErrorCode == 1223 ? "Tu as refusé l'accord de Windows : rien n'a changé." : "Le réglage n'a pas pu se lancer : " + ex.Message;
            }
            catch (Exception ex) { return "Le réglage n'a pas pu se lancer : " + ex.Message; }
            return null;
        }

        // IPv4 de ce PC sur le réseau de la box (celle de la route par défaut).
        public static string IpLocale()
        {
            using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp))
            {
                s.Connect("1.1.1.1", 53);
                return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
            }
        }

        static object Redirections()
        {
            var t = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
            if (t == null) return null;
            object nat = Activator.CreateInstance(t);
            // Windows cherche la box en arrière-plan : la liste peut manquer au premier appel.
            for (int essai = 0; essai < 4; essai++)
            {
                object c = Lire(nat, "StaticPortMappingCollection");
                if (c != null) return c;
                Thread.Sleep(2500);
            }
            return null;
        }

        static object Redirection(object liste, int externe, string proto)
        {
            // Item est une propriété à paramètres : propget, pas un appel de méthode.
            try { return liste.GetType().InvokeMember("Item", BindingFlags.GetProperty | BindingFlags.InvokeMethod, null, liste, new object[] { externe, proto }); }
            catch { return null; }   // absente
        }

        // Ouvre proto externe → ce PC:interne. Cloudex parle d'abord lui-même à la box (Box : UPnP, PCP,
        // NAT-PMP), puis essaie l'objet UPnP de Windows. Une exception dit pourquoi non (son message est
        // la raison montrée à l'hôte).
        public static Box.Ouverture Ouvrir(string proto, int externe, int interne, string ipLocale, Action<string> journal)
        {
            try { return Box.Ouvrir(proto, externe, interne, ipLocale, null, journal); }
            catch (InvalidOperationException ex) { if (ex.Message != "upnp") throw; }
            try
            {
                string ip = OuvrirWindows(proto, externe, interne, ipLocale);
                if (Box.Privee(ip)) { FermerWindows(proto, externe, ipLocale); throw new InvalidOperationException("ip"); }
                if (journal != null) journal("Windows : port " + proto + " " + externe + " ouvert");
                return new Box.Ouverture { Methode = "windows", Proto = proto, Externe = externe, Interne = interne, IpLocale = ipLocale, IpExterne = ip };
            }
            catch (InvalidOperationException ex)
            {
                if (journal != null) journal("Windows : " + ex.Message);
                if (ex.Message == "port-pris" || ex.Message == "ip") throw;
            }
            catch (Exception ex) { if (journal != null) journal("Windows : " + ex.Message); }
            throw new InvalidOperationException("upnp");
        }

        // Port 25565 de la box vers Paper, en plus du port de l'emplacement. Null si la box refuse (port déjà
        // pris…), si l'IP n'est pas la même, ou si ce PC ne rejoint pas Paper par la box (l'hôte qui tape
        // l'adresse serait coupé) : ces joueurs restent alors sur le relais.
        // sansVps : gardé même si ce PC ne se rejoint pas par sa box (le nom la vise de toute façon).
        public static Box.Ouverture Ouvrir25565(int interne, Box.Ouverture principale, string ipLocale, Action<string> journal, bool sansVps = false)
        {
            if (principale.Externe == 25565) return null;
            // PCP et NAT-PMP rangent une redirection par port interne : une seconde vers Paper remplacerait
            // (et sa fermeture supprimerait) celle de l'emplacement. UPnP seulement (box ou Windows).
            if (principale.Methode != "upnp" && principale.Methode != "main" && principale.Methode != "windows") return null;
            Box.Ouverture o;
            try { o = Ouvrir("TCP", 25565, interne, ipLocale, null); }
            catch (Exception ex) { journal("[Appli] Connexion directe : port 25565 pas ouvert sur la box (" + ex.Message + ")."); return null; }
            bool joint = o.IpExterne == principale.IpExterne;
            if (joint && sansVps) return o;
            if (joint)
                try
                {
                    using (var c = new System.Net.Sockets.TcpClient())
                        joint = c.ConnectAsync(o.IpExterne, 25565).Wait(3000) && c.Connected;
                }
                catch { joint = false; }
            if (joint) return o;
            journal("[Appli] Connexion directe : ce PC ne rejoint pas son serveur par le port 25565 de la box, pas utilisé.");
            try { Fermer(o); } catch { }
            return null;
        }

        // Port Bedrock de l'emplacement sur la box vers Geyser (même port), en TCP (signalisation) et en
        // UDP (jeu). Null si la box refuse l'un des deux ou donne une autre IP : les joueurs Bedrock
        // restent alors sur le relais. [0] : TCP, [1] : UDP.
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
                journal("[Appli] Connexion directe : port Bedrock " + port + " pas ouvert sur la box (" + ex.Message + "), les joueurs Bedrock prennent le chemin habituel.");
                foreach (var o in faites) try { Fermer(o); } catch { }
                return null;
            }
        }

        // À refaire régulièrement : box redémarrée entre-temps, durée limitée en PCP / NAT-PMP.
        public static Box.Ouverture Renouveler(Box.Ouverture o)
        {
            if (o.Methode != "windows") return Box.Renouveler(o);
            string ip = OuvrirWindows(o.Proto, o.Externe, o.Interne, o.IpLocale);
            return new Box.Ouverture { Methode = o.Methode, Proto = o.Proto, Externe = o.Externe, Interne = o.Interne, IpLocale = o.IpLocale, IpExterne = ip };
        }

        // Sonde UDP : on écoute le port local du jeu, on demande à l'aiguilleur du relais (poignée de
        // main Minecraft au nom « cloudex-sonde.<port externe>.<nonce> ») d'envoyer quelques paquets à
        // notre IP sur ce port externe. Vrai s'il en arrive un avec notre nonce : la box mène bien ici et
        // Windows laisse entrer. Le port du jeu doit être libre (avant son lancement).
        public static bool Sonder(string hoteRelais, int portRelais, int externe, int interne)
        {
            var octets = new byte[16];
            using (var g = System.Security.Cryptography.RandomNumberGenerator.Create()) g.GetBytes(octets);
            string nonce = BitConverter.ToString(octets).Replace("-", "").ToLowerInvariant();
            using (var ecoute = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Any, interne)))
            {
                if (!Nuage.DemanderParRelais(hoteRelais, portRelais, "cloudex-sonde." + externe + "." + nonce)) return false;
                byte[] attendu = Encoding.ASCII.GetBytes("cloudex-sonde " + nonce);
                DateTime fin = DateTime.UtcNow.AddSeconds(4);
                while (DateTime.UtcNow < fin)
                {
                    int reste = (int)(fin - DateTime.UtcNow).TotalMilliseconds;
                    if (reste <= 0 || !ecoute.Client.Poll(reste * 1000, System.Net.Sockets.SelectMode.SelectRead)) break;
                    var de = new IPEndPoint(IPAddress.Any, 0);
                    byte[] recu;
                    try { recu = ecoute.Receive(ref de); }
                    catch (System.Net.Sockets.SocketException) { continue; }
                    if (recu.SequenceEqual(attendu)) return true;
                }
            }
            return false;
        }

        public static void Fermer(Box.Ouverture o)
        {
            if (o == null) return;
            if (o.Methode == "windows") FermerWindows(o.Proto, o.Externe, o.IpLocale);
            else Box.Fermer(o);
        }

        static string OuvrirWindows(string proto, int externe, int interne, string ipLocale)
        {
            return EnSta(() =>
            {
                object liste = Redirections();
                if (liste == null) throw new Exception("la box ne répond pas");
                object deja = Redirection(liste, externe, proto);
                if (deja != null)
                {
                    // Le port est déjà ouvert vers un autre appareil de la maison : on n'y touche pas.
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
                    object liste = Redirections();
                    object r = liste != null ? Redirection(liste, externe, proto) : null;
                    if (r != null && string.Equals(Lire(r, "InternalClient") as string, ipLocale, StringComparison.OrdinalIgnoreCase)
                        && Lire(r, "Description") as string == Description)
                        Appeler(liste, "Remove", externe, proto);
                    return true;
                });
            }
            catch { }
        }

        // Ce que voit l'hôte, d'après la raison (appli ou Worker).
        public static string Texte(string raison)
        {
            switch (raison)
            {
                case "upnp": return "ta box n'ouvre pas de port toute seule";
                case "port-pris": return "le port est déjà ouvert vers un autre appareil de ta box";
                case "ip": return "ta box n'a pas d'adresse IPv4 à elle (adresse partagée ou deuxième box)";
                case "injoignable": return "ton PC ne répond pas depuis Internet";
                case "parefeu": return "Windows ne laisse pas entrer les joueurs";
                case "coupee": return "tu l'as coupée";
                case "relance": return "réglé : elle se fera au prochain lancement du serveur";
                case "pas-de-dns": return "l'adresse de ce serveur est faite à la main";
                case "garde": return "le serveur n'était pas encore prêt pour ça, Cloudex le prépare pour la prochaine fois";
                default: return "un petit souci passager (" + raison + "), Cloudex réessaiera";
            }
        }
    }

    // Appels à l'API de playit.gg (mêmes routes que l'agent officiel 1.0.10).
    static class Playit
    {
        const string Api = "https://api.playit.gg";
        public const string Version = "playit 1.0.10";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public class Reponse
        {
            public string Statut;
            public object Donnees;
            public string Brut;
        }

        public static Reponse Appeler(string route, Dictionary<string, object> corps, string secret)
        {
            var req = (HttpWebRequest)WebRequest.Create(Api + route);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Accept = "application/json";
            req.UserAgent = "survie-gifi-launcher/2.0";
            req.Timeout = 20000;
            if (secret != null) req.Headers[HttpRequestHeader.Authorization] = "Agent-Key " + secret;
            byte[] donnees = Encoding.UTF8.GetBytes(Json.Serialize(corps));
            using (var flux = req.GetRequestStream()) flux.Write(donnees, 0, donnees.Length);

            string texte;
            try
            {
                using (var rep = req.GetResponse())
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                    texte = lecteur.ReadToEnd();
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                using (var rep = ex.Response)
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                    texte = lecteur.ReadToEnd();
            }

            var reponse = new Reponse { Brut = texte };
            Dictionary<string, object> dict = null;
            try { dict = Json.DeserializeObject(texte) as Dictionary<string, object>; }
            catch { }
            if (dict != null)
            {
                object valeur;
                if (dict.TryGetValue("status", out valeur)) reponse.Statut = valeur as string;
                if (dict.TryGetValue("data", out valeur)) reponse.Donnees = valeur;
            }
            return reponse;
        }

        public static List<Dictionary<string, object>> Liste(Dictionary<string, object> d, string cle)
        {
            var resultat = new List<Dictionary<string, object>>();
            object valeur;
            if (d != null && d.TryGetValue(cle, out valeur) && valeur is IEnumerable)
                foreach (var element in (IEnumerable)valeur)
                {
                    var e = element as Dictionary<string, object>;
                    if (e != null) resultat.Add(e);
                }
            return resultat;
        }
    }

    partial class FenetrePrincipale : Form
    {
        enum Etat { Arrete, Synchro, Demarrage, EnLigne, Arret, Envoi }

        static readonly string[] NomsEtats = { "arrete", "synchro", "demarrage", "enligne", "arret", "envoi" };
        static readonly Color Fond = Color.FromArgb(14, 15, 17);
        static readonly Regex Ansi = new Regex(@"\x1B\[[0-9;?]*[A-Za-z]");
        // En-tête d'une ligne du journal du serveur (« [12:00:00 INFO]: », ou « [12:00:00] [Server thread/INFO]: »),
        // puis trois étiquettes de plugin au plus, d'un ou deux mots (« [Geyser-Spigot] [mcxboxbroadcast]
        // [Primary Session] », relevé le 13/12/2026). Ce qui suit est ce que le serveur a écrit : les
        // détections ne cherchent que là, et depuis le début. Une ligne que les joueurs font écrire
        // (« <Bob> … », « [Not Secure] <Bob> … », « * Bob … », « Bob issued server command: … ») garde
        // son début et n'est donc jamais prise pour une ligne du serveur, quoi qu'elle contienne :
        // « [Not Secure] », que Paper met devant le chat, n'est jamais comptée comme une étiquette.
        static readonly Regex EnTete = new Regex(@"^.*?(?:INFO|WARN|ERROR)\]: (?:\[(?!Not Secure\])[A-Za-z0-9_.-]{1,32}(?: [A-Za-z0-9_.-]{1,32})?\] ){0,3}");
        // Depuis Paper 26.3, ces messages passent par « System chat: » dans la console.
        static readonly Regex Rejoint = new Regex(@"^(?:System chat: )?([A-Za-z0-9_.]{1,16}) joined the game$");
        static readonly Regex Quitte = new Regex(@"^(?:System chat: )?([A-Za-z0-9_.]{1,16}) left the game$");
        static readonly Regex Pret = new Regex(@"^Done \(");
        static readonly Regex Sauvegardee = new Regex(@"^(?:System chat: )?Saved the game$");
        // Geyser inscrit chez Warden (NetherNet) : l'adresse que tapent les joueurs Bedrock. Geyser 2.12.1
        // écrit « Registered with the external signaling service. Players can join at https://… (instance …). ».
        static readonly Regex AdresseWarden = new Regex(@"^(?:Registered with the external signaling service\. )?Players can join at (?:https://)?([A-Za-z0-9.-]+)(?::(\d+))?/? \(instance");
        static readonly Regex LienWarden = new Regex(@"https://panel\.warden\.cloud/claim/\S+");
        const int MaxHistorique = 800;
        const int MinutesEntreEnvois = 2;     // monde envoyé au cloud toutes les… (par différence : quelques Ko)
        const int MinutesPourReprendre = 3;
        // Serveur vide (Minecraft ou Palworld qui tourne ici) : arrêt tout seul, monde enregistré et
        // envoyé au cloud, place rendue. L'appli prévient pendant les dernières secondes (« Laisser
        // tourner » relance le délai) : un hôte parti ne garde plus le serveur pour rien.
        const int MinutesServeurVide = 10;
        const int MinutesAvantHoteParti = 3;   // hôte déconnecté depuis ce temps : l'appli revient devant
        int departsHote;   // chaque départ de l'hôte annule la question du départ précédent
        const int SecondesAvantArretAuto = 120;
        const int MinutesAttenteRepreneur = 4;   // passage de main : temps laissé au repreneur pour récupérer le monde, serveur allumé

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
        WebView2 vue;   // remplacé si le navigateur de WebView2 s'arrête (RelancerVue)
        readonly System.Windows.Forms.Timer minuteurConsole, minuteurNuage;
        bool pageprete, initialise;

        // État affiché par la page
        Etat etat = Etat.Arrete;
        string detail = "Clique sur « Démarrer chez moi » pour lancer le serveur sur ce PC.";
        string adresseJava, bedrockHote, bedrockPort;
        string annonceBedrock;   // « ip:port » du tunnel UDP, à donner à Geyser une fois lancé (plusieurs : virgules)
        // Bedrock sur le port de l'emplacement du relais (21/12/2026), en TCP et en UDP : même adresse
        // que Java. 0 : comme avant (port de Java, Warden). bedrockReseau : Geyser écoute aussi le
        // réseau de la box. annonceRelais : « ip:port » Bedrock du relais.
        int portBedrock;
        bool bedrockReseau;
        string annonceRelais;
        int lancement;           // numéro du lancement du serveur : les minuteurs d'un lancement passé ne font rien
        bool nxsOccupe;          // Geyser est en train de s'inscrire chez Warden (lancement ou rechargement)
        DateTime nxsDepuis;
        bool nxsEchec;           // sa dernière inscription a raté
        bool annonceDonnee;      // la config de Geyser a l'adresse du tunnel de ce lancement
        bool annonceEnAttente, nxsRessaye;
        string playitEtat = "";
        string derniereSauvegarde;
        long debutEnLigne;
        int maxJoueurs = 20;
        readonly SortedSet<string> joueurs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> historique = new List<string>();
        readonly List<string> aEnvoyer = new List<string>();

        Process serveur, playitd, rathole;
        string erreurAdresse;                      // dernière erreur de l'adresse (playit ou relais), pour l'hôte
        DiagnosticAdresse.Resultat souciAdresse;   // l'adresse (relais) ne se connecte pas : ce qui cloche chez l'hôte
        Action diagnostiquerAdresse;               // refait le diagnostic du lancement en cours (« Revérifier »)
        Action relancerAdresse;                    // reconnecte l'adresse du lancement en cours (après « Corriger »)
        bool correctionEnCours;                    // « Corriger » : la fenêtre d'accord de Windows est ouverte
        bool erreurAntivirus;                      // erreurAdresse vient de l'antivirus (exe disparu ou refusé)
        // Connexion directe (voir ConnexionDirecte) : Paper écoute sur toutes les adresses (directPrevu),
        // état pour l'hôte (« essai », « actif », « relais », « parefeu ») et sa raison, port ouvert sur la box.
        bool directPrevu, reglageDirectEnCours, gardeDirect;
        bool directLance;                // port de la box demandé pendant la fin du démarrage, sans attendre « prêt »
        string directEtat = "", directRaison;
        // Étape montrée dans la fenêtre d'étapes (windows, demarrage, port, verif, fini), seulement quand
        // l'hôte a lancé le serveur avec l'accord de Windows à donner (premier « Héberger » sur ce PC).
        string directEtape;
        DateTime dernierEssaiDirect;
        // Règle du pare-feu pour le java de Cloudex : null tant que pas lue. Refusée : on ne redemande plus
        // au clic sur « Héberger » jusqu'à la fermeture de l'appli (le bandeau « Autoriser » reste).
        bool? parefeuJava, parefeuPal;
        bool parefeuRefuse;
        Box.Ouverture directOuverture;   // port ouvert sur la box pour la connexion directe
        Box.Ouverture direct25565;       // port 25565 de la box aussi (jeux qui ne lisent pas le SRV)
        Box.Ouverture[] directBedrock;   // port Bedrock de l'emplacement sur la box, TCP et UDP
        bool directBedrockVerifie;       // ... joint par le Worker : la box passe avant le relais dans l'annonce
        StreamWriter entreeServeur;
        bool aEteEnLigne, fermetureDemandee, fermetureForcee;
        int port = 25005;
        CancellationTokenSource annulPlayit;

        // Serveur affiché (null : aucun code d'accès encore) et ses fichiers sur ce PC
        InfosServeur actuel;
        SynchroServeur synchro;
        ServeurLocal Ici { get { return synchro != null ? synchro.Ici : ServeurLocal.Pour(actuel.Id); } }   // aperçu : pas de synchro
        bool codeRefuse;                        // le Worker ne reconnaît plus le code de ce serveur
        bool migration;                         // installation d'avant les codes : on récupère le code de son serveur
        bool migrationEnCours, autresEnCours, autoLance;
        DateTime prochaineMigration, prochainesInfos, prochainsAutres, prochainSignalAcces;
        bool accesEnCours;                                              // l'appli se signale au relais (qui peut entrer)
        readonly HashSet<string> demandesVues = new HashSet<string>();  // demandes d'entrée déjà signalées
        readonly Dictionary<string, object> etatsAutres = new Dictionary<string, object>();   // id → résumé (liste des serveurs)
        // id → dernier /etat lu et son heure : un serveur qu'on vient de quitter garde son résumé dans la
        // liste, et celui qu'on rouvre s'affiche tout de suite (le sondage le remet à jour juste après).
        readonly Dictionary<string, Tuple<DateTime, Dictionary<string, object>>> derniersEtats = new Dictionary<string, Tuple<DateTime, Dictionary<string, object>>>();
        bool personnagesEnCours;                // Sons of the Forest : envoi du personnage de ce joueur (EnvoiPersonnages)
        DateTime prochainsPersonnages;
        bool suppressionEnCours;                // l'admin supprime le serveur affiché

        // Partage avec les potes
        readonly Moi moi = Moi.Charger();
        readonly SemaphoreSlim verrouEnvoi = new SemaphoreSlim(1, 1);
        // Monde reçu d'avance pendant que personne n'héberge (RecevoirDAvance).
        Task avance;
        CancellationTokenSource annulAvance;
        long avanceGeneration = -1;             // dernière génération reçue ou essayée
        DateTime prochaineAvance;               // après un échec : pas avant
        // Durées des étapes du lancement en cours, dites au journal une fois le serveur prêt.
        readonly List<string> dureesLancement = new List<string>();
        readonly System.Diagnostics.Stopwatch chronoLancement = new System.Diagnostics.Stopwatch();
        bool cacheJavaEnCours;                  // cache du démarrage rapide de Paper en fabrication
        DateTime prochainCacheJava = DateTime.Now.AddMinutes(1);
        Dictionary<string, object> distant;     // dernière réponse du Worker : qui héberge, passage de main…
        string erreurNuage;                     // le cloud ne répond pas
        string jeton;                           // verrou tenu par ce PC (null : on n'héberge pas)
        bool perdu;                             // repris par quelqu'un d'autre pendant qu'on hébergeait
        bool passage, transfert, passageExpire, fermerApresPassage;
        long passageDepuis;
        bool attentePret;                       // passage de main : le serveur tourne encore, le repreneur récupère le monde
        bool relais;                            // on attend de reprendre le serveur de quelqu'un d'autre
        DateTime relaisDepuis;
        string relaisAvancee;                   // état de l'hébergeur et génération vus au dernier sondage (repreneur)
        DateTime prochainBattement;             // repreneur : prochain « je suis toujours là » au Worker
        bool prechargeEnCours;                  // … et on récupère déjà le monde pendant qu'il héberge encore
        bool prechargeImpossible;               // … ce que ce PC ne peut pas faire (monde local pas envoyé)
        bool renoncementDit, renoncementEnCours;   // … et l'hébergeur le sait (sinon redit au prochain sondage)
        long pretAnnonce = -1;                  // dernière génération dont on a dit à l'hébergeur qu'on l'avait
        readonly HashSet<string> enviesVues = new HashSet<string>();   // « Machin veut jouer » déjà signalés (clignotement)
        bool envoiRate;                         // l'envoi final du monde a échoué : on réessaie
        bool passerApresEnvoi;                  // … et la place revient au repreneur une fois envoyé
        // « Héberger chez moi » cliqué, serveur pas encore lancé (réservation, récupération du monde,
        // plugins) : le bouton devient « Annuler » (AnnulerDemarrage).
        // « Annuler » n'est proposé qu'au bout de 2 s : un double clic sur « Héberger chez moi »
        // ne doit pas annuler aussitôt le démarrage qu'il vient de lancer.
        bool demarrageEnCours, demarrageAnnule;
        DateTime debutDemarrage, finAnnulation;
        CancellationTokenSource annulDemarrage;   // coupe la récupération du monde en cours   // finAnnulation : un double clic sur « Annuler » ne relance pas
        const int SecondesAvantAnnuler = 2;
        bool majEnCours, rattrapageFait, premierSondage = true, autoEnAttente;
        DateTime prochainRattrapage;            // rattrapage raté : pas de nouvel essai avant cette heure
        int essaisRattrapage;
        // Hébergeur coupé sans avoir envoyé son monde (le Worker le retient : « coupure ») :
        // héberger quand même a été confirmé ; la partie de ce PC a été mise de côté (cloud plus récent) ;
        // l'hébergeur coupé, revenu pendant qu'un autre héberge, a été prévenu.
        bool malgreCoupure, partieMiseDeCote, repriseDite;   // malgreCoupure : lu (et remis à faux) au début de Demarrer
        const int SecondesHoteMuet = 60;        // sans signal de l'hébergeur depuis 1 min (toutes les 20 s) : « ne répond plus »
        string alerte;                          // message important affiché en bandeau
        string progTexte;
        long progFait, progTotal;
        DateTime derniereProg;
        DateTime prochainSignal, prochainSondage, prochaineSynchro, prochaineMaj, prochainEssaiEnvoi;
        bool signalEnCours, sondageEnCours, synchroEnCours, activite;
        TaskCompletionSource<bool> attenteSauvegarde;

        // Plugins du serveur affiché qui ont une version plus récente (null : à jour ou pas encore vu)
        List<string> pluginsEnRetard;
        long pluginsGeneration = -1;           // génération du monde dont on a vérifié les plugins
        DateTime prochainsPlugins;
        bool pluginsEnCours, majPluginsEnCours;
        bool reglagesEnCours;                  // réglages changés dans le cloud quand personne n'héberge (ChangerReglages)
        bool retourEnCours;                    // monde remis à une sauvegarde, quand personne n'héberge (RevenirA)
        int pluginsVerification;               // avance quand les plugins sont mis à jour : une vérification partie avant ne compte plus
        Manifeste pluginsManifeste;            // dernier manifeste du cloud lu pour les vérifier

        // Consoles (Consoles.cs) : extension présente dans le monde (vue avec les plugins), compte
        // Xbox connecté vu dans le journal, et code de connexion en attente (admin seulement).
        bool consolesInstallees;
        string consoleCompte;
        Dictionary<string, object> consoleConnexion;
        string consoleAlerte;
        bool ouvrirConsoles;                   // la prochaine mise à jour des plugins ajoute l'extension

        // Création d'un serveur (admin seulement, voir Creation.cs)
        bool creationEnCours;
        CancellationTokenSource annulCreation;
        volatile ConversionCoop conversionCoop;   // partie en coop en cours de conversion par la vue
        bool adresseEnCours;                  // l'admin donne une adresse au serveur affiché
        CancellationTokenSource annulAdresse;

        // Onglet Joueurs (Sons of the Forest, voir JoueursSotf.cs) : dernières fiches lues, et de quelle partie
        bool joueursEnCours;
        Dictionary<string, object> fiches;
        string fichesServeur;
        long fichesGeneration = -1;
        long fichesPersonnages = -1;           // Sons of the Forest : personnages de ceux qui ont rejoint (majPersonnages)
        DateTime derniereProgJoueurs;

        // Serveur « Sons of the Forest » (voir Sotf.cs) : pas de serveur à lancer, la partie est
        // mise dans les sauvegardes du jeu et le joueur la charge lui-même.
        PartieSotf partie;
        string partieInstallee;                // nom de la partie installée dans le jeu pour cet hébergement
        bool jeuVu;                            // le jeu a tourné pendant l'hébergement : sa fermeture le termine
        bool jeuOuvert, releveJeu;             // le jeu tourne sur ce PC (relevé toutes les 3 s, hébergement ou pas)
        DateTime prochainJeu, jeuAbsentDepuis = DateTime.MinValue;
        DateTime videDepuis = DateTime.MinValue;   // serveur en ligne sans personne dessus depuis (MinutesServeurVide)
        long arretAutoA;                       // heure (ms) de l'arrêt tout seul, une fois annoncé ; 0 sinon
        bool arretAutoFait;                    // l'arrêt en cours vient du serveur vide (message de fin)
        const int MinutesEntreImports = 2;     // sauvegardes faites dans le jeu envoyées au cloud au plus tous les…

        bool EstSotf { get { return actuel != null && actuel.Sotf; } }

        // Monde Palworld (voir Palworld.cs) : le serveur dédié tourne ici, piloté par son API REST.
        ApiPalworld apiPalworld;
        List<Dictionary<string, object>> joueursPalworld = new List<Dictionary<string, object>>();
        DateTime prochainPalworld, palworldDepuis;
        bool palworldEnCours;
        MesurePalworld mesurePalworld;         // tenue du serveur pendant cet hébergement (null : pas encore prêt)
        DemarrageRapide.Lancement demarrageRapide;   // Paper : lancé avec le cache de Java, ou en l'enregistrant
        string jvmLance;                       // réglages de Java de ce lancement (les mêmes pour fabriquer le cache)
        string DossierAot { get { return Path.Combine(Path.GetDirectoryName(Ici.Manifeste), "aot"); } }
        DateTime prochaineMesurePalworld;
        // Pré-génération du monde (PreGeneration) : null tant que pas lue pour ce lancement, puis
        // « absente », « a-lancer », « en-pause », « en-cours » ou « finie ».
        string pregen;
        DateTime pregenReponse = DateTime.MinValue;   // commande envoyée à Chunky, pas encore de réponse
        bool EstPalworld { get { return actuel != null && actuel.Palworld; } }

        // Ce qu'affiche un serveur arrêté qu'on vient d'afficher.
        string DetailRepos { get { return EstSotf ? "Clique sur « Héberger chez moi » pour héberger la partie sur ce PC." : "Clique sur « Démarrer chez moi » pour lancer le serveur sur ce PC."; } }
        PartieSotf Partie { get { return EstSotf ? partie ?? (partie = new PartieSotf(Ici.Dossier, Ici.SotfInstallee)) : null; } }

        public FenetrePrincipale(Options options)
        {
            this.options = options;
            apercu = options.Apercu;
            MesServeurs.Apercu = apercu;
            float echelle = DeviceDpi / 96f;
            Text = Chemins.NomAppli;
            // L'icône complète (compiler.ps1 la met aussi en ressource) : Windows y prend le 16 px
            // dessiné case par case pour la barre de titre, au lieu de réduire le 32 px de l'exe.
            try
            {
                using (var flux = typeof(FenetrePrincipale).Assembly.GetManifestResourceStream("icone.ico"))
                    Icon = flux != null ? new Icon(flux) : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }
            BackColor = Fond;
            ClientSize = new Size((int)(1000 * echelle), (int)(820 * echelle));
            MinimumSize = new Size((int)(560 * echelle), (int)(560 * echelle));
            StartPosition = FormStartPosition.CenterScreen;

            vue = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Fond };
            Controls.Add(vue);
            Program.ArretUrgence = ArretUrgence;
            // Fenêtre réduite : la page n'est plus dessinée (animations, relecture du site toutes les
            // 15 s arrêtées) ; le C# continue d'héberger et de lui écrire. Elle se remet à jour en revenant.
            Resize += (o, e) =>
            {
                bool reduite = WindowState == FormWindowState.Minimized;
                if (vue.Visible == reduite) vue.Visible = !reduite;
            };

            minuteurConsole = new System.Windows.Forms.Timer { Interval = 120 };
            minuteurConsole.Tick += (o, e) => EnvoyerConsole();
            minuteurConsole.Start();
            minuteurNuage = new System.Windows.Forms.Timer { Interval = 1000 };
            minuteurNuage.Tick += (o, e) => TicNuage();
            // Carte de l'île de Sons of the Forest arrivée (ou pas) : l'onglet Joueurs affiché est relu.
            CarteSotf.Terminee += () => Ui(() =>
            {
                if (EstSotf && fiches != null && fichesServeur == actuel.Id) ChargerJoueurs(true);
            });

            Admin.Charger();
            if (!apercu && Program.NomMutex != null) LienCloudex.Ecouter(Program.NomMutex, lien => Ui(() => LienDuSite(lien)));
            if (!apercu)
            {
                MajAppli.Nettoyer();
                Migration.Locale(Journal);
                MesServeurs.Charger();
                migration = MesServeurs.Liste.Count == 0 && !string.IsNullOrEmpty(Connexion.Cle);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Barre de titre sombre, de la couleur de l'appli (Windows 11)
            int oui = 1, couleur = 0x00110F0E, texte = 0x00F1EEEC;
            DwmSetWindowAttribute(Handle, 20, ref oui, 4);
            DwmSetWindowAttribute(Handle, 35, ref couleur, 4);
            DwmSetWindowAttribute(Handle, 36, ref texte, 4);
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Une seule fois : WebView2 refuse ce réglage une fois son chargeur chargé.
            try { CoreWebView2Environment.SetLoaderDllFolderPath(Chemins.Bin); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Dossier des DLL de WebView2 refusé : " + ex.Message); }
            await OuvrirVue();
        }

        // Prépare WebView2 et charge l'interface. Rappelée quand le navigateur de WebView2 s'est
        // arrêté (ProcessFailed) : un nouveau contrôle remplace l'ancien, le serveur continue.
        async Task OuvrirVue()
        {
            try
            {
                var environnement = await CoreWebView2Environment.CreateAsync(null, Chemins.DonneesWebView, null);
                await vue.EnsureCoreWebView2Async(environnement);
                var coeur = vue.CoreWebView2;
                coeur.Settings.AreDefaultContextMenusEnabled = false;
                coeur.Settings.AreDevToolsEnabled = false;
                coeur.Settings.IsZoomControlEnabled = false;
                coeur.Settings.IsStatusBarEnabled = false;
                coeur.Settings.AreBrowserAcceleratorKeysEnabled = false;
                coeur.SetVirtualHostNameToFolderMapping("appli.survie", Chemins.Ui, CoreWebView2HostResourceAccessKind.Allow);
                Directory.CreateDirectory(Chemins.Cache);
                coeur.SetVirtualHostNameToFolderMapping("cache.survie", Chemins.Cache, CoreWebView2HostResourceAccessKind.Allow);
                coeur.WebMessageReceived += MessageRecu;
                coeur.NewWindowRequested += (o, a) => { a.Handled = true; OuvrirLien(a.Uri); };
                coeur.NavigationStarting += (o, a) =>
                {
                    if (!a.Uri.StartsWith("https://appli.survie/")) { a.Cancel = true; OuvrirLien(a.Uri); }
                };
                // Page du serveur dans l'appli (vue « Page », iframe) : seulement le site de Cloudex ;
                // un autre lien qu'elle suivrait part dans le navigateur habituel (OuvrirLien filtre).
                coeur.FrameNavigationStarting += (o, a) =>
                {
                    if (!PageDuSite(a.Uri)) { a.Cancel = true; OuvrirLien(a.Uri); }
                };
                coeur.ProcessFailed += VueEnPanne;
                coeur.Navigate("https://appli.survie/index.html");
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] WebView2 n'a pas pu s'ouvrir : " + ex);
                MessageBox.Show(this, "Impossible d'afficher l'interface (WebView2) :\n" + ex.Message,
                    Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Un processus de WebView2 a lâché (mémoire du PC pleine, pilote graphique…). L'interface
        // n'est qu'une vue : le serveur, les envois et le verrou continuent dans le C#. Page plantée :
        // on la recharge ; navigateur arrêté : un nouveau contrôle, au plus une fois par minute.
        DateTime derniereRelanceVue = DateTime.MinValue;
        int relancesVue;
        void VueEnPanne(object sender, CoreWebView2ProcessFailedEventArgs a)
        {
            // Par le nom : la version des DLL de WebView2 de app\bin n'a peut-être pas toutes les sortes.
            string sorte = a.ProcessFailedKind.ToString();
            Program.JournalFichier("[Appli] WebView2 en panne : " + sorte + ".");
            bool navigateur = sorte == "BrowserProcessExited";
            // La page de l'appli ou celle du site (dans son propre processus) : on recharge tout.
            bool page = sorte == "RenderProcessExited" || sorte == "RenderProcessUnresponsive" || sorte == "FrameRenderProcessExited";
            if (!navigateur && !page) return;   // GPU, utilitaires : WebView2 les relance seul
            Ui(() => RelancerVue(navigateur));
        }

        async void RelancerVue(bool navigateur)
        {
            if (IsDisposed) return;
            // Pannes en boucle (plus de 3 à moins d'une minute d'écart) : on laisse tel quel.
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

        // ---------------------------------------------------------------- page ↔ appli

        void MessageRecu(object sender, CoreWebView2WebMessageReceivedEventArgs a)
        {
            Dictionary<string, object> message;
            try { message = Json.Serialiseur.DeserializeObject(a.WebMessageAsJson) as Dictionary<string, object>; }
            catch { return; }
            string action = Json.Texte(message, "action");
            string texte = Json.Texte(message, "texte");
            // Action préparée par la page pour un autre serveur que celui affiché (il a changé sans
            // elle : lien du site, serveur supprimé) : refusée, et la page le sait.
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
                    EnvoyerEtat();
                    Poster(new Dictionary<string, object> { { "type", "console" }, { "lignes", historique.ToArray() } });
                    aEnvoyer.Clear();
                    if (apercu) { RemplirApercu(); break; }
                    if (!premiere) { if (installation != null) Poster(installation.Vue()); break; }
                    if (!Connexion.Prete)
                    {
                        // Cloudex tout neuf : l'accueil propose de créer ses serveurs ou d'en rejoindre un.
                        VerifierMaj();
                        break;
                    }
                    if (options.Lien != null && LienDAilleurs(LienCloudex.Lire(options.Lien))) options.Serveur = options.CodeLien = null;
                    var depart = (options.Serveur != null ? MesServeurs.Trouver(options.Serveur) : null)
                        ?? MesServeurs.Trouver(MesServeurs.Dernier) ?? MesServeurs.Liste.FirstOrDefault();
                    if (depart != null) ChoisirServeur(depart);
                    // Lien du site pour un serveur que ce PC ne connaît pas encore : son code l'ajoute.
                    if (options.CodeLien != null && options.Serveur != null && MesServeurs.Trouver(options.Serveur) == null) AjouterCode(options.CodeLien, true);
                    DemarrerNuage();
                    if (options.CodeTest != null) AjouterCode(options.CodeTest);
                    if (options.AdresseTest != null || options.AdresseLibreTest) PlusTard(5, () => DonnerAdresse(options.AdresseTest, options.AdresseLibreTest, false));
                    if (options.RetraitTest) PlusTard(5, RetirerAdresse);
                    if (options.CreationTest != null)
                    {
                        // Un peu plus tard : le premier tour du cloud (sondage, mise à jour) est passé.
                        // Après la version : « tunnel » et des réglages « cle=valeur » (ex. mode=creative).
                        // Version « sotf » : une partie de Sons of the Forest.
                        var p = options.CreationTest.Split(':');
                        var reglages = new Dictionary<string, object>();
                        foreach (var kv in p.Skip(2).Where(x => x.IndexOf('=') > 0))
                            reglages[kv.Substring(0, kv.IndexOf('='))] = kv.Substring(kv.IndexOf('=') + 1);
                        object de;
                        if (reglages.TryGetValue("de", out de)) reglages.Remove("de");
                        PlusTard(5, () => Creer(new Dictionary<string, object>
                        {
                            { "id", p[0] }, { "nom", "Essai " + p[0] }, { "version", p.Length > 1 ? p[1] : null },
                            { "jeu", p.Length > 1 && p[1] == "sotf" ? "sotf" : null },
                            { "tunnel", p.Skip(2).Contains("tunnel") }, { "de", de }, { "libre", p.Skip(2).Contains("libre") },
                            { "relais", p.Skip(2).Contains("relais") },
                            { "reglages", reglages }
                        }));
                    }
                    break;
                case "code":
                    AjouterCode(texte);
                    break;
                case "installer":
                    Installer();
                    break;
                case "installerAnnuler":
                    demandeInstallation++;
                    // Revenir en arrière sert aussi à changer de compte : la prochaine fois, on se reconnecte.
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
                    OuvrirStockage(null);
                    break;
                case "stockageJours":
                    OuvrirStockage((int)Json.Nombre(message, "jours"));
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
                    // Réponse à la question posée après un lien cloudex:// avec un code.
                    var propose = lienEnAttente;
                    lienEnAttente = null;
                    if (propose != null && Json.Vrai(message, "ok")) AjouterServeur(propose);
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
                    if (EstSotf) TerminerSotf();
                    else if (demarrageEnCours) AnnulerDemarrage();   // ignoré pendant les 2 premières secondes (double clic)
                    else if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
                    break;
                case "lancerJeu":
                    LancerJeu();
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
                case "changerReglages":
                    ChangerReglages(message);
                    break;
                case "ouvrirConsoles":
                    if (!EstAdmin || actuel == null || !actuel.Tunnel || EstSotf || consolesInstallees) break;
                    ouvrirConsoles = true;
                    MajPluginsSeule();
                    break;
                case "pseudo":
                    ChangerPseudo(texte);
                    break;
                case "changerPseudo":
                    DemanderPseudo();
                    break;
                case "alerteOk":
                    alerte = null;
                    EnvoyerEtat();
                    break;
                case "diagnostic":
                    if (diagnostiquerAdresse != null) diagnostiquerAdresse();
                    break;
                case "corriger":
                    Corriger();
                    break;
                case "directParefeu":
                    ReglerParefeuDirect();
                    break;
                case "directVoulue":
                    ChoisirDirect(Json.Vrai(message, "actif"));
                    break;
                case "commande":
                    EnvoyerCommande(texte);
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
                    InfosCreation();
                    break;
                case "domaine":
                    ActionDomaine(message);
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
                case "conversionCoop":
                    if (conversionCoop != null) conversionCoop.Recevoir(message);
                    break;
                case "annulerCreation":
                    if (annulCreation != null) annulCreation.Cancel();
                    break;
                case "infosAdresses":
                    InfosAdresses();
                    break;
                case "donnerAdresse":
                    DonnerAdresse(Json.Texte(message, "de"), Json.Vrai(message, "libre"), Json.Vrai(message, "relais"));
                    break;
                case "retirerAdresse":
                    RetirerAdresse();
                    break;
                case "annulerAdresse":
                    if (annulAdresse != null) annulAdresse.Cancel();
                    break;
                case "joueurs":
                    ChargerJoueurs(Json.Vrai(message, "forcer"));
                    break;
                case "sauvegardes":
                    ListerSauvegardes();
                    break;
                case "revenir":
                    RevenirA(Json.Texte(message, "id"));
                    break;
                case "fermer":
                    if (annulCreation != null) annulCreation.Cancel();
                    fermetureDemandee = true;
                    if (EstSotf && etat == Etat.EnLigne) TerminerSotf();
                    else if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
                    else if (apercu || etat == Etat.Arrete || etat == Etat.Synchro) { fermetureForcee = true; Close(); }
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

        static bool PageDuSite(string url)
        {
            return url != null && (url == "about:blank" || (Instance.Site != null && url.StartsWith("https://" + Instance.Site + "/")));
        }

        void OuvrirLien(string url)
        {
            // Seules les pages playit.gg (et le CLUF de Minecraft, la connexion du compte console, la
            // page d'un serveur sur le domaine de l'installation, avec la fiche d'un joueur `#joueur/<nom encodé>`)
            // s'ouvrent, dans le navigateur habituel.
            bool duDomaine = Instance.Domaine != null && Regex.IsMatch(url ?? "", @"^https://([a-z0-9-]+\.)?" + Regex.Escape(Instance.Domaine)
                + @"(/[a-z0-9-]*)?(#joueur/[A-Za-z0-9_.~%-]{1,120})?$");
            // Installation guidée : le site est sur workers.dev, sous le même nom que le cloud.
            if (!duDomaine && Connexion.Installation != null && Instance.Site != null && Instance.Site.EndsWith("." + Connexion.Installation + ".workers.dev"))
                duDomaine = Regex.IsMatch(url ?? "", "^https://" + Regex.Escape(Instance.Site) + @"(/[a-z0-9-]*)?(#joueur/[A-Za-z0-9_.~%-]{1,120})?$");
            if (url == null || !(url.StartsWith("https://playit.gg/") || url == "https://aka.ms/MinecraftEULA"
                || url == "https://www.microsoft.com/link" || duDomaine)) return;
            try { Process.Start(url); }
            catch { }
        }

        void Poster(Dictionary<string, object> message)
        {
            if (!pageprete || vue.CoreWebView2 == null) return;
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

        // « moi » : ce PC héberge (ou s'en occupe) ; « autre » : quelqu'un d'autre héberge ; « libre » : personne.
        string Mode()
        {
            if (etat != Etat.Arrete || jeton != null) return "moi";
            var h = Hebergeur();
            return h != null && !EstMoi(h) ? "autre" : "libre";
        }

        void EnvoyerEtat()
        {
            string mode = Mode();
            // Fenêtre d'étapes d'un lancement qui n'a pas eu lieu (place prise, annulé) : plus rien à suivre.
            if (directEtape != null && mode != "moi" && !reglageDirectEnCours && !demarrageEnCours && box == null) directEtape = null;
            var h = Hebergeur();
            object hebergeur = null, passageVue = null, reserveVue = null;
            string[] listeJoueurs = joueurs.ToArray();
            long debut = debutEnLigne;
            if (mode == "autre")
            {
                // muet : plus de signal depuis 1 min (coupure, plantage) ; le cloud libère au bout de 3 min.
                long signal = Json.Nombre(h, "signal");
                hebergeur = new Dictionary<string, object> { { "pseudo", Json.Texte(h, "pseudo") }, { "etat", Json.Texte(h, "etat") }, { "avancement", Json.Dico(h, "avancement") }, { "souci", Json.Dico(h, "souci") },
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
            // L'hébergeur d'avant a été coupé sans envoyer son monde (pas ce PC : lui le rattrape tout seul).
            var cp = Json.Dico(distant, "coupure");
            object coupureVue = mode == "libre" && h == null && cp != null && !EstMoi(cp)
                ? new Dictionary<string, object> { { "pseudo", Json.Texte(cp, "pseudo") }, { "quand", Json.Nombre(cp, "quand") }, { "envoi", Json.Nombre(cp, "envoi") } }
                : null;

            Poster(new Dictionary<string, object>
            {
                { "type", "etat" },
                { "etat", NomsEtats[(int)etat] },
                { "mode", mode },
                { "detail", detail },
                { "java", adresseJava },
                { "bedrockHote", bedrockHote },
                { "bedrockPort", bedrockPort },
                { "joueurs", listeJoueurs },
                { "maxJoueurs", maxJoueurs },
                { "debut", debut },
                { "playit", new Dictionary<string, object> { { "etat", options.SansPlayit ? "desactive" : playitEtat } } },
                { "sauvegarde", derniereSauvegarde },
                { "hebergeur", hebergeur },
                { "passage", passageVue },
                { "reserve", reserveVue },
                { "coupure", coupureVue },
                { "relais", relais },
                { "precharge", prechargeEnCours },
                // Démarrage en préparation : « Annuler » à la place du bouton grisé.
                { "annulable", Annulable() },
                // Serveur vide : heure (ms) à laquelle il s'arrêtera tout seul, pendant le compte à rebours.
                { "arretAuto", arretAutoA > 0 ? (object)arretAutoA : null },
                // Ceux qui ont essayé de rejoindre le serveur éteint (par le relais), quand personne ne l'héberge.
                { "envies", mode == "libre" && !EstSotf && !EstPalworld ? Envies(distant).ToArray() : new object[0] },
                // Qui peut entrer : liste des joueurs acceptés, demandes en attente (jamais d'IP).
                { "acces", EstSotf || EstPalworld ? null : Json.Dico(distant, "acces") },
                // L'appli se fermera d'elle-même à la fin de l'arrêt ou de l'envoi : la page
                // demande de ne pas la tuer entre-temps (monde à moitié envoyé, place gardée).
                { "fermeture", (fermetureDemandee || fermerApresPassage || options.FermerApres)
                               && (etat == Etat.Arret || etat == Etat.Envoi) },
                { "pseudo", moi.Pseudo },
                // Réglages de l'installation (Instance, Nuage.cs) : nom du site et domaine des adresses de jeu.
                { "site", Instance.Site }, { "domaine", Instance.Domaine },
                // Mon compte (phrase de compte du MCP, Compte.cs) : seulement à côté de cloudex-mcp.
                { "compte", !apercu && Compte.Base != null },
                // Mon compte > Stockage (Stockage.cs) : octets gardés chez Cloudflare, 0 tant que pas lus.
                { "stockage", StockageVisible ? (object)(Stockage.Octets ?? 0) : null },
                { "nuage", new Dictionary<string, object>
                    {
                        { "pret", !SansAttache }, { "installable", CompteCloudflare.Client != "" }, { "guidee", Connexion.Installation != null }, { "erreur", erreurNuage },
                        { "majMonde", Json.Nombre(distant, "majMonde") }, { "parQui", Json.Texte(distant, "parQui") },
                        { "majPersonnages", Json.Nombre(distant, "majPersonnages") }
                    } },
                { "progression", progTexte == null ? null : new Dictionary<string, object> { { "texte", progTexte }, { "fait", progFait }, { "total", progTotal } } },
                { "alerte", alerte },
                { "souciAdresse", mode == "moi" && souciAdresse != null ? souciAdresse.Vue() : null },
                { "erreurAdresse", mode == "moi" && (etat == Etat.Demarrage || etat == Etat.EnLigne) ? erreurAdresse : null },
                { "erreurAntivirus", erreurAntivirus && relancerAdresse != null && !File.Exists(Corrections.Fait) },
                { "correction", correctionEnCours },
                { "direct", (mode == "moi" && directEtat != "") || directEtape != null ? new Dictionary<string, object> {
                    { "etat", directEtat }, { "raison", directRaison }, { "texte", directRaison == null ? null : ConnexionDirecte.Texte(directRaison) },
                    { "voulue", DirectVoulu }, { "reglage", reglageDirectEnCours }, { "etape", directEtape } } : null },
                // « Héberger » demandera d'abord l'accord de Windows (fenêtre d'étapes) : connexion directe
                // possible ici, mais pas encore de règle du pare-feu pour Java.
                { "directPropose", DirectPropose() },
                // Sans VPS : essai de la box avant d'héberger, et ce qu'il faut y régler (voir VerifierBox).
                { "box", BoxPourPage() },
                { "envoiRate", envoiRate },
                { "maj", majEnCours },
                { "plugins", pluginsEnRetard == null ? null : pluginsEnRetard.ToArray() },
                { "majPlugins", majPluginsEnCours },
                { "reglages", reglagesEnCours },
                { "retour", retourEnCours },
                { "consoles", new Dictionary<string, object>
                    {
                        { "installees", consolesInstallees }, { "compte", consoleCompte }, { "alerte", consoleAlerte },
                        { "connexion", EstAdmin ? consoleConnexion : null }, { "ajout", ouvrirConsoles && majPluginsEnCours }
                    } },
                { "serveur", actuel == null ? null : new Dictionary<string, object>
                    {
                        { "id", actuel.Id }, { "nom", actuel.Nom }, { "adresses", actuel.Adresses }, { "tunnel", actuel.Tunnel },
                        { "relais", actuel.SurRelais }, { "sansVps", actuel.SansVps }, { "jeu", actuel.Jeu ?? "minecraft" },
                        { "code", EstAdmin ? Connexion.Complet(actuel.Code) : null }   // l'admin le copie pour le donner aux potes
                    } },
                { "sotf", !EstSotf ? null : new Dictionary<string, object>
                    {
                        { "installee", partieInstallee }, { "jeuLance", jeuVu || jeuOuvert }, { "lancer", CheminJeu() != null },
                        { "partie", Partie.Resume() },
                        // Personne ne l'a encore hébergée : le premier y met sa partie (étapes à part).
                        { "vide", distant != null && distant.ContainsKey("generation") && Json.Nombre(distant, "generation") <= 0 }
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
                { "peutChanger", PeutChanger() },
                { "codeRefuse", codeRefuse },
                { "migration", migration },
                { "admin", EstAdmin },
                { "creation", creationEnCours }
            });
        }

        // La page attend une réponse à certaines actions (fenêtre « Suppression… », « Retrait de
        // l'adresse… ») : chaque refus en donne une, par les messages d'erreur qu'elle connaît déjà.
        void RefuserAutreServeur(string action)
        {
            const string raison = "ce n'est plus le serveur affiché, recommence";
            Journal("[Appli] Action « " + action + " » ignorée : elle visait un serveur qui n'est plus affiché.");
            switch (action)
            {
                case "supprimerServeur":
                    Poster(new Dictionary<string, object> { { "type", "suppression" }, { "erreur", raison } });
                    break;
                case "retirerAdresse":
                    PosterAdresse(new Dictionary<string, object> { { "retrait", true }, { "erreur", raison } });
                    break;
                case "donnerAdresse":
                    PosterAdresse(new Dictionary<string, object> { { "erreur", raison } });
                    break;
                case "revenir":
                    Poster(new Dictionary<string, object> { { "type", "retour" }, { "erreur", raison } });
                    break;
                case "changerReglages":
                    Poster(new Dictionary<string, object> { { "type", "reglagesChanges" }, { "erreur", raison } });
                    break;
            }
        }

        // Changer de serveur affiché : seulement quand ce PC n'en héberge aucun et n'est pas en train
        // d'en reprendre ou d'en créer un.
        bool PeutChanger()
        {
            return etat == Etat.Arrete && jeton == null && !relais && !prechargeEnCours && !envoiRate && !majEnCours && !synchroEnCours && !creationEnCours;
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
            synchro = new SynchroServeur(ServeurLocal.Pour(s.Id));
            synchro.Progression = (texte, fait, total) => Ui(() => Progression(texte, fait, total));
            synchro.Journal = JournalUi;
            // Rien de ce qu'on savait de l'autre serveur ne vaut pour celui-ci.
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
            adresseJava = bedrockHote = bedrockPort = null;
            playitEtat = "";
            erreurAdresse = null;
            pluginsEnRetard = null;
            consolesInstallees = false;
            consoleCompte = consoleAlerte = null;
            consoleConnexion = null;
            pluginsGeneration = -1;
            pluginsManifeste = null;
            fiches = null;
            fichesGeneration = fichesPersonnages = -1;
            partie = null;
            partieInstallee = null;
            jeuVu = false;
            port = LirePropriete("server-port", 25005);
            maxJoueurs = LirePropriete("max-players", 20);
            MajDerniereSauvegarde();
            Text = Chemins.NomAppli + " – " + s.Nom;
            prochainSondage = prochainesInfos = DateTime.Now;
            Journal("[Appli] Serveur affiché : " + s.Nom + ".");
            if (string.IsNullOrEmpty(moi.Pseudo)) DemanderPseudo();
            // Retour instantané : ce qu'on savait de ce serveur il y a moins de 2 minutes, en attendant le sondage.
            Tuple<DateTime, Dictionary<string, object>> connu;
            if (!apercu && derniersEtats.TryGetValue(s.Id, out connu) && DateTime.Now - connu.Item1 < TimeSpan.FromMinutes(2))
                MajDistant(connu.Item2);
            EnvoyerEtat();
        }

        // Dernier état d'un serveur lu au cloud : gardé pour y revenir, et résumé pour la liste.
        void RetenirEtat(string id, Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("generation")) return;
            Instance.Retenir(d);
            derniersEtats[id] = Tuple.Create(DateTime.Now, d);
            try { etatsAutres[id] = Resume(d); }
            catch { }
        }

        InfosServeur lienEnAttente;   // serveur proposé par un lien cloudex://, tant que le joueur n'a pas répondu

        // Code d'accès tapé par le joueur : le Worker dit à quel serveur il correspond.
        // Le cloud commence à être sondé : au lancement, ou dès qu'une installation est trouvée.
        void DemarrerNuage()
        {
            prochainSondage = prochaineMaj = prochaineMigration = prochainsAutres = DateTime.Now;
            bool deja = minuteurNuage.Enabled;
            minuteurNuage.Start();
            TicNuage();
            if (!deja) PlusTard(60, ConvertirAnciennesSauvegardes);
        }

        // Aucun serveur ici, et rien à administrer : ce Cloudex peut passer dans un autre cloud.
        bool PeutChangerDeCloud { get { return !Connexion.Prete || (MesServeurs.Liste.Count == 0 && Admin.Cle == null); } }
        // L'accueil d'un Cloudex tout neuf : pas de cloud, ou celui d'un pote dont il n'a plus aucun serveur.
        bool SansAttache { get { return !Connexion.Prete || (Connexion.Installation != null && PeutChangerDeCloud); } }

        // Ce que ce PC sait du cloud d'avant ne vaut pas dans le nouveau, et la phrase de compte de l'un
        // n'a pas à être envoyée à l'autre.
        void QuitterCloud(string avant)
        {
            if (string.IsNullOrEmpty(avant) || avant == Connexion.Url) return;
            moi.Phrase = null;
            moi.Enregistrer();
            Instance.Oublier();
        }

        // ---------------------------------------------------------------- installation guidée (Installation.cs)

        Installation installation;
        CancellationTokenSource arretInstallation;
        int demandeInstallation;   // une de plus à chaque « Se connecter » et à chaque « Retour »
        bool entreeEnCours;        // un premier code est essayé : Connexion.Url n'est pas encore sûre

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
            AttirerAttention();
            if (i.Codes.Length > 0) RamenerInstallation(i);
        }

        // Installation retrouvée (autre PC, Windows réinstallé) : ses serveurs reviennent ici.
        async void RamenerInstallation(Installation i)
        {
            i.Erreur = null;
            Poster(i.Vue());
            i.Erreur = (await RamenerServeurs(new Dictionary<string, object> { { "codes", i.Codes } })).Item2;
            if (i.Erreur != null) Poster(i.Vue());
            // Tous déjà connus de ce PC (seule l'adresse du cloud manquait) : rien n'est revenu, on en montre un.
            if (actuel == null && MesServeurs.Liste.Count > 0 && PeutChanger()) ChoisirServeur(MesServeurs.Liste[0]);
        }

        // Les pages de Cloudflare que l'installation demande, dans le navigateur habituel (là où la
        // personne est sans doute déjà connectée).
        static void OuvrirCloudflare(string url)
        {
            if (!url.StartsWith("https://dash.cloudflare.com/", StringComparison.Ordinal)) return;
            try { Process.Start(url); }
            catch { }
        }

        // duLien : le code vient d'un lien cloudex://, que n'importe quelle page peut fabriquer ; le
        // serveur ne s'ajoute alors qu'après un oui du joueur (message « lienServeur »), et jamais sur un
        // Cloudex tout neuf : le lien choisirait son cloud.
        // Le même champ prend la phrase de compte : elle ramène tous les serveurs du compte.
        async void AjouterCode(string texte, bool duLien = false)
        {
            if (apercu || (duLien && !Connexion.Prete)) return;
            var parties = Connexion.Separer(texte);
            texte = parties[0];
            string code = texte.ToUpperInvariant();
            if (code.Length == 0) return;
            if (parties[1] == null && !Connexion.Prete) { ResultatCode("Il manque la fin du code, à partir de @. Redemande-le à ton pote."); return; }
            if (parties[1] != null && parties[1] != Connexion.Installation)
            {
                if (entreeEnCours) return;
                if (majEnCours) { ResultatCode("Cloudex se met à jour : réessaie dans un instant."); return; }
                if (duLien || !PeutChangerDeCloud) { ResultatCode(AutreInstallation); return; }
                // Le cloud de ce pote : gardé seulement si le code y ouvre bien quelque chose.
                string avant = Connexion.Url, phrase = moi.Phrase;
                Connexion.Url = Connexion.AdresseDe(parties[1]);
                entreeEnCours = true;
                moi.Phrase = null;
                bool ouvert = false;
                try { ouvert = await EntrerChez(code, texte); }
                finally
                {
                    if (!ouvert) { Connexion.Url = avant; moi.Phrase = phrase; }
                    entreeEnCours = false;
                }
                if (!ouvert) return;
                if (avant != null) Instance.Oublier();
                Connexion.Enregistrer();
                moi.Enregistrer();
                Admin.Charger();
                DemarrerNuage();
            }
            if (!duLien && Compte.EstPhrase(texte)) { RetrouverServeurs(texte); return; }
            ReponseNuage r;
            try { r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code)); }
            catch (ServeurSupprimeException ex) { ResultatCode("« " + (ex.Nom ?? "Ce serveur") + " » a été supprimé par l'admin."); return; }
            catch (AccesRefuseException) { ResultatCode("Ce code ne correspond à aucun serveur. Vérifie-le auprès de l'admin."); return; }
            catch (Exception ex) { ResultatCode("Impossible de joindre le cloud : " + ex.Message); return; }
            string id = Json.Texte(r.Donnees, "id");
            if (!r.Ok || id == null) { ResultatCode("Ce code ne correspond à aucun serveur. Vérifie-le auprès de l'admin."); return; }
            var s = new InfosServeur { Id = id, Code = code };
            s.MajDepuis(r.Donnees);
            if (duLien)
            {
                lienEnAttente = s;
                Poster(new Dictionary<string, object> { { "type", "lienServeur" }, { "nom", s.Nom } });
                return;
            }
            AjouterServeur(s);
        }

        const string AutreInstallation = "Ce serveur est chez quelqu'un d'autre que tes serveurs actuels : ce Cloudex ne peut pas encore suivre les deux.";

        // Un premier code sur un Cloudex tout neuf : son installation existe et le reconnaît. Sinon, le dit.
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
                if (r.Ok && Json.Texte(r.Donnees, "id") != null) return true;
                erreur = "Ce code ne correspond à aucun serveur. Redemande-le à ton pote.";
            }
            catch (AccesRefuseException) { erreur = "Ce code ne correspond à aucun serveur. Redemande-le à ton pote."; }
            catch (Exception ex) { erreur = "Impossible de joindre le cloud de ton pote : " + ex.Message; }
            ResultatCode(erreur);
            return false;
        }

        void AjouterServeur(InfosServeur s)
        {
            MesServeurs.Ajouter(s);
            migration = false;
            Journal("[Appli] Serveur ajouté : " + s.Nom + ".");
            ResultatCode(null);
            if (actuel != null && actuel.Id == s.Id)
            {
                // Nouveau code du serveur affiché (l'ancien a été changé par l'admin).
                actuel = s;
                Connexion.Code = s.Code;
                codeRefuse = false;
                NuageOk();
                EnvoyerEtat();
            }
            else if (PeutChanger()) ChoisirServeur(s);
            else EnvoyerEtat();
        }

        // serveurs : combien une phrase de compte en a ramené (0 : ils étaient déjà tous là).
        void ResultatCode(string erreur, int? serveurs = null)
        {
            Poster(new Dictionary<string, object> { { "type", "codeResultat" }, { "ok", erreur == null }, { "erreur", erreur }, { "serveurs", serveurs } });
        }

        async void RetrouverServeurs(string phrase)
        {
            if (Compte.Base == null) { ResultatCode("La phrase de compte ne marche pas avec cette installation de Cloudex : entre le code d'un serveur."); return; }
            var r = await EntrerDansCompte(phrase);
            if (!r.Ok) { ResultatCode(Json.Texte(r.Donnees, "erreur")); return; }
            var bilan = await RamenerServeurs(r.Donnees);
            ResultatCode(bilan.Item2, bilan.Item1);
        }

        // Serveurs du compte que ce PC n'a pas encore, par leurs codes. Rend combien sont revenus, et
        // l'erreur s'il en manque.
        async Task<Tuple<int, string>> RamenerServeurs(Dictionary<string, object> donnees)
        {
            var codes = Val.Liste(donnees, "codes").Select(c => c as string).Where(c => !string.IsNullOrEmpty(c)).ToList();
            if (codes.Count == 0) return Tuple.Create(0, "Ce compte n'a encore aucun serveur.");
            int revenus = 0, manques = 0;
            foreach (var code in codes)
            {
                if (MesServeurs.Liste.Any(x => x.Code == code)) continue;
                ReponseNuage r;
                try { r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code)); }
                catch (ServeurSupprimeException) { continue; }
                catch (Exception) { manques++; continue; }
                string id = Json.Texte(r.Donnees, "id");
                if (!r.Ok || id == null) { manques++; continue; }
                var s = new InfosServeur { Id = id, Code = code };
                s.MajDepuis(r.Donnees);
                bool affiche = actuel != null && actuel.Id == id;
                MesServeurs.Ajouter(s);
                revenus++;
                if (affiche) { actuel = s; Connexion.Code = code; codeRefuse = false; NuageOk(); }
            }
            if (revenus > 0)
            {
                migration = false;
                Journal("[Appli] Serveurs retrouvés avec la phrase de compte : " + revenus + ".");
                if (actuel == null && PeutChanger()) ChoisirServeur(MesServeurs.Liste[0]);
                else EnvoyerEtat();
            }
            return Tuple.Create(revenus, manques == 0 ? null : manques + (manques > 1 ? " serveurs n'ont pas pu revenir" : " serveur n'a pas pu revenir") + " : réessaie dans un moment.");
        }

        // ---------------------------------------------------------------- Mon compte (Compte.cs)

        Task<ReponseNuage> compteTache;   // création ou synchro du compte en cours
        DateTime prochainCompte;     // prochaine synchro d'office (chaque jour : une appli muette 180 jours ne compte plus)
        string codesCompte;          // codes rangés dans le compte à la dernière synchro

        static string SignatureCodes()
        {
            return string.Join(",", Compte.Codes().Select(c => (string)c).OrderBy(c => c, StringComparer.Ordinal));
        }

        Dictionary<string, object> CorpsCompte(string phrase)
        {
            return new Dictionary<string, object>
            {
                { "phrase", phrase }, { "appli", Compte.Appli(moi) }, { "pseudo", moi.Pseudo }, { "codes", Compte.Codes() }
            };
        }

        void PosterCompte(Dictionary<string, object> d)
        {
            d["type"] = "compte";
            // Tapée sur un Cloudex tout neuf, la phrase doit aussi dire dans quel cloud est le compte.
            string phrase = Json.Texte(d, "phrase");
            if (phrase != null && phrase.IndexOf('@') < 0) d["phrase"] = Connexion.Complet(phrase);
            Poster(d);
        }

        bool CompteEnCours { get { return compteTache != null && !compteTache.IsCompleted; } }

        // Création (première ouverture) ou synchro du compte avec les serveurs de cette appli ; celle
        // déjà en cours s'il y en a une. La réponse du Worker : phrase, adresse du MCP, serveurs,
        // agents, ou erreur.
        Task<ReponseNuage> RangerCompte()
        {
            if (!CompteEnCours) compteTache = RangerCompte(moi.Phrase);
            return compteTache;
        }

        async Task<ReponseNuage> RangerCompte(string phrase)
        {
            string codes = SignatureCodes();
            var corps = CorpsCompte(phrase);
            // Phrase connue mais plus aucun serveur au lancement (serveurs.json perdu) : « retrouver » garde ce
            // que le compte avait, « synchro » l'effacerait avant que la phrase soit retapée.
            string action = phrase == null ? "creer" : codes == "" && codesCompte == null ? "retrouver" : "synchro";
            var r = await Task.Run(() => Compte.Appeler(action, corps));
            if (r.Donnees != null) r.Donnees.Remove("codes");   // la page n'en a pas besoin
            if (r.Ok && phrase == null && moi.Phrase == null)
            {
                moi.Phrase = Json.Texte(r.Donnees, "phrase");
                moi.Enregistrer();
                Journal("[Appli] Compte Cloudex créé (Mon compte).");
            }
            codesCompte = codes;
            prochainCompte = DateTime.Now + (r.Ok ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(10));
            return r;
        }

        async void SynchroCompte()
        {
            if (Compte.Base == null) { prochainCompte = DateTime.Now.AddDays(1); codesCompte = SignatureCodes(); return; }
            await RangerCompte();
        }

        // Mon compte s'ouvre : la phrase est créée la première fois (il faut un serveur), puis relue.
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
                PosterCompte(new Dictionary<string, object> { { "erreur", "Rejoins d’abord un serveur : ton compte se crée avec lui." } });
                return;
            }
            PosterCompte((await RangerCompte()).Donnees);
        }

        // « J'ai déjà une phrase » : cette appli passe dans ce compte, et ses serveurs arrivent ici.
        async void UtiliserPhrase(string texte)
        {
            if (apercu || Compte.Base == null || string.IsNullOrWhiteSpace(texte)) return;
            var parties = Connexion.Separer(texte);
            if (parties[1] != null && parties[1] != Connexion.Installation)
            {
                Poster(new Dictionary<string, object> { { "type", "compte" }, { "erreurPhrase", AutreInstallation } });
                return;
            }
            var r = await EntrerDansCompte(parties[0]);
            if (!r.Ok)
            {
                Poster(new Dictionary<string, object> { { "type", "compte" }, { "erreurPhrase", Json.Texte(r.Donnees, "erreur") } });
                return;
            }
            await RamenerServeurs(r.Donnees);
            r.Donnees.Remove("codes");   // la page n'en a pas besoin
            r.Donnees["phraseChangee"] = true;
            PosterCompte(r.Donnees);
        }

        // Cette appli passe dans le compte de cette phrase et quitte l'ancien. La réponse porte les
        // codes de tous les serveurs du compte (« codes »).
        async Task<ReponseNuage> EntrerDansCompte(string texte)
        {
            string ancienne = moi.Phrase;
            var corps = CorpsCompte(texte.Trim());
            var r = await Task.Run(() => Compte.Appeler("retrouver", corps));
            if (!r.Ok) return r;
            moi.Phrase = Json.Texte(r.Donnees, "phrase");
            moi.Enregistrer();
            codesCompte = SignatureCodes();
            prochainCompte = DateTime.Now.AddDays(1);
            Journal("[Appli] Cette appli passe dans un autre compte Cloudex (Mon compte).");
            if (ancienne != null && ancienne != moi.Phrase)
            {
                var quitter = new Dictionary<string, object> { { "phrase", ancienne }, { "appli", Compte.Appli(moi) } };
                ThreadPool.QueueUserWorkItem(_ => Compte.Appeler("quitter", quitter));
            }
            return r;
        }

        async void CouperAgent(string agent)
        {
            if (apercu || Compte.Base == null || moi.Phrase == null || string.IsNullOrEmpty(agent)) return;
            var corps = new Dictionary<string, object> { { "phrase", moi.Phrase }, { "agent", agent } };
            var r = await Task.Run(() => Compte.Appeler("couper", corps));
            PosterCompte(r.Donnees);
        }

        // ---------------------------------------------------------------- création d'un serveur (admin)

        bool EstAdmin { get { return apercu || Admin.Cle != null; } }

        // Serveurs du registre à la dernière ouverture du dialogue : ceux dont un monde de ce PC est déjà
        // l'un, et leur code pour les ouvrir. Jamais donné tel quel à la page.
        Dictionary<string, object> serveursRegistre = new Dictionary<string, object>();

        // Un monde de ce PC qui est déjà un serveur : « deja » dit lequel.
        Dictionary<string, object> AvecDeja(Dictionary<string, object> m)
        {
            string monde = Json.Texte(m, "monde"), origine = Json.Texte(m, "origine");
            // Choisi à la main dans serveurs\<id> : c'est le monde de ce serveur, même sans empreinte.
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

        // « Ouvrir » : le serveur qu'est déjà ce monde, ajouté à la liste s'il n'y est pas.
        void OuvrirServeur(string id)
        {
            var s = MesServeurs.Trouver(id ?? "");
            if (s != null) { if ((actuel == null || actuel.Id != s.Id) && PeutChanger()) ChoisirServeur(s); return; }
            if (EstAdmin) AjouterCode(Json.Texte(Json.Dico(serveursRegistre, id ?? ""), "code"));
        }

        // Ce que propose le dialogue de création : les versions de Minecraft, les identifiants
        // déjà pris, et les adresses déjà données (playit gratuit n'en permet que deux). Les
        // versions à part (erreurVersions) : une partie de Sons of the Forest s'en passe.
        async void InfosCreation()
        {
            if (!EstAdmin) return;
            var reponse = new Dictionary<string, object> { { "type", "infosCreation" } };
            if (apercu)
            {
                reponse["versions"] = new[] { "26.3", "26.2", "26.1.2", "1.21.11", "1.21.10" };
                reponse["ids"] = MesServeurs.Liste.Select(s => s.Id).ToArray();
                AjouterAdresses(reponse, RegistreApercu());
                reponse["mondes"] = MondesApercu();
                Poster(reponse);
                return;
            }
            var versions = Task.Run(() => Paper.Versions());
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
                AjouterAdresses(reponse, r.Donnees);
            }
            catch (AccesRefuseException) { reponse["erreur"] = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { reponse["erreur"] = ex.Message; }
            try { reponse["versions"] = (await versions).ToArray(); }
            catch (Exception ex) { reponse["erreurVersions"] = ex.Message; }
            Poster(reponse);
            if (Connexion.Installation != null) InfosDomaines();
            // À part : la recherche peut être longue (mondes moddés), le formulaire ne l'attend pas.
            reponse = new Dictionary<string, object> { { "type", "mondesTrouves" } };
            try { reponse["mondes"] = (await mondes).Select(AvecDeja).ToArray(); }
            catch { reponse["mondes"] = new object[0]; }
            Poster(reponse);
        }

        // ---------------------------------------------------------------- domaine de l'adresse (Adresses.cs)

        CancellationTokenSource arretDomaine;   // accord Cloudflare ou mail de deSEC attendu
        string pageDomaine;

        void PosterDomaine(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "domaine" }, { cle, valeur } });
        }

        // Domaines du menu, et mail de deSEC qu'on attendait à la fermeture de la fenêtre.
        async void InfosDomaines()
        {
            try
            {
                var infos = await Task.Run(() => Adresses.Liste());
                PosterDomaine("infos", infos);
                if (infos["attenteDesec"] != null && arretDomaine == null) RelierDomaine(AttendreDesec);
            }
            catch (AccesRefuseException) { PosterDomaine("erreur", "la clé d'admin de ce PC est refusée par le cloud"); }
            catch (Exception ex) { PosterDomaine("erreur", ex.Message); }
        }

        // travail : rend le domaine prêt. Un seul à la fois, le dernier demandé gagne.
        async void RelierDomaine(Func<CancellationToken, string> travail)
        {
            if (apercu || !EstAdmin || Connexion.Installation == null) return;
            if (arretDomaine != null) arretDomaine.Cancel();
            var arret = arretDomaine = new CancellationTokenSource();
            string pret = null, erreur = null;
            try { pret = await Task.Run(() => travail(arret.Token)); }
            catch (OperationCanceledException) { }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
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
                // Fenêtre fermée : le mail de deSEC reste attendu à la prochaine ouverture, sauf « Annuler ».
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

        // « Autre dossier… » : un dossier de monde Minecraft (level.dat) ou Palworld (Level.sav).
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

        // jeu « sotf » : une partie de Sons of the Forest, seulement enregistrée (ni version, ni
        // tunnel, ni réglages, rien à lancer ici).
        async void Creer(Dictionary<string, object> m)
        {
            if (!EstAdmin || creationEnCours) return;
            bool sotf = Json.Texte(m, "jeu") == "sotf", pal = Json.Texte(m, "jeu") == "palworld";
            // Le premier lancement prend le port du serveur : rien ne doit tourner ici.
            if (!sotf && !apercu && (!PeutChanger() || serveur != null))
            {
                const string occupe = "le serveur affiché doit être arrêté et l'appli au repos (ni synchro ni mise à jour en cours) : la création lance Paper sur ce PC";
                Journal("[Appli] Création impossible pour l'instant : " + occupe + ".");
                PosterCreation(new Dictionary<string, object> { { "erreur", occupe } });
                return;
            }
            var c = new Creation
            {
                Id = Json.Texte(m, "id"), Nom = (Json.Texte(m, "nom") ?? "").Trim(), Jeu = sotf ? "sotf" : pal ? "palworld" : null,
                Version = Json.Texte(m, "version"), Tunnel = pal || !sotf && Json.Vrai(m, "tunnel"), Domaine = Json.Texte(m, "domaine"),
                SourcePalworld = pal ? Json.Texte(m, "source") : null, SourceMinecraft = pal || sotf ? null : Json.Texte(m, "source"),
                Reglages = ReglagesServeur.Depuis(Json.Dico(m, "reglages"))
            };
            if (pal || c.Tunnel && Json.Vrai(m, "relais")) c.Relais = true;
            else if (c.Tunnel && !string.IsNullOrEmpty(Json.Texte(m, "de"))) c.PrendreAdresseDe = Json.Texte(m, "de");
            else if (c.Tunnel && Json.Vrai(m, "libre")) c.AdresseLibre = true;
            annulCreation = new CancellationTokenSource();
            c.Annulation = annulCreation.Token;
            var derniere = DateTime.MinValue;
            c.Etape = (etape, texte, fait, total) =>
            {
                // Pendant un téléchargement, quatre nouvelles par seconde suffisent.
                if (total > 0 && fait < total && (DateTime.Now - derniere).TotalMilliseconds < 250) return;
                derniere = DateTime.Now;
                Ui(() => PosterCreation(new Dictionary<string, object> { { "etape", etape }, { "texte", texte }, { "fait", fait }, { "total", total } }));
            };
            c.LienPlayit = url => Ui(() =>
            {
                OuvrirLien(url);
                PosterCreation(new Dictionary<string, object> { { "lien", url } });
            });
            c.Conversion = (conversion, demande) => Ui(() => { conversionCoop = conversion; Poster(demande); });
            creationEnCours = true;
            EnvoyerEtat();
            if (c.Sotf) Journal("[Appli] Création du serveur « " + c.Nom + " » (Sons of the Forest, " + c.Id + ")…");
            else if (c.Palworld) Journal("[Appli] Création du serveur « " + c.Nom + " » (Palworld, " + c.Adresse + ", "
                + (c.SourcePalworld != null ? "monde importé de " + c.SourcePalworld : "nouveau monde") + ")…");
            else Journal("[Appli] Création du serveur « " + c.Nom + " » (Minecraft " + c.Version +
                (c.SourceMinecraft != null ? ", monde importé de " + c.SourceMinecraft : "") +
                (c.Tunnel ? ", " + c.Adresse : ", sans tunnel") +
                (c.PrendreAdresseDe != null ? ", adresse reprise à « " + c.PrendreAdresseDe + " »" : "") +
                (c.AdresseLibre ? ", adresse retirée reprise" : "") + ")…");

            Dictionary<string, object> d = null;
            string erreur = null;
            bool annule = false;
            try { d = apercu ? await SimulerCreation(c) : await Task.Run(() => c.Lancer()); }
            catch (OperationCanceledException) { annule = true; }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
            creationEnCours = false;
            annulCreation = null;
            conversionCoop = null;
            if (annule || erreur != null)
            {
                Journal("[Appli] Création du serveur « " + c.Nom + " » " + (annule ? "annulée." : "ratée : " + erreur));
                if (annule) PosterCreation(new Dictionary<string, object> { { "annule", true } });
                else PosterCreation(new Dictionary<string, object> { { "erreur", erreur } });
                EnvoyerEtat();
                return;
            }

            Journal("[Appli] Serveur « " + c.Nom + " » créé.");
            if (c.Sotf)
                Journal("[Appli] La partie est vide : le premier qui l'héberge y mettra la plus récente des parties multijoueur de son jeu.");
            if (c.PrendreAdresseDe != null)
                Journal("[Appli] « " + c.PrendreAdresseDe + " » n'a plus d'adresse : son monde reste dans le cloud, et on ne le rejoint plus que depuis le PC qui l'héberge.");
            if (apercu && c.Tunnel) ApercuAdresseDonnee(c.Id, c.PrendreAdresseDe, c.AdresseLibre, c.Relais);
            foreach (var remarque in c.Remarques) Journal("[Appli] À noter : " + remarque + ".");
            PosterCreation(new Dictionary<string, object>
            {
                { "fini", true }, { "code", Connexion.Complet(c.Code) }, { "nom", c.Nom }, { "adresse", c.Tunnel ? c.Adresse : null },
                // Sa page (joueurs, stuff, qui héberge) : à son adresse quand elle vise le relais (Caddy sur
                // le VPS), sinon sur le site (une adresse playit vise les serveurs de playit, pas le VPS).
                // Page du serveur : toujours sur le site (choix de nouss, 16/12/2026) ; <id>.<domaine> est
                // l'adresse de jeu, qui peut viser le PC de l'hôte (connexion directe).
                { "site", Instance.PageSite(c.Id) },
                { "de", c.PrendreAdresseDe }, { "remarques", c.Remarques.ToArray() }
            });
            if (apercu) { EnvoyerEtat(); return; }
            var s = new InfosServeur { Id = c.Id, Code = c.Code };
            s.MajDepuis(d);
            // La réponse de l'admin ne donne que le nom de l'emplacement : le détail vient de /serveur, relu avant d'héberger.
            if (c.Relais && !string.IsNullOrEmpty(Json.Texte(d, "relais"))) { s.Tunnel = true; s.SurRelais = true; }
            MesServeurs.Ajouter(s);
            var donneur = c.PrendreAdresseDe != null ? MesServeurs.Trouver(c.PrendreAdresseDe) : null;
            if (donneur != null) RafraichirServeur(donneur);
            // Premier hébergement tout de suite : le monde part dans le cloud (les potes en ont
            // besoin pour héberger à leur tour), et le tunnel puis l'adresse se créent. Sons of the
            // Forest : affichée seulement, la partie vient du jeu de celui qui l'hébergera.
            if (PeutChanger())
            {
                ChoisirServeur(s);
                if (!c.Sotf) Demarrer();
            }
            else EnvoyerEtat();
        }

        void PosterCreation(Dictionary<string, object> m)
        {
            m["type"] = "creation";
            Poster(m);
        }

        // Aperçu : les étapes défilent, sans rien télécharger ni enregistrer.
        async Task<Dictionary<string, object>> SimulerCreation(Creation c)
        {
            if (c.Sotf)
            {
                c.Etape("enregistrement", "Enregistrement de la partie…", 0, 0);
                await Task.Delay(1500, c.Annulation);
                c.Code = "ABCD-EFGH-JKMN";
                return new Dictionary<string, object>();
            }
            if (c.Palworld)
            {
                c.Etape("verif", "Vérification du nom et de l'adresse…", 0, 0);
                await Task.Delay(1200, c.Annulation);
                for (int i = 1; i <= 20; i++)
                {
                    await Task.Delay(120, c.Annulation);
                    c.Etape("telechargement", "Installation du serveur dédié Palworld…", i * 270000000L, 5400000000L);
                }
                c.Etape("lancement", c.SourcePalworld != null ? "Copie du monde (l'original n'est pas touché)…" : "Premier lancement du serveur dédié (création du monde)…", 0, 0);
                await Task.Delay(1500, c.Annulation);
                c.Etape("enregistrement", "Enregistrement du serveur…", 0, 0);
                await Task.Delay(1500, c.Annulation);
                c.Code = "ABCD-EFGH-JKMN";
                c.SurRelais = true;
                return new Dictionary<string, object>();
            }
            var etapes = new List<string[]> { new[] { "verif", "Vérification du nom et de l'adresse…" } };
            if (c.Tunnel && !c.Relais && c.PrendreAdresseDe == null && !c.AdresseLibre) etapes.Add(new[] { "playit", "Valide l'ajout du tunnel sur playit.gg (une page vient de s'ouvrir dans ton navigateur)." });
            etapes.Add(new[] { "telechargement", "1/5 : Paper " + c.Version + " build 12…" });
            etapes.Add(new[] { "lancement", "Premier lancement de Paper (création du monde)…" });
            etapes.Add(new[] { "enregistrement", "Enregistrement du serveur…" });
            foreach (var e in etapes)
            {
                c.Etape(e[0], e[1], 0, 0);
                if (e[0] == "playit") PosterCreation(new Dictionary<string, object> { { "lien", "https://playit.gg/claim/0123456789" } });
                if (e[0] == "telechargement")
                    for (int i = 1; i <= 20; i++)
                    {
                        await Task.Delay(100, c.Annulation);
                        c.Etape(e[0], e[1], i * 3200000L, 64000000L);
                    }
                await Task.Delay(e[0] == "playit" ? 4000 : 1500, c.Annulation);
            }
            c.Code = "ABCD-EFGH-JKMN";
            return new Dictionary<string, object>();
        }

        // ---------------------------------------------------------------- adresses playit (admin)

        // Une adresse = un agent playit (gratuit : 2 au plus, playitMax du registre avec Premium).
        // Celles qui peuvent passer à un autre serveur ou être retirées : le Worker en tient le DNS
        // (pas Survie Lagon, dont l'adresse est réglée à la main). Les adresses retirées (libres)
        // comptent aussi : leur agent est toujours sur le compte playit, prêt à être repris.
        void AjouterAdresses(Dictionary<string, object> reponse, Dictionary<string, object> registre)
        {
            var avec = new List<object>();
            foreach (var kv in Json.Dico(registre, "serveurs") ?? new Dictionary<string, object>())
            {
                var s = kv.Value as Dictionary<string, object>;
                if (s == null || string.IsNullOrEmpty(Json.Texte(s, "playit"))) continue;
                string dns = Json.Texte(s, "dns");
                avec.Add(new Dictionary<string, object> { { "id", kv.Key }, { "nom", Json.Texte(s, "nom") ?? kv.Key }, { "adresse", dns }, { "cessible", dns != null } });
            }
            long max = Json.Nombre(registre, "playitMax");
            reponse["tunnels"] = avec.Count;
            reponse["max"] = max > 0 ? max : 2;
            reponse["adresses"] = avec.ToArray();
            // Emplacements libres du relais (VPS) : passent avant tout le reste, sans limite de playit.
            reponse["relais"] = Json.Nombre(registre, "relaisLibres");
            // Les clés des adresses retirées ne quittent pas ce PC : seulement d'où elles viennent.
            reponse["libres"] = Playit.Liste(registre, "adressesLibres").Select(a => (object)new Dictionary<string, object>
                { { "de", Json.Texte(a, "de") }, { "nom", Json.Texte(a, "nom") ?? Json.Texte(a, "de") } }).ToArray();
            // Adresse qu'aurait le serveur affiché : son sous-domaine gardé, sinon son identifiant.
            var actuelCloud = actuel != null ? Json.Dico(Json.Dico(registre, "serveurs"), actuel.Id) : null;
            // Installation guidée : le premier domaine relié, comme le Worker.
            var relies = Json.Dico(registre, "domaines");
            if (actuel != null) reponse["pour"] = Json.Texte(actuelCloud, "dns")
                ?? (Instance.Domaine == null && relies != null && relies.Count > 0 ? actuel.Id + "." + relies.Keys.First() : Instance.Adresse(actuel.Id));
        }

        // Aperçu : Survie Lagon (adresse à la main) et Créatif ont les deux adresses de playit gratuit.
        // Ce qu'on retire ou donne dans l'aperçu y reste jusqu'à sa fermeture.
        readonly List<Dictionary<string, object>> apercuLibres = new List<Dictionary<string, object>>();
        int apercuRelais = 7;   // emplacements libres du relais dans l'aperçu

        Dictionary<string, object> RegistreApercu()
        {
            var serveurs = new Dictionary<string, object>();
            foreach (var s in MesServeurs.Liste)
            {
                var d = new Dictionary<string, object> { { "nom", s.Nom } };
                if (s.Tunnel && !s.SurRelais) d["playit"] = "x";
                if (s.Id != "principal") d["dns"] = Instance.Adresse(s.Id);
                serveurs[s.Id] = d;
            }
            return new Dictionary<string, object> { { "playitMax", 2 }, { "serveurs", serveurs }, { "adressesLibres", apercuLibres.ToArray() }, { "relaisLibres", apercuRelais } };
        }

        // Aperçu : « id » vient d'avoir une adresse, retirée (la sienne d'abord) ou prise à « de ».
        void ApercuAdresseDonnee(string id, string de, bool libre, bool relais)
        {
            var s = MesServeurs.Trouver(id);
            if (s != null) { s.Tunnel = true; s.SurRelais = relais; }
            if (relais) { apercuRelais = Math.Max(0, apercuRelais - 1); EnvoyerEtat(); return; }
            var donneur = de != null ? MesServeurs.Trouver(de) : null;
            if (donneur != null) donneur.Tunnel = false;
            if (libre && de == null && apercuLibres.Count > 0)
                apercuLibres.Remove(apercuLibres.FirstOrDefault(a => Json.Texte(a, "de") == id) ?? apercuLibres[0]);
            EnvoyerEtat();
        }

        // Ce que propose la fenêtre « Lui donner une adresse » : les adresses déjà données.
        async void InfosAdresses()
        {
            if (!EstAdmin) return;
            var reponse = new Dictionary<string, object> { { "type", "infosAdresses" } };
            if (apercu) { AjouterAdresses(reponse, RegistreApercu()); Poster(reponse); return; }
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/admin/serveurs", null, null, Admin.Cle, 15000, ""));
                AjouterAdresses(reponse, r.Donnees);
            }
            catch (AccesRefuseException) { reponse["erreur"] = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { reponse["erreur"] = ex.Message; }
            Poster(reponse);
        }

        // Serveur affiché sans adresse (créé sans tunnel, ou dont l'adresse a été retirée ou est
        // passée à un autre) : l'admin lui en donne une. Une adresse retirée (libre) d'abord, rien
        // à valider ; sinon une toute neuve (nouvel agent validé sur playit.gg) s'il en reste ;
        // sinon celle du serveur « de », qui garde son monde mais n'est plus joignable que depuis
        // le PC qui l'héberge.
        async void DonnerAdresse(string de, bool libre, bool relais)
        {
            var s = actuel;
            if (!EstAdmin || s == null || s.Tunnel || adresseEnCours) return;
            if (de == "") de = null;
            if (relais) { de = null; libre = false; }
            if (de != null) libre = false;
            adresseEnCours = true;
            annulAdresse = new CancellationTokenSource();
            var jetonAdresse = annulAdresse.Token;
            Journal("[Appli] " + (relais ? "« " + s.Nom + " » reçoit son adresse…" : de != null ? "L'adresse de « " + de + " » passe à « " + s.Nom + " »…"
                : libre ? "« " + s.Nom + " » reprend une adresse retirée…" : "Nouvelle adresse pour « " + s.Nom + " »…"));
            string erreur = null;
            bool annule = false;
            try
            {
                if (apercu) await Task.Delay(de != null || libre || relais ? 1500 : 4000, jetonAdresse);
                else await Task.Run(() => DonnerAdresseCloud(s, de, libre, relais, jetonAdresse));
            }
            catch (OperationCanceledException) { annule = true; }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
            adresseEnCours = false;
            annulAdresse = null;
            if (annule || erreur != null)
            {
                Journal("[Appli] Adresse de « " + s.Nom + " » " + (annule ? "pas changée (annulé)." : "pas changée : " + erreur));
                PosterAdresse(new Dictionary<string, object> { { annule ? "annule" : "erreur", annule ? (object)true : erreur } });
                return;
            }
            Journal("[Appli] « " + s.Nom + " » a maintenant une adresse : elle marchera dès son prochain démarrage.");
            if (de != null) Journal("[Appli] « " + de + " » n'a plus d'adresse : son monde reste dans le cloud, et on ne le rejoint plus que depuis le PC qui l'héberge.");
            PosterAdresse(new Dictionary<string, object> { { "fini", true }, { "de", de } });
            if (apercu) { ApercuAdresseDonnee(s.Id, de, libre, relais); return; }
            RafraichirServeur(s);
            var donneur = de != null ? MesServeurs.Trouver(de) : null;
            if (donneur != null) RafraichirServeur(donneur);
        }

        void DonnerAdresseCloud(InfosServeur s, string de, bool libre, bool relais, CancellationToken jeton)
        {
            var r = Nuage.Appeler("GET", "/admin/serveurs", null, null, Admin.Cle, 15000, "");
            var enregistre = Json.Dico(Json.Dico(r.Donnees, "serveurs"), s.Id);
            if (enregistre == null) throw new Exception("ce serveur n'est pas dans le registre du cloud");
            string dns = Json.Texte(enregistre, "dns");
            var corps = new Dictionary<string, object>
            {
                { "id", s.Id }, { "dns", dns != null && Instance.Domaine != null && dns.EndsWith("." + Instance.Domaine) ? dns.Substring(0, dns.Length - Instance.Domaine.Length - 1) : s.Id }
            };
            string fichier = null;
            if (relais) corps["relais"] = "libre";
            else if (de != null) corps["prendreAdresseDe"] = de;
            else if (libre) corps["adresseLibre"] = true;
            else
            {
                // Nouvel agent : sa clé attend à part tant qu'elle n'est pas enregistrée (un nouvel
                // essai la reprend au lieu d'en créer un autre sur le compte playit).
                fichier = Path.Combine(Path.GetDirectoryName(ServeurLocal.Pour(s.Id).Playit), "playit-nouveau.toml");
                var c = new Creation
                {
                    Id = s.Id, Annulation = jeton,
                    Etape = (etape, texte, fait, total) => Ui(() => PosterAdresse(new Dictionary<string, object> { { "texte", texte } })),
                    LienPlayit = url => Ui(() =>
                    {
                        OuvrirLien(url);
                        PosterAdresse(new Dictionary<string, object> { { "lien", url } });
                    })
                };
                corps["playit"] = c.ClePlayit(fichier);
            }
            jeton.ThrowIfCancellationRequested();
            var reponse = Nuage.Appeler("POST", "/admin/serveur", corps, null, Admin.Cle, 30000, "");
            Creation.Verifier(reponse);
            if (fichier != null)
            {
                try { File.Delete(fichier); }
                catch { }
            }
            // Un Worker d'avant les adresses retirées ignore adresseLibre et répond « ok » sans clé.
            if (string.IsNullOrEmpty(Json.Texte(reponse.Donnees, relais ? "relais" : "playit")))
                throw new Exception("le cloud n'a pas donné d'adresse (Worker pas à jour ? redéploie-le)");
        }

        // L'admin retire l'adresse du serveur affiché sans la donner à un autre, pour faire de la
        // place : l'agent playit garde ses tunnels et attend dans le registre (adressesLibres) que
        // la création d'un serveur ou « Lui donner une adresse » le reprenne. Le serveur garde son
        // monde, son code et son sous-domaine ; sans adresse, on ne le rejoint que depuis le PC qui
        // l'héberge. Personne ne doit l'héberger (le Worker le vérifie aussi).
        async void RetirerAdresse()
        {
            var s = actuel;
            if (!EstAdmin || s == null) return;
            // La fenêtre attend une réponse : chaque refus en donne une.
            string refus = !s.Tunnel ? "ce serveur n'a déjà plus d'adresse"
                : adresseEnCours ? "une autre adresse est en train de changer, réessaie dans un instant"
                : !apercu && Mode() != "libre" ? "le serveur doit être arrêté (personne ne doit l'héberger)" : null;
            if (refus != null)
            {
                PosterAdresse(new Dictionary<string, object> { { "retrait", true }, { "erreur", refus } });
                return;
            }
            adresseEnCours = true;
            Journal("[Appli] Retrait de l'adresse de « " + s.Nom + " »…");
            string erreur = null;
            try
            {
                if (apercu) await Task.Delay(1200);
                else await Task.Run(() => Creation.Verifier(Nuage.Appeler("POST", "/admin/liberer",
                    new Dictionary<string, object> { { "id", s.Id } }, null, Admin.Cle, 30000, "")));
            }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
            adresseEnCours = false;
            if (erreur != null)
            {
                Journal("[Appli] Adresse de « " + s.Nom + " » pas retirée : " + erreur);
                PosterAdresse(new Dictionary<string, object> { { "retrait", true }, { "erreur", erreur } });
                return;
            }
            Journal("[Appli] « " + s.Nom + " » n'a plus d'adresse : son monde, son code et son sous-domaine restent. " +
                "L'adresse attend un autre serveur (création, ou « Lui donner une adresse »).");
            PosterAdresse(new Dictionary<string, object> { { "retrait", true }, { "fini", true } });
            if (apercu)
            {
                s.Tunnel = false;
                apercuLibres.Add(new Dictionary<string, object> { { "de", s.Id }, { "nom", s.Nom } });
                EnvoyerEtat();
                return;
            }
            RafraichirServeur(s);
        }

        void PosterAdresse(Dictionary<string, object> m)
        {
            m["type"] = "adresse";
            Poster(m);
        }

        // Infos à jour d'un serveur de la liste (son adresse a changé) : la clé playit qu'il n'a
        // plus est effacée de ce PC, celle qu'il vient d'avoir y est écrite.
        async void RafraichirServeur(InfosServeur s)
        {
            if (s == actuel) { await RafraichirInfos(); return; }
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, s.Code));
                if (!r.Ok) return;
                s.MajDepuis(r.Donnees);
                MesServeurs.Enregistrer();
                EnvoyerEtat();
            }
            catch { }
        }

        // Installation d'avant les codes : l'ancienne clé partagée donne le code de son serveur.
        async void MigrerConnexion()
        {
            if (migrationEnCours) return;
            migrationEnCours = true;
            prochaineMigration = DateTime.Now.AddSeconds(30);
            try
            {
                // Code vide : l'appel part avec l'ancienne clé, même si un autre code a été entré entre-temps.
                var r = await Task.Run(() => Nuage.Appeler("POST", "/migration", new Dictionary<string, object>(), null, null, 15000, ""));
                string id = Json.Texte(r.Donnees, "id"), code = Json.Texte(r.Donnees, "code");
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
            catch (AccesRefuseException) { migration = false; }   // l'ancienne clé ne marche plus : il faut un code
            catch (Exception ex) { NuageKo(ex); }
            finally
            {
                migrationEnCours = false;
                EnvoyerEtat();
            }
        }

        // Nom, adresses et clé playit à jour du serveur affiché.
        async Task<bool> RafraichirInfos()
        {
            var s = actuel;
            if (s == null) return false;
            prochainesInfos = DateTime.Now.AddMinutes(10);
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, s.Code));
                if (!r.Ok) return false;
                s.MajDepuis(r.Donnees);
                MesServeurs.Enregistrer();
                if (s == actuel)
                {
                    Text = Chemins.NomAppli + " – " + s.Nom;
                    EnvoyerEtat();
                }
                return true;
            }
            catch (AccesRefuseException ex)
            {
                if (s == actuel) NuageKo(ex);
                return false;
            }
            catch { return false; }
        }

        // Qui héberge les autres serveurs de la liste (affiché à côté de leur nom).
        async void SonderAutres()
        {
            if (autresEnCours) return;
            autresEnCours = true;
            prochainsAutres = DateTime.Now.AddSeconds(20);
            try
            {
                foreach (var s in MesServeurs.Liste.ToList())
                {
                    if (actuel != null && s.Id == actuel.Id) continue;
                    Dictionary<string, object> resume;
                    try
                    {
                        var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                        resume = Resume(r.Donnees);
                        RetenirEtat(s.Id, r.Donnees);
                        if (!s.Sotf && !s.Palworld) { SignalerEnvies(s.Id, r.Donnees); SignalerDemandes(s.Id, r.Donnees); }
                    }
                    catch (ServeurSupprimeException ex) { ServeurSupprime(s, ex.Nom); continue; }
                    catch (AccesRefuseException) { resume = new Dictionary<string, object> { { "erreur", "code" } }; }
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

        // Sons of the Forest : le personnage de ce joueur dans les parties qu'il rejoint sans les
        // héberger part au cloud après chaque sauvegarde (EnvoiPersonnages, Sotf.cs). Toutes les 30 s
        // pendant que le jeu tourne, toutes les 3 min sinon (sauvegardes faites l'appli fermée).
        async void EnvoyerPersonnages()
        {
            if (personnagesEnCours || apercu) return;
            prochainsPersonnages = DateTime.Now.AddSeconds(Sotf.JeuLance() ? 30 : 180);
            var liste = MesServeurs.Liste.Where(s => s.Sotf).ToList();
            if (liste.Count == 0) return;
            personnagesEnCours = true;
            string pseudo = moi.Pseudo;
            try { await Task.Run(() => EnvoiPersonnages.Verifier(liste, pseudo, (s, ligne) => JournalUi(ligne))); }
            catch (Exception ex) { Journal("[Appli] Envoi du personnage impossible : " + ex.Message); }
            finally { personnagesEnCours = false; }
        }

        // Serveur supprimé par l'admin (son code répond « supprime ») : il sort de la liste de ce PC,
        // avec sa clé playit. Ses fichiers restent (dossier, sauvegardes). Celui qui est affiché
        // seulement quand on peut en changer (sinon au prochain contact avec le cloud). Vrai si retiré.
        bool ServeurSupprime(InfosServeur s, string nom)
        {
            if (MesServeurs.Trouver(s.Id) == null) return false;
            bool affiche = actuel != null && actuel.Id == s.Id;
            if (affiche && !apercu && !PeutChanger()) return false;
            MesServeurs.Liste.RemoveAll(x => x.Id == s.Id);
            etatsAutres.Remove(s.Id);
            derniersEtats.Remove(s.Id);
            if (!apercu)
            {
                try
                {
                    string playit = ServeurLocal.Pour(s.Id).Playit;
                    if (File.Exists(playit)) File.Delete(playit);
                }
                catch { }
            }
            Journal("[Appli] « " + (nom ?? s.Nom) + " » a été supprimé par l'admin : il n'est plus dans la liste.");
            if (affiche)
            {
                var autre = MesServeurs.Liste.FirstOrDefault();
                if (autre != null) ChoisirServeur(autre);
                else
                {
                    // Comme au lancement sans serveur : rien de celui-ci ne doit rester.
                    actuel = null;
                    Connexion.Code = null;
                    MesServeurs.Dernier = null;
                    synchro = null;
                    distant = null;
                    erreurNuage = alerte = null;
                    codeRefuse = false;
                    joueurs.Clear();
                    adresseJava = bedrockHote = bedrockPort = null;
                    pluginsEnRetard = null;
                    pluginsManifeste = null;
                    fiches = null;
                    fichesGeneration = fichesPersonnages = -1;
                    partie = null;
                    partieInstallee = null;
                    Text = Chemins.NomAppli;
                }
            }
            MesServeurs.Enregistrer();
            Poster(new Dictionary<string, object> { { "type", "serveurSupprime" }, { "id", s.Id }, { "nom", nom ?? s.Nom } });
            EnvoyerEtat();
            return true;
        }

        // L'admin supprime le serveur affiché pour tout le monde (Worker /admin/supprimer) : son code
        // ne marche plus, et l'appli de chacun le retire de sa liste à son prochain contact avec le
        // cloud. Rien n'est effacé (mondes gardés dans le cloud, serveurs.ps1 -Restaurer le remet).
        // Personne ne doit l'héberger (le Worker le vérifie aussi).
        async void SupprimerServeur()
        {
            var s = actuel;
            if (!EstAdmin || s == null || suppressionEnCours) return;
            string refus = s.Id == "principal" ? "Survie Lagon ne se supprime pas"
                : !apercu && (!PeutChanger() || Mode() != "libre") ? "personne ne doit l'héberger : attends qu'il soit libre" : null;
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
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
            suppressionEnCours = false;
            if (erreur != null)
            {
                Journal("[Appli] « " + s.Nom + " » pas supprimé : " + erreur);
                Poster(new Dictionary<string, object> { { "type", "suppression" }, { "erreur", erreur } });
                return;
            }
            // D'abord la liste (serveurSupprime ferme la fenêtre d'attente), puis la fin : « retire »
            // faux si ce PC ne l'a pas retiré lui-même (déjà fait par un sondage, ou plus libre).
            bool retire = ServeurSupprime(s, s.Nom);
            Poster(new Dictionary<string, object> { { "type", "suppression" }, { "fini", true }, { "retire", retire } });
        }

        static string RefusSuppression(Dictionary<string, object> d)
        {
            switch (Json.Texte(d, "erreur"))
            {
                case "heberge": return Json.Texte(d, "pseudo") + " l'héberge : attends qu'il soit libre";
                case "principal": return "Survie Lagon ne se supprime pas";
                case "absent": return "il n'est déjà plus dans le cloud";
                case "dns-manuel": return "son adresse est réglée à la main : retire-la d'abord (serveurs.ps1)";
                case "synchro": return "son adresse n'a pas pu être retirée (" + Json.Texte(d, "detail") + ")";
                default: return "refusé par le cloud (" + (Json.Texte(d, "erreur") ?? "?") + ")";
            }
        }

        // « Machin veut jouer » (route /relais/envie du Worker) : { pseudo, minutes } du plus récent au
        // plus ancien, seulement quand personne n'héberge.
        static List<object> Envies(Dictionary<string, object> d)
        {
            var liste = new List<object>();
            if (d == null || Json.Dico(d, "hebergeur") != null) return liste;
            long maintenant = Json.Nombre(d, "maintenant");
            foreach (var e in Json.Dicos(d, "envies"))
            {
                string pseudo = Json.Texte(e, "pseudo");
                if (string.IsNullOrEmpty(pseudo)) continue;
                long minutes = Math.Max(0, (maintenant - Json.Nombre(e, "quand")) / 60000);
                liste.Add(new Dictionary<string, object> { { "pseudo", pseudo }, { "minutes", minutes } });
            }
            return liste;
        }

        // Une envie de jouer qu'on n'avait pas encore vue : la fenêtre clignote dans la barre des tâches.
        void SignalerEnvies(string id, Dictionary<string, object> d)
        {
            if (d == null || Json.Dico(d, "hebergeur") != null) return;
            bool nouvelle = false;
            foreach (var e in Json.Dicos(d, "envies"))
                if (enviesVues.Add(id + "|" + (Json.Texte(e, "pseudo") ?? "").ToLowerInvariant() + "|" + Json.Nombre(e, "quand")))
                {
                    nouvelle = true;
                    Journal("[Appli] " + Json.Texte(e, "pseudo") + " veut jouer sur " + NomServeur(id) + " : personne ne l'héberge.");
                }
            if (nouvelle) Clignoter();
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
            if (h == null)
            {
                var envie = Envies(d).FirstOrDefault() as Dictionary<string, object>;
                return new Dictionary<string, object> { { "hebergeur", null }, { "envie", envie != null ? envie["pseudo"] : null }, { "demande", qui } };
            }
            var p = Json.Dico(h, "passage");
            return new Dictionary<string, object>
            {
                { "hebergeur", new Dictionary<string, object> { { "pseudo", Json.Texte(h, "pseudo") }, { "etat", Json.Texte(h, "etat") } } },
                { "joueurs", Json.Textes(h, "joueurs").Count },
                { "relais", p != null && Json.Dico(p, "candidat") == null },
                { "demande", qui }
            };
        }

        // ---------------------------------------------------------------- qui peut entrer

        // Une demande d'entrée qu'on n'avait pas encore vue : la fenêtre clignote, et si ce PC
        // héberge ce serveur, ceux qui jouent la voient passer dans le chat.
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

        // Texte JSON sans caractère hors ASCII (\u00e9…) : la console du serveur le lit quel que soit l'encodage.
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

        // Accepter, refuser ou retirer un joueur (bouton de la page).
        async void DeciderAcces(string pseudo, string decision)
        {
            var s = actuel;
            if (s == null || string.IsNullOrEmpty(pseudo)) return;
            if (apercu) { Journal("[Appli] Aperçu : " + decision + " " + pseudo + " (rien n'est envoyé)."); return; }
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/acces/decider", new Dictionary<string, object>
                    { { "pseudo", pseudo }, { "decision", decision }, { "par", moi.Pseudo } }, null, null, 15000, s.Code));
                if (r.Code != 200) { Journal("[Appli] Le cloud n'a pas pris en compte ce choix (" + r.Code + ")."); return; }
                if (s != actuel) return;
                Journal("[Appli] " + pseudo + (decision == "accepter" ? " peut entrer sur " : decision == "refuser" ? " est refusé sur " : " est retiré de la liste de ") + s.Nom + ".");
                // Retiré ou refusé alors qu'il joue sur ce PC : il sort tout de suite.
                if (decision != "accepter" && jeton != null && serveur != null && !serveur.HasExited && entreeServeur != null
                    && joueurs.Any(j => string.Equals(j, pseudo, StringComparison.OrdinalIgnoreCase)))
                    try { entreeServeur.WriteLine("kick " + pseudo + " Tu n'es plus sur la liste de ce serveur."); } catch { }
                if (jeton == null) MajDistant(r.Donnees);
                else { var a = Json.Dico(r.Donnees, "acces"); if (a != null && distant != null) distant["acces"] = a; }
                EnvoyerEtat();
            }
            catch (Exception ex) { Journal("[Appli] Choix non envoyé : " + ex.Message); }
        }

        // Toutes les 5 minutes, l'appli se signale pour chaque serveur de la liste (sauf Sons of the
        // Forest). Minecraft : par le relais aussi, et un pseudo qui se connecte depuis la même connexion
        // internet entre sans demande. Le site reconnaît cette connexion (repères sans code, menu
        // « Mes serveurs ») ; Palworld s'arrête au jeton, qui suffit pour ça.
        async void SignalerAuRelais()
        {
            if (accesEnCours || apercu) return;
            accesEnCours = true;
            prochainSignalAcces = DateTime.Now.AddMinutes(5);
            try
            {
                foreach (var s in MesServeurs.Liste.Where(x => !x.Sotf).ToList())
                {
                    try
                    {
                        string pseudo = moi.Pseudo;
                        var r = await Task.Run(() => Nuage.Appeler("POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, null, null, 15000, s.Code));
                        // Sans VPS : une fois de plus en IPv4, l'adresse d'où ce joueur arrivera chez l'hôte.
                        if (s.SansVps) await Task.Run(() => Nuage.AppelerPar(System.Net.Sockets.AddressFamily.InterNetwork, "POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, 15000, s.Code));
                        if (s.Palworld || s.SansVps) continue;
                        string jetonIci = Json.Texte(r.Donnees, "jeton"), hote = Json.Texte(r.Donnees, "hote");
                        int port = (int)Json.Nombre(r.Donnees, "port");
                        if (r.Code != 200 || string.IsNullOrEmpty(jetonIci) || string.IsNullOrEmpty(hote) || port <= 0) continue;
                        await Task.Run(() => Nuage.SignalerParRelais(hote, port, jetonIci));
                    }
                    catch { }   // ancien Worker, relais injoignable : on réessaiera
                }
            }
            finally { accesEnCours = false; }
        }

        // Un joueur Bedrock (Floodgate : pseudo précédé d'un point) ne passe pas par l'aiguilleur du
        // relais, ni un joueur Java d'un serveur sans relais : l'appli qui héberge le compare à la
        // liste. Absent, il y est noté tout seul (plus de demande à accepter depuis le 21/12/2026) ;
        // refusé ou banni, il est expulsé.
        async void VerifierEntree(string nom)
        {
            var s = actuel;
            if (s == null || s.Sotf || s.Palworld || string.IsNullOrEmpty(nom) || apercu) return;
            if (!nom.StartsWith(".") && s.SurRelais) return;   // Java par le relais : déjà vérifié
            if (string.Equals(nom, moi.Pseudo, StringComparison.OrdinalIgnoreCase)) return;
            Dictionary<string, object> acces;
            try { acces = Json.Dico((await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code))).Donnees, "acces"); }
            catch { return; }   // cloud injoignable : on laisse jouer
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
                if (!refuse) return;   // réponse inattendue : on laisse jouer
            }
            if (jeton != null && serveur != null && !serveur.HasExited && entreeServeur != null)
                try { entreeServeur.WriteLine("kick " + nom + " Tu ne peux pas rejoindre ce serveur."); } catch { }
            Journal("[Appli] " + nom + " est refusé sur " + s.Nom + " : expulsé.");
        }

        void EnvoyerConsole()
        {
            if (aEnvoyer.Count == 0 || !pageprete) return;
            Poster(new Dictionary<string, object> { { "type", "console" }, { "lignes", aEnvoyer.ToArray() } });
            aEnvoyer.Clear();
        }

        void Ui(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        void Journal(string ligne)
        {
            historique.Add(ligne);
            if (historique.Count > MaxHistorique) historique.RemoveRange(0, historique.Count - MaxHistorique);
            aEnvoyer.Add(ligne);
            if (!apercu && (ligne.StartsWith("[Appli]") || ligne.StartsWith("[playit]") || ligne.StartsWith("> ")))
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
            if (nouvel == Etat.Arrete) debutEnLigne = 0;
            EnvoyerEtat();
        }

        // Barre de progression (synchro, mise à jour). Texte null : on la cache.
        void Progression(string texte, long fait, long total)
        {
            if (texte != null && texte != progTexte && jeton != null && prochainSignal > DateTime.Now.AddSeconds(3))
                prochainSignal = DateTime.Now.AddSeconds(1);   // nouvelle étape : les autres la voient vite
            progTexte = texte;
            progFait = fait;
            progTotal = total;
            if (texte == null || fait >= total || (DateTime.Now - derniereProg).TotalMilliseconds > 250)
            {
                derniereProg = DateTime.Now;
                EnvoyerEtat();
            }
        }

        void InfoPlayit(string etatTunnel, string message)
        {
            Ui(() =>
            {
                if (etatTunnel != null) playitEtat = etatTunnel;
                // Une erreur de l'adresse (antivirus, exe manquant…) reste affichée à l'hôte jusqu'au
                // prochain état de l'adresse : la ligne de détail ne se voit plus pendant l'hébergement.
                if (etatTunnel != null) erreurAdresse = etatTunnel == "erreur" ? message : null;
                if (etatTunnel != null) erreurAntivirus = etatTunnel == "erreur" && message.Contains(ConseilAntivirus);
                Journal("[playit] " + message);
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
                var derniere = SauvegardesLocales.Derniere(Ici.Sauvegardes);
                derniereSauvegarde = derniere == null ? null : derniere.Value.ToString("dd/MM/yyyy à HH:mm");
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
            // ES_CONTINUOUS (+ ES_SYSTEM_REQUIRED) : le PC ne se met pas en veille tant que le serveur tourne
            SetThreadExecutionState(oui ? 0x80000001u : 0x80000000u);
        }

        // Mémoire donnée à Java selon le PC : un quart de la RAM, entre 2 et 6 Go
        // (il faut en laisser à Minecraft quand l'hébergeur joue sur le même PC).
        static int MemoireJavaGo()
        {
            var m = new EtatMemoire { Taille = (uint)Marshal.SizeOf(typeof(EtatMemoire)) };
            if (!GlobalMemoryStatusEx(ref m)) return 4;
            int go = (int)(m.TotalPhys / (1024UL * 1024 * 1024));
            return Math.Max(2, Math.Min(6, go / 4));
        }

        void DemanderPseudo()
        {
            Poster(new Dictionary<string, object> { { "type", "pseudo" }, { "actuel", moi.Pseudo } });
        }

        void ChangerPseudo(string texte)
        {
            texte = (texte ?? "").Trim();
            if (!Regex.IsMatch(texte, "^[A-Za-z0-9_]{3,16}$")) { DemanderPseudo(); return; }
            moi.Pseudo = texte;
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

        // Fait clignoter la fenêtre dans la barre des tâches jusqu'à ce qu'on y revienne, sans lui
        // donner la main (on peut être en pleine partie).
        void Clignoter()
        {
            try
            {
                if (ContainsFocus || !IsHandleCreated) return;
                var c = new Clignotement { Taille = (uint)Marshal.SizeOf(typeof(Clignotement)), Fenetre = Handle, Drapeaux = 3 | 12 };   // FLASHW_ALL | FLASHW_TIMERNOFG
                FlashWindowEx(ref c);
            }
            catch { }
        }

        // Lien du site reçu alors que l'appli était déjà ouverte : elle passe devant et montre ce
        // serveur, si ce PC n'est pas occupé avec un autre (sinon il le dit dans le journal).
        void LienDuSite(string lien)
        {
            AttirerAttention();
            var l = LienCloudex.Lire(lien);
            if (l == null || l[0] == null || !initialise || !Connexion.Prete || LienDAilleurs(l)) return;
            var s = MesServeurs.Trouver(l[0]);
            if (s == null)
            {
                if (l[1] != null) AjouterCode(l[1], true);
                return;
            }
            if (actuel != null && actuel.Id == s.Id) return;
            if (PeutChanger()) ChoisirServeur(s);
            else Journal("[Appli] « " + s.Nom + " » (lien du site) s'affichera quand ce PC aura fini avec « " + actuel.Nom + " ».");
        }

        // Le lien vient du site d'une autre installation : son serveur n'est pas celui d'ici, même s'il a
        // le même nom. Dit au joueur, sauf sur un Cloudex sans serveur, dont l'accueil demande déjà un code.
        bool LienDAilleurs(string[] lien)
        {
            if (lien == null || lien[0] == null || lien[2] == Connexion.Installation) return false;
            if (!SansAttache) Poster(new Dictionary<string, object> { { "type", "lienServeur" }, { "refus", AutreInstallation } });
            return true;
        }

        void AttirerAttention()
        {
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
            }
            catch { }
        }

        // Données d'exemple pour vérifier l'interface sans lancer le serveur.
        // --apercu-vide : écran du premier lancement (aucun code) ; --apercu-arrete : serveur arrêté,
        // avec des joueurs qui ont essayé de le rejoindre (« Machin veut jouer »).
        void RemplirApercu()
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("--apercu-vide")) { EnvoyerEtat(); return; }
            var lagon = new InfosServeur
            {
                Id = "principal", Nom = "Survie Lagon", Tunnel = true,
                Adresses = new Dictionary<string, object>
                {
                    { "java", "minecraft.exemple.fr" }, { "bedrock", "exemple.wdn.gg" }, { "portBedrock", "443" }, { "nethernet", true },
                    { "playitJava", "exemple-java.tun.ply.gg:65397" }, { "playitBedrock", "exemple-bedrock.tun.ply.gg" }
                }
            };
            MesServeurs.Liste.Add(lagon);
            MesServeurs.Liste.Add(new InfosServeur
            {
                Id = "creatif", Nom = "Créatif", Tunnel = true,
                Adresses = new Dictionary<string, object>
                {
                    { "java", "creatif.exemple.fr" }, { "playitJava", "exemple-chose.joinmc.link" },
                    { "bedrock", "creatif.wdn.gg" }, { "portBedrock", "443" }, { "nethernet", true }
                }
            });
            MesServeurs.Liste.Add(new InfosServeur { Id = "test", Nom = "Test" });
            var foret = new InfosServeur { Id = "foret", Nom = "La forêt", Jeu = "sotf" };
            MesServeurs.Liste.Add(foret);
            etatsAutres["foret"] = Resume(new Dictionary<string, object>());
            // --apercu-joueurs : ouvert sur l'onglet Joueurs d'une partie de Sons of the Forest, lue dans serveurs\<id> de ce dossier.
            Action ongletJoueurs = () =>
            {
                if (args.Contains("--apercu-joueurs") && EstSotf) Poster(new Dictionary<string, object> { { "type", "onglet" }, { "nom", "joueurs" } });
            };
            if (args.Contains("--apercu-sotf"))
            {
                actuel = foret;
                Text = Chemins.NomAppli + " – " + foret.Nom;
                partieInstallee = "Normal 0 Days 15:01:02";
                jeuVu = true;
                Journal("[Appli] Partie « Normal 0 Days 15:01:02 » installée : dans Sons of the Forest, Multijoueur → Héberger → Continuer, puis la première de la liste.");
                Journal("[Appli] Sons of the Forest est lancé.");
                Journal("[Appli] Partie reprise du jeu : « Normal 0 Days 15:01:02 », sauvegardée le 20/10 à 17:06:09.");
                Journal("[Appli] Sauvegarde envoyée au cloud (génération 3).");
                ChangerEtat(Etat.EnLigne, PartieEnCours);
                ongletJoueurs();
                return;
            }
            etatsAutres["creatif"] = Resume(new Dictionary<string, object>
            {
                { "hebergeur", new Dictionary<string, object> { { "pseudo", "lucas889" }, { "etat", "enligne" }, { "joueurs", new[] { "lucas889", "Tom" } } } }
            });
            etatsAutres["test"] = Resume(new Dictionary<string, object>());
            if (args.Contains("--apercu-sans-adresse") || options.Serveur != null)
            {
                // Un serveur arrêté : Test, sans adresse (« Lui donner une adresse » de l'admin), ou
                // celui de --serveur= (creatif : « Retirer l'adresse »).
                actuel = (options.Serveur != null ? MesServeurs.Trouver(options.Serveur) : null) ?? MesServeurs.Trouver("test");
                Text = Chemins.NomAppli + " – " + actuel.Nom;
                detail = DetailRepos;
                Journal("[Appli] Prêt. " + DetailRepos);
                EnvoyerEtat();
                ongletJoueurs();
                return;
            }
            actuel = lagon;
            Text = Chemins.NomAppli + " – " + lagon.Nom;
            pluginsEnRetard = new List<string> { "Geyser 2.12.0 (build 1265)", "ViaVersion 5.12.1", "ViaBackwards 5.12.1" };
            if (args.Contains("--apercu-arrete"))
            {
                // Deux joueurs ont essayé de rejoindre Survie Lagon éteint, un autre le serveur Test.
                long t = Epoque();
                Func<string, long, Dictionary<string, object>> envie = (pseudo, minutes) =>
                    new Dictionary<string, object> { { "pseudo", pseudo }, { "quand", t - minutes * 60000 } };
                distant = new Dictionary<string, object> { { "generation", 1L }, { "maintenant", t }, { "envies", new object[] { envie("Tom", 3), envie("lucas889", 7) } } };
                etatsAutres["test"] = Resume(new Dictionary<string, object> { { "maintenant", t }, { "envies", new object[] { envie("Alex", 1) } } });
                Journal("[Appli] Prêt. Clique sur Démarrer pour lancer le serveur.");
                EnvoyerEtat();
                return;
            }
            // Qui peut entrer : une demande, un pote d'un nouvel endroit, la liste.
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
            adresseJava = "exemple-java.tun.ply.gg:65397";
            bedrockHote = "exemple.wdn.gg";
            bedrockPort = "443";
            consolesInstallees = true;
            consoleCompte = "Survie Lagon";
            joueurs.Add("Kenzo92");
            joueurs.Add(".lucas889");
            playitEtat = "ok";
            debutEnLigne = Epoque() - (72 * 60 + 14) * 1000L;
            Journal("[playit] Tunnel playit.gg prêt.");
            Journal("> say salut tout le monde");
            ChangerEtat(Etat.EnLigne, "Tunnel playit.gg prêt : tes potes peuvent se connecter.");
            ongletJoueurs();
        }

        // ---------------------------------------------------------------- cloud : qui héberge

        void TicNuage()
        {
            if (apercu || !Connexion.Prete) return;
            var t = DateTime.Now;
            if (migration && t >= prochaineMigration) MigrerConnexion();
            if (MesServeurs.Liste.Count > (actuel == null ? 0 : 1) && t >= prochainsAutres) SonderAutres();
            if (t >= prochainSignalAcces) SignalerAuRelais();
            if (moi.Phrase != null && !CompteEnCours && (t >= prochainCompte || SignatureCodes() != codesCompte)) SynchroCompte();
            if (actuel == null)
            {
                // Pas encore de serveur : l'appli peut quand même se mettre à jour avec l'ancienne clé.
                if ((!string.IsNullOrEmpty(Connexion.Cle) || Versions.Suivies) && etat == Etat.Arrete && t >= prochaineMaj) VerifierMaj();
                return;
            }
            if (t >= prochainesInfos && jeton == null) { var i = RafraichirInfos(); }
            if (t >= prochainsPersonnages) EnvoyerPersonnages();
            if (jeton != null) { if (t >= prochainSignal) Signal(); }
            else if (t >= prochainSondage) Sonder();
            // Pas pendant une synchro (dossier et plugins en train de changer). Quand un autre PC
            // héberge, ses envois ne changent pas les plugins (mis à jour à son démarrage) : l'heure suffit.
            if (!EstSotf && !EstPalworld && !pluginsEnCours && !majPluginsEnCours && etat != Etat.Synchro && distant != null
                && (t >= prochainsPlugins || (Mode() != "autre" && Json.Nombre(distant, "generation") != pluginsGeneration)))
                VerifierPlugins();

            if (EstSotf && t >= prochainJeu) SurveillerJeu();
            if (EstPalworld && serveur != null && apiPalworld != null && !palworldEnCours && t >= prochainPalworld) SurveillerPalworld();
            SurveillerVide(t);
            SuivrePreGeneration(t);
            if (etat == Etat.EnLigne && jeton != null && !passage && t >= prochaineSynchro)
            {
                if (EstSotf) EnvoyerPartie();
                else SynchroPeriodique();
            }
            if (envoiRate && etat == Etat.Arrete && jeton != null && t >= prochainEssaiEnvoi) ReessayerEnvoi();
            if (etat == Etat.Arrete && jeton == null && !relais && !prechargeEnCours && t >= prochaineMaj) VerifierMaj();
            if (t >= prochainStockage && StockageVisible && CompteCloudflare.Relie) SurveillerStockage();
            if (etat == Etat.Arrete && jeton == null && t >= prochaineMajCloud && Connexion.Installation != null && EstAdmin) MettreCloudAJour();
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
                AttirerAttention();
            }
            RecevoirDAvance(t);
            if (t >= prochainCacheJava)
            {
                prochainCacheJava = t.AddMinutes(1);
                CacheJavaEnAttente();
            }
            if (relais && t >= prochainBattement) Battement();
            if (relais && !prechargeEnCours && (t - relaisDepuis).TotalMinutes > 10)
            {
                alerte = "Le passage de main n'a pas abouti : l'autre PC n'a pas fini d'envoyer le monde.";
                Renoncer();   // sinon la place nous resterait réservée alors qu'on ne démarre plus
            }
        }

        void NuageOk()
        {
            if (erreurNuage == null) return;
            erreurNuage = null;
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
                if (!codeRefuse) Journal("[Appli] Le code d'accès de ce serveur est refusé : l'admin l'a peut-être changé.");
                codeRefuse = true;
            }
            else if (erreurNuage == null) Journal("[Appli] Le cloud ne répond pas : " + ex.Message);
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
                var r = await Task.Run(() => Nuage.Appeler("GET", "/etat", null, null, null, 15000, s.Code));
                RetenirEtat(s.Id, r.Donnees);
                if (s != actuel) return;   // on a changé de serveur pendant l'appel
                NuageOk();
                if (jeton == null) MajDistant(r.Donnees);
                if (!s.Sotf) SignalerEnvies(s.Id, r.Donnees);
                if (premierSondage)
                {
                    premierSondage = false;
                    var h = Hebergeur();
                    Journal(h == null ? "[Appli] Personne n'héberge " + s.Nom + " en ce moment."
                        : "[Appli] " + s.Nom + " est hébergé par " + Json.Texte(h, "pseudo") + ".");
                    // Une action lancée toute seule (--auto, --synchro-seule, --maj-plugins) héberge ou
                    // réécrit le monde : seulement sur le serveur nommé par --serveur, jamais sur celui
                    // affiché à sa place (inconnu de ce PC, ou pas encore ajouté). Voir Options.ActionPermise.
                    bool actionDemandee = options.Auto || options.SynchroSeule || options.MajPlugins;
                    if (!autoLance && actionDemandee && !Options.ActionPermise(options.Serveur, s.Id, options.MajPlugins))
                    {
                        string option = options.Auto ? "--auto" : options.MajPlugins ? "--maj-plugins" : "--synchro-seule";
                        bool inconnu = options.Serveur != null && MesServeurs.Trouver(options.Serveur) == null;
                        Journal("[Appli] " + option + " ne vise que le serveur donné par --serveur=<id>"
                            + (options.Serveur == null ? "" : " (« " + options.Serveur + " » n'est pas "
                                + (inconnu ? "connu de ce PC)" : "celui affiché)"))
                            + " : rien n'est fait sur " + s.Nom + ".");
                        // --fermer-apres : un serveur que ce PC ne connaît pas, et qu'aucun code ne va
                        // ajouter, ne sera jamais affiché. On ferme, pour qu'un essai ne reste pas bloqué.
                        if (options.FermerApres && inconnu && options.CodeTest == null && options.CodeLien == null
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

        // Palworld : dans la liste des joueurs, l'avatar de chacun est son meilleur pal, comme sur la page du
        // serveur (pas de skin dans ce jeu). Lu dans la vue publique du Worker (/public/joueurs, nom du
        // joueur et espèce de son premier pal), une fois par génération du monde.
        string palsLus;   // « <serveur>/<génération> » déjà lus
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
            catch (Exception) { if (palsLus == cle) palsLus = null; }   // réessayé au prochain sondage
        }

        void MajDistant(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("generation")) return;
            distant = d;
            if (actuel != null && !actuel.Sotf && !actuel.Palworld) SignalerDemandes(actuel.Id, d);
            if (actuel != null && actuel.Palworld) ChargerPalsJoueurs();
            var h = Hebergeur();
            if (relais)
            {
                // Le renoncement au bout de 10 min (TicNuage) compte depuis la dernière avancée du passage
                // de main : l'hébergeur change d'état (en jeu, arrêt, envoi) ou le monde du cloud avance.
                string avancee = Json.Texte(h, "etat") + "/" + Json.Nombre(d, "generation");
                if (avancee != relaisAvancee) { relaisAvancee = avancee; relaisDepuis = DateTime.Now; }
                var r = Json.Dico(d, "reserve");
                var p = Json.Dico(h, "passage");
                if (h == null && EstMoi(r))
                {
                    // La place nous est réservée : on démarre dès que l'appli est libre (sinon au prochain sondage).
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
            else if (options.AutoRelais && jeton == null && etat == Etat.Arrete && h != null && !EstMoi(h))
            {
                var p = Json.Dico(h, "passage");
                if (p != null && Json.Dico(p, "candidat") == null) PrendreRelais();
            }
            if (!rattrapageFait && jeton == null && etat == Etat.Arrete && !majEnCours && synchro.EnvoiEnAttente && DateTime.Now >= prochainRattrapage) Rattraper();
            EnvoyerEtat();
        }

        async void Signal()
        {
            if (signalEnCours || jeton == null) return;
            signalEnCours = true;
            prochainSignal = DateTime.Now.AddSeconds(passage || transfert || progTexte != null ? 3 : 20);
            string j = jeton;
            // « plugins », « reglages », « retour » : les autres PC ne doivent pas croire que le serveur démarre.
            var corps = new Dictionary<string, object>
            {
                { "jeton", j }, { "etat", majPluginsEnCours ? "plugins" : reglagesEnCours ? "reglages" : retourEnCours ? "retour" : NomsEtats[(int)etat] },
                { "joueurs", joueurs.ToArray() }
            };
            // Étape et pourcentage de la barre de ce PC (récupération, vérification, envoi du monde) :
            // la page du serveur et les autres PC les montrent (« récupération du monde · 45 % »).
            if (progTexte != null)
                corps["avancement"] = new Dictionary<string, object> {
                    { "texte", progTexte.TrimEnd('…', '.', ' ') },
                    { "part", progTotal > 0 ? Math.Round(Math.Min(100.0, progFait * 100.0 / progTotal)) : 0.0 } };
            // Diagnostic de l'adresse : les autres PC et la page du serveur disent pourquoi c'est injoignable.
            if (souciAdresse != null)
                corps["souci"] = new Dictionary<string, object> { { "code", souciAdresse.Code }, { "texte", DiagnosticAdresse.PourLesAutres[souciAdresse.Code] } };
            // Exe de l'adresse retiré ou refusé par l'antivirus : personne n'entre non plus (tuile « Bloqué »).
            else if (erreurAntivirus && etat == Etat.EnLigne && directEtat != "actif")
                corps["souci"] = new Dictionary<string, object> { { "code", "exe" }, { "texte", DiagnosticAdresse.PourLesAutres["exe"] } };
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/signal", corps, null, null, 15000));
                NuageOk();
                if (jeton != j) return;
                MajDistant(r.Donnees);
                if (Json.Vrai(r.Donnees, "perdu")) VerrouPerdu();
                else VerifierPassage();
            }
            catch (Exception ex) { NuageKo(ex); }
            finally { signalEnCours = false; }
        }

        // Réserve le serveur pour ce PC. Renvoie la génération du monde dans le cloud, ou -1.
        async Task<long> Prendre(string texte, bool heberger = false, bool malgre = false)
        {
            ChangerEtat(Etat.Synchro, texte);
            ReponseNuage r;
            // coupureConnue : cette appli sait faire confirmer quand l'hébergeur d'avant a été coupé
            // (pas Sons of the Forest, qu'on n'adapte plus : il passe comme avant).
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", moi.Pseudo }, { "ancien", synchro.DernierJeton },
                { "coupureConnue", !EstSotf }, { "malgreCoupure", malgre } };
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
                var h = Hebergeur();
                var reserve = Json.Dico(distant, "reserve");
                var coupure = Json.Dico(distant, "coupure");
                if (Json.Vrai(r.Donnees, "refusCoupure") && coupure != null)
                {
                    // L'hébergeur d'avant a été coupé sans envoyer son monde : pour héberger, la page fait
                    // confirmer ; le reste (plugins, réglages, rattrapage de ce PC) attend son retour.
                    ChangerEtat(Etat.Arrete, Json.Texte(coupure, "pseudo") + " a été coupé sans envoyer son monde : attends qu'il rouvre Cloudex.");
                    if (heberger) Poster(new Dictionary<string, object> { { "type", "confirmerCoupure" } });
                    return -1;
                }
                ChangerEtat(Etat.Arrete, h != null ? Json.Texte(h, "pseudo") + " héberge déjà le serveur."
                    : "La place est réservée à " + Json.Texte(reserve, "pseudo") + " (passage de main en cours).");
                return -1;
            }
            jeton = Json.Texte(r.Donnees, "jeton");
            synchro.DernierJeton = jeton;
            synchro.SauverEtat();
            perdu = false;
            prochainSignal = DateTime.Now.AddSeconds(20);
            return Json.Nombre(r.Donnees, "generation");
        }

        // « ajour » : ce PC et le cloud ont le même monde (rattrapage d'une partie coupée fini).
        async Task Liberer(bool passer, bool ajour = false)
        {
            string j = jeton;
            jeton = null;
            passage = false;
            if (j == null) return;
            var corps = new Dictionary<string, object> { { "jeton", j }, { "passer", passer }, { "ajour", ajour } };
            // Trois essais : sans cet appel, le cloud ne libère qu'au bout de 3 min et, dans un passage
            // de main, sans rien réserver au repreneur (il verrait « annulé », serveur éteint).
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
            if (EstSotf)
            {
                alerte = qui + " a repris la partie pendant que ce PC n'arrivait plus à joindre le cloud : ce que tu joues depuis le dernier envoi ne partira pas. Quitte la partie et rejoins " + qui + ".";
                Journal("[Appli] " + alerte);
                partieInstallee = null;
                jeuVu = false;
                EmpecherVeille(false);
                if (etat == Etat.EnLigne) MettreDeCoteSotf(alerte);
                EnvoyerEtat();
                return;
            }
            alerte = qui + " a repris le serveur pendant que ce PC n'arrivait plus à joindre le cloud. " + (majPluginsEnCours
                ? "La mise à jour des plugins n'a pas été envoyée : elle se fera à son démarrage."
                : reglagesEnCours ? "Les réglages n'ont pas été changés : refais-le quand le serveur sera libre."
                : retourEnCours ? "Le monde n'est pas revenu à la sauvegarde : refais-le quand le serveur sera libre."
                : "Ce PC arrête d'héberger ; ta partie depuis le dernier envoi est gardée dans le dossier « sauvegardes ».");
            Journal("[Appli] " + alerte);
            if (serveur != null && !serveur.HasExited && etat != Etat.Arret)
            {
                var t = Arreter(qui + " a repris le serveur : reconnecte-toi, même adresse.");
            }
            // Serveur déjà arrêté, envoi raté en attente d'un nouvel essai : il n'y aura plus d'essai
            // (plus de jeton), le monde de ce PC est mis de côté tout de suite.
            else if (envoiRate && etat == Etat.Arrete) MettreDeCoteApresPerte(alerte);
            EnvoyerEtat();
        }

        // Verrou perdu entre deux essais d'envoi (serveur arrêté, « envoi raté ») : le monde de ce PC
        // est gardé dans « sauvegardes » et l'appli revient à l'arrêt, libre d'héberger de nouveau.
        async void MettreDeCoteApresPerte(string fin)
        {
            ChangerEtat(Etat.Envoi, "Le monde de ce PC est gardé dans « sauvegardes »…");
            try { await MettreDeCote(true); }
            catch (Exception ex) { Journal("[Appli] Le monde de ce PC n'a pas pu être mis de côté : " + ex.Message); }
            ChangerEtat(Etat.Arrete, fin);
            if (fermetureDemandee) Close();
        }

        // Sons of the Forest, verrou perdu en pleine partie : la partie de ce PC est mise de côté
        // avant de revenir à l'arrêt, pour qu'un nouvel hébergement ne commence pas pendant ce temps.
        async void MettreDeCoteSotf(string fin)
        {
            ChangerEtat(Etat.Envoi, "La partie de ce PC est gardée dans « sauvegardes »…");
            try { await MettreDeCote(true); }
            catch (Exception ex) { Journal("[Appli] La partie de ce PC n'a pas pu être mise de côté : " + ex.Message); }
            ChangerEtat(Etat.Arrete, fin);
            if (fermetureDemandee) Close();
        }

        // ---------------------------------------------------------------- démarrage

        async void Demarrer()
        {
            bool malgre = malgreCoupure;
            malgreCoupure = false;
            if (etat != Etat.Arrete || jeton != null || majEnCours || creationEnCours || apercu) return;
            if (!Connexion.Prete || actuel == null) return;
            if ((DateTime.Now - finAnnulation).TotalSeconds < SecondesAvantAnnuler) return;
            if (string.IsNullOrEmpty(moi.Pseudo)) { DemanderPseudo(); return; }
            if (!MajAppli.Installee())
            {
                ChangerEtat(Etat.Arrete, "L'appli n'a pas fini de s'installer (Java, tunnel) : attends la fin de la mise à jour.");
                prochaineMaj = DateTime.Now;
                return;
            }
            // Sans VPS : la box d'abord, avant de réserver le serveur et de récupérer le monde.
            if (BoxAVerifier()) { VerifierBox(() => { malgreCoupure = malgre; Demarrer(); }); return; }
            relais = false;
            passage = transfert = passageExpire = false;
            if (EstSotf) { DemarrerSotf(); return; }
            demarrageEnCours = true;
            demarrageAnnule = false;
            debutDemarrage = DateTime.Now;
            var annulation = new CancellationTokenSource();
            annulDemarrage = annulation;
            PlusTard(SecondesAvantAnnuler, () => { if (demarrageEnCours) EnvoyerEtat(); });   // le bouton devient « Annuler »
            dureesLancement.Clear();
            chronoLancement.Restart();
            try
            {
                long generation = await Reserver(true, malgre);
                if (generation < 0) return;
                NoterDuree("réservation");
                // Le monde récupéré en avance (passage de main) : on le laisse finir, la place est à nous.
                while (prechargeEnCours) await Task.Delay(500);
                if (await DemarrageAbandonne()) return;
                if (!await SynchroniserAvant(generation, annulation.Token) || VerrouLache() || await DemarrageAbandonne()) return;
                NoterDuree("monde");
                if (EstPalworld)
                {
                    if (!await InstallerPalworld() || VerrouLache() || await DemarrageAbandonne()) return;
                    // Connexion directe : port de la box vérifié avant le lancement (le port du jeu doit
                    // être libre pour recevoir la sonde du relais).
                    await PreparerDirectPalworld();
                    if (VerrouLache() || await DemarrageAbandonne()) { FermerDirect(); return; }
                    NoterDuree("mise à jour et port");
                    demarrageEnCours = false;
                    LancerPalworld();
                    return;
                }
                await MettreAJourPlugins();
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
                if (serveur == null && SansVps) FermerDirect();   // pas lancé : le port essayé se referme
            }
        }

        void NoterDuree(string etape)
        {
            dureesLancement.Add(etape + " " + (chronoLancement.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
            chronoLancement.Restart();
        }

        // Serveur prêt : où est passé le temps, pour la prochaine fois qu'un lancement paraît long.
        void DireDurees(string derniere)
        {
            NoterDuree(derniere);
            Journal("[Appli] Durées du lancement : " + string.Join(", ", dureesLancement) + ".");
            dureesLancement.Clear();
        }

        // Personne n'héberge et le monde a avancé chez un autre : ce PC, s'il l'a déjà hébergé, reçoit
        // d'avance ce qui lui manque (des centaines de Mo après une soirée), sans toucher à son monde. Le
        // prochain « Héberger » n'a plus qu'à le mettre en place.
        void RecevoirDAvance(DateTime t)
        {
            if (EstSotf || etat != Etat.Arrete || jeton != null || relais || majEnCours || creationEnCours || envoiRate
                || prechargeEnCours || synchroEnCours || fermetureDemandee || distant == null || Hebergeur() != null) return;
            if (t < prochaineAvance || (avance != null && !avance.IsCompleted)) return;
            var sync = synchro;
            long generation = Json.Nombre(distant, "generation");
            if (sync == null || sync.Local == null || sync.EnvoiEnAttente || generation <= sync.Local.Generation || generation == avanceGeneration) return;
            avanceGeneration = generation;
            var annulation = annulAvance = new CancellationTokenSource();
            avance = Task.Run(() =>
            {
                try
                {
                    long recus = sync.RecevoirDAvance(generation, annulation.Token);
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
        // Ce qui est déjà reçu y reste et resservira.
        async Task ArreterAvance()
        {
            if (annulAvance != null) annulAvance.Cancel();
            avanceGeneration = -1;
            if (avance != null) await avance;
        }

        // « Annuler » pendant la préparation d'un démarrage (clic par erreur sur « Héberger chez
        // moi ») : l'étape en cours finit (une récupération du monde coupée au milieu laisserait un
        // monde à moitié à jour), puis la place est rendue. Le serveur n'a pas tourné : rien n'est
        // envoyé au cloud, aucune génération n'est publiée, le monde de ce PC est celui du cloud.
        void AnnulerDemarrage()
        {
            if (!Annulable()) return;
            demarrageAnnule = true;
            if (annulDemarrage != null) annulDemarrage.Cancel();   // récupération du monde coupée tout de suite
            Journal("[Appli] Démarrage annulé.");
            ChangerEtat(Etat.Synchro, "Annulation du démarrage…");
        }

        bool Annulable()
        {
            return demarrageEnCours && !demarrageAnnule && etat == Etat.Synchro
                && (DateTime.Now - debutDemarrage).TotalSeconds >= SecondesAvantAnnuler - 0.1;
        }

        // Vrai si le démarrage a été annulé : la place est alors rendue et ce PC repasse à l'arrêt.
        async Task<bool> DemarrageAbandonne()
        {
            if (!demarrageAnnule) return false;
            await Liberer(false);
            finAnnulation = DateTime.Now;
            Journal("[Appli] Démarrage annulé, place rendue : rien n'a été envoyé au cloud.");
            ChangerEtat(Etat.Arrete, "Démarrage annulé. Rien n'a changé.");
            return true;
        }

        // Réserve le serveur pour ce PC, clé playit et adresses relues avant (l'admin a pu les
        // changer). Renvoie la génération du monde dans le cloud, ou -1.
        // « heberger » : réservation pour héberger (pas les plugins, réglages ou retour à une sauvegarde) :
        // si l'hébergeur d'avant a été coupé, la page fait confirmer ; « malgre » : c'est confirmé.
        async Task<long> Reserver(bool heberger = false, bool malgre = false)
        {
            alerte = null;
            ChangerEtat(Etat.Synchro, "Réservation du serveur…");
            await RafraichirInfos();
            if (codeRefuse)
            {
                ChangerEtat(Etat.Arrete, "Le code d'accès de ce serveur est refusé : demande le nouveau code à l'admin.");
                return -1;
            }
            long generation = await Prendre("Réservation du serveur…", heberger, malgre);
            // Relue une fois la place prise : l'admin a pu retirer l'adresse juste avant
            // (/admin/liberer revérifie après coup que personne n'a pris la place).
            if (generation >= 0) await RafraichirInfos();
            return generation;
        }

        // Le verrou a été perdu pendant une étape (repris par un autre PC) : ce PC s'arrête là.
        bool VerrouLache()
        {
            if (!perdu && jeton != null) return false;
            ChangerEtat(Etat.Arrete, alerte ?? "Le serveur a été repris par quelqu'un d'autre.");
            return true;
        }

        // Plugins du serveur remis à leur dernière version avant de le lancer (voir
        // Plugins.MettreAJour) : seulement celles déjà téléchargées d'avance. Les autres le sont
        // pendant la partie et mises au prochain démarrage. Sans réponse de GeyserMC ou de Hangar,
        // le serveur se lance avec les plugins qu'il a.
        async Task MettreAJourPlugins()
        {
            string dossier = Ici.Dossier;
            ChangerEtat(Etat.Synchro, "Mise à jour de Paper et des plugins…");
            var plusTard = new List<Plugins.AFaire>();
            try
            {
                var faits = await Task.Run(() => Plugins.MettreAJour(dossier, plusTard));
                if (faits.Count > 0) Journal("[Appli] Plugins mis à jour : " + string.Join(", ", faits) + ".");
                if (plusTard.Count == 0) PluginsAJour();
            }
            catch (Exception ex) { Journal("[Appli] Plugins pas mis à jour pour l'instant (lancement avec ceux du monde) : " + ex.Message); }
            if (plusTard.Count > 0) PrechargerPlugins(plusTard);
        }

        // Téléchargement en arrière-plan des nouvelles versions, pour le prochain démarrage.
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

        // « Mettre à jour les plugins », quand personne n'héberge : réserve le serveur, remplace
        // les plugins en retard dans le monde du cloud et rend la place. Ni lancement ni
        // récupération du monde sur ce PC, qui peut avoir des générations de retard : seuls les
        // nouveaux plugins sont téléchargés et envoyés. Tout le monde les a au prochain démarrage.
        // « Ouvrir aux consoles » (admin, ouvrirConsoles) passe par le même chemin : l'extension
        // MCXboxBroadcast est ajoutée au monde du cloud en plus des plugins en retard.
        async void MajPluginsSeule()
        {
            bool consoles = ouvrirConsoles;
            ouvrirConsoles = false;
            if (etat != Etat.Arrete || jeton != null || majEnCours || majPluginsEnCours || retourEnCours || creationEnCours || relais || envoiRate || apercu) return;
            if (!Connexion.Prete || actuel == null) return;
            if (string.IsNullOrEmpty(moi.Pseudo)) { DemanderPseudo(); return; }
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
            try { await MajPluginsEtapes(consoles); }
            finally { majPluginsEnCours = false; ouvrirConsoles = false; }
            EnvoyerEtat();
            FinMajPlugins();
        }

        async Task MajPluginsEtapes(bool consoles)
        {
            long generation = await Reserver();
            if (generation < 0) return;
            prochainSignal = DateTime.Now;   // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            string j = jeton, pseudo = moi.Pseudo;
            string dossier = Ici.Envoi + "-plugins";
            Manifeste base_ = null, publie = null;
            var nouveaux = new Dictionary<string, string>();
            List<string> faits = null;
            string erreur = null;
            ChangerEtat(Etat.Synchro, consoles ? "Ajout de MCXboxBroadcast au serveur…" : "Recherche de mises à jour des plugins (Geyser, ViaVersion)…");
            try
            {
                faits = await Task.Run(() =>
                {
                    var noms = new List<string>();
                    if (generation <= 0)   // cloud vide : pas de plugins à mettre à jour
                    {
                        if (consoles) throw new Exception("le serveur n'a pas encore de monde dans le cloud : héberge-le une fois d'abord");
                        return noms;
                    }
                    base_ = sync.Telecharger(generation);
                    if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
                    var derniers = Plugins.Derniers();
                    var retard = Plugins.EnRetard(rel =>
                    {
                        Fichier f;
                        return base_.Fichiers.TryGetValue(rel.Replace('\\', '/'), out f) ? f.H : null;
                    }, derniers);
                    // L'extension des consoles n'est pas encore dans le monde : EnRetard l'ignore.
                    if (consoles && !base_.Fichiers.ContainsKey(Consoles.Fichier.Replace('\\', '/')))
                    {
                        var ext = derniers.FirstOrDefault(p => p.Fichier == Consoles.Fichier);
                        if (ext == null) throw new Exception("MCXboxBroadcast introuvable sur GitHub pour l'instant");
                        retard.Add(ext);
                    }
                    foreach (var p in retard)
                    {
                        string texte = "Téléchargement de " + p.Nom + "…";
                        string chemin = Path.Combine(dossier, Path.GetFileName(p.Fichier));
                        Web.Fichier(p.Url, chemin, p.Sha256, (fait, total) => Ui(() => Progression(texte, fait, total)), CancellationToken.None);
                        nouveaux[p.Fichier.Replace('\\', '/')] = chemin;
                        noms.Add(p.Nom);
                    }
                    return noms;
                });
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
            if (erreur != null)
            {
                Journal((consoles ? "[Appli] Consoles pas ouvertes : " : "[Appli] Plugins pas mis à jour : ") + erreur);
                ChangerEtat(Etat.Arrete, (consoles ? "MCXboxBroadcast n'a pas pu être ajouté (" : "Les plugins n'ont pas pu être mis à jour (")
                    + erreur + "). Réessaie dans un moment.");
                return;
            }
            PluginsAJour();
            if (consoles && publie != null)
            {
                consolesInstallees = true;
                pluginsManifeste = publie;
                Journal("[Appli] MCXboxBroadcast ajouté au serveur (génération " + publie.Generation + ") : héberge-le pour connecter son compte console.");
                ChangerEtat(Etat.Arrete, "Serveur ouvert aux consoles. Héberge-le maintenant pour connecter son compte Microsoft.");
                return;
            }
            if (faits.Count == 0)
            {
                Journal("[Appli] Plugins déjà à leur dernière version.");
                ChangerEtat(Etat.Arrete, "Les plugins sont déjà à leur dernière version.");
                return;
            }
            pluginsManifeste = publie;   // la vérification de la nouvelle génération n'a pas à le relire
            Journal("[Appli] Plugins mis à jour pour tout le monde (génération " + publie.Generation + ") : " + string.Join(", ", faits) + ".");
            ChangerEtat(Etat.Arrete, "Plugins mis à jour pour tout le monde : " + string.Join(", ", faits) + ".");
        }

        // Fin d'une mise à jour des plugins, réussie ou non : fermeture demandée pendant l'envoi,
        // ou --maj-plugins --fermer-apres.
        void FinMajPlugins()
        {
            if (etat != Etat.Arrete || jeton != null || envoiRate) return;
            if (fermetureDemandee || (options.MajPlugins && options.FermerApres)) { fermetureForcee = true; Close(); }
        }

        // ---------- Réglages du serveur (section « Réglages ») ----------
        // Vérification des comptes Minecraft (online-mode de server.properties) et logo affiché dans
        // la liste des serveurs du jeu (server-icon.png, 64 × 64). Lus dans le dossier de ce PC
        // quand il héberge, sinon dans la dernière génération du cloud. Changés dans le dossier
        // quand ce PC héberge (pris en compte au prochain démarrage du serveur), ou dans le cloud
        // quand personne n'héberge, comme « Mettre à jour les plugins » (réserve, remplace, rend).
        const string FichierLogo = "server-icon.png";

        async void LireReglages()
        {
            if (actuel == null || EstSotf || EstPalworld) return;
            var s = actuel;
            bool dossierLocal = apercu || Mode() == "moi";
            long generation = apercu ? 0 : Json.Nombre(distant, "generation");
            var ici = Ici;
            var sync = synchro;
            var connu = pluginsManifeste;
            var reponse = new Dictionary<string, object> { { "type", "reglages" }, { "serveur", s.Id }, { "generation", generation } };
            try
            {
                var lus = await Task.Run(() =>
                {
                    if (dossierLocal)
                        return new[] { LirePartage(Path.Combine(ici.Dossier, "server.properties")), LirePartage(Path.Combine(ici.Dossier, FichierLogo)) };
                    if (generation <= 0) return null;   // pas encore de monde dans le cloud
                    var local = sync.Local;
                    var m = local != null && local.Generation == generation ? local
                        : connu != null && connu.Generation == generation ? connu : sync.Telecharger(generation);
                    string cache = Path.Combine(Chemins.Cache, "reglages", s.Id);
                    var utilises = new HashSet<string>();
                    var lire = FichesJoueurs.LecteurCloud(m, sync.Arbre, cache, utilises);
                    var lus_ = new[] { lire("server.properties"), lire(FichierLogo) };
                    FichesJoueurs.Menage(cache, utilises);
                    return lus_;
                });
                if (s != actuel) return;
                if (lus == null || lus[0] == null) reponse["vide"] = true;
                else
                {
                    reponse["verifComptes"] = Propriete(lus[0], "online-mode") != "false";   // vrai par défaut dans Minecraft
                    reponse["logo"] = lus[1] == null ? null : "data:image/png;base64," + Convert.ToBase64String(lus[1]);
                    reponse["description"] = Desechapper(Propriete(lus[0], "motd") ?? "");
                }
            }
            catch (Exception ex) { reponse["erreur"] = ex.Message; }
            if (s == actuel) Poster(reponse);
        }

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

        static readonly Encoding Iso = Encoding.GetEncoding("ISO-8859-1");   // server.properties

        static string Propriete(byte[] proprietes, string cle)
        {
            var m = Regex.Match(Iso.GetString(proprietes), "(?m)^\\s*" + Regex.Escape(cle) + "\\s*=\\s*(.*?)\\s*$");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Valeur de server.properties telle qu'écrite (\uXXXX, \:, \\…) remise en texte.
        static string Desechapper(string valeur)
        {
            return Regex.Replace(valeur, @"\\(u[0-9a-fA-F]{4}|.)", m =>
            {
                string e = m.Groups[1].Value;
                if (e.Length == 5) return ((char)Convert.ToInt32(e.Substring(1), 16)).ToString();
                return e == "n" ? "\n" : e == "t" ? "\t" : e == "r" ? "" : e == "f" ? "" : e;
            });
        }

        // Ce que la page demande de changer dans server.properties.
        static byte[] ProprietesChangees(byte[] proprietes, bool? verif, string description)
        {
            if (verif != null) proprietes = AvecPropriete(proprietes, "online-mode", verif.Value ? "true" : "false");
            if (description != null) proprietes = AvecPropriete(proprietes, "motd", Creation.Propriete(description));
            return proprietes;
        }

        // server.properties avec « cle=valeur » à la place de la ligne existante (ou à la fin).
        static byte[] AvecPropriete(byte[] proprietes, string cle, string valeur)
        {
            string texte = Iso.GetString(proprietes);
            var re = new Regex("(?m)^\\s*" + Regex.Escape(cle) + "\\s*=.*?(?=\\r?$)");
            if (re.IsMatch(texte)) texte = re.Replace(texte, m => cle + "=" + valeur, 1);   // évaluateur : un « $ » de la valeur reste tel quel
            else texte += (texte.Length == 0 || texte.EndsWith("\n") ? "" : "\n") + cle + "=" + valeur + "\n";
            return Iso.GetBytes(texte);
        }

        // message : « verifComptes » (booléen), « logo » (PNG en base64, "" pour le retirer) et/ou
        // « description » (motd ; vide : le nom du serveur, comme à la création).
        // La page attend toujours une réponse « reglagesChanges ».
        async void ChangerReglages(Dictionary<string, object> message)
        {
            if (actuel == null || EstSotf || EstPalworld || apercu)
            {
                Poster(new Dictionary<string, object> { { "type", "reglagesChanges" }, { "erreur", apercu ? "pas dans l'aperçu" : "pas pour ce serveur" } });
                return;
            }
            bool? verif = message.ContainsKey("verifComptes") ? (bool?)Json.Vrai(message, "verifComptes") : null;
            byte[] logo = null;
            bool changeLogo = message.ContainsKey("logo");
            string description = null;
            if (message.ContainsKey("description"))
            {
                description = Regex.Replace(Json.Texte(message, "description") ?? "", @"\s+", " ").Trim();
                if (description.Length > 100) description = description.Substring(0, 100);
                if (description.Length == 0) description = actuel.Nom;
            }
            var changements = new Changements { Verif = verif, ChangeLogo = changeLogo, Description = description };
            string erreur = null;
            if (changeLogo && Json.Texte(message, "logo") != "")
            {
                try
                {
                    logo = Convert.FromBase64String(Json.Texte(message, "logo") ?? "");
                    using (var image = Image.FromStream(new MemoryStream(logo)))
                        if (logo.Length > 256 * 1024 || !image.RawFormat.Equals(System.Drawing.Imaging.ImageFormat.Png) || image.Width != 64 || image.Height != 64)
                            erreur = "le logo doit être une image PNG de 64 × 64";
                changements.Logo = logo;
                }
                catch { erreur = "image illisible"; }
            }
            if (erreur == null && verif == null && !changeLogo && description == null) erreur = "rien à changer";
            string mode = Mode();
            if (erreur == null)
            {
                if (mode == "moi") erreur = ReglagesLocaux(changements);
                else if (mode == "autre") erreur = "quelqu'un héberge le serveur : seul lui peut changer les réglages en ce moment";
                else if (synchro.EnvoiEnAttente) erreur = "ce PC a encore une partie à envoyer au cloud : héberge le serveur une fois d'abord";
                else if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                    erreur = "l'appli est occupée, réessaie dans un instant";
                else if (string.IsNullOrEmpty(moi.Pseudo)) { DemanderPseudo(); erreur = "choisis d'abord ton pseudo"; }
                else
                {
                    reglagesEnCours = true;
                    try { erreur = await ReglagesCloud(changements); }
                    finally { reglagesEnCours = false; }
                    EnvoyerEtat();
                    FinMajPlugins();
                }
            }
            if (erreur == null) LireReglages();
            Poster(new Dictionary<string, object> { { "type", "reglagesChanges" }, { "erreur", erreur }, { "local", mode == "moi" } });
        }

        class Changements
        {
            public bool? Verif;          // vérification des comptes (online-mode)
            public bool ChangeLogo;      // Logo null : retiré
            public byte[] Logo;
            public string Description;   // motd, null : inchangée
            public bool Proprietes { get { return Verif != null || Description != null; } }
        }

        // Ce PC héberge : le serveur ne lit ces fichiers qu'au démarrage.
        string ReglagesLocaux(Changements c)
        {
            if (etat != Etat.EnLigne || jeton == null || passage) return "attends que le serveur soit en ligne";
            try
            {
                string dossier = Ici.Dossier;
                if (c.Proprietes)
                {
                    string chemin = Path.Combine(dossier, "server.properties");
                    var proprietes = LirePartage(chemin);
                    if (proprietes == null) return "server.properties introuvable dans le dossier du serveur";
                    EcrirePartage(chemin, ProprietesChangees(proprietes, c.Verif, c.Description));
                }
                if (c.ChangeLogo)
                {
                    string chemin = Path.Combine(dossier, FichierLogo);
                    if (c.Logo != null) EcrirePartage(chemin, c.Logo);
                    else if (File.Exists(chemin)) File.Delete(chemin);
                }
            }
            catch (Exception ex) { return ex.Message; }
            Journal("[Appli] " + TexteReglages(c) + " : pris en compte au prochain démarrage du serveur.");
            return null;
        }

        async Task<string> ReglagesCloud(Changements c)
        {
            long generation = await Reserver();
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;   // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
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
                    if (c.Proprietes)
                    {
                        var proprietes = FichesJoueurs.LecteurCloud(base_, sync.Arbre, cache, new HashSet<string>())("server.properties");
                        if (proprietes == null) throw new Exception("server.properties introuvable dans le monde du cloud");
                        string chemin = Path.Combine(dossier, "server.properties");
                        File.WriteAllBytes(chemin, ProprietesChangees(proprietes, c.Verif, c.Description));
                        n["server.properties"] = chemin;
                    }
                    if (c.ChangeLogo)
                    {
                        string chemin = null;
                        if (c.Logo != null) File.WriteAllBytes(chemin = Path.Combine(dossier, FichierLogo), c.Logo);
                        n[FichierLogo] = chemin;   // null : retiré
                    }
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
            Journal("[Appli] " + TexteReglages(c) + " pour tout le monde (génération " + publie.Generation + ").");
            ChangerEtat(Etat.Arrete, DetailRepos);
            return null;
        }

        // ---------------------------------------------------------------- sauvegardes du monde

        // Les zips des versions d'avant (une copie entière du monde chacun) deviennent des
        // sauvegardes sans doublons, en arrière-plan, une minute après le lancement.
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

        // Ce qu'un retour à une sauvegarde remet : le monde, rien d'autre (plugins et réglages restent).
        // Palworld : tout le dossier du monde sauf ses réglages (PalWorldSettings.ini).
        static bool DuMonde(string relatif, bool palworld)
        {
            if (palworld) return !relatif.Equals("PalWorldSettings.ini", StringComparison.OrdinalIgnoreCase);
            return MondeMinecraft.Dossier(relatif) != null;
        }

        static string Quand(long ms)
        {
            var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime();
            return "du " + t.ToString("dd/MM/yyyy à HH:mm");
        }

        // Onglet Sauvegardes : les générations gardées par le cloud (une toutes les 2 min de jeu ;
        // le Worker n'en montre qu'une partie, voir generationsAGarder dans survie-gifi.js) et les sauvegardes de ce PC,
        // la plus récente d'abord. Une sauvegarde de ce PC qui a le même monde qu'une génération du
        // cloud n'est montrée qu'une fois. Réponse « sauvegardes ».
        async void ListerSauvegardes()
        {
            if (actuel == null) return;
            string id = actuel.Id, dossier = Ici.Sauvegardes;
            if (apercu) { PosterSauvegardesApercu(id); return; }
            long actuelle = Json.Nombre(distant, "generation");
            string erreur = null;
            long taille = 0;
            var liste = new List<Dictionary<string, object>>();
            await Task.Run(() =>
            {
                var points = new List<PointSauvegarde>();
                try { points = SauvegardesLocales.Lister(dossier); taille = SauvegardesLocales.Taille(dossier); }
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
                foreach (var p in points.Where(p => p.Generation <= 0 || !dansLeCloud.Contains(p.Generation)))
                    liste.Add(new Dictionary<string, object>
                    {
                        { "id", "p:" + p.Nom }, { "date", p.Date }, { "par", p.Par }, { "cloud", false }, { "pc", true },
                        { "actuelle", false }, { "sorte", p.Sorte }
                    });
            });
            if (actuel == null || actuel.Id != id) return;   // autre serveur affiché entre-temps
            Poster(new Dictionary<string, object>
            {
                { "type", "sauvegardes" }, { "serveur", id }, { "erreur", erreur }, { "taillePc", taille },
                { "liste", liste.OrderByDescending(e => (long)e["date"]).ToArray() }
            });
        }

        // --apercu : de quoi voir l'onglet sans cloud.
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

        // « Revenir à cette sauvegarde », quand personne n'héberge : réserve le serveur, publie une
        // génération dont le monde est celui de la sauvegarde (plugins et réglages restent ceux
        // d'aujourd'hui) et rend la place. Rien n'est effacé : la génération d'avant reste dans la
        // liste, on peut y revenir. Sauvegarde de ce PC : ses fichiers que le cloud n'a plus partent
        // depuis sauvegardes\<serveur>\objets. Ce PC récupère le monde à son prochain démarrage,
        // comme les autres. Réponse « retour » (erreur, ou null).
        async void RevenirA(string id)
        {
            string erreur = null, mode = Mode();
            if (actuel == null || EstSotf || apercu || string.IsNullOrEmpty(id)) erreur = "pas pour ce serveur";
            else if (mode == "moi") erreur = "arrête d'abord le serveur";
            else if (mode == "autre") erreur = "quelqu'un héberge le serveur : attends qu'il soit libre";
            else if (synchro.EnvoiEnAttente) erreur = "ce PC a encore une partie à envoyer au cloud : héberge le serveur une fois d'abord";
            else if (reglagesEnCours || retourEnCours || majPluginsEnCours || majEnCours || creationEnCours || relais || envoiRate || !PeutChanger())
                erreur = "l'appli est occupée, réessaie dans un instant";
            else if (string.IsNullOrEmpty(moi.Pseudo)) { DemanderPseudo(); erreur = "choisis d'abord ton pseudo"; }
            if (erreur == null)
            {
                retourEnCours = true;
                try { erreur = await RevenirEtapes(id); }
                finally { retourEnCours = false; }
                EnvoyerEtat();
                FinMajPlugins();
            }
            Poster(new Dictionary<string, object> { { "type", "retour" }, { "erreur", erreur } });
        }

        async Task<string> RevenirEtapes(string id)
        {
            long generation = await Reserver();
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;   // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            bool pal = EstPalworld;
            string j = jeton, pseudo = moi.Pseudo, sauvegardes = Ici.Sauvegardes;
            string erreur = null, quand = null;
            Manifeste publie = null;
            ChangerEtat(Etat.Synchro, "Retour à la sauvegarde…");
            try
            {
                var envoi = await Task.Run(() =>
                {
                    if (generation <= 0) throw new Exception("le serveur n'a pas encore de monde dans le cloud");
                    var base_ = sync.Telecharger(generation);
                    Dictionary<string, Fichier> monde;
                    string objets = null;
                    if (id.StartsWith("g:"))
                    {
                        long n;
                        if (!long.TryParse(id.Substring(2), out n) || n <= 0) throw new Exception("sauvegarde inconnue");
                        if (n == generation) throw new Exception("c'est déjà le monde actuel");
                        var m = sync.Telecharger(n);
                        monde = m.Fichiers;
                        quand = Quand(m.Date);
                    }
                    else if (id.StartsWith("p:"))
                    {
                        var p = SauvegardesLocales.Lire(sauvegardes, id.Substring(2));
                        if (p == null) throw new Exception("cette sauvegarde n'est plus sur ce PC");
                        monde = p.Fichiers;
                        quand = Quand(p.Date);
                        objets = SauvegardesLocales.Objets(sauvegardes);
                    }
                    else throw new Exception("sauvegarde inconnue");
                    // Minecraft : seuls les dossiers du monde que la sauvegarde contient sont remplacés.
                    var gardes = monde.Keys.ToList();
                    Func<string, bool> remis = k => pal ? DuMonde(k, true) : MondeMinecraft.Remis(k, gardes);
                    var fichiers = base_.Fichiers.Where(e => !remis(e.Key)).ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
                    foreach (var e in monde.Where(e => remis(e.Key))) fichiers[e.Key] = e.Value;
                    if (!SynchroServeur.AUnMonde(fichiers)) throw new Exception("cette sauvegarde n'a pas de monde");
                    if (Manifeste.Identiques(fichiers, base_.Fichiers)) throw new Exception("le monde est déjà celui de cette sauvegarde");
                    var r = new Envoi { Fichiers = fichiers, Dossier = objets };
                    if (objets != null)
                        r.Objets.AddRange(fichiers.Values.Select(f => f.H).Distinct().Where(h => File.Exists(Path.Combine(objets, h + ".gz"))));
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
            if (erreur == null && publie == null) erreur = "le serveur a été repris entre-temps";
            if (erreur != null)
            {
                Journal("[Appli] Monde pas remis à la sauvegarde : " + erreur);
                ChangerEtat(Etat.Arrete, DetailRepos);
                return erreur;
            }
            pluginsManifeste = publie;   // plugins inchangés : la vérification n'a pas à relire cette génération
            Journal("[Appli] Monde revenu à la sauvegarde " + quand + " pour tout le monde (génération " + publie.Generation + ").");
            ChangerEtat(Etat.Arrete, "Monde revenu à la sauvegarde " + quand + " pour tout le monde.");
            return null;
        }

        static string TexteReglages(Changements c)
        {
            var faits = new List<string>();
            if (c.Verif != null) faits.Add(c.Verif.Value ? "vérification des comptes activée" : "vérification des comptes désactivée");
            if (c.ChangeLogo) faits.Add(c.Logo != null ? "nouveau logo" : "logo retiré");
            if (c.Description != null) faits.Add("description changée (« " + c.Description + " »)");
            string texte = string.Join(", ", faits);
            return char.ToUpper(texte[0]) + texte.Substring(1);
        }

        // Les plugins du serveur sont-ils à leur dernière version ? Revu à chaque nouvelle
        // génération du monde et toutes les heures (une nouvelle version de Bedrock demande un
        // nouveau Geyser). Quand ce PC tient le verrou, son dossier fait foi ; sinon c'est le
        // monde du cloud, que ce PC peut avoir avec une génération de retard.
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
            bool consoles = false;
            try
            {
                var retard = await Task.Run(() =>
                {
                    var derniers = Plugins.DerniersEnCache();
                    // Empreintes de l'index : les jars ne sont relus que s'ils ont changé.
                    Func<string, string> empreinte;
                    if (dossierLocal) empreinte = rel => sync.Arbre.Empreinte(rel.Replace('\\', '/'));
                    else
                    {
                        if (generation <= 0) return new List<Plugins.AFaire>();   // cloud vide
                        var local = sync.Local;
                        lu = local != null && local.Generation == generation ? local
                            : connu != null && connu.Generation == generation ? connu : sync.Telecharger(generation);
                        empreinte = rel =>
                        {
                            Fichier f;
                            return lu.Fichiers.TryGetValue(rel.Replace('\\', '/'), out f) ? f.H : null;
                        };
                    }
                    consoles = empreinte(Consoles.Fichier) != null;
                    var enRetard = Plugins.EnRetard(empreinte, derniers);
                    // Téléchargées d'avance, pour un démarrage sans attente. Chunky aussi, quand le
                    // serveur a les plugins de Cloudex sans lui (MettreAJour l'ajoute).
                    var aPrendre = enRetard.ToList();
                    var chunky = derniers.FirstOrDefault(p => p.Fichier == PreGeneration.Plugin);
                    if (chunky != null && empreinte(@"plugins\" + Plugins.Garder) == null && empreinte(PreGeneration.Plugin) == null
                        && empreinte(@"plugins\Geyser-Spigot.jar") != null)
                        aPrendre.Add(chunky);
                    if (aPrendre.Count > 0)
                        Task.Run(() =>
                        {
                            try { Plugins.Precharger(aPrendre, derniers); }
                            catch (Exception ex) { Program.JournalFichier("[Appli] Plugins pas téléchargés d'avance (nouvel essai plus tard) : " + ex.Message); }
                        });
                    return enRetard;
                });
                // Plugins mis à jour pendant la vérification : son résultat est périmé.
                if (s != actuel || numero != pluginsVerification) return;
                consolesInstallees = consoles || (dossierLocal && Consoles.Installee(Ici.Dossier));
                if (lu != null && lu != sync.Local) pluginsManifeste = lu;
                var avant = pluginsEnRetard;
                pluginsEnRetard = retard.Count == 0 ? null : retard.Select(p => p.Nom).ToList();
                if (pluginsEnRetard != null && (avant == null || !avant.SequenceEqual(pluginsEnRetard)))
                    Journal("[Appli] Nouvelles versions des plugins : " + string.Join(", ", pluginsEnRetard) + ".");
                EnvoyerEtat();
            }
            catch
            {
                // GeyserMC, Hangar ou le cloud ne répondent pas : nouvel essai dans 10 min.
                if (s == actuel) prochainsPlugins = DateTime.Now.AddMinutes(10);
            }
            finally { pluginsEnCours = false; }
        }

        // ---------------------------------------------------------------- onglet Joueurs

        // Fiches des joueurs (inventaire, progrès…) lues dans les fichiers du monde : le dossier du
        // serveur quand ce PC héberge, sinon la dernière génération du cloud. Relues seulement quand
        // le monde a changé, ou sur « Actualiser » (forcer). Sons of the Forest : les personnages
        // gardés avec la partie (FichesSotf, JoueursSotf.cs).
        bool joueursRedemandes;

        async void ChargerJoueurs(bool forcer)
        {
            // Sons of the Forest seulement : les fiches des joueurs de Minecraft et de Palworld sont sur le site.
            if (actuel == null || !EstSotf) return;
            if (joueursEnCours) { joueursRedemandes = true; return; }
            var s = actuel;
            bool sotf = EstSotf;
            bool dossierLocal = apercu || Mode() == "moi";
            long generation = apercu ? 0 : Json.Nombre(distant, "generation");
            long personnages = apercu || !sotf ? 0 : Json.Nombre(distant, "majPersonnages");   // ceux qui ont rejoint la partie
            if (!forcer && !dossierLocal && fiches != null && fichesServeur == s.Id && fichesGeneration == generation && fichesPersonnages == personnages)
            {
                PosterJoueurs(null);
                return;
            }
            var ici = apercu ? ServeurLocal.Pour(s.Id) : synchro.Ici;
            var arbre = apercu ? null : synchro.Arbre;
            var sync = synchro;
            var connu = sotf ? null : pluginsManifeste;   // manifeste lu pour les plugins : Minecraft seulement
            var vu = distant;
            joueursEnCours = true;
            joueursRedemandes = false;
            Poster(new Dictionary<string, object>
            {
                { "type", "joueurs" }, { "serveur", s.Id }, { "chargement", new Dictionary<string, object> { { "texte", sotf ? "Lecture de la partie…" : "Lecture du monde…" } } }
            });
            try
            {
                var d = await Task.Run(() =>
                {
                    Manifeste m = null;   // null : le dossier du serveur sur ce PC
                    if (!dossierLocal && generation > 0)
                    {
                        var local = sync.Local;
                        m = local != null && local.Generation == generation ? local
                            : connu != null && connu.Generation == generation ? connu : sync.Telecharger(generation);
                    }
                    Action<string, long, long> progression = (texte, fait, total) => Ui(() =>
                    {
                        if (s != actuel || ((DateTime.Now - derniereProgJoueurs).TotalMilliseconds < 200 && fait < total)) return;
                        derniereProgJoueurs = DateTime.Now;
                        Poster(new Dictionary<string, object>
                        {
                            { "type", "joueurs" }, { "serveur", s.Id },
                            { "chargement", new Dictionary<string, object> { { "texte", texte }, { "fait", fait }, { "total", total } } }
                        });
                    });
                    // Sons of the Forest : les personnages de ceux qui ont rejoint la partie, gardés à part.
                    List<Dictionary<string, object>> rejoints = null;
                    if (sotf && !apercu)
                    {
                        try
                        {
                            var r = Nuage.Appeler("GET", "/personnages", null, null, null, 15000, s.Code);
                            if (r.Ok) rejoints = Val.Liste(r.Donnees, "personnages").OfType<Dictionary<string, object>>().ToList();
                        }
                        catch { }   // sans eux : ceux qui ont hébergé
                    }
                    return FichesSotf.Lire(ici, arbre, m, progression, rejoints, s.Code);
                });
                if (s != actuel) return;
                d["source"] = dossierLocal ? "local" : "cloud";
                d["lu"] = Epoque();
                if (!dossierLocal)
                {
                    d["majMonde"] = Json.Nombre(vu, "majMonde");
                    d["parQui"] = Json.Texte(vu, "parQui");
                }
                fiches = d;
                fichesServeur = s.Id;
                fichesGeneration = dossierLocal ? -1 : generation;
                fichesPersonnages = personnages;
                PosterJoueurs(null);
            }
            catch (Exception ex)
            {
                if (s == actuel) PosterJoueurs(ex.Message);
            }
            finally
            {
                joueursEnCours = false;
                if (joueursRedemandes) ChargerJoueurs(false);
            }
        }

        void PosterJoueurs(string erreur)
        {
            var m = new Dictionary<string, object> { { "type", "joueurs" }, { "serveur", actuel == null ? null : actuel.Id } };
            if (erreur != null) m["erreur"] = erreur;
            else m["donnees"] = fiches;
            Poster(m);
        }

        // « annulation » : seulement pour un démarrage (« Annuler ») ; elle coupe la récupération du
        // monde (Recuperer), jamais un envoi.
        async Task<bool> SynchroniserAvant(long generation, CancellationToken annulation = default(CancellationToken))
        {
            string erreur = null;
            var p = Partie;
            string pseudo = moi.Pseudo;
            await ArreterAvance();
            try
            {
                await verrouEnvoi.WaitAsync();
                try { await Task.Run(() => SynchroniserAvantDemarrage(generation, p, pseudo, annulation)); }
                finally { verrouEnvoi.Release(); }
                return true;
            }
            catch (VerrouPerduException)
            {
                VerrouPerdu();
                ChangerEtat(Etat.Arrete, "Le serveur a été repris par quelqu'un d'autre.");
                return false;
            }
            catch (Exception ex) { erreur = annulation.IsCancellationRequested ? null : ex.Message; }
            finally { Progression(null, 0, 0); }

            if (erreur == null)
            {
                // Récupération coupée par « Annuler » : le monde de ce PC n'a pas été touché.
                await DemarrageAbandonne();
                return false;
            }

            Journal("[Appli] Synchro avec le cloud impossible : " + erreur);
            await Liberer(false);
            ChangerEtat(Etat.Arrete, "La synchro avec le cloud a échoué (" + erreur + "). Réessaie dans un moment.");
            return false;
        }

        // Avant de lancer le serveur : mettre ce PC et le cloud d'accord sur le monde.
        // « partieSotf » : serveur Sons of the Forest (null pour Minecraft).
        void SynchroniserAvantDemarrage(long generation, PartieSotf partieSotf, string pseudo, CancellationToken annulation = default(CancellationToken))
        {
            // Une partie hébergée ici et pas envoyée (appli fermée pendant la partie) : sa dernière
            // sauvegarde revient d'abord du jeu, puis part comme n'importe quel changement de ce PC.
            // Si elle ne peut pas être reprise (fichier tenu par le jeu ou Steam…), elle reste dans le
            // jeu et la synchro se fait sans elle : sinon personne ne pourrait plus héberger.
            for (int essai = 1; partieSotf != null && synchro.EnvoiEnAttente; essai++)
            {
                try { partieSotf.Importer(pseudo, false, JournalUi); break; }
                catch (Exception ex)
                {
                    if (essai < 3) { Thread.Sleep(5000); continue; }
                    JournalUi("[Appli] Dernière sauvegarde du jeu pas reprise (" + ex.Message + ") : elle reste dans les sauvegardes du jeu, synchro sans elle.");
                    break;
                }
            }
            var fichiers = synchro.Analyser();
            var local = synchro.Local;
            bool changements = synchro.ChangementsLocaux(fichiers);
            string j = jeton;
            // Palworld arrêté en pleine écriture (PC éteint…) : ce monde-là ne part pas, il est
            // gardé dans les sauvegardes de ce PC et le cloud repasse devant.
            if (changements && generation > 0 && SynchroServeur.AUnMonde(fichiers) && File.Exists(Path.Combine(synchro.Ici.Dossier, "Level.sav"))
                && !Palworld.SavesEntiers(synchro.Ici.Dossier))
            {
                SauvegarderMonde("conflit", fichiers);
                JournalUi("[Appli] Le monde Palworld de ce PC a un fichier incomplet (arrêt en pleine écriture) : gardé dans ses sauvegardes, le monde du cloud passe devant.");
                synchro.IgnorerChangements = true;
                var m0 = synchro.Telecharger(generation);
                synchro.Recuperer(fichiers, m0, annulation);
                return;
            }

            if (generation == 0)
            {
                // Le cloud est vide : ce PC y met son serveur (tout premier lancement). Sons of the
                // Forest : la partie multijoueur la plus récente du jeu sur ce PC.
                if (partieSotf != null && !SynchroServeur.AUnMonde(fichiers))
                {
                    partieSotf.Importer(pseudo, true, JournalUi);
                    fichiers = synchro.Analyser();
                }
                if (!SynchroServeur.AUnMonde(fichiers)) throw new Exception("il n'y a de monde ni dans le cloud ni sur ce PC");
                JournalUi(partieSotf != null ? "[Appli] Premier envoi de la partie vers le cloud." : "[Appli] Premier envoi du serveur vers le cloud (ça peut prendre quelques minutes).");
                synchro.EnvoyerTout(j, 0, null, moi.Pseudo);
                JournalUi(partieSotf != null ? "[Appli] Partie envoyée au cloud." : "[Appli] Serveur envoyé au cloud.");
                return;
            }
            if (local != null && local.Generation >= generation)
            {
                if (!changements && local.Generation == generation) return;
                // Changements déjà mis de côté ou sans valeur (lancement coupé avant d'être prêt,
                // récupération interrompue, partie gardée dans « sauvegardes ») : le cloud repasse devant.
                if (synchro.IgnorerChangements && local.Generation == generation)
                {
                    JournalUi("[Appli] Monde de ce PC remis comme dans le cloud (changements sans partie jouée).");
                    synchro.Recuperer(fichiers, synchro.Telecharger(generation), annulation);
                    return;
                }
                // Le dossier de ce PC n'a plus de monde alors que sa dernière génération en avait un
                // (dossier supprimé, déplacé, vidé par un antivirus) : ce n'est pas un changement à
                // envoyer, chaque autre PC effacerait son monde en le recevant. Le cloud repasse devant.
                if (!SynchroServeur.AUnMonde(fichiers) && SynchroServeur.AUnMonde(local.Fichiers))
                {
                    JournalUi("[Appli] Le dossier du serveur sur ce PC n'a plus de monde : il est repris dans le cloud.");
                    var m1 = synchro.Telecharger(generation);
                    synchro.Recuperer(fichiers, m1, annulation);
                    return;
                }
                // Ce PC a plus récent que le cloud (partie interrompue avant l'envoi) : on l'envoie.
                var base_ = local.Generation == generation ? local : synchro.Telecharger(generation);
                JournalUi("[Appli] Ce PC a des changements qui ne sont pas encore dans le cloud (dernière partie interrompue) : envoi.");
                synchro.EnvoyerTout(j, generation, base_, moi.Pseudo);
                return;
            }
            // Le cloud a plus récent que ce PC.
            if (changements && !synchro.IgnorerChangements && SynchroServeur.AUnMonde(fichiers))
            {
                SauvegarderMonde("avant-synchro", fichiers);
                partieMiseDeCote = true;
                JournalUi("[Appli] Ce PC avait des changements qui ne sont pas dans le cloud : gardés dans ses sauvegardes.");
            }
            var m = synchro.Telecharger(generation);
            synchro.Recuperer(fichiers, m, annulation);
            JournalUi("[Appli] " + (partieSotf != null ? "Partie" : "Monde") + " à jour (dernière version envoyée par " + (m.Par ?? "?") + ").");
        }

        // Rattrapage raté (cloud injoignable, place réservée, synchro en échec) : nouvel essai plus
        // tard, de plus en plus espacé (2, 4, 6… 15 min au plus), tant que ce PC a une partie à envoyer.
        void RattraperPlusTard()
        {
            essaisRattrapage++;
            prochainRattrapage = DateTime.Now.AddMinutes(Math.Min(15, 2 * essaisRattrapage));
            rattrapageFait = false;
        }

        // L'appli s'était fermée pendant que ce PC hébergeait : on envoie ce qui manque au cloud.
        async void Rattraper()
        {
            rattrapageFait = true;
            var h = Hebergeur();
            if (h != null && !EstMoi(h))
            {
                // Quelqu'un a repris pendant que ce PC était coupé : sa partie sera mise de côté (onglet
                // Sauvegardes) au rattrapage, fait quand le serveur sera libre.
                if (EstSotf) return;   // comme avant : au prochain lancement de l'appli
                if (!repriseDite)
                {
                    repriseDite = true;
                    alerte = Json.Texte(h, "pseudo") + " héberge depuis ta coupure : ce que tu as joué depuis ton dernier envoi n'est pas dans son monde. Ce PC le garde dans ses sauvegardes.";
                }
                RattraperPlusTard();
                return;
            }
            if (string.IsNullOrEmpty(moi.Pseudo)) return;
            Journal(EstSotf ? "[Appli] Le dernier hébergement de la partie sur ce PC ne s'est pas terminé normalement : envoi de la partie au cloud."
                : "[Appli] La dernière partie hébergée ici ne s'est pas terminée normalement : envoi du monde au cloud.");
            long avant = synchro.Local != null ? synchro.Local.Generation : 0;
            partieMiseDeCote = false;
            long generation = await Prendre(EstSotf ? "Envoi de la partie de ton dernier hébergement…" : "Envoi du monde de ta dernière partie…");
            if (generation < 0) { RattraperPlusTard(); return; }
            if (!await SynchroniserAvant(generation)) { RattraperPlusTard(); return; }
            if (EstSotf && generation <= avant && Sotf.JeuLance())
            {
                // Sons of the Forest tourne encore (l'appli a été relancée pendant la partie) et
                // personne n'a repris la partie entre-temps : l'hébergement continue.
                partieInstallee = Json.Texte(Partie.LireInfos(), "nom") ?? "?";
                jeuVu = true;
                prochainJeu = DateTime.Now;
                prochaineSynchro = DateTime.Now.Add(IntervalleImports());
                Journal("[Appli] Sons of the Forest tourne encore : l'hébergement continue, la partie partira à la fermeture du jeu.");
                ChangerEtat(Etat.EnLigne, PartieEnCours);
                EmpecherVeille(true);
                return;
            }
            synchro.EnvoiEnAttente = false;
            synchro.SauverEtat();
            await PreparerClientSotf();
            await Liberer(false, true);
            if (partieMiseDeCote && !EstSotf)
                alerte = (synchro.Local != null && synchro.Local.Par != null ? synchro.Local.Par : "Quelqu'un") + " a hébergé pendant ta coupure : ce que tu as joué depuis ton dernier envoi n'est pas dans le monde. Il est gardé dans l'onglet Sauvegardes.";
            Journal("[Appli] Ce PC et le cloud ont " + (EstSotf ? "la même partie" : "le même monde") + " (génération " + synchro.Local.Generation + ").");
            if (EstSotf && generation > avant && Sotf.JeuLance())
            {
                // Le jeu tourne encore, mais la partie a été reprise pendant que l'appli était fermée :
                // celle du jeu est dépassée (comme dans VerrouPerdu).
                alerte = "Quelqu'un a repris la partie pendant que l'appli était fermée : celle de ton jeu est dépassée, ce que tu y joues ne partira pas. Quitte la partie, puis héberge-la à nouveau ou rejoins celui qui l'héberge.";
                Journal("[Appli] " + alerte);
                ChangerEtat(Etat.Arrete, "La partie du cloud est plus récente que celle de ton jeu.");
                return;
            }
            ChangerEtat(Etat.Arrete, EstSotf ? "La partie de ton dernier hébergement est dans le cloud." : "Le monde de ta dernière partie est dans le cloud.");
        }

        async void SynchroSeule()
        {
            long generation = await Prendre("Synchro du monde avec le cloud…");
            if (generation >= 0 && await SynchroniserAvant(generation))
            {
                await Liberer(false);
                Journal("[Appli] Synchro seule terminée : ce PC et le cloud ont le même monde (génération " + synchro.Local.Generation + ").");
            }
            fermetureForcee = true;
            Close();
        }

        // Mémoire et ramasse-miettes de Paper ; les mêmes pour fabriquer le cache du démarrage rapide.
        static string ReglagesJvm()
        {
            int go = MemoireJavaGo();
            return "-Xms" + Math.Max(1, go - 2) + "G -Xmx" + go + "G " + Performances.ArgumentsJava;
        }

        void LancerServeur()
        {
            port = LirePropriete("server-port", 25005);
            maxJoueurs = LirePropriete("max-players", 20);
            joueurs.Clear();
            adresseJava = bedrockHote = bedrockPort = null;
            annonceBedrock = options.TestAnnonce;
            annonceRelais = null;
            portBedrock = 0;
            bedrockReseau = false;
            if (Creation.NetherNet && !options.SansPlayit && actuel != null && actuel.SurRelais && File.Exists(Ici.Relais))
            {
                string hoteRelais = null;
                try
                {
                    var rel = Json.Lire(Ici.Relais);
                    portBedrock = (int)Json.Nombre(rel, "bedrock");
                    hoteRelais = Json.Texte(rel, "hote");
                }
                catch { }
                IPAddress ipRelais;
                if (portBedrock < 1024 || portBedrock > 65535 || !SansVps && !IPAddress.TryParse(hoteRelais ?? "", out ipRelais)) portBedrock = 0;
                else if (SansVps) { if (options.TestAnnonce == null && boxIp != null) annonceBedrock = boxIp + ":" + portBedrock; }
                // Le relais dès le lancement : Geyser n'est rechargé que si la box passe devant.
                else if (options.TestAnnonce == null) annonceBedrock = annonceRelais = hoteRelais + ":" + portBedrock;
                // Geyser n'écoute le réseau de la box que si Windows laisse entrer Java (sinon sa fenêtre à
                // chaque lancement) : TCP pour la signalisation, UDP pour le jeu.
                bedrockReseau = portBedrock > 0 && DirectVoulu
                    && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 6) && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 17);
            }
            lancement++;
            nxsOccupe = Creation.NetherNet;
            nxsDepuis = DateTime.Now;
            annonceEnAttente = nxsRessaye = nxsEchec = annonceDonnee = false;
            playitEtat = "";
            erreurAdresse = null;
            aEteEnLigne = false;
            debutEnLigne = 0;
            activite = false;
            synchro.EnvoiEnAttente = true;
            synchro.IgnorerChangements = false;   // ce qui se jouera ici est à garder (CouperLancement)
            synchro.SauverEtat();
            Journal("[Appli] Démarrage du serveur…");
            ChangerEtat(Etat.Demarrage, "Lancement du serveur…");
            // Réglages Bedrock (NetherNet) remis à chaque lancement, même sur un monde d'avant.
            try { Creation.ReglerGeyser(Ici.Dossier, portBedrock > 0 ? annonceBedrock : null, portBedrock, bedrockReseau); }
            catch (Exception ex) { Journal("[Appli] Réglages de Geyser pas vérifiés : " + ex.Message); }
            try { foreach (var fait in Performances.Regler(Ici.Dossier)) Journal("[Appli] Performances : " + fait + "."); }
            catch (Exception ex) { Journal("[Appli] Réglages de performance pas vérifiés : " + ex.Message); }
            consoleConnexion = null;
            consoleAlerte = null;
            consolesInstallees = Consoles.Installee(Ici.Dossier);
            try { Consoles.Regler(Ici.Dossier); }
            catch (Exception ex) { Journal("[Appli] Réglages de MCXboxBroadcast pas vérifiés : " + ex.Message); }
            try { if (PluginCloudex.Installer(Ici.Dossier)) Journal("[Appli] Plugin Cloudex (repères en jeu) mis dans le serveur."); }
            catch (Exception ex) { Journal("[Appli] Plugin Cloudex pas installé : " + ex.Message); }

            string jvm = ReglagesJvm();
            demarrageRapide = null;
            try { demarrageRapide = DemarrageRapide.Preparer(Ici.Dossier, DossierAot, Chemins.Java, jvm); }
            catch (Exception ex) { Journal("[Appli] Démarrage rapide pas préparé : " + ex.Message); }
            if (demarrageRapide != null && demarrageRapide.Note != null) Journal("[Appli] Lancement de Paper : " + demarrageRapide.Note + ".");
            jvmLance = jvm;
            directEtat = "";
            directRaison = null;
            if (!SansVps) directOuverture = null;   // sinon, le port ouvert par l'essai de la box
            directPrevu = false;
            if (!options.SansPlayit && actuel != null && actuel.SurRelais && File.Exists(Ici.Relais))
            {
                if (!DirectVoulu) { directEtat = "relais"; directRaison = "coupee"; }
                else if (!(bool)(parefeuJava = ConnexionDirecte.ParefeuPret(false))) { directEtat = "parefeu"; directRaison = "parefeu"; }
                else
                {
                    // La garde à l'entrée vient du plugin Cloudex : posé même sur un serveur sans autres
                    // plugins (serveur d'essai). Sans lui, Paper reste sur 127.0.0.1.
                    try { if (PluginCloudex.Installer(Ici.Dossier, true)) Journal("[Appli] Plugin Cloudex mis dans le serveur (garde de la connexion directe)."); }
                    catch (Exception ex) { Journal("[Appli] Plugin Cloudex pas installé : " + ex.Message); }
                    if (File.Exists(Path.Combine(Ici.Dossier, PluginCloudex.Fichier))) directPrevu = true;
                    else { directEtat = "relais"; directRaison = "garde"; }
                    // Le plugin bascule vers le direct les joueurs arrivés par le relais (transfert de
                    // Minecraft) : Paper doit accepter les connexions transférées.
                    if (directPrevu)
                        try
                        {
                            string chemin = Path.Combine(Ici.Dossier, "server.properties");
                            byte[] proprietes = File.Exists(chemin) ? File.ReadAllBytes(chemin) : new byte[0];
                            if (Propriete(proprietes, "accepts-transfers") != "true") EcrirePartage(chemin, AvecPropriete(proprietes, "accepts-transfers", "true"));
                        }
                        catch (Exception ex) { Journal("[Appli] Transferts de joueurs pas autorisés dans Paper : " + ex.Message); }
                }
            }
            if (directEtape != null)
            {
                if (directPrevu) { directEtape = "demarrage"; directEtat = "essai"; }
                else if (directEtat == "") { directEtat = "relais"; directRaison = "erreur"; }
            }
            gardeDirect = directLance = false;
            // Pas de direct cette fois : celui d'un lancement d'avant sous le même verrou est défait.
            if (!directPrevu && jeton != null && actuel != null && actuel.SurRelais)
            {
                string jd = jeton;
                Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", jd }, { "fin", true } }); } catch { } });
            }
            var infos = new ProcessStartInfo(Chemins.Java,
                jvm + " -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 " +
                Consoles.ArgumentsJava(Ici.Dossier, port, portBedrock) +
                "-Dterminal.jline=false -Dterminal.ansi=false " + (demarrageRapide != null ? demarrageRapide.Arguments : "-jar server.jar") + " --nogui" +
                // Connexion directe : Paper écoute aussi sur le réseau de la box (le plugin Cloudex y fait
                // la garde à l'entrée du relais) ; sinon seulement sur 127.0.0.1 (server.properties).
                (directPrevu ? " --host 0.0.0.0" : ""))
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
            PluginCloudex.Variables(infos, actuel);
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
            pregen = null;
            pregenReponse = DateTime.MinValue;
            GroupeProcessus.Rattacher(p);
            GroupeProcessus.Prioriser(p);
            entreeServeur = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            // Ligne vide : absorbe un éventuel BOM déjà écrit par Process.StandardInput,
            // sinon la première vraie commande (« stop ») n'est pas reconnue.
            try { entreeServeur.WriteLine(); }
            catch { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            EmpecherVeille(true);

            if (options.SansPlayit) return;
            if (!actuel.Tunnel)
            {
                InfoPlayit("desactive", "Ce serveur n'a pas de tunnel playit : on ne peut s'y connecter que depuis ce PC (localhost:" + port + ").");
                return;
            }
            if (SansVps) { PreparerAdresseSeule(); return; }
            annulPlayit = new CancellationTokenSource();
            var jetonPlayit = annulPlayit.Token;
            string secret = Ici.Playit, relais = Ici.Relais, nom = actuel.Nom, code = actuel.Code;
            // Un serveur sur le relais (VPS) n'utilise pas playit, même s'il a encore sa clé.
            relancerAdresse = () =>
            {
                if (File.Exists(relais)) Task.Run(() => DemarrerRelais(relais, code, jetonPlayit));
                else Task.Run(() => DemarrerPlayit(secret, nom, code, jetonPlayit));
            };
            relancerAdresse();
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
            // Consoles : le code de connexion relierait au serveur le compte Microsoft de qui le tape.
            // Masquer large, croire étroit : toute ligne qui ressemble au code est cachée à qui n'est pas
            // l'admin, mais le bandeau de l'admin ne croit qu'une ligne écrite par le serveur.
            var cc = Consoles.CodeConnexion.Match(corps);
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
            TraiterLigneConsoles(corps);
            bool tunnel = actuel != null && actuel.Tunnel && !options.SansPlayit || options.TestAnnonce != null;
            if (ligne.Contains("is a loopback address which only accepts connections") && tunnel)
                Journal("[Appli] Avertissement sans objet ici : le tunnel playit relaie les joueurs Bedrock jusqu'à 127.0.0.1.");
            // Fin d'une inscription chez Warden, réussie ou non (au lancement ou après un rechargement).
            var w = AdresseWarden.Match(corps);
            bool nxsFini = Creation.NetherNet && (w.Success
                || corps.Contains("Could not start the external signaling service") || corps.Contains("Could not register with the external signaling service"));
            if (nxsFini)
            {
                nxsOccupe = false;
                nxsEchec = !w.Success;
                if (nxsEchec && !tunnel)
                    Journal("[Appli] Sans tunnel playit, pas de NetherNet : les joueurs Bedrock ne peuvent pas entrer sur ce serveur.");
                else if (nxsEchec && !annonceDonnee)
                    Journal("[Appli] NetherNet pas démarré pour l'instant : au premier lancement, Geyser attend l'adresse du tunnel playit, puis l'appli le recharge.");
                else if (nxsEchec)
                    Journal("[Appli] Geyser n'a pas pu s'inscrire chez Warden : les joueurs Bedrock ne peuvent pas entrer pour l'instant (les joueurs Java, si).");
            }
            if (corps.Contains("Garde de la connexion directe active."))
            {
                gardeDirect = true;
                // La garde est en place : le port de la box s'ouvre pendant la fin du démarrage. Pas avec la
                // fenêtre d'étapes (premier lancement), qui suit l'ordre, ni sans VPS (port déjà ouvert avant d'héberger).
                if (directPrevu && !SansVps && etat == Etat.Demarrage && !directLance && directEtape == null) { directLance = true; EssayerDirect(); }
            }
            // Port Bedrock à lui : l'adresse Warden ne sert plus qu'à qui l'a gardée, on ne la montre plus.
            if (w.Success && portBedrock == 0) NoterAdresseWarden(w.Groups[1].Value.ToLowerInvariant(), w.Groups[2].Success ? w.Groups[2].Value : "443");
            if (nxsFini) AppliquerAnnonce();
            bool change = false;
            if (etat == Etat.Demarrage && Pret.IsMatch(corps))
            {
                aEteEnLigne = true;
                DireDurees("Paper");
                prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
                ChangerEtat(Etat.EnLigne, options.SansPlayit ? "Serveur prêt (sans tunnel playit : test)."
                    : playitEtat == "ok" ? detail : "Serveur prêt. Connexion du tunnel playit.gg…");
                AppliquerAnnonce();
                // Sans la garde du plugin (ancien plugin gardé, pas de code), le serveur ne s'ouvre pas à Internet.
                if (SansVps) OuvrirAuxJoueurs(directPrevu && gardeDirect);
                else if (directPrevu && gardeDirect) { if (!directLance) EssayerDirect(); SurveillerDirect(serveur); }
                else if (directPrevu) { directEtat = "relais"; directRaison = "garde"; Journal("[Appli] Pas de connexion directe : le plugin Cloudex n'a pas mis sa garde à l'entrée."); }
                if (options.AutoArret > 0) PlusTard(options.AutoArret, () => { if (etat == Etat.EnLigne) { var t = Arreter(null); } });
                if (options.AutoPasser > 0) PlusTard(options.AutoPasser, LancerPassage);
                if (options.TestPerte > 0) PlusTard(options.TestPerte, () =>
                {
                    string j = jeton;
                    Journal("[Appli] Test : verrou rendu en douce (l'appli croit encore le tenir).");
                    Task.Run(() => Nuage.Appeler("POST", "/liberer", new Dictionary<string, object> { { "jeton", j } }));
                });
            }
            if (attenteSauvegarde != null && Sauvegardee.IsMatch(corps)) attenteSauvegarde.TrySetResult(true);
            var m = Rejoint.Match(corps);
            if (m.Success)
            {
                change = joueurs.Add(m.Groups[1].Value);
                activite = true;
                VerifierEntree(m.Groups[1].Value);
                if (pregen == "en-cours") PauserPreGeneration(m.Groups[1].Value + " s'est connecté");
            }
            if (corps.StartsWith("[Chunky] "))
            {
                pregenReponse = DateTime.MinValue;
                if (corps.StartsWith("[Chunky] Task finished for ")) FinirPreGeneration();
                // Tâche perdue (dossier de Chunky effacé) : une nouvelle, les chunks déjà faits passent vite.
                else if (corps.StartsWith("[Chunky] No tasks to continue") && pregen == "en-cours") pregen = "a-lancer";
                // Tâche déjà là alors que l'appli en lançait une : on la reprend.
                else if (corps.StartsWith("[Chunky] A task was already started for this world") && pregen == "en-cours") EnvoyerCommande("chunky continue");
            }
            m = Quitte.Match(corps);
            if (m.Success)
            {
                string nom = m.Groups[1].Value;
                change = joueurs.Remove(nom) || change;
                // L'hébergeur a quitté la partie : s'il n'est pas revenu au bout de quelques minutes,
                // on lui demande ce qu'il veut faire du serveur. Se déconnecter puis revenir (ou un
                // transfert vers la connexion directe) ne lui change pas sa fenêtre.
                if (etat == Etat.EnLigne && !passage && !string.IsNullOrEmpty(moi.Pseudo)
                    && string.Equals(nom, moi.Pseudo, StringComparison.OrdinalIgnoreCase))
                {
                    int n = lancement, depart = ++departsHote;
                    PlusTard(MinutesAvantHoteParti * 60, () =>
                    {
                        if (n != lancement || depart != departsHote || etat != Etat.EnLigne || passage || joueurs.Contains(moi.Pseudo)) return;
                        int minutes = videDepuis == DateTime.MinValue ? MinutesServeurVide
                            : Math.Max(1, (int)Math.Ceiling(MinutesServeurVide - (DateTime.Now - videDepuis).TotalMinutes));
                        Poster(new Dictionary<string, object> { { "type", "hoteParti" }, { "restants", joueurs.Count }, { "minutes", minutes } });
                        AttirerAttention();
                    });
                }
            }
            if (change) EnvoyerEtat();
            if (ligne.Contains("FAILED TO BIND"))
                Journal("[Appli] Le port " + port + " est déjà utilisé : un autre serveur tourne peut-être déjà sur ce PC.");
        }

        // Geyser annonce à Warden l'« ip:port » du tunnel UDP. Il réécrit sa config en se chargeant :
        // on la règle donc une fois le serveur prêt (et le tunnel connu), puis on recharge Geyser,
        // qui se réinscrit avec la bonne adresse. Rien à faire si elle n'a pas changé depuis la
        // dernière fois (même tunnel quel que soit le PC).
        void AppliquerAnnonce()
        {
            if (!Creation.NetherNet || annonceBedrock == null || etat != Etat.EnLigne || serveur == null || serveur.HasExited) return;
            // Rechargé pendant qu'il s'inscrit, Geyser n'arrive plus à s'inscrire (« State directory
            // is already active ») : on attend la fin de son inscription, une minute au plus.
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
            catch (Exception ex) { Journal("[Appli] Adresse du tunnel Bedrock pas donnée à Geyser : " + ex.Message); return; }
            annonceDonnee = true;
            if (modifie)
            {
                Journal("[Appli] Adresse du tunnel Bedrock (" + annonceBedrock + ") donnée à Geyser : rechargement de Geyser.");
                RechargerGeyser();
            }
            else if (nxsEchec && !nxsRessaye)
            {
                // Bonne adresse, mais inscription ratée (Warden injoignable, ou Geyser rechargé trop
                // tôt : « State directory is already active ») : un essai de plus, un peu après.
                nxsRessaye = true;
                int n = lancement;
                Journal("[Appli] Nouvel essai d'inscription de Geyser chez Warden dans 30 s.");
                PlusTard(30, () => { if (n == lancement && nxsEchec && !nxsOccupe) RechargerGeyser(); });
            }
        }

        // Adresses où les joueurs Bedrock jouent en UDP (port à lui) : la box d'abord quand le Worker
        // l'a jointe (connexion directe), puis le relais, en secours. Geyser rechargé si elles changent.
        void MajAnnonceBedrock()
        {
            if (portBedrock == 0) return;
            var l = new List<string>();
            var d = directBedrock;
            if (d != null && directBedrockVerifie) l.Add(d[1].IpExterne + ":" + d[1].Externe);
            if (annonceRelais != null) l.Add(annonceRelais);
            string a = l.Count > 0 ? string.Join(",", l) : null;
            if (a == null || a == annonceBedrock) return;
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

        // « Players can join at https://xxx.wdn.gg » : l'adresse que tapent les joueurs Bedrock.
        // L'inscription voyage avec le monde (plugins/Geyser-Spigot/nethernet), donc l'adresse reste
        // la même d'un PC à l'autre ; le registre la retient pour ceux qui n'hébergent pas.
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

        // MCXboxBroadcast (Consoles.cs) : compte connecté, réglages du compte qui cachent la partie.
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

        // ---------------------------------------------------------------- Palworld

        // Adresse à taper en jeu : <sous-domaine>.<domaine>:<port UDP du relais>, notée par le
        // Worker (/dns) ; null tant qu'il ne l'a pas encore écrite.
        string AdressePalworld()
        {
            if (actuel == null || actuel.Adresses == null) return null;
            return Json.Texte(actuel.Adresses, "palworld");
        }

        // Serveur dédié installé ou mis à jour avant chaque hébergement (SteamCMD). Déjà installé et
        // mise à jour impossible (Steam en panne…) : il se lance dans sa version actuelle.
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
            catch (Exception ex)
            {
                if (Palworld.Installe())
                {
                    Journal("[Appli] Serveur dédié pas mis à jour (" + ex.Message + ") : il se lance dans sa version actuelle.");
                    return true;
                }
                erreur = ex.Message;
            }
            finally { Progression(null, 0, 0); }
            // Hors du catch : C# 5 (csc du .NET Framework) n'y permet pas d'await.
            Journal("[Appli] Le serveur dédié Palworld n'a pas pu s'installer : " + erreur);
            await Liberer(false);
            ChangerEtat(Etat.Arrete, "Le serveur dédié Palworld n'a pas pu s'installer (" + erreur + "). Réessaie dans un moment.");
            return false;
        }

        void LancerPalworld()
        {
            port = Palworld.PortJeu;
            maxJoueurs = 32;
            joueurs.Clear();
            joueursPalworld = new List<Dictionary<string, object>>();
            adresseJava = bedrockHote = bedrockPort = null;
            lancement++;
            playitEtat = "";
            erreurAdresse = null;
            aEteEnLigne = false;
            debutEnLigne = 0;
            activite = false;
            synchro.EnvoiEnAttente = true;
            synchro.IgnorerChangements = false;   // ce qui se jouera ici est à garder (CouperLancement)
            synchro.SauverEtat();
            Journal("[Appli] Démarrage du serveur dédié Palworld…");
            ChangerEtat(Etat.Demarrage, "Lancement du serveur…");

            // Le relais : son IP et son port UDP sont l'adresse que le serveur annonce à la liste des
            // serveurs communautaires (la PS5 n'entre que par là).
            string relais = Ici.Relais, ipPublique = "";
            int portPublic = Palworld.PortJeu;
            try
            {
                if (File.Exists(relais))
                {
                    var r = Json.Lire(relais);
                    ipPublique = (SansVps ? boxIp : Json.Texte(r, "hote")) ?? "";
                    if (Json.Nombre(r, "bedrock") > 0) portPublic = (int)Json.Nombre(r, "bedrock");
                }
            }
            catch { }
            string motAdmin = Palworld.NouveauMotDePasse();
            int portApi;
            Process p;
            try
            {
                if (string.IsNullOrEmpty(actuel.Monde) || string.IsNullOrEmpty(actuel.MotDePasse))
                    throw new Exception("le cloud n'a pas donné l'identifiant du monde ni le mot de passe (Worker pas à jour ?)");
                portApi = Palworld.PortLibre();
                Palworld.Brancher(Ici.Dossier, actuel.Monde, Journal);
                Palworld.Regler(Ici.Dossier, actuel.Monde, actuel.Nom, actuel.MotDePasse, motAdmin, portApi, ipPublique, portPublic);
                // Sa sortie va au journal telle quelle : les lignes de Minecraft (« joined the game »…)
                // n'y sont pas cherchées, les joueurs viennent de l'API.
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
            apiPalworld = new ApiPalworld(portApi, motAdmin);
            palworldDepuis = DateTime.Now;
            prochainPalworld = DateTime.Now.AddSeconds(2);

            if (options.SansPlayit) return;
            if (!File.Exists(relais))
            {
                InfoPlayit("desactive", "Ce monde n'a pas encore d'adresse : on ne peut le rejoindre que depuis ce PC (127.0.0.1:" + Palworld.PortJeu + ").");
                return;
            }
            annulPlayit = new CancellationTokenSource();
            var jetonPlayit = annulPlayit.Token;
            string code = actuel.Code;
            if (SansVps) { PreparerAdresseSeule(); return; }
            relancerAdresse = () => Task.Run(() => DemarrerRelais(relais, code, jetonPlayit, true));
            relancerAdresse();
        }

        // Toutes les 2 s au démarrage (prêt quand /info répond), puis toutes les 10 s : les joueurs
        // connectés (/players), comme les lignes « joined the game » de Minecraft.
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
                    ChangerEtat(Etat.EnLigne, options.SansPlayit ? "Serveur prêt (sans adresse : test)."
                        : playitEtat == "ok" ? detail : "Serveur prêt. Connexion du tunnel…");
                    if (SansVps) OuvrirAuxJoueurs(directPrevu);
                    else if (directPrevu && directOuverture != null) { EnvoyerDirectPalworld(); SurveillerDirect(serveur); }
                    if (options.AutoArret > 0) PlusTard(options.AutoArret, () => { if (etat == Etat.EnLigne) { var t = Arreter(null); } });
                    if (options.AutoPasser > 0) PlusTard(options.AutoPasser, LancerPassage);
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

        // La console d'un serveur Palworld : pas d'entrée texte, les commandes passent par l'API.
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
                    var corps = new Dictionary<string, object> { { "userid", id } };
                    if (verbe != "unban") corps["message"] = verbe == "ban" ? "Banni du serveur." : "Expulsé du serveur.";
                    Journal(await Task.Run(() => api.Envoyer(verbe, corps, 15000)) ? "[Palworld] " + verbe + " : " + reste + "." : "[Appli] Le serveur a refusé : " + verbe + " " + reste + ".");
                    return;
                case "stop":
                    var t = Arreter(null);
                    return;
                default:
                    Journal("[Appli] Commandes du serveur Palworld : say <message>, save, joueurs, kick <pseudo>, ban <pseudo>, unban <identifiant>, stop.");
                    return;
            }
        }

        // Un pseudo de joueur connecté devient son identifiant (steam_…, ps_…) ; sinon tel quel.
        string IdJoueurPalworld(string texte)
        {
            texte = (texte ?? "").Trim();
            if (texte.Length == 0) return null;
            var j = joueursPalworld.FirstOrDefault(x => string.Equals(Json.Texte(x, "name"), texte, StringComparison.OrdinalIgnoreCase));
            if (j != null) return Json.Texte(j, "userId");
            return Regex.IsMatch(texte, "^[A-Za-z0-9_-]{3,64}$") ? texte : null;
        }

        // Envoi en jeu : le serveur sauvegarde (/save), on attend qu'il ait fini d'écrire, puis on
        // copie ce qui a changé. Palworld n'a pas de « save-off » : il peut réécrire pendant la copie
        // (sauvegarde automatique), alors on vérifie qu'aucun .sav n'a bougé et on recommence sinon.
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

        // Arrêt : sauvegarde, puis /shutdown (avec un message aux joueurs), et en dernier recours
        // /stop puis l'arrêt forcé.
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

        // ---------------------------------------------------------------- Sons of the Forest

        // Héberger une partie : réserver, récupérer la partie du cloud et la mettre dans les
        // sauvegardes du jeu avec le personnage de ce joueur (voir Sotf.cs). Le joueur la charge
        // lui-même dans le jeu ; la fermeture du jeu (ou « J'ai fini ») termine l'hébergement.
        async void DemarrerSotf()
        {
            long generation = await Reserver();
            if (generation < 0 || !await SynchroniserAvant(generation) || VerrouLache()) return;
            ChangerEtat(Etat.Synchro, "Installation de la partie dans les sauvegardes du jeu…");
            var p = Partie;
            string pseudo = moi.Pseudo, nom = null, erreur = null;
            try { nom = await Task.Run(() => p.Installer(pseudo, JournalUi)); }
            catch (Exception ex) { erreur = ex.Message; }
            if (VerrouLache()) return;
            if (erreur != null)
            {
                Journal("[Appli] Partie pas installée : " + erreur + ".");
                await Liberer(false);
                ChangerEtat(Etat.Arrete, "Impossible d'héberger : " + erreur + ".");
                return;
            }
            partieInstallee = nom;
            jeuVu = partieAEnvoyer = false;
            prochainJeu = DateTime.Now;
            prochaineSynchro = DateTime.Now.Add(IntervalleImports());
            synchro.EnvoiEnAttente = true;
            synchro.SauverEtat();
            Journal("[Appli] Partie « " + nom + " » installée : dans Sons of the Forest, Multijoueur → Héberger → Continuer, puis la première de la liste.");
            ChangerEtat(Etat.EnLigne, "Lance Sons of the Forest et charge la partie « " + nom + " ».");
            EmpecherVeille(true);
            if (options.AutoArret > 0) PlusTard(options.AutoArret, TerminerSotf);
        }

        const string PartieEnCours = "Partie en cours : chaque sauvegarde faite dans le jeu part au cloud. Pour finir, sauvegarde puis quitte le jeu.";
        bool partieAEnvoyer;   // sauvegarde reprise du jeu, pas encore dans le cloud

        TimeSpan IntervalleImports()
        {
            return options.TestEnvoi > 0 ? TimeSpan.FromSeconds(options.TestEnvoi) : TimeSpan.FromMinutes(MinutesEntreImports);
        }

        // Toutes les 3 s (relevé des processus hors de l'interface) : le jeu tourne-t-il ? Pendant
        // l'hébergement, sa fermeture le termine.
        async void SurveillerJeu()
        {
            if (releveJeu) return;
            prochainJeu = DateTime.Now.AddSeconds(3);
            releveJeu = true;
            bool lance;
            try { lance = await Task.Run(() => Sotf.JeuLance()); }
            catch { return; }
            finally { releveJeu = false; }
            if (!EstSotf) return;
            if (lance) jeuAbsentDepuis = DateTime.MinValue;
            if (lance != jeuOuvert)
            {
                jeuOuvert = lance;
                EnvoyerEtat();
            }
            if (etat != Etat.EnLigne || jeton == null) return;
            if (lance && !jeuVu)
            {
                jeuVu = true;
                NoterCheminJeu();
                Journal("[Appli] Sons of the Forest est lancé.");
                ChangerEtat(Etat.EnLigne, PartieEnCours);
            }
            else if (!lance && jeuVu)
            {
                // Fermé depuis 10 s au moins : lancé hors de Steam, le jeu se relance par Steam et
                // disparaît quelques secondes.
                if (jeuAbsentDepuis == DateTime.MinValue) jeuAbsentDepuis = DateTime.Now;
                if ((DateTime.Now - jeuAbsentDepuis).TotalSeconds < 10) return;
                jeuAbsentDepuis = DateTime.MinValue;
                jeuVu = false;
                Journal("[Appli] Sons of the Forest est fermé : envoi de la partie au cloud.");
                TerminerSotf();
            }
        }

        // Pendant la partie : chaque sauvegarde faite dans le jeu part au cloud (vérifié toutes
        // les 2 min). Si le PC de l'hôte s'éteint, les autres repartent de sa dernière sauvegarde.
        async void EnvoyerPartie()
        {
            if (synchroEnCours) return;
            prochaineSynchro = DateTime.Now.Add(IntervalleImports());
            synchroEnCours = true;
            try
            {
                await verrouEnvoi.WaitAsync();
                try
                {
                    if (etat != Etat.EnLigne || jeton == null || synchro.Local == null) return;
                    var p = Partie;
                    string pseudo = moi.Pseudo, j = jeton;
                    // Une sauvegarde reprise mais pas encore envoyée (envoi raté) repart au tour suivant.
                    if (await Task.Run(() => p.Importer(pseudo, false, JournalUi))) partieAEnvoyer = true;
                    if (!partieAEnvoyer) return;
                    var base_ = synchro.Local;
                    await Task.Run(() => synchro.EnvoyerTout(j, base_.Generation, base_, pseudo));
                    partieAEnvoyer = false;
                    Journal("[Appli] Sauvegarde envoyée au cloud (génération " + synchro.Local.Generation + ").");
                }
                finally { verrouEnvoi.Release(); }
            }
            catch (VerrouPerduException) { VerrouPerdu(); }
            catch (Exception ex)
            {
                Journal("[Appli] Envoi de la sauvegarde raté, nouvel essai dans " + MinutesEntreImports + " min : " + ex.Message);
            }
            finally
            {
                synchroEnCours = false;
                Progression(null, 0, 0);
            }
        }

        // Fin de l'hébergement (jeu fermé, ou « J'ai fini ») : la dernière sauvegarde de la partie
        // revient du jeu, part au cloud, et la place est rendue. Refusé tant que le jeu tourne : la
        // partie continuerait chez ce PC pendant qu'un autre la reprendrait.
        async void TerminerSotf()
        {
            if (!EstSotf || jeton == null || etat != Etat.EnLigne) return;
            if (Sotf.JeuLance())
            {
                fermetureDemandee = false;
                jeuVu = true;
                alerte = "Quitte d'abord Sons of the Forest (en sauvegardant avant, dans le jeu) : la partie part au cloud dès que le jeu est fermé.";
                EnvoyerEtat();
                return;
            }
            alerte = null;
            Journal("[Appli] Fin de la partie : envoi au cloud…");
            ChangerEtat(Etat.Envoi, "Envoi de la partie vers le cloud…");

            string fin;
            // Sans la dernière sauvegarde du jeu, la place n'est pas rendue : nouvel essai comme pour un envoi raté.
            if (await ReprendrePartie() && await EnvoyerFinal())
            {
                Journal("[Appli] Partie envoyée au cloud (génération " + synchro.Local.Generation + ").");
                await PreparerClientSotf();
                await Liberer(false);
                fin = "Partie envoyée au cloud : n'importe qui peut l'héberger maintenant.";
            }
            else if (!perdu)
            {
                envoiRate = true;
                prochainEssaiEnvoi = DateTime.Now.AddMinutes(2);
                fin = "La partie n'a pas pu être envoyée au cloud. Laisse l'appli ouverte : elle réessaie toute seule.";
            }
            else fin = alerte ?? "La partie a été reprise par quelqu'un d'autre.";
            partieInstallee = null;
            jeuVu = false;
            EmpecherVeille(false);
            if (perdu) await MettreDeCote(true);
            else await SauvegardeLocale("auto");
            ChangerEtat(Etat.Arrete, fin);
            if ((fermetureDemandee || options.FermerApres) && !envoiRate) Close();
        }

        // Sons of the Forest, avant l'envoi final : la dernière sauvegarde du jeu revient dans le
        // dossier du serveur. Faux si elle n'a pas pu être reprise (Minecraft : toujours vrai).
        async Task<bool> ReprendrePartie()
        {
            if (!EstSotf) return true;
            var p = Partie;
            string pseudo = moi.Pseudo, erreur = null;
            await verrouEnvoi.WaitAsync();
            try { await Task.Run(() => p.Importer(pseudo, false, JournalUi)); }
            catch (Exception ex) { erreur = ex.Message; }
            finally { verrouEnvoi.Release(); }
            if (erreur != null) Journal("[Appli] Dernière sauvegarde du jeu pas reprise : " + erreur);
            return erreur == null;
        }

        // Partie envoyée : une sauvegarde « client » avec le personnage de ce joueur, pour qu'il le
        // retrouve en rejoignant la partie chez un autre.
        async Task PreparerClientSotf()
        {
            if (!EstSotf) return;
            var p = Partie;
            string pseudo = moi.Pseudo;
            try { await Task.Run(() => p.PreparerClient(pseudo, JournalUi)); }
            catch (Exception ex) { Journal("[Appli] Personnage pas préparé pour rejoindre les autres : " + ex.Message); }
        }

        string cheminJeu;
        bool cheminJeuLu;

        // L'exe du jeu, noté la première fois que l'appli le voit tourner (null : jamais vu).
        string CheminJeu()
        {
            if (!cheminJeuLu)
            {
                cheminJeuLu = true;
                try { cheminJeu = File.Exists(Chemins.JeuSotf) ? File.ReadAllText(Chemins.JeuSotf).Trim() : null; }
                catch { cheminJeu = null; }
                if (cheminJeu != null && !File.Exists(cheminJeu)) cheminJeu = null;
            }
            return cheminJeu;
        }

        void NoterCheminJeu()
        {
            string chemin = Sotf.CheminJeu();
            if (chemin == null || chemin == CheminJeu()) return;
            cheminJeu = chemin;
            try { File.WriteAllText(Chemins.JeuSotf, chemin); }
            catch { }
        }

        void LancerJeu()
        {
            string chemin = CheminJeu();
            if (chemin == null) return;
            if (Sotf.JeuLance()) { Journal("[Appli] Sons of the Forest tourne déjà."); return; }
            try
            {
                Process.Start(new ProcessStartInfo(chemin) { WorkingDirectory = Path.GetDirectoryName(chemin), UseShellExecute = true });
                Journal("[Appli] Lancement de Sons of the Forest…");
            }
            catch (Exception ex) { Journal("[Appli] Sons of the Forest n'a pas pu être lancé : " + ex.Message); }
        }

        // ---------------------------------------------------------------- envoi du monde au cloud

        // Toutes les 2 min (MinutesEntreEnvois) : une coupure brutale de l'hôte ne perd que ça, et
        // l'arrêt n'a presque plus rien à envoyer.
        async void SynchroPeriodique()
        {
            if (synchroEnCours) return;
            prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
            if (!activite && joueurs.Count == 0 && options.TestEnvoi == 0) return;   // personne n'a joué : rien de neuf
            if (!await EnvoyerEnJeu() && etat == Etat.EnLigne && jeton != null)
                Journal("[Appli] Nouvel essai d'envoi dans " + MinutesEntreEnvois + " min.");
        }

        // Serveur en marche : on coupe l'écriture automatique le temps de copier les fichiers modifiés
        // (quelques secondes), puis on les envoie pendant que le jeu continue. Faux si ça a raté.
        async Task<bool> EnvoyerEnJeu()
        {
            if (synchroEnCours) return false;
            synchroEnCours = true;
            // Chunky en pause pendant l'écriture coupée : il reprend au tour suivant si personne n'est là.
            if (pregen == "en-cours") PauserPreGeneration("envoi du monde au cloud");
            bool ecritureCoupee = false;
            try
            {
                await verrouEnvoi.WaitAsync();
                try
                {
                    if (etat != Etat.EnLigne || jeton == null || synchro.Local == null) return false;
                    activite = joueurs.Count > 0;
                    var connus = synchro.Local.Hashes();
                    Envoi envoi;
                    if (EstPalworld)
                    {
                        envoi = await PreparerPalworld(connus);
                        if (envoi == null) return false;
                    }
                    else
                    {
                    var attente = new TaskCompletionSource<bool>();
                    attenteSauvegarde = attente;
                    EnvoyerCommande("save-off");
                    ecritureCoupee = true;
                    EnvoyerCommande("save-all flush");
                    var finie = await Task.WhenAny(attente.Task, Task.Delay(120000));
                    attenteSauvegarde = null;
                    if (finie != attente.Task)
                    {
                        // Le serveur n'a pas dit « Saved the game » : ses fichiers sont peut-être encore en
                        // cours d'écriture, ils ne partent pas (le « finally » du bas lui rend l'écriture).
                        Journal("[Appli] Le serveur n'a pas fini d'enregistrer le monde en 2 minutes : rien n'est envoyé cette fois.");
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
                    long generationBase = synchro.Local.Generation;
                    if (j == null) return false;
                    envoi.EnJeu = true;
                    await Task.Run(() => synchro.Publier(envoi, j, generationBase, moi.Pseudo));
                    Journal("[Appli] Monde envoyé au cloud (" + envoi.Objets.Count + " fichier(s) modifié(s)).");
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
                synchroEnCours = false;
                Progression(null, 0, 0);
            }
        }

        TimeSpan IntervalleEnvois()
        {
            return options.TestEnvoi > 0 ? TimeSpan.FromSeconds(options.TestEnvoi) : TimeSpan.FromMinutes(MinutesEntreEnvois);
        }

        // Serveur arrêté : envoie tout ce qui a changé. Renvoie vrai si le cloud a le monde.
        async Task<bool> EnvoyerFinal()
        {
            await verrouEnvoi.WaitAsync();
            try
            {
                for (int essai = 1; essai <= 3; essai++)
                {
                    string j = jeton;
                    if (j == null || synchro.Local == null) return false;
                    try
                    {
                        var base_ = synchro.Local;
                        await Task.Run(() => synchro.EnvoyerTout(j, base_.Generation, base_, moi.Pseudo));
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
            ChangerEtat(Etat.Envoi, EstSotf ? "Nouvel essai d'envoi de la partie…" : "Nouvel essai d'envoi du monde…");
            bool ok = await ReprendrePartie() && await EnvoyerFinal();
            if (ok)
            {
                Journal("[Appli] " + (EstSotf ? "Partie envoyée" : "Monde envoyé") + " au cloud (génération " + synchro.Local.Generation + ").");
                await PreparerClientSotf();
                await Liberer(passerApresEnvoi);
                passerApresEnvoi = false;
                ChangerEtat(Etat.Arrete, EstSotf ? "Partie envoyée au cloud : n'importe qui peut l'héberger maintenant." : "Monde envoyé au cloud.");
                if (fermetureDemandee) Close();
            }
            else if (perdu)
            {
                await MettreDeCote(true);
                ChangerEtat(Etat.Arrete, alerte ?? detail);
            }
            else ChangerEtat(Etat.Arrete, (EstSotf ? "La partie" : "Le monde") + " n'a toujours pas pu être envoyé" + (EstSotf ? "e" : "") + ". Nouvel essai dans 2 minutes (laisse l'appli ouverte).");
        }

        // Verrou perdu : le monde de ce PC n'est plus la bonne version. On ne l'envoie pas,
        // on le garde dans « sauvegardes » et on ne le proposera plus à l'envoi.
        async Task MettreDeCote(bool sauvegarder)
        {
            envoiRate = passerApresEnvoi = false;
            bool gardee = !sauvegarder || await SauvegardeLocale("conflit");
            synchro.EnvoiEnAttente = false;
            // Sans copie dans « sauvegardes », les changements de ce PC ne sont pas « déjà mis de côté » :
            // le prochain démarrage les gardera lui-même (« avant-synchro ») avant de reprendre le monde du
            // cloud, et s'arrêtera s'il n'y arrive pas non plus.
            synchro.IgnorerChangements = gardee;
            if (!gardee) Journal("[Appli] Le monde de ce PC reste dans le dossier du serveur : il sera gardé dans « sauvegardes » avant la prochaine synchro.");
            synchro.SauverEtat();
        }

        // ---------------------------------------------------------------- passage de main

        async void LancerPassage()
        {
            // Sons of the Forest : la partie est dans le jeu de l'hôte, il la quitte d'abord.
            if (jeton == null || etat != Etat.EnLigne || passage || transfert || EstSotf) return;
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
            EnvoyerCommande("say " + moi.Pseudo + " arrête d'héberger. Pour garder le serveur allumé, ouvre l'appli " + Chemins.NomAppli + " et clique sur « Prendre la main ».");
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
            EnvoyerCommande("say Finalement, " + moi.Pseudo + " continue d'héberger.");
            EnvoyerEtat();
        }

        Dictionary<string, object> Candidat()
        {
            return Json.Dico(Json.Dico(Hebergeur(), "passage"), "candidat");
        }

        // Quelqu'un a accepté de reprendre.
        void VerifierPassage()
        {
            if (!passage || transfert || etat != Etat.EnLigne) return;
            var c = Candidat();
            if (c == null) return;
            transfert = true;
            PasserLaMain(Json.Texte(c, "machine"), Json.Texte(c, "pseudo"));
            EnvoyerEtat();
        }

        // On envoie le monde pendant que les joueurs jouent encore, on attend que le repreneur l'ait
        // récupéré (Precharger, de son côté ; les applis d'avant ne le font pas et ne sont pas
        // attendues), puis on prévient, on arrête, on envoie les dernières minutes et on libère pour
        // lui (FinServeur). Les joueurs ne restent dehors que le temps de l'arrêt et du démarrage.
        async void PasserLaMain(string machine, string qui)
        {
            Journal("[Appli] " + qui + " prend la main : envoi du monde pendant que les joueurs continuent…");
            EnvoyerCommande("say " + qui + " prend la main. Continuez à jouer : le monde part d'abord vers son PC.");
            attentePret = true;
            EnvoyerEtat();
            try
            {
                while (synchroEnCours) await Task.Delay(500);   // un envoi périodique déjà parti : il compte aussi
                if (etat != Etat.EnLigne || !transfert) return;
                await EnvoyerEnJeu();
                long generation = synchro.Local != null ? synchro.Local.Generation : 0;
                var limite = DateTime.Now.AddMinutes(MinutesAttenteRepreneur);
                while (etat == Etat.EnLigne && transfert)
                {
                    var c = Candidat();
                    if (c == null || Json.Texte(c, "machine") != machine)
                    {
                        // Il a renoncé : on continue d'héberger en attendant quelqu'un d'autre.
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
                if (etat == Etat.EnLigne && transfert) { var t = Arreter("Le serveur passe chez " + qui + " : reconnecte-toi dans une minute, même adresse."); }
            });
        }

        async void PrendreRelais()
        {
            if (relais || etat != Etat.Arrete || jeton != null || majEnCours || actuel == null || EstSotf) return;
            if (string.IsNullOrEmpty(moi.Pseudo)) { DemanderPseudo(); return; }
            if (!MajAppli.Installee()) { alerte = "Attends la fin de la mise à jour de l'appli avant de prendre la main."; EnvoyerEtat(); return; }
            // Sans VPS : ne pas couper la partie des potes pour une box où ils ne pourraient pas entrer.
            if (BoxAVerifier()) { VerifierBox(PrendreRelais, true); return; }
            ReponseNuage r;
            // precharge : ce PC récupère le monde pendant que l'autre héberge encore (Precharger).
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", moi.Pseudo }, { "precharge", true }, { "battement", true } };
            try { r = await Task.Run(() => Nuage.Appeler("POST", "/candidater", corps)); }
            catch (Exception ex) { OublierBox(); NuageKo(ex); return; }
            if (!r.Ok)
            {
                OublierBox();
                string raison = Json.Texte(r.Donnees, "raison");
                alerte = raison == "deja-pris" ? "Quelqu'un d'autre a déjà pris la main." : "Le passage de main n'est plus d'actualité.";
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

        // Repreneur, pendant que l'autre PC héberge encore : on récupère la dernière génération du
        // monde (puis celle qu'il envoie en nous voyant arriver), et on lui dit laquelle on a. Il
        // n'arrête son serveur qu'ensuite : il ne reste alors que ses dernières minutes à faire passer.
        async void Precharger()
        {
            if (!relais || prechargeEnCours || EstSotf || jeton != null) return;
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
                        // Comme au démarrage (SynchroniserAvantDemarrage) : des changements pas encore mis
                        // de côté le seront au démarrage, sous le verrou. On n'y touche pas ici.
                        if (sync.ChangementsLocaux(fichiers) && !sync.IgnorerChangements && SynchroServeur.AUnMonde(fichiers))
                            return "ce PC a des changements qui ne sont pas dans le cloud";
                        // Rien d'unique sur ce PC : une récupération coupée (réseau, antivirus, appli
                        // fermée) ne laisse que des fichiers du cloud, à ne pas prendre au démarrage pour
                        // des changements à mettre de côté. Recuperer le remet à faux une fois fini.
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

        // Le monde ne peut pas être récupéré en avance : l'hébergeur n'attend pas, il arrivera au démarrage.
        void RenoncerPrecharge(string raison)
        {
            prechargeImpossible = true;
            Journal("[Appli] Monde pas récupéré en avance (" + raison + ") : il arrivera au démarrage.");
            DireRenoncement();
        }

        // Redit à chaque sondage (Precharger) tant que l'hébergeur ne l'a pas reçu.
        async void DireRenoncement()
        {
            if (renoncementDit || renoncementEnCours) return;
            renoncementEnCours = true;
            try { renoncementDit = await DireAuPasseur(new Dictionary<string, object> { { "precharge", false } }); }
            finally { renoncementEnCours = false; }
        }

        // Le repreneur dit à l'hébergeur où il en est (même route que pour se proposer ; « maj » : le
        // Worker refuse si on n'est plus candidat, sans nous réinscrire). Plus rien après « Annuler ».
        // Vrai quand c'est inutile de le redire (arrivé, ou plus candidat).
        async Task<bool> DireAuPasseur(Dictionary<string, object> champs)
        {
            if (!relais) return true;
            champs["machine"] = moi.Machine;
            champs["pseudo"] = moi.Pseudo;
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

        // Repreneur : toutes les 10 s, redit au Worker que cette appli attend toujours, même pendant
        // la récupération du monde. Sans nouvelles pendant une minute, le Worker retire la candidature :
        // l'hébergeur garde alors son serveur allumé au lieu de l'arrêter pour quelqu'un qui n'est plus là.
        async void Battement()
        {
            prochainBattement = DateTime.Now.AddSeconds(10);
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", moi.Pseudo }, { "maj", true }, { "battement", true } };
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/candidater", corps, null, null, 15000));
                if (relais) MajDistant(r.Donnees);
            }
            catch { }   // réseau : le battement suivant le redira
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

        // ---------------------------------------------------------------- arrêt

        // Serveur vide (Minecraft ou Palworld, qui tourne sur ce PC) depuis MinutesServeurVide : arrêt
        // comme le bouton (monde enregistré, envoyé au cloud, place rendue). Le délai repart de zéro
        // dès que quelqu'un se connecte, pendant un passage de main ou si l'hôte dit « Laisser tourner ».
        void SurveillerVide(DateTime t)
        {
            bool vide = etat == Etat.EnLigne && jeton != null && !perdu && !passage && !transfert
                && !EstSotf && serveur != null && !serveur.HasExited && joueurs.Count == 0;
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
            double reste = MinutesServeurVide * 60 - (t - videDepuis).TotalSeconds;
            if (reste > SecondesAvantArretAuto) return;
            if (arretAutoA == 0)
            {
                arretAutoA = Epoque() + (long)(reste * 1000);
                Journal("[Appli] Personne sur le serveur depuis " + (MinutesServeurVide - SecondesAvantArretAuto / 60)
                    + " minutes : il s'arrêtera tout seul dans " + (int)Math.Ceiling(reste / 60) + " minutes si personne ne vient.");
                EnvoyerEtat();
                AttirerAttention();
            }
            if (reste > 0) return;
            videDepuis = DateTime.MinValue;
            arretAutoA = 0;
            Journal("[Appli] Personne sur le serveur depuis " + MinutesServeurVide + " minutes : arrêt automatique (le monde est enregistré puis envoyé au cloud).");
            arretAutoFait = true;
            // Message lu par qui arriverait pile pendant l'arrêt (Minecraft : expulsion ; Palworld : annonce).
            var a = Arreter("Le serveur s'arrête tout seul : personne n'y jouait. Relance-le depuis Cloudex.");
        }

        // Pré-génération du monde (PreGeneration) : Chunky tourne quand le serveur Minecraft qui tourne
        // ici est vide depuis une minute, et s'arrête dès que quelqu'un arrive, qu'un envoi du monde
        // commence ou qu'une main passe. Java passe alors sous la priorité normale : le PC de l'hôte
        // garde la main pour le reste.
        void SuivrePreGeneration(DateTime t)
        {
            if (EstSotf || EstPalworld || serveur == null || serveur.HasExited) return;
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
            foreach (var c in PreGeneration.Commandes(pregen)) EnvoyerCommande(c);
            pregen = "en-cours";
            pregenReponse = t;
            try { serveur.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch { }
            Journal(nouvelle
                ? "[Appli] Personne sur le serveur : pré-génération du monde (" + PreGeneration.Rayon + " blocs autour du centre), en pause dès que quelqu'un se connecte."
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
            Journal("[Appli] Pré-génération du monde terminée : plus de terrain à générer pendant le jeu à moins de " + PreGeneration.Rayon + " blocs du centre.");
        }

        // « Laisser tourner » pendant le compte à rebours : le délai repart de zéro.
        void LaisserTourner()
        {
            if (arretAutoA == 0) return;
            arretAutoA = 0;
            videDepuis = DateTime.Now;
            Journal("[Appli] Arrêt automatique repoussé : le serveur reste allumé (" + MinutesServeurVide + " minutes de plus s'il reste vide).");
            EnvoyerEtat();
        }

        // « coupable » : arrêt demandé par l'hôte (bouton, fermeture, extinction de Windows), qui
        // coupe un lancement pas encore prêt (CouperLancement). Pas les arrêts automatiques.
        async Task Arreter(string messageExpulsion, bool coupable = false)
        {
            var p = serveur;
            if (p == null || p.HasExited) return;
            if (coupable && CouperLancement(p)) return;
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

        // « Arrêter » avant que le serveur soit prêt (lancé par erreur) : personne n'a pu y jouer
        // (Paper et Palworld ne laissent entrer qu'une fois prêts), il n'y a rien à enregistrer.
        // Paper ne lit « stop » qu'à la fin de son chargement : au lieu d'attendre la fin du lancement
        // puis l'enregistrement, l'envoi et la copie locale, le serveur est coupé tout de suite et ce
        // qu'il a pu écrire en se chargeant est remis comme dans le cloud (RemettreCommeAvant). Jamais
        // si un joueur est entré (ligne « Done » pas reconnue d'une nouvelle version de Paper…).
        bool lancementCoupe;

        bool CouperLancement(Process p)
        {
            var local = synchro != null ? synchro.Local : null;
            if (etat != Etat.Demarrage || aEteEnLigne || jeton == null || perdu || joueurs.Count > 0 || activite
                || local == null || !SynchroServeur.AUnMonde(local.Fichiers)) return false;
            lancementCoupe = true;
            // Avant de tuer le serveur, et gardé sur le disque : même si l'appli est fermée avant la
            // remise, ce qu'écrivait Paper n'est jamais envoyé au cloud (pas de rattrapage) et le
            // prochain démarrage reprend le monde du cloud (SynchroniserAvantDemarrage).
            synchro.EnvoiEnAttente = false;
            synchro.IgnorerChangements = true;
            synchro.SauverEtat();
            Journal("[Appli] Arrêt avant la fin du lancement : serveur coupé tout de suite, rien à enregistrer.");
            ChangerEtat(Etat.Arret, "Arrêt du lancement…");
            try { p.Kill(); }
            catch { }
            return true;
        }

        // Après CouperLancement : le dossier du serveur reprend la génération que ce PC venait de
        // récupérer (seuls les fichiers changés sont relus dans le cloud). Faux (cloud injoignable…) :
        // rien n'est envoyé non plus, le prochain démarrage reprendra le monde du cloud.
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

        async void FinServeur(Process p)
        {
            if (p != serveur) return;
            finServeurEnCours = true;
            try { await FinServeur2(p); }
            finally { finServeurEnCours = false; }
        }

        async Task FinServeur2(Process p)
        {
            bool prevu = etat == Etat.Arret;
            int code = 0;
            try { code = p.ExitCode; }
            catch { }
            serveur = null;
            entreeServeur = null;
            if (annulPlayit != null) annulPlayit.Cancel();
            FermerDirect();
            directEtat = "";
            directPrevu = false;
            directEtape = null;
            ArreterPlayitd();
            relancerAdresse = null;
            erreurAntivirus = false;
            EmpecherVeille(false);
            joueurs.Clear();
            adresseJava = bedrockHote = bedrockPort = null;
            playitEtat = "";
            erreurAdresse = null;
            Journal(prevu ? "[Appli] Serveur arrêté." : "[Appli] Le serveur s'est arrêté tout seul (code " + code + ").");
            // Paper lancé sans paperclip (démarrage rapide) et arrêté avant d'être prêt : après deux
            // fois, retour au lancement habituel pour cette version de Paper.
            if (!prevu && !aEteEnLigne && demarrageRapide != null)
            {
                DemarrageRapide.NoterEchec(demarrageRapide, "arrêté avant d'être prêt (code " + code + ")");
                demarrageRapide = null;
            }

            string fin = !prevu ? "Le serveur s'est arrêté tout seul : regarde la console."
                : arretAutoFait ? "Arrêté tout seul : personne n'y jouait depuis " + MinutesServeurVide + " minutes."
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
            if (coupe) demarrageRapide = null;   // enregistrement du démarrage rapide interrompu : rien à en tirer
            if (coupe && jeton != null && !perdu)
            {
                await RemettreCommeAvant();
                await Liberer(false);
                transfert = passage = false;
                ChangerEtat(Etat.Arrete, "Lancement arrêté : rien n'a changé.");
                if (extinction) FermerPourExtinction();
                else if (fermetureDemandee || fermerApresPassage || options.FermerApres) Close();
                return;
            }
            if (EstPalworld && jeton != null && !perdu && !Palworld.SavesEntiers(Ici.Dossier))
            {
                // Arrêt brutal en pleine écriture : un .sav tronqué ne doit jamais remplacer le monde du
                // cloud, qui garde le dernier envoi (2 min au plus). Celui de ce PC est mis de côté.
                alerte = "Le serveur Palworld s'est arrêté pendant qu'il écrivait le monde : rien n'est envoyé au cloud, qui garde le dernier envoi. Le monde de ce PC est gardé dans « sauvegardes », et le serveur dédié a les siennes dans son dossier backup.";
                Journal("[Appli] " + alerte);
                await MettreDeCote(true);
                await Liberer(false);
                transfert = passage = false;
                ChangerEtat(Etat.Arrete, alerte);
                if (extinction) FermerPourExtinction();
                else if (fermetureDemandee || fermerApresPassage || options.FermerApres) Close();
                return;
            }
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
                    fin = "Le monde n'a pas pu être envoyé au cloud. Laisse l'appli ouverte : elle réessaie toute seule.";
                }
            }
            transfert = passage = false;
            if (perdu)
            {
                await MettreDeCote(aEteEnLigne);
                ChangerEtat(Etat.Arrete, alerte ?? "Serveur arrêté : quelqu'un d'autre l'a repris.");
            }
            else
            {
                // Copie locale après l'envoi : en cas de passage de main, l'autre PC n'attend pas le zip.
                // Windows attend pour s'éteindre : le cloud a le monde, la copie locale attendra.
                if (aEteEnLigne && !extinction) await SauvegardeLocale("auto");
                ChangerEtat(Etat.Arrete, fin);
            }
            if (extinction) { FermerPourExtinction(); return; }
            FabriquerCacheJava();
            if ((fermetureDemandee || fermerApresPassage || options.FermerApres) && !envoiRate) Close();
        }

        // Après un hébergement qui a enregistré ce que Paper charge : le cache du démarrage rapide se
        // fabrique en tâche de fond (une dizaine de secondes de calcul, priorité basse). Fermer l'appli
        // l'interrompt sans dommage : il se fera après le prochain hébergement.
        async void FabriquerCacheJava()
        {
            var l = demarrageRapide;
            demarrageRapide = null;
            if (l == null || l.Configuration == null) return;
            await FabriquerCache(Ici.Dossier, jvmLance, l);
        }

        async Task FabriquerCache(string dossier, string jvm, DemarrageRapide.Lancement l)
        {
            if (cacheJavaEnCours) return;
            cacheJavaEnCours = true;
            try
            {
                string note = await Task.Run(() => DemarrageRapide.Fabriquer(dossier, Chemins.Java, jvm, l));
                if (note != null) Journal("[Appli] " + char.ToUpper(note[0]) + note.Substring(1) + ".");
            }
            catch (Exception ex) { Journal("[Appli] Cache de démarrage rapide pas fabriqué : " + ex.Message); }
            finally { cacheJavaEnCours = false; }
        }

        // PC éteint ou appli fermée juste après la partie : l'enregistrement est là, pas le cache. Il se
        // fabrique dès que l'appli est rouverte et ne fait rien, sinon il n'existerait jamais sur ce PC.
        async void CacheJavaEnAttente()
        {
            if (cacheJavaEnCours || actuel == null || EstSotf || EstPalworld || synchro == null || etat != Etat.Arrete || jeton != null || relais
                || majEnCours || synchroEnCours || fermetureDemandee || !DemarrageRapide.EnAttente(DossierAot)) return;
            string dossier = Ici.Dossier, aot = DossierAot, jvm = ReglagesJvm();
            DemarrageRapide.Lancement l = null;
            try { l = await Task.Run(() => DemarrageRapide.Preparer(dossier, aot, Chemins.Java, jvm)); }
            catch { }
            if (l != null && l.Configuration != null && File.Exists(l.Configuration)) await FabriquerCache(dossier, jvm, l);
        }

        // Vrai si le point de sauvegarde a bien été écrit.
        async Task<bool> SauvegardeLocale(string prefixe)
        {
            ChangerEtat(etat, "Sauvegarde du monde sur ce PC…");
            bool faite = false;
            try
            {
                await Task.Run(() => SauvegarderMonde(prefixe));
                faite = true;
                Journal("[Appli] " + (EstSotf ? "Partie sauvegardée" : "Monde sauvegardé") + " sur ce PC.");
            }
            catch (Exception ex) { Journal("[Appli] La sauvegarde locale du monde a échoué : " + ex.Message); }
            MajDerniereSauvegarde();
            return faite;
        }

        // Sauvegarde du monde sur ce PC, sans doublons (SauvegardesLocales). Minecraft : le dossier
        // « world » et les réglages. Sons of the Forest : la sauvegarde de la partie, les personnages
        // et partie.json. « fichiers » : l'analyse du dossier si elle vient d'être faite.
        PointSauvegarde SauvegarderMonde(string prefixe, Dictionary<string, Fichier> fichiers = null)
        {
            if (fichiers == null) fichiers = synchro.Analyser();
            var racines = new[] { "partie.json", "server.properties", "ops.json", "whitelist.json", "banned-players.json", "banned-ips.json", "usercache.json" };
            var dossiers = EstSotf ? new[] { "monde/", "personnages/" } : MondeMinecraft.Dossiers;
            bool pal = EstPalworld;
            var choisis = fichiers.Where(e => pal || dossiers.Any(d => e.Key.StartsWith(d, StringComparison.OrdinalIgnoreCase))
                    || racines.Contains(e.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
            if (!SynchroServeur.AUnMonde(choisis)) throw new Exception("pas de monde dans le dossier du serveur");
            // Le même monde que la génération de ce PC : la liste des sauvegardes ne la montre qu'une fois.
            var local = synchro.Local;
            long generation = local != null && !synchro.ChangementsLocaux(fichiers) ? local.Generation : 0;
            return SauvegardesLocales.Creer(Ici.Sauvegardes, prefixe, Ici.Dossier, choisis, generation, moi.Pseudo, JournalUi);
        }

        // Extinction de Windows pendant que ce PC héberge (Minecraft, Palworld) : on répond « pas
        // encore » à WM_QUERYENDSESSION avec une raison, Windows l'affiche sur son écran d'arrêt et
        // attend. Le serveur s'arrête et le monde part au cloud comme au bouton, puis l'appli se ferme
        // et Windows reprend l'extinction tout seul. « Arrêter quand même » : WM_ENDSESSION, qui
        // passe par OnFormClosing (ArretUrgence, monde enregistré sur ce PC et rattrapé au lancement).
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool ShutdownBlockReasonCreate(IntPtr fenetre, string raison);
        [DllImport("user32.dll")]
        static extern bool ShutdownBlockReasonDestroy(IntPtr fenetre);
        const int WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16;
        bool extinction;          // Windows attend la fin de l'arrêt pour s'éteindre
        bool finServeurEnCours;   // FinServeur : envoi final et place rendue après l'arrêt du serveur

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_QUERYENDSESSION && RetenirExtinction())
            {
                m.Result = IntPtr.Zero;
                return;
            }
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
                    // Extinction annulée : l'arrêt en cours finit normalement, l'appli reste ouverte.
                    extinction = fermetureDemandee = false;
                    try { ShutdownBlockReasonDestroy(Handle); }
                    catch { }
                    EnvoyerEtat();
                }
            }
            base.WndProc(ref m);
        }

        bool RetenirExtinction()
        {
            if (apercu || fermetureForcee || EstSotf) return false;
            if (extinction) return true;
            // Serveur allumé (ou en train de s'arrêter), ou envoi de fin d'arrêt : ces chemins-là ferment
            // l'appli à la fin (FermerPourExtinction). Les autres (nouvel essai d'envoi, rattrapage)
            // laissent Windows faire comme avant : le monde reste sur ce PC, rattrapé au lancement.
            if (serveur == null && !finServeurEnCours) return false;
            extinction = true;
            fermetureDemandee = true;
            try { ShutdownBlockReasonCreate(Handle, "Cloudex enregistre le monde et l'envoie au cloud. L'ordinateur s'éteint tout seul juste après."); }
            catch { }
            Journal("[Appli] Windows s'éteint : arrêt du serveur et envoi du monde au cloud d'abord.");
            if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
            else EnvoyerEtat();
            return true;
        }

        // Fin de l'arrêt pendant une extinction : envoyé ou pas (alors rattrapé au prochain
        // lancement), l'appli se ferme pour que Windows continue.
        void FermerPourExtinction()
        {
            try { ShutdownBlockReasonDestroy(Handle); }
            catch { }
            fermetureForcee = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool occupe = etat != Etat.Arrete || jeton != null || relais;
            if (occupe && !apercu && !fermetureForcee)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
                {
                    ArretUrgence();
                    base.OnFormClosing(e);
                    return;
                }
                e.Cancel = true;
                // Réglages en cours d'envoi : quelques secondes, l'appli se ferme ensuite (FinMajPlugins).
                if (etat == Etat.Arret || etat == Etat.Envoi || reglagesEnCours || retourEnCours) { fermetureDemandee = true; EnvoyerEtat(); return; }
                int autres = joueurs.Count(n => !string.Equals(n, moi.Pseudo, StringComparison.OrdinalIgnoreCase));
                if (pageprete)
                    Poster(new Dictionary<string, object>
                    {
                        { "type", "fermeture" }, { "etat", NomsEtats[(int)etat] }, { "autres", autres },
                        { "envoiRate", envoiRate }, { "relais", relais }, { "plugins", majPluginsEnCours },
                        { "jeuLance", EstSotf && Sotf.JeuLance() }
                    });
                else if (EstSotf && etat == Etat.EnLigne && Sotf.JeuLance())
                    MessageBox.Show(this, "Tu héberges la partie : sauvegarde puis quitte d'abord Sons of the Forest. L'appli l'envoie alors au cloud et libère la place.",
                        "Fermer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (MessageBox.Show(this, EstSotf ? "Tu héberges la partie. L'envoyer au cloud puis fermer ?" : "Le serveur tourne encore. L'arrêter proprement puis fermer ?", "Fermer",
                             MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    fermetureDemandee = true;
                    if (EstSotf) TerminerSotf();
                    else { var t = Arreter(null, true); }
                }
                return;
            }
            if (etat == Etat.Synchro && jeton != null)
            {
                // Fermeture pendant la récupération du monde : on rend la place tout de suite.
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
            // Port ouvert par l'essai de la box, serveur jamais lancé : refermé avant de partir.
            Box.Ouverture ouvert = directOuverture;
            directOuverture = null;
            if (ouvert != null) try { Task.Run(() => ConnexionDirecte.Fermer(ouvert)).Wait(3000); } catch (AggregateException) { }
            base.OnFormClosing(e);
        }

        // Fermeture de session Windows, ou erreur fatale de l'appli (Program.Incident, appelée sur le
        // fil qui plante) : le serveur de jeu enregistre le monde et s'arrête. Au lancement suivant,
        // l'appli envoie au cloud ce qui est resté sur ce PC.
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
            ArreterPlayitd();
        }

        // ---------------------------------------------------------------- mise à jour de l'appli

        async void VerifierMaj()
        {
            prochaineMaj = DateTime.Now.AddMinutes(30);
            if (majEnCours || creationEnCours || etat != Etat.Arrete || jeton != null || relais || apercu) return;
            // Le code tapé choisit le cloud : l'appli elle-même ne doit pas en venir, sinon un code
            // envoyé par un inconnu suffirait à lancer son programme sur ce PC (voir Versions.cs).
            bool github = Versions.Suivies;
            if (!github && (!Connexion.Prete || Connexion.Installation != null)) return;
            // Une installation ou un premier code en cours : l'appli ne se relance pas sous les doigts.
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
                if (redemarrer)
                {
                    Journal("[Appli] Mise à jour installée : redémarrage de l'appli.");
                    var args = Environment.GetCommandLineArgs().Skip(1).Where(a => a != "--redemarrage").Concat(new[] { "--redemarrage" });
                    // L'exe du nouveau nom s'il est là : c'est par ici que l'ancien nom passe au nouveau.
                    Process.Start(File.Exists(Chemins.Exe) ? Chemins.Exe : Application.ExecutablePath, Program.Arguments(args));
                    relancee = true;
                    fermetureForcee = true;
                    Close();
                    return;
                }
                Journal("[Appli] Mise à jour installée.");
                pageprete = false;
                vue.Reload();
            }
            catch (Exception ex) { Journal("[Appli] Mise à jour impossible pour l'instant : " + ex.Message); }
            finally
            {
                majEnCours = false;
                Progression(null, 0, 0);
                if (!relancee) EnvoyerEtat();
            }
        }

        // ---------------------------------------------------------------- mise à jour du cloud (Installation.cs)

        DateTime prochaineMajCloud = DateTime.MinValue;
        bool majCloudEnCours, reconnexionProposee;

        // Installation guidée, sur un PC de l'admin : les Workers suivent l'appli, si personne n'héberge au
        // moment de les envoyer. connecter : la personne vient d'accepter de se reconnecter à Cloudflare.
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
                if (!expiree && !await Task.Run(() => Installation.QuelquunHeberge()))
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
            if (!expiree || (reconnexionProposee && refus == null)) return;
            reconnexionProposee = true;
            Poster(new Dictionary<string, object> { { "type", "cloudEnRetard" }, { "refus", refus } });
        }

        // ---------------------------------------------------------------- stockage et quotas (Stockage.cs)

        DateTime prochainStockage = DateTime.MinValue;
        bool joursEnCours, reconnexionEnCours;

        bool StockageVisible { get { return !apercu && Connexion.Installation != null && EstAdmin; } }

        void PosterStockage(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "stockage" }, { cle, valeur } });
        }

        // De quoi prévenir sans qu'on ouvre la page.
        async void SurveillerStockage()
        {
            prochainStockage = DateTime.Now.AddHours(6);
            try { await Task.Run(() => Stockage.LireOctets()); }
            catch (Exception) { return; }   // la page dira pourquoi
            EnvoyerEtat();
        }

        // Trois lectures à part : la plus lente (compter les mondes) ne retient pas les autres. jours : change
        // d'abord le nombre de jours de versions gardés, les compteurs de Cloudflare se lisent ensuite.
        async void OuvrirStockage(int? jours)
        {
            if (!StockageVisible || (jours != null && joursEnCours)) return;
            string cloud = Connexion.Url;
            if (jours == null) LireDisque();
            else joursEnCours = true;
            var serveurs = LireServeurs(jours);
            if (jours != null) await serveurs;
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

        async Task LireServeurs(int? jours)
        {
            string rate = null;
            try
            {
                var place = await Task.Run(() => Stockage.Serveurs(jours));
                if (jours != null) Journal("[Appli] Versions des mondes gardées " + jours + " jours.");
                PosterStockage("serveurs", place);
            }
            catch (AccesRefuseException) { rate = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { rate = ex.Message; }
            if (jours != null)
            {
                // Le cloud a pu enregistrer le réglage avant que la réponse se perde : montrer celui qui vaut.
                if (rate != null) try { PosterStockage("serveurs", await Task.Run(() => Stockage.Serveurs(null))); } catch (Exception) { }
                joursEnCours = false;
            }
            if (rate != null) PosterStockage("erreurServeurs", rate);
        }

        async void LireDisque()
        {
            try { PosterStockage("pc", await Task.Run(() => Stockage.Disque())); }
            catch (Exception ex) { Journal("[Appli] Place sur ce PC illisible : " + ex.Message); }
        }

        async void ReconnecterStockage()
        {
            if (!StockageVisible || reconnexionEnCours) return;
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
            if (erreur == null) OuvrirStockage(null);
            else PosterStockage("cloudflare", new Dictionary<string, object> { { "erreur", erreur }, { "reconnecter", !CompteCloudflare.Relie } });
        }

        async void ViderCache()
        {
            if (!StockageVisible) return;
            if (etat == Etat.Arrete && jeton == null && !majEnCours && !creationEnCours && !synchroEnCours && !prechargeEnCours) await Task.Run(() => Stockage.ViderCache());
            else Journal("[Appli] Cache pas vidé : l'appli s'en sert, réessaie dans un moment.");
            LireDisque();
        }

        // ---------------------------------------------------------------- playit.gg

        // fichierSecret : la clé du tunnel de ce serveur (la même pour tous ceux qui ont son code,
        // donnée par le Worker) ; on ne la supprime ni ne la refait jamais ici, sinon l'adresse changerait.
        void DemarrerPlayit(string fichierSecret, string nomServeur, string code, CancellationToken jeton)
        {
            try
            {
                string secret = LireSecret(fichierSecret);
                if (secret == null)
                {
                    InfoPlayit("erreur", "La clé du tunnel playit de ce serveur manque : préviens l'admin du serveur.");
                    return;
                }

                var donnees = Playit.Appeler("/agents/rundata", new Dictionary<string, object>(), secret);
                if (donnees.Statut != "success")
                {
                    InfoPlayit("erreur", "playit.gg refuse le tunnel (préviens l'admin du serveur si ça dure) : " + donnees.Brut);
                    return;
                }
                if (jeton.IsCancellationRequested) return;

                string manque = ExeEnPlace("app/playit/playitd.exe", Chemins.Playitd);
                if (manque != null)
                {
                    InfoPlayit("erreur", manque);
                    return;
                }
                // Le téléchargement a pu durer : le serveur s'est peut-être arrêté entre-temps.
                if (jeton.IsCancellationRequested) return;
                LancerPlayitd(fichierSecret);
                if (PreparerTunnels(secret, nomServeur, jeton)) SynchroDns(code);
            }
            catch (Exception ex)
            {
                if (!jeton.IsCancellationRequested)
                    InfoPlayit("erreur", LancementRefuse(ex) ? AvisAntivirus("playitd.exe")
                        : "playit.gg n'a pas pu démarrer : " + ex.Message);
            }
        }

        // Connexion directe, une fois Paper prêt : port de l'emplacement ouvert sur la box vers Paper,
        // puis le Worker vérifie de l'extérieur et fait viser la box par le SRV. Sinon, le relais.
        async void EssayerDirect()
        {
            string j = jeton;
            Process p = serveur;
            int interne = port, externe = 0;
            try { externe = (int)Json.Nombre(Json.Lire(Ici.Relais), "java"); }
            catch { }
            if (externe <= 0 || j == null || p == null)
            {
                if (directEtape != null) { directEtat = "relais"; directRaison = "erreur"; EnvoyerEtat(); }
                return;
            }
            directEtat = "essai";
            directRaison = null;
            if (directEtape != null) directEtape = "port";
            EnvoyerEtat();
            string raison = null;
            bool actif = false;
            try
            {
                string ipLocale = await Task.Run(() => ConnexionDirecte.IpLocale());
                var etapes = new List<string>();
                Box.Ouverture o;
                try { o = await Task.Run(() => ConnexionDirecte.Ouvrir("TCP", externe, interne, ipLocale, etapes.Add)); }
                finally { foreach (var e in etapes) Journal("[Appli] Connexion directe, " + e); }
                // Lancement coupé entre-temps : port refermé, sauf si un autre lancement a pris la suite (même
                // port de la box, c'est maintenant le sien).
                if (serveur != p) { var perime = o; if (serveur == null) { var t = Task.Run(() => ConnexionDirecte.Fermer(perime)); } throw new InvalidOperationException("coupee"); }
                directOuverture = o;
                // Port 25565 de la box vers Paper aussi (20/12/2026) : TLauncher ne lit pas le SRV et frappe
                // <nom>:25565 ; le Worker fait alors viser la box par le nom lui-même. Sans lui, le relais.
                Box.Ouverture ancien25565 = direct25565;
                direct25565 = null;
                if (ancien25565 != null) await Task.Run(() => ConnexionDirecte.Fermer(ancien25565));
                var notes25565 = new List<string>();
                Box.Ouverture o25565 = await Task.Run(() => ConnexionDirecte.Ouvrir25565(interne, o, ipLocale, notes25565.Add));
                foreach (var n in notes25565) Journal(n);
                if (serveur != p) { if (o25565 != null && serveur == null) { var t = Task.Run(() => ConnexionDirecte.Fermer(o25565)); } throw new InvalidOperationException("coupee"); }
                direct25565 = o25565;
                // Port ouvert pendant la fin du démarrage : le Worker vérifie par une demande de statut, à
                // laquelle Paper ne répond (il raccroche) qu'une fois prêt.
                while (serveur == p && etat == Etat.Demarrage) await Task.Delay(100);
                if (serveur != p) throw new InvalidOperationException("coupee");
                // Bedrock à son port (21/12/2026) : TCP et UDP de l'emplacement vers Geyser, vérifiés par le
                // Worker (signalisation en TCP) ; la box passe alors avant le relais dans l'annonce de Geyser.
                // L'ancienne redirection est refermée (attendue) avant d'en redemander une au même port.
                Box.Ouverture[] ancienBedrock = directBedrock;
                bool avaitBedrock = directBedrockVerifie;
                directBedrock = null;
                directBedrockVerifie = false;
                if (avaitBedrock) MajAnnonceBedrock();
                if (ancienBedrock != null) foreach (var x in ancienBedrock) { var y = x; await Task.Run(() => ConnexionDirecte.Fermer(y)); }
                Box.Ouverture[] ob = null;
                if (portBedrock > 0 && bedrockReseau)
                {
                    int pb = portBedrock;
                    var notesBedrock = new List<string>();
                    ob = await Task.Run(() => ConnexionDirecte.OuvrirBedrock(pb, o, ipLocale, notesBedrock.Add));
                    foreach (var n in notesBedrock) Journal(n);
                    // Rangé tout de suite : FermerDirect le referme si la suite échoue.
                    directBedrock = ob;
                    if (serveur != p) { FermerBedrockDirect(); throw new InvalidOperationException("coupee"); }
                }
                if (directEtape != null) { directEtape = "verif"; EnvoyerEtat(); }
                var corpsDirect = new Dictionary<string, object> { { "jeton", j }, { "port", externe }, { "ip", o.IpExterne }, { "port25565", o25565 != null } };
                if (ob != null) corpsDirect["portBedrock"] = portBedrock;
                // Le Worker sonde Java, le 25565 et le port Bedrock (5 s chacun au plus) : plus que 20 s.
                var r = await Task.Run(() => Nuage.Appeler("POST", "/direct", corpsDirect, null, null, 45000));
                actif = Json.Vrai(r.Donnees, "direct");
                if (ob != null && directBedrock == ob)
                {
                    if (actif && Json.Vrai(r.Donnees, "bedrock"))
                    {
                        directBedrockVerifie = true;
                        Journal("[Appli] Connexion directe : les joueurs Bedrock arrivent aussi sur ce PC (port " + portBedrock + ").");
                        MajAnnonceBedrock();
                    }
                    else
                    {
                        if (actif) Journal("[Appli] Connexion directe : le port Bedrock " + portBedrock + " ne répond pas depuis Internet, les joueurs Bedrock prennent le chemin habituel.");
                        FermerBedrockDirect();
                    }
                }
                if (actif && o25565 != null)
                    Journal(Json.Vrai(r.Donnees, "p25565") ? "[Appli] Connexion directe : l'adresse mène aussi ici sur le port 25565 (TLauncher et autres jeux sans SRV)."
                        : "[Appli] Connexion directe : le port 25565 ne répond pas depuis Internet, ces joueurs prennent le chemin habituel.");
                if (!actif) raison = Json.Texte(r.Donnees, "raison") ?? (Json.Vrai(r.Donnees, "perdu") ? "perdu" : "erreur");
            }
            catch (InvalidOperationException ex) { raison = ex.Message; }
            catch (Exception ex)
            {
                raison = "erreur";
                Journal("[Appli] Connexion directe : " + ex.Message);
            }
            // Arrêté, repris ou connexion directe coupée entre-temps : rien ne doit rester ouvert.
            if (serveur != p || jeton != j || !ConnexionDirecte.Voulue)
            {
                if (actif) Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", j }, { "fin", true } }); } catch { } });
                if (serveur == null || serveur == p) FermerDirect();   // sinon le port est celui du lancement suivant
                if (serveur == p && jeton == j) { directEtat = "relais"; directRaison = "coupee"; EnvoyerEtat(); }
                return;
            }
            directEtat = actif ? "actif" : "relais";
            directRaison = raison;
            dernierEssaiDirect = DateTime.Now;
            if (actif && directEtape != null) directEtape = "fini";
            // Les joueurs déjà là par le relais (ou qui y arrivent encore, adresse gardée en mémoire par
            // leur PC) passent sur le direct sans rien faire : le plugin les transfère.
            if (actif && directOuverture != null && entreeServeur != null)
                try { entreeServeur.WriteLine("cloudex-direct " + directOuverture.IpExterne + " " + directOuverture.Externe); } catch { }
            Journal(actif ? "[Appli] Connexion directe : les joueurs Java arrivent sur ce PC sans détour."
                : "[Appli] Pas de connexion directe (" + ConnexionDirecte.Texte(raison) + ") : les joueurs passent par le chemin habituel.");
            if (!actif) FermerDirect();
            EnvoyerEtat();
        }

        // Palworld (UDP, avant le lancement) : port de l'emplacement ouvert sur la box vers le port du jeu,
        // puis le relais envoie quelques paquets à notre IP sur ce port (sonde) : reçus, la box mène bien à
        // ce PC, et Windows laisse entrer. Le Worker ne sait pas tester l'UDP lui-même.
        async Task PreparerDirectPalworld()
        {
            directEtat = "";
            directRaison = null;
            directOuverture = null;
            directPrevu = false;
            if (options.SansPlayit || actuel == null || !actuel.SurRelais || !File.Exists(Ici.Relais)) return;
            // Sans VPS, le port est essayé avant de réserver (VerifierBox) et ouvert une fois le serveur prêt.
            if (SansVps) { directPrevu = (bool)(parefeuPal = await Task.Run(() => ConnexionDirecte.ParefeuPret(true, true))); return; }
            if (!ConnexionDirecte.Voulue) { directEtat = "relais"; directRaison = "coupee"; return; }
            if (!(bool)(parefeuPal = await Task.Run(() => ConnexionDirecte.ParefeuPret(true)))) { directEtat = "parefeu"; directRaison = "parefeu"; return; }
            int externe = 0, portJava = 0;
            string hoteRelais = null;
            try
            {
                var r = Json.Lire(Ici.Relais);
                externe = (int)Json.Nombre(r, "bedrock");
                portJava = (int)Json.Nombre(r, "java");
                hoteRelais = Json.Texte(r, "hote");
            }
            catch { }
            if (externe <= 0 || portJava <= 0 || string.IsNullOrEmpty(hoteRelais))
            {
                if (directEtape != null) { directEtat = "relais"; directRaison = "erreur"; }
                return;
            }
            directEtat = "essai";
            if (directEtape != null) directEtape = "port";
            EnvoyerEtat();
            Box.Ouverture o = null;
            string raison = null;
            try
            {
                string ipLocale = await Task.Run(() => ConnexionDirecte.IpLocale());
                var etapes = new List<string>();
                try { o = await Task.Run(() => ConnexionDirecte.Ouvrir("UDP", externe, Palworld.PortJeu, ipLocale, etapes.Add)); }
                finally { foreach (var e in etapes) Journal("[Appli] Connexion directe, " + e); }
                if (directEtape != null) { directEtape = "verif"; EnvoyerEtat(); }
                var ouverture = o;
                if (!await Task.Run(() => ConnexionDirecte.Sonder(hoteRelais, portJava, ouverture.Externe, Palworld.PortJeu))) raison = "injoignable";
            }
            catch (InvalidOperationException ex) { raison = ex.Message; }
            catch (Exception ex) { raison = "erreur"; Journal("[Appli] Connexion directe : " + ex.Message); }
            if (raison != null)
            {
                if (o != null) { var f = o; var t = Task.Run(() => ConnexionDirecte.Fermer(f)); }
                directEtat = "relais";
                directRaison = raison;
                dernierEssaiDirect = DateTime.Now;
                Journal("[Appli] Pas de connexion directe (" + ConnexionDirecte.Texte(raison) + ") : les joueurs passent par le chemin habituel.");
                EnvoyerEtat();
                return;
            }
            directOuverture = o;
            directPrevu = true;
            if (directEtape != null) { directEtape = "demarrage"; EnvoyerEtat(); }
        }

        // Palworld prêt, port vérifié : le Worker fait viser la box par <nom>.<domaine>.
        async void EnvoyerDirectPalworld()
        {
            Box.Ouverture o = directOuverture;
            string j = jeton;
            Process p = serveur;
            if (o == null || j == null) return;
            directEtat = "essai";
            if (directEtape != null) directEtape = "adresse";
            EnvoyerEtat();
            string raison = null;
            bool actif = false;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/direct",
                    new Dictionary<string, object> { { "jeton", j }, { "port", o.Externe }, { "ip", o.IpExterne }, { "udp", true } }));
                actif = Json.Vrai(r.Donnees, "direct");
                if (!actif) raison = Json.Texte(r.Donnees, "raison") ?? (Json.Vrai(r.Donnees, "perdu") ? "perdu" : "erreur");
            }
            catch (Exception ex) { raison = "erreur"; Journal("[Appli] Connexion directe : " + ex.Message); }
            if (serveur != p || jeton != j || !ConnexionDirecte.Voulue)
            {
                if (actif) { var t = Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", j }, { "fin", true } }); } catch { } }); }
                FermerDirect();
                return;
            }
            directEtat = actif ? "actif" : "relais";
            directRaison = raison;
            dernierEssaiDirect = DateTime.Now;
            if (actif && directEtape != null) directEtape = "fini";
            Journal(actif ? "[Appli] Connexion directe : les joueurs Palworld arrivent sur ce PC sans détour."
                : "[Appli] Pas de connexion directe (" + ConnexionDirecte.Texte(raison) + ") : les joueurs passent par le chemin habituel.");
            if (!actif) FermerDirect();
            EnvoyerEtat();
        }

        // Surveillance pendant tout l'hébergement (le direct d'abord, le chemin habituel en secours) :
        // - port redemandé à la box à mi-durée (20 minutes au plus) : durée limitée en PCP / NAT-PMP,
        //   box redémarrée entre-temps ;
        // - le Worker a remis le chemin habituel (deux minutes sans réponse depuis Internet) : on rouvre
        //   le port et on redemande le direct ;
        // - pas de direct pour une raison qui peut passer (box muette, port fermé…) : nouvel essai toutes
        //   les 10 minutes.
        async void SurveillerDirect(Process p)
        {
            DateTime renouvele = DateTime.Now;
            while (true)
            {
                await Task.Delay(TimeSpan.FromMinutes(1));
                if (serveur != p || etat != Etat.EnLigne || !directPrevu) return;
                if (directEtat == "essai" || !ConnexionDirecte.Voulue) continue;
                double depuisEssai = (DateTime.Now - dernierEssaiDirect).TotalMinutes;
                if (directEtat == "actif")
                {
                    bool chezWorker = distant != null && Json.Dico(distant, "direct") != null;
                    // Le Worker a remis le chemin habituel : plus de transferts vers la box tout de suite
                    // (le nouvel essai attend 3 minutes ; redonnés s'il passe).
                    if (!chezWorker && depuisEssai >= 1 && !EstPalworld && entreeServeur != null)
                        try { entreeServeur.WriteLine("cloudex-direct fin"); } catch { }
                    if (!chezWorker && depuisEssai >= 3)
                    {
                        Journal("[Appli] Connexion directe : tes potes repassaient par le chemin habituel, nouvel essai.");
                        if (EstPalworld) EnvoyerDirectPalworld(); else EssayerDirect();
                        continue;
                    }
                    Box.Ouverture o = directOuverture;
                    // Palworld : pas de test depuis Internet pendant la partie ; le port redemandé souvent
                    // tient lieu de vérification (box redémarrée, IP changée : vu en 5 minutes au plus).
                    int periode = EstPalworld ? 5 * 60 : 20 * 60;
                    if (o == null || (DateTime.Now - renouvele).TotalSeconds < Math.Min(periode, o.Duree / 2)) continue;
                    renouvele = DateTime.Now;
                    string avant = o.IpExterne;
                    Box.Ouverture o25565 = direct25565;
                    if (o25565 != null)
                        try { await Task.Run(() => ConnexionDirecte.Renouveler(o25565)); }
                        catch (Exception ex) { Journal("[Appli] Connexion directe : la box n'a pas redonné le port 25565 (" + ex.Message + ")."); }
                    Box.Ouverture[] ob = directBedrock;
                    if (ob != null)
                    {
                        try { foreach (var x in ob) { var y = x; await Task.Run(() => ConnexionDirecte.Renouveler(y)); } }
                        catch (Exception ex) { Journal("[Appli] Connexion directe : la box n'a pas redonné le port Bedrock (" + ex.Message + ")."); }
                        // Refermé pendant le renouvellement : la redirection redonnée ne doit pas rester.
                        if (directBedrock != ob) foreach (var x in ob) { var y = x; var t = Task.Run(() => ConnexionDirecte.Fermer(y)); }
                    }
                    try
                    {
                        Box.Ouverture n = await Task.Run(() => ConnexionDirecte.Renouveler(o));
                        // La box a changé d'IP (redémarrage, nouvelle IP de l'opérateur) : on la redonne.
                        if (n != null && n.IpExterne != avant && directOuverture == o)
                        {
                            o.IpExterne = n.IpExterne;
                            // Plus de transferts vers l'ancienne IP (la nouvelle est redonnée si le Worker la joint).
                            if (!EstPalworld && entreeServeur != null) try { entreeServeur.WriteLine("cloudex-direct fin"); } catch { }
                            if (EstPalworld) EnvoyerDirectPalworld(); else EssayerDirect();
                        }
                    }
                    catch (Exception ex)
                    {
                        Journal("[Appli] Connexion directe : la box n'a pas redonné le port (" + ex.Message + ").");
                        if (EstPalworld && directOuverture == o)
                        {
                            // Rien ne prouve plus que la box mène ici : retour au chemin habituel.
                            string j = jeton;
                            if (j != null) { var t = Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", j }, { "fin", true } }); } catch { } }); }
                            FermerDirect();
                            directEtat = "relais";
                            directRaison = "upnp";
                            EnvoyerEtat();
                        }
                    }
                    // Arrêté ou refermé pendant le renouvellement : le port redonné ne doit pas rester.
                    if (directOuverture != o) { var t = Task.Run(() => ConnexionDirecte.Fermer(o)); }
                }
                else if (directEtat == "relais" && depuisEssai >= 10 && !EstPalworld
                    && (directRaison == "upnp" || directRaison == "injoignable" || directRaison == "erreur" || directRaison == "perdu"))
                {
                    renouvele = DateTime.Now;
                    EssayerDirect();
                }
            }
        }

        // Referme le port de la box (le Worker remet le relais de lui-même à /liberer).
        void FermerDirect()
        {
            Box.Ouverture o25565 = direct25565;
            direct25565 = null;
            if (o25565 != null) Task.Run(() => ConnexionDirecte.Fermer(o25565));
            if (FermerBedrockDirect()) MajAnnonceBedrock();
            Box.Ouverture o = directOuverture;
            if (o == null) return;
            directOuverture = null;
            // Plus de transferts vers le direct (Minecraft seulement : la console de Palworld n'en sait rien).
            if (!EstPalworld && entreeServeur != null) try { entreeServeur.WriteLine("cloudex-direct fin"); } catch { }
            Task.Run(() => ConnexionDirecte.Fermer(o));
        }

        // Referme le port Bedrock de la box ; vrai s'il était annoncé (l'annonce de Geyser est à refaire).
        bool FermerBedrockDirect()
        {
            Box.Ouverture[] ob = directBedrock;
            bool annoncee = directBedrockVerifie;
            directBedrock = null;
            directBedrockVerifie = false;
            if (ob != null) foreach (var x in ob) { var y = x; Task.Run(() => ConnexionDirecte.Fermer(y)); }
            return annoncee;
        }

        // « Relais seulement » ou retour à la connexion directe. Coupée en plein hébergement : les joueurs
        // reviennent tout de suite au relais. Rallumée : au prochain lancement (Paper doit écouter ailleurs).
        void ChoisirDirect(bool actif)
        {
            try
            {
                if (actif) { if (File.Exists(ConnexionDirecte.Coupee)) File.Delete(ConnexionDirecte.Coupee); }
                else File.WriteAllText(ConnexionDirecte.Coupee, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " : connexion directe coupée\r\n");
            }
            catch (Exception ex) { Journal("[Appli] Réglage de la connexion directe pas changé : " + ex.Message); }
            if (!actif && directEtat == "actif" && jeton != null)
            {
                string j = jeton;
                Task.Run(() => { try { Nuage.Appeler("POST", "/direct", new Dictionary<string, object> { { "jeton", j }, { "fin", true } }); } catch { } });
                FermerDirect();
                directEtat = "relais";
                directRaison = "coupee";
                Journal("[Appli] Connexion directe coupée : les joueurs repassent par le chemin habituel.");
            }
            else if (!actif && directEtat != "") { directEtat = "relais"; directRaison = "coupee"; }
            else if (actif && directEtat == "relais" && directRaison == "coupee") directRaison = "relance";
            EnvoyerEtat();
        }

        // Règle du pare-feu pour Java (fenêtre d'accord de Windows) ; la connexion directe se fait au
        // prochain lancement du serveur.
        // Connexion directe possible pour ce serveur, mais Windows n'a pas encore de règle pour Java :
        // « Héberger » demandera d'abord l'accord (une seule fois sur ce PC).
        bool DirectPropose()
        {
            if (Mode() != "libre" || EstSotf || actuel == null || !actuel.SurRelais || options.SansPlayit) return false;
            if (parefeuRefuse || !DirectVoulu || !File.Exists(Ici.Relais)) return false;
            bool pal = EstPalworld;
            bool? connu = pal ? parefeuPal : parefeuJava;
            if (connu == null)
            {
                // Lu une fois en arrière-plan (objet COM du pare-feu) : l'état suivant en tiendra compte.
                if (pal) parefeuPal = true; else parefeuJava = true;
                bool seul = SansVps;
                Task.Run(() => { bool o = ConnexionDirecte.ParefeuPret(pal, seul); Ui(() => { if (pal) parefeuPal = o; else parefeuJava = o; if (!o) EnvoyerEtat(); }); });
                return false;
            }
            // Exception de l'antivirus pas encore posée : le même accord de Windows la pose.
            return connu == false || !File.Exists(Corrections.Fait);
        }

        // Premier « Héberger » avec la connexion directe possible : fenêtre d'accord de Windows, puis
        // lancement. Refusée ou ratée : l'hébergement se fait quand même, par le chemin habituel.
        void DemarrerAvecAccord()
        {
            if (reglageDirectEnCours) return;
            reglageDirectEnCours = true;
            directEtape = "windows";
            directEtat = "essai";
            directRaison = null;
            EnvoyerEtat();
            bool pal = EstPalworld, seul = SansVps;
            Task.Run(() =>
            {
                string erreur = ConnexionDirecte.OuvrirParefeu();
                bool ouvert = erreur == null && ConnexionDirecte.ParefeuPret(pal, seul);
                Ui(() =>
                {
                    reglageDirectEnCours = false;
                    if (pal) parefeuPal = ouvert; else parefeuJava = ouvert;
                    // Les règles de tous les jeux sont posées ensemble : l'autre est relu au besoin.
                    if (ouvert) { if (pal) parefeuJava = null; else parefeuPal = null; }
                    if (!ouvert)
                    {
                        parefeuRefuse = true;
                        directEtat = "relais";
                        directRaison = "parefeu";
                        Journal("[Appli] Connexion directe : " + (erreur ?? "Windows n'a pas ajouté la règle."));
                    }
                    else directEtat = "";
                    Demarrer();
                    // Le lancement n'a pas eu lieu (pas de pseudo, mise à jour…) : rien à suivre. Sans VPS, l'essai de
                    // la box (box) tourne encore : il lance après.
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
                        Journal("[Appli] Windows laisse entrer les joueurs : connexion directe au prochain lancement du serveur.");
                        parefeuJava = parefeuPal = null;   // relus au prochain état
                        if (directEtat == "parefeu") { directEtat = "relais"; directRaison = "relance"; }
                    }
                    EnvoyerEtat();
                });
            });
        }

        // « Corriger » : exception de l'antivirus de Windows pour le dossier de Cloudex (fenêtre d'accord
        // de Windows), puis l'adresse se reconnecte d'elle-même (l'exe mis en quarantaine est repris).
        void Corriger()
        {
            if (correctionEnCours || relancerAdresse == null) return;
            var relancer = relancerAdresse;
            correctionEnCours = true;
            EnvoyerEtat();
            Task.Run(() =>
            {
                // Un autre antivirus remplace celui de Windows : l'exception ne servirait à rien.
                string autre = DiagnosticAdresse.AutresProtections();
                string erreur = autre != null ? "Cloudex ne peut pas régler " + autre + " : autorise rathole.exe dedans, puis relance le serveur."
                    : Corrections.Antivirus();
                Ui(() =>
                {
                    correctionEnCours = false;
                    if (erreur != null)
                    {
                        Journal("[playit] Correction de l'antivirus : " + erreur);
                        alerte = erreur;
                        EnvoyerEtat();
                        return;
                    }
                    Journal("[playit] Correction : dossier de Cloudex ajouté aux exceptions de l'antivirus de Windows.");
                    if (relancerAdresse != relancer) { EnvoyerEtat(); return; }   // serveur arrêté ou relancé entre-temps
                    souciAdresse = null;
                    erreurAdresse = null;
                    erreurAntivirus = false;
                    InfoPlayit("connexion", "Exception ajoutée : reconnexion de l'adresse…");
                    relancer();
                });
            });
        }

        // rathole.exe et playitd.exe disparaissent surtout par l'antivirus (outils de tunnel, souvent
        // mis en quarantaine après un premier lancement). La mise à jour ne les remet que quand la
        // version change : on les reprend ici, avant de lancer. Rend null si l'exe est en place,
        // sinon le message à montrer. Hors du fil de l'interface (téléchargement).
        string ExeEnPlace(string relatif, string chemin)
        {
            if (File.Exists(chemin)) return null;
            string nom = Path.GetFileName(chemin);
            InfoPlayit("connexion", nom + " manque : récupération…");
            try
            {
                MajAppli.Reprendre(relatif, chemin);
            }
            catch (Exception ex)
            {
                JournalUi("[playit] " + nom + " manquait et n'a pas pu être récupéré : " + ex.Message);
                return nom + " manque dans app\\playit et n'a pas pu être récupéré (" + ex.Message + "). " +
                    "S'il disparaît encore, c'est l'antivirus : " + ConseilAntivirus;
            }
            // L'antivirus peut le retirer aussitôt écrit.
            Thread.Sleep(1500);
            if (!File.Exists(chemin)) return AvisAntivirus(nom);
            JournalUi("[playit] " + nom + " manquait (antivirus ?) : récupéré dans le cloud.");
            return null;
        }

        const string ConseilAntivirus = "dans Sécurité Windows > Protection contre les virus et menaces > " +
            "Historique de protection, autorise-le, puis relance le serveur.";

        static string AvisAntivirus(string nom)
        {
            return "L'antivirus bloque " + nom + " (app\\playit) : " + ConseilAntivirus;
        }

        // Lancement refusé parce que l'exe a disparu ou est bloqué comme virus (codes Windows 2, 225, 226).
        static bool LancementRefuse(Exception ex)
        {
            var w = ex as System.ComponentModel.Win32Exception;
            return w != null && (w.NativeErrorCode == 2 || w.NativeErrorCode == 225 || w.NativeErrorCode == 226);
        }

        static string LireSecret(string fichier)
        {
            if (!File.Exists(fichier)) return null;
            var m = Regex.Match(File.ReadAllText(fichier), "secret_key\\s*=\\s*\"([0-9a-fA-F]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        void LancerPlayitd(string fichierSecret)
        {
            ArreterPlayitd();
            var infos = new ProcessStartInfo(Chemins.Playitd,
                "--secret-path \"" + fichierSecret + "\" --log-path \"" + Chemins.JournalPlayitd +
                "\" --socket-path " + Chemins.TubePlayitd)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Chemins.PlayitDir
            };
            playitd = Process.Start(infos);
            GroupeProcessus.Rattacher(playitd);
        }

        // Arrête aussi rathole (relais) : un seul des deux tourne.
        void ArreterPlayitd()
        {
            foreach (var p in new[] { playitd, rathole })
            {
                if (p == null) continue;
                try { if (!p.HasExited) p.Kill(); }
                catch { }
            }
            playitd = rathole = null;
            souciAdresse = null;
            diagnostiquerAdresse = null;
        }

        // ---------------------------------------------------------------- relais (VPS + rathole)

        // À la place de playit : rathole relie ce PC à l'emplacement du serveur sur le VPS (fichier
        // relais.json, donné par le Worker avec le code). Les joueurs Java passent par
        // <dns du VPS>:<port Java> (ou <id>.<domaine>, SRV écrit par /dns), Geyser annonce
        // <ip du VPS>:<port Bedrock> à Warden. Le jeton n'ouvre que cet emplacement.
        static readonly Regex Base64Cle = new Regex("^[A-Za-z0-9+/]{43}=$");

        void DemarrerRelais(string fichier, string code, CancellationToken jeton, bool udpSeul = false)
        {
            try
            {
                var r = Json.Lire(fichier);
                string hote = Json.Texte(r, "hote"), dns = Json.Texte(r, "dns"), service = Json.Texte(r, "service"),
                    secret = Json.Texte(r, "jeton"), cle = Json.Texte(r, "cle");
                long portRelais = Json.Nombre(r, "port"), java = Json.Nombre(r, "java"), bedrock = Json.Nombre(r, "bedrock");
                IPAddress ip;
                if (!IPAddress.TryParse(hote ?? "", out ip) || service == null || !Regex.IsMatch(service, "^e[0-9]{1,3}$")
                    || secret == null || !Regex.IsMatch(secret, "^[0-9a-f]{32,64}$") || cle == null || !Base64Cle.IsMatch(cle)
                    || portRelais <= 0 || java <= 0 || bedrock <= 0)
                {
                    InfoPlayit("erreur", "Le réglage de l'adresse de ce serveur est incomplet : préviens l'admin du serveur.");
                    return;
                }
                string manque = ExeEnPlace("app/playit/rathole.exe", Chemins.Rathole);
                if (manque != null)
                {
                    InfoPlayit("erreur", manque);
                    return;
                }
                if (jeton.IsCancellationRequested) return;
                InfoPlayit("connexion", "Connexion de l'adresse…");

                // Palworld (udpSeul) : le jeu n'utilise que l'UDP, par le port « Bedrock » de l'emplacement.
                // Bedrock à son port (portBedrock) : UDP (jeu) et TCP (signalisation de Geyser, service
                // « -signal ») vers ce même port de ce PC.
                string local = "127.0.0.1:" + port;
                bool signal = !udpSeul && portBedrock > 0 && portBedrock == bedrock;
                string localBedrock = signal ? "127.0.0.1:" + portBedrock : local;
                string toml = "[client]\nremote_addr = \"" + hote + ":" + portRelais + "\"\n" +
                    "[client.transport]\ntype = \"noise\"\n[client.transport.noise]\nremote_public_key = \"" + cle + "\"\n" +
                    (udpSeul ? "" : "[client.services." + service + "-java]\ntype = \"tcp\"\ntoken = \"" + secret + "\"\nlocal_addr = \"" + local + "\"\n") +
                    "[client.services." + service + "-bedrock]\ntype = \"udp\"\ntoken = \"" + secret + "\"\nlocal_addr = \"" + localBedrock + "\"\n" +
                    (signal ? "[client.services." + service + "-signal]\ntype = \"tcp\"\ntoken = \"" + secret + "\"\nlocal_addr = \"" + localBedrock + "\"\n" : "");
                string fichierToml = Path.Combine(Path.GetDirectoryName(fichier), "relais.toml");
                File.WriteAllText(fichierToml, toml, new UTF8Encoding(false));

                int canaux = 0, signalPret = 0;
                bool pret = false;
                var lignes = new List<string>();   // dernières lignes de rathole, pour le diagnostic
                var infos = new ProcessStartInfo(Chemins.Rathole, "--client \"" + fichierToml + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Chemins.PlayitDir
                };
                var p = new Process { StartInfo = infos, EnableRaisingEvents = true };
                Action diagnostiquer = null;
                DataReceivedEventHandler lire = (o, e) =>
                {
                    if (e.Data == null) return;
                    string ligne = Ansi.Replace(e.Data, "");
                    lock (lignes)
                    {
                        lignes.Add(ligne);
                        if (lignes.Count > 20) lignes.RemoveAt(0);
                    }
                    // Le service de signalisation Bedrock manque sur un relais pas encore à jour : rathole
                    // réessaie sans fin, rien à dire ni à attendre de lui (Java et le jeu Bedrock passent).
                    // Établi : le registre peut donner aux joueurs Bedrock la même adresse que Java.
                    if (ligne.Contains(service + "-signal"))
                    {
                        if (ligne.Contains("Control channel established") && Interlocked.Exchange(ref signalPret, 1) == 0)
                            Task.Run(() => SynchroDns(code, null, null, true));
                        return;
                    }
                    // Le canal de chaque service (Java, Bedrock) établi : les joueurs peuvent passer.
                    if (ligne.Contains("Control channel established") && Interlocked.Increment(ref canaux) == (udpSeul ? 1 : 2) && !pret)
                    {
                        pret = true;
                        string adresse = (dns ?? hote) + ":" + java, annonce = hote + ":" + bedrock;
                        Ui(() =>
                        {
                            if (rathole != p) return;
                            if (souciAdresse != null)
                            {
                                Journal("[playit] Adresse : le souci est réglé.");
                                souciAdresse = null;
                                Signal();
                            }
                            if (udpSeul) { EnvoyerEtat(); return; }
                            adresseJava = adresse;
                            if (portBedrock > 0) { annonceRelais = annonce; MajAnnonceBedrock(); }
                            else if (Creation.NetherNet && annonce != annonceBedrock)
                            {
                                annonceBedrock = annonce;
                                AppliquerAnnonce();
                            }
                            EnvoyerEtat();
                        });
                        InfoPlayit("ok", "Adresse prête : tes potes peuvent se connecter.");
                        Task.Run(() => SynchroDns(code));
                    }
                    else if (ligne.Contains(" ERROR ") || ligne.Contains(" WARN "))
                    {
                        JournalUi("[playit] Adresse : " + ligne.Substring(Math.Max(0, ligne.IndexOf(": ", StringComparison.Ordinal) + 2)));
                        // rathole se plaint : diagnostic tout de suite, sans attendre les 30 s (3 s de grâce
                        // pour un raté passager suivi d'un canal établi).
                        if (!pret && diagnostiquer != null) Task.Delay(3000).ContinueWith(_ => diagnostiquer());
                    }
                };
                p.OutputDataReceived += lire;
                p.ErrorDataReceived += lire;
                // Pas de canal au bout de 30 s, erreur de rathole, ou rathole fermé : diagnostic du PC (ce qui cloche, pourquoi,
                // quoi faire), montré à l'hôte et envoyé au cloud pour les autres.
                string exe = Chemins.Rathole;
                // Un canal établi (Java sans Bedrock) : les joueurs Java passent, rien à diagnostiquer.
                // Un diagnostic à la fois (fermeture avant les 30 s, « Revérifier »).
                int diagEnCours = 0;
                diagnostiquer = () => Task.Run(() =>
                {
                    if (pret || canaux > 0 || jeton.IsCancellationRequested) return;
                    if (Interlocked.Exchange(ref diagEnCours, 1) == 1) return;
                    try
                    {
                        var constat = DiagnosticAdresse.Mesurer(hote, (int)portRelais, (int)java, exe, p, lignes);
                        var res = DiagnosticAdresse.Conclure(constat, (int)portRelais);
                        Ui(() =>
                        {
                            if (rathole != p || pret || jeton.IsCancellationRequested) return;
                            souciAdresse = res;
                            Journal("[playit] Diagnostic de l'adresse (" + res.Code + ") : " + res.Probleme + " " + res.Raison + " À faire : " + res.Solution);
                            foreach (var l in constat.Lignes.Skip(Math.Max(0, constat.Lignes.Count - 5))) Journal("[playit] rathole : " + l);
                            InfoPlayit("erreur", res.Probleme);
                            Signal();
                        });
                    }
                    finally { Interlocked.Exchange(ref diagEnCours, 0); }
                });
                p.Exited += (o, e) =>
                {
                    Ui(() =>
                    {
                        if (rathole == p && !jeton.IsCancellationRequested)
                        {
                            // Fermé, même après s'être connecté (antivirus en route) : plus aucun canal.
                            pret = false;
                            canaux = 0;
                            InfoPlayit("erreur", "L'adresse s'est coupée : relance le serveur, ou préviens l'admin si ça dure.");
                            diagnostiquer();
                        }
                    });
                };
                Ui(() =>
                {
                    if (jeton.IsCancellationRequested) return;
                    ArreterPlayitd();
                    // Sur le fil de l'interface, hors du try de DemarrerRelais : un lancement refusé
                    // (antivirus…) ne doit pas finir en exception non gérée en plein hébergement.
                    try
                    {
                        p.Start();
                        GroupeProcessus.Rattacher(p);
                        rathole = p;
                        diagnostiquerAdresse = diagnostiquer;
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        Task.Delay(30000).ContinueWith(_ => diagnostiquer());
                    }
                    catch (Exception ex)
                    {
                        InfoPlayit("erreur", LancementRefuse(ex) ? AvisAntivirus("rathole.exe")
                            : "L'adresse n'a pas pu se connecter : " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                if (!jeton.IsCancellationRequested) InfoPlayit("erreur", "L'adresse n'a pas pu se connecter : " + ex.Message);
            }
        }

        // Vrai quand les deux tunnels (Java et Bedrock) sont prêts.
        bool PreparerTunnels(string secret, string nomServeur, CancellationToken jeton)
        {
            InfoPlayit("connexion", "Connexion à playit.gg…");
            // Tant que playitd ne s'est pas annoncé à playit, la création d'adresse répond
            // « AgentVersionTooOld » : on attend quelques secondes, puis on réessaie en cas d'échec.
            int prochainJava = 2, prochainBedrock = 2;
            for (int essai = 0; essai < 100 && !jeton.IsCancellationRequested; essai++)
            {
                if (essai > 0) Thread.Sleep(3000);
                Playit.Reponse r;
                try { r = Playit.Appeler("/agents/rundata", new Dictionary<string, object>(), secret); }
                catch { continue; }
                var d = r.Donnees as Dictionary<string, object>;
                if (r.Statut != "success" || d == null) continue;

                string agent = Json.Texte(d, "agent_id");
                var tunnels = Playit.Liste(d, "tunnels");
                var enAttente = Playit.Liste(d, "pending");
                var java = Trouver(tunnels, "minecraft-java");
                var bedrock = Trouver(tunnels, "minecraft-bedrock");

                if (java == null && Trouver(enAttente, "minecraft-java") == null && essai >= prochainJava)
                    prochainJava = CreerTunnel(secret, agent, "minecraft-java", "tcp", nomServeur + " (Java)")
                        ? int.MaxValue : essai + 4;
                if (bedrock == null && Trouver(enAttente, "minecraft-bedrock") == null && essai >= prochainBedrock)
                    prochainBedrock = CreerTunnel(secret, agent, "minecraft-bedrock", "udp", nomServeur + " (Bedrock)")
                        ? int.MaxValue : essai + 4;

                // NetherNet : les joueurs Bedrock passent par l'adresse Warden (lue dans le journal de
                // Geyser), le tunnel UDP n'est que l'adresse « ip:port » que Geyser annonce à Warden.
                string annonce = bedrock != null && Creation.NetherNet ? AnnonceBedrock(bedrock) : null;
                if (java != null || bedrock != null)
                {
                    Ui(() =>
                    {
                        if (java != null) adresseJava = AdresseJava(java);
                        if (bedrock != null && !Creation.NetherNet)
                        {
                            bedrockHote = Domaine(bedrock);
                            bedrockPort = PortPublic(bedrock).ToString();
                        }
                        if (annonce != null && annonce != annonceBedrock)
                        {
                            annonceBedrock = annonce;
                            AppliquerAnnonce();
                        }
                        EnvoyerEtat();
                    });
                }
                if (java != null && bedrock != null)
                {
                    AjusterTunnel(secret, java, nomServeur + " (Java)");
                    AjusterTunnel(secret, bedrock, nomServeur + " (Bedrock)");
                    InfoPlayit("ok", "Tunnel playit.gg prêt : tes potes peuvent se connecter.");
                    return true;
                }
                if (essai == 5) InfoPlayit(null, "Création des adresses playit.gg en cours…");
            }
            return false;
        }

        // Serveur créé par l'appli : le Worker met son adresse <nom>.<domaine> d'accord avec
        // ses tunnels (au premier hébergement, ou si playit a changé une adresse). Pour les
        // autres serveurs, il répond juste « pas-de-dns ». bedrock : adresse Warden « hôte:port »
        // vue dans le journal de Geyser, que le registre retient pour tous (NetherNet).
        // bedrockIntegre : Geyser répond lui-même sur le port Bedrock de l'emplacement : le registre
        // donne aux joueurs Bedrock la même adresse que Java (avec ce port), plus celle de Warden.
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
                else if (erreur == "synchro" || erreur == "jeton-dns" || erreur == "pas-de-tunnel")
                    JournalUi("[Appli] Adresse du serveur pas mise à jour pour l'instant (" + (Json.Texte(r.Donnees, "detail") ?? erreur) + ").");
            }
            catch { }
        }

        // Tunnel venu d'un autre serveur (l'admin lui a pris son adresse) : il porte encore le nom de
        // l'autre, et vise peut-être un autre port local. Les tunnels faits à la main (Survie Lagon)
        // gardent leur nom.
        void AjusterTunnel(string secret, Dictionary<string, object> tunnel, string nom)
        {
            string id = Json.Texte(tunnel, "id"), avant = Json.Texte(tunnel, "name") ?? "";
            if (id == null) return;
            try
            {
                long local = Json.Nombre(tunnel, "local_port");
                if (local > 0 && local != port)
                {
                    var r = Playit.Appeler("/tunnels/update", new Dictionary<string, object>
                        { { "tunnel_id", id }, { "local_ip", "127.0.0.1" }, { "local_port", port }, { "agent_id", null }, { "enabled", true } }, secret);
                    JournalUi("[playit] Tunnel « " + avant + " » dirigé vers le port " + port + (r.Statut == "success" ? "." : " : refusé (" + r.Brut + ")."));
                }
                string suffixe = nom.Substring(nom.LastIndexOf(" ("));
                if (avant != nom && avant.EndsWith(suffixe))
                    Playit.Appeler("/tunnels/rename", new Dictionary<string, object> { { "tunnel_id", id }, { "name", nom } }, secret);
            }
            catch { }
        }

        Dictionary<string, object> Trouver(List<Dictionary<string, object>> tunnels, string type)
        {
            return tunnels.FirstOrDefault(t => Json.Texte(t, "tunnel_type") == type);
        }

        bool CreerTunnel(string secret, string agent, string type, string protocole, string nom)
        {
            var origine = new Dictionary<string, object>
            {
                { "type", "agent" },
                { "data", new Dictionary<string, object> { { "agent_id", agent }, { "local_ip", "127.0.0.1" }, { "local_port", port } } }
            };
            var corps = new Dictionary<string, object>
            {
                { "name", nom }, { "tunnel_type", type }, { "port_type", protocole }, { "port_count", 1 },
                { "origin", origine }, { "enabled", true }, { "alloc", null }, { "firewall_id", null }, { "proxy_protocol", null }
            };
            string libelle = protocole == "tcp" ? "Java" : "Bedrock";
            try
            {
                var r = Playit.Appeler("/tunnels/create", corps, secret);
                if (r.Statut == "success")
                {
                    InfoPlayit(null, "Adresse " + libelle + " créée sur playit.gg.");
                    return true;
                }
                if (r.Brut.Contains("AgentVersionTooOld"))
                    InfoPlayit(null, "playit.gg n'est pas encore prêt pour l'adresse " + libelle + ", nouvel essai dans quelques secondes…");
                else
                    InfoPlayit(null, "Impossible de créer l'adresse " + libelle + " (nouvel essai bientôt) : " + r.Brut);
            }
            catch (Exception ex) { InfoPlayit(null, "Impossible de créer l'adresse " + libelle + " (nouvel essai bientôt) : " + ex.Message); }
            return false;
        }

        static string Domaine(Dictionary<string, object> tunnel)
        {
            return Json.Texte(tunnel, "custom_domain") ?? Json.Texte(tunnel, "assigned_domain") ?? "?";
        }

        static int PortPublic(Dictionary<string, object> tunnel)
        {
            object valeur;
            var plage = tunnel.TryGetValue("port", out valeur) ? valeur as Dictionary<string, object> : null;
            return plage != null ? Convert.ToInt32(plage["from"]) : 0;
        }

        static string AdresseJava(Dictionary<string, object> tunnel)
        {
            // Les domaines joinmc.link ont un enregistrement SRV : pas besoin de port côté Java.
            string domaine = Domaine(tunnel);
            return domaine.EndsWith("joinmc.link") ? domaine : domaine + ":" + PortPublic(tunnel);
        }

        // « ip:port » public du tunnel UDP : Geyser veut une IP (pas un nom) pour l'annoncer à Warden.
        // Le domaine donné par playit (pas l'éventuel domaine perso, qui n'est qu'un alias).
        static string AnnonceBedrock(Dictionary<string, object> tunnel)
        {
            string domaine = Json.Texte(tunnel, "assigned_domain") ?? Domaine(tunnel);
            int portPublic = PortPublic(tunnel);
            if (portPublic <= 0 || domaine == "?") return null;
            try
            {
                var ip = Dns.GetHostAddresses(domaine).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                return ip != null ? ip + ":" + portPublic : null;
            }
            catch { return null; }
        }
    }
}
