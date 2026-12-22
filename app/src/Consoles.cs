// Joueurs sur console (PS5, Xbox, Switch) : ces consoles ne savent pas taper l'adresse d'un
// serveur. MCXboxBroadcast (extension de Geyser, https://github.com/MCXboxBroadcast/Broadcaster)
// connecte un compte Microsoft propre au serveur et publie une partie Xbox Live : ses amis la
// voient dans l'onglet « Amis » de Minecraft dès que le serveur tourne, quel que soit le PC qui
// héberge. Quand un joueur la rejoint, l'extension relaie sa demande (signalisation NetherNet)
// à la signalisation locale de Geyser (mode « hybrid », 127.0.0.1, port de Java + 1, ou le port
// Bedrock du serveur quand il a une adresse), qui lui répond avec l'adresse où jouer en UDP :
// le jeu passe ensuite par là, comme pour les autres joueurs Bedrock.
//
// L'extension se met en place par l'admin (« Ouvrir aux consoles », même chemin que « Mettre à
// jour les plugins ») ; elle voyage ensuite avec le monde, compte compris (son dossier
// plugins\Geyser-Spigot\extensions\mcxboxbroadcast). Au premier lancement, elle écrit dans le
// journal un code à entrer sur microsoft.com/link : seul l'admin le voit, pour que personne
// ne relie par erreur son propre compte. Le pseudo Xbox du compte part au registre (route
// /dns, champ « console ») pour que tout le monde sache qui ajouter en ami.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SurvieGifi
{
    static class Consoles
    {
        public const string Fichier = @"plugins\Geyser-Spigot\extensions\MCXboxBroadcastExtension.jar";
        const string Config = @"plugins\Geyser-Spigot\extensions\mcxboxbroadcast\config.yml";
        const string Versions = "https://api.github.com/repos/MCXboxBroadcast/Broadcaster/releases/latest";

        // « To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code XXXX to authenticate. »
        public static readonly Regex CodeConnexion = new Regex(@"^To sign in, use a web browser to open the page (https://\S+) and enter the code ([A-Za-z0-9-]{4,16}) to authenticate");
        // Pour cacher le code à qui n'est pas l'admin : volontairement large, sur toute la ligne.
        public static readonly Regex CodeAMasquer = new Regex(@"enter the code \S+ to authenticate");
        // « Successfully authenticated as Pseudo (2535…) with 3/1000 friends »
        public static readonly Regex Connecte = new Regex(@"^Successfully authenticated as (.+?) \(\d+\) with");
        public static readonly Regex Invisible = new Regex(@"'Others can see if you're online' is set to 'Only Me'");
        public static readonly Regex AgeAVerifier = new Regex(@"account requiring age verification");

        public static bool Installee(string dossier)
        {
            return File.Exists(Path.Combine(dossier, Fichier));
        }

        public static int PortSignalisation(int portJava)
        {
            return portJava + 1;
        }

        // Arguments de Java quand l'extension est là : le port de la signalisation locale de Geyser
        // (il ne peut pas partager celui de Java), et le même pour l'extension, qui y relaie les joueurs.
        // Serveur avec une adresse (portBedrock) : la signalisation de Geyser est déjà sur ce port à lui.
        public static string ArgumentsJava(string dossier, int portJava, int portBedrock = 0)
        {
            if (!Installee(dossier)) return "";
            if (portBedrock > 0) return "-Dmcxboxbroadcast.remote.port=" + portBedrock + " ";
            int p = PortSignalisation(portJava);
            return "-DgeyserSignalingPort=" + p + " -Dmcxboxbroadcast.remote.port=" + p + " ";
        }

        // Réglages de l'extension, remis à chaque lancement : les amis restent amis même après des
        // semaines sans jouer (l'extension les retire au bout de 15 jours sinon). Avant son premier
        // lancement, le fichier ne contient que ça ; l'extension le complète elle-même.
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
            object assets;
            if (r.TryGetValue("assets", out assets) && assets is System.Collections.IEnumerable)
                foreach (var o in (System.Collections.IEnumerable)assets)
                {
                    var a = o as Dictionary<string, object>;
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
