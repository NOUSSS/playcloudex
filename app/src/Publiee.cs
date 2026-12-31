// Pour la synchro, des fichiers changés sur ce PC : ils partent au cloud avec le monde.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cloudex
{
    static class VersionPubliee
    {
        // Tout est téléchargé d'abord : un cloud qui lâche laisse le serveur tel quel.
        public static List<string> Poser(SynchroServeur sync, CancellationToken annulation)
        {
            var faits = new List<string>();
            var r = Nuage.Appeler("GET", "/publiee");
            if (r.Code == 404) return faits;   // Worker d'avant les versions publiées
            if (!r.Ok) throw new Exception("réponse " + r.Code + " du cloud");
            var m = Manifeste.Depuis(r.Donnees);
            sync.Arbre.Filtrer(m);
            // Le server.jar publié (un Paper) remplacerait le logiciel choisi depuis le site.
            bool sien = ListeMods.Du(sync.Ici.Dossier).LogicielPose != null;
            // Son plugin vient de l'appli (Pvp.cs) : le jar publié est plus vieux.
            bool pvp = ServeurPvp.Est(sync.Ici.Dossier);
            Func<string, bool> laisser = k => (sien && string.Equals(k, "server.jar", StringComparison.OrdinalIgnoreCase))
                || (pvp && (string.Equals(k, ServeurPvp.Plugin, StringComparison.OrdinalIgnoreCase) || string.Equals(k, "server.jar", StringComparison.OrdinalIgnoreCase)));
            foreach (var jar in m.Fichiers.Keys.Where(laisser).ToList()) m.Fichiers.Remove(jar);
            // Un ancien fichier publié ne part que s'il est resté tel quel.
            var retires = new List<string>();
            foreach (var f in Json.Dicos(r.Donnees, "retires"))
            {
                string rel = Json.Texte(f, "chemin");
                sync.Arbre.Verifier(rel);
                if (!laisser(rel) && !m.Fichiers.ContainsKey(rel) && string.Equals(sync.Arbre.Empreinte(rel), Json.Texte(f, "h"), StringComparison.OrdinalIgnoreCase)) retires.Add(rel);
            }
            var aPoser = m.Fichiers.Where(e => !string.Equals(sync.Arbre.Empreinte(e.Key), e.Value.H, StringComparison.OrdinalIgnoreCase)).ToList();
            if (aPoser.Count == 0 && retires.Count == 0) return faits;

            string reception = sync.Ici.Envoi + "-publiee";
            Nuage.EnParallele(aPoser.Select(e => e.Value).GroupBy(f => f.H).Select(g => g.First()).ToList(), Nuage.Transferts, f =>
            {
                annulation.ThrowIfCancellationRequested();
                Nuage.RecupererObjet(f.H, Path.Combine(reception, f.H), null, Math.Max(0, f.T), annulation);
            });
            annulation.ThrowIfCancellationRequested();

            // Si le lancement s'arrête là, ces fichiers ne sont pas une partie à mettre de côté. LancerServeur le remet à faux.
            sync.IgnorerChangements = true;
            sync.SauverEtat();
            foreach (var e in aPoser)
            {
                string destination = sync.Arbre.Chemin(e.Key), tmp = destination + ".telechargement";
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(Path.Combine(reception, e.Value.H), tmp, true);
                Nuage.Remplacer(tmp, destination);
                sync.Arbre.Noter(e.Key, e.Value.H);
                faits.Add(e.Key);
            }
            foreach (var rel in retires)
            {
                File.Delete(sync.Arbre.Chemin(rel));
                sync.Arbre.Noter(rel, null);
                faits.Add(rel + " (retiré)");
            }
            sync.Arbre.SauverIndex();
            try { Directory.Delete(reception, true); }
            catch { }
            return faits;
        }
    }
}
