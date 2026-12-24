package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Un galion à l'ancre, pour le Murder et le Prop Hunt à quelques-uns : le pont, un château à chaque bout, et une
// seule cale en trois pièces. Tout est en longueur, la proue vers z négatif : on sait toujours où l'on est.
final class Galion extends Maison {
    static final int CALE = 58, PONT = Chantier.SOL, HAUT = 69, MER = 57;    // les sols ; la surface de l'eau
    static final int PROUE = -26, POUPE = 23, GAILLARD = -14, DUNETTE = 11;  // les bouts ; la façade de chaque château
    static final int GARDE = 84;                                             // jusqu'où monte le mur invisible

    static final Cachette CACHETTE = new Cachette(new int[] { 1, PONT + 1, 7 }, new int[] { CALE + 1, PONT + 1, HAUT + 1 }, (x, z) -> true, 16,
        new Cachette.Passage(4, PONT + 1, 20, "cabine du capitaine"), new Cachette.Passage(4, CALE + 1, 20, "sainte-barbe"));

    static final B ROUGE = terre(14), OR = de(Material.GOLD_BLOCK), VOILE = laine(0), RAYURE = laine(14), EAU = de(Material.STATIONARY_WATER), CORDE = de(Material.FENCE), LISSE = de(Material.LOG_2, 9), BAU = de(Material.LOG_2, 5);

    private Galion(Chantier c) { super(c); }

    static void construire(Chantier c) {
        Galion g = new Galion(c);
        g.mer(); g.coque(); g.cale(); g.pont(); g.gaillard(); g.dunette(); g.mats(); g.ornements(); g.garde();
        CACHETTE.parcourir(c);
    }

    // La demi-largeur du navire, bordé compris.
    static int large(int z) {
        if (z < PROUE || z > POUPE) return -1;
        if (z >= -8) return z > 18 ? 6 : 7;
        double t = (-8 - z) / 18.5;
        return (int) Math.round(7 * Math.sqrt(1 - t * t));
    }

    static boolean dedans(int x, int z) { return Math.abs(x) <= large(z); }

    static boolean bord(int x, int z) { return dedans(x, z) && !(dedans(x + 1, z) && dedans(x - 1, z) && dedans(x, z + 1) && dedans(x, z - 1)); }

    void mer() {
        c.disque(0, MER - 5, 0, 52, (x, z, d) -> c.palette(x, z, .1, de(Material.SAND), de(Material.GRAVEL), de(Material.SAND)));
        for (int y = MER - 4; y <= MER; y++) c.disque(0, y, 0, 52, EAU);
        c.racine(0, MER - 6, 0, 50, 20, de(Material.STONE), de(Material.STONE));
        // Des récifs tout autour : on ne voit pas le bord de l'eau.
        for (int k = 0; k < 46; k++) {
            double a = k * Math.PI / 23 + c.hasard.nextDouble() * .08, r = 46 + c.hasard.nextDouble() * 5;
            int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r), h = 5 + c.hasard.nextInt(10);
            for (int y = 0; y < h; y++) { double q = 3.6 * (1 - y / (double) h) + .7; int n = y; c.disque(x, MER - 2 + y, z, q, (i, o, d) -> c.palette(i + n, o, .3, de(Material.STONE), de(Material.STONE, 5), de(Material.COBBLESTONE), de(Material.MOSSY_COBBLESTONE))); }
        }
    }

    void coque() {
        for (int z = PROUE; z <= POUPE; z++) for (int x = -7; x <= 7; x++) {
            for (int k = 1; k <= 4; k++) if (Math.abs(x) <= large(z) - k && z - k >= PROUE && dedans(x, z - k)) b(x, CALE - k, z, k == 4 ? POTEAU : NOYER);
            if (!dedans(x, z)) continue;
            boolean bord = bord(x, z);
            b(x, CALE, z, bord ? NOYER : parquet(CHENE, SAPIN).en(z, x));
            for (int y = CALE + 1; y < PONT; y++) b(x, y, z, bord ? y == PONT - 1 ? OR : y == PONT - 2 ? ROUGE : y == CALE + 1 ? NOYER : CHENE : AIR);
            b(x, PONT, z, bord ? LISSE : Math.floorMod(x, 3) == 0 ? CHENE : SAPIN);
            if (bord) { b(x, PONT + 1, z, NOYER); b(x, PONT + 2, z, BARRE); }
            else if (Math.floorMod(z, 5) == 1) b(x, PONT - 1, z, BAU);
        }
    }

    // Une cloison de la cale ou des châteaux, d'un bord à l'autre.
    void cloison(int z, int y0, int y1, B mur) { for (int x = -7; x <= 7; x++) if (dedans(x, z) && !bord(x, z)) for (int y = y0; y <= y1; y++) b(x, y, z, x % 4 == 0 || y == y1 ? POTEAU : mur); }

    void cale() {
        int y = CALE + 1;
        for (int z : new int[] { -9, 10 }) { cloison(z, y, PONT - 1, SAPIN); for (int s = -1; s <= 1; s += 2) ouvrir(s < 0 ? -3 : 1, z, s < 0 ? -1 : 3, z, CALE, 3); }
        // Le dortoir, vers la proue : deux rangs de couchettes, le poêle au milieu.
        for (int s = -1; s <= 1; s += 2) {
            for (int z : new int[] { -12, -16 }) { lit(s * 4, y, z, s > 0 ? E : O); b(s * 5, y, z + 1, z == -12 ? TONNEAU : LIVRES); b(s * 3, y + 3, z, BARRE); }
            b(s * 3, y, -19, s > 0 ? TONNEAU : FOIN); torche(s * 5, y + 2, -14, s > 0 ? O : E);
        }
        coffre(-5, y, -13, E); coffre(4, y, -18, O); b(0, y, -15, de(Material.FURNACE, 3)); boite(0, y + 1, -15, 0, PONT - 1, -15, de(Material.COBBLE_WALL));
        semer(y, laine(14), -5, -10, 2, -17); b(5, y, -10, CHAUDRON); b(-2, y, -11, laine(14)); lampe(0, PONT - 1, -11, 1); lampe(0, PONT - 1, -18, 1);
        echelle(0, -21, y, PONT + 1, N); boite(0, y, -22, 0, HAUT - 1, -22, POTEAU);
        // La batterie : les canons aux sabords, les vivres au milieu.
        for (int[] p : new int[][] { { 1, -7 }, { 1, 2 }, { 1, 7 }, { -1, -7 }, { -1, -2 }, { -1, 1 } }) canon(p[0], y, p[1], 7);
        for (int[] p : new int[][] { { 0, -5, 2 }, { 1, -5, 1 }, { 0, -4, 1 }, { -1, 5, 1 }, { 0, 6, 2 }, { 1, 6, 1 }, { 6, 9, 1 }, { -6, -8, 1 }, { 2, 8, 1 } }) for (int h = 0; h < p[2]; h++) b(p[0], y + h, p[1], TONNEAU);
        semer(y, FOIN, -1, -5, 5, 9, -5, 4, 1, 5); semer(y, CHARBON, 4, 8, 5, 3, -4, -3, -4, -6); semer(y, ETABLI, -2, 8, 5, -8); semer(y, CITROUILLE, 1, -4, -6, 4, 2, -8); b(-1, y, 6, SAPIN); b(-1, y + 1, 6, FOIN);
        lampe(0, PONT - 1, -7, 1); lampe(-2, PONT - 1, 2, 1); lampe(1, PONT - 1, 8, 1);
        // La sainte-barbe, sous la cabine : la poudre, les armes, le butin.
        for (int x = -2; x <= 2; x++) if (x != 0) b(x, y, 21, OR); b(-1, y + 1, 21, OR); coffre(0, y, 20, N); coffre(-3, y, 21, N); b(0, y, 21, de(Material.EMERALD_BLOCK)); b(3, y, 21, de(Material.EMERALD_BLOCK));
        semer(y, de(Material.TNT), -5, 12, -5, 13, -4, 12, 5, 16, 5, 17); b(-5, y + 1, 12, de(Material.TNT)); semer(y, TONNEAU, 6, 12, 5, 12, -5, 17, -4, 19, 1, 14); b(6, y + 1, 12, TONNEAU);
        semer(y, ENCLUME, -5, 15, 0, 17); semer(y, CHARBON, 2, 14, 4, 14); b(-5, y, 19, ETABLI); b(-5, y, 20, FOIN); b(-1, y, 14, CHAUDRON); b(5, y, 14, de(Material.DISPENSER, 4)); b(-2, y, 17, de(Material.DISPENSER, 3)); b(2, y, 12, de(Material.DISPENSER, 3));
        for (int z : new int[] { 13, 18 }) lampe(0, PONT - 1, z, 1);
        // Le puits caché, sous la bibliothèque du capitaine.
        for (int h = y; h < HAUT; h++) if (h != PONT) { for (int x = 4; x <= 5; x++) for (int z = 19; z <= 21; z++) b(x, h, z, h > PONT ? LIVRES : h < y + 2 && x == 4 ? TONNEAU : NOYER); }
        echelle(5, 20, y, PONT + 1, E); boite(5, PONT + 2, 20, 5, PONT + 3, 20, AIR); b(5, PONT + 4, 20, LUEUR); b(6, PONT + 1, 20, NOYER);
        // Les hublots, et les sabords vus de la mer.
        for (int s = -1; s <= 1; s += 2) { for (int z : new int[] { -14, -11, 13, 16 }) b(s * 7, y + 2, z, VITRE); for (int z : new int[] { -7, -2, 2, 7 }) { b(s * 7, y + 1, z, CHARBON); b(s * 8, y + 1, z, CHARBON); b(s * 8, y + 2, z, de(Material.STAINED_CLAY, 14)); } }
        for (int s = -1; s <= 1; s += 2) for (int z : new int[] { -18, -5, 4, 9, 12, 15 }) torche(s * (large(z) - 1), y + 2, z, s > 0 ? O : E);
        // Les deux escaliers du pont, l'un vers la proue, l'autre vers la poupe.
        escalier(3, CALE, -1, N, 2, 6, Material.SPRUCE_WOOD_STAIRS, SAPIN);
        escalier(-4, CALE, 4, S, 2, 6, Material.SPRUCE_WOOD_STAIRS, SAPIN);
        for (int z = -5; z <= 0; z++) { b(2, PONT + 1, z, BARRE); b(-2, PONT + 1, z + 9, BARRE); }
        for (int x = 3; x <= 4; x++) { b(x, PONT + 1, 0, BARRE); b(-x, PONT + 1, 3, BARRE); }
    }

    // Un canon sur son affût, la gueule au bord ; s : le côté.
    void canon(int s, int y, int z, int bord) {
        b(s * (bord - 1), y, z, de(Material.DARK_OAK_STAIRS, s > 0 ? 0 : 1)); b(s * (bord - 2), y, z, de(Material.WOOD_STEP, 5));
        b(s * (bord - 1), y + 1, z, CHARBON); b(s * bord, y + 1, z, CHARBON);
    }

    void pont() {
        int y = PONT + 1;
        // Le caillebotis de la grande écoutille.
        for (int x = -1; x <= 1; x++) for (int z = -4; z <= 0; z++) b(x, PONT, z, x == 0 && z > -4 && z < 0 ? LUEUR : LISSE);
        for (int x = -1; x <= 1; x++) for (int z = -4; z <= 0; z++) b(x, y, z, x == 0 && z > -4 && z < 0 ? de(Material.STAINED_GLASS, 15) : de(Material.WOOD_STEP, 5));
        for (int s = -1; s <= 1; s += 2) { canon(s, y, -3, 7); canon(s, y, 3, 7); }
        // La chaloupe, retournée sur ses tins.
        for (int z = -9; z <= -7; z++) for (int x = -2; x <= 0; x++) b(x, y, z, x == -1 ? NOYER : de(Material.DARK_OAK_STAIRS, x < -1 ? 0 : 1));
        semer(y, TONNEAU, 4, 9, 5, 8, 4, 8, -2, 1, 6, -7, -6, 1, 2, -11, -3, -13, 6, 1); b(4, y + 1, 9, TONNEAU);
        semer(y, FOIN, 2, 10, -5, -7, 1, 2); semer(y, CITROUILLE, 6, 5, -6, -1, 1, -9); semer(y, ETABLI, 5, 5, 2, 2); semer(y, CHARBON, -6, 0, 5, -5, 5, -7); semer(y, CHAUDRON, 2, -12, -2, 10); b(-6, y, -5, laine(0));
        // Le cabestan.
        b(0, y, -11, POTEAU); b(0, y + 1, -11, de(Material.WOOD_STEP, 5));
        for (int s = -1; s <= 1; s += 2) for (int z : new int[] { -8, 0, 8 }) b(s * 7, y + 2, z, LUEUR);
    }

    // Les murs d'un château, sa terrasse et son garde-corps, de z0 à z1.
    void chateau(int z0, int z1, int facade) {
        for (int z = z0; z <= z1; z++) for (int x = -7; x <= 7; x++) {
            if (!dedans(x, z)) continue;
            boolean mur = bord(x, z) || z == facade;
            for (int y = PONT + 1; y < HAUT; y++) b(x, y, z, !mur ? AIR : y == PONT + 1 ? NOYER : y == HAUT - 1 ? ROUGE : Math.floorMod(z == facade ? x : z, 4) == 0 ? POTEAU : SAPIN);
            b(x, HAUT, z, mur ? LISSE : Math.floorMod(x, 3) == 0 ? CHENE : SAPIN);
            if (bord(x, z)) { b(x, HAUT + 1, z, NOYER); b(x, HAUT + 2, z, BARRE); } else if (z == facade && Math.abs(x) < 5) b(x, HAUT + 1, z, BARRE);
        }
        int d = facade == z0 ? S : N;
        for (int s = -1; s <= 1; s += 2) escalier(s > 0 ? 5 : -6, PONT, facade - DZ[d] * 5, d, 2, 5, Material.SPRUCE_WOOD_STAIRS, SAPIN);
    }

    // Le château avant : la cuisine.
    void gaillard() {
        chateau(PROUE, GAILLARD, GAILLARD);
        int y = PONT + 1;
        for (int s = -1; s <= 1; s += 2) ouvrir(s < 0 ? -3 : 2, GAILLARD, s < 0 ? -2 : 3, GAILLARD, PONT, 3);
        boite(0, y, -22, 0, HAUT - 1, -22, POTEAU); echelle(0, -21, CALE + 1, y, N);
        for (int x = -1; x <= 1; x++) { b(x, y, -17, x == 0 ? NOYER : de(Material.WOOD_STEP, 13)); } b(0, y + 1, -17, GATEAU);
        for (int z = -19; z <= -17; z++) b(-5, y, z, z == -18 ? de(Material.FURNACE, 5) : CHAUDRON); b(-5, y + 1, -18, de(Material.COBBLE_WALL)); b(-5, y + 2, -18, de(Material.COBBLE_WALL));
        semer(y, de(Material.FURNACE, 4), 5, -18, 5, -17); semer(y, TONNEAU, 6, -15, 5, -15, 3, -21, -2, -22); b(6, y + 1, -15, TONNEAU); semer(y, de(Material.MELON_BLOCK), 4, -20, -6, -15, -1, -20); semer(y, CITROUILLE, -3, -21, 1, -19); b(-5, y, -15, FOIN); b(3, y, -16, ETABLI);
        lampe(-2, HAUT - 1, -18, 0); lampe(2, HAUT - 1, -18, 0); for (int s = -1; s <= 1; s += 2) { b(s * 6, y + 1, -18, VITRE); b(s * 7, y + 1, -15, VITRE); torche(s * 4, y + 2, GAILLARD + 1, S); }
        // La terrasse de proue.
        int h = HAUT + 1;
        semer(h, TONNEAU, 5, -16, 4, -19, -2, -21); semer(h, FOIN, -4, -19); semer(h, CITROUILLE, 2, -22, -5, -17); semer(h, CHARBON, 1, -15, 2, -15); b(-1, h, -16, ETABLI); b(0, h, -23, BARRE); b(0, h + 1, -23, BARRE); b(0, h + 2, -23, LUEUR);
    }

    // Le château arrière : la salle des cartes, puis la cabine du capitaine ; la barre dessus.
    void dunette() {
        // Le puits caché est déjà creusé derrière sa bibliothèque : on rebâtit autour.
        chateau(DUNETTE, POUPE, DUNETTE);
        int y = PONT + 1;
        for (int x = 4; x <= 5; x++) for (int z = 19; z <= 21; z++) boite(x, y, z, x, HAUT - 1, z, LIVRES);
        echelle(5, 20, CALE + 1, y, E); b(5, PONT + 3, 20, AIR); b(5, PONT + 4, 20, LUEUR); boite(6, CALE + 1, 20, 6, PONT + 1, 20, NOYER);
        ouvrir(-1, DUNETTE, 1, DUNETTE, PONT, 3); cloison(16, y, HAUT - 1, SAPIN);
        for (int s = -1; s <= 1; s += 2) ouvrir(s < 0 ? -4 : 2, 16, s < 0 ? -2 : 4, 16, PONT, 3);
        // Les cartes.
        boite(3, y, 13, 4, y, 14, NOYER); for (int x = 3; x <= 4; x++) for (int z = 13; z <= 14; z++) b(x, y + 1, z, de(Material.CARPET, x == 3 && z == 13 ? 4 : 3)); chaise(5, y, 14, Material.DARK_OAK_STAIRS, E);
        rayons(-6, 13, -6, 15, y, 3); semer(y, LIVRES, -5, 15, -5, 12, 6, 15); b(6, y, 12, TONNEAU); b(-3, y, 14, de(Material.LAPIS_BLOCK)); b(-6, y, 12, de(Material.JUKEBOX)); b(-1, y, 15, de(Material.NOTE_BLOCK)); lampe(2, HAUT - 1, 13, 0); lampe(-3, HAUT - 1, 13, 0);
        // La cabine.
        lit(-5, y, 21, O); b(-5, y, 20, de(Material.WOOD_STEP, 13)); b(-5, y + 1, 20, pot(1)); tapis(-3, 18, 2, 21, y, 14, 4); boite(-1, y, 20, 1, y, 20, NOYER); b(-1, y + 1, 20, pot(4)); b(1, y + 1, 20, GATEAU); chaise(0, y, 21, Material.DARK_OAK_STAIRS, S);
        rayons(-5, 17, -5, 18, y, 3); b(3, y, 22, OR); b(-3, y, 22, LIVRES); b(4, y, 22, de(Material.EMERALD_BLOCK)); b(4, y, 18, de(Material.LAPIS_BLOCK)); b(-4, y, 18, de(Material.LAPIS_BLOCK)); b(5, y, 17, TONNEAU); b(5, y, 18, de(Material.JUKEBOX)); lampe(-1, HAUT - 1, 19, 0);
        for (int x = -4; x <= 4; x++) for (int k = 1; k <= 2; k++) b(x, y + k, POUPE, x % 2 == 0 ? VITRE : k == 1 ? VITRE : vitrail(4));
        for (int s = -1; s <= 1; s += 2) { b(s * 7, y + 1, 13, VITRE); b(s * 7, y + 1, 14, VITRE); torche(s * 3, y + 2, DUNETTE - 1, N); torche(s * 3, y + 2, 15, N); }
        for (int s = -1; s <= 1; s += 2) torche(s * 5, y + 2, 19 - s * 2, s > 0 ? O : E);
        // La barre, et le fanal.
        int h = HAUT + 1;
        boite(0, h, 13, 0, h, 13, POTEAU); b(0, h + 1, 13, NOYER); for (int s = -1; s <= 1; s += 2) b(s, h + 1, 13, BARRE); b(0, h + 2, 13, BARRE);
        semer(h, TONNEAU, 5, 15, 5, 20, -5, 14, -4, 21); semer(h, FOIN, -5, 19, 4, 21); semer(h, CITROUILLE, -5, 17, 2, 21); semer(h, LIVRES, 3, 14); semer(h, CHARBON, 5, 18, -4, 15); b(-2, h, 20, ETABLI); chaise(0, h, 21, Material.SPRUCE_WOOD_STAIRS, S); chaise(-1, h, 21, Material.SPRUCE_WOOD_STAIRS, S);
        for (int x : new int[] { -5, 0, 5 }) { boite(x, h, POUPE, x, h + 2, POUPE, POTEAU); b(x, h + 3, POUPE, LUEUR); b(x, h + 4, POUPE, de(Material.WOOD_STEP, 5)); }
    }

    void mats() {
        mat(-12, CALE + 1, 90, new int[][] { { 74, 81, 6 }, { 83, 87, 4 } });
        mat(4, CALE + 1, 97, new int[][] { { 74, 83, 7 }, { 85, 91, 5 } });
        mat(15, CALE + 1, 88, new int[][] { { 76, 83, 5 } });
    }

    // Un mât et ses voiles, gonflées vers la proue : { bas, haut, demi-largeur }.
    void mat(int z, int bas, int haut, int[][] voiles) {
        boite(0, bas, z, 0, haut, z, TONNEAU);
        for (int d = 0; d < 4; d++) { torche(DX[d], HAUT + 3, z + DZ[d], d); torche(DX[d], PONT + 3, z + DZ[d], d); }
        for (int[] v : voiles) {
            for (int y = v[0]; y <= v[1]; y++) for (int x = -v[2]; x <= v[2]; x++) {
                double t = (y - v[0]) / (double) (v[1] - v[0]);
                int creux = (int) Math.round(Math.sin(t * Math.PI) * 2.2 * (1 - x * x / (double) (v[2] * v[2] + 12)));
                b(x, y, z - 1 - creux, Math.floorMod(x + 1, 6) < 3 ? VOILE : RAYURE);
            }
            for (int x = -v[2] - 1; x <= v[2] + 1; x++) { b(x, v[1] + 1, z - 1, de(Material.LOG, 5)); if (Math.abs(x) > 1) b(x, v[0] - 1, z - 1, CORDE); }
        }
        if (z == 4) { c.anneau(0, 84, z, 1, 2, SAPIN); c.anneau(0, 85, z, 1.6, 2.3, BARRE); }
        b(0, haut + 1, z, BARRE); b(0, haut + 2, z, BARRE); for (int k = 1; k <= 4; k++) b(0, haut + 2, z + k, laine(k % 2 == 0 ? 15 : 14)); for (int k = 1; k <= 3; k++) b(0, haut + 1, z + k, laine(k % 2 == 0 ? 14 : 15));
    }

    // Ce qu'on ne voit que de loin : le beaupré, la figure de proue, la galerie de poupe, l'ancre.
    void ornements() {
        for (int k = 0; k < 9; k++) b(0, HAUT + k / 2, PROUE - k, de(Material.LOG_2, 9));
        b(0, HAUT - 1, PROUE - 1, OR); b(0, HAUT - 2, PROUE - 1, OR); b(0, HAUT - 2, PROUE - 2, de(Material.QUARTZ_STAIRS, 6)); b(0, HAUT - 3, PROUE - 1, QUARTZ);
        for (int x = -6; x <= 6; x++) { b(x, PONT, POUPE + 1, de(Material.DARK_OAK_STAIRS, 7)); b(x, HAUT, POUPE + 1, de(Material.DARK_OAK_STAIRS, 7)); if (Math.abs(x) % 5 == 0) boite(x, PONT + 1, POUPE + 1, x, HAUT - 1, POUPE + 1, OR); if (Math.abs(x) < 5 && x != 0) b(x, PONT - 2, POUPE, VITRE); }
        for (int s = -1; s <= 1; s += 2) { boite(s * 7, CALE + 4, -16, s * 7, CALE + 4, -15, de(Material.IRON_BLOCK)); boite(s * 7, CALE + 2, -15, s * 7, CALE + 4, -15, de(Material.IRON_BLOCK)); }
    }

    // Le mur invisible au-dessus du bord : personne ne tombe à l'eau.
    void garde() {
        for (int x = -7; x <= 7; x++) for (int z = PROUE; z <= POUPE; z++) if (bord(x, z)) for (int y = PONT + 2; y <= GARDE; y++) if (c.vide(x, y, z)) b(x, y, z, de(Material.BARRIER));
    }
}
