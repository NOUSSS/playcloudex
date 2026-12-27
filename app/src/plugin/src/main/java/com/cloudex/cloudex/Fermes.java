package com.cloudex.cloudex;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import java.util.HashMap;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import org.bukkit.Chunk;
import org.bukkit.World;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerJoinEvent;
import org.bukkit.event.player.PlayerQuitEvent;

// Les fermes tournent tant qu'un joueur est connecté, où qu'il soit. Une ferme = un repère de type
// « ferme » : ses 3 × 3 tronçons restent chargés et simulés (ticket de plugin). Les villageois et animaux y
// sont actifs parce que l'appli met leur entity-activation-range à 0 (Performances.Regler).
//
// Les cultures y poussent seules. Les monstres n'apparaissent qu'autour des joueurs : une ferme dont le
// repère nomme le sien (« Ferme à creepers ») est servie par Monstres.
//
// Personne de connecté : tout est relâché.
final class Fermes implements Listener {
    static final int RAYON = 1;                 // tronçons autour de celui du repère : 3 × 3 = 48 blocs de côté
    static final int MAX_FERMES = 20;
    static final long RELECTURE = 5L * 60 * 20; // repères relus toutes les 5 min (ticks)

    final Cloudex plugin;
    // Tronçons voulus (repères « ferme ») et tenus (ticket posé), par monde. Clé : Chunk.getChunkKey.
    final Map<World, Set<Long>> voulus = new HashMap<>();
    final Map<World, Set<Long>> tenus = new HashMap<>();
    int nbFermes;

    // Un ticket de tronçon est unique par plugin : celui d'une ferme survit à une construction (Construction.poser).
    void relacher(Chunk c) { if (!tenus.getOrDefault(c.getWorld(), Set.of()).contains(c.getChunkKey())) c.removePluginChunkTicket(plugin); }

    int versionListe;   // une relecture partie avant un ajout en jeu ne remet pas l'ancienne liste
    final Monstres monstres;

    Fermes(Cloudex plugin) { this.plugin = plugin; this.monstres = new Monstres(plugin); }

    void demarrer() {
        plugin.getServer().getPluginManager().registerEvents(this, plugin);
        monstres.demarrer();
        plugin.getServer().getScheduler().runTaskTimer(plugin, this::relire, 40L, RELECTURE);
    }

    // ---------- quelles fermes ----------

    void relire() {
        int version = versionListe;
        plugin.demander(null).whenComplete((r, erreur) -> {
            if (erreur != null || r == null || !r.has("reperes")) return;   // on garde les fermes déjà connues
            plugin.getServer().getScheduler().runTask(plugin, () -> { if (version == versionListe) lire(r); });
        });
    }

    // Aussi appelé après un ajout ou un changement d'icône en jeu, avec la liste que rend le Worker.
    void lire(JsonObject r) {
        versionListe++;
        Map<World, Set<Long>> nouveaux = new HashMap<>();
        List<Monstres.Ferme> aMonstres = new ArrayList<>();
        int n = 0;
        for (JsonElement e : Cloudex.tableau(r, "reperes")) {
            if (!e.isJsonObject()) continue;
            JsonObject o = e.getAsJsonObject();
            if (!Cloudex.texte(o, "type").equals("ferme") || n >= MAX_FERMES) continue;
            World w = monde(Cloudex.texte(o, "dim"));
            int x, z;
            try { x = (int) Math.floor(Double.parseDouble(Cloudex.texte(o, "x"))); z = (int) Math.floor(Double.parseDouble(Cloudex.texte(o, "z"))); }
            catch (NumberFormatException ex) { continue; }
            if (w == null) continue;
            n++;
            Monstres.Ferme m = Monstres.ferme(w, x, Cloudex.texte(o, "y"), z, Cloudex.texte(o, "nom"));
            if (m != null) aMonstres.add(m);
            Set<Long> s = nouveaux.computeIfAbsent(w, k -> new HashSet<>());
            for (int dx = -RAYON; dx <= RAYON; dx++)
                for (int dz = -RAYON; dz <= RAYON; dz++) s.add(Chunk.getChunkKey((x >> 4) + dx, (z >> 4) + dz));
        }
        if (n != nbFermes) plugin.getLogger().info(n == 0 ? "Aucune ferme notée en repère." : n + " ferme(s) gardée(s) en marche tant qu'un joueur est connecté.");
        nbFermes = n;
        voulus.clear();
        voulus.putAll(nouveaux);
        monstres.remplacer(aMonstres);
        appliquer();
    }

    World monde(String dim) {
        World.Environment env = switch (dim) { case "the_nether" -> World.Environment.NETHER; case "the_end" -> World.Environment.THE_END; default -> World.Environment.NORMAL; };
        for (World w : plugin.getServer().getWorlds()) if (w.getEnvironment() == env) return w;
        return null;
    }

    // ---------- tickets ----------

    void appliquer() {
        boolean quelquun = !plugin.getServer().getOnlinePlayers().isEmpty();
        for (World w : plugin.getServer().getWorlds()) {
            Set<Long> veut = quelquun ? voulus.getOrDefault(w, Set.of()) : Set.of();
            Set<Long> tient = tenus.computeIfAbsent(w, k -> new HashSet<>());
            for (Long cle : new HashSet<>(tient))
                if (!veut.contains(cle)) { w.removePluginChunkTicket((int) (long) cle, (int) (cle >> 32), plugin); tient.remove(cle); }
            for (Long cle : veut) {
                if (tient.contains(cle)) continue;
                tient.add(cle);
                // Chargé sans bloquer le serveur, et seulement s'il existe déjà : un repère ne crée pas de terrain. Le ticket n'est posé que s'il est encore voulu.
                // Un échec de chargement sera retenté au prochain appliquer().
                w.getChunkAtAsync((int) (long) cle, (int) (cle >> 32), false).whenComplete((c, erreur) -> {
                    if (c == null || erreur != null) { tient.remove(cle); return; }
                    if (tient.contains(cle)) c.addPluginChunkTicket(plugin);
                });
            }
        }
    }

    @EventHandler
    public void arrivee(PlayerJoinEvent e) { appliquer(); }

    @EventHandler
    public void depart(PlayerQuitEvent e) {
        // Le joueur qui part compte encore pendant l'événement.
        plugin.getServer().getScheduler().runTask(plugin, this::appliquer);
    }
}
