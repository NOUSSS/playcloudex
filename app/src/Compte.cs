// Mon compte : la phrase de compte du MCP de Cloudex (Worker « cloudex-mcp », app/src/worker/mcp.js).
// Un agent IA (Claude, ChatGPT, Cursor…) relié par cette phrase lit, sans rien y changer, les
// serveurs de toutes les applis du compte. L'appli crée la phrase à la première ouverture de
// Mon compte, la garde dans app\moi.json (jamais affichée ailleurs que dans Mon compte) et y range
// d'elle-même les codes de ses serveurs (synchro au lancement et à chaque serveur ajouté). Sur un PC
// réinstallé, la phrase tapée à la place d'un code ramène tous les serveurs du compte.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SurvieGifi
{
    static class Compte
    {
        // cloudex-mcp est déployé à côté de cloudex-serveurs : cloudex-serveurs.<compte>.workers.dev donne
        // cloudex-mcp.<compte>.workers.dev ; installation guidée (worker/installation.json) : cloudex-agents
        // à côté de cloudex. null pour une autre adresse (pas de Mon compte).
        public static string Base
        {
            get
            {
                Uri u;
                if (Connexion.Installation != null) return "https://cloudex-agents." + Connexion.Installation + ".workers.dev";
                if (!Connexion.Prete || !Uri.TryCreate(Connexion.Url, UriKind.Absolute, out u)) return null;
                if (u.Scheme != "https") return null;
                foreach (string nom in new[] { "cloudex-serveurs.", "survie-gifi." })   // survie-gifi : installations d'avant le 24/12/2026
                    if (u.Host.StartsWith(nom, StringComparison.OrdinalIgnoreCase)) return "https://cloudex-mcp." + u.Host.Substring(nom.Length);
                return null;
            }
        }

        // Identifiant de cette appli pour le compte : tiré de celui du PC, sans le donner (le Worker
        // survie-gifi s'en sert pour savoir qui héberge).
        public static string Appli(Moi moi)
        {
            using (var sha = SHA256.Create())
                return Nuage.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes("mcp:" + moi.Machine))).Substring(0, 32);
        }

        // Codes des serveurs de cette appli : le compte lit ceux dont le code est toujours le bon.
        public static object[] Codes()
        {
            return MesServeurs.Liste.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s => (object)s.Code).Distinct().ToArray();
        }

        // Une phrase de compte (4 mots, jamais de chiffre) plutôt qu'un code d'accès (3 groupes de 4).
        public static bool EstPhrase(string texte)
        {
            return !(texte ?? "").Any(char.IsDigit) && Regex.Matches(texte ?? "", @"\p{L}+").Count == 4;
        }

        // POST /compte/<action> : la réponse JSON, quel que soit son code (Code 0 : cloud injoignable,
        // la raison dans « erreur »).
        public static ReponseNuage Appeler(string action, Dictionary<string, object> corps)
        {
            var reponse = new ReponseNuage();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Base + "/compte/" + action);
                req.Method = "POST";
                req.UserAgent = "survie-gifi-appli/4";
                req.Timeout = req.ReadWriteTimeout = 20000;
                byte[] donnees = Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(corps));
                req.ContentType = "application/json";
                req.ContentLength = donnees.Length;
                using (var flux = req.GetRequestStream()) flux.Write(donnees, 0, donnees.Length);
                HttpWebResponse rep;
                try { rep = (HttpWebResponse)req.GetResponse(); }
                catch (WebException ex)
                {
                    if (ex.Response == null) throw;
                    rep = (HttpWebResponse)ex.Response;
                }
                using (rep)
                using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
                {
                    reponse.Code = (int)rep.StatusCode;
                    reponse.Brut = lecteur.ReadToEnd();
                }
                try { reponse.Donnees = Json.Serialiseur.DeserializeObject(reponse.Brut) as Dictionary<string, object>; }
                catch { }
            }
            catch (Exception ex)
            {
                reponse.Code = 0;
                reponse.Donnees = new Dictionary<string, object> { { "erreur", "Impossible de joindre Cloudex : " + ex.Message } };
            }
            if (reponse.Donnees == null)
                reponse.Donnees = new Dictionary<string, object> { { "erreur", "Cloudex répond une erreur " + reponse.Code + "." } };
            if (!reponse.Ok && Json.Texte(reponse.Donnees, "erreur") == null)
                reponse.Donnees["erreur"] = "Cloudex répond une erreur " + reponse.Code + ".";
            return reponse;
        }
    }
}
