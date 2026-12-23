package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, sous les cimes : les mines. Un gouffre à ciel ouvert dans la montagne, ses rails, ses échelles, ses
// cristaux ; on se jette dans le puits du milieu et on remonte par la galerie du rocher.
final class Mines extends Acte {
    static final int FOND = 52;
    static final B BOIS = de(Material.LOG, 1), CLAIE = de(Material.SPRUCE_FENCE), VIVE = de(Material.ICE), ANDESITE = de(Material.STONE, 5);
    static final Style MINE = new Style(new B[] { PAVE, ANDESITE, PIERRE, de(Material.STONE, 6) }, new B[] { PIERRE, PIERRE, ANDESITE, PIERRE, PAVE, PIERRE, de(Material.COAL_ORE), de(Material.IRON_ORE), PIERRE, ANDESITE, PIERRE, de(Material.GOLD_ORE) }, SAPIN, BOIS, CLAIE, LUEUR, de(Material.DIAMOND_BLOCK), Material.COBBLESTONE_STAIRS);
    static final Style GEL = new Style(new B[] { GLACE }, new B[] { NEIGE, GLACE, NEIGE, PIERRE }, NEIGE, BOIS, CLAIE, LUEUR, de(Material.DIAMOND_BLOCK), Material.SMOOTH_STAIRS);
    static final int[] VOIES = { 10, 19, 28, 37 }, PAROIS = { 13, 25, 37 };
    static final int[][] CRISTAUX = { { 0, 8, 1, 9, 0 }, { 2, 11, 3, 12, 40 }, { 0, 15, 1, 16, 80 }, { -2, 18, -1, 19, 0 }, { -3, 21, -2, 22, 40 }, { 0, 31, 1, 32, 80 }, { 2, 34, 3, 35, 0 }, { 0, 37, 1, 38, 40 }, { -2, 40, -1, 41, 80 } };

    static int echelles(int v) { return v < 13 ? 0 : v < 25 ? 6 : v < 37 ? 12 : 18; }

    Mines(Piste p, int dx) {
        super(p, dx);
        fond = FOND - 3;
        decor(this::terrain);
        s = MINE;
        for (int[] q : new int[][] { { -52, 84, -52 }, { 0, 74, -52 }, { 52, 74, -52 }, { 52, 74, 0 }, { 52, 92, 52 }, { 0, 92, 52 }, { -52, 80, 52 }, { -52, 80, 0 }, { 40, 55, 0 } }) place(q[0], q[1], q[2], q[1] == 55 ? 4 : 5);
        glissade(r(-52, 84, -52, 0));
        trains(r(0, 74, -52, 0));
        foreuses(r(52, 74, -52, 1));
        eboulis(r(52, 74, 0, 1));
        pioches(r(52, 92, 52, 2));
        wagonnets(r(0, 92, 52, 2));
        cristaux(r(-52, 80, 52, 3));
        forge(r(-52, 80, 0, 0));
        puits();
        effondrement(r(-1, 55, 0, 0));
        rocher(r(40, 55, 0, 3));
    }

    private void glissade(Bati r) {
        s = GEL;
        Profil h = pente(8, 42, -10);
        droite(r, BOUT, h, 2);
        for (int n = 0; n < 7; n++) { int v = 10 + n * 5, k = n * 17; p.piege("Des pics de glace", r, 64, 2, (i, t) -> { pique(i, h, -2, 0, v, v, tour(t, k, 64), VIVE); pique(i, h, 0, 2, v + 1, v + 1, tour(t, k + 32, 64), VIVE); }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) for (int u = -4; u <= 4; u++) { int a = Math.abs(u), n = h.en(v); for (int e = -3; e <= (a < 3 ? 0 : a == 3 ? 2 : 4); e++) b.bloc(u, n + e, v, a < 3 && e == 0 ? GLACE : choix(c, GEL.mur(), v, e, u)); if (a == 3 && v % 8 == 4) b.bloc(u, n + 2, v, LUEUR); }
            for (int n = 0; n < 7; n++) { int v = 10 + n * 5; b.boite(-2, h.en(v), v, 0, h.en(v), v, argile(3)).boite(0, h.en(v + 1), v + 1, 2, h.en(v + 1), v + 1, argile(3)); }
            for (int v = 12; v < 46; v += 12) pilier(b, v, h.en(v) - 4, 2);
        });
        s = MINE;
    }

    private void trains(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 4; n++) {
            int v = VOIES[n], sens = n % 2 == 0 ? 1 : -1, k = n * 37;
            p.piege("Un train de minerai", r, 104, 2, (i, t) -> { int q = tour(t, k, 104) / 2 - 10; convoi(i, -10, 10, 0, v, v + 2, q, 20, sens, n(sens), ACIER, LUEUR); if (q == -10) i.son(-sens * 9, 2, v, Sound.MINECART_BASE, 1.2f, .7f); });
        }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 3, 6, 46, 0, true);
            for (int v : VOIES) {
                b.boite(-13, 0, v - 1, 13, 0, v + 3, de(Material.GRAVEL)).boite(-13, -1, v - 1, 13, -2, v + 3, PAVE).boite(-4, 1, v, 4, 2, v + 2, AIR);
                for (int u = -13; u <= 13; u++) if (Math.abs(u) > 3) b.bloc(u, 0, v, u % 2 == 0 ? SAPIN : ACIER).bloc(u, 0, v + 2, u % 2 == 0 ? SAPIN : ACIER); else b.boite(u, 0, v, u, 0, v + 2, argile(u % 2 == 0 ? 14 : 15));
                for (int q = -1; q <= 1; q += 2) { b.boite(q * 11, 1, v - 1, q * 15, 5, v + 3, PIERRE).boite(q * 11, 1, v, q * 14, 3, v + 2, CHARBON).boite(q * 10, 1, v - 1, q * 10, 4, v - 1, BOIS).boite(q * 10, 1, v + 3, q * 10, 4, v + 3, BOIS).boite(q * 10, 4, v - 1, q * 10, 4, v + 3, BOIS).bloc(q * 10, 5, v + 1, LUEUR); for (int e = -3; b.y + e > FOND - 2; e--) b.bloc(q * 8, e, v + 1, BOIS).bloc(q * 13, e, v + 1, choix(c, MINE.mur(), v, e, q)); }
            }
            for (int v : new int[] { 7, 24, 42 }) pilier(b, v, -2, 3);
        });
    }

    private static B n(int sens) { return sens > 0 ? de(Material.GOLD_ORE) : de(Material.DIAMOND_ORE); }

    private void foreuses(Bati r) {
        droite(r, BOUT, PLAT, 2);
        for (int n = 0; n < 6; n++) { int v = 9 + n * 6, sens = n % 2 == 0 ? 1 : -1; double a = n * .55; p.piege("Une foreuse", r, 105, 3, (i, t) -> { helice(i, 0, v, 4, 5.2, a + sens * t / 105.0 * 2 * Math.PI, 3, ACIER, de(Material.DIAMOND_BLOCK)); if (t % 15 == 0) i.son(0, 4, v, Sound.MINECART_INSIDE, .5f, 1.8f); }); }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 2, 6, 46, 12, false);
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) { boolean trou = v % 6 == 3; for (int e = trou ? 0 : 1; e <= 8; e++) b.bloc(q * 3, e, v, trou && e > 0 ? AIR : e == 8 ? SAPIN : v % 6 == 0 ? BOIS : e == 3 ? CLAIE : choix(c, MINE.mur(), v, e, q)); if (trou) b.boite(q * 6, 0, v, q * 6, 9, v, BOIS).boite(q * 3, 9, v, q * 6, 9, v, BOIS).boite(q * 3, 0, v, q * 6, 0, v, SAPIN); }
            for (int n = 0; n < 6; n++) { int v = 9 + n * 6; b.boite(-6, 10, v, 6, 10, v, BOIS).boite(0, 10, v - 1, 0, 11, v + 1, ACIER).bloc(0, 9, v, LUEUR); marque(c, r, PLAT, 2, v, v, argile(14)); }
        });
    }

    // Trois parois à gravir par des échelles pendant que des blocs dévalent.
    private void eboulis(Bati r) {
        p.etape(r, 9, 6, 13, pt(0, 0, 0), pt(0, 0, 12), pt(0, 6, 13), pt(0, 6, 24), pt(0, 12, 25), pt(0, 12, 36), pt(0, 18, 37), pt(0, 18, BOUT)).arche(r.a(0, 18, BOUT), 2, 4).bord(r, 2, 7, 43);
        for (int n = 0; n < 3; n++) for (int l = 0; l < 2; l++) {
            int v = PAROIS[n] - 1, y = n * 6, u = l == 0 ? -2 : 0, k = n * 25 + l * 42;
            p.piege("Un éboulis", r, 84, 2, (i, t) -> {
                int q = tour(t, k, 84);
                if (q < 24) { if (q % 6 < 4) i.boite(u, y + 11, v, u + 2, y + 12, v, PAVE); if (q == 0) i.son(u, y + 7, v, Sound.DIG_STONE, 1.2f, .5f); if (q % 6 == 0) i.particules(u + 1, y + 9, v, org.bukkit.Effect.CRIT, 8, .5, 0); return; }
                int h = y + 11 - (q - 24) / 2;
                if (h > y) i.masse(u, h, v, u + 2, h + 1, v, PAVE);
                if (h == y + 1) i.son(u, y + 1, v, Sound.EXPLODE, .5f, 1.6f);
            });
        }
        decor(c -> {
            Bati b = r.sur(c);
            int face = b.vx > 0 ? 4 : b.vx < 0 ? 5 : b.vz > 0 ? 2 : 3;
            for (int v = 6; v <= 46; v++) { int h = echelles(v); for (int u = -5; u <= 5; u++) { int a = Math.abs(u); for (int e = -3 - (5 - a); e <= (a < 3 ? h : h + (a - 2) * 2 + (int) (c.bruit(v * .4, u) * 3)); e++) if (e > h - 9 || a > 3) b.bloc(u, e, v, e == h && a < 3 ? choix(c, MINE.sol(), u, 0, v) : choix(c, MINE.mur(), u + v, e, u - v)); } }
            for (int n = 0; n < 3; n++) for (int u = -2; u <= 2; u++) for (int e = 1; e <= 6; e++) b.bloc(u, n * 6 + e, PAROIS[n] - 1, de(Material.LADDER, face));
            for (int n = 0; n < 3; n++) b.boite(-2, n * 6, PAROIS[n] - 1, 2, n * 6, PAROIS[n] - 1, argile(14)).bloc(-3, n * 6 + 3, PAROIS[n] - 3, LUEUR).bloc(3, n * 6 + 3, PAROIS[n] - 3, LUEUR);
            for (int v : new int[] { 9, 20, 32, 42 }) for (int e = -8; b.y + e > FOND - 2; e--) b.boite(-3, e, v, 3, e, v + 2, choix(c, MINE.mur(), v, e, 0));
        });
        Style t = s;
        decor(c -> portail(r.a(0, 18, BOUT).sur(c), t, 2, 4));
    }

    private void pioches(Bati r) {
        droite(r, BOUT, PLAT, 1);
        for (int n = 0; n < 7; n++) { int v = 9 + n * 5; double f = new double[] { 0, .4, .15, .55, .3, .7, .1 }[n]; p.piege("Une pioche géante", r, 68, 2, (i, t) -> { hache(i, v, 12, 11, 1.05, t / 68.0 + f, BOIS, n(n2(v))); if ((t / 68.0 + f) * 2 % 1 < 2 / 34.0) i.son(0, 3, v, Sound.ENDERDRAGON_WINGS, .5f, .7f); }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { b.boite(-1, 0, v, 1, 0, v, v % 5 == 4 ? argile(14) : v % 2 == 0 ? SAPIN : CHENE_NOIR); for (int q = -1; q <= 1; q += 2) b.bloc(q * 2, 0, v, CLAIE).bloc(q * 2, -1, v, v % 5 == 4 ? BOIS : AIR); }
            for (int n = 0; n < 7; n++) { int v = 9 + n * 5; b.boite(-6, 13, v, 6, 13, v, BOIS).bloc(0, 12, v, ACIER); for (int q = -1; q <= 1; q += 2) for (int e = 14; e < 20; e++) b.bloc(q * 6, e, v, BARREAU); b.boite(-7, 20, v, 7, 20, v, BOIS); }
            for (int q = -1; q <= 1; q += 2) { b.boite(q * 7, 20, 5, q * 7, 20, 46, BOIS); for (int v : new int[] { 6, 26, 46 }) for (int e = FOND - 2 - b.y; e < 20; e++) b.bloc(q * 9, e, v, e % 6 == 0 ? SAPIN : BOIS).bloc(q * 8, 20, v, BOIS); }
        });
    }

    private static int n2(int v) { return v % 2 == 0 ? 1 : -1; }

    private void wagonnets(Bati r) {
        Profil h = pente(8, 40, -12);
        droite(r, BOUT, h, 3);
        int[][] voies = { { -3, -2 }, { -1, 1 }, { 2, 3 } };
        for (int n = 0; n < 5; n++) {
            int[] w = voies[new int[] { 0, 1, 2, 0, 2 }[n]]; int k = new int[] { 0, 38, 76, 60, 14 }[n];
            p.piege("Un wagonnet fou", r, 114, 2, (i, t) -> {
                int q = tour(t, k, 114) / 2, v = 6 + q;
                if (v > 45) return;
                for (int o = 0; o < 3 && v - o >= 6; o++) i.masse(w[0], h.en(v - o) + 1, v - o, w[1], h.en(v - o) + 2, v - o, o == 1 ? CHARBON : ACIER);
                if (q % 5 == 0) i.son(w[0], h.en(v) + 1, v, Sound.MINECART_BASE, .8f, 1.4f);
            });
        }
        decor(c -> {
            sol(c, r, h, 3, 6, 46, 12, true);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { boolean plat = h.en(v) == h.en(v - 1); if (!plat) continue; for (int u : new int[] { -3, -2, 0, 2, 3 }) b.bloc(u, h.en(v), v, v % 2 == 0 ? SAPIN : u == 0 ? argile(14) : ACIER); }
        });
    }

    private void cristaux(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int f = 0; f < 3; f++) {
            int k = f * 40; B b = de(f == 0 ? Material.DIAMOND_BLOCK : f == 1 ? Material.EMERALD_BLOCK : Material.REDSTONE_BLOCK);
            int[][] l = java.util.Arrays.stream(CRISTAUX).filter(q -> q[4] == k).map(q -> new int[] { q[0], q[1], q[2], q[3], 0 }).toArray(int[][]::new);
            p.piege("Dans le gouffre", r, 120, 2, (i, t) -> { int q = tour(t, k, 120); pierres(i, l, 0, 120, 78, q, b, verre(0)); if (q == 0) i.son(0, 1, 20, Sound.NOTE_PLING, 1.4f, 1 + k / 80f); });
        }
        decor(c -> {
            Bati b = r.sur(c);
            b.boite(-1, 0, 25, 2, 0, 28, PIERRE).boite(-1, -1, 25, 2, -2, 28, PAVE).boite(-2, 0, 44, 2, 0, 47, PAVE);
            for (int e = -3; b.y + e > FOND - 2; e--) b.boite(0, e, 26, 1, e, 27, choix(c, MINE.mur(), 0, e, 0));
            // Des gerbes de cristal qui montent du gouffre.
            B[] l = { verre(3), verre(5), verre(14), verre(10) };
            for (int n = 0; n < 14; n++) { int u = (n % 2 == 0 ? 1 : -1) * (7 + n * 5 % 6), v = 5 + n * 3, haut = -6 + n * 7 % 15; for (int e = FOND - b.y; e <= haut; e++) { b.bloc(u + (e + 40) / 9 * (n % 3 - 1), e, v, l[n % 4]); if (e < haut - 5) b.bloc(u + (e + 40) / 9 * (n % 3 - 1) + 1, e, v, l[n % 4]).bloc(u + (e + 40) / 9 * (n % 3 - 1), e, v + 1, e % 7 == 0 ? LUEUR : l[n % 4]); } }
        });
    }

    private void forge(Bati r) {
        droite(r, 40, PLAT, 2);
        for (int n = 0; n < 5; n++) { int v = 9 + n * 6, k = n * 31; Bati f = n % 2 == 0 ? r : r.miroir(); p.piege("Un marteau de forge", f, 74, 1, (i, t) -> marteau(i, -5, 0, v, 6, tour(t, k, 74), BOIS, ACIER)); }
        for (int n = 0; n < 4; n++) { int v = 12 + n * 6, k = n * 23 + 9; p.piege("Des braises", r, 64, 2, (i, t) -> geyser(i, v / 6 % 2 == 0 ? -2 : 0, v / 6 % 2 == 0 ? 0 : 2, v, v, 0, tour(t, k, 64), LAVE)); }
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 2, 6, 41, 12, false);
            for (int v = 6; v <= 41; v++) for (int q = -1; q <= 1; q += 2) { b.bloc(q * 3, 1, v, CLAIE).bloc(q * 3, 2, v, v % 6 == 0 ? LUEUR : CLAIE); }
            for (int n = 0; n < 5; n++) { int v = 9 + n * 6, q = n % 2 == 0 ? -1 : 1; b.boite(q * 3, 1, v - 1, q * 3, 2, v + 1, AIR).boite(q * 4, -2, v - 1, q * 7, 0, v + 1, PAVE).boite(q * 6, 1, v - 1, q * 7, 7, v + 1, choix(c, MINE.mur(), v, 0, q)).bloc(q * 6, 3, v, LUEUR).bloc(q * 6, 8, v, OR); b.boite(-1, 0, v - 1, 1, 0, v + 1, ACIER); for (int e = -3; b.y + e > FOND - 2; e--) b.bloc(q * 6, e, v, PIERRE); }
            for (int n = 0; n < 4; n++) { int v = 12 + n * 6; b.boite(v / 6 % 2 == 0 ? -2 : 0, 0, v, v / 6 % 2 == 0 ? 0 : 2, 0, v, argile(1)); }
        });
    }

    // On saute dans le puits : trois disques entaillés tournent dans la chute.
    private void puits() {
        Bati r = r(-9, 80, 0, 0);
        p.etape(r, 4, 6, 10, pt(0, 0, 0), pt(0, 0, 4), pt(0, -6, 7), pt(0, -25, 9), pt(0, -25, 13)).arche(r(6, 55, 0, 0), 1, 3);
        for (int n = 0; n < 3; n++) {
            int y = 73 - n * 6, sens = n % 2 == 0 ? 1 : -1; double a0 = n * 2.1;
            p.piege("Une meule", r(0, y, 0, 0), 90, 3, (i, t) -> {
                double a = a0 + sens * t / 90.0 * 2 * Math.PI;
                for (int u = -5; u <= 5; u++) for (int v = -5; v <= 5; v++) { double d = Math.hypot(u, v), e = Math.IEEEremainder(Math.atan2(v, u) - a, 2 * Math.PI); if (d <= 5.4 && (d < 1 || Math.abs(e) > 1.05)) i.masse(u, 0, v, u, 0, v, Math.abs(e) < 1.4 ? ROUGE : d > 4.4 ? ACIER : ANDESITE); }
                if (t % 15 == 0) i.son(0, 0, 0, Sound.STEP_STONE, 1, .4f);
            });
        }
        Style t = s;
        decor(c -> {
            for (int y = FOND; y <= 86; y++) { int h = y; c.disque(dx, y, 0, 7.4, (x, z, d) -> d > 5.9 ? h > 79 && h < 85 && x - dx < -3 && Math.abs(z) < 3 ? AIR : h > 80 && h < 86 && h % 2 == 1 ? CLAIE : h % 6 == 1 ? SAPIN : choix(c, MINE.mur(), x, h, z) : h < 55 ? PAILLE : AIR); }
            Bati b = r.sur(c);
            b.boite(-4, 0, -4, 3, 0, 3, AIR).boite(-3, 0, -5, 3, 0, 3, SAPIN).boite(-3, 1, -5, 3, 5, 2, AIR).boite(-3, -1, -5, 3, -1, 1, BOIS);
            for (int v = -5; v <= 2; v++) for (int q = -1; q <= 1; q += 2) b.bloc(q * 3, 1, v, CLAIE);
            // Le chevalement et sa roue, au-dessus.
            for (int a = -1; a <= 1; a += 2) for (int o = -1; o <= 1; o += 2) for (int e = 0; e < 14; e++) c.bloc(dx + a * (8 - e / 3), 80 + e, o * (8 - e / 3), BOIS);
            c.boite(dx - 4, 93, -4, dx + 4, 93, 4, SAPIN); for (int k = 0; k < 40; k++) { double a = k * Math.PI / 20; c.bloc(dx + (int) Math.round(Math.cos(a) * 4), 98 + (int) Math.round(Math.sin(a) * 4), 0, OR); } c.boite(dx, 94, 0, dx, 98, 0, ACIER);
            c.boite(dx + 5, 55, -2, dx + 9, 55, 2, PAVE); c.boite(dx + 5, 56, -1, dx + 9, 58, 1, AIR);
            portail(r(6, 55, 0, 0).sur(c), t, 1, 3);
        });
    }

    // Le plafond tombe par vagues : il faut suivre le creux.
    private void effondrement(Bati r0) {
        Bati r = r0.a(0, 0, 9);
        droite(r, 27, PLAT, 3);
        for (int n = 0; n < 6; n++) for (int l = 0; l < 2; l++) { int v = 5 + n * 3, k = n * 31 + l * 30, u0 = l == 0 ? -3 : 0, u1 = l == 0 ? 0 : 3; p.piege("Le plafond s'effondre", r, 60, 1, (i, t) -> presse(i, u0, u1, v, v + 2, 0, 6, 2, tour(t, k, 60), PIERRE, ANDESITE)); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = -2; v <= 26; v++) for (int u = -5; u <= 5; u++) { int a = Math.abs(u); if (a > 3) for (int e = -3; e <= 9 - (a - 4) * 2; e++) b.bloc(u, e, v, choix(c, MINE.mur(), v, e, u)); else { b.bloc(u, 0, v, v > 4 && v < 23 ? argile(v / 3 % 2 == 0 ? 7 : 8) : choix(c, MINE.sol(), u, 0, v)).bloc(u, -1, v, PIERRE).boite(u, 8, v, u, 9, v, choix(c, MINE.mur(), v, 8, u)); } }
            for (int v = 4; v < 26; v += 6) for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 4, 7, v, BOIS).bloc(q * 4, 3, v, LUEUR);
        });
    }

    // Un rocher rond remplit la galerie ; on l'évite dans les niches.
    private void rocher(Bati r) {
        Profil h = pente(6, 34, 9);
        droite(r, 40, h, 0);
        p.bord(r, 5, 6, 36);
        for (int n = 0; n < 2; n++) { int k = n * 80; p.piege("Le grand rocher", r, 160, 3, (i, t) -> { int q = tour(t, k, 160) / 3, v = 36 - q; if (v < 7) return; rocherEn(i, h.en(v), v, q); if (q % 3 == 0) i.son(0, h.en(v) + 1, v, Sound.DIG_STONE, 1.4f, .4f); }); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 5; v <= 40; v++) { int n = h.en(v); boolean niche = Math.floorMod(v - 9, 7) < 2 && v < 38; int cote = (v - 9) / 7 % 2 == 0 ? 1 : -1; for (int u = -5; u <= 5; u++) { int a = Math.abs(u); boolean creux = niche && u * cote > 2 && a < 5; if (a > 2 && !creux) for (int e = -3; e <= 7 - (a - 3); e++) b.bloc(u, n + e, v, choix(c, MINE.mur(), v, e, u)); else { b.bloc(u, n, v, creux ? OR : choix(c, MINE.sol(), u, 0, v)).bloc(u, n - 1, v, PIERRE).bloc(u, n - 2, v, PIERRE); if (creux) b.boite(u, n + 4, v, u, n + 5, v, PIERRE); } } if (v > 5 && n > h.en(v - 1)) for (int u = -2; u <= 2; u++) b.marche(u, n, v, Material.COBBLESTONE_STAIRS, Bati.FOND, false); if (niche) b.bloc(cote * 5, n + 2, v, LUEUR); }
            for (int v = 5; v < 40; v += 9) for (int e = -4; b.y + h.en(v) + e > FOND - 2; e--) b.boite(-2, h.en(v) + e, v, 2, h.en(v) + e, v + 1, PIERRE);
        });
    }

    private static void rocherEn(Image i, int s, int v, int q) { for (int o = -1; o <= 1; o++) for (int u = -2; u <= 2; u++) for (int e = 1; e <= 5; e++) if (Math.abs(u) + Math.abs(e - 3) + Math.abs(o) < 4) i.masse(u, s + e, v + o, u, s + e, v + o, Math.floorMod(u + e * 2 + q, 4) == 0 ? ANDESITE : PAVE); }

    // La montagne tout autour, le gouffre au milieu, un lac noir au fond.
    private void terrain(Chantier c) {
        ile(c, dx, 92, (x, z) -> {
            double m = contour(c, x, z, 89);
            if (m > 1) return null;
            int bas = FOND - 8 - (int) ((1 - m) * 22 * (.6 + c.bruit(x * .07, z * .07) * .8));
            int haut = m > .76 ? FOND + (int) (Math.min(1, (m - .76) * 9) * (26 + 26 * c.relief(x * .05, z * .05)) * (m > .94 ? (1 - m) * 12 + .28 : 1)) : c.bruit(x * .09 + 11, z * .09) > .5 ? FOND : FOND - 3;
            return new int[] { haut, bas };
        }, NEIGE, PIERRE, PIERRE);
        for (int x = -92; x <= 92; x++) for (int z = -92; z <= 92; z++) {
            double m = contour(c, x, z, 89);
            if (m > 1) continue;
            if (m <= .8) { for (int y = FOND - 2; y <= FOND + 40; y++) { int id = c.id(x + dx, y, z); if (id == 0) { if (y <= FOND - 1) c.bloc(x + dx, y, z, EAU); } else if (y <= FOND + 24) c.bloc(x + dx, y, z, choix(c, MINE.mur(), x, y, z)); } }
        }
        for (int k = 0; k < 30; k++) { double a = k * 2.4; int x = (int) Math.round(Math.cos(a) * 80), z = (int) Math.round(Math.sin(a) * 80); for (int y = 118; y > FOND + 8; y--) if (c.id(x + dx, y, z) == NEIGE.id()) { c.sapin(x + dx, y + 1, z, 6 + k % 4, true); break; } }
    }
}
