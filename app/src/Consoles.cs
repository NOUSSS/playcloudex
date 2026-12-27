// Joueurs sur console : elles ne savent pas taper une adresse. MCXboxBroadcast (extension de Geyser,
// https://github.com/MCXboxBroadcast/Broadcaster) publie une partie Xbox Live avec un compte Microsoft propre
// au serveur, que ses amis voient dans l'onglet « Amis ». Elle relaie leur demande à la signalisation de
// Geyser, puis le jeu passe comme pour les autres joueurs Bedrock.
//
// Mise en place par l'admin (« Ouvrir aux consoles »), elle voyage avec le monde, compte compris. Au premier
// lancement, elle écrit dans le journal un code à entrer sur microsoft.com/link : seul l'admin le voit, pour
// que personne ne relie son propre compte. Le pseudo Xbox part au registre (route /dns, champ « console »).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cloudex
{
    static class Consoles
    {
        public const string Fichier = @"plugins\Geyser-Spigot\extensions\MCXboxBroadcastExtension.jar";
        const string Dossier = @"plugins\Geyser-Spigot\extensions\mcxboxbroadcast\";
        const string Config = Dossier + "config.yml";
        // Annulé pendant que le serveur tourne : son fichier est pris, il part à l'arrêt, sinon au prochain lancement.
        public const string Annule = Dossier + "annule.txt";
        const string Versions = "https://api.github.com/repos/MCXboxBroadcast/Broadcaster/releases/latest";

        // « To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code XXXX to authenticate. »
        public static readonly Regex CodeConnexion = new Regex(@"^To sign in, use a web browser to open the page (https://\S+) and enter the code ([A-Za-z0-9-]{4,16}) to authenticate");
        // Pour cacher le code à qui n'est pas l'admin : volontairement large, sur toute la ligne.
        public static readonly Regex CodeAMasquer = new Regex(@"enter the code \S+ to authenticate");
        // « Successfully authenticated as Pseudo (2535…) with 3/1000 friends »
        public static readonly Regex Connecte = new Regex(@"^Successfully authenticated as (.+?) \(\d+\) with");
        public static readonly Regex Invisible = new Regex(@"^The privacy setting 'Others can see if you're online' is set to 'Only Me'");
        public static readonly Regex AgeAVerifier = new Regex(@"^Authentication failed due to the account requiring age verification");

        // L'en-tête d'une ligne de l'extension porte son étiquette.
        public static bool Dit(string enTete) { return enTete.Contains("[mcxboxbroadcast] "); }

        public static bool Installee(string dossier)
        {
            return File.Exists(Path.Combine(dossier, Fichier)) && !File.Exists(Path.Combine(dossier, Annule));
        }

        public static bool Installee(Func<string, string> empreinte)
        {
            return empreinte(Fichier) != null && empreinte(Annule) == null;
        }

        // Tout ce que l'extension a mis dans le monde, parmi ces chemins du cloud.
        public static List<string> Traces(IEnumerable<string> chemins)
        {
            string jar = Fichier.Replace('\\', '/'), dossier = Dossier.Replace('\\', '/');
            return chemins.Where(c => c.Equals(jar, StringComparison.OrdinalIgnoreCase) || c.StartsWith(dossier, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public static void Annuler(string dossier)
        {
            string f = Path.Combine(dossier, Annule);
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, "Ouverture aux consoles annulée.\n");
        }

        // Serveur éteint. Vrai si une annulation attendait. La marque part en dernier : un fichier encore pris sera retenté.
        public static bool FinirAnnulation(string dossier)
        {
            string marque = Path.Combine(dossier, Annule);
            if (!File.Exists(marque)) return false;
            File.Delete(Path.Combine(dossier, Fichier));
            foreach (string f in Directory.GetFiles(Path.Combine(dossier, Dossier), "*", SearchOption.AllDirectories))
                if (!f.Equals(marque, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
            Directory.Delete(Path.Combine(dossier, Dossier), true);
            return true;
        }

        public static int PortSignalisation(int portJava)
        {
            return portJava + 1;
        }

        // Port de la signalisation de Geyser, qui ne peut pas partager celui de Java, donné aussi à
        // l'extension. Avec une adresse (portBedrock), elle est déjà sur ce port.
        public static string ArgumentsJava(string dossier, int portJava, int portBedrock = 0)
        {
            if (!Installee(dossier)) return "";
            if (portBedrock > 0) return "-Dmcxboxbroadcast.remote.port=" + portBedrock + " ";
            int p = PortSignalisation(portJava);
            return "-DgeyserSignalingPort=" + p + " -Dmcxboxbroadcast.remote.port=" + p + " ";
        }

        // Remis à chaque lancement : sinon l'extension retire les amis qui n'ont pas joué depuis 15 jours.
        // Elle complète le reste du fichier elle-même.
        public static void Regler(string dossier)
        {
            if (!Installee(dossier)) return;
            string f = Path.Combine(dossier, Config);
            if (!File.Exists(f))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, "friend-sync:\n  expiry:\n    enabled: false\n", new UTF8Encoding(false));
                return;
            }
            string avant = File.ReadAllText(f, Encoding.UTF8);
            var y = new ConfigYaml(avant);
            y.Regler("friend-sync/expiry/enabled", "false");
            y.Regler("friend-sync/auto-friend", "true");
            string apres = y.Texte();
            if (apres != avant) File.WriteAllText(f, apres, new UTF8Encoding(false));
        }

        // Dernière version publiée sur GitHub, avec l'empreinte que GitHub donne (« sha256:… »).
        public static Plugins.AFaire Derniere()
        {
            var r = Web.LireJson(Versions);
            string version = Json.Texte(r, "tag_name");
            foreach (var a in Json.Dicos(r, "assets"))
            {
                if (Json.Texte(a, "name") != "MCXboxBroadcastExtension.jar") continue;
                string empreinte = Json.Texte(a, "digest") ?? "";
                if (!empreinte.StartsWith("sha256:")) break;
                return new Plugins.AFaire
                {
                    Nom = "MCXboxBroadcast " + version,
                    Url = Json.Texte(a, "browser_download_url"),
                    Sha256 = empreinte.Substring(7),
                    Fichier = Fichier
                };
            }
            throw new Exception("pas d'extension MCXboxBroadcast dans la version " + version + " sur GitHub");
        }
    }
}
