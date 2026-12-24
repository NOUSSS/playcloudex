package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Material;

// Le manoir des jeux de cache-cache (Murder, Prop Hunt) : cave, rez-de-chaussée, étage et combles, deux tours à
// escalier, un jardin clos, et des passages secrets (PASSAGES) qu'un clic droit ouvre un instant (Passages).
// La façade regarde vers z négatif. Une pièce se donne avec ses murs : deux pièces voisines ont chacune le sien.
final class Manoir {
    static final int CAVE = 57, RDC = Chantier.SOL, ETAGE = 70, COMBLES = 76, TOIT = 83;   // les sols ; on marche un bloc plus haut
    static final int MX = 26, MZ = 17;                 // les façades
    static final int JX = 38, JZ = 33;                 // le mur du jardin
    static final int[] DX = { 1, -1, 0, 0 }, DZ = { 0, 0, 1, -1 };   // est, ouest, sud, nord
    static final int E = 0, O = 1, S = 2, N = 3;

    // Une porte cachée : ces deux blocs l'un sur l'autre, le bas en (x, y, z).
    record Passage(int x, int y, int z, String ou) { }
    static final Passage[] PASSAGES = {
        new Passage(-13, RDC + 1, -6, "bibliothèque"), new Passage(-13, ETAGE + 1, -6, "chambre du maître"), new Passage(-13, CAVE + 1, -6, "réserve"),
        new Passage(13, RDC + 1, -6, "salon"), new Passage(13, ETAGE + 1, -6, "chambre d'amis"),
        new Passage(21, RDC + 1, 14, "bureau"), new Passage(21, ETAGE + 1, 14, "cabinet de curiosités"), new Passage(21, CAVE + 1, 14, "cave à vin"),
        new Passage(-24, CAVE + 1, 16, "laboratoire"),   // le tunnel du mausolée
    };

    static final int[] HALL = { 0, RDC + 1, -11 }, CACHOT = { 13, CAVE + 1, -1 };   // le milieu du hall ; la petite pièce à grille de la cave

    static final B BRIQUE = de(Material.BRICK), TAILLE = de(Material.SMOOTH_BRICK), MOUSSE = de(Material.SMOOTH_BRICK, 1), FENDUE = de(Material.SMOOTH_BRICK, 2), GRAVEE = de(Material.SMOOTH_BRICK, 3),
        ARDOISE = de(Material.STAINED_CLAY, 9), NOYER = de(Material.WOOD, 5), SAPIN = de(Material.WOOD, 1), CHENE = de(Material.WOOD), BOULEAU = de(Material.WOOD, 2), ACAJOU = de(Material.WOOD, 3), POTEAU = de(Material.LOG_2, 1),
        LIVRES = de(Material.BOOKSHELF), VITRE = de(Material.THIN_GLASS), LUEUR = de(Material.GLOWSTONE), BARRE = de(Material.DARK_OAK_FENCE), GRILLE = de(Material.IRON_FENCE), FEUILLE = de(Material.LEAVES, 4), IF = de(Material.LEAVES, 5),
        TONNEAU = de(Material.LOG, 1), COUCHE = de(Material.LOG, 5), FOIN = de(Material.HAY_BLOCK), ETABLI = de(Material.WORKBENCH), CITROUILLE = de(Material.PUMPKIN), CHAUDRON = de(Material.CAULDRON), ENCLUME = de(Material.ANVIL),
        TOILE = de(Material.WEB), QUARTZ = de(Material.QUARTZ_BLOCK), PILIER = de(Material.QUARTZ_BLOCK, 2), CHARBON = de(Material.COAL_BLOCK), PAVE = de(Material.COBBLESTONE), GATEAU = de(Material.CAKE_BLOCK);

    final Chantier c;
    private final List<int[]> pieces = new ArrayList<>();

    private Manoir(Chantier c) { this.c = c; }

    static void construire(Chantier c) {
        Manoir m = new Manoir(c);
        m.ile(); m.jardin(); m.murs(); m.cave(); m.rez(); m.etage(); m.combles(); m.toit(); m.tours(); m.passages(); m.facade();
        for (int[] p : m.pieces) m.appliques(p[0], p[1], p[2], p[3], p[4]);
        if (places.isEmpty()) places = m.parcourir();
    }

    // ---------- outils ----------

    static B laine(int d) { return de(Material.WOOL, d); }
    static B terre(int d) { return de(Material.STAINED_CLAY, d); }
    static B vitrail(int d) { return de(Material.STAINED_GLASS_PANE, d); }

    void b(int x, int y, int z, B b) { c.bloc(x, y, z, b); }
    void boite(int x0, int y0, int z0, int x1, int y1, int z1, B b) { c.boite(x0, y0, z0, x1, y1, z1, b); }

    interface Sol { B en(int x, int z); }

    // Une pièce et ses murs : plinthe de bois, papier peint, poutre en haut, poteaux aux coins.
    void piece(int x0, int z0, int x1, int z1, int y, int haut, Sol sol, B plinthe, B papier, B poutre) {
        pieces.add(new int[] { x0, z0, x1, z1, y });
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) {
            boolean mur = x == x0 || x == x1 || z == z0 || z == z1, coin = (x == x0 || x == x1) && (z == z0 || z == z1);
            b(x, y, z, sol.en(x, z));
            for (int h = 1; h <= haut; h++) b(x, y + h, z, !mur ? AIR : coin ? poutre : h == 1 ? plinthe : h == haut ? poutre : papier);
        }
    }

    static Sol uni(B b) { return (x, z) -> b; }
    static Sol damier(B a, B b) { return (x, z) -> (x + z & 1) == 0 ? a : b; }
    static Sol parquet(B a, B b) { return (x, z) -> Math.floorMod(x, 4) < 2 ? a : b; }

    // Un passage ouvert dans un mur, avec son linteau.
    void ouvrir(int x0, int z0, int x1, int z1, int y, int h) {
        boite(x0, y + 1, z0, x1, y + h, z1, AIR);
        boolean enX = x1 - x0 > z1 - z0;   // le mur suit x
        if (enX) for (int z = z0; z <= z1; z++) { b(x0, y + h, z, de(Material.DARK_OAK_STAIRS, 5)); b(x1, y + h, z, de(Material.DARK_OAK_STAIRS, 4)); }
        else for (int x = x0; x <= x1; x++) { b(x, y + h, z0, de(Material.DARK_OAK_STAIRS, 7)); b(x, y + h, z1, de(Material.DARK_OAK_STAIRS, 6)); }
    }

    // Une rangée de poutres au plafond, dans le sens de z, tous les quatre blocs.
    void poutres(int x0, int z0, int x1, int z1, int y) { for (int x = x0 + 3; x < x1 - 1; x += 4) for (int z = z0; z <= z1; z++) if (c.vide(x, y, z)) b(x, y, z, de(Material.LOG_2, 9)); }

    void tapis(int x0, int z0, int x1, int z1, int y, int fond, int bord) {
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (c.vide(x, y, z)) b(x, y, z, de(Material.CARPET, x == x0 || x == x1 || z == z0 || z == z1 ? bord : fond));
    }

    // Le dossier est du côté d.
    void chaise(int x, int y, int z, Material m, int d) { b(x, y, z, de(m, d)); }

    void table(int x0, int z0, int x1, int z1, int y, int nappe) {
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) b(x, y, z, nappe < 0 ? de(Material.WOOD_STEP, 13) : NOYER);
        if (nappe >= 0) for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) b(x, y + 1, z, de(Material.CARPET, nappe));
    }

    void gueridon(int x, int y, int z, B dessus) { b(x, y, z, BARRE); b(x, y + 1, z, dessus); }

    static B pot(int plante) { return de(Material.FLOWER_POT, plante); }

    // Tête du lit du côté d, le pied devant.
    void lit(int x, int y, int z, int d) {
        int s = new int[] { 3, 1, 0, 2 }[d];
        b(x, y, z, de(Material.BED_BLOCK, s | 8)); b(x - DX[d], y, z - DZ[d], de(Material.BED_BLOCK, s));
    }

    void torche(int x, int y, int z, int vers) { b(x, y, z, de(Material.TORCH, vers + 1)); }

    // Suspendu sous (x, y, z) : une chaîne, puis une couronne de bougies.
    void lustre(int x, int y, int z, int chaine, int r) {
        for (int k = 0; k < chaine; k++) b(x, y - k, z, BARRE);
        int h = y - chaine;
        b(x, h, z, LUEUR);
        for (int d = 0; d < 4; d++) for (int k = 1; k <= r; k++) { b(x + DX[d] * k, h, z + DZ[d] * k, BARRE); if (k == r) b(x + DX[d] * k, h + 1, z + DZ[d] * k, de(Material.TORCH, 5)); }
        if (r > 1) for (int a = -1; a <= 1; a += 2) for (int o = -1; o <= 1; o += 2) { b(x + a, h, z + o, BARRE); b(x + a, h + 1, z + o, de(Material.TORCH, 5)); }
    }

    // Des appliques sur les murs dégagés d'une pièce, tous les quatre blocs.
    void appliques(int x0, int z0, int x1, int z1, int y) {
        for (int x = x0 + 2; x <= x1 - 2; x++) if (Math.floorMod(x - x0, 4) == 2) { applique(x, y + 3, z0 + 1, S); applique(x, y + 3, z1 - 1, N); }
        for (int z = z0 + 3; z <= z1 - 3; z++) if (Math.floorMod(z - z0, 5) == 3) { applique(x0 + 1, y + 3, z, E); applique(x1 - 1, y + 3, z, O); }
    }

    // Jamais sur du verre, de la laine ou des livres, ni devant une ouverture.
    private void applique(int x, int y, int z, int vers) {
        int mur = c.id(x - DX[vers], y, z - DZ[vers]);
        if (c.vide(x, y, z) && c.vide(x, y - 1, z) && (mur == Material.STAINED_CLAY.getId() || mur == Material.SMOOTH_BRICK.getId() || mur == Material.COBBLESTONE.getId() || mur == Material.BRICK.getId() || mur == Material.WOOL.getId() && !c.vide(x - DX[vers], y - 2, z - DZ[vers]) && c.id(x - DX[vers], y + 2, z - DZ[vers]) == Material.LOG_2.getId())) torche(x, y, z, vers);
    }

    void coffre(int x, int y, int z, int vers) { b(x, y, z, de(Material.CHEST, face(vers))); }
    static int face(int d) { return new int[] { 5, 4, 3, 2 }[d]; }

    void rayons(int x0, int z0, int x1, int z1, int y, int haut) { boite(x0, y, z0, x1, y + haut - 1, z1, LIVRES); }

    // Une armoire contre un mur : deux portes de bois sombre sous une corniche.
    void armoire(int x, int y, int z, int large, boolean enX) {
        for (int k = 0; k < large; k++) for (int h = 0; h < 3; h++) b(enX ? x + k : x, y + h, enX ? z : z + k, h == 2 ? de(Material.WOOD_STEP, 5) : k % 2 == 0 ? POTEAU : NOYER);
    }

    // Une cheminée de pierre, adossée au mur du côté d ; feu : allumée.
    void cheminee(int x, int y, int z, int d, int haut, boolean feu) {
        int px = DZ[d] != 0 ? 1 : 0, pz = 1 - px;
        for (int k = -2; k <= 2; k++) for (int h = 0; h < haut; h++) b(x + px * k, y + h, z + pz * k, Math.abs(k) == 2 ? TAILLE : h == 2 ? GRAVEE : h > 2 ? BRIQUE : AIR);
        for (int k = -2; k <= 2; k++) b(x + px * k - DX[d], y + 2, z + pz * k - DZ[d], de(Material.STEP, 13));
        for (int k = -1; k <= 1; k++) { b(x + px * k + DX[d], y, z + pz * k + DZ[d], BRIQUE); b(x + px * k + DX[d], y + 1, z + pz * k + DZ[d], BRIQUE); b(x + px * k, y - 1, z + pz * k, de(Material.NETHERRACK)); if (feu) b(x + px * k, y, z + pz * k, k == 0 ? de(Material.FIRE) : de(Material.LOG, px == 1 ? 5 : 9)); else b(x + px * k, y, z + pz * k, k == 0 ? CHAUDRON : AIR); }
        b(x + px * 2 - DX[d], y + 3, z + pz * 2 - DZ[d], pot(1)); b(x - px * 2 - DX[d], y + 3, z - pz * 2 - DZ[d], pot(6));
    }

    // Une fenêtre dans la façade du côté d : verre dehors, embrasure et rideaux dedans.
    void fenetre(int x, int y, int z, int d, int demi, int haut, int rideau) {
        int px = DZ[d] != 0 ? 1 : 0, pz = 1 - px;
        for (int k = -demi - 1; k <= demi + 1; k++) for (int h = -1; h <= haut; h++) {
            boolean cadre = Math.abs(k) > demi || h < 0 || h == haut;
            b(x + px * k, y + h, z + pz * k, !cadre ? (h == haut - 1 && haut > 2 ? vitrail(k == 0 ? 14 : 4) : VITRE) : h == haut && k == 0 ? GRAVEE : h >= 0 && h < haut ? BRIQUE : TAILLE);
            if (!cadre) b(x + px * k - DX[d], y + h, z + pz * k - DZ[d], AIR);
        }
        for (int k = -demi - 1; k <= demi + 1; k++) { b(x + px * k + DX[d], y - 1, z + pz * k + DZ[d], de(Material.SMOOTH_STAIRS, 4 | (d ^ 1))); b(x + px * k + DX[d], y + haut, z + pz * k + DZ[d], de(Material.STEP, 5)); }
        for (int s = -1; s <= 1; s += 2) for (int h = 0; h < haut; h++) b(x + px * s * (demi + 1) - DX[d], y + h, z + pz * s * (demi + 1) - DZ[d], laine(rideau));
    }

    // ---------- dehors ----------

    void ile() {
        c.racine(0, RDC - 1, 0, 58, 40, de(Material.DIRT), de(Material.STONE));
        c.disque(0, RDC, 0, 60, (x, z, d) -> d > 57 + c.bruit(x * .15, z * .15) * 5 - 2 ? null : c.palette(x, z, .09, de(Material.GRASS), de(Material.GRASS), de(Material.DIRT, 2), de(Material.GRASS), de(Material.DIRT, 1)));
        // Le bois autour du mur, serré et sombre.
        for (int k = 0; k < 230; k++) {
            double a = c.hasard.nextDouble() * Math.PI * 2, r = 42 + c.hasard.nextDouble() * 14;
            int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
            if (Math.abs(x) < JX + 4 && Math.abs(z) < JZ + 4 || Math.abs(x) < 4 && z < 0 || c.vide(x, RDC, z) || !c.vide(x, RDC + 1, z)) continue;
            if (k % 3 == 0) c.chene(x, RDC + 1, z, 5 + c.hasard.nextInt(3), Material.LOG_2, 1, Material.LEAVES_2, 1); else c.sapin(x, RDC + 1, z, 9 + c.hasard.nextInt(7), false);
        }
    }

    void jardin() {
        for (int x = -JX; x <= JX; x++) for (int z = -JZ; z <= JZ; z++) {
            boolean mur = Math.abs(x) == JX || Math.abs(z) == JZ;
            boite(x, RDC + 1, z, x, RDC + 24, z, AIR);
            if (mur) {
                boolean pilier = Math.floorMod(x, 6) == 2 && Math.abs(z) == JZ || Math.floorMod(z, 6) == 3 && Math.abs(x) == JX || Math.abs(x) == JX && Math.abs(z) == JZ;
                for (int h = 1; h <= (pilier ? 6 : 3); h++) b(x, RDC + h, z, h == 6 ? de(Material.STEP, 5) : c.alea(x * 7 + h, z) < .3 ? MOUSSE : TAILLE);
                if (!pilier) for (int h = 4; h <= 5; h++) b(x, RDC + h, z, GRILLE);
            } else if (Math.abs(x) == JX - 1 || Math.abs(z) == JZ - 1) boite(x, RDC + 1, z, x, RDC + 2, z, IF);
        }
        // L'allée, de la grille à la porte, autour du bassin.
        for (int z = -JZ; z <= -MZ - 1; z++) for (int x = -2; x <= 2; x++) b(x, RDC, z, c.alea(x, z) < .2 ? PAVE : de(Material.GRAVEL));
        c.anneau(0, RDC, -26, 3.4, 6.2, de(Material.GRAVEL));
        boite(-2, RDC + 1, -JZ + 1, 2, RDC + 2, -JZ + 1, AIR);
        for (int s = -1; s <= 1; s += 2) { boite(s * 3, RDC + 1, -JZ, s * 3, RDC + 7, -JZ, TAILLE); b(s * 3, RDC + 8, -JZ, LUEUR); b(s * 3, RDC + 9, -JZ, de(Material.STEP, 5)); }
        boite(-2, RDC + 1, -JZ, 2, RDC + 6, -JZ, GRILLE); boite(-2, RDC + 7, -JZ, 2, RDC + 7, -JZ, TAILLE);
        c.anneau(0, RDC + 1, -26, 2.3, 3.4, TAILLE); c.disque(0, RDC, -26, 2.4, TAILLE); c.disque(0, RDC + 1, -26, 2.2, de(Material.STATIONARY_WATER));
        boite(0, RDC + 1, -26, 0, RDC + 3, -26, PILIER); for (int d = 0; d < 4; d++) b(DX[d], RDC + 3, -26 + DZ[d], de(Material.QUARTZ_STAIRS, 4 | (d ^ 1))); b(0, RDC + 4, -26, QUARTZ);
        // Le tour de la maison, et les allées qui mènent aux coins du jardin.
        for (int x = -MX - 5; x <= MX + 5; x++) for (int z = -MZ - 5; z <= MZ + 5; z++) if (Math.abs(x) > MX + 2 || Math.abs(z) > MZ + 2) if (Math.abs(x) <= MX + 4 && Math.abs(z) <= MZ + 4 && c.alea(x, z) > .12) b(x, RDC, z, de(Material.GRAVEL));
        // Des ifs taillés le long de l'allée.
        for (int s = -1; s <= 1; s += 2) for (int x : new int[] { 9, 15, 21 }) { b(s * x, RDC + 1, -24, de(Material.LOG_2, 1)); boite(s * x - 1, RDC + 1, -25, s * x + 1, RDC + 2, -23, IF); boite(s * x, RDC + 3, -24, s * x, RDC + 4, -24, IF); }
        for (int s = -1; s <= 1; s += 2) for (int x = 8; x <= 24; x++) { b(s * x, RDC, -28, de(Material.GRASS)); b(s * x, RDC + 1, -28, de(Material.RED_ROSE, x % 3 == 0 ? 4 : x % 3 == 1 ? 0 : 8)); }
        for (int[] l : new int[][] { { -7, -22 }, { 7, -22 }, { -31, -5 }, { 31, -5 }, { -20, 23 }, { 9, 23 }, { 33, 14 }, { -33, 10 }, { 32, -28 }, { -32, -28 } }) lampadaire(l[0], l[1]);
        for (int[] p : new int[][] { { -5, -20, S }, { 5, -20, S }, { -32, 2, O }, { 32, 6, E } }) banc(p[0], p[1], p[2]);
        kiosque(-30, -24); ecurie(); serre(); cimetiere(); labyrinthe();
        for (int k = 0; k < 420; k++) { int x = c.hasard.nextInt(2 * JX - 3) - JX + 2, z = c.hasard.nextInt(2 * JZ - 3) - JZ + 2; if (c.vide(x, RDC + 1, z) && c.id(x, RDC, z) == Material.GRASS.getId()) b(x, RDC + 1, z, k % 9 == 0 ? de(Material.RED_ROSE, k % 7) : de(Material.LONG_GRASS, k % 4 == 0 ? 2 : 1)); }
    }

    void lampadaire(int x, int z) { b(x, RDC + 1, z, de(Material.COBBLE_WALL)); b(x, RDC + 2, z, BARRE); b(x, RDC + 3, z, BARRE); b(x, RDC + 4, z, LUEUR); b(x, RDC + 5, z, de(Material.WOOD_STEP, 5)); }

    void banc(int x, int z, int dossier) { int px = DZ[dossier] != 0 ? 1 : 0; for (int k = -1; k <= 1; k++) chaise(x + px * k, RDC + 1, z + (1 - px) * k, Material.SPRUCE_WOOD_STAIRS, dossier); }

    // Un kiosque à musique, ouvert de tous les côtés.
    void kiosque(int x, int z) {
        c.disque(x, RDC, z, 4.4, (a, o, d) -> d > 3.5 ? TAILLE : damier(BOULEAU, SAPIN).en(a, o));
        for (int k = 0; k < 8; k++) { int a = x + (int) Math.round(Math.cos(k * Math.PI / 4) * 4), o = z + (int) Math.round(Math.sin(k * Math.PI / 4) * 4); boite(a, RDC + 1, o, a, RDC + 4, o, k % 2 == 0 ? BARRE : POTEAU); }
        for (int k = 0; k < 4; k++) c.anneau(x, RDC + 5 + k, z, Math.max(0, 3.2 - k * 1.3), 5 - k * 1.3, k == 0 ? TAILLE : ARDOISE);
        b(x, RDC + 9, z, BARRE); b(x, RDC + 4, z, LUEUR); b(x, RDC + 5, z, BARRE); b(x, RDC + 6, z, BARRE); b(x, RDC + 7, z, BARRE); b(x, RDC + 8, z, ARDOISE);
        b(x - 2, RDC + 1, z + 1, de(Material.JUKEBOX)); b(x + 2, RDC + 1, z - 1, de(Material.NOTE_BLOCK)); b(x + 1, RDC + 1, z + 2, TONNEAU);
    }

    // L'écurie : trois stalles et leur foin, ouverte sur le jardin.
    void ecurie() {
        int x0 = 26, x1 = 36, z0 = -26, z1 = -20;
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) {
            boolean fond = z == z0 || x == x0 || x == x1;
            b(x, RDC, z, c.alea(x, z) < .5 ? de(Material.DIRT, 1) : de(Material.GRAVEL));
            if (fond) for (int h = 1; h <= 4; h++) b(x, RDC + h, z, h == 1 ? PAVE : (x == x0 || x == x1) && (z == z0 || z == z1) || x == 31 ? TONNEAU : SAPIN);
        }
        for (int x : new int[] { x0, 29, 33, x1 }) { boite(x, RDC + 1, z1, x, RDC + 4, z1, TONNEAU); if (x > x0 && x < x1) boite(x, RDC + 1, z0 + 1, x, RDC + 1, z0 + 3, de(Material.SPRUCE_FENCE)); }
        for (int k = 0; k <= 4; k++) { boite(x0 - 1, RDC + 5 + k, z0 - 1 + k, x1 + 1, RDC + 5 + k, z0 - 1 + k, de(Material.SPRUCE_WOOD_STAIRS, 2)); boite(x0 - 1, RDC + 5 + k, z1 + 1 - k, x1 + 1, RDC + 5 + k, z1 + 1 - k, de(Material.SPRUCE_WOOD_STAIRS, 3)); if (k > 0 && k < 4) for (int x : new int[] { x0, x1 }) boite(x, RDC + 4 + k, z0 - 1 + k, x, RDC + 4 + k, z1 + 1 - k, SAPIN); }
        boite(x0, RDC + 5, z0, x1, RDC + 5, z1, de(Material.WOOD_STEP, 9));
        for (int[] p : new int[][] { { 27, -25, 1 }, { 28, -25, 2 }, { 35, -25, 1 }, { 35, -24, 1 }, { 31, -25, 1 } }) for (int h = 1; h <= p[2]; h++) b(p[0], RDC + h, p[1], FOIN);
        b(27, RDC + 1, -21, CHAUDRON); b(35, RDC + 1, -21, TONNEAU); b(32, RDC + 1, -25, ENCLUME); b(27, RDC + 3, -22, LUEUR); b(35, RDC + 4, -22, LUEUR); b(31, RDC + 4, -24, LUEUR);
        b(24, RDC + 1, -19, FOIN); b(23, RDC + 1, -21, CITROUILLE); b(37 - 1, RDC + 1, -17, FOIN); b(35, RDC + 1, -17, TONNEAU);
    }

    // La serre : du verre, des plates-bandes, un arbre au milieu.
    void serre() {
        int x0 = 17, x1 = 35, z0 = 22, z1 = 30;
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) {
            boolean mur = x == x0 || x == x1 || z == z0 || z == z1, montant = (x - x0) % 3 == 0 && (z == z0 || z == z1) || (z - z0) % 4 == 0 && (x == x0 || x == x1);
            b(x, RDC, z, damier(TAILLE, MOUSSE).en(x, z));
            if (mur) { b(x, RDC + 1, z, TAILLE); for (int h = 2; h <= 4; h++) b(x, RDC + h, z, montant ? de(Material.QUARTZ_BLOCK) : de(Material.STAINED_GLASS, 0)); b(x, RDC + 5, z, QUARTZ); }
        }
        for (int k = 0; k <= 4; k++) for (int x = x0; x <= x1; x++) for (int z : new int[] { z0 + k, z1 - k }) { b(x, RDC + 5 + (k + 1) / 2, z, (x - x0) % 6 == 0 || k == 4 ? QUARTZ : de(Material.GLASS)); if ((x == x0 || x == x1) && k > 2) b(x, RDC + 6, z, de(Material.GLASS)); }
        boite(x0, RDC + 1, 26, x0, RDC + 3, 27, AIR); boite(25, RDC + 1, z0, 26, RDC + 3, z0, AIR);
        for (int z : new int[] { 24, 28 }) for (int x = x0 + 3; x <= x1 - 3; x++) if (x < 24 || x > 27) { b(x, RDC, z, de(Material.DIRT)); b(x, RDC + 1, z, x % 5 == 0 ? CITROUILLE : x % 5 == 2 ? de(Material.MELON_BLOCK) : x % 2 == 0 ? FEUILLE : de(Material.RED_ROSE, Math.floorMod(x, 8))); }
        for (int x : new int[] { 33, 20 }) { b(x, RDC + 1, 26, CHAUDRON); b(x + 1, RDC + 1, 29, TONNEAU); }
        b(34, RDC + 1, 23, ETABLI); b(34, RDC + 1, 25, FOIN); b(18, RDC + 1, 29, FOIN); b(18, RDC + 1, 23, CITROUILLE); b(19, RDC + 1, 23, pot(9)); b(26, RDC + 1, 29, pot(11));
        for (int x : new int[] { 21, 26, 31 }) { b(x, RDC + 6, 26, BARRE); b(x, RDC + 5, 26, LUEUR); }
    }

    // Le cimetière, et le mausolée d'où un tunnel mène à la cave.
    void cimetiere() {
        for (int x = -36; x <= -22; x++) for (int z = 14; z <= 31; z++) if (c.alea(x, z) < .5) b(x, RDC, z, c.alea(z, x) < .5 ? de(Material.DIRT, 2) : de(Material.DIRT, 1));
        for (int i = 0; i < 9; i++) {
            int x = -35 + i % 3 * 4, z = 10 + i / 3 * 4;
            if (i == 4 || z > 17) continue;
            b(x, RDC + 1, z, de(Material.COBBLE_WALL, i & 1)); b(x, RDC + 2, z, i % 2 == 0 ? de(Material.STEP, 5) : de(Material.COBBLE_WALL)); b(x, RDC, z + 1, de(Material.DIRT, 1)); b(x, RDC, z + 2, de(Material.DIRT, 1));
            if (i % 3 == 0) b(x, RDC + 1, z + 1, de(Material.RED_ROSE, 0));
        }
        int x0 = -35, x1 = -29, z0 = 23, z1 = 30;
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) {
            boolean mur = x == x0 || x == x1 || z == z0 || z == z1, coin = (x == x0 || x == x1) && (z == z0 || z == z1);
            b(x, RDC, z, TAILLE);
            for (int h = 1; h <= 4; h++) b(x, RDC + h, z, coin ? PILIER : mur ? (h == 4 ? GRAVEE : c.alea(x + h * 5, z) < .3 ? MOUSSE : TAILLE) : AIR);
            b(x, RDC + 5, z, TAILLE);
        }
        for (int k = 0; k < 3; k++) boite(x0 + k, RDC + 6 + k, z0, x1 - k, RDC + 6 + k, z1, k == 2 ? TAILLE : ARDOISE);
        boite(-33, RDC + 1, z0, -33, RDC + 3, z0, AIR); boite(-34, RDC + 3, 26, -34, RDC + 3, 26, AIR); torche(-34, RDC + 3, 26, E); torche(-30, RDC + 3, 26, O);
        b(-34, RDC + 1, 29, de(Material.STEP, 5)); b(-34, RDC + 1, 28, de(Material.STEP, 5)); b(-30, RDC + 1, 24, pot(9)); b(-34, RDC + 1, 24, TOILE);
        // Le puits, dans le jardin de derrière.
        c.anneau(-24, RDC + 1, 27, 1.2, 1.9, MOUSSE); c.disque(-24, RDC, 27, 1.1, de(Material.STATIONARY_WATER));
        for (int s = -1; s <= 1; s += 2) boite(-24 + 2 * s, RDC + 1, 27, -24 + 2 * s, RDC + 3, 27, BARRE); boite(-26, RDC + 4, 26, -22, RDC + 4, 28, de(Material.WOOD_STEP, 1));
        c.chene(-23, RDC + 1, 20, 6, Material.LOG_2, 1, Material.LEAVES_2, 1); b(-27, RDC + 1, 30, CITROUILLE); b(-26, RDC + 1, 31, CITROUILLE); b(-28, RDC + 1, 20, FOIN);
    }

    // Le petit labyrinthe de haies : # une haie, le reste se traverse.
    static final String[] HAIES = {
        "#########..#########",
        "#..................#",
        "#..####..####..##..#",
        "#..#..........#....#",
        "...#..######..#..###",
        "......#............#",
        "#..#..#..#..####...#",
        "#..#.....#.....#...#",
        "#..#######..#..#..##",
        "#...........#.......",
        "#######..###########" };

    void labyrinthe() {
        for (int i = 0; i < HAIES.length; i++) for (int k = 0; k < HAIES[i].length(); k++) {
            int x = -13 + k + 4 - 4, z = 21 + i;
            if (z >= JZ - 1) continue;
            b(x, RDC, z, c.alea(x, z) < .3 ? de(Material.DIRT, 1) : de(Material.GRAVEL));
            if (HAIES[i].charAt(k) == '#') boite(x, RDC + 1, z, x, RDC + 3, z, IF);
        }
        b(-6, RDC + 1, 27, TONNEAU); b(2, RDC + 1, 22, CITROUILLE); b(-12, RDC + 1, 25, FOIN); b(5, RDC + 1, 27, de(Material.COBBLE_WALL)); b(5, RDC + 2, 27, LUEUR); b(-10, RDC + 4, 25, LUEUR); b(-4, RDC + 4, 29, LUEUR);
    }

    // ---------- la maison ----------

    void murs() {
        for (int x = -MX; x <= MX; x++) for (int z = -MZ; z <= MZ; z++) {
            boolean mur = Math.abs(x) == MX || Math.abs(z) == MZ;
            for (int y = RDC; y <= COMBLES; y++) {
                boolean chaine = Math.abs(x) == MX && Math.abs(z) == MZ || Math.abs(z) == MZ && (Math.abs(x) == 9 || Math.abs(x) == 8), bande = y == ETAGE || y == RDC + 1 || y == COMBLES;
                b(x, y, z, mur ? (chaine || bande ? TAILLE : BRIQUE) : AIR);
            }
        }
    }

    // La gaine d'un escalier dérobé : trois sur trois dedans, une échelle continue dans l'angle.
    void gaine(int x0, int z0, int[] sols, int haut, int cote) {
        int xe = cote == E ? x0 + 3 : x0 + 1, bas = sols[0];
        for (int y : sols) {
            for (int x = x0; x <= x0 + 4; x++) for (int z = z0; z <= z0 + 4; z++) {
                boolean mur = x == x0 || x == x0 + 4 || z == z0 || z == z0 + 4;
                b(x, y, z, mur ? TAILLE : c.alea(x, z) < .4 ? PAVE : TAILLE);
                for (int h = 1; h <= 5; h++) if (!mur) b(x, y + h, z, AIR); else if (y == CAVE) b(x, y + h, z, TAILLE); else b(x, y + h, z, h == 1 || h == 5 ? NOYER : SAPIN);
            }
            torche(x0 + 2, y + 3, z0 + 1, S);
            b(cote == E ? x0 + 1 : x0 + 3, y + 5, z0 + 3, TOILE);
        }
        for (int y = bas + 1; y <= haut; y++) b(xe, y, z0 + 1, de(Material.LADDER, face(cote ^ 1)));
    }

    void cave() {
        Sol sol = (x, z) -> c.palette(x, z, .3, PAVE, TAILLE, de(Material.MOSSY_COBBLESTONE), TAILLE, FENDUE);
        // La réserve, au pied de la tour.
        piece(-25, -16, -9, -4, CAVE, 6, sol, PAVE, TAILLE, TAILLE);
        // La crypte et ses piliers.
        piece(-8, -8, 8, 8, CAVE, 6, damier(TAILLE, GRAVEE), TAILLE, TAILLE, GRAVEE);
        // Le laboratoire, sous la cuisine, et la cave à vin.
        piece(-25, -3, -9, 16, CAVE, 6, sol, PAVE, PAVE, TAILLE);
        piece(9, 2, 25, 16, CAVE, 6, uni(PAVE), PAVE, BRIQUE, TONNEAU);
        // Le cachot.
        piece(9, -5, 17, 1, CAVE, 6, sol, PAVE, FENDUE, TAILLE);
        ouvrir(-9, -2, -8, 0, CAVE, 4); ouvrir(8, 4, 9, 6, CAVE, 4); ouvrir(-20, -4, -18, -3, CAVE, 4); ouvrir(8, -2, 9, -1, CAVE, 3);
        for (int x : new int[] { -4, 4 }) for (int z : new int[] { -4, 4 }) { boite(x, CAVE + 1, z, x, CAVE + 6, z, PILIER); for (int d = 0; d < 4; d++) { b(x + DX[d], CAVE + 6, z + DZ[d], de(Material.SMOOTH_STAIRS, 4 | (d ^ 1))); if (d < 2) torche(x + DX[d], CAVE + 4, z, d); } }
        for (int z : new int[] { -6, 6 }) for (int s = -1; s <= 1; s += 2) { boite(s * 2, CAVE + 1, z, s * 2 + s, CAVE + 1, z, GRAVEE); boite(s * 2, CAVE + 2, z, s * 2 + s, CAVE + 2, z, de(Material.STEP, 7)); }
        b(0, CAVE + 1, 0, de(Material.ENCHANTMENT_TABLE)); for (int d = 0; d < 4; d++) b(2 * DX[d], CAVE + 1, 2 * DZ[d], de(Material.STEP, 5)); b(-7, CAVE + 1, 7, CHAUDRON); b(7, CAVE + 1, -7, TONNEAU); b(7, CAVE + 5, 7, TOILE); b(-7, CAVE + 5, -7, TOILE);
        b(0, CAVE + 6, 0, LUEUR);
        // Réserve : caisses, foin, tonneaux.
        for (int[] p : new int[][] { { -24, -6 }, { -23, -5 }, { -16, -15 }, { -15, -15 }, { -11, -14 }, { -20, -9 }, { -15, -9 } }) b(p[0], CAVE + 1, p[1], (p[0] & 1) == 0 ? TONNEAU : FOIN);
        for (int[] p : new int[][] { { -17, -15 }, { -10, -15 }, { -24, -5 }, { -19, -9 }, { -16, -10 } }) b(p[0], CAVE + 1, p[1], (p[0] & 1) == 0 ? ETABLI : SAPIN);
        b(-16, CAVE + 2, -15, SAPIN); b(-10, CAVE + 2, -15, TONNEAU); b(-24, CAVE + 1, -10, ENCLUME); b(-10, CAVE + 1, -11, CITROUILLE); b(-14, CAVE + 1, -15, CHAUDRON); coffre(-12, CAVE + 1, -15, S);
        for (int x : new int[] { -20, -13 }) { b(x, CAVE + 6, -11, BARRE); b(x, CAVE + 5, -11, LUEUR); }
        // Laboratoire : paillasses, alambics, chaudière.
        for (int z = 3; z <= 7; z++) b(-24, CAVE + 1, z, NOYER); b(-24, CAVE + 2, 3, de(Material.BREWING_STAND)); b(-24, CAVE + 2, 5, pot(10)); b(-24, CAVE + 2, 7, de(Material.BREWING_STAND)); b(-24, CAVE + 1, 1, CHAUDRON); b(-24, CAVE + 1, -1, CHAUDRON);
        boite(-18, CAVE + 1, 4, -15, CAVE + 1, 5, de(Material.STEP, 13)); b(-17, CAVE + 2, 4, de(Material.BREWING_STAND)); b(-15, CAVE + 2, 5, pot(8)); chaise(-16, CAVE + 1, 7, Material.SPRUCE_WOOD_STAIRS, S);
        for (int h = 1; h <= 3; h++) for (int x = -12; x <= -10; x++) b(x, CAVE + h, 9, h == 2 && x == -11 ? de(Material.BURNING_FURNACE, 4) : h == 3 ? TAILLE : de(Material.IRON_BLOCK)); boite(-11, CAVE + 4, 9, -11, CAVE + 6, 9, de(Material.COBBLE_WALL));
        rayons(-13, -2, -11, -2, CAVE + 1, 3); b(-10, CAVE + 1, 3, TONNEAU); b(-10, CAVE + 1, 4, TONNEAU); b(-10, CAVE + 2, 3, SAPIN); b(-24, CAVE + 1, 11, FOIN); b(-23, CAVE + 1, 9, ETABLI); b(-14, CAVE + 1, 12, CITROUILLE); b(-10, CAVE + 1, 12, ENCLUME);
        for (int[] p : new int[][] { { -20, 1 }, { -13, 6 }, { -20, 10 } }) { b(p[0], CAVE + 6, p[1], BARRE); b(p[0], CAVE + 5, p[1], LUEUR); }
        // Cave à vin : des rangées de fûts couchés.
        for (int z : new int[] { 8, 12 }) for (int x = 12; x <= 18; x++) { b(x, CAVE + 1, z, x % 3 == 0 ? BARRE : COUCHE); if (x % 3 != 0) b(x, CAVE + 2, z, COUCHE); else b(x, CAVE + 2, z, BARRE); }
        for (int x = 11; x <= 23; x += 2) { b(x, CAVE + 1, 3, de(Material.LOG, 9)); if (x % 4 == 3) b(x, CAVE + 2, 3, de(Material.LOG, 9)); }
        b(24, CAVE + 1, 6, TONNEAU); b(24, CAVE + 1, 7, SAPIN); b(24, CAVE + 1, 9, TONNEAU); b(22, CAVE + 1, 9, CHAUDRON); b(10, CAVE + 1, 15, TONNEAU); b(11, CAVE + 1, 15, FOIN); b(18, CAVE + 1, 15, ETABLI); gueridon(21, CAVE + 1, 6, GATEAU);
        for (int[] p : new int[][] { { 13, 5 }, { 20, 10 }, { 13, 14 } }) { b(p[0], CAVE + 6, p[1], BARRE); b(p[0], CAVE + 5, p[1], LUEUR); }
        // Cachot : une grille, une paillasse.
        b(16, CAVE + 1, -4, FOIN); b(15, CAVE + 1, -4, FOIN); b(16, CAVE + 1, 0, CHAUDRON); b(12, CAVE + 5, -2, LUEUR); b(12, CAVE + 6, -2, BARRE); b(10, CAVE + 4, -4, TOILE);
        // Le tunnel du mausolée.
        boite(-24, CAVE, 17, -23, CAVE, 27, PAVE); boite(-25, CAVE + 1, 17, -22, CAVE + 4, 28, TAILLE); boite(-24, CAVE + 1, 16, -23, CAVE + 3, 27, AIR);
        boite(-32, CAVE, 26, -23, CAVE, 27, PAVE); boite(-33, CAVE + 1, 25, -22, CAVE + 4, 28, TAILLE); boite(-24, CAVE + 1, 17, -23, CAVE + 3, 27, AIR); boite(-31, CAVE + 1, 26, -23, CAVE + 3, 27, AIR);
        for (int[] t : new int[][] { { -24, 20, E }, { -24, 24, E }, { -28, 26, S } }) torche(t[0], CAVE + 3, t[1], t[2]);
        // L'échelle qui monte derrière le caveau.
        for (int y = CAVE + 1; y <= RDC; y++) { b(-31, y, 26, AIR); b(-32, y, 26, TAILLE); b(-31, y, 26, de(Material.LADDER, 5)); }
    }

    void rez() {
        // Le hall, sur deux niveaux.
        piece(-8, -16, 8, 5, RDC, 11, (x, z) -> Math.abs(x) <= 1 && z < -5 ? damier(QUARTZ, terre(14)).en(x, z) : damier(QUARTZ, terre(15)).en(x, z), NOYER, terre(14), POTEAU);
        piece(-8, 6, 8, 16, RDC, 5, parquet(BOULEAU, CHENE), QUARTZ, terre(0), QUARTZ);
        piece(-25, -16, -9, -4, RDC, 5, parquet(SAPIN, CHENE), NOYER, terre(13), POTEAU);
        piece(-25, -3, -9, 8, RDC, 5, parquet(CHENE, ACAJOU), NOYER, terre(14), POTEAU);
        piece(-25, 9, -9, 16, RDC, 5, damier(QUARTZ, terre(9)), TAILLE, terre(0), POTEAU);
        piece(9, -16, 25, -4, RDC, 5, parquet(SAPIN, CHENE), NOYER, terre(11), POTEAU);
        piece(9, -3, 25, 8, RDC, 5, parquet(ACAJOU, SAPIN), NOYER, terre(5), POTEAU);
        piece(9, 9, 25, 16, RDC, 5, parquet(CHENE, SAPIN), NOYER, terre(12), POTEAU);
        // Le palier de l'étage tourne autour du vide du hall.
        for (int x = -7; x <= 7; x++) for (int z = -15; z <= 4; z++) if (Math.abs(x) > 4 || z < -12 || z > 0) { b(x, ETAGE, z, Math.abs(x) == 5 || z == -13 ? NOYER : CHENE); b(x, ETAGE - 1, z, Math.abs(x) == 5 && z >= -13 || z == -13 && Math.abs(x) <= 5 ? de(Material.WOOD_STEP, 13) : AIR); }
        for (int z = -13; z <= 0; z++) for (int s = -1; s <= 1; s += 2) b(s * 5, ETAGE + 1, z, z % 4 == -1 ? POTEAU : BARRE);
        for (int x = -4; x <= 4; x++) { b(x, ETAGE + 1, -13, BARRE); if (Math.abs(x) > 2) b(x, ETAGE + 1, 1, BARRE); }
        for (int s = -1; s <= 1; s += 2) for (int z : new int[] { -13, -5 }) boite(s * 5, RDC + 1, z, s * 5, ETAGE - 1, z, PILIER);
        // Le grand escalier.
        for (int k = 0; k < 6; k++) for (int x = -3; x <= 3; x++) {
            boolean rampe = Math.abs(x) == 3;
            boite(x, RDC + 1, -5 + k, x, RDC + k, -5 + k, NOYER);
            b(x, RDC + 1 + k, -5 + k, rampe ? NOYER : de(Material.DARK_OAK_STAIRS, 2));
            if (rampe) b(x, RDC + 2 + k, -5 + k, BARRE);
        }
        boite(-3, RDC + 1, 1, 3, ETAGE - 1, 1, NOYER); boite(-2, ETAGE, 0, 2, ETAGE, 0, de(Material.DARK_OAK_STAIRS, 2)); for (int x : new int[] { -2, 2 }) b(x, ETAGE + 1, 1, AIR);
        tapis(-1, -15, 1, -6, RDC + 1, 14, 4);
        for (int s = -1; s <= 1; s += 2) {
            gueridon(s * 7, RDC + 1, -9, pot(s > 0 ? 1 : 2)); b(s * 7, RDC + 1, -14, de(Material.LOG_2, 1)); b(s * 7, RDC + 2, -14, FEUILLE); banc2(s * 7, -11, s > 0 ? E : O);
            b(s * 5, RDC + 1, 3, TONNEAU); b(s * 6, RDC + 1, 4, s > 0 ? CITROUILLE : ETABLI); b(s * 4, RDC + 3, -4, AIR);
            for (int z : new int[] { -13, -5 }) torche(s * 4, RDC + 4, z, s > 0 ? O : E);
            torche(s * 7, RDC + 4, 1, s > 0 ? O : E);
        }
        lustre(0, COMBLES - 1, -8, 3, 3);
        // Bibliothèque.
        for (int x = -21; x <= -14; x++) if (x != -18 && x != -17) rayons(x, -5, x, -5, RDC + 1, 4);
        rayons(-24, -11, -24, -6, RDC + 1, 4);
        for (int z : new int[] { -12, -9 }) for (int[] r : new int[][] { { -20, -17 }, { -15, -13 } }) rayons(r[0], z, r[1], z, RDC + 1, 3);
        table(-13, -14, -12, -14, RDC + 1, -1); chaise(-11, RDC + 1, -14, Material.DARK_OAK_STAIRS, E); chaise(-14, RDC + 1, -14, Material.DARK_OAK_STAIRS, O); b(-12, RDC + 2, -14, pot(7)); b(-21, RDC + 1, -7, LIVRES); b(-10, RDC + 1, -9, LIVRES); b(-19, RDC + 1, -15, LIVRES); b(-18, RDC + 1, -15, TONNEAU);
        for (int x : new int[] { -20, -13 }) { b(x, RDC + 5, -10, BARRE); b(x, RDC + 4, -10, LUEUR); } b(-22, RDC + 5, -14, LUEUR);
        // Salle à manger.
        table(-20, 1, -14, 3, RDC + 1, 0); for (int x = -20; x <= -14; x += 2) { chaise(x, RDC + 1, -0, Material.DARK_OAK_STAIRS, N); chaise(x, RDC + 1, 4, Material.DARK_OAK_STAIRS, S); }
        chaise(-21, RDC + 1, 2, Material.DARK_OAK_STAIRS, O); b(-18, RDC + 2, 2, GATEAU); b(-15, RDC + 2, 2, pot(1)); b(-13, RDC + 1, 2, AIR);
        cheminee(-24, RDC + 1, 2, O, 5, true); armoire(-15, RDC + 1, 7, 4, true); b(-24, RDC + 1, 7, TONNEAU); b(-23, RDC + 1, 7, TONNEAU); b(-24, RDC + 1, -2, CITROUILLE); b(-10, RDC + 1, -2, ETABLI);
        lustre(-17, RDC + 5, 2, 0, 1);
        // Cuisine : les fourneaux, le plan de travail, l'escalier de la cave.
        for (int z = 10; z <= 12; z++) b(-24, RDC + 1, z, z == 11 ? de(Material.FURNACE, 5) : CHAUDRON); for (int x = -22; x <= -20; x++) b(x, RDC + 1, 10, de(Material.FURNACE, 3)); b(-21, RDC + 3, 10, de(Material.WOOD_STEP, 13));
        boite(-17, RDC + 1, 11, -14, RDC + 1, 11, de(Material.WOOD_STEP, 13)); b(-17, RDC + 2, 11, GATEAU); b(-15, RDC + 2, 11, pot(5)); b(-11, RDC + 1, 10, de(Material.MELON_BLOCK)); b(-10, RDC + 1, 10, CITROUILLE); b(-10, RDC + 1, 11, TONNEAU); b(-24, RDC + 1, 15, FOIN);
        b(-13, RDC + 5, 12, LUEUR); b(-20, RDC + 5, 12, LUEUR);
        for (int k = 0; k < 7; k++) { boite(-12 - k, RDC - k, 14, -12 - k, RDC - k + 5, 15, AIR); boite(-12 - k, RDC - k, 14, -12 - k, RDC - k, 15, de(Material.COBBLESTONE_STAIRS, 0)); if (RDC - k - 1 > CAVE) boite(-12 - k, CAVE + 1, 14, -12 - k, RDC - k - 1, 15, PAVE); }
        boite(-19, RDC, 14, -19, RDC, 15, damier(QUARTZ, terre(9)).en(0, 0)); for (int x = -19; x <= -13; x++) b(x, RDC + 1, 13, BARRE); b(-19, RDC + 1, 14, BARRE); b(-19, RDC + 1, 15, BARRE);
        // Salon.
        cheminee(17, RDC + 1, -5, S, 5, true); tapis(15, -12, 20, -8, RDC + 1, 11, 4);
        for (int z = -11; z <= -9; z++) chaise(14, RDC + 1, z, Material.DARK_OAK_STAIRS, O); for (int x = 16; x <= 19; x++) chaise(x, RDC + 1, -13, Material.DARK_OAK_STAIRS, N); chaise(21, RDC + 1, -10, Material.DARK_OAK_STAIRS, E);
        b(17, RDC + 1, -10, de(Material.WOOD_STEP, 13)); b(18, RDC + 1, -10, de(Material.WOOD_STEP, 13)); b(18, RDC + 2, -10, pot(3)); rayons(24, -11, 24, -8, RDC + 1, 4); b(24, RDC + 1, -6, TONNEAU); b(23, RDC + 1, -5, LIVRES); b(10, RDC + 1, -15, de(Material.JUKEBOX)); b(11, RDC + 1, -15, LIVRES); b(10, RDC + 1, -10, CITROUILLE); b(21, RDC + 1, -5, LIVRES);
        lustre(17, RDC + 5, -10, 0, 1); b(11, RDC + 5, -12, LUEUR);
        // Billard et musique.
        for (int x = 13; x <= 17; x++) for (int z = 1; z <= 3; z++) { b(x, RDC + 1, z, x == 13 || x == 17 ? POTEAU : NOYER); b(x, RDC + 2, z, de(Material.CARPET, 13)); }
        boite(21, RDC + 1, 1, 23, RDC + 1, 2, CHARBON); boite(21, RDC + 1, 3, 23, RDC + 1, 3, de(Material.QUARTZ_STAIRS, 3)); boite(21, RDC + 2, 1, 21, RDC + 2, 2, CHARBON); chaise(22, RDC + 1, 5, Material.DARK_OAK_STAIRS, S);
        b(24, RDC + 1, 7, de(Material.NOTE_BLOCK)); b(23, RDC + 1, 7, de(Material.JUKEBOX)); b(10, RDC + 1, 7, TONNEAU); b(11, RDC + 1, 7, TONNEAU); b(10, RDC + 1, -2, LIVRES); b(11, RDC + 1, -2, LIVRES); b(20, RDC + 1, -2, CITROUILLE); b(24, RDC + 1, -2, FEUILLE); banc2(15, 6, S);
        lustre(15, RDC + 5, 2, 0, 1); b(22, RDC + 5, 3, LUEUR);
        // Bureau.
        boite(14, RDC + 1, 12, 17, RDC + 1, 12, NOYER); b(14, RDC + 1, 13, NOYER); b(17, RDC + 1, 13, NOYER); chaise(15, RDC + 1, 14, Material.DARK_OAK_STAIRS, S); b(14, RDC + 2, 12, pot(4)); b(17, RDC + 2, 12, GATEAU);
        rayons(18, 10, 23, 10, RDC + 1, 4); b(24, RDC + 1, 10, LIVRES); b(10, RDC + 1, 10, ENCLUME); b(10, RDC + 1, 15, LIVRES); b(11, RDC + 1, 15, LIVRES); b(10, RDC + 2, 15, LIVRES); b(12, RDC + 1, 15, TONNEAU); b(19, RDC + 1, 15, CHAUDRON);
        b(15, RDC + 5, 11, LUEUR); b(12, RDC + 5, 13, LUEUR);
        // Salle de bal : quatre colonnes, un buffet.
        for (int s = -1; s <= 1; s += 2) { for (int z : new int[] { 8, 14 }) { boite(s * 5, RDC + 1, z, s * 5, RDC + 5, z, PILIER); torche(s * 4, RDC + 4, z, s > 0 ? O : E); } b(s * 7, RDC + 1, 15, FEUILLE); b(s * 7, RDC + 1, 7, s > 0 ? TONNEAU : FEUILLE); }
        tapis(-3, 9, 3, 13, RDC + 1, 0, 4); boite(-7, RDC + 1, 10, -7, RDC + 1, 12, QUARTZ); b(-7, RDC + 2, 11, GATEAU); b(-7, RDC + 2, 12, pot(2)); b(7, RDC + 1, 11, de(Material.JUKEBOX)); b(7, RDC + 1, 12, de(Material.NOTE_BLOCK));
        lustre(0, RDC + 5, 11, 0, 2);
        // Les portes : chaque pièce en a au moins deux.
        ouvrir(-9, -12, -8, -10, RDC, 4); ouvrir(8, -12, 9, -10, RDC, 4);
        ouvrir(-9, 2, -8, 4, RDC, 4); ouvrir(8, 2, 9, 4, RDC, 4);
        ouvrir(-18, -5, -17, -3, RDC, 4); ouvrir(21, -4, 22, -3, RDC, 4); b(21, RDC + 1, -5, AIR); b(-18, RDC + 1, -4, AIR);
        ouvrir(-22, 8, -20, 9, RDC, 4); boite(-22, RDC + 1, 10, -20, RDC + 3, 10, AIR); ouvrir(12, 8, 14, 9, RDC, 4);
        ouvrir(-9, 11, -8, 12, RDC, 3); boite(-10, RDC + 1, 11, -10, RDC + 2, 12, AIR); boite(-7, RDC + 1, 11, -7, RDC + 2, 12, AIR); ouvrir(8, 11, 9, 12, RDC, 3); boite(7, RDC + 1, 11, 7, RDC + 2, 12, AIR);
        ouvrir(-7, 5, -5, 6, RDC, 4); ouvrir(5, 5, 7, 6, RDC, 4); boite(-6, RDC + 1, 4, -5, RDC + 2, 4, AIR); boite(5, RDC + 1, 4, 6, RDC + 2, 4, AIR); b(-7, RDC + 1, 7, AIR); b(7, RDC + 1, 7, AIR);
    }

    void banc2(int x, int z, int d) { int px = DZ[d] != 0 ? 1 : 0; for (int k = 0; k <= 1; k++) chaise(x + px * k, RDC + 1, z + (1 - px) * k, Material.DARK_OAK_STAIRS, d); }

    void etage() {
        piece(-25, -16, -9, -4, ETAGE, 5, parquet(CHENE, ACAJOU), NOYER, terre(10), POTEAU);
        piece(-25, -3, -9, 1, ETAGE, 5, uni(CHENE), NOYER, terre(14), POTEAU);
        piece(-25, 2, -17, 8, ETAGE, 5, damier(QUARTZ, terre(3)), QUARTZ, terre(0), QUARTZ);
        piece(-25, 9, -17, 16, ETAGE, 5, parquet(BOULEAU, CHENE), CHENE, terre(4), POTEAU);
        piece(-16, 2, -9, 16, ETAGE, 5, parquet(CHENE, BOULEAU), BOULEAU, laine(3), POTEAU);
        piece(9, -16, 25, -4, ETAGE, 5, parquet(CHENE, SAPIN), NOYER, terre(13), POTEAU);
        piece(9, -3, 25, 1, ETAGE, 5, uni(CHENE), NOYER, terre(14), POTEAU);
        piece(9, 2, 16, 16, ETAGE, 5, parquet(CHENE, SAPIN), NOYER, laine(6), POTEAU);
        piece(17, 2, 25, 16, ETAGE, 5, damier(QUARTZ, terre(15)), NOYER, terre(9), POTEAU);
        piece(-8, 6, 8, 16, ETAGE, 5, parquet(SAPIN, CHENE), NOYER, terre(14), POTEAU);
        // Le palier garde ses murs ; ceux du hall montent jusqu'ici.
        int y = ETAGE + 1;
        // Chambre du maître : le lit à baldaquin.
        for (int x : new int[] { -18, -17 }) lit(x, y, -14, N); for (int x : new int[] { -19, -16 }) for (int z : new int[] { -15, -12 }) boite(x, y, z, x, y + 2, z, BARRE); boite(-19, y + 3, -15, -16, y + 3, -12, de(Material.CARPET, 14)); for (int x = -18; x <= -17; x++) for (int z = -15; z <= -12; z++) b(x, y + 3, z, laine(14));
        for (int x : new int[] { -19, -16 }) for (int z : new int[] { -15, -12 }) b(x, y + 3, z, NOYER); for (int z = -14; z <= -13; z++) for (int x : new int[] { -19, -16 }) b(x, y + 3, z, laine(14));
        tapis(-20, -11, -15, -8, y, 14, 4); coffre(-18, y, -11, S); armoire(-24, y, -10, 4, false); b(-24, y, -5, LIVRES); b(-23, y, -5, LIVRES); b(-24, y + 1, -5, LIVRES); gueridon(-21, y, -5, pot(1)); b(-10, y, -15, TONNEAU); b(-11, y, -15, FEUILLE); chaise(-12, y, -10, Material.DARK_OAK_STAIRS, E); b(-15, y, -5, ETABLI);
        lustre(-15, ETAGE + 5, -10, 0, 1); b(-22, ETAGE + 5, -8, LUEUR);
        // Les couloirs : tapis, guéridons.
        for (int s = -1; s <= 1; s += 2) { for (int x = 10; x <= 24; x++) if (c.vide(s * x, y, -1)) b(s * x, y, -1, de(Material.CARPET, 14)); gueridon(s * 14, y, 0, pot(s > 0 ? 6 : 2)); b(s * 24, y, 0, TONNEAU); b(s * 24, y, -2, s > 0 ? CITROUILLE : LIVRES); for (int x : new int[] { 13, 20 }) b(s * x, ETAGE + 5, -1, LUEUR); }
        // Salle de bains.
        boite(-23, y, 4, -20, y, 6, QUARTZ); boite(-22, y, 5, -21, y, 5, de(Material.STATIONARY_WATER)); boite(-23, y, 4, -20, y, 4, de(Material.STEP, 7)); b(-18, y, 7, CHAUDRON); b(-18, y, 6, de(Material.QUARTZ_STAIRS, 0)); b(-24, y, 7, laine(0)); b(-24, y, 3, laine(3)); b(-21, ETAGE + 5, 5, LUEUR);
        // Lingerie.
        for (int[] p : new int[][] { { -24, 10, 0 }, { -24, 11, 4 }, { -23, 10, 14 }, { -24, 15, 11 }, { -23, 15, 0 }, { -20, 13, 6 } }) b(p[0], y, p[1], laine(p[2])); b(-24, y + 1, 10, laine(3)); b(-18, y, 15, CHAUDRON); b(-19, y, 15, TONNEAU); coffre(-18, y, 13, O); b(-21, ETAGE + 5, 12, LUEUR);
        for (int x = -23; x <= -20; x++) b(x, y + 3, 13, BARRE); for (int x = -23; x <= -21; x++) b(x, y + 2, 13, laine(x == -22 ? 0 : 14));
        // Chambre d'enfant.
        lit(-10, y, 13, E); lit(-10, y, 10, E); b(-10, y, 12, de(Material.WOOD_STEP, 13)); b(-10, y + 1, 12, pot(3)); tapis(-15, 7, -12, 10, y, 4, 3); b(-15, y, 5, laine(14)); b(-14, y, 5, laine(4)); b(-15, y + 1, 5, laine(11)); b(-15, y, 15, de(Material.TNT)); b(-13, y, 7, laine(5)); b(-10, y, 5, LIVRES); b(-10, y, 4, LIVRES); b(-14, y, 15, CITROUILLE); b(-13, ETAGE + 5, 6, LUEUR); b(-13, ETAGE + 5, 12, LUEUR);
        // Chambre d'amis.
        lit(24, y, -10, E); lit(24, y, -9, E); b(24, y, -7, de(Material.WOOD_STEP, 13)); b(24, y + 1, -7, pot(5)); tapis(15, -12, 20, -8, y, 13, 0); armoire(15, y, -5, 4, true); b(10, y, -15, LIVRES); b(11, y, -15, TONNEAU); b(10, y, -10, FEUILLE); table(17, -10, 18, -10, y, -1); chaise(16, y, -10, Material.DARK_OAK_STAIRS, O); chaise(19, y, -10, Material.DARK_OAK_STAIRS, E); b(18, y + 1, -10, GATEAU); coffre(24, y, -5, O); b(20, y, -5, CITROUILLE);
        lustre(17, ETAGE + 5, -10, 0, 1); b(11, ETAGE + 5, -12, LUEUR);
        // Chambre rose.
        lit(10, y, 14, O); lit(10, y, 13, O); b(10, y, 12, de(Material.WOOD_STEP, 13)); b(10, y + 1, 12, pot(4)); tapis(11, 7, 14, 10, y, 6, 0); armoire(15, y, 9, 4, false); b(10, y, 5, TONNEAU); b(10, y, 6, laine(6)); b(15, y, 15, FEUILLE); b(15, y, 4, LIVRES); b(12, ETAGE + 5, 6, LUEUR); b(12, ETAGE + 5, 12, LUEUR);
        // Cabinet de curiosités : des vitrines.
        for (int[] p : new int[][] { { 20, 5 }, { 20, 9 }, { 23, 7 }, { 23, 4 } }) { b(p[0], y, p[1], QUARTZ); b(p[0], y + 1, p[1], new B[] { de(Material.DRAGON_EGG), de(Material.GOLD_BLOCK), de(Material.EMERALD_BLOCK), de(Material.LAPIS_BLOCK) }[(p[0] + p[1]) & 3]); b(p[0], y + 2, p[1], de(Material.STEP, 7)); }
        b(18, y, 15, ENCLUME); b(19, y, 15, TONNEAU); b(24, y, 10, LIVRES); b(24, y, 11, LIVRES); b(18, y, 12, de(Material.JUKEBOX)); b(24, y, 3, CITROUILLE); b(18, y, 7, CHAUDRON); b(21, ETAGE + 5, 7, LUEUR); b(19, ETAGE + 5, 12, LUEUR);
        // Petit salon, au-dessus de la salle de bal.
        cheminee(0, y, 15, S, 5, false); tapis(-3, 9, 3, 12, y, 14, 4); for (int s = -1; s <= 1; s += 2) { for (int z = 10; z <= 11; z++) chaise(s * 5, y, z, Material.DARK_OAK_STAIRS, s > 0 ? E : O); rayons(s * 7, 14, s * 7, 15, y, 3); b(s * 7, y, 7, s > 0 ? LIVRES : TONNEAU); b(s * 4, y, 7, s > 0 ? CITROUILLE : FEUILLE); }
        b(0, y, 10, de(Material.WOOD_STEP, 13)); b(1, y, 10, de(Material.WOOD_STEP, 13)); b(1, y + 1, 10, pot(9)); lustre(0, ETAGE + 5, 11, 0, 1);
        // Portes.
        ouvrir(-9, -1, -8, 0, ETAGE, 4); ouvrir(8, -1, 9, 0, ETAGE, 4); ouvrir(-9, -13, -8, -11, ETAGE, 4); ouvrir(8, -13, 9, -11, ETAGE, 4);
        ouvrir(-20, -4, -19, -3, ETAGE, 4); boite(-20, y, -5, -19, y + 1, -5, AIR); ouvrir(22, -4, 23, -3, ETAGE, 4);
        ouvrir(-20, 1, -19, 2, ETAGE, 3); ouvrir(-20, 8, -19, 9, ETAGE, 3); ouvrir(-13, 1, -12, 2, ETAGE, 3); ouvrir(-17, 11, -16, 12, ETAGE, 3); b(-18, y, 12, AIR);
        ouvrir(12, 1, 13, 2, ETAGE, 3); ouvrir(20, 1, 21, 2, ETAGE, 3); ouvrir(16, 13, 17, 14, ETAGE, 3); boite(15, y, 13, 15, y + 1, 14, AIR);
        ouvrir(-9, 9, -8, 10, ETAGE, 3); boite(-10, y, 9, -10, y + 1, 9, AIR); ouvrir(8, 8, 9, 9, ETAGE, 3); ouvrir(-1, 5, 1, 6, ETAGE, 4);
        for (int s = -1; s <= 1; s += 2) { torche(s * 7, y + 2, -6, s > 0 ? O : E); torche(s * 7, y + 2, 3, s > 0 ? O : E); b(s * 7, y, 4, s > 0 ? TONNEAU : CITROUILLE); b(s * 7, y, -15, FEUILLE); }
        lit(-10, y, 13, E);
    }

    void combles() {
        for (int x = -MX + 1; x < MX; x++) for (int z = -MZ + 1; z < MZ; z++) {
            b(x, COMBLES, z, c.palette(x, z, .4, CHENE, SAPIN, CHENE, BOULEAU));
            for (int y = COMBLES + 1; y < TOIT; y++) b(x, y, z, AIR);
        }
        lustre(0, COMBLES - 1, -8, 3, 3);
        int y = COMBLES + 1;
        for (int s = -1; s <= 1; s += 2) {
            for (int h = 0; h < 6; h++) for (int z = -MZ + 1 + (h + 1) / 2; z < MZ - (h + 1) / 2; z++) b(s * 8, y + h, z, h == 5 || Math.floorMod(z, 6) == 0 ? TONNEAU : SAPIN);
            ouvrir(s * 8, -10, s * 8, -8, COMBLES, 4); ouvrir(s * 8, 8, s * 8, 10, COMBLES, 4);
            // Les fermes de la charpente.
            for (int x : new int[] { 14, 20 }) for (int z : new int[] { -10, 10 }) { boite(s * x, y, z, s * x, y + 5, z, TONNEAU); for (int k = -2; k <= 2; k++) b(s * x, y + 5, z + k, de(Material.LOG, 9)); torche(s * x, y + 2, z + (z < 0 ? 1 : -1), z < 0 ? S : N); torche(s * x + 1, y + 2, z, E); }
            for (int x : new int[] { 14, 20 }) { b(s * x, y + 5, 0, BARRE); b(s * x, y + 4, 0, LUEUR); } b(s * 17, y + 5, 12, LUEUR); b(s * 17, y + 5, -12, LUEUR);
        }
        for (int s = -1; s <= 1; s += 2) for (int z : new int[] { -4, 3 }) { torche(s * 7, y + 2, z, s > 0 ? O : E); torche(s * 9, y + 2, z, s > 0 ? E : O); }
        for (int z : new int[] { -12, 0, 11 }) { b(0, y + 5, z, BARRE); b(0, y + 4, z, LUEUR); }
        // Le bric-à-brac, d'un bout à l'autre.
        Object[] tas = { ETABLI, TONNEAU, FOIN, LIVRES, CITROUILLE, SAPIN, CHAUDRON, laine(0), TONNEAU, ETABLI, ENCLUME, SAPIN, LIVRES, laine(14), de(Material.JUKEBOX), FOIN };
        int n = 0;
        for (int x = -22; x <= 22; x += 3) for (int z = -13; z <= 13; z += 4) {
            int a = x + (int) (c.alea(x, z) * 2), o = z + (int) (c.alea(z, x) * 3) - 1;
            if (Math.abs(a) >= 7 && Math.abs(a) <= 9 || Math.abs(a) > 18 && o < -8 || a >= 8 && a <= 14 && o >= -9 && o <= -3 || c.alea(x + 40, z) < .18 || !c.vide(a, y, o)) continue;
            b(a, y, o, (B) tas[n++ % tas.length]);
            if (c.alea(x, z + 40) < .3) b(a, y + 1, o, n % 2 == 0 ? SAPIN : LIVRES);
        }
        // La chambre des domestiques, côté est.
        for (int z : new int[] { 3, 6 }) lit(23, y, z, E); b(23, y, 5, de(Material.WOOD_STEP, 13)); coffre(23, y, 1, O);
        for (int[] t : new int[][] { { -23, 12 }, { -23, 0 }, { 22, 12 }, { -6, 14 }, { 6, -14 } }) b(t[0], y + 4, t[1], TOILE);
    }

    // Un toit à la Mansart : des pans raides d'ardoise, des lucarnes, puis un faîte bas.
    void toit() {
        for (int y = COMBLES + 1; y <= TOIT; y++) {
            int k = (y - COMBLES) / 2;
            for (int x = -MX + k; x <= MX - k; x++) for (int z = -MZ + k; z <= MZ - k; z++)
                if (y == TOIT || Math.min(MX - k - Math.abs(x), MZ - k - Math.abs(z)) < 1) b(x, y, z, ARDOISE);
        }
        for (int k = 0; k < 6; k++) { int x = MX - 4 - k * 2, z = MZ - 4 - k * 2; if (z < 1) break; boite(-x, TOIT + 1 + k, -z, x, TOIT + 1 + k, z, ARDOISE); for (int i = -x - 1; i <= x + 1; i++) { b(i, TOIT + 1 + k, -z - 1, de(Material.SMOOTH_STAIRS, 2)); b(i, TOIT + 1 + k, z + 1, de(Material.SMOOTH_STAIRS, 3)); } for (int i = -z; i <= z; i++) { b(-x - 1, TOIT + 1 + k, i, de(Material.SMOOTH_STAIRS, 0)); b(x + 1, TOIT + 1 + k, i, de(Material.SMOOTH_STAIRS, 1)); } }
        for (int x = -MX - 1; x <= MX + 1; x++) for (int s = -1; s <= 1; s += 2) { b(x, COMBLES, s * (MZ + 1), de(Material.SMOOTH_STAIRS, s < 0 ? 6 : 7)); b(x, COMBLES + 1, s * (MZ + 1), de(Material.STEP, 5)); }
        for (int z = -MZ; z <= MZ; z++) for (int s = -1; s <= 1; s += 2) { b(s * (MX + 1), COMBLES, z, de(Material.SMOOTH_STAIRS, s < 0 ? 4 : 5)); b(s * (MX + 1), COMBLES + 1, z, de(Material.STEP, 5)); }
        for (int s = -1; s <= 1; s += 2) for (int x : new int[] { -17, -12, 12, 17 }) lucarne(x, s);
        for (int s = -1; s <= 1; s += 2) lucarne(0, s);
        for (int[] p : new int[][] { { -15, -7 }, { 17, -6 }, { -18, 5 }, { 15, 8 } }) { boite(p[0] - 1, TOIT, p[1], p[0] + 1, TOIT + 9, p[1] + 1, BRIQUE); boite(p[0] - 2, TOIT + 9, p[1] - 1, p[0] + 2, TOIT + 9, p[1] + 2, de(Material.STEP, 5)); for (int x = -1; x <= 1; x += 2) b(p[0] + x, TOIT + 10, p[1], de(Material.FLOWER_POT)); }
        for (int x = -11; x <= 11; x++) b(x, TOIT + 7, 0, x % 4 == 0 ? BARRE : GRILLE);
    }

    void lucarne(int x, int s) {
        int y = COMBLES + 1;
        for (int k = 0; k <= 3; k++) {
            int z = s * (MZ - k);
            for (int i = -2; i <= 2; i++) for (int h = 0; h < 4; h++) b(x + i, y + h, z, Math.abs(i) == 2 ? (k == 0 ? TAILLE : ARDOISE) : k == 0 ? (h == 0 ? TAILLE : h == 3 ? TAILLE : VITRE) : AIR);
            for (int i = -3; i <= 3; i++) { int h = 5 - Math.abs(i); if (i == 0) b(x, y + 5 + 1, z, ARDOISE); else if (Math.abs(i) < 3 || k == 0 || c.vide(x + i, y + h + 1, z)) b(x + i, y + h + 1, z, de(Material.SMOOTH_STAIRS, i < 0 ? 0 : 1)); for (int o = 4; o <= h; o++) b(x + i, y + o, z, k == 0 ? BRIQUE : ARDOISE); }
        }
    }

    // Les tours d'angle : un escalier à vis d'un tour par étage, en demi-marches. Celle de l'ouest descend à la cave.
    void tours() {
        for (int s = -1; s <= 1; s += 2) {
            int x0 = s * MX, z0 = -MZ, bas = s < 0 ? CAVE : RDC;
            double entree = s < 0 ? Math.PI / 4 : Math.PI * 3 / 4;   // vers l'intérieur de la maison
            for (int a = -5; a <= 5; a++) for (int o = -5; o <= 5; o++) {
                double d = Math.sqrt(a * a + o * o), t = Math.atan2(o, a) - entree;
                t = Math.atan2(Math.sin(t), Math.cos(t));
                if (d > 4.7) continue;
                boolean mur = d > 3.6, noyau = d < .5, porte = Math.abs(t) < .62 && mur;
                int quart = Math.floorMod((int) Math.round(t / (Math.PI / 6)), 12);
                for (int y = bas; y <= TOIT + 4; y++) {
                    int h = y - bas;
                    if (mur) { boolean fente = y > RDC + 2 && Math.abs(t) > 1.6 && Math.floorMod((int) Math.round(t * 4), 5) == 0 && h % 6 >= 2 && h % 6 <= 4 && d < 4.4 && d > 3.9; b(x0 + a, y, z0 + o, fente ? VITRE : y < RDC || y == ETAGE || y == COMBLES || y == TOIT + 4 || y == RDC + 1 ? TAILLE : BRIQUE); }
                    else b(x0 + a, y, z0 + o, noyau ? POTEAU : y == bas ? TAILLE : AIR);
                }
                for (int e = 0; e < (COMBLES - bas) / 6 + 1 && !mur && !noyau; e++) for (int k = 0; k < 1; k++) {
                    // Marche à (bas + 6 e + quart / 2) : la cave est à sept blocs, son premier tour en rattrape un.
                    double h = marche(bas, e, quart);
                    if (h > COMBLES + .1) continue;
                    int y = (int) Math.ceil(h - .01);
                    b(x0 + a, y, z0 + o, h == Math.floor(h) ? NOYER : de(Material.WOOD_STEP, 5));
                }
                if (porte) for (int f : new int[] { bas, RDC, ETAGE, COMBLES }) for (int h = 1; h <= 3; h++) b(x0 + a, f + h, z0 + o, AIR);
                if (porte) for (int f : new int[] { bas, RDC, ETAGE, COMBLES }) b(x0 + a, f, z0 + o, NOYER);
                // Le dernier palier : le plancher des combles ne couvre que le bas du dernier tour. Un quart de plus au-dessus
                // des marches et la tête cogne : on ne monte plus, et on ne redescend plus des combles.
                if (!mur && !noyau && quart != 0 && quart < 4) b(x0 + a, COMBLES, z0 + o, NOYER);
            }
            // La pièce s'ouvre derrière la porte de la tour.
            for (int f : new int[] { bas, RDC, ETAGE, COMBLES }) for (int k = 3; k <= 5; k++) for (int i = 0; i <= 1; i++) for (int h = 1; h <= 3; h++) { int x = x0 - s * (k + i - 1), z = z0 + k; if (Math.hypot(x - x0, z - z0) > 3.6) b(x, f + h, z, AIR); x = x0 - s * k; z = z0 + k + i - 1; if (Math.hypot(x - x0, z - z0) > 3.6) b(x, f + h, z, AIR); }
            for (int y = bas + 4; y <= COMBLES + 4; y += 6) { b(x0, y, z0, LUEUR); }
            Bati t = new Bati(c, x0, 0, z0, 1, 0, 0, 1);
            t.cone(0, 0, 5.6, TOIT + 5, 1.9, ARDOISE, TAILLE);
            b(x0, TOIT + 17, z0, BARRE); b(x0, TOIT + 18, z0, BARRE); b(x0, TOIT + 19, z0, de(Material.GOLD_BLOCK));
        }
    }

    // La hauteur du dessus de la marche n° quart (sur douze) du tour e.
    static double marche(int bas, int e, int quart) {
        if (bas == CAVE) { if (e == 0) return CAVE + Math.round(quart * 14 / 12.0) / 2.0; return RDC + (e - 1) * 6 + quart / 2.0; }
        return RDC + e * 6 + quart / 2.0;
    }

    void passages() {
        gaine(-13, -8, new int[] { CAVE, RDC, ETAGE }, ETAGE, E);
        gaine(9, -8, new int[] { RDC, ETAGE }, COMBLES, O);
        gaine(21, 12, new int[] { CAVE, RDC, ETAGE }, ETAGE, E);
        // Dans les combles, une trappe ouverte entourée de caisses.
        b(10, COMBLES + 1, -8, ETABLI); b(9, COMBLES + 1, -8, TONNEAU); b(9, COMBLES + 1, -6, TONNEAU);
        // Ce qui cache chaque porte se fond dans ce qui l'entoure.
        rayons(-14, -8, -14, -7, RDC + 1, 3); rayons(-14, -5, -14, -5, RDC + 1, 3); boite(-14, RDC + 1, -6, -14, RDC + 3, -6, AIR); boite(-13, RDC + 1, -8, -13, RDC + 4, -4, LIVRES);
        boite(13, RDC + 1, -8, 13, RDC + 4, -4, LIVRES); boite(21, RDC + 1, 12, 21, RDC + 4, 16, LIVRES);
        boite(-13, ETAGE + 1, -7, -13, ETAGE + 2, -5, POTEAU); boite(13, ETAGE + 1, -7, 13, ETAGE + 2, -5, POTEAU); boite(21, ETAGE + 1, 13, 21, ETAGE + 2, 15, LIVRES);
        boite(-13, CAVE + 1, -7, -13, CAVE + 2, -5, TONNEAU); boite(21, CAVE + 1, 13, 21, CAVE + 2, 15, TONNEAU);
        boite(-24, CAVE + 1, 16, -23, CAVE + 3, 16, PAVE); rayons(-24, 16, -23, 16, CAVE + 1, 2);
    }

    void facade() {
        for (int f : new int[] { RDC, ETAGE }) {
            for (int s = -1; s <= 1; s += 2) for (int x : new int[] { 12, 18 }) fenetre(s * x, f + 2, -MZ, N, 1, 3, s < 0 ? (f == RDC ? 13 : 14) : (f == RDC ? 11 : 13));
            fenetre(-26, f + 2, -9 + (f == RDC ? 0 : 0), O, 1, 3, 14); fenetre(26, f + 2, -12 + 4, E, 1, 3, 11);
        }
        // Une fenêtre n'a de sens que dégagée : on rouvre devant les meubles qui la bouchaient.
        fenetre(-26, ETAGE + 2, 5, O, 1, 2, 0); fenetre(-26, ETAGE + 2, 13, O, 1, 3, 4); fenetre(26, ETAGE + 2, 6, E, 1, 3, 9); fenetre(26, RDC + 2, 5, E, 1, 3, 13);
        for (int x : new int[] { -13, 12 }) fenetre(x, ETAGE + 2, MZ, S, 1, 3, x < 0 ? 3 : 6); fenetre(15, RDC + 2, MZ, S, 1, 3, 12); fenetre(-21, RDC + 2, MZ, S, 1, 3, 0);
        for (int x : new int[] { -5, 5 }) fenetre(x, ETAGE + 2, MZ, S, 1, 3, 14);
        for (int s = -1; s <= 1; s += 2) { fenetre(s * 5, RDC + 2, -MZ, N, 1, 3, 14); fenetre(s * 5, ETAGE + 2, -MZ, N, 1, 3, 14); fenetre(s * 5, RDC + 2, MZ, S, 1, 3, 0); }
        fenetre(0, ETAGE + 2, -MZ, N, 2, 4, 14);
        // La grande porte et son porche ; la terrasse derrière ; la porte de la cuisine.
        entree(0, -MZ, N); entree(0, MZ, S);
        ouvrir(-26, 12, -25, 13, RDC, 3); boite(-24, RDC + 1, 12, -24, RDC + 2, 13, AIR); ouvrir(25, 0, 26, 1, RDC, 3);
        for (int s = -1; s <= 1; s += 2) boite(s * 5, RDC + 1, -20, s * 5, RDC + 5, -20, PILIER);
        boite(-6, RDC + 6, -20, 6, RDC + 6, -18, TAILLE); for (int x = -6; x <= 6; x++) { b(x, RDC + 6, -21, de(Material.SMOOTH_STAIRS, 6)); b(x, RDC + 7, -20, x % 2 == 0 ? TAILLE : de(Material.STEP, 5)); }
        for (int s = -1; s <= 1; s += 2) { boite(s * 3, RDC + 1, -20, s * 3, RDC + 5, -20, PILIER); b(s * 4, RDC + 5, -19, LUEUR); }
        boite(-6, RDC, -20, 6, RDC, -18, damier(TAILLE, GRAVEE).en(0, 0));
        // Du lierre sur les murs.
        for (int k = 0; k < 90; k++) { int x = c.hasard.nextInt(2 * MX - 12) - MX + 6, s = c.hasard.nextBoolean() ? 1 : -1, h = 3 + c.hasard.nextInt(7); for (int i = 0; i < 2 + c.hasard.nextInt(5); i++) if (c.vide(x, RDC + h - i, s * (MZ + 1)) && RDC + h - i > RDC + 2 && c.id(x, RDC + h - i, s * MZ) == Material.BRICK.getId()) b(x, RDC + h - i, s * (MZ + 1), de(Material.VINE, s < 0 ? 1 : 4)); }
    }

    void entree(int x, int z, int d) {
        for (int k = 0; k <= 1; k++) { int a = z - DZ[d] * k; boite(x - 1, RDC + 1, a, x + 1, RDC + 4, a, AIR); boite(x - 2, RDC + 1, a, x - 2, RDC + 4, a, TAILLE); boite(x + 2, RDC + 1, a, x + 2, RDC + 4, a, TAILLE); b(x - 1, RDC + 4, a, de(Material.SMOOTH_STAIRS, 5)); b(x + 1, RDC + 4, a, de(Material.SMOOTH_STAIRS, 4)); boite(x - 2, RDC + 5, a, x + 2, RDC + 5, a, k == 0 ? GRAVEE : TAILLE); boite(x - 1, RDC, a, x + 1, RDC, a, TAILLE); }
    }

    // ---------- où l'on marche ----------

    // Chaque case où l'on peut se tenir debout en partant du hall (passages secrets compris), en coordonnées de la carte.
    static List<int[]> places = List.of();

    static boolean plein(int id) { return id != 0 && net.minecraft.server.v1_8_R3.Block.getById(id).getMaterial().isSolid() && id != Material.CARPET.getId(); }

    private boolean libre(int x, int y, int z) {
        for (Passage p : PASSAGES) if (p.x == x && p.z == z && (y == p.y || y == p.y + 1)) return true;
        return !plein(c.id(x, y, z));
    }

    private List<int[]> parcourir() {
        List<int[]> l = new ArrayList<>();
        java.util.Set<Long> vus = new java.util.HashSet<>();
        ArrayDeque<int[]> file = new ArrayDeque<>(List.of(HALL));
        while (!file.isEmpty()) {
            int[] p = file.poll();
            if (!vus.add((long) (p[0] + 512) << 32 | (long) (p[2] + 512) << 16 | p[1])) continue;
            boolean echelle = c.id(p[0], p[1], p[2]) == Material.LADDER.getId();
            if (!echelle && plein(c.id(p[0], p[1] - 1, p[2])) && c.id(p[0], p[1], p[2]) != Material.STATIONARY_WATER.getId()) l.add(p);
            if (echelle) for (int s = -1; s <= 1; s += 2) if (libre(p[0], p[1] + s, p[2]) && libre(p[0], p[1] + s + 1, p[2])) file.add(new int[] { p[0], p[1] + s, p[2] });
            for (int d = 0; d < 4; d++) {
                int x = p[0] + DX[d], z = p[2] + DZ[d];
                for (int y = p[1] + 1; y >= p[1] - 3; y--) {
                    if (y > p[1] && !libre(p[0], p[1] + 2, p[2])) continue;
                    if (!libre(x, y, z) || !libre(x, y + 1, z)) { if (y <= p[1]) break; continue; }
                    if (plein(c.id(x, y - 1, z)) || c.id(x, y, z) == Material.LADDER.getId()) {
                        // Un mur, une barrière ou une haie d'un bloc et demi ne se saute pas.
                        int dessous = c.id(x, y - 1, z);
                        if (y > p[1] && (dessous == Material.DARK_OAK_FENCE.getId() || dessous == Material.SPRUCE_FENCE.getId() || dessous == Material.COBBLE_WALL.getId())) break;
                        file.add(new int[] { x, y, z });
                        break;
                    }
                }
            }
        }
        return l;
    }
}
