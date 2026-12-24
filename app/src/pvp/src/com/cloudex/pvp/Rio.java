package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Une ville de western au fond d'un canyon, pour le Murder et le Prop Hunt à quelques-uns : une seule rue, cinq
// maisons qui ont chacune leur couleur, une ruelle derrière chaque rangée. Le saloon a un étage, relié au toit de
// l'épicerie. La rue suit x ; la rangée du saloon est vers z négatif.
final class Rio extends Maison {
    static final int RUE = Chantier.SOL, ETAGE = RUE + 6;    // les sols
    static final int X = 20, Z = 17;                         // le pied du canyon

    static final Cachette CACHETTE = new Cachette(new int[] { -6, RUE + 1, 0 }, new int[] { RUE + 1, ETAGE + 1 }, (x, z) -> true, 16,
        new Cachette.Passage(-12, RUE + 1, 14, "cellule du shérif"), new Cachette.Passage(5, RUE + 1, 12, "coffre de la banque"));

    static final B SABLE = de(Material.SAND, 1), TERRE = de(Material.DIRT, 1), DALLE = de(Material.WOOD_STEP, 1), CLOTURE = de(Material.FENCE), OR = de(Material.GOLD_BLOCK), GRES = de(Material.RED_SANDSTONE, 2);

    private Rio(Chantier c) { super(c); }

    static void construire(Chantier c) {
        Rio r = new Rio(c);
        r.canyon(); r.mine(); r.saloon(); r.epicerie(); r.sherif(); r.banque(); r.forge(); r.rue(); r.abords();
        r.eclairer();
        CACHETTE.parcourir(c);
    }

    // ---------- le canyon ----------

    // Combien de blocs on est dans la roche ; négatif : dans la ville.
    private double roche(int x, int z) { return Math.max(Math.abs(x) - X, Math.abs(z) - Z) - .5 + (c.bruit(x * .3 + 40, z * .3) > .62 ? -1 : 0); }

    private static B strate(int y) { return switch (Math.floorMod(y, 11)) { case 0, 5 -> terre(1); case 1 -> terre(14); case 3 -> terre(4); case 6 -> terre(12); case 8 -> terre(0); case 9 -> terre(8); default -> de(Material.HARD_CLAY); }; }

    void canyon() {
        c.racine(0, RUE - 1, 0, 46, 34, de(Material.HARD_CLAY), de(Material.RED_SANDSTONE));
        c.disque(0, RUE, 0, 48, (x, z, d) -> c.palette(x, z, .12, SABLE, SABLE, TERRE, SABLE));
        for (int x = -48; x <= 48; x++) for (int z = -48; z <= 48; z++) {
            double q = roche(x, z), d = Math.hypot(x, z);
            if (q <= 0 || d > 46 + c.bruit(x * .2, z * .2) * 3) continue;
            // Des plateaux : trois hauteurs, qui montent en s'éloignant.
            double n = c.relief(x * .05, z * .05) * 8 + q * .45;
            int h = n < 6 ? 8 : n < 8.5 ? 12 : n < 11 ? 17 : 21;
            if (d > 40) h = Math.max(4, h - (int) ((d - 40) * 1.4));
            for (int y = 1; y <= h; y++) b(x, RUE + y, z, strate(RUE + y));
            if (c.alea(x, z) < .75) b(x, RUE + h, z, SABLE);
            // Un mur invisible au bord : des toits, on sauterait sur les plateaux.
            if (q <= 1.5) boite(x, RUE + h + 1, z, x, RUE + 26, z, de(Material.BARRIER));
            double v = c.alea(z, x);
            if (q > 1.5) { if (v < .012) boite(x, RUE + h + 1, z, x, RUE + h + 2 + (int) (v * 200), z, de(Material.CACTUS)); else if (v < .05) b(x, RUE + h + 1, z, de(Material.DEAD_BUSH)); }
        }
    }

    // La mine : on y entre au bout de la rue, on en sort derrière l'épicerie.
    void mine() {
        int y = RUE + 1;
        boite(19, y, -1, 26, y + 2, 1, AIR); boite(24, y, -12, 26, y + 2, 1, AIR); boite(19, y, -12, 26, y + 2, -10, AIR);
        for (int x = 19; x <= 26; x++) for (int z = -12; z <= 1; z++) if (c.vide(x, y, z)) b(x, RUE, z, c.alea(x, z) < .4 ? de(Material.GRAVEL) : de(Material.COBBLESTONE));
        for (int x : new int[] { 20, 23 }) for (int z : new int[] { -11, 0 }) { boite(x, y, z - 1, x, y + 2, z - 1, POTEAU); boite(x, y, z + 1, x, y + 2, z + 1, POTEAU); boite(x, y + 3, z - 1, x, y + 3, z + 1, de(Material.LOG_2, 9)); b(x, y, z - 1, POTEAU); }
        for (int z : new int[] { -7, -3 }) { boite(24, y, z, 24, y + 2, z, POTEAU); boite(26, y, z, 26, y + 2, z, POTEAU); boite(24, y + 3, z, 26, y + 3, z, de(Material.LOG_2, 5)); }
        for (int x = 18; x <= 24; x++) b(x, y, 0, de(Material.RAILS, 1)); b(25, y, 0, de(Material.RAILS, 8)); for (int z = -10; z < 0; z++) b(25, y, z, de(Material.RAILS)); b(25, y, -11, de(Material.RAILS, 7)); for (int x = 21; x <= 24; x++) b(x, y, -11, de(Material.RAILS, 1));
        for (int[] p : new int[][] { { 27, 1 }, { 27, -5 }, { 25, 2 } }) b(p[0], y, p[1], OR);
        b(26, y, 1, OR); b(26, y, -1, de(Material.IRON_BLOCK)); b(24, y, -5, CHARBON); b(26, y, -9, CHARBON); b(24, y, -9, TONNEAU); b(26, y, -12, OR); b(26, y, -5, de(Material.IRON_BLOCK)); b(24, y + 2, -1, AIR);
        for (int z : new int[] { -8, -2 }) b(27, y + 1, z, de(Material.GOLD_ORE)); b(27, y + 2, -4, de(Material.LAPIS_ORE)); b(23, y + 1, -5, de(Material.GOLD_ORE));
        torche(26, y + 2, -4, O); torche(26, y + 2, -8, O); torche(24, y + 2, -6, E); torche(22, y + 2, -1, S); torche(22, y + 2, -12, S); torche(26, y + 1, 0, O);
        // La charpente de l'entrée, une lampe de chaque côté.
        for (int z : new int[] { -2, 2 }) boite(19, y, z, 19, y + 4, z, POTEAU); boite(19, y + 4, -3, 19, y + 4, 3, de(Material.LOG_2, 9)); b(19, y + 5, 0, OR); for (int z : new int[] { -1, 1 }) b(19, y + 3, z, LUEUR);
    }

    // ---------- les maisons ----------

    // Une fausse façade : le mur de rue monte plus haut que le toit, en gradins, bordé de clair.
    void facade(int x0, int x1, int z, int y, int haut, B mur, B bord) {
        for (int x = x0; x <= x1; x++) {
            int coin = Math.min(x - x0, x1 - x), h = haut + (coin >= 4 ? 2 : coin >= 2 ? 1 : 0);
            for (int k = 0; k <= h; k++) b(x, y + k, z, k == h || k == 0 ? bord : mur);
        }
    }

    void vitrine(int x0, int x1, int z, int y) { for (int x = x0; x <= x1; x++) { b(x, y - 1, z, NOYER); boite(x, y, z, x, y + 1, z, VITRE); } }

    // L'auvent du trottoir, ses poteaux, ses planches ; s : le côté de la rue.
    void auvent(int x0, int x1, int s, int y, boolean balcon) {
        for (int x = x0; x <= x1; x++) for (int k = 4; k <= 5; k++) { b(x, RUE, s * k, x % 2 == 0 ? CHENE : SAPIN); b(x, y, s * k, balcon ? CHENE : DALLE); }
        for (int x = x0; x <= x1; x += Math.max(1, (x1 - x0) / 3)) boite(x, RUE + 1, s * 4, x, y - 1, s * 4, CLOTURE);
    }

    void saloon() {
        int y = RUE + 1, h = ETAGE + 1;
        piece(-14, -14, -1, -6, RUE, 5, parquet(CHENE, SAPIN), NOYER, terre(14), POTEAU);
        piece(-14, -14, -1, -6, ETAGE, 4, parquet(CHENE, ACAJOU), NOYER, terre(14), POTEAU);
        boite(-14, ETAGE + 5, -14, -1, ETAGE + 5, -6, NOYER);
        facade(-14, -1, -6, ETAGE + 5, 1, terre(14), OR);
        auvent(-14, -1, -1, ETAGE, true);
        for (int x = -14; x <= -1; x++) b(x, h, -4, CLOTURE); for (int x : new int[] { -14, -1 }) b(x, h, -5, CLOTURE);
        escalier(-12, RUE, -13, E, 2, 6, Material.WOOD_STAIRS, CHENE);
        ouvrir(-9, -6, -7, -6, RUE, 4); ouvrir(-4, -6, -3, -6, RUE, 4); ouvrir(-4, -14, -3, -14, RUE, 3); vitrine(-12, -11, -6, y + 1);
        // Le comptoir, ses bouteilles, les tables de jeu, le piano.
        boite(-3, y, -11, -3, y, -8, NOYER); for (int z = -11; z <= -8; z++) b(-3, y + 1, z, de(Material.CARPET, 12)); b(-3, y + 1, -9, GATEAU); rayons(-2, -11, -2, -8, y + 1, 2); b(-2, y, -11, TONNEAU); b(-2, y, -7, TONNEAU);
        boite(-2, y, -10, -2, y + 2, -8, LIVRES); semer(y, de(Material.BREWING_STAND), -2, -12);
        for (int[] t : new int[][] { { -11, -9 }, { -6, -9 } }) { gueridon(t[0], y, t[1], de(Material.CARPET, 13)); chaise(t[0] - 1, y, t[1], Material.WOOD_STAIRS, O); chaise(t[0] + 1, y, t[1], Material.WOOD_STAIRS, E); }
        b(-13, y, -7, de(Material.NOTE_BLOCK)); b(-13, y, -8, de(Material.JUKEBOX)); b(-13, y, -10, TONNEAU); b(-6, y, -7, TONNEAU); b(-5, y, -13, TONNEAU); b(-13, y, -11, CITROUILLE);
        lustre(-8, RUE + 5, -9, 0, 1); lampe(-3, RUE + 5, -12, 0);
        // En haut : le palier, deux chambres sur le balcon.
        for (int x = -13; x <= -2; x++) for (int k = 0; k < 4; k++) b(x, h + k, -10, k == 3 ? POTEAU : terre(4)); for (int z = -9; z <= -7; z++) for (int k = 0; k < 4; k++) b(-8, h + k, z, k == 3 ? POTEAU : terre(4));
        ouvrir(-10, -10, -9, -10, ETAGE, 3); ouvrir(-4, -10, -3, -10, ETAGE, 3); ouvrir(-11, -6, -10, -6, ETAGE, 3); ouvrir(-6, -6, -5, -6, ETAGE, 3); ouvrir(-1, -12, -1, -11, ETAGE, 3);
        lit(-13, h, -8, O); b(-13, h, -7, TONNEAU); b(-13, h, -9, LIVRES); lit(-2, h, -8, E); b(-2, h, -7, CITROUILLE); b(-2, h, -9, FOIN); b(-7, h, -9, LIVRES); b(-3, h, -13, TONNEAU); b(-5, h, -13, ETABLI); b(-13, h, -11, laine(14));
        lampe(-11, ETAGE + 4, -8, 0); lampe(-5, ETAGE + 4, -8, 0); lampe(-4, ETAGE + 4, -12, 0); semer(h, TONNEAU, -13, -5, -2, -5); b(-8, h, -5, CITROUILLE);
        for (int x : new int[] { -12, -4 }) vitrineHaute(x, -6, h);
        // Le pont jusqu'au toit de l'épicerie.
        boite(0, ETAGE, -12, 2, ETAGE, -11, CHENE); for (int x = 0; x <= 2; x++) { b(x, h, -13, CLOTURE); b(x, ETAGE, -13, CHENE); b(x, h, -10, CLOTURE); b(x, ETAGE, -10, CHENE); }
    }

    private void vitrineHaute(int x, int z, int y) { boite(x, y + 1, z, x + 1, y + 2, z, VITRE); }

    void epicerie() {
        int y = RUE + 1, h = ETAGE + 1;
        piece(3, -14, 13, -6, RUE, 5, damier(CHENE, BOULEAU), NOYER, terre(13), POTEAU);
        boite(3, ETAGE, -14, 13, ETAGE, -6, SAPIN); for (int x = 3; x <= 13; x++) b(x, h, -14, CLOTURE); for (int z = -14; z <= -7; z++) { b(3, h, z, CLOTURE); b(13, h, z, CLOTURE); }
        boite(3, h, -12, 3, h, -11, AIR); boite(13, h, -14, 13, h, -14, AIR); b(13, h, -13, AIR);
        facade(3, 13, -6, ETAGE, 3, terre(13), terre(0));
        auvent(3, 13, -1, RUE + 5, false);
        ouvrir(7, -6, 9, -6, RUE, 4); ouvrir(3, -11, 3, -10, RUE, 3); ouvrir(11, -14, 12, -14, RUE, 3); vitrine(4, 5, -6, y + 1); vitrine(11, 12, -6, y + 1);
        boite(6, y, -9, 9, y, -9, NOYER); b(6, y + 1, -9, GATEAU); b(9, y + 1, -9, pot(2)); rayons(5, -13, 9, -13, y, 3); b(10, y, -13, FOIN);
        for (int[] p : new int[][] { { 12, -9 }, { 12, -10 }, { 4, -13 }, { 4, -8 } }) b(p[0], y, p[1], TONNEAU);
        semer(y, CITROUILLE, 4, -7, 12, -8); semer(y, de(Material.MELON_BLOCK), 12, -7, 5, -7, 10, -11); semer(y, FOIN, 12, -11, 8, -11); semer(y, laine(14), 6, -11); b(6, y + 1, -11, laine(4)); b(12, y + 1, -10, TONNEAU);
        lampe(8, RUE + 5, -11, 0); lampe(8, RUE + 5, -8, 0);
        // Le toit, et son escalier dehors.
        escalier(14, RUE, -8, N, 2, 6, Material.WOOD_STAIRS, CHENE); boite(14, ETAGE, -14, 15, ETAGE, -14, CHENE); boite(14, h, -15, 15, h, -15, CLOTURE); boite(14, ETAGE, -15, 15, ETAGE, -15, CHENE); b(16, ETAGE, -14, CHENE); b(16, h, -14, CLOTURE);
        semer(h, TONNEAU, 5, -8, 11, -12, 10, -12, 4, -7); semer(h, FOIN, 7, -13, 12, -7); semer(h, CITROUILLE, 8, -9); b(6, h, -8, ETABLI); b(11, h, -9, CHAUDRON); b(8, h, -7, LUEUR);
    }

    void sherif() {
        int y = RUE + 1;
        piece(-14, 6, -6, 14, RUE, 5, parquet(SAPIN, CHENE), NOYER, terre(11), POTEAU);
        boite(-14, RUE + 6, 6, -6, RUE + 6, 14, SAPIN); facade(-14, -6, 6, RUE + 6, 2, terre(11), terre(0));
        for (int[] p : new int[][] { { 0, 0 }, { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } }) b(-10 + p[0], RUE + 7 + p[1], 6, OR);
        auvent(-14, -6, 1, RUE + 5, false);
        ouvrir(-10, 6, -9, 6, RUE, 4); ouvrir(-8, 14, -7, 14, RUE, 3); vitrine(-13, -12, 6, y + 1);
        // La cellule, sa grille ouverte ; le mur du fond s'ouvre sur la ruelle.
        for (int x = -13; x <= -10; x++) for (int k = 0; k < 5; k++) b(x, y + k, 11, GRILLE); for (int z = 12; z <= 13; z++) for (int k = 0; k < 5; k++) b(-10, y + k, z, GRILLE); boite(-11, y, 11, -11, y + 2, 11, AIR);
        b(-13, y, 13, FOIN); b(-13, y, 12, CHAUDRON);
        boite(-13, y, 8, -11, y, 8, NOYER); b(-13, y + 1, 8, pot(9)); chaise(-12, y, 9, Material.WOOD_STAIRS, S); rayons(-7, 9, -7, 11, y, 3); semer(y, LIVRES, -7, 8, -13, 10); semer(y, TONNEAU, -7, 7, -9, 13, -13, 7); b(-9, y, 10, de(Material.JUKEBOX)); coffre(-9, y, 12, N); b(-7, y, 12, ETABLI);
        lampe(-10, RUE + 5, 8, 0); lampe(-8, RUE + 5, 12, 0);
    }

    void banque() {
        int y = RUE + 1;
        piece(-3, 6, 5, 14, RUE, 5, damier(QUARTZ, terre(15)), TAILLE, terre(4), QUARTZ);
        boite(-3, RUE + 6, 6, 5, RUE + 6, 14, TAILLE); facade(-3, 5, 6, RUE + 6, 2, terre(4), QUARTZ); b(1, RUE + 8, 6, OR); b(1, RUE + 7, 6, OR);
        auvent(-3, 5, 1, RUE + 5, false);
        ouvrir(0, 6, 2, 6, RUE, 4); ouvrir(-3, 8, -3, 9, RUE, 3);
        // Les guichets, puis la chambre forte.
        for (int x = -2; x <= 4; x++) for (int k = 0; k < 5; k++) b(x, y + k, 11, de(Material.IRON_BLOCK)); boite(-1, y, 11, 0, y + 2, 11, AIR);
        for (int x = 2; x <= 4; x++) { b(x, y, 9, QUARTZ); b(x, y + 1, 9, GRILLE); }
        semer(y, OR, 3, 13, 4, 13, 1, 13, -2, 13); b(3, y + 1, 13, OR); semer(y, de(Material.EMERALD_BLOCK), 2, 13, -1, 13, 4, 7); semer(y, de(Material.IRON_BLOCK), -2, 12, -2, 7); coffre(0, y, 13, N); b(4, y, 10, LIVRES); b(-2, y, 10, LIVRES); b(4, y, 8, FEUILLE); b(-1, y, 7, FEUILLE);
        lampe(1, RUE + 5, 8, 0); lampe(1, RUE + 5, 12, 0);
    }

    // La forge, ouverte sur la rue.
    void forge() {
        int y = RUE + 1;
        piece(8, 6, 16, 14, RUE, 5, (x, z) -> c.palette(x, z, .3, PAVE, TAILLE, PAVE), PAVE, BRIQUE, TONNEAU);
        boite(8, RUE + 6, 6, 16, RUE + 6, 14, SAPIN); facade(8, 16, 6, RUE + 6, 2, BRIQUE, POTEAU);
        auvent(8, 16, 1, RUE + 5, false);
        boite(9, y, 6, 15, y + 3, 6, AIR); boite(12, y, 6, 12, y + 3, 6, TONNEAU); ouvrir(9, 14, 10, 14, RUE, 3); ouvrir(16, 11, 16, 12, RUE, 3);
        cheminee(13, y, 13, S, 5, true);
        semer(y, ENCLUME, 12, 9, 10, 10, 15, 8); semer(y, CHAUDRON, 14, 10, 9, 8); semer(y, de(Material.FURNACE, 4), 15, 10); semer(y, CHARBON, 15, 7, 9, 12, 11, 11); semer(y, FOIN, 9, 7, 11, 7); semer(y, ETABLI, 9, 10, 15, 9); semer(y, de(Material.IRON_BLOCK), 14, 7); b(10, y, 13, TONNEAU);
        lampe(12, RUE + 5, 10, 0);
    }

    // ---------- dehors ----------

    void rue() {
        int y = RUE + 1;
        for (int x = -19; x <= 19; x++) for (int z = -3; z <= 3; z++) if (c.vide(x, y, z)) b(x, RUE, z, c.palette(x, z, .25, TERRE, TERRE, de(Material.GRAVEL), TERRE));
        for (int x = -13; x <= 15; x += 2) for (int s = -1; s <= 1; s += 2) if (Math.floorMod(x, 4) == (s < 0 ? 1 : 3)) applique(x, y + 2, s * 5, s < 0 ? S : N);
        // Le puits, au milieu.
        c.anneau(2, y, 0, .8, 1.6, PAVE); b(2, RUE, 0, de(Material.STATIONARY_WATER)); for (int s = -1; s <= 1; s += 2) boite(2 + s, y + 1, 0, 2 + s, y + 2, 0, CLOTURE); boite(0, y + 3, -1, 4, y + 3, 1, DALLE); b(2, y + 2, 0, LUEUR);
        // Le château d'eau, au bout de la rue : on passe entre ses pieds.
        for (int a = -1; a <= 1; a += 2) for (int o = -1; o <= 1; o += 2) boite(-17 + a * 2, y, o * 2, -17 + a * 2, y + 7, o * 2, TONNEAU);
        for (int s = -1; s <= 1; s += 2) { boite(-18, y + 4, s * 2, -16, y + 4, s * 2, de(Material.LOG, 5)); boite(-17 + s * 2, y + 4, -1, -17 + s * 2, y + 4, 1, de(Material.LOG, 9)); }
        c.disque(-17, y + 8, 0, 3.9, SAPIN); for (int k = 9; k <= 13; k++) { boolean cercle = k == 9 || k == 13; c.anneau(-17, y + k, 0, 2.4, 3.6, cercle ? POTEAU : CHENE); }
        new Bati(c, -17, 0, 0, 1, 0, 0, 1).cone(0, 0, 4.3, y + 14, .9, SAPIN, DALLE); b(-17, y + 7, 0, LUEUR);
        semer(y, TONNEAU, -9, 2, 6, -2, 7, -2, -12, -3, 11, 2, 16, 3, -18, -5); semer(y, FOIN, -13, 2, 12, -3, 17, 3, 9, 2, -5, -3); semer(y, CITROUILLE, -3, 3, 14, -2); b(17, y + 1, 3, FOIN); semer(y, CHAUDRON, -10, -3, 6, 3);
        // La charrette.
        for (int x = 8; x <= 10; x++) for (int z = -1; z <= 0; z++) b(x, y, z, DALLE); for (int x : new int[] { 8, 10 }) for (int z : new int[] { -2, 1 }) b(x, y, z, de(Material.TRAP_DOOR, z < 0 ? 4 : 5)); b(8, y + 1, 0, FOIN); b(9, y + 1, -1, TONNEAU);
        for (int[] p : new int[][] { { -10, -2 }, { 14, 3 }, { -4, 4 }, { 7, 4 }, { 2, -5 }, { 17, -5 }, { -16, 5 } }) { boite(p[0], y, p[1], p[0], y + 2, p[1], CLOTURE); b(p[0], y + 3, p[1], LUEUR); }
    }

    // Les ruelles et les deux bouts : le cimetière, l'enclos.
    void abords() {
        int y = RUE + 1;
        for (int[] p : new int[][] { { -18, -8 }, { -16, -8 }, { -18, -11 }, { -16, -11 }, { -18, -14 } }) { b(p[0], y, p[1], de(Material.COBBLE_WALL)); b(p[0], y + 1, p[1], de(Material.COBBLE_WALL, 1)); b(p[0], RUE, p[1] + 1, de(Material.DIRT, 2)); }
        for (int x = -19; x <= -16; x++) { b(x, y, 7, CLOTURE); b(x, y, 13, CLOTURE); } for (int z = 8; z <= 12; z++) if (z != 10) b(-16, y, z, CLOTURE); b(-16, y, 10, AIR); b(-17, y, 13, AIR);
        semer(y, FOIN, -19, 8, -19, 9, -17, 12, 0, 16, -16, 16); b(-19, y + 1, 8, FOIN); b(-17, y, 8, CHAUDRON);
        semer(y, TONNEAU, -12, -16, -2, -17, 1, -7, 8, -16, -4, 10, 4, 16, 12, 16, 18, 8, 18, -7, 17, 14); semer(y, CITROUILLE, -8, -17, 5, -16, 7, 13, -10, 16, 18, 9); semer(y, ETABLI, 0, -9, -13, 17, 9, 17); semer(y, CHARBON, 18, -9, 17, -3, 18, 4); semer(y, laine(0), -7, 17, 13, -16);
        b(8, y + 1, -16, TONNEAU); b(18, y + 1, 8, TONNEAU);
        for (int[] p : new int[][] { { -17, -16 }, { -1, -16 }, { 17, -12 }, { -5, 13 }, { 6, 9 }, { -15, 15 }, { 18, 12 }, { 3, 17 }, { -18, 5 }, { 1, -5 } }) { if (!c.vide(p[0], y, p[1])) continue; b(p[0], y, p[1], CLOTURE); b(p[0], y + 1, p[1], CLOTURE); b(p[0], y + 2, p[1], LUEUR); }
    }
}
