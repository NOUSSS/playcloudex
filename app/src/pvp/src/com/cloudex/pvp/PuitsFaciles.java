package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Puits.barre;
import static com.cloudex.pvp.Puits.bille;
import static com.cloudex.pvp.Puits.pendre;

import com.cloudex.pvp.Chantier.B;
import com.cloudex.pvp.Puits.Niveau;
import org.bukkit.Material;

// Les puits faciles du Dropper : la cale d'un galion, le puits aux lanternes, l'arbre creux et la ruche.
final class PuitsFaciles {
    static final B CHAINE = de(Material.IRON_FENCE), MAT = de(Material.LOG, 1), MAT_X = de(Material.LOG, 5), MAT_Z = de(Material.LOG, 9), NOIR = de(Material.LOG_2, 13), CLAIE = de(Material.SPRUCE_FENCE),
        MOUSSE = de(Material.SMOOTH_BRICK, 1), FENDUE = de(Material.SMOOTH_BRICK, 2), GRAVEE = de(Material.SMOOTH_BRICK, 3), PAVE_MOUSSU = de(Material.MOSSY_COBBLESTONE), ANDESITE = de(Material.STONE, 6);

    static void creer() {
        Puits g = new Puits("galion", Niveau.FACILE, 190, 15, Puits.COQUE, new double[][] { { 196, 0, -6, 4 }, { 162, 4, -3.5, 4 }, { 128, 3.5, -.5, 3.8 }, { 92, 1.5, 0, 3.8 }, { 54, -.5, 1, 3.8 }, { Puits.EAU, 0, 1, 8 } }, PuitsFaciles::bordage, PuitsFaciles::galion);
        g.rive = CHENE_NOIR; g.balcon = SAPIN;
        Puits l = new Puits("lanternes", Niveau.FACILE, 180, 14, Puits.ROND, new double[][] { { 186, 0, -5, 4 }, { 154, -4, -3, 3.8 }, { 120, -3.5, 0, 3.8 }, { 86, -1.5, .5, 3.8 }, { 50, 0, 2, 3.8 }, { Puits.EAU, 0, 1, 9 } }, PuitsFaciles::margelle, PuitsFaciles::lanternes);
        l.rive = PAVE_MOUSSU; l.balcon = SAPIN;
        Puits a = new Puits("arbre", Niveau.FACILE, 195, 14.5, Puits.ROND, new double[][] { { 201, 0, -6, 4 }, { 167, 4, -3.5, 3.8 }, { 132, 4, -1, 3.8 }, { 96, 3, 1, 3.8 }, { 58, 1, .5, 3.8 }, { Puits.EAU, 1, 0, 8 } }, PuitsFaciles::aubier, PuitsFaciles::arbre);
        a.rive = de(Material.DIRT, 2); a.balcon = SAPIN;
        Puits r = new Puits("ruche", Niveau.FACILE, 175, 14, Puits.HEXAGONE, new double[][] { { 181, 0, -4.5, 4 }, { 149, -3.5, -2, 3.8 }, { 116, -3.5, .5, 3.8 }, { 82, -2.5, 2.5, 3.8 }, { 47, -.5, 2, 3.8 }, { Puits.EAU, 0, 1, 8 } }, PuitsFaciles::alveoles, PuitsFaciles::ruche);
        r.rive = OR; r.balcon = BOULEAU; r.garde = de(Material.BIRCH_FENCE);
    }

    // ---------- la cale du galion ----------

    static final int[] PONTS = { 162, 128, 92, 54 };

    static B bordage(int x, int y, int z, double a) {
        for (int p : PONTS) { if (y == p || y == p - 1) return CHENE_NOIR; if (y == p + 1) return laine(14); }
        if (Math.floorMod(z, 6) == 0 && Math.abs(x) > 6 || Math.floorMod(x, 6) == 0 && Math.abs(z) > 11) return NOIR;
        // Un sabord éclairé entre deux membrures.
        int h = Math.floorMod(y, 17);
        if (Math.abs(x) > 9 && Math.abs(z) < 11 && Math.floorMod(z - 3, 6) < 1 && h > 6 && h < 9) return MER;
        if (Math.abs(x) > 9 && Math.abs(z) < 11 && Math.floorMod(z - 2, 6) < 3 && h > 5 && h < 10) return CHENE_NOIR;
        return Math.floorMod(y, 5) == 0 ? CHENE_NOIR : Math.floorMod(y + z, 7) == 0 ? PLANCHE : SAPIN;
    }

    static void galion(Puits p, Chantier c) {
        for (int y : PONTS) {
            double[] q = p.passage(y);
            p.etage(c, y, (x, z, b) -> { double k = Math.max(Math.abs(x - q[0]), Math.abs(z - q[1])); return k < 4 ? null : k < 5 ? CHENE_NOIR : Math.floorMod(x, 3) == 0 ? CHENE_NOIR : Math.floorMod(z + x * 3, 8) == 0 ? PLANCHE : SAPIN; });
            // L'hiloire autour de l'écoutille, et les barrots dessous.
            p.etage(c, y + 1, (x, z, b) -> { double k = Math.max(Math.abs(x - q[0]), Math.abs(z - q[1])); return k >= 5 && k < 6 ? laine(14) : null; });
            p.etage(c, y - 1, (x, z, b) -> { double k = Math.max(Math.abs(x - q[0]), Math.abs(z - q[1])); return k >= 4 && (Math.floorMod(z, 6) == 0 || k < 5) ? MAT_X : null; });
            for (int k = 0; k < 13; k++) { int[] s = p.place(c, y, 2.6, 1.6); if (s != null && c.vide(s[0], y + 1, s[1])) fret(c, s[0], y + 1, s[1], k); }
            for (int k = 0; k < 7; k++) { int[] s = p.place(c, y - 5, 1.2, 1.5); if (s != null) pendre(c, s[0], y - 1, s[1], 2 + k % 3, CHAINE, LUEUR); }
        }
        // Les bas mâts traversent toute la cale, avec leurs cercles de fer.
        for (int[] m : new int[][] { { -6, 7 }, { 7, 8 } }) for (int y = Puits.EAU - 3; y < p.haut + 10; y++) for (int i = 0; i < 2; i++) for (int k = 0; k < 2; k++) c.bloc(m[0] + i, y, m[1] + k, Math.floorMod(y, 11) == 0 ? CHARBON : MAT);
        // Entre deux ponts : une voile ferlée sur sa vergue, un filet de barils, une ancre.
        voile(p, c, 178, 9, 14); voile(p, c, 109, 10, 0);
        barre(c, -11, 144, 6, 4, 144, 6, .9, .9, MAT_X); for (int x = -9; x <= 1; x += 5) { pendre(c, x, 144, 6, 3, CHAINE, MAT); c.bloc(x, 139, 6, MAT); }
        barre(c, -11, 74, 8, 11, 74, 8, .9, .9, MAT_X); ancre(c, 4, 73, 8);
        barre(c, -11, 72, -7, 11, 72, -7, .9, .9, MAT_X); for (int x = -8; x <= 8; x += 4) pendre(c, x, 72, -7, 2, CHAINE, x % 8 == 0 ? LUEUR : PAILLE);
        // La cale inondée : du butin le long des bords.
        for (int k = 0; k < 40; k++) { double a = k * .7; int x = (int) Math.round(Math.cos(a) * 9.6), z = (int) Math.round(Math.sin(a) * 13); if (Math.hypot(x, z - 1) > 9 && p.forme.en(x, z) < p.r - .4) { c.bloc(x, Puits.EAU + 1, z, k % 4 == 0 ? OR : k % 4 == 1 ? MAT : k % 4 == 2 ? PAILLE : CHENE_NOIR); if (k % 3 == 0) c.bloc(x, Puits.EAU + 2, z, k % 2 == 0 ? OR : LUEUR); } }
    }

    static void fret(Chantier c, int x, int y, int z, int k) {
        switch (k % 5) {
            case 0 -> { for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) for (int h = 0; h < 2; h++) c.bloc(x + i, y + h, z + j, i + j + h == 1 ? PLANCHE : CHENE_NOIR); }   // caisse
            case 1 -> { c.bloc(x, y, z, MAT); c.bloc(x, y + 1, z, MAT); c.bloc(x + 1, y, z, MAT_Z); }                                             // barils
            case 2 -> { c.bloc(x, y, z, de(Material.TNT)); c.bloc(x, y, z + 1, de(Material.TNT)); c.bloc(x, y + 1, z, de(Material.TNT)); }       // poudre
            case 3 -> { c.bloc(x, y, z, PAILLE); c.bloc(x + 1, y, z, PAILLE); c.bloc(x, y + 1, z, laine(12)); }                                   // ballots
            default -> { for (int i = 0; i < 4; i++) c.bloc(x, y, z + i, CHARBON); c.bloc(x, y, z + 4, CHENE_NOIR); }                              // canon
        }
    }

    static void voile(Puits p, Chantier c, int y, int z, int couleur) {
        barre(c, -12, y, z, 12, y, z, .9, .9, MAT_X);
        for (int x = -9; x <= 9; x++) for (int h = 1; h <= 7; h++) { int v = z + (int) Math.round(Math.sin(h / 7.0 * Math.PI) * 2); if (p.ecart(x, y - h, v) > 1) c.bloc(x, y - h, v, laine(Math.floorMod(x + 9, 6) < 3 ? 0 : couleur == 0 ? 11 : couleur)); }
    }

    static void ancre(Chantier c, int x, int y, int z) {
        for (int h = 0; h < 14; h++) c.bloc(x, y - h, z, h < 4 ? CHAINE : CHARBON);
        for (int i = -2; i <= 2; i++) c.bloc(x + i, y - 5, z, CHARBON);
        for (int i = -4; i <= 4; i++) c.bloc(x + i, y - 13 + (int) Math.round(i * i / 5.0), z, CHARBON);
    }

    // ---------- le puits aux lanternes ----------

    static B margelle(int x, int y, int z, double a) {
        double v = Chantier.alea(3, (int) Math.round(a * 14), y);
        if (Math.floorMod(y, 34) == 18 || Math.floorMod(y, 34) == 16) return GRAVEE;
        if (Math.floorMod(y, 34) == 17) return Math.floorMod((int) Math.round(a * 14), 6) == 0 ? LUEUR : ANDESITE;
        double bas = Math.max(0, (90 - y) / 90.0) * .4;
        return v < .16 + bas ? MOUSSE : v < .28 + bas ? PAVE_MOUSSU : v < .4 + bas ? FENDUE : v < .5 + bas ? PAVE : BRIQUE;
    }

    static void lanternes(Puits p, Chantier c) {
        // Un escalier fait le tour du puits, du balcon à l'eau ; effondré par endroits, sinon il se descend à pied.
        for (int k = 0; k < 600; k++) {
            double a = -Math.PI / 2 + .45 + k * .075; int y = p.haut - 2 - k / 3;
            if (y < Puits.EAU + 2) break;
            if (k % 45 > 32) continue;
            for (double d = 11; d <= 14.4; d += .5) { int x = (int) Math.round(Math.cos(a) * d), z = (int) Math.round(Math.sin(a) * d); c.bloc(x, y, z, d < 11.6 ? GRAVEE : MOUSSE); if (d < 11.6 && k % 2 == 0) c.bloc(x, y + 1, z, de(Material.COBBLE_WALL, 1)); }
            if (k % 14 == 0) c.bloc((int) Math.round(Math.cos(a) * 11), y + 2, (int) Math.round(Math.sin(a) * 11), LUEUR);
        }
        // Quatre paliers à moitié effondrés.
        for (int y : new int[] { 154, 120, 86, 50 }) for (int e = 0; e < 2; e++) {
            int bas = e;
            p.etage(c, y - e, (x, z, b) -> { double casse = c.bruit(x * .45 + y, z * .45) * 2.2; return b < casse * .5 + bas ? null : b < 1.7 + bas ? GRAVEE : b > 13 - casse * 2 ? null : c.palette(x, z, .25, BRIQUE, MOUSSE, BRIQUE, FENDUE, PAVE_MOUSSU); });
        }
        // Des poutres d'un bord à l'autre, et leurs lanternes.
        for (int[] q : new int[][] { { 167, 20, 6 }, { 163, 95, 7 }, { 141, 0, 6 }, { 136, 60, 8 }, { 107, 100, 6 }, { 101, 10, 8 }, { 72, 170, 7 }, { 67, 80, 8 }, { 37, 45, 9 }, { 33, 140, 9 } }) poutre(p, c, q[0], q[1], q[2]);
        // Le seau, au bout de sa corde, sous son treuil.
        for (int y = 100; y < p.haut + 6; y++) if (p.ecart(6, y, 6) > 0) c.bloc(6, y, 6, CLAIE);
        for (int e = 0; e < 6; e++) { int h = e; c.disque(6, 94 + h, 6, 3.2, (x, z, d) -> d > 2.1 || h == 0 ? (h == 1 || h == 4 ? CHARBON : h % 2 == 0 ? SAPIN : CHENE_NOIR) : h < 4 ? de(Material.STAINED_GLASS, 11) : null); }
        barre(c, 3, 101, 6, 9, 101, 6, .5, .5, CHARBON);
    }

    // Une poutre à « loin » du centre, dans cette direction, si elle laisse le passage.
    static void poutre(Puits p, Chantier c, int y, double angle, double loin) {
        double a = Math.toRadians(angle), ux = Math.cos(a), uz = Math.sin(a);
        double[] q = p.passage(y);
        double cote = q[0] * ux + q[1] * uz > 0 ? -1 : 1, px = ux * loin * cote, pz = uz * loin * cote;
        barre(c, px - uz * 15, y, pz + ux * 15, px + uz * 15, y, pz - ux * 15, 1.1, 1.1, MAT);
        for (int k = -7; k <= 7; k += 7) { int x = (int) Math.round(px - uz * k), z = (int) Math.round(pz + ux * k); if (p.forme.en(x, z) < p.r - 1) pendre(c, x, y - 1, z, 2 + Math.abs(k) / 4, CHAINE, LUEUR); }
    }

    // ---------- l'arbre creux ----------

    static B aubier(int x, int y, int z, double a) {
        double v = Math.sin(a * 11 + Math.sin(y * .07) * 2.5) + Chantier.alea(5, (int) Math.round(a * 15), y / 3) * .8;
        if (Chantier.alea(8, (int) Math.round(a * 13), y) < .012) return LUEUR;
        return v > .9 ? de(Material.LOG, 12) : v > .1 ? de(Material.LOG, 13) : v > -.5 ? NOIR : Chantier.alea(6, (int) Math.round(a * 15), y) < .3 ? de(Material.LEAVES, 4) : de(Material.LOG, 13);
    }

    static void arbre(Puits p, Chantier c) {
        // Des champignons géants poussés sur la paroi : hauteur, angle, distance au centre, rayon, sorte.
        double[][] t = { { 170, 160, 8, 6.5, 0 }, { 164, 60, 9, 6.5, 1 }, { 166, 300, 10.5, 4, 0 }, { 150, 230, 9, 5, 1 }, { 147, 20, 12, 3, 0 },
            { 135, 175, 6.5, 7.5, 0 }, { 129, 85, 9, 6.8, 1 }, { 131, 280, 10.5, 5, 0 }, { 114, 200, 9, 5, 0 }, { 110, 330, 11.5, 3, 1 },
            { 99, 190, 7, 7, 1 }, { 94, 270, 9, 6.6, 0 }, { 97, 100, 11, 5, 0 }, { 92, 15, 11.6, 4, 1 }, { 79, 150, 9.5, 5, 0 }, { 75, 0, 11, 4, 0 },
            { 61, 185, 9.4, 7, 0 }, { 56, 70, 9.6, 6.4, 1 }, { 59, 290, 9.8, 6.4, 0 }, { 55, 0, 11, 5.5, 1 }, { 38, 220, 11, 4, 1 }, { 34, 100, 11.5, 3.5, 0 } };
        for (double[] q : t) champignon(p, c, (int) q[0], q[1], q[2], q[3], q[4] == 0);
        // Des branches mortes en travers, des touffes de feuilles, des fruits qui brillent.
        for (int[] q : new int[][] { { 180, 100, 8 }, { 156, 30, 9 }, { 121, 110, 9 }, { 105, 60, 9 }, { 85, 20, 9 }, { 68, 120, 9 }, { 45, 60, 9 } }) branche(p, c, q[0], q[1], q[2]);
        for (int y = 30; y < p.haut - 6; y += 7) {
            double a = y * 2.4; int x = (int) Math.round(Math.cos(a) * 13), z = (int) Math.round(Math.sin(a) * 13);
            c.boule(x, y, z, 2.8, 2, 2.8, de(Material.LEAVES, y % 2 == 0 ? 4 : 7), .5);
            if (p.ecart((int) (x * .8), y, (int) (z * .8)) > 1) pendre(c, (int) (x * .8), y, (int) (z * .8), 2, de(Material.FENCE), LUEUR);
        }
    }

    static void champignon(Puits p, Chantier c, int y, double angle, double loin, double r, boolean rouge) {
        double a = Math.toRadians(angle), x = Math.cos(a) * loin, z = Math.sin(a) * loin;
        barre(c, Math.cos(a) * 15, y - 7, Math.sin(a) * 15, x, y - 1, z, 1.3, 1, de(Material.HUGE_MUSHROOM_1, 15));
        for (int h = 0; h < 4; h++) {
            double k = r * Math.sqrt(1 - h * h / 14.0) - (h == 3 ? 1.5 : 0); int e = h;
            c.disque((int) Math.round(x), y + h, (int) Math.round(z), k, (i, j, d) -> {
                if (p.ecart(i, y + e, j) <= .3 || e == 0 && d < k - 1.5) return null;
                return rouge && Math.floorMod(i * 5 + j * 3 + e, 13) < 2 ? laine(0) : de(rouge ? Material.HUGE_MUSHROOM_2 : Material.HUGE_MUSHROOM_1, 14);
            });
        }
        c.disque((int) Math.round(x), y, (int) Math.round(z), r - 1.5, (i, j, d) -> p.ecart(i, y, j) > .3 ? (i + j & 3) == 0 ? LUEUR : de(Material.HUGE_MUSHROOM_1, 0) : null);
    }

    static void branche(Puits p, Chantier c, int y, double angle, double loin) {
        double a = Math.toRadians(angle), ux = Math.cos(a), uz = Math.sin(a);
        double[] q = p.passage(y);
        double cote = q[0] * ux + q[1] * uz > 0 ? -1 : 1, px = ux * loin * cote, pz = uz * loin * cote;
        barre(c, px - uz * 14, y - 3, pz + ux * 14, px, y + 1, pz, 1.7, 1.2, de(Material.LOG, 12)); barre(c, px, y + 1, pz, px + uz * 14, y - 1, pz - ux * 14, 1.2, 1.7, de(Material.LOG, 12));
        c.boule((int) Math.round(px), y + 2, (int) Math.round(pz), 2.4, 1.6, 2.4, de(Material.LEAVES, 4), .4);
    }

    // ---------- la ruche ----------

    static final B CIRE = argile(1), MIEL = argile(4), EPONGE = de(Material.SPONGE);

    // Distance au bord de l'alvéole la plus proche, pour des alvéoles de ce rayon (0 : sur la cire).
    static double cellule(double x, double z, double r) {
        double w = r * 2, h = r * Math.sqrt(3), m = 99;
        int j0 = (int) Math.round(z / h);
        for (int j = j0 - 1; j <= j0 + 1; j++) { double o = Math.floorMod(j, 2) * r; int i0 = (int) Math.round((x - o) / w); for (int i = i0 - 1; i <= i0 + 1; i++) { double dx = Math.abs(x - o - i * w), dz = Math.abs(z - j * h); m = Math.min(m, Math.max(dx, dx / 2 + dz * .866)); } }
        return r - m;
    }

    static B alveoles(int x, int y, int z, double a) {
        double u = a * 14, d = cellule(u, y, 4);
        if (d < .8) return CIRE;
        double v = Chantier.alea(9, (int) Math.round(u / 8), y / 7);
        return v < .3 ? (d > 2 ? LUEUR : verre(1)) : v < .65 ? MIEL : v < .8 ? OR : EPONGE;
    }

    static void ruche(Puits p, Chantier c) {
        int n = 0;
        for (int y : new int[] { 149, 116, 82, 47 }) {
            double[] q = p.passage(y); int g = n++;
            // Un rayon de miel : l'alvéole du passage est ouverte, les autres pleines ou bouchées.
            for (int e = 0; e < 3; e++) { int h = e; p.etage(c, y - e, (x, z, b) -> {
                double d = cellule(x - q[0], z - q[1], 4.6);
                if (d < 1) return CIRE;
                double v = Chantier.alea(20 + g, (int) Math.round((x - q[0]) / 9.2 + 40), (int) Math.round((z - q[1]) / 8));
                return h == 0 ? null : h == 1 ? (v < .5 ? verre(4) : EPONGE) : (v < .5 ? LUEUR : MIEL);
            }); }
            // Le miel qui coule dessous.
            for (int k = 0; k < 16; k++) { int[] s = p.place(c, y - 9, 1.5, 1); if (s == null || c.vide(s[0], y - 2, s[1])) continue; for (int h = 3; h < 4 + k % 6; h++) c.bloc(s[0], y - h, s[1], h % 2 == 0 ? verre(1) : verre(4)); }
        }
        abeille(c, 6, 131, 4, 1); abeille(c, 5, 99, -6, -1); abeille(c, 7, 64, 4, 1); abeille(c, 6, 32, -6, -1);
        for (int y : new int[] { 162, 134, 101, 66, 33 }) { double a = y * 1.7; for (int k = 0; k < 3; k++) { double b = a + k * 2.1; int x = (int) Math.round(Math.cos(b) * 12), z = (int) Math.round(Math.sin(b) * 12); if (p.ecart(x, y, z) > 3) c.boule(x, y, z, 3.4, 3.2, 3.4, k == 0 ? OR : MIEL, .15); } }
    }

    // Une abeille en vol, longue d'une dizaine de blocs, tournée vers « sens ».
    static void abeille(Chantier c, int x, int y, int z, int sens) {
        for (int i = -5; i <= 4; i++) { double r = i == -5 ? 1.2 : Math.sqrt(Math.max(0, 1 - i * i / 30.0)) * 3; B b = Math.floorMod(i, 4) < 2 ? laine(4) : laine(15); for (int h = -3; h <= 3; h++) for (int k = -3; k <= 3; k++) if (h * h + k * k <= r * r) c.bloc(x + k, y + h, z + i * sens, i == 4 ? laine(15) : b); }
        for (int q = -1; q <= 1; q += 2) {
            c.bloc(x + q, y + 1, z + 5 * sens, laine(0)); c.bloc(x + q, y + 3, z + 5 * sens, laine(15)); c.bloc(x + q, y + 4, z + 6 * sens, laine(15));
            for (int i = 0; i < 6; i++) for (int k = -1; k <= 1 + i / 3; k++) if (x + q * (2 + i) < 14) c.bloc(x + q * (1 + i), y + 4 + i / 3, z + (k - 1) * sens, i == 5 || k == 1 + i / 3 ? laine(0) : verre(0));
        }
        c.bloc(x, y, z - 6 * sens, laine(15));
    }
}
