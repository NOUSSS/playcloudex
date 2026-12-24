package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.DyeColor;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.block.banner.Pattern;
import org.bukkit.block.banner.PatternType;

// Le lobby : une île-port. On arrive sur la place, face au galion à quai ; le village et l'îlot du crâne
// sont derrière, l'épave et le phare à droite (le parkour), deux géants gardent la passe.
final class Lobby {
    static final int RAYON = 100;
    static final int X = 0, Z = 0;
    static final double Y = Chantier.SOL + 1;
    static final float YAW = 0;

    // Victoires, ELO, parkour : devant leur panneau.
    static final int[][] PANNEAUX = { { 12, 12 }, { -12, 12 }, { -17, 19 } };

    // Leur hauteur : celui de l'ELO a une ligne par mode. Plus haut et non plus large : il cacherait l'arche du parkour.
    static final int[] HAUTS = { 4, 7, 4 };

    // Celui de l'ELO est loin du bois : le texte se tourne vers le joueur, et vu de biais ses longues lignes y entreraient.
    static Location classement(int n) { return new Location(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class).monde, PANNEAUX[n][0] + .5, Y + HAUTS[n] - (n == 1 ? .8 : .9), PANNEAUX[n][1] - (n == 1 ? 1.8 : .4)); }

    // Au-dessus de l'arche du parkour.
    static Location enseigne() { return new Location(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class).monde, -10, Y + 10.2, 19.5); }

    static final int MER_Y = SOL - 3;

    // Trop loin au large, ou tombé : on ramène sur la place.
    static boolean dehors(Location l) { return Math.hypot(l.getX() - X, l.getZ() - Z) > RAYON - 10 || l.getY() < MER_Y - 8; }

    static void construire(Chantier c) {
        mer(c);
        ile(c);
        place(c);
        quai(c);
        galion(c, 0, MER_Y, 55);
        pont(c, 0, MER_Y, 55);
        phare(c, Parcours.PHARE_X, Parcours.PHARE_Z);
        village(c);
        marche(c);
        barque(c, 15, MER_Y + 1, 42); barque(c, -15, MER_Y + 1, 43); barque(c, 41, MER_Y + 1, 20);
        large(c);
        plages(c);
        Statues.cotes(c, 66, MER_Y - 8, Personnages::scaphandrier, Personnages::corail);
        Port.epave(c, -51, -37, -12);
        for (int[] t : new int[][] { { -55, -7, 13 }, { -47, -21, 15 }, { -36, -14, 10 } }) Port.tentacule(c, t[0], t[1], -45, -12, t[2], 1.7);
        entreeParkour(c);
        plantes(c);
        Parcours.PORT.construire(c);
    }

    // Une fois la lumière posée : ce qui demande l'API (motifs des bannières).
    static void finir(org.bukkit.World w) {
        for (int[] b : BANNIERES) {
            org.bukkit.block.Banner n = (org.bukkit.block.Banner) w.getBlockAt(b[0], b[1], b[2]).getState();
            boolean crane = b[3] == 1;
            n.setBaseColor(crane ? DyeColor.BLACK : DyeColor.BLUE);
            n.setPatterns(crane ? List.of(new Pattern(DyeColor.WHITE, PatternType.SKULL), new Pattern(DyeColor.WHITE, PatternType.BORDER))
                : List.of(new Pattern(DyeColor.YELLOW, PatternType.RHOMBUS_MIDDLE), new Pattern(DyeColor.BLUE, PatternType.CIRCLE_MIDDLE), new Pattern(DyeColor.YELLOW, PatternType.BORDER)));
            n.update(true, false);
        }
    }

    private static final List<int[]> BANNIERES = new ArrayList<>();

    // Contre le bloc situé à l'opposé de (dx, dz).
    private static void banniere(Chantier c, int x, int y, int z, int dx, int dz, boolean crane) {
        c.bloc(x, y, z, Material.WALL_BANNER, dz < 0 ? 2 : dz > 0 ? 3 : dx < 0 ? 4 : 5);
        BANNIERES.add(new int[] { x, y, z, crane ? 1 : 0 });
    }

    private static void mer(Chantier c) {
        c.disque(0, MER_Y - 3, 0, RAYON - 3, (x, z, d) -> c.palette(x, z, .12, SABLE, SABLE, de(Material.GRAVEL), SABLE));
        for (int y = MER_Y - 2; y <= MER_Y; y++) c.disque(0, y, 0, RAYON - 3, EAU);
        // Des coraux sous la surface.
        for (int k = 0; k < 60; k++) {
            double a = k * 2.4, r = 40 + k * 7 % 34; int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
            B b = new B[] { laine(6), argile(1), laine(2), PRISMARINE, laine(4) }[k % 5];
            c.boule(x, MER_Y - 3, z, 1.6 + k % 3 * .5, 1.4 + k % 2, 1.6, b, .4);
        }
    }

    // Plage en pente, herbe, allées.
    private static void ile(Chantier c) {
        c.disque(0, SOL, 0, 46, (x, z, d) -> {
            double r = 32 + c.relief(x * .06, z * .06) * 12 - 5, bord = r - d;
            if (bord < -6) return null;
            int haut = bord > 3 ? SOL : bord > 0 ? SOL - 1 : bord > -3 ? SOL - 2 : SOL - 3;
            for (int y = MER_Y - 3; y <= haut; y++) c.bloc(x, y, z, bord > 5 ? (y == haut ? HERBE : TERRE) : y == haut && c.alea(x, z) < .04 ? GRES_LISSE : SABLE);
            return null;
        });
        for (int k = 14; k <= 33; k++) for (int i = -2; i <= 2; i++) { allee(c, i, -k, i); if (k <= 30) allee(c, i, k, i); if (k < 27) { allee(c, k, i, i); allee(c, -k, i, i); } }
        // De la place au départ du parkour.
        for (int x = -19; x < -2; x++) for (int i = -1; i <= 1; i++) allee(c, x, 17 + i, i * 2);
        for (int x = -12; x < -8; x++) for (int z = 18; z < 21; z++) allee(c, x, z, 0);
    }

    private static void allee(Chantier c, int x, int z, int i) {
        if (c.id(x, SOL, z) != Material.GRASS.getId() && c.id(x, SOL, z) != Material.SAND.getId()) return;
        if (Math.abs(i) == 2 && c.alea(x, z) < .45) return;
        c.bloc(x, SOL, z, c.palette(x, z, .5, de(Material.GRAVEL), PAVE, de(Material.STONE, 5), de(Material.GRAVEL), TERRE_SECHE));
    }

    // La place : une rose des vents, une bordure bleue et blanche, une haie basse entre les quatre entrées.
    private static void place(Chantier c) {
        c.disque(0, SOL, 0, 15, (x, z, d) -> d > 14 ? BRIQUE : d > 13 ? (Math.floorMod((int) Math.round(Math.atan2(z, x) * 20 / Math.PI), 2) == 0 ? laine(11) : QUARTZ)
            : d < 7.6 && rose(x, z) ? (Math.abs(x) == Math.abs(z) ? OR : laine(11)) : d > 8 && d < 9 ? BRIQUE : c.palette(x, z, .3, Port.ANDESITE, de(Material.STONE, 5), Port.ANDESITE, BRIQUE));
        for (int x = -16; x <= 16; x++) for (int z = -16; z <= 16; z++) {
            double d = Math.hypot(x, z);
            if (d <= 14.4 || d > 16.2 || Math.abs(x) < 4 || Math.abs(z) < 4) continue;
            c.bloc(x, SOL, z, TERRE); c.bloc(x, SOL + 1, z, d < 15.3 ? Port.FEUILLES : de(Material.RED_ROSE, Math.floorMod(x * 3 + z, 9)));
            if (d >= 15.3) c.bloc(x, SOL, z, HERBE);
        }
        Port.fontaine(c, 0, -10);
        for (int[] l : new int[][] { { 4, 13 }, { 13, 4 } }) for (int s = -1; s <= 1; s += 2) for (int t = -1; t <= 1; t += 2) Port.lampadaire(c, s * l[0], SOL + 1, t * l[1]);
        for (int s = -1; s <= 1; s += 2) { Port.banc(c, s * 11, -6, s, 0); Port.banc(c, s * 7, -11, 0, -1); }
        panneau(c, 0); panneau(c, 1);
    }

    // Panneau de bois pour un classement, tourné vers la place.
    private static void panneau(Chantier c, int n) {
        int x = PANNEAUX[n][0], z = PANNEAUX[n][1], haut = HAUTS[n];
        for (int i = -3; i <= 3; i++) {
            boolean poteau = Math.abs(i) == 3;
            for (int h = 1; h <= haut; h++) if (poteau || h > 1) c.bloc(x + i, SOL + h, z, poteau ? Port.NOIR_BOIS : h == 2 ? CHENE_NOIR : SAPIN);
            c.bloc(x + i, SOL + haut + 1, z, Port.couche(Port.NOIR_BOIS, true));
            c.bloc(x + i, SOL + haut + 2, z, Material.WOOD_STEP, 5); c.bloc(x + i, SOL + haut + 1, z - 1, Port.marche(Material.DARK_OAK_STAIRS, 0, 1, false)); c.bloc(x + i, SOL + haut + 1, z + 1, Port.marche(Material.DARK_OAK_STAIRS, 0, -1, false));
        }
        for (int s = -1; s <= 1; s += 2) c.bloc(x + s * 3, SOL + 3, z - 1, Port.torche(0, -1));
    }

    private static void village(Chantier c) {
        B blanc = argile(0), ocre = argile(4), bleu = argile(3), rose = argile(6), brique = de(Material.BRICK);
        Port.maison(c, -11, -19, 0, 1, 4, 8, 2, blanc, Material.BRICK_STAIRS, brique, PAILLE);
        Port.maison(c, 11, -19, 0, 1, 4, 8, 3, ocre, Material.DARK_OAK_STAIRS, CHENE_NOIR, OR);
        Port.maison(c, 21, -13, -1, 0, 3, 6, 2, bleu, Material.BRICK_STAIRS, brique, de(Material.ANVIL));
        Port.maison(c, -20, -13, 1, 0, 3, 5, 1, rose, Material.DARK_OAK_STAIRS, CHENE_NOIR, null);
        Port.maison(c, 21, -25, 0, 1, 3, 5, 1, blanc, Material.ACACIA_STAIRS, ACACIA, null);
        // Des lanternes pendues au-dessus de la ruelle.
        for (int z = -21; z >= -26; z -= 5) for (int x = -5; x <= 5; x++) { int y = SOL + 8 + (int) Math.round(x * x * .07); c.bloc(x, y, z, Port.BARRIERE); if (Math.abs(x) == 3 || x == 0) c.bloc(x, y - 1, z, LUEUR); }
        // La taverne met des tables dehors, la forge a son foyer.
        for (int x = -15; x <= -7; x += 8) { c.bloc(x, SOL + 1, -17, Port.BARRIERE_SAPIN); c.bloc(x, SOL + 2, -17, Material.WOOD_PLATE); for (int s = -1; s <= 1; s += 2) c.bloc(x + s, SOL + 1, -17, Port.marche(Material.SPRUCE_WOOD_STAIRS, s, 0, false)); }
        Port.tonneaux(c, -15, SOL + 1, -20 + 2, 2); Port.tonneaux(c, 16, SOL + 1, -19, 5); Port.caisses(c, 5, SOL + 1, -30);
        c.boite(19, SOL + 1, -17, 20, SOL + 1, -17, brique); c.bloc(19, SOL + 2, -17, Material.ANVIL);
        for (int s = -1; s <= 1; s += 2) banniere(c, s * 11 + 2, SOL + 7, -17, 0, 1, s < 0);
        banniere(c, -13, SOL + 7, -17, 0, 1, true); banniere(c, 9, SOL + 7, -17, 0, 1, false);
        // Au bout de la ruelle : deux lampes et une barque tirée au sec.
        Port.lampadaire(c, -3, Port.sol(c, -3, -31), -31); Port.lampadaire(c, 3, Port.sol(c, 3, -31), -31);
        barque(c, -10, Port.sol(c, -10, -33), -33);
    }

    private static void marche(Chantier c) {
        B pasteque = de(Material.MELON_BLOCK), citrouille = de(Material.PUMPKIN), gateau = de(Material.CAKE_BLOCK);
        Port.etal(c, 20, 7, 14, pasteque, citrouille, PAILLE);
        Port.etal(c, 20, -5, 11, de(Material.LAPIS_BLOCK), GLACE, PRISMARINE);
        Port.etal(c, -20, 7, 4, OR, de(Material.EMERALD_BLOCK), de(Material.DIAMOND_BLOCK));
        Port.etal(c, -20, -5, 13, gateau, PAILLE, de(Material.BOOKSHELF));
    }

    private static final B PRISMARINE = de(Material.PRISMARINE, 0);

    private static void plages(Chantier c) {
        Port.baleine(c, 35, -8);
        Port.feuDeCamp(c, 28, Port.sol(c, 28, 1), 1);
        // Un trésor à moitié déterré, sous une croix rouge.
        int tx = -32, tz = 4;
        for (int i = -2; i <= 2; i++) for (int s = -1; s <= 1; s += 2) { int y = Port.sol(c, tx + i, tz + s * i) - 1; c.bloc(tx + i, y, tz + s * i, argile(14)); }
        int ty = Port.sol(c, tx, tz + 4); c.bloc(tx, ty, tz + 4, Material.CHEST, 5); c.bloc(tx, ty, tz + 5, OR); c.bloc(tx - 1, ty, tz + 4, Material.GOLD_PLATE); c.bloc(tx, ty, tz + 3, Material.WOOD_STEP, 1);
        // La batterie, tournée vers la passe.
        for (int i = 0; i < 3; i++) { int x = 22 + i * 3, z = 24 - i * 4, y = Port.sol(c, x, z); Port.canon(c, x, y, z, 1, 0); for (int h = -1; h < 1; h++) { c.bloc(x + 1, y + h, z + 1, BRIQUE); c.bloc(x + 1, y + h, z - 1, BRIQUE); c.bloc(x + 1, y + h, z + 2, BRIQUE); } c.bloc(x + 1, y + 1, z + 2, Port.MURET); c.bloc(x - 2, y, z + 1, CHARBON); }
        for (int[] r : new int[][] { { 30, 13 }, { 26, -29 }, { -28, 14 }, { 14, 30 }, { -9, 34 }, { 33, -17 } }) { int y = Port.sol(c, r[0], r[1]); c.boule(r[0], y, r[1], 2.2, 1.6, 1.8, de(Material.STONE, 5), .15); }
    }

    // Les îlots au large, l'îlot du crâne dans l'axe de la ruelle, des ailerons.
    private static void large(Chantier c) {
        for (int k = 0; k < 7; k++) {
            if (k == 3) continue;
            double a = Math.PI * (1.12 + k * .127); int x = (int) Math.round(Math.cos(a) * 78), z = (int) Math.round(Math.sin(a) * 78);
            c.boule(x, MER_Y, z, 8 + k % 3 * 2, 5 + k % 4 * 4, 8, PIERRE, .1); c.boule(x, MER_Y + 1, z, 9 + k % 3 * 2, 1.5, 9, SABLE, .2);
            // De l'herbe et des arbres dessus.
            for (int i = -9; i <= 9; i++) for (int j = -8; j <= 8; j++) { int y = MER_Y + 20; while (y > MER_Y + 3 && c.vide(x + i, y, z + j)) y--; if (y > MER_Y + 3) { c.bloc(x + i, y, z + j, HERBE); if (c.alea(x + i, z + j) < .3) c.bloc(x + i, y + 1, z + j, Material.LONG_GRASS, 1); } }
            for (int q = 0; q < 3; q++) { int px = x + q * 4 - 4, pz = z + q % 2 * 5 - 2, y = MER_Y + 22; while (y > MER_Y && c.vide(px, y - 1, pz)) y--; c.palmier(px, y, pz, 6 + q, k + q); }
        }
        Port.crane(c, 0, MER_Y, -76);
        Port.aileron(c, 30, 45, 1, 0); Port.aileron(c, -34, 52, 0, 1); Port.aileron(c, -58, -36, 1, 0); Port.aileron(c, 20, -52, -1, 0);
    }

    // Palmiers sur la plage, puis herbes, fleurs et buissons partout où c'est dégagé.
    private static void plantes(Chantier c) {
        for (int[] p : new int[][] { { -25, 13, 8 }, { -29, -4, 7 }, { 25, 14, 9 }, { 31, 8, 7 }, { 27, -7, 8 }, { 14, 26, 9 }, { 19, 30, 7 }, { -10, 31, 7 }, { -16, 35, 6 }, { 17, -32, 8 }, { -5, -34, 7 }, { 30, -21, 8 }, { 9, 33, 6 } }) {
            int y = Port.sol(c, p[0], p[1]);
            if (Port.libre(c, p[0], y, p[1], 1, 4)) c.palmier(p[0], y, p[1], p[2], Math.atan2(p[1], p[0]));
        }
        for (int x = -40; x <= 40; x++) for (int z = -40; z <= 40; z++) {
            int y = Port.sol(c, x, z), id = c.id(x, y - 1, z);
            double v = c.alea(x * 3 + 1, z * 3 - 1), n = c.bruit(x * .22 + 30, z * .22 - 12);
            if (id == Material.SAND.getId()) { if (v < .012 && y > MER_Y + 1 && Port.libre(c, x, y, z, 1, 4)) c.bloc(x, y, z, Material.DEAD_BUSH); continue; }
            if (id != Material.GRASS.getId() || !Port.libre(c, x, y, z, 0, 3)) continue;
            if (v < .025 && Port.libre(c, x, y, z, 2, 4)) { c.boule(x, y, z, 1.4, 1.2, 1.4, Port.FEUILLES, .3); continue; }
            if (n > .72 && v < .6) c.bloc(x, y, z, Material.RED_ROSE, (int) (c.bruit(x * .1, z * .1) * 8.9));
            else if (n < .25 && v < .4) c.bloc(x, y, z, Material.YELLOW_FLOWER);
            else if (v < .08) { c.bloc(x, y, z, Material.DOUBLE_PLANT, 2); c.bloc(x, y + 1, z, Material.DOUBLE_PLANT, 8); }
            else if (v < .42) c.bloc(x, y, z, Material.LONG_GRASS, v < .16 ? 2 : 1);
        }
    }

    // Le départ du parkour, fait pour se voir depuis la place : un chemin jaune, une grande arche jaune, et le
    // panneau des temps.
    private static void entreeParkour(Chantier c) {
        for (int x = -11; x <= -3; x++) for (int z = 16; z <= 17; z++) { c.bloc(x, SOL, z, laine(4)); c.boite(x, SOL + 1, z, x, SOL + 3, z, Chantier.AIR); }
        for (int x = -11; x <= -10; x++) for (int z = 18; z <= 19; z++) { c.bloc(x, SOL, z, laine(4)); c.boite(x, SOL + 1, z, x, SOL + 3, z, Chantier.AIR); }
        for (int x : new int[] { -13, -8 }) { c.bloc(x, SOL + 1, 19, BRIQUE); for (int h = 2; h < 7; h++) c.bloc(x, SOL + h, 19, laine(h % 2 == 0 ? 4 : 11)); c.bloc(x, SOL + 9, 19, LUEUR); }
        for (int x = -14; x <= -7; x++) { c.bloc(x, SOL + 7, 19, laine(4)); c.bloc(x, SOL + 8, 19, laine(x % 2 == 0 ? 11 : 4)); if (x > -13 && x < -8) c.bloc(x, SOL + 6, 19, Port.marche(Material.DARK_OAK_STAIRS, x < -10 ? -1 : 1, 0, true)); }
        banniere(c, -13, SOL + 5, 18, 0, -1, false); banniere(c, -8, SOL + 5, 18, 0, -1, false);
        panneau(c, 2);
    }

    // Le ponton, de la plage au flanc du galion, sous son portique.
    private static void quai(Chantier c) {
        for (int z = 26; z <= 46; z++) for (int x = -4; x <= 4; x++) {
            c.bloc(x, SOL, z, Math.abs(x) == 4 ? CHENE_NOIR : z % 4 == 0 ? CHENE_NOIR : SAPIN);
            if (Math.abs(x) == 4 && z % 5 == 0) { for (int y = MER_Y - 2; y < SOL; y++) c.bloc(x, y, z, Material.LOG, 1); Port.lampadaire(c, x, SOL + 1, z); }
            else if (Math.abs(x) == 4 && z > 30) c.bloc(x, SOL + 1, z, Port.BARRIERE_SAPIN);
        }
        for (int s = -1; s <= 1; s += 2) {
            c.boite(s * 5 - 1, SOL - 3, 24, s * 5 + 1, SOL + 2, 26, BRIQUE); c.boite(s * 5, SOL + 3, 25, s * 5, SOL + 8, 25, Port.NOIR_BOIS);
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (i != 0 || j != 0) c.bloc(s * 5 + i, SOL + 3, 25 + j, i == 0 || j == 0 ? Port.marche(Material.SMOOTH_STAIRS, -i, -j, false) : de(Material.STEP, 5));
            c.bloc(s * 5, SOL + 9, 25, LUEUR); c.bloc(s * 4, SOL + 7, 25, Port.marche(Material.DARK_OAK_STAIRS, s, 0, true)); c.bloc(s * 2, SOL + 7, 25, Port.BARRIERE); c.bloc(s * 2, SOL + 6, 25, LUEUR);
            banniere(c, s * 5, SOL + 7, 24, 0, -1, true);
        }
        for (int x = -6; x <= 6; x++) { c.bloc(x, SOL + 8, 25, Port.couche(Port.NOIR_BOIS, true)); if (Math.abs(x) < 4) c.bloc(x, SOL + 9, 25, Material.WOOD_STEP, 5); }
        Port.tonneaux(c, 2, SOL + 1, 29, 4); Port.caisses(c, -3, SOL + 1, 32); Port.tonneaux(c, -3, SOL + 1, 38, 3); Port.caisses(c, 1, SOL + 1, 36); Port.tonneaux(c, 3, SOL + 1, 41, 2);
        for (int x = 7; x <= 9; x++) for (int z = 33; z <= 35; z++) for (int y = MER_Y - 2; y < SOL; y++) c.bloc(x, y, z, x == 8 || z == 34 ? PAVE : Port.TONNEAU);
        for (int x = 5; x <= 9; x++) for (int z = 33; z <= 35; z++) c.bloc(x, SOL, z, SAPIN);
        Port.grue(c, 8, SOL, 34, 1);
    }

    // Ce qu'il y a sur le pont du galion : canons, écoutille, barre, escalier du gaillard.
    private static void pont(Chantier c, int cx, int y, int cz) {
        for (int i : new int[] { -9, -3, 6, 11 }) for (int s = -1; s <= 1; s += 2) if (i != -3 || s > 0) Port.canon(c, cx + i, y + 7, cz + s * 5, 0, s);
        for (int i = 7; i <= 10; i++) for (int j = -1; j <= 1; j++) c.bloc(cx + i, y + 7, cz + j, Material.TRAP_DOOR);
        for (int j = -6; j <= 6; j++) for (int h = 7; h < 12; h++) if (c.vide(cx - 17, y + h, cz + j)) c.bloc(cx - 17, y + h, cz + j, h > 7 && h < 10 && Math.abs(j) == 2 ? verre(4) : h == 11 ? OR : SAPIN);
        c.bloc(cx - 17, y + 7, cz, Material.DARK_OAK_DOOR, 2); c.bloc(cx - 17, y + 8, cz, Material.DARK_OAK_DOOR, 8);
        for (int k = 0; k < 6; k++) for (int j = 4; j <= 6; j++) { for (int h = 7; h < 7 + k; h++) c.bloc(cx - 12 - k, y + h, cz + j, SAPIN); c.bloc(cx - 12 - k, y + 7 + k, cz + j, Port.marche(Material.SPRUCE_WOOD_STAIRS, -1, 0, false)); }
        c.bloc(cx - 20, y + 14, cz, Port.BARRIERE_SAPIN); c.bloc(cx - 20, y + 15, cz, CHENE_NOIR); for (int[] d : new int[][] { { 0, 1 }, { 0, -1 } }) c.bloc(cx - 20 + d[0], y + 15, cz + d[1], Port.BARRIERE_SAPIN);
        Port.tonneaux(c, cx + 14, y + 7, cz - 3, 5); Port.caisses(c, cx - 7, y + 7, cz + 2); Port.tonneaux(c, cx - 1, y + 7, cz - 4, 3);
    }

    // Le phare, sur son rocher : fût rayé, fenêtres, balcon porté par des consoles, lanterne vitrée.
    private static void phare(Chantier c, int x, int z) {
        for (int h = -6; h < 3; h++) { int y = h; c.disque(x, SOL + h, z, 6.6 - h * .35, (a, b, d) -> d < 4 ? null : c.palette(a + y, b - y, .4, PIERRE, de(Material.STONE, 5), PAVE, de(Material.MOSSY_COBBLESTONE))); }
        for (int h = -3; h < 34; h++) { int y = h; c.disque(x, SOL + h, z, 5 - h * .055, (a, b, d) -> h2(y) ? argile(14) : QUARTZ); }
        for (int h = 6; h < 32; h += 7) for (int k = 0; k < 4; k++) { double q = k * Math.PI / 2; int r = (int) (5 - h * .055), a = x + (int) Math.round(Math.cos(q) * r), b = z + (int) Math.round(Math.sin(q) * r); for (int i = 0; i < 2; i++) c.bloc(a, SOL + h + i, b, verre(4)); c.bloc(x + (int) Math.round(Math.cos(q) * (r - 1)), SOL + h, z + (int) Math.round(Math.sin(q) * (r - 1)), LUEUR); }
        c.disque(x, SOL + 33, z, 4, BRIQUE);
        c.disque(x, SOL + 34, z, 4.9, CHENE_NOIR); c.anneau(x, SOL + 35, z, 3.9, 4.9, Port.BARRIERE_SAPIN);
        for (int h = 35; h < 40; h++) { int y = h; c.disque(x, SOL + h, z, 2.6, (a, b, d) -> y == 35 ? BRIQUE : d > 2 ? (Math.abs(a - x) == Math.abs(b - z) ? de(Material.IRON_FENCE) : verre(0)) : y < 39 ? MER : LUEUR); }
        for (int h = 0; h < 4; h++) c.disque(x, SOL + 40 + h, z, 3.6 - h, argile(14));
        c.bloc(x, SOL + 44, z, OR); c.bloc(x, SOL + 45, z, Material.IRON_FENCE);
    }

    private static boolean h2(int y) { return Math.floorMod(y, 10) < 5; }

    // Le galion, de profil : la proue vers les x positifs. (x, y) : le milieu, à la ligne d'eau.
    static void galion(Chantier c, int cx, int y, int cz) {
        for (int i = -30; i <= 30; i++) {
            double t = i / 30.0, large = i > 12 ? 7.5 * Math.sqrt(Math.max(0, 1 - Math.pow((i - 12) / 18.5, 2))) : i < -22 ? 6.5 : 7.5;
            int pont = 7 + (int) Math.round(t * t * 3) + (i < -16 ? 5 : i > 17 ? 2 : 0);
            for (int h = -2; h <= pont; h++) {
                double l = large * (h < 2 ? .72 + (h + 2) * .07 : 1);
                for (int j = (int) -l; j <= (int) l; j++) {
                    boolean flanc = Math.abs(j) == (int) l || i == -30 || i == 30;
                    if (!flanc && h != -2 && h != pont - 1) continue;
                    B b = h == pont ? CHENE_NOIR : h == pont - 1 && !flanc ? PLANCHE : h == 4 || h == pont - 2 ? OR : h < 1 ? CHENE_NOIR : h == 2 ? ACACIA : SAPIN;
                    if (flanc && h == 3 && i % 6 == 0 && Math.abs(i) < 18) b = CHARBON;
                    if (flanc && i < -20 && h > 8 && h < 11 && i % 3 != 0) b = verre(4);
                    c.bloc(cx + i, y + h, cz + j, b);
                }
            }
        }
        // Coupée ouverte, au bout du ponton.
        for (int i = -1; i <= 1; i++) { c.bloc(cx + i, y + 7, cz - 7, Chantier.AIR); for (int k = 0; k < 4; k++) c.bloc(cx + i, y + 3 + k, cz - 11 + k, k < 3 ? de(Material.WOOD_STAIRS, 2) : PLANCHE); }
        for (int k = 0; k < 16; k++) { c.bloc(cx + 29 + k, y + 11 + k / 2, cz, Material.LOG, 1); if (k < 12) c.bloc(cx + 29 + k, y + 12 + k / 2, cz, SAPIN); }
        mature(c, cx - 15, y + 7, cz, 34, 10, false); mature(c, cx + 1, y + 6, cz, 44, 13, true); mature(c, cx + 16, y + 8, cz, 32, 9, false);
        for (int s = -1; s <= 1; s += 2) { c.bloc(cx - 29, y + 16, cz + s * 5, LUEUR); c.bloc(cx - 29, y + 17, cz + s * 5, CHENE_NOIR); }
    }

    // Un mât, ses deux voiles gonflées vers la proue, sa hune et son pavillon.
    private static void mature(Chantier c, int x, int y, int z, int h, int large, boolean emblem) {
        for (int i = 0; i < h; i++) c.bloc(x, y + i, z, Material.LOG, 1);
        for (int v = 0; v < 2; v++) {
            int bas = v == 0 ? 6 : h / 2 + 4, haut = v == 0 ? h / 2 + 1 : h - 5, l = v == 0 ? large : large - 3;
            for (int j = -l - 1; j <= l + 1; j++) c.bloc(x, y + haut + 1, z + j, SAPIN);
            for (int i = bas; i <= haut; i++) for (int j = -l; j <= l; j++) {
                double q = (i - bas) / (double) (haut - bas);
                int creux = 1 + (int) Math.round(Math.sin(q * Math.PI) * 3 * (1 - j * j / (double) ((l + 2) * (l + 2))));
                int milieu = (bas + haut) / 2;
                boolean peint = emblem && v == 0 && rose(j, i - milieu);
                c.bloc(x + creux, y + i, z + j, peint ? laine(11) : laine(Math.floorMod(j, 6) < 3 ? 0 : 9));
            }
        }
        c.disque(x, y + h - 3, z, 2.4, SAPIN); c.anneau(x, y + h - 2, z, 1.8, 2.6, CHENE_NOIR);
        for (int i = 1; i <= 7; i++) for (int k = 0; k < 3; k++) c.bloc(x - i, y + h - 1 - k + (i % 4 < 2 ? 0 : -1), z, laine((i / 2 + k) % 2 == 0 ? 11 : 4));
    }
}
