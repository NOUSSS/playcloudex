package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Le décor des cartes, sur le thème de One Piece. Aucune règle de jeu ici : l'espace de jeu et les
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
        boolean build = id.equals("elbaf") || id.equals("littlegarden");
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
        return switch (id) { case "alubarna" -> GRES; case "drum" -> TERRE; case "skypiea" -> laine(0); case "onigashima" -> NETHER; case "marineford" -> BRIQUE; default -> TERRE; };
    }

    static B sol(Chantier c, String id, int x, int z) {
        double d = Math.sqrt(x * x + z * z);
        return switch (id) {
            case "alubarna" -> d < 9.4 ? (d > 8.4 ? GRES_TAILLE : d < 2.5 ? argile(1) : (Math.floorMod((int) Math.round(Math.atan2(z, x) * 8 / Math.PI), 2) == 0 ? GRES_LISSE : argile(4)))
                : c.palette(x, z, .09, SABLE, SABLE, GRES_LISSE, SABLE, de(Material.SAND, 1));
            case "drum" -> d < 8.4 ? (d > 7.4 ? de(Material.STONE, 4) : (Math.abs(x) < 2 || Math.abs(z) < 2 ? argile(6) : NEIGE)) : c.palette(x, z, .1, NEIGE, NEIGE, laine(0), NEIGE, argile(0));
            case "skypiea" -> d < 9.4 ? (d > 8.4 ? OR : Math.abs(Math.abs(x) - Math.abs(z)) < 1 ? OR : QUARTZ) : c.palette(x, z, .08, laine(0), NEIGE, laine(0), QUARTZ, laine(0));
            case "onigashima" -> d < 8.4 ? (d > 7.4 ? de(Material.REDSTONE_BLOCK) : d > 3 && Math.abs(x) == Math.abs(z) ? OR : CHARBON) : c.palette(x, z, .1, argile(15), BRIQUE_NETHER, argile(7), NETHER, argile(15));
            case "marineford" -> d < 9.4 && ((d > 8.2) || marine(x, z)) ? argile(11) : (Math.floorMod(x, 8) == 0 || Math.floorMod(z, 8) == 0 ? de(Material.STONE, 6) : c.palette(x, z, .15, de(Material.STONE, 4), QUARTZ, de(Material.STONE, 4)));
            case "littlegarden" -> c.palette(x, z, .1, HERBE, HERBE, PODZOL, HERBE, TERRE_SECHE);
            default -> c.palette(x, z, .08, HERBE, HERBE, HERBE, TERRE_SECHE, HERBE);
        };
    }

    // La mouette de la Marine, vue du ciel : deux ailes en arc.
    static boolean marine(int x, int z) {
        int a = Math.abs(x);
        return a <= 6 && (z == -2 + (a < 1 ? 2 : a < 3 ? 0 : a < 5 ? -1 : 0) || z == -1 + (a < 1 ? 2 : a < 3 ? 0 : a < 5 ? -1 : 0));
    }

    static B mur(Chantier c, String id, int x, int y, int z, int sousLeHaut) {
        double b = c.bruit(x * .3 + y * .2, z * .3 - y * .15);
        switch (id) {
            case "alubarna": {
                int[] strates = { 1, 4, 0, 1, 14, 4, 8, 12 };
                return sousLeHaut == 0 ? de(Material.SAND, 1) : (y + (int) (b * 2)) % 9 == 0 ? GRES_LISSE : argile(strates[Math.floorMod((y + (int) (b * 2)) / 2, strates.length)]);
            }
            case "drum": return sousLeHaut < 2 ? NEIGE : b < .3 ? GLACE : b < .55 ? de(Material.STONE, 5) : PIERRE;
            case "skypiea": return sousLeHaut < 1 ? (b < .5 ? NEIGE : laine(0)) : b < .25 ? QUARTZ : laine(0);
            case "onigashima": return b < .12 && sousLeHaut > 1 ? de(Material.QUARTZ_ORE) : b < .4 ? NETHER : b < .7 ? argile(15) : OBSIDIENNE;
            case "marineford": return sousLeHaut == 0 ? de(Material.STONE, 6) : y % 5 == 0 ? argile(11) : b < .5 ? de(Material.STONE, 4) : QUARTZ;
            case "littlegarden": return sousLeHaut == 0 ? HERBE : sousLeHaut < 3 ? TERRE : b < .4 ? de(Material.MOSSY_COBBLESTONE) : b < .6 ? PAVE : PIERRE;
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
                case "alubarna" -> { if (k % 3 == 0) c.palmier(x, y, z, 6 + c.hasard.nextInt(3), a); else if (k % 3 == 1) { c.bloc(x, y - 1, z, SABLE); for (int i = 0; i < 2 + k % 2; i++) c.bloc(x, y + i, z, Material.CACTUS); } }
                case "drum" -> c.sapin(x, y, z, 7 + c.hasard.nextInt(5), true);
                case "skypiea" -> { if (k % 2 == 0) ruine(c, x, y, z, 4 + c.hasard.nextInt(5)); else c.boule(x, y, z, 3.5, 2, 3.5, laine(0), .2); }
                case "onigashima" -> pointe(c, x, y - 2, z, 7 + c.hasard.nextInt(7), OBSIDIENNE, argile(15));
                case "marineford" -> { if (k % 2 == 0) mat(c, x, y, z, 9); }
                case "littlegarden" -> c.chene(x, y, z, 7 + c.hasard.nextInt(5), Material.LOG, 3, Material.LEAVES, 3);
                default -> { if (k % 3 == 2) c.sapin(x, y, z, 8 + c.hasard.nextInt(4), false); else c.chene(x, y, z, 6 + c.hasard.nextInt(4), Material.LOG, 0, Material.LEAVES, 0); }
            }
        }
        // Lumières au pied des falaises, encastrées : rien ne dépasse dans l'espace de jeu.
        for (int k = 0; k < 28; k++) {
            double a = k * 2 * Math.PI / 28;
            for (double r = .9; r < 1.2; r += .01) {
                int x = (int) Math.round(Math.cos(a) * Cartes.AX * r), z = (int) Math.round(Math.sin(a) * Cartes.AZ * r);
                if (forme(x, z) >= 1) { c.bloc(x, SOL + 3, z, id.equals("skypiea") || id.equals("marineford") || id.equals("drum") ? MER : LUEUR); break; }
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

    // Mât et drapeau de la Marine : blanc, mouette bleue.
    static void mat(Chantier c, int x, int y, int z, int h) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.FENCE);
        for (int i = 1; i <= 5; i++) for (int k = 0; k < 3; k++) c.bloc(x, y + h - 1 - k, z + i, laine(k == 1 && (i == 2 || i == 4) || k == 2 && i == 3 ? 11 : 0));
    }

    // ---------- boxe ----------

    static void boxe(Chantier c, String id) {
        boolean wano = id.equals("wano");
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
            case "baratie" -> d > rr - 1.2 ? CHENE_NOIR : Math.floorMod(x, 3) == 0 ? SAPIN : PLANCHE;
            case "impeldown" -> d > rr - 1.2 ? OBSIDIENNE : d < 2 ? de(Material.REDSTONE_BLOCK) : (int) d % 2 == 0 ? BRIQUE_NETHER : argile(14);
            case "sabaody" -> d > rr - 1.2 ? argile(13) : d < 2 ? argile(3) : (int) d % 2 == 0 ? argile(5) : argile(4);
            default -> d > rr - 1.2 ? de(Material.PRISMARINE, 2) : d < 3 ? MER : (int) d % 3 == 0 ? QUARTZ : de(Material.PRISMARINE, 1);
        });
        B haut = switch (id) { case "baratie" -> SAPIN; case "impeldown" -> BRIQUE_NETHER; case "sabaody" -> de(Material.LOG, 3); default -> de(Material.PRISMARINE, 2); };
        B bas = switch (id) { case "baratie" -> CHENE_NOIR; case "impeldown" -> OBSIDIENNE; case "sabaody" -> de(Material.LOG, 3); default -> de(Material.PRISMARINE, 0); };
        c.racine(0, SOL - 1, 0, r - .6, 14, haut, bas);
        // La mer (ou la lave d'Impel Down) dessous, et ce qui en sort autour.
        B mer = id.equals("impeldown") ? LAVE : EAU;
        c.disque(0, SOL - 15, 0, 33, id.equals("impeldown") ? NETHER : SABLE);
        c.disque(0, SOL - 14, 0, 33, (x, z, d) -> c.vide(x, SOL - 14, z) ? (d > 32 ? (id.equals("impeldown") ? OBSIDIENNE : de(Material.PRISMARINE, 2)) : mer) : null);
        for (int k = 0; k < 9; k++) {
            double a = k * 2 * Math.PI / 9 + .2; int x = (int) Math.round(Math.cos(a) * 26), z = (int) Math.round(Math.sin(a) * 26);
            switch (id) {
                case "impeldown" -> { pointe(c, x, SOL - 14, z, 20 + k % 4 * 4, OBSIDIENNE, BRIQUE_NETHER); }
                case "sabaody" -> { for (int h = 0; h < 22 + k % 3 * 5; h++) { int y = SOL - 14 + h; c.disque(x, y, z, 1.6, (px, pz, d) -> (py(px, pz) + y) % 6 < 3 ? argile(5) : argile(13)); } c.boule(x, SOL + 10 + k % 3 * 5, z, 6, 3, 6, de(Material.LEAVES, 3 | 4), .3);
                    c.boule((int) (Math.cos(a + .35) * 21), SOL + 2 + k * 2, (int) (Math.sin(a + .35) * 21), 1.6, 1.6, 1.6, verre(3), 0); }
                case "baratie" -> { if (k % 3 == 0) barque(c, (int) (Math.cos(a) * 20), SOL - 13, (int) (Math.sin(a) * 20)); }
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
        boolean enies = id.equals("enieslobby");
        for (int z = -21; z <= 21; z++) c.bloc(0, SOL, z, argile(z == 0 ? 0 : z < 0 ? 14 : 11));
        for (int s = -1; s <= 1; s += 2) {
            int camp = s < 0 ? 14 : 11;
            for (int x = -8; x <= 8; x++) for (int z = 22; z <= 38; z++) {
                boolean trou = x >= -2 && x <= 2 && z >= 26 && z <= 30, bordTrou = !trou && x >= -3 && x <= 3 && z >= 25 && z <= 31, bord = Math.abs(x) == 8 || z == 22 || z == 38;
                if (Math.abs(x) == 8 && (z == 22 || z == 38)) continue;
                if (trou) continue;
                c.bloc(x, SOL, s * z, bordTrou ? argile(camp) : bord ? (enies ? QUARTZ_TAILLE : de(Material.STONE, 6)) : enies ? (Math.floorMod(x + z, 4) == 0 ? de(Material.STONE, 4) : QUARTZ) : (Math.floorMod(x + z, 2) == 0 ? de(Material.PRISMARINE, 1) : BRIQUE));
                int prof = 3 + (int) (c.bruit(x * .4, z * .4 + s) * 6) - (bord ? 2 : 0);
                for (int y = 1; y <= prof; y++) c.bloc(x, SOL - y, s * z, enies ? (y < 3 ? de(Material.STONE, 4) : PIERRE) : y < 3 ? BRIQUE : PAVE);
                if (bordTrou && Math.abs(x) == 3 && (z == 25 || z == 31)) c.bloc(x, SOL, s * z, MER);
            }
            // Le fond du but : la couleur du camp, qu'on voit de loin.
            for (int x = -3; x <= 3; x++) for (int z = 25; z <= 31; z++) if (x == -3 || x == 3 || z == 25 || z == 31) for (int y = 1; y <= 3; y++) c.bloc(x, SOL - y, s * z, laine(camp));
            for (int x = -8; x <= 8; x += 16) for (int z = 24; z <= 36; z += 12) { for (int h = 1; h < 5; h++) c.bloc(x, SOL + h, s * z, enies ? COLONNE : de(Material.COBBLE_WALL)); c.bloc(x, SOL + 5, s * z, enies ? MER : LUEUR); }
            if (enies) {
                // Les portes de la Justice, derrière chaque base.
                for (int x = -14; x <= 14; x++) for (int h = -8; h <= 26; h++) for (int e = 0; e < 3; e++) {
                    boolean montant = Math.abs(x) >= 12, linteau = h > 22, joint = Math.abs(x) <= 0;
                    c.bloc(x, SOL + h, s * (50 + e), montant || linteau ? (h % 4 == 0 ? QUARTZ_TAILLE : QUARTZ) : joint ? de(Material.STONE, 6) : e == 0 && (h - 8) * (h - 8) + x * x < 26 && (h - 8) * (h - 8) + x * x > 16 ? argile(camp) : de(Material.STONE, h % 6 == 0 ? 6 : 5));
                }
            } else for (int k = 0; k < 4; k++) maison(c, (k < 2 ? -1 : 1) * (k % 2 == 0 ? 20 : 27), SOL - 8, s * (k % 2 == 0 ? 47 : 38), 4, 6 + k * 2, new int[] { 0, 4, 1, 3 }[k], 14);
        }
        if (!enies) c.disque(0, SOL - 9, 0, 58, (x, z, d) -> Math.abs(x) < 34 && Math.abs(z) < 58 && Math.abs(x) > 15 && c.vide(x, SOL - 9, z) ? (Math.floorMod(z, 14) < 3 ? BRIQUE : null) : null);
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
        boolean fuschia = id.equals("fuschia");
        for (int s = -1; s <= 1; s += 2) {
            int zc = s * 29, camp = s;
            for (int i = 0; i < 12; i++) { int y = SOL - i, k = i; double ri = 13.5 * Math.pow(1 - i / 12.0, .6);
                c.disque(0, y, zc, ri + 1, (x, z, d) -> d > ri + c.bruit(x * .4, z * .4) * 2 - 1 ? null : k == 0 ? (fuschia ? c.palette(x, z, .15, HERBE, HERBE, PODZOL) : c.palette(x, z, .2, argile(4), GRES_LISSE, argile(0))) : k < 3 ? (fuschia ? TERRE : GRES) : PIERRE); }
            for (int k = 0; k < 5; k++) { double a = (k - 2) * .62 + s * Math.PI / 2; int x = (int) Math.round(Math.cos(a) * 11.5), z = zc + (int) Math.round(Math.sin(a) * 11.5);
                if (Math.abs(x) < 5) continue;
                if (fuschia) c.chene(x, SOL + 1, z, 5, Material.LOG, 2, Material.LEAVES, 2); else { for (int h = 1; h < 4; h++) c.bloc(x, SOL + h, z, COLONNE); c.boule(x, SOL + 5, z, 1.5, 1.2, 1.5, de(Material.LEAVES, 4), .2); } }
            for (int x = -4; x <= 4; x += 8) { c.bloc(x, SOL + 1, camp * 22, Material.FENCE); c.bloc(x, SOL + 2, camp * 22, LUEUR); }
            // Une allée du camp vers le milieu.
            for (int z = 7; z <= 18; z++) for (int x = -2; x <= 2; x++) { c.bloc(x, SOL, s * z, Math.abs(x) == 2 ? SAPIN : z % 3 == 0 ? laine(s < 0 ? 14 : 11) : PLANCHE); if (Math.abs(x) == 2 && z % 4 == 0) c.bloc(x, SOL - 1, s * z, Material.LOG, 1); }
            Cartes.lit(c, s < 0 ? 0 : 1, 34, true);
        }
        c.disque(0, SOL, 0, 7.3, (x, z, d) -> d > 6.4 ? (fuschia ? PAVE : argile(14)) : d < 2.5 ? OR : fuschia ? HERBE : argile(4));
        c.racine(0, SOL - 1, 0, 6.5, 8, fuschia ? TERRE : GRES, PIERRE);
        for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 2; k++) maison(c, (k == 0 ? -1 : 1) * 28, SOL - 4, s * (22 + k * 14), 4, 6 + k * 3, fuschia ? 0 : new int[] { 4, 6 }[k], fuschia ? 14 : 1);
        Statues.lits(c, id);
    }

    // ---------- petites cartes ----------

    static void spleef(Chantier c) {
        c.disque(0, SOL, 0, 19.4, NEIGE);
        // Punk Hazard : moitié glace, moitié feu.
        for (int i = 0; i < 6; i++) { int k = i; c.anneau(0, SOL - 12 + i, 0, 25 - i * .4, 33, de(Material.STONE)); c.disque(0, SOL - 12 + i, 0, 33, (x, z, d) -> d < 25 - k * .4 ? null : x + c.bruit(x * .2, z * .2) * 6 < 3 ? (k == 5 ? NEIGE : GLACE) : k == 5 ? argile(15) : NETHER); }
        c.disque(0, SOL - 13, 0, 27, PIERRE);
        c.disque(0, SOL - 12, 0, 25, (x, z, d) -> x + c.bruit(x * .2, z * .2) * 6 < 3 ? GLACE : LAVE);
        for (int k = 0; k < 16; k++) { double a = k * Math.PI / 8 + .2; int x = (int) Math.round(Math.cos(a) * 29), z = (int) Math.round(Math.sin(a) * 29); if (x < 0) pointe(c, x, SOL - 7, z, 12 + k % 4 * 4, GLACE, verre(3)); else pointe(c, x, SOL - 7, z, 12 + k % 4 * 4, argile(15), OBSIDIENNE); }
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

    static void ruee(Chantier c) {
        for (int s = -1; s <= 1; s += 2) {
            int camp = s < 0 ? 14 : 11;
            for (int x = -4; x <= 4; x++) for (int z = 13; z <= 24; z++) {
                boolean trou = Math.abs(x) <= 1 && z >= 19 && z <= 21, bord = !trou && Math.abs(x) <= 2 && z >= 18 && z <= 22;
                if (trou || Math.abs(x) == 4 && (z == 13 || z == 24)) continue;
                c.bloc(x, SOL, s * z, bord ? argile(camp) : Math.abs(x) == 4 || z == 13 || z == 24 ? JUNGLE : c.palette(x, z, .3, SABLE, HERBE, HERBE));
                for (int y = 1; y < 3 + c.bruit(x * .5, z * .5) * 4; y++) c.bloc(x, SOL - y, s * z, y < 2 ? GRES : PIERRE);
            }
            for (int x = -2; x <= 2; x++) for (int z = 18; z <= 22; z++) if (Math.abs(x) == 2 || z == 18 || z == 22) { c.bloc(x, SOL - 1, s * z, laine(camp)); c.bloc(x, SOL - 2, s * z, laine(camp)); }
        }
        for (int k = 0; k < 8; k++) { int x = (k < 4 ? -1 : 1) * (22 + k % 2 * 4), z = -30 + k % 4 * 20; c.disque(x, SOL - 5, z, 4.5, (a, b, d) -> d > 3.6 ? SABLE : HERBE); c.racine(x, SOL - 6, z, 4, 7, GRES, PIERRE); c.palmier(x, SOL - 4, z, 8 + k % 3, k); }
        Statues.ruee(c);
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
        // L'échafaud de Loguetown.
        for (int h = -8; h < 10; h++) for (int x = -2; x <= 2; x += 4) for (int z = -2; z <= 2; z += 4) c.bloc(26 + x, SOL + h, z + 13, Material.LOG, 1);
        for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) c.bloc(26 + x, SOL + 10, z + 13, SAPIN);
        Statues.mlg(c);
    }
}
