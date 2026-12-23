package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les cartes du Bridge. Aux deux premières, le pont passe une porte, une cour avec le but, un perron, puis la
// terrasse d'où l'on part ; aux Cent Marches, le but est loin derrière, en haut d'une pyramide (Cartes.java).
final class DecorsPont {
    static final int MER_H = -16;   // la mer, sous la hauteur où l'on meurt
    static final int TERRASSE = 3;

    static void construire(Chantier c, String id) {
        lagon(c, id.equals("albatre"));
        tablier(c, switch (id) { case "albatre" -> QUARTZ_TAILLE; case "canaux" -> CISELE; default -> MOUSSUE; });
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s); int k = s < 0 ? 14 : 11;
            switch (id) { case "albatre" -> albatre(b, k); case "canaux" -> canaux(b, k, s); default -> marches(b, k); }
        }
        if (id.equals("canaux")) canal(c);
        Statues.pont(c, id);
    }

    // ---------- communs ----------

    // La mer, et une couronne de récifs qui en cache le bord.
    static void lagon(Chantier c, boolean clair) {
        c.disque(0, SOL + MER_H - 2, 0, 78, SABLE);
        c.disque(0, SOL + MER_H - 1, 0, 78, EAU); c.disque(0, SOL + MER_H, 0, 78, EAU);
        for (int x = -78; x <= 78; x++) for (int z = -78; z <= 78; z++) {
            double d = Math.hypot(x, z), r = c.relief(x * .09, z * .09);
            if (d > 78) continue;
            double haut = (r - .42) * 26 * Math.max(0, 1 - Math.abs(d - 73) / 9);
            for (int h = 0; h < haut; h++) c.bloc(x, SOL + MER_H + h, z, haut - h <= 1 ? (h < 2 ? SABLE : HERBE) : clair ? (c.bruit(x * .4, z * .4 + h) < .5 ? de(Material.STONE, 3) : PIERRE) : c.bruit(x * .4, z * .4 + h) < .5 ? PIERRE : de(Material.STONE, 5));
        }
        for (int k = 0; k < 26; k++) {
            double a = k * 2.399; int x = (int) Math.round(Math.cos(a) * 71), z = (int) Math.round(Math.sin(a) * 71), y = dessus(c, x, z);
            int sol = c.id(x, y - 1, z);
            if (sol == Material.GRASS.getId() || sol == Material.SAND.getId()) { if (clair && k % 2 == 0) new Bati(c, x, y, z, 1, 0, 0, 1).cypres(0, 0, 0, 8 + k % 4); else c.palmier(x, y, z, 7 + k % 4, a); }
        }
    }

    // Le pont, aux mesures de The Bridge (Hypixel) : un bloc de large, neuf de haut, 41 de long. On construit contre
    // ses flancs. Seule argile de la carte qu'on peut casser, avec celle qu'on pose (Cartes.java, « fragile »).
    static final int PONT_DEMI = 20, PONT_HAUT = 9;

    static void tablier(Chantier c, B culee) {
        for (int z = -PONT_DEMI - 1; z <= PONT_DEMI + 1; z++) for (int h = 0; h < PONT_HAUT; h++)
            c.bloc(0, SOL - h, z, Math.abs(z) > PONT_DEMI ? culee : argile(z == 0 ? 0 : z < 0 ? 14 : 11));
    }

    // La demi-largeur de l'île d'un camp, à la distance d du centre de la carte.
    static double large(double d, double debut, double avant, double plein, double fin) {
        if (d < debut || d > fin) return -1;
        double t = Math.min(1, (d - debut) / 6), w = avant + (plein - avant) * t * t * (3 - 2 * t), q = (d - fin + 14) / 14;
        return q > 0 ? w * Math.sqrt(1 - q * q * .8) : w;
    }

    interface Roche { B en(int u, int h, int v); }

    // L'île d'un camp : un éperon de roche qui sort de la mer, à pic sur trois blocs. Rien sous le but du Bridge.
    static void eperon(Bati b, int debut, double avant, double plein, double fin, boolean but, Roche sol, Roche flanc) {
        for (int v = debut - 2; v <= fin + 4; v++) for (int u = -26; u <= 26; u++) for (int h = 0; h >= MER_H - 1; h--) {
            double creux = h > -4 ? 0 : h > -11 ? (-3 - h) * .45 : 3.2 - (-11 - h) * 1.1, w = large(Math.max(debut, v), debut, avant, plein, fin + (h < -11 ? 2 : 0));
            double bruit = h > -4 ? 0 : b.c.bruit(b.wx(u, v) * .28 + h * .1, b.wz(u, v) * .28 + h * .35) * 3 - 1;
            if (Math.abs(u) > w - creux - bruit || v < debut + Math.max(0, creux + bruit)) continue;
            if (but && h > -6 && but(u, v)) continue;
            b.bloc(u, h, v, h == 0 ? sol.en(u, h, v) : flanc.en(u, h, v));
        }
    }

    static boolean but(int u, int v) { return Math.abs(u) <= 2 && v >= 26 && v <= 30; }

    // Le puits du but : parois et fond lumineux aux couleurs du camp, qu'on voit d'en face.
    static void puits(Bati b, int k, B margelle, B coin) {
        for (int u = -3; u <= 3; u++) for (int v = 25; v <= 31; v++) {
            if (but(u, v)) { b.bloc(u, -6, v, MER).bloc(u, -5, v, verre(k)).boite(u, -4, v, u, 0, v, AIR); continue; }
            for (int h = -6; h < 0; h++) b.bloc(u, h, v, h % 3 == 0 ? OR : laine(k));
            b.bloc(u, 0, v, Math.abs(u) == 3 && (v == 25 || v == 31) ? coin : margelle);
        }
    }

    // Le perron, de la cour à la terrasse, et ses rampes.
    static void perron(Bati b, int demi, Material marche, B plein, B rampe) {
        for (int i = 0; i < TERRASSE; i++) {
            b.boite(-demi, 1, 32 + i, demi, i, 32 + i, plein).marches(-demi, 32 + i, demi, 32 + i, i + 1, marche, FOND, false);
            for (int q = -1; q <= 1; q += 2) b.boite(q * (demi + 1), 1, 32 + i, q * (demi + 1), i + 2, 32 + i, rampe);
        }
    }

    // ---------- Pont d'Albâtre : une citadelle blanche, son temple et son dôme ----------

    static final Material MARBRE = Material.QUARTZ_STAIRS;
    static final B DALLE = de(Material.STEP, 7), DALLE_HAUTE = de(Material.STEP, 15), MARBRE_GRIS = de(Material.STONE, 4), DIORITE = de(Material.STONE, 3), TURQUOISE = de(Material.PRISMARINE, 1), ABYSSE = de(Material.PRISMARINE, 2), BUIS = de(Material.LEAVES, 4);

    static void albatre(Bati b, int k) {
        eperon(b, 22, 10, 15, 62, true, (u, h, v) -> {
            double w = large(v, 22, 10, 15, 62);
            if (v == 22 || Math.abs(u) > w - 1.2) return QUARTZ_TAILLE;
            if (v > 34) return MARBRE_GRIS;
            return u == 0 || Math.abs(u) == 6 ? QUARTZ : (Math.floorDiv(u + 60, 2) + Math.floorDiv(v, 2)) % 2 == 0 ? MARBRE_GRIS : QUARTZ;
        }, (u, h, v) -> {
            double n = b.c.bruit(b.wx(u, v) * .35, b.wz(u, v) * .35 + h * .6);
            return h > -4 ? (h == -3 ? QUARTZ_TAILLE : MARBRE_GRIS) : h < -13 ? (n < .5 ? de(Material.MOSSY_COBBLESTONE) : PIERRE) : n < .4 ? DIORITE : n < .7 ? PIERRE : de(Material.STONE, 5);
        });
        puits(b, k, OR, MER);
        // La porte du pont : deux piles jumelées et un arc, le vitrail du camp au-dessus.
        for (int q = -1; q <= 1; q += 2) {
            b.boite(q * 5, 1, 22, q * 6, 10, 23, QUARTZ).boite(q * 5, 1, 22, q * 6, 1, 23, QUARTZ_TAILLE).boite(q * 5, 6, 22, q * 6, 6, 23, QUARTZ_TAILLE);
            b.corniche(Math.min(q * 5, q * 6), 22, Math.max(q * 5, q * 6), 23, 10, MARBRE, true);
            b.etendard(q * 5, 21, 9, 3, 0, laine(k), laine(k), OR);
            b.boite(q * 5, 11, 22, q * 6, 11, 23, QUARTZ_TAILLE).boite(q * 5, 12, 22, q * 6, 12, 23, de(Material.NETHERRACK)).boite(q * 5, 13, 22, q * 6, 13, 23, de(Material.FIRE));
        }
        b.arc(-4, 4, 6, 11, 22, 23, QUARTZ, MARBRE).boite(-4, 12, 22, 4, 12, 23, QUARTZ_TAILLE);
        for (int u = -3; u <= 3; u++) for (int h = 13; h <= 16 - Math.abs(u); h++) b.boite(u, h, 22, u, h, 23, h == 16 - Math.abs(u) ? QUARTZ : verre(k));
        b.boite(0, 17, 22, 0, 18, 23, OR);
        // Les ailes : une galerie d'arcs de chaque côté de la cour, ouverte sur la mer.
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            for (int v = 25; v <= 33; v += 4) { a.boite(12, 1, v, 12, 6, v, COLONNE).marche(11, 1, v, MARBRE, DROITE, false).marche(13, 1, v, MARBRE, GAUCHE, false).marche(11, 6, v, MARBRE, DROITE, true).marche(13, 6, v, MARBRE, GAUCHE, true); }
            for (int v = 26; v <= 32; v++) {
                if (v == 29) continue;
                a.bloc(12, 1, v, BUIS);
                int m = (v - 25) % 4;
                if (m != 2) a.marche(12, 6, v, MARBRE, m == 1 ? DEVANT : FOND, true);
            }
            a.boite(12, 7, 24, 12, 7, 34, QUARTZ).boite(12, 8, 24, 12, 8, 34, DALLE).marches(13, 24, 13, 34, 7, MARBRE, GAUCHE, true).marches(11, 24, 11, 34, 7, MARBRE, DROITE, true);
            for (int v = 25; v <= 33; v += 4) a.bloc(12, 8, v, QUARTZ_TAILLE).bloc(12, 9, v, v == 29 ? OR : MER);
            // Tourelle à l'angle de la cour, puis la grande tour contre le temple.
            tour(a, 13, 23, 2.6, -5, 10, 9, k); tour(a, 16, 43, 4.4, -8, 22, 17, k);
            a.cypres(9, 1, 33, 7).bloc(9, 1, 24, BUIS).bloc(10, 1, 24, BUIS).bloc(10, 1, 25, BUIS);
        }
        // La terrasse du départ, son mur et son garde-corps.
        for (int v = 35; v <= 46; v++) for (int u = -12; u <= 12; u++) for (int h = 1; h <= TERRASSE; h++) b.bloc(u, h, v, h < TERRASSE ? (Math.abs(u) % 4 == 2 ? COLONNE : MARBRE_GRIS) : v == 35 || Math.abs(u) == 12 ? QUARTZ_TAILLE : Math.abs(u) <= 1 ? laine(k) : (u + v) % 2 == 0 ? QUARTZ : MARBRE_GRIS);
        perron(b, 4, MARBRE, QUARTZ, QUARTZ);
        for (int q = -1; q <= 1; q += 2) {
            b.balustrade(q * 5, 35, q * 12, 35, TERRASSE + 1, de(Material.COBBLE_WALL), DALLE, QUARTZ_TAILLE).balustrade(q * 12, 36, q * 12, 41, TERRASSE + 1, de(Material.COBBLE_WALL), DALLE, QUARTZ_TAILLE);
            b.bloc(q * 5, 5, 35, QUARTZ).bloc(q * 5, 6, 35, MER);
        }
        temple(b, k);
    }

    // Tour ronde : fenêtres hautes, bandeaux, couronne de créneaux et toit pointu aux couleurs du camp.
    static void tour(Bati b, int u, int v, double r, int bas, int haut, int pente, int k) {
        b.tour(u, v, r, bas, haut, (h, a) -> {
            double t = a / Math.PI * 4;
            boolean baie = Math.abs(t - Math.round(t)) < .22 && Math.round(t) % 2 == 0;
            int e = Math.floorMod(h - haut + 2, 8);
            return h == haut - 1 || e == 0 ? QUARTZ_TAILLE : baie && h > 3 && h < haut - 1 && e > 2 && e < 6 ? verre(k) : h < 0 ? DIORITE : Math.round(t) % 2 != 0 && r > 3 ? COLONNE : QUARTZ;
        });
        for (int i = 1; i < r + 1; i++) b.disque(u, bas - i, v, 0, r - i * .9, DIORITE);   // cul-de-lampe
        b.disque(u, haut, v, 0, r + .2, QUARTZ);
        b.disque(u, haut + 1, v, r - .6, r + 1, QUARTZ_TAILLE);
        b.cone(u, v, r + 1, haut + 2, pente / (r + 1), laine(k), OR);
        for (int i = 0; i < 3; i++) b.bloc(u, haut + 2 + pente + i, v, i == 2 ? OR : de(Material.IRON_FENCE));
    }

    static void temple(Bati b, int k) {
        int t = TERRASSE;
        // Le mur du fond, sa grande porte vitrée, éclairée de derrière.
        b.boite(-12, t + 1, 46, 12, t + 11, 47, QUARTZ);
        for (int u = -11; u <= 11; u++) if (Math.abs(u) % 3 == 2) b.boite(u, t + 1, 46, u, t + 11, 46, COLONNE);
        for (int u = -3; u <= 3; u++) for (int h = t + 1; h <= t + 9 - Math.abs(u) / 2 - (Math.abs(u) == 3 ? 1 : 0); h++) b.bloc(u, h, 47, MER).bloc(u, h, 46, Math.abs(u) == 3 || h == t + 9 - Math.abs(u) / 2 ? OR : u == 0 || h == t + 5 ? QUARTZ_TAILLE : verre(k));
        for (int q = -1; q <= 1; q += 2) b.etendard(q * 7, 45, t + 10, t + 3, 1, laine(k), laine(k), OR);
        // Le portique : six colonnes, l'architrave et le fronton.
        for (int u : new int[] { -11, -7, -4, 4, 7, 11 }) b.colonne(u, 42, t + 1, t + 10, COLONNE, MARBRE);
        b.boite(-12, t + 11, 42, 12, t + 11, 46, QUARTZ).boite(-12, t + 12, 41, 12, t + 12, 50, QUARTZ_TAILLE).marches(-13, 40, 13, 40, t + 12, MARBRE, FOND, true);
        for (int q = -1; q <= 1; q += 2) b.boite(q * 13, t + 12, 41, q * 13, t + 12, 50, DALLE_HAUTE);
        for (int u = -9; u <= 9; u += 6) b.bloc(u, t + 10, 44, de(Material.IRON_FENCE)).bloc(u, t + 9, 44, LUEUR);
        for (int u = -13; u <= 13; u++) {
            int e = 13 - Math.abs(u), h = t + 13 + e / 2;
            for (int v = 40; v <= 50; v++) b.bloc(u, h, v, e % 2 == 0 ? DALLE : QUARTZ);
            for (int y = t + 13; y < h; y++) b.bloc(u, y, 42, laine(k)).bloc(u, y, 50, QUARTZ);
        }
        for (int u = -4; u <= 4; u++) for (int h = -3; h <= 3; h++) { double d = Math.hypot(u, h); if (t + 15 + h >= t + 13 && t + 15 + h < t + 13 + (13 - Math.abs(u)) / 2 && (d < 1.6 || d < 3.3 && (u == 0 || h == 0 || Math.abs(u) == Math.abs(h)))) b.bloc(u, t + 15 + h, 42, OR); }
        b.boite(0, t + 20, 40, 0, t + 21, 40, OR);
        // Le tambour et le dôme.
        b.tour(0, 55, 8.4, 0, t + 19, (h, a) -> { double q = a / Math.PI * 8, e = Math.abs(q - Math.round(q)); return h < t + 11 ? (h % 4 == 3 ? QUARTZ_TAILLE : QUARTZ) : h == t + 19 || h == t + 12 ? QUARTZ_TAILLE : e < .28 ? COLONNE : h > t + 13 && h < t + 18 ? verre(k) : QUARTZ; });
        b.disque(0, t + 12, 55, 0, 7, MER);
        b.disque(0, t + 20, 55, 6.8, 9.4, DALLE).disque(0, t + 19, 55, 8.5, 9.4, DALLE_HAUTE);
        b.dome(0, 55, t + 20, 7.6, TURQUOISE, OR, MER, OR);
        // Deux chutes d'eau au pied des tours, hors de l'espace où l'on construit.
        for (int q = -1; q <= 1; q += 2) for (int i = 0; i < 3; i++) { b.boite(q * 17, -2, 50 + i, q * 17, MER_H, 50 + i, EAU).bloc(q * 17, -1, 50 + i, DALLE).bloc(q * 16, -1, 50 + i, QUARTZ); }
    }

    // ---------- Les Canaux : une ville sur l'eau, son palais et son campanile ----------

    static final Material TUILE = Material.BRICK_STAIRS, PIERRE_TAILLEE = Material.SMOOTH_STAIRS;
    static final B BRIQUES = de(Material.BRICK), TUF = de(Material.SANDSTONE, 2), PIEU = de(Material.LOG, 1), ANDESITE = de(Material.STONE, 6), CISELE = de(Material.SMOOTH_BRICK, 3);

    static void canaux(Bati b, int k, int s) {
        // Le quai : un môle de brique sur pilotis, d'aplomb dans l'eau.
        for (int v = 22; v <= 62; v++) for (int u = -21; u <= 21; u++) {
            int w = v < 26 ? 11 : v < 42 ? 14 : 21;
            if (Math.abs(u) > w) continue;
            boolean bord = Math.abs(u) == w || v == 22 || v == 62 || v == 42 && Math.abs(u) > 14 || v == 26 && Math.abs(u) > 11;
            for (int h = MER_H - 1; h <= 0; h++) {
                if (h > -6 && but(u, v) || !bord && h < -7) continue;
                b.bloc(u, h, v, h == 0 ? (bord ? ANDESITE : v > 31 ? BRIQUE : Math.abs(u) % 6 == 0 || v % 6 == 4 ? BRIQUES : (u + v) % 2 == 0 ? BRIQUE : ANDESITE)
                    : h == -1 ? ANDESITE : h < MER_H + 3 ? (b.c.alea(b.wx(u, v), b.wz(u, v) + h) < .5 ? de(Material.SMOOTH_BRICK, 1) : de(Material.MOSSY_COBBLESTONE)) : (u + v) % 5 == 0 ? BRIQUE : BRIQUES);
            }
        }
        for (int u : new int[] { -10, -6, 6, 10 }) b.boite(u, MER_H - 1, 21, u, -2, 21, PIEU);
        for (int q = -1; q <= 1; q += 2) for (int v = 28; v < 42; v += 4) b.boite(q * 15, MER_H - 1, v, q * 15, -2, v, PIEU);
        puits(b, k, QUARTZ, LUEUR);
        porte(b, k);
        // La cour : lampadaires, étal d'un côté, caisses et tonneaux de l'autre.
        for (int q = -1; q <= 1; q += 2) {
            lampadaire(b, q * 13, 1, 27); lampadaire(b, q * 13, 1, 34);
            b.balustrade(q * 14, 26, q * 14, 41, 1, de(Material.COBBLE_WALL), de(Material.STEP, 5), CISELE);
            for (int v = 28; v < 42; v += 6) pieu(b, q * 17, v, k);
        }
        Bati e = s < 0 ? b : b.miroir();
        for (int v = 27; v <= 31; v++) { e.bloc(11, 1, v, SAPIN); if (v == 27 || v == 31) e.boite(9, 1, v, 9, 3, v, de(Material.FENCE)).boite(12, 1, v, 12, 4, v, de(Material.FENCE)); for (int u = 8; u <= 12; u++) e.bloc(u, u < 10 ? 4 : 5, v, laine(v % 2 == 0 ? k : 0)); }
        e.bloc(11, 2, 28, de(Material.MELON_BLOCK)).bloc(11, 2, 30, de(Material.PUMPKIN));
        e.boite(-12, 1, 28, -11, 1, 29, PIEU).bloc(-12, 2, 28, PIEU).bloc(-12, 1, 31, PAILLE).bloc(-11, 1, 32, de(Material.BOOKSHELF)).bloc(-12, 1, 32, PIEU).bloc(-12, 2, 32, PAILLE);
        // La terrasse, sur une rangée de voûtes.
        for (int v = 35; v <= 44; v++) for (int u = -14; u <= 14; u++) for (int h = 1; h <= TERRASSE; h++)
            b.bloc(u, h, v, h == TERRASSE ? (v == 35 || Math.abs(u) == 14 ? ANDESITE : Math.abs(u) <= 1 ? laine(k) : (Math.floorDiv(u + 40, 2) + Math.floorDiv(v, 2)) % 2 == 0 ? TUF : BRIQUES) : v == 35 && (Math.abs(u) == 7 || Math.abs(u) == 8 || Math.abs(u) == 11 || Math.abs(u) == 12) ? (h == 1 ? LUEUR : verre(k)) : v == 35 && Math.abs(u) % 2 == 1 ? BRIQUE : BRIQUES);
        perron(b, 4, PIERRE_TAILLEE, BRIQUE, ANDESITE);
        for (int q = -1; q <= 1; q += 2) { b.balustrade(q * 5, 35, q * 14, 35, TERRASSE + 1, de(Material.COBBLE_WALL), de(Material.STEP, 5), CISELE).balustrade(q * 14, 36, q * 14, 43, TERRASSE + 1, de(Material.COBBLE_WALL), de(Material.STEP, 5), CISELE); lampadaire(b, q * 5, TERRASSE + 3, 35); }
        palais(b, k);
        campanile(e, 17, 51, k);
        chapelle(e, -17, 51, k);
    }

    static void lampadaire(Bati b, int u, int h, int v) { b.boite(u, h, v, u, h + 2, v, de(Material.IRON_FENCE)).bloc(u, h + 3, v, LUEUR).bloc(u, h + 4, v, de(Material.STEP, 5)); }

    // Pieu d'amarrage rayé, aux couleurs du camp.
    static void pieu(Bati b, int u, int v, int k) { for (int h = MER_H - 1; h <= -7; h++) b.bloc(u, h, v, Math.floorMod(h, 3) == 0 ? laine(0) : laine(k)); b.bloc(u, -6, v, OR); }

    // La porte du pont : deux pavillons et une galerie couverte par-dessus.
    static void porte(Bati b, int k) {
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            a.boite(5, 1, 22, 10, 8, 25, TUF).boite(5, 1, 22, 10, 1, 25, BRIQUE).boite(5, 5, 22, 10, 5, 25, ANDESITE);
            for (int u : new int[] { 5, 10 }) for (int v : new int[] { 22, 25 }) a.boite(u, 1, v, u, 8, v, BRIQUE);
            for (int u : new int[] { 7, 8 }) for (int v : new int[] { 22, 25 }) a.boite(u, 2, v, u, 3, v, verre(k)).boite(u, 6, v, u, 7, v, verre(4)).bloc(u, 6, v == 22 ? 23 : 24, LUEUR);
            a.marches(7, 21, 8, 21, 5, PIERRE_TAILLEE, FOND, true).bloc(7, 6, 21, BUIS).bloc(8, 6, 21, BUIS);
        }
        b.arc(-4, 4, 5, 10, 22, 25, TUF, Material.SANDSTONE_STAIRS).boite(-10, 9, 22, 10, 9, 25, ANDESITE);
        for (int u = -4; u <= 4; u++) for (int v : new int[] { 22, 25 }) b.bloc(u, 10, v, u % 2 == 0 ? BRIQUE : verre(4));
        for (int q = -1; q <= 1; q += 2) b.boite(q * 10, 10, 22, q * 5, 10, 25, BRIQUE);
        b.couche().toit(22, 25, -10, 10, 11, TUILE, BRIQUES, TUF);
        for (int v = 21; v <= 26; v += 5) b.boite(-1, 9, v, 1, 12, v, ANDESITE).bloc(0, 10, v, OR).bloc(0, 11, v, laine(k)).bloc(-1, 11, v, laine(k)).bloc(1, 11, v, laine(k)).bloc(0, 13, v, OR);
    }

    static void palais(Bati b, int k) {
        int t = TERRASSE;
        B rose = argile(6), clair = TUF;
        b.boite(-14, t, 44, 14, t + 16, 56, clair);
        b.boite(-13, t + 1, 45, 13, t + 15, 55, AIR);
        // Rez-de-chaussée : cinq arcs sur une galerie éclairée.
        b.boite(-14, t + 1, 45, 14, t + 6, 45, BRIQUES);
        for (int i = -2; i <= 2; i++) {
            int m = i * 5;
            for (int u = m - 1; u <= m + 1; u++) b.boite(u, t + 1, 44, u, t + 5, 44, AIR).boite(u, t + 1, 45, u, t + 4, 45, verre(k)).boite(u, t + 1, 46, u, t + 4, 46, LUEUR);
            b.marche(m - 1, t + 5, 44, Material.SANDSTONE_STAIRS, GAUCHE, true).marche(m + 1, t + 5, 44, Material.SANDSTONE_STAIRS, DROITE, true);
            for (int u : new int[] { m - 2, m + 2 }) b.boite(u, t + 1, 44, u, t + 5, 44, QUARTZ).bloc(u, t + 1, 44, QUARTZ_TAILLE);
        }
        b.boite(-14, t + 6, 44, 14, t + 6, 44, QUARTZ_TAILLE).marches(-14, 43, 14, 43, t + 6, MARBRE, FOND, true);
        // Deux étages de fenêtres à lancette, balcon au milieu.
        for (int f = 0; f < 2; f++) {
            int h = t + 7 + f * 5;
            for (int u = -14; u <= 14; u++) for (int y = h; y < h + 4; y++) b.bloc(u, y, 44, f == 0 ? rose : argile(0));
            for (int i = -4; i <= 4; i++) {
                int u = i * 3;
                b.boite(u, h, 44, u, h + 2, 44, AIR).boite(u, h, 45, u, h + 2, 45, i % 2 == 0 ? verre(4) : verre(k)).boite(u, h, 46, u, h + 2, 46, LUEUR).marche(u, h + 3, 44, MARBRE, FOND, true).bloc(u, h, 44, de(Material.COBBLE_WALL));
                b.boite(u - 1, h, 44, u - 1, h + 2, 44, COLONNE).boite(u + 1, h, 44, u + 1, h + 2, 44, COLONNE);
            }
            b.boite(-14, h + 4, 44, 14, h + 4, 44, QUARTZ);
        }
        b.boite(-4, t + 7, 42, 4, t + 7, 43, QUARTZ).marches(-4, 42, 4, 42, t + 6, MARBRE, FOND, true);
        for (int u = -4; u <= 4; u++) b.bloc(u, t + 8, 42, u % 4 == 0 ? QUARTZ_TAILLE : BUIS);
        for (int q = -1; q <= 1; q += 2) { b.etendard(q * 9, 43, t + 15, t + 8, 1, laine(k), laine(k), OR); for (int h = t + 1; h <= t + 16; h++) b.bloc(q * 14, h, 44, h % 2 == 0 ? QUARTZ : ANDESITE).bloc(q * 14, h, 56, h % 2 == 0 ? QUARTZ : ANDESITE); }
        b.corniche(-14, 44, 14, 56, t + 16, MARBRE, true);
        b.croupe(-14, 44, 14, 56, t + 17, TUILE, BRIQUES, 6);
        // Le fronton de l'horloge.
        b.boite(-4, t + 17, 43, 4, t + 23, 45, clair).boite(-4, t + 17, 43, -4, t + 23, 43, QUARTZ).boite(4, t + 17, 43, 4, t + 23, 43, QUARTZ);
        for (int u = -3; u <= 3; u++) for (int h = -3; h <= 3; h++) { double d = Math.hypot(u, h); if (d < 3.3) b.bloc(u, t + 20 + h, 42, d > 2.4 ? OR : u == 0 && h >= 0 || h == 0 && u >= 0 && u < 2 ? de(Material.COAL_BLOCK) : QUARTZ); }
        b.toit(-4, 4, 43, 45, t + 24, TUILE, BRIQUES, clair);
        b.bloc(0, t + 30, 42, OR).bloc(0, t + 31, 42, OR);
        for (int u : new int[] { -10, 10 }) b.boite(u, t + 18, 50, u, t + 23, 50, BRIQUES).bloc(u, t + 24, 50, de(Material.COBBLE_WALL));
    }

    // Le clocher : fût de brique, beffroi ouvert, flèche aux couleurs du camp.
    static void campanile(Bati b, int u, int v, int k) {
        b.boite(u - 3, 1, v - 3, u + 3, 26, v + 3, BRIQUES);
        for (int q = -3; q <= 3; q += 3) for (int[] p : new int[][] { { q, -3 }, { q, 3 }, { -3, q }, { 3, q } }) b.boite(u + p[0], 1, v + p[1], u + p[0], 26, v + p[1], q == 0 ? BRIQUES : TUF);
        for (int h = 6; h < 25; h += 6) for (int[] p : new int[][] { { 0, -3 }, { 0, 3 }, { -3, 0 }, { 3, 0 } }) b.boite(u + p[0], h, v + p[1], u + p[0], h + 2, v + p[1], verre(k));
        b.boite(u - 3, 1, v - 3, u + 3, 3, v + 3, ANDESITE);
        b.boite(u - 3, 27, v - 3, u + 3, 27, v + 3, QUARTZ_TAILLE).corniche(u - 3, v - 3, u + 3, v + 3, 27, MARBRE, true);
        for (int[] p : new int[][] { { -3, -3 }, { -3, 3 }, { 3, -3 }, { 3, 3 }, { 0, -3 }, { 0, 3 }, { -3, 0 }, { 3, 0 } }) b.boite(u + p[0], 28, v + p[1], u + p[0], 32, v + p[1], COLONNE);
        b.boite(u, 31, v, u, 32, v, OR).boite(u - 1, 30, v - 1, u + 1, 30, v + 1, OR).boite(u, 28, v, u, 28, v, LUEUR);
        b.boite(u - 3, 33, v - 3, u + 3, 34, v + 3, QUARTZ).corniche(u - 3, v - 3, u + 3, v + 3, 34, MARBRE, true);
        for (int i = 0; i <= 13; i++) { int r = (int) Math.round(3.4 * (1 - i / 13.0)); b.boite(u - r, 35 + i, v - r, u + r, 35 + i, v + r, laine(k)); for (int a = -r; a <= r; a += Math.max(1, 2 * r)) b.bloc(u + a, 35 + i, v - r, OR).bloc(u + a, 35 + i, v + r, OR); }
        b.boite(u, 49, v, u, 51, v, OR);
    }

    static void chapelle(Bati b, int u, int v, int k) {
        b.tour(u, v, 4.6, 1, 13, (h, a) -> { double t = a / Math.PI * 4, e = Math.abs(t - Math.round(t)); return h == 1 || h == 13 ? QUARTZ_TAILLE : e > .33 ? COLONNE : h > 3 && h < 11 && Math.round(t) % 2 == 0 ? verre(k) : TUF; });
        b.disque(u, 2, v, 0, 3, LUEUR).disque(u, 14, v, 3.5, 5.6, DALLE).disque(u, 13, v, 4.6, 5.6, DALLE_HAUTE);
        b.dome(u, v, 14, 4.8, TURQUOISE, OR, MER, OR);
    }

    // Deux rangées de maisons bordent le grand canal, hors de portée des joueurs ; des gondoles au pied.
    static void canal(Chantier c) {
        B[] murs = { argile(4), argile(6), argile(1), argile(0), TUF, argile(14), BRIQUES, argile(8) };
        for (int q = -1; q <= 1; q += 2) {
            int z = -46, n = 0;
            while (z < 40) {
                int demi = 3 + (n * 5 + (q > 0 ? 2 : 0)) % 3, etages = 4 + (n * 7 + (q > 0 ? 3 : 1)) % 4;
                int recul = n % 3 == 1 ? 2 : 0;
                maison(Bati.face(c, q * (28 + recul), SOL + MER_H, z + demi, -q, 0), demi, etages, murs[(n * 3 + (q > 0 ? 4 : 0)) % murs.length], n);
                z += demi * 2 + 1 + (n % 4 == 3 ? 3 : 0); n++;
            }
            for (int i = 0; i < 4; i++) gondole(new Bati(c, q * (i % 2 == 0 ? 23 : 14), SOL + MER_H + 1, -30 + i * 20 + (q > 0 ? 6 : 0), 1, 0, 0, 1), i < 2 ? 14 : 11);
        }
    }

    static void maison(Bati b, int demi, int etages, B mur, int n) {
        int fond = 7, haut = 3 + etages * 4;
        b.boite(-demi, -1, 0, demi, 2, fond, BRIQUE).boite(-demi, 3, 0, demi, haut, fond, mur);
        for (int u = -demi; u <= demi; u += demi * 2) for (int h = 3; h <= haut; h++) b.bloc(u, h, 0, h % 2 == 0 ? TUF : BRIQUES);
        for (int f = 0; f < etages; f++) {
            int h = 4 + f * 4;
            b.boite(-demi, h - 1, 0, demi, h - 1, 0, f % 2 == 0 ? TUF : mur);
            for (int u = -demi + 1; u < demi; u++) {
                if (demi == 3 ? Math.abs(u) != 2 : u % 3 != 0) continue;
                boolean allumee = b.c.alea(b.wx(u, 0), b.wz(u, 0) + h) < .6;
                b.boite(u, h, 0, u, h + 1, 0, AIR).boite(u, h, 1, u, h + 1, 1, allumee ? verre(4) : verre(9)).bloc(u, h, 2, allumee ? LUEUR : mur);
                b.marche(u, h + 2, -1, Material.SANDSTONE_STAIRS, FOND, true);
                if ((u + f + n) % 2 == 0) b.marche(u, h - 1, -1, Material.SANDSTONE_STAIRS, FOND, true).bloc(u, h, -1, BUIS);
            }
            if (f == 1 && n % 2 == 0) { b.boite(-demi + 1, h - 1, -2, demi - 1, h - 1, -1, de(Material.WOOD_STEP, 9)); for (int u = -demi + 1; u < demi; u++) b.bloc(u, h, -2, de(Material.SPRUCE_FENCE)); }
        }
        // La porte sur l'eau et ses marches.
        b.boite(0, 1, 0, 0, 3, 0, SAPIN).boite(-1, 1, -1, 1, 1, -2, de(Material.STEP, 5));
        b.corniche(-demi, 0, demi, fond, haut, Material.SANDSTONE_STAIRS, true);
        if (n % 3 == 2) b.croupe(-demi, 0, demi, fond, haut + 1, TUILE, BRIQUES, 5);
        else if (n % 3 == 1) b.couche().toit(0, fond, -demi, demi, haut + 1, TUILE, BRIQUES, mur);
        else b.toit(-demi, demi, 0, fond, haut + 1, TUILE, BRIQUES, mur);
        b.boite(demi - 1, haut + 1, 5, demi - 1, haut + 5, 5, BRIQUES).bloc(demi - 1, haut + 6, 5, de(Material.COBBLE_WALL));
    }

    static void gondole(Bati b, int k) {
        for (int v = -4; v <= 4; v++) { b.bloc(0, 0, v, CHENE_NOIR); if (Math.abs(v) < 3) b.bloc(-1, 0, v, de(Material.WOOD_STEP, 5)).bloc(1, 0, v, de(Material.WOOD_STEP, 5)); }
        b.bloc(0, 1, -4, CHENE_NOIR).bloc(0, 2, -4, OR).bloc(0, 1, 4, CHENE_NOIR).bloc(0, 1, 1, laine(k)).bloc(0, 1, 2, laine(k));
    }

    // ---------- Les Cent Marches : une pyramide dans la jungle, le but à son sommet ----------

    static final int SOMMET = 8, RECUL_BUT = 17;   // le but, par rapport à celui des autres cartes
    static final B MOUSSUE = de(Material.SMOOTH_BRICK, 1), FENDUE = de(Material.SMOOTH_BRICK, 2), MOUSSE = de(Material.MOSSY_COBBLESTONE), JUNGLE_FEUILLES = de(Material.LEAVES, 3 | 4);

    static B vieille(Bati b, int u, int h, int v) { double n = b.c.bruit(b.wx(u, v) * .35 + h * .2, b.wz(u, v) * .35 - h * .3) * .7 + b.c.alea(b.wx(u, v) * 31 + h, b.wz(u, v)) * .3; return n < .36 ? MOUSSUE : n < .46 ? FENDUE : n < .55 ? MOUSSE : BRIQUE; }

    static void marches(Bati b, int k) {
        eperon(b, 22, 12, 20, 70, false, (u, h, v) -> Math.abs(u) <= 4 && v < 33 ? (u == 0 || (u + v) % 2 == 0 ? ANDESITE : vieille(b, u, h, v)) : v < 33 && Math.abs(u) < 11 ? b.c.palette(b.wx(u, v), b.wz(u, v), .3, BRIQUE, MOUSSUE, HERBE, PAVE) : b.c.palette(b.wx(u, v), b.wz(u, v), .15, HERBE, HERBE, PODZOL, MOUSSE),
            (u, h, v) -> { double n = b.c.bruit(b.wx(u, v) * .3, b.wz(u, v) * .3 + h * .5); return h > -3 ? TERRE : n < .3 ? MOUSSE : n < .6 ? PIERRE : de(Material.STONE, 5); });
        // Quatre degrés de deux blocs, chacun en retrait, une frise en haut de chacun.
        for (int i = 0; i < SOMMET / 2; i++) {
            int w = 17 - i * 2, v0 = 33 + i * 2, v1 = 65 - i;
            for (int h = i * 2 + 1; h <= i * 2 + 2; h++) for (int v = v0; v <= v1; v++) for (int u = -w; u <= w; u++) {
                boolean bord = Math.abs(u) == w || v == v0 || v == v1;
                b.bloc(u, h, v, bord && h % 2 == 0 ? ((u + v) % 4 == 0 ? CISELE : ANDESITE) : h == SOMMET && !bord ? ((Math.floorDiv(u + 60, 2) + Math.floorDiv(v, 2)) % 2 == 0 ? ANDESITE : vieille(b, u, h, v)) : vieille(b, u, h, v));
            }
            // Des vasques et des buissons aux angles, des lianes sur les faces.
            for (int q = -1; q <= 1; q += 2) {
                if (i < 3) b.bloc(q * w, i * 2 + 3, v0, CISELE).bloc(q * w, i * 2 + 4, v0, LUEUR);
                for (int u = 7; u < w; u++) if (b.c.alea(b.wx(q * u, v0) + i * 7, b.wz(q * u, v0)) < .28) liane(b, q * u, i * 2 + 2, v0 - 1, FOND, 2);
                for (int v = v0 + 2; v < v1; v++) if (b.c.alea(b.wx(q * w, v), b.wz(q * w, v) + i) < .3) liane(b, q * (w + 1), i * 2 + 2, v, q > 0 ? GAUCHE : DROITE, 2); else if (i < 3 && b.c.alea(b.wx(q * w, v) + 5, b.wz(q * w, v)) < .12) b.bloc(q * (w - 1), i * 2 + 3, v, JUNGLE_FEUILLES);
            }
        }
        // Le grand escalier, entre deux rampes à têtes de serpent.
        for (int i = 0; i < SOMMET; i++) {
            b.boite(-4, 1, 31 + i, 4, i, 31 + i, BRIQUE).marches(-4, 31 + i, 4, 31 + i, i + 1, PIERRE_TAILLEE, FOND, false).bloc(0, i, 31 + i, BRIQUE);
            for (int q = -1; q <= 1; q += 2) b.boite(q * 5, 1, 31 + i, q * 6, i + 1, 31 + i, i % 3 == 2 ? CISELE : MOUSSUE).boite(q * 5, i + 2, 31 + i, q * 6, i + 2, 31 + i, i == SOMMET - 1 ? CISELE : de(Material.STEP, 5));
        }
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            serpent(a.a(5, 0, 28), k);
            a.boite(5, SOMMET + 2, 38, 6, SOMMET + 2, 38, de(Material.NETHERRACK)).boite(5, SOMMET + 3, 38, 6, SOMMET + 3, 38, de(Material.FIRE));
            // Deux obélisques à l'entrée du pont.
            a.boite(7, 1, 23, 9, 1, 25, CISELE).boite(7, 2, 23, 9, 2, 25, ANDESITE);
            for (int h = 3; h <= 11; h++) a.bloc(8, h, 24, h == 5 || h == 9 ? OR : h % 2 == 1 ? CISELE : laine(k));
            for (int h = 3; h <= 8; h++) a.bloc(7, h, 24, vieille(a, 7, h, 24)).bloc(9, h, 24, vieille(a, 9, h, 24)).bloc(8, h, 23, h == 6 ? OR : laine(k)).bloc(8, h, 25, vieille(a, 8, h, 25));
            a.bloc(8, 12, 24, OR);
            fromager(a, 16, 28, 11); fromager(a, 19, 48, 15); fromager(a, 16, 67, 13);
            for (int[] p : new int[][] { { 11, 27 }, { 12, 31 }, { 10, 30 }, { 14, 26 } }) if (!a.vide(p[0], 0, p[1]) && a.vide(p[0], 1, p[1])) a.bloc(p[0], 1, p[1], JUNGLE_FEUILLES);
        }
        puits(b.a(0, SOMMET, RECUL_BUT), k, OR, LUEUR);
        sanctuaire(b, k);
    }

    // Une liane qui pend contre le bloc situé vers « sens ».
    static void liane(Bati b, int u, int h, int v, int sens, int longueur) {
        int dx = SENS[sens][0] * b.ux + SENS[sens][1] * b.vx, dz = SENS[sens][0] * b.uz + SENS[sens][1] * b.vz;
        for (int i = 0; i < longueur && b.vide(u, h - i, v); i++) b.bloc(u, h - i, v, de(Material.VINE, dz > 0 ? 1 : dx < 0 ? 2 : dz < 0 ? 4 : 8));
    }

    // Tête de serpent à plumes, au pied d'une rampe, tournée vers le pont.
    static void serpent(Bati b, int k) {
        b.boite(0, 1, 0, 1, 3, 2, BRIQUE).boite(0, 1, -2, 1, 1, -1, MOUSSUE).boite(0, 3, -2, 1, 3, -1, CISELE).boite(0, 2, -1, 1, 2, -1, laine(k)).bloc(0, 2, -2, QUARTZ).bloc(1, 2, -2, QUARTZ);
        b.boite(-1, 3, 0, -1, 3, 0, LUEUR).bloc(2, 3, 0, LUEUR).boite(-1, 4, 1, 2, 4, 1, laine(k)).boite(0, 4, 0, 1, 4, 0, OR).boite(-1, 1, 1, -1, 3, 1, laine(k)).boite(2, 1, 1, 2, 3, 1, laine(k)).boite(0, 5, 1, 1, 5, 1, OR);
    }

    // Grand arbre de la jungle : contreforts, étages de feuillage, lianes.
    static void fromager(Bati b, int u, int v, int haut) {
        if (b.vide(u, 0, v) || b.vide(u + 1, 0, v + 1)) return;
        B bois = de(Material.LOG, 3);
        b.boite(u, 0, v, u + 1, haut, v + 1, bois).bloc(u - 1, 1, v, bois).bloc(u + 2, 1, v + 1, bois).bloc(u, 1, v + 2, bois).bloc(u + 1, 1, v - 1, bois);
        for (int e = 0; e < 3; e++) { int h = haut - e * 4; double r = e == 0 ? 4.6 : 2.6; int du = e == 1 ? 2 : e == 2 ? -2 : 0; b.c.boule(b.wx(u + du, v), b.y + h, b.wz(u + du, v), r, r * .5, r, JUNGLE_FEUILLES, .25); }
        b.boite(u, 1, v, u + 1, haut, v + 1, bois);
        for (int h = 2; h < haut - 3; h++) { liane(b, u - 1, h, v + 1, DROITE, 1); if (h % 3 != 0) liane(b, u + 2, h, v, GAUCHE, 1); }
    }

    // Le sanctuaire derrière le départ : une porte en gueule de jaguar, une crête à jours qui monte haut.
    static void sanctuaire(Bati b, int k) {
        int t = SOMMET;
        for (int h = t + 1; h <= t + 8; h++) for (int u = -9; u <= 9; u++) for (int v = 54; v <= 61; v++) if (Math.abs(u) == 9 || v == 54 || v == 61 || h == t + 8) b.bloc(u, h, v, vieille(b, u, h, v));
        b.corniche(-9, 54, 9, 61, t + 8, PIERRE_TAILLEE, true).boite(-9, t + 1, 54, 9, t + 1, 54, CISELE);
        for (int q = -1; q <= 1; q += 2) for (int u = 5; u <= 8; u += 3) b.boite(q * u, t + 2, 53, q * u, t + 7, 53, u == 5 ? CISELE : ANDESITE).bloc(q * u, t + 4, 53, u == 5 ? OR : laine(k));
        for (int q = -1; q <= 1; q += 2) b.boite(q * 6, t + 2, 54, q * 7, t + 6, 54, laine(k)).bloc(q * 6, t + 4, 54, OR).bloc(q * 7, t + 5, 54, OR);
        // La gueule : porte, crocs, yeux.
        b.boite(-3, t + 1, 54, 3, t + 4, 54, AIR).boite(-3, t + 1, 55, 3, t + 4, 55, verre(k)).boite(-3, t + 1, 56, 3, t + 4, 56, LUEUR);
        for (int u : new int[] { -3, -1, 1, 3 }) b.bloc(u, t + 4, 54, QUARTZ);
        b.boite(-4, t + 5, 53, 4, t + 5, 53, OR).boite(-1, t + 6, 53, 1, t + 6, 53, laine(k));
        for (int q = -1; q <= 1; q += 2) b.boite(q * 2, t + 7, 53, q * 3, t + 7, 53, MER).boite(q * 2, t + 8, 53, q * 4, t + 8, 53, CISELE);
        // La crête, en escalier, percée de jours, un soleil au milieu.
        for (int i = 0; i < 5; i++) {
            int w = 8 - i, h0 = t + 9 + i * 3;
            for (int h = h0; h < h0 + 3; h++) for (int u = -w; u <= w; u++) for (int v = 56; v <= 58; v++) {
                boolean jour = h == h0 + 1 && Math.abs(u) % 3 == 1 && Math.abs(u) < w && Math.abs(u) > 3;
                b.bloc(u, h, v, jour ? (v == 57 ? verre(k) : AIR) : h == h0 + 2 ? (Math.abs(u) % 2 == 0 ? CISELE : ANDESITE) : vieille(b, u, h, v));
            }
        }
        for (int u = -4; u <= 4; u++) for (int h = -4; h <= 4; h++) { double d = Math.hypot(u, h); if (d < 2.3) b.bloc(u, t + 16 + h, 55, d < 1.2 ? LUEUR : OR); else if (d < 4.4) b.bloc(u, t + 16 + h, 55, u == 0 || h == 0 || Math.abs(u) == Math.abs(h) ? OR : laine(k)); }
        for (int u = -3; u <= 3; u += 3) b.boite(u, t + 24, 57, u, t + 26 + (u == 0 ? 2 : 0), 57, laine(k)).bloc(u, t + 27 + (u == 0 ? 2 : 0), 57, OR);
        for (int u = -8; u <= 8; u += 2) liane(b, u, t + 7, 62, DEVANT, 5);
    }
}
