package com.cloudex.pvp;

import org.bukkit.Location;
import org.bukkit.Material;

// Le lobby : sa construction et ses lieux.
final class Lobby {
    static final int RAYON = 100;
    static final int X = 0, Z = 0;
    static final double Y = Chantier.SOL + 1;
    static final float YAW = 0;

    static Location classement(int n) { return new Location(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class).monde, X + .5 + (n == 0 ? 6 : -6), Y + 3.2, Z + .5 + 9); }

    static void construire(Chantier c) {
        c.disque(0, Chantier.SOL, 0, 20, (x, z, d) -> c.palette(x, z, .2, Chantier.B.de(Material.GRASS), Chantier.B.de(Material.GRASS), Chantier.B.de(Material.DIRT, 2)));
        c.racine(0, Chantier.SOL - 1, 0, 19, 12, Chantier.B.de(Material.DIRT), Chantier.B.de(Material.STONE));
    }
}
