package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Material;

// Les outils des maps de cache-cache (Murder, Prop Hunt) : pièces, portes, meubles, cheminées, fenêtres.
// Une pièce se donne avec ses murs, le sol à y ; on marche un bloc plus haut.
class Maison {
    static final int[] DX = { 1, -1, 0, 0 }, DZ = { 0, 0, 1, -1 };   // est, ouest, sud, nord
    static final int E = 0, O = 1, S = 2, N = 3;

    static final B BRIQUE = de(Material.BRICK), TAILLE = de(Material.SMOOTH_BRICK), MOUSSE = de(Material.SMOOTH_BRICK, 1), FENDUE = de(Material.SMOOTH_BRICK, 2), GRAVEE = de(Material.SMOOTH_BRICK, 3),
        ARDOISE = de(Material.STAINED_CLAY, 9), NOYER = de(Material.WOOD, 5), SAPIN = de(Material.WOOD, 1), CHENE = de(Material.WOOD), BOULEAU = de(Material.WOOD, 2), ACAJOU = de(Material.WOOD, 3), POTEAU = de(Material.LOG_2, 1),
        LIVRES = de(Material.BOOKSHELF), VITRE = de(Material.THIN_GLASS), LUEUR = de(Material.GLOWSTONE), BARRE = de(Material.DARK_OAK_FENCE), GRILLE = de(Material.IRON_FENCE), FEUILLE = de(Material.LEAVES, 4), IF = de(Material.LEAVES, 5),
        TONNEAU = de(Material.LOG, 1), COUCHE = de(Material.LOG, 5), FOIN = de(Material.HAY_BLOCK), ETABLI = de(Material.WORKBENCH), CITROUILLE = de(Material.PUMPKIN), CHAUDRON = de(Material.CAULDRON), ENCLUME = de(Material.ANVIL),
        TOILE = de(Material.WEB), QUARTZ = de(Material.QUARTZ_BLOCK), PILIER = de(Material.QUARTZ_BLOCK, 2), CHARBON = de(Material.COAL_BLOCK), PAVE = de(Material.COBBLESTONE), GATEAU = de(Material.CAKE_BLOCK);

    final Chantier c;
    private final List<int[]> pieces = new ArrayList<>();

    Maison(Chantier c) { this.c = c; }

    // Les appliques de toutes les pièces, une fois les portes et les meubles posés.
    void eclairer() { for (int[] p : pieces) appliques(p[0], p[1], p[2], p[3], p[4]); }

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

    // Un escalier droit de n marches qui monte vers d depuis le sol y : (x, z) sa première marche, « large » vers les x
    // ou les z croissants. Trois blocs libres au-dessus de chaque marche, plafond compris : on y saute, on y redescend.
    void escalier(int x, int y, int z, int d, int large, int n, Material marche, B sous) {
        int px = DZ[d] != 0 ? 1 : 0, pz = 1 - px;
        for (int k = 0; k < n; k++) for (int i = 0; i < large; i++) {
            int a = x + DX[d] * k + px * i, o = z + DZ[d] * k + pz * i;
            if (k > 0) boite(a, y + 1, o, a, y + k, o, sous);
            b(a, y + 1 + k, o, de(marche, d));
            boite(a, y + 2 + k, o, a, y + 5 + k, o, AIR);
        }
    }

    // Une échelle contre le bloc du côté « mur », de y0 à y1 ; la case au-dessus reste libre.
    void echelle(int x, int z, int y0, int y1, int mur) { for (int y = y0; y <= y1; y++) b(x, y, z, de(Material.LADDER, face(mur ^ 1))); b(x, y1 + 1, z, AIR); }

    // Des objets seuls, posés au sol : { x, z, x, z… }.
    void semer(int y, B quoi, int... p) { for (int i = 0; i < p.length; i += 2) b(p[i], y, p[i + 1], quoi); }

    // Suspendue à (x, y, z) : une chaîne et une lampe.
    void lampe(int x, int y, int z, int chaine) { for (int k = 0; k < chaine; k++) b(x, y - k, z, BARRE); b(x, y - chaine, z, LUEUR); }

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
    void applique(int x, int y, int z, int vers) {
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
}
