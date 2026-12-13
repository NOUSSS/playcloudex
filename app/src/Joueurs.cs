// Ce qui reste de l'ancien onglet « Joueurs » de Minecraft (retiré de l'appli : les fiches des
// joueurs sont sur le site, lues par le Worker) et qui sert encore ailleurs :
// - Val : petites lectures de nombres et de listes dans du JSON (JoueursSotf.cs, Cloudex.cs) ;
// - FichesJoueurs.LecteurCloud et Menage : lire un fichier d'une génération du cloud en le gardant
//   dans app\cache d'après son sha256 (réglages du serveur dans Cloudex.cs, parties de Sons of the
//   Forest dans JoueursSotf.cs).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SurvieGifi
{
    // Petites lectures communes au NBT et au JSON (nombres de tous types, listes).
    static class Val
    {
        public static double Reel(object v, double defaut = 0)
        {
            if (v == null || v is string || v is bool) return defaut;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return defaut; }
        }

        public static double Reel(Dictionary<string, object> d, string cle, double defaut = 0)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? Reel(v, defaut) : defaut;
        }

        public static long Entier(Dictionary<string, object> d, string cle, long defaut = 0)
        {
            object v;
            if (d == null || !d.TryGetValue(cle, out v) || v == null || v is string || v is bool) return defaut;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return defaut; }
        }

        public static List<object> Liste(object v)
        {
            var l = new List<object>();
            if (v == null || v is string) return l;
            var e = v as IEnumerable;
            if (e == null || v is IDictionary) return l;
            foreach (var x in e) l.Add(x);
            return l;
        }

        public static List<object> Liste(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? Liste(v) : new List<object>();
        }

        public static double[] Reels(object v)
        {
            return Liste(v).Select(x => Reel(x)).ToArray();
        }

        // « minecraft:stone » → « stone »
        public static string Court(string id)
        {
            if (id == null) return null;
            int i = id.IndexOf(':');
            return i >= 0 ? id.Substring(i + 1) : id;
        }

        public static string Complet(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return id.Contains(":") ? id : "minecraft:" + id;
        }
    }

    static class FichesJoueurs
    {
        // Un fichier d'une génération du cloud (null : absent), gardé dans « cache » d'après son
        // sha256 ; « utilises » note ceux qui servent encore. Aussi pour Sons of the Forest (FichesSotf).
        public static Func<string, byte[]> LecteurCloud(Manifeste m, Arbre arbre, string cache, HashSet<string> utilises)
        {
            return rel =>
            {
                Fichier f;
                if (!m.Fichiers.TryGetValue(rel, out f) || f.H == null || !Regex.IsMatch(f.H, "^[0-9a-f]{64}$")) return null;
                utilises.Add(f.H);
                // Même fichier sur ce PC (monde déjà synchronisé) : pas besoin de le télécharger.
                try
                {
                    if (arbre != null && arbre.Inclus(rel) && arbre.Empreinte(rel) == f.H)
                        return File.ReadAllBytes(arbre.Chemin(rel));
                }
                catch { }
                string fichier = Path.Combine(cache, f.H);
                if (!File.Exists(fichier)) Nuage.RecupererObjet(f.H, fichier, null);
                return File.ReadAllBytes(fichier);
            };
        }

        // Fichiers du cloud qui ne servent plus : on fait le ménage.
        public static void Menage(string cache, HashSet<string> utilises)
        {
            if (!Directory.Exists(cache)) return;
            foreach (var f in Directory.GetFiles(cache))
                if (!utilises.Contains(Path.GetFileName(f)))
                {
                    try { File.Delete(f); }
                    catch { }
                }
        }
    }
}
