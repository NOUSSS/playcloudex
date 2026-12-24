package com.cloudex.pvp;

import java.util.Random;
import org.bukkit.Material;

// Outils de construction d'une carte, en coordonnées de la carte : (0, 0) au centre, le sol à SOL
// (on marche à SOL + 1), l'équipe A côté z négatif. Rien ici ne touche au jeu (points d'apparition,
// buts, lits, limites : Cartes.java) : on peut redécorer sans rien casser.
final class Chantier {
    static final int SOL = 64;
    final Monde.Pinceau p;
    final int ox, oz;
    final Random hasard;
    final long graine;
    // L'espace de jeu (demi-tailles et hauteur) : les sculptures n'y posent rien (Sculpture, Tube).
    int jeuX = -1, jeuZ = -1, jeuY;

    Chantier(Monde.Pinceau p, int ox, int oz, long graine) {
        this.p = p; this.ox = ox; this.oz = oz; this.graine = graine; hasard = new Random(graine);
    }

    boolean enJeu(int x, int y, int z) { return Math.abs(x) <= jeuX && Math.abs(z) <= jeuZ && y <= jeuY; }

    // Un bloc et sa variante : B.de(Material.STONE, 5).
    record B(int id, int data) {
        @SuppressWarnings("deprecation") static B de(Material m, int data) { return new B(m.getId(), data); }
        static B de(Material m) { return de(m, 0); }
    }

    static final B AIR = new B(0, 0);

    void bloc(int x, int y, int z, B b) { p.poser(ox + x, y, oz + z, b.id, b.data); }

    void bloc(int x, int y, int z, Material m) { bloc(x, y, z, B.de(m)); }

    void bloc(int x, int y, int z, Material m, int data) { bloc(x, y, z, B.de(m, data)); }

    boolean vide(int x, int y, int z) { return p.id(ox + x, y, oz + z) == 0; }

    int id(int x, int y, int z) { return p.id(ox + x, y, oz + z); }

    void boite(int x0, int y0, int z0, int x1, int y1, int z1, B b) {
        for (int x = Math.min(x0, x1); x <= Math.max(x0, x1); x++) for (int y = Math.min(y0, y1); y <= Math.max(y0, y1); y++)
            for (int z = Math.min(z0, z1); z <= Math.max(z0, z1); z++) bloc(x, y, z, b);
    }

    interface Forme { B en(int x, int z, double d); }

    // Disque plein : la fonction choisit le bloc d'après la distance au centre (null : rien).
    void disque(int cx, int y, int cz, double r, Forme f) {
        int n = (int) Math.ceil(r);
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            double d = Math.sqrt(x * x + z * z);
            if (d > r) continue;
            B b = f.en(cx + x, cz + z, d);
            if (b != null) bloc(cx + x, y, cz + z, b);
        }
    }

    void disque(int cx, int y, int cz, double r, B b) { disque(cx, y, cz, r, (x, z, d) -> b); }

    void anneau(int cx, int y, int cz, double r0, double r1, B b) { disque(cx, y, cz, r1, (x, z, d) -> d >= r0 ? b : null); }

    void boule(int cx, int cy, int cz, double rx, double ry, double rz, B b, double trous) {
        for (int x = (int) -Math.ceil(rx); x <= rx; x++) for (int y = (int) -Math.ceil(ry); y <= ry; y++) for (int z = (int) -Math.ceil(rz); z <= rz; z++) {
            double d = x * x / (rx * rx) + y * y / (ry * ry) + z * z / (rz * rz);
            if (d <= 1 && (d < .55 || hasard.nextDouble() >= trous)) bloc(cx + x, cy + y, cz + z, b);
        }
    }

    // Dessous d'une île flottante : un cône irrégulier sous un disque.
    void racine(int cx, int y, int cz, double r, int profondeur, B haut, B bas) {
        for (int i = 0; i < profondeur; i++) {
            double t = i / (double) profondeur;
            double ri = r * Math.pow(1 - t, .7);
            int yi = y - i;
            B b = i < profondeur / 4 ? haut : bas;
            disque(cx, yi, cz, ri + 1, (x, z, d) -> d <= ri + bruit(x * .35, z * .35 + yi * .5) * 2 - 1 ? b : null);
        }
    }

    // ---------- bruit ----------

    static double alea(long g, int x, int z) {
        long h = g * 0x9E3779B97F4A7C15L ^ x * 0xC2B2AE3D27D4EB4FL ^ z * 0x165667B19E3779F9L;
        h ^= h >>> 32; h *= 0xD6E8FEB86659FD93L; h ^= h >>> 32; h *= 0xD6E8FEB86659FD93L; h ^= h >>> 32;
        return (h >>> 11) / (double) (1L << 53);
    }

    double alea(int x, int z) { return alea(graine, x, z); }

    // Bruit doux entre 0 et 1.
    double bruit(double x, double z) {
        int xi = (int) Math.floor(x), zi = (int) Math.floor(z);
        double fx = x - xi, fz = z - zi;
        fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
        double a = alea(xi, zi), b = alea(xi + 1, zi), c = alea(xi, zi + 1), d = alea(xi + 1, zi + 1);
        return (a * (1 - fx) + b * fx) * (1 - fz) + (c * (1 - fx) + d * fx) * fz;
    }

    double relief(double x, double z) { return bruit(x, z) * .55 + bruit(x * 2.1 + 9, z * 2.1 - 5) * .3 + bruit(x * 4.3 - 3, z * 4.3 + 7) * .15; }

    // Un bloc de la palette, par plaques (bruit) et un peu au hasard.
    B palette(int x, int z, double echelle, B... b) {
        double v = relief(x * echelle, z * echelle) * .8 + alea(x, z) * .2;
        return b[(int) Math.min(b.length - 1, Math.max(0, (v - .2) / .6 * b.length))];
    }

    // ---------- végétation ----------

    // Feuilles avec la variante « ne tombent pas » (4).
    void chene(int x, int y, int z, int h, Material tronc, int essence, Material feuilles, int feuille) {
        for (int i = 0; i < h; i++) bloc(x, y + i, z, tronc, essence);
        double r = 1.8 + h * .22;
        boule(x, y + h, z, r, r * .75, r, B.de(feuilles, feuille | 4), .35);
        for (int i = 0; i < h; i++) bloc(x, y + i, z, tronc, essence);
    }

    void sapin(int x, int y, int z, int h, boolean neige) {
        for (int i = h; i >= 2; i--) {
            double r = (h - i) * .38 % 1.9 + (h - i) * .22 + .6;
            for (int a = (int) -r - 1; a <= r + 1; a++) for (int b = (int) -r - 1; b <= r + 1; b++)
                if (a * a + b * b <= r * r) { bloc(x + a, y + i, z + b, Material.LEAVES, 1 | 4); if (neige && vide(x + a, y + i + 1, z + b)) bloc(x + a, y + i + 1, z + b, Material.SNOW, 0); }
        }
        for (int i = 0; i < h; i++) bloc(x, y + i, z, Material.LOG, 1);
        bloc(x, y + h + 1, z, Material.LEAVES, 1 | 4);
        if (neige) bloc(x, y + h + 2, z, Material.SNOW, 0);
    }

    void palmier(int x, int y, int z, int h, double angle) {
        double px = x, pz = z;
        for (int i = 0; i < h; i++) { bloc((int) Math.round(px), y + i, (int) Math.round(pz), Material.LOG, 3); px += Math.cos(angle) * .22 * i / h * 2; pz += Math.sin(angle) * .22 * i / h * 2; }
        int tx = (int) Math.round(px), tz = (int) Math.round(pz), ty = y + h;
        bloc(tx, ty, tz, Material.LEAVES, 3 | 4);
        for (int k = 0; k < 8; k++) {
            double a = k * Math.PI / 4;
            for (int i = 1; i <= 4; i++) bloc(tx + (int) Math.round(Math.cos(a) * i), ty + (i == 1 ? 1 : i < 4 ? 1 - i / 3 : -1), tz + (int) Math.round(Math.sin(a) * i), Material.LEAVES, 3 | 4);
        }
        bloc(tx, ty + 1, tz, Material.LEAVES, 3 | 4);
    }
}
