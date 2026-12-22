package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Un personnage géant, bâti comme un joueur de Minecraft (tête de 8, corps de 8 × 12 × 4, bras et jambes
// de 4 × 12 × 4) mais où une unité fait « k » blocs : à k = 2, 64 blocs de haut et des visages de 16 × 16.
// Repère du personnage, vu de face : u vers la droite de celui qui le regarde, h vers le haut (0 aux
// pieds), v vers l'avant. Les mesures sont en unités et acceptent les demis.
final class Statue {
    final Chantier c;
    final int x, y, z, fx, fz, k;
    // Pivot en cours (bras ou jambe levé) : null la plupart du temps.
    private double pu, ph, pv, cos = 1, sin, cosC = 1, sinC;
    private boolean tourne;

    // (fx, fz) : la direction du regard, (1, 0), (-1, 0), (0, 1) ou (0, -1).
    Statue(Chantier c, int x, int y, int z, int fx, int fz, int k) { this.c = c; this.x = x; this.y = y; this.z = z; this.fx = fx; this.fz = fz; this.k = k; }

    static B laine(int d) { return de(Material.WOOL, d); }
    static B argile(int d) { return de(Material.STAINED_CLAY, d); }
    static final B PEAU = argile(0), NOIR = laine(15), BLANC = laine(0), ROUGE = laine(14), BORDEAUX = argile(14), ORANGE = laine(1), JAUNE = laine(4), VERT = laine(13), CITRON = laine(5), BRUN = laine(12),
        BRUN_NOIR = de(Material.WOOD, 5), GRIS = laine(7), GRIS_CLAIR = laine(8), CIEL = laine(3), BLEU = laine(11), CYAN = laine(9), VIOLET = laine(10), MAGENTA = laine(2), ROSE = laine(6),
        OR = de(Material.GOLD_BLOCK), FER = de(Material.IRON_BLOCK), PAILLE = de(Material.HAY_BLOCK), LUEUR = de(Material.GLOWSTONE), CHARBON = de(Material.COAL_BLOCK), HALE = argile(4), SOMBRE = argile(12),
        QUARTZ = de(Material.QUARTZ_BLOCK), NEIGE = de(Material.SNOW_BLOCK), LEVRE = argile(6), CICATRICE = argile(14), GLACE = de(Material.PACKED_ICE), BRAISE = de(Material.REDSTONE_BLOCK);

    // Pose un bloc du repère du personnage (en blocs, déjà multipliés par k).
    private void bloc(double u, double h, double v, B b) {
        if (tourne) {
            // Balancement d'avant en arrière, puis écart sur le côté, autour de l'articulation.
            double du = u - pu * k, dh = h - ph * k, dv = v - pv * k, h1 = dh * cos + dv * sin, v1 = dv * cos - dh * sin, u2 = du * cosC - h1 * sinC, h2 = h1 * cosC + du * sinC;
            u = pu * k + u2; h = ph * k + h2; v = pv * k + v1;
        }
        int ui = (int) Math.floor(u), hi = (int) Math.floor(h), vi = (int) Math.floor(v);
        int bx = x + (fz != 0 ? (fz > 0 ? ui : -1 - ui) : (fx > 0 ? vi : -1 - vi)), bz = z + (fz != 0 ? (fz > 0 ? vi : -1 - vi) : (fx > 0 ? -1 - ui : ui));
        if (Math.abs(bx) <= c.jeuX && Math.abs(bz) <= c.jeuZ && y + hi <= c.jeuY) return;
        c.bloc(bx, y + hi, bz, b);
    }

    // Pavé [u0, u1) × [h0, h1) × [v0, v1).
    Statue pave(double u0, double h0, double v0, double u1, double h1, double v1, B b) {
        double pas = tourne ? .5 : 1;
        for (double u = Math.round(u0 * k) + pas / 2; u < Math.round(u1 * k); u += pas) for (double h = Math.round(h0 * k) + pas / 2; h < Math.round(h1 * k); h += pas) for (double v = Math.round(v0 * k) + pas / 2; v < Math.round(v1 * k); v += pas) bloc(u, h, v, b);
        return this;
    }

    // Boule ou ellipsoïde.
    Statue boule(double u, double h, double v, double ru, double rh, double rv, B b) {
        for (double a = -ru * k; a <= ru * k; a++) for (double e = -rh * k; e <= rh * k; e++) for (double o = -rv * k; o <= rv * k; o++)
            if (a * a / (ru * ru * k * k) + e * e / (rh * rh * k * k) + o * o / (rv * rv * k * k) <= 1) bloc(u * k + a, h * k + e, v * k + o, b);
        return this;
    }

    // Disque à plat (chapeaux).
    Statue rond(double u, double h0, double h1, double v, double r, B b) {
        for (double h = Math.round(h0 * k) + .5; h < Math.round(h1 * k); h++) for (double a = -r * k; a <= r * k; a++) for (double o = -r * k; o <= r * k; o++) if (a * a + o * o <= r * r * k * k) bloc(u * k + a, h, v * k + o, b);
        return this;
    }

    // Barre d'un point à un autre (lames, manches, cornes), d'épaisseur e.
    Statue barre(double u0, double h0, double v0, double u1, double h1, double v1, double e, B b) {
        double l = Math.sqrt((u1 - u0) * (u1 - u0) + (h1 - h0) * (h1 - h0) + (v1 - v0) * (v1 - v0)) * k;
        for (double t = 0; t <= l; t += .5) { double q = t / l, u = u0 + (u1 - u0) * q, h = h0 + (h1 - h0) * q, v = v0 + (v1 - v0) * q; int n = (int) Math.max(1, Math.round(e * k));
            for (int a = 0; a < n; a++) for (int o = 0; o < n; o++) for (int i = 0; i < n; i++) bloc(u * k + a - n / 2.0 + .5, h * k + o - n / 2.0 + .5, v * k + i - n / 2.0 + .5, b); }
        return this;
    }

    // Tout ce que fait « r » est tourné autour de l'articulation : avant (degrés, 90 : tendu devant) et
    // cote (vers la droite de celui qui regarde).
    Statue tourner(double u, double h, double v, double avant, double cote, Runnable r) {
        pu = u; ph = h; pv = v;
        double a = Math.toRadians(avant), b = Math.toRadians(cote);
        cos = Math.cos(a); sin = Math.sin(a); cosC = Math.cos(b); sinC = Math.sin(b);
        tourne = true;
        r.run();
        tourne = false;
        return this;
    }

    static final java.util.Map<Character, B> COULEURS = java.util.Map.ofEntries(java.util.Map.entry('n', NOIR), java.util.Map.entry('b', BLANC), java.util.Map.entry('r', ROUGE), java.util.Map.entry('R', BORDEAUX), java.util.Map.entry('o', ORANGE),
        java.util.Map.entry('j', JAUNE), java.util.Map.entry('J', OR), java.util.Map.entry('v', VERT), java.util.Map.entry('V', CITRON), java.util.Map.entry('m', BRUN), java.util.Map.entry('M', BRUN_NOIR), java.util.Map.entry('g', GRIS), java.util.Map.entry('G', GRIS_CLAIR),
        java.util.Map.entry('c', CIEL), java.util.Map.entry('B', BLEU), java.util.Map.entry('C', CYAN), java.util.Map.entry('f', VIOLET), java.util.Map.entry('F', MAGENTA), java.util.Map.entry('s', ROSE), java.util.Map.entry('p', PEAU), java.util.Map.entry('h', HALE),
        java.util.Map.entry('d', SOMBRE), java.util.Map.entry('i', FER), java.util.Map.entry('q', QUARTZ), java.util.Map.entry('l', LUEUR), java.util.Map.entry('L', LEVRE), java.util.Map.entry('a', argile(1)));

    // Peinture sur le devant : une lettre par bloc (COULEURS), le haut d'abord ; un espace laisse ce qui y est.
    Statue peindre(double u0, double haut, double v, String... art) {
        for (int l = 0; l < art.length; l++) for (int i = 0; i < art[l].length(); i++) { B b = COULEURS.get(art[l].charAt(i)); if (b != null) bloc(u0 * k + i + .5, haut * k - l - .5, v * k - .5, b); }
        return this;
    }

    // Peint un visage de 16 × 16 (à k = 2).
    Statue visage(String... art) { return peindre(-4, 32, 4, art); }

    // ---------- corps ----------

    Statue tete(B b) { return pave(-4, 24, -4, 4, 32, 4, b); }
    Statue torse(B b) { return pave(-4, 12, -2, 4, 24, 2, b); }
    Statue jambes(B b) { return pave(-4, 0, -2, 4, 12, 2, b); }
    Statue chaussures(B b, double haut) { return pave(-4, 0, -2, 4, haut, 2, b).pave(-3.5, 0, 2, -.5, 1, 3, b).pave(.5, 0, 2, 3.5, 1, 3, b); }

    // Un bras : côté -1 (gauche de l'image) ou 1. Manche jusqu'à « coude » (unités depuis l'épaule), puis main.
    void bras(int s, B manche, double coude, B main) {
        double a = s < 0 ? -8 : 4;
        pave(a, 24 - coude, -2, a + 4, 24, 2, manche);
        pave(a, 12, -2, a + 4, 24 - coude, 2, main);
    }

    // Cheveux : une couche autour du crâne, jusqu'à la hauteur « cote » sur les côtés et « nuque » derrière,
    // avec des mèches qui dépassent.
    Statue cheveux(B b, double cote, double nuque, int meches, double longueur) {
        pave(-4.5, 31, -4.5, 4.5, 32.5, 4.5, b);
        pave(-4.5, cote, -4.5, -4, 32, 2, b); pave(4, cote, -4.5, 4.5, 32, 2, b);
        pave(-4.5, nuque, -4.5, 4.5, 32, -4, b);
        for (int i = 0; i < meches; i++) {
            double a = i * 2 * Math.PI / meches + (i % 2) * .3, r = 4.2, l = longueur * (.7 + .3 * ((i * 7) % 5) / 4.0), h = 30.5 + (i * 5 % 3) * .8;
            double u = Math.cos(a) * r, v = Math.sin(a) * r;
            if (v > 3 && h < 31) h = 31.5;
            barre(u, h, v, u + Math.cos(a) * l, h + l * .55, v + Math.sin(a) * l, 1, b);
        }
        return this;
    }

    // Manteau porté sur les épaules ou fermé : dos et pans, jusqu'à « bas ».
    Statue manteau(B b, double bas, double ouvert) {
        pave(-4.5, bas, -3, 4.5, 24.5, -2, b);
        pave(-4.5, bas, -2.5, -4, 24, 2.5, b); pave(4, bas, -2.5, 4.5, 24, 2.5, b);
        pave(-4.5, bas, 2, -ouvert, 24, 2.5, b); pave(ouvert, bas, 2, 4.5, 24, 2.5, b);
        return this;
    }
}
