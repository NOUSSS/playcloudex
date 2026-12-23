package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.tour;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun : une montagne gelée. On part du col, on descend en lacets par le lac, la mine, les sources chaudes,
// la scierie et le village, jusqu'au drakkar du port. Douze étapes, douze pièges.
final class Cimes {
    static final int MER_Y = 57;           // le niveau de la mer

    static final Bati[] R = {
        Bati.route(-48, 108, -56, 0), Bati.route(0, 106, -56, 0), Bati.route(48, 106, -56, 1), Bati.route(48, 96, -28, 2), Bati.route(0, 93, -28, 2), Bati.route(-48, 93, -28, 1),
        Bati.route(-48, 85, 0, 0), Bati.route(0, 76, 0, 0), Bati.route(48, 82, 0, 1), Bati.route(48, 76, 28, 2), Bati.route(0, 61, 28, 2), Bati.route(-48, 61, 56, 0) };
    static final Bati QUAI = Bati.route(-48, 61, 28, 1);      // la fin de l'étape 11, après le coude

    // La hauteur du chemin à la distance v du départ de l'étape.
    static int col(int v) { return v < 40 ? 0 : -Math.min(2, v - 39); }
    static int grotte(int v) { return v < 6 ? 0 : -Math.min(10, (v - 6) * 10 / 15 + 1); }
    static int corde(int v) { return v < 10 ? 0 : v < 16 ? -1 : v < 23 ? -2 : -3; }
    static int rails(int v) { return v < 9 ? 0 : v < 12 ? -(v - 8) : v < 15 ? -3 : v < 18 ? -3 - (v - 14) : v < 21 ? -6 : -6 - Math.min(2, v - 20); }
    static int sources(int v) { return -(v < 11 ? 0 : v < 13 ? v - 10 : v < 21 ? 2 : v < 24 ? 2 + v - 20 : v < 31 ? 5 : v < 33 ? 5 + v - 30 : v < 40 ? 7 : Math.min(9, 7 + v - 39)); }
    static int glissoire(int v) { return v < 10 ? 0 : Math.min(6, (v - 10) / 5 + 1); }
    static int scierie(int v) { return -(v < 10 ? 0 : v < 12 ? v - 9 : v < 15 ? 2 : v < 17 ? 2 + v - 14 : v < 20 ? 4 : Math.min(6, 4 + v - 19)); }
    static int rue(int v) { return v < 9 ? 0 : -Math.min(15, (v - 9) / 7 * 3 + Math.min(3, (v - 9) % 7 + 1)); }

    static final int[] COULOIRS = { 10, 15, 21, 26, 33 }, BARILS = { 11, 19, 27, 35 }, HERSES = { 7, 14, 21, 28, 35 };
    // Les plaques du lac : u, v du coin, deux sur deux.
    static final int[][] PLAQUES = { { 0, 7 }, { 1, 9 }, { 2, 11 }, { 2, 14 }, { 0, 16 }, { -2, 18 }, { -3, 25 }, { -3, 27 }, { -1, 29 }, { 1, 31 }, { 2, 34 }, { 0, 36 }, { -1, 38 } };
    // Les glaçons : u, v, retard.
    static final int[][] GLACONS = { { -3, 5, 0 }, { 2, 5, 24 }, { -1, 5, 40 }, { -2, 8, 12 }, { 1, 8, 34 }, { -3, 11, 26 }, { 2, 11, 0 }, { 0, 11, 44 }, { -2, 14, 14 }, { 1, 14, 30 }, { -3, 17, 44 }, { 2, 17, 8 }, { -1, 17, 22 }, { -2, 20, 0 }, { 1, 20, 28 } };
    // Les trous des sources : rangée v, sur toute la largeur du chemin.
    static final int[] EVENTS = { 8, 15, 18, 27, 35, 38 };
    // Dans une rangée : de u à u, retard. Une sur deux est décalée, pour qu'aucune ligne droite ne passe.
    static final int[][] TROUS = { { -3, -2, 0 }, { 0, 0, 38 }, { 2, 3, 0 } }, TROUS2 = { { -3, -3, 0 }, { -1, -1, 38 }, { 1, 1, 38 }, { 3, 3, 0 } };
    // Les caisses où l'on se met à l'abri : u, v, hauteur.
    static final int[][] CAISSES = { { 2, 16, 1 }, { 1, 17, 2 }, { 2, 17, 2 }, { -2, 27, 1 }, { -2, 28, 2 }, { -1, 28, 2 }, { 1, 37, 1 }, { 1, 38, 2 }, { 2, 38, 2 } }, CAISSES2 = { { -1, 12, 1 }, { -1, 13, 2 }, { -2, 13, 2 } };
    static final int[] RAMES = { 42, 47, 52 };

    static final B BOIS = de(Material.LOG, 1), NOIR = de(Material.LOG_2, 1), ANDESITE = de(Material.STONE, 5), VIVE = de(Material.ICE), BARRE = de(Material.IRON_FENCE), BARRIERE = de(Material.SPRUCE_FENCE), FEU = de(Material.FIRE),
        CUIVRE = argile(1), VIDE = Chantier.AIR, LAMPE = de(Material.GLOWSTONE), ACIER = de(Material.IRON_BLOCK);
    static final Material M_SAPIN = Material.SPRUCE_WOOD_STAIRS, M_NOIR = Material.DARK_OAK_STAIRS, M_PAVE = Material.COBBLESTONE_STAIRS, M_BRIQUE = Material.SMOOTH_STAIRS;

    static int[] pt(int u, int h, int v) { return new int[] { u, h, v }; }

    static boolean caisse(int[][] l, int u, int h, int v) { for (int[] q : l) if (q[0] == u && q[1] == v && h <= q[2]) return true; return false; }

    static Piste piste() {
        Piste p = new Piste();
        p.porte(R[0], 5, 4, 6);
        // 1. Le col : des boules de neige dévalent les couloirs.
        p.etape(R[0], pt(0, 0, 0), pt(0, 0, 39), pt(0, -2, 43)).arche(R[0].a(0, -2, 43), 2, 4).bord(R[0], 2, 8, 39);
        for (int n = 0; n < COULOIRS.length; n++) {
            int v = COULOIRS[n], r = n * 18;
            p.piege("Une boule de neige", R[0], 48, 2, (i, t) -> {
                int k = tour(t, r, 48) / 2, u = k - 13;
                if (u > 9) return;
                int h = u < -3 ? 1 - u - 3 : u <= 4 ? 1 : 1 - (u - 4) * (u - 4) / 2;
                Piege.boule(i, u, h, v, k, NEIGE, laine(0));
                if (k == 0) i.son(-8, 6, v, Sound.DIG_SNOW, 1.4f, .5f);
                if (k % 4 == 0) i.son(u, h, v, Sound.STEP_SNOW, 1, .6f).particules(u, h + .5, v, org.bukkit.Effect.SNOW_SHOVEL, 6, .8, .05);
            });
        }
        // 2. Le lac : les plaques cèdent.
        p.etape(R[1], pt(0, 0, 0), pt(0, 0, 7), pt(2, 0, 12), pt(-2, 0, 19), pt(-3, 0, 26), pt(2, 0, 34), pt(0, 0, 40), pt(0, 0, 43)).arche(R[1].a(0, 0, 43), 2, 4).bord(R[1], 5, 8, 39);
        for (int[] q : PLAQUES) p.dalle(R[1], q[0], 0, q[1], q[0] + 1, q[1] + 1);
        // 3. La grotte aux glaçons.
        p.etape(R[2], 8, 5, 12, pt(0, 0, 0), pt(0, 0, 5), pt(0, -10, 20), pt(0, -10, 23)).arche(R[2].a(0, -10, 23), 2, 4);
        p.piege("Un glaçon", R[2], 44, 1, (i, t) -> {
            for (int[] q : GLACONS) { int s = grotte(q[1] + 1); Piege.glacon(i, q[0], q[1], s, grotte(q[1]) + 7, tour(t, q[2], 44), GLACE, VIVE); }
        });
        // 4. Le pont de corde : les planches tombent et reviennent en vague, on court avec celles qui tiennent.
        p.etape(R[3], pt(0, 0, 0), pt(0, 0, 9), pt(0, -3, 23), pt(0, -3, 43)).arche(R[3].a(0, -3, 43), 2, 4).bord(R[3], 1, 9, 39);
        p.piege("Dans la crevasse", R[3], 88, 2, (i, t) -> {
            for (int v = 8; v <= 39; v++) {
                int k = tour(t, v * 4, 88);
                if (k >= 60) continue;
                for (int u = -1; u <= 1; u++) i.bloc(u, corde(v), v, k >= 50 ? de(Material.WOOD, 2) : u == 0 ? SAPIN : CHENE_NOIR);
            }
            if (t % 8 == 0) i.son(0, -2, 8 + t / 4 % 32, Sound.DIG_WOOD, .6f, .6f);
        });
        // 5. La mine : la poudre saute.
        p.etape(R[4], 8, 5, 9, pt(0, 0, 0), pt(0, 0, 43)).arche(R[4].a(0, 0, 43), 2, 4);
        for (int n = 0; n < BARILS.length; n++) { int v = BARILS[n], r = n * 27; p.piege("La dynamite", R[4], 72, 1, (i, t) -> Piege.poudre(i, 3, 3, v, 2, 0, tour(t, r, 72), FEU)); }
        // 6. Les galeries : des wagons traversent.
        p.etape(R[5], 8, 5, 12, pt(0, 0, 0), pt(0, 0, 8), pt(0, -8, 22), pt(0, -8, 23)).arche(R[5].a(0, -8, 23), 2, 4);
        for (int n = 0; n < 3; n++) {
            int v = 7 + n * 6, sens = n % 2 == 0 ? 1 : -1, r = n * 13, h = rails(v);
            p.piege("Un wagon", R[5], 34, 1, (i, t) -> {
                int k = tour(t, r, 34), tete = k - 20;
                if (k == 0) i.son(-sens * 6, h + 1, v, Sound.NOTE_PLING, .8f, .8f);
                if (k == 8) i.son(-sens * 6, h + 1, v, Sound.MINECART_INSIDE, .8f, 1.2f);
                if (tete < -7 || tete > 13) return;
                for (int q = 0; q < 6; q++) { int a = tete - q; if (a < -7 || a > 7 || q == 2) continue; i.masse(sens * a, h + 1, v, sens * a, h + 1, v + 1, de(Material.IRON_BLOCK)); i.masse(sens * a, h + 2, v, sens * a, h + 2, v + 1, q < 2 ? CHARBON : de(Material.GOLD_ORE)); }
            });
        }
        // 7. Les sources chaudes.
        p.etape(R[6], pt(0, 0, 0), pt(0, 0, 10), pt(0, -9, 41), pt(0, -9, 43)).arche(R[6].a(0, -9, 43), 2, 4);
        for (int n = 0; n < EVENTS.length; n++) {
            int v = EVENTS[n], r = n * 19; boolean impaire = n % 2 == 1;
            p.piege("Un geyser", R[6], 76, 2, (i, t) -> {
                for (int[] q : impaire ? TROUS2 : TROUS) Piege.geyser(i, q[0], q[1], v, v + 1, sources(v), tour(t, r + q[2], 76), EAU);
            });
        }
        // 8. La glissoire : les troncs dévalent, on saute par-dessus.
        p.etape(R[7], pt(0, 0, 0), pt(0, 0, 9), pt(0, 6, 36), pt(0, 6, 43)).arche(R[7].a(0, 6, 43), 2, 4).bord(R[7], 2, 7, 40);
        for (int n = 0; n < 3; n++) {
            int r = n * 40;
            p.piege("Un tronc", R[7], 120, 2, (i, t) -> {
                int k = tour(t, r, 120) / 2, v = 39 - k;
                if (v < 7) return;
                Piege.rouler(i, Cimes::glissoire, -2, 2, v, 0, k, de(Material.LOG, 1 | 8), de(Material.LOG, 1 | 8));
                if (k % 3 == 0) i.son(0, glissoire(v) + 1, v, Sound.DIG_WOOD, .9f, .5f);
            });
        }
        // 9. Les scies.
        p.etape(R[8], 8, 5, 9, pt(0, 0, 0), pt(0, 0, 9), pt(0, -6, 21), pt(0, -6, 23)).arche(R[8].a(0, -6, 23), 2, 4).bord(R[8], 4, 6, 21);
        for (int n = 0; n < 3; n++) {
            int v = 8 + n * 5, h = scierie(v), r = n * 12;
            p.piege("Une scie", R[8], 60, 2, (i, t) -> {
                double a = (t + r) / 60.0 * 2 * Math.PI;
                Piege.scie(i, (int) Math.round(Math.sin(a) * 3.2), h + 1, v, t / 2, ACIER, de(Material.QUARTZ_BLOCK));
                if (t % 30 == 0) i.son(0, h + 1, v, Sound.MINECART_BASE, .5f, 1.8f);
            });
        }
        // 10. La rue du village et ses herses.
        p.etape(R[9], pt(0, 0, 0), pt(0, 0, 8), pt(0, -15, 41), pt(0, -15, 43)).arche(R[9].a(0, -15, 43), 2, 4).bord(R[9], 3, 6, 40);
        for (int n = 0; n < HERSES.length; n++) { int v = HERSES[n], r = n * 21 + 10; p.piege("Une herse", R[9], 66, 1, (i, t) -> Piege.herse(i, 2, rue(v), v, 5, tour(t, r, 66), BARRE)); }
        // 11. Le quai : la mer passe par-dessus.
        p.etape(R[10], pt(0, 0, 0), pt(0, 0, 48), pt(-24, 0, 48)).arche(QUAI.a(0, 0, 23), 2, 4);
        p.piege("Emporté par la mer", R[10], 130, 2, (i, t) -> Piege.vague(i, -5, 5, 7, 43, t, 84, 124, (u, h, v) -> u < 5 && u > -5 && (Math.abs(u) < 4 || h > 1 && v % 8 != 1) && !caisse(CAISSES, u, h, v), EAU));
        p.piege("Emporté par la mer", QUAI, 130, 2, (i, t) -> Piege.vague(i, -5, 5, 5, 19, tour(t, 40, 130), 84, 124, (u, h, v) -> u < 5 && u > -5 && (Math.abs(u) < 4 || h > 1) && !caisse(CAISSES2, u, h, v), EAU));
        // 12. Le drakkar : les bômes tournent, les rames balaient.
        p.etape(R[11], pt(0, 0, 0), pt(0, 1, 12), pt(0, 1, 78), pt(0, 3, 84)).arche(R[11].a(0, 3, 84), 1, 3).bord(R[11], 5, 21, 74);
        for (int n = 0; n < 2; n++) {
            int v = n == 0 ? 28 : 66, periode = n == 0 ? 96 : 76, sens = n == 0 ? 1 : -1;
            p.piege("La bôme", R[11], periode, 2, (i, t) -> {
                for (int b = 0; b < 2; b++) Piege.barre(i, 0, 2, v, 1, 5.2, sens * (t / (double) periode + b * .5) * 2 * Math.PI, b == 0 ? OR : ACACIA);
                if (t % (periode / 4) == 0) i.son(0, 2, v, Sound.STEP_WOOD, 1, .5f);
            });
        }
        for (int n = 0; n < RAMES.length; n++) {
            int v = RAMES[n], r = n * 14;
            p.piege("Une rame", R[11], 56, 1, (i, t) -> {
                for (int s = -1; s <= 1; s += 2) {
                    int k = tour(t, r + (s > 0 ? 28 : 0), 56), l = k < 8 ? k < 4 ? 1 : 0 : k < 12 ? (k - 7) * 2 : k < 22 ? 6 : k < 28 ? 28 - k : 0;
                    for (int q = 0; q < l; q++) i.masse(s * (5 - q), 2, v, s * (5 - q), 2 + (q > l - 3 && l > 3 ? 1 : 0), v, q > l - 3 && l > 3 ? argile(14) : ACACIA);
                    if (k == 8) i.son(s * 4, 2, v, Sound.IRONGOLEM_THROW, .7f, .7f);
                }
            });
        }
        new Mines(p, -Acte.ECART);
        new Forteresse(p, Acte.ECART);
        return p;
    }

    // ---------- construction ----------

    static void construire(Chantier c, Piste p) {
        int[][] h = relief(c);
        terrain(c, h);
        col(c); lac(c); grotte(c); crevasse(c); mine(c); galeries(c); sources(c); glissoire(c); scierie(c); village(c); quai(c); drakkar(c);
        for (int i = 0; i < 12; i++) { if (i < 11) portail(p.arches.get(i).r().sur(c)); if (i > 0) refuge(R[i].sur(c)); }
        foret(c, h);
        p.construire(c, GLACE, Material.STONE_PLATE);
    }

    static final int D = 88;                                   // demi-taille de la montagne

    static double pente(double z) {
        double[][] k = { { -90, 118 }, { -76, 128 }, { -64, 113 }, { -56, 107 }, { -28, 94 }, { 0, 81 }, { 28, 69 }, { 40, 60 }, { 50, 51 }, { 90, 48 } };
        for (int i = 0; i + 1 < k.length; i++) if (z <= k[i + 1][0]) { double t = (z - k[i][0]) / (k[i + 1][0] - k[i][0]); return k[i][1] + (k[i + 1][1] - k[i][1]) * Math.max(0, t); }
        return 48;
    }

    // La hauteur du sol, de D en D : une pente du nord au sud, pliée autour du chemin.
    static int[][] relief(Chantier c) {
        int n = 2 * D + 1;
        double[][] h = new double[n][n], pres = new double[n][n], cible = new double[n][n];
        for (double[] l : pres) java.util.Arrays.fill(l, 99);
        // genre 0 : le sol porte le chemin ; 1 : il passe par-dessus ; 2 : une crevasse.
        int[][] genre = new int[n][n];
        suivre(R[0], -6, 48, 4, 0, Cimes::col, pres, cible, genre); suivre(R[1], 0, 48, 7, 0, v -> v > 5 && v < 42 ? -4 : 0, pres, cible, genre);
        suivre(R[2], 0, 4, 4, 0, v -> 0, pres, cible, genre); suivre(R[2], 5, 21, 7, 1, v -> grotte(v) + 11, pres, cible, genre); suivre(R[2], 23, 28, 4, 0, v -> -10, pres, cible, genre);
        suivre(R[3], 0, 7, 4, 0, v -> 0, pres, cible, genre); suivre(R[3], 9, 39, 6, 2, v -> -26 + Math.abs(v - 24) / 2, pres, cible, genre); suivre(R[3], 41, 48, 4, 0, v -> -3, pres, cible, genre);
        suivre(R[4], 0, 4, 4, 0, v -> 0, pres, cible, genre); suivre(R[4], 6, 41, 7, 1, v -> 9, pres, cible, genre); suivre(R[4], 43, 48, 4, 0, v -> 0, pres, cible, genre);
        suivre(R[5], 0, 4, 4, 0, v -> 0, pres, cible, genre); suivre(R[5], 6, 21, 9, 1, v -> rails(v) + 9, pres, cible, genre); suivre(R[5], 23, 28, 4, 0, v -> -8, pres, cible, genre);
        suivre(R[6], 0, 48, 13, 0, Cimes::sources, pres, cible, genre); suivre(R[7], 0, 48, 4, 0, Cimes::glissoire, pres, cible, genre);
        suivre(R[8], 0, 28, 7, 0, Cimes::scierie, pres, cible, genre); suivre(R[9], 0, 48, 12, 0, Cimes::rue, pres, cible, genre);
        suivre(R[10], 0, 52, 5, 0, v -> -1, pres, cible, genre);
        int[][] r = new int[n][n];
        for (int x = -D; x <= D; x++) for (int z = -D; z <= D; z++) {
            double nat = pente(z) + (c.relief(x * .06, z * .06) - .5) * 16 + (z < -62 ? (c.bruit(x * .11, z * .11) - .3) * 14 : 0), d = pres[x + D][z + D];
            if (z > 40) nat = Math.min(nat, pente(z) + 3 + (Math.abs(x) > 62 ? (Math.abs(x) - 62) * .5 : 0));
            if (d <= 1) nat = cible[x + D][z + D]; else if (d < 9) { double k = (d - 1) / 8; k = k * k * (3 - 2 * k); nat = cible[x + D][z + D] * (1 - k) + nat * k; }
            // Le bord : une falaise qui rentre sous la montagne.
            double m = Idole.bord(x, z) + (c.bruit(x * .13, z * .13) - .5) * 6;
            r[x + D][z + D] = m > 83 ? 0 : (int) Math.round(nat);
        }
        return r;
    }

    // Le long d'une étape : la distance de chaque colonne au bord du chemin (demi-largeur « demi »), et sa hauteur.
    static void suivre(Bati b, int v0, int v1, int demi, int genre, Piege.Profil f, double[][] pres, double[][] cible, int[][] g) {
        for (int v = v0; v <= v1; v++) for (int x = -demi - 10; x <= demi + 10; x++) for (int w = -10; w <= 10; w++) {
            if (w != 0 && v != v0 && v != v1) continue;
            int wx = b.wx(x, v + (v == v0 ? -Math.abs(w) : Math.abs(w))) + D, wz = b.wz(x, v + (v == v0 ? -Math.abs(w) : Math.abs(w))) + D;
            if (wx < 0 || wz < 0 || wx > 2 * D || wz > 2 * D) continue;
            double d = Math.hypot(Math.max(0, Math.abs(x) - demi), w);
            if (d < pres[wx][wz] || d == 0 && genre == 0) { pres[wx][wz] = d; cible[wx][wz] = b.y + f.en(v) - (genre == 0 ? 1 : 0); g[wx][wz] = genre; }
        }
    }

    static int ht(int[][] h, int x, int z) { return Math.abs(x) > D || Math.abs(z) > D ? 0 : h[x + D][z + D]; }

    static void terrain(Chantier c, int[][] h) {
        for (int x = -D; x <= D; x++) for (int z = -D; z <= D; z++) {
            int y1 = ht(h, x, z);
            if (y1 == 0) continue;
            double m = Idole.bord(x, z);
            int fond = MER_Y - 8 - (int) ((1 - m / 84) * 24 * (.6 + c.bruit(x * .07 + 40, z * .07) * .8)), bas = Math.min(Math.min(ht(h, x - 1, z), ht(h, x + 1, z)), Math.min(ht(h, x, z - 1), ht(h, x, z + 1)));
            boolean raide = y1 - bas > 2 || Math.max(Math.max(ht(h, x - 1, z), ht(h, x + 1, z)), Math.max(ht(h, x, z - 1), ht(h, x, z + 1))) - y1 > 3;
            for (int y = Math.max(fond, Math.min(y1 - 5, bas - 1)); y <= y1; y++) c.bloc(x, y, z, y > y1 - 2 && !raide ? y1 < MER_Y ? de(Material.GRAVEL) : NEIGE : roche(c, x, y, z));
            for (int y = fond; y < fond + 3; y++) c.bloc(x, y, z, PIERRE);
            if (y1 < MER_Y) {
                for (int y = y1 + 1; y <= MER_Y; y++) c.bloc(x, y, z, EAU);
                // La banquise au bord, quelques plaques au large.
                double b = c.relief(x * .09 + 30, z * .09);
                if (m > 78) { c.boite(x, fond, z, x, MER_Y + 1 + (int) (c.alea(x, z) * 2.5), z, m > 80 ? GLACE : NEIGE); } else if (b > .6 && !(z > 47 && z < 65 && x > -44 && x < 46)) c.bloc(x, MER_Y, z, b > .66 ? NEIGE : GLACE);
            } else if (!raide && c.alea(x, z) < .5) c.bloc(x, y1 + 1, z, Material.SNOW, (int) (c.alea(x + 9, z) * 3));
        }
    }

    // La roche : des veines d'andésite, de la glace bleue dans les creux.
    static B roche(Chantier c, int x, int y, int z) {
        double b = c.bruit(x * .12 + y * .21, z * .12 - y * .17), a = Chantier.alea(c.graine + y * 31L, x, z);
        return b > .74 ? GLACE : b < .3 ? a < .4 ? PAVE : ANDESITE : a < .12 ? PAVE : a < .3 ? ANDESITE : PIERRE;
    }

    // ---------- le chemin ----------

    interface Sol { B en(int u, int v); }

    static void voie(Bati b, Piege.Profil sol, int demi, int v0, int v1, Material marches, Sol s, int vide) {
        for (int v = v0; v <= v1; v++) {
            int h = sol.en(v), avant = v > v0 ? sol.en(v - 1) : h;
            for (int u = -demi; u <= demi; u++) {
                B q = s.en(u, v);
                b.bloc(u, h, v, q).bloc(u, h - 1, v, q);
                for (int k = 1; k <= vide; k++) b.bloc(u, h + k, v, VIDE);
                if (h > avant) b.marche(u, h, v, marches, Bati.FOND, false); else if (h < avant) b.marche(u, h + 1, v, marches, Bati.DEVANT, false);
            }
        }
    }

    static B planches(int u, int v) { return Math.floorMod(v, 4) == 0 ? CHENE_NOIR : SAPIN; }

    static B paves(Chantier c, Bati b, int u, int v) { double a = c.alea(b.wx(u, v), b.wz(u, v)); return a < .4 ? ANDESITE : a < .7 ? PAVE : a < .9 ? BRIQUE : de(Material.STONE, 6); }

    // Où l'on revient : un rond de pierre, quatre braseros.
    static void refuge(Bati b) {
        for (int u = -4; u <= 4; u++) for (int v = -4; v <= 4; v++) {
            double d = Math.hypot(u, v);
            if (d > 4.6) continue;
            b.bloc(u, 0, v, d > 3.6 ? BRIQUE : d < 1.5 ? CHENE_NOIR : paves(b.c, b, u, v)).bloc(u, -1, v, PAVE);
            for (int h = 1; h <= 4; h++) b.bloc(u, h, v, VIDE);
        }
        for (int s : new int[] { -3, 3 }) for (int v : new int[] { -3, 3 }) if (b.vide(s, 1, v)) b.bloc(s, 0, v, BRIQUE).bloc(s, 1, v, de(Material.COBBLE_WALL)).bloc(s, 2, v, LAMPE).bloc(s, 3, v, de(Material.STEP, 3));
    }

    // Un portail de bois : deux troncs, un linteau, deux poutres croisées en têtes de dragon.
    static void portail(Bati b) {
        for (int s : new int[] { -1, 1 }) {
            b.boite(s * 3, 0, 0, s * 3, 6, 0, NOIR);
            b.bloc(s * 3, 7, 0, OR);
            for (int k = 0; k < 4; k++) b.marche(s * (3 - k), 6 + k, 0, M_NOIR, s < 0 ? Bati.DROITE : Bati.GAUCHE, false).marche(s * (3 - k), 5 + k, 0, M_NOIR, s < 0 ? Bati.GAUCHE : Bati.DROITE, true);
        }
        b.boite(-2, 5, 0, 2, 5, 0, NOIR).boite(-2, 6, 0, 2, 6, 0, laine(14)).boite(-1, 7, 0, 1, 7, 0, laine(14)).bloc(0, 7, 0, OR).bloc(0, 8, 0, laine(14)).bloc(0, 9, 0, NOIR).bloc(0, 10, 0, OR);
        b.boite(-2, 0, 0, 2, 0, 0, NOIR);
        for (int u = -2; u <= 2; u++) for (int h = 1; h <= 4; h++) for (int v = -2; v <= 2; v++) if (v != 0) b.bloc(u, h, v, VIDE);
    }

    // Une maison de bois debout, au toit raide : la porte en v0, le faîte dans le sens de v.
    static void maison(Bati b, int u0, int u1, int v0, int v1, int haut, int pied, Material toit, B mur) {
        for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) {
            boolean bu = u == u0 || u == u1, bv = v == v0 || v == v1;
            for (int h = pied; h <= 0; h++) if (bu || bv || h == 0) b.bloc(u, h, v, h == 0 ? NOIR : PAVE);
            for (int h = 1; h <= haut; h++) b.bloc(u, h, v, bu && bv ? NOIR : bu || bv ? h == 2 && Math.floorMod(bu ? v - v0 : u - u0, 3) == 2 ? verre(4) : mur : VIDE);
        }
        int a = u0 - 1, e = u1 + 1, h = haut;
        // Deux de haut par bloc : un toit de stavkirke.
        for (; a < e; a++, e--, h += 2) for (int v = v0 - 1; v <= v1 + 1; v++) {
            boolean pignon = v == v0 || v == v1;
            b.bloc(a, h, v, de(Material.WOOD, 5)).bloc(e, h, v, de(Material.WOOD, 5)).marche(a, h + 1, v, toit, Bati.DROITE, false).marche(e, h + 1, v, toit, Bati.GAUCHE, false);
            if (pignon) for (int u = a + 1; u < e; u++) b.bloc(u, h, v, mur).bloc(u, h + 1, v, mur);
        }
        if (a == e) for (int v = v0 - 1; v <= v1 + 1; v++) b.bloc(a, h, v, de(Material.WOOD, 5)).bloc(a, h + 1, v, de(Material.WOOD_STEP, 5));
        for (int v : new int[] { v0 - 1, v1 + 1 }) b.bloc((a + e) / 2, h + 2, v, de(Material.DARK_OAK_FENCE)).bloc((a + e) / 2, h + 3, v, OR);
        b.boite((u0 + u1) / 2, 1, v0, (u0 + u1) / 2, 2, v0, VIDE).bloc((u0 + u1) / 2, haut + 1, v0, LAMPE).bloc((u0 + u1) / 2, haut + 1, v1, LAMPE);
    }

    static void banniere(Bati b, int u, int h, int v, int couleur) { b.boite(u, h, v, u, h + 6, v, NOIR).bloc(u, h + 7, v, OR); for (int k = 0; k < 4; k++) b.boite(u, h + 3 + k % 4, v + 1, u, h + 3 + k % 4, v + (k == 0 ? 1 : 2), laine(k == 2 ? 0 : couleur)); }

    // ---------- les étapes ----------

    static void col(Chantier c) {
        Bati b = R[0].sur(c);
        // Le départ : une cour de fortin, son mur et sa tour de guet.
        for (int u = -5; u <= 5; u++) for (int v = -6; v <= 6; v++) { b.bloc(u, 0, v, paves(c, b, u, v)).bloc(u, -1, v, PAVE); for (int h = 1; h < 8; h++) b.bloc(u, h, v, VIDE); }
        for (int v = -6; v <= 6; v++) for (int s : new int[] { -6, 6 }) { int h = v % 4 == 0 ? 5 : 4; b.boite(s, -4, v, s, h, v, v % 4 == 0 ? BRIQUE : paves(c, b, s, v)); if (v % 2 == 0) b.bloc(s, h + 1, v, PAVE); }
        for (int u = -6; u <= 6; u++) { b.boite(u, -4, -7, u, 5, -7, Math.abs(u) == 6 ? BRIQUE : paves(c, b, u, -7)); if (u % 2 == 0) b.bloc(u, 6, -7, PAVE); }
        b.boite(-6, 5, 6, 6, 5, 6, NOIR).boite(-6, 6, 6, 6, 6, 6, de(Material.STEP, 3)).boite(-6, 1, 6, -6, 5, 6, NOIR).boite(6, 1, 6, 6, 5, 6, NOIR);
        for (int s : new int[] { -4, 4 }) { b.etendard(s, -6, 5, 1, 1, laine(14), laine(0), OR); b.bloc(s, 5, 5, LAMPE); b.bloc(s + (s > 0 ? 1 : -1), 1, -5, PAILLE); }
        maison(b.a(0, 0, -7).couche(), -7, -2, -3, 3, 6, -6, M_NOIR, SAPIN);
        voie(b, Cimes::col, 2, 7, 42, M_PAVE, (u, v) -> c.alea(b.wx(u, v), b.wz(u, v)) < .6 ? NEIGE : paves(c, b, u, v), 5);
        for (int v = 7; v <= 41; v++) {
            boolean couloir = false;
            for (int k : COULOIRS) if (Math.abs(v - k) <= 1) couloir = true;
            if (!couloir) { b.bloc(3, col(v), v, PAVE).bloc(3, col(v) + 1, v, v % 3 == 0 ? BOIS : BARRIERE); if (v % 9 == 0) b.bloc(3, col(v) + 2, v, LAMPE); }
            for (int u = 3; u <= 5; u++) if (couloir) { b.bloc(u, 0, v, u == 3 ? NEIGE : VIDE); for (int h = 1; h < 5; h++) b.bloc(u, h, v, VIDE); }
            // La paroi, et les couloirs de glace d'où tombent les boules.
            for (int u = -3; u >= -15; u--) {
                int h = couloir ? -u - 3 : -u - 1 + (int) (c.bruit(v * .4, u * .4) * 5);
                if (u < -13 && couloir) h = 16;
                b.boite(u, -2, v, u, h, v, couloir ? u % 2 == 0 ? GLACE : NEIGE : roche(c, b.wx(u, v), h, b.wz(u, v)));
                if (!couloir) b.bloc(u, h, v, NEIGE);
                for (int k = h + 1; k < (couloir ? h + 5 : h + 12); k++) b.bloc(u, k, v, VIDE);
                if (couloir && u < -10) b.bloc(u, h + 5, v, roche(c, u, h, v)).bloc(u, h + 6, v, NEIGE);
            }
        }
        for (int k : COULOIRS) for (int w = -1; w <= 1; w++) for (int u = -2; u <= 2; u++) b.bloc(u, 0, k + w, NEIGE);
    }

    static boolean ilot(int u, int v) { return Math.hypot(u + 2.5, v - 22) < 2.4 || v < 7 || v > 39; }

    static void lac(Chantier c) {
        Bati b = R[1].sur(c);
        for (int v = 4; v <= 43; v++) for (int u = -9; u <= 9; u++) {
            double bord = Math.abs(u) + c.bruit(v * .3, u * .2) * 3;
            if (bord > 8.5 && !(Math.abs(u) < 3)) continue;
            for (int h = 0; h < 8; h++) b.bloc(u, h, v, VIDE);
            boolean ferme = ilot(u, v) && Math.abs(u) < 5;
            b.bloc(u, -4, v, PIERRE).boite(u, -3, v, u, -2, v, EAU).bloc(u, -1, v, VIDE);
            if (ferme) b.boite(u, -3, v, u, -1, v, GLACE).bloc(u, 0, v, NEIGE);
            // La glace épaisse des rives, qu'on ne peut pas rejoindre d'un saut.
            else if (bord > 7) { int h = 2 + (int) (c.alea(u, v) * 2); b.boite(u, -3, v, u, h, v, GLACE).bloc(u, h, v, NEIGE); }
        }
        // Un trou de pêcheur et sa cabane, des aiguilles de glace.
        for (int[] q : new int[][] { { -8, 12, 7 }, { 8, 20, 6 }, { -8, 34, 9 }, { 8, 30, 5 }, { 7, 8, 5 }, { -7, 20, 5 } }) for (int k = 0; k < q[2]; k++) { b.bloc(q[0], k, q[1], GLACE); if (k < q[2] / 2) b.bloc(q[0] + 1, k, q[1], GLACE).bloc(q[0], k, q[1] + 1, GLACE).bloc(q[0], k, q[1] - 1, VIVE); }
        b.bloc(-3, 1, 21, BARRIERE).bloc(-3, 2, 21, LAMPE);
    }

    static void grotte(Chantier c) {
        Bati b = R[2].sur(c);
        for (int v = 4; v <= 22; v++) { int s = grotte(v); for (int u = -5; u <= 5; u++) for (int h = -1; h <= 9; h++) {
            double r = Math.hypot(u / 4.6, (h - 2) / 6.2);
            if (r < 1 && Math.abs(u) < 4 && h > 0 && h < 8) b.bloc(u, s + h, v, VIDE); else b.bloc(u, s + h, v, h > 7 && c.alea(b.wx(u, v), b.wz(u, v)) < .4 ? VIVE : c.bruit(v * .5 + h, u * .5) > .6 ? NEIGE : GLACE);
        } }
        voie(b, Cimes::grotte, 3, 4, 22, M_BRIQUE, (u, v) -> Math.abs(u) == 3 ? GLACE : c.alea(b.wx(u, v), b.wz(u, v)) < .5 ? BRIQUE : ANDESITE, 6);
        for (int v = 6; v <= 20; v += 5) for (int s : new int[] { -4, 4 }) b.bloc(s, grotte(v) + 4, v, MER).bloc(s, grotte(v) + 1, v, MER);
        for (int[] q : GLACONS) for (int a = 0; a < 2; a++) for (int o = 0; o < 2; o++) b.bloc(q[0] + a, grotte(q[1]) + 8, q[1] + o, verre(3)).bloc(q[0] + a, grotte(q[1] + o), q[1] + o, (a + o) % 2 == 0 ? BRIQUE : verre(3));
        // La bouche de la grotte.
        for (int u = -6; u <= 6; u++) for (int h = 0; h <= 10; h++) if (Math.hypot(u / 4.6, (h - 1) / 6.6) >= 1) b.bloc(u, h, 5, roche(c, u, h, 5)).bloc(u, h, 6, roche(c, u, h, 6));
        for (int u = -4; u <= 4; u += 2) b.boite(u, 6 - Math.abs(u) / 3, 4, u, 7, 4, GLACE);
    }

    static void crevasse(Chantier c) {
        Bati b = R[3].sur(c);
        voie(b, v -> 0, 1, 4, 7, M_SAPIN, Cimes::planches, 4); voie(b, v -> -3, 1, 40, 42, M_SAPIN, Cimes::planches, 4);
        for (int v = 7; v <= 40; v++) for (int s : new int[] { -2, 2 }) {
            int h = v < 8 ? 0 : v > 39 ? -3 : corde(v);
            b.bloc(s, h + 1, v, BARRIERE).bloc(s, h + 2, v, BARRIERE);
            if (v % 8 == 0) b.bloc(s, h, v, BOIS).bloc(s, h + 3, v, LAMPE);
        }
        for (int v : new int[] { 6, 41 }) for (int s : new int[] { -2, 2 }) { int h = v < 9 ? 0 : -3; b.boite(s, h - 4, v, s, h + 5, v, NOIR).bloc(s, h + 6, v, OR); }
        b.boite(-2, 5, 6, 2, 5, 6, NOIR).boite(-2, 2, 41, 2, 2, 41, NOIR);
        // Des aiguilles de glace au fond.
        for (int n = 0; n < 26; n++) { int u = c.hasard.nextInt(13) - 6, v = 12 + c.hasard.nextInt(26), l = 4 + c.hasard.nextInt(9); for (int k = 0; k < l; k++) { b.bloc(u, -24 + k, v, GLACE); if (k < l / 2) b.bloc(u + 1, -24 + k, v, GLACE).bloc(u, -24 + k, v + 1, NEIGE).bloc(u - 1, -24 + k, v, GLACE); } }
    }

    static void mine(Chantier c) {
        Bati b = R[4].sur(c);
        for (int v = 5; v <= 42; v++) for (int u = -4; u <= 4; u++) for (int h = -1; h <= 6; h++) {
            boolean creux = Math.abs(u) < 4 && h > 0 && h < 6 - (Math.abs(u) == 3 ? 1 : 0);
            double a = Chantier.alea(c.graine + h * 7L, u, v);
            b.bloc(u, h, v, creux ? VIDE : a < .05 ? de(Material.COAL_ORE) : a < .08 ? de(Material.IRON_ORE) : a < .1 ? de(Material.GOLD_ORE) : a < .115 ? de(Material.DIAMOND_ORE) : a < .5 ? PIERRE : a < .75 ? ANDESITE : PAVE);
        }
        for (int v = 6; v <= 41; v++) {
            for (int u = -2; u <= 2; u++) b.bloc(u, 0, v, u == 0 ? de(Material.GRAVEL) : c.alea(u, v) < .5 ? PAVE : SAPIN);
            boolean baril = false; for (int k : BARILS) if (v == k || v == k + 1) baril = true;
            if (baril) for (int u = -2; u <= 2; u++) b.bloc(u, 0, v, argile(14));
            if (v % 8 == 7) { for (int s : new int[] { -3, 3 }) b.boite(s, 1, v, s, 4, v, NOIR); b.boite(-3, 5, v, 3, 5, v, de(Material.LOG_2, 1 | (b.ux != 0 ? 4 : 8))).bloc(-2, 4, v, BARRIERE).bloc(2, 4, v, BARRIERE).bloc(0, 5, v, LAMPE); }
        }
        for (int k : BARILS) for (int s : new int[] { -3, 3 }) for (int o = 0; o < 2; o++) b.bloc(s, 0, k + o, CHARBON);
        for (int v : new int[] { 5, 42 }) { for (int s : new int[] { -3, 3 }) b.boite(s, 0, v, s, 5, v, NOIR); b.boite(-3, 5, v, 3, 5, v, NOIR).bloc(0, 4, v, LAMPE).boite(-2, 1, v, 2, 3, v, VIDE); }
    }

    static void galeries(Chantier c) {
        Bati b = R[5].sur(c);
        for (int v = 5; v <= 22; v++) { int s = rails(v); for (int u = -4; u <= 4; u++) for (int h = -1; h <= 7; h++) b.bloc(u, s + h, v, Math.abs(u) < 4 && h > 0 && h < 6 ? VIDE : Chantier.alea(h, u, v) < .1 ? de(Material.GOLD_ORE) : roche(c, b.wx(u, v), s + h, b.wz(u, v))); }
        voie(b, Cimes::rails, 1, 4, 22, M_SAPIN, Cimes::planches, 4);
        for (int v = 5; v <= 22; v++) for (int s : new int[] { -1, 1 }) for (int u = 2; u < 4; u++) b.bloc(s * u, rails(v), v, de(Material.GRAVEL));
        for (int n = 0; n < 3; n++) {
            int v = 7 + n * 6, h = rails(v);
            for (int u = -9; u <= 9; u++) for (int w = v; w <= v + 1; w++) {
                b.bloc(u, h, w, Math.floorMod(u, 2) == 0 ? CHENE_NOIR : ACIER);
                if (Math.abs(u) > 3) b.bloc(u, h + 1, w, Math.abs(u) > 8 ? CHARBON : VIDE).bloc(u, h + 2, w, Math.abs(u) > 8 ? CHARBON : VIDE).bloc(u, h + 3, w, NOIR).bloc(u, h - 1, w, PIERRE);
            }
            for (int s : new int[] { -4, 4 }) for (int k = 0; k < 4; k++) b.bloc(s, h + k, v - 1, NOIR).bloc(s, h + k, v + 2, NOIR);
            b.bloc(-3, h + 4, v, LAMPE).bloc(3, h + 4, v + 1, LAMPE).bloc(-4, h + 3, v, argile(14)).bloc(4, h + 3, v, argile(14)).bloc(-4, h + 3, v + 1, argile(14)).bloc(4, h + 3, v + 1, argile(14));
        }
    }

    // De grands bassins aux anneaux de couleur, comme les sources d'Islande.
    static void sources(Chantier c) {
        Bati b = R[6].sur(c);
        for (int v = 4; v <= 42; v++) for (int u = -14; u <= 14; u++) { int s = sources(v); b.bloc(u, s - 1, v, c.alea(b.wx(u, v), b.wz(u, v)) < .5 ? argile(0) : GRES_LISSE); for (int h = 0; h < 5; h++) b.bloc(u, s + h, v, VIDE); if (Math.abs(u) > 3) { b.bloc(u, s, v, Math.abs(u) > 12 ? NEIGE : argile(0)); if (sources(v + 1) < s) b.boite(u, s - 3, v, u, s - 1, v, argile(12)); } }
        for (int[] q : new int[][] { { -9, 8, 5 }, { 9, 7, 5 }, { -9, 18, 5 }, { 9, 17, 5 }, { 9, 27, 4 }, { -9, 28, 5 }, { -8, 37, 4 }, { 9, 37, 5 } }) {
            int s = sources(q[1]);
            for (int u = -6; u <= 6; u++) for (int v = -6; v <= 6; v++) {
                double d = Math.hypot(u, v * 1.1) + c.bruit((q[0] + u) * .5, (q[1] + v) * .5) - .5;
                if (d > q[2] || Math.abs(q[0] + u) < 4 || sources(q[1] + v) != s) continue;
                b.bloc(q[0] + u, s, q[1] + v, d > q[2] - 1 ? argile(1) : d > q[2] - 1.8 ? argile(4) : d > q[2] - 2.5 ? argile(5) : EAU).bloc(q[0] + u, s - 1, q[1] + v, d > 1.8 ? de(Material.PRISMARINE) : MER);
            }
        }
        voie(b, Cimes::sources, 3, 4, 42, Material.QUARTZ_STAIRS, (u, v) -> c.alea(b.wx(u, v), b.wz(u, v)) < .7 ? QUARTZ : GRES_LISSE, 6);
        for (int v = 4; v <= 42; v++) for (int s : new int[] { -4, 4 }) b.bloc(s, sources(v), v, QUARTZ).bloc(s, sources(v) + 1, v, de(Material.BIRCH_FENCE));
        // Des congères ferment le passage à côté du chemin.
        for (int u = 4; u <= 16; u++) for (int s : new int[] { -u, u }) for (int v = 4; v <= 5; v++) { int h = 3 + (int) (c.alea(s, v) * 2); b.boite(s, -1, v, s, h, v, GLACE).bloc(s, h, v, NEIGE); }
        for (int n = 0; n < EVENTS.length; n++) for (int[] q : n % 2 == 1 ? TROUS2 : TROUS) for (int u = q[0]; u <= q[1]; u++) for (int w = EVENTS[n]; w <= EVENTS[n] + 1; w++) b.bloc(u, sources(EVENTS[n]), w, q[2] > 0 ? argile(9) : argile(3)).bloc(u, sources(EVENTS[n]) - 1, w, MER);
    }

    static void glissoire(Chantier c) {
        Bati b = R[7].sur(c);
        voie(b, Cimes::glissoire, 2, 4, 42, M_SAPIN, (u, v) -> Math.abs(u) == 2 ? CHENE_NOIR : SAPIN, 6);
        for (int v = 6; v <= 41; v++) for (int s : new int[] { -3, 3 }) { int h = glissoire(v); b.boite(s, h - 3, v, s, h + 2, v, v % 6 == 0 ? NOIR : BOIS); if (v % 6 == 0) b.bloc(s, h + 3, v, LAMPE); }
        // Des piles de troncs de chaque côté.
        for (int v = 9; v < 40; v += 8) for (int s : new int[] { -1, 1 }) for (int k = 0; k < 3; k++) for (int u = 5 + k / 2; u <= 9 - (k + 1) / 2; u++) b.boite(s * u, glissoire(v) + k, v, s * u, glissoire(v) + k, v + 4, de(Material.LOG, 1 | (b.vx != 0 ? 4 : 8)));
        // D'où partent les troncs : la gueule d'un hangar, au-dessus du portail.
        b.boite(-4, 6, 38, -3, 11, 41, NOIR).boite(3, 6, 38, 4, 11, 41, NOIR).boite(-4, 11, 38, 4, 12, 41, CHENE_NOIR).toit(-4, 4, 38, 41, 13, M_SAPIN, SAPIN, BOIS);
        for (int u = -2; u <= 2; u++) for (int h = 7; h <= 10; h++) for (int v = 38; v <= 41; v++) b.bloc(u, h, v, VIDE);
    }

    static void scierie(Chantier c) {
        Bati b = R[8].sur(c);
        for (int v = 4; v <= 22; v++) for (int u = -7; u <= 7; u++) { int s = scierie(v); b.bloc(u, s, v, Math.abs(u) > 2 ? SAPIN : planches(u, v)).bloc(u, s - 1, v, CHENE_NOIR); for (int h = s + 1; h <= 7; h++) b.bloc(u, h, v, VIDE); }
        voie(b, Cimes::scierie, 7, 4, 22, M_SAPIN, Cimes::planches, 6);
        for (int v : new int[] { 5, 11, 17, 22 }) for (int s : new int[] { -7, 7 }) { b.boite(s, scierie(v) - 2, v, s, 7, v, NOIR); b.boite(-7, 7, v, 7, 7, v, NOIR).bloc(0, 6, v, LAMPE); }
        b.toit(-7, 7, 5, 22, 8, M_NOIR, CHENE_NOIR, SAPIN);
        for (int n = 0; n < 3; n++) { int v = 8 + n * 5, h = scierie(v); for (int u = -7; u <= 7; u++) b.bloc(u, h, v, Math.abs(u) > 6 ? OR : CHARBON).bloc(u, h, v - 1, argile(14)); }
        for (int v = 6; v <= 21; v++) for (int s : new int[] { -4, 4 }) if (v % 5 != 3) b.bloc(s, scierie(v) + 1, v, v % 5 == 0 ? BOIS : BARRIERE);
        for (int s : new int[] { -6, 6 }) for (int v : new int[] { 10, 15, 20 }) b.boite(s, scierie(v) + 1, v, s, scierie(v) + 2, v + 1, de(Material.LOG, 1 | (b.vx != 0 ? 4 : 8)));
        // La roue à aubes.
        for (int a = -7; a <= 7; a++) for (int o = -7; o <= 7; o++) { double d = Math.hypot(a, o); if (d < 7.3 && (d > 5.8 || a == 0 || o == 0 || Math.abs(a) == Math.abs(o))) b.boite(9, 1 + a, 14 + o, 10, 1 + a, 14 + o, d > 5.8 ? CHENE_NOIR : SAPIN); }
        b.boite(8, 1, 14, 11, 1, 14, NOIR);
    }

    static void village(Chantier c) {
        Bati b = R[9].sur(c);
        // Les maisons, qui descendent avec la rue.
        for (int[] q : new int[][] { { 1, 6, 12, 6 }, { 1, 16, 23, 5 }, { 1, 27, 33, 6 }, { 1, 36, 40, 4 }, { -1, 7, 12, 4 }, { -1, 16, 24, 5 }, { -1, 28, 34, 4 } }) {
            int s = rue((q[1] + q[2]) / 2);
            Bati m = b.a(q[0] * 5, s, 0);
            maison(q[0] > 0 ? m : m.miroir(), 0, 6, q[1], q[2], q[3], -12, q[2] % 2 == 0 ? M_NOIR : M_SAPIN, q[1] % 3 == 0 ? SAPIN : argile(q[1] % 2 == 0 ? 14 : 0));
        }
        voie(b, Cimes::rue, 2, 4, 42, M_PAVE, (u, v) -> paves(c, b, u, v), 7);
        for (int v = 5; v <= 42; v++) for (int s : new int[] { -1, 1 }) for (int u = 3; u <= 4; u++) { int h = rue(v); b.bloc(s * u, h, v, PAVE).bloc(s * u, h - 1, v, PIERRE); if (u == 3) b.bloc(s * u, h + 1, v, v % 2 == 0 ? de(Material.COBBLE_WALL) : NEIGE); }
        for (int v : HERSES) {
            int h = rue(v);
            for (int s : new int[] { -1, 1 }) for (int w = v - 1; w <= v + 1; w++) for (int u = 3; u <= 4; u++) b.boite(s * u, h - 2, w, s * u, h + 10, w, w == v ? NOIR : u == 3 ? BRIQUE : PAVE);
            for (int w = v - 1; w <= v + 1; w += 2) b.boite(-2, h + 6, w, 2, h + 9, w, BRIQUE).boite(-1, h + 7, w, 1, h + 8, w, laine(14)).bloc(0, h + 8, w, OR);
            for (int u = -4; u <= 4; u++) for (int w = v - 1; w <= v + 1; w++) if (Math.floorMod(u + w, 2) == 0) b.bloc(u, h + 11, w, BRIQUE); else b.bloc(u, h + 10, w, PAVE);
            for (int u = -2; u <= 2; u++) b.bloc(u, h, v, argile(14));
            b.bloc(-3, h + 4, v - 1, LAMPE).bloc(3, h + 4, v - 1, LAMPE);
        }
    }

    static void quai(Chantier c) {
        Bati b = R[10].sur(c), q = QUAI.sur(c);
        voie(b, v -> 0, 4, 4, 51, M_SAPIN, (u, v) -> Math.abs(u) == 4 ? BRIQUE : planches(u, v), 5);
        for (int v = -4; v <= 22; v++) for (int u = -4; u <= 4; u++) { q.bloc(u, 0, v, Math.abs(u) == 4 ? BRIQUE : planches(u, v)).bloc(u, -1, v, PAVE); if (v > 4) for (int h = 1; h < 5; h++) q.bloc(u, h, v, VIDE); for (int y = -2; y > -10; y--) if (Math.abs(u) == 4 && v % 4 == 0) q.bloc(u, y, v, BOIS); }
        for (int v = 7; v <= 43; v++) for (int s : new int[] { -4, 4 }) b.bloc(s, 1, v, v % 5 == 0 ? BOIS : de(Material.COBBLE_WALL)); 
        for (int v = 5; v <= 19; v++) for (int s : new int[] { -4, 4 }) q.bloc(s, 1, v, v % 5 == 0 ? BOIS : de(Material.COBBLE_WALL));
        for (int[] k : CAISSES) for (int h = 1; h <= k[2]; h++) b.bloc(k[0], h, k[1], h == k[2] ? ACACIA : CHENE_NOIR);
        for (int[] k : CAISSES2) for (int h = 1; h <= k[2]; h++) q.bloc(k[0], h, k[1], h == k[2] ? ACACIA : CHENE_NOIR);
        // Le coude, hors d'eau : une marche plus haut on souffle.
        for (int v = 9; v <= 40; v += 8) for (int s : new int[] { -4 }) b.boite(s, 1, v, s, 4, v, BOIS).bloc(s, 5, v, LAMPE);
        // Deux grues, des filets, des barques.
        for (int v : new int[] { 14, 34 }) { b.boite(-6, -8, v, -6, 10, v, NOIR).boite(-6, 10, v, -13, 10, v, BOIS).boite(-12, 5, v, -12, 9, v, BARRIERE).boite(-13, 3, v - 1, -11, 4, v + 1, CHENE_NOIR); for (int k = 1; k < 4; k++) b.bloc(-6 - k, 10 - (4 - k), v, BARRIERE); }
        for (int[] k : new int[][] { { -12, 22 }, { -16, 30 } }) for (int u = -2; u <= 2; u++) for (int v = -4; v <= 4; v++) { double d = Math.hypot(u / 2.4, v / 4.6); if (d < 1) b.bloc(k[0] + u, -4, k[1] + v, SAPIN).bloc(k[0] + u, -3, k[1] + v, d > .66 ? CHENE_NOIR : VIDE); }
        for (int v : new int[] { 10, 22, 32 }) maison(b.a(6, 0, 0), 0, 6, v, v + 6, 4, -8, v == 22 ? M_NOIR : M_SAPIN, v == 22 ? argile(14) : SAPIN);
        for (int v = 7; v <= 39; v++) for (int h = 1; h < 4; h++) b.bloc(5, h, v, VIDE);
    }

    static double coque(double v) { return v < 8 ? 0 : v < 22 ? 5.6 * Math.sin((v - 8) / 14 * Math.PI / 2) : v > 74 ? 5.6 * Math.cos(Math.min(1, (v - 74) / 14) * Math.PI / 2) : 5.6; }

    static void drakkar(Chantier c) {
        Bati b = R[11].sur(c);
        for (int v = 4; v <= 12; v++) for (int u = -1; u <= 1; u++) b.bloc(u, v < 9 ? 0 : 1, v, SAPIN).bloc(u, (v < 9 ? 0 : 1) + 1, v, VIDE).bloc(u, (v < 9 ? 0 : 1) + 2, v, VIDE);
        b.marches(-1, 9, 1, 9, 1, M_SAPIN, Bati.FOND, false);
        for (int v = 8; v <= 88; v++) {
            double l = coque(v);
            int leve = (int) Math.round(Math.pow(Math.max(0, Math.max(20 - v, v - 76)) / 12.0, 2) * 7);
            for (int u = -7; u <= 7; u++) {
                double a = Math.abs(u);
                if (a > l + .5) continue;
                for (int h = -5; h <= 1; h++) { double w = l * Math.sqrt(Math.max(0, (h + 6) / 7.0)); if (a <= w + .5) b.bloc(u, h, v, h == 1 ? planches(u, v) : h % 2 == 0 ? CHENE_NOIR : SAPIN); }
                if (a > l - .6) b.boite(u, 1, v, u, 2 + leve, v, v % 2 == 0 ? CHENE_NOIR : ACACIA);
            }
            // Les boucliers le long du bord.
            if (v > 22 && v < 74 && v % 4 != 1) for (int s : new int[] { -7, 7 }) b.boite(s, 1, v, s, 2, v, v % 4 == 3 ? OR : laine(v / 4 % 2 == 0 ? 14 : 0));
        }
        // La passerelle d'embarquement coupe le bordage.
        for (int u = -1; u <= 1; u++) for (int v = 9; v <= 20; v++) { b.bloc(u, 1, v, SAPIN); for (int h = 2; h < 6; h++) b.bloc(u, h, v, VIDE); }
        b.marches(-1, 9, 1, 9, 1, M_SAPIN, Bati.FOND, false);
        // Deux mâts, leurs voiles rayées, les bômes à leur pied.
        for (int n = 0; n < 2; n++) {
            int v = n == 0 ? 28 : 66;
            b.boite(0, 1, v, 0, 30, v, BOIS).bloc(0, 31, v, OR);
            for (int u = -9; u <= 9; u++) { b.bloc(u, 28, v, de(Material.LOG, 1 | (b.ux != 0 ? 4 : 8))); for (int h = 9; h < 28; h++) { int creux = (int) Math.round(3 * Math.sin((h - 8) / 20.0 * Math.PI) * Math.cos(u / 11.0 * Math.PI / 2)); boolean soleil = Math.hypot(u, h - 19) < 4.3; b.bloc(u, h, v + 1 + creux, laine(soleil ? Math.hypot(u, h - 19) < 2.6 ? 14 : 4 : Math.floorMod(u + 10, 5) < 2 ? 14 : 0)); if (creux > 0 && h > 9) b.bloc(u, h, v + creux, laine(soleil ? 4 : Math.floorMod(u + 10, 5) < 2 ? 14 : 0)); } }
            for (int s : new int[] { -1, 1 }) for (int k = 0; k < 9; k++) b.bloc(s * (6 - k / 2), 3 + k * 3, v, BARRIERE);
            for (int u = -5; u <= 5; u++) for (int o = -5; o <= 5; o++) { double d = Math.hypot(u, o); if (d > 4.6 && d < 5.7 && b.vide(u, 2, v + o)) b.bloc(u, 1, v + o, argile(14)); }
        }
        for (int v : RAMES) { for (int u = -5; u <= 5; u++) b.bloc(u, 1, v, argile(14)); for (int s : new int[] { -1, 1 }) for (int k = 0; k < 9; k++) b.bloc(s * (7 + k), 2 - k * 2 / 3, v, SAPIN); }
        for (int v : new int[] { 24, 36, 58, 72 }) for (int s : new int[] { -4, 4 }) b.bloc(s, 2, v, v % 8 == 0 ? de(Material.CHEST) : CHENE_NOIR).bloc(s, 3, v, v % 8 == 0 ? VIDE : LAMPE);
        // La proue : trois marches, l'arche d'or, la tête du dragon.
        for (int v = 78; v <= 88; v++) for (int u = -4; u <= 4; u++) if (Math.abs(u) <= coque(v)) { int h = Math.min(3, 1 + (v - 78) / 2); b.boite(u, 1, v, u, h, v, v > 82 ? OR : CHENE_NOIR); for (int k = h + 1; k < 10; k++) if (Math.abs(u) < coque(v) - .6) b.bloc(u, k, v, VIDE); if (h > 1 && (v - 78) % 2 == 0 && v < 84) b.marche(u, h, v, M_NOIR, Bati.FOND, false); }
        for (int s : new int[] { -2, 2 }) b.boite(s, 3, 84, s, 7, 84, OR);
        b.boite(-2, 7, 84, 2, 7, 84, OR).boite(-1, 8, 84, 1, 8, 84, laine(14));
        dragon(b.a(0, 0, 88));
        for (int k = 0; k < 14; k++) b.boite(0, k - 2, 8 - Math.min(5, k * k / 22), 0, k - 2, 9 - Math.min(5, k * k / 22), k % 3 == 0 ? OR : CHENE_NOIR);
        for (int k = 0; k < 4; k++) b.bloc(0, 12 + (k == 3 ? -1 : 0), 4 + k, OR);
    }

    // Un long cou qui se cambre, une tête aux yeux de braise, la gueule ouverte sur la mer.
    static void dragon(Bati b) {
        for (int k = -4; k <= 16; k++) { int v = (int) Math.round(3 * Math.sin(k / 16.0 * Math.PI)); for (int u = -1; u <= 1; u++) b.boite(u, k, v - 1, u, k, v + 1, u != 0 ? CHENE_NOIR : k % 2 == 0 ? OR : argile(14)); }
        b.boite(-2, 15, -2, 2, 19, 3, CHENE_NOIR).boite(-2, 17, 4, 2, 18, 9, CHENE_NOIR).boite(-1, 19, 4, 1, 19, 7, SAPIN).boite(-1, 14, 3, 1, 14, 8, CHENE_NOIR).boite(-1, 15, 4, 1, 15, 7, argile(14));
        for (int s : new int[] { -2, 2 }) { b.bloc(s, 18, 2, LAMPE).bloc(s, 16, 5, QUARTZ).bloc(s, 16, 8, QUARTZ).bloc(s, 19, 9, OR); for (int k = 0; k < 5; k++) b.bloc(s, 20 + k, -1 - k / 2, OR); }
        b.bloc(0, 15, 8, argile(14)).bloc(0, 15, 9, argile(14)).bloc(-1, 16, 9, QUARTZ).bloc(1, 16, 9, QUARTZ);
        for (int k = 0; k < 7; k++) b.bloc(0, 20 - k * 2, -3 + (k > 2 ? 1 : 0), OR);
    }

    static void foret(Chantier c, int[][] h) {
        for (int k = 0; k < 420; k++) {
            int x = c.hasard.nextInt(161) - 80, z = c.hasard.nextInt(125) - 82, y = ht(h, x, z), l = 6 + c.hasard.nextInt(8);
            if (y < MER_Y + 2 || c.id(x, y, z) != Material.SNOW_BLOCK.getId() || Idole.bord(x, z) > 79) continue;
            boolean libre = true;
            for (int a = -4; a <= 4 && libre; a++) for (int o = -4; o <= 4 && libre; o++) for (int e = 2; e <= l + 2; e += 2) { int i = c.id(x + a, y + e, z + o); if (i != 0 && i != Material.LEAVES.getId() && i != Material.SNOW.getId()) { libre = false; break; } }
            if (libre) for (Bati b : R) if (Math.abs(x - b.x) < 8 && Math.abs(z - b.z) < 8) libre = false;
            if (libre) c.sapin(x, y + 1, z, l, true);
        }
    }
}
