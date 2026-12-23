package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, après le temple : le marais. Des nénuphars au ras de l'eau, un village sur pilotis, un arbre géant
// qu'on escalade, une gorge et ses chutes, une plage, puis l'autel du serpent.
final class Marais extends Acte {
    static final int MER = 60;
    static final B TRONC = de(Material.LOG, 3), FEUILLE = de(Material.LEAVES, 3 | 4), PEAU = argile(13), OEIL = de(Material.GLOWSTONE), VERT = argile(5), BOIS = de(Material.JUNGLE_FENCE);
    static final Style PILOTIS = new Style(new B[] { JUNGLE, JUNGLE, JUNGLE, ACACIA }, new B[] { JUNGLE, SAPIN, de(Material.LOG, 3 | 12) }, SAPIN, TRONC, BOIS, LUEUR, OR, Material.JUNGLE_WOOD_STAIRS);
    static final Style ROCHE = new Style(new B[] { PAVE, de(Material.MOSSY_COBBLESTONE), PIERRE, de(Material.STONE, 5) }, new B[] { PIERRE, PAVE, de(Material.MOSSY_COBBLESTONE), de(Material.STONE, 5) }, de(Material.MOSSY_COBBLESTONE), de(Material.SMOOTH_BRICK, 1), de(Material.COBBLE_WALL, 1), LUEUR, OR, Material.COBBLESTONE_STAIRS);
    static final Style SOLEIL = new Style(new B[] { GRES_LISSE, GRES, GRES_LISSE, GRES_TAILLE }, new B[] { GRES, GRES_LISSE }, GRES_TAILLE, GRES_LISSE, de(Material.COBBLE_WALL), LUEUR, OR, Material.SANDSTONE_STAIRS);

    static final int[][] NENUPHARS = { { 0, 8 }, { 2, 12 }, { 0, 16 }, { -2, 20 }, { -1, 25 }, { 2, 29 }, { 1, 33 }, { -1, 37 }, { 0, 42 } };
    static final int TOURS = 24;
    // Les branches en colimaçon autour du grand arbre.
    static int[] branche(int k) { double a = Math.toRadians(45 + k * 28.125); return new int[] { (int) Math.round(Math.cos(a) * 7.4), k * 21 / TOURS, (int) Math.round(Math.sin(a) * 7.4) }; }

    static final int[][] CIMES_A = { { -1, 11, 0, 12, 0 }, { -2, 26, -1, 27, 0 }, { 0, 36, 1, 37, 0 } }, CIMES_B = { { 1, 14, 2, 15, 45 }, { 0, 22, 1, 23, 45 }, { -1, 33, 0, 34, 45 } }, CIMES_FIXES = { { 0, 8 }, { 1, 18 }, { -2, 30 }, { 1, 41 } };
    static final int[][] NOIX = { { -2, 9 }, { 2, 11 }, { 0, 14 }, { -3, 17 }, { 3, 18 }, { 0, 20 }, { -2, 24 }, { 2, 25 }, { 0, 28 }, { 3, 31 }, { -3, 32 }, { 0, 34 }, { -2, 38 }, { 2, 39 }, { 0, 42 } };
    static final int[][] SERPENT = serpent();
    private static int[][] serpent() {
        java.util.List<int[]> l = new java.util.ArrayList<>();
        for (int n = 0; n < 5; n++) {
            int v = 23 + n * 5;
            for (int k = 0; k <= 12; k++) l.add(new int[] { n % 2 == 0 ? k - 6 : 6 - k, v });
            if (n < 4) for (int k = 1; k < 5; k++) l.add(new int[] { n % 2 == 0 ? 6 : -6, v + k });
        }
        // Il rentre sous terre et ressort au début.
        for (int v = 43; v >= 23; v--) l.add(new int[] { 8, v });
        for (int u = 7; u > -7; u--) l.add(new int[] { u, 21 });
        return l.toArray(new int[0][]);
    }

    Marais(Piste p, int dx) {
        super(p, dx);
        fond = MER - 4;
        decor(this::terrain);
        s = PILOTIS;
        for (int[] q : new int[][] { { -52, 61, -52 }, { 0, 61, -52 }, { 52, 66, -52 }, { 52, 66, 0 }, { -52, 87, 0 } }) place(q[0], q[1], q[2], 5);
        s = ROCHE;
        for (int[] q : new int[][] { { -52, 73, 52 }, { 0, 73, 52 } }) place(q[0], q[1], q[2], 5);
        s = SOLEIL;
        place(52, 73, 52, 5);
        fond = 76; place(52, 83, 0, 5); place(52, 83, -52, 6); fond = MER - 4;

        crocodiles(r(-52, 61, -52, 0));
        totems(r(0, 61, -52, 0));
        troncs(r(52, 66, -52, 1));
        village(r(52, 66, 0, 2));
        arbre();
        cimes(r(0, 87, 0, 2));
        chutes(r(-52, 87, 0, 1));
        grotte(r(-52, 73, 52, 0));
        plage(r(0, 73, 52, 0));
        autel(r(52, 73, 52, 3));
        moulins(r(52, 83, 0, 3));
    }

    private void crocodiles(Bati r) {
        s = PILOTIS;
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 4; n++) {
            int[] q = NENUPHARS[new int[] { 1, 3, 5, 7 }[n]]; int k = n * 22, sens = n % 2 == 0 ? 1 : -1;
            p.piege("Un crocodile", r, 76, 1, (i, t) -> gueule(i, sens * 8, q[0] - sens * 2, 0, q[1], tour(t, k, 76), PEAU, OEIL));
        }
        decor(c -> {
            Bati b = r.sur(c);
            for (int[] q : NENUPHARS) for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) b.bloc(q[0] + u, 0, q[1] + v, u == 0 && v == 0 ? laine(6) : Math.abs(u) + Math.abs(v) == 2 ? VERT : laine(5)).bloc(q[0] + u, -1, q[1] + v, laine(13));
            b.boite(-2, 0, 44, 2, 0, 47, JUNGLE);
            for (int k = 0; k < 16; k++) { int u = (k % 2 == 0 ? 1 : -1) * (10 + k % 3), v = 6 + k * 5 / 2; if (Math.abs(v - 12) > 2 && Math.abs(v - 20) > 2 && Math.abs(v - 29) > 2 && Math.abs(v - 37) > 2) for (int h = 0; h < 3 + k % 3; h++) b.bloc(u, h, v, de(Material.LEAVES, 4)); }
        });
    }

    private void totems(Bati r) {
        Profil h = pente(8, 40, 5);
        droite(r, BOUT, h, 2);
        for (int n = 0; n < 7; n++) {
            int v = 8 + n * 5, k = n * 25; Bati f = n % 2 == 0 ? r : r.miroir();
            p.piege("Un totem cracheur de feu", f, 72, 2, (i, t) -> souffle(i, -2, 2, h.en(v), v, tour(t, k, 72), 28));
        }
        decor(c -> {
            sol(c, r, h, 2, 6, 46, 10, true);
            B[] t = { argile(14), argile(4), argile(3), argile(1), argile(5) };
            for (int n = 0; n < 7; n++) for (int q = -1; q <= 1; q += 2) {
                int v = 8 + n * 5, y = h.en(v); boolean feu = q < 0 == (n % 2 == 0);
                Bati b = r.sur(c).a(q * 4, y, v);
                for (int e = -3; e <= 6; e++) b.boite(0, e, 0, 0, e, 1, t[Math.floorMod(e / 2 + n, 5)]);
                b.boite(-q, 1, 0, -q, 2, 1, feu ? AIR : argile(12)).boite(0, 1, 0, 0, 2, 1, feu ? NETHER : argile(12)).bloc(-q, 4, 0, OR).bloc(-q, 4, 1, OR).boite(0, 7, 0, 0, 7, 1, OR).boite(0, 5, -1, 0, 5, 2, t[n % 5]).boite(0, 6, -2, 0, 6, 3, t[(n + 2) % 5]);
                for (int e = -4; b.y + e > MER - 4; e--) b.boite(0, e, 0, 0, e, 1, TRONC);
            }
            for (int n = 0; n < 7; n++) marque(c, r, h, 2, 8 + n * 5, 9 + n * 5, argile(12));
        });
    }

    private void troncs(Bati r) {
        droite(r, BOUT, PLAT, 1);
        for (int n = 0; n < 6; n++) {
            int v = 10 + n * 6; double f = new double[] { 0, .36, .12, .5, .24, .62 }[n];
            p.piege("Un tronc suspendu", r.a(0, 0, v), 66, 2, (i, t) -> {
                balancier(i, 12, 9.6, 1.0, t / 66.0 + f, 2, de(Material.LEAVES, 3 | 4), TRONC, JUNGLE);
                if ((t / 66.0 + f) * 2 % 1 < 2 / 33.0) i.son(0, 3, 0, Sound.BAT_TAKEOFF, .4f, .5f);
            });
        }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { b.boite(-1, 0, v, 1, 0, v, v % 3 == 0 ? SAPIN : JUNGLE).boite(-2, 0, v, -2, 1, v, BOIS).boite(2, 0, v, 2, 1, v, BOIS).bloc(-2, 2, v, BOIS).bloc(2, 2, v, BOIS); }
            for (int n = 0; n < 6; n++) {
                int v = 10 + n * 6;
                b.boite(-1, 0, v - 1, 1, 0, v + 1, argile(14));
                for (int q = -11; q <= 11; q += 22) { for (int e = MER - 4 - b.y; e <= 13; e++) b.bloc(q, e, v, TRONC); b.boite(q - 1, 14, v - 1, q + 1, 14, v + 1, FEUILLE); }
                b.boite(-11, 13, v, 11, 13, v, de(Material.LOG, b.ux != 0 ? 3 | 4 : 3 | 8));
            }
        });
    }

    private void village(Bati r) {
        droite(r, 41, PLAT, 4);
        for (int n = 0; n < 7; n++) for (int k = 0; k < 3; k++) {
            int u = -4 + k * 3, v = 8 + n * 5 - n / 6, f = (k * (n % 2 == 0 ? 1 : 2) + n) % 3 * 28;
            p.piege("Une trappe", r, 84, 3, (i, t) -> trappe(i, u, v, u + 2, v + 3, 0, tour(t, f, 84), 20, 48, argile(1)));
        }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 4, 6, 41, 0, true);
            for (int v = 6; v <= 41; v++) for (int q = -5; q <= 5; q += 10) if ((v - 6) % 6 == 3) for (int e = -2; b.y + e > MER - 4; e--) b.bloc(q, e, v, TRONC);
            for (int n = 0; n < 7; n++) for (int k = 0; k < 3; k++) { int u = -4 + k * 3, v = 8 + n * 5 - n / 6; b.boite(u, 0, v, u + 2, 0, v + 3, (n + k) % 2 == 0 ? JUNGLE : ACACIA).boite(u, -1, v, u + 2, -1, v + 3, AIR); }
            // Des maisons des deux côtés.
            for (int n = 0; n < 3; n++) for (int q = -1; q <= 1; q += 2) hutte(c, r.wx(q * 12, 11 + n * 12), r.y, r.wz(q * 12, 11 + n * 12), 3 + (n + q + 1) % 2);
        });
    }

    private void hutte(Chantier c, int x, int y, int z, int l) {
        for (int a = -l; a <= l; a++) for (int b = -l; b <= l; b++) {
            boolean coin = Math.abs(a) == l && Math.abs(b) == l, mur = Math.abs(a) == l || Math.abs(b) == l;
            c.bloc(x + a, y, z + b, SAPIN);
            if (coin) for (int h = MER - 4; h <= y + 4; h++) c.bloc(x + a, h, z + b, TRONC);
            else if (mur) for (int h = 1; h <= 3; h++) c.bloc(x + a, y + h, z + b, h == 2 && (a == 0 || b == 0) ? LUEUR : JUNGLE);
        }
        for (int k = 0; k <= l + 1; k++) { int m = l + 1 - k; for (int a = -m; a <= m; a++) for (int b = -m; b <= m; b++) if (Math.max(Math.abs(a), Math.abs(b)) >= m - 1) c.bloc(x + a, y + 4 + k, z + b, k % 3 == 2 ? argile(12) : PAILLE); }
    }

    private void arbre() {
        s = PILOTIS;
        Bati r = r(8, 66, 0, 1);
        int[][] ch = new int[TOURS + 3][];
        ch[0] = pt(0, 0, 0);
        // Repère de l'étape : v vers le sud, u vers l'ouest.
        for (int k = 0; k <= TOURS; k++) { int[] q = branche(k); ch[k + 1] = pt(8 - q[0], q[1], q[2]); }
        ch[TOURS + 2] = pt(4, 21, 0);
        p.etape(r, 5, 5, 9, ch).arche(r(4, 87, 0, 2), 1, 3);
        for (int n = 0; n < 6; n++) {
            int[] q = branche(3 + n * 4); int k = n * 17;
            p.piege("Une noix géante", r(q[0], 66 + q[1], q[2], 1), 60, 1, (i, t) -> presse(i, -1, 1, -1, 1, 0, 6, 2, tour(t, k, 60), argile(12), de(Material.PUMPKIN)));
        }
        decor(c -> {
            Bati b = new Bati(c, dx, 66, 0, 1, 0, 0, 1);
            c.disque(dx, 66, 0, 11, (x, z, d) -> d > 10 ? SAPIN : JUNGLE);
            for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4 + .3; int x = (int) Math.round(Math.cos(a) * 9.5), z = (int) Math.round(Math.sin(a) * 9.5); for (int y = MER - 4; y < 66; y++) c.bloc(x + dx, y, z, TRONC); if (Math.abs(z) > 3) c.bloc(x + dx, 67, z, LUEUR); }
            for (int y = MER - 5; y <= 86; y++) { double q = 4.2 + Math.max(0, 66 - y) * .35; int h = y; c.disque(dx, y, 0, q, (x, z, d) -> d > q - 1.5 ? c.alea(x * 7 + h / 3, z) < .15 ? de(Material.LOG, 3 | 12) : TRONC : h > 80 ? JUNGLE : null); }
            c.disque(dx, 87, 0, 6, (x, z, d) -> d > 5 ? SAPIN : JUNGLE);
            for (int k = 0; k <= TOURS; k++) {
                int[] q = branche(k); boolean noix = k % 4 == 3 && k < 24;
                b.boite(q[0] - 1, q[1], q[2] - 1, q[0] + (noix ? 1 : 0), q[1], q[2] + (noix ? 1 : 0), noix ? argile(14) : JUNGLE).bloc(q[0], q[1] - 1, q[2], TRONC);
                double d = Math.hypot(q[0], q[2]);
                for (double e = 4; e < d; e += .7) b.bloc((int) Math.round(q[0] / d * e), q[1] - 1, (int) Math.round(q[2] / d * e), TRONC);
            }
            // La couronne, au-dessus de la place.
            for (int k = 0; k < 5; k++) { double a = k * Math.PI * .4 + .6; int x = (int) Math.round(Math.cos(a) * 5), z = (int) Math.round(Math.sin(a) * 5); for (int y = 88; y < 98; y++) c.bloc(dx + x * (90 + y - 88) / 90, y, z, TRONC); c.boule(dx + x * 2, 99, z * 2, 7, 3.6, 7, FEUILLE, .25); }
            c.boule(dx, 102, 0, 9, 4, 9, FEUILLE, .2);
            portail(r(4, 87, 0, 2).sur(c), PILOTIS, 1, 3);
            portail(r(11, 66, 0, 2).sur(c), PILOTIS, 2, 4);
        });
    }

    private void cimes(Bati r) {
        droite(r, BOUT, PLAT, 0);
        p.piege("Dans le vide", r, 90, 2, (i, t) -> {
            pierres(i, CIMES_A, 0, 90, 66, t, laine(5), laine(0)); pierres(i, CIMES_B, 0, 90, 66, t, laine(4), laine(0));
            if (t % 45 == 0) i.son(0, 1, 22, Sound.NOTE_PIANO, 1.5f, t == 0 ? 1 : 1.4f);
        });
        // Un toucan coupe la route au milieu.
        p.piege("Un toucan", r, 64, 1, (i, t) -> coucou(i, -7, 2, 0, 18, tour(t, 10, 64), CHARBON, argile(1), LUEUR));
        decor(c -> {
            Bati b = r.sur(c);
            for (int[] q : CIMES_FIXES) { b.boite(q[0] - 1, 0, q[1] - 1, q[0] + 1, 0, q[1] + 1, JUNGLE); for (int e = -1; e > -7; e--) b.bloc(q[0], e, q[1], TRONC); c.boule(b.wx(q[0], q[1]), b.y - 8, b.wz(q[0], q[1]), 4, 2.5, 4, FEUILLE, .3); for (int e = -9; b.y + e > MER - 4; e--) b.bloc(q[0], e, q[1], TRONC); }
            b.boite(-1, 0, 44, 1, 0, 47, JUNGLE);
            for (int n = 0; n < 8; n++) { int u = (n % 2 == 0 ? 1 : -1) * (9 + n % 3), v = 8 + n * 5; for (int e = MER - 4 - b.y; e < 3; e++) b.bloc(u, e, v, TRONC); c.boule(b.wx(u, v), b.y + 4, b.wz(u, v), 5, 3, 5, FEUILLE, .3); }
            for (int[][] l : new int[][][] { CIMES_A, CIMES_B }) for (int[] q : l) b.boite(q[0], -4, q[1], q[2], -4, q[3], l == CIMES_A ? laine(5) : laine(4)).bloc(q[0], -5, q[1], TRONC);
        });
    }

    private void chutes(Bati r) {
        s = ROCHE;
        Profil h = pente(8, 42, -14);
        droite(r, BOUT, h, 2);
        for (int n = 0; n < 6; n++) { int v = 10 + n * 6, k = n * 23; p.piege("Emporté par la chute", r, 66, 1, (i, t) -> rideau(i, -2, 2, v, v + 1, Math.max(h.en(v), h.en(v + 1)), h.en(v) + 8, tour(t, k, 66), 26, EAU)); }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, h, 2, 6, 46, 12, false);
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) {
                int haut = 9 + (int) (c.bruit(v * .3, q * 5) * 6);
                for (int l = 3; l <= 5; l++) for (int e = -4; e <= haut - l; e++) b.bloc(q * l, h.en(v) + e, v, choix(c, s2(), v, e, l));
                for (int e = -5; b.y + h.en(v) + e > MER - 5; e--) b.bloc(q * 4, h.en(v) + e, v, choix(c, s2(), v, e, q));
                if (v % 7 == 3) b.bloc(q * 3, h.en(v) + 3, v, LUEUR);
            }
            for (int n = 0; n < 6; n++) { int v = 10 + n * 6, y = h.en(v) + 9; b.boite(-5, y, v - 1, 5, y, v + 2, PAVE).boite(-2, y + 1, v, 2, y + 1, v + 1, de(Material.MOSSY_COBBLESTONE)).boite(-5, y + 1, v - 1, -5, y + 1, v + 2, FEUILLE).boite(5, y + 1, v - 1, 5, y + 1, v + 2, FEUILLE); marque(c, r, h, 2, v, v + 1, argile(3)); }
        });
    }

    private static B[] s2() { return ROCHE.mur(); }

    private void grotte(Bati r) {
        droite(r, BOUT, PLAT, 4);
        for (int n = 0; n < 5; n++) for (int k = 0; k < 3; k++) {
            int u = -4 + k * 3, v = 11 + n * 7, f = (n % 2 == 0 ? k : 2 - k) * 32 + n * 20;
            p.piege("Muré", r, 96, 4, (i, t) -> { int q = tour(t, f, 96); if (q >= 36) battant(i, u, u + 2, v, 0, 5, q >= 88 ? de(Material.MOSSY_COBBLESTONE) : de(Material.SMOOTH_BRICK, 3)); if (q == 36) i.son(u + 1, 1, v, Sound.PISTON_EXTEND, .6f, .5f); });
        }
        for (int n = 0; n < 4; n++) for (int k = 0; k < 2; k++) { int v = 14 + n * 7, u = k == 0 ? -4 : 0, f = (n + k) % 2 * 34; p.piege("Des piques", r, 68, 2, (i, t) -> pique(i, PLAT, u, u + 4, v, v, tour(t, f, 68), BARREAU)); }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 4, 6, 46, 14, false);
            for (int v = 6; v <= 46; v++) for (int u = -8; u <= 8; u++) {
                double d = Math.hypot(u / 6.0, 1) ; int haut = 6 + (int) (c.bruit(v * .25, u * .25) * 3), a = Math.abs(u);
                if (a > 4) for (int e = -4 + (a - 5); e <= haut + 3 - (a - 5) * 2; e++) b.bloc(u, e, v, choix(c, s2(), v, e, u)); else b.boite(u, haut, v, u, haut + 3, v, choix(c, s2(), v, u, 3));
                if (a <= 4 && (v + u * 3) % 11 == 0 && v % 7 != 4) b.bloc(u, haut - 1, v, v % 2 == 0 ? LUEUR : de(Material.MOSSY_COBBLESTONE));
            }
            for (int n = 0; n < 5; n++) { int v = 11 + n * 7; b.boite(-4, 6, v, 4, 6, v, de(Material.SMOOTH_BRICK, 1)).boite(-4, 0, v, 4, 0, v, argile(7)); if (n < 4) b.boite(-4, 0, v + 3, 4, 0, v + 3, argile(14)); for (int u : new int[] { -5, 5 }) b.boite(u, 1, v, u, 5, v, TRONC); }
        });
    }

    private void plage(Bati r) {
        s = SOLEIL;
        droite(r, BOUT, PLAT, 4);
        for (int n = 0; n < NOIX.length; n++) {
            int[] q = NOIX[n]; int k = n * 37 % 84, cote = q[0] < 0 || q[0] == 0 && n % 2 == 0 ? -12 : 12;
            p.piege("Une noix de coco", r, 84, 1, (i, t) -> tir(i, cote, 12, q[1] - 3, q[0], q[1], 0, 4, tour(t, k, 84), 32, argile(12)));
        }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 5; v <= 47; v++) for (int u = -9; u <= 9; u++) { double bruit = c.bruit(v * .2, u * .2) * 3; int a = Math.abs(u); if (a > 7 + bruit * .8) continue; for (int e = -6 + a / 2; e <= (a > 5 ? -1 : 0); e++) b.bloc(u, e, v, e > -3 ? SABLE_DUR : GRES); if (a == 5) b.bloc(u, 1, v, v % 5 == 0 ? TRONC : BOIS).bloc(u, 2, v, v % 5 == 0 ? LUEUR : BOIS); }
            for (int n = 0; n < 4; n++) for (int q = -1; q <= 1; q += 2) { int v = 8 + n * 10 + (q > 0 ? 4 : 0); for (int e = MER - 4 - b.y; e < 0; e++) b.bloc(q * 11, e, v, GRES); b.boite(q * 10, -1, v - 1, q * 12, 0, v + 1, SABLE_DUR); c.palmier(b.wx(q * 11, v), b.y + 1, b.wz(q * 11, v), 11, n); }
            for (int v = 10; v < 46; v += 12) for (int e = -5; b.y + e > MER - 5; e--) b.boite(-3, e, v, 3, e, v + 2, GRES);
        });
    }

    static final B SABLE_DUR = de(Material.SANDSTONE, 2);

    private void autel(Bati r) {
        Profil h = pente(7, 18, 10);
        droite(r, BOUT, h, 0);
        p.bord(r, 2, 7, 18).bord(r, 6, 21, 44);
        for (int n = 0; n < 2; n++) {
            int k = n * SERPENT.length / 2;
            p.piege("Le serpent", r, SERPENT.length * 3, 3, (i, t) -> { serpentVisible(i, t / 3 + k); if (t % 24 == 0) i.son(0, 12, 32, Sound.SILVERFISH_IDLE, .5f, .5f); });
        }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, h, 2, 6, 19, 0, true);
            for (int v = 6; v <= 19; v++) for (int e = h.en(v) - 2; e > -4; e--) b.boite(-3, e, v, 3, e, v, choix(c, s3(), v, e, 1));
            for (int v = 20; v <= 46; v++) for (int u = -9; u <= 9; u++) {
                int a = Math.abs(u); boolean lit = lit(u, v);
                b.bloc(u, 10, v, a == 9 || v == 20 || v == 46 ? GRES_TAILLE : a > 6 ? GRES_LISSE : lit ? argile(13) : choix(c, SOLEIL.sol(), u, 0, v)).bloc(u, 9, v, GRES);
                for (int e = 8; e > 8 - Math.max(1, 7 - Math.max(0, a - 3)); e--) b.bloc(u, e, v, choix(c, s3(), u, e, v));
                if (a == 7) b.bloc(u, 11, v, v % 5 == 3 ? GRES_TAILLE : de(Material.COBBLE_WALL)).bloc(u, 12, v, v % 5 == 3 ? OR : de(Material.IRON_FENCE));
            }
            for (int v = 23; v <= 43; v += 10) for (int q = -1; q <= 1; q += 2) { b.colonne(q * 8, v, 11, 18, GRES_LISSE, Material.SANDSTONE_STAIRS); b.bloc(q * 8, 19, v, LUEUR); }
            for (int v = 26; v < 46; v += 14) for (int e = 2; b.y + e > MER - 5; e--) b.boite(-2, e, v, 2, e, v + 1, GRES);
        });
    }

    private static B[] s3() { return SOLEIL.mur(); }

    private static boolean lit(int u, int v) { for (int[] q : SERPENT) if (q[0] == u && q[1] == v) return true; return false; }

    // Hors de l'autel, il est sous terre.
    private static void serpentVisible(Image i, int k) {
        for (int n = 0; n < 26; n++) {
            int[] q = SERPENT[Math.floorMod(k - n, SERPENT.length)];
            if (Math.abs(q[0]) > 6 || q[1] < 23) continue;
            i.masse(q[0], 11, q[1], q[0], n < 3 ? 12 : 11, q[1], n < 3 ? argile(5) : n % 4 == 0 ? argile(4) : argile(13));
            if (n == 1) i.bloc(q[0], 12, q[1], REDSTONE);
        }
    }

    private void moulins(Bati r) {
        s = PILOTIS;
        droite(r, BOUT, PLAT, 0);
        for (int n = 0; n < 4; n++) {
            int v = 10 + n * 10, sens = n % 2 == 0 ? 1 : -1; double a0 = n * .8;
            p.piege("Un totem tournant", r, 80, 2, (i, t) -> { for (int k = 0; k < 2; k++) barre(i, 0, 1, v, 1, 5, a0 + sens * (t / 80.0 * 2 * Math.PI) + k * Math.PI, de(Material.LOG, 3)); if (t % 40 == 0) i.son(0, 2, v, Sound.STEP_WOOD, 1, .5f); });
        }
        decor(c -> {
            Bati b = r.sur(c);
            B[] t = { argile(4), argile(14), argile(3), argile(1) };
            for (int n = 0; n < 4; n++) {
                int v = 10 + n * 10;
                b.disque(0, 0, v, 0, 4.4, JUNGLE).disque(0, 0, v, 3.6, 4.4, SAPIN).disque(0, -1, v, 0, 3, SAPIN).disque(0, 0, v, 0, 1, argile(14)).disque(0, -2, v, 0, 1.5, TRONC);
                for (int e = 1; e <= 6; e++) b.bloc(0, e, v, t[(e / 2 + n) % 4]);
                b.boite(-1, 5, v, 1, 5, v, OR).bloc(0, 7, v, LUEUR);
                for (int e = -3; e > -8; e--) b.bloc(0, e, v, FEUILLE);
            }
            b.boite(-2, 0, 46, 2, 0, 47, SAPIN);
        });
    }

    // Un marais entre des berges boisées.
    private void terrain(Chantier c) {
        ile(c, dx, 92, (x, z) -> {
            double m = contour(c, x, z, 88);
            if (m > 1) return null;
            int bas = MER - 8 - (int) ((1 - m) * 22 * (.6 + c.bruit(x * .07, z * .07) * .8));
            int haut = m > .78 ? MER + 1 + (int) ((m - .78) * 30 * c.relief(x * .07, z * .07)) : c.bruit(x * .11 + 30, z * .11) > .72 && z > -36 ? MER : MER - 3;
            return new int[] { haut, bas };
        }, HERBE, TERRE, PIERRE);
        for (int x = -92; x <= 92; x++) for (int z = -92; z <= 92; z++) {
            if (contour(c, x, z, 88) > 1) continue;
            for (int y = MER - 2; y <= MER; y++) if (c.vide(x + dx, y, z)) c.bloc(x + dx, y, z, EAU);
            if (c.id(x + dx, MER, z) == EAU.id() && c.alea(x, z + 9) < .04 && z > -42) c.bloc(x + dx, MER + 1, z, Material.WATER_LILY);
        }
        // La jungle des berges.
        for (int k = 0; k < 70; k++) {
            double a = k * 2.39996, q = 72 + k % 5 * 3; int x = (int) Math.round(Math.cos(a) * q * 1.08), z = (int) Math.round(Math.sin(a) * q * 1.08);
            for (int y = MER + 12; y >= MER; y--) if (c.id(x + dx, y, z) == HERBE.id()) { c.chene(x + dx, y + 1, z, 6 + k % 6, Material.LOG, 3, Material.LEAVES, 3); break; }
        }
        for (int[] q : new int[][] { { -26, 27 }, { 27, 29 }, { -27, -26 }, { 27, -27 } }) hutte(c, q[0] + dx, MER + 5, q[1], 4);
    }
}
