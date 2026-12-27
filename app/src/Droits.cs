// Permissions d'un serveur (DROITS, dans worker/cloudex-serveurs.js) : ce que le compte de ce PC peut y faire. Le Worker les
// donne avec l'état et refuse lui-même ce qui passe par lui ; la console et le code d'accès ne se vérifient qu'ici.
// L'admin les change depuis le site (droitsLire, droitsChanger).

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    partial class FenetrePrincipale
    {
        // Les noms, et ce que peut chacun tant que le Worker n'a rien dit (cloud d'avant les permissions).
        static readonly Dictionary<string, bool> DroitsOffice = new Dictionary<string, bool>
        {
            { "heberger", true }, { "reglages", true }, { "sauvegardes", true }, { "joueurs", true }, { "console", true }, { "mods", false }, { "inviter", false }
        };
        // Vérifié avant tout ordre du site (ExecuterOrdre), sur le serveur visé. « inviter » le fait lui-même : il ne l'affiche pas.
        static readonly Dictionary<string, string> DroitsDesOrdres = new Dictionary<string, string>
        {
            { "heberger", "heberger" }, { "prendre", "heberger" }, { "commande", "console" }, { "reglagesChanger", "reglages" }, { "bedrock", "reglages" }, { "retours", "reglages" },
            { "sauvegardeRevenir", "sauvegardes" }, { "modsChanger", "mods" }, { "modpackChanger", "mods" }, { "logicielChanger", "mods" }, { "joueurGerer", "joueurs" }, { "memeJoueur", "joueurs" }
        };
        readonly Dictionary<string, Dictionary<string, object>> droitsServeurs = new Dictionary<string, Dictionary<string, object>>();

        void RetenirDroits(string id, Dictionary<string, object> reponse)
        {
            var d = Json.Dico(reponse, "droits");
            if (id != null && d != null) droitsServeurs[id] = d;
        }

        bool PeutSur(string id, string droit)
        {
            if (EstAdmin) return true;
            Dictionary<string, object> d;
            object v;
            if (id != null && droitsServeurs.TryGetValue(id, out d) && d.TryGetValue(droit, out v) && v is bool) return (bool)v;
            return DroitsOffice[droit];
        }

        bool Peut(string droit) { return PeutSur(actuel == null ? null : actuel.Id, droit); }

        Dictionary<string, object> MesDroits() { return DroitsOffice.Keys.ToDictionary(k => k, k => (object)Peut(k)); }

        // Bout de phrase, comme les autres erreurs de l'appli (Refuser en fait une phrase pour le site).
        static string SansDroit(string droit)
        {
            switch (droit)
            {
                case "heberger": return "tu n'as pas la permission d'héberger ce serveur";
                case "reglages": return "tu n'as pas la permission de changer les réglages de ce serveur";
                case "sauvegardes": return "tu n'as pas la permission de revenir à une sauvegarde de ce serveur";
                case "joueurs": return "tu n'as pas la permission de gérer les joueurs de ce serveur";
                case "console": return "tu n'as pas la permission d'utiliser la console de ce serveur";
                case "mods": return "tu n'as pas la permission de changer les mods de ce serveur";
                case "inviter": return "tu n'as pas la permission d'inviter sur ce serveur";
                default: return "tu n'as pas la permission de faire ça sur ce serveur";
            }
        }

        void ExigerDroit(string droit) { if (!Peut(droit)) throw new OrdreRefuse(Interdit(droit), "droit"); }

        static string Interdit(string droit) { return Phrase(SansDroit(droit)) + " Demande-la à l'admin."; }

        static string Phrase(string bout) { return char.ToUpper(bout[0]) + bout.Substring(1) + "."; }

        // Sans « console » : seulement ce que Cloudex dit lui-même, jamais les lignes du serveur ni les commandes tapées.
        IEnumerable<string> LignesPermises(IEnumerable<string> lignes)
        {
            return Peut("console") ? lignes : lignes.Where(l => l.StartsWith("[Appli]"));
        }

        void OrdresDroits()
        {
            ordres["droitsLire"] = a => AppelerDroits(null);
            ordres["droitsChanger"] = a =>
            {
                string qui = Json.Texte(a, "qui") ?? "";
                if (!Regex.IsMatch(qui, "^(tous|[0-9a-f]{32})$")) throw new OrdreRefuse("Cette personne n'est plus dans la liste.");
                var corps = new Dictionary<string, object> { { "id", actuel.Id }, { "qui", qui } };
                if (a.ContainsKey("admin")) corps["admin"] = false; else corps["droits"] = Json.Dico(a, "droits");
                return AppelerDroits(corps);
            };
            ordresSi["droitsLire"] = ordresSi["droitsChanger"] = () => EstAdmin;
        }

        async Task<Dictionary<string, object>> AppelerDroits(Dictionary<string, object> corps)
        {
            ExigerAdmin();
            string id = actuel.Id;
            var r = await Task.Run(() => Nuage.Appeler(corps == null ? "GET" : "POST", "/admin/droits" + (corps == null ? "?id=" + id : ""), corps, null, Admin.Cle, 15000, ""));
            if (r.Code == 404) throw new OrdreRefuse(Json.Texte(r.Donnees, "erreur") == "absent" ? "Cette personne n'est plus dans la liste." : "Le cloud de ce serveur ne connaît pas encore les permissions.");
            if (!r.Ok) throw new OrdreRefuse("Le cloud n'a pas pris en compte ce choix (" + r.Code + ").");
            if (corps != null) Journal("[Appli] Permissions du serveur changées.");
            return new Dictionary<string, object> { { "tous", r.Donnees["tous"] }, { "gens", r.Donnees["gens"] } };
        }
    }
}
