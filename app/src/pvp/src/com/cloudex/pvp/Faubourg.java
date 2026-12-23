package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, au pied de la tour : la ville basse. Six étapes par les toits, puis on descend d'auvent en auvent dans
// les rues, entre les tramways, l'imprimerie et la gare.
final class Faubourg extends Acte {
    static final int RUE = 57, TOITS = 80, QUAIS = 66;
    static final B BRIQUES = de(Material.BRICK), CUIVRE = argile(1), VERT = de(Material.PRISMARINE, 1), CALCAIRE = de(Material.STONE, 4), NOIR = de(Material.LOG_2, 1), VITRE = de(Material.THIN_GLASS), MURET = de(Material.COBBLE_WALL), CLAIE = de(Material.DARK_OAK_FENCE), RAIL = de(Material.STONE, 6);
    static final Style TOIT = new Style(new B[] { argile(9), argile(9), argile(7), argile(9) }, new B[] { BRIQUES, BRIQUES, argile(14), BRIQUES }, CALCAIRE, CALCAIRE, BARREAU, LUEUR, VERT, Material.BRICK_STAIRS);
    static final Style VILLE = new Style(new B[] { BRIQUE, RAIL, BRIQUE, PAVE }, new B[] { BRIQUES, BRIQUES, CALCAIRE }, CALCAIRE, ACIER, BARREAU, LUEUR, VERT, Material.SMOOTH_STAIRS);
    // Les toits d'où l'on saute : v0, v1, hauteur, puis la cheminée qui crache.
    static final int[][] PATES = { { 7, 12, 0 }, { 16, 20, 1 }, { 24, 29, 2 }, { 33, 37, 1 }, { 41, 46, 0 } };
    // Les auvents : u, v du coin (trois sur trois), hauteur, retard.
    static final int[][] AUVENTS = { { -1, 7, -2, 0 }, { 2, 11, -4, 35 }, { 0, 15, -7, 70 }, { -3, 19, -9, 0 }, { -4, 23, -12, 35 }, { -1, 27, -14, 70 }, { 2, 31, -16, 0 }, { 0, 35, -19, 35 }, { -2, 39, -21, 70 } };

    Faubourg(Piste p, int dx) {
        super(p, dx);
        fond = RUE;
        decor(this::ville);
        s = TOIT;
        for (int[] q : new int[][] { { -52, -52 }, { 0, -52 }, { 52, -52 }, { 52, 0 }, { 0, 0 }, { -52, 0 } }) pile(q[0], TOITS, q[1]);
        toits(r(-52, TOITS, -52, 0));
        grues(r(0, TOITS, -52, 0));
        tournants(r(52, TOITS, -52, 1));
        verriere(r(52, TOITS, 0, 2));
        roues(r(0, TOITS, 0, 2));
        auvents(r(-52, TOITS, 0, 1));
        s = VILLE;
        for (int[] q : new int[][] { { -52, 58, 52 }, { 0, 58, 52 }, { 52, 58, 52 }, { 52, 58, 0 }, { 0, 58, 0 }, { 0, QUAIS, -52 }, { -52, QUAIS, -52 } }) place(q[0], q[1], q[2], 4);
        canal(r(-52, 58, 52, 0));
        presses(r(0, 58, 52, 0));
        tramways(r(52, 58, 52, 3));
        tambours(r(52, 58, 0, 2));
        tonneaux(r(0, 58, 0, 3));
        gare(r(0, QUAIS, -52, 2));
    }

    // Une place en haut d'une tour d'escalier carrée, sans boucher la rue qui passe dessous.
    private void pile(int x, int y, int z) {
        Style t = s;
        decor(c -> {
            int cx = x + dx;
            c.disque(cx, y, z, 5.4, (a, b, d) -> d > 4.3 ? CALCAIRE : d < 1.5 ? VERT : choix(c, t.sol(), a, y, b)); c.disque(cx, y - 1, z, 5.4, CALCAIRE); c.disque(cx, y - 2, z, 4.4, BRIQUES);
            for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) { for (int h = RUE; h < y; h++) for (int o = 5; o <= 6; o++) for (int q = 5; q <= 6; q++) if (h < y - 1 || o + q < 12) c.bloc(cx + a * o, h, z + b * q, h % 6 == 3 ? CALCAIRE : BRIQUES); c.boite(cx + a * 4, y + 1, z + b * 4, cx + a * 4, y + 3, z + b * 4, ACIER); c.bloc(cx + a * 4, y + 4, z + b * 4, LUEUR); }
        });
    }

    // Une rangée de maisons sous un chemin de toits : deux arches de rue, des fenêtres, une corniche.
    private void rangee(Chantier c, Bati r, int v0, int v1, int demi, int haut) {
        Bati b = r.sur(c);
        for (int v = v0; v <= v1; v++) for (int u = -demi; u <= demi; u++) {
            boolean cote = Math.abs(u) == demi, bout = v == v0 || v == v1;
            for (int e = RUE - b.y; e <= haut; e++) {
                int y = e + b.y - RUE;
                if (y < 19 && !(cote && (v - v0) % 5 == 0)) { if (y == 18) b.bloc(u, e, v, CALCAIRE); continue; }
                if (e == haut) { b.bloc(u, e, v, CALCAIRE); continue; }
                if (!cote && !bout) continue;
                int k = (v - v0) % 5, f = y % 6;
                b.bloc(u, e, v, k == 0 && cote ? CALCAIRE : f == 2 ? CALCAIRE : cote && (k == 2 || k == 3) && f > 2 && f < 6 && e < haut - 1 ? (Chantier.alea(v / 5 * 31 + u, y / 6, b.x + b.z) < .4 ? LUEUR : VITRE) : BRIQUES);
            }
        }
    }

    // Les toits : d'une maison à l'autre, entre les cheminées qui crachent.
    private void toits(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 5; n++) { int[] q = PATES[n]; int k = n * 25; p.piege("Un feu de cheminée", r, 78, 1, (i, t) -> { int a = tour(t, k, 78), b = tour(t, k + 39, 78); geyser(i, -3, -1, q[0] + 2, q[0] + 3, q[2], a, FEU); geyser(i, 0, 3, q[0] + 2, q[0] + 3, q[2], b, FEU); }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int n = 0; n < 5; n++) {
                int[] q = PATES[n];
                rangee(c, r, q[0], q[1], 5, q[2] - 1);
                for (int v = q[0]; v <= q[1]; v++) for (int u = -5; u <= 5; u++) b.bloc(u, q[2], v, Math.abs(u) > 3 ? CALCAIRE : v == q[0] + 2 || v == q[0] + 3 ? u < 0 ? CUIVRE : argile(14) : choix(c, TOIT.sol(), u, n, v));
                for (int g = -1; g <= 1; g += 2) { b.boite(g * 4, q[2] + 1, q[0] + 2, g * 5, q[2] + 5, q[0] + 3, BRIQUES).boite(g * 4, q[2] + 6, q[0] + 2, g * 5, q[2] + 6, q[0] + 3, CALCAIRE).bloc(g * 4, q[2] + 7, q[0] + 2, de(Material.FLOWER_POT)); }
            }
        });
    }

    // Des caisses pendues aux grues se balancent dans l'axe de la planche.
    private void grues(Bati r) {
        droite(r, BOUT, PLAT, 1);
        for (int n = 0; n < 3; n++) {
            int v = 13 + n * 12, periode = 92; double f = n * .3;
            Bati g = new Bati(null, r.wx(0, v), r.y, r.wz(0, v), r.vx, r.vz, r.ux, r.uz);
            p.piege("Une caisse de grue", g, periode, 2, (i, t) -> {
                double a = 1.0 * Math.sin((t / (double) periode + f) * 2 * Math.PI), sn = Math.sin(a), cs = Math.cos(a);
                for (double d = 1; d < 9; d += .5) i.bloc((int) Math.round(sn * d), 14 - (int) Math.round(cs * d), 0, BARREAU);
                int u = (int) Math.round(sn * 11), h = 14 - (int) Math.round(cs * 11);
                i.masse(u - 1, h - 1, -1, u + 1, h + 1, 1, SAPIN).masse(u, h - 1, -1, u, h + 1, 1, NOIR);
                if (Math.abs(a) < .1) i.son(u, 3, 0, Sound.STEP_WOOD, 1, .5f);
            });
        }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { b.boite(-1, 0, v, 1, 0, v, v % 3 == 0 ? CHENE_NOIR : SAPIN); if (v % 2 == 0) b.bloc(-2, 0, v, CLAIE).bloc(2, 0, v, CLAIE); }
            for (int n = 0; n < 3; n++) {
                int v = 13 + n * 12, q = n % 2 == 0 ? -1 : 1;
                b.boite(q * 7, RUE - b.y, v - 1, q * 8, 17, v, ACIER).boite(q * 7, 15, v, -q * 3, 15, v, CUIVRE).boite(q * 12, 15, v, q * 8, 15, v, CUIVRE).boite(q * 11, 12, v - 1, q * 13, 14, v + 1, PAVE).bloc(q * 7, 18, v, LUEUR).boite(q * 7, 19, v, q * 7, 20, v, BARREAU);
                for (int e = RUE - b.y; e < 15; e += 4) b.boite(q * 7, e, v - 1, q * 8, e, v, CUIVRE);
            }
            for (int v : new int[] { 7, 19, 31, 43 }) { b.boite(-2, -1, v, 2, -1, v, NOIR); for (int e = -1; b.y + e >= RUE; e--) b.bloc(0, e, v, NOIR); }
        });
    }

    // Trois ponts qui pivotent sur leur pile au-dessus du canal : il faut les prendre dans l'axe.
    private void tournants(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 3; n++) {
            int v = 12 + n * 13, k = n * 38, sens = n % 2 == 0 ? 1 : -1;
            p.piege("Dans le canal", r, 116, 2, (i, t) -> {
                int q = tour(t, k, 116); double a = q < 62 ? 0 : q < 78 ? (q - 62) / 16.0 * Math.PI / 2 : q < 100 ? Math.PI / 2 : Math.PI / 2 + (q - 100) / 16.0 * Math.PI / 2;
                boolean averti = q > 44 && q < 62 && q / 4 % 2 == 0;
                for (int u = -6; u <= 6; u++) for (int w = -6; w <= 6; w++) { double x = u * Math.cos(a) - sens * w * Math.sin(a), y = sens * u * Math.sin(a) + w * Math.cos(a); if (Math.abs(x) <= 1.5 && Math.abs(y) <= 5.4 && Math.hypot(u, w) > 1.5) i.bloc(u, 0, v + w, averti ? argile(14) : Math.abs(x) > .9 ? CUIVRE : CHENE_NOIR); }
                if (q == 62 || q == 100) i.son(0, 0, v, Sound.PISTON_EXTEND, 1, .5f);
            });
        }
        decor(c -> { Bati b = r.sur(c); for (int n = 0; n < 3; n++) { int v = 12 + n * 13; c.disque(b.wx(0, v), b.y, b.wz(0, v), 1.5, (x, z, d) -> d < .5 ? VERT : ACIER); for (int e = -1; b.y + e > RUE - 4; e--) { int h = e; c.disque(b.wx(0, v), b.y + e, b.wz(0, v), h == -1 ? 1.5 : h < -14 ? 3.4 : 2.4, (x, z, d) -> h % 6 == -2 ? CALCAIRE : BRIQUES); } } });
    }

    // Le grand marché couvert : les vitres du toit craquent sous les pas.
    private void verriere(Bati r) {
        droite(r, BOUT, PLAT, 3);
        int n = 0;
        for (int v = 7; v < 46; v += 3) for (int u = -3; u <= 3; u += 7) { int a = u + 0; p.dalle(r, a, 0, v, a + 2, v + 1, verre(n++ % 2 == 0 ? 3 : 0)); if (n % 4 != 0) p.dalle(r, 1, 0, v, 3, v + 1, verre(n % 2 == 0 ? 3 : 0)); }
        for (int k = 0; k < 6; k++) { int v = 9 + k * 6, u = k % 3 * 2 - 2, r0 = k * 31; p.piege("Une tuile", r, 72, 1, (i, t) -> { int q = tour(t, r0, 72); if (q < 26) { if (q % 6 < 4) i.boite(u - 1, 9, v, u + 1, 9, v + 1, CUIVRE); if (q == 0) i.son(u, 5, v, Sound.STEP_STONE, 1, .6f); } else if (q < 36) { int h = 9 - (q - 25); if (h > -2) i.masse(u - 1, h, v, u + 1, h, v + 1, CUIVRE); if (q == 34) i.son(u, 1, v, Sound.GLASS, 1, .8f); } }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { boolean p1 = v % 3 == 0; for (int q = -1; q <= 1; q += 2) { b.bloc(q * 4, 0, v, VERT).bloc(q * 4, 1, v, v % 6 == 0 ? ACIER : BARREAU); for (int e = 1; e < 8; e++) b.bloc(q * (4 + e), -e, v, v % 6 == 0 ? VERT : verre(e % 3 == 0 ? 3 : 0)); if (v % 6 == 0) for (int e = -8; b.y + e >= RUE; e--) b.bloc(q * 11, e, v, e % 5 == 0 ? CALCAIRE : ACIER); } if (p1) b.bloc(0, 0, v, VERT).boite(-3, 0, v, 3, 0, v, VERT); }
            for (int v = 6; v <= 46; v += 6) for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 4, 10, v, ACIER).boite(q * 4, 10, v, 0, 10, v, ACIER).bloc(q * 4, 11, v, LUEUR);
        });
    }

    // La grande roue de la fête foraine et ses deux petites sœurs : les nacelles balaient le passage.
    private void roues(Bati r) {
        droite(r, BOUT, PLAT, 1);
        B[] l = { laine(14), laine(4), laine(11), laine(5) };
        for (int n = 0; n < 3; n++) {
            int v = new int[] { 10, 24, 38 }[n], ray = n == 1 ? 12 : 8, nb = n == 1 ? 6 : 4, periode = n == 1 ? 180 : 120, sens = n % 2 == 0 ? 1 : -1;
            p.piege("Une nacelle", r, periode, 3, (i, t) -> {
                for (int k = 0; k < nb; k++) {
                    double a = (sens * t / (double) periode + k / (double) nb) * 2 * Math.PI; int u = (int) Math.round(Math.sin(a) * ray), h = ray + 2 - (int) Math.round(Math.cos(a) * ray);
                    for (double d = 1; d < ray - 1; d += .5) i.bloc((int) Math.round(Math.sin(a) * d), ray + 2 - (int) Math.round(Math.cos(a) * d), v, ACIER);
                    i.masse(u - 1, h - 1, v - 1, u + 1, h, v + 1, l[k % 4]).boite(u - 1, h + 1, v, u + 1, h + 1, v, CALCAIRE);
                }
                if (t % 30 == 0) i.son(0, 3, v, Sound.NOTE_PIANO, .8f, 1 + t % 60 / 60f);
            });
        }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 1, 6, 46, 0, false);
            for (int v = 6; v <= 46; v++) b.bloc(-2, 1, v, v % 4 == 0 ? LUEUR : AIR).bloc(2, 1, v, v % 4 == 0 ? LUEUR : AIR);
            for (int n = 0; n < 3; n++) { int v = new int[] { 10, 24, 38 }[n], ray = n == 1 ? 12 : 8; for (int o = -1; o <= 1; o += 2) for (int e = 0; e < ray + 3; e++) for (int q = -1; q <= 1; q += 2) b.bloc(q * (3 + (ray + 2 - e) / 3), e, v + o * 2, e % 4 == 0 ? CUIVRE : VERT); b.boite(-3, ray + 2, v - 2, 3, ray + 2, v - 2, VERT).boite(-3, ray + 2, v + 2, 3, ray + 2, v + 2, VERT).boite(0, ray + 2, v - 2, 0, ray + 2, v + 2, OR); for (int q = -1; q <= 1; q += 2) b.boite(q * (3 + (ray + 2) / 3), RUE - b.y, v - 2, q * (3 + (ray + 2) / 3), 0, v + 2, BRIQUES); }
        });
    }

    // On descend dans la rue par les auvents des boutiques, qui se replient.
    private void auvents(Bati r) {
        p.etape(r, 9, 6, 9, pt(0, 0, 0), pt(0, 0, 5), pt(0, -21, 41), pt(0, -22, 45), pt(0, -22, BOUT)).arche(r.a(0, -22, BOUT), 2, 4);
        for (int k = 0; k < 3; k++) { int k0 = k * 35; int[][] l = java.util.Arrays.stream(AUVENTS).filter(q -> q[3] == k0).toArray(int[][]::new); B b = laine(k == 0 ? 14 : k == 1 ? 4 : 13); p.piege("Dans le canal", r, 105, 1, (i, t) -> { int q = tour(t, k0, 105); if (q < 78) for (int[] a : l) for (int u = a[0]; u < a[0] + 3; u++) i.boite(u, a[2], a[1], u, a[2], a[1] + 2, q > 58 && q / 4 % 2 == 0 ? laine(8) : u == a[0] + 1 ? laine(0) : b); if (q == 78) for (int[] a : l) i.son(a[0], a[2], a[1], Sound.HORSE_ARMOR, .6f, 1.4f); }); }
        Style t = VILLE;
        decor(c -> {
            Bati b = r.sur(c);
            // Un canal au fond : tomber d'un auvent, c'est tomber à l'eau.
            b.boite(-6, -23, 5, 6, -23, 43, EAU).boite(-6, -24, 5, 6, -24, 43, PIERRE).boite(-6, -23, 44, 6, -22, 47, CALCAIRE).boite(-6, -22, 45, 6, -22, 47, BRIQUE);
            // Deux façades de boutiques, de chaque côté.
            for (int q = -1; q <= 1; q += 2) for (int v = 6; v <= 46; v++) for (int e = -23; e <= 3 - v / 9; e++) for (int o = 0; o < 2; o++) { int k = v % 6, f = Math.floorMod(e + 23, 6), u = q * (7 + o); b.bloc(u, e, v, k == 0 ? CALCAIRE : f == 0 ? CALCAIRE : k > 1 && k < 5 && f > 1 && f < 5 ? o == 0 ? VITRE : (v / 6 + (e + 23) / 6) % 3 == 0 ? LUEUR : CHENE_NOIR : (v / 6) % 2 == 0 ? BRIQUES : argile(4)); }
            portail(r.a(0, -22, BOUT).sur(c), t, 2, 4);
            for (int[] a : AUVENTS) { int q = a[0] < -1 ? -1 : 1; for (int u = Math.min(q * 6, a[0] + 1); u <= Math.max(q * 6, a[0] + 1); u++) if (u < a[0] || u > a[0] + 2) b.bloc(u, a[2], a[1] + 1, BARREAU); }
        });
    }

    static final int[][] FARDEAUX = { { -2, 13, 1 }, { -2, 14, 2 }, { -1, 14, 2 }, { 1, 22, 1 }, { 1, 23, 2 }, { 2, 23, 2 }, { -2, 31, 1 }, { -2, 32, 2 }, { -1, 32, 2 }, { 1, 40, 1 }, { 1, 41, 2 }, { 2, 41, 2 } };
    static boolean fardeau(int u, int h, int v) { for (int[] q : FARDEAUX) if (q[0] == u && q[1] == v && h <= q[2]) return true; return false; }

    // Le caniveau : l'écluse lâche son eau, on grimpe sur les ballots.
    private void canal(Bati r) {
        droite(r, BOUT, PLAT, 3);
        p.piege("Emporté par l'écluse", r, 118, 2, (i, t) -> vague(i, -3, 3, 7, 45, t, 72, 112, (u, h, v) -> !fardeau(u, h, v), EAU));
        for (int n = 0; n < 4; n++) { int v = 10 + n * 9, k = n * 22; p.piege("Une vanne", r, 118, 1, (i, t) -> herse(i, 3, 0, v, 5, tour(t, k, 59), BARREAU)); }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 0, false);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 5, v % 9 == 1 ? 6 : 3, v, v % 9 == 1 ? CALCAIRE : BRIQUES).bloc(q * 4, 4, v, v % 9 == 1 ? CALCAIRE : v % 9 == 5 ? LUEUR : MURET);
            for (int n = 0; n < 4; n++) b.boite(-5, 6, 10 + n * 9, 5, 7, 10 + n * 9, CALCAIRE).boite(-3, 6, 10 + n * 9, 3, 6, 10 + n * 9, ACIER);
            for (int[] q : FARDEAUX) b.boite(q[0], 1, q[1], q[0], q[2], q[1], q[2] == 1 ? SAPIN : PAILLE);
        });
    }

    // L'imprimerie : des plateaux se referment, des rouleaux s'abattent.
    private void presses(Bati r) {
        droite(r, BOUT, PLAT, 2);
        for (int n = 0; n < 7; n++) { int v = 8 + n * 5, k = n * 26; if (n % 2 == 0) p.piege("Imprimé", r, 74, 1, (i, t) -> etau(i, 2, v, v + 2, 0, 3, tour(t, k, 74), NOIR, QUARTZ)); else p.piege("Imprimé", r, 58, 1, (i, t) -> presse(i, -2, 2, v, v + 2, 0, 5, 3, tour(t, k, 58), CHARBON, QUARTZ)); }
        decor(c -> {
            sol(c, r, PLAT, 2, 6, 46, 0, false); murs(c, r, PLAT, 2, 6, 46, 8, true); plafond(c, r, PLAT, 2, 6, 46, 8, false);
            Bati b = r.sur(c);
            for (int n = 0; n < 7; n++) { int v = 8 + n * 5; marque(c, r, PLAT, 2, v, v + 2, laine(n % 2 == 0 ? 0 : 8)); for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 5, 3, v + 2, n % 2 == 0 ? NOIR : CHARBON).boite(q * 3, 1, v, q * 3, 3, v + 2, n % 2 == 0 ? QUARTZ : BRIQUES); }
        });
    }

    // La grande avenue : les tramways se croisent.
    private void tramways(Bati r) {
        droite(r, BOUT, PLAT, 3);
        B[] l = { laine(14), laine(13), laine(4), laine(11), laine(1) };
        for (int n = 0; n < 5; n++) { int v = 9 + n * 7, sens = n % 2 == 0 ? 1 : -1, k = n * 29, per = 88 + n % 3 * 8; B b = l[n]; p.piege("Un tramway", r, per, 1, (i, t) -> { int q = tour(t, k, per) * 2 / 3 - 14; convoi(i, -14, 14, 0, v, v + 2, q, 13, sens, b, CALCAIRE, LUEUR); if (tour(t, k, per) == 0) i.son(-sens * 8, 2, v, Sound.NOTE_PLING, 1.4f, 1.5f); }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { int w = (v - 9) % 7; boolean voie = v >= 9 && v < 44 && w < 3; for (int u = -14; u <= 14; u++) { b.bloc(u, 0, v, voie ? w == 1 ? Math.abs(u) < 4 ? argile(14) : PAVE : ACIER : Math.abs(u) < 4 ? choix(c, VILLE.sol(), u, 0, v) : CALCAIRE).bloc(u, -1, v, PAVE); if (voie) b.boite(u, 1, v, u, 4, v, AIR); } if (!voie) for (int q = -1; q <= 1; q += 2) b.bloc(q * 4, 1, v, MURET).boite(q * 11, 1, v, q * 14, 6, v, BRIQUES); else for (int q = -1; q <= 1; q += 2) b.boite(q * 12, 4, v, q * 14, 6, v, BRIQUES).boite(q * 14, 1, v, q * 14, 3, v, CHARBON); }
            for (int v = 13; v < 46; v += 7) for (int q = -1; q <= 1; q += 2) b.boite(q * 5, 1, v, q * 5, 5, v, ACIER).bloc(q * 5, 6, v, LUEUR).boite(q * 5, 5, v, q * 9, 5, v, BARREAU);
        });
    }

    // Les portes à tambour des grands magasins : on tourne avec elles.
    private void tambours(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 4; n++) {
            int v = 11 + n * 9, sens = n % 2 == 0 ? 1 : -1, periode = 96 - n * 8;
            p.piege("Coincé dans la porte", r, periode, 1, (i, t) -> { for (int k = 0; k < 2; k++) { double a = sens * t / (double) periode * 2 * Math.PI + k * Math.PI; java.util.Set<Long> cases = new java.util.HashSet<>(); for (double d = .4; d <= 3.4; d += .3) cases.add(cle((int) Math.round(Math.cos(a) * d), 0, v + (int) Math.round(Math.sin(a) * d))); for (long q : cases) i.masse(x(q), 1, z(q), x(q), 3, z(q), Math.hypot(x(q), z(q) - v) > 2.4 ? CUIVRE : verre(3)); } if (t % 24 == 0) i.son(0, 1, v, Sound.STEP_WOOL, 1, .6f); });
        }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 0, false);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) for (int e = 1; e <= 6; e++) b.bloc(q * 4, e, v, v % 9 == 2 ? BRIQUES : v % 9 == 6 ? CALCAIRE : e == 1 || e > 4 ? BRIQUES : v % 9 == 7 || v % 9 == 5 ? CALCAIRE : e == 3 && v % 2 == 0 ? LUEUR : VITRE);
            for (int n = 0; n < 4; n++) { int v = 11 + n * 9; b.boite(-3, 4, v - 3, 3, 4, v + 3, CALCAIRE).boite(-4, 5, v - 3, 4, 6, v + 3, BRIQUES).boite(0, 1, v, 0, 3, v, OR).bloc(0, 4, v, LUEUR); for (int a = -1; a <= 1; a += 2) for (int o = -1; o <= 1; o += 2) b.boite(a * 3, 1, v + o * 3, a * 3, 3, v + o * 3, CALCAIRE); c.disque(b.wx(0, v), b.y, b.wz(0, v), 3.4, (x, z, d) -> d > 2.5 ? CUIVRE : laine(14)); }
        });
    }

    // La rue en pente de la brasserie : les tonneaux dévalent les marches.
    private void tonneaux(Bati r) {
        Profil h = pente(8, 42, QUAIS - 58);
        droite(r, BOUT, h, 3);
        for (int n = 0; n < 6; n++) { int u = new int[] { -3, 1, -1, 2, -3, 0 }[n], k = n * 19; p.piege("Un tonneau", r, 114, 1, (i, t) -> { int q = tour(t, k, 114) * 2 / 5, v = 44 - q; if (v < 7) return; rouler(i, h, u, Math.min(3, u + 2), v, 1, q, SAPIN, ACIER); if (tour(t, k, 114) % 15 == 0) i.son(u, h.en(v) + 1, v, Sound.STEP_WOOD, 1.2f, .5f); }); }
        decor(c -> {
            sol(c, r, h, 3, 6, 46, 0, true);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) for (int u = -4; u <= 4; u++) for (int e = -1; b.y + h.en(v) + e >= RUE; e--) if (Math.abs(u) > 2 || e > -3) b.bloc(u, h.en(v) + e, v, choix(c, VILLE.mur(), u, e, v));
        });
    }

    // La gare : trois voies, les locomotives les prennent en enfilade.
    private void gare(Bati r) {
        droite(r, BOUT, PLAT, 4);
        Bati g = new Bati(null, r.x, r.y, r.z, r.vx, r.vz, r.ux, r.uz);
        for (int n = 0; n < 3; n++) {
            int w = -4 + n * 3, k = n * 41;
            p.piege("Un train", g, 123, 1, (i, t) -> { int q = tour(t, k, 123); if (q < 24) { if (q % 6 < 3) i.boite(44, 1, w + 1, 44, 2, w + 1, REDSTONE); if (q == 0) i.son(40, 2, w, Sound.GHAST_SCREAM2, .5f, 1.6f); return; } int tete = -44 + (q - 24); for (int d = 0; d < 26; d++) { int v = -(tete - d); if (v < 7 || v > 44 || d % 9 == 8) continue; i.masse(v, 1, w, v, d == 0 ? 2 : 3, w + 2, d == 0 ? LUEUR : d < 8 ? CHARBON : laine(n0(w))); } if (q % 12 == 0) i.son(Math.max(7, Math.min(44, -tete)), 2, w, Sound.MINECART_BASE, 1, .5f); });
        }
        decor(c -> {
            sol(c, r, PLAT, 4, 5, 46, 0, false);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { for (int n = 0; n < 3; n++) { int w = -4 + n * 3; b.bloc(w, 0, v, ACIER).bloc(w + 1, 0, v, v % 2 == 0 ? NOIR : de(Material.GRAVEL)).bloc(w + 2, 0, v, ACIER); } for (int q = -1; q <= 1; q += 2) { b.boite(q * 5, RUE - b.y, v, q * 5, 0, v, v % 6 == 0 ? CALCAIRE : BRIQUES).bloc(q * 5, 1, v, CALCAIRE); if (v % 6 == 0) b.boite(q * 5, 1, v, q * 5, 6, v, ACIER).boite(q * 4, 7, v, q * 4, 7, v, ACIER).boite(q * 3, 8, v, 0, 8, v, ACIER).bloc(q * 5, 5, v, LUEUR); else b.bloc(q * 5, 7, v, verre(3)).bloc(q * 4, 8, v, verre(0)); } }
            b.boite(-5, 9, 44, 5, 9, 44, ACIER);
        });
    }

    private static int n0(int w) { return w == -4 ? 14 : w == -1 ? 13 : 11; }

    // Une maison de ville : façades percées, toit à deux pans, cheminée.
    private void maison(Chantier c, int x, int z, int l, int p, int haut, int teinte) {
        Bati b = new Bati(c, x, RUE, z, 1, 0, 0, 1);
        B m = teinte == 0 ? BRIQUES : argile(teinte);
        for (int u = 0; u < l; u++) for (int v = 0; v < p; v++) {
            boolean cu = u == 0 || u == l - 1, cv = v == 0 || v == p - 1;
            if (!cu && !cv) { b.bloc(u, haut, v, CALCAIRE); continue; }
            int k = cv ? u : v, fin = cv ? l : p;
            for (int e = 0; e <= haut; e++) b.bloc(u, e, v, cu && cv || e % 6 == 0 || e == haut ? CALCAIRE : k % 4 == 2 && k < fin - 1 && e % 6 > 1 && e % 6 < 5 ? Chantier.alea(x + u * 7, e / 6, z + v) < .45 ? LUEUR : VITRE : m);
        }
        b.toit(-1, l, 0, p - 1, haut + 1, Material.BRICK_STAIRS, argile(9), m);
        b.boite(l / 2 - 2, haut, p / 3, l / 2 - 1, haut + l / 2 + 3, p / 3 + 1, BRIQUES);
    }

    private void ville(Chantier c) {
        ile(c, dx, 92, (x, z) -> {
            double m = contour(c, x, z, 90);
            if (m > 1) return null;
            return new int[] { x > 46 && x < 58 && z < -5 && z > -47 ? RUE - 5 : RUE, RUE - 9 - (int) ((1 - m) * 24 * (.6 + c.bruit(x * .07, z * .07) * .8)) };
        }, PAVE, PIERRE, PIERRE);
        for (int x = -90; x <= 90; x++) for (int z = -90; z <= 90; z++) { if (contour(c, x, z, 90) > .97) continue; if (x > 46 && x < 58 && z < -5 && z > -47) for (int y = RUE - 4; y < RUE; y++) c.bloc(x + dx, y, z, EAU); else c.bloc(x + dx, RUE, z, (Math.floorMod(x + 6, 52) < 12 || Math.floorMod(z + 6, 52) < 12) ? choix(c, VILLE.sol(), x, 0, z) : CALCAIRE); }
        int[] murs = { 0, 4, 0, 12, 0, 9, 0, 1 };
        int n = 0;
        // Quatre pâtés de maisons entre les rues, puis la ceinture.
        for (int bx = -1; bx <= 0; bx++) for (int bz = -1; bz <= 0; bz++) for (int a = 0; a < 2; a++) for (int o = 0; o < 2; o++) { int x = bx * 52 + 13 + a * 14, z = bz * 52 + 13 + o * 14; maison(c, x + dx, z, 12, 12, 10 + n * 7 % 9, murs[n % 8]); n++; }
        for (int k = 0; k < 9; k++) for (int q = -1; q <= 1; q += 2) { int t = -66 + k * 15, d = q < 0 ? -80 : 69; if (Math.abs(t + 6) < 76) { maison(c, t + dx, d, 12, 11, 11 + n * 5 % 12, murs[n % 8]); n++; maison(c, d + dx, t, 11, 12, 11 + n * 5 % 12, murs[n % 8]); n++; } }
    }
}
