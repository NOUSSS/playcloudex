// Rapport de plantage : noté sur ce PC quand Cloudex ou le serveur de jeu plante, montré au lancement suivant, envoyé
// seulement si la personne clique. Reçu par worker/rapports.js, chez l'auteur de Cloudex quel que soit le cloud du groupe.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Cloudex
{
    static class Plantage
    {
        public static string Adresse = "https://rapports.playcloudex.com/";
        const int LignesMax = 100, LigneMax = 600, JournalMax = 24000;

        // Témoin : là tant que Cloudex tourne. Resté au lancement suivant, il s'est arrêté d'un coup.
        static string Temoin { get { return Path.Combine(Chemins.App, "ouvert.json"); } }
        static string Fichier { get { return Path.Combine(Chemins.App, "plantage.json"); } }

        static bool suivi;
        static string jeu;
        public static Func<IEnumerable<string>> Joueurs;   // posée par la fenêtre : ceux qui jouent, à cacher

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        static long Epoque(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        static long Allumage() { return Epoque(DateTime.UtcNow) - (long)GetTickCount64(); }

        // Le PC n'a pas été rallumé depuis : sinon, une coupure de courant passerait pour un plantage.
        public static bool MemeAllumage(long avant, long ici) { return Math.Abs(avant - ici) < 5 * 60000; }

        public static void Ouvrir()
        {
            try
            {
                if (File.Exists(Temoin))
                {
                    var d = Json.Serialiseur.DeserializeObject(File.ReadAllText(Temoin)) as Dictionary<string, object>;
                    File.Delete(Temoin);
                    if (d != null && !File.Exists(Fichier) && MemeAllumage(Json.Nombre(d, "allumage"), Allumage()))
                    {
                        jeu = Json.Texte(d, "jeu");
                        Noter("appli", Json.Nombre(d, "version"));
                        jeu = null;
                    }
                }
                suivi = true;
                EcrireTemoin();
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Suivi des plantages pas lancé : " + ex.Message); }
        }

        static void EcrireTemoin()
        {
            if (!suivi) return;
            try { Json.Ecrire(Temoin, new Dictionary<string, object> { { "allumage", Allumage() }, { "jeu", jeu }, { "version", MajAppli.VersionLocale() } }); }
            catch (Exception ex) { Program.JournalFichier("[Appli] Suivi des plantages pas à jour : " + ex.Message); }
        }

        // Le jeu qui tourne sur ce PC, null sinon.
        public static void Jeu(string nom) { jeu = nom; EcrireTemoin(); }

        public static void Fermer()
        {
            if (!suivi) return;
            suivi = false;
            try { File.Delete(Temoin); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Appli() { if (suivi) Noter("appli", MajAppli.VersionLocale()); }

        // Un « /stop » tapé en jeu finit avec le code 0, comme certains plantages de Minecraft, qui laissent alors un rapport.
        // 0x40010004 et 0xC000013A : Windows l'a fermé avec la session.
        public static bool EstUn(int code, string dossier, DateTime depuis)
        {
            if (code == 0x40010004 || code == unchecked((int)0xC000013A)) return false;
            if (code != 0) return true;
            try { return new DirectoryInfo(Path.Combine(dossier, "crash-reports")).GetFiles("*.txt").Any(f => f.LastWriteTimeUtc >= depuis); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void Serveur(string[] presents) { if (suivi) Noter("serveur", MajAppli.VersionLocale(), presents); }

        // Appelé pendant un plantage : le moins possible ici, le tri se fait au lancement suivant.
        static void Noter(string quoi, long version, string[] noms = null)
        {
            try
            {
                try { if (noms == null && Joueurs != null) noms = Joueurs().ToArray(); }
                catch (InvalidOperationException) { }   // liste changée pendant la lecture
                Json.Ecrire(Fichier, new Dictionary<string, object>
                {
                    { "quoi", quoi }, { "quand", Epoque(DateTime.UtcNow) }, { "version", version }, { "jeu", jeu }, { "noms", noms ?? new string[0] }, { "lignes", FinDuJournal(Chemins.JournalAppli) }
                });
            }
            catch (Exception ex) { Program.JournalFichier("[Appli] Plantage pas noté : " + ex.Message); }
        }

        static string[] FinDuJournal(string chemin)
        {
            if (!File.Exists(chemin)) return new string[0];
            using (var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool coupe = f.Length > 65536;
                if (coupe) f.Seek(-65536, SeekOrigin.End);
                using (var l = new StreamReader(f, Encoding.UTF8))
                {
                    var lignes = l.ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')).Skip(coupe ? 1 : 0).Where(x => x.Trim() != "").ToArray();
                    return lignes.Skip(Math.Max(0, lignes.Length - LignesMax)).ToArray();
                }
            }
        }

        public static bool Attend { get { return File.Exists(Fichier); } }

        // Le rapport tel qu'il partira, et rien d'autre. null : illisible, il est jeté.
        public static Dictionary<string, object> Lire(IEnumerable<string> noms)
        {
            try
            {
                var d = Json.Serialiseur.DeserializeObject(File.ReadAllText(Fichier, Encoding.UTF8)) as Dictionary<string, object>;
                var lignes = ((object[])d["lignes"]).Cast<string>().ToList();
                var tri = new Tri(noms.Concat(((object[])d["noms"]).Cast<string>()), lignes);
                var texte = new StringBuilder();
                foreach (var l in lignes.Select(x => tri.Ligne(x)).Select(x => x.Length > LigneMax ? x.Substring(0, LigneMax) + "…" : x)) texte.Append(l).Append('\n');
                string journal = texte.ToString();
                if (journal.Length > JournalMax) journal = journal.Substring(journal.IndexOf('\n', journal.Length - JournalMax) + 1);
                return new Dictionary<string, object>
                {
                    { "quoi", Json.Texte(d, "quoi") == "serveur" ? "serveur" : "appli" }, { "quand", Json.Nombre(d, "quand") }, { "version", Json.Nombre(d, "version") },
                    { "windows", Windows() }, { "jeu", Json.Texte(d, "jeu") ?? "" }, { "journal", journal }
                };
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] Rapport de plantage illisible : " + ex.Message);
                Oublier(null);
                return null;
            }
        }

        // montre : le rapport auquel on vient de répondre. Un plantage arrivé pendant qu'il était affiché reste à montrer.
        public static void Oublier(Dictionary<string, object> montre)
        {
            try
            {
                if (montre != null && Json.Nombre(Json.Serialiseur.DeserializeObject(File.ReadAllText(Fichier, Encoding.UTF8)) as Dictionary<string, object>, "quand") != Json.Nombre(montre, "quand")) return;
                File.Delete(Fichier);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Envoyer(Dictionary<string, object> rapport)
        {
            var req = (HttpWebRequest)WebRequest.Create(Adresse);
            req.Method = "POST";
            req.UserAgent = "Cloudex/4";
            req.Timeout = req.ReadWriteTimeout = 15000;
            req.AllowAutoRedirect = false;
            req.ContentType = "application/json";
            byte[] corps = Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(rapport));
            req.ContentLength = corps.Length;
            using (var flux = req.GetRequestStream()) flux.Write(corps, 0, corps.Length);
            using (var rep = (HttpWebResponse)req.GetResponse())
                if (rep.StatusCode != HttpStatusCode.OK) throw new WebException("réponse " + (int)rep.StatusCode);
        }

        // Environment.OSVersion répond Windows 8 à un exe sans manifeste.
        static string Windows()
        {
            try
            {
                using (var c = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (c == null) return "";
                    int build;
                    int.TryParse(c.GetValue("CurrentBuild") as string, out build);
                    return ("Windows " + (build >= 22000 ? "11" : "10") + " " + c.GetValue("DisplayVersion") + " (" + build + "." + c.GetValue("UBR") + ")").Replace("  ", " ");
                }
            }
            catch (Exception) { return ""; }
        }

        // Cache tout ce que Cloudex n'a pas écrit lui-même : un mot ne reste que s'il est dans les textes du programme ou dans
        // les messages d'erreur de Windows et de .NET. Un pseudo, un nom de serveur ou un code y est donc caché sans être connu.
        public class Tri
        {
            const string Cache = "***";
            static readonly Regex Mot = new Regex(@"[\p{L}\p{M}\p{N}_]+", RegexOptions.Compiled);
            static readonly Regex Pile = new Regex(@"^\s+(?:à|at|in|dans|bei|en|w)\s+(?:[\w.`+<>\[\],|$-]+)\s*\(.*?\)");
            static readonly Regex Type = new Regex(@"\b(?:System|Microsoft|Cloudex)(?:\.[A-Z][\w`+]*)+");
            static readonly Regex Secret = new Regex(@"(?<=\\(?:Users|serveurs|groupes)\\)[^\\'""]+|\b[a-z][a-z0-9+.-]*://\S+|\S+@\S+|\b\d{1,3}(?:\.\d{1,3}){3}\b|(?<![\w:])(?:[0-9a-f]{0,4}:){3,7}[0-9a-f]{0,4}(?![\w:])|\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f-]{12,}\b|\b[0-9A-Z]{4}(?:-[0-9A-Z]{4})+\b|\d{11,}",
                RegexOptions.IgnoreCase);
            static readonly Regex Heures = new Regex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d ");
            static readonly Regex Hote = new Regex(@"(?<![\w.-])[\w-]+(?:\.[\w-]+)*\.(\p{L}{2,})(?![\w.-]*\w)");
            static readonly string[] Extensions = { "jar", "json", "txt", "exe", "dll", "yml", "properties", "zip", "dat", "mca", "log", "sav", "toml", "html", "js", "ini", "tmp" };
            // Ce que le journal dit de quelqu'un : son nom est alors caché partout, même s'il est aussi un mot courant.
            static readonly Regex Personne = new Regex(@"\[(?:Appli|Palworld)\] (.{1,40}?) (?:a rejoint|a quitté|arrive pour|joue sans|est refusé|peut entrer|est retiré|se connecte|prend la main|ne prend plus|n'a pas fini|change les réglages|a repris le personnage)\b");
            static readonly Regex Guillemets = new Regex("«[\\s\u00a0]*([^»]*?)[\\s\u00a0]*»");

            readonly HashSet<string> mots;
            readonly string textes;
            readonly Regex connus;

            public Tri(IEnumerable<string> noms, IEnumerable<string> lignes)
            {
                var litteraux = Litteraux(typeof(Plantage).Module);
                textes = string.Join("\n", litteraux);
                mots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // Une chaîne sans aucun mot en minuscules est souvent un nom : pseudos et serveurs inventés de l'aperçu.
                foreach (string t in litteraux.Where(t => Regex.IsMatch(t, @"(?<![\p{L}\p{N}_])\p{Ll}[\p{L}_]*(?![\p{L}\p{N}_])")).Concat(Messages())) foreach (Match m in Mot.Matches(t)) mots.Add(m.Value);
                var tous = noms.Concat(lignes.Select(l => Personne.Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value))
                    .Where(n => n != null).Select(n => n.Trim()).Where(n => n.Length >= 2).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Select(Regex.Escape).ToArray();
                connus = tous.Length == 0 ? null : new Regex(@"(?<![\p{L}\p{N}_])(?:" + string.Join("|", tous) + @")(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase);
            }

            public string Ligne(string ligne)
            {
                var pile = Pile.Match(ligne);
                if (pile.Success) return pile.Value;
                var h = Heures.Match(ligne);
                string reste = ligne.Substring(h.Length);
                if (reste.StartsWith("> ")) return h.Value + "> " + Cache;   // commande tapée
                reste = Guillemets.Replace(reste, m => m.Groups[1].Value.Length > 0 && textes.Contains(m.Value) ? m.Value : "« " + Cache + " »");
                reste = Secret.Replace(reste, Cache);
                if (connus != null) reste = connus.Replace(reste, Cache);
                var gardes = new List<string>();
                reste = Type.Replace(reste, m => { gardes.Add(m.Value); return "\u0001"; });
                reste = Hote.Replace(reste, m => Extensions.Contains(m.Groups[1].Value.ToLowerInvariant()) || textes.Contains(m.Value) ? m.Value : Cache);
                reste = Mot.Replace(reste, m => Regex.IsMatch(m.Value, "^(?:[0-9]+|0x[0-9A-Fa-f]{1,8})$") || mots.Contains(m.Value) ? m.Value : Cache);
                int i = 0;
                reste = Regex.Replace(reste, "\u0001", m => i < gardes.Count ? gardes[i++] : "");
                return h.Value + Regex.Replace(reste, @"\*\*\*(?:[ ._-]?\*\*\*)+", Cache);
            }

            // Toutes les chaînes écrites dans le code du programme (tas #US de l'exe).
            static List<string> Litteraux(Module module)
            {
                var l = new List<string>();
                try
                {
                    for (int ou = 1; ou < 0xffffff; )
                    {
                        string s = module.ResolveString(0x70000000 | ou);
                        l.Add(s);
                        int octets = s.Length * 2 + 1;
                        ou += octets + (octets < 0x80 ? 1 : octets < 0x4000 ? 2 : 4);
                    }
                }
                catch (ArgumentException) { }   // fin du tas
                return l;
            }

            // Messages d'erreur de .NET et de Windows, dans la langue de ce PC.
            static List<string> Messages()
            {
                var l = new List<string>();
                foreach (var a in new[] { typeof(object).Assembly, typeof(Uri).Assembly, typeof(System.Windows.Forms.Form).Assembly })
                    try
                    {
                        if (!a.GetManifestResourceNames().Contains(a.GetName().Name + ".resources")) continue;   // mscorlib sans les siens : .NET fermerait l'appli
                        using (var r = new ResourceManager(a.GetName().Name, a).GetResourceSet(CultureInfo.CurrentUICulture, true, true))
                            foreach (System.Collections.DictionaryEntry e in r) if (e.Value is string) l.Add((string)e.Value);
                    }
                    catch (MissingManifestResourceException) { }
                    catch (MissingSatelliteAssemblyException) { }
                foreach (int code in Enumerable.Range(1, 1500).Concat(Enumerable.Range(10004, 110)).Concat(Enumerable.Range(11001, 31))) l.Add(new Win32Exception(code).Message);
                return l;
            }
        }
    }

    partial class FenetrePrincipale
    {
        Dictionary<string, object> rapport;   // montré, en attente d'une réponse
        bool rapportParti;
        DateTime debutServeur;

        // Pas quand un lien ou une mise à jour a une suite à donner : au lancement d'après.
        async Task PreparerRapport()
        {
            if (apercu || options.Test || rangee || rangerApresLien || options.Ecran != null || options.Lien != null || DateTime.Now < hebergerAvant || !Plantage.Attend) return;
            var noms = NomsACacher();
            rapport = await Task.Run(() => Plantage.Lire(noms));
        }

        List<string> NomsACacher()
        {
            var noms = new List<string> { Environment.UserName, Environment.MachineName, moi.Pseudo, moi.PseudoPalworld, moi.Pc, moi.Phrase, Instance.Domaine, Instance.Site };
            foreach (var s in MesServeurs.Liste)
            {
                noms.AddRange(new[] { s.Nom, s.Id, s.Code });
                foreach (var f in new[] { "usercache.json", "whitelist.json", "ops.json", "banned-players.json" })
                    try
                    {
                        string chemin = Path.Combine(Chemins.Serveurs, s.Id, f);
                        if (!File.Exists(chemin)) continue;
                        foreach (Match m in Regex.Matches(File.ReadAllText(chemin), "\"name\"\\s*:\\s*\"([^\"]+)\"")) noms.Add(m.Groups[1].Value);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
            }
            return noms;
        }

        void MontrerRapport()
        {
            if (rapport != null) Poster(new Dictionary<string, object> { { "type", "rapport" }, { "rapport", rapport } });
        }

        async void RepondreRapport(bool oui)
        {
            var r = rapport;
            if (r == null || rapportParti) return;
            rapportParti = true;
            try
            {
                if (oui)
                {
                    await Task.Run(() => Plantage.Envoyer(r));
                    Program.JournalFichier("[Appli] Rapport de plantage envoyé.");
                    Plantage.Oublier(r);   // avant l'attente : fermée tout de suite, l'appli le proposerait de nouveau
                    Poster(new Dictionary<string, object> { { "type", "rapport" }, { "envoye", true } });
                    await Task.Delay(1200);
                }
                else Plantage.Oublier(r);
                rapport = null;
                if (IsDisposed || vue == null || surSite) return;
                if (!SiteVoulu || lienEnAttente != null) { Poster(new Dictionary<string, object> { { "type", "rapport" }, { "fini", true } }); return; }
                numeroVue++;
                await ChargerVue();
            }
            catch (Exception ex)
            {
                Program.JournalFichier("[Appli] Rapport de plantage pas envoyé : " + ex.Message);
                Poster(new Dictionary<string, object> { { "type", "rapport" }, { "rate", true } });
            }
            finally { rapportParti = false; }
        }

        string JeuPourRapport()
        {
            string version = EstPalworld ? null : PreGeneration.VersionPaper(Ici.Dossier);
            return EstPalworld ? "Palworld" : EstPvp ? "Minecraft PvP" : "Minecraft" + (version == null ? "" : " " + version);
        }
    }
}
