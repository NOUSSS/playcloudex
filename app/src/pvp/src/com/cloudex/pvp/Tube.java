package com.cloudex.pvp;

import com.cloudex.pvp.Chantier.B;
import java.util.HashMap;
import java.util.Map;

// Un long corps rond qui passe par des points donnés (dragon, baleine).
final class Tube {
    // Couleur selon le côté, la hauteur, la distance depuis le début et le rayon.
    interface Peau { B en(double s, double u, double l, double r); }
    interface Rayon { double en(double t); }

    final Chantier c;
    final double[][] fil;      // un point tous les demi-blocs environ
    final double[] long_;      // distance depuis le début
    Rayon rayon = t -> 1;      // t : de 0 à 1 le long du corps

    Tube(Chantier c, double[]... p) {
        this.c = c;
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

    double rayon(int i) { return rayon.en(long_[i] / long_[fil.length - 1]); }

    Sculpture repere(int i) {
        double[] a = fil[Math.max(0, i - 2)], b = fil[Math.min(fil.length - 1, i + 2)];
        return new Sculpture(c, fil[i][0], fil[i][1], fil[i][2], b[0] - a[0], b[1] - a[1], b[2] - a[2]);
    }

    private record Case(double d, int i) { }

    // Chaque bloc prend la couleur du point du fil le plus proche. Rend le repère de chaque point.
    Sculpture[] construire(Peau peau) {
        Map<Long, Case> cases = new HashMap<>();
        for (int i = 0; i < fil.length; i++) {
            double r = rayon(i); int n = (int) Math.ceil(r); int x = (int) Math.round(fil[i][0]), y = (int) Math.round(fil[i][1]), z = (int) Math.round(fil[i][2]);
            for (int a = -n; a <= n; a++) for (int b = -n; b <= n; b++) for (int e = -n; e <= n; e++) {
                double d = Sculpture.carre(x + a - fil[i][0]) + Sculpture.carre(y + b - fil[i][1]) + Sculpture.carre(z + e - fil[i][2]);
                if (d > r * r || y + b < 0) continue;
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
            if (!c.enJeu(x, y, z)) c.bloc(x, y, z, peau.en(a * q.s[0] + b * q.s[1] + e * q.s[2], a * q.u[0] + b * q.u[1] + e * q.u[2], long_[v.i], rayon(v.i)));
        });
        return r;
    }
}
