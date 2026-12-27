// Un monde Palworld sur le serveur dédié officiel (application Steam 2394010), installé et mis à jour par SteamCMD dans
// app\palserver, partagé par tous les serveurs Palworld de ce PC.
//
// Le monde (serveurs\<id>\) est tel que le serveur dédié l'écrit, plus PalWorldSettings.ini. Au lancement,
// une jonction le branche dans Pal\Saved\SaveGames\0\<identifiant du monde>. Cet identifiant est le même sur
// tous les PC : c'est sous ce nom que chaque joueur garde sa carte découverte.
//
// Le jeu se joint en UDP chez l'hôte ; la PS5 n'entre que par la liste « Serveurs communautaires », où le
// serveur s'inscrit (-publiclobby) avec l'adresse de sa box. L'appli le pilote par son API REST, sur
// 127.0.0.1, avec un mot de passe d'admin tiré à chaque lancement.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Cloudex
{
    static class Palworld
    {
        public const string AppSteam = "2394010";
        public const int PortJeu = 8211;   // UDP, sur ce PC : la box y amène les joueurs
        public static readonly string Dossier = Path.Combine(Chemins.App, "palserver");
        public static readonly string DossierSteamCmd = Path.Combine(Chemins.App, "steamcmd");
        public static readonly string SteamCmd = Path.Combine(DossierSteamCmd, "steamcmd.exe");
        public static readonly string Exe = Path.Combine(Dossier, @"Pal\Binaries\Win64\PalServer-Win64-Shipping-Cmd.exe");
        static readonly string Config = Path.Combine(Dossier, @"Pal\Saved\Config\WindowsServer");
        static readonly string SaveGames = Path.Combine(Dossier, @"Pal\Saved\SaveGames\0");
        public static readonly string ListeBannis = Path.Combine(Dossier, @"Pal\Saved\SaveGames\banlist.txt");
        const string UrlSteamCmd = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";
        public static readonly Regex MondeValide = new Regex("^[0-9A-F]{32}$");

        public static bool Installe() { return File.Exists(Exe); }

        // WebClient attend 100 s une réponse, puis 5 min chaque morceau.
        class WebClientPresse : WebClient
        {
            protected override WebRequest GetWebRequest(Uri adresse)
            {
                var r = base.GetWebRequest(adresse);
                r.Timeout = 20000;
                var h = r as HttpWebRequest;
                if (h != null) h.ReadWriteTimeout = 20000;
                return r;
            }
        }

        // Plusieurs Go la première fois : lève une exception si ça n'a pas marché. Déjà installé, une panne de Steam ou une
        // mise à jour ratée ne doit pas empêcher de jouer ni de créer un monde.
        public static void Installer(Action<string> journal, Action<string, long, long> progression)
        {
            bool deja = Installe();
            try { InstallerOuMettreAJour(journal, progression); }
            catch (Exception ex)
            {
                if (!deja || !Installe()) throw;
                journal("[Palworld] Serveur dédié pas mis à jour (" + ex.Message + ") : il se lance dans sa version actuelle.");
            }
        }

        static void InstallerOuMettreAJour(Action<string> journal, Action<string, long, long> progression)
        {
            if (!File.Exists(SteamCmd))
            {
                journal("[Palworld] Téléchargement de SteamCMD (l'outil de Valve qui installe le serveur dédié)…");
                Directory.CreateDirectory(DossierSteamCmd);
                string zip = Path.Combine(DossierSteamCmd, "steamcmd.zip.telechargement");
                try { using (var wc = new WebClientPresse()) wc.DownloadFile(UrlSteamCmd, zip); }
                catch (WebException ex) { throw new Exception("panne temporaire chez Steam, réessaie plus tard (" + ex.Message + ")", ex); }
                using (var z = ZipFile.OpenRead(zip))
                    foreach (var e in z.Entries)
                    {
                        // Seulement des fichiers à plat, comme dans le zip de Valve.
                        if (e.Name.Length == 0 || e.FullName.Contains("/") || e.FullName.Contains("\\") || e.FullName.Contains("..")) continue;
                        e.ExtractToFile(Path.Combine(DossierSteamCmd, e.Name), true);
                    }
                File.Delete(zip);
                if (!File.Exists(SteamCmd)) throw new Exception("SteamCMD introuvable après le téléchargement");
            }
            bool premiere = !File.Exists(Exe);
            if (!premiere)
            {
                bool repondu;
                string derniere = DerniereVersion(journal, out repondu);
                if (!repondu)
                {
                    journal("[Palworld] Steam ne répond pas : le serveur dédié se lance dans sa version actuelle.");
                    return;
                }
                if (derniere != null && derniere == VersionInstallee())
                {
                    journal("[Palworld] Serveur dédié déjà à jour (version " + derniere + ").");
                    return;
                }
            }
            journal(premiere ? "[Palworld] Installation du serveur dédié Palworld (plusieurs Go, une seule fois)…" : "[Palworld] Mise à jour du serveur dédié…");
            string erreur = null;
            bool muet = false;
            for (int essai = 1; essai <= 3; essai++)
            {
                var sortie = new StringBuilder();
                // Au tout premier lancement, SteamCMD se met d'abord à jour lui-même puis s'arrête : on recommence.
                bool ok = LancerSteamCmd("+force_install_dir \"" + Dossier + "\" +login anonymous +app_update " + AppSteam
                    + (premiere ? " validate" : "") + " +quit", journal, progression, 0, sortie, out muet, out erreur);
                if (ok && File.Exists(Exe)) return;
                // Pas trois attentes de suite pour un serveur qui peut se lancer tel quel.
                if (!premiere && (muet || ConnexionRefusee(sortie))) break;
            }
            throw new Exception("SteamCMD n'a pas pu installer le serveur dédié" + (erreur != null ? " (" + erreur + ")" : ""));
        }

        // Demander sa version à SteamCMD ne touche à aucun fichier : on peut l'arrêter sans risque. 5 s
        // d'habitude, 33 au premier lancement ; sans réseau, SteamCMD écrit « Retrying… » pendant des
        // minutes, d'où une durée totale et pas un silence.
        static int SecondesVersion = 45;   // pas const : l'essai la raccourcit
        const int SecondesSaMiseAJour = 240;
        static readonly Regex VersionPublique = new Regex("\"branches\"\\s*\\{.*?\"public\"\\s*\\{[^}]*?\"buildid\"\\s*\"(\\d+)\"", RegexOptions.Singleline);

        // Le numéro de la dernière version chez Steam ; null si SteamCMD a répondu sans le donner (il vient
        // de se mettre à jour, forme inconnue) : la mise à jour habituelle tranche alors.
        static string DerniereVersion(Action<string> journal, out bool repondu)
        {
            var depuis = Stopwatch.StartNew();
            string souci;
            var directe = VersionPublique.Match(FicheSteam.Lire(AppSteam, out souci) ?? "");
            repondu = directe.Success;
            if (repondu) return directe.Groups[1].Value;
            journal("[Palworld] Version pas lue directement chez Steam (" + (souci ?? "réponse inconnue") + ") : SteamCMD la demande.");
            var sortie = new StringBuilder();
            bool muet;
            string erreur;
            int reste = Math.Max(1, SecondesVersion - (int)depuis.Elapsed.TotalSeconds);   // jamais 0, qui voudrait dire sans limite
            LancerSteamCmd("+login anonymous +app_info_update 1 +app_info_print " + AppSteam + " +quit", journal, null, reste, sortie, out muet, out erreur);
            string texte;
            lock (sortie) texte = sortie.ToString();
            var m = VersionPublique.Match(texte);
            repondu = m.Success || (!muet && !ConnexionRefusee(sortie));
            return m.Success ? m.Groups[1].Value : null;
        }

        // Ce que SteamCMD a téléchargé pour lui-même ; ne change pas d'un lancement ordinaire à l'autre.
        static long TaillePaquets()
        {
            try { return new DirectoryInfo(Path.Combine(DossierSteamCmd, "package")).GetFiles().Sum(f => f.Length); }
            catch (IOException) { return 0; }   // pas encore de dossier, ou un fichier qui bouge
        }

        // « FAILED (No Connection) », « FAILED (Service Unavailable) »… : SteamCMD s'arrête seul sans avoir rien pu demander.
        static bool ConnexionRefusee(StringBuilder sortie)
        {
            lock (sortie) return sortie.ToString().Contains("FAILED (");
        }

        // Le numéro de la version installée, dans le fichier que tient SteamCMD ; null si elle est incomplète
        // (StateFlags différent de 4 : mise à jour commencée et pas finie) ou inconnue.
        static string VersionInstallee()
        {
            try
            {
                string t = File.ReadAllText(Path.Combine(Path.Combine(Dossier, "steamapps"), "appmanifest_" + AppSteam + ".acf"));
                var m = Regex.Match(t, "\"buildid\"\\s*\"(\\d+)\"");
                return m.Success && Regex.IsMatch(t, "\"StateFlags\"\\s*\"4\"") ? m.Groups[1].Value : null;
            }
            catch (IOException) { return null; }
        }

        static readonly Regex ProgresSteam = new Regex(@"progress: ([0-9.]+) \((\d+) / (\d+)\)");
        // SteamCMD écrit sans arrêt pendant qu'il travaille. Muet aussi longtemps, il est bloqué
        // (connexion à Steam figée, disque plein…) : on l'arrête au lieu d'attendre pour toujours.
        const int MinutesSilenceSteamCmd = 15;

        // secondesMax : durée totale au plus (0 : seul un long silence l'arrête). sortie : reçoit tout ce
        // qu'il écrit, ou null. muet : il a fallu l'arrêter.
        static bool LancerSteamCmd(string arguments, Action<string> journal, Action<string, long, long> progression, int secondesMax, StringBuilder sortie, out bool muet, out string erreur)
        {
            erreur = null;
            muet = false;
            bool succes = false;
            string derniere = null;
            long paquets = secondesMax > 0 ? TaillePaquets() : 0;
            long activite = DateTime.UtcNow.Ticks;   // dernière ligne reçue de SteamCMD
            var infos = new ProcessStartInfo(SteamCmd, arguments)
            {
                WorkingDirectory = DossierSteamCmd,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (var p = new Process { StartInfo = infos })
            {
                DataReceivedEventHandler lire = (o, e) =>
                {
                    if (e.Data != null) Interlocked.Exchange(ref activite, DateTime.UtcNow.Ticks);
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    if (sortie != null) lock (sortie) sortie.AppendLine(e.Data);
                    string ligne = e.Data.Trim();
                    var m = ProgresSteam.Match(ligne);
                    if (m.Success && progression != null)
                    {
                        long fait, total;
                        if (long.TryParse(m.Groups[2].Value, out fait) && long.TryParse(m.Groups[3].Value, out total) && total > 0)
                            progression("Installation du serveur dédié Palworld…", fait, total);
                        return;
                    }
                    if (ligne.StartsWith("Success! App '" + AppSteam + "'")) succes = true;
                    if (ligne.StartsWith("Error! ") || ligne.StartsWith("ERROR! ")) derniere = ligne;
                    if (ligne.StartsWith("Success!") || ligne.StartsWith("Error!") || ligne.StartsWith("ERROR!") || ligne.StartsWith("Update state"))
                        journal("[Palworld] SteamCMD : " + ligne);
                };
                p.OutputDataReceived += lire;
                p.ErrorDataReceived += lire;
                p.Start();
                GroupeProcessus.Rattacher(p);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                var depuis = Stopwatch.StartNew();
                while (!p.WaitForExit(secondesMax > 0 ? 1000 : 5000))
                {
                    if (secondesMax > 0)
                    {
                        if (depuis.Elapsed.TotalSeconds < secondesMax) continue;
                        // Il télécharge sa propre mise à jour (40 Mo), donc Steam répond : l'arrêter la ferait recommencer
                        // à chaque lancement sur une connexion lente. Il n'en écrit rien avant la fin, seul ce dossier change.
                        if (depuis.Elapsed.TotalSeconds < SecondesSaMiseAJour && TaillePaquets() != paquets) continue;
                    }
                    else if (DateTime.UtcNow.Ticks - Interlocked.Read(ref activite) < TimeSpan.FromMinutes(MinutesSilenceSteamCmd).Ticks) continue;
                    muet = true;
                    if (secondesMax == 0) journal("[Palworld] SteamCMD ne dit plus rien depuis " + MinutesSilenceSteamCmd + " minutes : arrêté.");
                    try { p.Kill(); }
                    catch { }
                    break;
                }
                // Fin du processus et des dernières lignes de sa sortie. Après un arrêt forcé, un
                // processus enfant peut garder la sortie ouverte : l'attente est alors bornée.
                if (muet) p.WaitForExit(10000);
                else p.WaitForExit();
                if (progression != null) progression(null, 0, 0);
                if (muet) { succes = false; erreur = "SteamCMD ne répondait plus"; }
                else if (!succes) erreur = derniere ?? "code " + p.ExitCode;
            }
            return succes;
        }

        // Branche le monde là où le serveur dédié le cherche. Un vrai dossier déjà à ce nom est mis de côté,
        // jamais effacé.
        public static void Brancher(string dossierMonde, string monde, Action<string> journal)
        {
            if (!MondeValide.IsMatch(monde ?? "")) throw new Exception("identifiant du monde invalide");
            Directory.CreateDirectory(SaveGames);
            Directory.CreateDirectory(dossierMonde);
            string lien = Path.Combine(SaveGames, monde);
            if (Directory.Exists(lien) || File.Exists(lien))
            {
                if ((File.GetAttributes(lien) & FileAttributes.ReparsePoint) != 0) RetirerJonction(lien);
                else
                {
                    string cote = lien + ".avant-cloudex-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    Directory.Move(lien, cote);
                    journal("[Palworld] Un monde qui était déjà dans le serveur dédié a été mis de côté (rien n'est effacé) : " + cote);
                }
            }
            Commande("/c mklink /J \"" + lien + "\" \"" + Path.GetFullPath(dossierMonde) + "\"");
            if (!Directory.Exists(lien) || (File.GetAttributes(lien) & FileAttributes.ReparsePoint) == 0)
                throw new Exception("le monde n'a pas pu être branché au serveur dédié");
        }

        // Ce monde a déjà tourné sur ce PC : son lien reste après l'arrêt.
        public static bool DejaBranche(string monde)
        {
            string lien = Path.Combine(SaveGames, monde ?? "");
            return MondeValide.IsMatch(monde ?? "") && Directory.Exists(lien) && (File.GetAttributes(lien) & FileAttributes.ReparsePoint) != 0;
        }

        // Retire le lien vers un monde (après le premier lancement d'une création : le dossier visé
        // change de nom ensuite). Un vrai dossier n'est jamais touché.
        public static void Debrancher(string monde)
        {
            if (DejaBranche(monde)) RetirerJonction(Path.Combine(SaveGames, monde));
        }

        // rmdir sur une jonction n'enlève que le lien, jamais ce qu'il y a dans le dossier visé.
        static void RetirerJonction(string lien)
        {
            Commande("/c rmdir \"" + lien + "\"");
            if (Directory.Exists(lien)) throw new Exception("ancien lien vers le monde pas retiré : " + lien);
        }

        static void Commande(string arguments)
        {
            var infos = new ProcessStartInfo("cmd.exe", arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(infos))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
            }
        }

        // Avant chaque lancement. GameUserSettings.ini : quel monde ouvrir. PalWorldSettings.ini : les
        // défauts du serveur dédié, ceux du monde par-dessus, puis ce que l'appli fixe à chaque fois. Rend les
        // réglages du monde laissés de côté.
        public static List<string> Regler(string dossierMonde, string monde, string nom, string motDePasse, string motAdmin,
            int portApi, string ipPublique, int portPublic)
        {
            Directory.CreateDirectory(Config);
            EcrireCle(Path.Combine(Config, "GameUserSettings.ini"), "/Script/Pal.PalGameLocalSettings", "DedicatedServerName", monde);
            string options = LireOptions(Path.Combine(Dossier, "DefaultPalWorldSettings.ini"));
            var laisses = new List<string>();
            foreach (var e in Elements(LireOptions(Path.Combine(dossierMonde, ReglagesPalworld.Fichier))))
            {
                int egal = e.IndexOf('=');
                if (egal <= 0) continue;
                string cle = e.Substring(0, egal).Trim(), valeur = e.Substring(egal + 1).Trim();
                if (CleSimple.IsMatch(cle) && ValeurSimple.IsMatch(valeur) && !DuServeur.Contains(cle, StringComparer.OrdinalIgnoreCase)) options = Remplacer(options, cle, valeur);
                else if (!string.Equals(Valeur(options, cle), valeur.Trim('"'), StringComparison.OrdinalIgnoreCase)) laisses.Add(cle.Length > 40 ? cle.Substring(0, 40) + "…" : cle);
            }
            // Réglages d'une partie solo : ils passeraient avant tous ceux-ci.
            string partie = Path.Combine(dossierMonde, "WorldOption.sav");
            if (File.Exists(partie))
            {
                File.Delete(partie + ".ancien");
                File.Move(partie, partie + ".ancien");
                laisses.Add("WorldOption.sav");
            }
            var fixes = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("ServerName", Guillemets(nom)),
                new KeyValuePair<string, string>("ServerPassword", Guillemets(motDePasse)),
                new KeyValuePair<string, string>("AdminPassword", Guillemets(motAdmin)),
                new KeyValuePair<string, string>("PublicIP", Guillemets(ipPublique ?? "")),
                new KeyValuePair<string, string>("PublicPort", portPublic.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("RESTAPIEnabled", "True"),
                new KeyValuePair<string, string>("RESTAPIPort", portApi.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("RCONEnabled", "False"),
                new KeyValuePair<string, string>("CrossplayPlatforms", "(Steam,Xbox,PS5,Mac)")
            };
            foreach (var f in fixes) options = Remplacer(options, f.Key, f.Value);
            File.WriteAllBytes(Path.Combine(Config, "PalWorldSettings.ini"), Ini(options));
            return laisses;
        }

        // Ce qu'un monde peut régler : un nombre, un mot, un texte sur une ligne sans guillemet ni « \ » dedans, ou une liste de ceux-là.
        static readonly Regex CleSimple = new Regex(@"^[A-Za-z0-9_]+\z");
        static readonly Regex ValeurSimple = new Regex(@"^(?:[A-Za-z0-9_.+-]*|""[^""\\\x00-\x1f\x7f-\x9f\u2028\u2029]*""|\((?:[A-Za-z0-9_.+-]*|""[^""\\\x00-\x1f\x7f-\x9f\u2028\u2029]*"")(?:, *(?:[A-Za-z0-9_.+-]*|""[^""\\\x00-\x1f\x7f-\x9f\u2028\u2029]*""))*\))\z");
        // Jamais ceux du monde : qui peut entrer.
        static readonly string[] DuServeur = { "bUseAuth", "BanListURL" };

        // PalWorldSettings.ini d'un monde importé : les réglages par défaut du serveur dédié, avec ceux
        // de la partie. Un réglage que cette version du serveur ne connaît pas est laissé de côté.
        public static void EcrireReglages(string dossierMonde, Dictionary<string, object> reglages)
        {
            if (reglages == null || reglages.Count == 0) return;
            string options = LireOptions(Path.Combine(Dossier, "DefaultPalWorldSettings.ini"));
            if (Elements(options).Count == 0) return;
            foreach (var r in reglages)
                if (Valeur(options, r.Key) != null) options = Remplacer(options, r.Key, Convert.ToString(r.Value, CultureInfo.InvariantCulture));
            File.WriteAllBytes(Path.Combine(dossierMonde, ReglagesPalworld.Fichier), Ini(options));
        }

        public static byte[] Ini(string options)
        {
            return new UTF8Encoding(false).GetBytes("[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=" + options + "\r\n");
        }

        static string Guillemets(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "").Replace("\r", "").Replace("\n", "") + "\"";
        }

        static string LireOptions(string chemin)
        {
            try { return Options(File.ReadAllText(chemin)); }
            catch { return "()"; }
        }

        // « (Cle=Valeur,…) » d'un PalWorldSettings.ini.
        public static string Options(string ini)
        {
            foreach (var ligne in (ini ?? "").Split('\n'))
            {
                string l = ligne.Trim();
                if (l.StartsWith("OptionSettings=", StringComparison.OrdinalIgnoreCase)) return l.Substring("OptionSettings=".Length).Trim();
            }
            return "()";
        }

        // Les éléments de « (Cle=Valeur,Cle2="…",Cle3=(a,b)) », séparés aux virgules du premier niveau.
        public static List<string> Elements(string options)
        {
            var liste = new List<string>();
            string s = (options ?? "").Trim();
            if (s.StartsWith("(") && s.EndsWith(")")) s = s.Substring(1, s.Length - 2);
            var courant = new StringBuilder();
            int profondeur = 0;
            bool guillemets = false;
            foreach (char c in s)
            {
                if (c == '"') guillemets = !guillemets;
                else if (!guillemets && c == '(') profondeur++;
                else if (!guillemets && c == ')') profondeur--;
                if (c == ',' && !guillemets && profondeur == 0)
                {
                    if (courant.Length > 0) liste.Add(courant.ToString());
                    courant.Clear();
                    continue;
                }
                courant.Append(c);
            }
            if (courant.Length > 0) liste.Add(courant.ToString());
            return liste;
        }

        public static string Remplacer(string options, string cle, string valeur)
        {
            var liste = Elements(options);
            bool fait = false;
            for (int i = 0; i < liste.Count; i++)
            {
                int egal = liste[i].IndexOf('=');
                if (egal > 0 && string.Equals(liste[i].Substring(0, egal).Trim(), cle, StringComparison.OrdinalIgnoreCase))
                {
                    liste[i] = cle + "=" + valeur;
                    fait = true;
                }
            }
            if (!fait) liste.Add(cle + "=" + valeur);
            return "(" + string.Join(",", liste) + ")";
        }

        public static string Valeur(string options, string cle)
        {
            foreach (var e in Elements(options))
            {
                int egal = e.IndexOf('=');
                if (egal > 0 && string.Equals(e.Substring(0, egal).Trim(), cle, StringComparison.OrdinalIgnoreCase))
                    return e.Substring(egal + 1).Trim().Trim('"');
            }
            return null;
        }

        // Écrit « cle=valeur » dans la section voulue d'un .ini, sans toucher au reste.
        static void EcrireCle(string chemin, string section, string cle, string valeur)
        {
            var lignes = File.Exists(chemin) ? File.ReadAllLines(chemin).ToList() : new List<string>();
            string entete = "[" + section + "]";
            int debut = lignes.FindIndex(l => l.Trim().Equals(entete, StringComparison.OrdinalIgnoreCase));
            if (debut < 0)
            {
                if (lignes.Count > 0 && lignes[lignes.Count - 1].Trim().Length > 0) lignes.Add("");
                lignes.Add(entete);
                lignes.Add(cle + "=" + valeur);
            }
            else
            {
                int fin = debut + 1;
                while (fin < lignes.Count && !lignes[fin].TrimStart().StartsWith("[")) fin++;
                int i = Enumerable.Range(debut + 1, fin - debut - 1)
                    .FirstOrDefault(k => lignes[k].Split('=')[0].Trim().Equals(cle, StringComparison.OrdinalIgnoreCase));
                if (i > debut) lignes[i] = cle + "=" + valeur;
                else lignes.Insert(fin, cle + "=" + valeur);
            }
            File.WriteAllLines(chemin, lignes, new UTF8Encoding(false));
        }

        // Lance le serveur dédié sur un monde déjà branché et réglé. Sa sortie part au journal.
        public static Process Lancer(bool publique, Action<string> ligne)
        {
            // -publiclobby (serveurs communautaires) : seul moyen d'entrer pour la PS5. Ne pas remettre « -useperfthreads
            // -NoAsyncLoadingThread -UseMultithreadForDS » : depuis la 1.0, la doc officielle dit que le serveur va plus vite sans.
            var infos = new ProcessStartInfo(Exe, "-port=" + PortJeu + (publique ? " -publiclobby" : ""))
            {
                WorkingDirectory = Path.GetDirectoryName(Exe),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var p = new Process { StartInfo = infos, EnableRaisingEvents = true };
            p.OutputDataReceived += (o, a) => { if (!string.IsNullOrWhiteSpace(a.Data)) ligne(a.Data); };
            p.ErrorDataReceived += (o, a) => { if (!string.IsNullOrWhiteSpace(a.Data)) ligne(a.Data); };
            return p;
        }

        // Un premier lancement, hors de la liste publique, jusqu'à la première sauvegarde (Level.sav). Le
        // lien vers le dossier est retiré à la fin, car le dossier de création change de nom ensuite.
        public static void PremierLancement(string dossierMonde, string monde, string nom, Action<string> journal, CancellationToken annulation)
        {
            Brancher(dossierMonde, monde, journal);
            Process p = null;
            try
            {
                string motAdmin = NouveauMotDePasse();
                int portApi = PortLibre();
                Regler(dossierMonde, monde, nom, NouveauMotDePasse(), motAdmin, portApi, "", PortJeu);
                p = Lancer(false, l => journal("[Palworld] " + l));
                p.Start();
                GroupeProcessus.Rattacher(p);
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                var api = new ApiPalworld(portApi, motAdmin);
                var fin = DateTime.Now.AddMinutes(5);
                while (api.Lire("info", 3000) == null)
                {
                    annulation.ThrowIfCancellationRequested();
                    if (p.HasExited) throw new Exception("le serveur dédié s'est arrêté au premier lancement (code " + p.ExitCode + ")");
                    if (DateTime.Now > fin) throw new Exception("le serveur dédié ne répond pas après 5 minutes");
                    Thread.Sleep(2000);
                }
                api.Envoyer("save", null);
                if (!AttendreSauvegardeStable(dossierMonde, 120000)) throw new Exception("le monde n'a pas été écrit par le serveur dédié");
                api.Envoyer("shutdown", new Dictionary<string, object> { { "waittime", 1 }, { "message", "Création terminée" } });
                if (!p.WaitForExit(60000)) { api.Envoyer("stop", null, 5000); if (!p.WaitForExit(15000)) p.Kill(); }
            }
            finally
            {
                try { if (p != null && !p.HasExited) p.Kill(); }
                catch { }
                Debrancher(monde);
            }
        }

        // Mondes à importer : ceux du serveur dédié (un vrai dossier, pas le lien vers un serveur déjà créé)
        // et les parties en coop, converties à l'import (ConversionCoop).
        public static List<Dictionary<string, object>> MondesTrouves()
        {
            var liste = new List<Dictionary<string, object>>();
            var dossiers = new List<string>();
            try { if (Directory.Exists(SaveGames)) dossiers.AddRange(Directory.GetDirectories(SaveGames)); }
            catch { }
            try
            {
                string jeu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Pal\Saved\SaveGames");
                if (Directory.Exists(jeu))
                    foreach (var compte in Directory.GetDirectories(jeu)) dossiers.AddRange(Directory.GetDirectories(compte));
            }
            catch { }
            foreach (var d in dossiers)
            {
                try
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    var info = DecrireMonde(d);
                    if (info != null) liste.Add(info);
                }
                catch { }
            }
            return liste.OrderByDescending(x => (long)x["date"]).ToList();
        }

        // Un dossier de monde : identifiant, date et taille de Level.sav, joueurs, compte Steam d'une partie
        // en coop. null si ce n'est pas un monde.
        public static Dictionary<string, object> DecrireMonde(string dossier)
        {
            string level = Path.Combine(dossier, "Level.sav");
            if (!File.Exists(level)) return null;
            string joueurs = Path.Combine(dossier, "Players");
            var fichiers = Directory.Exists(joueurs) ? Directory.GetFiles(joueurs, "*.sav") : new string[0];
            string nom = Path.GetFileName(dossier.TrimEnd('\\', '/'));
            return new Dictionary<string, object>
            {
                { "jeu", "palworld" }, { "chemin", dossier }, { "monde", MondeValide.IsMatch(nom) ? nom : null },
                { "date", (long)(File.GetLastWriteTimeUtc(level) - new DateTime(1970, 1, 1)).TotalMilliseconds },
                { "taille", new FileInfo(level).Length }, { "joueurs", fichiers.Count(f => !Path.GetFileName(f).Contains("_dps")) },
                { "coop", EstCoop(dossier) }, { "steam", CompteSteam(dossier) }
            };
        }

        // Compte Steam de l'hôte d'une partie en coop, seulement d'après son dossier
        // (SaveGames\<compte>\<monde>) : en deviner un autre donnerait le personnage de l'hôte à quelqu'un
        // d'autre. null ailleurs.
        public static string CompteSteam(string dossier)
        {
            string compte = Path.GetFileName(Path.GetDirectoryName(dossier.TrimEnd('\\', '/')) ?? "");
            return Regex.IsMatch(compte, "^7656119[0-9]{10}$") ? compte : null;
        }

        // Partie en coop : l'hôte y est le joueur 00000000000000000000000000000001.
        public static bool EstCoop(string dossier)
        {
            return File.Exists(Path.Combine(dossier, @"Players\00000000000000000000000000000001.sav"));
        }

        public static string NouveauMotDePasse()
        {
            var octets = new byte[18];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(octets);
            return Convert.ToBase64String(octets).Replace("+", "").Replace("/", "").Replace("=", "");
        }

        public static int PortLibre()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        // Un .sav entier : en-tête (tailles décompressée et compressée, « PlM » ou « PlZ ») et longueur du
        // fichier d'accord. Un fichier en cours d'écriture ne passe pas. Sorte 0x32 (« PlZ » des anciennes
        // versions) : zlib deux fois, et la taille de l'en-tête est celle d'après la première décompression,
        // qui doit tomber juste.
        public static bool SavComplet(string chemin)
        {
            try
            {
                using (var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var t = new byte[24];
                    if (f.Read(t, 0, 24) < 12) return false;
                    int decal = 0;
                    if (t[8] == 'C' && t[9] == 'N' && t[10] == 'K') decal = 12;
                    if (!(t[decal + 8] == 'P' && t[decal + 9] == 'l' && (t[decal + 10] == 'M' || t[decal + 10] == 'Z'))) return false;
                    long compresse = BitConverter.ToUInt32(t, decal + 4);
                    if (t[decal + 10] != 'Z' || t[decal + 11] != 0x32) return f.Length == compresse + 12 + decal;
                    return ZlibEntier(f, decal + 12, compresse);
                }
            }
            catch { return false; }
        }

        // Le flux zlib qui commence à « debut » donne exactement « attendu » octets, et le fichier finit par
        // leur Adler-32 (4 octets, gros-boutiste). Rien n'est gardé en mémoire.
        static bool ZlibEntier(FileStream f, long debut, long attendu)
        {
            if (f.Length < debut + 6) return false;
            f.Position = debut + 2;   // après les 2 octets d'en-tête de zlib
            long compte = 0;
            ulong a = 1, b = 0;
            var bloc = new byte[65536];
            using (var z = new DeflateStream(f, CompressionMode.Decompress, true))
            {
                int n;
                while ((n = z.Read(bloc, 0, bloc.Length)) > 0)
                {
                    compte += n;
                    if (compte > attendu) return false;
                    for (int i = 0; i < n; i++) { a += bloc[i]; b += a; }
                    a %= 65521;
                    b %= 65521;
                }
            }
            if (compte != attendu) return false;
            var fin = new byte[4];
            f.Position = f.Length - 4;
            if (f.Read(fin, 0, 4) != 4) return false;
            uint adler = ((uint)fin[0] << 24) | ((uint)fin[1] << 16) | ((uint)fin[2] << 8) | fin[3];
            return adler == (uint)((b << 16) | a);
        }

        // Les .sav du monde (sans backup\) et leur date : pour voir si le serveur écrit encore.
        public static Dictionary<string, DateTime> EtatSav(string dossierMonde)
        {
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(dossierMonde)) return d;
            foreach (var f in Directory.GetFiles(dossierMonde, "*.sav", SearchOption.TopDirectoryOnly)
                .Concat(Directory.Exists(Path.Combine(dossierMonde, "Players")) ? Directory.GetFiles(Path.Combine(dossierMonde, "Players"), "*.sav") : new string[0]))
                d[f] = File.GetLastWriteTimeUtc(f);
            return d;
        }

        // Attend que le serveur ait fini d'écrire sa sauvegarde : tous les .sav entiers et plus
        // rien qui bouge pendant 3 s. Faux au bout du délai.
        public static bool AttendreSauvegardeStable(string dossierMonde, int delaiMs)
        {
            var fin = DateTime.Now.AddMilliseconds(delaiMs);
            var avant = EtatSav(dossierMonde);
            Thread.Sleep(3000);
            while (DateTime.Now < fin)
            {
                var maintenant = EtatSav(dossierMonde);
                bool stable = maintenant.Count == avant.Count && maintenant.All(e => avant.ContainsKey(e.Key) && avant[e.Key] == e.Value);
                if (stable && maintenant.Keys.All(SavComplet) && maintenant.Keys.Any(k => Path.GetFileName(k).Equals("Level.sav", StringComparison.OrdinalIgnoreCase)))
                    return true;
                avant = maintenant;
                Thread.Sleep(1000);
            }
            return false;
        }

        // Tous les .sav du monde entiers (pas un arrêt en pleine écriture).
        public static bool SavesEntiers(string dossierMonde)
        {
            return EtatSav(dossierMonde).Keys.All(SavComplet);
        }

        // Importe un monde existant (dossier avec Level.sav) dans le dossier du serveur : copie, jamais
        // de déplacement, et sans backup\ (les sauvegardes du serveur dédié d'où il vient).
        public static void Importer(string source, string dossierMonde)
        {
            if (!File.Exists(Path.Combine(source, "Level.sav"))) throw new Exception("pas de Level.sav dans " + source);
            Directory.CreateDirectory(dossierMonde);
            source = source.TrimEnd('\\', '/');
            var liens = new List<string>();
            var fichiers = DossierApporte.Fichiers(source, liens);
            DossierApporte.SansLien(liens);
            foreach (var f in fichiers)
            {
                string relatif = f.Substring(source.Length + 1);
                if (relatif.StartsWith("backup\\", StringComparison.OrdinalIgnoreCase)) continue;
                string cible = Path.Combine(dossierMonde, relatif);
                Directory.CreateDirectory(Path.GetDirectoryName(cible));
                File.Copy(f, cible, false);
                // Un original en lecture seule donnerait une copie que le serveur ne pourrait pas réécrire.
                File.SetAttributes(cible, FileAttributes.Normal);
                if (Nuage.HacherFichier(f) != Nuage.HacherFichier(cible)) throw new Exception("copie différente de l'original : " + relatif);
            }
        }
    }

    // Partie en coop importée : son hôte (joueur 000…001) prend l'identifiant que le serveur dédié tire de
    // son compte Steam. La conversion est faite par coop\coop.js dans la vue, .NET ne sachant pas ouvrir le
    // format du jeu. Ici, on lui prête une copie du monde, et on ne remplace les fichiers du futur serveur
    // qu'une fois tous arrivés entiers.
    class ConversionCoop
    {
        const string Hote = "00000000000000000000000000000001";
        static readonly Regex CheminValide = new Regex(@"^(Level|Players/[0-9A-F]{32}(_dps)?)\.sav$");
        static readonly TimeSpan Silence = TimeSpan.FromMinutes(3);
        static readonly string Prete = Path.Combine(Chemins.Cache, "coop");

        public readonly string Jeton = Guid.NewGuid().ToString("N");
        readonly string dossier, compteSteam;
        readonly object verrou = new object();
        readonly Dictionary<string, MemoryStream> recus = new Dictionary<string, MemoryStream>();
        readonly ManualResetEventSlim fini = new ManualResetEventSlim();
        Dictionary<string, object> fin;
        string erreur;
        DateTime nouvelles = DateTime.UtcNow;

        public ConversionCoop(string dossier, string compteSteam) { this.dossier = dossier; this.compteSteam = compteSteam; }

        // Tout se passe ici, hors de la fenêtre. demander : envoie le message à la vue.
        public void Lancer(Action<Dictionary<string, object>> demander, CancellationToken annulation)
        {
            if (!Palworld.SavesEntiers(dossier)) throw new Exception("la partie est en cours d'enregistrement. Ferme Palworld, puis réessaie");
            try
            {
                var fichiers = Preparer();
                demander(new Dictionary<string, object> { { "type", "convertirCoop" }, { "jeton", Jeton }, { "steamId", compteSteam }, { "fichiers", fichiers } });
                while (!fini.Wait(500))
                {
                    annulation.ThrowIfCancellationRequested();
                    lock (verrou) if (DateTime.UtcNow - nouvelles > Silence) throw new Exception("la conversion de la partie en coop ne répond pas");
                }
                annulation.ThrowIfCancellationRequested();
                if (erreur != null) throw new Exception("la partie en coop n'a pas pu être convertie : " + erreur);
                Appliquer();
            }
            finally { Nettoyer(); }
        }

        static void Nettoyer()
        {
            try { if (Directory.Exists(Prete)) Directory.Delete(Prete, true); }
            catch { }
        }

        string[] Preparer()
        {
            Nettoyer();
            string monde = Path.Combine(Prete, "monde");
            Directory.CreateDirectory(Path.Combine(monde, "Players"));
            Ressource("coop.js");
            Ressource("ooz.wasm");
            var noms = new List<string> { "Level.sav" };
            if (File.Exists(Path.Combine(dossier, "WorldOption.sav"))) noms.Add("WorldOption.sav");
            noms.AddRange(Directory.GetFiles(Path.Combine(dossier, "Players"), "*.sav").Select(f => "Players/" + Path.GetFileName(f)));
            foreach (var n in noms) File.Copy(Reel(dossier, n), Reel(monde, n));
            return noms.ToArray();
        }

        static string Reel(string racine, string chemin) { return Path.Combine(racine, chemin.Replace('/', Path.DirectorySeparatorChar)); }

        static void Ressource(string nom)
        {
            var octets = Ressources.Lire(nom);
            if (octets == null) throw new Exception(nom + " manque dans l'appli");
            File.WriteAllBytes(Path.Combine(Prete, nom), octets);
        }

        // Messages de la vue : un morceau de fichier, la fin, ou une erreur.
        public void Recevoir(Dictionary<string, object> m)
        {
            lock (verrou)
            {
                if (fini.IsSet || Json.Texte(m, "jeton") != Jeton) return;
                nouvelles = DateTime.UtcNow;
                try
                {
                    if (Json.Texte(m, "erreur") != null) erreur = Json.Texte(m, "erreur");
                    else if (Json.Vrai(m, "fini")) fin = m;
                    else
                    {
                        string chemin = Json.Texte(m, "chemin") ?? "";
                        if (!CheminValide.IsMatch(chemin)) throw new Exception("fichier inattendu");
                        MemoryStream flux;
                        if (!recus.TryGetValue(chemin, out flux)) recus[chemin] = flux = new MemoryStream();
                        if (Convert.ToInt64(m["debut"]) != flux.Length) throw new Exception("morceau manquant de " + chemin);
                        var octets = Convert.FromBase64String(Json.Texte(m, "donnees"));
                        flux.Write(octets, 0, octets.Length);
                        return;
                    }
                }
                catch (Exception ex) { erreur = ex.Message; }
                fini.Set();
            }
        }

        // Les fichiers convertis prennent leur place dans le dossier du futur serveur. Une erreur en route
        // fait rater la création, qui efface ce dossier : jamais de monde à moitié converti.
        void Appliquer()
        {
            string uid = Json.Texte(fin, "uid") ?? "";
            if (!Palworld.MondeValide.IsMatch(uid) || !recus.ContainsKey("Level.sav") || !recus.ContainsKey("Players/" + uid + ".sav"))
                throw new Exception("la conversion de la partie en coop est incomplète");
            foreach (var r in recus) File.WriteAllBytes(Reel(dossier, r.Key), r.Value.ToArray());
            File.Delete(Reel(dossier, "Players/" + Hote + ".sav"));
            File.Delete(Reel(dossier, "Players/" + Hote + "_dps.sav"));
            if (!Palworld.SavesEntiers(dossier) || Palworld.EstCoop(dossier)) throw new Exception("la conversion de la partie en coop est incomplète");
            // WorldOption.sav resterait prioritaire sur ce que l'appli fixe (mot de passe, API) ;
            // LocalData.sav est la carte de l'hôte, que son jeu garde de son côté.
            Palworld.EcrireReglages(dossier, Json.Dico(fin, "reglages"));
            File.Delete(Path.Combine(dossier, "WorldOption.sav"));
            File.Delete(Path.Combine(dossier, "LocalData.sav"));
        }
    }

    // La tenue du serveur, lue chaque minute (/v1/api/metrics) : une ligne au journal toutes les 5 minutes,
    // un bilan à l'arrêt. À 60 images/s avec du délai en jeu, c'est le réseau ; à 30, c'est le serveur ou le
    // PC qui héberge.
    class MesurePalworld
    {
        public const int SecondesEntreMesures = 60;
        const int MinutesEntreLignes = 5;
        readonly List<double> fps = new List<double>(), images = new List<double>();
        readonly List<double> fpsPeriode = new List<double>(), imagesPeriode = new List<double>();
        int joueursMax, joueursPeriode;
        long bases = -1;
        readonly DateTime debut = DateTime.Now;
        DateTime finPeriode = DateTime.Now.AddMinutes(MinutesEntreLignes);

        static double Nombre(Dictionary<string, object> d, string cle)
        {
            object v;
            if (d == null || !d.TryGetValue(cle, out v) || v == null) return double.NaN;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return double.NaN; }
        }

        static double Mediane(IEnumerable<double> valeurs)
        {
            var t = valeurs.OrderBy(x => x).ToList();
            if (t.Count == 0) return double.NaN;
            return t.Count % 2 == 1 ? t[t.Count / 2] : (t[t.Count / 2 - 1] + t[t.Count / 2]) / 2;
        }

        static string Ms(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture) + " ms"; }
        static string Entier(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture); }

        // Une mesure (réponse de /metrics) ; renvoie la ligne du journal quand une période de
        // 5 minutes se termine, sinon null.
        public string Noter(Dictionary<string, object> m)
        {
            double f = Nombre(m, "serverfps"), t = Nombre(m, "serverframetime"), j = Nombre(m, "currentplayernum"), b = Nombre(m, "basecampnum");
            if (double.IsNaN(f) && double.IsNaN(t)) return null;
            if (!double.IsNaN(f)) { fps.Add(f); fpsPeriode.Add(f); }
            if (!double.IsNaN(t)) { images.Add(t); imagesPeriode.Add(t); }
            if (!double.IsNaN(j)) { joueursPeriode = Math.Max(joueursPeriode, (int)j); joueursMax = Math.Max(joueursMax, (int)j); }
            if (!double.IsNaN(b)) bases = (long)b;
            if (DateTime.Now < finPeriode) return null;
            string ligne = "Serveur Palworld, " + MinutesEntreLignes + " dernières minutes : "
                + (fpsPeriode.Count > 0 ? Entier(fpsPeriode.Average()) + " images/s (au plus bas " + Entier(fpsPeriode.Min()) + ")" : "images/s inconnues")
                + (imagesPeriode.Count > 0 ? ", image de " + Ms(imagesPeriode.Average()) + " (au pire " + Ms(imagesPeriode.Max()) + ")" : "")
                + ", " + joueursPeriode + (joueursPeriode > 1 ? " joueurs" : " joueur")
                + (bases >= 0 ? ", " + bases + (bases > 1 ? " bases" : " base") : "") + ".";
            fpsPeriode.Clear();
            imagesPeriode.Clear();
            joueursPeriode = 0;
            finPeriode = DateTime.Now.AddMinutes(MinutesEntreLignes);
            return ligne;
        }

        // Bilan de l'hébergement, ou null sans aucune mesure.
        public string Bilan()
        {
            if (fps.Count == 0 && images.Count == 0) return null;
            int minutes = (int)Math.Round((DateTime.Now - debut).TotalMinutes);
            return "Serveur Palworld, bilan des " + minutes + " min : "
                + (fps.Count > 0 ? Entier(Mediane(fps)) + " images/s en médiane, " + Entier(fps.Min()) + " au plus bas" : "images/s inconnues")
                + (images.Count > 0 ? " ; image de " + Ms(Mediane(images)) + " en médiane, " + Ms(images.Max()) + " au pire" : "")
                + " ; jusqu'à " + joueursMax + (joueursMax > 1 ? " joueurs" : " joueur")
                + (bases >= 0 ? ", " + bases + (bases > 1 ? " bases" : " base") : "") + ".";
        }
    }

    // L'API REST du serveur dédié, sur ce PC seulement (127.0.0.1), avec le mot de passe d'admin
    // tiré au lancement.
    class ApiPalworld
    {
        readonly string racine, autorisation;

        public ApiPalworld(int port, string motAdmin)
        {
            racine = "http://127.0.0.1:" + port + "/v1/api/";
            autorisation = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + motAdmin));
        }

        HttpWebRequest Requete(string chemin, string methode, int delaiMs)
        {
            var r = (HttpWebRequest)WebRequest.Create(racine + chemin);
            r.Method = methode;
            r.Proxy = null;
            r.Timeout = r.ReadWriteTimeout = delaiMs;
            r.Headers["Authorization"] = autorisation;
            r.Accept = "application/json";
            return r;
        }

        // null si le serveur ne répond pas (encore).
        public Dictionary<string, object> Lire(string chemin, int delaiMs = 5000)
        {
            try
            {
                using (var rep = (HttpWebResponse)Requete(chemin, "GET", delaiMs).GetResponse())
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                {
                    string texte = lecteur.ReadToEnd();
                    return Json.Serialiseur.Deserialize<Dictionary<string, object>>(texte) ?? new Dictionary<string, object>();
                }
            }
            catch { return null; }
        }

        public bool Envoyer(string chemin, Dictionary<string, object> corps, int delaiMs = 60000)
        {
            try
            {
                var r = Requete(chemin, "POST", delaiMs);
                byte[] octets = Encoding.UTF8.GetBytes(corps == null ? "{}" : Json.Serialiseur.Serialize(corps));
                r.ContentType = "application/json";
                r.ContentLength = octets.Length;
                using (var s = r.GetRequestStream()) s.Write(octets, 0, octets.Length);
                using (var rep = (HttpWebResponse)r.GetResponse()) return (int)rep.StatusCode < 300;
            }
            catch { return false; }
        }

        // Joueurs connectés : nom, niveau, position (/players).
        public List<Dictionary<string, object>> Joueurs()
        {
            var d = Lire("players");
            return d == null ? null : Json.Dicos(d, "players");
        }
    }

    // La fiche d'une application chez Steam (ce qu'affiche app_info_print), sans lancer SteamCMD : même connexion anonyme aux
    // mêmes serveurs. Protocole pas documenté par Valve : au moindre imprévu, null, et l'appelant passe par SteamCMD.
    static class FicheSteam
    {
        static string Annuaire = "https://api.steampowered.com/ISteamDirectory/GetCMListForConnect/v1/?cellid=0&cmtype=websockets&maxcount=20";
        static string Serveur = "wss://{0}/cmsocket/";   // pas const, comme le délai : l'essai les change
        static int Delai = 5000;
        const int TailleMax = 4 << 20;

        const uint Groupe = 1, Entree = 5514, Entre = 751, Bonjour = 9805, Demande = 8903, Reponse = 8904, Protobuf = 0x80000000;
        const ulong Protocole = 65580, Anonyme = 1UL << 56 | 10UL << 52, Windows10 = 16;

        class Message
        {
            public uint Type;
            public Dictionary<int, object> Entete, Corps;
        }

        // souci : pourquoi il n'y a pas de fiche.
        public static string Lire(string app, out string souci)
        {
            string raison = "Steam ne répond pas";
            using (var fin = new CancellationTokenSource(Delai))
            {
                var jeton = fin.Token;
                // L'attente est bornée ici aussi : une recherche DNS ne s'annule pas.
                var t = Task.Run(async () =>
                {
                    try
                    {
                        foreach (var s in Serveurs())
                        {
                            try { return await Demander(s, app, jeton).ConfigureAwait(false); }
                            catch (Exception ex) { if (!jeton.IsCancellationRequested) raison = ex.GetBaseException().Message; }
                            if (jeton.IsCancellationRequested) break;
                        }
                    }
                    catch (Exception ex) { raison = ex.Message; }
                    return null;
                });
                string fiche = t.Wait(Delai) ? t.Result : null;
                fin.Cancel();   // rien ne doit rester ouvert derrière SteamCMD
                souci = fiche == null ? raison : null;
                return fiche;
            }
        }

        // Du moins chargé au plus chargé. Seulement le port 443, que toutes les box laissent passer.
        static List<string> Serveurs()
        {
            var liste = (object[])Json.Dico(Json.Serialiseur.DeserializeObject(Web.Texte(Annuaire, Delai)) as Dictionary<string, object>, "response")["serverlist"];
            return liste.Select(s => Json.Texte((Dictionary<string, object>)s, "endpoint")).Where(s => s.EndsWith(":443")).Take(3).ToList();
        }

        static async Task<string> Demander(string serveur, string app, CancellationToken fin)
        {
            using (var ws = new ClientWebSocket())
            {
                await ws.ConnectAsync(new Uri(string.Format(Serveur, serveur)), fin).ConfigureAwait(false);
                await Envoyer(ws, Bonjour, new byte[0], Nombre(1, Protocole), fin).ConfigureAwait(false);
                await Envoyer(ws, Entree, Fixe(1, Anonyme), Nombre(1, Protocole).Concat(Octets(6, Encoding.ASCII.GetBytes("english"))).Concat(Nombre(7, Windows10)), fin).ConfigureAwait(false);
                while (true)
                    foreach (var m in Messages(await Recevoir(ws, fin).ConfigureAwait(false)))
                    {
                        if (m.Type == Entre)
                        {
                            if (Val(m.Corps, 1) != 1) throw new Exception("Steam refuse la connexion, code " + Val(m.Corps, 1));
                            await Envoyer(ws, Demande, Fixe(1, Val(m.Entete, 1)).Concat(Nombre(2, Val(m.Entete, 2))).Concat(Fixe(10, 1)),
                                Octets(2, Nombre(1, ulong.Parse(app)).ToArray()).Concat(Nombre(7, 1)), fin).ConfigureAwait(false);
                        }
                        if (m.Type != Reponse) continue;
                        var fiche = m.Corps.ContainsKey(1) ? Champs((byte[])m.Corps[1]) : null;
                        if (fiche == null || !fiche.ContainsKey(5) || Val(fiche, 1).ToString() != app) throw new Exception("fiche absente de la réponse");
                        return Encoding.UTF8.GetString((byte[])fiche[5]);
                    }
            }
        }

        static Task Envoyer(ClientWebSocket ws, uint type, IEnumerable<byte> entete, IEnumerable<byte> corps, CancellationToken fin)
        {
            var e = entete.ToArray();
            var tout = BitConverter.GetBytes(type | Protobuf).Concat(BitConverter.GetBytes(e.Length)).Concat(e).Concat(corps).ToArray();
            return ws.SendAsync(new ArraySegment<byte>(tout), WebSocketMessageType.Binary, true, fin);
        }

        static async Task<byte[]> Recevoir(ClientWebSocket ws, CancellationToken fin)
        {
            var tampon = new byte[16384];
            using (var tout = new MemoryStream())
                while (true)
                {
                    var r = await ws.ReceiveAsync(new ArraySegment<byte>(tampon), fin).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) throw new Exception("Steam a fermé la connexion");
                    tout.Write(tampon, 0, r.Count);
                    if (tout.Length > TailleMax) throw new Exception("réponse trop grosse");
                    if (r.EndOfMessage) return tout.ToArray();
                }
        }

        // Un envoi de Steam peut en grouper plusieurs, compressés ou non.
        static List<Message> Messages(byte[] d)
        {
            var liste = new List<Message>();
            uint type = BitConverter.ToUInt32(d, 0);
            if ((type & Protobuf) == 0) return liste;
            type &= ~Protobuf;
            int entete = BitConverter.ToInt32(d, 4);
            var corps = d.Skip(8 + entete).ToArray();
            if (type != Groupe)
            {
                if (type == Entre || type == Reponse) liste.Add(new Message { Type = type, Entete = Champs(d.Skip(8).Take(entete).ToArray()), Corps = Champs(corps) });
                return liste;
            }
            var g = Champs(corps);
            var dedans = (byte[])g[2];
            if (Val(g, 1) > TailleMax) throw new Exception("réponse trop grosse");
            if (Val(g, 1) > 0)
                using (var z = new GZipStream(new MemoryStream(dedans), CompressionMode.Decompress))
                {
                    var clair = new byte[(int)Val(g, 1)];
                    for (int n = 0, lu; n < clair.Length; n += lu)
                        if ((lu = z.Read(clair, n, clair.Length - n)) == 0) throw new Exception("réponse coupée");
                    dedans = clair;
                }
            for (int i = 0; i < dedans.Length; )
            {
                int n = BitConverter.ToInt32(dedans, i);
                if (n < 8 || n > dedans.Length - i - 4) throw new Exception("réponse illisible");
                liste.AddRange(Messages(dedans.Skip(i + 4).Take(n).ToArray()));
                i += 4 + n;
            }
            return liste;
        }

        // Protobuf : ce que ces messages emploient. Un champ répété garde sa dernière valeur.
        static IEnumerable<byte> Varint(ulong n)
        {
            for (; n > 127; n >>= 7) yield return (byte)(n & 127 | 128);
            yield return (byte)n;
        }

        static IEnumerable<byte> Nombre(int champ, ulong n) { return Varint((ulong)champ << 3).Concat(Varint(n)); }
        static IEnumerable<byte> Fixe(int champ, ulong n) { return Varint((ulong)champ << 3 | 1).Concat(BitConverter.GetBytes(n)); }
        static IEnumerable<byte> Octets(int champ, byte[] o) { return Varint((ulong)champ << 3 | 2).Concat(Varint((ulong)o.Length)).Concat(o); }

        static ulong Val(Dictionary<int, object> champs, int champ)
        {
            object v;
            return champs.TryGetValue(champ, out v) && v is ulong ? (ulong)v : 0;
        }

        static Dictionary<int, object> Champs(byte[] d)
        {
            var champs = new Dictionary<int, object>();
            int i = 0;
            Func<ulong> varint = () =>
            {
                ulong n = 0;
                for (int decale = 0; ; decale += 7)
                {
                    byte o = d[i++];
                    n |= (ulong)(o & 127) << decale;
                    if (o < 128) return n;
                }
            };
            while (i < d.Length)
            {
                ulong cle = varint();
                object v;
                switch (cle & 7)
                {
                    case 0: v = varint(); break;
                    case 1: v = BitConverter.ToUInt64(d, i); i += 8; break;
                    case 5: v = (ulong)BitConverter.ToUInt32(d, i); i += 4; break;
                    case 2:
                        ulong n = varint();
                        if (n > (ulong)(d.Length - i)) throw new Exception("réponse illisible");
                        v = d.Skip(i).Take((int)n).ToArray();
                        i += (int)n;
                        break;
                    default: throw new Exception("réponse illisible");
                }
                champs[(int)(cle >> 3)] = v;
            }
            return champs;
        }
    }
}
