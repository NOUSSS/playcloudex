package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.HashMap;
import java.util.Map;
import org.bukkit.Material;

// Le grand dragon du ciel : un long corps d'écailles qui passe par des points donnés, de la queue à la tête.
final class Dragon {
    // Écaille, son bout clair, son creux ; crinière et son ombre ; crête et son bout.
    record Robe(B ecaille, B clair, B ombre, B crin, B crinOmbre, B crete, B creteBout) { }
    static final Robe AZUR = new Robe(laine(11), laine(3), de(Material.LAPIS_BLOCK), laine(0), laine(8), laine(1), laine(4));
    static final Robe BRAISE = new Robe(laine(14), laine(1), argile(14), laine(15), laine(7), de(Material.GLOWSTONE), laine(4));

    private static final B VENTRE = de(Material.SANDSTONE, 2), PLI = de(Material.ENDER_STONE), CORNE = de(Material.HAY_BLOCK), CROC = de(Material.QUARTZ_BLOCK),
        GUEULE = laine(14), LANGUE = laine(6), NOIR = laine(15);

    private final Chantier c;
    private final B ecaille, clair, ombre, crin, crinOmbre, crete, creteBout;
    private final double[][] fil;      // un point tous les demi-blocs environ
    private final double[] long_;      // distance depuis la queue
    private final double gros;

    Dragon(Chantier c, Robe o, double gros, double[]... p) {
        this.c = c; this.gros = gros;
        ecaille = o.ecaille; clair = o.clair; ombre = o.ombre; crin = o.crin; crinOmbre = o.crinOmbre; crete = o.crete; creteBout = o.creteBout;
        java.util.List<double[]> l = new java.util.ArrayList<>();
        for (int i = 0; i < p.length - 1; i++) {
            double[] a = p[Math.max(0, i - 1)], b = p[i], d = p[i + 1], e = p[Math.min(p.length - 1, i + 2)];
            int n = (int) Math.ceil(Math.sqrt(Sculpture.carre(b[0] - d[0]) + Sculpture.carre(b[1] - d[1]) + Sculpture.carre(b[2] - d[2])) * 2);
            for (int k = 0; k < n; k++) {
                double t = k / (double) n; double[] q = new double[3];
                for (int j = 0; j < 3; j++) q[j] = .5 * (2 * b[j] + (d[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * d[j] - e[j]) * t * t + (3 * b[j] - a[j] - 3 * d[j] + e[j]) * t * t * t);
                l.add(q);
            }
        }
        fil = l.toArray(new double[0][]); long_ = new double[fil.length];
        for (int i = 1; i < fil.length; i++) long_[i] = long_[i - 1] + Math.sqrt(Sculpture.carre(fil[i][0] - fil[i - 1][0]) + Sculpture.carre(fil[i][1] - fil[i - 1][1]) + Sculpture.carre(fil[i][2] - fil[i - 1][2]));
    }

    private double rayon(int i) { double t = long_[i] / long_[fil.length - 1]; return t < .4 ? .9 + (gros - .9) * Math.sin(t / .4 * Math.PI / 2) : t > .85 ? gros * (1 - (t - .85) * 1.1) : gros; }

    private Sculpture repere(int i) {
        double[] a = fil[Math.max(0, i - 2)], b = fil[Math.min(fil.length - 1, i + 2)];
        return new Sculpture(c, fil[i][0], fil[i][1], fil[i][2], b[0] - a[0], b[1] - a[1], b[2] - a[2]);
    }

    private record Case(double d, int i) { }

    void construire() {
        // Chaque bloc prend la couleur du point du fil le plus proche.
        Map<Long, Case> cases = new HashMap<>();
        for (int i = 0; i < fil.length; i++) {
            double r = rayon(i); int n = (int) Math.ceil(r); int x = (int) Math.round(fil[i][0]), y = (int) Math.round(fil[i][1]), z = (int) Math.round(fil[i][2]);
            for (int a = -n; a <= n; a++) for (int b = -n; b <= n; b++) for (int e = -n; e <= n; e++) {
                double d = Sculpture.carre(x + a - fil[i][0]) + Sculpture.carre(y + b - fil[i][1]) + Sculpture.carre(z + e - fil[i][2]);
                if (d > r * r) continue;
                long k = (x + a + 512L) << 20 | (long) (y + b) << 10 | (z + e + 512L);
                Case v = cases.get(k);
                if (v == null || d < v.d) cases.put(k, new Case(d, i));
            }
        }
        Sculpture[] r = new Sculpture[fil.length];
        for (int i = 0; i < r.length; i++) r[i] = repere(i);
        cases.forEach((k, v) -> {
            int x = (int) (k >> 20) - 512, y = (int) (k >> 10 & 1023), z = (int) (k & 1023) - 512;
            Sculpture q = r[v.i]; double a = x - q.x, b = y - q.y, e = z - q.z;
            c.bloc(x, y, z, peau(a * q.s[0] + b * q.s[1] + e * q.s[2], a * q.u[0] + b * q.u[1] + e * q.u[2], long_[v.i], rayon(v.i)));
        });
        // La crête, d'un bout à l'autre du dos.
        for (int i = 0, k = 0; i < fil.length; i++) {
            if (long_[i] < k * 4.5) continue;
            k++;
            double g = rayon(i), h = Math.min(5, 1.5 + g * .7);
            if (long_[i] < long_[fil.length - 1] - 6) r[i].fuseau(1, 0, g - .6, -2.5, 0, g + h * .6, 1.2, .8, crete).fuseau(-2.5, 0, g + h * .6, -4.5, 0, g + h, .8, .5, creteBout);
        }
        // Le plumet de la queue.
        for (int k = -3; k <= 3; k++) r[3].corne(1.2, .5, k % 2 == 0 ? crete : creteBout, new double[] { 2, 0, 0 }, new double[] { -5, k * 1.6, Math.abs(k) * -.4 + 1 }, new double[] { -13 + Math.abs(k) * 2, k * 2.2, 3 });
        patte(r, .46, -1, false); patte(r, .46, 1, false); patte(r, .86, -1, true); patte(r, .86, 1, false);
        tete();
    }

    private B peau(double s, double u, double l, double r) {
        if (u < -.45 * r) return Math.floorMod((int) l, 4) == 0 ? PLI : VENTRE;
        double a = Math.atan2(s, u) * r / 3.4; int rang = (int) Math.floor(l / 3.2);
        double t = l / 3.2 - rang, w = a + (rang % 2) * .5; w = Math.abs(w - Math.floor(w) - .5) * 2;
        // Écaille : claire au bout, sombre dans le creux.
        return t < .32 + w * w * .3 ? ombre : t > .72 && w < .6 ? clair : ecaille;
    }

    // Une patte repliée sous le corps, quatre griffes ; la perle dans l'une des mains.
    private void patte(Sculpture[] r, double ou, int cote, boolean perle) {
        int i = (int) (ou * (fil.length - 1)); double g = rayon(i); Sculpture q = r[i];
        q.boule(0, cote * g * .8, -g * .3, 4, 2.6, 3.2, ecaille).fuseau(0, cote * g * .9, -g * .4, -6, cote * (g + 4), -g - 3, 2.4, 1.7, ecaille).fuseau(-6, cote * (g + 4), -g - 3, 2, cote * (g + 5), -g - 8, 1.8, 1.4, clair);
        q.fuseau(-6, cote * (g + 4), -g - 3, -10, cote * (g + 5), -g - 1, 1.2, .5, crete);
        double f = 2, s = cote * (g + 5), u = -g - 8;
        if (perle) q.boule(f + 3, s, u - 4, 3.4, 3.4, 3.4, (a, b, h) -> Sculpture.carre(a - f - 3) + Sculpture.carre(b - s) + Sculpture.carre(h - u + 4) < 5 ? de(Material.GLOWSTONE) : de(Material.SEA_LANTERN));
        for (int k = 0; k < 4; k++) { double a = k == 3 ? Math.PI : (k - 1) * .75, x = Math.cos(a), y = Math.sin(a); q.fuseau(f, s, u, f + x * 4, s + y * 4, u - .5, 1.3, 1, ecaille).fuseau(f + x * 4, s + y * 4, u - .5, f + x * 6, s + y * 5.5, u - 4, .9, .4, CROC); }
    }

    private void tete() {
        double[] p = fil[fil.length - 1], q = fil[fil.length - 8];
        double dx = p[0] - q[0], dy = p[1] - q[1], dz = p[2] - q[2];
        Sculpture t = new Sculpture(c, p[0], p[1], p[2], dx, dy, dz);
        // La crinière d'abord : la tête la recouvre.
        for (int k = 0; k < 22; k++) {
            double a = k * 2 * Math.PI / 22, sa = Math.sin(a), ca = Math.cos(a), l = 11 + k * 7 % 5 + (ca > 0 ? 3 : 0);
            t.corne(2, .6, k % 3 == 1 ? crinOmbre : crin, new double[] { 1, sa * 5, ca * 5 }, new double[] { -4, sa * 9, ca * 9 }, new double[] { -4 - l * .8, sa * (9 + l * .22), ca * (9 + l * .22) + 1 });
        }
        t.boule(2, 0, 1, 9.5, 7.6, 7, (f, s, u) -> peau(s, Math.max(u, -2), f + 40, 7.5));
        // Museau : il s'affine et s'aplatit vers l'avant.
        t.forme(14, 0, 2, 14, (f, s, u) -> {
            if (f < 6 || f > 24) return null;
            double v = (f - 6) / 18, l = 6 - v * 1.6 + (v > .75 ? .5 : 0), haut = 5 - v * 2 + (v > .72 ? .8 : 0);
            if (Math.abs(s) > l || u > haut || u < -.6 || f > 21 && Math.hypot(f - 21, s * .55) > 3 || Math.abs(s) > l - 1.4 && u > haut - 1.4) return null;
            return u < .8 ? GUEULE : Math.abs(s) < 1.2 && u > haut - 1.2 ? ombre : Math.abs(s) > l - 1 && u < 2 ? clair : ecaille;
        });
        // Mâchoire ouverte.
        t.forme(11, 0, -6, 15, (f, s, u) -> {
            if (f < 0 || f > 20) return null;
            double v = f / 20, l = 5.4 - v * 1.6, haut = -2.4 - f * .24;
            if (Math.abs(s) > l || u > haut || u < haut - 2.8 || f > 17 && Math.hypot(f - 17, s * .6) > 3) return null;
            return u > haut - 1 && Math.abs(s) < l - 1 ? GUEULE : u < haut - 1.8 ? VENTRE : clair;
        });
        t.boule(3, 0, -2.5, 4.5, 4.6, 3.6, GUEULE);
        t.corne(1.7, .9, LANGUE, new double[] { 3, 0, -3 }, new double[] { 11, 0, -4 }, new double[] { 16, 0, -4.4 }, new double[] { 21, 0, -3 });
        for (int g = -1; g <= 1; g += 2) {
            for (int k = 0; k < 6; k++) { double f = 8 + k * 2.6, l = 5.2 - (f - 6) / 18 * 1.6; t.fuseau(f, g * l, -.4, f, g * l, k == 5 ? -4.6 : -2.2, .9, .4, CROC); }
            for (int k = 0; k < 5; k++) { double f = 6 + k * 2.7, l = 4.6 - f / 20 * 1.4, h = -2.4 - f * .24; t.fuseau(f, g * l, h, f, g * l, h + (k == 4 ? 3.6 : 1.8), .8, .4, CROC); }
            // Naseaux, yeux sous une arcade froncée.
            t.boule(21, g * 2.8, 3.4, 2.2, 1.8, 1.8, clair).boule(23, g * 2.8, 3.6, 1, .9, .9, NOIR);
            t.boule(8, g * 4.6, 6.6, 3.4, 2.8, 2.6, NOIR).boule(9.3, g * 4.7, 6.6, 2.7, 2.3, 1.9, laine(4)).boule(11.6, g * 4.5, 6.6, 1.2, .8, 1.7, NOIR);
            t.corne(1.3, .9, crete, new double[] { 12, g * 2, 8 }, new double[] { 9.5, g * 5.4, 10.4 }, new double[] { 2, g * 8.8, 13 });
            // Bois ramifiés.
            t.corne(1.9, .6, CORNE, new double[] { 1, g * 3.6, 7 }, new double[] { -4, g * 6, 13 }, new double[] { -12, g * 9, 18 }, new double[] { -17, g * 9.5, 25 });
            t.corne(1.3, .5, CORNE, new double[] { -5, g * 6.4, 14 }, new double[] { -3, g * 9, 20 }, new double[] { 0, g * 10, 24 }).corne(1.2, .5, CORNE, new double[] { -12, g * 9, 18 }, new double[] { -19, g * 12.5, 18.5 });
            // Oreilles et moustaches.
            t.corne(2, .6, clair, new double[] { -1, g * 6.5, 4 }, new double[] { -6, g * 12, 6 }, new double[] { -10, g * 15, 9 });
            t.corne(1, .5, creteBout, new double[] { 21, g * 4.4, 2.6 }, new double[] { 23, g * 10, 1 }, new double[] { 18, g * 16, 3 }, new double[] { 9, g * 19, -1 }, new double[] { 1, g * 18, -8 }, new double[] { -4, g * 21, -13 });
        }
        for (int k = -1; k <= 1; k++) { t.fuseau(23, k * 2, -.4, 23, k * 2, -2, .9, .4, CROC); t.fuseau(19, k * 2, -6, 19.4, k * 2, -4.4, .8, .4, CROC); }
        for (int k = -2; k <= 2; k++) t.corne(1.3, .5, k % 2 == 0 ? crin : crinOmbre, new double[] { 15 - Math.abs(k), k * 1.4, -8.5 }, new double[] { 13, k * 1.9, -12 }, new double[] { 9, k * 2.2, -16 + Math.abs(k) });
    }
}
