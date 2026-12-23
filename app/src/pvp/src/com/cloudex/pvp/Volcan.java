package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun, la fin du temple : le volcan. On en fait le tour au-dessus de la lave, on entre par un tunnel, on
// remonte la cheminée et on finit face au dragon.
final class Volcan extends Acte {
    static final int MER = 58, CRATERE = 94;
    static final B MAGMA = argile(1), CENDRE = argile(15), SOMBRE = de(Material.NETHER_BRICK), GRILLE = de(Material.NETHER_FENCE);
    static final Style NOIR = new Style(new B[] { CENDRE, argile(7), CHARBON, argile(7) }, new B[] { SOMBRE, SOMBRE, CENDRE, NETHER }, SOMBRE, OBSIDIENNE, GRILLE, LUEUR, OR, Material.NETHER_BRICK_STAIRS);
    static final Style DORE = new Style(new B[] { SOMBRE, argile(7), SOMBRE, OR }, new B[] { SOMBRE, CENDRE, SOMBRE }, OBSIDIENNE, QUARTZ_TAILLE, GRILLE, LUEUR, OR, Material.NETHER_BRICK_STAIRS);

    static final int[][] FISSURES = { { -3, -2, 0 }, { 0, 0, 40 }, { 2, 3, 0 } }, FISSURES2 = { { -3, -3, 0 }, { -1, -1, 40 }, { 1, 1, 40 }, { 3, 3, 0 } };
    static final int[][] RADEAUX = { { 0, 8, 0 }, { 2, 11, 0 }, { 0, 14, 1 }, { -2, 17, 1 }, { 1, 19, 2 }, { 3, 22, 2 }, { 1, 26, 3 }, { -1, 29, 3 }, { -3, 32, 4 }, { 0, 34, 4 }, { 2, 37, 5 }, { 0, 40, 6 } };
    static final int[] TROUS = { -3, 1, -1, 2 };
    static final int CHEMINEE = 24, LAVE_HAUT = 5;
    static int[] pierre(int k) { double a = Math.toRadians(180 + k * 28.0 + 30); return new int[] { (int) Math.round(Math.cos(a) * 7), 1 + k * 21 / CHEMINEE, (int) Math.round(Math.sin(a) * 7) }; }
    static final int[][] BOMBES = { { 0, 5 }, { 0, 9 }, { 0, 13 }, { 4, 15 }, { 8, 15 }, { 12, 15 }, { 17, 15 }, { 21, 15 }, { 25, 15 }, { 30, 12 }, { 30, 8 }, { 30, 4 } };
    // Les stèles derrière lesquelles on s'abrite du dragon : u (deux de large), v.
    static final int[][] STELES = { { -3, 12 }, { 2, 14 }, { -1, 20 }, { 3, 23 }, { -4, 26 }, { 0, 30 }, { -3, 35 }, { 2, 36 }, { -1, 41 } };

    Volcan(Piste p, int dx) {
        super(p, dx);
        fond = MER - 4;
        podium(62, DORE);
        decor(this::terrain);
        s = NOIR;
        for (int[] q : new int[][] { { -52, 64, -52 }, { 0, 64, -52 }, { 52, 64, -52 }, { 52, 70, 0 }, { 52, 70, 52 }, { 0, 70, 52 }, { -52, 70, 52 }, { -52, 72, 0 } }) place(q[0], q[1], q[2], 5);

        jets(r(-52, 64, -52, 0));
        etaux(r(0, 64, -52, 0));
        radeaux(r(52, 64, -52, 1));
        flammes(r(52, 70, 0, 1));
        forge(r(52, 70, 52, 2));
        tresor(r(0, 70, 52, 2));
        pans(r(-52, 70, 52, 3));
        tunnel(r(-52, 72, 0, 0));
        cheminee();
        bord();
        dragon(r(19, CRATERE, 0, 0));
    }

    private void jets(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 7; n++) { int v = 8 + n * 5 + n / 3, k = n * 19; for (int[] q : n % 2 == 0 ? FISSURES : FISSURES2) p.piege("Un jet de lave", r, 80, 2, (i, t) -> geyser(i, q[0], q[1], v, v + 1, 0, tour(t, k + q[2], 80), LAVE)); }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 10, true);
            Bati b = r.sur(c);
            for (int n = 0; n < 7; n++) { int v = 8 + n * 5 + n / 3; for (int[] q : n % 2 == 0 ? FISSURES : FISSURES2) b.boite(q[0], 0, v, q[1], 0, v + 1, q[2] == 0 ? MAGMA : ROUGE).boite(q[0], -1, v, q[1], -1, v + 1, SOMBRE); }
            for (int v = 9; v < 46; v += 12) for (int q = -1; q <= 1; q += 2) { b.boite(q * 5, -2, v, q * 5, 7, v, OBSIDIENNE).boite(q * 6, -2, v, q * 6, 4, v, SOMBRE).bloc(q * 5, 8, v, NETHER).bloc(q * 5, 9, v, FEU); }
        });
    }

    private void etaux(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 5; n++) { int v = 8 + n * 8, k = n * 26 % 74; p.piege("Broyé entre deux murs", r, 74, 1, (i, t) -> etau(i, 3, v, v + 4, 0, 5, tour(t, k, 74), SOMBRE, OBSIDIENNE)); }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 14, false);
            murs(c, r, PLAT, 3, 6, 46, 7, false);
            plafond(c, r, PLAT, 3, 6, 46, 7, true);
            Bati b = r.sur(c);
            for (int n = 0; n < 5; n++) { int v = 8 + n * 8; marque(c, r, PLAT, 3, v, v + 4, argile(14)); for (int q = -1; q <= 1; q += 2) b.boite(q * 5, 1, v, q * 7, 5, v + 4, OBSIDIENNE).boite(q * 4, 1, v, q * 4, 5, v + 4, CENDRE).boite(q * 4, 6, v, q * 4, 6, v + 4, OR); }
        });
    }

    private void radeaux(Bati r) {
        droite(r, BOUT, v -> v > 43 ? 6 : v < 7 ? 0 : hauteur(v), 0);
        for (int[] q : RADEAUX) p.dalle(r, q[0] - 1, q[2], q[1], q[0], q[1] + 1, OBSIDIENNE);
        decor(c -> {
            Bati b = r.sur(c);
            for (int[] q : RADEAUX) if (q[1] % 3 == 2) b.boite(q[0], q[2] - 3 , q[1], q[0], MER - 4 - b.y, q[1], CENDRE);
            b.boite(-2, 6, 44, 2, 6, 47, SOMBRE);
            for (int n = 0; n < 9; n++) { int u = (n % 2 == 0 ? 1 : -1) * (8 + n % 3), v = 7 + n * 5, h = 3 + n * 4 % 9; for (int e = MER - 4 - b.y; e < h; e++) { b.bloc(u, e, v, e > h - 3 ? OBSIDIENNE : CENDRE); if (e < h - 4) b.bloc(u + 1, e, v, SOMBRE).bloc(u, e, v + 1, CENDRE).bloc(u - 1, e, v, NETHER).bloc(u, e, v - 1, SOMBRE); } }
        });
    }

    private static int hauteur(int v) { int h = 0; for (int[] q : RADEAUX) if (v >= q[1]) h = q[2]; return h; }

    private void flammes(Bati r) {
        droite(r, BOUT, PLAT, 0);
        p.bord(r, 5, 6, 43);
        for (int n = 0; n < 2; n++) { int k = n * 81; p.piege("Une vague de feu", r, 162, 3, (i, t) -> { int q = tour(t, k, 162) / 3; if (q < 42) flambee(i, 2, 45 - q, 2, 0, 3); if (q == 0) i.son(0, 2, 45, Sound.GHAST_FIREBALL, 1.4f, .5f); }); }
        decor(c -> {
            sol(c, r, PLAT, 4, 6, 46, 12, false);
            murs(c, r, PLAT, 4, 6, 46, 6, false);
            plafond(c, r, PLAT, 4, 6, 46, 6, true);
            Bati b = r.sur(c);
            // Des niches de deux blocs, une de chaque côté tour à tour ; ailleurs, les murs collent au couloir.
            for (int v = 6; v <= 46; v++) for (int q = -1; q <= 1; q += 2) { boolean niche = (v - 9) % 7 < 2 && v > 8 && v < 44 && ((v - 9) / 7 % 2 == 0) == (q > 0); if (!niche) b.boite(q * 3, 1, v, q * 4, 6, v, v % 7 == 1 ? OBSIDIENNE : SOMBRE); else b.boite(q * 3, 0, v, q * 4, 0, v, OR).boite(q * 3, 4, v, q * 4, 6, v, SOMBRE).bloc(q * 4, 3, v, LUEUR); }
            b.boite(-2, 1, 46, 2, 1, 46, AIR);
        });
    }

    private void forge(Bati r) {
        droite(r, BOUT, PLAT, 3);
        for (int n = 0; n < 7; n++) { int v = 8 + n * 5, k = n * 27; boolean g = n % 2 == 0; p.piege("Une coulée de lave", r, 78, 1, (i, t) -> { rideau(i, g ? -3 : 0, g ? 0 : 3, v, v + 1, 0, 8, tour(t, k, 78), 24, LAVE); rideau(i, g ? 1 : -3, g ? 3 : -1, v, v + 1, 0, 8, tour(t, k + 39, 78), 24, LAVE); }); }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 12, false);
            murs(c, r, PLAT, 3, 6, 46, 9, true);
            Bati b = r.sur(c);
            for (int n = 0; n < 7; n++) { int v = 8 + n * 5; b.boite(-4, 9, v - 1, 4, 10, v + 2, SOMBRE).boite(-3, 9, v, 3, 9, v + 1, LAVE).boite(-4, 9, v, -4, 9, v + 1, OR).boite(4, 9, v, 4, 9, v + 1, OR).boite(-3, 8, v, 3, 8, v + 1, AIR); marque(c, r, PLAT, 3, v, v + 1, CENDRE); }
            for (int v : new int[] { 13, 23, 33, 43 }) for (int q = -1; q <= 1; q += 2) b.boite(q * 6, -1, v - 1, q * 8, 0, v + 1, SOMBRE).bloc(q * 7, 1, v, de(Material.ANVIL)).boite(q * 7, -2, v, q * 7, MER - 4 - b.y, v, OBSIDIENNE);
        });
    }

    private void tresor(Bati r) {
        s = DORE;
        droite(r, BOUT, PLAT, 3);
        int[] haut = { 1, 1, 2, 3, 3, 2 };
        for (int n = 0; n < 9; n++) { int v = 8 + n * 4, k = n * 28; p.piege("Un rayon", r, 84, 14, (i, t) -> { int h = haut[tour(t, k, 84) / 14]; i.masse(-3, h, v, 3, h, v, verre(14)); }); }
        decor(c -> {
            sol(c, r, PLAT, 3, 6, 46, 14, false);
            murs(c, r, PLAT, 3, 6, 46, 7, false);
            plafond(c, r, PLAT, 3, 6, 46, 7, false);
            Bati b = r.sur(c);
            for (int n = 0; n < 9; n++) { int v = 8 + n * 4; for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 4, 4, v, REDSTONE).boite(q * 4, 5, v, q * 4, 5, v, OR); marque(c, r, PLAT, 3, v, v, argile(14)); }
            for (int v = 10; v < 44; v += 8) for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 1, v, q * 4, 3, v, OR).bloc(q * 4, 2, v, de(v % 16 == 10 ? Material.DIAMOND_BLOCK : Material.EMERALD_BLOCK));
        });
        s = NOIR;
    }

    private void pans(Bati r) {
        Profil h = v -> v < 44 ? 0 : Math.min(2, v - 43);
        droite(r, BOUT, h, 3);
        for (int n = 0; n < 4; n++) { int k = n * 50, u = TROUS[n]; p.piege("Un mur qui avance", r, 200, 5, (i, t) -> { int q = tour(t, k, 200) / 5; if (q < 37) pan(i, 3, 43 - q, 0, 5, u, 1, SOMBRE, OR); if (q % 2 == 0 && q < 37) i.son(0, 1, 43 - q, Sound.STEP_STONE, 1, .4f); }); }
        decor(c -> {
            sol(c, r, h, 3, 6, 46, 10, false);
            murs(c, r, PLAT, 3, 6, 45, 6, true);
            Bati b = r.sur(c);
            for (int q = -1; q <= 1; q += 2) b.boite(q * 4, 0, 6, q * 4, 0, 44, OR);
            b.boite(-4, 6, 6, 4, 8, 6, SOMBRE).boite(-4, 6, 43, 4, 8, 43, SOMBRE).bloc(0, 7, 6, OR).bloc(0, 7, 43, OR);
        });
    }

    // Un pont de poutres qui s'ouvrent l'une après l'autre, puis le tunnel.
    private void tunnel(Bati r) {
        droite(r, 36, PLAT, 1);
        for (int n = 0; n < 10; n++) { int v = 7 + n * 3, k = n * 31 % 96; p.piege("Une poutre qui cède", r, 96, 3, (i, t) -> trappe(i, -1, v, 1, v + 2, 0, tour(t, k, 96), 20, 36, argile(1))); }
        decor(c -> {
            Bati b = r.sur(c);
            b.boite(-3, 0, 14, 3, 6, 42, AIR).boite(-2, -6, 14, 2, -1, 37, AIR);
            for (int v = 6; v <= 36; v++) b.boite(-1, 0, v, 1, 0, v, (v - 7) / 3 % 2 == 0 ? argile(7) : CENDRE);
            b.boite(-2, 0, 37, 2, 0, 42, SOMBRE).boite(-2, -1, 37, 2, -1, 42, SOMBRE);
            for (int v = 16; v <= 40; v += 6) { b.boite(-3, 1, v, -3, 6, v, OBSIDIENNE).boite(3, 1, v, 3, 6, v, OBSIDIENNE).boite(-3, 7, v, 3, 7, v, OBSIDIENNE).bloc(0, 6, v, LUEUR); }
            for (int v = 6; v <= 37; v++) for (int q = -1; q <= 1; q += 2) b.bloc(q * 2, -1, v, SOMBRE).bloc(q * 2, 0, v, GRILLE);
        });
    }

    private void cheminee() {
        s = NOIR;
        Bati r = r(-13, 72, 0, 0);
        int[][] ch = new int[CHEMINEE + 4][];
        ch[0] = pt(0, 0, 0);
        for (int k = 0; k <= CHEMINEE; k++) { int[] q = pierre(k); ch[k + 1] = pt(q[2], q[1], q[0] + 13); }
        ch[CHEMINEE + 2] = pt(0, 22, 5); ch[CHEMINEE + 3] = pt(0, 22, 2);
        p.etape(r, 6, 6, 8, ch).arche(r(-11, CRATERE, 0, 2), 1, 3);
        for (int g = 0; g < 2; g++) {
            int f = g;
            p.piege("Dans la cheminée", r(0, 72, 0, 1), 100, 2, (i, t) -> {
                for (int k = 0; k <= CHEMINEE; k++) if (k % 3 == f) { int[] q = pierre(k); int z = tour(t, f * 50, 100); if (z < 72) i.boite(-q[0], q[1], q[2], 1 - q[0], q[1], q[2] + 1, z >= 54 && z / 4 % 2 == 0 ? argile(0) : f == 0 ? MAGMA : ROUGE); }
            });
        }
        // La lave monte et redescend, à chaque fois sur le même tour des pierres (400 = 4 fois 100) : quand elle finit de
        // descendre, la première pierre va revenir. Elle s'arrête sous la deuxième pierre fixe, où l'on peut souffler.
        // Elle est pleine : là où l'on ne voit pas de lave, on ne meurt pas.
        p.piege("Rattrapé par la lave", r(0, 72, 0, 1), 400, 5, (i, t) -> {
            int q = tour(t, 90, 400), h = Math.min(LAVE_HAUT, q < 150 ? -1 - q / 10 : q < 350 ? (q - 290) / 10 + (q < 290 ? 0 : 1) : LAVE_HAUT - (q - 350) / 10);
            if (q == 235 || q == 265) i.son(0, 0, 0, Sound.LAVA_POP, 3, .5f);
            if (q >= 235 && q < 290) i.particules(0, Math.max(h, -5) + 1, 0, org.bukkit.Effect.LAVA_POP, 12, 4, 0);
            if (h < -4) return;
            for (int v = -10; v <= 10; v++) {
                int g = 99, d = -99;
                for (int u = -10; u <= 10; u++) {
                    if (Math.hypot(u, v) > 10.4) continue;
                    boolean seuil = u >= 8 && Math.abs(v) <= 2;
                    if (!seuil) { g = Math.min(g, u); d = Math.max(d, u); }
                    for (int e = -5; e <= (seuil ? Math.min(h, -2) : h); e++) if (!appui(-u, e, v, h, t)) i.bloc(u, e, v, LAVE);
                }
                i.mort(g, v, d, v, -5, h + .85, .3);
            }
        });
        decor(c -> {
            for (int y = 66; y <= CRATERE + 12; y++) { int h = y; c.disque(dx, y, 0, 10.4, (x, z, d) -> h < 67 ? LAVE : AIR); if (y < CRATERE) c.disque(dx, y, 0, 11.6, (x, z, d) -> d <= 10.4 ? null : c.alea(x * 5 + h, z) < .2 ? NETHER : h % 7 == 0 ? OBSIDIENNE : CENDRE); }
            Bati b = new Bati(c, dx, 72, 0, 1, 0, 0, 1);
            b.boite(-15, 0, -2, -8, 0, 2, SOMBRE).boite(-15, -1, -2, -8, -1, 2, OBSIDIENNE);
            b.boite(-15, 1, -2, -10, 5, 2, AIR);
            for (int k = 0; k <= CHEMINEE; k++) { int[] q = pierre(k); if (k % 3 == 2) b.boite(q[0] - 1, q[1], q[2], q[0], q[1], q[2] + 1, OBSIDIENNE); }
            b.boite(-10, 22, -1, -7, 22, 1, SOMBRE);
            portail(r(-11, CRATERE, 0, 2).sur(c), NOIR, 1, 3);
        });
    }

    // Ce que la lave ne recouvre pas : les pierres fixes, et la pierre qui affleure, sur laquelle quelqu'un peut se tenir.
    private static boolean appui(int x, int e, int z, int h, int t) {
        for (int k = 0; k <= CHEMINEE; k++) { int[] q = pierre(k); if ((k % 3 == 2 || e == h && tour(t, k % 3 * 50, 100) < 72) && e == q[1] && x >= q[0] - 1 && x <= q[0] && z >= q[2] && z <= q[2] + 1) return true; }
        return false;
    }

    private void bord() {
        Bati r = r(-15, CRATERE, 0, 3);
        p.etape(r, 3, 4, 8, pt(0, 0, 0), pt(0, 0, 15), pt(30, 0, 15), pt(30, 0, 1)).arche(r(15, CRATERE, -2, 1), 1, 3);
        for (int n = 0; n < BOMBES.length; n++) { int[] q = BOMBES[n]; int k = n * 29 % 76; p.piege("Une bombe volcanique", r, 76, 1, (i, t) -> tir(i, 15, 2, 0, q[0], q[1], 0, 9, tour(t, k, 76), 34, NETHER)); }
        decor(c -> {
            for (int x = -17; x <= 17; x++) for (int z = -17; z <= 17; z++) { int m = Math.max(Math.abs(x), Math.abs(z)); if (m < 13 && Math.hypot(x, z) < 11.7) continue; if (m == 17 && Math.min(Math.abs(x), Math.abs(z)) > 15) continue; c.bloc(x + dx, CRATERE, z, m == 13 || m == 17 ? OBSIDIENNE : choix(c, NOIR.sol(), x, 0, z)); c.bloc(x + dx, CRATERE - 1, z, SOMBRE); if (m == 17 || m == 13 && Math.abs(z) > 2) c.bloc(x + dx, CRATERE + 1, z, (x + z) % 6 == 0 ? OBSIDIENNE : GRILLE); }
            for (int k = 0; k < 4; k++) { int a = k < 2 ? -17 : 17, o = k % 2 == 0 ? -17 : 17; c.boite(a + dx, CRATERE, o, a + dx, CRATERE + 4, o, OBSIDIENNE); c.bloc(a + dx, CRATERE + 5, o, NETHER); c.bloc(a + dx, CRATERE + 6, o, Material.FIRE); }
            // Au sud, la couronne s'arrête : on ne la fait pas à l'envers.
            for (int q : new int[] { -15, 15 }) c.boite(q - 1 + dx, CRATERE + 1, 3, q + 1 + dx, CRATERE + 3, 3, GRILLE);
            c.boite(17 + dx, CRATERE + 1, -1, 17 + dx, CRATERE + 1, 1, AIR);
            portail(r(15, CRATERE, -2, 1).sur(c), NOIR, 1, 3);
        });
    }

    private void dragon(Bati r) {
        s = DORE;
        droite(r, BOUT, PLAT, 4);
        p.piege("Le souffle du dragon", r, 126, 2, (i, t) -> {
            if (t == 10) i.son(0, 5, 44, Sound.ENDERDRAGON_GROWL, 2, .8f);
            if (t >= 10 && t < 40 && t % 6 == 0) i.particules(0, 6, 45, org.bukkit.Effect.LAVA_POP, 6, 1, 0);
            if (t < 40 || t >= 78) return;
            int bout = Math.max(8, 44 - (t - 38) * 3);
            for (int v = bout; v <= 44; v++) for (int u = -4; u <= 4; u++) if (!abri(u, v)) { i.bloc(u, 1, v, FEU).mort(u, v, u, v, 1, 2.8, .25); if ((u + v) % 2 == 0) i.bloc(u, 2, v, FEU); }
            if (t == 40) i.son(0, 5, 44, Sound.GHAST_SCREAM, 2, .6f);
        });
        decor(c -> {
            Bati b = r.sur(c);
            sol(c, r, PLAT, 4, 3, 50, 0, true); sol(c, r, PLAT, 2, -2, 2, 0, false);
            for (int v = 3; v <= 50; v++) { int l = 3 - Math.abs(Math.floorMod(v, 16) - 8) / 3; for (int e = -2; e > -2 - Math.max(1, l); e--) b.boite(-3, e, v, 3, e, v, SOMBRE); }
            for (int[] q : STELES) b.boite(q[0], 1, q[1], q[0] + 1, 3, q[1], OBSIDIENNE).boite(q[0], 4, q[1], q[0] + 1, 4, q[1], OR).boite(q[0], 0, q[1] - 2, q[0] + 1, 0, q[1] - 1, OR);
            for (int v = 8; v < 44; v += 12) for (int q = -1; q <= 1; q += 2) for (int e = 0; e < 9; e++) b.bloc(q * (6 + e / 3), e, v, e > 6 ? QUARTZ : OBSIDIENNE);
            tete(b.a(0, 0, 47));
        });
    }

    // Derrière une stèle, sur deux blocs, le feu ne passe pas.
    private static boolean abri(int u, int v) { for (int[] q : STELES) if (u >= q[0] && u <= q[0] + 1 && v < q[1] && v >= q[1] - 2 || u >= q[0] && u <= q[0] + 1 && v == q[1]) return true; return false; }

    // La tête du dragon : l'arrivée est entre ses pattes.
    private static void tete(Bati b) {
        B peau = argile(15), ecaille = CHARBON, oeil = REDSTONE;
        b.boite(-3, 1, 0, -3, 5, 3, peau).boite(3, 1, 0, 3, 5, 3, peau).boite(-4, 1, -1, -4, 1, 2, ecaille).boite(4, 1, -1, 4, 1, 2, ecaille);
        b.boite(-4, 5, -3, 4, 5, 4, ecaille).boite(-3, 6, -4, 3, 6, 4, NETHER).boite(-4, 7, -1, 4, 10, 5, peau).boite(-3, 7, -5, 3, 8, -1, peau).boite(-3, 11, 0, 3, 11, 5, ecaille);
        for (int u = -3; u <= 3; u += 2) b.bloc(u, 6, -5, QUARTZ).bloc(u, 5, -4, QUARTZ);
        b.boite(-3, 9, -2, -2, 9, -2, oeil).boite(2, 9, -2, 3, 9, -2, oeil).bloc(-2, 9, -5, ecaille).bloc(2, 9, -5, ecaille);
        for (int q = -1; q <= 1; q += 2) { for (int k = 0; k < 7; k++) b.boite(q * (4 + k / 3), 11 + k, 3 + k, q * (4 + k / 3), 12 + k, 4 + k, QUARTZ); for (int k = 0; k < 14; k++) for (int e = 0; e < 10 - k / 2; e++) b.bloc(q * (5 + k), 8 + k / 2 - e + (k % 4 == 0 ? 1 : 0), 7, k % 4 == 0 ? ecaille : argile(14)); }
        b.boite(-2, 5, 5, 2, 9, 12, peau).boite(-3, 0, 4, 3, 0, 8, OR).bloc(0, 1, 6, de(Material.DIAMOND_BLOCK));
        b.boite(-2, 1, -1, 2, 4, 3, AIR);
    }

    private void terrain(Chantier c) {
        ile(c, dx, 92, (x, z) -> {
            double m = contour(c, x, z, 88), d = Math.hypot(x, z) + (c.bruit(x * .15, z * .15) - .5) * 5;
            if (m > 1) return null;
            int bas = MER - 8 - (int) ((1 - m) * 26 * (.6 + c.bruit(x * .07, z * .07) * .8));
            int cone = d < 17 ? CRATERE - 1 : (int) (CRATERE - 1 - (d - 17) * 1.7);
            int haut = Math.max(cone, m > .8 ? MER + 1 + (int) ((m - .8) * 60 * c.relief(x * .09, z * .09)) : c.bruit(x * .12 + 30, z * .12) > .7 ? MER : MER - 3);
            return new int[] { haut, bas };
        }, CENDRE, argile(7), SOMBRE);
        for (int x = -92; x <= 92; x++) for (int z = -92; z <= 92; z++) {
            double m = contour(c, x, z, 88), d = Math.hypot(x, z);
            if (m > 1) continue;
            for (int y = MER - 2; y <= MER; y++) if (c.vide(x + dx, y, z)) c.bloc(x + dx, y, z, LAVE);
            // Des coulées sur les pentes.
            double a = Math.atan2(z, x);
            if (d > 17 && d < 40 && c.bruit(a * 3 + 40, d * .06) > .68) for (int y = CRATERE; y > MER; y--) if (!c.vide(x + dx, y, z)) { c.bloc(x + dx, y, z, c.alea(x, z) < .6 ? MAGMA : NETHER); break; }
        }
    }
}
