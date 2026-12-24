package com.cloudex.pvp;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;
import org.bukkit.Material;

// Ce que les jeux de cache-cache (Murder, Prop Hunt) lisent de leur carte : où l'on se retrouve au départ, où l'on
// peut apparaître, et ses portes cachées (Passages). En coordonnées de la carte.
final class Cachette {
    // Une porte cachée : ces deux blocs l'un sur l'autre, le bas en (x, y, z).
    record Passage(int x, int y, int z, String ou) { }

    private static final Set<Material> BARRIERES = Set.of(Material.FENCE, Material.SPRUCE_FENCE, Material.BIRCH_FENCE, Material.DARK_OAK_FENCE, Material.NETHER_FENCE, Material.COBBLE_WALL);

    final int[] coeur;               // une case dégagée, deux blocs libres autour
    final int[] sols;                // les hauteurs où l'on apparaît, un bloc au-dessus de chaque sol
    final Carte.Dedans interieur;    // ailleurs, on n'apparaît pas, et l'or y est rare
    final int or;                    // lingots par terre en même temps, au Murder
    final Passage[] passages;
    List<int[]> places = List.of();  // chaque case où l'on tient debout en partant du cœur, au bout des passages aussi

    Cachette(int[] coeur, int[] sols, Carte.Dedans interieur, int or, Passage... passages) { this.coeur = coeur; this.sols = sols; this.interieur = interieur; this.or = or; this.passages = passages; }

    // Y a-t-il un dehors où semer un peu d'or ?
    boolean jardin() { for (int[] p : places) if (sol(p[1]) && !interieur.test(p[0], p[2])) return true; return false; }

    boolean sol(int y) { for (int s : sols) if (s == y) return true; return false; }

    static boolean plein(int id) { return id != 0 && net.minecraft.server.v1_8_R3.Block.getById(id).getMaterial().isSolid() && id != Material.CARPET.getId(); }

    // Le même parcours pour chaque exemplaire : le premier suffit.
    void parcourir(Chantier c) { if (places.isEmpty()) places = chercher(c); }

    private boolean porte(int x, int y, int z) { for (Passage p : passages) if (p.x == x && p.z == z && (y == p.y || y == p.y + 1)) return true; return false; }

    private boolean libre(Chantier c, int x, int y, int z) { return porte(x, y, z) || !plein(c.id(x, y, z)); }

    private List<int[]> chercher(Chantier c) {
        List<int[]> l = new ArrayList<>();
        Set<Long> vus = new java.util.HashSet<>();
        ArrayDeque<int[]> file = new ArrayDeque<>(List.of(coeur));
        while (!file.isEmpty()) {
            int[] p = file.poll();
            if (!vus.add((long) (p[0] + 512) << 32 | (long) (p[2] + 512) << 16 | p[1])) continue;
            boolean echelle = c.id(p[0], p[1], p[2]) == Material.LADDER.getId();
            int ici = c.id(p[0], p[1], p[2]);
            // On traverse une porte cachée, on n'apparaît pas dedans.
            if (!echelle && !porte(p[0], p[1], p[2]) && plein(c.id(p[0], p[1] - 1, p[2])) && ici != Material.STATIONARY_WATER.getId() && ici != Material.FIRE.getId()) l.add(p);
            if (echelle) for (int s = -1; s <= 1; s += 2) if (libre(c, p[0], p[1] + s, p[2]) && libre(c, p[0], p[1] + s + 1, p[2])) file.add(new int[] { p[0], p[1] + s, p[2] });
            for (int d = 0; d < 4; d++) {
                int x = p[0] + Maison.DX[d], z = p[2] + Maison.DZ[d];
                for (int y = p[1] + 1; y >= p[1] - 3; y--) {
                    if (y > p[1] && !libre(c, p[0], p[1] + 2, p[2])) continue;
                    if (!libre(c, x, y, z) || !libre(c, x, y + 1, z)) { if (y <= p[1]) break; continue; }
                    if (plein(c.id(x, y - 1, z)) || c.id(x, y, z) == Material.LADDER.getId()) {
                        // Un mur, une barrière ou une haie d'un bloc et demi ne se saute pas.
                        if (y > p[1] && BARRIERES.contains(Material.getMaterial(c.id(x, y - 1, z)))) break;
                        file.add(new int[] { x, y, z });
                        break;
                    }
                }
            }
        }
        return l;
    }
}
