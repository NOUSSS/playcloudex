// Mon compte : la phrase qui laisse un agent IA lire les serveurs du compte (Worker « cloudex-mcp »,
// worker/mcp.js). Créée à la première ouverture, gardée dans app\moi.json, jamais affichée ailleurs. L'appli
// y range les codes de ses serveurs ; tapée à la place d'un code sur un PC réinstallé, elle les ramène tous. Sur le même PC, pas besoin de la taper (BoitePc).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Cloudex
{
    class CompteDeGroupe
    {
        public string Url, Phrase;
        public bool ChezMoi;
    }

    static class Compte
    {
        public static readonly string[] Workers = { "cloudex-serveurs.", "survie-gifi." };   // survie-gifi : anciennes installations

        // cloudex-mcp est déployé à côté de cloudex-serveurs : cloudex-serveurs.<compte>.workers.dev donne
        // cloudex-mcp.<compte>.workers.dev ; installation guidée (worker/installation.json) : cloudex-agents
        // à côté de cloudex. null pour une autre adresse (pas de Mon compte).
        public static string Base { get { return BaseDe(Connexion.Url); } }

        static string BaseDe(string url)
        {
            Uri u;
            string installation = Connexion.InstallationDe(url);
            if (installation != null) return "https://cloudex-agents." + installation + ".workers.dev";
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return null;
            foreach (string nom in Workers)
                if (u.Host.StartsWith(nom, StringComparison.OrdinalIgnoreCase)) return "https://cloudex-mcp." + u.Host.Substring(nom.Length);
            return null;
        }

        // L'adresse MCP de tous les Cloudex (worker/commun.js) : ce PC lui dit quels comptes sont à la même personne, pour qu'un agent y
        // lise tous ses serveurs. Chaque phrase ne va qu'à son cloud, qui rend un jeton en lecture seule. Seule la phrase
        // d'un cloud à elle (ChezMoi) ouvrira aussi les autres. Rend ce qui a raté, ou null.
        public static string Commune = "https://mcp.playcloudex.com";
        public static string Relier(string appli, List<CompteDeGroupe> comptes)
        {
            var jetons = new List<object>();
            string rate = null;
            foreach (var c in comptes)
            {
                string cloud = BaseDe(c.Url);
                if (cloud == null) continue;
                var r = Envoyer(cloud + "/compte/commun", new Dictionary<string, object> { { "phrase", c.Phrase } });
                // Cloud pas à jour, ou hors de l'adresse commune : les autres se relient sans lui.
                if (r.Ok && Json.Texte(r.Donnees, "chez") != null) jetons.Add(new Dictionary<string, object> { { "chez", Json.Texte(r.Donnees, "chez") }, { "jeton", Json.Texte(r.Donnees, "jeton") }, { "racine", c.ChezMoi } });
                else if (r.Code == 0 || r.Code >= 429)
                {
                    rate = Json.Texte(r.Donnees, "erreur");
                    jetons.Add(new Dictionary<string, object> { { "chez", Connexion.InstallationDe(c.Url) ?? "playcloudex.com" } });   // son lien d'avant reste
                }
            }
            var fin = Envoyer(Commune + "/ranger", new Dictionary<string, object> { { "appli", appli }, { "comptes", jetons.ToArray() } });
            return fin.Ok ? rate : Json.Texte(fin.Donnees, "erreur");
        }

        // Identifiant de cette appli pour le compte : tiré de celui du PC, sans le donner (le Worker
        // cloudex-serveurs s'en sert pour savoir qui héberge).
        public static string Appli(Moi moi)
        {
            return Nuage.Sha("mcp:" + moi.Machine).Substring(0, 32);
        }

        // Codes des serveurs de cette appli : le compte lit ceux dont le code est toujours le bon.
        public static object[] Codes()
        {
            return MesServeurs.Liste.Where(s => !string.IsNullOrEmpty(s.Code)).Select(s => (object)s.Code).Distinct().ToArray();
        }

        // Cette session Windows, pour ce cloud seulement : le même après une réinstallation de Cloudex, un autre après celle de Windows. Le cloud
        // reçoit l'identifiant et la phrase chiffrée, jamais de quoi la lire. null : Windows ne dit pas le sien.
        static byte[] SecretPc(string usage)
        {
            string guid = null, qui = null;
            try { using (var w = System.Security.Principal.WindowsIdentity.GetCurrent()) qui = w.User == null ? null : w.User.Value; }
            catch (Exception) { }   // sans elle, ce PC n'est pas reconnu, et rien d'autre ne change
            try { guid = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string; }
            catch (System.Security.SecurityException) { }
            catch (System.IO.IOException) { }
            if (string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(qui) || Base == null) return null;
            using (var h = new HMACSHA256(Encoding.UTF8.GetBytes("cloudex-pc|" + guid.ToLowerInvariant() + "|" + qui))) return h.ComputeHash(Encoding.UTF8.GetBytes(usage + "|" + Base));
        }

        public static string IdPc() { var s = SecretPc("id"); return s == null ? null : BitConverter.ToString(s).Replace("-", "").ToLowerInvariant(); }

        // Le champ « pc » d'une synchro.
        public static Dictionary<string, object> BoitePc(string phrase)
        {
            byte[] cle = SecretPc("cle");
            if (cle == null || !EstPhrase(phrase)) return null;
            using (var aes = Aes.Create())
            {
                aes.Key = cle;
                byte[] clair = Encoding.UTF8.GetBytes(phrase);
                using (var c = aes.CreateEncryptor())
                    return new Dictionary<string, object> { { "id", IdPc() }, { "boite", Convert.ToBase64String(aes.IV.Concat(c.TransformFinalBlock(clair, 0, clair.Length)).ToArray()) } };
            }
        }

        // La phrase d'une boîte de ce PC, ou null.
        public static string OuvrirBoite(string boite)
        {
            byte[] cle = SecretPc("cle");
            if (cle == null || boite == null) return null;
            try
            {
                byte[] b = Convert.FromBase64String(boite);
                if (b.Length < 32) return null;
                using (var aes = Aes.Create())
                {
                    aes.Key = cle;
                    aes.IV = b.Take(16).ToArray();
                    using (var c = aes.CreateDecryptor())
                    {
                        string phrase = Encoding.UTF8.GetString(c.TransformFinalBlock(b, 16, b.Length - 16));
                        return EstPhrase(phrase) ? phrase : null;
                    }
                }
            }
            catch (FormatException) { return null; }
            catch (CryptographicException) { return null; }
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
            return Envoyer(Base + "/compte/" + action, corps, admin);
        }

        static ReponseNuage Envoyer(string url, Dictionary<string, object> corps, string admin = null)
        {
            var reponse = new ReponseNuage();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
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
