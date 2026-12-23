package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Material;

// La carte du Skywars : un galion échoué en plein ciel, brisé en deux sur l'île du milieu, et huit îlots de
// naufragés autour. L'îlot n est à n huitièmes de tour depuis z négatif. À deux ou à quatre, on n'apparaît
// que sur les îlots pairs, tous pareils à un quart de tour près.
final class Naufrage {
    static final int ILES = 8, RAYON = 38;
    // La cage du départ est au-dessus de l'îlot : son plancher à CAGE.
    static final int CAGE = SOL + 13;
    static final int[] TEINTES = { 14, 11, 5, 4, 3, 2, 1, 0 };   // la couleur de chaque îlot (laine, argile)

    // ile : 0 à 7, ou -1 pour le galion, mieux garni. face : la donnée du bloc (2 à 5).
    record Coffre(int x, int y, int z, int face, int ile) { }

    static final List<Coffre> COFFRES = new ArrayList<>();

    static int cx(int n) { return (int) Math.round(Math.sin(n * Math.PI / 4) * RAYON); }
    static int cz(int n) { return (int) Math.round(-Math.cos(n * Math.PI / 4) * RAYON); }

    // Repère d'un îlot : v vers le milieu de la carte, u sur le côté, tournés d'un quart de tour tous les deux îlots.
    static int ix(int n, int u, int v) { return cx(n) + switch (n / 2) { case 0 -> u; case 1 -> -v; case 2 -> -u; default -> v; }; }
    static int iz(int n, int u, int v) { return cz(n) + switch (n / 2) { case 0 -> v; case 1 -> u; case 2 -> -v; default -> -u; }; }

    // Façade d'un coffre tourné vers le milieu, dans ce repère : sud, ouest, nord, est.
    private static final int[] FACES = { 3, 4, 2, 5 };

    static {
        for (int n = 0; n < ILES; n++) for (int[] p : n % 2 == 0 ? new int[][] { { 4, -3 }, { -4, 2 }, { 0, -5 } } : new int[][] { { 2, -3 }, { -4, 2 }, { 4, 2 } })
            COFFRES.add(new Coffre(ix(n, p[0], p[1]), SOL + (n % 2 == 1 && p[1] == -3 ? 2 : 1), iz(n, p[0], p[1]), FACES[n / 2], n));
        for (int[] p : new int[][] { { -14, SOL + 2, 0, 5 }, { -14, SOL + 8, 0, 5 }, { -16, SOL + 12, 0, 5 }, { 10, SOL + 5, 0, 4 }, { 1, SOL + 1, 7, 3 }, { 1, SOL + 1, -7, 2 } })
            COFFRES.add(new Coffre(p[0], p[1], p[2], p[3], -1));
    }

    static void construire(Chantier c) {
        nuages(c);
        for (int n = 0; n < ILES; n++) { ilot(c, n); rocher(c, n); }
        milieu(c);
        galion(c);
        for (Coffre k : COFFRES) c.bloc(k.x, k.y, k.z, Material.CHEST, k.face);
        loin(c);
    }

    // ---------- les îlots ----------

    static void ilot(Chantier c, int n) {
        int x0 = cx(n), z0 = cz(n);
        c.racine(x0, SOL - 1, z0, 5.6, 13, TERRE, PIERRE);
        c.disque(x0, SOL, z0, 7.4, (x, z, d) -> d > 6.4 + c.bruit(x * .5, z * .5) * 1.6 - .6 ? null : d > 5.3 ? SABLE : c.palette(x, z, .2, HERBE, HERBE, PODZOL, HERBE));
        c.disque(x0, SOL - 1, z0, 5.8, (x, z, d) -> TERRE);
        lianes(c, x0, z0, 6);
        B voile = laine(TEINTES[n]);
        if (n % 2 == 0) {
            // Le campement : une voile tendue en tente, un palmier, un feu éteint.
            for (int v = -5; v <= -1; v++) for (int k = 0; k < 3; k++) { B b = v % 2 == 0 ? laine(0) : voile; pose(c, n, 2 + k, SOL + 1 + k, v, b); pose(c, n, 6 - k, SOL + 1 + k, v, b); }
            for (int v = -5; v <= -1; v++) pose(c, n, 4, SOL + 4, v, SAPIN);
            for (int k = 1; k < 4; k++) pose(c, n, 4, SOL + k, -5, k == 3 ? voile : laine(0));
            pose(c, n, 3, SOL + 1, -5, voile); pose(c, n, 5, SOL + 1, -5, voile); pose(c, n, 3, SOL + 2, -5, laine(0)); pose(c, n, 5, SOL + 2, -5, laine(0));
            c.palmier(ix(n, -4, -3), SOL + 1, iz(n, -4, -3), 8, Math.atan2(iz(n, 0, -1) - z0, ix(n, 0, -1) - x0));
            pose(c, n, 3, SOL, 3, de(Material.NETHERRACK)); pose(c, n, 3, SOL + 1, 3, de(Material.FENCE)); pose(c, n, 3, SOL + 2, 3, LUEUR);
            pose(c, n, -5, SOL + 1, 1, de(Material.LOG, 1)); pose(c, n, -5, SOL + 1, 0, PAILLE); pose(c, n, -5, SOL + 2, 1, de(Material.LOG, 1));
        } else {
            // La chaloupe échouée, sa voile en travers.
            for (int u = -5; u <= 5; u++) { int l = Math.abs(u) == 5 ? 0 : Math.abs(u) == 4 ? 1 : 2;
                for (int j = -l; j <= l; j++) { boolean bord = Math.abs(j) == l || Math.abs(u) == 5; pose(c, n, u, SOL + 1, -3 + j, SAPIN); if (bord && !(j == l && (u == 0 || u == 1))) pose(c, n, u, SOL + 2, -3 + j, u % 2 == 0 ? CHENE_NOIR : SAPIN); } }
            for (int k = 2; k < 11; k++) pose(c, n, -1, SOL + k, -3, de(Material.LOG, 1));
            for (int j = -3; j <= 3; j++) pose(c, n, -1, SOL + 10, -3 + j, de(Material.FENCE));
            for (int k = 5; k < 10; k++) for (int j = -3; j <= 3; j++) if (j != 0 && !(k == 5 && (j == 2 || j == -1)) && !(k == 6 && j == 2)) pose(c, n, -1, SOL + k, -3 + j, k % 2 == 0 ? laine(0) : voile);
            pose(c, n, 5, SOL + 1, 0, de(Material.FENCE)); pose(c, n, 5, SOL + 2, 0, LUEUR);
            pose(c, n, -5, SOL + 1, 1, PAILLE); pose(c, n, -5, SOL + 1, 0, de(Material.LOG, 1));
        }
        for (int k = 0; k < 9; k++) { int x = x0 + c.hasard.nextInt(11) - 5, z = z0 + c.hasard.nextInt(11) - 5; if (c.vide(x, SOL + 1, z) && c.id(x, SOL, z) == Material.GRASS.getId()) c.bloc(x, SOL + 1, z, Material.LONG_GRASS, k % 3 == 0 ? 2 : 1); }
    }

    private static void pose(Chantier c, int n, int u, int y, int v, B b) { c.bloc(ix(n, u, v), y, iz(n, u, v), b); }

    // Un caillou à mi-chemin du milieu, pour souffler en traversant.
    static void rocher(Chantier c, int n) {
        int x = (int) Math.round(cx(n) * .64), z = (int) Math.round(cz(n) * .64);
        c.disque(x, SOL, z, 2.3, (a, b, d) -> d > 1.5 ? de(Material.MOSSY_COBBLESTONE) : HERBE);
        c.racine(x, SOL - 1, z, 1.7, 6, PAVE, PIERRE);
    }

    // Des feuillages qui pendent sous le bord.
    private static void lianes(Chantier c, int x0, int z0, double r) {
        for (int k = 0; k < 14; k++) { double a = k * Math.PI / 7 + c.hasard.nextDouble() * .3; int x = x0 + (int) Math.round(Math.cos(a) * r), z = z0 + (int) Math.round(Math.sin(a) * r); if (c.vide(x, SOL, z)) continue; for (int i = 1; i <= 1 + c.hasard.nextInt(5); i++) if (c.vide(x, SOL - i, z)) c.bloc(x, SOL - i, z, Material.LEAVES, 3 | 4); }
    }

    // ---------- l'île du milieu ----------

    static void milieu(Chantier c) {
        c.racine(0, SOL - 1, 0, 14.5, 24, TERRE, PIERRE);
        c.disque(0, SOL, 0, 17.5, (x, z, d) -> d > 15.6 + c.bruit(x * .3, z * .3) * 2.4 - 1.2 ? null : d > 12.5 + c.bruit(x * .3, z * .3) * 2 ? SABLE : c.palette(x, z, .14, HERBE, HERBE, PODZOL, HERBE, TERRE_SECHE));
        c.disque(0, SOL - 1, 0, 14.8, (x, z, d) -> TERRE);
        for (int k = 0; k < 3; k++) lianes(c, 0, 0, 13.5 + k * .8);
        for (int k = 0; k < 6; k++) { double a = new double[] { .9, 1.35, 2.2, -.9, -1.35, -2.2 }[k]; c.palmier((int) Math.round(Math.cos(a) * 12), SOL + 1, (int) Math.round(Math.sin(a) * 12), 8 + k % 3 * 2, a); }
        for (int k = 0; k < 50; k++) { int x = c.hasard.nextInt(27) - 13, z = c.hasard.nextInt(27) - 13; if (c.vide(x, SOL + 1, z) && c.id(x, SOL, z) == Material.GRASS.getId()) c.bloc(x, SOL + 1, z, Material.LONG_GRASS, k % 4 == 0 ? 2 : 1); }
    }

    // Le galion, le long de x : la poupe d'un côté, la proue cabrée de l'autre, et la brèche entre les deux, par
    // où l'on entre dans les cales.
    static void galion(Chantier c) {
        for (int i = -18; i <= 19; i++) {
            boolean poupe = i <= -3, proue = i >= 5;
            if (!poupe && !proue) continue;
            int leve = proue ? (int) Math.round((i - 5) * .3) + 1 : 0, bordure = Math.min(Math.abs(i + 3), Math.abs(i - 5));
            double large = proue ? 5.4 * Math.sqrt(Math.max(0, 1 - Math.pow((i - 6) / 13.6, 2))) : i < -15 ? 4.6 : 5.4;
            boolean cabine = i <= -10;
            int haut = cabine ? 11 : 6;
            for (int h = 0; h <= haut + 1; h++) {
                int l = (int) (large * (h < 2 ? .7 + h * .15 : 1));
                for (int j = -l; j <= l; j++) {
                    boolean flanc = Math.abs(j) == l || i == -18 || h == 0, pont = h == haut || cabine && h == 6 || h == 1, garde = h == haut + 1;
                    if (garde && !(Math.abs(j) == l || i == -18)) continue;
                    if (!flanc && !pont && !(i == -10 && h > 6)) continue;
                    // Bois arraché près de la brèche, planches manquantes ailleurs.
                    double u = Chantier.alea(77, i * 31 + h, j * 17 + h * 5);
                    if (h > 1 && u < (bordure == 0 ? .65 : bordure == 1 ? .35 : bordure == 2 ? .15 : flanc && !garde && i != -18 ? .05 : 0)) continue;
                    B b = garde ? de(Material.DARK_OAK_FENCE) : pont && !flanc ? (h == 1 ? SAPIN : PLANCHE) : h == haut || h == 6 ? CHENE_NOIR : h == 4 ? ACACIA : h < 2 ? CHENE_NOIR : SAPIN;
                    if (flanc && !garde && i % 4 == 0 && h < 6) b = de(Material.LOG_2, 1);
                    if (cabine && h > 7 && h < 10 && (i == -18 ? j % 2 != 0 : i % 3 == 0) && flanc) b = verre(4);
                    c.bloc(i, SOL + h + leve, j, b);
                }
            }
        }
        // La porte de la cabine, l'escalier de la cale, l'échelle du gaillard.
        for (int h = 7; h < 10; h++) for (int j = -1; j <= 1; j++) c.bloc(-10, SOL + h, j, Chantier.AIR);
        for (int k = 0; k < 5; k++) { for (int h = 2 + k; h < 7; h++) c.bloc(-4 - k, SOL + h, 3, Chantier.AIR); c.bloc(-4 - k, SOL + 2 + k, 3, de(Material.DARK_OAK_STAIRS, 1)); for (int h = 2; h < 2 + k; h++) c.bloc(-4 - k, SOL + h, 3, CHENE_NOIR); }
        for (int h = 7; h <= 11; h++) { c.bloc(-10, SOL + h, -3, CHENE_NOIR); c.bloc(-9, SOL + h, -3, Material.LADDER, 5); }
        c.bloc(-10, SOL + 12, -3, Chantier.AIR);
        // Dans la proue relevée, un plancher en pente douce mène au coffre.
        for (int i = 3; i <= 5; i++) for (int j = -2; j <= 2; j++) if (Chantier.alea(5, i, j) > .2) c.bloc(i, SOL + 1, j, SAPIN);
        // Les membrures restées debout dans la brèche.
        for (int i : new int[] { -1, 2 }) for (int s = -1; s <= 1; s += 2) for (int h = 0; h < (i + s) % 3 + 6; h++) c.bloc(i, SOL + h, s * (h < 2 ? 4 : 5), Material.LOG_2, 1);
        for (int i = -2; i <= 4; i++) c.bloc(i, SOL, 0, Material.LOG_2, 5);
        // Le trésor répandu.
        for (int[] o : new int[][] { { -12, 2, 2 }, { -13, 2, 2 }, { -13, 3, 2 }, { -13, 2, 3 }, { -15, 2, -2 }, { 9, 4, 1 }, { 9, 4, 2 }, { 0, 1, -2 }, { 1, 1, 2 } }) c.bloc(o[0], SOL + o[1], o[2], OR);
        for (int[] o : new int[][] { { -7, 5, -3 }, { -15, 9, -3 }, { -15, 9, 3 }, { 8, 6, -2 } }) c.bloc(o[0], SOL + o[1], o[2], LUEUR);
        for (int s = -1; s <= 1; s += 2) { c.bloc(-18, SOL + 13, s * 4, LUEUR); c.bloc(-18, SOL + 14, s * 4, CHENE_NOIR); }
        // Le grand mât, cassé, est tombé vers la plage ; sa voile traîne avec lui.
        for (int h = 6; h < 15; h++) c.bloc(-6, SOL + h, 0, Material.LOG, 1);
        for (int k = 0; k <= 16; k++) { int x = -6 + k * 2 / 5, y = SOL + 13 - k * 12 / 16, z = -1 - k; c.bloc(x, y, z, Material.LOG, 9); if (k > 4 && k < 14) for (int j = -4; j <= 4; j++) if (Math.abs(j) > 0 && Chantier.alea(9, k, j) > .18) c.bloc(x + j, Math.max(SOL + 1, y - Math.abs(j) / 2), z, laine(Math.floorMod(k, 4) < 2 ? 0 : 14)); }
        // Le mât de misaine tient encore, avec sa hune et ce qui reste de voile.
        for (int h = 8; h < 30; h++) c.bloc(9, SOL + h, 0, Material.LOG, 1);
        for (int j = -8; j <= 8; j++) { c.bloc(9, SOL + 23, j, SAPIN); if (Math.abs(j) < 7) c.bloc(9, SOL + 13, j, SAPIN); }
        for (int h = 13; h < 23; h++) for (int j = -7; j <= 7; j++) {
            double q = (h - 13) / 10.0; int creux = 1 + (int) Math.round(Math.sin(q * Math.PI) * 2 * (1 - j * j / 64.0));
            if (c.relief(j * .3 + 4, h * .3) < .44 - q * .12 || Math.abs(j) > 5 + q * 2) continue;
            c.bloc(9 + creux, SOL + h, j, laine(Math.floorMod(j, 6) < 3 ? 0 : 14));
        }
        c.disque(9, SOL + 26, 0, 2.4, SAPIN); c.anneau(9, SOL + 27, 0, 1.8, 2.6, CHENE_NOIR);
        for (int i = 1; i <= 6; i++) for (int k = 0; k < 3; k++) c.bloc(9 - i, SOL + 30 - k - (i % 4 < 2 ? 0 : 1), 0, laine((i / 2 + k) % 2 == 0 ? 15 : 0));
        c.bloc(9, SOL + 30, 0, Material.LOG, 1);
        // Le beaupré.
        for (int k = 0; k < 10; k++) c.bloc(18 + k, SOL + 11 + k / 2, 0, Material.LOG, k % 2 == 0 ? 5 : 1);
        // L'ancre pend au bout de sa chaîne, sous le bord de l'île.
        for (int h = 6; h > -16; h--) c.bloc(16, SOL + h, 6, Material.IRON_FENCE);
        for (int h = -22; h <= -16; h++) c.bloc(16, SOL + h, 6, CHARBON);
        for (int u = -3; u <= 3; u++) { c.bloc(16, SOL - 22 + (Math.abs(u) + 1) / 2, 6 + u, CHARBON); if (Math.abs(u) < 3) c.bloc(16, SOL - 17, 6 + u, CHENE_NOIR); }
    }

    // ---------- le lointain, hors de portée ----------

    static void nuages(Chantier c) {
        for (int k = 0; k < 46; k++) {
            double a = k * 2.4, r = 12 + Math.sqrt(k / 46.0) * 78; int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r), y = SOL - 42 + c.hasard.nextInt(6);
            for (int i = 0; i < 3; i++) c.boule(x + c.hasard.nextInt(11) - 5, y + c.hasard.nextInt(2), z + c.hasard.nextInt(11) - 5, 6 + c.hasard.nextInt(5), 2.4, 5 + c.hasard.nextInt(4), laine(0), .1);
        }
    }

    // À plus de dix blocs de la zone où l'on bâtit : on n'y saute pas.
    static void loin(Chantier c) {
        for (int k = 0; k < 10; k++) {
            double a = k * Math.PI / 5 + .31; int x = (int) Math.round(Math.cos(a) * 88), z = (int) Math.round(Math.sin(a) * 80), y = SOL - 12 + k * 7 % 5 * 6;
            if (Math.abs(z) < 26) continue;
            double r = 5 + k % 3 * 1.5;
            c.disque(x, y, z, r, (p, q, d) -> d > r - 1.2 ? SABLE : HERBE); c.racine(x, y - 1, z, r - .8, 10 + k % 3 * 3, TERRE, PIERRE);
            c.palmier(x + 1, y + 1, z, 8 + k % 3, a);
            if (k % 2 == 0) { for (int h = 1; h < 12; h++) c.bloc(x - 3, y + h, z, Material.LOG, 1); for (int j = -3; j <= 3; j++) { c.bloc(x - 3, y + 10, z + j, SAPIN); for (int h = 5; h < 10; h++) if (c.bruit(j * .6, h * .6) > .3) c.bloc(x - 2, y + h, z + j, laine(h % 2 == 0 ? 0 : 14)); } }
        }
        Statues.cotes(c, 84, SOL - 28, Personnages::corsaire, Personnages::scaphandrier);
    }
}
