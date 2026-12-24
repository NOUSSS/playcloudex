package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.DecorsPont.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// La carte du Dé à coudre : des bains de marbre sur un piton au milieu de la mer. Le bassin au centre, une tribune
// à arcades sur trois côtés, et le plongeoir en face, une tour de charpente sur un pied de pierre. Rien ne doit
// dépasser au-dessus du bassin et de sa margelle : c'est là qu'on tombe.
final class DecorsBassin {
    static final int T = DeACoudre.TRIBUNE - SOL, P0 = DeACoudre.planche(0) - SOL, P = DeACoudre.planche(DeACoudre.ETAGES - 1) - SOL;   // planchers de la tribune, du premier étage du plongeoir et du dernier
    static final double G = DeACoudre.GRADIN, G2 = 14.6;
    static final B CLAIR = laine(0), VIF = laine(9), BOIS = de(Material.LOG, 1), RAMBARDE = de(Material.DARK_OAK_FENCE);

    static int teinte(int n) { return Combat.TEINTURES[Mode.par("deacoudre").teinte(n)].getWoolData(); }

    static void construire(Chantier c) {
        lagon(c, true);
        piton(c);
        parvis(c);
        bassin(c);
        tribune(c);
        plongeoir(new Bati(c, 0, SOL, -7, 1, 0, 0, -1));
        jardin(c);
        Statues.cotes(c, 70, SOL - 28, Personnages::scaphandrier, Personnages::heron);
    }

    // ---------- le piton ----------

    static double bord(Chantier c, int x, int z) { return 25 + c.bruit(x * .16, z * .16) * 4; }

    static void piton(Chantier c) {
        for (int x = -36; x <= 36; x++) for (int z = -36; z <= 36; z++) {
            double d = Math.hypot(x, z), r = bord(c, x, z);
            for (int h = 0; h >= MER_H - 1; h--) {
                double creux = Math.sin(Math.min(1, -h / 9.0) * Math.PI) * 3, l = r - creux + Math.max(0, -h - 9) * .9 + c.bruit(x * .3 + h * .25, z * .3 - h * .2) * 2.4 - 1.2;
                if (d > (h == 0 ? r : l)) continue;
                if (d < 15 && h > -DeACoudre.FOND - 2) continue;
                double n = c.bruit(x * .35, z * .35 + h * .5);
                c.bloc(x, SOL + h, z, h == 0 ? HERBE : h > -3 ? TERRE : h < -13 ? (n < .5 ? de(Material.MOSSY_COBBLESTONE) : PIERRE) : n < .4 ? DIORITE : n < .7 ? PIERRE : de(Material.STONE, 5));
            }
        }
    }

    // ---------- le bassin et son parvis ----------

    static void parvis(Chantier c) {
        for (int k = 1; k <= DeACoudre.FOND + 1; k++) c.disque(0, SOL - k, 0, 15.4, PIERRE);
        c.disque(0, SOL, 0, 15.4, (x, z, d) -> d > 14.6 ? QUARTZ_TAILLE : (Math.floorDiv(x + 60, 2) + Math.floorDiv(z + 60, 2)) % 2 == 0 ? MARBRE_GRIS : QUARTZ);
    }

    static void bassin(Chantier c) {
        double r = DeACoudre.RAYON_MAX;
        c.disque(0, SOL, 0, r + 2.1, (x, z, d) -> d > r + 1.1 ? TURQUOISE : CHENE_NOIR);
        c.disque(0, SOL - DeACoudre.FOND, 0, r + 1, (x, z, d) -> (x + z & 1) == 0 ? MER : TURQUOISE);
        for (int k = 0; k < DeACoudre.FOND; k++) { if (k > 0) c.anneau(0, SOL - k, 0, r + .01, r + 1.1, TURQUOISE); c.disque(0, SOL - k, 0, r, EAU); }
    }

    // ---------- la tribune ----------

    // Ouverte du côté du plongeoir.
    static boolean gradin(int x, int z) { double d = Math.hypot(x, z); return d >= G && d <= G2 && !(z < 0 && Math.abs(x) < 7); }

    static boolean bordDe(int x, int z) { for (int i = -1; i <= 1; i++) for (int k = -1; k <= 1; k++) if (!gradin(x + i, z + k)) return true; return false; }

    static void tribune(Chantier c) {
        for (int x = -15; x <= 15; x++) for (int z = -15; z <= 15; z++) {
            if (!gradin(x, z)) continue;
            double d = Math.hypot(x, z);
            boolean bord = bordDe(x, z), dedans = bord && d < G + 2;
            c.bloc(x, SOL + T, z, bord ? QUARTZ_TAILLE : (x + z & 1) == 0 ? SAPIN : PLANCHE);
            c.bloc(x, SOL + T - 1, z, bord ? QUARTZ : MARBRE_GRIS);
            if (bord) c.bloc(x, SOL + T + 1, z, dedans ? RAMBARDE : de(Material.COBBLE_WALL));
            // Le fond des arcades, éclairé.
            if (d > G + 2.4 && d < G + 3.6) c.boite(x, SOL + 1, z, x, SOL + T - 2, z, (x * 3 + z * 5 & 7) == 0 ? MER : TURQUOISE);
        }
        // Piles, arcs et colonnes, tous les dix-huit degrés ; la toile est tendue au-dessus du dernier rang.
        for (int k = 0; k < 20; k++) {
            double a = Math.toRadians(k * 18 - 90);
            int x = (int) Math.round(Math.cos(a) * (G + .5)), z = (int) Math.round(Math.sin(a) * (G + .5)), u = (int) Math.round(Math.cos(a) * (G2 - .7)), v = (int) Math.round(Math.sin(a) * (G2 - .7));
            if (gradin(x, z)) { c.boite(x, SOL + 1, z, x, SOL + T - 1, z, COLONNE); c.bloc(x, SOL + 1, z, QUARTZ_TAILLE); c.bloc(x, SOL + T - 1, z, OR); }
            if (!gradin(u, v)) continue;
            c.boite(u, SOL + 1, v, u, SOL + T + 7, v, COLONNE); c.bloc(u, SOL + T + 1, v, QUARTZ_TAILLE); c.bloc(u, SOL + T + 6, v, QUARTZ_TAILLE);
            c.bloc(u, SOL + T + 9, v, OR); c.bloc(u, SOL + T + 10, v, OR);
        }
        for (int x = -17; x <= 17; x++) for (int z = -17; z <= 17; z++) {
            double d = Math.hypot(x, z), t = Math.toDegrees(Math.atan2(z, x)) + 90;
            if (d < 12.4 || d > 16.6 || z < 0 && Math.abs(x) < 8) continue;
            int bande = Math.floorMod((int) Math.floor(t / 9), 2);
            c.bloc(x, SOL + T + (d < 13.4 ? 9 : d < 15.4 ? 8 : 7), z, bande == 0 ? CLAIR : VIF);
            if (d > 15.7 && bande == 0) c.bloc(x, SOL + T + 6, z, VIF);
        }
        // Les bouts de la tribune : une tourelle de chaque côté du plongeoir.
        for (int q = -1; q <= 1; q += 2) {
            Bati b = new Bati(c, q * 10, SOL, -11, 1, 0, 0, -1);
            b.tour(0, 0, 3.4, 0, T + 9, (h, a) -> { double t = a / Math.PI * 2; return h == T || h == T + 9 || h == 0 ? QUARTZ_TAILLE : Math.abs(t - Math.round(t)) < .3 && (h > T + 2 && h < T + 7 || h > 1 && h < 4) ? verre(9) : QUARTZ; });
            b.disque(0, T + 10, 0, 2, 4.3, DALLE).disque(0, T, 0, 0, 2.6, MER).disque(0, T + 6, 0, 0, 1.2, MER).dome(0, 0, T + 10, 3.4, TURQUOISE, OR, MER, OR);
        }
    }

    // ---------- le plongeoir : u de côté, v vers l'arrière, v = 0 au pied, côté bassin ----------

    static void plongeoir(Bati b) {
        int f = 9;   // profondeur de la tour
        // Le pied de pierre, percé d'une niche d'où coule une fontaine.
        b.boite(-4, 0, 1, 4, 7, f, QUARTZ).boite(-4, 1, 1, 4, 1, 1, QUARTZ_TAILLE).corniche(-4, 1, 4, f, 7, MARBRE, true);
        for (int q = -1; q <= 1; q += 2) for (int v = 1; v <= f; v += f - 1) b.boite(q * 4, 0, v, q * 4, 7, v, COLONNE);
        b.boite(-2, 1, 1, 2, 5, 2, AIR).arc(-2, 2, 3, 6, 1, 1, QUARTZ, MARBRE).boite(-2, 1, 3, 2, 5, 3, TURQUOISE);
        b.boite(-1, 1, 2, 1, 4, 2, EAU).boite(-1, 5, 2, 1, 5, 2, MER).boite(-2, 1, 1, 2, 1, 1, QUARTZ_TAILLE);
        for (int q = -1; q <= 1; q += 2) for (int v = 4; v <= 6; v += 2) b.boite(q * 4, 3, v, q * 4, 5, v, verre(9)).boite(q * 3, 3, v, q * 3, 5, v, MER);
        // La charpente : quatre poteaux, des planchers, des croix de Saint-André.
        for (int q = -1; q <= 1; q += 2) for (int v = 2; v <= f - 1; v += f - 3) b.boite(q * 3, 8, v, q * 3, P - 1, v, BOIS);
        for (int h = 8; h < P0 - 1; h += 5) {
            b.boite(-3, h, 2, 3, h, 2, CHENE_NOIR).boite(-3, h, f - 1, 3, h, f - 1, CHENE_NOIR).boite(-3, h, 2, -3, h, f - 1, CHENE_NOIR).boite(3, h, 2, 3, h, f - 1, CHENE_NOIR);
            for (int i = 1; i < 5 && h + i < P0 - 1; i++) {
                b.bloc(-3 + i, h + i, 2, SAPIN).bloc(3 - i, h + i, 2, SAPIN);
                for (int q = -1; q <= 1; q += 2) b.bloc(q * 3, h + i, 2 + i, SAPIN).bloc(q * 3, h + i, f - 1 - i, SAPIN);
            }
            b.boite(-2, h, 5, 2, h, 5, CHENE_NOIR).bloc(0, h, 5, LUEUR);
        }
        // Une grande toile pendue de chaque côté, aux dix couleurs des joueurs.
        for (int q = -1; q <= 1; q += 2) for (int k = 0; k < 10; k++) b.boite(q * 4, P0 - 3 - k, 3, q * 4, P0 - 3 - k, f - 2, laine(teinte(k)));
        // L'échelle, à l'arrière.
        b.boite(0, 8, f - 1, 0, P - 1, f - 1, BOIS);
        for (int h = 1; h < P; h++) b.bloc(0, h, h < 8 ? f + 1 : f, de(Material.LADDER, 2));
        // Un plancher par étage, avec ses garde-corps. Seule la planche du premier est sortie (DeACoudre.monter).
        for (int e = 0; e < DeACoudre.ETAGES; e++) {
            int p = DeACoudre.planche(e) - SOL;
            b.boite(-4, p, 0, 4, p, f, SAPIN).boite(-4, p, 0, -4, p, f, CHENE_NOIR).boite(4, p, 0, 4, p, f, CHENE_NOIR).boite(-4, p, 0, 4, p, 0, CHENE_NOIR).boite(-4, p, f, 4, p, f, CHENE_NOIR);
            for (int q = -1; q <= 1; q += 2) b.boite(q * 4, p + 1, 0, q * 4, p + 1, f, RAMBARDE).boite(q * 4, p + 1, 0, q * 2, p + 1, 0, RAMBARDE);
            b.boite(-4, p + 1, f, 4, p + 1, f, RAMBARDE).boite(-1, p, 0, 1, p, 0, PLANCHE);
            b.marches(-1, 1, 1, 1, p - 1, Material.DARK_OAK_STAIRS, Bati.DEVANT, true).marches(-1, 0, 1, 0, p - 1, Material.DARK_OAK_STAIRS, Bati.DEVANT, true);
            if (p == P) continue;
            // Entre deux planchers, des croix sur les côtés seulement : devant et au milieu, on prend son élan.
            for (int q = -1; q <= 1; q += 2) {
                b.boite(q * 3, p + 5, 2, q * 3, p + 5, f - 1, CHENE_NOIR);
                for (int h = p; h <= p + 5; h += 5) for (int i = 1; i < 5; i++) b.bloc(q * 3, h + i, 2 + i, SAPIN).bloc(q * 3, h + i, f - 1 - i, SAPIN);
                for (int v = 3; v <= f - 2; v++) for (int k = 7; k < 10; k++) b.bloc(q * 4, p + k, v, v % 2 == 0 ? CLAIR : VIF);
            }
            b.bloc(0, p + 9, 5, LUEUR);
        }
        // La planche, au-dessus du bord du bassin.
        b.boite(-1, P0, -1, 1, P0, -2, PLANCHE).boite(-1, P0, -3, 1, P0, -3, laine(14));
        // Le toit, sur le fond de la plateforme seulement : on prend son élan à ciel ouvert.
        for (int q = -1; q <= 1; q += 2) for (int v = 4; v <= f; v += f - 4) b.boite(q * 4, P + 1, v, q * 4, P + 5, v, BOIS);
        for (int i = 0; i < 5; i++) for (int u = -5 + i; u <= 5 - i; u++) for (int v = 3 + i; v <= f + 1 - i; v++) if (i == 4 || u == -5 + i || u == 5 - i || v == 3 + i || v == f + 1 - i) b.bloc(u, P + 6 + i, v, Math.floorMod(Math.abs(u), 2) == 0 ? CLAIR : VIF);
        b.boite(0, P + 10, 6, 0, P + 13, 6, BOIS).bloc(0, P + 14, 6, OR);
        for (int i = 1; i <= 5; i++) for (int k = 0; k < 2; k++) b.bloc(i, P + 13 - k - (i > 3 ? 1 : 0), 6, laine((i + k) % 2 == 0 ? 0 : 9));
        b.boite(0, P + 5, 6, 0, P + 9, 6, RAMBARDE).bloc(0, P + 5, 6, LUEUR);
    }

    // ---------- autour ----------

    static void jardin(Chantier c) {
        // Les cabines de bain, une par couleur, derrière la tribune.
        for (int k = 0; k < 10; k++) {
            double a = Math.toRadians(90 + (k - 4.5) * 23);
            int x = (int) Math.round(Math.cos(a) * 20), z = (int) Math.round(Math.sin(a) * 20);
            boolean cote = Math.abs(x) > Math.abs(z);
            cabine(Bati.face(c, x, SOL + 1, z, cote ? -Integer.signum(x) : 0, cote ? 0 : -Integer.signum(z)), teinte(k));
        }
        // L'allée derrière le plongeoir, bordée de cyprès, et des palmiers au bord de la falaise.
        for (int z = -23; z <= -16; z++) for (int x = -2; x <= 2; x++) c.bloc(x, SOL, z, Math.abs(x) == 2 ? QUARTZ_TAILLE : (x + z & 1) == 0 ? MARBRE_GRIS : QUARTZ);
        for (int q = -1; q <= 1; q += 2) for (int z = -22; z <= -18; z += 4) new Bati(c, q * 5, SOL + 1, z, 1, 0, 0, 1).cypres(0, 0, 0, 9);
        for (int k = 0; k < 11; k++) {
            double a = k * Math.PI / 5.5 + .2; int x = (int) Math.round(Math.cos(a) * 23.5), z = (int) Math.round(Math.sin(a) * 23.5);
            if (c.vide(x, SOL + 1, z) && c.id(x, SOL, z) == Material.GRASS.getId() && !(z < 0 && Math.abs(x) < 8)) c.palmier(x, SOL + 1, z, 7 + k % 3 * 2, a);
        }
        for (int k = 0; k < 160; k++) {
            int x = c.hasard.nextInt(53) - 26, z = c.hasard.nextInt(53) - 26;
            if (c.vide(x, SOL + 1, z) && c.id(x, SOL, z) == Material.GRASS.getId()) c.bloc(x, SOL + 1, z, k % 3 == 0 ? de(Material.RED_ROSE, k % 9) : de(Material.LONG_GRASS, 1));
        }
        // Le trop-plein du bassin tombe dans la mer.
        for (int[] s : new int[][] { { 1, 0 }, { -1, 0 }, { 0, 1 } }) for (int w = -1; w <= 1; w++) {
            int r = 0; for (int i = 16; i < 34; i++) if (!c.vide(s[0] * i + s[1] * w, SOL, s[1] * i + s[0] * w)) r = i;
            for (int i = 16; i <= r; i++) { int x = s[0] * i + s[1] * w, z = s[1] * i + s[0] * w; for (int h = 1; h < 14; h++) if (h < 5) c.bloc(x, SOL + h, z, AIR); c.bloc(x, SOL, z, w == 0 ? EAU : QUARTZ_TAILLE); }
            if (w == 0) for (int h = 0; h >= MER_H; h--) c.bloc(s[0] * (r + 1), SOL + h, s[1] * (r + 1), EAU);
        }
        barque(c, 30, SOL + MER_H, 34); barque(c, -36, SOL + MER_H, -30);
    }

    // Trois blocs de large, rayée, un toit pointu.
    static void cabine(Bati b, int teinte) {
        for (int u = -1; u <= 1; u++) for (int v = 0; v <= 2; v++) for (int h = 0; h < 4; h++) if (u != 0 || v != 1) b.bloc(u, h, v, u == 0 ? laine(0) : laine(teinte));
        b.boite(0, 0, 0, 0, 2, 0, CHENE_NOIR).boite(-1, -1, 0, 1, -1, 2, SAPIN);
        b.marches(-1, 0, -1, 2, 4, Material.QUARTZ_STAIRS, Bati.DROITE, false).marches(1, 0, 1, 2, 4, Material.QUARTZ_STAIRS, Bati.GAUCHE, false).boite(0, 4, 0, 0, 4, 2, laine(0)).boite(0, 5, 0, 0, 5, 2, DALLE);
    }
}
