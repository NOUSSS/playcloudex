package com.cloudex.cloudex;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ThreadLocalRandom;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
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
import org.bukkit.util.BoundingBox;

// Fermes à monstres qui tournent sans joueur à côté (demande de nouss, 20/12/2026 : « il faut que la
// ferme fonctionne tout le temps »). Le jeu ne fait apparaître les monstres qu'entre 24 et 128 blocs
// d'un joueur et fait disparaître ceux qui sont à plus de 128 blocs : une ferme à creepers notée en
// repère restait chargée mais vide. Une ferme dont le repère (type « ferme ») nomme le monstre
// (« Ferme à creepers ») est donc servie par le plugin quand aucun joueur n'est à moins de 128 blocs :
//  - il fait apparaître ce monstre sur les places où le jeu le ferait : sol plein dessous, place pour
//    sa taille (1,7 bloc pour un creeper : les cases de 1,8 bloc sous des trappes, qui ne prennent que
//    les creepers, comptent), aucune lumière (ni de bloc ni du ciel), dans 24 blocs autour du repère
//    à l'horizontale et 8 en hauteur ;
//  - au plus PLAFOND monstres de ce type dans la zone, un toutes les PERIODE ticks (rythme d'une
//    bonne ferme avec un joueur AFK) ;
//  - les monstres de la zone ne disparaissent pas tant que personne n'est près ; ils redeviennent
//    normaux dès qu'un joueur revient à moins de 128 blocs, et le jeu reprend la main ;
//  - ils continuent de se promener (le jeu les arrête à plus de 32 blocs de tout joueur), sinon ils
//    resteraient plantés là où ils apparaissent au lieu de tomber dans la ferme ;
//  - un monstre encore là après VIE ticks (coincé quelque part) est retiré, comme le jeu fait
//    disparaître au hasard ceux qui traînent loin des joueurs : il ne bloque pas le plafond.
// Rien n'est fait ailleurs que dans ces zones, ni quand personne n'est connecté (tickets relâchés).
final class Monstres {
    static final int RAYON = 24, HAUTEUR = 8, PLAFOND = 20;
    static final long PERIODE = 60;              // un monstre toutes les 3 s au plus
    static final long RESCAN = 60L * 20;         // places relues toutes les minutes (blocs posés ou cassés)
    static final long VIE = 5L * 60 * 20;        // 5 min
    static final double PORTEE_JEU = 128;
    // Mots du nom du repère → monstre, avec sa largeur et sa hauteur (celles du jeu).
    record Sorte(EntityType type, double largeur, double hauteur) {}
    static final Map<String, Sorte> NOMS = Map.of(
        "creeper", new Sorte(EntityType.CREEPER, 0.6, 1.7),
        "zombie", new Sorte(EntityType.ZOMBIE, 0.6, 1.95),
        "squelette", new Sorte(EntityType.SKELETON, 0.6, 1.99),
        "skeleton", new Sorte(EntityType.SKELETON, 0.6, 1.99));

    record Ferme(World monde, int x, int y, int z, Sorte sorte) {
        EntityType type() { return sorte.type(); }
    }

    final Cloudex plugin;
    final List<Ferme> fermes = new ArrayList<>();
    final Map<Ferme, List<Location>> places = new java.util.HashMap<>();
    final Map<Ferme, Long> derniereRelecture = new java.util.HashMap<>();
    long tick;

    Monstres(Cloudex plugin) { this.plugin = plugin; }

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
        for (Map.Entry<String, Sorte> e : NOMS.entrySet()) if (n.contains(e.getKey())) return e.getValue();
        return null;
    }

    void remplacer(List<Ferme> nouvelles) {
        if (!nouvelles.equals(fermes)) {
            for (Ferme f : nouvelles) if (!fermes.contains(f))
                plugin.getLogger().info("Ferme à monstres (" + f.type().name().toLowerCase() + ") en " + f.x() + " " + f.y() + " " + f.z() + " : servie quand personne n'est à moins de 128 blocs.");
            fermes.clear();
            fermes.addAll(nouvelles);
            places.keySet().retainAll(fermes);
            derniereRelecture.keySet().retainAll(fermes);
        }
    }

    void tourner() {
        tick += PERIODE;
        if (fermes.isEmpty() || plugin.getServer().getOnlinePlayers().isEmpty()) return;
        for (Ferme f : fermes) {
            World w = f.monde();
            if (!w.isChunkLoaded(f.x() >> 4, f.z() >> 4)) continue;
            BoundingBox zone = new BoundingBox(f.x() - RAYON, f.y() - HAUTEUR, f.z() - RAYON, f.x() + RAYON + 1, f.y() + HAUTEUR + 2, f.z() + RAYON + 1);
            boolean joueur = joueurPres(w, f.x() + 0.5, f.y(), f.z() + 0.5);
            int n = 0;
            for (Entity e : w.getNearbyEntities(zone, x -> x.getType() == f.type())) {
                if (!(e instanceof LivingEntity m)) continue;
                // Avec un joueur près, le jeu reprend ses règles (disparition comprise).
                m.setRemoveWhenFarAway(joueur);
                // Un monstre à plus de 32 blocs de tout joueur cesse de se promener au bout de 100 ticks
                // (compteur d'inaction du jeu, remis à zéro seulement près d'un joueur) : il ne marcherait
                // jamais jusqu'aux trappes. Remis à zéro ici, toutes les PERIODE (< 100) ticks.
                m.setNoActionTicks(0);
                if (!joueur && m.getTicksLived() > VIE) { m.remove(); continue; }
                n++;
            }
            if (joueur || n >= PLAFOND) continue;
            Long avant = derniereRelecture.get(f);
            if (avant == null || tick - avant >= RESCAN) { places.put(f, chercherPlaces(f)); derniereRelecture.put(f, tick); }
            List<Location> l = places.get(f);
            if (l == null || l.isEmpty()) continue;
            Location p = l.get(ThreadLocalRandom.current().nextInt(l.size()));
            if (!placeLibre(p.getBlock(), f.sorte())) continue;   // bloc posé depuis la dernière relecture
            Entity e = w.spawnEntity(p, f.type());
            if (e instanceof LivingEntity m) m.setRemoveWhenFarAway(false);
        }
    }

    List<Location> chercherPlaces(Ferme f) {
        List<Location> l = new ArrayList<>();
        World w = f.monde();
        int bas = Math.max(w.getMinHeight() + 1, f.y() - HAUTEUR), haut = Math.min(w.getMaxHeight() - 2, f.y() + HAUTEUR);
        for (int x = f.x() - RAYON; x <= f.x() + RAYON; x++)
            for (int z = f.z() - RAYON; z <= f.z() + RAYON; z++) {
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
    // aucune lumière.
    static boolean placeLibre(Block pieds, Sorte s) {
        Block dessous = pieds.getRelative(BlockFace.DOWN), tete = pieds.getRelative(BlockFace.UP);
        Material sol = dessous.getType();
        String nom = sol.name();
        if (!dessous.getBlockData().isFaceSturdy(BlockFace.UP, BlockSupport.FULL)) return false;
        if (!sol.isOccluding() && !nom.endsWith("_SLAB") && !nom.endsWith("_STAIRS")) return false;
        if (sol == Material.MAGMA_BLOCK || sol == Material.BEDROCK || sol == Material.BARRIER) return false;
        if (pieds.getLightFromBlocks() != 0 || pieds.getLightFromSky() != 0) return false;
        for (Block b : new Block[] { pieds, tete })
            if (b.isLiquid() || Tag.RAILS.isTagged(b.getType())
                || (b.getBlockData() instanceof Waterlogged eau && eau.isWaterlogged())) return false;
        double cx = pieds.getX() + 0.5, cz = pieds.getZ() + 0.5, r = s.largeur() / 2;
        return !pieds.getWorld().hasCollisionsIn(new BoundingBox(cx - r, pieds.getY(), cz - r, cx + r, pieds.getY() + s.hauteur(), cz + r));
    }

    static boolean joueurPres(World w, double x, double y, double z) {
        for (Player p : w.getPlayers()) {
            if (p.getGameMode() == GameMode.SPECTATOR) continue;
            double dx = p.getX() - x, dy = p.getY() - y, dz = p.getZ() - z;
            if (dx * dx + dy * dy + dz * dz < PORTEE_JEU * PORTEE_JEU) return true;
        }
        return false;
    }
}
