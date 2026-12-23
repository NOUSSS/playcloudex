package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.DecorsLits.POUTRE;
import static com.cloudex.pvp.DecorsPont.MER_H;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les petites cartes. Le terrain de jeu est au milieu, seul ; les bâtiments sont au large, dans le sens des z et en
// diagonale (les géants tiennent les x). À moins de vingt blocs du bord, rien ne dépasse la hauteur où l'on meurt :
// on ne doit pas pouvoir s'y poser après une chute.
final class DecorsPetites {
    static final B CLOTURE = de(Material.SPRUCE_FENCE), GRILLE = de(Material.IRON_FENCE), BRAISE = de(Material.REDSTONE_BLOCK), MOUSSUE = DecorsPont.MOUSSUE, CISELE = DecorsPont.CISELE;

    // Un ponton de planches sur pilotis, à la hauteur h ; v0..v1 et u0..u1 dans le repère donné.
    static void ponton(Bati b, int u0, int v0, int u1, int v1, int h) {
        for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) {
            boolean bord = u == u0 || u == u1 || v == v0 || v == v1;
            b.bloc(u, h, v, bord ? CHENE_NOIR : Math.floorMod(b.wx(u, v), 3) == 0 ? SAPIN : PLANCHE);
            if ((u == u0 || u == u1 || (u - u0) % 6 == 0) && (v == v0 || v == v1 || (v - v0) % 6 == 0)) b.boite(u, MER_H - 2, v, u, h - 1, v, POUTRE);
        }
    }

    static void lanterne(Bati b, int u, int h, int v) { b.boite(u, h, v, u, h + 2, v, CLOTURE).bloc(u, h + 3, v, LUEUR); }

    // Une chaîne qui pend entre deux points : maillons de fer et de pierre, le creux au tiers bas.
    static void chaine(Chantier c, double x0, double y0, double z0, double x1, double y1, double z1, double creux) {
        int n = (int) (Math.hypot(Math.hypot(x1 - x0, z1 - z0), y1 - y0) * 1.6);
        for (int i = 0; i <= n; i++) {
            double t = i / (double) n;
            c.bloc((int) Math.round(x0 + (x1 - x0) * t), (int) Math.round(y0 + (y1 - y0) * t * t - creux * 4 * t * (1 - t)), (int) Math.round(z0 + (z1 - z0) * t), i / 3 % 2 == 0 ? de(Material.IRON_BLOCK) : argile(7));
        }
    }

    // ---------- Le Ponton : un village de pêcheurs sur pilotis, son phare ----------

    static void ponton(Chantier c) {
        DecorsPont.lagon(c, false);
        c.disque(0, SOL - 1, 0, 6.6, (x, z, d) -> d > 5.6 || x == 0 || z == 0 ? CHENE_NOIR : null);
        for (int k = 0; k < 8; k++) { double a = (k + .5) * Math.PI / 4; int x = (int) Math.round(Math.cos(a) * 5.4), z = (int) Math.round(Math.sin(a) * 5.4); c.boite(x, SOL + MER_H - 2, z, x, SOL - 1, z, POUTRE); }
        for (int h : new int[] { 6, 11 }) c.disque(0, SOL - h, 0, 6, (x, z, d) -> d > 4.8 ? SAPIN : null);
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s); int k = s < 0 ? 14 : 11, t = -10;
            ponton(b, -24, 24, 24, 29, t); ponton(b, -3, 14, 3, 23, t);
            for (int u = -20; u <= 20; u += 10) lanterne(b, u, t + 1, 24);
            // Les cabanes, dos au large ; au milieu, d'un côté la halle aux poissons, de l'autre le phare.
            for (int q = -1; q <= 1; q += 2) {
                ponton(b, q < 0 ? -25 : 9, 30, q < 0 ? -9 : 25, 39, t);
                DecorsLits.chaumiere(b.a(q * 13, t + 1, 34), 3, 6, k, q > 0); DecorsLits.chaumiere(b.a(q * 21, t + 1, 34), 3, 4 + (q > 0 ? 2 : 0), k, q < 0);
                b.boite(q * 16, t + 1, 28, q * 17, t + 1, 28, de(Material.LOG, 0)).bloc(q * 16, t + 2, 28, de(Material.HAY_BLOCK)).bloc(q * 7, t + 1, 27, de(Material.HAY_BLOCK));
                // Les filets qui sèchent.
                b.boite(q * 7, t + 1, 29, q * 7, t + 4, 29, CLOTURE).boite(q * 11, t + 1, 29, q * 11, t + 4, 29, CLOTURE).boite(q * 7, t + 4, 29, q * 11, t + 4, 29, CLOTURE).boite(q * 8, t + 2, 29, q * 10, t + 3, 29, de(Material.WEB));
                barque(c, q * 14, SOL + MER_H + 1, s * 17);
            }
            if (s > 0) phare(b.a(0, 0, 43), k); else halle(b.a(0, t + 1, 31), k);
        }
        Statues.sumo(c, "ponton");
    }

    static void halle(Bati b, int k) {
        ponton(b.a(0, -1, 0), -8, 0, 8, 16, 0);
        for (int u = -7; u <= 7; u += 7) for (int v = 1; v <= 15; v += 7) b.boite(u, 0, v, u, 7, v, POUTRE);
        b.boite(-7, 7, 1, 7, 7, 1, CHENE_NOIR).boite(-7, 7, 15, 7, 7, 15, CHENE_NOIR).boite(-7, 7, 1, -7, 7, 15, CHENE_NOIR).boite(7, 7, 1, 7, 7, 15, CHENE_NOIR);
        b.boite(-7, 0, 15, 7, 6, 15, SAPIN).toit(-7, 7, 1, 15, 8, Material.DARK_OAK_STAIRS, CHENE_NOIR, SAPIN);
        for (int q = -1; q <= 1; q += 2) { b.boite(q * 5, 0, 4, q * 5, 0, 12, SAPIN).boite(q * 5, 1, 5, q * 5, 1, 11, de(Material.SNOW_BLOCK)); for (int v = 5; v <= 11; v += 2) b.bloc(q * 5, 1, v, laine(v % 4 == 1 ? 3 : 6)); }
        for (int v = 4; v <= 12; v += 4) b.boite(0, 9, v, 0, 13, v, CLOTURE).bloc(0, 8, v, LUEUR);
        b.etendard(-4, 0, 7, 3, 1, laine(k), laine(0), OR).etendard(4, 0, 7, 3, 1, laine(k), laine(0), OR);
        // L'enseigne : un grand poisson, sur le pignon.
        for (int u = -4; u <= 4; u++) { int g = u < -2 ? Math.abs(u + 2) : u > 3 ? 0 : (int) Math.round(2 * Math.sqrt(1 - Math.pow((u - 1) / 3.6, 2))); for (int h = -g; h <= g; h++) b.bloc(u, 11 + h, 0, u == 3 && h == 0 ? CHARBON : h < 0 ? laine(0) : laine(9)); }
    }

    // Le phare : son rocher, une tour à bandes, la galerie et la lanterne.
    static void phare(Bati b, int k) {
        for (int h = 0; h <= 8; h++) { int y = h; double r = 9 - h * .5; b.c.disque(b.x, SOL + MER_H - 1 + h, b.z, r + 1, (x, z, d) -> d > r + b.c.bruit(x * .4, z * .4 + y * .3) * 2 - 1 ? null : y == 8 ? HERBE : b.c.bruit(x * .5, z * .5 + y) < .5 ? PIERRE : de(Material.STONE, 5)); }
        b.tour(0, 0, 5.4, -9, -6, (h, a) -> h == -6 ? CISELE : BRIQUE).disque(0, -6, 0, 0, 5.4, BRIQUE);
        for (int h = -5; h <= 20; h++) { int y = h; b.tour(0, 0, 4.7 - (h + 5) * .06, h, h, (i, a) -> { double t = a / Math.PI * 2, e = Math.abs(t - Math.round(t)); return Math.floorMod(y, 7) == 3 && e < .16 ? verre(4) : Math.floorMod(y + 5, 12) < 6 ? QUARTZ : laine(k); }); }
        for (int h = -2; h < 20; h += 7) b.disque(0, h, 0, 0, 2.6, LUEUR);
        b.boite(-1, -5, -4, 1, -3, -5, SAPIN).marches(-1, -6, 1, -6, -7, Material.SMOOTH_STAIRS, FOND, false);
        b.disque(0, 20, 0, 0, 5.2, CISELE).disque(0, 21, 0, 4.4, 5.2, GRILLE).tour(0, 0, 2.8, 21, 24, (h, a) -> { double t = a / Math.PI * 2; return Math.abs(t - Math.round(t)) < .2 ? BRIQUE : verre(4); });
        b.boite(0, 21, 0, 0, 24, 0, LUEUR).disque(0, 22, 0, 0, 1.5, LUEUR).disque(0, 23, 0, 0, 1.5, LUEUR).cone(0, 0, 3.6, 25, 1.3, laine(k), CISELE).boite(0, 30, 0, 0, 31, 0, OR);
    }

    // ---------- Fosse Ardente : une forge dans un cratère, le ring tenu par quatre chaînes ----------

    static void fosse(Chantier c) {
        c.disque(0, SOL - 16, 0, 60, NETHER); c.disque(0, SOL - 15, 0, 60, LAVE); c.disque(0, SOL - 14, 0, 60, LAVE);
        // La paroi du cratère, déchirée, veinée de magma ; elle laisse passer les géants.
        for (int x = -62; x <= 62; x++) for (int z = -62; z <= 62; z++) {
            double d = Math.hypot(x, z) + c.relief(x * .1, z * .1) * 10 - 5;
            if (d < 46 || d > 61 || Math.abs(z) < 19) continue;
            double haut = 8 + c.relief(x * .07 + 5, z * .07) * 40 - Math.abs(d - 54) * 2.2;
            for (int h = -16; h < haut - 14; h++) { double n = c.bruit(x * .25 + h * .1, z * .25 - h * .2); c.bloc(x, SOL + h, z, Math.abs(n - .5) < .035 && h < haut - 17 ? LAVE_DURE : n < .4 ? OBSIDIENNE : n < .7 ? de(Material.COBBLESTONE) : argile(15)); }
        }
        for (int q = -1; q <= 1; q += 2) for (int s = -1; s <= 1; s += 2) {
            pilier(Bati.camp(c, s).a(q * 19, 0, 21));
            chaine(c, q * 3.5, SOL - 7, s * 3.5, q * 17, SOL + 9, s * 19, 2.5);
        }
        for (int s = -1; s <= 1; s += 2) forge(Bati.camp(c, s).a(0, 0, 33), s < 0 ? 14 : 11);
        for (int k = 0; k < 12; k++) { double a = k * Math.PI / 6 + .26; int r = 13 + k % 3 * 5; if (k % 3 != 0) c.disque((int) (Math.cos(a) * r), SOL - 14, (int) (Math.sin(a) * r), 1.4 + k % 2, (x, z, d) -> d < 1 ? OBSIDIENNE : NETHER); }
        Statues.sumo(c, "fosse");
    }

    static final B LAVE_DURE = de(Material.STAINED_GLASS, 1);

    // Un pilier de la forge, d'où part une chaîne : pierre noire, anneaux de fer, un brasier au sommet.
    static void pilier(Bati b) {
        b.boite(-3, -16, -3, 3, -11, 3, OBSIDIENNE).corniche(-3, -3, 3, 3, -11, Material.NETHER_BRICK_STAIRS, false);
        b.boite(-2, -10, -2, 2, 10, 2, BRIQUE_NETHER);
        for (int h = -10; h <= 10; h++) for (int u = -2; u <= 2; u += 4) for (int v = -2; v <= 2; v += 4) b.bloc(u, h, v, h % 5 == 0 ? de(Material.IRON_BLOCK) : OBSIDIENNE);
        for (int h = -6; h <= 6; h += 6) for (int i = 0; i < 4; i++) b.boite(i < 2 ? (i == 0 ? -2 : 2) : 0, h, i < 2 ? 0 : (i == 2 ? -2 : 2), i < 2 ? (i == 0 ? -2 : 2) : 0, h + 2, i < 2 ? 0 : (i == 2 ? -2 : 2), LUEUR);
        b.corniche(-2, -2, 2, 2, 11, Material.NETHER_BRICK_STAIRS, true).boite(-3, 12, -3, 3, 12, 3, BRIQUE_NETHER).boite(-1, 13, -1, 1, 13, 1, NETHER).boite(-1, 14, -1, 1, 14, 1, de(Material.FIRE));
        for (int u = -3; u <= 3; u += 3) for (int v = -3; v <= 3; v += 3) if (u != 0 || v != 0) b.bloc(u, 13, v, de(Material.NETHER_FENCE)).bloc(u, 14, v, de(Material.NETHER_FENCE));
    }

    // La forge : un fourneau dont la gueule verse sa lave, deux cheminées, une enclume géante au-dessus.
    static void forge(Bati b, int k) {
        b.boite(-10, -16, 0, 10, -8, 12, OBSIDIENNE).boite(-9, -7, 1, 9, 9, 12, BRIQUE_NETHER).corniche(-9, 1, 9, 12, 9, Material.NETHER_BRICK_STAIRS, true).boite(-10, 10, 0, 10, 10, 12, BRIQUE_NETHER);
        for (int q = -1; q <= 1; q += 2) for (int u = 6; u <= 9; u += 3) b.boite(q * u, -7, 0, q * u, 9, 0, OBSIDIENNE).bloc(q * u, 9, -1, de(Material.IRON_BLOCK)).bloc(q * u, 1, 0, de(Material.IRON_BLOCK));
        // La gueule, en arc, et la coulée jusqu'au lac.
        for (int u = -4; u <= 4; u++) for (int h = -7; h <= 5; h++) {
            boolean dedans = Math.hypot(u, Math.max(0, h)) < 4.4, bord = !dedans && Math.hypot(u, Math.max(0, h)) < 5.6;
            if (dedans) { b.boite(u, h, 0, u, h, 2, AIR).bloc(u, h, 3, h < -3 ? LUEUR : verre(h < 0 ? 4 : 1)).bloc(u, h, 4, LUEUR); }
            else if (bord) b.bloc(u, h, 0, (u + h) % 2 == 0 ? OR : OBSIDIENNE);
        }
        for (int u = -5; u <= 5; u += 10) b.boite(u, -7, 0, u, 0, 0, OBSIDIENNE);
        for (int u = -2; u <= 2; u++) { b.boite(u, -8, -2, u, -8, 2, OBSIDIENNE).boite(u, -7, -2, u, -7, 2, Math.abs(u) == 2 ? BRIQUE_NETHER : LAVE); if (Math.abs(u) < 2) b.boite(u, -14, -3, u, -7, -3, LAVE); else b.boite(u, -16, -3, u, -7, -3, OBSIDIENNE); }
        for (int q = -1; q <= 1; q += 2) {
            b.boite(q * 7, 3, 0, q * 8, 6, 0, laine(k)).boite(q * 7, -4, 0, q * 8, -2, 0, verre(1)).boite(q * 7, -4, 1, q * 8, -2, 1, LUEUR);
            b.tour(q * 7, 8, 3.2, 11, 24, (h, a) -> h == 24 || h == 17 ? OBSIDIENNE : h % 6 == 1 && Math.abs(Math.sin(a * 2)) < .4 ? LUEUR : BRIQUE_NETHER).disque(q * 7, 22, 8, 0, 2, NETHER).disque(q * 7, 23, 8, 0, 1.4, de(Material.FIRE));
            b.disque(q * 7, 25, 8, 2.2, 3.8, de(Material.NETHER_BRICK));
        }
        // L'enclume.
        B fer = de(Material.IRON_BLOCK), sombre = argile(7);
        b.boite(-3, 11, 5, 3, 11, 9, sombre).boite(-2, 12, 6, 2, 12, 8, sombre).boite(-1, 13, 6, 1, 14, 8, sombre).boite(-4, 15, 5, 4, 16, 9, fer).boite(-6, 16, 6, -5, 16, 8, fer).boite(-7, 16, 7, -7, 16, 7, fer).boite(5, 15, 6, 5, 16, 8, fer);
        b.boite(-1, 17, 6, 1, 17, 8, BRAISE).boite(0, 17, 6, 0, 17, 8, LUEUR);
    }

    // ---------- La Mangrove : un village dans les arbres ----------

    static final B BOIS = de(Material.LOG, 3), FEUILLAGE = de(Material.LEAVES, 3 | 4), CHAUME = de(Material.HAY_BLOCK);

    static void mangrove(Chantier c) {
        DecorsPont.lagon(c, false);
        int[][] ou = { { -17, 22, 2 }, { 17, 22, 5 }, { 0, 37, 8 } };
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s); int k = s < 0 ? 14 : 11;
            for (int[] p : ou) arbre(b.a(p[0], 0, p[1]), p[2]);
            for (int q = -1; q <= 1; q += 2) passerelle(c, q * 13, SOL + (q < 0 ? 2 : 5), s * 26, q * 4, SOL + 8, s * 32);
            for (int[] p : ou) cabane(b.a(p[0], p[2], p[1]), k, p[0] == 0);
            // Des nénuphars, et des îlots de vase aux racines nues.
            for (int i = 0; i < 26; i++) { int u = c.hasard.nextInt(61) - 30, v = 10 + c.hasard.nextInt(36); if (b.vide(u, MER_H + 1, v) && !b.vide(u, MER_H, v)) b.bloc(u, MER_H + 1, v, de(Material.WATER_LILY)); }
        }
        for (int k = 0; k < 10; k++) { double a = k * Math.PI / 5 + .3; int x = (int) Math.round(Math.cos(a) * 53), z = (int) Math.round(Math.sin(a) * 53); if (Math.abs(z) < 20) continue; Bati b = Bati.camp(c, 1).a(x, 0, z); arbre(b, 3 + k % 3 * 3); }
        Statues.sumo(c, "mangrove");
    }

    // Un grand arbre, ses racines en échasses dans l'eau ; « plancher » : la hauteur de la cabane.
    static void arbre(Bati b, int plancher) {
        int cime = plancher + 13;
        for (int h = -9; h <= cime; h++) b.disque(0, h, 0, 0, h < -5 ? 2.6 : 1.9, BOIS);
        for (int q = 0; q < 8; q++) for (int i = 0; i <= 10; i++) { double a = q * Math.PI / 4 + .2, r = 2 + i * .45; int u = (int) Math.round(Math.cos(a) * r), v = (int) Math.round(Math.sin(a) * r); b.bloc(u, -7 - i, v, BOIS); if (i > 3) b.bloc(u, -8 - i, v, BOIS); }
        for (int q = 0; q < 5; q++) {
            double a = q * Math.PI * 2 / 5 + plancher; int u = (int) Math.round(Math.cos(a) * 6), v = (int) Math.round(Math.sin(a) * 6), h = cime - 2 + q % 2 * 2;
            for (int i = 2; i <= 6; i++) b.bloc((int) Math.round(Math.cos(a) * i), cime - 4 + i / 2, (int) Math.round(Math.sin(a) * i), BOIS);
            b.c.boule(b.wx(u, v), b.y + h + 1, b.wz(u, v), 5.2, 2.2, 5.2, FEUILLAGE, .3);
        }
        b.c.boule(b.x, b.y + cime + 3, b.z, 6, 2.8, 6, FEUILLAGE, .25);
        // Des lianes et des lampions sous la ramure.
        for (int q = 0; q < 26; q++) { int u = b.c.hasard.nextInt(19) - 9, v = b.c.hasard.nextInt(19) - 9; for (int h = cime + 2; h > cime - 5; h--) if (b.vide(u, h, v) && !b.vide(u, h + 1, v)) { for (int i = 0; i < 2 + q % 4; i++) b.bloc(u, h - i, v, q % 6 == 0 ? CLOTURE : FEUILLAGE); if (q % 6 == 0) b.bloc(u, h - 2 - q % 4, v, LUEUR); break; } }
    }

    // Une cabane ronde autour du tronc : plancher, garde-corps, murs de rondins, toit de chaume.
    static void cabane(Bati b, int k, boolean grande) {
        double r = grande ? 7.4 : 6.4, m = r - 2;
        b.disque(0, -1, 0, 0, r - 1.6, CHENE_NOIR).disque(0, 0, 0, 0, r, SAPIN).disque(0, 1, 0, r - .9, r, CLOTURE);
        b.tour(0, 0, m, 1, 5, (h, a) -> { double t = a / Math.PI * 4, e = Math.abs(t - Math.round(t)); return e < .18 ? BOIS : h == 1 || h == 5 ? CHENE_NOIR : (h == 3 || h == 2) && Math.floorMod(Math.round(t - .5), 2) == 0 ? verre(4) : JUNGLE; });
        for (int q = 0; q < 6; q++) { double a = q * Math.PI / 3; b.bloc((int) Math.round(Math.cos(a) * (m - 1.8)), 3, (int) Math.round(Math.sin(a) * (m - 1.8)), LUEUR); }
        b.boite(0, 1, (int) -Math.floor(m), 0, 2, (int) -Math.floor(m), AIR).boite(-1, 3, (int) -Math.ceil(m), 1, 3, (int) -Math.ceil(m), laine(k)).bloc(0, 1, (int) -Math.round(r - .5), AIR);
        b.cone(0, 0, r - .4, 6, .85, CHAUME, BOIS).disque(0, 6, 0, r - .6, r + .4, CHAUME);
        for (int h = 1; h <= 12; h++) b.disque(0, h, 0, 0, 1.9, BOIS);
        for (int q = -1; q <= 1; q += 2) b.bloc(q * (int) (r - .5), -1, 0, CLOTURE).bloc(q * (int) (r - .5), -2, 0, LUEUR);
    }

    // Un pont de cordes, qui creuse un peu.
    static void passerelle(Chantier c, int x0, int y0, int z0, int x1, int y1, int z1) {
        int n = 2 * (int) Math.max(Math.abs(x1 - x0), Math.abs(z1 - z0));
        for (int i = 0; i <= n; i++) {
            double t = i / (double) n; int x = (int) Math.round(x0 + (x1 - x0) * t), z = (int) Math.round(z0 + (z1 - z0) * t), y = (int) Math.round(y0 + (y1 - y0) * t - 2.4 * 4 * t * (1 - t) * .5);
            for (int o = -1; o <= 1; o++) { c.bloc(x + o, y, z, SAPIN); if (o != 0) c.bloc(x + o, y + 1, z, CLOTURE); }
        }
    }

    // ---------- Les Aiguilles : un temple englouti, les bras de la bête autour ----------

    static final B PRISME = de(Material.PRISMARINE), BRIQUE_MER = de(Material.PRISMARINE, 1), SOMBRE_MER = de(Material.PRISMARINE, 2);

    static B usee(Bati b, int u, int h, int v) { double n = b.c.bruit(b.wx(u, v) * .35 + h * .2, b.wz(u, v) * .35 - h * .3) * .7 + b.c.alea(b.wx(u, v) * 31 + h, b.wz(u, v)) * .3; return n < .42 ? PRISME : n < .62 ? BRIQUE_MER : n < .72 ? SOMBRE_MER : MOUSSUE; }

    static void aiguilles(Chantier c) {
        DecorsPont.lagon(c, false);
        // Des bouquets de pics, un grand et ses petits.
        for (int k = 0; k < 8; k++) {
            double a = k * Math.PI / 4 + .39; int x = (int) Math.round(Math.cos(a) * 45), z = (int) Math.round(Math.sin(a) * 45);
            for (int q = 0; q < 4; q++) { double e = q * 2.1 + k; pic(c, x + (int) (q == 0 ? 0 : Math.cos(e) * 5), z + (int) (q == 0 ? 0 : Math.sin(e) * 5), q == 0 ? 34 + k % 3 * 7 : 12 + (q * 7 + k * 5) % 13, q == 0 ? 4.6 : 3); }
        }
        for (int s = -1; s <= 1; s += 2) temple(Bati.camp(c, s).a(0, 0, 36), s < 0 ? 14 : 11);
        Statues.sumo(c, "aiguilles");
    }

    static void pic(Chantier c, int x, int z, int haut, double r) {
        for (int h = 0; h < haut; h++) { int y = SOL + MER_H - 2 + h; double rh = r * Math.pow(1 - h / (double) haut, .7); int i = h; c.disque(x, y, z, rh + .6, (a, b, d) -> d > rh + c.bruit(a * .5, b * .5 + i * .3) * 1.4 - .7 ? null : i < 4 ? SOMBRE_MER : c.bruit(a * .3 + i * .15, b * .3) < .5 ? PIERRE : de(Material.STONE, 5)); }
    }

    static void temple(Bati b, int k) {
        for (int i = 0; i < 5; i++) for (int u = -16 + i; u <= 16 - i; u++) for (int v = i; v <= 24 - i; v++) for (int h = MER_H - 2 + (i == 0 ? 0 : i * 2 + 1); h <= MER_H + i * 2 + 1; h++) b.bloc(u, h, v, usee(b, u, h, v));
        int t = MER_H + 10;
        for (int i = 0; i < 9; i++) b.boite(-4, t - 8 + i - 1, i - 3, 4, t - 8 + i - 1, i - 2, BRIQUE_MER);
        // La colonnade : des fûts entiers, d'autres brisés.
        for (int q = -1; q <= 1; q += 2) for (int i = 0; i < 4; i++) {
            int u = q * 10, v = 5 + i * 5, haut = b.c.alea(b.wx(u, v), b.wz(u, v)) < .3 && i > 0 ? 4 + i : 12;
            b.boite(u - 1, t, v - 1, u + 1, t, v + 1, SOMBRE_MER); b.disque(u, t, v, 0, 1.5, SOMBRE_MER);
            for (int h = 1; h <= haut; h++) b.disque(u, t + h, v, 0, h == haut && haut < 12 ? .5 : 1, h % 4 == 0 ? BRIQUE_MER : QUARTZ);
            if (haut == 12) b.boite(u - 1, t + 12, v - 1, u + 1, t + 12, v + 1, SOMBRE_MER); else b.boite(u + q * 3, t - 1, v, u + q * 3, t - 1, v + 3, COLONNE);
        }
        for (int u : new int[] { -5, 5 }) { for (int h = 1; h <= 12; h++) b.disque(u, t + h, 5, 0, 1, h % 4 == 0 ? BRIQUE_MER : QUARTZ); b.boite(u - 1, t, 4, u + 1, t, 6, SOMBRE_MER).boite(u - 1, t + 12, 4, u + 1, t + 12, 6, SOMBRE_MER); }
        for (int u = -12; u <= 12; u++) for (int v = 3; v <= 7; v++) for (int h = 13; h <= 14; h++) b.bloc(u, t + h, v, h == 14 && Math.abs(u) % 3 == 0 ? QUARTZ_TAILLE : usee(b, u, t + h, v));
        // Le fronton, un coin tombé ; l'œil au milieu.
        for (int u = -12; u <= 12; u++) for (int h = 15; h <= 15 + (12 - Math.abs(u)) / 2; h++) { if (u > 7 && b.c.alea(u, h) < .7) continue; b.boite(u, t + h, 3, u, t + h, 7, h == 15 + (12 - Math.abs(u)) / 2 ? SOMBRE_MER : BRIQUE_MER); }
        for (int u = -3; u <= 3; u++) for (int h = -2; h <= 2; h++) { double d = Math.hypot(u * .75, h * 1.1); if (d < 2.4) b.bloc(u, t + 17 + h, 2, d < .9 ? OBSIDIENNE : d < 1.7 ? MER : OR); }
        // La salle du fond : un mur, une porte de lumière, un dôme crevé.
        b.boite(-9, t, 17, 9, t + 11, 20, AIR);
        for (int u = -9; u <= 9; u++) for (int h = 1; h <= 12; h++) { boolean porte = Math.hypot(u, Math.max(0, h - 6)) < 4.4; b.bloc(u, t + h, 19, porte ? (u == 0 || h == 6 ? OR : verre(k)) : usee(b, u, t + h, 19)); if (porte) b.bloc(u, t + h, 20, MER); else b.bloc(u, t + h, 20, BRIQUE_MER); }
        b.tour(0, 13, 9.2, t + 13, t + 14, (h, a) -> SOMBRE_MER);
        for (int u = -9; u <= 9; u++) for (int v = -9; v <= 9; v++) for (int h = 0; h <= 9; h++) { double d = Math.sqrt(u * u + v * v + h * h); if (d <= 9.2 && d > 7.8 && b.c.bruit(u * .3 + 40, v * .3 + h * .3) > .3) b.bloc(u, t + 15 + h, 13 + v, u == 0 || v == 0 ? OR : Math.floorMod(u + v + h, 5) == 0 ? BRIQUE_MER : SOMBRE_MER); }
        for (int q = -1; q <= 1; q += 2) b.boite(q * 6, t + 1, 1, q * 6, t + 3, 1, BRIQUE_MER).bloc(q * 6, t + 4, 1, MER);
    }

    // ---------- Lac Gelé : un palais de glace d'un côté, un village sous la neige de l'autre ----------

    static final B GIVRE = de(Material.STAINED_GLASS, 3), NEIGE_BLOC = de(Material.SNOW_BLOCK), BLEU = de(Material.STAINED_CLAY, 3), TOIT_NEIGE = de(Material.SNOW_BLOCK);

    static void lacGele(Chantier c) {
        c.disque(0, SOL, 0, 19.4, NEIGE_BLOC);
        // Le cirque : un lac pris, des berges de neige qui montent en montagnes vers le large.
        for (int x = -74; x <= 74; x++) for (int z = -74; z <= 74; z++) {
            double d = Math.hypot(x, z), r = c.relief(x * .07, z * .07);
            if (d > 73) continue;
            double berge = 24 + c.bruit(x * .15, z * .15) * 4;
            if (d < berge) { c.bloc(x, SOL - 13, z, PIERRE); c.bloc(x, SOL - 12, z, Math.abs(c.relief(x * .12, z * .12) - .5) < .025 ? GIVRE : GLACE); continue; }
            double haut = Math.min(4, (d - berge) * .7) + Math.max(0, d - 56) * (r * 2.6 - .35);
            for (int h = -13; h <= haut - 11; h++) c.bloc(x, SOL + h, z, h + 1 > haut - 11 ? NEIGE_BLOC : c.bruit(x * .3, z * .3 + h * .4) < .6 ? PIERRE : GLACE);
        }
        Bati p = Bati.camp(c, 1).a(0, -7, 34), v = Bati.camp(c, -1).a(0, -7, 30);
        palaisDeGlace(p);
        for (int q = -1; q <= 1; q += 2) {
            Bati a = q < 0 ? v.miroir() : v;
            chalet(a.a(9, 0, 4), 5, 14); chalet(a.a(21, 0, 1), 4, 11); chalet(a.a(17, 0, 17), 5, 4);
            c.sapin(a.wx(4, 14), a.y, a.wz(4, 14), 11, true); c.sapin(a.wx(27, 11), a.y, a.wz(27, 11), 9, true); c.sapin(a.wx(15, 9), a.y, a.wz(15, 9), 7, true);
            lanterne(a, 4, 0, -1); lanterne(a, 14, 0, -2);
            for (int k = 0; k < 6; k++) { int u = 24 + k % 3 * 5, w = 8 + k * 5; Bati e = q < 0 ? p.miroir() : p; if (k % 2 == 0) pointe(c, e.wx(u, w), e.y - 2, e.wz(u, w), 9 + k * 3, GLACE, GIVRE); else c.sapin(e.wx(u, w), dessus(c, e.wx(u, w), e.wz(u, w)), e.wz(u, w), 8 + k % 4, true); }
        }
        beffroi(v.a(0, 0, 20));
        for (int k = 0; k < 14; k++) { double a = (k < 7 ? -.42 : Math.PI - .42) + k % 7 * .14; int r = 29 + k % 3 * 3, x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r); c.sapin(x, dessus(c, x, z), z, 6 + k % 4, true); }
        Statues.spleef(c);
    }

    // Un palais tout en flèches : la porte en ogive, deux ailes, cinq tours.
    static void palaisDeGlace(Bati b) {
        b.boite(-18, -5, 0, 18, 0, 22, GLACE).boite(-17, 1, 2, 17, 12, 16, QUARTZ);
        for (int u = -17; u <= 17; u++) for (int h = 1; h <= 12; h++) {
            int m = Math.floorMod(u + 1, 6);
            b.bloc(u, h, 2, m == 3 ? GLACE : h == 1 || h == 12 ? BLEU : (m == 0 || m == 1 || m == 5) && h > 2 && h < (m == 0 ? 11 : 10) ? GIVRE : QUARTZ);
            if (h > 2 && h < 11 && m != 3) b.bloc(u, h, 3, MER);
        }
        for (int u = -17; u <= 17; u++) if (Math.floorMod(u + 1, 6) == 3) b.boite(u, 1, 1, u, 11, 1, GLACE).bloc(u, 13, 1, GIVRE).boite(u, 13, 2, u, 15, 2, GLACE).bloc(u, 16, 2, GIVRE);
        b.corniche(-17, 2, 17, 16, 13, Material.QUARTZ_STAIRS, true).boite(-17, 13, 2, 17, 13, 16, QUARTZ);
        // Le corps du milieu : un pignon aigu, la grande porte.
        b.boite(-6, 1, -1, 6, 16, 8, QUARTZ);
        for (int u = -6; u <= 6; u++) {
            int faite = 17 + (6 - Math.abs(u)) * 2;
            for (int h = 17; h <= faite; h++) b.boite(u, h, -1, u, h, 8, h >= faite - 1 ? GLACE : QUARTZ);
            for (int h = 1; h <= 14 - Math.abs(u) * 2; h++) if (Math.abs(u) < 5) b.bloc(u, h, -1, AIR).bloc(u, h, 0, Math.abs(u) == 4 || h >= 13 - Math.abs(u) * 2 ? GLACE : h < 5 && Math.abs(u) < 2 ? BLEU : u == 0 || h % 4 == 1 ? de(Material.QUARTZ_BLOCK, 1) : GIVRE).bloc(u, h, 1, MER);
        }
        for (int a = -2; a <= 2; a++) for (int h = -2; h <= 2; h++) if (a == 0 || h == 0 || Math.abs(a) == Math.abs(h)) b.bloc(a, 20 + h, -2, a == 0 && h == 0 ? MER : GIVRE);
        for (int q = -1; q <= 1; q += 2) b.boite(q * 7, 1, -2, q * 7, 18, -2, GLACE).boite(q * 7, 19, -2, q * 7, 22, -2, GIVRE);
        for (int i = 0; i < 3; i++) b.boite(-5 + i, -i, -4 + i, 5 - i, -i, -4 + i, QUARTZ).boite(-5, -2 + i, -4 + i, 5, -2 + i, 0, QUARTZ);
        fleche(b, 0, 13, 5.4, 26, 22); fleche(b, -17, 4, 3.6, 15, 14); fleche(b, 17, 4, 3.6, 15, 14); fleche(b, -11, 15, 3.6, 21, 17); fleche(b, 11, 15, 3.6, 21, 17);
    }

    static void fleche(Bati b, int u, int v, double r, int haut, int pointe) {
        b.tour(u, v, r, 0, haut, (h, a) -> { double t = a / Math.PI * 4, e = Math.abs(t - Math.round(t)); return h == haut || h % 9 == 0 ? BLEU : e < .2 ? GLACE : h % 9 > 3 && h % 9 < 8 ? GIVRE : QUARTZ; });
        for (int h = 5; h < haut; h += 9) b.disque(u, h, v, 0, r - 1.6, MER);
        b.disque(u, haut + 1, v, r - .8, r + 1.2, QUARTZ);
        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; b.boite(u + (int) Math.round(Math.cos(a) * r), haut + 2, v + (int) Math.round(Math.sin(a) * r), u + (int) Math.round(Math.cos(a) * r), haut + 4, v + (int) Math.round(Math.sin(a) * r), GIVRE); }
        for (int i = 0; i <= pointe; i++) { double ri = (r + .2) * (1 - i / (double) pointe); int k = i; b.disque(u, haut + 1 + i, v, Math.max(0, ri - 1.6), ri + .3, k % 5 == 4 ? BLEU : GLACE); }
        b.boite(u, haut + pointe, v, u, haut + pointe + 3, v, GIVRE);
    }

    // Un chalet de rondins, le toit chargé de neige.
    static void chalet(Bati b, int demi, int camp) {
        b.boite(-demi, -4, 0, demi, 0, 8, PAVE).boite(-demi, 0, 0, demi, 5, 8, SAPIN);
        for (int u = -demi; u <= demi; u += 2 * demi) for (int v = 0; v <= 8; v += 8) b.boite(u, 0, v, u, 5, v, POUTRE);
        for (int q = -1; q <= 1; q += 2) { b.boite(q * (demi - 2), 2, 0, q * (demi - 2), 3, 0, verre(4)).bloc(q * (demi - 2), 2, 1, LUEUR).bloc(q * (demi - 2), 3, 1, LUEUR); for (int v = 2; v <= 6; v += 4) b.boite(q * demi, 2, v, q * demi, 3, v, verre(4)).bloc(q * (demi - 1), 2, v, LUEUR); }
        b.boite(0, 0, 0, 0, 1, 0, CHENE_NOIR).boite(-1, 2, -1, 1, 2, -1, laine(camp));
        int k = 0;
        for (int a = demi + 1; a >= 0; a--, k++) { b.boite(-a, 5 + k, -1, -a, 5 + k, 9, CHENE_NOIR).boite(a, 5 + k, -1, a, 5 + k, 9, CHENE_NOIR).boite(-a, 6 + k, -1, -a, 6 + k, 9, TOIT_NEIGE).boite(a, 6 + k, -1, a, 6 + k, 9, TOIT_NEIGE); if (a > 0) b.boite(-a + 1, 5 + k, 0, a - 1, 5 + k, 0, SAPIN).boite(-a + 1, 5 + k, 8, a - 1, 5 + k, 8, SAPIN); }
        b.boite(0, 7, 0, 0, 8, 0, verre(4)).bloc(0, 7, 1, LUEUR).boite(demi - 2, 6, 6, demi - 2, 11, 6, de(Material.BRICK)).bloc(demi - 2, 12, 6, NEIGE_BLOC);
    }

    static void beffroi(Bati b) {
        b.boite(-3, -4, -3, 3, 0, 3, PAVE).boite(-3, 1, -3, 3, 15, 3, BRIQUE);
        for (int u = -3; u <= 3; u += 6) for (int v = -3; v <= 3; v += 6) b.boite(u, 1, v, u, 22, v, POUTRE);
        b.boite(-1, 1, -3, 1, 3, -3, SAPIN).boite(0, 6, -3, 0, 8, -3, verre(4)).bloc(0, 7, -2, LUEUR);
        for (int a = -2; a <= 2; a++) for (int h = -2; h <= 2; h++) if (Math.hypot(a, h) < 2.6) b.bloc(a, 13 + h, -4, Math.hypot(a, h) > 1.9 ? OR : a == 0 && h >= 0 || h == 0 && a >= 0 ? CHARBON : QUARTZ);
        b.boite(-3, 16, -3, 3, 16, 3, SAPIN).boite(-2, 17, -2, 2, 21, 2, AIR).boite(-1, 18, -1, 1, 19, 1, OR).bloc(0, 20, 0, CLOTURE).bloc(0, 17, 0, OR).boite(-3, 22, -3, 3, 22, 3, SAPIN);
        for (int i = 0; i <= 8; i++) { int m = 4 - i / 2; b.boite(-m, 23 + i, -m, m, 23 + i, m, i % 2 == 0 ? CHENE_NOIR : NEIGE_BLOC); }
        b.boite(0, 32, 0, 0, 34, 0, OR);
    }

    // ---------- Bois Mort : un manoir hanté, son cimetière et sa chapelle ----------

    static final B VIOLET = argile(10), GRIS = argile(7), CENDRES = de(Material.DIRT, 2);

    static void boisMort(Chantier c) {
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s).a(0, -7, 43);
            for (int h = 0; h < 18; h++) { int y = h; double r = 21 * Math.pow(1 - h / 18.0, .55); c.disque(0, b.y - h, b.z, r + 1.5, (x, z, d) -> d > r + c.bruit(x * .3, z * .3 + y * .4) * 3 - 1.5 ? null : y == 0 ? c.palette(x, z, .25, CENDRES, de(Material.GRASS), TERRE_SECHE, CENDRES) : y < 3 ? TERRE : c.bruit(x * .4, z * .4 + y * .3) < .5 ? PIERRE : de(Material.COBBLESTONE)); }
            if (s < 0) manoir(b); else cimetiere(b);
        }
        for (int k = 0; k < 10; k++) {
            double a = k * Math.PI / 5 + .32; int x = (int) Math.round(Math.cos(a) * 27), z = (int) Math.round(Math.sin(a) * 24);
            if (Math.abs(x) < 14) continue;
            c.disque(x, SOL - 7, z, 3.8, CENDRES); c.racine(x, SOL - 8, z, 3.4, 8, TERRE, PIERRE); arbreTordu(c, x, SOL - 6, z, 9 + k % 4 * 2, a);
            if (k % 3 == 0) c.bloc(x + 2, SOL - 6, z, de(Material.JACK_O_LANTERN, k % 4));
        }
        Statues.baton(c);
    }

    // Arbre mort : un tronc penché, des branches qui se divisent.
    static void arbreTordu(Chantier c, int x, int y, int z, int h, double sens) {
        B bois = de(Material.LOG_2, 13);
        for (int i = 0; i < h; i++) { int px = x + (int) Math.round(Math.sin(i * .35) * 1.4), pz = z + (int) Math.round(Math.cos(i * .3 + sens) * 1.2); c.bloc(px, y + i, pz, bois); if (i < 3) c.bloc(px + 1, y + i, pz, bois); }
        for (int k = 0; k < 5; k++) {
            double a = k * 2.4 + sens; int y0 = y + h / 2 + k, px = x + (int) Math.round(Math.sin((h / 2 + k) * .35) * 1.4), pz = z + (int) Math.round(Math.cos((h / 2 + k) * .3 + sens) * 1.2);
            for (int i = 1; i < 6; i++) { double e = a + (i > 3 ? .5 : 0); c.bloc(px + (int) Math.round(Math.cos(e) * i), y0 + i * 2 / 3, pz + (int) Math.round(Math.sin(e) * i), bois); }
        }
    }

    // Le manoir : un corps haut à lucarnes, deux tourelles de tailles inégales, une galerie. v = 0 : le milieu de l'île.
    static void manoir(Bati b) {
        b.boite(-9, 1, -3, 9, 2, 9, BRIQUE).boite(-9, 3, -3, 9, 14, 9, GRIS);
        for (int u = -9; u <= 9; u++) for (int v = -3; v <= 9; v++) if (Math.abs(u) == 9 || v == -3 || v == 9) for (int h = 3; h <= 14; h++) if (h == 3 || h == 8 || h == 14) b.bloc(u, h, v, CHENE_NOIR); else if ((Math.abs(u) == 9 && (v == -3 || v == 9)) || v == -3 && Math.abs(u) == 3) b.bloc(u, h, v, POUTRE);
        for (int e = 0; e < 2; e++) for (int u : new int[] { -6, 0, 6 }) if (e > 0 || u != 0) fenetre(b, u, 4 + e * 6, -3, (u + e) % 4 != 0);
        for (int q = -1; q <= 1; q += 2) for (int e = 0; e < 2; e++) for (int v = 1; v <= 6; v += 5) b.boite(q * 9, 5 + e * 5, v, q * 9, 6 + e * 5, v + 1, verre(1)).boite(q * 8, 5 + e * 5, v, q * 8, 6 + e * 5, v + 1, LUEUR);
        // La porte, sous un porche.
        b.boite(-1, 3, -3, 1, 6, -3, CHENE_NOIR).boite(0, 3, -4, 0, 5, -4, AIR).boite(-4, 1, -7, 4, 2, -4, BRIQUE).marches(-1, -8, 1, -8, 1, Material.SMOOTH_STAIRS, FOND, false);
        for (int u = -4; u <= 4; u += 8) b.boite(u, 3, -7, u, 6, -7, POUTRE);
        b.boite(-5, 7, -8, 5, 7, -4, CHENE_NOIR).marches(-5, -8, 5, -8, 8, Material.DARK_OAK_STAIRS, FOND, false).bloc(0, 6, -6, LUEUR);
        for (int u = -4; u <= 4; u++) if (Math.abs(u) > 1) b.bloc(u, 3, -7, CLOTURE);
        // Le toit raide, ses lucarnes.
        for (int k = 0; k <= 9; k++) { int w = 7 - k * 2 / 3; for (int v = 3 - w; v <= 3 + w; v++) if (Math.abs(v - 3) == w || k == 9 || Math.abs(v - 3) == w - 1) b.boite(-10, 15 + k, v, 10, 15 + k, v, k % 4 == 3 ? VIOLET : CHENE_NOIR); for (int q = -1; q <= 1; q += 2) b.boite(q * 9, 15 + k, 3 - w, q * 9, 15 + k, 3 + w, k > 2 && k < 6 ? GRIS : CHENE_NOIR); }
        for (int u = -10; u <= 10; u += 2) b.bloc(u, 25, 3, GRILLE);
        for (int u = -5; u <= 5; u += 10) { b.boite(u - 1, 15, -4, u + 1, 18, -1, GRIS).boite(u, 16, -4, u, 17, -4, verre(1)).boite(u, 16, -3, u, 17, -3, LUEUR).boite(u - 2, 18, -5, u + 2, 18, 0, CHENE_NOIR).boite(u - 1, 19, -5, u + 1, 19, 0, CHENE_NOIR).boite(u, 20, -5, u, 20, 0, VIOLET); }
        tourelle(b, -10, -3, 3.4, 20, 13); tourelle(b, 10, 8, 4, 26, 16);
        b.boite(6, 15, 5, 7, 27, 6, BRIQUE).boite(6, 28, 5, 7, 28, 6, de(Material.COBBLE_WALL));
        // La grille du parc, l'allée et les citrouilles.
        for (int u = -15; u <= 15; u++) if (Math.abs(u) > 2) { int v = -15 + (int) (u * u * .03); if (!b.vide(u, 0, v)) { b.boite(u, 1, v, u, 2, v, GRILLE); if (u % 5 == 0) b.boite(u, 1, v, u, 3, v, BRIQUE).bloc(u, 4, v, Math.abs(u) == 5 ? LUEUR : de(Material.COBBLE_WALL)); } }
        b.boite(-1, 0, -19, 1, 0, -9, de(Material.GRAVEL));
        for (int[] p : new int[][] { { -6, -10 }, { 5, -11 }, { 8, -8 }, { -9, -9 } }) b.bloc(p[0], 1, p[1], de(p[0] % 2 == 0 ? Material.PUMPKIN : Material.JACK_O_LANTERN, 0));
        arbreTordu(b.c, b.wx(-14, 7), b.y + 1, b.wz(-14, 7), 13, 1); arbreTordu(b.c, b.wx(15, -3), b.y + 1, b.wz(15, -3), 11, 2);
    }

    static void fenetre(Bati b, int u, int h, int v, boolean allumee) {
        b.boite(u - 1, h, v, u, h + 2, v, allumee ? verre(1) : verre(15)).boite(u - 1, h, v + 1, u, h + 2, v + 1, allumee ? LUEUR : CHARBON).boite(u - 2, h, v - 1, u - 2, h + 2, v - 1, de(Material.TRAP_DOOR, 0)).boite(u - 1, h + 3, v - 1, u, h + 3, v - 1, de(Material.WOOD_STEP, 5));
        b.boite(u - 2, h, v - 1, u - 2, h + 2, v - 1, AIR);
    }

    static void tourelle(Bati b, int u, int v, double r, int haut, int pointe) {
        b.tour(u, v, r, 1, haut, (h, a) -> { double t = a / Math.PI * 2, e = Math.abs(t - Math.round(t)); return h < 3 ? BRIQUE : h % 6 == 2 || h == haut ? CHENE_NOIR : e < .2 && h % 6 > 3 ? verre(1) : GRIS; });
        for (int h = 5; h < haut; h += 6) b.disque(u, h, v, 0, r - 1.6, LUEUR);
        b.cone(u, v, r + 1, haut + 1, pointe / (r + 1), CHENE_NOIR, VIOLET).boite(u, haut + pointe, v, u, haut + pointe + 3, v, GRILLE).bloc(u, haut + pointe + 4, v, OR);
    }

    // Le cimetière : des tombes de guingois, la chapelle et son clocher crevé.
    static void cimetiere(Bati b) {
        for (int u = -14; u <= 14; u++) for (int v = -15; v <= -1; v++) {
            if (b.vide(u, 0, v) || Math.abs(u) < 2) { if (Math.abs(u) < 2 && !b.vide(u, 0, v)) b.bloc(u, 0, v, de(Material.GRAVEL)); continue; }
            if (Math.floorMod(u, 4) == 0 && Math.floorMod(v, 4) == 1) {
                double n = b.c.alea(b.wx(u, v), b.wz(u, v));
                if (n < .2) continue;
                B p = n < .5 ? PAVE : n < .8 ? BRIQUE : MOUSSUE;
                b.bloc(u, 0, v - 1, TERRE_SECHE).bloc(u, 0, v - 2, TERRE_SECHE).bloc(u, 1, v, p);
                if (n < .4) b.bloc(u, 2, v, de(Material.STEP, 5)); else if (n < .7) { b.boite(u, 2, v, u, 3, v, de(Material.COBBLE_WALL)).bloc(u - 1, 2, v, de(Material.COBBLE_WALL)).bloc(u + 1, 2, v, de(Material.COBBLE_WALL)); } else b.bloc(u, 2, v, CISELE).bloc(u, 1, v - 2, de(Material.RED_ROSE, 0));
            }
        }
        for (int q = -1; q <= 1; q += 2) { b.boite(q * 3, 1, -16, q * 3, 5, -16, BRIQUE).bloc(q * 3, 6, -16, LUEUR); for (int u = 4; u <= 9; u++) if (!b.vide(q * u, 0, -16)) b.boite(q * u, 1, -16, q * u, 2, -16, GRILLE); }
        b.boite(-3, 5, -16, 3, 5, -16, GRILLE).boite(-2, 6, -16, 2, 6, -16, GRILLE);
        // La chapelle : nef, rosace, toit à demi tombé.
        b.boite(-6, 1, 2, 6, 10, 15, AIR);
        for (int u = -6; u <= 6; u++) for (int v = 2; v <= 15; v++) { b.bloc(u, 0, v, BRIQUE); if (Math.abs(u) == 6 || v == 2 || v == 15) for (int h = 1; h <= 9; h++) { if (Math.abs(u) == 6 && v % 4 == 0 && h > 2 && h < 8) b.bloc(u, h, v, verre(10)); else if (h < 7 || b.c.bruit(b.wx(u, v) * .4 + h, b.wz(u, v) * .4) > .25) b.bloc(u, h, v, DecorsPont.vieille(b, u, h, v)); } }
        for (int v = 4; v <= 13; v += 4) for (int q = -1; q <= 1; q += 2) b.boite(q * 7, 1, v + 2, q * 7, 6, v + 2, BRIQUE).marche(q * 7, 7, v + 2, Material.SMOOTH_STAIRS, q > 0 ? GAUCHE : DROITE, false).bloc(q * 5, 5, v, LUEUR);
        for (int k = 0; k <= 7; k++) for (int v = 1; v <= 16; v++) for (int q = -1; q <= 1; q += 2) if (q < 0 || b.c.bruit(k * .5, v * .35) > .42) b.boite(q * (7 - k), 9 + k, v, q * (7 - k), 10 + k, v, CHENE_NOIR);
        for (int v : new int[] { 2, 15 }) for (int k = 0; k < 6; k++) b.boite(-5 + k, 10 + k, v, 5 - k, 10 + k, v, BRIQUE);
        b.boite(-1, 1, 2, 1, 4, 2, AIR).bloc(0, 5, 2, AIR).boite(-1, 1, 3, 1, 4, 3, CHENE_NOIR);
        for (int u = -2; u <= 2; u++) for (int h = -2; h <= 2; h++) if (Math.hypot(u, h) < 2.6) b.bloc(u, 9 + h, 1, Math.hypot(u, h) > 1.9 ? CISELE : u == 0 || h == 0 ? verre(10) : verre(14)).bloc(u, 9 + h, 2, LUEUR);
        b.boite(-3, 1, 14, 3, 20, 18, BRIQUE).boite(-2, 15, 13, 2, 19, 18, AIR).boite(-1, 17, 15, 1, 18, 17, OR).bloc(0, 19, 16, GRILLE);
        for (int u = -3; u <= 3; u += 6) for (int v = 14; v <= 18; v += 4) b.boite(u, 14, v, u, 20, v, BRIQUE);
        b.boite(-3, 20, 14, 3, 20, 18, BRIQUE); for (int i = 0; i <= 9; i++) { int m = 4 - i / 2; b.boite(-m, 21 + i, 16 - Math.min(3, m), m, 21 + i, 16 + Math.min(3, m), i % 4 == 3 ? VIOLET : CHENE_NOIR); }
        b.boite(0, 31, 16, 0, 35, 16, OR).boite(-1, 34, 16, 1, 34, 16, OR);
        arbreTordu(b.c, b.wx(-13, 4), b.y + 1, b.wz(-13, 4), 14, 3); arbreTordu(b.c, b.wx(12, 7), b.y + 1, b.wz(12, 7), 12, 0);
    }

    // ---------- Falaise Rouge : un village troglodyte dans un canyon ----------

    static final B ROUGE = de(Material.RED_SANDSTONE), ROUGE_LISSE = de(Material.RED_SANDSTONE, 2), ROUGE_TAILLE = de(Material.RED_SANDSTONE, 1);
    static final int[] STRATES = { 14, 1, 14, 14, 12, 1, 4, 1, 14, 0, 14, 1, 1, 12, 14, 8 };

    static void falaise(Chantier c) {
        // Le fond du canyon : une rivière qui serpente entre deux berges de sable rouge.
        for (int x = -76; x <= 76; x++) for (int z = -76; z <= 76; z++) {
            double d = Math.hypot(x, z);
            if (d > 75) continue;
            double lit = Math.abs(z - Math.sin(x * .07) * 9), mur = Math.abs(z) + c.relief(x * .06, z * .06) * 14 - 7;
            c.bloc(x, SOL - 22, z, ROUGE); c.bloc(x, SOL - 21, z, lit < 5 ? EAU : lit < 7 ? SABLE : de(Material.SAND, 1));
            if (mur < 30) { if (lit > 9 && mur < 27 && c.alea(x, z) < .004) c.boite(x, SOL - 20, z, x, SOL - 19 + (int) (c.alea(z, x) * 3), z, de(Material.CACTUS)); continue; }
            // Trois gradins, chacun d'à-pic.
            int haut = mur < 36 ? -8 : mur < 46 ? 6 : 14 + (int) (c.relief(x * .08 + 9, z * .08) * 14);
            haut += (int) (c.bruit(x * .2, z * .2) * 3);
            for (int h = -20; h <= haut; h++) c.bloc(x, SOL + h, z, h == haut ? c.palette(x, z, .2, de(Material.SAND, 1), ROUGE, argile(1)) : argile(STRATES[Math.floorMod(h + (int) (c.bruit(x * .05, z * .05) * 5), 16)]));
        }
        for (int s = -1; s <= 1; s += 2) pueblo(Bati.camp(c, s), s < 0 ? 14 : 11);
        // Deux arches de pierre, au bout du canyon.
        for (int q = -1; q <= 1; q += 2) for (int i = 0; i <= 80; i++) { double a = i * Math.PI / 80; int z = (int) Math.round(Math.cos(a) * 30), y = SOL - 14 + (int) Math.round(Math.sin(a) * 40); if (Math.abs(z) < 28) c.boule(q * 36, y, z + 0, 3.4, 3, 3.2, i % 9 < 4 ? argile(1) : argile(14), .1); }
        Statues.perles(c);
    }

    // Des maisons de terre empilées sous la falaise, leurs échelles, leurs poutres, et la grande kiva au milieu.
    static void pueblo(Bati b, int k) {
        int[][] maisons = { { -22, 31, 6, 7, 5, -7 }, { -14, 33, 7, 8, 6, -7 }, { 8, 33, 7, 8, 6, -7 }, { 16, 31, 6, 7, 5, -7 }, { -20, 38, 7, 7, 5, -1 }, { -11, 39, 6, 6, 6, 0 }, { 6, 39, 6, 6, 6, 0 }, { 13, 38, 7, 7, 5, -1 }, { -16, 43, 5, 6, 5, 7 }, { 12, 43, 5, 6, 5, 7 } };
        for (int[] m : maisons) adobe(b, m[0], m[1], m[2], m[3], m[4], m[5], k);
        // La tour ronde et son feu.
        b.tour(0, 38, 5.4, -20, 10, (h, a) -> { double t = a / Math.PI * 4, e = Math.abs(t - Math.round(t)); return h == 10 || h == -8 ? ROUGE_TAILLE : h % 6 == 2 && e < .16 ? verre(1) : b.c.bruit(a * 4, h * .4) < .5 ? ROUGE_LISSE : ROUGE; });
        for (int h = -9; h < 9; h += 6) b.disque(0, h, 38, 0, 3, LUEUR);
        b.disque(0, 10, 38, 0, 4.4, ROUGE_LISSE).disque(0, 11, 38, 4.6, 6.2, ROUGE_TAILLE).disque(0, 11, 38, 0, 1.5, NETHER).disque(0, 12, 38, 0, 1.4, de(Material.FIRE));
        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; b.bloc((int) Math.round(Math.cos(a) * 5.4), 12, 38 + (int) Math.round(Math.sin(a) * 5.4), ROUGE_TAILLE); }
        b.etendard(0, 32, 7, -4, 2, laine(k), laine(k), OR);
    }

    static void adobe(Bati b, int u, int v, int large, int fond, int haut, int h0, int k) {
        double n = b.c.alea(b.wx(u, v), b.wz(u, v)); B mur = n < .35 ? argile(1) : n < .7 ? argile(12) : argile(4), lisere = n < .5 ? ROUGE_TAILLE : ROUGE_LISSE;
        b.boite(u, h0 - 12, v, u + large - 1, h0, v + fond, ROUGE).boite(u, h0 + 1, v, u + large - 1, h0 + haut, v + fond, mur).boite(u, h0 + haut, v, u + large - 1, h0 + haut, v + fond, lisere);
        for (int i = 0; i < large; i++) { if (i == 0 || i == large - 1 || i % 2 == 0) b.bloc(u + i, h0 + haut + 1, v, lisere); if (i % 2 == 1) b.bloc(u + i, h0 + haut - 1, v - 1, de(Material.LOG, b.vz != 0 ? 8 : 4)); }
        b.boite(u + 1, h0 + 1, v, u + 1, h0 + 2, v, ACACIA).boite(u + 1, h0 + 1, v - 1, u + 1, h0 + 1, v - 1, AIR);
        b.bloc(u + large - 2, h0 + 3, v, verre(4)).bloc(u + large - 2, h0 + 3, v + 1, LUEUR).bloc(u + large - 3, h0 + 3, v, large > 5 ? verre(4) : mur).bloc(u + large - 3, h0 + 3, v + 1, LUEUR);
        if (n > .4) b.boite(u + large - 3, h0 + 5, v - 1, u + large - 2, h0 + 5, v - 1, laine(k));
        for (int h = h0 + 1; h <= h0 + haut + 1; h++) b.bloc(u + large - 1, h, v - 1, de(Material.LADDER, b.vz > 0 ? 2 : 3));
        if (n < .5) b.bloc(u + 2, h0 + haut + 1, v + 2, de(Material.HAY_BLOCK)); else b.bloc(u + 1, h0 + haut + 1, v + 2, de(Material.CLAY)).bloc(u + 3, h0 + haut + 1, v + 3, de(Material.HARD_CLAY));
    }

    // ---------- Le Vieux Port : des quais, des entrepôts, une grue, un navire à quai ----------

    static void vieuxPort(Chantier c) {
        DecorsPont.lagon(c, false);
        for (int s = -1; s <= 1; s += 2) {
            Bati b = Bati.camp(c, s); int k = s < 0 ? 14 : 11;
            // Le bout de quai où l'on joue : pavé, bordé aux couleurs du camp, sur des pieux.
            for (int u = -3; u <= 3; u++) for (int v = 13; v <= 21; v++) {
                if (Math.abs(u) == 3 && (v == 13 || v == 21)) continue;
                boolean bord = Math.abs(u) == 3 || v == 13 || v == 21;
                b.bloc(u, 0, v, bord ? argile(k) : (u + v) % 2 == 0 ? BRIQUE : de(Material.STONE, 6)).bloc(u, -1, v, bord ? CHENE_NOIR : PAVE);
                if (Math.abs(u) == 2 && (v - 13) % 4 == 1) b.boite(u, MER_H - 2, v, u, -2, v, POUTRE);
            }
            for (int h = -11; h <= -5; h += 6) b.boite(-2, h, 14, 2, h, 14, SAPIN).boite(-2, h, 18, 2, h, 18, SAPIN).boite(-2, h, 14, -2, h, 18, SAPIN).boite(2, h, 14, 2, h, 18, SAPIN);
            Cartes.lit(c, s < 0 ? 0 : 1, 20, false);
            // Le grand quai du fond.
            b.boite(-34, MER_H - 2, 34, 34, -12, 58, PAVE).boite(-34, -11, 34, 34, -11, 58, BRIQUE).boite(-34, -11, 34, 34, -11, 34, CISELE);
            for (int u = -34; u <= 34; u++) for (int v = 35; v <= 58; v++) if (b.c.bruit(u * .4, v * .4 + s) < .35) b.bloc(u, -11, v, PAVE);
            for (int u = -32; u <= 32; u += 8) b.boite(u, -10, 34, u, -10, 34, CHENE_NOIR).boite(u, MER_H - 2, 33, u, -11, 33, POUTRE);
            for (int u = -28; u <= 28; u += 14) lanterne(b, u, -10, 36);
            B[] murs = { argile(0), argile(4), argile(1), argile(14), argile(8) };
            for (int i = 0; i < 5; i++) DecorsPont.maison(b.a(-26 + i * 13 + (i > 2 ? 1 : i < 2 ? -1 : 0), -11, 43), i % 2 == 0 ? 5 : 4, i == 2 ? 4 : 2 + (i + (s > 0 ? 1 : 0)) % 2, murs[(i + (s > 0 ? 2 : 0)) % 5], i + s + 1);
            // Des caisses, des tonneaux.
            for (int i = 0; i < 14; i++) { int u = -30 + i * 5 - i % 3, v = 37 + i * 7 % 4; B x = i % 3 == 0 ? de(Material.LOG, 1) : i % 3 == 1 ? SAPIN : de(Material.HAY_BLOCK); b.bloc(u, -10, v, x).bloc(u + 1, -10, v, x); if (i % 2 == 0) b.bloc(u, -9, v, x); }
            grue(b.a(s > 0 ? 15 : -15, -11, 37), k);
        }
        phare(Bati.camp(c, 1).a(-26, -2, 24), 14);
        for (int q = -1; q <= 1; q += 2) { barque(c, q * 14, SOL + MER_H + 1, q * 6); barque(c, q * 22, SOL + MER_H + 1, -q * 12); }
        Lobby.galion(c, 2, SOL + MER_H + 2, -66);
        Statues.mlg(c);
    }

    // La grue du port : un pylône de bois, une longue flèche au-dessus de l'eau, sa charge au bout de la corde.
    static void grue(Bati b, int k) {
        b.boite(-2, 1, -2, 2, 3, 2, PAVE);
        for (int u = -2; u <= 2; u += 4) for (int v = -2; v <= 2; v += 4) b.boite(u, 4, v, u, 15, v, POUTRE);
        for (int h = 6; h <= 14; h += 4) b.boite(-2, h, -2, 2, h, -2, SAPIN).boite(-2, h, 2, 2, h, 2, SAPIN).boite(-2, h, -2, -2, h, 2, SAPIN).boite(2, h, -2, 2, h, 2, SAPIN);
        b.boite(-3, 16, -3, 3, 16, 3, CHENE_NOIR).boite(-2, 17, -1, 2, 20, 3, SAPIN).boite(-1, 18, -1, 1, 19, -1, verre(4)).boite(-1, 18, 0, 1, 19, 0, LUEUR).boite(-3, 21, -2, 3, 21, 4, laine(k));
        for (int i = 0; i <= 13; i++) b.bloc(0, 20 + i * 2 / 3, -2 - i, POUTRE).bloc(0, 21 + i * 2 / 3, -2 - i, POUTRE);
        b.boite(0, 12, -15, 0, 27, -15, CLOTURE).boite(-1, 9, -16, 1, 11, -14, SAPIN).boite(-1, 10, -16, 1, 10, -14, laine(k)).boite(0, 17, 4, 0, 19, 7, CHENE_NOIR).boite(-1, 16, 6, 1, 18, 8, de(Material.IRON_BLOCK));
    }
}
