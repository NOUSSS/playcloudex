package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.DecorsLits.POUTRE;
import static com.cloudex.pvp.DecorsPetites.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Ce qui domine les grandes arènes et les rings de boxe : un monument de chaque côté, dans le sens des x (les géants
// tiennent les z). Tout est derrière la falaise de quatre blocs, sur une terrasse : rien ne gêne le combat.
final class DecorsArenes {
    static final int TERRASSE = 5;

    static void arene(Chantier c, String id) {
        for (int q = -1; q <= 1; q += 2) {
            Bati b = Bati.face(c, q * (Cartes.AX + 2), SOL + TERRASSE, 0, -q, 0); int k = q < 0 ? 14 : 11;
            c.racine(q * (Cartes.AX + 18), SOL - 3, 0, 22, 20, mur(c, id, q * (Cartes.AX + 18), SOL - 3, 0, 0), mur(c, id, q * (Cartes.AX + 18), SOL - 12, 9, 9));
            switch (id) {
                case "ocre" -> { parvis(b, 23, 30, GRES_LISSE, id); if (q < 0) DecorsLits.palais(b.a(0, 0, 7), 14); else pyramide(b, 11); }
                case "givre" -> { parvis(b, 24, 27, NEIGE, id); if (q < 0) village(b); else grandeSalle(b, 11); }
                case "nuage" -> { parvis(b, 24, 28, QUARTZ, id); if (q < 0) DecorsPont.temple(b.a(0, -DecorsPont.TERRASSE, -35), 4); else aqueduc(b); }
                case "bastion" -> { parvis(b, 27, 26, de(Material.STONE, 6), id); chateau(b, q < 0 ? 11 : 4); }
                case "cendre" -> { parvis(b, 23, 27, argile(15), id); if (q < 0) citadelleNoire(b); else volcan(b); }
                case "futaie" -> { parvis(b, 23, 27, HERBE, id); if (q < 0) moulin(b); else cabanes(b); }
                default -> { parvis(b, 23, 27, HERBE, id); if (q < 0) DecorsPont.sanctuaire(b.a(0, -DecorsPont.SOMMET, -44), 5); else colosse(b); ruines(b); }
            }
        }
    }

    // La terrasse : un mur de soutènement, le terrain rasé au-dessus. Devant elle, la crête de la falaise est ramenée à
    // la même hauteur, pour qu'on voie le monument depuis l'arène ; elle garde ses quatre blocs au moins.
    static void parvis(Bati b, int demi, int fond, B sol, String id) {
        for (int u = -demi; u <= demi; u++) for (int v = -6; v <= fond; v++) {
            if (forme(b.wx(u, v), b.wz(u, v)) < 1) continue;
            b.boite(u, 1, v, u, 34, v, AIR);
            if (v < 3) { if (!b.vide(u, 0, v)) b.bloc(u, 0, v, sol); continue; }
            if (Math.pow(Math.abs(u) / (demi + .5), 4) + Math.pow(Math.max(0, v - 6) / (fond - 5.5), 4) > 1) { if (!b.vide(u, 0, v)) b.bloc(u, 0, v, sol); continue; }
            for (int h = -TERRASSE - 3; h < 0; h++) b.bloc(u, h, v, mur(b.c, id, b.wx(u, v), b.y + h, b.wz(u, v), -h));
            b.bloc(u, 0, v, sol);
        }
    }

    // ---------- Dunes d'Ocre : le palais et, en face, une pyramide gardée par deux colosses ----------

    static void pyramide(Bati b, int k) {
        int n = 11, m = 17;
        for (int i = 0; i <= n; i++) { int w = n - i, h = i * 3 / 2 + 1; for (int u = -w; u <= w; u++) for (int v = m - w; v <= m + w; v++) for (int y = h; y <= h + 1; y++) if (y <= (i + 1) * 3 / 2 || i == n) b.bloc(u, y, v, i >= n - 2 ? OR : i % 4 == 3 ? argile(1) : b.c.bruit(u * .4 + i, v * .4) < .55 ? GRES_LISSE : GRES); }
        // L'entrée : un pylône, une porte de lumière.
        b.boite(-5, 1, 5, 5, 8, 8, GRES_LISSE).boite(-5, 8, 5, 5, 8, 8, GRES_TAILLE).corniche(-5, 5, 5, 8, 8, Material.SANDSTONE_STAIRS, true).boite(-1, 1, 5, 1, 5, 6, AIR).boite(-1, 1, 7, 1, 5, 7, verre(k)).boite(-1, 1, 8, 1, 5, 8, LUEUR).boite(-2, 6, 5, 2, 6, 5, OR);
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            a.boite(3, 2, 5, 4, 6, 5, laine(k)).bloc(3, 4, 5, OR).bloc(4, 4, 5, OR);
            // Un colosse assis.
            a.boite(8, 1, 4, 12, 3, 9, GRES_TAILLE).boite(8, 4, 7, 12, 7, 9, GRES_LISSE).boite(8, 4, 4, 9, 4, 6, GRES_LISSE).boite(11, 4, 4, 12, 4, 6, GRES_LISSE).boite(8, 1, 3, 9, 3, 3, GRES_LISSE).boite(11, 1, 3, 12, 3, 3, GRES_LISSE).boite(9, 8, 6, 11, 11, 8, GRES_LISSE);
            for (int h = 7; h <= 11; h++) a.boite(8, h, 7, 8, h, 8, h % 2 == 0 ? OR : LAPIS_).boite(12, h, 7, 12, h, 8, h % 2 == 0 ? OR : LAPIS_);
            a.boite(8, 12, 6, 12, 12, 8, OR).bloc(10, 13, 6, OR).bloc(9, 10, 6, CHARBON).bloc(11, 10, 6, CHARBON).boite(10, 7, 6, 10, 8, 6, LAPIS_);
            // Un obélisque.
            for (int h = 1; h <= 17; h++) a.boite(17, h, 7, 18, h, 8, h == 17 ? OR : h % 5 == 0 ? argile(1) : GRES_LISSE); a.boite(16, 1, 6, 19, 1, 9, GRES_TAILLE).bloc(17, 18, 7, OR);
            b.c.palmier(a.wx(20, 14), b.y + 1, a.wz(20, 14), 8, q); b.c.palmier(a.wx(15, 20), b.y + 1, a.wz(15, 20), 9, q + 1);
        }
    }

    static final B LAPIS_ = de(Material.LAPIS_BLOCK);

    // ---------- Cap Givre : le village et son beffroi, la grande salle des gens du nord ----------

    static void village(Bati b) {
        for (int q = -1; q <= 1; q += 2) { Bati a = q < 0 ? b.miroir() : b; chalet(a.a(9, 1, 6), 5, 14); chalet(a.a(19, 1, 9), 4, 11); chalet(a.a(9, 1, 17), 4, 4); b.c.sapin(a.wx(16, 21), b.y + 1, a.wz(16, 21), 10, true); lanterne(a, 3, 1, 4); lanterne(a, 14, 1, 4); }
        beffroi(b.a(0, 0, 14));
    }

    static void grandeSalle(Bati b, int k) {
        // La palissade et ses deux guets.
        for (int u = -21; u <= 21; u++) if (Math.abs(u) > 3) b.boite(u, 1, 4, u, 4 + Math.floorMod(u, 2), 4, POUTRE);
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            for (int u = 18; u <= 22; u += 4) for (int v = 5; v <= 9; v += 4) a.boite(u, 1, v, u, 14, v, POUTRE);
            a.boite(17, 9, 4, 23, 9, 10, SAPIN).boite(18, 10, 5, 22, 10, 9, CLOTURE).boite(19, 10, 6, 21, 10, 8, AIR).bloc(20, 10, 7, LUEUR).croupe(18, 5, 22, 9, 15, Material.DARK_OAK_STAIRS, NEIGE, 3);
            a.boite(3, 1, 4, 3, 7, 4, POUTRE).bloc(3, 8, 4, LUEUR);
        }
        b.boite(-3, 6, 4, 3, 6, 4, CHENE_NOIR).etendard(0, 4, 6, 3, 1, laine(k), laine(0), OR);
        // La salle, son faîte le long de la terrasse ; des rostres de dragon aux deux bouts.
        b.boite(-14, 1, 9, 14, 2, 20, PAVE).boite(-14, 3, 9, 14, 6, 20, SAPIN);
        for (int u = -14; u <= 14; u += 4) { b.boite(u, 1, 8, u, 6, 8, POUTRE); if (u < 14 && Math.abs(u + 2) > 2) b.boite(u + 1, 4, 9, u + 3, 5, 9, verre(4)).boite(u + 1, 4, 10, u + 3, 5, 10, LUEUR); }
        b.boite(-1, 1, 9, 1, 5, 9, CHENE_NOIR).boite(-2, 1, 8, -2, 6, 8, CISELE).boite(2, 1, 8, 2, 6, 8, CISELE);
        for (int i = 0; i <= 8; i++) { int v0 = 7 + i * 9 / 10, v1 = 22 - i * 9 / 10; b.boite(-16, 6 + i, v0, 16, 6 + i, v0, CHENE_NOIR).boite(-16, 6 + i, v1, 16, 6 + i, v1, CHENE_NOIR).boite(-15, 7 + i, v0, 15, 7 + i, v0, NEIGE).boite(-15, 7 + i, v1, 15, 7 + i, v1, NEIGE).boite(-14, 6 + i, v0 + 1, -14, 6 + i, v1 - 1, SAPIN).boite(14, 6 + i, v0 + 1, 14, 6 + i, v1 - 1, SAPIN); }
        b.boite(-16, 15, 14, 16, 15, 15, CHENE_NOIR);
        for (int q = -1; q <= 1; q += 2) for (int i = 0; i <= 6; i++) { int u = q * (16 + (i < 4 ? i : 6 - i)); b.boite(u, 14 + i, 14, u, 15 + i, 15, i == 6 ? OR : CHENE_NOIR); if (i == 6) b.boite(u + q, 14 + i, 14, u + q * 3, 14 + i, 15, CHENE_NOIR).bloc(u + q, 15 + i, 14, BRAISE).bloc(u + q, 15 + i, 15, BRAISE); }
        // Des boucliers sur la façade.
        for (int u = -12; u <= 12; u += 4) if (Math.abs(u) > 2) b.bloc(u, 5, 8, laine(u % 8 == 0 ? k : 14));
        b.boite(8, 15, 13, 9, 18, 14, PAVE);
    }

    // ---------- Haut-Nuage : le temple au dôme, un aqueduc d'où l'eau tombe ----------

    static void aqueduc(Bati b) {
        for (int e = 0; e < 2; e++) {
            int h0 = e * 10;
            for (int u = -24; u <= 24; u += 8) b.boite(u - 1, h0 + 1, 8, u + 1, h0 + 9, 11, QUARTZ).boite(u, h0 + 1, 7, u, h0 + 9, 7, COLONNE).boite(u - 1, h0 + 1, 8, u + 1, h0 + 1, 11, QUARTZ_TAILLE);
            for (int u = -24; u < 24; u += 8) b.arc(u + 2, u + 6, h0 + 5, h0 + 9, 8, 11, QUARTZ, Material.QUARTZ_STAIRS);
            b.boite(-25, h0 + 10, 7, 25, h0 + 10, 12, e == 0 ? QUARTZ_TAILLE : QUARTZ);
        }
        b.boite(-25, 21, 7, 25, 21, 7, QUARTZ).boite(-25, 21, 12, 25, 21, 12, QUARTZ).boite(-25, 21, 8, 25, 21, 11, EAU);
        for (int u = -24; u <= 24; u += 8) b.bloc(u, 22, 7, OR).bloc(u, 22, 12, OR);
        for (int u = -20; u <= 20; u += 40) b.boite(u - 1, 21, 7, u + 1, 21, 7, EAU).boite(u - 1, 1, 6, u + 1, 21, 6, EAU).boite(u - 3, 1, 4, u + 3, 1, 6, QUARTZ_TAILLE).boite(u - 2, 1, 5, u + 2, 1, 6, EAU);
        // Une rotonde au milieu, devant les arches.
        b.boite(-7, 1, 4, 7, 9, 18, AIR).boite(-7, 11, 4, 7, 21, 18, AIR).disque(0, 1, 12, 0, 8.4, QUARTZ_TAILLE).disque(0, 2, 12, 0, 7.4, QUARTZ);
        for (int i = 0; i < 10; i++) { double a = (i + .5) * Math.PI / 5; b.boite((int) Math.round(Math.cos(a) * 6.4), 3, 12 + (int) Math.round(Math.sin(a) * 6.4), (int) Math.round(Math.cos(a) * 6.4), 12, 12 + (int) Math.round(Math.sin(a) * 6.4), COLONNE); }
        b.boite(-7, 10, 4, 7, 10, 18, AIR);
        for (int i = 0; i < 10; i++) { double a = (i + .5) * Math.PI / 5; b.bloc((int) Math.round(Math.cos(a) * 6.4), 10, 12 + (int) Math.round(Math.sin(a) * 6.4), COLONNE); }
        b.disque(0, 13, 12, 5, 8.4, QUARTZ_TAILLE).disque(0, 14, 12, 5, 7.6, QUARTZ).dome(0, 12, 15, 7, laine(4), OR, MER, OR);
        b.boite(-1, 3, 11, 1, 4, 13, QUARTZ).boite(0, 5, 12, 0, 7, 12, QUARTZ).bloc(0, 8, 12, MER).bloc(-1, 6, 12, OR).bloc(1, 6, 12, OR);
    }

    // ---------- Bastion Cobalt : un château ----------

    static B pierre(Bati b, int u, int h, int v) { double n = b.c.bruit(b.wx(u, v) * .5 + h * .3, b.wz(u, v) * .5 - h * .2); return n < .4 ? BRIQUE : n < .75 ? de(Material.STONE, 6) : de(Material.STONE, 5); }

    static void chateau(Bati b, int k) {
        // La courtine, ses créneaux.
        for (int u = -24; u <= 24; u++) for (int v = 5; v <= 7; v++) for (int h = 1; h <= 9; h++) b.bloc(u, h, v, h == 9 ? BRIQUE : h == 6 ? de(Material.STAINED_CLAY, 11) : pierre(b, u, h, v));
        for (int u = -24; u <= 24; u++) { b.marche(u, 9, 4, Material.SMOOTH_STAIRS, FOND, true); if (Math.floorMod(u, 3) != 0) b.boite(u, 10, 4, u, 11, 4, BRIQUE); else b.bloc(u, 10, 4, BRIQUE); if (Math.floorMod(u, 6) == 0 && Math.abs(u) > 11 && Math.abs(u) < 20) b.boite(u, 3, 5, u, 4, 5, AIR).boite(u, 3, 6, u, 4, 6, LUEUR); }
        for (int q = -1; q <= 1; q += 2) { tourRonde(b, q * 23, 7, 4.4, 17, k); tourRonde(b, q * 7, 6, 3.6, 14, k); b.etendard(q * 15, 3, 9, 3, 1, laine(k), laine(0), OR); }
        // La porte : un arc, la herse, le pont-levis relevé.
        b.boite(-4, 1, 4, 4, 13, 8, BRIQUE).boite(-2, 1, 3, 2, 5, 6, AIR).arc(-2, 2, 4, 7, 4, 4, BRIQUE, Material.SMOOTH_STAIRS).boite(-2, 1, 6, 2, 6, 6, GRILLE).boite(-2, 1, 7, 2, 6, 7, CHENE_NOIR);
        for (int u = -4; u <= 4; u++) if (Math.floorMod(u, 2) == 0) b.bloc(u, 14, 4, BRIQUE);
        b.boite(-1, 9, 3, 1, 11, 3, laine(k)).bloc(0, 10, 3, OR);
        // Le donjon.
        for (int h = 1; h <= 22; h++) for (int u = -9; u <= 9; u++) for (int v = 12; v <= 24; v++) if (Math.abs(u) == 9 || v == 12 || v == 24 || h == 22) b.bloc(u, h, v, h % 7 == 0 ? BRIQUE : pierre(b, u, h, v));
        for (int h = 12; h <= 19; h += 7) for (int u = -6; u <= 6; u += 4) b.boite(u, h, 12, u, h + 2, 12, verre(k)).boite(u, h, 13, u, h + 2, 13, LUEUR).marche(u, h + 3, 11, Material.SMOOTH_STAIRS, FOND, true);
        b.corniche(-9, 12, 9, 24, 22, Material.SMOOTH_STAIRS, true);
        for (int u = -10; u <= 10; u++) for (int v = 11; v <= 25; v++) if (Math.abs(u) == 10 || v == 11 || v == 25) b.boite(u, 23, v, u, (u + v) % 2 == 0 ? 24 : 23, v, BRIQUE);
        for (int q = -1; q <= 1; q += 2) { tourRonde(b, q * 9, 12, 2.8, 27, k); tourRonde(b, q * 9, 24, 2.8, 27, k); }
        b.boite(-4, 23, 14, 4, 26, 22, pierre(b, 0, 23, 14)).croupe(-4, 14, 4, 22, 27, Material.DARK_OAK_STAIRS, laine(k), 5).boite(0, 32, 18, 0, 38, 18, CLOTURE).boite(0, 35, 19, 0, 38, 23, laine(k)).boite(0, 36, 20, 0, 37, 21, OR);
    }

    static void tourRonde(Bati b, int u, int v, double r, int haut, int k) {
        b.tour(u, v, r, 1, haut, (h, a) -> { double t = a / Math.PI * 2, e = Math.abs(t - Math.round(t)); return h == haut || h % 7 == 0 ? BRIQUE : e < .14 && h % 7 > 3 ? verre(4) : b.c.bruit(a * 4 + u, h * .5) < .5 ? BRIQUE : de(Material.STONE, 6); });
        for (int h = 4; h < haut; h += 7) b.disque(u, h + 1, v, 0, r - 1.6, LUEUR);
        b.disque(u, haut + 1, v, 0, r + 1, BRIQUE);
        for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6; b.bloc(u + (int) Math.round(Math.cos(a) * (r + .8)), haut + 2, v + (int) Math.round(Math.sin(a) * (r + .8)), BRIQUE); }
        int p = (int) Math.round(r * 2); b.cone(u, v, r, haut + 2, 2, laine(k), OR).boite(u, haut + 2 + p, v, u, haut + 5 + p, v, OR);
    }

    // ---------- Île Cendre : la citadelle noire et le volcan ----------

    static void citadelleNoire(Bati b) {
        forge(b.a(0, 8, 9), 14);
        for (int q = -1; q <= 1; q += 2) { pilierBas(b.a(q * 16, 0, 9), 17); pilierBas(b.a(q * 21, 0, 17), 12); b.boite(q * 11, 1, 12, q * 20, 7, 14, BRIQUE_NETHER).boite(q * 11, 8, 12, q * 20, 8, 12, de(Material.NETHER_FENCE)); }
        b.boite(-3, 1, 4, 3, 1, 6, OBSIDIENNE).boite(-2, 1, 4, 2, 1, 6, LAVE).boite(-3, 1, 3, 3, 1, 3, OBSIDIENNE);
    }

    static void pilierBas(Bati b, int haut) {
        b.boite(-3, 1, -3, 3, 3, 3, OBSIDIENNE).boite(-2, 4, -2, 2, haut, 2, BRIQUE_NETHER);
        for (int u = -2; u <= 2; u += 4) for (int v = -2; v <= 2; v += 4) b.boite(u, 4, v, u, haut, v, OBSIDIENNE);
        for (int h = 6; h < haut; h += 6) b.boite(0, h, -2, 0, h + 2, -2, LUEUR).boite(-2, h, 0, -2, h + 2, 0, LUEUR).boite(2, h, 0, 2, h + 2, 0, LUEUR);
        b.corniche(-2, -2, 2, 2, haut, Material.NETHER_BRICK_STAIRS, true).boite(-3, haut + 1, -3, 3, haut + 1, 3, BRIQUE_NETHER).boite(-1, haut + 2, -1, 1, haut + 2, 1, NETHER).boite(-1, haut + 3, -1, 1, haut + 3, 1, de(Material.FIRE));
        for (int u = -3; u <= 3; u += 6) for (int v = -3; v <= 3; v += 6) b.boite(u, haut + 2, v, u, haut + 4, v, OBSIDIENNE);
    }

    static void volcan(Bati b) {
        int m = 18, haut = 28;
        for (int h = 1; h <= haut; h++) {
            double r = 5 + 15 * Math.pow(1 - h / (double) haut, 1.5);
            for (int u = -22; u <= 22; u++) for (int v = m - 15; v <= m + 22; v++) {
                double d = Math.hypot(u, v - m), bord = r + b.c.bruit(b.wx(u, v) * .3, b.wz(u, v) * .3 + h * .2) * 3 - 1.5;
                if (d > bord || h > haut - 4 && d < 3.6) continue;
                // Les coulées suivent la pente vers l'arène.
                double a = Math.atan2(u, m - v), fil = Math.min(Math.abs(a - .1 + Math.sin(h * .3) * .12), Math.min(Math.abs(a - .95 - Math.sin(h * .25) * .1), Math.abs(a + .85 + Math.sin(h * .35) * .1)));
                boolean coulee = d > bord - 1.3 && fil * d < 1.3;
                double n = b.c.bruit(b.wx(u, v) * .3 + h * .2, b.wz(u, v) * .3);
                b.bloc(u, h, v, coulee ? (b.c.alea(b.wx(u, v), b.wz(u, v) + h) < .5 ? verre(1) : LUEUR) : n < .3 ? OBSIDIENNE : n < .65 ? argile(15) : NETHER);
            }
        }
        b.disque(0, haut - 4, m, 0, 3.8, LAVE).disque(0, haut - 5, m, 0, 4.4, OBSIDIENNE);
        // Le panache.
        for (int i = 0; i < 6; i++) b.c.boule(b.wx(i * i / 3, m + i), b.y + haut + 4 + i * 4, b.wz(i * i / 3, m + i), 2.4 + i * .8, 1.8 + i * .3, 2.4 + i * .8, laine(i % 2 == 0 ? 7 : 8), .25);
    }

    // ---------- Grande Futaie : le moulin et ses maisons, les cabanes perchées ----------

    static void moulin(Bati b) {
        DecorsLits.moulin(b.a(0, 1, 16), 14);
        for (int q = -1; q <= 1; q += 2) { Bati a = q < 0 ? b.miroir() : b; DecorsLits.chaumiere(a.a(16, 1, 10), 4, 6, 14, q > 0); b.c.chene(a.wx(12, 20), b.y + 1, a.wz(12, 20), 8, Material.LOG, 0, Material.LEAVES, 0); lanterne(a, 8, 1, 5); for (int u = 5; u <= 11; u++) a.bloc(u, 1, 4, CLOTURE); }
        b.boite(-10, 1, 6, -9, 1, 7, CHAUME).bloc(-10, 2, 6, CHAUME).boite(-1, 0, 3, 1, 0, 10, de(Material.GRAVEL));
    }

    static void cabanes(Bati b) {
        int[][] ou = { { -15, 12, 7 }, { 0, 17, 11 }, { 15, 12, 6 } };
        for (int[] p : ou) arbreSec(b.a(p[0], p[2], p[1]), p[2]);
        for (int q = -1; q <= 1; q += 2) { Bati a = b.a(q * 9, 0, 13), z = b.a(q * 5, 0, 16); passerelle(b.c, a.x, b.y + (q < 0 ? 7 : 6), a.z, z.x, b.y + 11, z.z); }
        for (int[] p : ou) cabane(b.a(p[0], p[2], p[1]), 11, p[0] == 0);
        for (int[] p : new int[][] { { -7, 6 }, { 7, 7 }, { -20, 18 }, { 20, 18 } }) b.boite(p[0], 1, p[1], p[0] + 1, 1, p[1], de(Material.LEAVES, 4));
    }

    // Le grand arbre de la mangrove, posé sur la terre ferme : des contreforts au lieu des échasses.
    static void arbreSec(Bati b, int plancher) {
        int cime = plancher + 10;
        for (int h = -plancher; h <= cime - plancher + 3; h++) b.disque(0, h, 0, 0, h < 3 - plancher ? 2.8 : 1.9, CHENE_TRONC);
        for (int q = 0; q < 6; q++) { double a = q * Math.PI / 3; for (int i = 2; i <= 5; i++) b.bloc((int) Math.round(Math.cos(a) * i), 1 - plancher, (int) Math.round(Math.sin(a) * i), CHENE_TRONC); }
        for (int q = 0; q < 6; q++) { double a = q * Math.PI / 3 + plancher; b.c.boule(b.wx((int) Math.round(Math.cos(a) * 5), (int) Math.round(Math.sin(a) * 5)), b.y + 13 + q % 2 * 2, b.wz((int) Math.round(Math.cos(a) * 5), (int) Math.round(Math.sin(a) * 5)), 4.8, 2.4, 4.8, de(Material.LEAVES, q % 3 == 0 ? 5 : 4), .3); }
        b.c.boule(b.x, b.y + 17, b.z, 5.6, 3.2, 5.6, de(Material.LEAVES, 4), .25);
    }

    static final B CHENE_TRONC = de(Material.LOG, 0);

    // ---------- Val Moussu : un sanctuaire et un colosse, pris par la forêt ----------

    static void colosse(Bati b) {
        // Une tête de pierre, à demi enterrée : le front, les yeux creux, le nez, la bouche.
        for (int u = -7; u <= 7; u++) for (int h = 1; h <= 19; h++) for (int v = 8; v <= 20; v++) {
            double d = Math.pow(Math.abs(u) / 7.4, 3.2) + Math.pow(Math.abs(h - 9) / 10.6, 3.2) + Math.pow(Math.abs(v - 14) / 6.6, 3.2);
            if (d <= 1) b.bloc(u, h, v, DecorsPont.vieille(b, u, h, v));
        }
        b.boite(-6, 14, 7, 6, 15, 8, BRIQUE).boite(-1, 7, 6, 1, 14, 8, BRIQUE).boite(-2, 7, 6, 2, 8, 7, BRIQUE).boite(-4, 3, 7, 4, 3, 8, MOUSSUE).boite(-4, 5, 7, 4, 5, 8, MOUSSUE).boite(-3, 4, 7, 3, 4, 8, CHARBON);
        for (int q = -1; q <= 1; q += 2) b.boite(q * 2, 10, 7, q * 5, 13, 8, AIR).boite(q * 2, 10, 9, q * 5, 13, 9, CHARBON).boite(q * 3, 11, 9, q * 4, 12, 9, MER).boite(q * 8, 6, 12, q * 8, 13, 15, BRIQUE).boite(q * 8, 4, 13, q * 8, 5, 14, OR);
        // La coiffe, trois rangs, et la jungle dessus.
        b.boite(-8, 17, 7, 8, 18, 20, CISELE).boite(-7, 19, 8, 7, 20, 19, BRIQUE).boite(-6, 21, 9, 6, 21, 18, CISELE);
        for (int u = -8; u <= 8; u += 2) b.bloc(u, 18, 6, u % 4 == 0 ? OR : LAPIS_);
        for (int i = 0; i < 40; i++) { int u = b.c.hasard.nextInt(17) - 8, l = 3 + b.c.hasard.nextInt(7); DecorsPont.liane(b, u, 16, 6, FOND, l); }
        for (int q = -1; q <= 1; q += 2) for (int v = 9; v <= 18; v += 2) DecorsPont.liane(b, q * 9, 17, v, q > 0 ? GAUCHE : DROITE, 5 + v % 5);
        b.c.boule(b.wx(3, 15), b.y + 24, b.wz(3, 15), 4, 2.4, 4, FEUILLAGE, .3); b.boite(3, 21, 15, 3, 23, 15, BOIS);
    }

    // Des arches brisées et de grands arbres, de chaque côté.
    static void ruines(Bati b) {
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? b.miroir() : b;
            for (int i = 0; i < 3; i++) { int u = 12 + i * 4, haut = 9 - i * 3 + (q > 0 ? 0 : i); for (int h = 1; h <= haut; h++) a.bloc(u, h, 5, DecorsPont.vieille(a, u, h, 5)).bloc(u, h, 6, DecorsPont.vieille(a, u, h, 6)); if (i == 0) a.boite(12, haut + 1, 5, 15, haut + 1, 6, BRIQUE).bloc(14, haut, 5, MOUSSUE).bloc(12, haut + 2, 5, LUEUR); DecorsPont.liane(a, u, haut, 4, FOND, 4); }
            a.bloc(19, 1, 8, CISELE).bloc(17, 1, 4, BRIQUE).bloc(18, 1, 9, MOUSSUE);
            DecorsPont.fromager(a, 17, 14, 12); DecorsPont.fromager(a, 13, 21, 15);
        }
    }

    // ---------- les rings ----------

    // Le Colisée : deux étages d'arcades au-dessus des gradins, une loge de chaque côté, le vélum tendu.
    static void colisee(Chantier c) {
        int f0 = Cartes.RING + 25;
        for (int x = -f0 - 8; x <= f0 + 8; x++) for (int z = -f0 - 8; z <= f0 + 8; z++) {
            double d = Math.hypot(x, z);
            if (d < f0 - .5 || d > f0 + 3.5) continue;
            double t = Math.atan2(z, x) / Math.PI * 28, e = Math.abs(t - Math.floor(t) - .5) * 2;   // 0 : milieu d'une arche, 1 : pilier
            for (int h = -4; h <= 26; h++) {
                int f = Math.floorMod(h - 11, 7); boolean corps = h <= 10;
                if (corps) { c.bloc(x, SOL + h, z, h % 5 == 0 ? GRES_TAILLE : GRES_LISSE); continue; }
                if (h > 24 && Math.floorMod((int) Math.floor(t * 2), 2) == 0) continue;
                if (f == 6 || h > 24) c.bloc(x, SOL + h, z, f == 6 ? GRES_TAILLE : GRES_LISSE);
                else if (e > .55 || f > 3 && e > .75 - (f - 3) * .25) c.bloc(x, SOL + h, z, d > f0 + 2.6 && e > .8 ? COLONNE : GRES_LISSE);
                else if (f == 0 && d < f0 + .6) c.bloc(x, SOL + h, z, de(Material.STEP, 1));
            }
        }
        c.anneau(0, SOL + 25, 0, f0 + 2.6, f0 + 4.2, GRES_TAILLE);
        // Le vélum : une toile rayée tendue sous l'attique, au-dessus des gradins des côtés (les géants regardent des bouts).
        for (int x = -f0 - 1; x <= f0 + 1; x++) for (int z = -f0 - 1; z <= f0 + 1; z++) {
            double d = Math.hypot(x, z);
            if (d < f0 - 8 || d > f0 + .4 || Math.abs(z) > d * .62) continue;
            int bande = Math.floorMod((int) Math.floor(Math.atan2(z, x) / Math.PI * 28), 2);
            c.bloc(x, SOL + 24 - (int) Math.round((f0 + .4 - d) * .45), z, laine(d < f0 - 7 ? 4 : bande == 0 ? 14 : 0));
        }
        for (int q = -1; q <= 1; q += 2) {
            Bati b = Bati.face(c, q * (Cartes.RING + 12), SOL + 3, 0, -q, 0); int k = q < 0 ? 14 : 11;
            b.boite(-5, 0, 0, 5, 2, 7, GRES_LISSE).boite(-5, 3, 0, 5, 12, 8, AIR).boite(-5, 2, 0, 5, 2, 7, argile(k)).corniche(-5, 0, 5, 7, 2, Material.SANDSTONE_STAIRS, true);
            for (int u = -5; u <= 5; u += 5) if (u != 0) { b.boite(u, 3, 0, u, 8, 0, COLONNE).boite(u, 3, 6, u, 8, 6, COLONNE); }
            b.boite(-6, 9, -1, 6, 9, 7, GRES_TAILLE).boite(-5, 10, 0, 5, 10, 6, laine(k)).boite(-3, 11, 1, 3, 11, 5, laine(k)).boite(-1, 12, 2, 1, 12, 4, OR);
            b.boite(-1, 3, 5, 1, 3, 6, OR).boite(-1, 4, 6, 1, 6, 6, OR).boite(-1, 4, 5, 1, 4, 5, laine(k)).etendard(0, -1, 1, -2, 1, laine(k), laine(k), OR);
            for (int u = -4; u <= 4; u += 2) b.bloc(u, 3, 0, de(Material.STEP, 1));
        }
    }

    // Le dojo : une pagode de chaque côté, un portique et son jardin.
    static void dojo(Chantier c) {
        for (int q = -1; q <= 1; q += 2) {
            Bati b = Bati.face(c, q * (Cartes.RING + 10), SOL, 0, -q, 0); int k = q < 0 ? 14 : 11;
            pagode(b.a(0, 0, 14), k);
            // Le portique, puis l'allée de pierres et ses lanternes.
            for (int u = -4; u <= 4; u += 8) b.boite(u, 1, 0, u, 8, 0, argile(14)).bloc(u, 1, 0, CHARBON);
            b.boite(-5, 6, 0, 5, 6, 0, argile(14)).boite(-6, 8, 0, 6, 8, 0, argile(14)).boite(-7, 9, 0, 7, 9, 0, CHENE_NOIR).bloc(-8, 10, 0, CHENE_NOIR).bloc(8, 10, 0, CHENE_NOIR).bloc(0, 7, 0, OR);
            b.boite(-1, 0, 0, 1, 0, 6, BRIQUE);
            for (int u = -3; u <= 3; u += 6) for (int v = 2; v <= 5; v += 3) b.bloc(u, 1, v, de(Material.COBBLE_WALL)).bloc(u, 2, v, LUEUR).bloc(u, 3, v, de(Material.STEP, 3));
            // Le bassin aux carpes.
            Bati g = q < 0 ? b : b.miroir();
            for (int u = 6; u <= 13; u++) for (int v = -2; v <= 7; v++) { double d = Math.hypot((u - 9.5) / 4, (v - 2.5) / 4.6); if (d < 1) g.bloc(u, 0, v, d > .78 ? PAVE : EAU).bloc(u, -1, v, SABLE); if (d < .7 && (u * 3 + v) % 7 == 0) g.bloc(u, 1, v, de(Material.WATER_LILY)); }
            for (int v = 0; v <= 6; v++) g.bloc(9, v == 0 || v == 6 ? 1 : 2, v, argile(14));
            for (int u = -13; u <= -7; u++) for (int v = -1; v <= 6; v++) g.bloc(u, 0, v, v % 2 == 0 ? SABLE : de(Material.SANDSTONE, 2)); g.boite(-11, 1, 1, -10, 2, 2, PIERRE).bloc(-8, 1, 4, PIERRE).bloc(-12, 1, 5, de(Material.MOSSY_COBBLESTONE));
        }
    }

    // Cinq toits relevés aux coins, de plus en plus petits.
    static void pagode(Bati b, int k) {
        b.boite(-8, -2, -8, 8, 0, 8, PAVE).boite(-7, 1, -7, 7, 1, 7, BRIQUE).marches(-2, -8, 2, -8, 1, Material.SMOOTH_STAIRS, FOND, false);
        for (int e = 0, h = 2; e < 5; e++, h += 6) {
            int w = 6 - e;
            b.boite(-w, h, -w, w, h + 3, w, laine(0));
            for (int i = -w; i <= w; i += w) for (int j = -w; j <= w; j += w) if (i != 0 || j != 0) b.boite(i, h, j, i, h + 3, j, argile(14));
            for (int i = -w + 1; i < w; i++) if (i != 0) { b.boite(i, h + 1, -w, i, h + 2, -w, i % 2 == 0 ? verre(4) : CHENE_NOIR).boite(i, h + 1, w, i, h + 2, w, i % 2 == 0 ? verre(4) : CHENE_NOIR).boite(-w, h + 1, i, -w, h + 2, i, i % 2 == 0 ? verre(4) : CHENE_NOIR).boite(w, h + 1, i, w, h + 2, i, i % 2 == 0 ? verre(4) : CHENE_NOIR); }
            b.boite(-w + 1, h + 1, -w + 1, w - 1, h + 2, w - 1, LUEUR);
            if (e == 0) b.boite(-1, h, -w, 1, h + 2, -w, CHENE_NOIR);
            // Le toit : trois rangs de tuiles qui descendent vers le dehors, les coins remontent.
            for (int i = 0; i < 3; i++) { int m = w + 3 - i, y = h + 3 + i; for (int a = -m; a <= m; a++) for (int s = -m; s <= m; s += 2 * m) b.bloc(a, y, s, argile(k == 14 ? 14 : 11)).bloc(s, y, a, argile(k == 14 ? 14 : 11)); for (int a = -m; a <= m; a += 2 * m) for (int s = -m; s <= m; s += 2 * m) b.bloc(a, y + 1, s, i == 0 ? OR : CHENE_NOIR); }
            b.boite(-w - 1, h + 5, -w - 1, w + 1, h + 5, w + 1, CHENE_NOIR);
            for (int a = -w - 3; a <= w + 3; a += 2 * w + 6) for (int s = -w - 3; s <= w + 3; s += 2 * w + 6) b.bloc(a, h + 2, s, LUEUR);
        }
        b.boite(-1, 32, -1, 1, 33, 1, CHENE_NOIR); for (int h = 34; h <= 42; h++) b.bloc(0, h, 0, OR); for (int h = 35; h <= 39; h += 2) b.disque(0, h, 0, 0, 1.2, OR);
    }
}
