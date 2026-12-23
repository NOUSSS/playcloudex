package com.cloudex.pvp;

import com.cloudex.pvp.Carte.Type;
import com.cloudex.pvp.Carte.Zone;
import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;
import org.bukkit.Material;

// Les cartes, avec leurs mesures de jeu. Le décor (Decors.java) reçoit un chantier et construit autour :
// il ne doit rien poser dans l'espace de jeu au-dessus du sol.
final class Cartes {
    static final int SOL = Chantier.SOL;
    static final List<Carte> TOUTES = new ArrayList<>();

    static {
        for (String[] c : new String[][] { { "ocre", "Dunes d’Ocre" }, { "givre", "Cap Givre" }, { "nuage", "Haut-Nuage" }, { "bastion", "Bastion Cobalt" }, { "cendre", "Île Cendre" } })
            arene(c[0], c[1], Type.ARENE, ch -> Decors.arene(ch, c[0]));
        for (String[] c : new String[][] { { "futaie", "Grande Futaie" }, { "moussu", "Val Moussu" } })
            arene(c[0], c[1], Type.BUILD, ch -> Decors.arene(ch, c[0]));
        for (String[] c : new String[][] { { "colisee", "Colisée du Corail" }, { "dojo", "Dojo des Cerisiers" } }) {
            Carte k = carte(c[0], c[1], Type.BOXE, ch -> Decors.boxe(ch, c[0]));
            k.departZ = 7; k.cercleX = k.cercleZ = 10; k.zoneX = k.zoneZ = 16; k.borneX = k.borneZ = 62; k.dedans = (x, z) -> Math.abs(x) <= 15.5 && Math.abs(z) <= 15.5;
        }
        for (String[] c : new String[][] { { "ponton", "Le Ponton", "7" }, { "fosse", "Fosse Ardente", "7" }, { "mangrove", "La Mangrove", "7" }, { "aiguilles", "Les Aiguilles", "12" } }) {
            int r = Integer.parseInt(c[2]);
            Carte k = carte(c[0], c[1], Type.SUMO, ch -> Decors.sumo(ch, c[0], r));
            k.departZ = r - 3; k.ecart = 1.6; k.cercleX = k.cercleZ = r - 2.5; k.zoneX = k.zoneZ = r + 1; k.borneX = 64; k.borneZ = 52; k.yMort = SOL - 3; k.grande = r > 8;
        }
        for (String[] c : new String[][] { { "albatre", "Pont d’Albâtre" }, { "canaux", "Les Canaux" } }) {
            Carte k = carte(c[0], c[1], Type.PONT, ch -> Decors.pont(ch, c[0]));
            k.departZ = 35; k.zoneX = 20; k.zoneZ = 42; k.borneX = 80; k.borneZ = 60; k.yMort = SOL - 14; k.yMin = SOL - 8; k.yMax = SOL + 8;
            k.but = new Zone(-2, SOL - 12, -31, 3, SOL - .2, -26);
            k.dedans = (x, z) -> Math.abs(x) <= 19 && Math.abs(z) <= 40;
        }
        for (String[] c : new String[][] { { "hameau", "Le Hameau" }, { "safran", "Port Safran" } }) {
            Carte k = carte(c[0], c[1], Type.LITS, ch -> Decors.lits(ch, c[0]));
            k.departZ = 26; k.zoneX = 26; k.zoneZ = 46; k.borneX = 88; k.borneZ = 62; k.yMort = SOL - 14; k.yMin = SOL - 8; k.yMax = SOL + 14; k.litZ = 34;
            k.dedans = (x, z) -> Math.abs(x) <= 25 && Math.abs(z) <= 45;
        }
        Carte s = carte("lacgele", "Lac Gelé", Type.SPLEEF, Decors::spleef);
        s.departZ = 14; s.cercleX = s.cercleZ = 14; s.zoneX = s.zoneZ = 20; s.borneX = 76; s.borneZ = 40; s.yMort = SOL - 5;
        Carte b = carte("boismort", "Bois Mort", Type.BATON, Decors::baton);
        b.departZ = 12; b.ecart = 1; b.cercleX = b.cercleZ = 3; b.zoneX = 14; b.zoneZ = 20; b.borneX = 70; b.borneZ = 40; b.yMort = SOL - 10; b.yMin = SOL - 5; b.yMax = SOL + 6;
        b.dedans = (x, z) -> Math.abs(x) <= 13 && Math.abs(z) <= 19;
        Carte e = carte("falaise", "Falaise Rouge", Type.PERLES, Decors::perles);
        e.departZ = 10; e.cercleX = e.cercleZ = 9; e.zoneX = e.zoneZ = 22; e.borneX = 82; e.borneZ = 40; e.yMort = SOL - 12; e.yMax = SOL + 8;
        e.dedans = (x, z) -> Math.abs(x) <= 21 && Math.abs(z) <= 21;
        // Hikabrain, aux mesures de Funcraft : 39 blocs entre les lits à deux, 47 à quatre ; pont à 64, rien au-delà
        // de 69, mort à 52. À quatre, rien ne se pose contre les murs.
        for (String[] c : new String[][] { { "detroit", "Le Détroit Noir", "21", "5" }, { "fort", "Fort Obsidienne", "25", "4" } }) {
            int lit = Integer.parseInt(c[2]), large = Integer.parseInt(c[3]);
            Carte k = carte(c[0], c[1], Type.HIKA, ch -> Decors.hika(ch, c[0], lit));
            k.litZ = lit; k.departZ = lit; k.departY = SOL + 4; k.ecart = 1.2; k.grande = lit > 21;
            k.zoneX = 8; k.zoneZ = lit + 8; k.borneX = 80; k.borneZ = 62; k.yMort = SOL - 12; k.yMin = SOL - 11; k.yMax = SOL + 5;
            k.dedans = (x, z) -> Math.abs(x - .5) <= large + .5 && Math.abs(z - .5) <= lit + 6.5;
        }
        Carte m = carte("vieuxport", "Le Vieux Port", Type.MLG, Decors::mlg);
        m.departZ = 15; m.ecart = 1.2; m.zoneX = 12; m.zoneZ = 24; m.borneX = 76; m.borneZ = 50; m.yMort = SOL - 10; m.yMin = SOL - 5; m.yMax = SOL + 7; m.litZ = 20;
        m.dedans = (x, z) -> Math.abs(x) <= 11 && Math.abs(z) <= 23;
        Carte t = carte("maelstrom", "Le Maelström", Type.ETAGES, Decors::maelstrom);
        t.departY = Etages.sol(Etages.ETAGES - 1) + 1; t.departZ = 12; t.cercleX = t.cercleZ = Etages.RAYON * .7; t.zoneX = t.zoneZ = Etages.RAYON + 2; t.borneX = 86; t.borneZ = 78;
        t.yMort = SOL - 6; t.yMax = Etages.sol(Etages.ETAGES); t.vue = t.yMax - SOL + 4;
    }

    static Carte carte(String id, String nom, Type t, Consumer<Chantier> c) { Carte k = new Carte(id, nom, t, c); TOUTES.add(k); return k; }

    static final int AX = 32, AZ = 46;

    static void arene(String id, String nom, Type t, Consumer<Chantier> c) {
        Carte k = carte(id, nom, t, c);
        k.departZ = 30; k.ecart = 2.5; k.cercleX = 22; k.cercleZ = 33; k.zoneX = AX + 4; k.zoneZ = AZ + 4; k.borneX = 64; k.borneZ = 104;
        k.yMort = SOL - 12; k.yMin = SOL - 5; k.yMax = SOL + 16; k.grande = true;
        k.dedans = (x, z) -> Decors.forme(x, z) < 1.0;
    }

    static Carte par(String id) { for (Carte c : TOUTES) if (c.id.equals(id)) return c; return null; }

    // Lits et leur protection : du jeu, pas du décor. Tête au fond, deux couches (planches, laine).
    static void lit(Chantier c, int camp, int litZ, boolean protege) {
        int s = camp == 0 ? -1 : 1, y = SOL + 1, laine = camp == 0 ? 14 : 11;
        if (protege) for (int x = -2; x <= 2; x++) for (int h = 0; h <= 2; h++) for (int z = litZ - 3; z <= litZ + 2; z++) {
            int d = Math.abs(x) + h + (z > litZ ? z - litZ : z < litZ - 1 ? litZ - 1 - z : 0);
            if (d == 1) c.bloc(x, y + h, s * z, Material.WOOD, 1); else if (d == 2) c.bloc(x, y + h, s * z, Material.WOOL, laine);
        }
        int sens = camp == 0 ? 2 : 0;
        c.bloc(0, y, s * litZ, B.de(Material.BED_BLOCK, sens | 8));
        c.bloc(0, y, s * (litZ - 1), B.de(Material.BED_BLOCK, sens));
    }
}
