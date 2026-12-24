package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.AIR;
import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Location;
import org.bukkit.Material;

// Un puits du Dropper : ses parois, son balcon de départ, son bassin, et le passage par où l'on descend. Le décor
// (PuitsFaciles, PuitsMoyens, PuitsDifficiles) peut remplir ce qu'il veut : le passage est percé après lui, donc un
// puits se finit toujours. Coordonnées autour du centre du puits, hauteurs du monde.
//
// En chute, on ne se déplace que de 0,28 bloc par tic, et de 0,2 en vrai jeu ; à mi-hauteur, 30 blocs passent en dix
// tics. Deux trous qui se suivent ne peuvent donc être décalés que d'un ou deux blocs en bas, de quatre en haut.
final class Puits {
    enum Niveau {
        FACILE("facile", "§a"), MOYEN("moyenne", "§e"), DIFFICILE("difficile", "§c");
        final String nom, couleur;
        Niveau(String nom, String couleur) { this.nom = nom; this.couleur = couleur; }
    }

    interface Decor { void faire(Puits p, Chantier c); }
    interface Forme { double en(double x, double z); }              // distance au centre, à la façon du puits
    interface Paroi { B en(int x, int y, int z, double angle); }

    static final int EAU = 13, FOND = EAU - 4, ECART = 64;           // surface de l'eau ; sous le portail ; entre deux puits
    static final Forme ROND = Math::hypot, CARRE = (x, z) -> Math.max(Math.abs(x), Math.abs(z)),
        HEXAGONE = (x, z) -> Math.max(Math.abs(x), Math.abs(x) / 2 + Math.abs(z) * .866),
        COQUE = (x, z) -> Math.pow(Math.pow(Math.abs(x) * 1.3, 4) + Math.pow(Math.abs(z), 4), .25);

    static final List<Puits> TOUS = new ArrayList<>();

    final String id;
    final Niveau niveau;
    final int haut;                                                 // plancher du balcon
    final double r;                                                 // rayon intérieur, selon la forme
    final double[][] passage;                                       // hauteur, x, z, rayon ; du haut vers le bas, l'eau en dernier
    final Forme forme;
    final Decor decor;
    final Paroi paroi;
    B rive = de(Material.STONE), balcon = SAPIN, garde = de(Material.SPRUCE_FENCE), lampe = LUEUR;
    int cx, cz, sorties;                                            // place sur la carte ; parties où il est sorti depuis le lancement

    Puits(String id, Niveau niveau, int haut, double r, Forme forme, double[][] passage, Paroi paroi, Decor decor) {
        this.id = id; this.niveau = niveau; this.haut = haut; this.r = r; this.forme = forme; this.passage = passage; this.paroi = paroi; this.decor = decor;
        cx = (TOUS.size() % 3 - 1) * ECART; cz = (TOUS.size() / 3 - 1) * ECART;
        TOUS.add(this);
    }

    static { PuitsFaciles.creer(); PuitsMoyens.creer(); PuitsDifficiles.creer(); }

    static void construire(Chantier ch) { for (Puits p : TOUS) p.batir(new Chantier(ch.p, ch.ox + p.cx, ch.oz + p.cz, p.id.hashCode())); }

    // ---------- en jeu ----------

    // Face au vide, par rangs de six.
    Location depart(Terrain t, int n) { return new Location(t.monde, t.ox + cx + (n % 6 - 2.5) * 1.5 + .5, haut + 1, t.oz + cz - r + 2.2 + n / 6 % 2 * 1.6 + .5, 0, 40); }

    private double[] bassin() { return passage[passage.length - 1]; }

    private boolean bassin(Terrain t, Location l, double marge) { double[] b = bassin(); return Math.hypot(t.x(l) - cx - .5 - b[1], t.z(l) - cz - .5 - b[2]) < b[3] + marge; }

    boolean eau(Terrain t, Location l) { return l.getY() < EAU + 1 && bassin(t, l, 1); }

    boolean portail(Terrain t, Location l) { return l.getY() < FOND + 2.3 && bassin(t, l, 1); }

    // Ce qui reste à tomber, de 1 à 0.
    double reste(double y) { return Math.max(0, Math.min(1, (y - EAU) / (haut + 1 - EAU))); }

    // ---------- construction ----------

    // Le centre et le rayon du passage à cette hauteur ; null : au-dessus ou en dessous.
    double[] passage(double y) {
        for (int i = 1; i < passage.length; i++) {
            double[] a = passage[i - 1], b = passage[i];
            if (y > a[0] || y < b[0]) continue;
            double t = (a[0] - y) / (a[0] - b[0]);
            return new double[] { a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, i == passage.length - 1 ? a[3] : Math.min(a[3], b[3]) };
        }
        return null;
    }

    // À quelle distance du bord du passage ? Négatif : dedans.
    double ecart(int x, int y, int z) { double[] p = passage(y); return p == null ? 99 : Math.hypot(x - p[0], z - p[1]) - p[2]; }

    private void batir(Chantier c) {
        decor.faire(this, c);
        int n = 27;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            double f = forme.en(x, z), a = Math.atan2(z, x);
            if (f <= r) continue;
            for (int y = FOND - 1; y <= haut + 14; y++) c.bloc(x, y, z, f > r + 2.6 || y > haut + 7 ? AIR : paroi.en(x, y, z, a));
        }
        for (int y = haut + 6; y > EAU; y--) {
            double[] p = passage(y);
            if (p != null) c.disque((int) Math.round(p[0]), y, (int) Math.round(p[1]), p[2] + 2, (x, z, d) -> Math.hypot(x - p[0], z - p[1]) <= p[2] ? AIR : null);
        }
        fond(c);
        balcon(c);
    }

    private void fond(Chantier c) {
        double[] b = bassin();
        int n = (int) r + 6;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            if (forme.en(x, z) > r) continue;
            boolean eau = Math.hypot(x - b[1], z - b[2]) <= b[3];
            c.bloc(x, FOND - 1, z, rive);
            for (int y = FOND; y <= EAU; y++) c.bloc(x, y, z, !eau || y == FOND ? rive : y == FOND + 1 ? de(Material.ENDER_PORTAL) : Decors.EAU);
            if (eau) for (int y = EAU + 1; y < EAU + 9; y++) c.bloc(x, y, z, AIR);
        }
    }

    private void balcon(Chantier c) {
        int z0 = (int) -r - 2, z1 = (int) -r + 5;
        for (int x = -5; x <= 5; x++) for (int z = z0; z <= z1; z++) {
            for (int h = 1; h <= 6; h++) if (forme.en(x, z) <= r) c.bloc(x, haut + h, z, AIR);
            if (forme.en(x, z) > r) continue;
            c.bloc(x, haut, z, balcon);
            if (Math.abs(x) == 5) c.bloc(x, haut + 1, z, garde);
        }
        // Deux consoles dessous, une lampe à chaque coin.
        for (int q = -1; q <= 1; q += 2) {
            for (int i = 0; i < 5; i++) for (int k = 0; k <= i; k++) if (forme.en(q * 4, z1 - 1 - i) <= r) c.bloc(q * 4, haut - 1 - k, z1 - 1 - i, balcon);
            c.bloc(q * 5, haut + 2, z1, lampe); c.bloc(q * 5, haut + 1, z1, garde);
        }
    }

    // ---------- outils du décor ----------

    // Un étage percé au passage : la fonction choisit le bloc d'après la distance au bord du trou (0 : au ras).
    interface Etage { B en(int x, int z, double bord); }

    void etage(Chantier c, int y, Etage e) {
        double[] p = passage(y);
        int n = (int) r + 5;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            if (forme.en(x, z) > r) continue;
            double bord = Math.hypot(x - p[0], z - p[1]) - p[2];
            B b = bord <= 0 ? null : e.en(x, z, bord);
            if (b != null) c.bloc(x, y, z, b);
        }
    }

    // Une barre ronde d'un point à l'autre, d'un rayon qui peut changer en route.
    static void barre(Chantier c, double x0, double y0, double z0, double x1, double y1, double z1, double r0, double r1, B b) {
        int n = (int) Math.ceil(Math.max(Math.abs(x1 - x0), Math.max(Math.abs(y1 - y0), Math.abs(z1 - z0))) * 1.5) + 1;
        for (int i = 0; i <= n; i++) { double t = i / (double) n; bille(c, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, z0 + (z1 - z0) * t, r0 + (r1 - r0) * t, b); }
    }

    static void bille(Chantier c, double x, double y, double z, double r, B b) {
        if (r < .6) { c.bloc((int) Math.round(x), (int) Math.round(y), (int) Math.round(z), b); return; }
        for (int i = (int) Math.floor(x - r); i <= x + r; i++) for (int j = (int) Math.floor(y - r); j <= y + r; j++) for (int k = (int) Math.floor(z - r); k <= z + r; k++)
            if ((i - x) * (i - x) + (j - y) * (j - y) + (k - z) * (k - z) <= r * r) c.bloc(i, j, k, b);
    }

    // Une lampe au bout d'une chaîne.
    static void pendre(Chantier c, int x, int y, int z, int long_, B chaine, B lampe) { for (int i = 1; i <= long_; i++) c.bloc(x, y - i, z, chaine); c.bloc(x, y - long_ - 1, z, lampe); }

    // Un point pris au hasard, loin du passage (à plus de « loin » de son bord) et des parois ; null : pas trouvé.
    int[] place(Chantier c, int y, double loin, double paroi) {
        for (int k = 0; k < 40; k++) {
            int n = (int) r, x = c.hasard.nextInt(2 * n + 1) - n, z = c.hasard.nextInt(2 * n + 1) - n;
            double[] p = passage(y);
            if (forme.en(x, z) < r - paroi && (p == null || Math.hypot(x - p[0], z - p[1]) > p[2] + loin)) return new int[] { x, z };
        }
        return null;
    }
}
