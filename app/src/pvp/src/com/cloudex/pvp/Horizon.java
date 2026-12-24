package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Ce qu'on voit tout autour du lobby : l'île au crâne cornu et ses portiques, l'arbre géant, la tour des combats, et
// le dragon qui fait le tour du ciel.
final class Horizon {
    private static final int MER_Y = SOL - 3;
    private static final B VERMILLON = argile(14), LAQUE = de(Material.COAL_BLOCK), ECORCE = de(Material.LOG, 3 | 12), ECORCE_SOMBRE = de(Material.LOG, 12), FEUILLE = de(Material.LEAVES, 4), FEUILLE_SOMBRE = de(Material.LEAVES_2, 1 | 4), MOUSSE = de(Material.MOSSY_COBBLESTONE);

    static void construire(Chantier c) {
        crane(c, 0, -76);
        portique(c, 0, -42, 6, 13); portique(c, 0, -52, 7, 16);
        arbre(c, -72, 8);
        tour(c, 71, 4);
        new Dragon(c, Dragon.AZUR, 5.4, new double[] { -57, 76, 16 }, new double[] { -72, 81, 25 }, new double[] { -90, 87, 9 }, new double[] { -78, 95, -10 }, new double[] { -50, 110, -32 }, new double[] { -24, 134, -58 }, new double[] { 14, 146, -68 }, new double[] { 54, 138, -58 },
            new double[] { 84, 120, -28 }, new double[] { 91, 108, 8 }, new double[] { 80, 104, 42 }, new double[] { 50, 116, 74 }, new double[] { 10, 130, 87 }, new double[] { -30, 126, 84 }, new double[] { -60, 117, 74 }, new double[] { -57, 106, 59 }, new double[] { -44, 93, 47 }).construire();
    }

    // Le crâne d'un ogre, deux cornes, posé sur son rocher ; du feu dans les orbites, une porte dans la bouche.
    private static void crane(Chantier c, int x, int z) {
        rocher(c, x, z, 24, 17, 14);
        Sculpture t = new Sculpture(c, x, MER_Y + 10, z + 1, 0, 0, 1);
        B os = QUARTZ, terne = de(Material.STONE, 4), jauni = de(Material.SANDSTONE, 2);
        Sculpture.Peinture p = (f, s, u) -> c.palette((int) (s * 2 + u), (int) (f + u * 2), .16, jauni, os, os, os, terne);
        t.boule(-2, 0, 25, 16, 19, 16, p).boule(5, 0, 14, 11, 14, 11, p);
        for (int g = -1; g <= 1; g += 2) t.boule(9, g * 12, 16, 6, 5, 4.5, p).fuseau(12, g * 3, 25, 10, g * 16, 31, 3.4, 3, os).fuseau(2, g * 15, 14, 7, g * 11, 1, 4, 3, os);
        t.boule(8, 0, 1, 8, 11.5, 4, p);
        for (int g = -1; g <= 1; g += 2) {
            int k = g;
            // Orbites en biais sous l'arcade.
            t.forme(9, g * 8, 21, 13, (f, s, u) -> { double a = (s * k - 8) * .94 + (u - 21) * -.3, b = (u - 21) * .94 + (s * k - 8) * -.34; return Math.hypot(a / 5.6, b / 4.2) < 1 && f > 5 ? (f < 7 ? (Math.hypot(a, b) < 2 ? de(Material.GLOWSTONE) : Math.hypot(a, b) < 3.2 ? de(Material.REDSTONE_BLOCK) : LAQUE) : Chantier.AIR) : null; });
            t.corne(5.2, .8, LAQUE, new double[] { -1, g * 15, 32 }, new double[] { 0, g * 24, 37 }, new double[] { 3, g * 31, 45 }, new double[] { 5, g * 33, 55 }, new double[] { 6, g * 29, 65 });
            t.fuseau(-1, g * 15, 32, -.5, g * 18, 33.6, 6, 6, OR).fuseau(.6, g * 25.6, 38.8, .9, g * 26.8, 40, 4.6, 4.5, OR);
        }
        t.forme(12, 0, 15, 9, (f, s, u) -> u > 11.5 && u < 17 && Math.abs(s) < (17 - u) * .62 && Math.abs(s) > .4 && f > 9 ? (f < 11 ? LAQUE : Chantier.AIR) : null);
        // La bouche ouverte, puis les dents : deux grands crocs qui montent.
        t.forme(9, 0, 5.5, 14, (f, s, u) -> f > 1 && u > 2 && u < 9.5 && Math.abs(s) < 8.6 ? (f < 3 ? (u < 7 && Math.abs(s) < 3 ? (Math.abs(s) < 2 && u < 6 ? de(Material.GLOWSTONE) : VERMILLON) : LAQUE) : Chantier.AIR) : null);
        for (int i = -4; i <= 4; i++) { double f = 15 - i * i * .3; t.fuseau(f, i * 1.95, 10, f, i * 1.95, 7.4, 1, .6, QUARTZ); if (Math.abs(i) != 3 && i != 0) t.fuseau(f, i * 1.95, 2, f, i * 1.95, 3.6, 1, .6, QUARTZ); }
        for (int g = -1; g <= 1; g += 2) t.corne(1.8, .5, QUARTZ, new double[] { 14, g * 6.4, 2 }, new double[] { 16, g * 7, 8 }, new double[] { 15.5, g * 7.6, 12.5 });
        // Une fêlure sur le front.
        t.forme(8, 5, 33, 12, (f, s, u) -> f > 0 && u > 28 && Math.abs(s - 5 - Math.sin(u * 1.3) * 1.3 - (u - 28) * .3) < .7 && Sculpture.carre((f + 2) / 16) + Sculpture.carre(s / 19) + Sculpture.carre((u - 25) / 16) > .84 && !vide(c, t, f, s, u) ? de(Material.STONE, 5) : null);
        // Les marches jusqu'à la bouche, bordées de lanternes.
        for (int k = 0; k < 13; k++) for (int i = -3; i <= 3; i++) for (int h = -2; h <= 11 - k; h++) c.bloc(x + i, MER_Y + h, z + 17 + k, h == 11 - k ? (Math.abs(i) == 3 ? MOUSSE : Port.marche(Material.COBBLESTONE_STAIRS, 0, -1, false)) : PAVE);
        for (int k = 1; k < 13; k += 4) for (int g = -1; g <= 1; g += 2) { c.bloc(x + g * 3, MER_Y + 12 - k, z + 17 + k, Port.MURET); c.bloc(x + g * 3, MER_Y + 13 - k, z + 17 + k, LUEUR); }
    }

    private static boolean vide(Chantier c, Sculpture t, double f, double s, double u) { return c.vide((int) Math.round(t.x + t.f[0] * f + t.s[0] * s), (int) Math.round(t.y + u), (int) Math.round(t.z + t.f[2] * f + t.s[2] * s)); }

    // Un rocher à falaises, sommet plat en herbe à haut, sorti de l'eau.
    private static void rocher(Chantier c, int x, int z, double rx, double rz, int haut) {
        int n = (int) Math.max(rx, rz) + 6;
        for (int i = -n; i <= n; i++) for (int j = -n; j <= n; j++) {
            double d = Math.hypot(i / rx, j / rz) + (c.relief((x + i) * .11, (z + j) * .11) - .5) * .5;
            if (d > 1.12) continue;
            double creux = c.relief((x + i) * .2 + 40, (z + j) * .2) * 4;
            int h = (int) Math.round(haut * Math.min(1, Math.pow(Math.max(0, 1.12 - d) / .34, .6)) - (d > .6 ? creux * (d - .6) * 2 : 0));
            for (int y = -3; y <= h; y++) c.bloc(x + i, MER_Y + y, z + j, y == h && d < .86 ? HERBE : c.palette(x + i + y, z + j - y * 2, .22, PIERRE, de(Material.STONE, 5), PAVE, MOUSSE, PIERRE));
        }
    }

    // Un grand portique rouge, les pieds dans l'eau.
    private static void portique(Chantier c, int x, int z, int demi, int haut) {
        for (int g = -1; g <= 1; g += 2) {
            for (int h = -3; h <= haut; h++) { int px = x + g * demi; c.boite(px, MER_Y + h, z, px + g, MER_Y + h, z + 1, h < 3 ? LAQUE : VERMILLON); }
            for (int d : new int[] { -3, 4 }) { for (int h = -3; h <= 4; h++) c.bloc(x + g * demi, MER_Y + h, z + d, h > 3 ? LAQUE : VERMILLON); for (int d1 = Math.min(d, 0); d1 <= Math.max(d, 1); d1++) if (c.vide(x + g * demi, MER_Y + 2, z + d1)) c.bloc(x + g * demi, MER_Y + 2, z + d1, VERMILLON); }
        }
        c.boite(x - demi - 2, MER_Y + haut - 3, z, x + demi + 2, MER_Y + haut - 3, z + 1, VERMILLON);
        c.boite(x - 1, MER_Y + haut - 2, z, x + 1, MER_Y + haut, z + 1, LAQUE); c.boite(x, MER_Y + haut - 2, z - 1, x, MER_Y + haut, z + 2, OR);
        for (int i = -demi - 5; i <= demi + 5; i++) {
            int y = MER_Y + haut + 1 + (int) Math.round(Math.pow(Math.abs(i) / (demi + 5.0), 3) * 2.4);
            c.boite(x + i, y, z, x + i, y, z + 1, VERMILLON); c.boite(x + i, y + 1, z - 1, x + i, y + 1, z + 2, LAQUE);
        }
        for (int g = -1; g <= 1; g += 2) { c.bloc(x + g * (demi - 2), MER_Y + haut - 4, z, Port.BARRIERE); c.bloc(x + g * (demi - 2), MER_Y + haut - 5, z, LUEUR); }
    }

    // L'arbre géant : racines dans la mer, tronc tordu, sept nappes de feuillage, un palier.
    private static void arbre(Chantier c, int x, int z) {
        Sculpture t = new Sculpture(c, x, MER_Y, z, 0, 0, 1);
        B[] bois = { ECORCE, ECORCE, de(Material.LOG_2, 12), ECORCE_SOMBRE };
        for (int k = 0; k < 9; k++) {
            double a = k * 2 * Math.PI / 9 + .3, l = 15 + k * 5 % 6, f = Math.cos(a), s = Math.sin(a);
            t.corne(4.2, 1.2, k % 2 == 0 ? ECORCE_SOMBRE : ECORCE, new double[] { f * 4, s * 4, 15 }, new double[] { f * 9, s * 9, 6 }, new double[] { f * l, s * l, 1.5 }, new double[] { f * (l + 5), s * (l + 5), -4 });
        }
        for (int h = -3; h < 66; h++) {
            double r = 6 + 5 * Math.exp(-h / 9.0) - h * .035, dx = Math.sin(h * .06) * 3, dz = Math.cos(h * .05) * 2 - 2; int y = h;
            c.disque((int) Math.round(x + dx), MER_Y + h, (int) Math.round(z + dz), r + 1, (i, j, d) -> {
                double a = Math.atan2(j - z - dz, i - x - dx), v = r + Math.sin(a * 7 + y * .09) * .9;
                return d > v ? null : d < v - 1.6 ? ECORCE : c.alea(i * 3 + y, j) < .05 ? MOUSSE : bois[Math.floorMod((int) Math.floor(a * 6 + y * .08), 4)];
            });
        }
        double[][] nappes = { { 0, 0, 74, 15 }, { 13, 5, 66, 12 }, { -12, 9, 64, 12 }, { -9, -12, 68, 13 }, { 9, -13, 61, 11 }, { 3, 15, 58, 10 }, { -17, -2, 56, 9 } };
        for (double[] n : nappes) t.corne(3, 1.2, ECORCE, new double[] { 0, 1.5, n[2] - 22 }, new double[] { n[0] * .5, n[1] * .5, n[2] - 9 }, new double[] { n[0], n[1], n[2] });
        for (double[] n : nappes) {
            double r = n[3];
            t.forme(n[0], n[1], n[2], r + 2, (f, s, u) -> {
                double e = (u - n[2]) / (u > n[2] ? r * .55 : r * .28), d = Math.hypot(f - n[0], s - n[1]) / r, q = d * d + e * e + (c.relief((f + 60) * .23 + u * .2, (s + 60) * .23) - .5) * .8;
                return q > 1 || q < .45 ? null : u < n[2] || c.bruit(f * .3 + 80, s * .3 + 80) < .35 ? FEUILLE_SOMBRE : FEUILLE;
            });
            // Lianes et lampes qui pendent.
            for (int k = 0; k < 9; k++) { double a = k * 2.4, q = r * (.35 + k % 3 * .22); int lx = (int) Math.round(x - n[1] + Math.cos(a) * q), lz = (int) Math.round(z + n[0] + Math.sin(a) * q), y = MER_Y + (int) n[2] + 3; while (y > MER_Y + 30 && c.vide(lx, y, lz)) y--; while (y > MER_Y + 30 && !c.vide(lx, y, lz)) y--; int l = 3 + k * 5 % 6; for (int h = 0; h < l; h++) if (c.vide(lx, y - h, lz)) c.bloc(lx, y - h, lz, h == l - 1 && k % 2 == 0 ? LUEUR : k % 2 == 0 ? Port.BARRIERE : FEUILLE); }
        }
        // À l'ombre du feuillage, tout serait noir : deux guirlandes de champignons lumineux montent autour du tronc.
        for (int k = 0; k < 150; k++) {
            double a = k * .21 + (k % 2) * Math.PI, dx = Math.sin(k * .4 * .06) * 3, dz = Math.cos(k * .4 * .05) * 2 - 2; int h = 4 + k * 2 / 5;
            for (double r = 14; r > 3; r -= .5) { int i = (int) Math.round(x + dx + Math.cos(a) * r), j = (int) Math.round(z + dz + Math.sin(a) * r); if (c.vide(i, MER_Y + h, j)) continue; c.bloc(i, MER_Y + h, j, k % 4 < 2 ? LUEUR : FEUILLE); break; }
        }
        // Un palier autour du tronc.
        for (int[] q : new int[][] { { 43, 11 } }) {
            c.anneau(x + 1, MER_Y + q[0], z - 3, 5.5, q[1], SAPIN); c.anneau(x + 1, MER_Y + q[0] + 1, z - 3, q[1] - 1, q[1], Port.BARRIERE_SAPIN); c.anneau(x + 1, MER_Y + q[0] - 1, z - 3, q[1] - 1.6, q[1] - .4, CHENE_NOIR);
            for (int k = 0; k < 8; k++) c.bloc(x + 1 + (int) Math.round(Math.cos(k * Math.PI / 4) * (q[1] - .6)), MER_Y + q[0] + 2, z - 3 + (int) Math.round(Math.sin(k * Math.PI / 4) * (q[1] - .6)), LUEUR);
        }
    }

    // La tour des combats : sept étages de plus en plus étroits, toits relevés aux coins, flèche d'or.
    private static void tour(Chantier c, int x, int z) {
        rocher(c, x, z, 22, 22, 9);
        int y = MER_Y + 9;
        c.boite(x - 14, y - 3, z - 14, x + 14, y + 2, z + 14, BRIQUE);
        for (int i = -14; i <= 14; i++) for (int g = -1; g <= 1; g += 2) { c.bloc(x + i, y + 3, z + g * 14, i % 3 == 0 ? VERMILLON : de(Material.NETHER_FENCE)); c.bloc(x + g * 14, y + 3, z + i, i % 3 == 0 ? VERMILLON : de(Material.NETHER_FENCE)); }
        for (int k = 0; k < 7; k++) for (int j = -2; j <= 2; j++) { for (int h = -9; h < 2 - k; h++) c.bloc(x - 15 - k, y + h, z + j, PAVE); c.bloc(x - 15 - k, y + 2 - k, z + j, Port.marche(Material.SMOOTH_STAIRS, 1, 0, false)); }
        for (int j = -2; j <= 2; j++) c.bloc(x - 14, y + 3, z + j, Chantier.AIR);
        y += 3;
        for (int e = 0; e < 7; e++) {
            int r = 10 - e, h = e == 0 ? 8 : 6;
            etage(c, x, y, z, r, h, e);
            y += h;
            toit(c, x, y, z, r, e == 6);
            y += 4;
        }
        for (int h = 0; h < 14; h++) { c.bloc(x, y + h, z, h > 11 ? de(Material.IRON_FENCE) : OR); if (h % 2 == 1 && h < 10) c.disque(x, y + h, z, 2.6 - h * .16, OR); }
        for (int[] a : new int[][] { { -17, 11, 6 }, { -15, -14, 7 }, { 12, 17, 6 }, { 15, -15, 6 } }) { int s = MER_Y + 14; while (s > MER_Y && c.vide(x + a[0], s - 1, z + a[1])) s--; if (s > MER_Y + 3) cerisier(c, x + a[0], s, z + a[1], a[2]); }
    }

    private static void etage(Chantier c, int x, int y, int z, int r, int h, int e) {
        int porte = r / 2;
        for (int i = -r; i <= r; i++) for (int k = 0; k < h; k++) for (int q = 0; q < 4; q++) {
            boolean pilier = Math.abs(i) == r || Math.abs(i) == porte;
            B b = pilier ? VERMILLON : k == 0 || k == h - 1 ? CHENE_NOIR : Math.abs(i) < porte && k < h - 2 ? (Math.abs(i) % 2 == 0 && k != 3 ? verre(4) : SAPIN) : k == 3 ? CHENE_NOIR : argile(0);
            int a = q < 2 ? i : (q == 2 ? -r : r), o = q < 2 ? (q == 0 ? -r : r) : i;
            c.bloc(x + a, y + k, z + o, b);
            if (b.id() == Material.STAINED_GLASS.getId() && k % 2 == 1) c.bloc(x + a - Integer.signum(q < 2 ? 0 : a), y + k, z + o - Integer.signum(q < 2 ? o : 0), LUEUR);
        }
        c.boite(x - r, y - 1, z - r, x + r, y - 1, z + r, CHENE_NOIR);
        // Balcon.
        if (e > 0) for (int i = -r - 1; i <= r + 1; i++) for (int g = -1; g <= 1; g += 2) { c.bloc(x + i, y, z + g * (r + 1), de(Material.NETHER_FENCE)); c.bloc(x + g * (r + 1), y, z + i, de(Material.NETHER_FENCE)); }
    }

    // Toit creusé : plat au bord, raide en haut, les coins relevés.
    private static void toit(Chantier c, int x, int y, int z, int r, boolean dernier) {
        int[] pente = dernier ? new int[] { 0, 0, 1, 1, 2, 3, 4, 5 } : new int[] { 0, 0, 1, 1, 2, 3 };
        for (int e = 0; e < pente.length; e++) {
            int d = r + 4 - e;
            if (d < 0) break;
            for (int i = -d; i <= d; i++) for (int q = 0; q < 4; q++) {
                int a = q < 2 ? i : q == 2 ? -d : d, o = q < 2 ? (q == 0 ? -d : d) : i, coin = Math.max(0, Math.abs(i) - (d - 3)), h = pente[e] + (e < 3 ? coin * coin / 4 : 0);
                B b = e == 0 ? (coin == 3 ? OR : i % 3 == 0 ? OR : TUILE_SOMBRE) : Math.floorMod(i, 3) == 0 ? TUILE_CLAIRE : TUILE;
                c.bloc(x + a, y + h, z + o, b);
                if (e > 0) c.bloc(x + a, y + h - 1, z + o, CHENE_NOIR);
            }
        }
        for (int g = -1; g <= 1; g += 2) for (int s = -1; s <= 1; s += 2) { c.bloc(x + g * (r + 4), y + 1, z + s * (r + 4), Port.BARRIERE); c.bloc(x + g * (r + 4), y, z + s * (r + 4), LUEUR); }
    }

    private static final B TUILE = de(Material.PRISMARINE, 2), TUILE_CLAIRE = de(Material.PRISMARINE, 1), TUILE_SOMBRE = argile(9);
}
