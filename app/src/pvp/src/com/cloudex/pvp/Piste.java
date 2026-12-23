package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.World;

// Le parcours d'une carte de Deathrun, en coordonnées de la carte : ses étapes, les portails qui les séparent
// et ses pièges. La carte le remplit une fois ; ses exemplaires et les parties ne font que le lire.
final class Piste {
    // r : où l'on revient (h = 0 : le sol), tourné vers la suite. chemin : par où l'on passe jusqu'au portail
    // suivant, pour classer les coureurs et savoir qui a quitté le parcours.
    // bords : les tronçons où l'on ne marche que sur le chemin, pas sur le muret d'à côté.
    record Etape(Bati r, int[][] chemin, int large, int bas, int haut, List<Bord> bords) {
        boolean ecarte(double x, double z) {
            for (Bord b : bords) {
                double dx = x - .5 - b.r.x, dz = z - .5 - b.r.z, v = dx * b.r.vx + dz * b.r.vz, u = Math.abs(dx * b.r.ux + dz * b.r.uz);
                // Plus loin, c'est un autre côté de la même étape.
                if (v >= b.v0 && v <= b.v1 && u > b.demi + .7 && u < b.demi + 9) return true;
            }
            return false;
        }

        // Distance parcourue le long du chemin, de 0 à longueur().
        double avance(double x, double y, double z) {
            double fait = 0, mieux = 0, pres = Double.MAX_VALUE;
            for (int i = 0; i + 1 < chemin.length; i++) {
                int[] a = chemin[i], b = chemin[i + 1];
                double dx = b[0] - a[0], dy = b[1] - a[1], dz = b[2] - a[2], l = Math.sqrt(dx * dx + dy * dy + dz * dz);
                double t = l == 0 ? 0 : Math.max(0, Math.min(1, ((x - .5 - a[0]) * dx + (y - 1 - a[1]) * dy + (z - .5 - a[2]) * dz) / (l * l)));
                double d = Math.pow(a[0] + dx * t - x + .5, 2) + Math.pow(a[1] + dy * t - y + 1, 2) * .5 + Math.pow(a[2] + dz * t - z + .5, 2);
                if (d < pres - 1e-6) { pres = d; mieux = fait + t * l; }
                fait += l;
            }
            return mieux;
        }

        double longueur() { double l = 0; for (int i = 0; i + 1 < chemin.length; i++) { int[] a = chemin[i], b = chemin[i + 1]; l += Math.sqrt(Math.pow(b[0] - a[0], 2) + Math.pow(b[1] - a[1], 2) + Math.pow(b[2] - a[2], 2)); } return l; }

        // Tombé trop bas, ou parti ailleurs.
        boolean dehors(double x, double y, double z) {
            int x0 = 9999, y0 = 9999, z0 = 9999, x1 = -9999, y1 = -9999, z1 = -9999;
            for (int[] p : chemin) { x0 = Math.min(x0, p[0]); y0 = Math.min(y0, p[1]); z0 = Math.min(z0, p[2]); x1 = Math.max(x1, p[0]); y1 = Math.max(y1, p[1]); z1 = Math.max(z1, p[2]); }
            return ecarte(x, z) || x < x0 - large || x > x1 + 1 + large || z < z0 - large || z > z1 + 1 + large || y < y0 + 1 - bas || y > y1 + 1 + haut;
        }
    }

    record Bord(Bati r, int demi, int v0, int v1) { }

    // Un portail de u = -demi à demi, haut de « haut » blocs, en travers du chemin.
    record Arche(Bati r, int demi, int haut) {
        boolean passe(double x, double y, double z) {
            int xa = r.wx(-demi, 0), xb = r.wx(demi, 0), za = r.wz(-demi, 0), zb = r.wz(demi, 0);
            return x > Math.min(xa, xb) - .3 && x < Math.max(xa, xb) + 1.3 && z > Math.min(za, zb) - .3 && z < Math.max(za, zb) + 1.3 && y > r.y + .5 && y < r.y + haut + 1;
        }
    }

    final List<Etape> etapes = new ArrayList<>();
    final List<Arche> arches = new ArrayList<>();         // arches.get(i) finit l'étape i ; la dernière est l'arrivée
    final List<Piege> pieges = new ArrayList<>();
    final List<long[]> dalles = new ArrayList<>();        // qui cèdent sous les pas
    final Map<Long, Integer> dalle = new HashMap<>();     // la dalle de chaque bloc
    final Map<Integer, B> teinte = new HashMap<>();       // les dalles qui ne sont pas du bloc commun
    final java.util.Set<Long> mines = new java.util.HashSet<>();   // les plaques à ne pas toucher
    final List<Long> porte = new ArrayList<>();           // la vitre du départ
    Bati podium; Acte.Style scene;                        // au milieu de la scène de fin (Podium), et de quoi elle est faite
    final List<java.util.function.Consumer<Chantier>> decors = new ArrayList<>();   // des actes (Acte.java)

    // chemin : points { u, h, v } dans le repère de l'étape. large : écart permis autour ; bas, haut : au-dessous et au-dessus.
    Piste etape(Bati r, int large, int bas, int haut, int[]... chemin) {
        int[][] c = new int[chemin.length][];
        for (int i = 0; i < c.length; i++) c[i] = new int[] { r.wx(chemin[i][0], chemin[i][2]), r.y + chemin[i][1], r.wz(chemin[i][0], chemin[i][2]) };
        etapes.add(new Etape(r, c, large, bas, haut, new ArrayList<>()));
        return this;
    }

    Piste etape(Bati r, int[]... chemin) { return etape(r, 14, 5, 12, chemin); }

    // Sur l'étape en cours : de v0 à v1, on ne s'écarte pas de plus de « demi » blocs.
    Piste bord(Bati r, int demi, int v0, int v1) { etapes.get(etapes.size() - 1).bords.add(new Bord(r, demi, v0, v1)); return this; }

    Piste arche(Bati r, int demi, int haut) { arches.add(new Arche(r, demi, haut)); return this; }

    Piste piege(String nom, Bati r, int periode, int pas, Piege.Peintre p) { pieges.add(new Piege(nom, r, periode, pas, p)); return this; }

    Piste dalle(Bati r, int u0, int h, int v0, int u1, int v1) {
        long[] l = new long[(u1 - u0 + 1) * (v1 - v0 + 1)];
        int n = 0;
        for (int u = u0; u <= u1; u++) for (int v = v0; v <= v1; v++) { l[n] = Piege.cle(r.wx(u, v), r.y + h, r.wz(u, v)); dalle.put(l[n++], dalles.size()); }
        dalles.add(l);
        return this;
    }

    Piste dalle(Bati r, int u0, int h, int v0, int u1, int v1, B b) { teinte.put(dalles.size(), b); return dalle(r, u0, h, v0, u1, v1); }

    // Le portail mène-t-il ailleurs ? Alors il y transporte.
    boolean loin(int etape) { Bati a = arches.get(etape).r, b = etapes.get(etape + 1).r; return Math.abs(a.x - b.x) + Math.abs(a.z - b.z) > 30; }

    Piste mine(Bati r, int u, int h, int v) { mines.add(Piege.cle(r.wx(u, v), r.y + h, r.wz(u, v))); return this; }

    Piste porte(Bati r, int demi, int haut, int v) { for (int u = -demi; u <= demi; u++) for (int h = 1; h <= haut; h++) porte.add(Piege.cle(r.wx(u, v), r.y + h, r.wz(u, v))); return this; }

    Location lieu(World w, int ox, int oz, int etape, double u, double v) {
        Bati r = etapes.get(etape).r;
        return new Location(w, ox + r.x + u * r.ux + v * r.vx + .5, r.y + 1, oz + r.z + u * r.uz + v * r.vz + .5, (float) Math.toDegrees(Math.atan2(-r.vx, r.vz)), 0);
    }

    // ---------- construction ----------

    // Les voiles des portails, la vitre du départ, les dalles qui cèdent et les mines : à poser après le décor.
    void construire(Chantier c, B dalle, Material plaque) {
        for (java.util.function.Consumer<Chantier> d : decors) d.accept(c);
        for (int i = 0; i < arches.size(); i++) {
            Arche a = arches.get(i);
            boolean fin = i == arches.size() - 1;
            for (int u = -a.demi; u <= a.demi; u++) for (int h = 1; h <= a.haut; h++) a.r.sur(c).bloc(u, h, 0, fin ? Chantier.AIR : de(Material.PORTAL, a.r.ux != 0 ? 1 : 2));
        }
        for (long k : porte) c.bloc(Piege.x(k), Piege.y(k), Piege.z(k), Material.STAINED_GLASS, 3);
        for (int n = 0; n < dalles.size(); n++) for (long k : dalles.get(n)) c.bloc(Piege.x(k), Piege.y(k), Piege.z(k), teinte.getOrDefault(n, dalle));
        for (long k : mines) c.bloc(Piege.x(k), Piege.y(k), Piege.z(k), plaque);
    }
}
