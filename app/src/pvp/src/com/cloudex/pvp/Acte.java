package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import com.cloudex.pvp.Piege.Profil;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;
import org.bukkit.Material;

// Une partie d'une carte de Deathrun, sur sa propre île : un portail y mène, un autre en part. Le constructeur
// d'un acte ajoute à la piste, étape par étape, le chemin, ses pièges et ce qu'il faut bâtir autour.
abstract class Acte {
    static final int ECART = 200;          // d'une île à l'autre
    static final int PAS = 52, BOUT = 47;  // d'une place à la suivante, et le portail au bout de l'étape

    // De quoi est faite une architecture. sol, mur : au choix, bloc par bloc.
    record Style(B[] sol, B[] mur, B bord, B pilier, B grille, B lampe, B accent, Material marche) { }

    static final B AIR = Chantier.AIR, LAMPE = de(Material.GLOWSTONE), FEU = de(Material.FIRE), LAVE = de(Material.STATIONARY_LAVA), ROUGE = argile(14), BARREAU = de(Material.IRON_FENCE), ACIER = de(Material.IRON_BLOCK), REDSTONE = de(Material.REDSTONE_BLOCK);

    final Piste p;
    final int dx;
    Style s;
    int fond;                              // jusqu'où descendent les piliers

    Acte(Piste p, int dx) { this.p = p; this.dx = dx; }

    Bati r(int x, int y, int z, int dir) { return Bati.route(x + dx, y, z, dir); }

    void decor(Consumer<Chantier> d) { p.decors.add(d); }

    static int[] pt(int u, int h, int v) { return new int[] { u, h, v }; }

    // Une montée (ou une descente) de dh blocs, étalée de v0 à v1.
    static Profil pente(int v0, int v1, int dh) { return v -> v <= v0 ? 0 : v >= v1 ? dh : (int) Math.round(dh * (v - v0) / (double) (v1 - v0)); }

    static final Profil PLAT = v -> 0;

    static B choix(Chantier c, B[] l, int x, int y, int z) { return l[(int) (Chantier.alea(c.graine + y * 37L, x, z) * l.length)]; }

    // Une étape tout droit, avec son portail au bout ; l : où il est.
    Bati droite(Bati r, int l, Profil h, int demi) {
        List<int[]> c = new ArrayList<>();
        for (int v = 0; v < l; v += 3) c.add(pt(0, h.en(v), v));
        c.add(pt(0, h.en(l), l));
        p.etape(r, 9, 6, 13, c.toArray(new int[0][])).arche(r.a(0, h.en(l), l), 2, 4);
        if (demi > 0) p.bord(r, demi, 6, l - 5);
        Style s = this.s;
        decor(k -> portail(r.a(0, h.en(l), l).sur(k), s, 2, 4));
        return r;
    }

    // ---------- morceaux ----------

    // Le chemin : dallage, bordure, escaliers là où il monte, piliers tous les « pile » blocs (0 : aucun).
    void sol(Chantier c, Bati r, Profil h, int demi, int v0, int v1, int pile, boolean garde) {
        Bati b = r.sur(c);
        for (int v = v0; v <= v1; v++) {
            int n = h.en(v), a = h.en(v - 1);
            for (int u = -demi - 1; u <= demi + 1; u++) {
                boolean cote = Math.abs(u) > demi;
                b.bloc(u, n, v, cote ? s.bord : choix(c, s.sol, b.wx(u, v), 0, b.wz(u, v))).bloc(u, n - 1, v, s.bord);
                if (n - a > 1 || a - n > 1) b.bloc(u, n - 2, v, s.bord);
                if (cote) { if (garde) b.bloc(u, n + 1, v, v % 6 == 0 ? s.pilier : s.grille).bloc(u, n + 2, v, v % 6 == 0 ? s.lampe : s.grille); continue; }
                if (v > v0 && n > a) b.marche(u, n, v, s.marche, Bati.FOND, false);
                if (v > v0 && n < a) b.marche(u, n + 1, v, s.marche, Bati.DEVANT, false);
            }
            if (pile > 0 && Math.floorMod(v - v0, pile) == pile / 2) pilier(b, v, n - 2, demi);
        }
    }

    // Un pilier sous le chemin, évasé en haut.
    void pilier(Bati b, int v, int h, int demi) {
        for (int k = h; b.y + k > fond; k--) { int l = Math.max(1, demi + 1 - (h - k)); for (int u = -l; u <= l; u++) for (int o = 0; o <= 1; o++) if (l < 2 || Math.abs(u) < l || h - k < 3) b.bloc(u, k, v + o, Math.abs(u) == l ? s.bord : choix(b.c, s.mur, u, k, v)); }
    }

    // Deux murs le long du chemin, à demi + 1 ; « fenetres » : ajourés entre les pilastres.
    void murs(Chantier c, Bati r, Profil h, int demi, int v0, int v1, int haut, boolean fenetres) {
        Bati b = r.sur(c);
        for (int v = v0; v <= v1; v++) for (int q = -1; q <= 1; q += 2) {
            int n = h.en(v), k = Math.floorMod(v - v0, 6), u = q * (demi + 1);
            for (int e = -2; e <= haut; e++) b.bloc(u, n + e, v, k == 0 ? s.pilier : e == haut ? s.bord : fenetres && k > 1 && k < 5 && e > 1 && e < haut - 1 ? s.grille : choix(c, s.mur, b.wx(u, v), n + e, b.wz(u, v)));
            if (k == 0) { b.boite(u + q, n - 2, v, u + q, n + haut - 1, v, s.pilier).marche(u + q, n + haut, v, s.marche, q < 0 ? Bati.DROITE : Bati.GAUCHE, false); }
        }
    }

    // Un plafond ; ajoure : des poutres seulement, tous les six blocs.
    void plafond(Chantier c, Bati r, Profil h, int demi, int v0, int v1, int haut, boolean ajoure) {
        Bati b = r.sur(c);
        for (int v = v0; v <= v1; v++) {
            int k = Math.floorMod(v - v0, 6), n = h.en(v) + haut + 1;
            if (k == 0) b.boite(-demi - 1, n, v, demi + 1, n, v, s.pilier).bloc(0, n - 1, v, s.lampe).marche(-demi, n - 1, v, s.marche, Bati.GAUCHE, true).marche(demi, n - 1, v, s.marche, Bati.DROITE, true);
            else if (!ajoure) for (int u = -demi - 1; u <= demi + 1; u++) b.bloc(u, n, v, choix(c, s.mur, u, n, v));
        }
    }

    // Une place ronde où l'on change de direction, quatre lampadaires, un pied qui s'affine.
    void place(int x, int y, int z, int rayon) {
        Style s = this.s; int fond = this.fond;
        decor(c -> {
            int cx = x + dx;
            c.disque(cx, y, z, rayon + .4, (a, b, d) -> d > rayon - .7 ? s.bord : d < 1.5 ? s.accent : (a + b & 1) == 0 && d < rayon - 2 ? s.bord : choix(c, s.sol, a, y, b));
            for (int k = y - 1; k > fond; k--) { double q = Math.max(1.8, rayon - (y - 1 - k) * .8); int h = k; c.disque(cx, k, z, q, (a, b, d) -> d > q - 1.6 || h == y - 1 ? choix(c, s.mur, a, h, b) : null); }
            for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) { int o = (int) Math.round(rayon * .7); c.boite(cx + a * o, y + 1, z + b * o, cx + a * o, y + 3, z + b * o, s.pilier); c.bloc(cx + a * o, y + 4, z + b * o, s.lampe); }
        });
    }

    // La scène de fin : au large, tournée vers cette île.
    void podium(int y, Style s) { p.podium = r(0, y, 125, 3); p.scene = s; }

    void place(Bati r) { place(r.x - dx, r.y, r.z, 5); }

    static void portail(Bati b, Style s, int demi, int haut) {
        for (int q = -1; q <= 1; q += 2) {
            b.boite(q * (demi + 1), 0, 0, q * (demi + 1), haut + 1, 0, OBSIDIENNE).boite(q * (demi + 2), -1, 0, q * (demi + 2), haut + 1, 0, s.pilier).bloc(q * (demi + 2), haut + 2, 0, s.lampe);
            b.marche(q * (demi + 1), haut + 2, 0, s.marche, q < 0 ? Bati.DROITE : Bati.GAUCHE, false);
        }
        b.boite(-demi, haut + 1, 0, demi, haut + 1, 0, OBSIDIENNE).boite(-demi, haut + 2, 0, demi, haut + 2, 0, s.bord).bloc(0, haut + 2, 0, s.accent).bloc(0, haut + 3, 0, s.accent).boite(-demi, 0, 0, demi, 0, 0, OBSIDIENNE);
    }

    // Une bande de couleur au sol, là où passe un piège.
    void marque(Chantier c, Bati r, Profil h, int demi, int v0, int v1, B b) { for (int v = v0; v <= v1; v++) r.sur(c).boite(-demi, h.en(v), v, demi, h.en(v), v, b); }

    // Une île : son relief est donné en chaque point (rien si null). haut[0] : la surface, haut[1] : le dessous.
    interface Relief { int[] en(int x, int z); }
    static void ile(Chantier c, int dx, int rayon, Relief f, B dessus, B sous, B roche) {
        for (int x = -rayon; x <= rayon; x++) for (int z = -rayon; z <= rayon; z++) {
            int[] h = f.en(x, z);
            if (h == null) continue;
            for (int y = h[1]; y <= h[0]; y++) if (y > h[0] - 6 || y < h[1] + 3 || Math.max(Math.abs(x), Math.abs(z)) > rayon - 8) c.bloc(x + dx, y, z, y == h[0] ? dessus : y > h[0] - 3 ? sous : roche);
        }
    }

    // La forme de l'île : 0 au centre, 1 au bord, bosselée.
    static double contour(Chantier c, int x, int z, double rayon) { double a = Math.abs(x) / rayon, b = Math.abs(z) / rayon; return Math.pow(Math.pow(a, 4) + Math.pow(b, 4), .25) + (c.bruit(x * .1 + 70, z * .1) - .5) * .12; }
}
