// Restes de l'ancien onglet « Joueurs », encore utilisés ailleurs :
// - Val : petites lectures de nombres et de listes dans du JSON ;
// - FichesJoueurs : lit un fichier d'une génération du cloud, gardé dans app\cache d'après son sha256.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cloudex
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
    }

    static class FichesJoueurs
    {
        const long TailleMax = 64 << 20;   // réglages, personnages, listes : jamais un tronçon du monde

        // Un fichier d'une génération du cloud (null : absent), gardé dans « cache » d'après son
        // sha256 ; « utilises » note ceux qui servent encore.
        public static Func<string, byte[]> LecteurCloud(Manifeste m, Arbre arbre, string cache, HashSet<string> utilises)
        {
            return rel =>
            {
                Fichier f;
                if (!m.Fichiers.TryGetValue(rel, out f) || f.H == null || !Regex.IsMatch(f.H, "^[0-9a-f]{64}$")) return null;
                if (f.T > TailleMax) throw new InvalidDataException("un fichier du cloud est trop gros : " + rel);
                utilises.Add(f.H);
                // Même fichier sur ce PC (monde déjà synchronisé) : pas besoin de le télécharger.
                try
                {
                    if (arbre != null && arbre.Inclus(rel) && arbre.Empreinte(rel) == f.H)
                        return File.ReadAllBytes(arbre.Chemin(rel));
                }
                catch { }
                string fichier = Path.Combine(cache, f.H);
                if (!File.Exists(fichier)) Nuage.RecupererObjet(f.H, fichier, null, null, Math.Max(0, f.T));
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
