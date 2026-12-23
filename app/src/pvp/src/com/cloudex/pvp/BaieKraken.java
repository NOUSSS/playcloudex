package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// La carte du Bedwars : quatre pitons de pirates en croix, une épave sur chaque diagonale (diamants), un
// fort en ruine au milieu (émeraudes), et la bête qui a coulé les navires. Tout est dessiné une fois, pour
// l'île rouge (z négatif), puis tourné trois fois : personne n'a un bloc de plus que les autres.
final class BaieKraken {
    static final int MER = SOL - 24;
    static final int ILE = 45, EPAVE = 31;            // centres, depuis le milieu de la carte
    static final int FORGE = 54, DEPART = 49, LIT = 38, ETAL = 8, ETAL_Z = 47, COFFRE = 52;
    static final int EMERAUDE = 5;
    // Couleur de chaque île, dans le sens des aiguilles d'une montre : rouge, vert, bleu, jaune.
    static final int[] LAINE = { 14, 5, 11, 4 };

    static final B MOUSSU = de(Material.MOSSY_COBBLESTONE), ANDESITE = de(Material.STONE, 5), BRIQUE_MOUSSUE = de(Material.SMOOTH_BRICK, 1), BRIQUE_FENDUE = de(Material.SMOOTH_BRICK, 2),
        CLOTURE = de(Material.FENCE), PONT = de(Material.WOOD, 5), BORDE = de(Material.WOOD, 1), TRONC = de(Material.LOG, 1), GRAVIER = de(Material.GRAVEL),
        PEAU = argile(10), VENTRE = argile(2), VENTOUSE = Decors.laine(6);

    // Un quart de la carte : mêmes coordonnées que l'île rouge, tournées de q quarts de tour.
    record Quart(Chantier c, int q) {
        static int x(int q, int x, int z) { return switch (q & 3) { case 0 -> x; case 1 -> -z; case 2 -> -x; default -> z; }; }
        static int z(int q, int x, int z) { return switch (q & 3) { case 0 -> z; case 1 -> x; case 2 -> -z; default -> -x; }; }
        void bloc(int x, int y, int z, B b) { c.bloc(x(q, x, z), y, z(q, x, z), b); }
        void bloc(double x, double y, double z, B b) { bloc((int) Math.round(x), (int) Math.round(y), (int) Math.round(z), b); }
        boolean vide(int x, int y, int z) { return c.vide(x(q, x, z), y, z(q, x, z)); }
        B laine() { return Decors.laine(LAINE[q]); }

        // Marche d'escalier montant vers (dx, dz).
        void marche(int x, int y, int z, Material m, int dx, int dz) {
            int a = x(q, dx, dz), b = z(q, dx, dz);
            bloc(x, y, z, de(m, a > 0 ? 0 : a < 0 ? 1 : b > 0 ? 2 : 3));
        }

        // Coffre, four : tourné vers (dx, dz).
        void face(int x, int y, int z, Material m, int dx, int dz) {
            int a = x(q, dx, dz), b = z(q, dx, dz);
            bloc(x, y, z, de(m, b < 0 ? 2 : b > 0 ? 3 : a < 0 ? 4 : 5));
        }

        void boule(double x, double y, double z, double r, B b) {
            for (int i = (int) -Math.ceil(r); i <= r; i++) for (int j = (int) -Math.ceil(r); j <= r; j++) for (int k = (int) -Math.ceil(r); k <= r; k++)
                if (i * i + j * j + k * k <= r * r) bloc(x + i, y + j, z + k, b);
        }
    }

    static void construire(Chantier c) {
        c.disque(0, MER - 3, 0, 112, (x, z, d) -> c.bruit(x * .08, z * .08) < .35 ? GRAVIER : SABLE);
        for (int y = MER - 2; y <= MER; y++) c.disque(0, y, 0, 112, EAU);
        for (int q = 0; q < 4; q++) {
            Quart k = new Quart(c, q);
            ile(k);
            phare(k);
            epave(k);
            bete(k);
        }
        fort(c);
    }

    // Piton rocheux : large en haut, serré à mi-hauteur, évasé dans l'eau. « r » : rayon au sommet.
    static void piton(Quart k, int cx, int cz, double r, double etire) {
        for (int y = SOL - 1; y >= MER - 2; y--) {
            double t = (SOL - 1 - y) / (double) (SOL - MER), ry = r * (t < .12 ? 1 - t * .6 : t < .6 ? .93 - (t - .12) * 1.05 : .43 + (t - .6) * .7);
            int n = (int) Math.ceil(r + 2);
            for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
                double d = Math.hypot(x, z / etire), b = k.c.bruit((cx + x) * .33 + y * .1, (cz + z) * .33 + y * .21);
                if (d > ry + b * 2.4 - 1.2) continue;
                double v = k.c.bruit((cx + x) * .5 + 40, y * .45 + (cz + z) * .2);
                k.bloc(cx + x, y, cz + z, y > SOL - 3 ? TERRE : v < .3 ? ANDESITE : v < .42 ? MOUSSU : v < .5 ? PAVE : PIERRE);
            }
        }
    }

    static double bord(Quart k, int x, int z) { return Math.hypot(x, (z + ILE) / 1.08) - 12 - k.c.bruit(x * .3, z * .3) * 1.6; }

    static void ile(Quart k) {
        piton(k, 0, -ILE, 12.2, 1.08);
        for (int x = -15; x <= 15; x++) for (int z = -ILE - 16; z <= -ILE + 16; z++) {
            double d = bord(k, x, z);
            if (d > 0) continue;
            boolean allee = Math.abs(x) <= 1 + (k.c.bruit(z * .5, 3) > .55 ? 1 : 0) && z > -FORGE + 2 || Math.abs(z + ETAL_Z) <= 1 && Math.abs(x) < ETAL - 1;
            k.bloc(x, SOL, z, allee ? k.c.palette(x, z, .5, GRAVIER, PAVE, GRAVIER, ANDESITE) : d > -2.2 ? SABLE : k.c.palette(x, z, .16, HERBE, HERBE, HERBE, PODZOL, HERBE, HERBE, HERBE));
        }
        forge(k);
        etal(k, -1, laine(0));
        etal(k, 1, laine(0));
        // Le ponton, d'où partent les ponts.
        for (int z = -34; z <= -29; z++) for (int x = -2; x <= 2; x++) {
            k.bloc(x, SOL, z, Math.abs(x) == 2 ? PONT : z == -29 ? k.laine() : BORDE);
            if (Math.abs(x) == 2 && (z == -29 || z == -33)) for (int y = SOL - 1; y > SOL - (z == -29 ? 5 : 8); y--) k.bloc(x, y, z, TRONC);
        }
        for (int s = -1; s <= 1; s += 2) { k.bloc(s * 3, SOL, -33, PONT); k.bloc(s * 3, SOL + 1, -33, CLOTURE); k.bloc(s * 3, SOL + 2, -33, CLOTURE); k.bloc(s * 3, SOL + 3, -33, LUEUR); }
        // Le tapis du lit, à la couleur de l'équipe.
        for (int x = -2; x <= 2; x++) for (int z = -LIT - 2; z <= -LIT + 3; z++) k.bloc(x, SOL, z, Math.abs(x) == 2 || z == -LIT - 2 || z == -LIT + 3 ? k.laine() : BOULEAU);
        lit(k);
        palmier(k, -10, -40, 7, 2.6); palmier(k, 10, -51, 8, -.4); palmier(k, 9, -39, 6, .5); palmier(k, -9, -53, 7, 3.6);
        for (int[] t : new int[][] { { -5, -55 }, { 6, -55 }, { 5, -56 }, { -6, -41 }, { 7, -42 } }) { k.bloc(t[0], SOL + 1, t[1], TRONC); }
        k.bloc(6, SOL + 2, -55, PAILLE);
    }

    static void lit(Quart k) {
        // Tête vers le large, pied vers le milieu. Sens d'un lit : 0 sud, 1 ouest, 2 nord, 3 est.
        int sens = 2 + k.q & 3;
        k.bloc(0, SOL + 1, -LIT, de(Material.BED_BLOCK, sens | 8));
        k.bloc(0, SOL + 1, -LIT + 1, de(Material.BED_BLOCK, sens));
    }

    // La forge : le fer et l'or tombent sur la grille, sous un auvent.
    static void forge(Quart k) {
        for (int x = -3; x <= 3; x++) for (int z = -FORGE - 3; z <= -FORGE + 2; z++) {
            boolean coin = Math.abs(x) == 3 && (z == -FORGE - 3 || z == -FORGE + 2), fond = z == -FORGE - 3;
            k.bloc(x, SOL, z, Math.abs(x) <= 1 && Math.abs(z + FORGE) <= 1 ? (x == 0 && z == -FORGE ? de(Material.IRON_BLOCK) : de(Material.STONE, 6)) : BRIQUE);
            for (int h = 1; h <= 4; h++) k.bloc(x, SOL + h, z, coin ? TRONC : fond ? (h == 2 && Math.abs(x) == 1 ? LAVE : h == 4 ? BORDE : BRIQUE) : Chantier.AIR);
        }
        // La lave de l'âtre, derrière du verre.
        for (int s = -1; s <= 1; s += 2) { k.bloc(s, SOL + 2, -FORGE - 2, verre(1)); k.bloc(s, SOL + 1, -FORGE - 2, BRIQUE); k.bloc(s, SOL + 3, -FORGE - 2, BRIQUE); k.bloc(s, SOL + 2, -FORGE - 4, BRIQUE); }
        k.face(0, SOL + 1, -FORGE - 2, Material.FURNACE, 0, 1); k.bloc(0, SOL + 2, -FORGE - 2, de(Material.ANVIL, k.q & 1)); 
        // Toit en pente vers le lit.
        for (int x = -4; x <= 4; x++) for (int i = 0; i < 4; i++) {
            k.bloc(x, SOL + 5 + (3 - i) / 2, -FORGE - 4 + i * 2, x % 2 == 0 ? k.laine() : PONT);
            k.bloc(x, SOL + 5 + (3 - i) / 2, -FORGE - 3 + i * 2, x % 2 == 0 ? k.laine() : PONT);
        }
        for (int h = 0; h < 5; h++) k.bloc(2, SOL + 6 + h, -FORGE - 3, h == 4 ? de(Material.COBBLE_WALL) : BRIQUE);
        k.bloc(0, SOL + 4, -FORGE + 1, LUEUR);
        k.face(-3, SOL + 1, -COFFRE + 1, Material.CHEST, 0, 1);
        k.face(3, SOL + 1, -COFFRE + 1, Material.ENDER_CHEST, 0, 1);
    }

    // Un étal de marché ; le marchand se tient dedans, tourné vers l'allée.
    static void etal(Quart k, int s, B clair) {
        for (int i = -2; i <= 2; i++) for (int j = -1; j <= 2; j++) {
            int x = s * (ETAL + j), z = -ETAL_Z + i;
            k.bloc(x, SOL, z, BORDE);
            for (int h = 1; h <= 3; h++) k.bloc(x, SOL + h, z, Math.abs(i) == 2 && (j == -1 || j == 2) ? CLOTURE : j == 2 && h < 3 ? BORDE : Chantier.AIR);
            k.bloc(x, SOL + (j < 1 ? 4 : 5), z, i % 2 == 0 ? k.laine() : clair);
        }
        for (int i = -1; i <= 1; i += 2) k.bloc(s * (ETAL - 1), SOL + 1, -ETAL_Z + i, s < 0 ? PAILLE : de(Material.BOOKSHELF));
        k.bloc(s * (ETAL + 1), SOL + 4, -ETAL_Z, LUEUR);
    }

    static void palmier(Quart k, int x, int z, int h, double angle) {
        double px = x, pz = z;
        for (int i = 0; i < h; i++) { k.bloc(px, SOL + 1 + i, pz, de(Material.LOG, 3)); px += Math.cos(angle) * .4 * i / h; pz += Math.sin(angle) * .4 * i / h; }
        B f = de(Material.LEAVES, 3 | 4);
        int y = SOL + 1 + h;
        for (int n = 0; n < 8; n++) { double a = n * Math.PI / 4; for (int i = 0; i <= 4; i++) k.bloc(px + Math.cos(a) * i, y + (i < 2 ? 1 : i < 4 ? 0 : -1), pz + Math.sin(a) * i, f); }
        k.bloc(px, y, pz, f);
    }

    // Le phare de l'équipe, sur son rocher : on reconnaît chaque île de partout.
    static void phare(Quart k) {
        int cz = -68;
        piton(k, 0, cz, 6.5, 1);
        for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) if (Math.hypot(x, z) < 6.6 + k.c.bruit(x * .4, z * .4)) k.bloc(x, SOL, cz + z, Math.hypot(x, z) > 5 ? PAVE : BRIQUE);
        for (int h = 1; h <= 34; h++) rond(k, cz, h, h < 26 ? 4.2 - h * .045 : h < 28 ? 4.6 : h < 32 ? 2.3 : 3.4 - (h - 32), h < 26 ? ((h - 1) / 5 % 2 == 0 ? k.laine() : QUARTZ) : h < 28 ? PONT : h < 32 ? de(Material.SEA_LANTERN) : k.laine());
        for (int n = 0; n < 24; n++) { double a = n * Math.PI / 12; k.bloc(Math.cos(a) * 4.1, SOL + 28, cz + Math.sin(a) * 4.1, CLOTURE); }
        for (int h = 1; h <= 3; h++) k.bloc(0, SOL + h, cz + 4, h < 3 ? PONT : verre(4));
    }

    static void rond(Quart k, int cz, int h, double r, B b) { for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) if (Math.hypot(x, z) <= r) k.bloc(x, SOL + h, cz + z, b); }

    // Un navire échoué, éventré, couché sur son récif ; les diamants devant.
    static void epave(Quart k) {
        int cx = EPAVE, cz = -EPAVE;
        piton(k, cx, cz, 7.2, 1);
        for (int x = -9; x <= 9; x++) for (int z = -9; z <= 9; z++) {
            double d = Math.hypot(x, z);
            if (d < 7 + k.c.bruit((cx + x) * .4, (cz + z) * .4) * 1.4) k.bloc(cx + x, SOL, cz + z, d < 1.6 ? de(Material.LAPIS_BLOCK) : d < 2.7 ? BRIQUE : k.c.palette(cx + x, cz + z, .3, SABLE, SABLE, GRAVIER, SABLE));
        }
        // La coque, le long de la rive du large : u de la poupe à la proue, v en travers.
        double s = Math.sqrt(.5);
        for (double u = -9; u <= 9; u += .5) {
            double large = u > 2 ? 3.4 * Math.sqrt(Math.max(0, 1 - Math.pow((u - 2) / 7.5, 2))) : u < -6 ? 2.8 : 3.4;
            for (double v = -large; v <= large; v += .5) for (int h = 0; h <= 5; h++) {
                boolean flanc = Math.abs(v) > large - .9 || u < -8.4 || large < 1;
                boolean trou = v < 0 && Math.abs(u + 1) < 2.6 - h * .3 || h > 3 && k.c.bruit(u * .7 + 9, v + h) < .45;
                if (trou || !flanc && h != 0) continue;
                double x = cx + 5.5 * s * 1.0 + u * s + v * s, z = cz - 5.5 * s + u * s - v * s, gite = h * .22;
                k.bloc(x + gite * s, SOL + h, z - gite * s, h == 0 ? PONT : h == 3 ? k.c.bruit(u, 5) < .4 ? PONT : ACACIA : h % 2 == 0 ? BORDE : PONT);
            }
        }
        // Le mât, penché, et ce qui reste de sa voile.
        for (int i = 0; i < 15; i++) k.bloc(cx + 4 + i * .28, SOL + 1 + i, cz - 4 - i * .28, TRONC);
        for (int j = -4; j <= 4; j++) {
            k.bloc(cx + 7 + j * s, SOL + 13, cz - 7 + j * s, BORDE);
            for (int h = 0; h < 7; h++) if (k.c.bruit(j * .6 + 20, h * .5) > .2 + h * .06) k.bloc(cx + 6.6 - h * .15 + j * s, SOL + 12 - h, cz - 6.6 + h * .15 + j * s, laine(h % 4 < 2 ? 0 : 8));
        }
        k.bloc(cx - 5, SOL + 1, cz + 3, TRONC); k.bloc(cx - 3, SOL + 1, cz + 5, PAILLE);
        for (int e = 0; e < 2; e++) { int x = e == 0 ? cx - 5 : cx + 5, z = e == 0 ? cz - 5 : cz + 5; k.bloc(x, SOL + 1, z, CLOTURE); k.bloc(x, SOL + 2, z, LUEUR); }
    }

    // Les bras de la bête sortent de l'eau derrière l'épave et se referment dessus.
    static void bete(Quart k) {
        double[][] bras = { { 58, -50, 44, 1.0 }, { 50, -60, 50, -1.0 }, { 66, -64, 62, .5 } };
        for (double[] m : bras) {
            double x = m[0], z = m[1], haut = m[2], tour = m[3], vers = Math.atan2(-z - EPAVE, EPAVE - x), y = MER - 2;
            int pas = (int) (haut * 2.2);
            double montee = Math.PI / 2 * .98, cap = Math.atan2(-EPAVE - z, EPAVE - x) + tour * .5;
            for (int i = 0; i <= pas; i++) {
                double t = i / (double) pas, r = 3.6 * Math.pow(1 - t, .8) + .7;
                // Droit d'abord, puis la pointe s'enroule.
                montee -= t < .45 ? .006 : .012 + (t - .45) * .16;
                cap += tour * t * .02;
                x += Math.cos(montee) * Math.cos(cap) * .62; z += Math.cos(montee) * Math.sin(cap) * .62; y += Math.sin(montee) * .62;
                k.boule(x, y, z, r, k.c.bruit(i * .2, m[0]) < .3 ? argile(11) : PEAU);
                double dx = Math.cos(cap) * Math.sin(montee), dy = -Math.cos(montee), dz = Math.sin(cap) * Math.sin(montee);
                k.boule(x + dx * r * .5, y + dy * r * .5, z + dz * r * .5, r * .66, i % 6 < 2 ? VENTOUSE : VENTRE);
            }
        }
    }

    // Le fort en ruine : quatre portes, une cour, une tour de guet ouverte, un mât au milieu.
    static void fort(Chantier c) {
        for (int q = 0; q < 4; q++) {
            Quart k = new Quart(c, q);
            // Un quart du disque chacun, pour que les quatre se ressemblent.
            for (int y = SOL - 1; y >= MER - 2; y--) {
                double t = (SOL - 1 - y) / (double) (SOL - MER), ry = 13.4 * (t < .12 ? 1 - t * .5 : t < .6 ? .94 - (t - .12) * .9 : .5 + (t - .6) * .7);
                for (int x = 0; x <= 15; x++) for (int z = -15; z < 0; z++) if (Math.hypot(x, z) <= ry + c.bruit(x * .33 + y * .1, z * .33 + y * .21) * 2.4 - 1.2) {
                    double v = c.bruit(x * .5 + 40, y * .45 + z * .2);
                    k.bloc(x, y, z, y > SOL - 2 ? PAVE : v < .3 ? ANDESITE : v < .45 ? MOUSSU : PIERRE);
                }
            }
            for (int x = 0; x <= 15; x++) for (int z = -15; z < 0; z++) {
                double d = Math.hypot(x, z);
                if (d > 13 + c.bruit(x * .4, z * .4) * 1.2) continue;
                k.bloc(x, SOL, z, d > 11 ? c.palette(x, z, .4, SABLE, GRAVIER, SABLE) : x <= 1 ? BRIQUE : c.palette(x, z, .4, PAVE, BRIQUE, MOUSSU, BRIQUE_FENDUE, ANDESITE));
                // L'enceinte, écroulée par endroits, ouverte face à chaque île.
                if (d >= 9 && d < 10.6 && x > 2 && -z > 2) {
                    int h = 2 + (int) (c.bruit(x * .55, z * .55) * 4);
                    for (int i = 1; i <= h; i++) k.bloc(x, SOL + i, z, i == h ? BRIQUE_FENDUE : c.bruit(x + i, z) < .4 ? BRIQUE_MOUSSUE : BRIQUE);
                }
            }
            // Le montant de chaque porte.
            for (int s = -1; s <= 1; s += 2) { for (int h = 1; h <= 4; h++) k.bloc(s * 3, SOL + h, -10, h == 4 ? LUEUR : de(Material.SMOOTH_BRICK, 3)); }
            // La tour : quatre piles, un plancher à 5 blocs, un escalier par côté.
            for (int h = 1; h <= 4; h++) k.bloc(3, SOL + h, -3, BRIQUE);
            for (int x = -3; x <= 3; x++) for (int z = -3; z <= 0; z++) k.bloc(x, SOL + 5, z, Math.abs(x) == 3 || z == -3 ? BRIQUE : BORDE);
            k.bloc(3, SOL + 6, -3, BRIQUE); k.bloc(3, SOL + 7, -3, de(Material.COBBLE_WALL)); k.bloc(2, SOL + 6, -3, de(Material.COBBLE_WALL)); k.bloc(3, SOL + 6, -2, de(Material.COBBLE_WALL));
            for (int i = 0; i < 5; i++) { k.marche(-1 + i - 3, SOL + 1 + i, -4, Material.SMOOTH_STAIRS, 1, 0); for (int h = 1; h <= i; h++) k.bloc(-1 + i - 3, SOL + h, -4, h == i ? BRIQUE : c.bruit(i, h) < .5 ? BRIQUE_MOUSSUE : BRIQUE); }
        }
        // Le trésor, sous la tour.
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) { c.bloc(x, SOL + 1, z, x == 0 && z == 0 || (x + z & 1) == 0 ? OR : de(Material.GOLD_ORE)); }
        for (int h = 2; h <= 24; h++) c.bloc(0, SOL + h, 0, TRONC);
        c.disque(0, SOL + 17, 0, 2.4, BORDE); c.anneau(0, SOL + 18, 0, 1.8, 2.6, PONT);
        // Pavillon noir, tête de mort blanche.
        String[] crane = { "...........", "...bbbbb...", "..bbbbbbb..", "..b..b..b..", "..bbbbbbb..", "...bb.bb...", "...bbbbb...", "...b.b.b...", "..........." };
        for (int l = 0; l < crane.length; l++) for (int i = 0; i < 11; i++) c.bloc((int) Math.round(Math.sin(i * .7) * .8), SOL + 31 - l, 1 + i, crane[l].charAt(i) == 'b' ? laine(0) : laine(15));
        for (int h = 25; h <= 32; h++) c.bloc(0, SOL + h, 0, TRONC);
        for (int s = -1; s <= 1; s += 2) c.bloc(s * EMERAUDE, SOL, -s * EMERAUDE, de(Material.EMERALD_BLOCK));
    }
}
