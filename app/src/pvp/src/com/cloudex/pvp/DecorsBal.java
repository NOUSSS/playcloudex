package com.cloudex.pvp;

import static com.cloudex.pvp.Bati.*;
import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Material;

// La carte du Pixel Party : une piste de danse au-dessus de la mer, la nuit. Une galerie en fait le tour, avec la scène,
// la taverne et deux murs de lumière ; une boule à facettes pend au milieu. Le sol lui-même est posé par PixelParty.
final class DecorsBal {
    static final int G = PixelParty.GALERIE, F = 40, MER_Y = SOL - 13;    // la galerie va de G à F
    static final int[] ARC = { 14, 1, 4, 5, 13, 9, 3, 11, 10, 2, 6 };      // les couleurs de l'arc-en-ciel, en laine ou en verre
    static final B NUIT = laine(15), FONCE = de(Material.STAINED_CLAY, 15), INVISIBLE = de(Material.BARRIER), GRILLE = de(Material.IRON_FENCE), TRONC = de(Material.LOG_2, 1), BLANC = laine(0), DALLE = de(Material.STEP, 7);

    // Les quatre écrans : rangées de laine, noires sauf quand une couleur est annoncée.
    private static final int ECRAN_L = 5, ECRAN_BAS = 6, ECRAN_HAUT = 10;

    private static Bati[] cotes(Chantier c) { return new Bati[] { new Bati(c, 0, SOL, 0, 1, 0, 0, 1), new Bati(c, 0, SOL, 0, 0, 1, -1, 0), new Bati(c, 0, SOL, 0, -1, 0, 0, -1), new Bati(c, 0, SOL, 0, 0, -1, 1, 0) }; }

    static List<int[]> ecrans() {
        List<int[]> l = new ArrayList<>();
        for (Bati b : cotes(null)) for (int u = -ECRAN_L; u <= ECRAN_L; u++) for (int h = ECRAN_BAS; h <= ECRAN_HAUT; h++) l.add(new int[] { b.wx(u, F - 3), SOL + h, b.wz(u, F - 3) });
        return l;
    }

    static void construire(Chantier c) {
        mer(c);
        Bati[] q = cotes(c);
        for (Bati b : q) galerie(b);
        for (Bati b : q) coin(b);
        for (Bati b : q) ecran(b);
        scene(q[0]);
        lumieres(q[1]); lumieres(q[3]);
        taverne(q[2]);
        boule(c);
        loin(c);
        // Les tronçons du sol existent, vides, avant le calcul de la lumière : la partie y écrit sans la refaire.
        int n = PixelParty.COTE_MAX / 2;
        c.boite(-n, SOL, -n, n, SOL, n, PIERRE); c.boite(-n, SOL, -n, n, SOL, n, AIR);
    }

    // Sombre sous la piste, pour que ce qui reste du sol se détache ; quelques lueurs au fond.
    private static void mer(Chantier c) {
        c.disque(0, MER_Y - 3, 0, 90, (x, z, d) -> c.alea(x, z) < .012 && d < 80 ? MER : c.bruit(x * .1, z * .1) < .5 ? de(Material.PRISMARINE, 2) : NUIT);
        for (int y = MER_Y - 2; y <= MER_Y; y++) c.disque(0, y, 0, 90, EAU);
    }

    // ---------- la galerie ----------

    private static void galerie(Bati b) {
        for (int v = G; v <= F; v++) for (int u = -v; u <= v; u++) {
            b.bloc(u, 0, v, v == G || v == F ? QUARTZ : v == G + 1 ? OR : (u + 200) % 6 == 0 ? CHENE_NOIR : v % 2 == 0 ? SAPIN : CHENE_NOIR);
            b.bloc(u, -1, v, v == G ? QUARTZ_TAILLE : CHENE_NOIR);
        }
        // Le bandeau qui regarde la piste : un verre de chaque couleur, éclairé par derrière.
        for (int u = -G; u <= G; u++) {
            boolean montant = u % 4 == 0;
            for (int h = -4; h <= -2; h++) { b.bloc(u, h, G, montant ? QUARTZ : verre(ARC[Math.floorMod(Math.floorDiv(u, 4), ARC.length)])); b.bloc(u, h, G + 1, montant ? QUARTZ : h == -3 ? MER : BLANC); }
            b.marche(u, -5, G, Material.QUARTZ_STAIRS, FOND, true);
            // La balustrade, et le mur invisible : de la piste, on n'y monte pas.
            b.bloc(u, 1, G, montant ? QUARTZ : u % 4 == 2 || u % 4 == -2 ? de(Material.QUARTZ_BLOCK, 2) : AIR).bloc(u, 2, G, montant ? QUARTZ_TAILLE : DALLE);
            if (u % 12 == 0) b.bloc(u, 3, G, LUEUR).bloc(u, 4, G, DALLE);
            for (int h = 1; h <= 26; h++) if (b.vide(u, h, G)) b.bloc(u, h, G, INVISIBLE);
        }
        // Les pieds, en arcades jusqu'à la mer.
        for (int u = -F; u <= F; u += 16) for (int h = -16; h <= -2; h++) b.boite(u - 1, h, F - 6, u + 1, h, F - 4, h == -9 ? OR : c(b, u, h) ? BRIQUE : de(Material.SMOOTH_BRICK, 1));
        for (int u = -F; u < F; u += 16) b.arc(u + 2, u + 14, -9, -2, F - 6, F - 4, BRIQUE, Material.SMOOTH_STAIRS);
        for (int u = -F; u <= F; u++) { b.marche(u, -2, F, Material.DARK_OAK_STAIRS, DEVANT, true); if (Math.abs(u) < F) b.bloc(u, 1, F, de(Material.DARK_OAK_FENCE)); }
    }

    private static boolean c(Bati b, int u, int h) { return b.c.alea(b.wx(u, F) + h, b.wz(u, F)) > .3; }

    // Un mât à chaque coin : hune, voiles rayées et projecteur tourné vers la piste.
    private static void coin(Bati b) {
        int m = 34;
        Bati a = b.a(m, 0, m);
        a.boite(-3, 1, -3, 3, 1, 3, QUARTZ).boite(-2, 2, -2, 2, 2, 2, QUARTZ_TAILLE);
        for (int h = 2; h <= 34; h++) a.bloc(0, h, 0, de(Material.LOG, 1)).bloc(h < 24 ? 1 : 0, h, 0, de(Material.LOG, 1)).bloc(0, h, h < 24 ? 1 : 0, de(Material.LOG, 1));
        a.disque(0, 24, 0, 0, 3.4, SAPIN).disque(0, 25, 0, 2.6, 3.4, de(Material.SPRUCE_FENCE)).disque(0, 23, 0, 0, 2, CHENE_NOIR);
        // La voile, en biais, gonflée vers l'extérieur.
        for (int i = -7; i <= 7; i++) for (int h = 11; h <= 21; h++) {
            int creux = (int) Math.round(Math.sin((h - 11) / 10.0 * Math.PI) * 2.4 * (1 - i * i / 80.0));
            for (int k = 0; k < 2; k++) a.bloc(i + 1 + creux + k, h, -i + 1 + creux, laine(Math.floorMod(i + 7, 5) < 2 ? 10 : 0));
        }
        for (int i = -8; i <= 8; i++) for (int k = 0; k < 2; k++) { a.bloc(i + 1 + k, 22, -i + 1, TRONC); a.bloc(i + 1 + k, 10, -i + 1, TRONC); }
        // Projecteur, sur la hune.
        a.boite(-3, 26, -3, -2, 28, -2, FONCE).bloc(-4, 27, -3, MER).bloc(-3, 27, -4, MER).bloc(-4, 27, -4, MER).bloc(-4, 26, -3, FONCE).bloc(-3, 26, -4, FONCE).bloc(-4, 28, -3, FONCE).bloc(-3, 28, -4, FONCE);
        for (int k = 1; k <= 6; k++) for (int h = 0; h < 3; h++) a.bloc(k, 33 - h + (k % 4 < 2 ? 0 : -1), 0, h == 1 ? BLANC : laine(14));
        // Au pied : tonneaux et lanternes.
        Port.tonneaux(b.c, b.wx(m - 1, F - 11), SOL + 1, b.wz(m - 1, F - 11), 4);
    }

    // Un cadre doré autour de l'écran, porté par deux piliers.
    private static void ecran(Bati b) {
        int v = F - 3, l = ECRAN_L;
        b.boite(-l - 2, ECRAN_BAS - 2, v + 1, l + 2, ECRAN_HAUT + 2, v + 1, FONCE);
        b.boite(-l - 1, ECRAN_BAS - 1, v, l + 1, ECRAN_HAUT + 1, v, OR);
        b.boite(-l, ECRAN_BAS, v, l, ECRAN_HAUT, v, NUIT);
        for (int s = -1; s <= 1; s += 2) b.boite(s * (l + 2), 1, v, s * (l + 2), ECRAN_HAUT + 2, v, QUARTZ).bloc(s * (l + 2), ECRAN_HAUT + 3, v, LUEUR);
    }

    // ---------- la scène ----------

    private static final String[][] LETTRES = {
        { "PIXEL", "####.#####.#...#.#####.#....", "#..#...#...#...#.#.....#....", "#..#...#....#.#..#.....#....", "####...#.....#...####..#....", "#......#....#.#..#.....#....", "#......#...#...#.#.....#....", "#....#####.#...#.#####.#####" },
        { "PARTY", "####..###..####..#####.#...#", "#..#.#...#.#...#...#...#...#", "#..#.#...#.#...#...#....#.#.", "####.#####.####....#.....#..", "#....#...#.#.#.....#.....#..", "#....#...#.#..#....#.....#..", "#....#...#.#...#...#.....#.." } };

    private static void scene(Bati b) {
        int v0 = 32;
        b.boite(-15, 1, v0, 15, 1, F, NUIT).boite(-15, 2, v0 + 1, 15, 2, F, CHENE_NOIR);
        for (int u = -15; u <= 15; u++) b.bloc(u, 1, v0, u % 2 == 0 ? verre(ARC[Math.floorMod(u / 2, ARC.length)]) : QUARTZ).bloc(u, 1, v0 + 1, u % 2 == 0 ? MER : QUARTZ).marche(u, 2, v0, Material.QUARTZ_STAIRS, FOND, false);
        // La table de mixage : deux platines et une rangée de lampes.
        b.boite(-4, 3, v0 + 2, 4, 3, v0 + 2, QUARTZ_TAILLE).boite(-5, 3, v0 + 2, -5, 3, v0 + 3, QUARTZ).boite(5, 3, v0 + 2, 5, 3, v0 + 3, QUARTZ);
        for (int u = -4; u <= 4; u++) b.bloc(u, 4, v0 + 2, Math.abs(u) == 3 ? de(Material.JUKEBOX) : Math.abs(u) < 2 ? de(Material.CARPET, ARC[u + 5]) : DALLE);
        // Les enceintes, par trois.
        for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 3; k++) enceinte(b.a(s * 11, 3 + k * 5, v0 + 3), 3);
        // L'enseigne au-dessus de l'écran, lettres blanches sur l'arc-en-ciel.
        int v = F - 1, bas = 15;
        for (int r = 0; r < 2; r++) {
            int y0 = bas + (1 - r) * 10, demi = 16;
            b.boite(-demi, y0, v + 1, demi, y0 + 10, v + 1, FONCE);
            for (int u = -demi; u <= demi; u++) for (int h = 0; h <= 10; h++) {
                boolean bord = Math.abs(u) == demi || h == 0 || h == 10;
                b.bloc(u, y0 + h, v, bord ? QUARTZ : laine(ARC[Math.floorMod((u + demi + h) / 4 + r * 3, ARC.length)]));
            }
            for (int l = 0; l < 7; l++) for (int k = 0; k < 28; k++) if (LETTRES[r][l + 1].charAt(k) == '#') b.bloc(14 - k, y0 + 8 - l, v - 1,   // vu de la piste, u va vers la gauche
                k % 9 == 4 && l == 3 ? LUEUR : BLANC);
        }
        for (int s = -1; s <= 1; s += 2) { b.boite(s * 14, 1, v, s * 14, bas, v + 1, QUARTZ); for (int k = 0; k < 4; k++) b.bloc(s * 17, bas + 1 + k * 6, v, LUEUR); }
        // Un crâne au sommet.
        String[] crane = { "..#######..", ".#########.", "###########", "#...###...#", "#...###...#", "##.##.##.##", ".#########.", "..#.#.#.#..", "..#######.." };
        for (int l = 0; l < crane.length; l++) for (int k = 0; k < 11; k++) if (crane[l].charAt(k) == '#') b.boite(k - 5, bas + 29 - l, v, k - 5, bas + 29 - l, v + 1, BLANC); else if (l > 1 && l < 8 && k > 0 && k < 10) b.bloc(k - 5, bas + 29 - l, v + 1, l < 5 ? LUEUR : NUIT);
    }

    private static void enceinte(Bati b, int r) {
        b.boite(-r, 0, 0, r, 4, 3, FONCE).boite(-r + 1, 4, 0, r - 1, 4, 0, GRILLE);
        for (int u = -2; u <= 2; u++) for (int h = 0; h <= 3; h++) { double d = Math.hypot(u, h - 1.5); if (d < 2.4) b.bloc(u, h, 0, d < 1 ? de(Material.COAL_BLOCK) : laine(7)); }
    }

    // ---------- les murs de lumière ----------

    // Des barres comme sur une chaîne stéréo, de toutes les couleurs, éclairées du dedans.
    private static void lumieres(Bati b) {
        for (int k = -9; k <= 9; k++) {
            int u = k * 3, haut = 9 + (int) Math.round(5 * Math.sin(k * .9) + 4 * Math.cos(k * .37) + Math.abs(k) * .7), t = ARC[Math.floorMod(k + 9, ARC.length)];
            if (Math.abs(k) <= 2) haut = Math.max(haut, 15 + (2 - Math.abs(k)) * 2);
            for (int h = 1; h <= haut; h++) { b.boite(u, h, F - 1, u + 1, h, F - 1, verre(t)); b.boite(u, h, F, u + 1, h, F, h % 3 == 0 ? MER : laine(t)); }
            b.boite(u, haut + 1, F - 1, u + 1, haut + 1, F, QUARTZ);
        }
        // Des banquettes face à la piste, et une table sur deux.
        for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 3; k++) {
            int u = s * (10 + k * 7);
            for (int i = -2; i <= 2; i++) b.marche(u + i, 1, F - 5, Material.DARK_OAK_STAIRS, FOND, false);
            b.bloc(u - 3, 1, F - 5, laine(ARC[k * 2 + (s > 0 ? 5 : 0)])).bloc(u + 3, 1, F - 5, laine(ARC[k * 2 + (s > 0 ? 5 : 0)]));
            b.bloc(u, 1, F - 8, de(Material.DARK_OAK_FENCE)).bloc(u, 2, F - 8, de(Material.CARPET, ARC[k * 2 + (s > 0 ? 5 : 0)]));
        }
    }

    // ---------- la taverne ----------

    private static void taverne(Bati b) {
        // Le comptoir, de chaque côté de l'écran, sous une toile rayée.
        for (int s = -1; s <= 1; s += 2) {
            Bati t = b.a(s * 18, 0, 0);
            t.boite(-7, 1, F - 6, 7, 1, F - 6, CHENE_NOIR).boite(-7, 2, F - 6, 7, 2, F - 6, de(Material.WOOD_STEP, 1));
            t.boite(-7, 1, F - 1, 7, 6, F - 1, SAPIN);
            for (int u = -6; u <= 6; u++) for (int h = 2; h <= 5; h++) t.bloc(u, h, F - 2, h % 2 == 0 ? de(Material.BOOKSHELF) : u % 2 == 0 ? de(Material.STAINED_GLASS_PANE, ARC[Math.floorMod(u + h, ARC.length)]) : de(Material.STEP, 7));
            for (int e = -1; e <= 1; e += 2) t.boite(e * 8, 1, F - 6, e * 8, 7, F - 6, de(Material.LOG, 1)).boite(e * 8, 1, F - 1, e * 8, 8, F - 1, de(Material.LOG, 1));
            for (int u = -9; u <= 9; u++) for (int k = 0; k < 7; k++) t.bloc(u, 7 + k / 3, F - 7 + k, laine(Math.floorMod(u, 4) < 2 ? 14 : 0));
            for (int u = -6; u <= 6; u += 4) t.bloc(u, 1, F - 8, de(Material.SPRUCE_FENCE)).bloc(u, 2, F - 8, de(Material.CARPET, 12)).bloc(u, 6, F - 5, LUEUR);
        }
        Port.tonneaux(b.c, b.wx(-28, F - 4), SOL + 1, b.wz(-28, F - 4), 6);
        Port.caisses(b.c, b.wx(28, F - 4), SOL + 1, b.wz(28, F - 4));
    }

    // ---------- au-dessus de la piste ----------

    // La boule à facettes, pendue à quatre guirlandes tendues entre les mâts.
    private static void boule(Chantier c) {
        int y = SOL + 28, r = 5;
        for (int x = -r; x <= r; x++) for (int h = -r; h <= r; h++) for (int z = -r; z <= r; z++) {
            double d = Math.sqrt(x * x + h * h + z * z);
            if (d > r + .3 || d < r - 1) continue;
            int f = Math.floorMod(x + h * 2 + z * 3, 5);
            c.bloc(x, y + h, z, f == 0 ? MER : f == 1 ? de(Material.DIAMOND_BLOCK) : f == 2 ? QUARTZ : f == 3 ? de(Material.IRON_BLOCK) : laine(3));
        }
        for (int h = r + 1; h <= r + 3; h++) c.bloc(0, y + h, 0, GRILLE);
        int haut = y + r + 4;
        for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2) for (int i = 0; i <= 34; i++) {
            double t = i / 34.0; int h = haut - (int) Math.round(Math.sin(t * Math.PI) * 5 + t * 2);
            c.bloc(sx * i, h, sz * i, TRONC); if (i < 34) c.bloc(sx * (i + 1), h, sz * i, TRONC);
            if (i > 0 && i % 4 == 0) { c.bloc(sx * i, h - 1, sz * i, verre(ARC[i / 4 % ARC.length])); c.bloc(sx * i, h - 2, sz * i, LUEUR); }
        }
    }

    // ---------- au loin ----------

    private static void loin(Chantier c) {
        Statues.dresser(c, Personnages::ara, -68, MER_Y - 14, 0, 1, 0);
        Statues.dresser(c, Personnages::crabe, 68, MER_Y - 14, 0, -1, 0);
        Lobby.galion(c, 4, MER_Y, -66);
        for (int k = 0; k < 7; k++) {
            double a = Math.PI * (.2 + k * .1), r = 70 + k % 3 * 6;
            pointe(c, (int) Math.round(Math.cos(a) * r), MER_Y - 2, (int) Math.round(Math.sin(a) * r), 14 + k % 4 * 7, PIERRE, de(Material.STONE, 5));
        }
        for (int s = -1; s <= 1; s += 2) barque(c, s * 56, MER_Y + 1, s * -52);
    }
}
