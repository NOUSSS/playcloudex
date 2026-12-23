package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Des morceaux d'architecture (colonnes, arcs, toits, tours, façades) dans un repère qu'on oriente : u vers
// le côté, h vers le haut, v vers le fond. Les escaliers se donnent par la direction où ils montent, dans ce
// repère : un même bâtiment se pose dans les quatre sens, et en miroir pour l'autre camp.
final class Bati {
    static final int DROITE = 0, GAUCHE = 1, FOND = 2, DEVANT = 3;
    static final int[][] SENS = { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } };

    final Chantier c;
    final int x, y, z, ux, uz, vx, vz;

    Bati(Chantier c, int x, int y, int z, int ux, int uz, int vx, int vz) { this.c = c; this.x = x; this.y = y; this.z = z; this.ux = ux; this.uz = uz; this.vx = vx; this.vz = vz; }

    // Le camp A (-1) ou B (1) : v s'éloigne du centre de la carte, h = 0 au sol.
    static Bati camp(Chantier c, int s) { return new Bati(c, 0, Chantier.SOL, 0, 1, 0, 0, s); }

    // Une façade en (x, y, z) qui regarde vers (fx, fz) : v s'enfonce derrière elle.
    static Bati face(Chantier c, int x, int y, int z, int fx, int fz) { return new Bati(c, x, y, z, fz, fx, -fx, -fz); }

    // Un chemin qui part de (x, y, z) vers dir : 0 est, 1 sud, 2 ouest, 3 nord. v avance, u va à droite.
    static Bati route(int x, int y, int z, int dir) { int fx = dir == 0 ? 1 : dir == 2 ? -1 : 0, fz = dir == 1 ? 1 : dir == 3 ? -1 : 0; return new Bati(null, x, y, z, -fz, fx, fx, fz); }

    // Le même repère, pour construire avec ce chantier.
    Bati sur(Chantier c) { return new Bati(c, x, y, z, ux, uz, vx, vz); }

    // Le même repère, déplacé.
    Bati a(int u, int h, int v) { return new Bati(c, x + u * ux + v * vx, y + h, z + u * uz + v * vz, ux, uz, vx, vz); }

    // Le même, retourné de gauche à droite.
    Bati miroir() { return new Bati(c, x, y, z, -ux, -uz, vx, vz); }

    // Le même, u et v échangés : pour un toit dont le faîte va dans l'autre sens.
    Bati couche() { return new Bati(c, x, y, z, vx, vz, ux, uz); }

    int wx(int u, int v) { return x + u * ux + v * vx; }
    int wz(int u, int v) { return z + u * uz + v * vz; }

    Bati bloc(int u, int h, int v, B b) { c.bloc(wx(u, v), y + h, wz(u, v), b); return this; }

    boolean vide(int u, int h, int v) { return c.vide(wx(u, v), y + h, wz(u, v)); }

    Bati boite(int u0, int h0, int v0, int u1, int h1, int v1, B b) {
        for (int u = Math.min(u0, u1); u <= Math.max(u0, u1); u++) for (int h = Math.min(h0, h1); h <= Math.max(h0, h1); h++) for (int v = Math.min(v0, v1); v <= Math.max(v0, v1); v++) bloc(u, h, v, b);
        return this;
    }

    // Un escalier qui monte vers « sens » ; à l'envers, son dos plein est de ce côté-là aussi.
    Bati marche(int u, int h, int v, Material m, int sens, boolean envers) {
        int dx = SENS[sens][0] * ux + SENS[sens][1] * vx, dz = SENS[sens][0] * uz + SENS[sens][1] * vz;
        return bloc(u, h, v, de(m, (dx > 0 ? 0 : dx < 0 ? 1 : dz > 0 ? 2 : 3) | (envers ? 4 : 0)));
    }

    Bati marches(int u0, int v0, int u1, int v1, int h, Material m, int sens, boolean envers) {
        for (int u = Math.min(u0, u1); u <= Math.max(u0, u1); u++) for (int v = Math.min(v0, v1); v <= Math.max(v0, v1); v++) marche(u, h, v, m, sens, envers);
        return this;
    }

    // Une corniche (ou un pied) tout autour d'un rectangle, d'un bloc vers l'extérieur.
    Bati corniche(int u0, int v0, int u1, int v1, int h, Material m, boolean envers) {
        marches(u0, v0 - 1, u1, v0 - 1, h, m, FOND, envers); marches(u0, v1 + 1, u1, v1 + 1, h, m, DEVANT, envers);
        marches(u0 - 1, v0 - 1, u0 - 1, v1 + 1, h, m, DROITE, envers); marches(u1 + 1, v0 - 1, u1 + 1, v1 + 1, h, m, GAUCHE, envers);
        return this;
    }

    // Colonne d'un bloc, avec sa base et son chapiteau.
    Bati colonne(int u, int v, int h0, int h1, B fut, Material moulure) {
        for (int h = h0; h <= h1; h++) bloc(u, h, v, fut);
        if (moulure != null) { corniche(u, v, u, v, h0, moulure, false); corniche(u, v, u, v, h1, moulure, true); }
        return this;
    }

    // Un mur percé d'un arc en plein cintre, de u0 à u1 (l'ouverture), qui part à « naissance » et monte
    // jusqu'à « haut » compris ; l'arc est adouci par des marches à l'envers.
    Bati arc(int u0, int u1, int naissance, int haut, int v0, int v1, B b, Material moulure) {
        double m = (u0 + u1) / 2.0, r = (u1 - u0 + 1) / 2.0;
        for (int u = u0; u <= u1; u++) {
            int o = naissance + (int) Math.round(Math.sqrt(Math.max(0, r * r - (u - m) * (u - m))));
            for (int v = v0; v <= v1; v++) for (int h = o; h <= haut; h++) {
                if (h == o && moulure != null && Math.abs(u - m) > .6) marche(u, h, v, moulure, u < m ? GAUCHE : DROITE, true); else bloc(u, h, v, b);
            }
        }
        return this;
    }

    interface Mur { B en(int h, double angle); }

    // Tour ronde creuse d'un seul bloc d'épaisseur : le mur choisit son bloc par hauteur et par angle (null : fenêtre).
    Bati tour(int u, int v, double r, int h0, int h1, Mur m) {
        int n = (int) Math.ceil(r);
        for (int a = -n; a <= n; a++) for (int b = -n; b <= n; b++) {
            double d = Math.sqrt(a * a + b * b);
            if (d > r || d <= r - 1.35) continue;
            for (int h = h0; h <= h1; h++) { B t = m.en(h, Math.atan2(b, a)); if (t != null) bloc(u + a, h, v + b, t); }
        }
        return this;
    }

    Bati disque(int u, int h, int v, double r0, double r1, B b) {
        int n = (int) Math.ceil(r1);
        for (int a = -n; a <= n; a++) for (int o = -n; o <= n; o++) { double d = Math.sqrt(a * a + o * o); if (d <= r1 && d >= r0) bloc(u + a, h, v + o, b); }
        return this;
    }

    // Toit pointu ; « pente » : hauteur par bloc de rayon. Un liseré au bord.
    Bati cone(int u, int v, double r, int h, double pente, B b, B liser) {
        int haut = (int) Math.round(r * pente);
        for (int i = 0; i <= haut; i++) { double ri = r * (1 - i / (double) haut) + .3; disque(u, h + i, v, Math.max(0, ri - 2.2), ri, i == 0 && liser != null ? liser : b); }
        return this;
    }

    // Demi-sphère creuse à nervures, un lanternon au sommet.
    Bati dome(int u, int v, int h, double r, B b, B nervure, B lanterne, B fleche) {
        int n = (int) Math.ceil(r);
        for (int a = -n; a <= n; a++) for (int o = -n; o <= n; o++) for (int i = 0; i <= n; i++) {
            double d = Math.sqrt(a * a + o * o + i * i);
            if (d > r || d < r - 1.5) continue;
            bloc(u + a, h + i, v + o, a == 0 || o == 0 || Math.abs(a) == Math.abs(o) ? nervure : b);
        }
        for (int i = 0; i < 3; i++) disque(u, h + n + i, v, 0, 1.5, i == 1 ? lanterne : nervure);
        disque(u, h + n + 3, v, 0, 1, fleche); bloc(u, h + n + 4, v, fleche); bloc(u, h + n + 5, v, fleche);
        return this;
    }

    // Bulbe : dôme en oignon, d'un rayon r et d'une hauteur 2 r, sa flèche au bout.
    Bati bulbe(int u, int v, int h, double r, B b, B nervure, B fleche) {
        double[] profil = { .8, .98, 1.08, 1.1, 1.02, .88, .68, .48, .3, .18, .1 };
        int n = (int) Math.round(r * 2.1);
        for (int i = 0; i <= n; i++) {
            double t = i / (double) n * (profil.length - 1); int k = (int) Math.min(profil.length - 2, t);
            double ri = r * (profil[k] + (profil[k + 1] - profil[k]) * (t - k));
            int m = (int) Math.ceil(ri);
            for (int a = -m; a <= m; a++) for (int o = -m; o <= m; o++) { double d = Math.sqrt(a * a + o * o); if (d <= ri && d >= ri - 2) bloc(u + a, h + i, v + o, a == 0 || o == 0 || Math.abs(a) == Math.abs(o) ? nervure : b); }
        }
        for (int i = 1; i < 4; i++) bloc(u, h + n + i, v, fleche);
        return this;
    }

    // Toit à deux pans, faîte dans le sens de v : débord d'un bloc, pignons bouchés.
    Bati toit(int u0, int u1, int v0, int v1, int h, Material marche, B faite, B pignon) {
        int a = u0 - 1, b = u1 + 1, k = 0;
        for (; a < b; a++, b--, k++) {
            marches(a, v0 - 1, a, v1 + 1, h + k, marche, DROITE, false); marches(b, v0 - 1, b, v1 + 1, h + k, marche, GAUCHE, false);
            for (int v : new int[] { v0 - 1, v1 + 1 }) if (k > 0) { marche(a, h + k - 1, v, marche, GAUCHE, true); marche(b, h + k - 1, v, marche, DROITE, true); }
            for (int u = a + 1; u < b; u++) { bloc(u, h + k, v0, pignon); bloc(u, h + k, v1, pignon); }
        }
        if (a == b) boite(a, h + k, v0 - 1, a, h + k, v1 + 1, faite); else boite(a, h + k, v0 - 1, b, h + k, v1 + 1, faite);
        return this;
    }

    // Toit à quatre pans.
    Bati croupe(int u0, int v0, int u1, int v1, int h, Material marche, B faite, int etages) {
        for (int k = 0; k < etages && u0 + k <= u1 - k && v0 + k <= v1 - k; k++) {
            boite(u0 + k, h + k, v0 + k, u1 - k, h + k, v1 - k, faite);
            corniche(u0 + k, v0 + k, u1 - k, v1 - k, h + k, marche, false);
        }
        return this;
    }

    // Garde-corps : dalles sur des potelets.
    Bati balustrade(int u0, int v0, int u1, int v1, int h, B potelet, B dalle, B pilier) {
        int n = Math.max(Math.abs(u1 - u0), Math.abs(v1 - v0));
        for (int i = 0; i <= n; i++) {
            int u = u0 + (n == 0 ? 0 : (u1 - u0) * i / n), v = v0 + (n == 0 ? 0 : (v1 - v0) * i / n);
            boolean p = i % 5 == 0 || i == n;
            bloc(u, h, v, p ? pilier : potelet); bloc(u, h + 1, v, dalle);
        }
        return this;
    }

    // Étendard de laine pendu contre un mur, aux couleurs du camp, un losange d'or au milieu, le bas en pointe.
    Bati etendard(int u, int v, int haut, int bas, int demi, B toile, B bord, B embleme) {
        int m = (haut + bas) / 2 + 1;
        for (int h = bas; h <= haut; h++) for (int i = -demi; i <= demi; i++) {
            if (h - bas < Math.abs(i)) continue;
            bloc(u + i, h, v, Math.abs(i) + Math.abs(h - m) <= Math.min(1, demi) ? embleme : Math.abs(i) == demi || h - bas == Math.abs(i) ? bord : toile);
        }
        return this;
    }

    // Cyprès : une flamme de feuilles sombres.
    Bati cypres(int u, int h, int v, int haut) {
        for (int i = 0; i < haut; i++) { double r = i < 1 ? 0 : 1.45 * Math.sin(Math.PI * Math.min(1, (i + 1.5) / haut)) ; disque(u, h + i, v, 0, r, de(Material.LEAVES, 1 | 4)); if (i < haut - 2) bloc(u, h + i, v, de(Material.LOG, 1)); }
        return bloc(u, h + haut, v, de(Material.LEAVES, 1 | 4));
    }
}
