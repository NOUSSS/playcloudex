package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Une bibliothèque, pour le Murder et le Prop Hunt à quelques-uns : une nef à deux niveaux sous une verrière, un
// globe au milieu qu'on voit de partout, et quatre salles de couleurs différentes. L'étage fait le tour de la nef.
final class Bibliotheque extends Maison {
    static final int RDC = Chantier.SOL, ETAGE = 70, TOIT = 76;    // les sols
    static final int X = 15, Z = 13, NEF = 7;                      // les façades ; le mur de la nef

    static final Cachette CACHETTE = new Cachette(new int[] { 3, RDC + 1, 0 }, new int[] { RDC + 1, ETAGE + 1 }, (x, z) -> true, 14,
        new Cachette.Passage(-12, RDC + 1, 11, "archives"), new Cachette.Passage(-12, ETAGE + 1, 11, "rayons hauts"));

    static final B VERRE = de(Material.GLASS), MARCHE = de(Material.STEP, 7), OR = de(Material.GOLD_BLOCK);

    private Bibliotheque(Chantier c) { super(c); }

    static void construire(Chantier c) {
        Bibliotheque m = new Bibliotheque(c);
        m.ile(); m.nef(); m.lecture(); m.archives(); m.cartes(); m.reliure(); m.rayonsHauts(); m.observatoire(); m.portes(); m.puits(); m.toit(); m.facades();
        m.eclairer();
        CACHETTE.parcourir(c);
    }

    void ile() {
        c.racine(0, RDC - 1, 0, 36, 26, de(Material.DIRT), de(Material.STONE));
        c.disque(0, RDC, 0, 38, (x, z, d) -> d > 35 + c.bruit(x * .2, z * .2) * 4 - 1 ? null : c.palette(x, z, .1, de(Material.GRASS), de(Material.GRASS), de(Material.DIRT, 2), de(Material.GRASS)));
        for (int z = 14; z <= 33; z++) for (int x = -2; x <= 2; x++) b(x, RDC, z, c.alea(x, z) < .3 ? PAVE : TAILLE);
        for (int k = 0; k < 90; k++) {
            double a = c.hasard.nextDouble() * Math.PI * 2, r = 22 + c.hasard.nextDouble() * 12;
            int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
            if (Math.abs(x) < X + 4 && Math.abs(z) < Z + 4 || Math.abs(x) < 6 && z > 0 || c.vide(x, RDC, z) || !c.vide(x, RDC + 1, z)) continue;
            if (k % 3 > 0) c.chene(x, RDC + 1, z, 5 + c.hasard.nextInt(3), Material.LOG_2, 1, Material.LEAVES_2, 1); else c.sapin(x, RDC + 1, z, 9 + c.hasard.nextInt(6), false);
        }
        for (int s = -1; s <= 1; s += 2) { for (int z : new int[] { 18, 24, 30 }) { boite(s * 4, RDC + 1, z, s * 4, RDC + 3, z, BARRE); b(s * 4, RDC + 4, z, LUEUR); } for (int z = 16; z <= 30; z++) if (z % 6 != 0) b(s * 4, RDC + 1, z, IF); }
    }

    // La nef : le dallage, la galerie et ses colonnes, deux escaliers face à face, le globe.
    void nef() {
        int y = RDC + 1;
        piece(-NEF, -Z, NEF, Z, RDC, 11, (x, z) -> Math.abs(x) <= 1 || Math.abs(z) <= 1 ? damier(QUARTZ, terre(14)).en(x, z) : damier(QUARTZ, terre(9)).en(x, z), NOYER, terre(12), POTEAU);
        for (int x = -6; x <= 6; x++) for (int z = -12; z <= 12; z++) if (Math.abs(x) >= 4 || Math.abs(z) >= 10) {
            boolean bout = Math.abs(x) == 4 && Math.abs(z) <= 10 || Math.abs(z) == 10 && Math.abs(x) <= 4;
            b(x, ETAGE, z, bout ? NOYER : parquet(CHENE, SAPIN).en(x, z));
            if (bout && !(Math.abs(z) == 10 && Math.abs(x) <= 1)) b(x, ETAGE + 1, z, Math.floorMod(x + z, 4) == 0 ? POTEAU : BARRE);
        }
        for (int s = -1; s <= 1; s += 2) for (int z : new int[] { -10, -4, 4, 10 }) { boite(s * 4, y, z, s * 4, ETAGE - 1, z, PILIER); torche(s * 3, y + 3, z, s > 0 ? O : E); b(s * 4, ETAGE + 2, z, LUEUR); }
        escalier(-1, RDC, -4, N, 3, 6, Material.DARK_OAK_STAIRS, LIVRES); escalier(-1, RDC, 4, S, 3, 6, Material.DARK_OAK_STAIRS, LIVRES);
        // Le globe, sur son pied.
        b(0, y, 0, QUARTZ); b(0, y + 1, 0, PILIER); b(0, y + 2, 0, PILIER);
        for (int a = -3; a <= 3; a++) for (int h = -3; h <= 3; h++) for (int o = -3; o <= 3; o++) if (a * a + h * h + o * o <= 10.5) b(a, ETAGE + 1 + h, o, c.bruit(a * .55 + 9, o * .55 + h * .7) > .52 ? de(Material.STAINED_CLAY, 5) : de(Material.LAPIS_BLOCK));
        for (int h = 5; h < 9; h++) b(0, ETAGE + h, 0, GRILLE);
        // Les rayons sous la galerie, entre les portes.
        for (int s = -1; s <= 1; s += 2) { for (int[] r : new int[][] { { -12, -10 }, { -4, -2 }, { 2, 3 }, { 9, 11 } }) rayons(s * 6, r[0], s * 6, r[1], y, 4); for (int[] r : new int[][] { { -11, -9 }, { -3, 3 }, { 9, 11 } }) rayons(s * 6, r[0], s * 6, r[1], ETAGE + 1, 3); }
        for (int s = -1; s <= 1; s += 2) { rayons(s * 2, -12, s * 4, -12, y, 4); rayons(s * 2, 12, s * 4, 12, y, 4); rayons(s * 2, -12, s * 4, -12, ETAGE + 1, 3); }
        semer(y, TONNEAU, -5, -12, 5, 9); semer(y, LIVRES, 2, -7, -2, 6, 5, -3, -5, 3); semer(y, FEUILLE, -5, 12, 5, -9, 5, 12, -5, -4); semer(y, de(Material.NOTE_BLOCK), 2, 8); semer(y, ETABLI, -2, -6); semer(y, CITROUILLE, -5, 9, 2, -10);
        semer(ETAGE + 1, LIVRES, -5, -9, 3, 12, 5, 3); semer(ETAGE + 1, FEUILLE, 5, -9, -5, 11, -5, -3); semer(ETAGE + 1, TONNEAU, 5, 11, -3, 12);
        for (int s = -1; s <= 1; s += 2) banc(0, RDC + 1, s * 12, s > 0 ? S : N);
        for (int s = -1; s <= 1; s += 2) { lampe(0, ETAGE - 1, s * 11, 0); for (int z : new int[] { -8, 0, 8 }) lampe(s * 5, ETAGE - 1, z, 0); }
    }

    private void banc(int x, int y, int z, int d) { for (int k = -1; k <= 1; k++) chaise(x + k, y, z, Material.DARK_OAK_STAIRS, d); }

    // La salle rouge : lire au coin du feu.
    void lecture() {
        int y = RDC + 1;
        piece(-X, -Z, -8, -1, RDC, 5, parquet(SAPIN, CHENE), NOYER, terre(14), POTEAU);
        tapis(-13, -10, -10, -4, y, 14, 4); cheminee(-14, y, -7, O, 5, true);
        boite(-11, y, -9, -11, y, -8, NOYER); b(-11, y + 1, -9, pot(1)); b(-11, y + 1, -8, de(Material.CARPET, 0)); chaise(-10, y, -9, Material.DARK_OAK_STAIRS, E); chaise(-12, y, -4, Material.DARK_OAK_STAIRS, S); chaise(-11, y, -4, Material.DARK_OAK_STAIRS, S);
        rayons(-13, -12, -10, -12, y, 4); semer(y, LIVRES, -14, -11, -9, -11); semer(y, TONNEAU, -14, -2, -9, -12); semer(y, FEUILLE, -14, -12, -9, -2); b(-14, y, -3, de(Material.JUKEBOX)); b(-9, y, -5, CITROUILLE);
        lampe(-11, RDC + 5, -6, 0);
    }

    // La salle verte : des rayonnages serrés.
    void archives() {
        int y = RDC + 1;
        piece(-X, 0, -8, Z, RDC, 5, parquet(CHENE, BOULEAU), NOYER, terre(13), POTEAU);
        for (int z : new int[] { 3, 8 }) rayons(-13, z, -11, z, y, 3); rayons(-14, 5, -14, 6, y, 4);
        semer(y, LIVRES, -9, 9, -14, 1); semer(y, TONNEAU, -9, 1, -13, 5, -9, 12); semer(y, ETABLI, -10, 9, -14, 8); semer(y, laine(13), -9, 3); semer(y, de(Material.DROPPER, 3), -13, 9, -9, 4); semer(y, de(Material.DROPPER, 4), -10, 12); coffre(-13, y, 6, S); b(-9, y, 10, CITROUILLE);
        lampe(-11, RDC + 5, 5, 0); lampe(-10, RDC + 5, 10, 0);
    }

    // La salle bleue : les cartes et les voyages.
    void cartes() {
        int y = RDC + 1;
        piece(8, -Z, X, -1, RDC, 5, parquet(SAPIN, ACAJOU), NOYER, terre(11), POTEAU);
        tapis(10, -10, 13, -5, y, 11, 3); boite(11, y, -8, 12, y, -7, NOYER); for (int x = 11; x <= 12; x++) for (int z = -8; z <= -7; z++) b(x, y + 1, z, de(Material.CARPET, x + z == 4 ? 5 : 3)); chaise(11, y, -9, Material.DARK_OAK_STAIRS, N); chaise(12, y, -6, Material.DARK_OAK_STAIRS, S);
        rayons(14, -9, 14, -6, y, 4); rayons(10, -12, 11, -12, y, 4); semer(y, de(Material.LAPIS_BLOCK), 14, -12, 9, -9, 14, -3); semer(y, TONNEAU, 14, -2, 13, -12); semer(y, LIVRES, 9, -12, 14, -5); semer(y, FEUILLE, 9, -2); b(14, y, -4, de(Material.NOTE_BLOCK)); b(9, y, -5, CITROUILLE);
        lampe(11, RDC + 5, -4, 0); lampe(12, RDC + 5, -10, 0);
    }

    // La salle jaune : l'atelier où l'on relie, et l'escalier de service.
    void reliure() {
        int y = RDC + 1;
        piece(8, 0, X, Z, RDC, 5, parquet(BOULEAU, SAPIN), NOYER, terre(4), POTEAU);
        boite(9, y, 9, 10, y, 9, NOYER); b(9, y + 1, 9, de(Material.CARPET, 12)); b(10, y + 1, 9, pot(5));
        semer(y, ETABLI, 9, 1, 10, 12, 14, 1); semer(y, ENCLUME, 11, 8, 9, 3); semer(y, CHAUDRON, 9, 11, 13, 1); semer(y, de(Material.FURNACE, 2), 11, 12); semer(y, laine(12), 9, 12, 10, 3); b(9, y + 1, 12, laine(0)); semer(y, LIVRES, 9, 8, 12, 12); semer(y, TONNEAU, 14, 3, 14, 12); b(14, y, 2, FOIN);
        lampe(10, RDC + 5, 5, 0); lampe(10, RDC + 5, 11, 0);
    }

    // En haut à l'ouest : trois longs rayonnages en travers.
    void rayonsHauts() {
        int y = ETAGE + 1;
        piece(-X, -Z, -8, Z, ETAGE, 5, parquet(CHENE, SAPIN), NOYER, terre(13), POTEAU);
        for (int z : new int[] { -9, -3, 3 }) rayons(-13, z, -10, z, y, 3); rayons(-14, -7, -14, -5, y, 4); rayons(-14, -1, -14, 1, y, 4);
        tapis(-13, -8, -10, -4, y, 13, 0); tapis(-13, -2, -10, 2, y, 14, 0); chaise(-12, y, -1, Material.DARK_OAK_STAIRS, O); chaise(-12, y, 1, Material.DARK_OAK_STAIRS, O); b(-12, y, 0, de(Material.WOOD_STEP, 13)); b(-12, y + 1, 0, pot(3));
        semer(y, LIVRES, -9, -10, -14, 4, -9, 3, -11, 7); semer(y, TONNEAU, -14, -12, -9, 12, -14, -3); semer(y, FEUILLE, -9, -12, -14, 8, -9, -1); semer(y, ETABLI, -12, -12, -10, 5); semer(y, CITROUILLE, -13, -6, -10, 9); b(-11, y, -11, de(Material.JUKEBOX));
        for (int z : new int[] { -11, -6, 0, 6 }) lampe(-11, ETAGE + 5, z, 0);
    }

    // En haut à l'est : l'observatoire, ses plantes et ses instruments.
    void observatoire() {
        int y = ETAGE + 1;
        piece(8, -Z, X, Z, ETAGE, 5, damier(QUARTZ, terre(3)), NOYER, terre(9), POTEAU);
        // La lunette, sur son pied, vers la fenêtre.
        boite(11, y, 0, 11, y + 1, 0, de(Material.COBBLE_WALL)); b(10, y + 1, 0, OR); b(11, y + 2, 0, de(Material.COAL_BLOCK)); b(12, y + 2, 0, de(Material.COAL_BLOCK)); b(13, y + 3, 0, de(Material.COAL_BLOCK)); b(12, y + 3, 0, OR);
        boite(10, y, -11, 12, y, -11, NOYER); b(10, y + 1, -11, de(Material.BREWING_STAND)); b(12, y + 1, -11, pot(6)); chaise(11, y, -10, Material.DARK_OAK_STAIRS, S);
        semer(y, FEUILLE, 14, -12, 9, -9, 14, -6, 14, -3, 9, 2, 9, 9); semer(y, CHAUDRON, 14, -8, 9, 12); semer(y, de(Material.LAPIS_BLOCK), 9, -12, 12, -7, 14, 3); semer(y, TONNEAU, 9, -2, 12, 4, 14, -10); semer(y, LIVRES, 9, 10, 11, 8, 9, -3); semer(y, de(Material.NOTE_BLOCK), 10, 4, 14, 2); semer(y, de(Material.MELON_BLOCK), 11, -4); semer(y, ENCLUME, 11, 12); rayons(14, -5, 14, -4, y, 3);
        for (int z : new int[] { -8, -2, 4 }) lampe(11, ETAGE + 5, z, 0); lampe(10, ETAGE + 5, 10, 0);
        escalier(13, RDC, 5, S, 2, 6, Material.DARK_OAK_STAIRS, LIVRES); for (int z = 6; z <= 10; z++) b(12, y, z, BARRE); for (int x = 13; x <= 14; x++) b(x, y, 5, BARRE); b(12, y, 5, BARRE);
    }

    // Chaque salle donne sur la nef et sur sa voisine.
    void portes() {
        for (int s = -1; s <= 1; s += 2) {
            int a = s < 0 ? -8 : 7, b = s < 0 ? -7 : 8;
            ouvrir(a, -8, b, -6, RDC, 4); ouvrir(a, 5, b, 7, RDC, 4); ouvrir(a, -7, b, -5, ETAGE, 4); ouvrir(a, 5, b, 7, ETAGE, 4);
            for (int z = -8; z <= -6; z++) boite(s * 9, RDC + 1, z, s * 9, RDC + 2, z, AIR);
            if (s < 0) ouvrir(-12, -1, -10, 0, RDC, 4); else ouvrir(10, -1, 12, 0, RDC, 4);
        }
    }

    // L'échelle cachée, dans l'angle des archives.
    void puits() {
        for (int f : new int[] { RDC, ETAGE }) for (int x = -14; x <= -12; x++) for (int z = 10; z <= 12; z++) boite(x, f + 1, z, x, f + 5, z, LIVRES);
        for (int y = RDC + 1; y <= ETAGE + 2; y++) b(-13, y, 11, AIR);
        echelle(-13, 11, RDC + 1, ETAGE + 1, O); b(-13, ETAGE + 3, 11, LUEUR);
    }

    void toit() {
        // Les ailes, en ardoise ; la verrière de la nef, sur des arcs.
        for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 4; k++) { boite(s * 8, TOIT + k, -Z + k, s * (X - k), TOIT + k, Z - k, ARDOISE); if (k == 0) boite(s * 8, TOIT, -Z + 1, s * (X - 1), TOIT, Z - 1, SAPIN); }
        for (int s = -1; s <= 1; s += 2) { for (int z = -Z - 1; z <= Z + 1; z++) b(s * (X + 1), TOIT, z, de(Material.SMOOTH_STAIRS, s < 0 ? 4 : 5)); }
        for (int x = -NEF; x <= NEF; x++) {
            int h = (int) Math.round(Math.sqrt(NEF * NEF + 1 - x * x) * .75);
            int v = (int) Math.round(Math.sqrt(Math.max(0, NEF * NEF + 1 - (Math.abs(x) + 1) * (Math.abs(x) + 1))) * .75);
            for (int z = -Z; z <= Z; z++) {
                boolean bout = Math.abs(z) == Z, arc = Math.floorMod(z, 5) == 0 || x == 0;
                for (int k = 0; k <= h; k++) b(x, TOIT + k, z, k == h || k > v && Math.abs(x) < NEF ? (arc || bout ? QUARTZ : VERRE) : bout ? (k > 0 && Math.abs(x) < 5 && x % 2 != 0 ? VITRE : TAILLE) : Math.abs(x) == NEF ? QUARTZ : AIR);
            }
        }
    }

    void facades() {
        for (int f : new int[] { RDC, ETAGE }) for (int s = -1; s <= 1; s += 2) {
            for (int z : new int[] { -4, 4 }) if (!(f == RDC && z == 4 && s > 0)) fenetre(s * X, f + 2, f == RDC && z < 0 ? s < 0 ? -11 : -3 : z, s < 0 ? O : E, 0, 3, f == ETAGE ? s < 0 ? 13 : 9 : z < 0 ? s < 0 ? 14 : 11 : 13);
            for (int q = -1; q <= 1; q += 2) if (!(q > 0 && s < 0)) fenetre(s * (q > 0 ? 10 : 12), f + 2, q * Z, q < 0 ? N : S, 0, 3, f == ETAGE ? 9 : q < 0 ? s < 0 ? 14 : 11 : 4);
        }
        // Dehors, la pierre recouvre le papier peint : colonnes de quartz et grand portail.
        for (int x = -X - 1; x <= X + 1; x++) for (int z = -Z - 1; z <= Z + 1; z++) {
            if (Math.abs(x) <= X && Math.abs(z) <= Z) continue;
            boolean colonne = (Math.abs(z) == Z + 1 ? Math.floorMod(x, 4) == 0 : Math.floorMod(z, 6) == 1) || Math.abs(x) == X + 1 && Math.abs(z) == Z + 1;
            for (int y = RDC + 1; y < TOIT; y++) {
                int ix = Math.max(-X, Math.min(X, x)), iz = Math.max(-Z, Math.min(Z, z)), id = c.id(ix, y, iz);
                if (id == VITRE.id() || id == Material.STAINED_GLASS_PANE.getId()) b(x, y, z, AIR); else b(x, y, z, colonne ? PILIER : y == RDC + 1 || y == ETAGE || y == TOIT - 1 ? TAILLE : BRIQUE);
            }
        }
        boite(-2, RDC + 1, Z + 1, 2, RDC + 5, Z + 1, TAILLE); boite(-1, RDC + 1, Z + 1, 1, RDC + 4, Z + 1, NOYER); b(-1, RDC + 2, Z + 2, LUEUR); b(-1, RDC + 2, Z + 2, AIR);
        for (int s = -1; s <= 1; s += 2) { boite(s * 3, RDC + 1, Z + 3, s * 3, RDC + 6, Z + 3, PILIER); b(s * 2, RDC + 6, Z + 2, LUEUR); } boite(-4, RDC + 7, Z + 1, 4, RDC + 7, Z + 4, QUARTZ);
    }
}
