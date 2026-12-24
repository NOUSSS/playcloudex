package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les bêtes et monuments géants autour des cartes. Origine : au milieu, à la base ; (dx, dz) : là où ils regardent.
final class Betes {
    interface Bete { void poser(Chantier c, int x, int y, int z, int dx, int dz); }

    private static final B NOIR = laine(15), BLANC = laine(0), CROC = de(Material.QUARTZ_BLOCK);

    static final Bete PHENIX = (c, x, y, z, dx, dz) -> phenix(c, x, y, z, dx, dz, laine(14), laine(1), laine(4), argile(14)),
        PHENIX_AZUR = (c, x, y, z, dx, dz) -> phenix(c, x, y, z, dx, dz, laine(11), laine(9), laine(3), de(Material.LAPIS_BLOCK)),
        PHENIX_OR = (c, x, y, z, dx, dz) -> phenix(c, x, y, z, dx, dz, laine(0), laine(4), OR, QUARTZ),
        RENARD = (c, x, y, z, dx, dz) -> renard(c, x, y, z, dx, dz, laine(1), argile(1), laine(0)),
        RENARD_BLANC = (c, x, y, z, dx, dz) -> renard(c, x, y, z, dx, dz, laine(0), laine(8), laine(14)),
        BALEINE = Betes::baleine, KRAKEN = Betes::kraken, TORTUE = Betes::tortue, EPEES = Betes::epees,
        ARBRE = (c, x, y, z, dx, dz) -> Horizon.arbre(c, x, y, z),
        TOUR = (c, x, y, z, dx, dz) -> Horizon.tour(c, x, y, z),
        CRANE = (c, x, y, z, dx, dz) -> Horizon.crane(c, x, y, z, dx, dz, .9, QUARTZ, GRES_LISSE, de(Material.STONE, 4), CHARBON),
        CRANE_NOIR = (c, x, y, z, dx, dz) -> Horizon.crane(c, x, y, z, dx, dz, .9, BRIQUE_NETHER, argile(14), OBSIDIENNE, laine(14)),
        CRANE_OCRE = (c, x, y, z, dx, dz) -> Horizon.crane(c, x, y, z, dx, dz, .9, GRES_LISSE, GRES, argile(4), argile(14));

    // Ailes levées, plumes en éventail, longue traîne.
    private static void phenix(Chantier c, int x, int y, int z, int dx, int dz, B corps, B milieu, B bout, B sombre) {
        Sculpture t = new Sculpture(c, x, y, z, dx, 0, dz);
        for (int g = -1; g <= 1; g += 2) {
            // L'os de l'aile, puis trois rangs de plumes.
            double[][] os = { { 0, g * 4, 32 }, { -3, g * 13, 42 }, { -4, g * 21, 46 }, { -5, g * 27, 55 } };
            for (int k = 0; k <= 15; k++) {
                double q = k / 15.0 * 3; int i = (int) Math.min(2, q); double e = q - i, s = os[i][1] + (os[i + 1][1] - os[i][1]) * e, u = os[i][2] + (os[i + 1][2] - os[i][2]) * e, f = os[i][0] + (os[i + 1][0] - os[i][0]) * e;
                double l = 14 + 10 * Math.sin(k / 15.0 * 2.4), a = -1.45 + k / 15.0 * 1.35, ds = g * Math.cos(a) * l * .75, du = Math.sin(a) * l;
                t.fuseau(f - 1, s, u, f - 2, s + ds * .62, u + du * .62, 1.7, 1.6, k % 2 == 0 ? milieu : corps).fuseau(f - 2, s + ds * .62, u + du * .62, f - 3, s + ds, u + du, 1.5, .6, bout);
                t.fuseau(f + .4, s, u, f, s + ds * .4, u + du * .4, 1.8, 1.3, corps);
            }
            t.corne(2.8, 1.4, sombre, os[0], os[1], os[2], os[3]);
            t.corne(1.3, .8, bout, new double[] { 1, g * 2.6, 18 }, new double[] { 3, g * 3, 11 }).corne(.9, .5, OR, new double[] { 3, g * 3, 11 }, new double[] { 7, g * 5, 8 }).corne(.9, .5, OR, new double[] { 3, g * 3, 11 }, new double[] { 7, g * 1.5, 8 });
        }
        // La traîne, avec ses yeux.
        for (int k = -3; k <= 3; k++) {
            double l = 1 - Math.abs(k) * .13;
            t.corne(1.9, .9, k % 2 == 0 ? milieu : corps, new double[] { -4, k * .8, 20 }, new double[] { -9, k * 2.2, 12 }, new double[] { -12, k * 4, 12 - 14 * l }, new double[] { -9, k * 5.4, 12 - 24 * l });
            t.boule(-9, k * 5.4, 12 - 24 * l, 1.4, 2.4, 3.4, bout).boule(-8.2, k * 5.4, 12 - 24 * l, 1.4, 1.2, 1.7, sombre);
        }
        t.boule(0, 0, 25, 6, 6.4, 9.5, (f, s, u) -> f > 2.5 ? (Math.floorMod((int) Math.floor(u + Math.abs(s)), 3) == 0 ? bout : milieu) : corps);
        t.corne(4, 2.6, corps, new double[] { 1, 0, 32 }, new double[] { 3, 0, 39 }, new double[] { 3, 0, 44 });
        t.boule(4, 0, 46, 4.6, 3.8, 3.8, corps).fuseau(7.5, 0, 46, 11, 0, 45, 1.8, 1.4, OR).fuseau(11, 0, 45, 12.6, 0, 42.4, 1.2, .5, OR);
        for (int g = -1; g <= 1; g += 2) t.boule(6.4, g * 2.8, 47, 1.4, 1.2, 1.2, NOIR).boule(6.9, g * 3.3, 47, .8, .9, .8, LUEUR).corne(1, .5, sombre, new double[] { 8, g * 1.6, 48.6 }, new double[] { 3, g * 4, 50.5 });
        for (int k = 0; k < 5; k++) t.corne(1.1, .6, k % 2 == 0 ? bout : milieu, new double[] { 5 - k * 1.6, 0, 49 }, new double[] { 1 - k * 2.4, (k % 2 - .5) * 2, 55 - k * .6 }, new double[] { -4 - k * 2.4, (k % 2 - .5) * 4, 57 - k * 2.4 });
    }

    // Assis, neuf queues en éventail derrière lui.
    private static void renard(Chantier c, int x, int y, int z, int dx, int dz, B poil, B ombre, B marque) {
        Sculpture t = new Sculpture(c, x, y, z, dx, 0, dz);
        boolean blanc = poil.equals(BLANC); B clair = blanc ? QUARTZ : laine(0), pointe = blanc ? marque : laine(0);
        for (int k = 0; k < 9; k++) {
            double a = (k - 4) * .36, l = 1 - Math.abs(k - 4) * .045, s = Math.sin(a), h = Math.cos(a), f = -8 - (k % 2) * 4;
            double[] p0 = { -7, s * 3, 5 }, p1 = { f - 5, s * 16 * l, 8 + h * 16 * l }, p2 = { f - 4, s * 25 * l, 10 + h * 33 * l }, p3 = { f, s * 27 * l + s * 2, 10 + h * 45 * l };
            t.fuseau(p0[0], p0[1], p0[2], p1[0], p1[1], p1[2], 2, 3.8, ombre).fuseau(p1[0], p1[1], p1[2], p2[0], p2[1], p2[2], 3.8, 3.8, poil).fuseau(p2[0], p2[1], p2[2], p3[0], p3[1], p3[2], 3.6, .8, pointe);
        }
        t.boule(-2, 0, 9, 9, 8, 9, poil).boule(2, 0, 17, 6.4, 6.4, 10, poil).boule(5, 0, 19, 4.6, 4.6, 8, clair);
        for (int g = -1; g <= 1; g += 2) {
            t.boule(1, g * 7, 5, 7, 3.6, 5.4, poil).boule(6.5, g * 7.4, 1.4, 4, 2.6, 1.8, clair);
            t.fuseau(6, g * 3.4, 17, 8, g * 3.4, 3, 2.7, 2, poil).boule(9, g * 3.4, 1.4, 3, 2.3, 1.8, clair);
        }
        // La tête : large, museau fin, grandes oreilles.
        t.boule(5, 0, 31, 7, 8, 6.6, poil);
        for (int g = -1; g <= 1; g += 2) {
            t.boule(8, g * 4.6, 28.6, 4, 3.6, 3.2, clair).corne(1.4, .5, clair, new double[] { 5, g * 7, 29 }, new double[] { 2, g * 11, 27 });
            t.corne(3.6, .7, poil, new double[] { 3, g * 5, 35 }, new double[] { 2.4, g * 7.4, 41 }, new double[] { 2, g * 8.6, 46 }).corne(1.9, .5, blanc ? marque : NOIR, new double[] { 5.2, g * 5.2, 36 }, new double[] { 4.2, g * 7.4, 42 });
            t.fuseau(11.4, g * 2.6, 31.6, 10, g * 6, 33.4, 1.2, .9, NOIR).boule(11.6, g * 4, 32.6, .9, 1, .8, blanc ? marque : laine(4));
            for (int k = 0; k < 2; k++) t.fuseau(9.6, g * 6, 30 - k * 2, 7, g * 8, 30.6 - k * 2.4, .8, .5, marque);
        }
        t.fuseau(9, 0, 29.6, 17, 0, 28, 3.6, 1.7, poil).fuseau(10, 0, 28, 16, 0, 26.8, 3, 1.4, clair).boule(18, 0, 28.8, 1.2, 1.3, 1, NOIR).fuseau(10.6, 0, 34, 9, 0, 37, 1.3, .9, marque);
        // Collier de corde et grelot.
        for (int k = 0; k < 24; k++) { double a = k * Math.PI / 12; t.boule(3 + Math.cos(a) * 6.6, Math.sin(a) * 6.8, 24.5 - Math.cos(a) * 1.6, 1.4, 1.4, 1.3, k % 2 == 0 ? laine(14) : OR); }
        t.boule(10.4, 0, 21, 2, 2.2, 2.2, OR);
    }

    // Elle sort de l'eau d'un bond, vue de profil depuis la carte.
    private static void baleine(Chantier c, int x, int y, int z, int vx, int vz) {
        int dx = vz, dz = -vx;
        double[][] p = new double[6][]; double[][] q = { { -13, 6 }, { -11, 22 }, { -4, 36 }, { 6, 45 }, { 16, 48 }, { 25, 46 } };
        for (int i = 0; i < 6; i++) p[i] = new double[] { x + dx * q[i][0], y + q[i][1], z + dz * q[i][0] };
        Tube t = new Tube(c, p);
        t.rayon = v -> v < .55 ? 2.2 + 8.3 * Math.sin(v / .55 * Math.PI / 2) : v > .9 ? 10.5 * Math.sqrt(Math.max(.1, 1 - Math.pow((v - .9) / .115, 2))) : 10.5;
        B dos = de(Material.LAPIS_BLOCK), dos2 = laine(11), ventre = laine(0), pli = laine(8);
        Sculpture[] r = t.construire((s, u, l, g) -> u < -.25 * g ? (Math.floorMod((int) Math.floor(s + 100.5), 3) == 0 ? pli : ventre) : u < -.12 * g ? laine(3) : c.bruit(l * .3, s * .3 + 40) < .3 ? dos : dos2);
        int n = r.length;
        Sculpture h = r[(int) (n * .84)], m = r[(int) (n * .62)], e = r[2];
        for (int g = -1; g <= 1; g += 2) {
            // Bouche, œil, nageoires, queue.
            h.forme(6, g * 8, -2, 16, (f, s, u) -> Math.abs(u + 2.2 - f * .12) < .8 && Math.hypot(s, u) > 8.4 && s * h.k > -99 && Math.abs(f) < 15 && !vide(c, h, f, s, u) ? NOIR : null);
            h.boule(-3, g * 10, .8, 2.2, 1.4, 1.8, BLANC).boule(-2.6, g * 10.8, .8, 1.2, 1.1, 1.2, NOIR);
            for (int k = 0; k < 7; k++) m.fuseau(2 - k * .9, g * 9, -4, -5 - k * 1.7, g * (22 - k * .9), -10 + k * .4, 1.8, .9, k < 5 ? dos2 : laine(3));
            for (int k = 0; k < 6; k++) e.fuseau(3 - k * .5, 0, 0, -6 + k * 1.2, g * (12 - k), 1, 1.8, .8, k < 4 ? dos2 : laine(3));
        }
        // Le souffle, et l'écume au pied.
        for (int k = 0; k < 9; k++) { double a = k * 2 * Math.PI / 9; h.corne(1.1, .6, k % 2 == 0 ? verre(3) : verre(0), new double[] { 0, 0, 9 }, new double[] { Math.cos(a) * 1.5, Math.sin(a) * 1.5, 17 }, new double[] { Math.cos(a) * 6, Math.sin(a) * 6, 21 }, new double[] { Math.cos(a) * 9, Math.sin(a) * 9, 17 }); }
        for (int k = 0; k < 26; k++) { double a = k * 2.4, d = 5 + k % 5 * 2.6; c.boule((int) Math.round(x - dx * 13 + Math.cos(a) * d), y + 4 + k % 3, (int) Math.round(z - dz * 13 + Math.sin(a) * d), 2.6, 1.8 + k % 4, 2.6, k % 3 == 0 ? verre(3) : k % 3 == 1 ? laine(0) : laine(3), .3); }
    }

    private static boolean vide(Chantier c, Sculpture t, double f, double s, double u) { return c.vide((int) Math.round(t.x + t.f[0] * f + t.s[0] * s + t.u[0] * u), (int) Math.round(t.y + t.f[1] * f + t.s[1] * s + t.u[1] * u), (int) Math.round(t.z + t.f[2] * f + t.s[2] * s + t.u[2] * u)); }

    // Une tête en ogive, deux yeux, huit bras qui se dressent.
    private static void kraken(Chantier c, int x, int y, int z, int dx, int dz) {
        Sculpture t = new Sculpture(c, x, y + 16, z, dx, 0, dz, 1.1);
        B peau = argile(14), tache = laine(14), clair = laine(6), ventouse = CROC;
        for (int k = 0; k < 8; k++) {
            double a = k * Math.PI / 4 + .39, co = Math.cos(a), si = Math.sin(a), h = co > 0 ? 22 + k % 3 * 5 : 38 + k % 3 * 6; double px = 0, ps = 0, pu = 0;
            for (int i = 0; i <= 44; i++) {
                double v = i / 44.0, r = 7 + Math.sin(v * 2.6) * 11 - Math.max(0, v - .75) * 14, tour = v * v * .9 * (k % 2 == 0 ? 1 : -1), f = Math.cos(a + tour) * r, s = Math.sin(a + tour) * r, u = 4 - Math.sin(Math.min(1, v * 3) * Math.PI) * 4 + v * v * h - Math.max(0, v - .85) * 50, g = 3.4 * (1 - v) + .8;
                if (i > 0) t.fuseau(px, ps, pu, f, s, u, g, g, i % 9 < 2 ? tache : peau);
                if (g > 1.2) t.boule(f - co * g * .75, s - si * g * .75, u + g * .2, g * .55, g * .55, g * .55, i % 4 < 2 ? ventouse : clair);
                px = f; ps = s; pu = u;
            }
        }
        t.boule(0, 0, 10, 9, 10, 8, peau);
        t.forme(-3, 0, 26, 24, (f, s, u) -> { double v = (u - 10) / 32; if (v < 0 || v > 1) return null; double r = 11 * Math.pow(Math.cos(v * Math.PI / 2), .6) * (1 + .1 * Math.sin(v * 9)); return Math.hypot(f + v * 6, s) < r ? (c.bruit(s * .35 + 50, u * .3 + f * .2) < .34 ? tache : peau) : null; });
        for (int g = -1; g <= 1; g += 2) t.boule(7.6, g * 6, 13, 3, 3.4, 3.4, laine(4)).boule(9.8, g * 6.3, 13, 1.4, 1, 2.6, NOIR).corne(1.6, 1, tache, new double[] { 10, g * 2, 15.4 }, new double[] { 8, g * 9, 18.6 }).corne(2.4, .7, tache, new double[] { -4, g * 8, 30 }, new double[] { -7, g * 14, 33 });
    }

    // Une tortue des mers qui porte son île : écailles, nageoires, un bosquet sur le dos.
    private static void tortue(Chantier c, int x, int y, int z, int dx, int dz) {
        Sculpture t = new Sculpture(c, x, y + 26, z, dx, .12, dz);
        B peau = de(Material.PRISMARINE), peau2 = de(Material.PRISMARINE, 1), plaque = argile(13), bord = argile(12), ventre = GRES_LISSE;
        for (int g = -1; g <= 1; g += 2) {
            for (int k = 0; k < 9; k++) t.fuseau(11 - k * .8, g * 13, -1, 11 - k * 2.6, g * (27 - k * 1.2), 5 - k * .5, 2, 1, k % 3 == 1 ? peau2 : peau);
            for (int k = 0; k < 5; k++) t.fuseau(-13, g * 9, -1, -21 + k * 1.6, g * (15 + k * .6), -3, 1.8, .9, k % 2 == 0 ? peau : peau2);
        }
        t.fuseau(-17, 0, -1, -24, 0, -3, 2, .6, peau);
        t.fuseau(15, 0, 0, 23, 0, 3, 4.4, 4, peau).boule(26, 0, 4.4, 6, 5, 4.8, (f, s, u) -> u < 1.6 ? ventre : c.bruit(f * .5, s * .5 + 9) < .4 ? peau2 : peau).fuseau(30, 0, 4, 33, 0, 2, 2.6, 1, ventre);
        for (int g = -1; g <= 1; g += 2) t.boule(28, g * 4.2, 5.6, 1.7, 1.3, 1.7, NOIR).boule(28.6, g * 4.9, 5.8, .8, .8, .9, LUEUR);
        t.boule(0, 0, -1, 19, 16, 5, ventre);
        t.forme(0, 0, 0, 23, (f, s, u) -> {
            double d = Sculpture.carre(f / 20) + Sculpture.carre(s / 17.5) + Sculpture.carre(u / 12);
            if (u < -1 || d > 1) return null;
            if (u < 1.2) return bord;
            // Grandes plaques à six côtés.
            double a = f / 7, b = s / 6.2, q = Math.floor(b + .5), w = a + (Math.floorMod((int) q, 2) * .5), e = Math.abs(w - Math.floor(w + .5)), o = Math.abs(b - q);
            return Math.max(e, o) > .41 ? bord : Math.max(e, o) > .3 ? plaque : c.alea((int) f + 40, (int) s) < .2 ? de(Material.MOSSY_COBBLESTONE) : argile(5);
        });
        int h = y + 60; while (h > y && c.vide(x, h, z)) h--;
        c.disque(x, h - 1, z, 7, (i, j, d) -> c.vide(i, h_(c, i, j, y), j) ? null : HERBE);
        for (int i = -7; i <= 7; i++) for (int j = -7; j <= 7; j++) if (i * i + j * j < 46) { int k = h_(c, x + i, z + j, y); c.bloc(x + i, k, z + j, HERBE); if (c.alea(x + i, z + j) < .3) c.bloc(x + i, k + 1, z + j, Material.LONG_GRASS, 1); }
        for (int[] a : new int[][] { { 0, 0, 9 }, { -4, 4, 6 }, { 4, -4, 7 } }) c.chene(x + a[0], h_(c, x + a[0], z + a[1], y) + 1, z + a[1], a[2], Material.LOG, 0, Material.LEAVES, 0);
    }

    // Le premier bloc plein en descendant.
    private static int h_(Chantier c, int x, int z, int y) { int h = y + 45; while (h > y && c.vide(x, h, z)) h--; return h; }

    // Trois lames géantes fichées dans la roche.
    private static void epees(Chantier c, int x, int y, int z, int dx, int dz) {
        B acier = de(Material.IRON_BLOCK), fil = laine(8);
        double[][] l = { { 0, 0, 1.15, 0, .08 }, { -5, -14, .85, -.3, -.1 }, { -4, 14, .9, .28, 0 } };
        B[][] m = { { laine(14), OR }, { laine(11), CHENE_NOIR }, { laine(15), laine(0) } };
        for (int i = 0; i < 3; i++) {
            double[] e = l[i]; B tresse = m[i][0], garde = m[i][1];
            // L'axe f va de la pointe vers la poignée.
            double sx = -dz, sz = dx;
            Sculpture t = new Sculpture(c, x + dx * e[0] + sx * e[1], y - 4, z + dz * e[0] + sz * e[1], sx * e[3] + dx * e[4], 1, sz * e[3] + dz * e[4], e[2]);
            // Le plat de la lame fait face à la carte : on projette sur le côté de la carte.
            t.forme(20, 0, 0, 24, (f, s, u) -> { double[] q = plat(t, s, u, sx, sz); double w = f < 0 ? 0 : 3.6; if (f < 0 || f > 41 || Math.abs(q[0]) > w || Math.abs(q[1]) > 1.1) return null; return Math.abs(q[0]) > w - 1 ? fil : Math.abs(q[0]) < .8 && f > 8 ? garde : acier; });
            t.forme(42, 0, 0, 11, (f, s, u) -> { double[] q = plat(t, s, u, sx, sz); return Math.abs(f - 42 - Math.abs(q[0]) * .15) < 1.4 && Math.abs(q[0]) < 9 && Math.abs(q[1]) < 1.9 ? garde : null; });
            for (int k = 0; k < 13; k++) t.fuseau(43 + k, 0, 0, 44 + k, 0, 0, 1.7, 1.7, k % 4 < 2 ? tresse : garde);
            t.boule(57, 0, 0, 2.4, 2.4, 2.4, garde);
            for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; c.boule((int) (t.x + Math.cos(a) * 5), y, (int) (t.z + Math.sin(a) * 5), 2.2, 2 + k % 3, 2.2, k % 2 == 0 ? PIERRE : de(Material.STONE, 5), .2); }
        }
    }

    private static double[] plat(Sculpture t, double s, double u, double sx, double sz) {
        double wx = t.s[0] * s + t.u[0] * u, wz = t.s[2] * s + t.u[2] * u;
        return new double[] { wx * sx + wz * sz, wx * sz - wz * sx };
    }
}
