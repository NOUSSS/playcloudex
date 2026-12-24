// Appli « Cloudex » (« Serveur Minecraft » jusqu'à la version 16, « Serveurs de jeu » jusqu'à
// la 29) : Survie Lagon et les autres serveurs du groupe, Minecraft ou Sons of the Forest.
// Chaque serveur est partagé : chacun peut l'héberger sur son PC, un seul à la fois. On y
// accède avec son code d'accès ; l'appli garde la liste des serveurs dont on a le code
// (voir Serveurs.cs). Le Worker « survie-gifi » (Cloudflare) sait qui héberge ; le monde
// voyage par R2 (voir Nuage.cs).
// L'appli lance le serveur Paper du dossier « serveurs\<id> », dirige l'adresse du serveur vers la
// box de celui qui héberge (même adresse quel que soit le PC, voir Direct.cs), envoie le monde au cloud
// toutes les 2 min et à l'arrêt, et permet de passer la main à quelqu'un d'autre sans éteindre le serveur trop longtemps.
// L'interface est une page web (app\ui\index.html) affichée par WebView2.
//
// Compilation : app\src\compiler.ps1 (csc de .NET Framework 4.8, déjà présent sur Windows).
// Options : --apercu (interface remplie d'exemples, sans rien lancer ; --apercu-sans-adresse : le
//               serveur Test, sans adresse, avec « Lui donner une adresse » pour l'admin ;
//               --serveur=creatif : Créatif arrêté ; --apercu-joueurs : ouvert sur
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
//           --creer=<id>:<version>[:adresse][:cle=valeur…] (crée le serveur « Essai <id> » comme le
//               dialogue de l'admin, réglages compris, ex. :mode=creative:operateurs=Kenzo92 ;
//               --creer=<id>:sotf : une partie de Sons of the Forest : test)
//           --donner-adresse (« Lui donner une adresse » de l'admin, pour le serveur affiché : test)
//           --synchro-seule (réserve le serveur, met ce PC et le cloud d'accord sur le monde, rend la place, ferme)
//           --maj-plugins (avec --serveur=<id>, seul serveur visé ; comme « Mettre à jour les plugins » :
//               réserve le serveur, remplace ses plugins en retard dans le monde du cloud, rend la
//               place ; avec --fermer-apres, ferme ensuite, réussite ou non)
//           --sans-adresse (injoignable d'Internet), --auto, --auto-arret=N, --auto-passer=N, --auto-relais, --fermer-apres,
//           --test-perte=N (rend le verrou en douce N s après la mise en ligne, pour tester la reprise),
//           --test-envoi=N (envoi périodique toutes les N s au lieu de 2 min) : tests
//           --interface=locale (jamais le site dans la fenêtre) ou --interface=site (le site même avec les
//               options de test, qui affichent sinon l'interface locale) ; --site-essai=<port> : le site
//               servi par ce PC à la place du vrai (test)
//           --port-vue=<port> : la fenêtre se laisse piloter par ce port de ce PC (essai-windows.mjs)
//           --test-auto (= --sans-adresse --auto --auto-arret=8 --fermer-apres)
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
                // Appli déjà ouverte, peut-être rangée près de l'horloge : elle revient devant, et ouvre le
                // lien du site (cloudex://…) s'il y en a un.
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
        public bool Apercu, SansAdresse, Auto, AutoRelais, FermerApres, SynchroSeule, MajPlugins;
        public int AutoArret, AutoPasser, TestPerte;   // secondes après la mise en ligne (0 : jamais)
        public int TestEnvoi;                           // envoi périodique toutes les N s, même sans joueur (test)
        public string Serveur;                          // serveur à afficher au lancement
        public string CodeTest;                         // code d'accès tapé tout seul au lancement (test)
        public string CreationTest;                     // « id:version[:adresse] » : création lancée toute seule (test, admin)
        public bool AdresseTest;                        // le serveur affiché reçoit une adresse (test, admin)
        public string Lien, CodeLien;                   // lien cloudex:// reçu (site), et le code d'accès qu'il donne
        public bool InterfaceLocale, InterfaceSite;     // --interface=locale ou site : force ce que montre la fenêtre (Fenetre.cs)
        public string SiteEssai;                        // --site-essai=<port> : la fenêtre montre le site servi sur ce PC (test)
        public int PortVue;                             // --port-vue=<port> : port de pilotage de la vue, 0 sinon (test)
        public bool Test;                               // lancement de test : ne prend pas les liens cloudex:// à l'appli installée

        public Options(string[] args)
        {
            Apercu = args.Any(a => a.StartsWith("--apercu"));
            bool test = args.Contains("--test-auto");
            SansAdresse = test || args.Contains("--sans-adresse");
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
            AdresseTest = args.Contains("--donner-adresse");
            InterfaceLocale = args.Contains("--interface=locale");
            InterfaceSite = args.Contains("--interface=site");
            int portSite = Nombre(args, "--site-essai=");
            if (portSite > 0) SiteEssai = "127.0.0.1:" + portSite;
            PortVue = Nombre(args, "--port-vue=");
            var sv = args.FirstOrDefault(x => x.StartsWith("--sotf-saves="));
            if (sv != null) Sotf.Saves = Path.GetFullPath(sv.Substring("--sotf-saves=".Length));
            Test = Auto || SynchroSeule || MajPlugins || CodeTest != null || CreationTest != null || AdresseTest || sv != null;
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
    // d'un serveur sur le site (site/serveur.html) ; cloudex://relier/… et fond/… : voir Relie et SansFenetre. <installation> : celle d'une installation guidée
    // (Connexion.Installation), car deux groupes peuvent avoir un serveur du même nom. Le protocole est enregistré à chaque lancement
    // pour l'utilisateur (HKCU, sans droits d'admin), vers l'exe de ce dossier : le dernier Cloudex
    // lancé reçoit les liens. Appli déjà ouverte : la copie lancée par le lien écrit le lien dans
    // app\lien-a-ouvrir.txt, réveille l'appli ouverte (événement nommé d'après le mutex du dossier)
    // et s'en va.
    static class LienCloudex
    {
        const string Schema = "cloudex";
        public const string Devant = Schema + ":";   // aucun serveur : la fenêtre passe devant, c'est tout
        static readonly Regex Forme = new Regex(@"^cloudex:/*(?:serveur|fond|(relier))/([a-z0-9-]{1,40})(?:@([a-z0-9-]{1,63}))?/?(?:\?code=([0-9A-Za-z-]{4,40}))?$", RegexOptions.IgnoreCase);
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
                m.Groups[2].Value.ToLowerInvariant(),
                m.Groups[4].Success ? m.Groups[4].Value.ToUpperInvariant() : null,
                m.Groups[3].Success ? m.Groups[3].Value.ToLowerInvariant() : null
            };
        }

        // cloudex://relier/… : comme serveur/…, et le navigateur se rouvre sur la page du serveur, connecté.
        public static bool Relie(string lien) { var m = Forme.Match((lien ?? "").Trim()); return m.Success && m.Groups[1].Success; }

        // cloudex://fond/… et relier/… : tout se suit dans l'onglet d'où vient le lien. Cloudex travaille près de l'horloge,
        // sans fenêtre : jamais deux endroits où cliquer.
        public static bool SansFenetre(string lien) { return Relie(lien) || (Forme.IsMatch((lien ?? "").Trim()) && Regex.IsMatch(lien.Trim(), "^cloudex:/*fond/", RegexOptions.IgnoreCase)); }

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
        public static readonly string JournalAppli = Path.Combine(App, "journal-appli.txt");
        public static readonly string Sauvegardes = Path.Combine(Racine, "sauvegardes");
        public static readonly string Connexion = Path.Combine(App, "connexion.txt");
        public static readonly string Invitation = Path.Combine(App, "invitation.txt");   // code du serveur d'où vient ce téléchargement (site/worker.js)
        public static readonly string Instance = Path.Combine(App, "instance.txt");   // domaine et site de l'installation (Nuage.cs, Instance)
        public static readonly string Moi = Path.Combine(App, "moi.json");
        public static readonly string ListeServeurs = Path.Combine(App, "serveurs.json");
        public static readonly string EtatsServeurs = Path.Combine(App, "serveurs");   // état de chaque serveur sur ce PC
        public static readonly string IndexAppli = Path.Combine(App, "index-appli.json");
        public static readonly string VersionAppli = Path.Combine(App, "version-appli.txt");
        public static readonly string CleAdmin = Path.Combine(App, "src", "cle-admin.txt");
        public static readonly string CleAdminInstallee = Path.Combine(App, "cle-admin.json");   // installation guidée : clé d'admin de ce PC
        public static readonly string Cache = Path.Combine(App, "cache");   // onglet Joueurs de Sons of the Forest, réglages lus dans le cloud
        public static readonly string JeuSotf = Path.Combine(App, "sotf-jeu.txt");   // exe de Sons of the Forest vu sur ce PC (bouton « Lancer le jeu »)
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

        // Ce qui fait tourner le monde d'un serveur qui a une liste de mods : elle, le logiciel, et les jars des mods et
        // des plugins. Un monde Fabric ouvert par Paper, ou sans ses mods, perdrait leurs blocs.
        public static bool DuLogiciel(string relatif)
        {
            return new[] { ListeMods.Fichier, "server.jar", Logiciels.InstalleurNeo }.Contains(relatif, StringComparer.OrdinalIgnoreCase)
                || Regex.IsMatch(relatif, "^(mods|plugins)/[^/]+\\.jar$", RegexOptions.IgnoreCase);
        }

        public static string VersionDuMonde(Func<string, byte[]> lire)
        {
            var lus = ReglagesJeu.Lire(lire);
            return lus == null ? null : lus.Version;
        }

        // Le logiciel revient-il avec le monde de cette sauvegarde ? Oui dès que l'un des deux est moddé ou que la version du
        // jeu change ; sinon les plugins d'aujourd'hui restent.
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
            if (a.Modde) throw new Exception("cette sauvegarde est d'un serveur Paper : repasse d'abord le serveur à Paper");
            return false;
        }
    }

    // Rattache les processus lancés (Java, serveur Palworld) à l'appli : si elle plante,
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

    // Pourquoi les joueurs ne peuvent pas entrer chez l'hôte (SouciBox, Direct.cs) : ce qui cloche et quoi faire.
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

        // Ce que lisent les autres joueurs (appli, tuile de la page du serveur) : la cause, en court.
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

    // Exception de Microsoft Defender pour le dossier de Cloudex (Cloudex.exe, Java, les mondes), posée avec
    // l'accord de Windows du premier « Héberger » (OuvrirParefeu) : un seul « Oui ». Une fois faite ou
    // refusée par Windows, plus redemandée (fichier Fait).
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

        // Morceau de script PowerShell (droits d'admin) ; $av = 4 si Windows refuse l'exception.
        public static string Script()
        {
            return "$av = 0\ntry { Add-MpPreference -ExclusionPath " + Guillemets(Dossier()) + " } catch { $av = 4 }\n";
        }

        // Marque : plus redemandé ensuite.
        public static void Noter(string quoi)
        {
            try { File.WriteAllText(Fait, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " : " + quoi + "\r\n"); }
            catch { }
        }

    }

    // Connexion directe : les joueurs arrivent sur ce PC, il n'y a rien entre eux et l'hôte. L'appli ouvre
    // les ports du serveur sur la box, et le Worker y dirige l'adresse (route /direct, voir Direct.cs).
    // Il faut que Windows laisse entrer Java (règle du pare-feu, faite une fois avec l'accord de Windows) :
    // sans elle, Paper reste sur 127.0.0.1, sinon Windows ouvrirait sa fenêtre à chaque lancement.
    static class ConnexionDirecte
    {
        // Règles entrantes posées en une seule fois (un seul accord de Windows pour tous les jeux) :
        // Java (Minecraft, Geyser), le serveur dédié Palworld (UDP) et Cloudex lui-même (il essaie la
        // box avant de lancer, voir EssaiBox).
        static string[][] Regles()
        {
            return new[] {
                new[] { "Cloudex Java (connexion directe)", Chemins.Java },
                new[] { "Cloudex Palworld (connexion directe)", Palworld.Exe },
                new[] { "Cloudex (sonde de la connexion directe)", Application.ExecutablePath } };
        }

        // Windows laisse-t-il entrer ce qu'il faut pour ce jeu, et Cloudex, qui essaie la box ?
        public static bool ParefeuPret(bool palworld)
        {
            return ParefeuOuvert(palworld ? Palworld.Exe : Chemins.Java, palworld ? 17 : 6) && ParefeuOuvert(Application.ExecutablePath, 6);
        }
        const string Description = "Cloudex (connexion directe)";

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
            // Même nom de règle pour toutes les copies de Cloudex : on ne remplace que celle de cette copie (et
            // celles d'une copie qui n'existe plus), sinon une deuxième copie fermait la porte de la première.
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
        // pris…) ou si l'IP n'est pas la même : les jeux qui ne lisent pas le SRV n'entrent alors pas.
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

        // Port Bedrock de l'emplacement sur la box vers Geyser (même port), en TCP (signalisation) et en
        // UDP (jeu). Null si la box refuse l'un des deux ou donne une autre IP : les joueurs Bedrock
        // n'entrent alors pas. [0] : TCP, [1] : UDP.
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

        // À refaire régulièrement : box redémarrée entre-temps, durée limitée en PCP / NAT-PMP.
        public static Box.Ouverture Renouveler(Box.Ouverture o)
        {
            if (o.Methode != "windows") return Box.Renouveler(o);
            string ip = OuvrirWindows(o.Proto, o.Externe, o.Interne, o.IpLocale);
            return new Box.Ouverture { Methode = o.Methode, Proto = o.Proto, Externe = o.Externe, Interne = o.Interne, IpLocale = o.IpLocale, IpExterne = ip };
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
                case "pas-de-dns": return "l'adresse de ce serveur est faite à la main";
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
        // En-tête d'une ligne du journal du serveur (« [12:00:00 INFO]: », « [12:00:00] [Server thread/INFO]: », ou
        // « [12:00:00] [Server thread/INFO] [minecraft/MinecraftServer]: » chez NeoForge),
        // puis trois étiquettes de plugin au plus, d'un ou deux mots (« [Geyser-Spigot] [mcxboxbroadcast]
        // [Primary Session] », relevé le 13/12/2026). Ce qui suit est ce que le serveur a écrit : les
        // détections ne cherchent que là, et depuis le début. Une ligne que les joueurs font écrire
        // (« <Bob> … », « [Not Secure] <Bob> … », « * Bob … », « Bob issued server command: … ») garde
        // son début et n'est donc jamais prise pour une ligne du serveur, quoi qu'elle contienne :
        // « [Not Secure] », que Paper met devant le chat, n'est jamais comptée comme une étiquette.
        static readonly Regex EnTete = new Regex(@"^.*?(?:INFO|WARN|ERROR)\](?: \[[A-Za-z0-9_.$/-]{1,80}\])?: (?:\[(?!Not Secure\])[A-Za-z0-9_.-]{1,32}(?: [A-Za-z0-9_.-]{1,32})?\] ){0,3}");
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
        string bedrockHote, bedrockPort;
        string annonceBedrock;   // « ip:port » de la box où les joueurs Bedrock jouent en UDP, à donner à Geyser une fois lancé
        // Port Bedrock du serveur, en TCP et en UDP : même adresse que Java. 0 : serveur sans adresse
        // (port de Java, Warden). bedrockReseau : Geyser écoute aussi le réseau de la box.
        int portBedrock;
        bool bedrockReseau;
        int lancement;           // numéro du lancement du serveur : les minuteurs d'un lancement passé ne font rien
        bool nxsOccupe;          // Geyser est en train de s'inscrire chez Warden (lancement ou rechargement)
        DateTime nxsDepuis;
        bool nxsEchec;           // sa dernière inscription a raté
        bool annonceDonnee;      // la config de Geyser a l'adresse Bedrock de ce lancement
        bool annonceEnAttente, nxsRessaye;
        string adresseEtat = "";   // connexion, ok, erreur ou desactive
        string derniereSauvegarde;
        long debutEnLigne;
        int maxJoueurs = 20;
        readonly SortedSet<string> joueurs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> historique = new List<string>();
        readonly List<string> aEnvoyer = new List<string>();

        Process serveur;
        DiagnosticAdresse.Resultat souciAdresse;   // tes potes ne peuvent pas entrer : ce qui cloche chez l'hôte
        Action diagnostiquerAdresse;               // refait l'essai du lancement en cours (« Revérifier »)
        // Connexion directe (voir ConnexionDirecte) : Paper écoute sur toutes les adresses (directPrevu),
        // état pour l'hôte (« essai », « actif », « bloque », « parefeu ») et sa raison, port ouvert sur la box.
        bool directPrevu, reglageDirectEnCours, gardeDirect;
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
        bool directBedrockVerifie;       // ... joint par le Worker : la box est annoncée aux joueurs Bedrock
        StreamWriter entreeServeur;
        bool aEteEnLigne, fermetureDemandee, fermetureForcee;
        int port = 25005;

        // Serveur affiché (null : aucun code d'accès encore) et ses fichiers sur ce PC
        InfosServeur actuel;
        SynchroServeur synchro;
        ServeurLocal Ici { get { return synchro != null ? synchro.Ici : ServeurLocal.Pour(actuel.Id); } }   // aperçu : pas de synchro
        bool codeRefuse;                        // le Worker ne reconnaît plus le code de ce serveur
        bool invitation;                        // premier lancement venu d'une invitation : son serveur s'ajoute tout seul
        bool migration;                         // installation d'avant les codes : on récupère le code de son serveur
        bool migrationEnCours, autresEnCours, autoLance;
        DateTime prochaineMigration, prochainesInfos, prochainsAutres, prochainSignalAcces;
        bool accesEnCours;                                              // l'appli se signale au cloud (qui peut entrer)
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
        CancellationTokenSource annulCacheJava;
        string cacheJavaVu;                     // serveur, Paper et réglages pour lesquels il n'y a rien à fabriquer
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
        bool retourEnCours;                    // monde remis à une sauvegarde (FaireRetour)
        // Retour demandé par l'hôte : « demandé » dès le clic, puis la sauvegarde où revenir, de l'arrêt du serveur à sa relance.
        bool retourDemande, garderApresRetour;
        string retourApres;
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
        bool adresseEnCours;                  // l'admin donne une adresse au serveur affiché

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
        DemarrageRapide.Lancement demarrageRapide;   // Paper : lancé sans paperclip, avec le cache de Java s'il est là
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
                byte[] icone = Ressources.Lire("icone.ico");
                Icon = icone != null ? new Icon(new MemoryStream(icone)) : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }
            BackColor = Fond;
            ClientSize = new Size((int)(1000 * echelle), (int)(820 * echelle));
            MinimumSize = new Size((int)(560 * echelle), (int)(560 * echelle));
            StartPosition = FormStartPosition.CenterScreen;

            Program.ArretUrgence = ArretUrgence;
            // Fenêtre réduite : la page n'est plus dessinée (animations, relecture du site toutes les
            // 15 s arrêtées), puis endormie (Allegement.cs) ; le C# continue d'héberger. Elle se remet à jour en revenant.
            Resize += (o, e) => SuivreFenetre();

            minuteurConsole = new System.Windows.Forms.Timer { Interval = 120 };
            minuteurConsole.Tick += (o, e) => EnvoyerConsole();
            minuteurConsole.Start();
            minuteurNuage = new System.Windows.Forms.Timer { Interval = 1000 };
            minuteurNuage.Tick += (o, e) => TicNuage();
            minuteurNuage.Tick += (o, e) => { SuivreSite(DateTime.Now); SuivreHorloge(DateTime.Now); };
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
            rangee = !apercu && SuiviDansLOnglet(options.Lien);
            rangerApresLien = !rangee && LienCloudex.Relie(options.Lien);
            if (!rangee) CreerVue();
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
            ReglerChargeurVue();
            if (vue != null) await OuvrirVue();   // lancée sans fenêtre : RouvrirFenetre crée la vue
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

        // Prépare WebView2 et charge l'interface. Rappelée quand le navigateur de WebView2 s'est
        // arrêté (ProcessFailed) : un nouveau contrôle remplace l'ancien, le serveur continue.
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
                // Page du serveur dans l'appli (vue « Page », iframe) : seulement le site de Cloudex ;
                // un autre lien qu'elle suivrait part dans le navigateur habituel (OuvrirLien filtre).
                coeur.FrameNavigationStarting += (o, a) =>
                {
                    if (!PageDuSite(a.Uri)) { a.Cancel = true; LienSuivi(a.Uri, a.IsUserInitiated); }
                };
                coeur.ProcessFailed += VueEnPanne;
                await ChargerVue();
            }
            catch (Exception ex)
            {
                if (n != numeroVue || IsDisposed) return;   // fenêtre fermée pendant qu'elle s'ouvrait
                Program.JournalFichier("[Appli] WebView2 n'a pas pu s'ouvrir : " + ex);
                MessageBox.Show(this, "Impossible d'afficher l'interface (WebView2) :\n" + ex.Message,
                    Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Cache des pages borné et composants d'Edge pas téléchargés (dictionnaires, listes de filtrage…) :
        // le dossier de la vue pesait 124 Mo. Juste après une mise à jour, l'ancienne appli finit de fermer
        // la sienne, qui a d'autres options : WebView2 refuse d'ici là, on réessaie quelques secondes, puis
        // sans options pour s'ouvrir quand même à côté d'elle.
        // Le port de pilotage passe par ici : une appli lancée en administrateur ne le reçoit ni des variables
        // d'environnement de WebView2, ni de ses règles dans le registre.
        string OptionsVue
        {
            get { return "--disk-cache-size=20971520 --disable-component-update" + (options.PortVue > 0 ? " --remote-debugging-port=" + options.PortVue : ""); }
        }
        async Task PreparerVue()
        {
            // Restes d'avant ces options, que la vue ne relit plus. Tenus par une appli qui finit de se
            // fermer : au prochain lancement.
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
            if (IsDisposed || vue == null) return;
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
            if (!a.Source.StartsWith(FenetreSite.Locale)) { MessageDuSite(a); return; }
            dernierGeste = DateTime.Now;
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
                    vueEndormie = false;
                    EnvoyerEtat();
                    Poster(new Dictionary<string, object> { { "type", "console" }, { "lignes", historique.ToArray() } });
                    aEnvoyer.Clear();
                    if (apercu) { RemplirApercu(); break; }
                    PosterEcran();
                    if (!premiere) { if (installation != null) Poster(installation.Vue()); break; }
                    Initialiser();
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
                    if (EstSotf) TerminerSotf();
                    else if (demarrageEnCours) AnnulerDemarrage();   // ignoré pendant les 2 premières secondes (double clic)
                    else if (etat == Etat.Demarrage || etat == Etat.EnLigne) { var t = Arreter(null, true); }
                    break;
                case "lancerJeu":
                    LancerJeu();
                    break;
                case "laisserTourner":
                    if (Json.Vrai(message, "toujours")) GarderAllume(true);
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
                    if (!EstAdmin || actuel == null || !actuel.Joignable || EstSotf || consolesInstallees) break;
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
                case "directParefeu":
                    ReglerParefeuDirect();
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
                    siteDansSecondes = 0;   // formulaire ouvert : le site ne revient plus tout seul par-dessus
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

        // Une fois, dès que la fenêtre a de quoi afficher : le serveur du départ, le cloud, les options.
        void Initialiser()
        {
            initialise = true;
            if (!Connexion.Prete)
            {
                // Cloudex tout neuf : l'accueil propose de créer ses serveurs ou d'en rejoindre un.
                VerifierMaj();
                return;
            }
            if (options.Lien != null && LienDAilleurs(LienCloudex.Lire(options.Lien))) options.Serveur = options.CodeLien = null;
            var depart = (options.Serveur != null ? MesServeurs.Trouver(options.Serveur) : null)
                ?? MesServeurs.Trouver(MesServeurs.Dernier) ?? MesServeurs.Liste.FirstOrDefault();
            if (depart != null) ChoisirServeur(depart);
            if (options.Serveur != null && LienCloudex.Relie(options.Lien)) RelierNavigateur(options.Serveur);
            // Lien du site pour un serveur que ce PC ne connaît pas encore : son code l'ajoute.
            if (options.CodeLien != null && options.Serveur != null && MesServeurs.Trouver(options.Serveur) == null) AjouterCode(options.CodeLien, true);
            DemarrerNuage();
            LireInvitation();
            if (options.CodeTest != null) AjouterCode(options.CodeTest);
            if (options.AdresseTest) PlusTard(5, DonnerAdresse);
            if (options.CreationTest != null)
            {
                // Un peu plus tard : le premier tour du cloud (sondage, mise à jour) est passé.
                // Après la version : « adresse » et des réglages « cle=valeur » (ex. mode=creative).
                // Version « sotf » : une partie de Sons of the Forest.
                var p = options.CreationTest.Split(':');
                var reglages = new Dictionary<string, object>();
                foreach (var kv in p.Skip(2).Where(x => x.IndexOf('=') > 0))
                    reglages[kv.Substring(0, kv.IndexOf('='))] = kv.Substring(kv.IndexOf('=') + 1);
                PlusTard(5, () => Creer(new Dictionary<string, object>
                {
                    { "id", p[0] }, { "nom", "Essai " + p[0] }, { "version", p.Length > 1 ? p[1] : null },
                    { "jeu", p.Length > 1 && p[1] == "sotf" ? "sotf" : null },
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
            // Seuls le CLUF de Minecraft, la connexion du compte console et la page d'un serveur sur le
            // domaine de l'installation (avec la fiche d'un joueur `#joueur/<nom encodé>`) s'ouvrent, dans le navigateur habituel.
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

        // Une partie en coop se convertit dans une page (ConversionCoop). La fenêtre montre peut-être le site, dort ou est
        // rangée : l'interface locale s'ouvre à part, cachée, le temps de la conversion.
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
            catch (InvalidOperationException) { }   // navigateur de WebView2 déjà arrêté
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
                    { "reglages", Json.Dico(h, "reglages") },   // changés chez lui : la page les relit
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
                // Démarrage en préparation : « Annuler » à la place du bouton grisé.
                { "annulable", Annulable() },
                // Serveur vide : heure (ms) à laquelle il s'arrêtera tout seul, pendant le compte à rebours.
                { "arretAuto", arretAutoA > 0 ? (object)arretAutoA : null }, { "garderAllume", garderAllume },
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
                { "direct", (mode == "moi" && directEtat != "") || directEtape != null ? new Dictionary<string, object> {
                    { "etat", directEtat }, { "raison", directRaison }, { "texte", directRaison == null ? null : ConnexionDirecte.Texte(directRaison) },
                    { "etape", directEtape } } : null },
                // « Héberger » demandera d'abord l'accord de Windows (fenêtre d'étapes) : connexion directe
                // possible ici, mais pas encore de règle du pare-feu pour Java.
                { "directPropose", DirectPropose() },
                // Essai de la box avant d'héberger, et ce qu'il faut y régler (voir VerifierBox).
                { "box", BoxPourPage() },
                { "envoiRate", envoiRate },
                { "maj", majEnCours },
                { "plugins", pluginsEnRetard == null ? null : pluginsEnRetard.ToArray() },
                { "majPlugins", majPluginsEnCours },
                { "reglages", reglagesEnCours },
                { "mods", EtatPacks() },
                { "retour", retourEnCours },
                { "consoles", new Dictionary<string, object>
                    {
                        { "installees", consolesInstallees }, { "compte", consoleCompte }, { "alerte", consoleAlerte },
                        { "connexion", EstAdmin ? consoleConnexion : null }, { "ajout", ouvrirConsoles && majPluginsEnCours }
                    } },
                { "serveur", actuel == null ? null : new Dictionary<string, object>
                    {
                        { "id", actuel.Id }, { "nom", actuel.Nom }, { "adresses", actuel.Adresses }, { "joignable", actuel.Joignable },
                        { "jeu", actuel.Jeu ?? "minecraft" },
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
                { "migration", migration }, { "invitation", invitation },
                { "admin", EstAdmin },
                { "creation", creationEnCours },
                { "gestion", EtatGestion() }
            };
            Poster(message);
            EtatPourSite(message);
        }

        // La page attend une réponse à certaines actions (fenêtre « Suppression… », « Réservation
        // de l'adresse… ») : chaque refus en donne une, par les messages d'erreur qu'elle connaît déjà.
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
            bedrockHote = bedrockPort = null;
            adresseEtat = "";
            souciAdresse = null;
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
            // Le site prend la suite dans quelques secondes : c'est lui qui le demande, une seule fois.
            if (siteDansSecondes == 0) AvoirPseudo();
            else if (string.IsNullOrEmpty(moi.Pseudo))
            {
                string trouve = PseudoMinecraft.Trouver();
                if (trouve != null) ChangerPseudo(trouve);
            }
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
            AttirerAttention("Tes serveurs sont prêts.");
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

        // Cloudex téléchargé depuis une invitation : le code du serveur est dans le zip. Rien à choisir ni à taper. Lu
        // jusqu'à ce qu'un serveur soit là (premier lancement sans Internet) ; s'il est refusé, l'accueil le dit.
        async void LireInvitation()
        {
            if (apercu || !File.Exists(Chemins.Invitation)) return;
            try
            {
                if (MesServeurs.Liste.Count == 0)
                {
                    invitation = true;
                    EnvoyerEtat();
                    var lignes = File.ReadAllLines(Chemins.Invitation);
                    if (lignes.Length > 0) await EntrerCode(lignes[0].Trim(), false);
                    // « Héberger » cliqué sur le site avant l'installation : la fenêtre s'en charge en arrivant sur le site.
                    // Gardé dans le fichier jusque-là : Cloudex se relance souvent à son premier lancement (mise à jour).
                    if (MesServeurs.Liste.Count > 0) File.WriteAllText(Chemins.Invitation, lignes.Skip(1).Any(l => l.Trim() == "heberger") ? "heberger" : "");
                }
                if (MesServeurs.Liste.Count > 0)
                {
                    if (File.ReadAllText(Chemins.Invitation).Trim() == "heberger") hebergerAvant = File.GetLastWriteTime(Chemins.Invitation).AddMinutes(30);
                    if (DateTime.Now >= hebergerAvant) OublierInvitation();
                }
            }
            catch (IOException ex) { Journal("[Appli] Invitation pas lue : " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Journal("[Appli] Invitation pas lue : " + ex.Message); }
            // « On ouvre le serveur… » reste jusqu'au site, sauf s'il ne vient pas.
            if (MesServeurs.Liste.Count > 0) PlusTard(20, FinInvitation); else FinInvitation();
        }

        // La demande est faite, ou n'a plus lieu d'être.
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

        // duLien : le code vient d'un lien cloudex://, que n'importe quelle page peut fabriquer ; le
        // serveur ne s'ajoute alors qu'après un oui du joueur (message « lienServeur »), et jamais sur un
        // Cloudex tout neuf : le lien choisirait son cloud.
        // Le même champ prend la phrase de compte : elle ramène tous les serveurs du compte.
        async void AjouterCode(string texte, bool duLien = false) { await EntrerCode(texte, duLien); }

        async Task EntrerCode(string texte, bool duLien)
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
                if (surSite || rangee)
                {
                    // La question de l'interface locale n'est pas à l'écran.
                    if (MessageBox.Show(this, "Ajouter « " + s.Nom + " » à tes serveurs ?", Chemins.NomAppli, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) AjouterServeur(s);
                    else LienRefuse();
                    return;
                }
                lienEnAttente = s;
                Poster(new Dictionary<string, object> { { "type", "lienServeur" }, { "nom", s.Nom } });
                return;
            }
            AjouterServeur(s);
        }

        void LienRefuse() { relierVers = null; rangerApresLien = false; }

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
            siteDansSecondes = MesServeurs.Liste.Count == 1 ? 3 : 0;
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
            if (codeAttendu != null) { codeAttendu(erreur); return; }
            if (surSite && erreur != null) { MessageBox.Show(this, erreur, Chemins.NomAppli, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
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
                if (MesServeurs.Liste.Count == revenus) siteDansSecondes = 3;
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

        // Ce que propose le dialogue de création : les versions de Minecraft et les identifiants déjà
        // pris. Les versions à part (erreurVersions) : une partie de Sons of the Forest s'en passe.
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
            catch (AccesRefuseException) { reponse["erreur"] = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { reponse["erreur"] = ex.Message; }
            try
            {
                var v = await versions;
                reponse["versions"] = v.Toutes;
                reponse["versionConseillee"] = v.Conseillee;
            }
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

        // ---------------------------------------------------------------- adresse du site (Adresses.cs, AdresseSite)

        CancellationTokenSource arretSite;   // branchement ou reconnexion en cours

        void PosterSite(string cle, object valeur)
        {
            Poster(new Dictionary<string, object> { { "type", "site" }, { cle, valeur } });
        }

        async void InfosSite()
        {
            try { PosterSite("infos", await Task.Run(() => AdresseSite.Infos())); }
            catch (AccesRefuseException) { PosterSite("erreur", "la clé d'admin de ce PC est refusée par le cloud"); }
            catch (Exception ex) { PosterSite("erreur", ex.Message); }
        }

        // travail : rend la nouvelle adresse du site, ou null si elle n'a pas changé. Un seul à la fois.
        async void ChangerSite(Func<CancellationToken, string> travail)
        {
            if (arretSite != null) return;
            var arret = arretSite = new CancellationTokenSource();
            string cloud = Connexion.Url, site = null, erreur = null;
            try { site = await Task.Run(() => travail(arret.Token)); }
            catch (OperationCanceledException) { }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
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
                if (SiteVoulu) siteDansSecondes = 20;   // la fenêtre revient au site, à sa nouvelle adresse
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
        // adresse, ni réglages, rien à lancer ici).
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
                Version = Json.Texte(m, "version"), Joignable = pal || !sotf && Json.Vrai(m, "avecAdresse"), Domaine = Json.Texte(m, "domaine"),
                SourcePalworld = pal ? Json.Texte(m, "source") : null, SourceMinecraft = pal || sotf ? null : Json.Texte(m, "source"),
                Reglages = ReglagesServeur.Depuis(pal ? null : Json.Dico(m, "reglages")), ReglagesPartie = pal ? Json.Dico(m, "reglages") : null, Bedrock = !m.ContainsKey("bedrock") || Json.Vrai(m, "bedrock"),
                Modes = Json.Dicos(m, "modes").Select(x => new KeyValuePair<string, string>(Json.Texte(x, "projet"), Json.Texte(x, "version"))).ToList()
            };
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
            c.Conversion = (conversion, demande) => Ui(() => ConvertirCoop(conversion, demande));
            creationEnCours = true;
            EnvoyerEtat();
            if (c.Sotf) Journal("[Appli] Création du serveur « " + c.Nom + " » (Sons of the Forest, " + c.Id + ")…");
            else if (c.Palworld) Journal("[Appli] Création du serveur « " + c.Nom + " » (Palworld, " + c.Adresse + ", "
                + (c.SourcePalworld != null ? "monde importé de " + c.SourcePalworld : "nouveau monde") + ")…");
            else Journal("[Appli] Création du serveur « " + c.Nom + " » (Minecraft " + c.Version +
                (c.SourceMinecraft != null ? ", monde importé de " + c.SourceMinecraft : "") +
                (c.Joignable ? ", " + c.Adresse : ", sans adresse") + ")…");

            Dictionary<string, object> d = null;
            string erreur = null;
            bool annule = false;
            try { d = apercu ? await SimulerCreation(c) : await Task.Run(() => c.Lancer()); }
            catch (OperationCanceledException) { annule = true; }
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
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
            if (c.Sotf)
                Journal("[Appli] La partie est vide : le premier qui l'héberge y mettra la plus récente des parties multijoueur de son jeu.");
            if (apercu && c.Joignable && MesServeurs.Trouver(c.Id) != null) MesServeurs.Trouver(c.Id).Joignable = true;
            foreach (var remarque in c.Remarques) Journal("[Appli] À noter : " + remarque + ".");
            PosterCreation(new Dictionary<string, object>
            {
                { "fini", true }, { "code", Connexion.Complet(c.Code) }, { "nom", c.Nom }, { "adresse", c.Joignable ? c.Adresse : null },
                // Page du serveur : toujours sur le site (choix de nouss, 16/12/2026) ; <id>.<domaine> est
                // l'adresse de jeu, qui vise la box de l'hôte.
                { "site", Instance.PageSite(c.Id) },
                { "remarques", c.Remarques.ToArray() }
            });
            if (apercu) { EnvoyerEtat(); return; }
            var s = new InfosServeur { Id = c.Id, Code = c.Code };
            s.MajDepuis(d);
            // La réponse de l'admin ne donne que le nom de l'emplacement : le détail vient de /serveur, relu avant d'héberger.
            if (c.Joignable && !string.IsNullOrEmpty(Json.Texte(d, "relais"))) s.Joignable = true;
            MesServeurs.Ajouter(s);
            if (MesServeurs.Liste.Count == 1) siteDansSecondes = 60;   // le temps de lire la fin de la création
            // Premier hébergement tout de suite : le monde part dans le cloud (les potes en ont
            // besoin pour héberger à leur tour), et l'adresse se crée. Sons of the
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
                return new Dictionary<string, object>();
            }
            var etapes = new List<string[]> { new[] { "verif", "Vérification du nom et de l'adresse…" } };
            etapes.Add(new[] { "telechargement", "1/5 : Paper " + c.Version + " build 12…" });
            etapes.Add(new[] { "lancement", "Premier lancement de Paper (création du monde)…" });
            etapes.Add(new[] { "enregistrement", "Enregistrement du serveur…" });
            foreach (var e in etapes)
            {
                c.Etape(e[0], e[1], 0, 0);
                if (e[0] == "telechargement")
                    for (int i = 1; i <= 20; i++)
                    {
                        await Task.Delay(100, c.Annulation);
                        c.Etape(e[0], e[1], i * 3200000L, 64000000L);
                    }
                await Task.Delay(1500, c.Annulation);
            }
            c.Code = "ABCD-EFGH-JKMN";
            return new Dictionary<string, object>();
        }

        // ---------------------------------------------------------------- adresse d'un serveur (admin)

        // Serveur affiché sans adresse : l'admin lui en donne une. Le Worker prend le premier emplacement
        // libre (ses deux ports) ; il garde son sous-domaine s'il en avait un, sinon c'est son identifiant.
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
            catch (AccesRefuseException) { erreur = "la clé d'admin de ce PC est refusée par le cloud"; }
            catch (Exception ex) { erreur = ex.Message; }
            adresseEnCours = false;
            if (erreur != null)
            {
                Journal("[Appli] Adresse de « " + s.Nom + " » pas changée : " + erreur);
                PosterAdresse(new Dictionary<string, object> { { "erreur", erreur } });
                return;
            }
            Journal("[Appli] « " + s.Nom + " » a maintenant une adresse : elle marchera dès son prochain démarrage.");
            PosterAdresse(new Dictionary<string, object> { { "fini", true } });
            if (apercu) { s.Joignable = true; EnvoyerEtat(); return; }
            RafraichirServeur(s);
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

        // Infos à jour d'un serveur de la liste (son adresse a changé).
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

        // Nom et adresses à jour du serveur affiché.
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
                        if (!s.Sotf && !s.Palworld) SignalerDemandes(s.Id, r.Donnees);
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

        // Serveur supprimé par l'admin (son code répond « supprime ») : il sort de la liste de ce PC.
        // Ses fichiers restent (dossier, sauvegardes). Celui qui est affiché
        // seulement quand on peut en changer (sinon au prochain contact avec le cloud). Vrai si retiré.
        bool ServeurSupprime(InfosServeur s, string nom)
        {
            if (MesServeurs.Trouver(s.Id) == null) return false;
            bool affiche = actuel != null && actuel.Id == s.Id;
            if (affiche && !apercu && !PeutChanger()) return false;
            MesServeurs.Liste.RemoveAll(x => x.Id == s.Id);
            etatsAutres.Remove(s.Id);
            derniersEtats.Remove(s.Id);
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
                    bedrockHote = bedrockPort = null;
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
        // Forest) : un pseudo qui se connecte depuis la même connexion internet entre toujours, et le site
        // la reconnaît (repères sans code, menu « Mes serveurs »).
        async void SignalerConnexion()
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
                        await Task.Run(() => Nuage.Appeler("POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, null, null, 15000, s.Code));
                        // Une fois de plus en IPv4, l'adresse d'où ce joueur arrivera chez l'hôte.
                        await Task.Run(() => Nuage.AppelerPar(System.Net.Sockets.AddressFamily.InterNetwork, "POST", "/acces/jeton", new Dictionary<string, object> { { "pseudo", pseudo } }, 15000, s.Code));
                    }
                    catch { }   // cloud injoignable : on réessaiera
                }
            }
            finally { accesEnCours = false; }
        }

        // Un joueur Bedrock (Floodgate : pseudo précédé d'un point) ne passe pas par la garde du plugin, ni un
        // joueur Java d'un serveur sans adresse : l'appli qui héberge le compare à la liste. Absent, il y est
        // noté tout seul (plus de demande à accepter depuis le 21/12/2026) ; refusé ou banni, il est expulsé.
        async void VerifierEntree(string nom)
        {
            var s = actuel;
            if (s == null || s.Sotf || s.Palworld || string.IsNullOrEmpty(nom) || apercu) return;
            if (!nom.StartsWith(".") && s.Joignable) return;   // Java : déjà vérifié par le plugin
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
            if (aEnvoyer.Count == 0 || !pageprete || vueEndormie) return;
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

        // etat : connexion, ok, erreur ou desactive (adresse du serveur, vue de l'hôte).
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

        static int MemoireLibreGo()
        {
            var m = new EtatMemoire { Taille = (uint)Marshal.SizeOf(typeof(EtatMemoire)) };
            return GlobalMemoryStatusEx(ref m) ? (int)(m.DispoPhys / (1024UL * 1024 * 1024)) : 0;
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

        // Le pseudo de ce PC : celui du launcher Minecraft, demandé seulement s'il est introuvable. Il se
        // change dans « Mon compte ».
        bool AvoirPseudo()
        {
            if (!string.IsNullOrEmpty(moi.Pseudo)) return true;
            string trouve = apercu ? null : PseudoMinecraft.Trouver();
            if (trouve == null) { DemanderPseudo(); return false; }
            ChangerPseudo(trouve);
            return true;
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
            if (rangee) { Bulle("Quelqu'un demande à entrer sur ton serveur."); return; }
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
        // dansLaFenetre : cliqué sur le site qu'elle montre, déjà à la bonne page.
        void LienDuSite(string lien, bool dansLaFenetre = false)
        {
            bool onglet = !dansLaFenetre && initialise && SuiviDansLOnglet(lien);
            if (onglet)
            {
                finRangee = DateTime.MinValue;
                if (rangee) AttendreOnglet(lien);
                if (!extinction) fermetureDemandee = false;
            }
            else
            {
                rangerApresLien = rangee && LienCloudex.Relie(lien);
                RouvrirFenetre();
            }
            var l = LienCloudex.Lire(lien);
            if (l == null || l[0] == null || !initialise || !Connexion.Prete || LienDAilleurs(l)) return;
            if (LienCloudex.Relie(lien)) RelierNavigateur(l[0]);
            var s = MesServeurs.Trouver(l[0]);
            if (s == null)
            {
                if (l[1] != null) AjouterCode(l[1], true);
                return;
            }
            if (surSite && sitePret && !dansLaFenetre && !onglet) vue.CoreWebView2.Navigate(FenetreSite.Adresse(siteAffiche, null, s.Id));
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

        // La fenêtre passe devant avec sa question. Rangée, ou sur le site qui ne la pose pas : une bulle
        // près de l'horloge, sans couper la partie de personne.
        void AttirerAttention(string bulle)
        {
            if (surSite || rangee) { Bulle(bulle); return; }
            DevantTout();
        }

        // Données d'exemple pour vérifier l'interface sans lancer le serveur.
        // --apercu-vide : écran du premier lancement (aucun code) ; --apercu-arrete : serveur arrêté.
        void RemplirApercu()
        {
            var args = Environment.GetCommandLineArgs();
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
                // celui de --serveur=.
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
                distant = new Dictionary<string, object> { { "generation", 1L }, { "maintenant", Epoque() } };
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
            consolesInstallees = true;
            consoleCompte = "Survie Lagon";
            joueurs.Add("Kenzo92");
            joueurs.Add(".lucas889");
            adresseEtat = "ok";
            debutEnLigne = Epoque() - (72 * 60 + 14) * 1000L;
            Journal("[Appli] Adresse prête : tes potes peuvent se connecter.");
            Journal("> say salut tout le monde");
            ChangerEtat(Etat.EnLigne, "Adresse prête : tes potes peuvent se connecter.");
            ongletJoueurs();
        }

        // ---------------------------------------------------------------- cloud : qui héberge

        void TicNuage()
        {
            if (apercu || !Connexion.Prete) return;
            var t = DateTime.Now;
            CederAuJeu(t);
            if (migration && t >= prochaineMigration) MigrerConnexion();
            if (MesServeurs.Liste.Count > (actuel == null ? 0 : 1) && t >= prochainsAutres) SonderAutres();
            if (t >= prochainSignalAcces) SignalerConnexion();
            SuivreCanal(t);
            SuivreRelier(t);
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
                AttirerAttention("Personne n'a pris la main : le serveur reste chez toi.");
            }
            RecevoirDAvance(t);
            AllegerEnAttente(t);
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
            SuivrePack();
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
            var faits = reglagesFaits;
            // « plugins », « reglages », « retour » : les autres PC ne doivent pas croire que le serveur démarre.
            var corps = new Dictionary<string, object>
            {
                { "jeton", j }, { "etat", majPluginsEnCours ? "plugins" : reglagesEnCours ? "reglages" : retourEnCours ? "retour" : NomsEtats[(int)etat] },
                { "joueurs", joueurs.ToArray() }
            };
            if (raisonArret != null) corps["raison"] = raisonArret;
            // Étape et pourcentage de la barre de ce PC (récupération, vérification, envoi du monde) :
            // la page du serveur et les autres PC les montrent (« récupération du monde · 45 % »).
            if (progTexte != null)
                corps["avancement"] = new Dictionary<string, object> {
                    { "texte", progTexte.TrimEnd('…', '.', ' ') },
                    { "part", progTotal > 0 ? Math.Round(Math.Min(100.0, progFait * 100.0 / progTotal)) : 0.0 } };
            // Diagnostic de l'adresse : les autres PC et la page du serveur disent pourquoi c'est injoignable.
            if (souciAdresse != null)
                corps["souci"] = new Dictionary<string, object> { { "code", souciAdresse.Code }, { "texte", DiagnosticAdresse.PourLesAutres[souciAdresse.Code] } };
            // Réglages du serveur qui tourne, et réponse à qui en a changé un depuis son PC (Reglages.cs).
            corps["reglages"] = ReglagesVifs();
            if (faits != null) corps["reglagesFaits"] = faits;
            try
            {
                var r = await Task.Run(() => Nuage.Appeler("POST", "/signal", corps, null, null, 15000));
                NuageOk();
                if (jeton != j) return;
                if (reglagesFaits == faits) reglagesFaits = null;
                // Quelqu'un a les réglages ouverts : on écoute de plus près.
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

        // Ce que cette appli sait lancer : le Worker refuse un serveur Fabric ou NeoForge à celle qui ne le dit
        // pas, elle ouvrirait son monde avec Paper.
        static readonly string[] SaitLancer = { "logiciel" };

        // Réserve le serveur pour ce PC. Renvoie la génération du monde dans le cloud, ou -1.
        async Task<long> Prendre(string texte, bool heberger = false, bool malgre = false)
        {
            ChangerEtat(Etat.Synchro, texte);
            ReponseNuage r;
            // coupureConnue : cette appli sait faire confirmer quand l'hébergeur d'avant a été coupé
            // (pas Sons of the Forest, qu'on n'adapte plus : il passe comme avant).
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", moi.Pseudo }, { "ancien", synchro.DernierJeton },
                { "coupureConnue", !EstSotf }, { "malgreCoupure", malgre }, { "sait", SaitLancer } };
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
            raisonArret = null;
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
            if (raisonArret != null) corps["raison"] = raisonArret;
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
            if (hebergerAvant != DateTime.MinValue) OublierInvitation();
            if ((DateTime.Now - finAnnulation).TotalSeconds < SecondesAvantAnnuler) return;
            if (!AvoirPseudo()) return;
            if (!MajAppli.Installee())
            {
                ChangerEtat(Etat.Arrete, "L'appli n'a pas fini de s'installer (Java) : attends la fin de la mise à jour.");
                prochaineMaj = DateTime.Now;
                return;
            }
            ArreterCacheJava();
            // La box d'abord, avant de réserver le serveur et de récupérer le monde.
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
                    directEtat = "";
                    directRaison = null;
                    directPrevu = AvecAdresse && await Task.Run(() => ConnexionDirecte.ParefeuOuvert(Palworld.Exe, 17));
                    if (VerrouLache() || await DemarrageAbandonne()) return;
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
                if (serveur == null) { FermerDirect(); garderAllume = false; }   // pas lancé : le port essayé se referme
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
        // d'avance ce qui lui manque (des centaines de Mo après une soirée) et le met en place : le
        // prochain « Héberger » n'a plus rien à attendre.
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
        // Ce qui est déjà reçu y reste et resservira.
        async Task ArreterAvance()
        {
            await ArreterAllegement();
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

        // Réserve le serveur pour ce PC, adresses relues avant (l'admin a pu les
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
            return generation;
        }

        // Le verrou a été perdu pendant une étape (repris par un autre PC) : ce PC s'arrête là.
        bool VerrouLache()
        {
            if (!perdu && jeton != null) return false;
            ChangerEtat(Etat.Arrete, alerte ?? "Le serveur a été repris par quelqu'un d'autre.");
            return true;
        }

        // Fichiers publiés par l'admin pour ce serveur (Publiee.cs), avant les plugins : la version publiée
        // peut contenir la marque Plugins.Garder. Cloud injoignable : le serveur part avec ceux du monde.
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

        // Plugins du serveur remis à leur dernière version avant de le lancer (voir
        // Plugins.MettreAJour) : seulement celles déjà téléchargées d'avance. Les autres le sont
        // pendant la partie et mises au prochain démarrage. Sans réponse de GeyserMC ou de Hangar,
        // le serveur se lance avec les plugins qu'il a.
        async Task MettreAJourPlugins()
        {
            string dossier = Ici.Dossier;
            ChangerEtat(Etat.Synchro, "Mise à jour de Paper et des plugins…");
            var plusTard = new List<Plugins.AFaire>();
            bool? bedrock = actuel == null ? null : actuel.Bedrock;
            try { foreach (string fait in await Task.Run(() => Plugins.ReglerBedrock(dossier, bedrock, plusTard))) Journal("[Appli] Joueurs Bedrock : " + fait + "."); }
            catch (Exception ex) { Journal("[Appli] Joueurs Bedrock : choix pas appliqué cette fois : " + ex.Message); }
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

        // « Revenir à cette sauvegarde », quand personne n'héberge ou que ce PC héberge (le serveur s'arrête
        // d'abord, puis redémarre : RevenirEnHebergeant). FaireRetour réserve le serveur, publie une
        // génération dont le monde est celui de la sauvegarde (plugins et réglages restent ceux
        // d'aujourd'hui) et rend la place. Rien n'est effacé : la génération d'avant reste dans la
        // liste, on peut y revenir. Sauvegarde de ce PC : ses fichiers que le cloud n'a plus partent
        // depuis sauvegardes\<serveur>\objets. Ce PC récupère le monde à son prochain démarrage,
        // comme les autres. Réponse « retour » (erreur, ou null).
        async void RevenirA(string id)
        {
            if (actuel != null && !EstSotf && !apercu && !string.IsNullOrEmpty(id) && Mode() == "moi") RevenirEnHebergeant(id);
            else PosterRetour(await FaireRetour(id));
        }

        void PosterRetour(string erreur)
        {
            Poster(new Dictionary<string, object> { { "type", "retour" }, { "erreur", erreur } });
        }

        // Pourquoi l'hôte ne peut pas revenir à une sauvegarde maintenant, ou null.
        string RefusEnHebergeant()
        {
            return etat != Etat.EnLigne || jeton == null || perdu || serveur == null || serveur.HasExited ? "attends que le serveur soit en ligne"
                : passage || transfert ? "tu passes la main : garde-la d'abord" : null;
        }

        // L'hôte n'a pas à arrêter puis relancer lui-même : le serveur s'arrête comme d'habitude (la partie en cours part
        // au cloud et reste dans la liste), le monde revient à la sauvegarde, et le serveur redémarre (RevenirPuisRelancer).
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
                if (erreur == null) erreur = RefusEnHebergeant();   // arrêté ou planté pendant la lecture
            }
            if (erreur != null) { PosterRetour(erreur); return; }
            retourApres = id;
            garderApresRetour = garderAllume;
            Journal("[Appli] Retour à une sauvegarde : le serveur s'arrête, puis redémarre avec elle.");
            await Arreter("Retour à une sauvegarde : le serveur redémarre, reviens dans une minute ou deux.");
        }

        // Suite de RevenirEnHebergeant, une fois le serveur arrêté et sa partie envoyée (FinServeur). Retour raté : le
        // serveur redémarre quand même, avec le monde qu'il avait.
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
                // La box n'est pas réessayée : le serveur tournait, et l'essai laisserait le temps à une mise à jour de l'appli.
                boxPassee = true;
                try { Demarrer(); }
                finally { boxPassee = false; }
                if (erreur != null && etat != Etat.Arrete) erreur += ". Le serveur redémarre avec le monde qu'il avait";
            }
            PosterRetour(erreur);
        }

        bool Partante { get { return IsDisposed || extinction || fermetureDemandee || options.FermerApres; } }

        // Les fichiers d'une sauvegarde de la liste : « g:<génération> » du cloud, ou « p:<nom> » de ce PC.
        static Dictionary<string, Fichier> FichiersSauvegarde(string id, SynchroServeur sync, string sauvegardes)
        {
            long n;
            if (id.StartsWith("g:") && long.TryParse(id.Substring(2), out n) && n > 0) return sync.Telecharger(n).Fichiers;
            if (!id.StartsWith("p:")) throw new Exception("sauvegarde inconnue");
            var p = SauvegardesLocales.Lire(sauvegardes, id.Substring(2));
            if (p == null) throw new Exception("cette sauvegarde n'est plus sur ce PC");
            return p.Fichiers;
        }

        // Serveur libre : l'erreur, ou null.
        async Task<string> FaireRetour(string id)
        {
            string erreur = null, mode = Mode();
            if (actuel == null || EstSotf || apercu || string.IsNullOrEmpty(id)) erreur = "pas pour ce serveur";
            else if (mode == "moi") erreur = "ce PC s'occupe encore du serveur, réessaie dans un instant";
            else if (mode == "autre") erreur = "quelqu'un héberge le serveur : attends qu'il soit libre";
            else if (synchro.EnvoiEnAttente) erreur = "ce PC a encore une partie à envoyer au cloud : héberge le serveur une fois d'abord";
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
            long generation = await Reserver();
            if (generation < 0) return "le serveur n'a pas pu être réservé";
            prochainSignal = DateTime.Now;   // les autres PC voient tout de suite que ce n'est pas un démarrage
            var sync = synchro;
            bool pal = EstPalworld;
            string j = jeton, pseudo = moi.Pseudo, sauvegardes = Ici.Sauvegardes, serveurId = actuel.Id;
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
                    Func<string, bool> remis = k => pal ? DuMonde(k, true) : MondeMinecraft.Remis(k, gardes) || (logiciel && MondeMinecraft.DuLogiciel(k));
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
                        && (empreinte(@"plugins\Geyser-Spigot.jar") != null || empreinte(@"plugins\ViaVersion.jar") != null))
                        aPrendre.Add(chunky);
                    // Bedrock choisi depuis un autre PC : prêt avant que celui-ci héberge.
                    if (s.Bedrock == true) aPrendre.AddRange(derniers.Where(p => Plugins.DeBedrock(p) && empreinte(p.Fichier) == null));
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
            return "-Xms512M -Xmx" + go + "G " + Performances.ArgumentsJava;
        }

        void LancerServeur()
        {
            ReglagesAuLancement();
            port = LirePropriete("server-port", 25005);
            maxJoueurs = LirePropriete("max-players", 20);
            joueurs.Clear();
            bedrockHote = bedrockPort = null;
            annonceBedrock = null;
            portBedrock = 0;
            bedrockReseau = false;
            // Fabric ou NeoForge (Mods.cs) : ni plugins, ni réglages de Paper, ni Bedrock.
            bool modde = modsLances != null && modsLances.Modde;
            if (Creation.NetherNet && AvecAdresse && !modde && actuel.Bedrock != false)
            {
                portBedrock = PortEmplacement("bedrock");
                if (portBedrock < 1024 || portBedrock > 65535) portBedrock = 0;
                else if (boxIp != null) annonceBedrock = boxIp + ":" + portBedrock;
                // Geyser n'écoute le réseau de la box que si Windows laisse entrer Java (sinon sa fenêtre à
                // chaque lancement) : TCP pour la signalisation, UDP pour le jeu.
                bedrockReseau = portBedrock > 0
                    && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 6) && ConnexionDirecte.ParefeuOuvert(Chemins.Java, 17);
            }
            lancement++;
            nxsOccupe = Creation.NetherNet;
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

            string jvm = ReglagesJvm();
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
                    // La garde à l'entrée vient du plugin Cloudex : posé même sur un serveur sans autres
                    // plugins (serveur d'essai). Sans lui, Paper reste sur 127.0.0.1.
                    try { if (PluginCloudex.Installer(Ici.Dossier, true)) Journal("[Appli] Plugin Cloudex mis dans le serveur (garde à l'entrée)."); }
                    catch (Exception ex) { Journal("[Appli] Plugin Cloudex pas installé : " + ex.Message); }
                    if (File.Exists(Path.Combine(Ici.Dossier, PluginCloudex.Fichier))) directPrevu = true;
                    else { directEtat = "bloque"; directRaison = "garde"; }
                }
                // Pas d'entrée cette fois : l'adresse d'un lancement d'avant sous le même verrou est rangée.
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
            var infos = new ProcessStartInfo(Chemins.Java,
                jvm + " -Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 " +
                (modde ? "" : Consoles.ArgumentsJava(Ici.Dossier, port, portBedrock)) + (modde && directPrevu ? Logiciels.ArgumentsGarde(port) : "") +
                "-Dterminal.jline=false -Dterminal.ansi=false " + (modde ? Logiciels.Arguments(modsLances) : demarrageRapide != null ? demarrageRapide.Arguments : "-jar server.jar") + " --nogui" +
                // Paper écoute aussi sur le réseau de la box (le plugin Cloudex garde l'entrée) ; sinon seulement sur 127.0.0.1 (server.properties).
                // Fabric et NeoForge restent sur 127.0.0.1, au port d'après : la garde écoute à leur place.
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

            if (options.SansAdresse) return;
            if (AvecAdresse) PreparerAdresse();
            else InfoAdresse("desactive", "Ce serveur n'a pas d'adresse : on ne peut s'y connecter que depuis ce PC (localhost:" + port + ").");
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
            // Fin d'une inscription chez Warden, réussie ou non (au lancement ou après un rechargement).
            var w = AdresseWarden.Match(corps);
            bool nxsFini = Creation.NetherNet && (w.Success
                || corps.Contains("Could not start the external signaling service") || corps.Contains("Could not register with the external signaling service"));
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
            if (corps.Contains("Garde de la connexion directe active.")) gardeDirect = true;
            if (Plugins.GeyserEnPanne(corps)) Journal("[Appli] À noter : " + Plugins.SansBedrock(PreGeneration.VersionPaper(Ici.Dossier) ?? "de ce serveur") + ".");
            // Port Bedrock à lui : l'adresse Warden ne sert plus qu'à qui l'a gardée, on ne la montre plus.
            if (w.Success && portBedrock == 0) NoterAdresseWarden(w.Groups[1].Value.ToLowerInvariant(), w.Groups[2].Success ? w.Groups[2].Value : "443");
            if (nxsFini) AppliquerAnnonce();
            bool change = false;
            if (etat == Etat.Demarrage && Pret.IsMatch(corps))
            {
                aEteEnLigne = true;
                DireDurees("Paper");
                prochaineSynchro = DateTime.Now.Add(IntervalleEnvois());
                ChangerEtat(Etat.EnLigne, options.SansAdresse ? "Serveur prêt (sans adresse : test)." : AvecAdresse ? "Serveur prêt. Ouverture de l'adresse…" : detail);
                AppliquerAnnonce();
                ReglagesAuPret();
                // Sans la garde du plugin (ancien plugin gardé, pas de code), le serveur ne s'ouvre pas à Internet.
                if (AvecAdresse) OuvrirAuxJoueurs(directPrevu && gardeDirect);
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
                // Réponse en retard (serveur figé un moment) : il tourne, à surveiller comme les autres.
                if (pregen == "absente" && (corps.StartsWith("[Chunky] Task started ") || corps.StartsWith("[Chunky] Task continuing ")))
                {
                    pregen = "en-cours";
                    try { serveur.PriorityClass = ProcessPriorityClass.BelowNormal; }
                    catch { }
                    Journal("[Appli] Chunky a fini par répondre : la pré-génération du monde tourne.");
                }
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
                // on lui demande ce qu'il veut faire du serveur. Se déconnecter puis revenir ne
                // lui change pas sa fenêtre.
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
                        if (!garderAllume) AttirerAttention(joueurs.Count > 0 ? "Tu as quitté la partie, le serveur reste allumé pour les autres."
                            : "Tu as quitté la partie. Sans joueur, le serveur s'arrête dans " + minutes + " min.");
                    });
                }
            }
            if (change) EnvoyerEtat();
            if (ligne.Contains("FAILED TO BIND"))
                Journal("[Appli] Le port " + port + " est déjà utilisé : un autre serveur tourne peut-être déjà sur ce PC.");
        }

        // Geyser annonce l'« ip:port » de la box où jouer en UDP. Il réécrit sa config en se chargeant : on la
        // règle donc une fois le serveur prêt (et l'adresse connue), puis on recharge Geyser. Rien à faire si
        // elle n'a pas changé depuis la dernière fois.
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
            catch (Exception ex) { Journal("[Appli] Adresse Bedrock pas donnée à Geyser : " + ex.Message); return; }
            annonceDonnee = true;
            if (modifie)
            {
                Journal("[Appli] Adresse Bedrock (" + annonceBedrock + ") donnée à Geyser : rechargement de Geyser.");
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

        // Adresse où les joueurs Bedrock jouent en UDP, une fois jointe par le Worker. Geyser rechargé si elle change.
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

        // Adresse à taper en jeu : <sous-domaine>.<domaine>:<port UDP du serveur>, notée par le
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

            // L'IP de la box et le port UDP du serveur sont l'adresse qu'il annonce à la liste des serveurs
            // communautaires (la PS5 n'entre que par là).
            string ipPublique = AvecAdresse ? boxIp ?? "" : "";
            int portPublic = AvecAdresse && PortEmplacement("bedrock") > 0 ? PortEmplacement("bedrock") : Palworld.PortJeu;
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
                reglagesPalworld = ReglagesPalworld.Lire(LirePartage(Path.Combine(Ici.Dossier, ReglagesPalworld.Fichier)));
                maxJoueurs = (int)Val.Reel(reglagesPalworld, "ServerPlayerMaxNum", 32);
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

            if (options.SansAdresse) return;
            if (AvecAdresse) PreparerAdresse();
            else InfoAdresse("desactive", "Ce monde n'a pas encore d'adresse : on ne peut le rejoindre que depuis ce PC (127.0.0.1:" + Palworld.PortJeu + ").");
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
                    ChangerEtat(Etat.EnLigne, options.SansAdresse ? "Serveur prêt (sans adresse : test)." : AvecAdresse ? "Serveur prêt. Ouverture de l'adresse…" : detail);
                    if (AvecAdresse) OuvrirAuxJoueurs(directPrevu);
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
            if (!AvoirPseudo()) return;
            if (!MajAppli.Installee()) { alerte = "Attends la fin de la mise à jour de l'appli avant de prendre la main."; EnvoyerEtat(); return; }
            // Ne pas couper la partie des potes pour une box où ils ne pourraient pas entrer.
            if (BoxAVerifier()) { VerifierBox(PrendreRelais, true); return; }
            ReponseNuage r;
            // precharge : ce PC récupère le monde pendant que l'autre héberge encore (Precharger).
            var corps = new Dictionary<string, object> { { "machine", moi.Machine }, { "pseudo", moi.Pseudo }, { "precharge", true }, { "battement", true }, { "sait", SaitLancer } };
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
                && !EstSotf && !garderAllume && serveur != null && !serveur.HasExited && joueurs.Count == 0;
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
                AttirerAttention("Personne sur le serveur : il s'arrête dans " + (int)Math.Ceiling(reste / 60) + " min. Clic droit ici pour le laisser allumé.");
            }
            if (reste > 0) return;
            videDepuis = DateTime.MinValue;
            arretAutoA = 0;
            Journal("[Appli] Personne sur le serveur depuis " + MinutesServeurVide + " minutes : arrêt automatique (le monde est enregistré puis envoyé au cloud).");
            arretAutoFait = true;
            raisonArret = "vide";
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
            if (retourApres != null) await RevenirPuisRelancer();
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
            NoterBoxOuverte();
            FermerDirect();
            directEtat = "";
            directPrevu = false;
            directEtape = null;
            diagnostiquerAdresse = null;
            EmpecherVeille(false);
            joueurs.Clear();
            bedrockHote = bedrockPort = null;
            adresseEtat = "";
            souciAdresse = null;
            Journal(prevu ? "[Appli] Serveur arrêté." : "[Appli] Le serveur s'est arrêté tout seul (code " + code + ").");
            // Paper lancé sans paperclip (démarrage rapide) et arrêté avant d'être prêt : après deux
            // fois, retour au lancement habituel pour cette version de Paper.
            if (!prevu && !aEteEnLigne && demarrageRapide != null)
                DemarrageRapide.NoterEchec(demarrageRapide, "arrêté avant d'être prêt (code " + code + ")");
            demarrageRapide = null;   // sinon l'échec d'un serveur Palworld lancé ensuite serait noté contre ce Paper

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
                // Retour à une sauvegarde : une copie de plus pourrait effacer celle de ce PC où l'on revient.
                if (aEteEnLigne && !extinction && retourApres == null) await SauvegardeLocale("auto");
                ChangerEtat(Etat.Arrete, fin);
            }
            if (extinction) { FermerPourExtinction(); return; }
            cacheJavaVu = null;   // Paper a pu être extrait ou mis à jour pendant ce lancement
            if ((fermetureDemandee || fermerApresPassage || options.FermerApres) && !envoiRate) Close();
        }

        // Cache du démarrage rapide de Paper (DemarrageRapide), quand l'appli ne fait rien : environ une
        // minute en priorité basse, une fois par version de Paper. Coupé dès qu'on héberge, qu'un jeu s'ouvre
        // (ArreterCacheJava) ou qu'on ferme l'appli ; il reprendra où il en était.
        async void CacheJavaEnAttente()
        {
            if (cacheJavaEnCours || actuel == null || EstSotf || EstPalworld || synchro == null || etat != Etat.Arrete || jeton != null || relais || apercu
                || majEnCours || synchroEnCours || creationEnCours || fermetureDemandee || finServeurEnCours || (avance != null && !avance.IsCompleted)
                || (allegement != null && !allegement.IsCompleted)) return;
            string dossier = Ici.Dossier, aot = DossierAot, jvm = ReglagesJvm(), cle;
            try { cle = dossier + "|" + jvm + "|" + File.GetLastWriteTimeUtc(Path.Combine(dossier, "server.jar")).Ticks; }
            catch { return; }
            // Autant de mémoire que le serveur lui-même : si elle manque, plus tard. Un jeu ouvert aussi.
            if (cle == cacheJavaVu || MemoireLibreGo() < MemoireJavaGo() + 1 || JeuOuvert.Maintenant()) return;
            cacheJavaEnCours = true;
            var annul = annulCacheJava = new CancellationTokenSource();
            try
            {
                string note = await Task.Run(() =>
                {
                    var l = DemarrageRapide.Preparer(dossier, aot, Chemins.Java, jvm);
                    if (l == null || l.Configuration == null) return null;
                    // Avant l'enregistrement : le cache retient la date des jars.
                    long gagnes = Allegement.Jumeler(dossier, Directory.GetDirectories(Chemins.Serveurs).Where(d => !string.Equals(d, dossier, StringComparison.OrdinalIgnoreCase)));
                    if (gagnes > 0) Program.JournalFichier("[Appli] Jars de Paper partagés avec un autre serveur de ce PC : " + (gagnes >> 20) + " Mo de moins.");
                    Program.JournalFichier("[Appli] Démarrage rapide de Paper : cache en préparation (environ une minute, une fois par version de Paper).");
                    return DemarrageRapide.Entrainer(dossier, Chemins.Java, jvm, l, annul.Token)
                        ?? DemarrageRapide.Fabriquer(dossier, Chemins.Java, jvm, l, annul.Token);
                });
                if (note != null) Journal("[Appli] " + char.ToUpper(note[0]) + note.Substring(1) + ".");
                else cacheJavaVu = cle;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                cacheJavaVu = cle;   // pas d'essai en boucle : le prochain hébergement le remettra à faire
                Journal("[Appli] Cache de démarrage rapide pas fabriqué : " + ex.Message);
            }
            finally { cacheJavaEnCours = false; }
        }

        void ArreterCacheJava()
        {
            if (cacheJavaEnCours && annulCacheJava != null) annulCacheJava.Cancel();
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
        // « world » et les réglages, et de quoi le lancer s'il a une liste de mods. Sons of the Forest : la sauvegarde de la partie, les personnages
        // et partie.json. « fichiers » : l'analyse du dossier si elle vient d'être faite.
        PointSauvegarde SauvegarderMonde(string prefixe, Dictionary<string, Fichier> fichiers = null)
        {
            if (fichiers == null) fichiers = synchro.Analyser();
            var racines = new[] { "partie.json", "server.properties", "ops.json", "whitelist.json", "banned-players.json", "banned-ips.json", "usercache.json" };
            var dossiers = EstSotf ? new[] { "monde/", "personnages/" } : MondeMinecraft.Dossiers;
            bool pal = EstPalworld, liste = !pal && !EstSotf && fichiers.ContainsKey(ListeMods.Fichier);
            var choisis = fichiers.Where(e => pal || (liste && MondeMinecraft.DuLogiciel(e.Key)) || dossiers.Any(d => e.Key.StartsWith(d, StringComparison.OrdinalIgnoreCase))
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
            if (m.Msg == WM_QUERYENDSESSION && RetenirExtinction((m.LParam.ToInt64() & ENDSESSION_LOGOFF) != 0))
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
                    ExtinctionAnnulee();
                    try { ShutdownBlockReasonDestroy(Handle); }
                    catch { }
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
            if (apercu || fermetureForcee || EstSotf) return false;
            if (extinction) return true;
            // Serveur allumé (ou en train de s'arrêter), ou envoi de fin d'arrêt : ces chemins-là ferment
            // l'appli à la fin (FermerPourExtinction). Les autres (nouvel essai d'envoi, rattrapage)
            // laissent Windows faire comme avant : le monde reste sur ce PC, rattrapé au lancement.
            if (serveur == null && !finServeurEnCours) return false;
            extinction = true;
            fermetureDemandee = true;
            if (raisonArret == null) raisonArret = session ? "session" : "extinction";
            MontrerExtinction();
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
                if (e.CloseReason == CloseReason.UserClosing && !fermetureDemandee && !EstSotf && !options.Test)
                {
                    // Le serveur va redémarrer sur une sauvegarde : fenêtre rangée, il continue.
                    if (retourApres == null && (etat == Etat.Arret || etat == Etat.Envoi || reglagesEnCours || retourEnCours)) fermetureDemandee = true;
                    RangerPresDeLHorloge();
                    return;
                }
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
        }

        // ---------------------------------------------------------------- mise à jour de l'appli

        async void VerifierMaj()
        {
            prochaineMaj = DateTime.Now.AddMinutes(30);
            if (majEnCours || creationEnCours || packEnCours || etat != Etat.Arrete || jeton != null || relais || apercu) return;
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
                if (redemarrer && rangee && lienOnglet == null)
                {
                    // Personne ne la regarde : la nouvelle version s'ouvrira au prochain clic sur l'icône.
                    Journal("[Appli] Mise à jour installée, fenêtre fermée : Cloudex se ferme.");
                    relancee = true;
                    fermetureForcee = true;
                    Close();
                    return;
                }
                if (redemarrer)
                {
                    Journal("[Appli] Mise à jour installée : redémarrage de l'appli.");
                    var args = Environment.GetCommandLineArgs().Skip(1).Where(a => a != "--redemarrage")
                        .Where(a => !LienCloudex.SansFenetre(a) || (!rangee && relierVers != null))   // fenêtre rouverte depuis : elle revient
                        .Concat(rangee && lienOnglet != null ? new[] { relierVers == null ? Regex.Replace(lienOnglet, "relier/", "fond/", RegexOptions.IgnoreCase) : lienOnglet } : new string[0])   // sans rouvrir un onglet déjà connecté
                        .Concat(new[] { "--redemarrage" });
                    // L'exe du nouveau nom s'il est là : c'est par ici que l'ancien nom passe au nouveau.
                    Process.Start(File.Exists(Chemins.Exe) ? Chemins.Exe : Application.ExecutablePath, Program.Arguments(args));
                    relancee = true;
                    fermetureForcee = true;
                    Close();
                    return;
                }
                Journal("[Appli] Mise à jour installée.");
                if (surSite || vue == null) return;   // seule l'interface locale a changé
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
        bool cloudExpire;             // dernier essai raté, connexion à Cloudflare expirée : le site propose de se reconnecter, puis l'essai reprend aussitôt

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
            try
            {
                bool avertir = await Task.Run(() => Stockage.DoitAvertir(Stockage.LireOctets(), Path.Combine(Chemins.App, "stockage-averti.txt")));
                if (avertir)
                {
                    Journal("[Appli] Les 10 Go gratuits de Cloudflare sont atteints.");
                    Bulle("Tes mondes ont atteint les 10 Go gratuits de Cloudflare. Tu peux libérer de la place dans Mon compte, Stockage.");
                }
            }
            catch (Exception) { return; }   // la page dira pourquoi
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
            string erreur = await ReconnecterCloudflare();
            if (erreur == null) OuvrirStockage(null);
            else PosterStockage("cloudflare", new Dictionary<string, object> { { "erreur", erreur }, { "reconnecter", !CompteCloudflare.Relie } });
        }

        // Connexion à Cloudflare dans le navigateur de ce PC, 10 min au plus. Rend ce qui a raté, ou null.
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

        bool CacheLibre { get { return etat == Etat.Arrete && jeton == null && !majEnCours && !creationEnCours && !synchroEnCours && !prechargeEnCours && !packEnCours; } }

        async void ViderCache()
        {
            if (!StockageVisible) return;
            if (CacheLibre) await Task.Run(() => Stockage.ViderCache());
            else Journal("[Appli] Cache pas vidé : l'appli s'en sert, réessaie dans un moment.");
            LireDisque();
        }

        // ---------------------------------------------------------------- ports de la box et pare-feu (suite dans Direct.cs)

        // Referme les ports de la box (le Worker range l'adresse de lui-même à /liberer).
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

        // Windows n'a pas encore de règle pour ce jeu : « Héberger » demandera d'abord l'accord (une seule
        // fois sur ce PC).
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

        // Premier « Héberger » : fenêtre d'accord de Windows, puis lancement. Refusée ou ratée : l'essai de la
        // box (VerifierBox) dit quoi régler.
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
                    // Le lancement n'a pas eu lieu (pas de pseudo, mise à jour…) : rien à suivre. L'essai de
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
                        Journal("[Appli] Windows laisse entrer les joueurs.");
                        parefeuJava = parefeuPal = null;   // relus au prochain état
                    }
                    EnvoyerEtat();
                });
            });
        }

        // Le Worker met les adresses du serveur d'accord avec celui qui héberge. bedrock : adresse Warden
        // « hôte:port » vue dans le journal de Geyser, que le registre retient pour tous (serveur sans port
        // Bedrock à lui). bedrockIntegre : Geyser répond sur le port Bedrock du serveur, les joueurs Bedrock ont
        // la même adresse que Java (avec ce port), plus celle de Warden.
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
