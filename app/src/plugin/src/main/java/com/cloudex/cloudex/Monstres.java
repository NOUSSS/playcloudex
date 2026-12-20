package com.cloudex.cloudex;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.ThreadLocalRandom;
import org.bukkit.GameMode;
import org.bukkit.GameRules;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.NamespacedKey;
import org.bukkit.Tag;
import org.bukkit.World;
import org.bukkit.block.Block;
import org.bukkit.block.BlockFace;
import org.bukkit.block.BlockSupport;
import org.bukkit.block.data.Waterlogged;
import org.bukkit.entity.Entity;
import org.bukkit.entity.EntityType;
import org.bukkit.entity.LivingEntity;
import org.bukkit.entity.Player;
import org.bukkit.persistence.PersistentDataType;
import org.bukkit.util.BoundingBox;

// Fermes à monstres qui tournent sans joueur à côté (demande de nouss, 20/12/2026 : « il faut que la
// ferme fonctionne tout le temps »). Le jeu ne fait apparaître les monstres qu'entre 24 et 128 blocs
// d'un joueur et fait disparaître ceux qui sont à plus de 128 blocs : une ferme à creepers notée en
// repère restait chargée mais vide. Une ferme dont le repère (type « ferme ») nomme le monstre
// (« Ferme à creepers ») est donc servie par le plugin quand aucun joueur n'est à moins de 128 blocs :
//  - il fait apparaître ce monstre sur les places où le jeu le ferait : sol plein dessous, place pour
//    sa taille (1,7 bloc pour un creeper : les cases de 1,8 bloc sous des trappes, qui ne prennent que
//    les creepers, comptent), aucune lumière (ni de bloc ni du ciel), à 24 blocs au plus du repère
//    à l'horizontale (dans ses 3 × 3 tronçons tenus par Fermes) et 8 en hauteur ;
//  - au plus PLAFOND monstres de ce type dans la zone, un toutes les PERIODE ticks ;
//  - ses monstres (marqués) ne disparaissent pas tant que personne n'est près, et continuent de se
//    promener : le jeu arrête de faire marcher un monstre à plus de 32 blocs de tout joueur (compteur
//    d'inaction remis à zéro seulement près d'un joueur), il resterait planté là où il apparaît ;
//  - un joueur à moins de 128 blocs : le jeu reprend la main (disparition comprise). Un monstre
//    marqué qui sort de la zone (tombé plus bas, échappé) redevient un monstre normal ; un monstre
//    encore là après VIE ticks (coincé) est retiré, comme le jeu fait disparaître ceux qui traînent.
// Les monstres que le plugin n'a pas fait apparaître (nommés, équipés…) ne sont jamais touchés.
// Rien n'est fait quand personne n'est connecté (tickets relâchés) ni si la règle de jeu des
// apparitions de monstres est coupée.
final class Monstres {
    static final int RAYON = 24, HAUTEUR = 8, PLAFOND = 20;
    static final int SUIVI_BAS = 32, SUIVI_MARGE = 8;   // zone où un monstre marqué reste suivi
    static final long PERIODE = 60;              // un monstre toutes les 3 s au plus ; < 100 (inaction)
    static final long RESCAN = 60L * 20;         // places relues toutes les minutes (blocs posés ou cassés)
    static final long VIE = 5L * 60 * 20;        // 5 min
    static final double PORTEE_JEU = 128;
    // Mots du nom du repère → monstre, avec sa largeur et sa hauteur (celles du jeu). Dans l'ordre :
    // le premier trouvé l'emporte. Les noms qui citent un autre monstre proche sont écartés.
    record Sorte(EntityType type, double largeur, double hauteur) {}
    static final List<Map.Entry<String, Sorte>> NOMS = List.of(
        Map.entry("creeper", new Sorte(EntityType.CREEPER, 0.6, 1.7)),
        Map.entry("squelette", new Sorte(EntityType.SKELETON, 0.6, 1.99)),
        Map.entry("skeleton", new Sorte(EntityType.SKELETON, 0.6, 1.99)),
        Map.entry("zombie", new Sorte(EntityType.ZOMBIE, 0.6, 1.95)));
    static final List<String> ECARTES = List.of("wither", "piglin", "villag", "noy", "drown", "husk", "stray");

    record Ferme(World monde, int x, int y, int z, Sorte sorte) {
        EntityType type() { return sorte.type(); }
        BoundingBox zone() {
            return new BoundingBox(x - RAYON, y - HAUTEUR, z - RAYON, x + RAYON + 1, y + HAUTEUR + 2, z + RAYON + 1);
        }
        BoundingBox suivi() {
            return new BoundingBox(x - RAYON - SUIVI_MARGE, y - SUIVI_BAS, z - RAYON - SUIVI_MARGE,
                x + RAYON + SUIVI_MARGE + 1, y + HAUTEUR + SUIVI_MARGE, z + RAYON + SUIVI_MARGE + 1);
        }
    }

    final Cloudex plugin;
    final NamespacedKey marque;
    final List<Ferme> fermes = new ArrayList<>();
    final Map<Ferme, List<Location>> places = new HashMap<>();
    final Map<Ferme, Long> prochaineRelecture = new HashMap<>();
    final Map<UUID, Ferme> suivis = new HashMap<>();
    long tick;

    Monstres(Cloudex plugin) { this.plugin = plugin; this.marque = new NamespacedKey(plugin, "ferme-monstre"); }

    void demarrer() {
        plugin.getServer().getScheduler().runTaskTimer(plugin, this::tourner, 100L, PERIODE);
    }

    // Repère « ferme » dont le nom cite un monstre ; sa hauteur sert de centre (sans hauteur : rien).
    static Ferme ferme(World w, int x, String y, int z, String nom) {
        Sorte t = monstre(nom);
        if (t == null) return null;
        try { return new Ferme(w, x, (int) Math.floor(Double.parseDouble(y)), z, t); }
        catch (NumberFormatException ex) { return null; }
    }

    static Sorte monstre(String nom) {
        String n = nom.toLowerCase();
        for (String e : ECARTES) if (n.contains(e)) return null;
        for (Map.Entry<String, Sorte> e : NOMS) if (n.contains(e.getKey())) return e.getValue();
        return null;
    }

    void remplacer(List<Ferme> nouvelles) {
        if (nouvelles.equals(fermes)) return;
        for (Ferme f : nouvelles) if (!fermes.contains(f))
            plugin.getLogger().info("Ferme à monstres (" + f.type().name().toLowerCase() + ") en " + f.x() + " " + f.y() + " " + f.z() + " : servie quand personne n'est à moins de 128 blocs.");
        fermes.clear();
        fermes.addAll(nouvelles);
        places.keySet().retainAll(fermes);
        prochaineRelecture.keySet().retainAll(fermes);
        // Ferme retirée : ses monstres redeviennent normaux au prochain tour.
    }

    void tourner() {
        tick += PERIODE;
        if (plugin.getServer().getOnlinePlayers().isEmpty()) return;
        suivre();
        for (Ferme f : fermes) servir(f);
    }

    // Monstres déjà marqués : gardés, relâchés ou retirés.
    void suivre() {
        for (UUID id : new ArrayList<>(suivis.keySet())) {
            Ferme f = suivis.get(id);
            Entity e = plugin.getServer().getEntity(id);
            if (!(e instanceof LivingEntity m) || !e.isValid()) { suivis.remove(id); continue; }   // mort ou déchargé
            if (!fermes.contains(f) || e.getWorld() != f.monde() || !f.suivi().contains(e.getLocation().toVector())) {
                relacher(m);
                continue;
            }
            if (joueurPres(f)) { m.setRemoveWhenFarAway(true); continue; }
            if (m.getTicksLived() > VIE) { suivis.remove(id); m.remove(); continue; }
            m.setRemoveWhenFarAway(false);
            m.setNoActionTicks(0);
        }
    }

    void relacher(LivingEntity m) {
        suivis.remove(m.getUniqueId());
        m.getPersistentDataContainer().remove(marque);
        m.setRemoveWhenFarAway(true);
    }

    void servir(Ferme f) {
        World w = f.monde();
        if (!w.isChunkLoaded(f.x() >> 4, f.z() >> 4)) return;
        int n = 0;
        for (Entity e : w.getNearbyEntities(f.zone(), x -> x.getType() == f.type())) {
            n++;
            // Monstres marqués d'avant un redémarrage du serveur : repris.
            if (!suivis.containsKey(e.getUniqueId()) && e.getPersistentDataContainer().has(marque, PersistentDataType.BYTE))
                suivis.put(e.getUniqueId(), f);
        }
        if (n >= PLAFOND || joueurPres(f) || Boolean.FALSE.equals(w.getGameRuleValue(GameRules.SPAWN_MONSTERS))) return;
        Long prochaine = prochaineRelecture.get(f);
        if (prochaine == null || tick >= prochaine) {
            places.put(f, chercherPlaces(f));
            // Décalé au hasard : plusieurs fermes ne relisent pas leurs places au même tick.
            prochaineRelecture.put(f, tick + RESCAN + ThreadLocalRandom.current().nextLong(RESCAN / 2));
        }
        List<Location> l = places.get(f);
        if (l == null || l.isEmpty()) return;
        Location p = l.get(ThreadLocalRandom.current().nextInt(l.size()));
        if (!w.isChunkLoaded(p.getBlockX() >> 4, p.getBlockZ() >> 4) || !placeLibre(p.getBlock(), f.sorte())) return;
        Entity e = w.spawnEntity(p, f.type());
        if (!(e instanceof LivingEntity m) || !e.isValid()) return;
        m.getPersistentDataContainer().set(marque, PersistentDataType.BYTE, (byte) 1);
        m.setRemoveWhenFarAway(false);
        suivis.put(m.getUniqueId(), f);
    }

    List<Location> chercherPlaces(Ferme f) {
        List<Location> l = new ArrayList<>();
        World w = f.monde();
        // Seulement dans les tronçons que Fermes garde simulés.
        int cx = f.x() >> 4, cz = f.z() >> 4, r = Fermes.RAYON;
        int x0 = Math.max(f.x() - RAYON, (cx - r) << 4), x1 = Math.min(f.x() + RAYON, ((cx + r + 1) << 4) - 1);
        int z0 = Math.max(f.z() - RAYON, (cz - r) << 4), z1 = Math.min(f.z() + RAYON, ((cz + r + 1) << 4) - 1);
        int bas = Math.max(w.getMinHeight() + 1, f.y() - HAUTEUR), haut = Math.min(w.getMaxHeight() - 2, f.y() + HAUTEUR);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++) {
                if (!w.isChunkLoaded(x >> 4, z >> 4)) continue;
                for (int y = bas; y <= haut; y++) {
                    Block b = w.getBlockAt(x, y, z);
                    if (placeLibre(b, f.sorte())) l.add(new Location(w, x + 0.5, y, z + 0.5));
                }
            }
        return l;
    }

    // Comme le jeu (apparition « au sol ») : sol plein sur le dessus (bloc opaque, dalle du haut ou
    // escalier retourné ; ni verre, ni magma), pas de liquide ni de rail aux pieds et à la tête, rien
    // qui touche la boîte du monstre (une moquette au sol ou une trappe trop basse l'empêchent),
    // aucune lumière. Du moins cher au plus cher.
    static boolean placeLibre(Block pieds, Sorte s) {
        if (pieds.getType().isOccluding()) return false;
        if (pieds.getLightFromBlocks() != 0 || pieds.getLightFromSky() != 0) return false;
        Block dessous = pieds.getRelative(BlockFace.DOWN), tete = pieds.getRelative(BlockFace.UP);
        Material sol = dessous.getType();
        String nom = sol.name();
        if (!sol.isOccluding() && !nom.endsWith("_SLAB") && !nom.endsWith("_STAIRS")) return false;
        if (sol == Material.MAGMA_BLOCK || sol == Material.BEDROCK || sol == Material.BARRIER) return false;
        if (!dessous.getBlockData().isFaceSturdy(BlockFace.UP, BlockSupport.FULL)) return false;
        for (Block b : new Block[] { pieds, tete })
            if (b.isLiquid() || interdit(b.getType()) || (b.getBlockData() instanceof Waterlogged eau && eau.isWaterlogged())) return false;
        double cx = pieds.getX() + 0.5, cz = pieds.getZ() + 0.5, r = s.largeur() / 2;
        return !pieds.getWorld().hasCollisionsIn(new BoundingBox(cx - r, pieds.getY(), cz - r, cx + r, pieds.getY() + s.hauteur(), cz + r));
    }

    // Rails et sources de signal : le jeu n'y fait rien apparaître (protection classique des fermes).
    static boolean interdit(Material t) {
        return Tag.RAILS.isTagged(t) || Tag.PRESSURE_PLATES.isTagged(t) || Tag.BUTTONS.isTagged(t)
            || t == Material.REDSTONE_WIRE || t == Material.LEVER || t == Material.TRIPWIRE_HOOK;
    }

    static boolean joueurPres(Ferme f) {
        double x = f.x() + 0.5, y = f.y(), z = f.z() + 0.5;
        for (Player p : f.monde().getPlayers()) {
            if (p.getGameMode() == GameMode.SPECTATOR) continue;
            double dx = p.getX() - x, dy = p.getY() - y, dz = p.getZ() - z;
            if (dx * dx + dy * dy + dz * dz < PORTEE_JEU * PORTEE_JEU) return true;
        }
        return false;
    }
}
