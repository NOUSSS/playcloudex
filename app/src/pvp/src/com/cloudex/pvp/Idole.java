package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun : un temple dans la jungle. On en fait le tour au-dessus de la douve, on entre par la gueule de
// l'idole, on grimpe le puits et on sort au pied du grand escalier. Dix étapes, dix pièges.
final class Idole {
    static final int BAS = 55;             // l'eau de la douve
    static final int H = 72, TERRASSE = 90;

    // Où commence chaque étape, tourné vers la suite.
    static final Bati[] R = {
        Bati.route(-48, 64, -48, 0), Bati.route(0, 64, -48, 0), Bati.route(48, 67, -48, 1), Bati.route(48, 75, 0, 1), Bati.route(48, 75, 48, 2),
        Bati.route(0, 72, 48, 2), Bati.route(-48, 72, 48, 3), Bati.route(-48, 72, 0, 0), Bati.route(-7, 72, 0, 1), Bati.route(0, TERRASSE, -19, 1) };

    static int galerie(int v) { return v < 39 ? 0 : Math.min(3, v - 38); }
    static int gradins(int v) { int s = v - 8; return s < 0 ? 0 : s >= 32 ? 8 : s / 8 * 2 + Math.min(2, s % 8 / 2 + (s % 8 < 4 ? 1 : 0)); }
    static int descente(int v) { return v < 38 ? 0 : Math.max(-3, 37 - v); }
    static int grand(int v) { return v < 5 ? 0 : Math.min(16, (int) Math.ceil((v - 4) * .6)); }

    static final int[][] PARKOUR = { { 0, 8, 0 }, { 1, 13, 1 }, { -1, 18, 0 }, { 0, 28, 1 }, { -2, 32, 0 }, { 1, 36, 1 } };   // u, v, couleur
    static final int[][] SURS = { { -3, 11 }, { 2, 14 }, { -1, 18 }, { 3, 21 }, { -4, 27 }, { 0, 29 }, { 3, 33 }, { -2, 36 } };
    static final int[] LANCES = { 9, 12, 15, 20, 23, 26, 31, 34, 37 };
    // Le chemin entre les mines, de l'entrée de la salle à sa sortie.
    static final int[][] SENTIER = { { 0, 21 }, { 0, 23 }, { -4, 23 }, { -4, 27 }, { 3, 27 }, { 3, 31 }, { -1, 31 }, { -1, 34 }, { 0, 34 }, { 0, 36 } };

    // Le tour du puits : à la distance s du départ, la case { x, z } au milieu du rebord et sa hauteur.
    static final int TOUR = 49;
    static int[] puits(int s) {
        int[] p = s <= 7 ? new int[] { -7, s } : s <= 21 ? new int[] { s - 14, 7 } : s <= 35 ? new int[] { 7, 28 - s } : new int[] { 42 - s, -7 };
        int h = 0;
        for (int m : MARCHES) if (s >= m) h++;
        return new int[] { p[0], p[1], h };
    }
    static final int[] MARCHES = { 4, 10, 12, 14, 16, 18, 24, 26, 28, 30, 32, 38, 40, 44, 46 };
    // Les pierres qui sortent du mur : de s à s + 1, profondeur, retard.
    static final int[][] POUSSOIRS = { { 11, 3, 0 }, { 15, 2, 20 }, { 25, 3, 30 }, { 29, 2, 0 }, { 33, 3, 44 }, { 39, 3, 14 } };

    static Piste piste() {
        Piste p = new Piste();
        p.porte(R[0], 5, 4, 6);
        // 1. Le pont qui s'effondre.
        p.etape(R[0], new int[] { 0, 0, 0 }, new int[] { 0, 0, 43 }).arche(R[0].a(0, 0, 43), 2, 4).bord(R[0], 2, 11, 37);
        for (int v = 12; v <= 20; v += 2) { int m = v % 4 == 0 ? 0 : -1; p.dalle(R[0], -2, 0, v, m, v + 1).dalle(R[0], m + 1, 0, v, 2, v + 1); }
        for (int v = 27; v <= 35; v += 2) { int m = v % 4 == 3 ? 0 : -1; p.dalle(R[0], m == 0 ? -2 : 0, 0, v, m == 0 ? 0 : 2, v + 1); }
        // 2. Les lance-flèches.
        p.etape(R[1], new int[] { 0, 0, 0 }, new int[] { 0, 0, 38 }, new int[] { 0, 3, 43 }).arche(R[1].a(0, 3, 43), 2, 4).bord(R[1], 3, 7, 38);
        for (int n = 0; n < LANCES.length; n++) {
            int v = LANCES[n], sens = n % 2 == 0 ? 1 : -1, retard = n % 3 * 14 + n / 3 * 8;
            p.piege("Une flèche enflammée", R[1], n < 6 ? 48 : 40, 1, (i, t) -> volee(i, 3, 1.6, v, sens, tour(t, retard, v < 30 ? 48 : 40)));
        }
        // 3. Les gradins à piques.
        p.etape(R[2], new int[] { 0, 0, 0 }, new int[] { 0, 0, 7 }, new int[] { 0, 8, 40 }, new int[] { 0, 8, 43 }).arche(R[2].a(0, 8, 43), 2, 4).bord(R[2], 3, 8, 40);
        p.piege("Des piques", R[2], 60, 2, (i, t) -> {
            for (int n = 0; n < 4; n++) {
                int v = 13 + n * 8, r = n * 16;
                if (n == 1) pique(i, Idole::gradins, -3, 3, v, v + 1, tour(t, r, 60), BARREAU);
                else { pique(i, Idole::gradins, -3, 0, v, v + 1, tour(t, r, 60), BARREAU); pique(i, Idole::gradins, 1, 3, v, v + 1, tour(t, r + 30, 60), BARREAU); }
                if (n > 1) pique(i, Idole::gradins, -3, 3, v - 3, v - 3, tour(t, r + 40, 60), BARREAU);
            }
        });
        // 4. Les pierres rouges et bleues.
        p.etape(R[3], new int[] { 0, 0, 0 }, new int[] { 0, 0, 8 }, new int[] { 1, 0, 13 }, new int[] { -1, 0, 18 }, new int[] { 0, 0, 23 }, new int[] { 0, 0, 28 }, new int[] { -2, 0, 32 }, new int[] { 1, 0, 36 }, new int[] { 0, 0, 43 }).arche(R[3].a(0, 0, 43), 2, 4);
        p.piege("Dans le vide", R[3], 88, 2, (i, t) -> {
            for (int[] q : PARKOUR) {
                int k = tour(t, q[2] * 44, 88);
                if (k >= 58) continue;
                // Elle pâlit avant de disparaître.
                B b = k >= 40 && k / 4 % 2 == 0 ? argile(0) : argile(q[2] == 0 ? 14 : 11);
                int l = q[1] > 30 ? 0 : 1;
                i.boite(q[0] - 1, 0, q[1] - 1, q[0] + l, 0, q[1] + l, b);
            }
            if (t % 44 == 0) i.son(0, 1, 20, Sound.NOTE_STICKS, 1.5f, t == 0 ? 1 : 1.4f);
        });
        // 5. Les haches.
        p.etape(R[4], new int[] { 0, 0, 0 }, new int[] { 0, 0, 37 }, new int[] { 0, -3, 43 }).arche(R[4].a(0, -3, 43), 2, 4).bord(R[4], 2, 8, 38);
        for (int n = 0; n < 5; n++) {
            int v = 10 + n * 6; double phase = new double[] { 0, .3, .1, .45, .2 }[n];
            p.piege("Une hache", R[4], 64, 2, (i, t) -> {
                hache(i, v, 12, 11, 1.05, t / 64.0 + phase, de(Material.IRON_FENCE), ACIER);
                double f = (t / 64.0 + phase) * 2 % 1;
                if (f < 2 / 32.0) i.son(0, 3, v, Sound.ENDERDRAGON_WINGS, .5f, .6f);
            });
        }
        // 6. Le four.
        p.etape(R[5], new int[] { 0, 0, 0 }, new int[] { 0, 0, 43 }).arche(R[5].a(0, 0, 43), 2, 4);
        for (int n = 0; n < 2; n++) { int r = n * 55; int v0 = n == 0 ? 9 : 25, v1 = n == 0 ? 23 : 39; p.piege("Le four", R[5], 110, 1, (i, t) -> Piege.four(i, -5, 5, v0, v1, tour(t, r, 110), 70, 100, Idole::sur)); }
        // 7. Les pierres qui tombent.
        p.etape(R[6], new int[] { 0, 0, 0 }, new int[] { 0, 0, 43 }).arche(R[6].a(0, 0, 43), 2, 4).bord(R[6], 2, 8, 40);
        for (int n = 0; n < 5; n++) { int v = 9 + n * 6, r = n * 20; p.piege("Écrasé", R[6], 54, 1, (i, t) -> presse(i, -2, 2, v, v + 3, 0, 5, 3, tour(t, r, 54), de(Material.SMOOTH_BRICK, 3), BRIQUE_NETHER)); }
        // 8. La gueule de l'idole, puis les mines.
        p.etape(R[7], new int[] { 0, 0, 0 }, new int[] { 0, 0, 21 }, new int[] { -4, 0, 23 }, new int[] { -4, 0, 27 }, new int[] { 3, 0, 27 }, new int[] { 3, 0, 31 }, new int[] { -1, 0, 31 }, new int[] { -1, 0, 34 }, new int[] { 0, 0, 38 }).arche(R[7].a(0, 0, 37), 1, 3);
        p.piege("Croqué par l'idole", R[7], 64, 1, (i, t) -> {
            int d = t < 26 ? 0 : t < 34 ? 1 : t < 37 ? 2 : t < 50 ? 3 : t < 57 ? 2 : 1;
            for (int u = -3; u <= 3; u++) for (int h = 0; h < d; h++) {
                boolean dent = h == d - 1 && u % 2 != 0;
                if (dent && d < 3) continue;
                B b = h == d - 1 ? QUARTZ : argile(14);
                i.boite(u, 6 - h, 15, u, 6 - h, 17, b).boite(u, 1 + h, 15, u, 1 + h, 17, b);
            }
            if (d > 0) i.mort(-3, 15, 3, 17, 1, 1 + d - .1, .15).mort(-3, 15, 3, 17, 7 - d, 7, .15);
            if (t == 26) i.son(0, 3, 15, Sound.ENDERDRAGON_GROWL, .5f, 1.2f);
            if (t == 37) i.son(0, 3, 15, Sound.ANVIL_LAND, .6f, .6f);
        });
        for (int u = -6; u <= 6; u++) for (int v = 22; v <= 35; v++) if (!sentier(u, v)) p.mine(R[7], u, 1, v);
        // 9. Le puits.
        int[][] c = { cote(0), cote(7), cote(14), cote(21), cote(28), cote(35), cote(42), cote(49), { 0, 15, -10 }, { 0, 18, -15 }, { 0, 18, -16 } };
        p.etape(R[8], 6, 3, 8, c).arche(Bati.route(-7, TERRASSE, -15, 3), 1, 3);
        for (int[] q : POUSSOIRS) p.piege("Poussé dans la lave", R[8], 60, 2, (i, t) -> {
            int k = tour(t, q[2], 60), d = k < 28 ? 0 : k < 32 ? 1 : k < 46 ? q[1] : k < 52 ? 2 : 1;
            d = Math.min(d, q[1]);
            for (int s = q[0]; s <= q[0] + 1; s++) for (int e = 0; e < d; e++) {
                int[] a = puits(s); int[] w = vers(s);
                int x = a[0] + w[0] * (1 - e), z = a[1] + w[1] * (1 - e), h = Math.max(puits(q[0])[2], puits(q[0] + 1)[2]);
                i.boite(-(x + 7), h + 1, z, -(x + 7), h + 2, z, de(Material.SMOOTH_BRICK, 3)).mort(-(x + 7), z, -(x + 7), z, h + .6, h + 2.95, .12);
            }
            if (k == 28) i.son(-(puits(q[0])[0] + 7), puits(q[0])[2] + 1, puits(q[0])[1], Sound.PISTON_EXTEND, .8f, .7f);
        });
        // 10. Le grand escalier et ses rochers.
        p.etape(R[9], new int[] { 0, 0, 0 }, new int[] { 0, 0, 4 }, new int[] { 0, 16, 31 }, new int[] { 0, 16, 40 }).arche(R[9].a(0, 16, 39), 2, 4).bord(R[9], 4, 6, 33);
        for (int n = 0; n < 3; n++) {
            int u = -4 + n * 3, r = n * 32;
            p.piege("Un rocher", R[9], 96, 3, (i, t) -> {
                int k = tour(t, r, 96) / 3, v = 32 - k;
                if (v < 4) return;
                rouler(i, Idole::grand, u, u + 2, v, 1, k, de(Material.MOSSY_COBBLESTONE), PAVE);
                if (k % 3 == 0) i.son(u + 1, grand(v) + 1, v, Sound.DIG_STONE, .8f, .5f);
            });
        }
        new Marais(p, -Acte.ECART);
        new Volcan(p, Acte.ECART);
        return p;
    }

    // Un point du puits dans le repère de son étape.
    static int[] cote(int s) { int[] q = puits(s); return new int[] { -(q[0] + 7), q[2], q[1] }; }

    // Du milieu du rebord vers le mur.
    static int[] vers(int s) { return s <= 7 ? new int[] { -1, 0 } : s <= 21 ? new int[] { 0, 1 } : s <= 35 ? new int[] { 1, 0 } : new int[] { 0, -1 }; }

    static boolean sur(int u, int v) { for (int[] s : SURS) if (u >= s[0] && u <= s[0] + 1 && v >= s[1] && v <= s[1] + 1) return true; return false; }

    static boolean sentier(int u, int v) {
        for (int i = 0; i + 1 < SENTIER.length; i++) { int[] a = SENTIER[i], b = SENTIER[i + 1]; if (u >= Math.min(a[0], b[0]) && u <= Math.max(a[0], b[0]) && v >= Math.min(a[1], b[1]) && v <= Math.max(a[1], b[1])) return true; }
        return false;
    }

    // ---------- construction ----------

    static final B MOUSSE = de(Material.SMOOTH_BRICK, 1), FELE = de(Material.SMOOTH_BRICK, 2), SCULPTE = de(Material.SMOOTH_BRICK, 3), PAVE_MOUSSU = de(Material.MOSSY_COBBLESTONE),
        CLAIR = de(Material.STONE, 6), FEUILLE = de(Material.LEAVES, 3 | 4), LIANE_BOIS = de(Material.LOG, 3);

    static B pierre(Chantier c, int x, int y, int z) { double a = Chantier.alea(c.graine + y * 31L, x, z), b = c.bruit(x * .16 + y * .1, z * .16 - y * .1); return b > .62 ? a < .5 ? MOUSSE : PAVE_MOUSSU : a < .12 ? FELE : a < .2 ? PAVE : BRIQUE; }

    static B dallage(Chantier c, int x, int z) { double a = c.alea(x, z); return a < .55 ? CLAIR : a < .7 ? FELE : a < .85 ? MOUSSE : BRIQUE; }

    static void construire(Chantier c, Piste p) {
        terrain(c);
        temple(c);
        for (int[] q : new int[][] { { -48, 64, -48 }, { 0, 64, -48 }, { 48, 67, -48 }, { 48, 75, 0 }, { 48, 75, 48 }, { 0, 72, 48 }, { -48, 72, 48 }, { -48, 72, 0 } }) plateforme(c, q[0], q[1], q[2]);
        pont(c); galerie(c); gradins(c); parkour(c); haches(c); four(c); crypte(c); gueule(c); puits(c); escalier(c);
        for (int i = 0; i < 7; i++) { Piste.Arche a = p.arches.get(i); portail(a.r().sur(c), a.demi(), a.haut()); }
        jungle(c);
        p.construire(c, FELE, Material.STONE_PLATE);
    }

    static double bord(int x, int z) { double a = Math.abs(x), b = Math.abs(z); return Math.pow(Math.pow(a, 5) + Math.pow(b, 5), .2); }

    // Une île carrée : la falaise et sa jungle, la douve, le socle du temple.
    static void terrain(Chantier c) {
        for (int x = -86; x <= 86; x++) for (int z = -86; z <= 86; z++) {
            double m = bord(x, z) + (c.bruit(x * .13, z * .13) - .5) * 7;
            if (m > 82) continue;
            int fond = BAS - 5 - (int) ((1 - m / 82) * 26 * (.6 + c.bruit(x * .07 + 40, z * .07) * .8));
            boolean eau = m > 34 && m < 62;
            int haut = eau ? BAS - 3 : m <= 34 ? 57 : (int) (BAS + 2 + Math.min(1, (m - 62) / 3) * (6 + 12 * c.relief(x * .06, z * .06)) - Math.max(0, m - 76) * 1.6);
            for (int y = Math.max(fond, haut - 7); y <= haut; y++) {
                B b = y == haut ? eau ? c.alea(x, z) < .5 ? de(Material.GRAVEL) : de(Material.CLAY) : HERBE : y > haut - 3 && !eau ? TERRE : c.alea(x * 3 + y, z) < .2 ? PAVE_MOUSSU : PIERRE;
                c.bloc(x, y, z, b);
            }
            for (int y = fond; y < Math.min(fond + 3, haut); y++) c.bloc(x, y, z, PIERRE);
            // Une falaise nue sur le bord.
            if (m > 77) for (int y = fond; y < haut - 6; y++) c.bloc(x, y, z, PIERRE);
            if (eau) for (int y = haut + 1; y <= BAS; y++) c.bloc(x, y, z, EAU);
            if (eau && m > 38 && c.alea(x + 7, z) < .03) c.bloc(x, BAS + 1, z, Material.WATER_LILY);
        }
    }

    // Les étages du temple, pleins, puis creusés par la salle, le puits et la sortie.
    static void temple(Chantier c) {
        int[][] etages = { { 32, 60 }, { 31, 78 }, { 26, 84 }, { 22, TERRASSE } };
        int y0 = 56;
        for (int[] e : etages) {
            int r = e[0], h = e[1];
            for (int y = y0; y <= h; y++) for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) {
                int m = Math.max(Math.abs(x), Math.abs(z));
                if (m < r - 3 && y < h - 1) { if (m > 9 && y > 60) continue; if (y < 66) continue; }
                boolean pilastre = m == r && Math.floorMod(Math.abs(Math.abs(x) == r ? z : x), 6) == 0;
                c.bloc(x, y, z, y == h && m < r ? dallage(c, x, z) : pilastre ? SCULPTE : pierre(c, x, y, z));
            }
            // Un creux entre les pilastres et une corniche.
            Bati b = new Bati(c, 0, 0, 0, 1, 0, 0, 1);
            if (h - y0 > 4) {
                b.corniche(-r, -r, r, r, h, Material.SMOOTH_STAIRS, true);
                b.corniche(-r, -r, r, r, y0, Material.SMOOTH_STAIRS, false);
                for (int k = -r + 3; k <= r - 3; k++) if (Math.floorMod(k, 6) == 3) for (int[] f : new int[][] { { k, -r }, { k, r }, { -r, k }, { r, k } }) { c.bloc(f[0], h - 3, f[1], argile(1)); c.bloc(f[0], h - 2, f[1], argile(14)); }
            }
            y0 = h + 1;
        }
        // Au sommet, ce qui porte le grand escalier et l'autel.
        for (int z = -14; z <= 22; z++) {
            int h = grand(z + 19), l = 7;
            for (int x = -l; x <= l; x++) for (int y = TERRASSE + 1; y <= TERRASSE + h; y++) if (Math.abs(x) >= l - 1 || y > TERRASSE + h - 2 || z > 20) c.bloc(x, y, z, pierre(c, x, y, z));
        }
        for (int k = 0; k < 3; k++) { int l = 16 - k * 4, h = TERRASSE + 5 + k * 5; for (int y = TERRASSE + 1 + k * 5; y <= h; y++) for (int x = -l; x <= l; x++) for (int z = -6 + k * 7; z <= 21; z++) if (Math.abs(x) > 7 && (Math.abs(x) > l - 2 || y > h - 1 || z < -4 + k * 7 || z > 19)) c.bloc(x, y, z, y == h ? dallage(c, x, z) : pierre(c, x, y, z)); }
    }

    static void plateforme(Chantier c, int x, int y, int z) {
        for (int a = -5; a <= 5; a++) for (int b = -5; b <= 5; b++) {
            boolean coin = Math.abs(a) == 5 && Math.abs(b) == 5, bord = Math.abs(a) == 5 || Math.abs(b) == 5;
            c.bloc(x + a, y, z + b, coin ? SCULPTE : bord ? MOUSSE : Math.abs(a) == Math.abs(b) ? FELE : dallage(c, x + a, z + b));
            c.bloc(x + a, y - 1, z + b, pierre(c, x + a, y - 1, z + b));
            int m = Math.max(Math.abs(a), Math.abs(b));
            for (int k = y - 2; k > BAS - 4; k--) if (m <= Math.max(3, 5 - (y - 2 - k)) && m > 0) c.bloc(x + a, k, z + b, pierre(c, x + a, k, z + b));
        }
        Bati o = new Bati(c, x, y, z, 1, 0, 0, 1);
        o.corniche(-5, -5, 5, 5, -1, Material.SMOOTH_STAIRS, true);
        for (int a : new int[] { -5, 5 }) for (int b : new int[] { -5, 5 }) { o.boite(a, 1, b, a, 2, b, de(Material.COBBLE_WALL, 1)); o.bloc(a, 3, b, LUEUR); o.bloc(a, 4, b, de(Material.STEP, 5)); }
    }

    // Le cadre d'un portail d'étape.
    static void portail(Bati b, int demi, int haut) {
        for (int s : new int[] { -1, 1 }) {
            b.boite(s * (demi + 1), 0, 0, s * (demi + 1), haut + 1, 0, OBSIDIENNE);
            b.boite(s * (demi + 2), 1, 0, s * (demi + 2), haut, 0, SCULPTE);
            b.marche(s * (demi + 2), haut + 1, 0, Material.SMOOTH_STAIRS, s < 0 ? Bati.DROITE : Bati.GAUCHE, false);
        }
        b.boite(-demi, haut + 1, 0, demi, haut + 1, 0, OBSIDIENNE).boite(-demi, haut + 2, 0, demi, haut + 2, 0, SCULPTE).bloc(0, haut + 2, 0, OR);
        b.boite(-demi, 0, 0, demi, 0, 0, OBSIDIENNE);
    }

    // Un chemin de pierre : dallage, bordure, dessous et piles jusqu'à l'eau.
    static void chaussee(Bati b, Profil sol, int demi, int v0, int v1, int pile) {
        for (int v = v0; v <= v1; v++) {
            int h = sol.en(v);
            boolean monte = v > v0 && h > sol.en(v - 1), descend = h < sol.en(v - 1) && v > v0;
            for (int u = -demi; u <= demi; u++) {
                b.bloc(u, h, v, dallage(b.c, b.wx(u, v), b.wz(u, v))).bloc(u, h - 1, v, pierre(b.c, b.wx(u, v), h, b.wz(u, v)));
                if (monte) b.marche(u, h, v, Material.SMOOTH_STAIRS, Bati.FOND, false);
                if (descend) b.marche(u, h + 1, v, Material.SMOOTH_STAIRS, Bati.DEVANT, false).bloc(u, h, v, BRIQUE);
            }
            if (pile > 0 && Math.floorMod(v, pile) < 2) for (int u = -demi + 1; u < demi; u++) for (int y = b.y + h - 2; y > BAS - 4; y--) b.bloc(u, y - b.y, v, pierre(b.c, b.wx(u, v), y, b.wz(u, v)));
        }
    }

    static void pont(Chantier c) {
        Bati b = R[0].sur(c);
        chaussee(b, v -> 0, 2, 6, 42, 0);
        for (int[] k : new int[][] { { 12, 21 }, { 24, 25 }, { 27, 36 } }) b.boite(-2, -1, k[0], 2, 0, k[1], AIR0);
        for (int v : new int[] { 9, 23, 39 }) {
            for (int u = -2; u <= 2; u++) for (int y = -2; b.y + y > BAS - 4; y--) for (int w = v - 1; w <= v + 1; w++) if (Math.abs(u) == 2 || w != v || y > -4) b.bloc(u, y, w, pierre(c, b.wx(u, w), y, b.wz(u, w)));
            for (int s : new int[] { -1, 1 }) b.marches(s * 2, v - 2, s * 2, v - 2, -1, Material.SMOOTH_STAIRS, Bati.FOND, true).marches(s * 2, v + 2, s * 2, v + 2, -1, Material.SMOOTH_STAIRS, Bati.DEVANT, true);
        }
        // Le parapet, en ruine, et des arches brisées.
        for (int v = 6; v <= 42; v++) for (int s : new int[] { -3, 3 }) {
            boolean fixe = v < 12 || v == 22 || v == 23 || v > 37;
            if (fixe) { b.bloc(s, 0, v, MOUSSE); if (c.alea(b.wx(s, v), b.wz(s, v)) < .75) b.bloc(s, 1, v, de(Material.COBBLE_WALL, 1)); }
            if (v == 9 || v == 23 || v == 39) { b.boite(s, -1, v, s, 5, v, BRIQUE); b.bloc(s, 6, v, SCULPTE); b.marche(s > 0 ? 2 : -2, 6, v, Material.SMOOTH_STAIRS, s > 0 ? Bati.DROITE : Bati.GAUCHE, true); if (v != 23) b.boite(-2, 7, v, 2, 7, v, MOUSSE).bloc(0, 6, v, LUEUR); }
        }
    }

    static final B AIR0 = Chantier.AIR;

    static void galerie(Chantier c) {
        Bati b = R[1].sur(c);
        chaussee(b, Idole::galerie, 3, 6, 42, 0);
        for (int v = 6; v <= 40; v++) for (int s : new int[] { -1, 1 }) {
            int x = b.wx(s * 4, v), z = b.wz(s * 4, v);
            int haut = 6 - (c.bruit(v * .5, s * 9) > .62 ? 2 : 0);
            for (int h = -2; h <= haut; h++) { b.bloc(s * 4, h, v, pierre(c, x, b.y + h, z)); if (v % 3 == 0 || h < 1) b.bloc(s * 5, h, v, pierre(c, x + 1, b.y + h, z)); }
            if (v % 6 < 2) for (int y = b.y - 3; y > BAS - 4; y--) for (int u = 0; u <= 5; u++) b.bloc(s * u, y - b.y, v, pierre(c, x + u, y, z));
            b.bloc(s * 4, haut + 1, v, v % 2 == 0 ? de(Material.SMOOTH_BRICK, 3) : de(Material.COBBLE_WALL, 1));
        }
        for (int n = 0; n < LANCES.length; n++) {
            int v = LANCES[n], s = n % 2 == 0 ? -1 : 1;
            // Une tête sculptée autour du lance-flèches, un repère rouge en face et au sol.
            Bati f = b.a(s * 4, 0, v);
            int face = s < 0 ? (b.ux > 0 ? 5 : b.ux < 0 ? 4 : b.uz > 0 ? 3 : 2) : (b.ux > 0 ? 4 : b.ux < 0 ? 5 : b.uz > 0 ? 2 : 3);
            f.boite(0, 1, -1, 0, 4, 1, argile(4)).bloc(0, 2, 0, de(Material.DISPENSER, face)).bloc(0, 1, 0, de(Material.DISPENSER, face)).bloc(0, 3, -1, de(Material.COAL_BLOCK)).bloc(0, 3, 1, de(Material.COAL_BLOCK)).bloc(0, 4, 0, OR).bloc(0, 1, -1, argile(1)).bloc(0, 1, 1, argile(1));
            for (int u = -3; u <= 3; u++) b.bloc(u, galerie(v), v, argile(14));
            b.bloc(-s * 4, 2, v, argile(15));
        }
        for (int v : new int[] { 7, 18, 29, 40 }) { b.boite(-4, 7, v, 4, 7, v, BRIQUE).boite(-4, 8, v, 4, 8, v, de(Material.STEP, 5)).bloc(0, 6, v, LUEUR).marche(-3, 6, v, Material.SMOOTH_STAIRS, Bati.GAUCHE, true).marche(3, 6, v, Material.SMOOTH_STAIRS, Bati.DROITE, true); }
    }

    static void gradins(Chantier c) {
        Bati b = R[2].sur(c);
        chaussee(b, Idole::gradins, 3, 6, 42, 8);
        for (int v = 6; v <= 42; v++) for (int s : new int[] { -1, 1 }) {
            int h = gradins(v);
            b.boite(s * 4, h - 3, v, s * 4, h + 1, v, v % 8 == 0 ? SCULPTE : MOUSSE);
            if (v % 8 == 4) { b.boite(s * 4, h + 1, v, s * 4, h + 3, v, BRIQUE).bloc(s * 4, h + 4, v, OR).bloc(s * 4, h + 5, v, LUEUR).bloc(s * 4, h + 6, v, de(Material.STEP, 5)); for (int y = b.y + h - 4; y > BAS - 4; y--) b.bloc(s * 4, y - b.y, v, pierre(c, v, y, s)); }
        }
        // Là où sortent les piques : une grille de pierre noire.
        for (int n = 0; n < 4; n++) for (int u = -3; u <= 3; u++) { int v = 13 + n * 8; b.bloc(u, gradins(v), v, argile(7)).bloc(u, gradins(v + 1), v + 1, argile(7)); if (n > 1) b.bloc(u, gradins(v - 3), v - 3, argile(7)); }
    }

    static void parkour(Chantier c) {
        Bati b = R[3].sur(c);
        for (int[] q : PARKOUR) {
            int l = q[1] > 30 ? 0 : 1;
            // Le socle qui portait la pierre.
            for (int u = q[0] - 1; u <= q[0] + l; u++) for (int v = q[1] - 1; v <= q[1] + l; v++) for (int y = b.y - 4 - (int) (c.alea(u, v) * 3); y > BAS - 4; y--) if (l == 0 || u == q[0] || v == q[1]) b.bloc(u, y - b.y, v, pierre(c, u, y, v));
            b.bloc(q[0], -3, q[1], argile(q[2] == 0 ? 14 : 11));
        }
        for (int u = -1; u <= 1; u++) for (int v = 22; v <= 24; v++) { for (int y = b.y; y > BAS - 4; y--) b.bloc(u, y - b.y, v, y == b.y ? dallage(c, u, v) : pierre(c, u, y, v)); }
        b.corniche(-1, 22, 1, 24, -1, Material.SMOOTH_STAIRS, true);
        chaussee(b, v -> 0, 2, 40, 42, 0);
        // Deux rangées de colonnes brisées.
        for (int n = 0; n < 6; n++) for (int s : new int[] { -6, 6 }) { int h = 2 + (int) (c.alea(n, s) * 9); Bati k = b.a(s, 0, 8 + n * 6); for (int y = BAS - 3 - b.y; y <= h; y++) k.bloc(0, y, 0, pierre(c, n, y, s)); k.corniche(0, 0, 0, 0, h > 6 ? h : -2, Material.SMOOTH_STAIRS, true); if (h > 6) k.boite(-1, h + 1, -1, 1, h + 1, 1, MOUSSE); }
    }

    static void haches(Chantier c) {
        Bati b = R[4].sur(c);
        chaussee(b, Idole::descente, 1, 6, 42, 0);
        for (int v = 6; v <= 36; v++) for (int s : new int[] { -1, 1 }) b.marche(s * 2, 0, v, Material.SMOOTH_STAIRS, s < 0 ? Bati.DROITE : Bati.GAUCHE, true);
        for (int n = 0; n < 5; n++) {
            int v = 10 + n * 6;
            // La potence : deux mâts dans l'eau, une poutre.
            for (int s : new int[] { -10, 10 }) { for (int y = BAS - 3 - b.y; y <= 13; y++) b.bloc(s, y, v, y % 4 == 0 ? PAVE_MOUSSU : LIANE_BOIS); b.bloc(s, 14, v, OR); for (int k = 1; k < 4; k++) b.bloc(s - (s > 0 ? k : -k), 13 - k + 0, v, k == 2 ? de(Material.FENCE) : AIR0); b.corniche(s, v, s, v, -8, Material.SMOOTH_STAIRS, true); }
            b.boite(-10, 13, v, 10, 13, v, b.ux != 0 ? de(Material.LOG, 3 | 4) : de(Material.LOG, 3 | 8)).bloc(0, 12, v, ACIER);
            for (int u = -1; u <= 1; u++) b.bloc(u, 0, v, argile(14));
            if (n < 4) for (int u = 0; u <= 1; u++) for (int y = -1; b.y + y > BAS - 4; y--) b.bloc(u, y, v + 3, pierre(c, u, y, v));
        }
    }

    static void four(Chantier c) {
        Bati b = R[5].sur(c);
        for (int v = 6; v <= 42; v++) for (int u = -6; u <= 6; u++) {
            boolean mur = Math.abs(u) == 6, feu = v >= 9 && v <= 39 && v != 24 && !mur;
            b.bloc(u, 0, v, mur ? BRIQUE_NETHER : !feu ? dallage(c, b.wx(u, v), b.wz(u, v)) : sur(u, v) ? CHARBON : c.alea(u, v) < .5 ? PIERRE : PAVE);
            b.bloc(u, -1, v, NETHER).bloc(u, -2, v, BRIQUE_NETHER);
            if (mur) { boolean pil = v % 6 == 0; for (int h = 1; h <= 7; h++) b.bloc(u, h, v, pil ? SCULPTE : h < 3 ? BRIQUE_NETHER : h == 4 && v % 6 == 3 ? de(Material.GLOWSTONE) : h > 2 && h < 6 && v % 6 > 1 && v % 6 < 5 ? de(Material.NETHER_FENCE) : pierre(c, v, h, u)); if (pil) b.boite(u + (u > 0 ? 1 : -1), -2, v, u + (u > 0 ? 1 : -1), 5, v, BRIQUE); }
            if (Math.abs(u) < 6 && (v % 6 == 0 || Math.abs(u) > 3)) b.bloc(u, 8, v, v % 6 == 0 ? BRIQUE_NETHER : pierre(c, v, 8, u));
        }
        b.corniche(-6, 6, 6, 42, 8, Material.NETHER_BRICK_STAIRS, false);
        for (int v = 9; v <= 39; v += 10) for (int u = -4; u <= 4; u += 4) for (int y = -3; b.y + y > BAS - 4; y--) b.boite(u, y, v, u + 1, y, v + 1, pierre(c, u, y, v));
        // La cheminée.
        for (int h = 9; h <= 20; h++) for (int u = -2; u <= 2; u++) for (int v = 22; v <= 26; v++) if (Math.max(Math.abs(u), Math.abs(v - 24)) == (h > 14 ? 1 : 2)) b.bloc(u, h, v, h % 4 == 0 ? BRIQUE_NETHER : pierre(c, u, h, v));
        // Fermée aux deux bouts, sauf la porte.
        for (int v : new int[] { 6, 42 }) for (int u = -5; u <= 5; u++) for (int h = 1; h <= 7; h++) if (Math.abs(u) > 2 || h > 4) b.bloc(u, h, v, h == 5 && Math.abs(u) < 3 ? OR : pierre(c, u, h, v));
    }

    static void crypte(Chantier c) {
        Bati b = R[6].sur(c);
        chaussee(b, v -> 0, 2, 6, 42, 9);
        for (int v = 7; v <= 41; v++) {
            boolean sous = v >= 9 && v <= 36 && (v - 9) % 6 < 4;
            for (int s : new int[] { -1, 1 }) for (int h = -2; h <= 8; h++) b.bloc(s * 3, h, v, sous || h < 2 || h > 6 ? pierre(c, v, h, s) : v % 6 == 1 && h == 4 ? LUEUR : h > 5 ? SCULPTE : AIR0);
            for (int u = -2; u <= 2; u++) { b.bloc(u, 9, v, pierre(c, u, 9, v)); if (!sous) b.bloc(u, 8, v, SCULPTE); else b.bloc(u, 0, v, (u + v) % 2 == 0 ? argile(7) : FELE); }
            b.marche(-3, 9, v, Material.SMOOTH_STAIRS, Bati.DROITE, false).marche(3, 9, v, Material.SMOOTH_STAIRS, Bati.GAUCHE, false);
            b.bloc(0, 10, v, v % 6 == 1 ? OR : de(Material.STEP, 5));
        }
    }

    static void gueule(Chantier c) {
        Bati b = R[7].sur(c);
        chaussee(b, v -> 0, 2, 6, 14, 5);
        for (int v = 6; v <= 13; v++) for (int s : new int[] { -3, 3 }) { b.bloc(s, 0, v, MOUSSE).bloc(s, 1, v, de(Material.COBBLE_WALL, 1)); if (v == 8 || v == 12) b.boite(s, 1, v, s, 3, v, SCULPTE).bloc(s, 4, v, LUEUR); }
        // Le visage : un masque de pierre sur toute la façade.
        for (int u = -12; u <= 12; u++) for (int h = -12; h <= 20; h++) {
            double d = Math.pow(Math.abs(u) / 12.0, 3.2) + Math.pow(Math.abs(h - 4) / 16.5, 3.2);
            if (d > 1) continue;
            int avant = d > .72 ? 16 : 14;
            boolean bouche = Math.abs(u) <= 3 && h >= 1 && h <= 6;
            for (int v = avant; v <= 21; v++) if (!bouche) b.bloc(u, h, v, h < -2 ? pierre(c, u, h, v) : argile(d > .72 ? 12 : h > 15 ? 1 : 4));
        }
        for (int s : new int[] { -1, 1 }) {
            b.boite(s * 4, 0, 13, s * 4, 7, 13, argile(14));                       // les lèvres
            for (int u = 5; u <= 8; u++) for (int h = 11; h <= 13; h++) b.bloc(s * u, h, 13, u == 6 && h < 13 || u == 7 && h < 13 ? LUEUR : CHARBON);   // les yeux
            b.boite(s * 4, 15, 13, s * 9, 15, 13, argile(12)).boite(s * 6, 14, 13, s * 9, 14, 13, argile(12));   // les sourcils
            b.boite(s * 11, 6, 13, s * 13, 12, 16, argile(4)).boite(s * 12, 7, 12, s * 12, 9, 12, OR);            // les oreilles et leurs disques
            b.boite(s * 8, 4, 13, s * 9, 7, 13, argile(14));                       // les joues peintes
        }
        b.boite(-3, 7, 13, 3, 7, 13, argile(14)).boite(-3, 0, 13, 3, 0, 13, argile(14)).boite(-1, 8, 12, 1, 10, 13, argile(1)).boite(0, 9, 11, 0, 11, 12, argile(1));   // la bouche, le nez
        // La coiffe de plumes.
        for (int k = -6; k <= 6; k++) { int l = 11 - Math.abs(k) / 2; for (int i = 0; i < l; i++) { double a = k * .19; int u = (int) Math.round(Math.sin(a) * (15 + i)), h = 5 + (int) Math.round(Math.cos(a) * (14 + i)); b.boite(u, h, 16, u, h, 17, i > l - 3 ? OR : argile(k % 3 == 0 ? 14 : k % 2 == 0 ? 5 : 9)); } }
        // La gorge et la salle aux mines.
        b.boite(-3, 1, 14, 3, 6, 21, AIR0).boite(-3, 0, 14, 3, 0, 21, argile(14)).boite(-6, 1, 22, 6, 6, 35, AIR0).boite(-7, 7, 21, 7, 7, 36, BRIQUE).boite(-7, 0, 21, 7, 6, 21, SCULPTE).boite(-3, 1, 21, 3, 5, 21, AIR0);
        for (int v = 22; v <= 35; v++) for (int u = -7; u <= 7; u++) {
            if (Math.abs(u) == 7) b.boite(u, 0, v, u, 6, v, v % 4 == 0 ? SCULPTE : pierre(c, u, 0, v)).bloc(u, 3, v, v % 4 == 2 ? LUEUR : BRIQUE);
            else b.bloc(u, 0, v, sentier(u, v) ? CLAIR : c.alea(u, v) < .5 ? GRES : GRES_LISSE);
        }
        for (int v = 24; v <= 34; v += 5) for (int u = -4; u <= 4; u += 8) b.bloc(u, 7, v, LUEUR);
        b.boite(-7, 0, 36, 7, 6, 36, BRIQUE).boite(-1, 1, 36, 1, 3, 38, AIR0).boite(-1, 0, 36, 1, 0, 38, CLAIR).boite(-2, 0, 37, -2, 4, 37, OBSIDIENNE).boite(2, 0, 37, 2, 4, 37, OBSIDIENNE).boite(-1, 4, 37, 1, 4, 37, OBSIDIENNE);
    }

    static void puits(Chantier c) {
        for (int x = -9; x <= 9; x++) for (int z = -9; z <= 9; z++) for (int y = 66; y <= TERRASSE - 1; y++) {
            int m = Math.max(Math.abs(x), Math.abs(z));
            c.bloc(x, y, z, m == 9 ? Math.floorMod(x + z, 6) == 3 && y % 5 == 0 ? LUEUR : pierre(c, x, y, z) : y <= 69 ? Piege.LAVE : AIR0);
        }
        // La lumière du jour tombe par une verrière.
        for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) c.bloc(x, TERRASSE, z, verre(4));
        c.boite(-10, 73, -1, -9, 75, 1, AIR0); c.boite(-10, 72, -1, -9, 72, 1, CLAIR); c.boite(-8, 72, -2, -6, 72, 0, CLAIR);
        for (int s = 0; s <= TOUR; s++) {
            int[] q = puits(s), w = vers(s);
            boolean coin = s == 7 || s == 21 || s == 35 || s == 49;
            if (s == 42 || s == 43) continue;                                       // un trou à sauter
            boolean monte = s > 0 && q[2] > puits(s - 1)[2];
            for (int a = -1; a <= 1; a++) for (int e = coin ? -1 : 0; e <= (coin ? 1 : 0); e++) {
                int x = coin ? q[0] + a : q[0] + w[0] * a, z = coin ? q[1] + e : q[1] + w[1] * a, y = 72 + q[2];
                c.bloc(x, y, z, dallage(c, x, z)); c.bloc(x, y - 1, z, SCULPTE);
                if (monte && !coin) c.bloc(x, y, z, Material.SMOOTH_STAIRS, s <= 7 ? 2 : s <= 21 ? 0 : s <= 35 ? 3 : 1);
            }
        }
        for (int[] q : POUSSOIRS) for (int s = q[0]; s <= q[0] + 1; s++) { int[] a = puits(s), w = vers(s); int h = Math.max(puits(q[0])[2], puits(q[0] + 1)[2]); for (int k = 1; k <= 2; k++) c.bloc(a[0] + w[0] * 2, 72 + h + k, a[1] + w[1] * 2, BRIQUE_NETHER); }
        // La sortie vers la terrasse.
        for (int z = -9; z >= -15; z--) { int y = 87 + Math.min(3, (-z - 8) / 2); c.boite(-8, y + 1, z, -6, y + 4, z, AIR0); c.boite(-8, y, z, -6, y, z, CLAIR); if (z % 2 == 0 && z > -15) c.boite(-8, y, z, -6, y, z, de(Material.SMOOTH_STAIRS, 3)); }
        c.boite(-9, 88, -14, -9, 93, -9, BRIQUE); c.boite(-5, 88, -14, -5, 93, -9, BRIQUE);
        Bati b = Bati.route(-7, TERRASSE, -15, 3).sur(c);
        for (int s : new int[] { -2, 2 }) b.boite(s, 0, 0, s, 4, 0, OBSIDIENNE);
        b.boite(-1, 4, 0, 1, 4, 0, OBSIDIENNE).boite(-2, 5, 0, 2, 5, 0, SCULPTE).bloc(0, 5, 0, OR).boite(-1, 0, 0, 1, 0, 0, OBSIDIENNE);
    }

    static void escalier(Chantier c) {
        Bati b = R[9].sur(c);
        chaussee(b, Idole::grand, 4, 4, 42, 0);
        for (int v = 4; v <= 34; v++) for (int s : new int[] { -1, 1 }) {
            int h = grand(v);
            b.boite(s * 5, h - 1, v, s * 5, h + 1, v, v % 5 == 0 ? OR : argile(14)).boite(s * 6, h - 2, v, s * 6, h, v, SCULPTE);
            if (v % 9 == 5) b.boite(s * 5, h + 2, v, s * 5, h + 3, v, SCULPTE).bloc(s * 5, h + 4, v, LUEUR);
        }
        // L'autel : l'arrivée sous une arche d'or, l'idole au-dessus.
        b.boite(-7, 15, 35, 7, 15, 43, SCULPTE).boite(-7, 16, 35, 7, 16, 43, CLAIR).boite(-2, 16, 35, 2, 16, 43, OR);
        for (int s : new int[] { -3, 3 }) b.boite(s, 17, 39, s, 21, 39, OR);
        b.boite(-3, 21, 39, 3, 21, 39, OR).boite(-2, 22, 39, 2, 22, 39, argile(14));
        for (int u : new int[] { -7, 7 }) for (int v : new int[] { 36, 42 }) b.boite(u, 17, v, u, 24, v, SCULPTE).bloc(u, 20, v, OR);
        b.boite(-8, 25, 35, 8, 25, 43, BRIQUE).corniche(-8, 35, 8, 43, 25, Material.SMOOTH_STAIRS, true).croupe(-8, 35, 8, 43, 26, Material.SMOOTH_STAIRS, argile(1), 4).boite(-1, 30, 38, 1, 32, 40, OR).bloc(0, 33, 39, LUEUR).boite(-5, 24, 38, 5, 24, 40, LUEUR);
        for (int v = 35; v <= 43; v += 1) for (int s : new int[] { -7, 7 }) if (v != 36 && v != 42) b.bloc(s, 17, v, de(Material.COBBLE_WALL, 1));
    }

    // Arbres sur la falaise, lianes sur les murs, cascades dans la douve.
    static void jungle(Chantier c) {
        for (int k = 0; k < 620; k++) {
            int x = c.hasard.nextInt(165) - 82, z = c.hasard.nextInt(165) - 82;
            double m = bord(x, z);
            if (m < 65 || m > 79) continue;
            int y = 100;
            while (y > 50 && c.vide(x, y, z)) y--;
            if (c.id(x, y, z) != Material.GRASS.getId()) continue;
            if (k % 5 == 0) grand(c, x, y + 1, z, 12 + c.hasard.nextInt(9)); else if (k % 5 < 3) c.chene(x, y + 1, z, 5 + c.hasard.nextInt(4), Material.LOG, 3, Material.LEAVES, 3); else c.boule(x, y + 1, z, 2, 1.4, 2, FEUILLE, .3);
        }
        for (int x = -84; x <= 84; x++) for (int z = -84; z <= 84; z++) {
            double a = Chantier.alea(5, x, z);
            if (bord(x, z) > 60) { for (int y = 60; y < 85; y++) if (c.id(x, y, z) == Material.GRASS.getId() && c.vide(x, y + 1, z)) { if (a < .55) c.bloc(x, y + 1, z, Material.LONG_GRASS, a < .3 ? 2 : 1); else if (a < .62) c.boule(x, y + 1, z, 1, 1, 1, FEUILLE, .2); else if (a > .985) c.bloc(x, y + 1, z, Material.MELON_BLOCK); } continue; }
            if (a > .09) continue;
            // Des feuillages qui pendent des corniches et des piles, jamais au-dessus du chemin.
            for (int y = 88; y > BAS + 3; y--) if (!c.vide(x, y, z) && c.vide(x, y - 1, z) && Math.abs(bord(x, z) - 48) > 6.5 && Math.max(Math.abs(x), Math.abs(z)) > 21) { int l = 1 + (int) (Chantier.alea(9, x, z) * 5); for (int i = 1; i <= l && c.vide(x, y - i, z); i++) c.bloc(x, y - i, z, FEUILLE); break; }
        }
        for (int[] q : new int[][] { { -62, 20 }, { 62, -22 }, { 24, 62 }, { -20, -62 } }) for (int k = -2; k <= 2; k++) {
            boolean ns = Math.abs(q[1]) == 62; int x = ns ? q[0] + k : q[0], z = ns ? q[1] : q[1] + k, dx = ns ? 0 : -Integer.signum(q[0]), dz = ns ? -Integer.signum(q[1]) : 0;
            int haut = 64 + Math.abs(k) % 2;
            c.boite(x - dx, BAS - 2, z - dz, x - dx, haut, z - dz, PIERRE); c.bloc(x - dx, haut + 1, z - dz, EAU);
            for (int y = haut + 1; y > BAS; y--) c.bloc(x, y, z, de(Material.STATIONARY_WATER, 8));
            for (int e = 1; e < 3; e++) c.boite(x + dx * e, BAS + 1, z + dz * e, x + dx * e, 72, z + dz * e, AIR0);
        }
    }

    // Un grand arbre de la jungle : tronc de quatre, étages de feuilles.
    static void grand(Chantier c, int x, int y, int z, int h) {
        c.boule(x, y + h, z, 5, 2.4, 5, FEUILLE, .3);
        c.boule(x + 2, y + h - 5, z - 1, 3, 1.6, 3, FEUILLE, .3); c.boule(x - 2, y + h - 8, z + 2, 3, 1.4, 3, FEUILLE, .3);
        c.boite(x, y - 2, z, x + 1, y + h, z + 1, LIANE_BOIS);
    }
}
