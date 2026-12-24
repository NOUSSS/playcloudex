package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Puits.barre;
import static com.cloudex.pvp.Puits.bille;
import static com.cloudex.pvp.PuitsFaciles.CHAINE;

import com.cloudex.pvp.Chantier.B;
import com.cloudex.pvp.Puits.Niveau;
import org.bukkit.Material;

// Les puits difficiles du Dropper : la cheminée du volcan et le prisme.
final class PuitsDifficiles {
    static final B SUIE = argile(15), BRAISE = argile(1), MAGMA = de(Material.REDSTONE_BLOCK);

    static void creer() {
        Puits v = new Puits("cheminee", Niveau.DIFFICILE, 238, 14, Puits.ROND, new double[][] { { 244, 0, -4, 3.4 }, { 212, -6, -2, 2.7 }, { 182, -6.5, 1.5, 2.7 }, { 151, -5.5, 4.5, 2.7 }, { 118, -3, 6, 2.7 }, { 84, -.5, 5.5, 2.7 }, { 48, 1.5, 3.5, 2.7 }, { Puits.EAU, 1, 2, 4.5 } }, PuitsDifficiles::roche, PuitsDifficiles::cheminee);
        v.rive = OBSIDIENNE; v.balcon = BRIQUE_NETHER; v.garde = de(Material.NETHER_FENCE);
        Puits p = new Puits("prisme", Niveau.DIFFICILE, 238, 13, Puits.ROND, new double[][] { { 244, 0, -3.5, 3.4 }, { 211, 6, -.5, 2.7 }, { 181, 6.5, 3, 2.7 }, { 150, 5, 5.5, 2.7 }, { 117, 2.5, 7, 2.7 }, { 83, 0, 6.5, 2.7 }, { 48, -1, 4, 2.7 }, { Puits.EAU, -.5, 2.5, 4.5 } }, PuitsDifficiles::facettes, PuitsDifficiles::prisme);
        p.rive = QUARTZ; p.balcon = QUARTZ; p.garde = verre(0); p.lampe = MER;
    }

    // ---------- la cheminée du volcan ----------

    // Des colonnes de basalte, et des coulées de lave derrière du verre.
    static B roche(int x, int y, int z, double a) {
        double coulee = Math.abs(Math.sin(a * 2.5 + Math.sin(y * .045) * .6)), v = Chantier.alea(11, (int) Math.floor(a * 6), Math.floorDiv(y + (int) Math.floor(a * 6) * 5, 9));
        if (coulee < .13) return Math.hypot(x, z) < 15.3 ? verre(1) : LAVE;
        if (coulee < .24) return MAGMA;
        if (coulee < .34) return BRAISE;
        return v < .35 ? CHARBON : v < .7 ? SUIE : OBSIDIENNE;
    }

    static void cheminee(Puits p, Chantier c) {
        // Des croûtes de roche figées en travers, où la lave coule encore ; le tour du trou rougeoie.
        for (int y : new int[] { 212, 182, 151, 118, 84, 48 }) {
            for (int e = -1; e <= 1; e++) { int h = e; p.etage(c, y + e, (x, z, b) -> {
                double f = Math.abs(c.bruit(x * .17 + y, z * .17) - .5);
                if (h > 0) return b < 2.5 || f < .11 || c.bruit(x * .3 + y, z * .3 + 7) < .55 ? null : OBSIDIENNE;
                if (h < 0) return b < 1 ? BRAISE : c.palette(x, z, .12, CHARBON, SUIE, OBSIDIENNE);
                return b < 1 ? LUEUR : b < 2 ? MAGMA : f < .05 ? LAVE : f < .09 ? BRAISE : c.palette(x, z, .12, CHARBON, SUIE, OBSIDIENNE);
            }); }
            // Des pointes au-dessus et en dessous.
            for (int k = 0; k < 14; k++) { int[] s = p.place(c, y, 2.2, 1.5); if (s == null) continue; int l = 4 + k % 5; if (p.ecart(s[0], y + (k % 2 == 0 ? l : -l), s[1]) > 1.6) barre(c, s[0], y, s[1], s[0], y + (k % 2 == 0 ? l : -l), s[1], 1.5, .3, k % 3 == 0 ? OBSIDIENNE : SUIE); }
        }
        // Entre deux croûtes, une arche de basalte et des chaînes qui pendent.
        for (int[] q : new int[][] { { 226, 70, 5 }, { 197, 20, 5 }, { 193, 110, 6 }, { 167, 60, 5 }, { 135, 0, 5 }, { 131, 80, 5 }, { 101, 40, 5 }, { 67, 110, 6 }, { 63, 30, 6 }, { 32, 80, 7 } }) arche(p, c, q[0], q[1], q[2]);
        for (int k = 0; k < 26; k++) { int y = 40 + k * 7; int[] s = p.place(c, y, 1.5, 2); if (s == null) continue; for (int h = 0; h < 9; h++) if (p.ecart(s[0], y + h, s[1]) > .8) c.bloc(s[0], y + h, s[1], h == 0 ? (k % 2 == 0 ? LUEUR : CHARBON) : CHAINE); }
    }

    static void arche(Puits p, Chantier c, int y, double angle, double loin) {
        double a = Math.toRadians(angle), ux = Math.cos(a), uz = Math.sin(a);
        double[] q = p.passage(y);
        double cote = q[0] * ux + q[1] * uz > 0 ? -1 : 1, px = ux * loin * cote, pz = uz * loin * cote;
        for (int i = -16; i <= 16; i++) { double h = y - i * i * .035; bille(c, px - uz * i, h, pz + ux * i, 1.3 + Math.abs(i) * .05, i % 5 == 0 ? BRAISE : i % 3 == 0 ? OBSIDIENNE : CHARBON); }
    }

    // ---------- le prisme ----------

    static final int[] ARC = { 14, 1, 4, 5, 3, 11, 10, 2 };            // du rouge au violet

    static B facettes(int x, int y, int z, double a) {
        int k = (int) Math.floor((a + Math.PI) / (Math.PI / 12) + y / 9.0);
        if (Math.floorMod(k, 6) == 0) return laine(ARC[Math.floorMod(y / 31, 8)]);
        return Math.floorMod(y, 31) == 10 ? MER : Math.floorMod(k, 6) == 3 ? QUARTZ_TAILLE : QUARTZ;
    }

    static void prisme(Puits p, Chantier c) {
        int n = 0;
        for (int y : new int[] { 211, 181, 150, 117, 83, 48 }) {
            // Un disque de verre et de laine, en anneaux autour du trou, d'une seule couleur par étage.
            int t = ARC[n], u = ARC[n + 1]; int forme = n++ % 3;
            double[] q = p.passage(y);
            for (int e = 0; e < 2; e++) { int h = e; p.etage(c, y + e, (x, z, b) -> {
                double dx = Math.abs(x - q[0]), dz = Math.abs(z - q[1]), d = forme == 0 ? Math.max(dx, dz) : forme == 1 ? (dx + dz) * .74 : Math.hypot(dx, dz);
                int anneau = (int) Math.floor((d - 2.4) / 1.7);
                if (h == 1) return anneau < 1 && anneau >= 0 ? laine(0) : Math.floorMod(anneau, 4) == 3 ? verre(t) : null;
                return anneau <= 0 ? MER : anneau % 4 == 0 ? laine(0) : anneau % 4 == 1 ? laine(t) : anneau % 4 == 2 ? laine(u) : laine(t);
            }); }
        }
        // Des éclats qui flottent entre deux disques, et deux grandes barres croisées.
        int m = 0;
        for (int y = 34; y < 232; y += 8) { int[] s = p.place(c, y, 2.4, 2); if (s != null) eclat(p, c, s[0], y, s[1], 3 + m % 3, ARC[m++ % 8]); }
        for (int[] q : new int[][] { { 196, 30, 5 }, { 166, 100, 4 }, { 134, 60, 4 }, { 100, 10, 5 }, { 65, 80, 5 }, { 31, 20, 7 } }) {
            double a = Math.toRadians(q[1]), ux = Math.cos(a), uz = Math.sin(a); double[] w = p.passage(q[0]);
            double cote = w[0] * ux + w[1] * uz > 0 ? -1 : 1, px = ux * q[2] * cote, pz = uz * q[2] * cote;
            for (int i = -15; i <= 15; i++) bille(c, px - uz * i, q[0], pz + ux * i, 1, laine(ARC[Math.floorMod(i / 2, 8)]));
        }
    }

    // Un cristal taillé, deux pyramides collées.
    static void eclat(Puits p, Chantier c, int x, int y, int z, int h, int teinte) {
        for (int i = -h; i <= h; i++) { int r = (h - Math.abs(i)) / 2; for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++) if (Math.abs(a) + Math.abs(b) <= r + (r > 1 ? 1 : 0) && p.ecart(x + a, y + i, z + b) > 1) c.bloc(x + a, y + i, z + b, a == 0 && b == 0 ? MER : Math.abs(a) == r || Math.abs(b) == r ? verre(teinte) : laine(teinte)); }
    }
}
