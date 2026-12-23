package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, au-dessus de la tour : le dirigeable. On longe la coursive de gauche, on passe sous la poupe, on revient
// par celle de droite, on traverse le ballon par l'intérieur et on finit en courant sur son dos.
final class Dirigeable extends Acte {
    static final int COURSIVE = 70, PONT = 92, DOS = 109;
    static final B CUIVRE = argile(1), VERT = de(Material.PRISMARINE, 1), NOIR = de(Material.LOG_2, 1), CLAIE = de(Material.DARK_OAK_FENCE), TOILE = laine(0), OCRE = argile(4), ECLAIR = verre(3), RIVET = de(Material.STONE, 6);
    static final Style BORD = new Style(new B[] { SAPIN, SAPIN, CHENE_NOIR, SAPIN }, new B[] { CUIVRE, CUIVRE, ACIER, argile(12) }, CHENE_NOIR, NOIR, BARREAU, LUEUR, OR, Material.DARK_OAK_STAIRS);
    static final Style SOUTE = new Style(new B[] { RIVET, ACIER, RIVET, RIVET }, new B[] { CUIVRE, argile(12), CUIVRE, VERT }, ACIER, VERT, BARREAU, LUEUR, OR, Material.SMOOTH_STAIRS);
    static final Style TOITURE = new Style(new B[] { CHENE_NOIR, SAPIN }, new B[] { TOILE }, NOIR, NOIR, CLAIE, LUEUR, OR, Material.DARK_OAK_STAIRS);
    // Les caisses à crochet : u0, v0, u1, v1, retard.
    static final int[][] CROCHETS = { { 0, 7, 1, 8, 0 }, { 2, 10, 3, 11, 38 }, { 1, 14, 2, 15, 76 }, { -1, 17, 0, 18, 0 }, { -3, 20, -2, 21, 38 }, { -1, 27, 0, 28, 76 }, { 1, 30, 2, 31, 0 }, { 2, 34, 3, 35, 38 }, { 0, 37, 1, 38, 76 }, { -2, 40, -1, 41, 0 } };
    // Les pistons du sol : u, v du coin (deux sur deux), retard.
    static final int[][] PISTONS = { { -3, 8, 0 }, { -1, 8, 33 }, { 1, 8, 0 }, { -3, 13, 33 }, { -1, 13, 0 }, { 1, 13, 33 }, { -3, 18, 16 }, { -1, 18, 49 }, { 1, 18, 16 }, { -3, 23, 49 }, { -1, 23, 16 }, { 1, 23, 49 }, { -3, 28, 0 }, { -1, 28, 33 }, { 1, 28, 0 }, { -3, 33, 33 }, { -1, 33, 0 }, { 1, 33, 33 }, { -3, 38, 16 }, { -1, 38, 49 }, { 1, 38, 16 } };
    static final int[][] LESTS = { { -2, 11, 0 }, { 1, 11, 24 }, { 0, 15, 44 }, { -2, 19, 30 }, { 1, 19, 8 }, { -1, 23, 52 }, { 1, 27, 16 }, { -2, 27, 40 }, { 0, 31, 4 }, { -2, 35, 26 }, { 1, 35, 50 }, { -1, 39, 14 } };

    // Le rayon du ballon à la distance x du milieu.
    static double galbe(double x) { double k = Math.abs(x) / 86; return k >= 1 ? -1 : 16.5 * Math.pow(1 - k * k, .42); }

    Dirigeable(Piste p, int dx) {
        super(p, dx);
        fond = 62;
        podium(COURSIVE + 6, BORD);
        decor(this::ballon);
        s = BORD;
        for (int[] q : new int[][] { { -78, -30 }, { -26, -30 }, { 26, -30 }, { 78, -30 }, { 78, 30 }, { 26, 30 }, { -26, 30 }, { -78, 30 } }) nacelle(q[0], COURSIVE, q[1]);
        caisses(r(-78, COURSIVE, -30, 0));
        pistons(r(-26, COURSIVE, -30, 0));
        helices(r(26, COURSIVE, -30, 0));
        arcs(r(78, COURSIVE, -30, 1));
        s = SOUTE;
        plaques(r(78, COURSIVE, 30, 2));
        canons(r(26, COURSIVE, 30, 2));
        crochets(r(-26, COURSIVE, 30, 2));
        pilons(r(-78, COURSIVE, 30, 3));
        for (int x : new int[] { -78, -26, 26 }) nacelle(x, PONT, 0);
        cloisons(r(-78, PONT, 0, 0));
        bobines(r(-26, PONT, 0, 0));
        lest(r(26, PONT, 0, 0));
        s = TOITURE;
        nacelle(-58, DOS, 0);
        dos(r(-58, DOS, 0, 0));
    }

    // Une plateforme ronde pendue au ballon, un dôme de cuivre dessous.
    private void nacelle(int x, int y, int z) {
        Style t = s;
        decor(c -> {
            int cx = x + dx;
            c.disque(cx, y, z, 5.4, (a, b, d) -> d > 4.3 ? t.bord() : d < 1.5 ? t.accent() : choix(c, t.sol(), a, y, b));
            if (y != COURSIVE) return;
            for (int e = 1; e < 6; e++) { double q = 5.4 * Math.sqrt(1 - e * e / 36.0); c.disque(cx, y - e, z, q, (a, b, d) -> d > q - 1.5 ? CUIVRE : null); }
            c.boite(cx, y - 8, z, cx, y - 6, z, OR);
            for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) { c.boite(cx + a * 4, y + 1, z + b * 4, cx + a * 4, y + 3, z + b * 4, t.pilier()); c.bloc(cx + a * 4, y + 4, z + b * 4, LUEUR); }
        });
    }

    // La coursive : son garde-corps, ses étais, et les câbles qui la tiennent au ballon.
    private void coursive(Chantier c, Bati r, int demi, int cables, int l) {
        sol(c, r, PLAT, demi, 5, l - 1, 0, false);
        Bati b = r.sur(c);
        for (int v = 5; v < l; v++) {
            b.bloc(0, -2, v, NOIR);
            for (int q = -1; q <= 1; q += 2) if (v % 4 == 1) b.bloc(q * demi, -2, v, CUIVRE).bloc(q * (demi - 1), -2, v, CUIVRE);
            if (cables != 0 && v % 10 == 6) for (int e = 1; e <= 17; e++) b.bloc(cables * (demi + 1 + e * e / 26), e, v, e % 6 == 0 ? OR : BARREAU);
        }
    }

    // Le tapis roulant : trois files de caisses arrivent en face, on change de file dans les creux.
    private void caisses(Bati r) {
        droite(r, BOUT, PLAT, 3);
        B[] l = { SAPIN, PAILLE, ACIER };
        for (int f = 0; f < 3; f++) {
            int u = new int[] { -3, 0, 2 }[f], u1 = new int[] { -1, 1, 3 }[f], k = new int[] { 0, 19, 41 }[f]; B b = l[f];
            p.piege("Une caisse", r, 64, 2, (i, t) -> {
                for (int n = -1; n < 4; n++) { int v = 45 - (n * 16 + tour(t, k, 64) / 4); for (int o = 0; o < 4; o++) if (v - o >= 7 && v - o <= 45) i.masse(u, 1, v - o, u1, 2, v - o, o == 0 || o == 3 ? NOIR : b); }
                if (t % 16 == 0) i.son(u, 1, 24, Sound.STEP_LADDER, .8f, .5f);
            });
        }
        decor(c -> { coursive(c, r, 3, 1, BOUT); Bati b = r.sur(c); for (int v = 7; v <= 45; v++) { b.boite(-3, 0, v, -1, 0, v, v % 2 == 0 ? CHARBON : argile(15)).boite(0, 0, v, 1, 0, v, v % 2 == 0 ? argile(15) : CHARBON).boite(2, 0, v, 3, 0, v, v % 2 == 0 ? CHARBON : argile(15)); for (int q = -1; q <= 1; q += 2) b.bloc(q * 4, 1, v, v % 6 == 0 ? CUIVRE : BARREAU); } b.boite(-4, 1, 46, -4, 5, 46, CUIVRE).boite(4, 1, 46, 4, 5, 46, CUIVRE).boite(-4, 6, 46, 4, 6, 46, CUIVRE); });
    }

    private void pistons(Bati r) {
        droite(r, BOUT, PLAT, 2);
        p.piege("Un piston", r, 66, 1, (i, t) -> {
            for (int[] q : PISTONS) {
                int k = tour(t, q[2], 66), h = k < 34 ? 0 : k < 38 ? k - 33 : k < 54 ? 4 : Math.max(0, 4 - (k - 54) / 2);
                int u0 = Math.max(-2, q[0]), u1 = Math.min(2, q[0] + 1);
                if (k > 18 && k < 34 && k / 4 % 2 == 0) i.boite(u0, 0, q[1], u1, 0, q[1] + 1, REDSTONE);
                if (h > 0) { i.masse(u0, 1, q[1], u1, h, q[1] + 1, CUIVRE).boite(u0, h, q[1], u1, h, q[1] + 1, ACIER); }
                if (k == 34) i.son(q[0], 1, q[1], Sound.PISTON_EXTEND, .5f, .6f);
            }
        });
        decor(c -> { coursive(c, r, 2, 1, BOUT); Bati b = r.sur(c); for (int[] q : PISTONS) b.boite(Math.max(-2, q[0]), 0, q[1], Math.min(2, q[0] + 1), 0, q[1] + 1, ACIER).boite(Math.max(-2, q[0]), -4, q[1], Math.min(2, q[0] + 1), -2, q[1] + 1, CUIVRE); for (int v = 8; v <= 38; v += 5) for (int q = -1; q <= 1; q += 2) b.boite(q * 3, 1, v, q * 3, 3, v + 1, CUIVRE).bloc(q * 3, 4, v, LUEUR); });
    }

    // Les quatre moteurs : l'hélice couvre toute la passerelle, on passe entre deux pales.
    private void helices(Bati r) {
        droite(r, BOUT, PLAT, 1);
        for (int n = 0; n < 4; n++) { int v = 11 + n * 9, sens = n % 2 == 0 ? 1 : -1, periode = 112 - n * 8, pales = n % 2 == 0 ? 2 : 3; double a = n * .8; p.piege("Une hélice", r, periode, 2, (i, t) -> { helice(i, 0, v, 6, 7.4, a + sens * t / (double) periode * 2 * Math.PI, pales, NOIR, OR); if (t % 14 == 0) i.son(0, 6, v, Sound.ENDERDRAGON_WINGS, .4f, 1.6f); }); }
        decor(c -> { coursive(c, r, 1, 0, BOUT); Bati b = r.sur(c); for (int n = 0; n < 4; n++) { int v = 11 + n * 9; b.boite(-1, 0, v, 1, 0, v, argile(14)); for (int a = 0; a < 40; a++) { double q = a * Math.PI / 20; int u = (int) Math.round(Math.cos(q) * 9), h = 6 + (int) Math.round(Math.sin(q) * 9); b.bloc(u, h, v, a % 5 == 0 ? OR : CUIVRE); } b.boite(0, 6, v + 1, 0, 6, v + 4, CUIVRE).boite(-1, 5, v + 2, 1, 7, v + 3, CUIVRE).boite(1, 8, v + 3, 1, 14, v + 3, ACIER).boite(0, 7, v + 3, 0, 16, v + 3, ACIER); } });
    }

    // Sous la poupe, entre les bobines : les arcs s'allument une rangée sur deux.
    private void arcs(Bati r) {
        droite(r, 55, PLAT, 2);
        for (int f = 0; f < 3; f++) { int k = f * 22, f0 = f; p.piege("Électrocuté", r, 66, 2, (i, t) -> {
            int q = tour(t, k, 66);
            for (int v = 9 + f0 * 4; v < 50; v += 12) {
                if (q < 12) { if (q % 4 == 0) i.bloc(-3, 2, v, REDSTONE).bloc(3, 2, v, REDSTONE).particules(-2, 2.3, v, org.bukkit.Effect.MAGIC_CRIT, 6, .2, .1).particules(2, 2.3, v, org.bukkit.Effect.MAGIC_CRIT, 6, .2, .1); continue; }
                if (q >= 38) continue;
                for (int u = -2; u <= 2; u++) i.masse(u, 1 + Math.floorMod(u + q / 2, 2), v, u, 1 + Math.floorMod(u + q / 2, 2), v, ECLAIR).bloc(u, 3 - Math.floorMod(u + q / 2, 2) * 2 + 1, v, verre(0)).mort(u, v, u, v, 1, 3, .1);
                if (q == 12) i.son(0, 1, v, Sound.FIREWORK_TWINKLE, .8f, 1.6f);
            }
        }); }
        decor(c -> { coursive(c, r, 2, 0, 55); Bati b = r.sur(c); for (int v = 9; v < 50; v += 4) { b.boite(-2, 0, v, 2, 0, v, argile(3)); for (int q = -1; q <= 1; q += 2) { for (int e = 0; e < 7; e++) b.bloc(q * 3, e, v, e == 2 ? OR : e % 2 == 0 ? CUIVRE : NOIR); b.bloc(q * 3, 7, v, OR); } } for (int v = 7; v < 54; v += 8) b.boite(-3, -1, v, 3, -1, v, NOIR).boite(0, -2, v, 0, -3, v, OR); });
    }

    private static boolean froid(int u, int v) { return Math.floorMod(u + (v - 8) / 4 * 3, 6) < 2 && v % 4 < 2; }

    // La chaufferie : les plaques rougissent, seuls les hublots restent froids.
    private void plaques(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 3; n++) { int v = 8 + n * 13, k = n * 40; p.piege("Les plaques brûlantes", r, 120, 1, (i, t) -> four(i, -3, 3, v, v + 10, tour(t, k, 120), 66, 104, Dirigeable::froid)); }
        decor(c -> {
            coursive(c, r, 3, -1, BOUT);
            Bati b = r.sur(c);
            for (int v = 6; v <= 46; v++) { for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 4, v % 6 == 0 ? 4 : 2, v, v % 6 == 0 ? VERT : v % 3 == 0 ? CUIVRE : BARREAU); for (int u = -3; u <= 3; u++) if (v >= 8 && (v - 8) % 13 < 11 && v < 45) b.bloc(u, 0, v, froid(u, v) ? VERT : de(Material.STONE, 6)); }
            for (int n = 0; n < 3; n++) { int v = 13 + n * 13; for (int e = -2; e > -7; e--) { double q = 3.4 - Math.abs(e + 4) * .6; int h = e; c.disque(b.wx(0, v), b.y + e, b.wz(0, v), q, (x, z, d) -> d > q - 1.3 ? h == -4 ? OR : CUIVRE : LUEUR); } }
        });
    }

    // Une bordée de canons, depuis les sabords du ballon.
    private void canons(Bati r) {
        droite(r, BOUT, PLAT, 2);
        for (int n = 0; n < 8; n++) {
            int v = 9 + n * 5, k = n * 31, sens = n % 3 == 2 ? -1 : 1;
            p.piege("Un boulet", r, 58, 1, (i, t) -> {
                int q = tour(t, k, 58);
                if (q < 14) { if (q % 4 < 2) i.bloc(-sens * 8, 1, v, REDSTONE).boite(-2, 0, v, 2, 0, v + 1, argile(14)); if (q == 0) i.son(-sens * 8, 1, v, Sound.FUSE, .8f, 1.3f); return; }
                if (q == 14) i.son(-sens * 8, 1, v, Sound.EXPLODE, .9f, 1.3f).particules(-sens * 7, 1.6, v, org.bukkit.Effect.LARGE_SMOKE, 12, .4, .05);
                int u = sens * (-7 + (q - 14)); if (Math.abs(u) < 12) i.masse(u, 1, v, u, 2, v + 1, CHARBON).masse(u - sens, 1, v, u - sens, 2, v + 1, OBSIDIENNE);
            });
        }
        decor(c -> { coursive(c, r, 2, -1, BOUT); Bati b = r.sur(c); for (int n = 0; n < 8; n++) { int v = 9 + n * 5, q = n % 3 == 2 ? 1 : -1; b.boite(q * 5, 0, v - 1, q * 11, 0, v + 2, SAPIN).boite(q * 4, 0, v, q * 4, 0, v + 1, NOIR).boite(q * 8, 1, v, q * 11, 2, v + 1, CUIVRE).boite(q * 8, 1, v, q * 8, 2, v + 1, OR).boite(q * 7, 1, v, q * 7, 2, v + 1, AIR).boite(q * 11, 1, v - 1, q * 11, 1, v + 2, NOIR).boite(q * 5, -1, v, q * 9, -1, v + 1, NOIR); } for (int v = 7; v < 46; v += 5) for (int q = -1; q <= 1; q += 2) b.bloc(q * 3, 1, v, LUEUR); });
    }

    // La grue de chargement : des caisses passent, on saute de l'une à l'autre.
    private void crochets(Bati r) {
        droite(r, BOUT, PLAT, 0);
        for (int f = 0; f < 3; f++) { int k = f * 38; int[][] l = java.util.Arrays.stream(CROCHETS).filter(q -> q[4] == k).map(q -> new int[] { q[0], q[1], q[2], q[3], 0 }).toArray(int[][]::new); B b = f == 0 ? CUIVRE : f == 1 ? SAPIN : VERT; p.piege("Dans le vide", r, 114, 2, (i, t) -> { int q = tour(t, k, 114); pierres(i, l, 0, 114, 78, q, b, REDSTONE); if (q < 78) for (int[] w : l) i.boite(w[0], 6, w[1], w[0], 10, w[1], BARREAU); if (q == 0) i.son(0, 3, 24, Sound.ANVIL_USE, .6f, 1 + f0(k)); }); }
        decor(c -> { Bati b = r.sur(c); b.boite(-2, 0, 23, 1, 0, 25, SAPIN).boite(-2, -1, 23, 1, -1, 25, NOIR).boite(-2, 0, 44, 2, 0, 47, CHENE_NOIR); for (int q = -1; q <= 1; q += 2) { b.boite(q * 4, 11, 4, q * 4, 11, 47, CUIVRE); for (int v = 5; v <= 47; v += 7) b.boite(-4, 11, v, 4, 11, v, ACIER).bloc(q * 4, 10, v, LUEUR); for (int v : new int[] { 24 }) b.boite(q * 4, 0, v, q * 4, 11, v, NOIR).boite(q * 2, 0, v, q * 4, 0, v, NOIR); } });
    }

    private static float f0(int k) { return k / 100f; }

    // L'escalier de service : des pilons frappent les marches.
    private void pilons(Bati r) {
        Profil h = pente(5, 25, PONT - COURSIVE);
        droite(r, 26, h, 2);
        for (int n = 0; n < 5; n++) for (int l = 0; l < 2; l++) { int v = 6 + n * 4, k = n * 23 + l * 30, y = h.en(v + 1), u0 = l == 0 ? -2 : 0, u1 = l == 0 ? 0 : 2; p.piege("Un pilon", r, 60, 1, (i, t) -> presse(i, u0, u1, v, v + 1, y - 1, y + 6, 2, tour(t, k, 60), CUIVRE, ACIER)); }
        decor(c -> {
            Bati b = r.sur(c);
            for (int v = 4; v <= 27; v++) for (int u = -3; u <= 3; u++) { int n = h.en(v), a = h.en(v - 1); if (Math.abs(u) == 3) { b.boite(u, n - 1, v, u, n + 1, v, v % 4 == 2 ? CUIVRE : ACIER); if (v % 4 == 2) b.boite(u, n + 2, v, u, n + 9, v, VERT); continue; } b.bloc(u, n, v, choix(c, SOUTE.sol(), u, n, v)).bloc(u, n - 1, v, CUIVRE); if (n > a) b.marche(u, n, v, SOUTE.marche(), Bati.FOND, false); if (n - a > 1) b.marche(u, n - 1, v, SOUTE.marche(), Bati.FOND, false); }
        });
    }

    // La soute : des cloisons percées avancent vers nous.
    private void cloisons(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 3; n++) { int k = n * 52, u = new int[] { -3, 2, -1 }[n], h = 1; p.piege("Une cloison", r, 156, 2, (i, t) -> { int q = tour(t, k, 156) / 4, v = 45 - q; if (v < 7) return; pan(i, 3, v, 0, 5, u, h, n1(v), OR); if (q % 6 == 0) i.son(0, 2, v, Sound.PISTON_RETRACT, .7f, .5f); }); }
        for (int n = 0; n < 4; n++) { int v = 12 + n * 9, k = n * 25; p.piege("Un jet de vapeur", r, 78, 1, (i, t) -> geyser(i, n2(v) ? -3 : 0, n2(v) ? 0 : 3, v, v, 0, tour(t, k, 78), de(Material.WEB))); }
        decor(c -> { sol(c, r, PLAT, 3, 5, 46, 0, false); interieur(c, r, 3, 6, 46); Bati b = r.sur(c); for (int n = 0; n < 4; n++) { int v = 12 + n * 9; b.boite(n2(v) ? -3 : 0, 0, v, n2(v) ? 0 : 3, 0, v, CUIVRE); } });
    }

    private static B n1(int v) { return v % 2 == 0 ? CUIVRE : argile(12); }
    private static boolean n2(int v) { return v % 2 == 0; }

    // Les parois de la coursive intérieure, et les cerceaux du ballon au-dessus.
    private void interieur(Chantier c, Bati r, int demi, int v0, int v1) {
        Bati b = r.sur(c);
        for (int v = v0; v <= v1; v++) for (int q = -1; q <= 1; q += 2) { boolean p1 = v % 6 == 0; b.bloc(q * (demi + 1), 1, v, p1 ? VERT : CUIVRE).bloc(q * (demi + 1), 2, v, p1 ? VERT : BARREAU); if (p1) b.boite(q * (demi + 1), 3, v, q * (demi + 1), 6, v, VERT).bloc(q * (demi + 1), 5, v, LUEUR); }
    }

    // L'atelier : de grosses bobines de câble roulent d'un bord à l'autre.
    private void bobines(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 6; n++) {
            int v = 9 + n * 6, k = n * 23, per = 76 + n % 3 * 8;
            p.piege("Une bobine", r, per, 1, (i, t) -> { int q = tour(t, k, per), u = q < per / 2 ? -7 + q * 14 / (per / 2) : 7 - (q - per / 2) * 14 / (per / 2); for (int a = -1; a <= 1; a++) for (int e = 1; e <= 3; e++) if (Math.abs(a) + Math.abs(e - 2) < 2 || Math.abs(a) + Math.abs(e - 2) == 2) i.masse(u + a, e, v, u + a, e, v + 2, a == 0 && e == 2 ? OR : Math.floorMod(a + e + u, 2) == 0 ? NOIR : CUIVRE); if (q % 19 == 0) i.son(u, 1, v, Sound.STEP_WOOD, 1, .5f); });
        }
        decor(c -> { sol(c, r, PLAT, 3, 5, 46, 0, false); Bati b = r.sur(c); for (int n = 0; n < 6; n++) { int v = 9 + n * 6; b.boite(-9, 0, v, 9, 0, v + 2, SAPIN).boite(-9, -1, v, 9, -1, v + 2, NOIR).boite(-3, 0, v, 3, 0, v + 2, argile(n % 2 == 0 ? 14 : 1)).boite(-9, 1, v, -9, 3, v + 2, CUIVRE).boite(9, 1, v, 9, 3, v + 2, CUIVRE); } for (int v = 8; v < 46; v += 6) for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v - (v == 8 ? 1 : 0), q * 4, 2, v - (v == 8 ? 1 : 0), VERT); });
    }

    // On monte vers le dos du ballon ; l'équipage lâche du lest.
    private void lest(Bati r) {
        Profil h = pente(9, 41, DOS - PONT);
        droite(r, BOUT, h, 2);
        for (int[] q : LESTS) { int y = h.en(q[1] + 1); p.piege("Un sac de lest", r, 64, 1, (i, t) -> glacon(i, q[0], q[1], y - 1, y + 7, tour(t, q[2], 64), OCRE, laine(12))); }
        decor(c -> { Bati b = r.sur(c); for (int v = 6; v <= 46; v++) for (int u = -2; u <= 2; u++) b.boite(u, h.en(v) + 1, v, u, h.en(v) + 9, v, AIR); sol(c, r, h, 2, 5, 46, 0, true); });
    }

    // Le dos du ballon : le portail nous dépose à la poupe, la vigie est au bout.
    private void dos(Bati r) {
        droite(r, 60, PLAT, 0);
        p.bord(r, 2, 5, 14); p.bord(r, 6, 15, 27); p.bord(r, 2, 28, 56);
        for (int n = 0; n < 2; n++) { int v = 21 + n * 25, sens = n == 0 ? 1 : -1; if (n == 1) { p.piege("Une hélice", r, 90, 2, (i, t) -> helice(i, 0, v, 6, 7, sens * t / 90.0 * 2 * Math.PI, 3, NOIR, OR)); continue; } p.piege("Le bras du radar", r, 64, 1, (i, t) -> { for (int k = 0; k < 2; k++) barre(i, 0, 1, v, 1.6, 6, sens * (t / 64.0 + k / 2.0) * 2 * Math.PI, k == 0 ? OR : ACIER); }); }
        for (int n = 0; n < 2; n++) { int v = 8 + n * 4, k = n * 26; p.piege("Un jet de vapeur", r, 60, 1, (i, t) -> vapeur(i, 2, 0, v, 3, tour(t, k, 60), 20, de(Material.WEB))); }
        for (int n = 0; n < 4; n++) { int v = 30 + n * 4, k = n * 19, u = n % 2 == 0 ? -1 : 1; p.piege("La foudre", r, 72, 1, (i, t) -> foudre(i, u, 0, v, tour(t, k, 72), OR)); }
        decor(c -> {
            sol(c, r, PLAT, 2, 5, 59, 0, false);
            Bati b = r.sur(c);
            c.disque(b.wx(0, 21), b.y, b.wz(0, 21), 6.4, (x, z, d) -> d > 5.6 ? NOIR : (int) d % 2 == 0 ? SAPIN : CHENE_NOIR);
            b.boite(-1, 1, 20, 1, 1, 22, CUIVRE).boite(0, 1, 21, 0, 6, 21, ACIER).boite(-2, 7, 21, 2, 7, 21, OR).bloc(0, 8, 21, LUEUR);
            for (int v = 5; v < 62; v++) if (v % 4 == 0) for (int u = -2; u <= 2; u += 4) for (int e = -1; e > -18 && b.vide(u, e, v); e--) b.bloc(u, e, v, NOIR);
            for (int v : new int[] { 8, 12 }) b.boite(-2, 0, v, 2, 0, v, CUIVRE);
            for (int a = 0; a < 40; a++) { double q = a * Math.PI / 20; b.bloc((int) Math.round(Math.cos(q) * 8.6), 6 + (int) Math.round(Math.sin(q) * 8.6), 46, a % 5 == 0 ? OR : CUIVRE); }
            // La vigie, et son drapeau.
            c.disque(b.wx(0, 63), b.y, b.wz(0, 63), 4.4, (x, z, d) -> d > 3.5 ? OR : SAPIN); for (int e = -1; e > -4; e--) c.disque(b.wx(0, 63), b.y + e, b.wz(0, 63), 4.4 + e, CUIVRE);
            b.boite(0, 1, 66, 0, 16, 66, NOIR); for (int k = 0; k < 9; k++) b.boite(0, 11 + (k > 3 && k < 7 ? 1 : 0), 67 + k, 0, 15 + (k > 3 && k < 7 ? 1 : 0), 67 + k, laine(k / 3 % 2 == 0 ? 14 : 4));
        });
    }

    // Le ballon : la toile, ses côtes, ses sabords, l'empennage, et l'équateur ouvert par où l'on y entre.
    private void ballon(Chantier c) {
        int y0 = 97;
        for (int x = -86; x <= 86; x++) {
            double q = galbe(x), int1 = Math.min(galbe(x - 1), galbe(x + 1));
            if (q < 0) continue;
            int n = (int) Math.ceil(q);
            for (int y = -n; y <= n; y++) for (int z = -n; z <= n; z++) {
                double d = Math.hypot(y * 1.35, z);
                if (d > q || d < q - 1.6 && d < int1) continue;
                double a = Math.atan2(y * 1.35, z);
                int k = (int) Math.floor((a / Math.PI + 1) * 8);
                boolean cote = Math.floorMod(x, 13) == 0, bande = Math.abs(y) < 2;
                if (x < -70 && Math.abs(z) < 5 && y > -6 && y < 6 || bande && Math.abs(z) > 6 && Math.abs(x) < 66 && Math.floorMod(x, 13) > 3 && Math.floorMod(x, 13) < 10) { if (x >= -70) c.bloc(x + dx, y0 + y, z, verre(3)); continue; }
                c.bloc(x + dx, y0 + y, z, cote ? NOIR : bande ? OR : k % 2 == 0 ? laine(14) : TOILE);
            }
        }
        // Le passage au bout de l'escalier de service.
        c.boite(dx - 82, PONT + 1, -5, dx - 74, PONT + 5, 6, AIR);
        // L'empennage.
        for (int x = -90; x <= -66; x++) { int l = Math.min(14, (-62 - x) * 2 / 3 + 3); for (int e = 0; e < l; e++) { B b = e == l - 1 ? NOIR : (x + e) % 7 == 0 ? OR : laine(14); int o = (int) Math.max(4, galbe(x)); c.bloc(x + dx, y0 + o + e, 0, b); if (e < l - 2) c.bloc(x + dx, y0 - o - e, 0, b); } }
        // La cabine de pilotage, sous le ventre.
        for (int x = -16; x <= 22; x++) for (int z = -6; z <= 6; z++) for (int y = 76; y <= 85; y++) { boolean bord = Math.abs(z) == 6 || x == -16 || x == 22 || y == 76 || y == 85; if (bord) c.bloc(x + dx, y, z, y == 76 || y == 85 || Math.floorMod(x, 6) == 0 && Math.abs(z) == 6 ? NOIR : y > 78 && y < 83 ? verre(3) : SAPIN); else if (y == 77 && (x + z & 7) == 0) c.bloc(x + dx, y, z, LUEUR); }
        for (int x : new int[] { -26, 26 }) for (int q = -1; q <= 1; q += 2) for (int k = 0; k <= 14; k++) c.boite(x + dx - 1, 74 + k, q * (26 - k), x + dx + 1, 74 + k, q * (26 - k), k % 4 == 0 ? OR : CUIVRE);
        // Des nuages autour.
        for (int k = 0; k < 16; k++) { double a = k * 2.4; int x = (int) Math.round(Math.cos(a) * 66), z = (int) Math.round(Math.sin(a) * 78); if (Math.abs(z) < 52) continue; for (int o = 0; o < 4; o++) { int xx = x + o * 5 - 7, r0 = 3 + (k + o) % 3; for (int e = 0; e < 2; e++) c.disque(xx + dx, 60 + k % 5 * 6 + e, z, r0 - e * 1.4, laine(0)); } }
    }
}
