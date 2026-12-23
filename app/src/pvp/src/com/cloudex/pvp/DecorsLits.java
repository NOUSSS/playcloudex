package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.DecorsPont.MER_H;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les deux cartes à lits (BedFight, Fireball Fight). Le jeu tient sur l'avant de chaque île, dégagé ; le village
// est autour et derrière le lit. Seuls le lit, sa protection et l'allée se cassent (Cartes.java, « fragile »).
final class DecorsLits {
    static final Material ARDOISE = Material.DARK_OAK_STAIRS;
    static final B CHAUX = de(Material.QUARTZ_BLOCK), POUTRE = de(Material.LOG, 1), PLANCHES_NOIRES = de(Material.WOOD, 5), FEUILLES = de(Material.LEAVES, 4);

    static void construire(Chantier c, String id) {
        boolean hameau = id.equals("hameau");
        DecorsPont.lagon(c, false);
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s); int k = s < 0 ? 14 : 11;
            allee(b, k, hameau);
            if (hameau) hameau(b, k); else safran(b, k);
            Cartes.lit(c, s < 0 ? 0 : 1, 34, true);
        }
        place(c, hameau);
        for (int q = -1; q <= 1; q += 2) ilot(c, q, hameau);
        Statues.lits(c, id);
    }

    // L'allée de bois, du camp vers la place du milieu, sur ses pilotis.
    static void allee(Bati b, int k, boolean hameau) {
        for (int v = 7; v <= 18; v++) for (int u = -2; u <= 2; u++) b.bloc(u, 0, v, Math.abs(u) == 2 ? SAPIN : v % 3 == 0 ? laine(k) : PLANCHE);
        for (int v = 9; v <= 15; v += 6) for (int u = -2; u <= 2; u += 4) b.boite(u, MER_H - 1, v, u, -1, v, POUTRE);
        for (int v = 9; v <= 15; v += 6) b.boite(-1, -1, v, 1, -1, v, POUTRE);
    }

    // La place du milieu : ronde, dégagée, quatre bornes lumineuses au bord.
    static void place(Chantier c, boolean hameau) {
        c.disque(0, SOL, 0, 7.4, (x, z, d) -> d > 6.4 ? (hameau ? BRIQUE : GRES_TAILLE) : d < 1.5 ? OR : d < 2.6 ? (hameau ? de(Material.STONE, 6) : argile(14)) : hameau ? c.palette(x, z, .3, PAVE, de(Material.STONE, 5), BRIQUE) : (Math.floorMod((int) Math.round(Math.atan2(z, x) * 8 / Math.PI), 2) == 0 ? GRES_LISSE : argile(4)));
        for (int h = 1; h <= -MER_H + 1; h++) { int y = h; double r = h < 4 ? 6.8 - h * .6 : h < 10 ? 4.6 - h * .12 : 3.4 + (h - 10) * .45; c.disque(0, SOL - h, 0, r + 1, (x, z, d) -> d > r + c.bruit(x * .4 + y * .1, z * .4) * 1.6 - .6 ? null : y < 3 ? (hameau ? BRIQUE : GRES) : c.bruit(x * .4, z * .4 + y * .4) < .5 ? PIERRE : hameau ? PAVE : GRES); }
        for (int q = -1; q <= 1; q += 2) for (int r = -1; r <= 1; r += 2) c.bloc(q * 5, SOL, r * 5, hameau ? LUEUR : MER);
    }

    // ---------- Le Hameau : colombages, moulin et potagers ----------

    static void hameau(Bati b, int k) {
        DecorsPont.Roche flanc = (u, h, v) -> { double n = b.c.bruit(b.wx(u, v) * .3, b.wz(u, v) * .3 + h * .5); return h > -3 ? TERRE : h < -13 ? (n < .5 ? de(Material.MOSSY_COBBLESTONE) : PIERRE) : n < .35 ? de(Material.STONE, 5) : n < .75 ? PIERRE : PAVE; };
        DecorsPont.eperon(b, 16, 10, 17, 66, false, (u, h, v) -> {
            // Un chemin de l'allée au lit, puis au moulin.
            double bord = Math.abs(u - Math.sin(v * .25) * (v > 38 ? 1.5 : 0));
            return bord < 2.4 + b.c.bruit(u * .5, v * .5) ? b.c.palette(b.wx(u, v), b.wz(u, v), .4, de(Material.GRAVEL), PAVE, TERRE_SECHE) : b.c.palette(b.wx(u, v), b.wz(u, v), .12, HERBE, HERBE, HERBE, PODZOL);
        }, flanc);
        // La butte du moulin, derrière le lit.
        for (int v = 44; v <= 64; v++) for (int u = -16; u <= 16; u++) {
            double w = DecorsPont.large(v, 16, 10, 17, 66), m = Math.min(4, Math.min((v - 43) * .7, Math.min(w - Math.abs(u), 66 - v) * .8));
            for (int h = 1; h <= m; h++) b.bloc(u, h, v, h + 1 > m ? HERBE : TERRE);
        }
        for (int i = 0; i < 4; i++) b.marches(-1, 44 + i, 1, 44 + i, i + 1, Material.COBBLESTONE_STAIRS, FOND, false).boite(-1, 0, 44 + i, 1, i, 44 + i, PAVE);
        moulin(b.a(0, 4, 54), k);
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            // Le portillon de l'allée.
            a.boite(4, 1, 17, 4, 4, 17, POUTRE).bloc(4, 5, 17, LUEUR).bloc(3, 4, 17, de(Material.SPRUCE_FENCE)).bloc(5, 4, 17, de(Material.SPRUCE_FENCE)).bloc(5, 3, 17, laine(k)).bloc(5, 2, 17, laine(k));
            for (int u = 5; u <= 9; u++) a.bloc(u, 1, 17, de(Material.SPRUCE_FENCE));
            for (int v = 20; v <= 30; v++) if (v != 25) a.bloc(15, 1, v, de(Material.SPRUCE_FENCE));
            chaumiere(a.a(12, 1, 41), 4, 6, k, q > 0);
        }
        // D'un côté le puits et les bottes de paille, de l'autre le potager.
        Bati e = b.wz(0, 1) < b.z ? b : b.miroir();
        for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) { e.bloc(-11 + u, 1, 24 + v, u == 0 && v == 0 ? EAU : de(Material.COBBLE_WALL)); if (u != 0 && v != 0) e.boite(-11 + u, 2, 24 + v, -11 + u, 3, 24 + v, de(Material.SPRUCE_FENCE)); }
        e.bloc(-11, 0, 24, EAU).a(-11, 0, 24).croupe(0, 0, 0, 0, 4, ARDOISE, PLANCHES_NOIRES, 1);
        e.boite(-13, 1, 29, -12, 1, 30, PAILLE).bloc(-13, 2, 29, PAILLE).bloc(-11, 1, 30, PAILLE);
        for (int u = 9; u <= 13; u++) for (int v = 22; v <= 28; v++) e.bloc(u, 0, v, u == 11 ? EAU : de(Material.SOIL, 7)).bloc(u, 1, v, u == 11 ? AIR : v < 25 ? de(Material.CROPS, 7) : v == 25 ? de(Material.PUMPKIN) : de(Material.CARROT, 7));
        arbres(b, new int[][] { { -14, 34, 6 }, { 14, 33, 5 }, { -13, 50, 8 }, { 13, 51, 7 }, { -9, 60, 7 }, { 9, 61, 8 } });
    }

    static void arbres(Bati b, int[][] ou) {
        for (int[] a : ou) { int h = 0; while (h < 8 && !b.vide(a[0], h + 1, a[1])) h++; b.c.chene(b.wx(a[0], a[1]), SOL + h + 1, b.wz(a[0], a[1]), a[2], Material.LOG, 0, Material.LEAVES, 0); }
    }

    // Maison à colombages : soubassement de pierre, pans de bois croisés, étage en encorbellement, toit d'ardoise.
    // L'origine est au milieu, au sol ; la façade regarde le centre de la carte (v négatif).
    static void chaumiere(Bati b, int demi, int haut, int k, boolean cheminee) {
        int p = 3;
        int c = cheminee ? demi - 1 : -demi + 1;
        b.boite(-demi, -1, -p, demi, 0, p, PAVE).boite(-demi, 1, -p, demi, haut, p, CHAUX);
        for (int v = -p; v <= p; v += 2 * p) for (int u = -demi; u <= demi; u++) for (int h = 1; h <= haut; h++) {
            boolean montant = Math.abs(u) == demi || u == 0 && h > 3, lisse = h == 3 || h == haut;
            if (montant) b.bloc(u, h, v, POUTRE); else if (lisse) b.bloc(u, h, v, PLANCHES_NOIRES);
        }
        for (int u = -demi; u <= demi; u += 2 * demi) for (int v = -p; v <= p; v++) for (int h = 1; h <= haut; h++) if (h == 3 || h == haut) b.bloc(u, h, v, PLANCHES_NOIRES); else if (v == 0) b.bloc(u, h, v, POUTRE);
        for (int u : new int[] { -demi + 2, demi - 2 }) for (int v : new int[] { -p, p }) {
            b.boite(u, 1, v, u, 2, v, u < 0 || v > 0 ? verre(4) : SAPIN).boite(u, 4, v, u, 5, v, verre(4)).bloc(u, 4, v + (v < 0 ? 1 : -1), LUEUR).bloc(u, 1, v + (v < 0 ? 1 : -1), LUEUR);
            b.bloc(u, 3, v + (v < 0 ? -1 : 1), FEUILLES);
        }
        b.toit(-demi, demi, -p, p, haut + 1, ARDOISE, PLANCHES_NOIRES, CHAUX);
        for (int v : new int[] { -p, p }) for (int h = 1; h < demi; h++) b.bloc(0, haut + h, v, h == 2 ? verre(k) : POUTRE);
        b.boite(c, haut + 1, 1, c, haut + demi + 2, 1, de(Material.BRICK)).bloc(c, haut + demi + 3, 1, de(Material.COBBLE_WALL));
    }

    // Le moulin : une tour de pierre et de chaux qui s'amincit, une galerie, un chapeau de bois et quatre ailes entoilées.
    static void moulin(Bati b, int k) {
        for (int h = 0; h <= 20; h++) {
            int y = h; double r = 6.4 - h * .13;
            b.tour(0, 0, r, h, h, (i, a) -> { double t = a / Math.PI * 4; boolean axe = Math.abs(t - Math.round(t)) < .16 && Math.round(t) % 2 == 0; return y < 6 ? b.c.bruit(a * 3, y * .6) < .5 ? PAVE : de(Material.SMOOTH_BRICK) : axe && (y == 9 || y == 10 || y == 15 || y == 16) ? verre(4) : y == 13 || y == 20 ? PLANCHES_NOIRES : Math.abs(t - Math.round(t)) < .13 ? POUTRE : CHAUX; });
        }
        b.disque(0, 9, 0, 0, 3.6, LUEUR).disque(0, 15, 0, 0, 3, LUEUR);
        b.boite(-1, 1, -6, 1, 3, -6, SAPIN).boite(-1, 4, -6, 1, 4, -6, POUTRE);
        b.disque(0, 6, 0, 5.6, 7.6, SAPIN).disque(0, 5, 0, 6.6, 7.6, de(Material.WOOD_STEP, 13)).disque(0, 7, 0, 6.9, 7.6, de(Material.SPRUCE_FENCE));
        b.cone(0, 0, 5, 21, 1.5, PLANCHES_NOIRES, SAPIN);
        // Le moyeu et les ailes, face au lit.
        int m = 19, f = -8;
        b.boite(0, m, -6, 0, m, f, POUTRE).boite(-1, m - 1, f, 1, m + 1, f, PLANCHES_NOIRES).bloc(0, m, f - 1, OR);
        for (int q = 0; q < 4; q++) {
            int cu = new int[] { 1, -1, -1, 1 }[q], ch = new int[] { 1, 1, -1, -1 }[q];
            for (int i = 1; i <= 11; i++) {
                b.bloc(cu * i, m + ch * i, f, POUTRE);
                // La toile, du même côté de chaque bras : les ailes tournent toutes dans le même sens.
                if (i > 2) for (int j = 1; j <= 3; j++) b.bloc(cu == ch ? cu * i - ch * j : cu * i, cu == ch ? m + ch * i : m + ch * i + cu * j, f, (i + j) % 4 == 0 ? laine(k) : laine(0));
            }
        }
    }

    // Une île de chaque côté, au large : trop loin pour y sauter.
    static void ilot(Chantier c, int q, boolean hameau) {
        for (int h = 0; h <= 9; h++) { int y = MER_H + h; double r = 15 - h * .55; c.disque(q * 45, SOL + y, 0, r + 2, (x, z, d) -> d > r + c.bruit(x * .25, z * .25 + y * .3) * 4 - 2 ? null : y == MER_H + 9 ? (hameau ? HERBE : SABLE) : y > MER_H + 6 ? (hameau ? TERRE : GRES) : y < MER_H + 2 ? SABLE : c.bruit(x * .4, z * .4 + y * .4) < .5 ? PIERRE : hameau ? de(Material.STONE, 5) : GRES); }
        int y = SOL + MER_H + 10;
        if (hameau) {
            for (int z = -6; z <= 6; z += 12) chaumiere(Bati.face(c, q * 41, y, z, -q, 0), 4, 6, 4, z > 0);
            c.chene(q * 38, y, 0, 6, Material.LOG, 0, Material.LEAVES, 0); c.sapin(q * 49, y, 2, 9, false); c.sapin(q * 48, y, -4, 7, false);
        } else {
            for (int z = -6; z <= 6; z += 12) DecorsPont.maison(Bati.face(c, q * 39, y, z, -q, 0), 3 + (z > 0 ? 1 : 0), 2 + (z > 0 ? 1 : 0), z > 0 ? argile(4) : argile(1), z > 0 ? 2 : 5);
            c.palmier(q * 37, y, 0, 8, 1); c.palmier(q * 47, y, 1, 9, 4);
        }
    }

    // ---------- Port Safran : un palais à bulbes, des minarets, le bazar ----------

    static final Material GRES_M = Material.SANDSTONE_STAIRS;
    static final B SAFRAN = argile(4), CUIVRE = argile(1), LAPIS = de(Material.LAPIS_BLOCK);

    static void safran(Bati b, int k) {
        DecorsPont.eperon(b, 16, 10, 17, 66, false, (u, h, v) -> {
            double w = DecorsPont.large(v, 16, 10, 17, 66);
            if (v == 16 || Math.abs(u) > w - 1.2) return GRES_TAILLE;
            if (Math.abs(u) == 4) return CUIVRE;
            if (Math.abs(u) < 4) return (u + v) % 2 == 0 ? GRES_LISSE : SAFRAN;
            return b.c.palette(b.wx(u, v), b.wz(u, v), .2, GRES_LISSE, GRES, GRES_LISSE, SAFRAN);
        }, (u, h, v) -> { double n = b.c.bruit(b.wx(u, v) * .3, b.wz(u, v) * .3 + h * .5); return h > -4 ? (h == -2 ? CUIVRE : GRES_LISSE) : n < .5 ? GRES : n < .75 ? de(Material.RED_SANDSTONE) : SAFRAN; });
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            // Les piliers de l'entrée, puis les minarets.
            a.boite(4, 1, 17, 5, 5, 18, GRES_LISSE).boite(4, 3, 17, 5, 3, 18, laine(k)).corniche(4, 17, 5, 18, 5, GRES_M, true).boite(4, 6, 17, 5, 7, 18, laine(k)).bloc(4, 8, 17, OR).bloc(5, 8, 18, OR).bloc(4, 8, 18, OR).bloc(5, 8, 17, OR);
            minaret(a, 14, 43, k);
            etal(a, 13, 24, k); etal(a, 14, 30, q > 0 ? 4 : 1);
            b.c.palmier(a.wx(11, 37), SOL + 1, a.wz(11, 37), 7, q); b.c.palmier(a.wx(8, 20), SOL + 1, a.wz(8, 20), 6, q + 1);
            for (int v = 20; v <= 38; v++) if (v % 6 == 2) a.bloc(16, 1, v, GRES_TAILLE).bloc(16, 2, v, MER); else a.bloc(16, 1, v, de(Material.STEP, 1));
        }
        palais(b.a(0, 0, 47), k);
    }

    static void etal(Bati b, int u, int v, int k) {
        for (int i = -2; i <= 2; i++) { b.bloc(u, 1, v + i, JUNGLE); for (int j = -2; j <= 1; j++) b.bloc(u + j, j == -2 ? 3 : 4, v + i, laine(Math.floorMod(i, 2) == 0 ? k : 0)); }
        for (int i = -2; i <= 2; i += 4) b.boite(u - 2, 1, v + i, u - 2, 2, v + i, de(Material.JUNGLE_FENCE)).boite(u + 1, 1, v + i, u + 1, 3, v + i, de(Material.JUNGLE_FENCE));
        Material[] m = { Material.MELON_BLOCK, Material.PUMPKIN, Material.HAY_BLOCK };
        for (int i = -1; i <= 1; i++) b.bloc(u, 2, v + i, de(m[i + 1]));
    }

    static void minaret(Bati b, int u, int v, int k) {
        b.boite(u - 3, 1, v - 3, u + 3, 5, v + 3, GRES_LISSE).boite(u - 3, 5, v - 3, u + 3, 5, v + 3, GRES_TAILLE).corniche(u - 3, v - 3, u + 3, v + 3, 5, GRES_M, true);
        b.tour(u, v, 2.6, 6, 27, (h, a) -> { double t = a / Math.PI * 4; int spire = Math.floorMod(h - (int) Math.round(t), 8); return h % 11 == 5 ? GRES_TAILLE : spire == 0 || spire == 1 ? laine(k) : GRES_LISSE; });
        for (int h : new int[] { 17, 27 }) b.disque(u, h, v, 0, 3.8, GRES_TAILLE).disque(u, h + 1, v, 3.1, 3.8, de(Material.COBBLE_WALL));
        b.tour(u, v, 2, 28, 32, (h, a) -> { double t = a / Math.PI * 2; return h == 32 || Math.abs(t - Math.round(t)) > .3 ? GRES_LISSE : null; }).disque(u, 28, v, 0, 1, MER);
        b.disque(u, 33, v, 0, 2.6, GRES_TAILLE).bulbe(u, v, 34, 2.5, laine(k), OR, OR);
    }

    // Le palais : un grand portail en arc brisé, deux ailes à arcades, trois bulbes. v = 0 : la façade.
    static void palais(Bati b, int k) {
        b.boite(-14, 1, 1, 14, 11, 14, GRES_LISSE).boite(-14, 11, 1, 14, 11, 14, GRES_TAILLE).corniche(-14, 1, 14, 14, 11, GRES_M, true);
        for (int u = -14; u <= 14; u++) b.bloc(u, 12, 1, u % 2 == 0 ? CUIVRE : de(Material.STEP, 1)).bloc(u, 9, 1, Math.floorMod(u, 3) == 0 ? LAPIS : SAFRAN).bloc(u, 1, 1, CUIVRE);
        for (int q = -1; q <= 1; q += 2) for (int i = 0; i < 2; i++) {
            int m = q * (8 + i * 4);
            b.boite(m - 1, 2, 1, m + 1, 6, 1, AIR).bloc(m, 7, 1, AIR).boite(m - 1, 2, 2, m + 1, 7, 2, verre(i == 0 ? k : 4)).boite(m - 1, 2, 3, m + 1, 7, 3, LUEUR).marche(m - 1, 6, 1, GRES_M, GAUCHE, true).marche(m + 1, 6, 1, GRES_M, DROITE, true);
        }
        // Le portail : un cadre saillant, l'arc brisé, la porte au fond.
        b.boite(-6, 1, -1, 6, 17, 3, GRES_LISSE).boite(-5, 2, -1, 5, 16, -1, SAFRAN);
        for (int u = -6; u <= 6; u++) for (int h = 1; h <= 17; h++) if (Math.abs(u) == 6 || h == 17) b.bloc(u, h, -1, (u + h) % 4 == 0 ? LAPIS : GRES_TAILLE); else if (h >= 13 && (Math.abs(u) + h) % 3 == 0) b.bloc(u, h, -1, LAPIS);
        for (int u = -4; u <= 4; u++) {
            int o = 13 - (Math.abs(u) == 4 ? 6 : Math.abs(u) == 3 ? 4 : Math.abs(u) == 2 ? 2 : Math.abs(u) == 1 ? 1 : 0);
            b.boite(u, 1, -1, u, o - 1, 1, AIR).bloc(u, o, -1, OR);
            for (int h = 1; h < o; h++) b.bloc(u, h, 2, Math.abs(u) < 2 && h < 5 ? JUNGLE : Math.abs(u) == 2 && h < 6 || h == 5 && Math.abs(u) < 3 ? GRES_TAILLE : (u + h) % 2 == 0 ? verre(k) : verre(4)).bloc(u, h, 3, LUEUR);
        }
        b.corniche(-6, -1, 6, 3, 17, GRES_M, true);
        for (int u = -6; u <= 6; u += 2) b.bloc(u, 18, -1, CUIVRE).bloc(u, 18, 3, CUIVRE);
        for (int q = -1; q <= 1; q += 2) { b.tour(q * 10, 8, 3.4, 12, 14, (h, a) -> h == 14 ? GRES_TAILLE : GRES_LISSE).bulbe(q * 10, 8, 15, 3.4, laine(k), OR, OR); }
        b.tour(0, 9, 6.4, 12, 19, (h, a) -> { double t = a / Math.PI * 8, e = Math.abs(t - Math.round(t)); return h == 19 || h == 12 ? GRES_TAILLE : e < .22 ? GRES_LISSE : h > 13 && h < 18 ? verre(4) : SAFRAN; });
        b.disque(0, 13, 9, 0, 5, LUEUR).disque(0, 20, 9, 0, 7, GRES_TAILLE).bulbe(0, 9, 21, 6.4, CUIVRE, OR, OR);
    }
}
