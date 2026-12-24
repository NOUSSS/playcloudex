package com.cloudex.pvp;

import com.cloudex.pvp.Chantier.B;

// Des volumes (boules, fuseaux, formes libres) dans un repère orienté librement : f vers l'avant, s vers le côté,
// u vers le haut. Chaque bloc du monde est testé contre la forme : pas de trou, quel que soit l'angle.
final class Sculpture {
    interface Peinture { B en(double f, double s, double u); }

    final Chantier c;
    final double x, y, z, k;      // k : blocs par unité
    final double[] f, s, u;

    // Regarde vers (dx, dy, dz).
    Sculpture(Chantier c, double x, double y, double z, double dx, double dy, double dz) { this(c, x, y, z, dx, dy, dz, 1); }

    Sculpture(Chantier c, double x, double y, double z, double dx, double dy, double dz, double k) {
        this.c = c; this.x = x; this.y = y; this.z = z; this.k = k;
        f = unite(dx, dy, dz); s = unite(-f[2], 0, f[0]); u = croix(s, f);
    }

    static double[] unite(double a, double b, double c) { double n = Math.sqrt(a * a + b * b + c * c); return new double[] { a / n, b / n, c / n }; }
    static double[] croix(double[] a, double[] b) { return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }

    // Peint tout ce que la forme accepte (null : rien) à moins de r du point (f0, s0, u0).
    Sculpture forme(double f0, double s0, double u0, double r, Peinture p) {
        double cx = x + k * (f[0] * f0 + s[0] * s0 + u[0] * u0), cy = y + k * (f[1] * f0 + s[1] * s0 + u[1] * u0), cz = z + k * (f[2] * f0 + s[2] * s0 + u[2] * u0), v = r * k;
        for (int i = (int) Math.floor(cx - v); i <= cx + v; i++) for (int j = (int) Math.floor(cy - v); j <= cy + v; j++) for (int l = (int) Math.floor(cz - v); l <= cz + v; l++) {
            if (c.enJeu(i, j, l)) continue;
            double a = (i - x) / k, b = (j - y) / k, d = (l - z) / k;
            B t = p.en(a * f[0] + b * f[1] + d * f[2], a * s[0] + b * s[1] + d * s[2], a * u[0] + b * u[1] + d * u[2]);
            if (t != null) c.bloc(i, j, l, t);
        }
        return this;
    }

    Sculpture boule(double f0, double s0, double u0, double rf, double rs, double ru, B b) { return boule(f0, s0, u0, rf, rs, ru, (a, o, h) -> b); }

    Sculpture boule(double f0, double s0, double u0, double rf, double rs, double ru, Peinture p) {
        return forme(f0, s0, u0, Math.max(rf, Math.max(rs, ru)) + 1, (a, o, h) -> carre((a - f0) / rf) + carre((o - s0) / rs) + carre((h - u0) / ru) <= 1 ? p.en(a, o, h) : null);
    }

    // Un fuseau d'un point à l'autre, de rayon r0 puis r1.
    Sculpture fuseau(double f0, double s0, double u0, double f1, double s1, double u1, double r0, double r1, B b) {
        double df = f1 - f0, ds = s1 - s0, du = u1 - u0, l = df * df + ds * ds + du * du;
        return forme((f0 + f1) / 2, (s0 + s1) / 2, (u0 + u1) / 2, Math.sqrt(l) / 2 + Math.max(r0, r1) + 1, (a, o, h) -> {
            double t = Math.max(0, Math.min(1, ((a - f0) * df + (o - s0) * ds + (h - u0) * du) / l)), r = r0 + (r1 - r0) * t;
            return carre(a - f0 - df * t) + carre(o - s0 - ds * t) + carre(h - u0 - du * t) <= Math.max(r * r, .5 / k / k) ? b : null;
        });
    }

    // Une suite de fuseaux par des points { f, s, u }, qui s'amincit de r0 à r1.
    Sculpture corne(double r0, double r1, B b, double[]... p) {
        int n = p.length - 1;
        for (int i = 0; i < n; i++) fuseau(p[i][0], p[i][1], p[i][2], p[i + 1][0], p[i + 1][1], p[i + 1][2], r0 + (r1 - r0) * i / n, r0 + (r1 - r0) * (i + 1) / n, b);
        return this;
    }

    static double carre(double a) { return a * a; }
}
