package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Location;
import org.bukkit.Material;

// Le lobby : une île-port. On arrive sur la place, face au galion à quai ; le phare et le village sont
// derrière, deux géants gardent la passe.
final class Lobby {
    static final int RAYON = 100;
    static final int X = 0, Z = 0;
    static final double Y = Chantier.SOL + 1;
    static final float YAW = 0;

    static Location classement(int n) { return new Location(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class).monde, X + .5 + (n == 0 ? 6 : -6), Y + 3.2, Z + .5 + 9); }

    static final int MER_Y = SOL - 3;

    // Trop loin au large, ou tombé : on ramène sur la place.
    static boolean dehors(Location l) { return Math.hypot(l.getX() - X, l.getZ() - Z) > RAYON - 10 || l.getY() < MER_Y - 8; }

    static void construire(Chantier c) {
        // Le fond, puis l'eau.
        c.disque(0, MER_Y - 3, 0, RAYON - 3, SABLE);
        for (int y = MER_Y - 2; y <= MER_Y; y++) c.disque(0, y, 0, RAYON - 3, EAU);
        // L'île : plage en pente, herbe, place pavée.
        c.disque(0, SOL, 0, 46, (x, z, d) -> {
            double r = 32 + c.relief(x * .06, z * .06) * 12 - 5, bord = r - d;
            if (bord < -6) return null;
            int haut = bord > 3 ? SOL : bord > 0 ? SOL - 1 : bord > -3 ? SOL - 2 : SOL - 3;
            for (int y = MER_Y - 3; y <= haut; y++) c.bloc(x, y, z, bord > 5 ? (y == haut ? c.palette(x, z, .12, HERBE, HERBE, PODZOL, HERBE) : TERRE) : SABLE);
            return null;
        });
        c.disque(0, SOL, 0, 15, (x, z, d) -> d > 14 ? BRIQUE : d > 13 ? OR : d < 7.6 && rose(x, z) ? (Math.abs(x) == Math.abs(z) ? OR : argile(11)) : c.palette(x, z, .3, PAVE, de(Material.STONE, 5), BRIQUE, de(Material.STONE, 6)));
        // Allées : le quai devant, le village derrière, la plage sur les côtés.
        for (int k = 14; k <= 30; k++) for (int i = -2; i <= 2; i++) { allee(c, i, -k); allee(c, i, k); if (k < 26) { allee(c, k, i); allee(c, -k, i); } }
        quai(c);
        galion(c, 0, MER_Y, 55);
        phare(c, -24, -26);
        for (int[] m : new int[][] { { -10, -25, 4, 7, 0 }, { 10, -26, 4, 9, 4 }, { 22, -17, 3, 6, 3 }, { -22, -11, 3, 6, 8 } }) maison(c, m[0], SOL + 1, m[1], m[2], m[3], m[4], 14);
        for (int s = -1; s <= 1; s += 2) { etal(c, s * 17, 9, s < 0 ? 14 : 11); etal(c, s * 19, -4, s < 0 ? 4 : 13); }
        for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4 + Math.PI / 8; int x = (int) Math.round(Math.cos(a) * 13), z = (int) Math.round(Math.sin(a) * 13); lampe(c, x, z); }
        for (int k = 0; k < 26; k++) {
            double a = k * 2.4, r = 21 + k % 5 * 2.6; int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
            if (Math.abs(x) < 5 || Math.abs(z) < 5 || z > 24 || z < -8 && Math.abs(x) < 30 && r < 32) continue;
            int y = SOL + 1; while (y > MER_Y && c.vide(x, y - 1, z)) y--;
            if (c.id(x, y - 1, z) == Material.SAND.getId() || c.id(x, y - 1, z) == Material.GRASS.getId()) c.palmier(x, y, z, 7 + k % 4, a);
        }
        barque(c, -27, MER_Y + 1, 31); barque(c, 34, MER_Y + 1, 24);
        // Des îlots au loin, et les gardiens de la passe, les pieds dans l'eau.
        for (int k = 0; k < 7; k++) { double a = Math.PI * (1.12 + k * .127); int x = (int) Math.round(Math.cos(a) * 78), z = (int) Math.round(Math.sin(a) * 78); c.boule(x, MER_Y, z, 8 + k % 3 * 2, 5 + k % 4 * 4, 8, PIERRE, .1); c.boule(x, MER_Y + 1, z, 9 + k % 3 * 2, 1.5, 9, SABLE, .2); if (k % 2 == 0) c.palmier(x + 8, MER_Y + 3, z, 7, a); }
        Statues.cotes(c, 66, MER_Y - 8, Personnages::scaphandrier, Personnages::corail);
    }

    private static void allee(Chantier c, int x, int z) { if (!c.vide(x, SOL, z)) c.bloc(x, SOL, z, c.palette(x, z, .4, PAVE, de(Material.GRAVEL), de(Material.STONE, 5))); }

    private static void lampe(Chantier c, int x, int z) {
        for (int h = 1; h < 4; h++) c.bloc(x, SOL + h, z, Material.FENCE);
        c.bloc(x, SOL + 4, z, LUEUR);
    }

    // Le ponton, de la plage au flanc du galion.
    private static void quai(Chantier c) {
        for (int z = 26; z <= 46; z++) for (int x = -4; x <= 4; x++) {
            c.bloc(x, SOL, z, Math.abs(x) == 4 ? CHENE_NOIR : z % 4 == 0 ? CHENE_NOIR : SAPIN);
            if (Math.abs(x) == 4 && z % 5 == 0) { for (int y = MER_Y - 2; y < SOL; y++) c.bloc(x, y, z, Material.LOG, 1); c.bloc(x, SOL + 1, z, Material.FENCE); c.bloc(x, SOL + 2, z, LUEUR); }
        }
        for (int[] t : new int[][] { { 3, 28 }, { 3, 29 }, { -3, 33 }, { 3, 38 }, { -3, 39 }, { -3, 40 } }) { c.bloc(t[0], SOL + 1, t[1], Material.LOG, 1); if (t[1] % 2 == 0) c.bloc(t[0], SOL + 2, t[1], PAILLE); }
    }

    private static void etal(Chantier c, int x, int z, int couleur) {
        for (int i = -2; i <= 2; i++) for (int j = -1; j <= 1; j++) {
            if (Math.abs(i) == 2 && Math.abs(j) == 1) for (int h = 1; h < 4; h++) c.bloc(x + j, SOL + h, z + i, Material.FENCE);
            c.bloc(x + j, SOL + 4, z + i, laine(Math.floorMod(i, 2) == 0 ? couleur : 0));
        }
        int devant = x > 0 ? -1 : 1;
        Material[] m = { Material.MELON_BLOCK, Material.PUMPKIN, Material.HAY_BLOCK, Material.MELON_BLOCK, Material.GOLD_BLOCK };
        for (int i = -1; i <= 1; i++) { c.bloc(x, SOL + 1, z + i, SAPIN); c.bloc(x - devant, SOL + 1, z + i, m[(i + 5 + couleur) % 5]); }
    }

    private static void phare(Chantier c, int x, int z) {
        for (int h = -3; h < 34; h++) { int y = h; c.disque(x, SOL + h, z, 5 - h * .055, (a, b, d) -> h2(y) ? argile(14) : QUARTZ); }
        c.disque(x, SOL + 34, z, 5, CHENE_NOIR); c.anneau(x, SOL + 35, z, 4.2, 5, de(Material.FENCE));
        for (int h = 35; h < 40; h++) c.disque(x, SOL + h, z, 2.6, h == 35 ? CHENE_NOIR : MER);
        for (int h = 0; h < 4; h++) c.disque(x, SOL + 40 + h, z, 3.6 - h, argile(14));
    }

    private static boolean h2(int y) { return Math.floorMod(y, 10) < 5; }

    // Le galion, de profil : la proue vers les x positifs. (x, y) : le milieu, à la ligne d'eau.
    static void galion(Chantier c, int cx, int y, int cz) {
        for (int i = -30; i <= 30; i++) {
            double t = i / 30.0, large = i > 12 ? 7.5 * Math.sqrt(Math.max(0, 1 - Math.pow((i - 12) / 18.5, 2))) : i < -22 ? 6.5 : 7.5;
            int pont = 7 + (int) Math.round(t * t * 3) + (i < -16 ? 5 : i > 17 ? 2 : 0);
            for (int h = -2; h <= pont; h++) {
                double l = large * (h < 2 ? .72 + (h + 2) * .07 : 1);
                for (int j = (int) -l; j <= (int) l; j++) {
                    boolean flanc = Math.abs(j) == (int) l || i == -30 || i == 30;
                    if (!flanc && h != -2 && h != pont - 1) continue;
                    B b = h == pont ? CHENE_NOIR : h == pont - 1 && !flanc ? PLANCHE : h == 4 || h == pont - 2 ? OR : h < 1 ? CHENE_NOIR : h == 2 ? ACACIA : SAPIN;
                    if (flanc && h == 3 && i % 6 == 0 && Math.abs(i) < 18) b = CHARBON;
                    if (flanc && i < -20 && h > 8 && h < 11 && i % 3 != 0) b = verre(4);
                    c.bloc(cx + i, y + h, cz + j, b);
                }
            }
        }
        // Coupée ouverte, au bout du ponton.
        for (int i = -1; i <= 1; i++) { c.bloc(cx + i, y + 7, cz - 7, Chantier.AIR); for (int k = 0; k < 4; k++) c.bloc(cx + i, y + 3 + k, cz - 11 + k, k < 3 ? de(Material.WOOD_STAIRS, 2) : PLANCHE); }
        for (int k = 0; k < 16; k++) { c.bloc(cx + 29 + k, y + 11 + k / 2, cz, Material.LOG, 1); if (k < 12) c.bloc(cx + 29 + k, y + 12 + k / 2, cz, SAPIN); }
        mature(c, cx - 15, y + 7, cz, 34, 10, false); mature(c, cx + 1, y + 6, cz, 44, 13, true); mature(c, cx + 16, y + 8, cz, 32, 9, false);
        for (int s = -1; s <= 1; s += 2) { c.bloc(cx - 29, y + 16, cz + s * 5, LUEUR); c.bloc(cx - 29, y + 17, cz + s * 5, CHENE_NOIR); }
    }

    // Un mât, ses deux voiles gonflées vers la proue, sa hune et son pavillon.
    private static void mature(Chantier c, int x, int y, int z, int h, int large, boolean emblem) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.LOG, 1);
        for (int v = 0; v < 2; v++) {
            int bas = v == 0 ? 6 : h / 2 + 4, haut = v == 0 ? h / 2 + 1 : h - 5, l = v == 0 ? large : large - 3;
            for (int j = -l - 1; j <= l + 1; j++) c.bloc(x, y + haut + 1, z + j, SAPIN);
            for (int i = bas; i <= haut; i++) for (int j = -l; j <= l; j++) {
                double q = (i - bas) / (double) (haut - bas);
                int creux = 1 + (int) Math.round(Math.sin(q * Math.PI) * 3 * (1 - j * j / (double) ((l + 2) * (l + 2))));
                int milieu = (bas + haut) / 2;
                boolean peint = emblem && v == 0 && rose(j, i - milieu);
                c.bloc(x + creux, y + i, z + j, peint ? laine(11) : laine(Math.floorMod(j, 6) < 3 ? 0 : 9));
            }
        }
        c.disque(x, y + h - 3, z, 2.4, SAPIN); c.anneau(x, y + h - 2, z, 1.8, 2.6, CHENE_NOIR);
        for (int i = 1; i <= 7; i++) for (int k = 0; k < 3; k++) c.bloc(x - i, y + h - 1 - k + (i % 4 < 2 ? 0 : -1), z, laine((i / 2 + k) % 2 == 0 ? 11 : 4));
    }
}
