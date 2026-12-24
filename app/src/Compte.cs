// Mon compte : la phrase qui laisse un agent IA lire les serveurs du compte (Worker « cloudex-mcp »,
// worker/mcp.js). Créée à la première ouverture, gardée dans app\moi.json, jamais affichée ailleurs. L'appli
// y range les codes de ses serveurs ; tapée à la place d'un code sur un PC réinstallé, elle les ramène tous.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Cloudex
{
    static class Compte
    {
        public static readonly string[] Workers = { "cloudex-serveurs.", "survie-gifi." };   // survie-gifi : anciennes installations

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
                foreach (string nom in Workers)
                    if (u.Host.StartsWith(nom, StringComparison.OrdinalIgnoreCase)) return "https://cloudex-mcp." + u.Host.Substring(nom.Length);
                return null;
            }
        }

        // Identifiant de cette appli pour le compte : tiré de celui du PC, sans le donner (le Worker
        // cloudex-serveurs s'en sert pour savoir qui héberge).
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
        // la raison dans « erreur »). admin : clé de ce cloud, pour un compte créé avant le premier serveur.
        public static ReponseNuage Appeler(string action, Dictionary<string, object> corps, string admin = null)
        {
            var reponse = new ReponseNuage();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Base + "/compte/" + action);
                req.Method = "POST";
                req.UserAgent = "Cloudex/4";
                req.Timeout = req.ReadWriteTimeout = 20000;
                byte[] donnees = Encoding.UTF8.GetBytes(Json.Serialiseur.Serialize(corps));
                req.ContentType = "application/json";
                if (admin != null) req.Headers["X-Admin"] = admin;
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
                using (var flux = rep.GetResponseStream())
                {
                    reponse.Code = (int)rep.StatusCode;
                    reponse.Brut = Nuage.LireTexte(flux, 4 << 20);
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
