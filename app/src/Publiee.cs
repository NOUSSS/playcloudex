// Version publiée d'un serveur Minecraft : les fichiers que l'admin choisit (server.jar, plugins,
// réglages) avec « serveurs.ps1 -PublierFichiers », gardés à part du monde (/publiee du Worker) et
// posés chez celui qui héberge avant chaque lancement. La synchro n'en sait rien : pour elle, ce sont
// des fichiers changés sur ce PC, qui partent au cloud avec le monde. Un serveur sans version publiée
// se lance comme avant.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SurvieGifi
{
    static class VersionPubliee
    {
        // À appeler juste après la synchro du démarrage, ce PC et le cloud ayant le même monde. Tout est
        // téléchargé avant de toucher au serveur : un cloud qui lâche en route le laisse tel quel.
        // Renvoie ce qui a changé, pour le journal (vide : rien à faire).
        public static List<string> Poser(SynchroServeur sync, CancellationToken annulation)
        {
            var faits = new List<string>();
            var r = Nuage.Appeler("GET", "/publiee");
            if (r.Code == 404) return faits;   // Worker d'avant les versions publiées
            if (!r.Ok) throw new Exception("réponse " + r.Code + " du cloud");
            var m = Manifeste.Depuis(r.Donnees);
            sync.Arbre.Filtrer(m);
            // Un logiciel choisi depuis le site : le server.jar publié (un Paper) remplacerait le sien.
            bool sien = ListeMods.Du(sync.Ici.Dossier).LogicielPose != null;
            // Un serveur PvP reçoit son plugin de l'appli (Pvp.cs) : le jar publié du temps de l'envoi direct est plus vieux.
            bool pvp = ServeurPvp.Est(sync.Ici.Dossier);
            Func<string, bool> laisser = k => (sien && string.Equals(k, "server.jar", StringComparison.OrdinalIgnoreCase))
                || (pvp && (string.Equals(k, ServeurPvp.Plugin, StringComparison.OrdinalIgnoreCase) || string.Equals(k, "server.jar", StringComparison.OrdinalIgnoreCase)));
            foreach (var jar in m.Fichiers.Keys.Where(laisser).ToList()) m.Fichiers.Remove(jar);
            // Un ancien fichier publié ne part que s'il est resté tel quel : mis à jour ou remis depuis, il reste.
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
            Nuage.EnParallele(aPoser.Select(e => e.Value.H).Distinct().ToList(), Nuage.Transferts, h =>
            {
                annulation.ThrowIfCancellationRequested();
                Nuage.RecupererObjet(h, Path.Combine(reception, h), null, null, annulation);
            });
            annulation.ThrowIfCancellationRequested();

            // Ce PC a exactement le monde du cloud : si le lancement s'arrête là, ces fichiers ne sont pas
            // une partie à garder (« mis de côté »), le cloud repasse devant. LancerServeur le remet à faux.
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
