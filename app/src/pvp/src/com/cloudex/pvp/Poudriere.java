package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// La carte du TNT Tag : une place forte sur son rocher. Quatre bâtiments traversants à un étage autour d'une place, reliés
// par des ponts entre eux et au chemin de ronde, qui fait tout le tour. Aucun cul-de-sac : chaque pièce a au moins trois
// sorties, et on peut sauter de partout. Un quart est dessiné, puis tourné trois fois ; seul l'habillage change.
final class Poudriere {
    // Au-dessus du sol (h = 0) : le plancher de l'étage, des ponts et du chemin de ronde, puis le haut des murs.
    static final int ETAGE = 5, TOIT = 10;
    static final int PRES = 5, LOIN = 19, PAN = 15;     // un bâtiment va de PRES à LOIN sur les deux axes, son coin coupé vers la place
    static final int MUR = 25, BORD = 28;               // le chemin de ronde, et son parapet
    static final int MER_Y = SOL - 9;

    static final B ANDESITE = de(Material.STONE, 6), ANDESITE_BRUTE = de(Material.STONE, 5), DIORITE = de(Material.STONE, 4), GRAVIER = de(Material.GRAVEL), CISELEE = de(Material.SMOOTH_BRICK, 3), MOUSSUE = de(Material.SMOOTH_BRICK, 1),
        FENDUE = de(Material.SMOOTH_BRICK, 2), BRIQUES = de(Material.BRICK), NOIR_BOIS = de(Material.LOG_2, 1), TRONC = de(Material.LOG, 1), GRILLE = de(Material.IRON_FENCE), CLOTURE = de(Material.SPRUCE_FENCE),
        MURET = de(Material.COBBLE_WALL), DALLE = de(Material.STEP, 5), DALLE_BOIS = de(Material.WOOD_STEP, 5), INVISIBLE = de(Material.BARRIER), FEUILLES = de(Material.LEAVES, 4), TUF = de(Material.SANDSTONE, 2), TURQUOISE = de(Material.PRISMARINE, 1), ABYSSE = de(Material.PRISMARINE, 2);

    // L'habillage d'un bâtiment.
    record Style(B bas, B haut, B coin, B bandeau, B plancher, B vitre, Material marche) { }

    static final Style[] STYLES = {
        new Style(BRIQUE, BRIQUES, ANDESITE, CISELEE, de(Material.WOOD, 1), verre(14), Material.SMOOTH_STAIRS),               // la poudrière
        new Style(PAVE, QUARTZ, NOIR_BOIS, NOIR_BOIS, de(Material.WOOD, 5), verre(4), Material.DARK_OAK_STAIRS),             // la taverne
        new Style(TUF, argile(4), GRES_TAILLE, GRES_TAILLE, de(Material.WOOD, 2), verre(9), Material.SANDSTONE_STAIRS),          // la halle
        new Style(ANDESITE_BRUTE, de(Material.STONE, 3), BRIQUE, ANDESITE, de(Material.WOOD, 1), verre(1), Material.COBBLESTONE_STAIRS) };  // la forge

    static void construire(Chantier c) {
        rocher(c);
        sol(c);
        Bati[] q = { new Bati(c, 0, SOL, 0, 1, 0, 0, 1), new Bati(c, 0, SOL, 0, 0, 1, -1, 0), new Bati(c, 0, SOL, 0, -1, 0, 0, -1), new Bati(c, 0, SOL, 0, 0, -1, 1, 0) };
        for (Bati b : q) rempart(b);
        for (int i = 0; i < 4; i++) tourelle(q[i], i);
        for (int i = 0; i < 4; i++) { batiment(q[i], i); portail(q[i], i); }
        for (int i = 0; i < 4; i++) rues(q[i]);
        bombe(c);
        loin(c);
    }

    // ---------- le rocher et le sol ----------

    static void rocher(Chantier c) {
        c.disque(0, MER_Y - 3, 0, 76, (x, z, d) -> c.bruit(x * .1, z * .1) < .4 ? GRAVIER : SABLE);
        for (int y = MER_Y - 2; y <= MER_Y; y++) c.disque(0, y, 0, 76, EAU);
        for (int y = SOL - 1; y >= MER_Y - 2; y--) {
            int p = SOL - 1 - y;
            for (int x = -44; x <= 44; x++) for (int z = -44; z <= 44; z++) {
                double d = Math.hypot(Math.max(0, Math.abs(x) - 26), Math.max(0, Math.abs(z) - 26));
                if (d > 7 + p * .55 + c.bruit(x * .28 + y * .15, z * .28 - y * .2) * 3 - 1.5) continue;
                c.bloc(x, y, z, p == 0 && d > 2 ? HERBE : p < 3 && d > 2 ? TERRE : c.palette(x + y * 2, z - y * 3, .3, PIERRE, ANDESITE_BRUTE, PAVE, de(Material.MOSSY_COBBLESTONE)));
            }
        }
    }

    static void sol(Chantier c) {
        for (int x = -MUR; x <= MUR; x++) for (int z = -MUR; z <= MUR; z++) {
            int a = Math.abs(x), b = Math.abs(z), l = Math.min(a, b);
            double d = Math.hypot(x, z);
            B s;
            if (d < 11.4) s = d < 3.6 ? (x + z) % 2 == 0 ? ANDESITE : DIORITE : d > 10.4 || d > 6.4 && d < 7.4 ? argile(14) : a == b || l == 0 ? DIORITE : ANDESITE;
            else if (l <= 4 && Math.max(a, b) < 20) s = l == 4 ? BRIQUE : c.palette(x, z, .35, PAVE, ANDESITE_BRUTE, PAVE, GRAVIER);
            else s = c.palette(x, z, .3, ANDESITE_BRUTE, PAVE, GRAVIER, PAVE, de(Material.MOSSY_COBBLESTONE));
            c.bloc(x, SOL, z, s);
        }
    }

    // ---------- l'enceinte ----------

    static B vieux(Bati b, int u, int h, int v) { double n = b.c.bruit(b.wx(u, v) * .4 + h * .3, b.wz(u, v) * .4 - h * .3) * .7 + b.c.alea(b.wx(u, v) * 31 + h, b.wz(u, v)) * .3; return n < .62 ? BRIQUE : n < .72 ? FENDUE : n < .8 ? MOUSSUE : ANDESITE_BRUTE; }

    static void rempart(Bati b) {
        for (int u = -BORD; u <= BORD; u++) {
            for (int v = MUR; v <= BORD; v++) for (int h = -1; h < ETAGE; h++) b.bloc(u, h, v, h == 1 && v == MUR ? ANDESITE : vieux(b, u, h, v));
            for (int v = MUR; v < BORD; v++) b.bloc(u, ETAGE, v, v == MUR ? CISELEE : (u + v) % 2 == 0 ? BRIQUE : ANDESITE);
            // Un parapet qu'on ne saute pas : des créneaux, et des barrières invisibles au-dessus.
            b.bloc(u, ETAGE, BORD, BRIQUE).bloc(u, ETAGE + 1, BORD, BRIQUE).bloc(u, ETAGE + 2, BORD, Math.floorMod(u, 4) < 2 ? BRIQUE : INVISIBLE).bloc(u, ETAGE + 3, BORD, Math.floorMod(u, 4) < 2 ? DALLE : INVISIBLE);
            for (int h = ETAGE + 4; h <= ETAGE + 9; h++) b.bloc(u, h, BORD, INVISIBLE);
        }
        // Arcs aveugles et lanternes, à fleur de mur : rien n'accroche en courant.
        for (int m = -20; m <= 20; m += 8) if (Math.abs(m) > 5) {
            b.boite(m - 1, 1, MUR, m + 1, 3, MUR, ANDESITE_BRUTE).bloc(m, 4, MUR, CISELEE).bloc(m, 3, MUR, LUEUR);
            b.bloc(m - 2, 4, MUR, ANDESITE).bloc(m + 2, 4, MUR, ANDESITE);
        }
    }

    // Tour d'angle : le chemin de ronde la traverse. Un canon regarde la mer.
    static void tourelle(Bati b, int n) {
        int o = BORD;
        b.tour(o, o, 5, -8, 13, (h, a) -> h == 13 || h == ETAGE ? CISELEE : h == 9 ? ANDESITE : BRIQUE);
        for (int u = -4; u <= 4; u++) for (int v = -4; v <= 4; v++) if (Math.hypot(u, v) <= 3.65) {
            b.boite(o + u, -1, o + v, o + u, ETAGE - 1, o + v, BRIQUE).bloc(o + u, ETAGE, o + v, SAPIN).boite(o + u, ETAGE + 1, o + v, o + u, 12, o + v, AIR).bloc(o + u, 10, o + v, SAPIN);
        }
        b.boite(23, ETAGE + 1, MUR, 25, ETAGE + 3, MUR + 2, AIR).boite(MUR, ETAGE + 1, 23, MUR + 2, ETAGE + 3, 25, AIR);
        b.boite(MUR, 1, MUR, MUR, 12, MUR, NOIR_BOIS);
        b.bloc(o, 9, o, LUEUR);
        for (int[] p : new int[][] { { 4, 0 }, { 0, 4 }, { 3, 3 } }) b.bloc(o + p[0], ETAGE + 2, o + p[1], GRILLE).bloc(o + p[0], ETAGE + 3, o + p[1], GRILLE);
        for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; b.boite(o + (int) Math.round(Math.cos(a) * 4.6), 11, o + (int) Math.round(Math.sin(a) * 4.6), o + (int) Math.round(Math.cos(a) * 4.6), 12, o + (int) Math.round(Math.sin(a) * 4.6), verre(4)); }
        b.disque(o, 14, o, 4.2, 6.2, DALLE).cone(o, o, 5.6, 15, 1.7, n % 2 == 0 ? argile(14) : argile(11), CISELEE);
        b.boite(o, 25, o, o, 28, o, CLOTURE);
        for (int i = 1; i <= 4; i++) b.bloc(o + i, 28 - i / 4, o, laine(n % 2 == 0 ? 14 : 11)).bloc(o + i, 27 - i / 4, o, laine(0));
    }

    // Le bout d'une rue : une grande porte fermée, sous un châtelet qui dépasse du rempart.
    static void portail(Bati b, int n) {
        b.boite(-4, 1, MUR, 4, 4, MUR, ANDESITE).boite(-3, 1, MUR, 3, 3, MUR, NOIR_BOIS).boite(-2, 4, MUR, 2, 4, MUR, NOIR_BOIS);
        for (int u = -2; u <= 2; u += 2) b.boite(u, 1, MUR, u, 4, MUR, de(Material.WOOD, 5));
        b.bloc(-1, 2, MUR, de(Material.IRON_BLOCK)).bloc(1, 2, MUR, de(Material.IRON_BLOCK)).bloc(-4, 3, MUR, LUEUR).bloc(4, 3, MUR, LUEUR);
        b.boite(-6, -7, BORD, 6, 14, BORD + 4, BRIQUE).boite(-6, 14, BORD, 6, 14, BORD + 4, CISELEE).corniche(-6, BORD, 6, BORD + 4, 14, Material.SMOOTH_STAIRS, true);
        for (int s : new int[] { -6, 6 }) for (int v : new int[] { BORD, BORD + 4 }) b.boite(s, -7, v, s, 14, v, ANDESITE);
        for (int s = -1; s <= 1; s += 2) b.boite(s * 4, 8, BORD, s * 4, 11, BORD, verre(4)).boite(s * 4, 8, BORD + 1, s * 4, 11, BORD + 1, LUEUR);
        b.etendard(0, BORD, 13, 7, 2, laine(n % 2 == 0 ? 14 : 11), laine(0), OR);
        b.couche().toit(BORD, BORD + 4, -6, 6, 15, Material.BRICK_STAIRS, BRIQUES, BRIQUE);
    }

    // ---------- les bâtiments ----------

    static boolean dedans(int u, int v) { return u >= PRES && u <= LOIN && v >= PRES && v <= LOIN && u + v >= PAN; }
    static boolean mur(int u, int v) { return u == PRES || u == LOIN || v == PRES || v == LOIN || u + v <= PAN + 1; }

    static boolean ouvert(int u, int h, int v) {
        boolean pan = u + v <= PAN + 1 && Math.abs(u - v) <= 3, bas = h < ETAGE;
        if (h > (bas ? 3 : ETAGE + 3)) return false;
        if (pan) return true;
        if (u == PRES && v >= 12 && v <= 14 || v == PRES && u >= 12 && u <= 14 || v == LOIN && u >= 14 && u <= 16) return true;
        if (u == LOIN) return bas ? v >= 8 && v <= 10 : h > ETAGE + 1 && (v == 9 || v == 13);          // en haut, on sort par la fenêtre
        return !bas && v == LOIN && h > ETAGE + 1 && u == 8;
    }

    static boolean fenetre(int u, int v) { return u == PRES && v == 17 || v == PRES && u == 17 || u == LOIN && (v == 6 || v == 16) || v == LOIN && (u == 11 || u == 6) ; }

    static void batiment(Bati b, int n) {
        Style s = STYLES[n];
        for (int u = PRES; u <= LOIN; u++) for (int v = PRES; v <= LOIN; v++) {
            if (!dedans(u, v)) continue;
            boolean m = mur(u, v), coin = (u == PRES || u == LOIN) && (v == PRES || v == LOIN) || u + v == PAN && (u == PRES || v == PRES);
            b.bloc(u, 0, v, m ? BRIQUE : (u + v) % 2 == 0 ? ANDESITE : BRIQUE).bloc(u, ETAGE, v, m ? s.bandeau : s.plancher);
            for (int h = 1; h < TOIT; h++) {
                if (!m || h == ETAGE || ouvert(u, h, v)) continue;
                boolean poutre = n == 1 && h > ETAGE && ((u + v) % 4 == 0 || h == TOIT - 1);
                b.bloc(u, h, v, coin ? s.coin : fenetre(u, v) && (h % ETAGE == 2 || h % ETAGE == 3) ? s.vitre : h == 1 ? ANDESITE : h == 4 ? s.bandeau : h < ETAGE ? s.bas : poutre ? s.coin : s.haut);
            }
        }
        // Le toit avance sur le coin coupé, porté par une colonne : une loggia au-dessus de la place.
        b.boite(PRES, TOIT, PRES, LOIN, TOIT, LOIN, s.plancher);
        for (int u = PRES; u <= LOIN; u++) for (int v = PRES; v <= LOIN; v++) if (u == PRES || u == LOIN || v == PRES || v == LOIN) b.bloc(u, TOIT, v, s.bandeau);
        b.corniche(PRES, PRES, LOIN, LOIN, TOIT, s.marche, true);
        b.boite(PRES, 1, PRES, PRES, TOIT - 1, PRES, s.coin);
        // Le balcon du coin coupé.
        for (int u = PRES + 1; u < PAN; u++) for (int v = PRES + 1; v < PAN; v++) if (u + v < PAN && u + v >= PAN - 2 && Math.abs(u - v) <= 4) b.bloc(u, ETAGE, v, u + v == PAN - 2 ? s.bandeau : s.plancher);
        // L'escalier, et le trou au-dessus.
        for (int i = 0; i < 4; i++) for (int v = 17; v <= 18; v++) {
            b.boite(8 + i, 1, v, 8 + i, i + 1, v, s.bas).marche(8 + i, i + 1, v, s.marche, DROITE, false).bloc(8 + i, ETAGE, v, AIR);
        }
        for (int v = 17; v <= 18; v++) b.boite(12, 1, v, 12, 4, v, s.bas).marche(12, ETAGE, v, s.marche, DROITE, false);
        b.boite(8, ETAGE + 1, 16, 12, ETAGE + 1, 16, CLOTURE);
        // Lampes dans les plafonds.
        for (int[] p : new int[][] { { 8, 14 }, { 14, 8 }, { 16, 15 }, { 11, 11 }, { 17, 7 }, { 7, 11 }, { 11, 7 }, { 17, 11 }, { 14, 12 }, { 11, 14 } }) b.bloc(p[0], ETAGE, p[1], LUEUR).bloc(p[0], TOIT, p[1], LUEUR);
        meubles(b, n);
        switch (n) {
            case 0 -> toitPoudriere(b);
            case 1 -> { b.toit(PRES, LOIN, PRES, LOIN, TOIT + 1, Material.BRICK_STAIRS, BRIQUES, QUARTZ); for (int v : new int[] { PRES, LOIN }) b.boite(12, TOIT + 1, v, 12, TOIT + 7, v, NOIR_BOIS).boite(10, TOIT + 3, v, 10, TOIT + 4, v, verre(4)).boite(14, TOIT + 3, v, 14, TOIT + 4, v, verre(4)).boite(PRES + 1, TOIT + 1, v, LOIN - 1, TOIT + 1, v, NOIR_BOIS); cheminee(b, 16, 15, 20); }
            case 2 -> toitHalle(b);
            default -> { b.couche().toit(PRES, LOIN, PRES, LOIN, TOIT + 1, Material.NETHER_BRICK_STAIRS, BRIQUE_NETHER, BRIQUE); for (int u : new int[] { PRES, LOIN }) b.boite(u, TOIT + 2, 11, u, TOIT + 5, 13, verre(1)).boite(u, TOIT + 3, 12, u, TOIT + 4, 12, LUEUR); cheminee(b, 8, 8, 22); cheminee(b, 16, 8, 20); }
        }
    }

    static void cheminee(Bati b, int u, int v, int haut) { b.boite(u, TOIT + 1, v, u + 1, haut, v + 1, BRIQUES).corniche(u, v, u + 1, v + 1, haut, Material.BRICK_STAIRS, true).boite(u, haut + 1, v, u + 1, haut + 1, v + 1, MURET); }

    // Une terrasse crénelée et une grosse tour ronde, coiffée de cuivre rouge.
    static void toitPoudriere(Bati b) {
        for (int i = PRES; i <= LOIN; i++) for (int[] p : new int[][] { { i, PRES }, { i, LOIN }, { PRES, i }, { LOIN, i } }) b.bloc(p[0], TOIT + 1, p[1], BRIQUE).bloc(p[0], TOIT + 2, p[1], i % 3 == 2 ? DALLE : BRIQUE);
        b.tour(12, 12, 5.4, TOIT + 1, TOIT + 8, (h, a) -> { double t = a / Math.PI * 4, e = Math.abs(t - Math.round(t)); return h == TOIT + 8 || h == TOIT + 1 ? CISELEE : e < .16 && h > TOIT + 2 && h < TOIT + 7 ? verre(14) : e > .4 ? ANDESITE : BRIQUES; });
        b.disque(12, TOIT + 3, 12, 0, 4, LUEUR).disque(12, TOIT + 9, 12, 0, 6.3, DALLE);
        b.dome(12, 12, TOIT + 9, 5.4, argile(14), CISELEE, LUEUR, GRILLE);
    }

    // Quatre pans turquoise et un lanternon.
    static void toitHalle(Bati b) {
        for (int k = 0; k < 5; k++) { b.boite(PRES + k, TOIT + 1 + k, PRES + k, LOIN - k, TOIT + 1 + k, LOIN - k, TURQUOISE); for (int[] p : new int[][] { { PRES + k, PRES + k }, { PRES + k, LOIN - k }, { LOIN - k, PRES + k }, { LOIN - k, LOIN - k } }) b.bloc(p[0], TOIT + 1 + k, p[1], ABYSSE); }
        b.boite(10, TOIT + 6, 10, 14, TOIT + 6, 14, GRES_TAILLE);
        for (int u : new int[] { 10, 14 }) for (int v : new int[] { 10, 14 }) b.boite(u, TOIT + 7, v, u, TOIT + 9, v, TUF);
        b.boite(12, TOIT + 7, 12, 12, TOIT + 8, 12, OR).bloc(12, TOIT + 9, 12, CLOTURE).boite(9, TOIT + 10, 9, 15, TOIT + 10, 15, GRES_TAILLE);
        for (int k = 0; k < 4; k++) b.boite(9 + k, TOIT + 11 + k, 9 + k, 15 - k, TOIT + 11 + k, 15 - k, k == 3 ? OR : TURQUOISE);
        b.boite(12, TOIT + 15, 12, 12, TOIT + 16, 12, OR);
    }

    // De quoi tourner autour, à chaque étage, sans jamais fermer un passage.
    static void meubles(Bati b, int n) {
        int e = ETAGE;
        switch (n) {
            case 0 -> {
                b.boite(11, 1, 9, 13, 1, 11, TRONC).boite(11, 2, 10, 13, 2, 11, TRONC).bloc(12, 3, 10, TRONC).bloc(12, 2, 9, de(Material.TNT)).bloc(11, 3, 11, de(Material.TNT)).bloc(16, 1, 12, TRONC).bloc(16, 1, 13, TRONC).bloc(16, 2, 13, TRONC);
                b.boite(12, e + 1, 10, 13, e + 2, 11, TRONC).bloc(12, e + 3, 10, de(Material.TNT)).bloc(17, e + 1, 11, TRONC).bloc(17, e + 2, 11, TRONC);
            }
            case 1 -> {
                b.boite(11, 1, 9, 11, 1, 13, NOIR_BOIS).boite(14, 1, 9, 14, 3, 12, de(Material.BOOKSHELF)).boite(11, 2, 10, 11, 2, 10, de(Material.CAKE_BLOCK)).bloc(11, 2, 12, de(Material.FLOWER_POT));
                b.boite(12, e + 1, 9, 13, e + 1, 11, SAPIN).marche(11, e + 1, 10, Material.SPRUCE_WOOD_STAIRS, GAUCHE, false).marche(14, e + 1, 10, Material.SPRUCE_WOOD_STAIRS, DROITE, false).bloc(12, e + 2, 10, de(Material.CAKE_BLOCK));
            }
            case 2 -> {
                for (int i = 0; i < 2; i++) { int v = 9 + i * 4; b.boite(11, 1, v, 13, 1, v, JUNGLE).bloc(11, 2, v, de(i == 0 ? Material.MELON_BLOCK : Material.HAY_BLOCK)).bloc(12, 2, v, de(i == 0 ? Material.PUMPKIN : Material.MELON_BLOCK)).bloc(13, 2, v, de(Material.HAY_BLOCK)); }
                b.boite(12, e + 1, 10, 13, e + 1, 11, PAILLE).bloc(12, e + 2, 10, PAILLE).boite(17, e + 1, 11, 17, e + 2, 11, PAILLE);
            }
            default -> {
                b.boite(11, 1, 10, 13, 1, 12, BRIQUES).boite(11, 2, 12, 13, 3, 12, BRIQUES).bloc(12, 2, 11, de(Material.STAINED_GLASS, 1)).bloc(12, 1, 11, LUEUR).boite(12, 4, 12, 12, 4, 12, BRIQUES).bloc(16, 1, 12, de(Material.ANVIL)).bloc(15, 1, 7, CHARBON);
                b.boite(12, e + 1, 10, 13, e + 2, 11, de(Material.IRON_BLOCK)).bloc(12, e + 2, 10, CHARBON).bloc(17, e + 1, 11, de(Material.ANVIL));
            }
        }
    }

    // ---------- les rues et les ponts ----------

    static void rues(Bati b) {
        // Le pont au-dessus de la rue, d'un étage à l'autre ; ses côtés se sautent.
        for (int u = -4; u <= 4; u++) for (int v = 11; v <= 15; v++) b.bloc(u, ETAGE, v, v == 11 || v == 15 ? BRIQUE : SAPIN);
        for (int v : new int[] { 11, 15 }) { b.boite(-4, ETAGE + 1, v, 4, ETAGE + 1, v, MURET).marche(-4, 4, v, Material.SMOOTH_STAIRS, GAUCHE, true).marche(4, 4, v, Material.SMOOTH_STAIRS, DROITE, true); for (int u = -4; u <= 4; u += 4) b.bloc(u, ETAGE + 1, v, BRIQUE); b.bloc(0, ETAGE + 2, v, LUEUR); }
        b.bloc(0, ETAGE, 13, LUEUR);
        // La passerelle vers le chemin de ronde.
        b.boite(14, ETAGE, 20, 16, ETAGE, 24, SAPIN).boite(13, ETAGE, 20, 13, ETAGE, 24, TRONC).boite(17, ETAGE, 20, 17, ETAGE, 24, TRONC).boite(13, ETAGE + 1, 20, 13, ETAGE + 1, 24, CLOTURE).boite(17, ETAGE + 1, 20, 17, ETAGE + 1, 24, CLOTURE);
        // L'escalier du rempart.
        for (int i = 0; i < 5; i++) for (int u = 23; u <= 24; u++) b.boite(u, 1, 5 + i, u, i + 1, 5 + i, BRIQUE).marche(u, i + 1, 5 + i, Material.SMOOTH_STAIRS, FOND, false);
        b.boite(23, 1, 10, 24, ETAGE - 1, 12, BRIQUE).boite(23, ETAGE, 10, 24, ETAGE, 12, CISELEE).bloc(23, 3, 11, LUEUR);
        // Caisses et tonneaux : on les contourne ou on saute dessus.
        b.boite(-1, 1, 18, 0, 1, 19, SAPIN).bloc(-1, 2, 19, SAPIN).bloc(1, 1, 19, TRONC).bloc(3, 1, 8, TRONC).bloc(3, 1, 9, PAILLE);
        b.boite(21, 1, 21, 22, 1, 22, PAILLE).bloc(22, 2, 22, PAILLE).bloc(9, 1, 22, TRONC).bloc(10, 1, 22, TRONC).bloc(10, 2, 22, TRONC).bloc(21, 1, 15, SAPIN).bloc(21, 1, 16, SAPIN).bloc(21, 2, 16, SAPIN);
        // Linge et fanions tendus au-dessus des rues.
        for (int u = -4; u <= 4; u++) { b.bloc(u, 9, 9, CLOTURE); if (u % 2 != 0) b.bloc(u, 8, 9, laine(u % 4 == 1 || u % 4 == -3 ? 14 : 0)); }
        // Jardinières sous les fenêtres de l'étage.
        for (int[] p : new int[][] { { 4, 17 }, { 17, 4 } }) b.marche(p[0], ETAGE + 1, p[1], Material.SPRUCE_WOOD_STAIRS, p[0] == 4 ? DROITE : FOND, true).bloc(p[0], ETAGE + 2, p[1], FEUILLES);
    }

    // Au milieu : une TNT géante sur quatre pieds, et l'on passe dessous.
    static void bombe(Chantier c) {
        int y = SOL + 5;
        for (int i = -2; i <= 2; i++) for (int k = -2; k <= 2; k++) for (int h = 0; h < 6; h++) {
            boolean bord = Math.abs(i) == 2 || Math.abs(k) == 2;
            if (!bord && h > 0 && h < 5) continue;
            c.bloc(i, y + h, k, h == 2 || h == 3 ? laine(0) : (i + k) % 2 == 0 ? laine(14) : argile(14));
        }
        for (int i = -2; i <= 2; i += 4) for (int k = -2; k <= 2; k += 4) c.boite(i, SOL + 1, k, i, SOL + 4, k, ANDESITE);
        c.bloc(0, y, 0, MER);
        c.boite(0, y + 6, 0, 0, y + 7, 0, CLOTURE); c.bloc(1, y + 7, 0, CLOTURE); c.bloc(1, y + 8, 0, LUEUR);
    }

    // ---------- autour ----------

    static void loin(Chantier c) {
        for (int k = 0; k < 7; k++) { double a = Math.PI * (.95 + k * .11), r = 56 + k % 3 * 6; pointe(c, (int) Math.round(Math.cos(a) * r), MER_Y - 2, (int) Math.round(Math.sin(a) * r), 14 + k % 4 * 6, PIERRE, ANDESITE_BRUTE); }
        for (int k = 0; k < 3; k++) barque(c, -30 + k * 28, MER_Y + 1, -50 - k % 2 * 7);
        Lobby.galion(c, -6, MER_Y, 58);
        // Palmiers et buissons sur la corniche. Ils penchent vers la mer : rien ne doit servir de marche par-dessus le parapet.
        for (int k = 0; k < 8; k++) { int t = -20 + k % 4 * 12 + (k > 3 ? 4 : 0), e = k < 4 ? 33 : -33; double large = k < 4 ? Math.PI / 2 : -Math.PI / 2; if (Math.abs(t) > 8) { c.palmier(t, SOL, e, 7 + k % 3, large); c.palmier(e, SOL, -t, 6 + k % 4, large - Math.PI / 2 * (k < 4 ? 1 : -1)); } }
        for (int k = 0; k < 40; k++) { int x = c.hasard.nextInt(65) - 32, e = c.hasard.nextBoolean() ? 31 : -31; int[] p = c.hasard.nextBoolean() ? new int[] { x, e } : new int[] { e, x }; if (c.vide(p[0], SOL, p[1]) && c.id(p[0], SOL - 1, p[1]) == HERBE.id()) c.bloc(p[0], SOL, p[1], FEUILLES); }
    }
}
