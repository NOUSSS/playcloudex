package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Piege.tour;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;
import org.bukkit.Sound;

// Deathrun : une tour d'horloge. On en fait le tour par l'intérieur, étage après étage, autour du puits où bat le
// balancier ; on sort par le cadran, on traverse les cloches et on finit au bout du toit. Dix étapes.
final class Horloge {
    static final int BAS = 60, MUR = 24, BEFFROI = 108, TOIT = 120, POINTE = 146;

    // Les côtés de la tour, d'un coin à l'autre dans le sens des aiguilles : u positif vers le puits.
    static Bati cote(int y, int k) { return Bati.route(k == 0 || k == 3 ? -16 : 16, y, k < 2 ? -16 : 16, k); }

    static final Bati[] R = {
        cote(62, 0), cote(68, 2), cote(74, 0), cote(80, 2), cote(86, 0), Bati.route(0, 96, 16, 2), Bati.route(-16, 102, -16, 3), Bati.route(28, BEFFROI, 0, 2), Bati.route(-28, BEFFROI, 0, 3), Bati.route(28, TOIT, -28, 1) };
    // La suite des étapes qui tournent.
    static final Bati E1 = cote(62, 1), E2 = cote(68, 3), E3 = cote(74, 1), E4 = cote(80, 3), E5 = Bati.route(0, 96, -16, 1), E6 = cote(96, 3), E7 = Bati.route(-16, 102, -28, 0), E7B = Bati.route(28, BEFFROI, -28, 1),
        E9 = Bati.route(-28, TOIT, -28, 0), E10 = Bati.route(28, TOIT, 0, 2);

    static int paliers(int v) { return v < 5 ? 0 : v < 8 ? v - 4 : v < 13 ? 3 : v < 14 ? 4 : v < 19 ? 4 : v < 21 ? v - 14 : 6; }
    static int rampe(int v) { return v < 5 ? 0 : Math.min(6, (v - 5) / 4 + 1); }
    static int debut(int v) { return v < 4 ? 0 : v < 7 ? v - 3 : 3; }
    static int fin(int v) { return v < 19 ? 0 : Math.min(6, v - 18); }
    static int vis(int v) { return v < 4 ? 0 : Math.min(10, v - 3); }
    static int fin2(int v) { return v < 21 ? 0 : Math.min(6, v - 20); }
    static int corniche(int v) { return v < 28 ? 0 : Math.min(6, v - 27); }
    static int beffroi(int v) { return v < 5 ? 0 : Math.min(12, (v - 5) / 6 * 3 + Math.min(3, (v - 5) % 6 + 1)); }
    static int faite(int v) { return v < 2 ? 0 : Math.min(POINTE - TOIT, v - 1); }

    static final int[] CREMAILLERES = { 8, 13, 18, 23 }, JETS = { 10, 16, 23 }, COUCOUS = { 7, 11, 15, 19, 23 }, MARTEAUX = { 7, 14, 21 }, FEUX = { 5, 10, 15, 20 }, CLOCHES = { 12, 21, 30, 39 };
    // Les engrenages où l'on saute : u, v du coin (deux sur deux), hauteur, retard de la vapeur (-1 : jamais).
    static final int[][] PIGNONS = { { 0, 7, 0, 0 }, { 2, 11, 0, 30 }, { -1, 14, 1, 0 }, { -3, 18, 1, 30 }, { 0, 21, 2, 0 }, { 1, 25, 2, 30 } };
    // Où roulent les roues dentées, de deux de large : toute la rampe y passe.
    static final int[] VOIES = { -3, 1, -1, 2 };
    // Où tombe la foudre : v, u, retard.
    static final int[][] ECLAIRS = { { 6, 0, 0 }, { 10, -1, 34 }, { 13, 1, 60 }, { 17, 0, 16 }, { 21, 1, 44 }, { 24, -1, 6 }, { 28, 0, 66 }, { 32, 1, 26 }, { 36, -1, 52 }, { 39, 1, 10 }, { 43, 0, 38 }, { 47, -1, 70 } };

    static final B MURB = de(Material.BRICK), CUIVRE = argile(1), VERT = de(Material.PRISMARINE, 1), VERT2 = de(Material.PRISMARINE, 2), VERT3 = de(Material.PRISMARINE), ACIER = de(Material.IRON_BLOCK), VIDE = Chantier.AIR,
        NOIR = de(Material.LOG_2, 1), VAPEUR = de(Material.WEB), CHAINE = de(Material.IRON_FENCE), PIERRET = de(Material.STONE, 4), PIERRETL = de(Material.STONE, 6);

    static int[] pt(int u, int h, int v) { return new int[] { u, h, v }; }

    static Piste piste() {
        Piste p = new Piste();
        p.porte(R[0], 3, 4, 4);
        // 1. Les crémaillères, puis la vapeur dans l'escalier.
        p.etape(R[0], pt(0, 0, 0), pt(0, 0, 32), pt(5, 0, 32), pt(26, 6, 32), pt(32, 6, 32)).arche(E1.a(0, 6, 27), 2, 4).bord(R[0], 3, 7, 26).bord(E1, 2, 7, 26);
        for (int n = 0; n < CREMAILLERES.length; n++) { int v = CREMAILLERES[n], s = n % 2 == 0 ? 1 : -1; p.piege("Pris dans l'engrenage", R[0], 28, 4, (i, t) -> Piege.cremaillere(i, 3, 0, v, s, t, ACIER, CUIVRE)); }
        for (int n = 0; n < JETS.length; n++) { int v = JETS[n], r = n * 20; p.piege("Ébouillanté", E1, 60, 1, (i, t) -> Piege.vapeur(i, 2, paliers(v), v, 3, tour(t, r, 60), 20, VAPEUR)); }
        // 2. Les coucous, puis les roues qui dévalent la rampe.
        p.etape(R[1], pt(0, 0, 0), pt(0, 0, 32), pt(5, 0, 32), pt(26, 6, 32), pt(32, 6, 32)).arche(E2.a(0, 6, 27), 2, 4).bord(R[1], 2, 6, 26).bord(E2, 3, 6, 26);
        for (int n = 0; n < COUCOUS.length; n++) { int v = COUCOUS[n], r = n * 22, c = n % 3 == 0 ? 11 : n % 3 == 1 ? 4 : 14; p.piege("Coucou !", R[1], 60, 1, (i, t) -> Piege.coucou(i, -4, 2, 0, v, tour(t, r, 60), laine(c), laine(1), CHARBON)); }
        for (int n = 0; n < 4; n++) {
            int u = VOIES[n], r = n * 20;
            p.piege("Une roue dentée", E2, 80, 2, (i, t) -> {
                int k = tour(t, r, 80) / 2, v = 25 - k;
                if (v < 6) return;
                Piege.roue(i, Horloge::rampe, u, v, k, CUIVRE, OR);
                if (k % 4 == 0) i.son(u, rampe(v) + 1, v, Sound.STEP_LADDER, 1, .5f);
            });
        }
        // 3. Les engrenages au-dessus du vide, puis le balancier.
        p.etape(R[2], pt(0, 0, 0), pt(0, 0, 6), pt(0, 3, 28), pt(0, 3, 32), pt(4, 3, 32), pt(7, 6, 32), pt(32, 6, 32)).arche(E3.a(0, 6, 27), 2, 4);
        p.piege("Ébouillanté", R[2], 60, 1, (i, t) -> { for (int[] q : PIGNONS) { int k = tour(t, q[3], 60); if (k < 26) Piege.geyser(i, q[0], q[0] + 1, q[1], q[1] + 1, q[2], k, VAPEUR); } });
        p.piege("Le balancier", Bati.route(0, 0, 0, 1), 104, 1, (i, t) -> {
            Piege.balancier(i, 91, 18, 1.2, t / 104.0, 2.6, CHAINE, OR, CUIVRE);
            if (t == 4 || t == 56) i.son(0, 86, 0, Sound.NOTE_BASS_DRUM, 2.5f, .5f);
        });
        // 4. Les jacquemarts, puis encore le balancier.
        p.etape(R[3], pt(0, 0, 0), pt(0, 0, 32), pt(18, 0, 32), pt(25, 6, 32), pt(32, 6, 32)).arche(E4.a(0, 6, 27), 2, 4).bord(R[3], 2, 6, 26);
        for (int n = 0; n < MARTEAUX.length; n++) { int v = MARTEAUX[n], r = n * 24; p.piege("Un coup de marteau", R[3], 70, 1, (i, t) -> Piege.marteau(i, -5, 0, v, 6, tour(t, r, 70), de(Material.FENCE), ACIER)); }
        // 5. L'escalier à vapeur, puis la grande roue.
        p.etape(R[4], pt(0, 0, 0), pt(0, 0, 3), pt(0, 10, 13), pt(0, 10, 16), pt(32, 10, 16)).arche(E5.a(0, 0, 27), 2, 4).bord(R[4], 2, 6, 12);
        for (int n = 0; n < 2; n++) { int v = 6 + n * 4, r = n * 28; p.piege("Ébouillanté", R[4], 56, 1, (i, t) -> Piege.vapeur(i, 2, vis(v), v, 3, tour(t, r, 56), 20, VAPEUR)); }
        p.piege("Dans les rouages", E5, 160, 4, (i, t) -> {
            for (int u = -9; u <= 9; u++) for (int v = -9; v <= 9; v++) {
                double d = Math.hypot(u, v);
                if (d > 9.2 || d < 2.5) continue;
                double a = (Math.atan2(u, v) / (2 * Math.PI) - t / 160.0 + 2) % .5 * 2;            // deux secteurs ouverts, face à face
                if (d > 8.2 && Math.floorMod((int) Math.floor((Math.atan2(u, v) / (2 * Math.PI) - t / 160.0 + 2) * 24), 2) == 0) continue;
                if (a > .1 && a < .5) continue;
                i.bloc(u, 0, 16 + v, a <= .1 && a > .04 || a >= .5 && a < .56 ? argile(14) : d > 7.2 ? OR : Math.floorMod(u + v, 3) == 0 ? CUIVRE : argile(12));
            }
            if (t % 20 == 0) i.son(0, 0, 16, Sound.STEP_LADDER, 1, .5f);
        });
        // 6. Les contrepoids.
        p.etape(R[5], pt(0, 0, 0), pt(0, 0, 16), pt(20, 0, 16), pt(27, 6, 16), pt(32, 6, 16)).arche(E6.a(0, 6, 27), 2, 4).bord(R[5], 3, 5, 11).bord(E6, 3, 5, 26);
        for (int n = 0; n < 2; n++) { int v = 6 + n * 4, r = n * 30; p.piege("Pris dans l'engrenage", R[5], 28, 4, (i, t) -> Piege.cremaillere(i, 3, 0, v, r == 0 ? 1 : -1, t, ACIER, CUIVRE)); }
        p.piege("Sous un contrepoids", E6, 72, 2, (i, t) -> {
            for (int n = 0; n < 4; n++) for (int l = -1; l <= 1; l++) Piege.poids(i, l < 0 ? -3 : l == 0 ? -1 : 2, l < 0 ? -2 : l == 0 ? 1 : 3, 4 + n * 4, 5 + n * 4, 0, 6, t / 72.0 + ((n + l + 4) % 3) / 3.0, n % 2 == 0 ? OR : ACIER, CHAINE);
            if (t % 24 == 0) i.son(0, 1, 10, Sound.PISTON_EXTEND, .5f, .5f);
        });
        // 7. Le grand cadran, puis les gargouilles.
        p.etape(R[6], 9, 5, 12, pt(0, 0, 0), pt(0, 0, 12), pt(28, 0, 12), pt(34, 6, 12), pt(44, 6, 12), pt(44, 6, -16)).arche(E7B.a(0, 0, 24), 1, 4).bord(E7, 1, 4, 40).bord(E7B, 1, 4, 23);
        p.piege("Une aiguille", E7, 120, 2, (i, t) -> { Piege.aiguille(i, 1, 10, 16, 0, 9.4, t / 120.0 * 2 * Math.PI, CHARBON); Piege.aiguille(i, 1, 10, 16, 0, 4, (t / 120.0 + .5) * 2 * Math.PI, CHARBON); Piege.aiguille(i, 1, 10, 16, 0, 9.4, (.25 - t / 60.0) * 2 * Math.PI, argile(14)); if (t % 20 == 0) i.son(0, 6, 16, Sound.NOTE_STICKS, 1.4f, t % 40 == 0 ? .7f : 1); });
        for (int n = 0; n < FEUX.length; n++) { int v = FEUX[n], r = n * 18; p.piege("Le souffle d'une gargouille", E7B.miroir(), 64, 2, (i, t) -> Piege.souffle(i, -1, 1, 0, v, tour(t, r, 64), 24)); }
        // 8. Le beffroi : quatre cloches.
        p.etape(R[7], pt(0, 0, 0), pt(0, 0, 51)).arche(R[7].a(0, 0, 50), 2, 4);
        for (int n = 0; n < CLOCHES.length; n++) {
            int v = CLOCHES[n]; double phase = n * .27;
            p.piege("Une cloche", R[7], 72, 2, (i, t) -> {
                Piege.cloche(i, v, 11, 9.4, 1.1, t / 72.0 + phase, OR, CUIVRE);
                double f = (t / 72.0 + phase) * 2 % 1;
                if (f < 2 / 36.0) i.son(0, 4, v, Sound.NOTE_PLING, 1.6f, .5f);
            });
        }
        // 9. Le long du toit, par l'escalier aux dalles fendues, sous l'orage.
        p.etape(R[8], 9, 5, 12, pt(0, 0, 0), pt(0, 0, 4), pt(0, 12, 28), pt(56, 12, 28)).arche(E9.a(0, 0, 51), 1, 4).bord(R[8], 1, 6, 26).bord(E9, 1, 3, 50);
        for (int n = 0; n < 3; n++) for (int k = 0; k < 2; k++) p.dalle(R[8], k == 0 ? -1 : 0, beffroi(9 + n * 6), 8 + n * 6, k == 0 ? -1 : 1, 10 + n * 6);
        for (int[] q : ECLAIRS) p.piege("La foudre", E9, 84, 2, (i, t) -> Piege.foudre(i, q[1], 0, q[0], tour(t, q[2], 84), de(Material.DIAMOND_BLOCK)));
        // 10. La grande montée, jusqu'au bout du toit.
        p.etape(R[9], 9, 5, 14, pt(0, 0, 0), pt(0, 0, 28), pt(2, 0, 28), pt(27, 26, 28), pt(28, 26, 28)).arche(E10.a(0, 26, 28), 1, 3).bord(R[9], 1, 4, 23).bord(E10, 2, 3, 26);
        for (int n = 0; n < FEUX.length; n++) { int v = FEUX[n] + 1, r = n * 38; p.piege("Le souffle d'une gargouille", R[9].miroir(), 76, 2, (i, t) -> Piege.souffle(i, -1, 1, 0, v, tour(t, r, 76), 26)); }
        for (int n = 0; n < 3; n++) {
            int u = n * 2 - 3, r = n * 44;
            p.piege("Une roue dentée", E10, 132, 2, (i, t) -> {
                int k = tour(t, r, 132) / 2, v = 23 - k * 2 / 3;
                if (v < 4) return;
                Piege.roue(i, Horloge::faite, u, v, k, CUIVRE, OR);
                if (k % 4 == 0) i.son(u, faite(v) + 1, v, Sound.STEP_LADDER, 1, .5f);
            });
        }
        new Faubourg(p, -Acte.ECART);
        new Dirigeable(p, Acte.ECART);
        return p;
    }

    // ---------- construction ----------

    static void construire(Chantier c, Piste p) {
        ville(c);
        for (int k = 0; k < 4; k++) facade(cote(0, k).sur(c), k);
        toit(c);
        machine(c);
        etages(c);
        dehors(c);
        for (int i = 0; i < 10; i++) if (i < 9) cadre(p.arches.get(i).r().sur(c), p.arches.get(i).demi());
        p.construire(c, FELE_TOIT, Material.STONE_PLATE);
    }

    static final B FELE_TOIT = de(Material.SMOOTH_BRICK, 2);

    // Un portail : deux montants de quartz, une petite horloge d'or.
    static void cadre(Bati b, int demi) {
        for (int s : new int[] { -1, 1 }) b.boite(s * (demi + 1), 0, 0, s * (demi + 1), 5, 0, COLONNE).bloc(s * (demi + 1), 6, 0, OR);
        b.boite(-demi, 5, 0, demi, 5, 0, QUARTZ_TAILLE).boite(-1, 6, 0, 1, 8, 0, QUARTZ).bloc(0, 7, 0, CHARBON).bloc(0, 8, 0, CHARBON).bloc(1, 7, 0, CHARBON).bloc(0, 9, 0, OR);
        b.boite(-demi, 0, 0, demi, 0, 0, OR);
    }

    // La place, les maisons à pignons et le canal, au pied de la tour.
    static void ville(Chantier c) {
        for (int x = -66; x <= 66; x++) for (int z = -66; z <= 66; z++) {
            double m = Idole.bord(x, z) + (c.bruit(x * .13, z * .13) - .5) * 5;
            if (m > 62) continue;
            int fond = BAS - 6 - (int) ((1 - m / 62) * 26 * (.6 + c.bruit(x * .07 + 40, z * .07) * .8));
            double canal = Math.max(Math.abs(x), Math.abs(z));
            boolean eau = canal >= 53 && canal <= 57 && m < 60;
            for (int y = Math.max(fond, BAS - 5); y <= BAS; y++) c.bloc(x, y, z, y == BAS ? eau ? VIDE : canal > 57 ? HERBE : c.alea(x, z) < .5 ? PAVE : c.alea(x, z) < .8 ? PIERRETL : BRIQUE : y > BAS - 4 && eau ? EAU : PIERRE);
            for (int y = fond; y < fond + 3; y++) c.bloc(x, y, z, PIERRE);
            if (m > 57) for (int y = fond; y < BAS - 4; y++) c.bloc(x, y, z, c.alea(x + y, z) < .3 ? PAVE : PIERRE);
        }
        int n = 0;
        for (int k = 0; k < 4; k++) {
            Bati b = Bati.route(0, BAS, 0, k).sur(c);
            for (int[] q : new int[][] { { -46, -38 }, { -34, -27 }, { -23, -15 }, { -11, -5 }, { 5, 12 }, { 16, 23 }, { 27, 36 } }) { n++; pignon(b.a(0, 0, 40), q[0], q[1], 0, 9, 7 + n * 5 % 5, n); }
            for (int u : new int[] { -44, -25, 0, 14, 40 }) b.boite(u, 1, 36, u, 4, 36, de(Material.COBBLE_WALL)).bloc(u, 5, 36, LUEUR).bloc(u, 6, 36, de(Material.STEP, 3));
            for (int u = -2; u <= 2; u++) for (int v = 52; v <= 58; v++) { int h = v == 52 || v == 58 ? 0 : 1; b.bloc(u, h, v, BRIQUE); if (Math.abs(u) == 2) b.bloc(u, h + 1, v, de(Material.COBBLE_WALL)); }
            for (int u : new int[] { -50, -30, 8, 30, 50 }) c.chene(b.wx(u, 60), BAS + 1, b.wz(u, 60), 5, Material.LOG, 0, Material.LEAVES, 0);
        }
    }

    // Une maison étroite à pignon, comme au bord d'un canal.
    static void pignon(Bati b, int u0, int u1, int v0, int v1, int haut, int n) {
        B mur = n % 5 == 0 ? MURB : n % 5 == 1 ? argile(4) : n % 5 == 2 ? argile(0) : n % 5 == 3 ? argile(1) : argile(9);
        for (int h = 1; h <= haut; h++) for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) {
            boolean bu = u == u0 || u == u1, bv = v == v0 || v == v1;
            if (!bu && !bv) continue;
            b.bloc(u, h, v, h == 1 ? PIERRET : bu && bv ? QUARTZ : h % 4 == 0 ? CHENE_NOIR : h % 4 > 1 && Math.floorMod((bv ? u - u0 : v - v0), 3) == 2 ? c4(b.c, u, v, h) : mur);
        }
        b.toit(u0, u1, v0, v1, haut + 1, n % 2 == 0 ? Material.BRICK_STAIRS : Material.DARK_OAK_STAIRS, n % 2 == 0 ? MURB : CHENE_NOIR, mur);
        b.boite((u0 + u1) / 2, 1, v0, (u0 + u1) / 2, 2, v0, CHENE_NOIR).boite(u0 + 1, haut + 2, v1 - 2, u0 + 1, haut + 6, v1 - 2, MURB);
    }

    static B c4(Chantier c, int u, int v, int h) { return Chantier.alea(h, u, v) < .6 ? LUEUR : verre(4); }

    // Un côté de la tour, dehors et dedans : contreforts, hautes fenêtres, cadran.
    static void facade(Bati b, int k) {
        // b part du coin intérieur : le mur est à u = -8 et -9, v de -9 à 41.
        for (int v = -9; v <= 41; v++) for (int y = BAS; y < TOIT; y++) {
            int m = v - 16, a = Math.abs(m);
            boolean fort = a >= 23 || a == 13, bandeau = y == 66 || y == 78 || y == 90 || y == 101 || y == 119;
            boolean fenetre = !fort && (a <= 2 || a >= 6 && a <= 9 || a >= 17 && a <= 19) && Math.floorMod(y - 67, 12) >= 1 && Math.floorMod(y - 67, 12) <= 8 && y < 101 && y > 66;
            boolean arcade = y > BEFFROI && y < BEFFROI + 9 && !fort && a % 8 != 0;
            B mur = bandeau ? QUARTZ : fort ? PIERRETL : c(b, v, y) < .12 ? argile(14) : MURB;
            if (arcade) { b.bloc(-8, y, v, VIDE).bloc(-9, y, v, VIDE); if (y == BEFFROI + 1) b.bloc(-9, y, v, de(Material.IRON_FENCE)); continue; }
            b.bloc(-9, y, v, fenetre ? (a + y) % 4 == 0 ? CHAINE : verre(y % 3 == 0 ? 4 : 0) : mur).bloc(-8, y, v, fenetre ? VIDE : bandeau || fort ? QUARTZ : CHENE_NOIR);
            if (fort && a < 25) b.bloc(-10, y, v, y > 100 ? QUARTZ : PIERRETL);
        }
        for (int y : new int[] { 66, 78, 90, 101 }) for (int v = -9; v <= 41; v++) b.marche(-10, y, v, Material.QUARTZ_STAIRS, Bati.DROITE, true);
        // Le cadran.
        for (int v = -11; v <= 11; v++) for (int h = -11; h <= 11; h++) {
            double d = Math.hypot(v, h);
            if (d > 11.4) continue;
            boolean heure = d > 8 && d < 10.2 && (Math.abs(v) < .6 || Math.abs(h) < .6 || Math.abs(Math.abs(v * .577) - Math.abs(h)) < .6 && d > 8.6 || Math.abs(Math.abs(h * .577) - Math.abs(v)) < .6 && d > 8.6);
            b.bloc(-9, 112 + h, 16 + v, d > 10.3 ? OR : heure ? CHARBON : d < 1.5 ? OR : (v + h) % 2 == 0 && d < 7 ? QUARTZ : c(b, v, h) < .1 ? LUEUR : QUARTZ).bloc(-8, 112 + h, 16 + v, d > 9.5 ? CHENE_NOIR : LUEUR);
            if (d > 10.3) b.bloc(-10, 112 + h, 16 + v, OR);
        }
        // Des aiguilles qui ne bougent pas, là où l'on ne passe pas.
        if (k != 0) { for (int i = 0; i < 9; i++) b.bloc(-10, 112 + i, 16, CHARBON); for (int i = 0; i < 6; i++) b.bloc(-10, 112 + (i + 1) / 2, 16 + i, CHARBON); }
    }

    static double c(Bati b, int v, int y) { return Chantier.alea(b.c.graine + y * 31L, v, b.vx + 3 * b.vz); }

    // Quatre pans de cuivre vert, des arêtes d'or, un lanternon.
    static void toit(Chantier c) {
        for (int i = 0; i <= 25; i++) { int r = 26 - i, y = TOIT + i; for (int x = -r; x <= r; x++) for (int z = -r; z <= r; z++) { int m = Math.max(Math.abs(x), Math.abs(z)); if (m < r - 1) continue; c.bloc(x, y, z, Math.abs(x) == Math.abs(z) ? OR : i % 6 == 5 ? VERT2 : c.alea(x + y, z) < .3 ? VERT3 : VERT); } }
        for (int x = -26; x <= 26; x++) for (int z = -26; z <= 26; z++) { c.bloc(x, TOIT - 1, z, Math.max(Math.abs(x), Math.abs(z)) > 24 ? QUARTZ : CHENE_NOIR); }
        // Une lucarne sur trois des pans.
        for (int k = 1; k < 4; k++) { Bati b = Bati.route(0, TOIT, 0, k).sur(c); b.boite(-3, 3, 18, 3, 9, 23, MURB).boite(-1, 4, 23, 1, 8, 23, verre(4)).boite(-1, 4, 22, 1, 8, 22, LUEUR).toit(-3, 3, 18, 23, 10, Material.DARK_OAK_STAIRS, OR, MURB); }
    }

    // Au cœur de la tour : un mécanisme géant, suspendu hors de portée.
    static void machine(Chantier c) {
        Bati b = Bati.route(0, 0, 0, 1).sur(c);
        // Le bas : le grand bâti de fonte et ses engrenages couchés.
        for (int x = -MUR + 1; x < MUR; x++) for (int z = -MUR + 1; z < MUR; z++) c.bloc(x, BAS, z, Math.floorMod(x, 4) == 0 || Math.floorMod(z, 4) == 0 ? PIERRET : PIERRETL);
        engrenage(b, 0, 63, 0, 8, true, CUIVRE, OR); engrenage(b, 0, 65, 0, 4, true, OR, CUIVRE);
        for (int s : new int[] { -7, 7 }) for (int o : new int[] { -7, 7 }) b.boite(s, 61, o, s, 95, o, ACIER);
        for (int y : new int[] { 70, 84, 94 }) for (int s : new int[] { -7, 7 }) { b.boite(-7, y, s, 7, y, s, de(Material.IRON_BLOCK)); b.boite(s, y, -7, s, y, 7, ACIER); }
        // Des roues debout, contre les montants, dans l'autre sens que le balancier.
        engrenage(b, -4, 76, -7, 4, false, CUIVRE, OR); engrenage(b, 4, 80, -7, 3, false, OR, CUIVRE); engrenage(b, 3, 88, -7, 5, false, ACIER, CUIVRE);
        engrenage(b, 4, 75, 7, 5, false, CUIVRE, OR); engrenage(b, -4, 82, 7, 4, false, ACIER, OR); engrenage(b, 2, 90, 7, 3, false, OR, CUIVRE);
        b.boite(0, 91, -7, 0, 91, 7, ACIER).boite(-1, 91, 0, 1, 93, 0, OR);
    }

    static void engrenage(Bati b, int u, int h, int v, int r, boolean couche, B corps, B dent) {
        for (int a = -r - 1; a <= r + 1; a++) for (int o = -r - 1; o <= r + 1; o++) {
            double d = Math.hypot(a, o), an = Math.atan2(o, a);
            boolean dents = d > r - .4 && d < r + 1.3 && Math.floorMod((int) Math.floor(an / (2 * Math.PI) * r * 6), 3) < 2;
            boolean plein = d <= r && (d > r - 1.6 || d < 1.6 || Math.abs(a) < .6 || Math.abs(o) < .6);
            if (!plein && !dents) continue;
            B q = d > r - .4 ? dent : d < 1.2 ? CHARBON : corps;
            if (couche) b.bloc(u + a, h, v + o, q); else b.bloc(u + a, h + o, v, q);
        }
    }

    interface Sol { B en(int u, int v); }

    static B parquet(int u, int v) { return Math.floorMod(v, 5) == 0 ? CHENE_NOIR : Math.floorMod(u, 2) == 0 ? SAPIN : ACACIA; }

    // Un bout de chemin : le plancher, sa poutre, son garde-corps du côté qu'on veut (0 : aucun, 1 : droite, -1 : gauche, 2 : les deux).
    static void voie(Bati b, Piege.Profil sol, int demi, int v0, int v1, Sol s, int garde) {
        for (int v = v0; v <= v1; v++) {
            int h = sol.en(v), avant = v > v0 ? sol.en(v - 1) : h;
            for (int u = -demi; u <= demi; u++) {
                b.bloc(u, h, v, s.en(u, v)).bloc(u, h - 1, v, Math.abs(u) == demi || v % 5 == 0 ? CUIVRE : CHENE_NOIR);
                if (h > avant) b.marche(u, h, v, Material.SPRUCE_WOOD_STAIRS, Bati.FOND, false);
            }
            for (int c : new int[] { -1, 1 }) if (garde == c || garde == 2) b.bloc(c * (demi + 1), h - 1, v, CUIVRE).bloc(c * (demi + 1), h, v, NOIR).bloc(c * (demi + 1), h + 1, v, v % 4 == 0 ? CUIVRE : CHAINE);
            // Des consoles jusqu'au mur.
            if (v % 5 == 0) for (int u = -demi - 1; u > -8; u--) b.bloc(u, h - 2 - Math.min(3, (-u - demi) / 2), v, NOIR);
        }
    }

    // Le palier d'un coin : on y revient, on y tourne.
    static void palier(Bati b) {
        for (int u = -4; u <= 4; u++) for (int v = -4; v <= 4; v++) { double d = Math.hypot(u, v); if (d < 5) b.bloc(u, 0, v, d > 4 ? OR : d < 1.5 ? CUIVRE : Math.floorMod(u + v, 2) == 0 ? QUARTZ : argile(15)).bloc(u, -1, v, CHENE_NOIR); }
        b.boite(-4, 1, -4, -4, 3, -4, CUIVRE).bloc(-4, 4, -4, LUEUR);
    }

    static void etages(Chantier c) {
        Bati[] r = new Bati[10];
        for (int i = 0; i < 10; i++) r[i] = R[i].sur(c);
        // 1
        palier(r[0]); voie(r[0], v -> 0, 4, -4, 32, (u, v) -> v < 5 ? Math.floorMod(u + v, 2) == 0 ? QUARTZ : argile(15) : parquet(u, v), 0);
        for (int v : CREMAILLERES) for (int u = -7; u <= 6; u++) { r[0].bloc(u, 0, v, CHARBON); if (Math.abs(u) > 3) r[0].bloc(u, 1, v, CUIVRE).bloc(u, 2, v, CUIVRE).bloc(u, 1, v - 1, Math.abs(u) == 4 ? NOIR : CUIVRE).bloc(u, 1, v + 1, Math.abs(u) == 4 ? NOIR : CUIVRE); }
        for (int v = 5; v <= 27; v++) for (int s : new int[] { -4, 4 }) if (Math.floorMod(v - 8, 5) != 0) r[0].bloc(s, 1, v, CHAINE).bloc(s, 0, v, CUIVRE);
        r[0].boite(-4, 5, 4, 4, 5, 4, QUARTZ).boite(-4, 1, 4, -4, 5, 4, COLONNE).boite(4, 1, 4, 4, 5, 4, COLONNE); r[0].boite(-4, 1, -4, 4, 1, -4, CHAINE);
        for (int v = -4; v < 4; v++) r[0].bloc(4, 1, v, CHAINE).bloc(-4, 1, v, CHAINE);
        Bati e = E1.sur(c); palier(e); voie(e, Horloge::paliers, 2, 4, 32, Horloge::parquet, 2);
        for (int v : JETS) tuyaux(e, paliers(v), v, 2);
        // 2
        palier(r[1]); voie(r[1], v -> 0, 2, 4, 32, Horloge::parquet, 1);
        for (int n = 0; n < COUCOUS.length; n++) chalet(r[1], COUCOUS[n], n);
        e = E2.sur(c); palier(e); voie(e, Horloge::rampe, 3, 4, 32, (u, v) -> u % 2 == 0 ? argile(15) : parquet(u, v), 2);
        for (int v = 5; v < 27; v++) for (int s : new int[] { -4, 4 }) e.boite(s, rampe(v) + 1, v, s, rampe(v) + 2, v, v % 4 == 0 ? CUIVRE : CHAINE);
        // 3
        palier(r[2]); voie(r[2], v -> 0, 2, 4, 5, Horloge::parquet, 0); voie(r[2], v -> 3, 2, 28, 32, Horloge::parquet, 0);
        for (int[] q : PIGNONS) { engrenageSol(r[2], q[0], q[2], q[1]); }
        e = E3.sur(c).a(0, 3, 0); palier(e); voie(e, Horloge::debut, 1, 4, 26, Horloge::parquet, 0); voie(E3.sur(c), v -> 6, 2, 27, 32, Horloge::parquet, 0);
        // 4
        palier(r[3]); voie(r[3], v -> 0, 2, 4, 32, Horloge::parquet, 1);
        for (int v : MARTEAUX) { automate(r[3], v); for (int u = -2; u <= 2; u++) for (int o = -1; o <= 1; o++) r[3].bloc(u, 0, v + o, (u + o) % 2 == 0 ? ACIER : argile(15)); }
        e = E4.sur(c); palier(e); voie(e, Horloge::fin, 1, 4, 26, Horloge::parquet, 0); voie(e, v -> 6, 2, 27, 32, Horloge::parquet, 0);
        // 5
        palier(r[4]); voie(r[4], Horloge::vis, 2, 4, 19, Horloge::parquet, 2);
        for (int n = 0; n < 2; n++) tuyaux(r[4], vis(6 + n * 4), 6 + n * 4, 2);
        e = E5.sur(c); palier(e); voie(e, v -> 0, 2, 3, 6, Horloge::parquet, 0); voie(e, v -> 0, 2, 26, 32, Horloge::parquet, 0);
        for (int u = -2; u <= 2; u++) for (int v = -2; v <= 2; v++) if (Math.hypot(u, v) < 2.5) e.bloc(u, 0, 16 + v, OR).bloc(u, -1, 16 + v, CUIVRE);
        // 6
        palier(r[5]); voie(r[5], v -> 0, 3, 3, 16, Horloge::parquet, 0);
        for (int n = 0; n < 2; n++) for (int u = -4; u <= 4; u++) { int v = 6 + n * 4; r[5].bloc(u, 0, v, CHARBON); if (Math.abs(u) == 4) r[5].boite(u, 1, v, u, 2, v, CUIVRE); }
        e = E6.sur(c); palier(e); voie(e, Horloge::fin2, 3, 4, 32, Horloge::parquet, 0);
        for (int n = 0; n < 4; n++) for (int v = 4 + n * 4; v <= 5 + n * 4; v++) for (int u = -3; u <= 3; u++) e.bloc(u, 0, v, u == -2 || u == 2 ? CHENE_NOIR : argile(14));
        for (int v = 4; v <= 19; v++) for (int s : new int[] { -4, 4 }) e.bloc(s, 0, v, NOIR).bloc(s, 1, v, CHAINE);
        e.boite(-4, 9, 3, 4, 9, 18, NOIR);
        // De la lumière à chaque étage.
        for (int y : new int[] { 70, 76, 82, 88, 94, 100 }) for (int k = 0; k < 4; k++) { Bati b = cote(y, k).sur(c); for (int v : new int[] { 3, 16, 29 }) if (b.vide(-7, 0, v)) b.bloc(-7, 0, v, LUEUR).bloc(-7, -1, v, CUIVRE).bloc(-7, 1, v, CUIVRE); }
    }

    static void tuyaux(Bati b, int sol, int v, int demi) {
        for (int u = -demi; u <= demi; u++) b.bloc(u, sol, v, u % 2 == 0 ? CHARBON : ACIER);
        for (int s : new int[] { -demi - 1, demi + 1 }) b.boite(s, sol, v, s, sol + 3, v, CUIVRE).bloc(s, sol + 4, v, OR);
        for (int u = -demi - 1; u > -8; u--) b.bloc(u, sol + 1, v, CUIVRE);
    }

    static void engrenageSol(Bati b, int u, int h, int v) {
        for (int a = -1; a <= 2; a++) for (int o = -1; o <= 2; o++) { boolean coeur = a >= 0 && a <= 1 && o >= 0 && o <= 1; if (coeur) b.bloc(u + a, h, v + o, CHARBON).bloc(u + a, h - 1, v + o, CUIVRE); else if ((a < 0 || a > 1) != (o < 0 || o > 1)) b.bloc(u + a, h - 1, v + o, OR); }
        b.boite(u, h - 7, v, u, h - 2, v, ACIER); for (int k = u - 1; k > -8; k--) b.bloc(k, h - 7, v, NOIR);
    }

    // Le chalet d'un coucou, accroché au mur.
    static void chalet(Bati b, int v, int n) {
        b.boite(-7, -1, v - 1, -5, 4, v + 2, n % 2 == 0 ? SAPIN : CHENE_NOIR).boite(-5, 1, v, -4, 2, v + 1, VIDE).boite(-6, 1, v, -6, 2, v + 1, CHARBON);
        for (int k = 0; k < 3; k++) { b.boite(-7, 5 + k, v - 2 + k, -4, 5 + k, v - 2 + k, CUIVRE).boite(-7, 5 + k, v + 3 - k, -4, 5 + k, v + 3 - k, CUIVRE); if (k < 2) b.boite(-7, 5 + k, v - 1 + k, -5, 5 + k, v + 2 - k, SAPIN); }
        b.bloc(-5, 5, v, LUEUR).bloc(-5, 5, v + 1, LUEUR).boite(-5, -4, v, -5, -2, v, CHAINE).bloc(-5, -5, v, OR);
        for (int u = -4; u <= -3; u++) for (int w = v; w <= v + 1; w++) b.bloc(u, 0, w, CUIVRE);
        for (int u = -2; u <= 2; u++) for (int w = v; w <= v + 1; w++) b.bloc(u, 0, w, argile(14));
    }

    // Un jacquemart : un homme de fer au grand chapeau, le marteau à l'épaule.
    static void automate(Bati b, int v) {
        b.boite(-7, -3, v - 1, -6, -1, v + 1, CUIVRE).boite(-7, 0, v - 1, -6, 1, v + 1, laine(15)).boite(-7, 2, v - 1, -6, 5, v + 1, laine(v % 2 == 0 ? 14 : 11)).boite(-7, 6, v - 1, -6, 8, v + 1, argile(0));
        b.bloc(-5, 4, v - 1, OR).bloc(-5, 3, v, OR).bloc(-6, 7, v - 1, CHARBON).bloc(-6, 7, v + 1, CHARBON).bloc(-5, 7, v, argile(1)).boite(-7, 9, v - 2, -5, 9, v + 2, laine(15)).boite(-7, 10, v - 1, -6, 12, v + 1, laine(15)).boite(-7, 10, v - 1, -6, 10, v + 1, laine(4));
        b.boite(-5, 2, v - 1, -5, 2, v + 1, laine(v % 2 == 0 ? 14 : 11));
        for (int u = -5; u <= -3; u++) b.bloc(u, 0, v, CUIVRE);
    }

    static B zinc(int u, int v) { return Math.floorMod(v, 3) == 0 ? PIERRET : BRIQUE; }

    static void dehors(Chantier c) {
        // 7. La porte, le rebord du cadran, le coin, les gargouilles.
        Bati a = R[6].sur(c);
        palier(a); voie(a, v -> 0, 1, 4, 12, Horloge::zinc, 0); a.boite(-1, 1, 5, 1, 4, 10, VIDE).boite(-2, 1, 8, -2, 5, 9, COLONNE).boite(2, 1, 8, 2, 5, 9, COLONNE).boite(-1, 5, 8, 1, 5, 9, OR);
        rebord(E7.sur(c), Horloge::corniche, -2, 44, true); rebord(E7B.sur(c), v -> 0, 0, 28, true);
        for (int k = 0; k < 2; k++) { Bati b = k == 0 ? E7B.sur(c) : R[9].sur(c); for (int n : FEUX) { int v = n + k; Bati g = b.a(2, 0, v); g.boite(0, 1, -1, 1, 4, 2, PIERRE).boite(0, 2, 0, 0, 3, 1, CHARBON).bloc(0, 4, -1, LUEUR).bloc(0, 4, 2, LUEUR).boite(0, 5, 0, 1, 5, 1, PIERRE).bloc(1, 5, -1, BRIQUE).bloc(1, 5, 2, BRIQUE).bloc(1, 6, -1, BRIQUE).bloc(1, 6, 2, BRIQUE); for (int u = -1; u <= 1; u++) for (int w = v; w <= v + 1; w++) b.bloc(u, 0, w, argile(14)); } }
        // 8. Le plancher du beffroi : une passerelle sous les poutres des cloches.
        Bati b = R[7].sur(c);
        for (int v = 3; v <= 53; v++) for (int h = 1; h <= 9; h++) for (int u = -3; u <= 3; u++) if (v < 8 || v > 48) b.bloc(u, h, v, VIDE);
        voie(b, v -> 0, 2, 0, 56, Horloge::zinc, 0);
        for (int v : CLOCHES) { b.boite(-14, 12, v, 14, 12, v, NOIR).boite(-1, 11, v, 1, 11, v, ACIER); for (int u = -2; u <= 2; u++) for (int o = -1; o <= 1; o++) b.bloc(u, 0, v + o, argile(14)); }
        for (int s : new int[] { -14, 14 }) b.boite(s, 12, 4, s, 12, 52, NOIR);
        for (int s : new int[] { -4, 4 }) for (int v : new int[] { 7, 17, 26, 35, 45 }) b.boite(s, -2, v, s, 3, v, CUIVRE).bloc(s, 4, v, LUEUR).boite(s > 0 ? 3 : -3, 0, v, s, 0, v, CUIVRE);
        // 9. L'escalier contre le mur, puis le rebord du toit.
        Bati e = R[8].sur(c);
        rebord(e, Horloge::beffroi, -1, 28, true);
        for (int n = 0; n < 3; n++) e.boite(-1, beffroi(9 + n * 6) - 1, 8 + n * 6, 1, beffroi(9 + n * 6), 10 + n * 6, VIDE);
        rebord(E9.sur(c), v -> 0, -2, 56, false); rebord(R[9].sur(c), v -> 0, -2, 30, false);
        // Un garde-corps au pied du toit : on n'y grimpe pas.
        for (int v = 2; v <= 53; v++) E9.sur(c).bloc(2, 1, v, v % 4 == 0 ? PIERRETL : CHAINE).bloc(2, 2, v, v % 4 == 0 ? OR : CHAINE);
        for (int v = 14; v <= 26; v++) e.bloc(2, 13, v, CHAINE).bloc(2, 14, v, CHAINE);
        for (int v = 2; v <= 23; v++) if (R[9].sur(c).vide(2, 1, v)) R[9].sur(c).bloc(2, 1, v, CHAINE).bloc(2, 2, v, CHAINE);
        for (int[] q : ECLAIRS) if (q[0] % 3 == 0) E9.sur(c).boite(-3, 0, q[0], -3, 0, q[0], PIERRET).boite(-3, 1, q[0], -3, 6, q[0], CHAINE).bloc(-3, 7, q[0], OR);
        // 10. L'escalier d'or jusqu'à la pointe.
        Bati f = E10.sur(c);
        for (int u = -4; u <= 4; u++) for (int v = -1; v <= 28; v++) { int h = faite(v); f.boite(u, Math.max(-1, h - 3), v, u, h, v, Math.abs(u) == 4 ? OR : Math.abs(u) == 3 ? QUARTZ : VERT2); if (v > 1 && v < 28 && Math.abs(u) < 3) f.marche(u, h, v, Material.QUARTZ_STAIRS, Bati.FOND, false); if (Math.abs(u) >= 3 && v > 1) f.bloc(u, h + 1, v, Math.abs(u) == 4 && v % 5 == 0 ? LUEUR : Math.abs(u) == 4 ? OR : VIDE);  if (Math.abs(u) == 4 && v > (u > 0 ? 1 : -2) && v < 27) f.bloc(u, h + 1, v, v % 5 == 0 ? LUEUR : OR).boite(u, h + 2, v, u, h + 4, v, verre(13)); }
        for (int u = -4; u <= 4; u++) for (int v = Math.abs(u) == 4 ? 26 : 27; v <= 32; v++) f.bloc(u, 26, v, Math.abs(u) == 4 || v == 32 ? OR : QUARTZ).bloc(u, 25, v, VERT);
        for (int s : new int[] { -4, 4 }) for (int v : new int[] { 26, 32 }) f.boite(s, 27, v, s, 33, v, COLONNE);
        for (int s : new int[] { -2, 2 }) f.boite(s, 27, 28, s, 30, 28, OR);
        f.boite(-2, 31, 28, 2, 31, 28, OR);
        for (int i = 0; i < 6; i++) f.boite(-5 + i, 34 + i * 2, 24 + i, 5 - i, 35 + i * 2, 34 - i, i == 0 ? QUARTZ : VERT);
        f.boite(0, 46, 29, 0, 51, 29, OR).boite(-2, 49, 29, 2, 49, 29, OR).bloc(0, 33, 29, LUEUR);
    }

    // Le rebord extérieur : trois de large, une corniche dessous, et le vide.
    static void rebord(Bati b, Piege.Profil sol, int v0, int v1, boolean grille) {
        for (int v = v0; v <= v1; v++) {
            int h = sol.en(v), avant = v > v0 ? sol.en(v - 1) : h;
            for (int u = -1; u <= 1; u++) { b.bloc(u, h, v, zinc(u, v)).bloc(u, h - 1, v, QUARTZ); for (int k = 1; k < 6; k++) b.bloc(u, h + k, v, VIDE); if (h > avant) b.marche(u, h, v, Material.SMOOTH_STAIRS, Bati.FOND, false); }
            if (v % 6 == 0) b.boite(1, h - 4, v, 1, h - 2, v, PIERRETL).bloc(0, h - 2, v, PIERRETL).boite(2, h - 5, v, 3, h - 2, v, PIERRETL);
            for (int u = 2; u <= 3; u++) if (b.vide(u, h, v)) b.bloc(u, h, v, QUARTZ).bloc(u, h - 1, v, QUARTZ);
            // Une grille du côté du mur : le rebord, c'est tout ce qu'on a.
            if (grille && v > 3 && v < v1 - 5) for (int k = 1; k < 3; k++) if (b.vide(2, h + k, v)) b.bloc(2, h + k, v, CHAINE);
        }
    }
}
