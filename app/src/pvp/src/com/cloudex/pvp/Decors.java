package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Le décor des cartes : un archipel de pirates inventé pour ce serveur. Aucune règle de jeu ici : l'espace de jeu et les
// apparitions sont dans Cartes.java.
final class Decors {
    static final B HERBE = de(Material.GRASS), TERRE = de(Material.DIRT), PIERRE = de(Material.STONE), SABLE = de(Material.SAND),
        GRES = de(Material.SANDSTONE), GRES_LISSE = de(Material.SANDSTONE, 2), GRES_TAILLE = de(Material.SANDSTONE, 1), NEIGE = de(Material.SNOW_BLOCK),
        GLACE = de(Material.PACKED_ICE), QUARTZ = de(Material.QUARTZ_BLOCK), QUARTZ_TAILLE = de(Material.QUARTZ_BLOCK, 1), COLONNE = de(Material.QUARTZ_BLOCK, 2),
        BRIQUE = de(Material.SMOOTH_BRICK), PAVE = de(Material.COBBLESTONE), OR = de(Material.GOLD_BLOCK), LUEUR = de(Material.GLOWSTONE),
        MER = de(Material.SEA_LANTERN), EAU = de(Material.STATIONARY_WATER), LAVE = de(Material.STATIONARY_LAVA), OBSIDIENNE = de(Material.OBSIDIAN),
        NETHER = de(Material.NETHERRACK), BRIQUE_NETHER = de(Material.NETHER_BRICK), PLANCHE = de(Material.WOOD, 0), SAPIN = de(Material.WOOD, 1),
        CHENE_NOIR = de(Material.WOOD, 5), ACACIA = de(Material.WOOD, 4), JUNGLE = de(Material.WOOD, 3), BOULEAU = de(Material.WOOD, 2),
        PAILLE = de(Material.HAY_BLOCK), CHARBON = de(Material.COAL_BLOCK), PODZOL = de(Material.DIRT, 2), TERRE_SECHE = de(Material.DIRT, 1);

    static B laine(int c) { return de(Material.WOOL, c); }
    static B argile(int c) { return de(Material.STAINED_CLAY, c); }
    static B verre(int c) { return de(Material.STAINED_GLASS, c); }

    // ---------- grandes arènes ----------

    // Contour : moins de 1 dedans, un peu irrégulier.
    static double forme(double x, double z) {
        double d = Math.pow(Math.pow(Math.abs(x) / Cartes.AX, 2.6) + Math.pow(Math.abs(z) / Cartes.AZ, 2.6), 1 / 2.6);
        double a = Math.atan2(z / Cartes.AZ, x / Cartes.AX);
        return d * (1 + .035 * Math.sin(a * 5 + 1) + .025 * Math.sin(a * 9 + 2));
    }

    static void arene(Chantier c, String id) {
        boolean build = id.equals("futaie") || id.equals("moussu");
        int fond = build ? 6 : 3;
        for (int x = -58; x <= 58; x++) for (int z = -72; z <= 72; z++) {
            double f = forme(x, z), dehors = (f - 1) * Cartes.AX;
            if (dehors > 19 + c.bruit(x * .2, z * .2) * 5) continue;
            if (f < 1) {
                for (int y = SOL - fond; y < SOL; y++) c.bloc(x, y, z, y < SOL - 2 ? PIERRE : dessous(id));
                c.bloc(x, SOL, z, sol(c, id, x, z));
                continue;
            }
            // Falaise : 4 blocs tout de suite (on ne la monte pas), puis un relief qui s'élève.
            double r = c.relief(x * .11, z * .11);
            int h = (int) Math.round(4 + Math.min(10, dehors * .9) * (.45 + r) + r * 3);
            if (dehors > 15) h -= (int) ((dehors - 15) * 1.5);
            for (int y = SOL - (dehors > 15 ? 1 : 3); y <= SOL + h; y++) c.bloc(x, y, z, mur(c, id, x, y, z, SOL + h - y));
        }
        parure(c, id);
    }

    static B dessous(String id) {
        return switch (id) { case "ocre" -> GRES; case "givre" -> TERRE; case "nuage" -> laine(0); case "cendre" -> NETHER; case "bastion" -> BRIQUE; default -> TERRE; };
    }

    static B sol(Chantier c, String id, int x, int z) {
        double d = Math.sqrt(x * x + z * z);
        return switch (id) {
            case "ocre" -> d < 9.4 ? (d > 8.4 ? GRES_TAILLE : d < 2.5 ? argile(1) : (Math.floorMod((int) Math.round(Math.atan2(z, x) * 8 / Math.PI), 2) == 0 ? GRES_LISSE : argile(4)))
                : c.palette(x, z, .09, SABLE, SABLE, GRES_LISSE, SABLE, de(Material.SAND, 1));
            case "givre" -> d < 8.4 ? (d > 7.4 ? de(Material.STONE, 4) : (Math.abs(x) < 2 || Math.abs(z) < 2 ? argile(6) : NEIGE)) : c.palette(x, z, .1, NEIGE, NEIGE, laine(0), NEIGE, argile(0));
            case "nuage" -> d < 9.4 ? (d > 8.4 ? OR : Math.abs(Math.abs(x) - Math.abs(z)) < 1 ? OR : QUARTZ) : c.palette(x, z, .08, laine(0), NEIGE, laine(0), QUARTZ, laine(0));
            case "cendre" -> d < 8.4 ? (d > 7.4 ? de(Material.REDSTONE_BLOCK) : d > 3 && Math.abs(x) == Math.abs(z) ? OR : CHARBON) : c.palette(x, z, .1, argile(15), BRIQUE_NETHER, argile(7), NETHER, argile(15));
            case "bastion" -> d < 9.4 && ((d > 8.2) || rose(x, z)) ? argile(11) : (Math.floorMod(x, 8) == 0 || Math.floorMod(z, 8) == 0 ? de(Material.STONE, 6) : c.palette(x, z, .15, de(Material.STONE, 4), QUARTZ, de(Material.STONE, 4)));
            case "moussu" -> c.palette(x, z, .1, HERBE, HERBE, PODZOL, HERBE, TERRE_SECHE);
            default -> c.palette(x, z, .08, HERBE, HERBE, HERBE, TERRE_SECHE, HERBE);
        };
    }

    // Une rose des vents : quatre longues pointes, quatre courtes.
    static boolean rose(int x, int z) {
        int a = Math.abs(x), b = Math.abs(z), g = Math.max(a, b), p = Math.min(a, b);
        return p <= (7 - g) / 3 && g <= 7 || a == b && a <= 4;
    }

    static B mur(Chantier c, String id, int x, int y, int z, int sousLeHaut) {
        double b = c.bruit(x * .3 + y * .2, z * .3 - y * .15);
        switch (id) {
            case "ocre": {
                int[] strates = { 1, 4, 0, 1, 14, 4, 8, 12 };
                return sousLeHaut == 0 ? de(Material.SAND, 1) : (y + (int) (b * 2)) % 9 == 0 ? GRES_LISSE : argile(strates[Math.floorMod((y + (int) (b * 2)) / 2, strates.length)]);
            }
            case "givre": return sousLeHaut < 2 ? NEIGE : b < .3 ? GLACE : b < .55 ? de(Material.STONE, 5) : PIERRE;
            case "nuage": return sousLeHaut < 1 ? (b < .5 ? NEIGE : laine(0)) : b < .25 ? QUARTZ : laine(0);
            case "cendre": return b < .12 && sousLeHaut > 1 ? de(Material.QUARTZ_ORE) : b < .4 ? NETHER : b < .7 ? argile(15) : OBSIDIENNE;
            case "bastion": return sousLeHaut == 0 ? de(Material.STONE, 6) : y % 5 == 0 ? argile(11) : b < .5 ? de(Material.STONE, 4) : QUARTZ;
            case "moussu": return sousLeHaut == 0 ? HERBE : sousLeHaut < 3 ? TERRE : b < .4 ? de(Material.MOSSY_COBBLESTONE) : b < .6 ? PAVE : PIERRE;
            default: return sousLeHaut == 0 ? HERBE : sousLeHaut < 3 ? TERRE : b < .4 ? de(Material.STONE, 5) : PIERRE;
        }
    }

    // Hauteur du terrain en un point du mur (premier bloc vide), pour y planter quelque chose.
    static int dessus(Chantier c, int x, int z) { for (int y = SOL + 40; y > SOL; y--) if (!c.vide(x, y, z)) return y + 1; return SOL + 1; }

    static void parure(Chantier c, String id) {
        for (int k = 0; k < 46; k++) {
            double a = k * 2 * Math.PI / 46 + c.hasard.nextDouble() * .1, r = 1.2 + c.hasard.nextDouble() * .28;
            int x = (int) Math.round(Math.cos(a) * Cartes.AX * r), z = (int) Math.round(Math.sin(a) * Cartes.AZ * r);
            if (forme(x, z) < 1.14) continue;
            int y = dessus(c, x, z);
            if (y < SOL + 5) continue;
            switch (id) {
                case "ocre" -> { if (k % 3 == 0) c.palmier(x, y, z, 6 + c.hasard.nextInt(3), a); else if (k % 3 == 1) { c.bloc(x, y - 1, z, SABLE); for (int i = 0; i < 2 + k % 2; i++) c.bloc(x, y + i, z, Material.CACTUS); } }
                case "givre" -> c.sapin(x, y, z, 7 + c.hasard.nextInt(5), true);
                case "nuage" -> { if (k % 2 == 0) ruine(c, x, y, z, 4 + c.hasard.nextInt(5)); else c.boule(x, y, z, 3.5, 2, 3.5, laine(0), .2); }
                case "cendre" -> pointe(c, x, y - 2, z, 7 + c.hasard.nextInt(7), OBSIDIENNE, argile(15));
                case "bastion" -> { if (k % 2 == 0) mat(c, x, y, z, 9); }
                case "moussu" -> c.chene(x, y, z, 7 + c.hasard.nextInt(5), Material.LOG, 3, Material.LEAVES, 3);
                default -> { if (k % 3 == 2) c.sapin(x, y, z, 8 + c.hasard.nextInt(4), false); else c.chene(x, y, z, 6 + c.hasard.nextInt(4), Material.LOG, 0, Material.LEAVES, 0); }
            }
        }
        // Lumières au pied des falaises, encastrées : rien ne dépasse dans l'espace de jeu.
        for (int k = 0; k < 28; k++) {
            double a = k * 2 * Math.PI / 28;
            for (double r = .9; r < 1.2; r += .01) {
                int x = (int) Math.round(Math.cos(a) * Cartes.AX * r), z = (int) Math.round(Math.sin(a) * Cartes.AZ * r);
                if (forme(x, z) >= 1) { c.bloc(x, SOL + 3, z, id.equals("nuage") || id.equals("bastion") || id.equals("givre") ? MER : LUEUR); break; }
            }
        }
        Statues.arene(c, id);
    }

    static void ruine(Chantier c, int x, int y, int z, int h) {
        for (int i = -1; i < h; i++) c.bloc(x, y + i, z, i == h - 1 && h % 2 == 0 ? OR : COLONNE);
        c.bloc(x + 1, y, z, QUARTZ); c.bloc(x - 1, y, z, QUARTZ); c.bloc(x, y, z + 1, QUARTZ); c.bloc(x, y, z - 1, QUARTZ);
    }

    static void pointe(Chantier c, int x, int y, int z, int h, B a, B b) {
        for (int i = 0; i < h; i++) { int yi = y + i; double r = 2.2 * (1 - i / (double) h); c.disque(x, yi, z, r, (px, pz, d) -> (px + pz + yi) % 3 == 0 ? a : b); }
    }

    // Mât et pavillon à damier cobalt et or.
    static void mat(Chantier c, int x, int y, int z, int h) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.FENCE);
        for (int i = 1; i <= 6; i++) for (int k = 0; k < 4 - i / 4; k++) c.bloc(x, y + h - 1 - k - i / 5, z + i, laine((i / 2 + k / 2) % 2 == 0 ? 11 : 4));
    }

    // ---------- boxe ----------

    static void boxe(Chantier c, String id) {
        boolean wano = id.equals("dojo");
        for (int x = -16; x <= 16; x++) for (int z = -16; z <= 16; z++) {
            int m = Math.max(Math.abs(x), Math.abs(z));
            for (int y = SOL - 3; y < SOL; y++) c.bloc(x, y, z, wano ? CHENE_NOIR : GRES);
            B b;
            if (wano) b = m == 16 ? CHENE_NOIR : (Math.floorDiv(x + 16, 4) + Math.floorDiv(z + 16, 8)) % 2 == 0 ? BOULEAU : PLANCHE;
            else { double d = Math.sqrt(x * x + z * z); b = m == 16 ? argile(14) : d < 5 ? (d < 4 ? argile(4) : argile(1)) : c.palette(x, z, .2, SABLE, GRES_LISSE, SABLE); }
            c.bloc(x, SOL, z, b);
            if (m == 16) {
                boolean coin = Math.abs(x) == 16 && Math.abs(z) == 16;
                for (int h = 1; h <= (coin ? 6 : 3); h++) c.bloc(x, SOL + h, z, wano ? (coin ? de(Material.LOG_2, 1) : h == 1 ? SAPIN : verre(0)) : coin ? COLONNE : h == 1 ? GRES_TAILLE : de(Material.IRON_FENCE));
                if (coin) c.bloc(x, SOL + 7, z, LUEUR);
            }
        }
        if (wano) {
            // Toit de tuiles relevé aux coins, autour de l'arène (le ciel reste ouvert), et cerisiers.
            for (int k = 0; k < 5; k++) { int m = 17 + k, y = SOL + 8 - k + (k == 4 ? 1 : 0);
                for (int i = -m; i <= m; i++) for (int s = -1; s <= 1; s += 2) { c.bloc(i, y, s * m, argile(14)); c.bloc(s * m, y, i, argile(14)); if (k == 0) { c.bloc(i, y + 1, s * m, CHENE_NOIR); c.bloc(s * m, y + 1, i, CHENE_NOIR); } } }
            ile(c, 36, 4, HERBE, TERRE);
            for (int k = 0; k < 10; k++) { double a = k * Math.PI / 5 + .3; cerisier(c, (int) (Math.cos(a) * 29), SOL + 1, (int) (Math.sin(a) * 29), 6 + k % 3); }
        } else {
            // Gradins du Colisée, pleins de monde.
            for (int k = 0; k < 9; k++) c.anneau(0, SOL + 2 + k, 0, 25 + k, 38, k % 3 == 2 ? argile(4) : GRES_LISSE);
            c.anneau(0, SOL, 0, 0, 38, GRES); c.anneau(0, SOL + 1, 0, 24, 38, GRES_TAILLE);
            for (int x = -16; x <= 16; x++) for (int z = -16; z <= 16; z++) { double d = Math.sqrt(x * x + z * z); int m = Math.max(Math.abs(x), Math.abs(z)); if (m < 16) c.bloc(x, SOL, z, d < 5 ? (d < 4 ? argile(4) : argile(1)) : c.palette(x, z, .2, SABLE, GRES_LISSE, SABLE)); }
            for (int k = 0; k < 9; k++) for (int i = 0; i < 90; i++) { double a = i * Math.PI / 45 + k * .3; if (c.hasard.nextDouble() < .55) c.bloc((int) Math.round(Math.cos(a) * (25.6 + k)), SOL + 3 + k, (int) Math.round(Math.sin(a) * (25.6 + k)), laine(c.hasard.nextInt(15))); }
            for (int i = 0; i < 20; i++) { double a = i * Math.PI / 10; int x = (int) Math.round(Math.cos(a) * 37), z = (int) Math.round(Math.sin(a) * 37); for (int h = 0; h < 7; h++) c.bloc(x, SOL + 11 + h, z, COLONNE); c.bloc(x, SOL + 18, z, i % 2 == 0 ? LUEUR : OR); }
        }
        Statues.boxe(c, id);
    }

    static void cerisier(Chantier c, int x, int y, int z, int h) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.LOG_2, 1);
        for (int k = 0; k < 4; k++) c.boule(x + c.hasard.nextInt(5) - 2, y + h + c.hasard.nextInt(3) - 1, z + c.hasard.nextInt(5) - 2, 2.6, 1.9, 2.6, laine(6), .35);
        for (int k = 0; k < 14; k++) { int a = x + c.hasard.nextInt(9) - 4, b = z + c.hasard.nextInt(9) - 4; if (c.vide(a, y, b) && !c.vide(a, y - 1, b)) c.bloc(a, y, b, Material.CARPET, 6); }
    }

    static void ile(Chantier c, double r, int vide, B haut, B bas) {
        for (int i = 0; i < 12; i++) { int y = SOL - i; double ri = r * Math.pow(1 - i / 12.0, .5);
            B b = i == 0 ? haut : i < 4 ? bas : PIERRE;
            c.disque(0, y, 0, ri + 1, (x, z, d) -> d > ri + c.bruit(x * .3, z * .3) * 2 - 1 || !c.vide(x, y, z) ? null : b); }
    }

    // ---------- sumo ----------

    static void sumo(Chantier c, String id, int r) {
        double rr = r + .4;
        c.disque(0, SOL, 0, rr, (x, z, d) -> switch (id) {
            case "ponton" -> d > rr - 1.2 ? CHENE_NOIR : Math.floorMod(x, 3) == 0 ? SAPIN : PLANCHE;
            case "fosse" -> d > rr - 1.2 ? OBSIDIENNE : d < 2 ? de(Material.REDSTONE_BLOCK) : (int) d % 2 == 0 ? BRIQUE_NETHER : argile(14);
            case "mangrove" -> d > rr - 1.2 ? argile(13) : d < 2 ? argile(3) : (int) d % 2 == 0 ? argile(5) : argile(4);
            default -> d > rr - 1.2 ? de(Material.PRISMARINE, 2) : d < 3 ? MER : (int) d % 3 == 0 ? QUARTZ : de(Material.PRISMARINE, 1);
        });
        B haut = switch (id) { case "ponton" -> SAPIN; case "fosse" -> BRIQUE_NETHER; case "mangrove" -> de(Material.LOG, 3); default -> de(Material.PRISMARINE, 2); };
        B bas = switch (id) { case "ponton" -> CHENE_NOIR; case "fosse" -> OBSIDIENNE; case "mangrove" -> de(Material.LOG, 3); default -> de(Material.PRISMARINE, 0); };
        c.racine(0, SOL - 1, 0, r - .6, 14, haut, bas);
        // La mer (ou la lave de la fosse) dessous, et ce qui en sort autour.
        B mer = id.equals("fosse") ? LAVE : EAU;
        c.disque(0, SOL - 15, 0, 50, id.equals("fosse") ? NETHER : SABLE);
        c.disque(0, SOL - 14, 0, 50, (x, z, d) -> c.vide(x, SOL - 14, z) ? (d > 49 ? (id.equals("fosse") ? OBSIDIENNE : de(Material.PRISMARINE, 2)) : mer) : null);
        for (int k = 0; k < 9; k++) {
            double a = k * 2 * Math.PI / 9 + .2; int x = (int) Math.round(Math.cos(a) * 26), z = (int) Math.round(Math.sin(a) * 26);
            switch (id) {
                case "fosse" -> { pointe(c, x, SOL - 14, z, 20 + k % 4 * 4, OBSIDIENNE, BRIQUE_NETHER); }
                case "mangrove" -> { int cime = SOL + 8 + k % 3 * 5; for (int y = SOL - 8; y < cime; y++) c.disque(x, y, z, 1.4, de(Material.LOG, 3));
                    for (int q = 0; q < 6; q++) for (int i = 0; i < 8; i++) { double e = q * Math.PI / 3; c.bloc(x + (int) Math.round(Math.cos(e) * (1 + i * .7)), SOL - 7 - i, z + (int) Math.round(Math.sin(e) * (1 + i * .7)), Material.LOG, 3); }
                    c.boule(x, cime + 1, z, 7, 3, 7, de(Material.LEAVES, 3 | 4), .3);
                    for (int q = 0; q < 3; q++) { int lx = x + q * 3 - 3, lz = z + (q % 2 == 0 ? 3 : -3); for (int i = 0; i < 3 + q; i++) c.bloc(lx, cime - 2 - i, lz, Material.FENCE); c.bloc(lx, cime - 5 - q, lz, LUEUR); } }
                case "ponton" -> { if (k % 3 == 0) barque(c, (int) (Math.cos(a) * 20), SOL - 13, (int) (Math.sin(a) * 20)); }
                default -> pointe(c, x, SOL - 14, z, 26 + k % 3 * 5, PIERRE, de(Material.STONE, 5));
            }
        }
        Statues.sumo(c, id);
    }

    static int py(int x, int z) { return x + z & 1; }

    static void barque(Chantier c, int x, int y, int z) {
        for (int i = -4; i <= 4; i++) { int l = Math.abs(i) == 4 ? 0 : Math.abs(i) == 3 ? 1 : 2; for (int j = -l; j <= l; j++) { c.bloc(x + i, y, z + j, SAPIN); if (Math.abs(j) == l || Math.abs(i) == 4) c.bloc(x + i, y + 1, z + j, CHENE_NOIR); } }
        for (int h = 1; h < 9; h++) c.bloc(x, y + h, z, Material.LOG, 1);
        for (int h = 3; h < 8; h++) for (int j = -2; j <= 2; j++) c.bloc(x + 1, y + h, z + j, laine(h % 2 == 0 ? 0 : 14));
    }

    // ---------- pont ----------

    static void pont(Chantier c, String id) {
        boolean albatre = id.equals("albatre");
        for (int z = -21; z <= 21; z++) c.bloc(0, SOL, z, argile(z == 0 ? 0 : z < 0 ? 14 : 11));
        for (int s = -1; s <= 1; s += 2) {
            int camp = s < 0 ? 14 : 11;
            for (int x = -8; x <= 8; x++) for (int z = 22; z <= 38; z++) {
                boolean trou = x >= -2 && x <= 2 && z >= 26 && z <= 30, bordTrou = !trou && x >= -3 && x <= 3 && z >= 25 && z <= 31, bord = Math.abs(x) == 8 || z == 22 || z == 38;
                if (Math.abs(x) == 8 && (z == 22 || z == 38)) continue;
                if (trou) continue;
                c.bloc(x, SOL, s * z, bordTrou ? argile(camp) : bord ? (albatre ? QUARTZ_TAILLE : de(Material.STONE, 6)) : albatre ? (Math.floorMod(x + z, 4) == 0 ? de(Material.STONE, 4) : QUARTZ) : (Math.floorMod(x + z, 2) == 0 ? de(Material.PRISMARINE, 1) : BRIQUE));
                int prof = 3 + (int) (c.bruit(x * .4, z * .4 + s) * 6) - (bord ? 2 : 0);
                for (int y = 1; y <= prof; y++) c.bloc(x, SOL - y, s * z, albatre ? (y < 3 ? de(Material.STONE, 4) : PIERRE) : y < 3 ? BRIQUE : PAVE);
                if (bordTrou && Math.abs(x) == 3 && (z == 25 || z == 31)) c.bloc(x, SOL, s * z, MER);
            }
            // Le fond du but : la couleur du camp, qu'on voit de loin.
            for (int x = -3; x <= 3; x++) for (int z = 25; z <= 31; z++) if (x == -3 || x == 3 || z == 25 || z == 31) for (int y = 1; y <= 3; y++) c.bloc(x, SOL - y, s * z, laine(camp));
            for (int x = -8; x <= 8; x += 16) for (int z = 24; z <= 36; z += 12) { for (int h = 1; h < 5; h++) c.bloc(x, SOL + h, s * z, albatre ? COLONNE : de(Material.COBBLE_WALL)); c.bloc(x, SOL + 5, s * z, albatre ? MER : LUEUR); }
            if (albatre) {
                // Une grande arche blanche derrière chaque base, un soleil à sa clé.
                for (int e = 0; e < 4; e++) for (int x = -17; x <= 17; x++) for (int h = -8; h <= 30; h++) {
                    double d = h < 10 ? Math.abs(x) : Math.hypot(x, h - 10);
                    if (d >= 12 && d <= 17) c.bloc(x, SOL + h, s * (50 + e), h < 10 && h % 5 == 0 ? QUARTZ_TAILLE : d > 16 || d < 13 ? COLONNE : QUARTZ);
                }
                for (int x = -4; x <= 4; x++) for (int h = -4; h <= 4; h++) { double d = Math.hypot(x, h); if (d < 2.6 || d < 4.6 && (x == 0 || h == 0 || Math.abs(x) == Math.abs(h))) c.bloc(x, SOL + 24 + h, s * 49, d < 2.6 ? OR : argile(camp)); }
            } else for (int k = 0; k < 4; k++) maison(c, (k < 2 ? -1 : 1) * (k % 2 == 0 ? 20 : 27), SOL - 8, s * (k % 2 == 0 ? 47 : 38), 4, 6 + k * 2, new int[] { 0, 4, 1, 3 }[k], 14);
        }
        if (!albatre) c.disque(0, SOL - 9, 0, 58, (x, z, d) -> Math.abs(x) < 34 && Math.abs(z) < 58 && Math.abs(x) > 15 && c.vide(x, SOL - 9, z) ? (Math.floorMod(z, 14) < 3 ? BRIQUE : null) : null);
        Statues.pont(c, id);
    }

    // Petite maison à colombages : murs clairs, toit en pente.
    static void maison(Chantier c, int x, int y, int z, int r, int h, int mur, int toit) {
        for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) {
            boolean bord = Math.abs(i) == r || Math.abs(j) == r, coin = Math.abs(i) == r && Math.abs(j) == r;
            c.bloc(x + i, y - 1, z + j, BRIQUE);
            for (int k = 0; k < h; k++) if (bord) c.bloc(x + i, y + k, z + j, coin ? de(Material.LOG, 1) : k % 4 == 2 && (Math.abs(i) == 1 || Math.abs(j) == 1) ? verre(4) : k % 4 == 0 ? SAPIN : argile(mur));
            c.bloc(x + i, y + h - 1, z + j, SAPIN);
        }
        for (int k = 0; k <= r + 1; k++) for (int j = -r - 1; j <= r + 1; j++) { c.bloc(x - r - 1 + k, y + h + k, z + j, argile(toit)); c.bloc(x + r + 1 - k, y + h + k, z + j, argile(toit)); if (Math.abs(j) == r) for (int i = -r + k; i <= r - k; i++) c.bloc(x + i, y + h + k, z + j, argile(mur)); }
    }

    // ---------- lits ----------

    static void lits(Chantier c, String id) {
        boolean hameau = id.equals("hameau");
        for (int s = -1; s <= 1; s += 2) {
            int zc = s * 29, camp = s;
            for (int i = 0; i < 12; i++) { int y = SOL - i, k = i; double ri = 13.5 * Math.pow(1 - i / 12.0, .6);
                c.disque(0, y, zc, ri + 1, (x, z, d) -> d > ri + c.bruit(x * .4, z * .4) * 2 - 1 ? null : k == 0 ? (hameau ? c.palette(x, z, .15, HERBE, HERBE, PODZOL) : c.palette(x, z, .2, argile(4), GRES_LISSE, argile(0))) : k < 3 ? (hameau ? TERRE : GRES) : PIERRE); }
            for (int k = 0; k < 5; k++) { double a = (k - 2) * .62 + s * Math.PI / 2; int x = (int) Math.round(Math.cos(a) * 11.5), z = zc + (int) Math.round(Math.sin(a) * 11.5);
                if (Math.abs(x) < 5) continue;
                if (hameau) c.chene(x, SOL + 1, z, 5, Material.LOG, 2, Material.LEAVES, 2); else { for (int h = 1; h < 4; h++) c.bloc(x, SOL + h, z, COLONNE); c.boule(x, SOL + 5, z, 1.5, 1.2, 1.5, de(Material.LEAVES, 4), .2); } }
            for (int x = -4; x <= 4; x += 8) { c.bloc(x, SOL + 1, camp * 22, Material.FENCE); c.bloc(x, SOL + 2, camp * 22, LUEUR); }
            // Une allée du camp vers le milieu.
            for (int z = 7; z <= 18; z++) for (int x = -2; x <= 2; x++) { c.bloc(x, SOL, s * z, Math.abs(x) == 2 ? SAPIN : z % 3 == 0 ? laine(s < 0 ? 14 : 11) : PLANCHE); if (Math.abs(x) == 2 && z % 4 == 0) c.bloc(x, SOL - 1, s * z, Material.LOG, 1); }
            Cartes.lit(c, s < 0 ? 0 : 1, 34, true);
        }
        c.disque(0, SOL, 0, 7.3, (x, z, d) -> d > 6.4 ? (hameau ? PAVE : argile(14)) : d < 2.5 ? OR : hameau ? HERBE : argile(4));
        c.racine(0, SOL - 1, 0, 6.5, 8, hameau ? TERRE : GRES, PIERRE);
        for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 2; k++) maison(c, (k == 0 ? -1 : 1) * 28, SOL - 4, s * (22 + k * 14), 4, 6 + k * 3, hameau ? 0 : new int[] { 4, 6 }[k], hameau ? 14 : 1);
        Statues.lits(c, id);
    }

    // ---------- petites cartes ----------

    static void spleef(Chantier c) {
        c.disque(0, SOL, 0, 19.4, NEIGE);
        // Un lac pris dans la glace, au fond d'un cirque de neige.
        for (int i = 0; i < 6; i++) { int k = i; c.disque(0, SOL - 12 + i, 0, 33, (x, z, d) -> d < 25 - k * .4 ? null : k == 5 ? NEIGE : c.bruit(x * .3, z * .3 + k) < .5 ? PIERRE : GLACE); }
        c.disque(0, SOL - 13, 0, 27, PIERRE);
        c.disque(0, SOL - 12, 0, 25, (x, z, d) -> Math.abs(c.relief(x * .12, z * .12) - .5) < .025 ? laine(3) : GLACE);
        for (int k = 0; k < 22; k++) { double a = k * Math.PI / 11 + .2; int x = (int) Math.round(Math.cos(a) * 29), z = (int) Math.round(Math.sin(a) * 29); if (k % 3 == 0) pointe(c, x, SOL - 7, z, 11 + k % 4 * 3, GLACE, verre(3)); else c.sapin(x, SOL - 6, z, 7 + k % 5, true); }
        Statues.spleef(c);
    }

    static void baton(Chantier c) {
        c.disque(0, SOL, 0, 4.4, (x, z, d) -> d > 3.4 ? CHENE_NOIR : d < 1.5 ? argile(10) : BRIQUE);
        c.racine(0, SOL - 1, 0, 3.6, 8, BRIQUE, PAVE);
        for (int s = -1; s <= 1; s += 2) { int camp = s < 0 ? 14 : 11; c.disque(0, SOL, s * 12, 2.6, (x, z, d) -> d > 1.8 ? argile(camp) : BRIQUE); c.racine(0, SOL - 1, s * 12, 2, 7, BRIQUE, PAVE); }
        for (int k = 0; k < 12; k++) { double a = k * Math.PI / 6 + .25; int x = (int) Math.round(Math.cos(a) * 24), z = (int) Math.round(Math.sin(a) * 27); c.disque(x, SOL - 6, z, 3.4, de(Material.DIRT, 2)); c.racine(x, SOL - 7, z, 3, 7, TERRE, PIERRE); arbreMort(c, x, SOL - 5, z, 8 + k % 4 * 2); }
        Statues.baton(c);
    }

    static void arbreMort(Chantier c, int x, int y, int z, int h) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.LOG_2, 1);
        for (int k = 0; k < 4; k++) { double a = k * Math.PI / 2 + c.hasard.nextDouble(); int y0 = y + h / 2 + k; for (int i = 1; i < 5; i++) c.bloc(x + (int) Math.round(Math.cos(a) * i), y0 + i / 2, z + (int) Math.round(Math.sin(a) * i), Material.LOG_2, 13); }
    }

    static void perles(Chantier c) {
        c.disque(0, SOL, 0, 14, (x, z, d) -> d > 12.5 + c.bruit(x * .5, z * .5) * 2 - 1 || (Math.abs(x) == 6 && Math.abs(z) < 3) ? null : c.palette(x, z, .2, argile(14), argile(1), de(Material.RED_SANDSTONE), argile(14)));
        c.racine(0, SOL - 1, 0, 12, 12, de(Material.RED_SANDSTONE), argile(14));
        for (int s = -1; s <= 1; s += 2) for (int h = 1; h <= 4; h++) { c.bloc(s * 4, SOL + h, s * 4, h == 4 ? LUEUR : de(Material.RED_SANDSTONE, 1)); }
        for (int k = 0; k < 14; k++) { double a = k * Math.PI / 7; int x = (int) Math.round(Math.cos(a) * 31), z = (int) Math.round(Math.sin(a) * 31); pointe(c, x, SOL - 16, z, 26 + k % 5 * 4, argile(14), argile(1)); }
        Statues.perles(c);
    }

    // ---------- hikabrain ----------

    // Le couloir de Funcraft : un mur de grès d'un bloc de large au-dessus du vide, entre des murs d'obsidienne.
    // Détroit : d'un seul tenant, entre deux falaises. Fort : deux forts ouverts l'un vers l'autre, la mer au milieu.
    static void hika(Chantier c, String id, int lit) {
        boolean fort = id.equals("fort");
        int fond = lit + 7, ouvert = fort ? 12 : 0, bas = SOL - 15, haut = SOL + 13;
        c.disque(0, bas - 1, 0, 58, fort ? de(Material.PRISMARINE) : argile(15));
        c.disque(0, bas, 0, 58, EAU);
        for (int s = -1; s <= 1; s += 2) {
            int camp = s < 0 ? 14 : 11;
            for (int z = s < 0 ? 1 : ouvert; z <= fond; z++) {
                if (z < ouvert) continue;
                for (int y = bas; y <= haut; y++) for (int x = -6; x <= 6; x += 12) c.bloc(x, y, s * z, murHika(z, y, camp, fort));
            }
            for (int x = -6; x <= 6; x++) for (int y = bas; y <= haut; y++) c.bloc(x, y, s * fond, Math.abs(x) == 6 ? OBSIDIENNE : fondHika(x, y, camp));
            if (fort) fortin(c, s, ouvert, fond, haut, camp); else falaise(c, s, fond, haut);
            // Le lit, posé dans le pont, sur son pilier ; au-dessus, la plateforme de verre où l'on revient.
            for (int z = lit - 1; z <= lit; z++) for (int y = 1; y <= 7; y++) c.bloc(0, SOL - y, s * z, y == 7 ? MER : argile(camp));
            int sens = s < 0 ? 2 : 0;
            c.bloc(0, SOL, s * lit, de(Material.BED_BLOCK, sens | 8));
            c.bloc(0, SOL, s * (lit - 1), de(Material.BED_BLOCK, sens));
            int l = fort ? 3 : 2;
            for (int x = -l; x <= l; x++) for (int z = lit - 1; z <= lit + 3; z++) c.bloc(x, SOL + 3, s * z, verre(camp));
        }
        for (int z = -lit + 2; z <= lit - 2; z++) for (int y = 0; y < 7; y++) c.bloc(0, SOL - y, z, z == 0 && y == 0 ? OBSIDIENNE : GRES_LISSE);
        Statues.hika(c, id);
    }

    // Un mur du couloir, vu de l'intérieur : obsidienne, pilastres, et par travée un losange à la couleur du camp autour d'une lampe.
    static B murHika(int z, int y, int camp, boolean fort) {
        int h = y - SOL, p = Math.floorMod(z, 8);
        if (h == 13) return fort ? (p % 2 == 0 ? BRIQUE_NETHER : Chantier.AIR) : OBSIDIENNE;
        if (h == 12 || h == -3) return BRIQUE_NETHER;
        B lampe = camp == 11 ? MER : LUEUR;
        if (p == 4) return h == -8 ? lampe : BRIQUE_NETHER;
        int d = Math.abs(p < 4 ? p : p - 8) + Math.abs(h - 8);
        return d == 0 ? lampe : d == 2 ? laine(camp) : OBSIDIENNE;
    }

    // Le mur derrière le lit : une ancre à la couleur du camp.
    static final String[] ANCRE = {
        "....###....",
        "....#.#....",
        "....###....",
        "..#######..",
        ".....#.....",
        ".....#.....",
        "#....#....#",
        "##...#...##",
        ".##..#..##.",
        "..#######..",
        "....###....",
    };

    static B fondHika(int x, int y, int camp) {
        int l = SOL + 11 - y;
        if (y >= SOL + 12) return BRIQUE_NETHER;
        if (l < ANCRE.length && ANCRE[l].charAt(x + 5) == '#') return laine(camp);
        return y == SOL - 3 ? BRIQUE_NETHER : OBSIDIENNE;
    }

    // Dehors, d'un côté du détroit : une falaise noire qui descend dans la mer, ses pins et ses coulées de lave.
    static void falaise(Chantier c, int s, int fond, int haut) {
        for (int x = -34; x <= 34; x++) for (int z = s < 0 ? 1 : 0; z <= fond + 16; z++) {
            int a = Math.abs(x);
            if (a <= 6 && z <= fond) continue;
            double loin = Math.hypot(Math.max(0, a - 7), Math.max(0, z - fond)), r = c.relief(x * .1, s * z * .1), large = 13 + r * 12;
            if (loin > large) continue;
            double t = loin / large;
            int h = (int) Math.round(haut - SOL + 1 + r * 7 * Math.min(1, loin / 5) - t * t * 26);
            for (int y = SOL - 16; y <= SOL + h; y++) {
                double b = c.bruit(x * .3 + y * .2, s * z * .3 - y * .15);
                c.bloc(x, y, s * z, y == SOL + h && t < .55 ? (b < .45 ? HERBE : PODZOL) : b < .35 ? OBSIDIENNE : b < .6 ? argile(15) : b < .8 ? CHARBON : argile(7));
            }
        }
        for (int k = 0; k < 9; k++) {
            int x = (k % 2 == 0 ? -1 : 1) * (11 + c.hasard.nextInt(7)), z = s * (3 + k * 4 + c.hasard.nextInt(3)), y = dessus(c, x, z);
            if (y > SOL + 8) c.sapin(x, y, z, 8 + c.hasard.nextInt(6), false);
        }
    }

    // Un fort en U : murs épais, tours rondes aux angles, canons vers la mer et pavillons.
    static void fortin(Chantier c, int s, int ouvert, int fond, int haut, int camp) {
        for (int z = ouvert; z <= fond + 5; z++) for (int x = -12; x <= 12; x++) {
            int a = Math.abs(x);
            if (a <= 6 && z <= fond) continue;
            boolean face = a == 12 || z == ouvert || z == fond + 5;
            for (int y = SOL - 16; y <= haut - 1; y++) if (face || y == haut - 1) c.bloc(x, y, s * z, y == haut - 1 && !face ? CHENE_NOIR : y % 6 == 0 ? BRIQUE_NETHER : c.bruit(x * .4 + y * .3, z * .4) < .4 ? argile(15) : OBSIDIENNE);
            if (face && (x + z & 1) == 0) c.bloc(x, haut, s * z, BRIQUE_NETHER);
            // Sabords : une gueule de canon qui sort du flanc.
            if (a == 12 && z % 5 == 0 && z > ouvert + 3) for (int e = 0; e < 3; e++) c.bloc(x > 0 ? 12 + e : -12 - e, SOL + 3, s * z, e == 0 ? argile(camp) : CHARBON);
        }
        for (int x = -12; x <= 12; x += 24) for (int z = ouvert + 2; z <= fond + 5; z += fond + 3 - ouvert) {
            int cx = x, cz = s * z, y0 = haut + 6;
            for (int y = SOL - 16; y <= y0; y++) { int yy = y; c.disque(cx, y, cz, y > y0 - 2 ? 4.4 : 3.6, (px, pz, d) -> Math.abs(px) <= 6 ? null : yy == y0 ? (d > 3.4 && (px + pz & 1) == 0 ? BRIQUE_NETHER : null) : yy == y0 - 1 ? BRIQUE_NETHER : yy % 6 == 0 ? argile(camp) : c.bruit(px * .4 + yy * .3, pz * .4) < .4 ? argile(15) : OBSIDIENNE); }
            c.bloc(cx, y0, cz, LUEUR);
            for (int h = 1; h <= 9; h++) c.bloc(cx, y0 + h, cz, Material.FENCE);
            for (int i = 1; i <= 5; i++) for (int k = 0; k < 4 - i / 3; k++) c.bloc(cx + (x > 0 ? i : -i), y0 + 9 - k - i / 3, cz, laine(k == 1 && i < 4 ? 0 : camp));
        }
        // Le rocher sous le fort, pas devant : on ne doit pas pouvoir y tomber sans mourir.
        for (int k = 0; k < 14; k++) { double a = k * Math.PI / 7; int x = (int) Math.round(Math.cos(a) * 17), z = (int) Math.round(Math.sin(a) * 15) + (ouvert + fond) / 2 + 3; if (z >= ouvert + 4) c.boule(x, SOL - 14, s * z, 4 + k % 3, 2 + k % 4, 4, k % 2 == 0 ? PIERRE : de(Material.MOSSY_COBBLESTONE), .2); }
        barque(c, s * 26, SOL - 15, s * 5);
    }

    static void mlg(Chantier c) {
        for (int s = -1; s <= 1; s += 2) {
            int camp = s < 0 ? 14 : 11;
            for (int x = -3; x <= 3; x++) for (int z = 13; z <= 21; z++) {
                if (Math.abs(x) == 3 && (z == 13 || z == 21)) continue;
                c.bloc(x, SOL, s * z, Math.abs(x) == 3 || z == 13 || z == 21 ? argile(camp) : (x + z) % 2 == 0 ? BRIQUE : de(Material.STONE, 6));
                for (int y = 1; y < 3 + c.bruit(x * .5, z * .5) * 4; y++) c.bloc(x, SOL - y, s * z, PAVE);
            }
            Cartes.lit(c, s < 0 ? 0 : 1, 20, false);
        }
        for (int k = 0; k < 6; k++) maison(c, (k < 3 ? -1 : 1) * 22, SOL - 8, -26 + k % 3 * 26, 4, 8 + k % 2 * 4, new int[] { 0, 4, 8 }[k % 3], 14);
        // Le phare.
        for (int h = -9; h < 24; h++) { int y = h; c.disque(26, SOL + h, 14, 3.6 - h * .05, (x, z, d) -> Math.floorMod(y, 8) < 4 ? argile(14) : QUARTZ); }
        c.disque(26, SOL + 24, 14, 3.6, SAPIN); for (int h = 25; h < 28; h++) c.disque(26, SOL + h, 14, 1.6, MER); c.disque(26, SOL + 28, 14, 2.6, argile(14)); c.disque(26, SOL + 29, 14, 1.4, argile(14));
        Statues.mlg(c);
    }

    // ---------- étages ----------

    // Des plateformes au-dessus d'un tourbillon. Neuves, elles sont de couleurs froides : le jaune, l'orange et le
    // rouge ne veulent dire que l'usure (Etages). Rien où se poser à portée d'un saut depuis leur bord.
    static void maelstrom(Chantier c) {
        int[][] froids = { { 10, 2 }, { 11, 9 }, { 9, 3 }, { 3, 0 } };
        for (int e = 0; e < Etages.ETAGES; e++) {
            int[] f = froids[e % froids.length];
            c.disque(0, Etages.sol(e), 0, Etages.RAYON + .4, (x, z, d) -> laine(d > Etages.RAYON - .6 || (int) Math.round(d) % 5 == 0 ? f[1] : f[0]));
        }
        // La mer, puis l'entonnoir : trois bras d'écume qui s'enroulent jusqu'à l'œil.
        c.disque(0, SOL - 15, 0, 74, SABLE);
        c.disque(0, SOL - 14, 0, 74, EAU); c.disque(0, SOL - 13, 0, 74, EAU);
        c.disque(0, SOL - 13, 0, 40, (x, z, d) -> {
            int creux = (int) Math.round(18 * Math.pow(1 - d / 40.5, 1.6));
            double bras = Math.sin(3 * Math.atan2(z, x) + 9 * Math.log(d + 3));
            B b = d < 3 ? OBSIDIENNE : bras > .82 ? NEIGE : bras > .5 ? laine(3) : bras > -.2 ? argile(11) : bras > -.7 ? de(Material.LAPIS_BLOCK) : laine(11);
            for (int y = SOL - 13; y > SOL - 13 - creux; y--) c.bloc(x, y, z, Chantier.AIR);
            for (int k = 0; k < 3; k++) c.bloc(x, SOL - 13 - creux - k, z, b);
            return null;
        });
        for (int k = 0; k < 9; k++) {
            double a = Math.PI * (1.1 + k * .1), r = 56 + k % 3 * 5;
            pointe(c, (int) Math.round(Math.cos(a) * r), SOL - 15, (int) Math.round(Math.sin(a) * r), 16 + k % 4 * 6, PIERRE, de(Material.STONE, 5));
        }
        for (int k = 0; k < 3; k++) barque(c, -26 + k * 26, SOL - 12, -50 - k % 2 * 6);
        Lobby.galion(c, -4, SOL - 13, 64);
        Statues.maelstrom(c);
    }
}
