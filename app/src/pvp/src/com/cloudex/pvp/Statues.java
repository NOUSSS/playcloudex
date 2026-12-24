package com.cloudex.pvp;

import static com.cloudex.pvp.Betes.*;

import com.cloudex.pvp.Betes.Bete;
import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Où se dressent les géants : derrière chaque camp dans les grandes arènes, de chaque côté dans les petites.
// Toujours hors de l'espace de jeu.
final class Statues {
    static final int SOL = Chantier.SOL;

    // Derrière les deux camps, face à face.
    static void deux(Chantier c, int z, int y, Bete a, Bete b) { a.poser(c, 0, y, -z, 0, 1); b.poser(c, 0, y, z, 0, -1); }

    // De chaque côté, chacun sur son rocher.
    static void cotes(Chantier c, int x, int y, Bete a, Bete b) {
        for (int s = -1; s <= 1; s += 2) c.racine(s * x, y - 1, 0, 15, 16, Decors.PIERRE, B.de(Material.STONE, 5));
        a.poser(c, -x, y, 0, 1, 0); b.poser(c, x, y, 0, -1, 0);
    }

    static void arene(Chantier c, String id) {
        if (id.equals("cendre")) { dragonDuVolcan(c); return; }
        if (id.equals("givre")) { ronde(c, Dragon.GIVRE, 1); return; }
        if (id.equals("bastion")) { ronde(c, Dragon.NUIT, -1); return; }
        int z = Cartes.AZ + 34, y = SOL + 2;
        for (int s = -1; s <= 1; s += 2) c.racine(0, y - 1, s * z, 17, 22, Decors.mur(c, id, 0, y - 1, s * z, 0), Decors.mur(c, id, 9, y - 9, s * z, 9));
        switch (id) {
            case "ocre" -> deux(c, z, y + 4, CRANE_OCRE, EPEES);
            case "nuage" -> deux(c, z, y + 6, PHENIX_OR, TORTUE);
            case "futaie" -> deux(c, z, y, ARBRE, RENARD);
            default -> deux(c, z, y, RENARD_BLANC, ARBRE);
        }
    }

    // Un dragon qui fait le tour de l'arène, la tête au-dessus d'un bout.
    private static void ronde(Chantier c, Dragon.Robe o, int s) {
        double[][] p = { { 60, 18, 90 }, { 82, 34, 58 }, { 84, 50, 10 }, { 78, 58, -46 }, { 48, 50, -98 }, { 4, 42, -112 }, { -42, 48, -100 }, { -76, 60, -56 }, { -85, 62, -6 }, { -78, 56, 48 }, { -54, 50, 94 }, { -22, 46, 114 }, { -2, 34, 101 } };
        for (double[] q : p) { q[1] += SOL; q[2] *= s; }
        new Dragon(c, o, 5.6, p).construire();
    }

    // Il sort du cratère, fait le tour de l'arène et la regarde depuis le bout sud.
    private static void dragonDuVolcan(Chantier c) {
        new Dragon(c, Dragon.BRAISE, 5.6, new double[] { 70, SOL + 22, 0 }, new double[] { 71, SOL + 42, 3 }, new double[] { 82, SOL + 56, -16 }, new double[] { 72, SOL + 58, -56 }, new double[] { 44, SOL + 46, -98 }, new double[] { 4, SOL + 40, -112 },
            new double[] { -40, SOL + 48, -102 }, new double[] { -74, SOL + 62, -60 }, new double[] { -84, SOL + 64, -8 }, new double[] { -78, SOL + 56, 48 }, new double[] { -54, SOL + 50, 94 }, new double[] { -22, SOL + 46, 114 }, new double[] { -2, SOL + 34, 101 }).construire();
    }

    static void boxe(Chantier c, String id) {
        if (id.equals("dojo")) deux(c, Cartes.RING + 34, SOL - 8, RENARD_BLANC, TOUR);
        else deux(c, Cartes.RING + 38, SOL - 2, PHENIX, EPEES);
    }

    static void sumo(Chantier c, String id) {
        int y = SOL - 28;
        switch (id) {
            case "ponton" -> cotes(c, 56, y, BALEINE, KRAKEN);
            case "fosse" -> cotes(c, 58, y + 6, CRANE_NOIR, PHENIX);
            case "mangrove" -> cotes(c, 56, y, TORTUE, ARBRE);
            default -> { cotes(c, 56, y, BALEINE, KRAKEN); tentacules(c, 27); }
        }
    }

    static void pont(Chantier c, String id) {
        if (id.equals("albatre")) cotes(c, 66, SOL - 26, PHENIX_AZUR, PHENIX_OR);
        else if (id.equals("marches")) cotes(c, 68, SOL - 22, CRANE_OCRE, PHENIX);
        else cotes(c, 66, SOL - 26, BALEINE, TORTUE);
    }

    static void lits(Chantier c, String id) {
        if (id.equals("hameau")) cotes(c, 70, SOL - 24, ARBRE, RENARD);
        else cotes(c, 70, SOL - 24, KRAKEN, TOUR);
    }

    static void spleef(Chantier c) { cotes(c, 62, SOL - 12, RENARD_BLANC, PHENIX_AZUR); }
    static void baton(Chantier c) { cotes(c, 52, SOL - 28, CRANE, EPEES); }
    static void perles(Chantier c) { cotes(c, 66, SOL - 22, CRANE_OCRE, EPEES); }
    static void hika(Chantier c, String id) {
        if (id.equals("detroit")) cotes(c, 58, SOL - 26, KRAKEN, BALEINE);
        else cotes(c, 58, SOL - 26, EPEES, PHENIX);
    }

    static void maelstrom(Chantier c) { cotes(c, 66, SOL - 24, KRAKEN, BALEINE); tentacules(c, 45); }

    // Les bras d'une bête qu'on ne voit pas : ils sortent de l'eau autour du ring et se recourbent.
    static void tentacules(Chantier c, int rayon) {
        B peau = B.de(Material.STAINED_CLAY, 10), dessous = B.de(Material.STAINED_CLAY, 2), ventouse = B.de(Material.QUARTZ_BLOCK);
        for (int k = 0; k < 8; k++) {
            double a = k * Math.PI / 4 + .4, h = 34 + k % 3 * 7, tour = k % 2 == 0 ? 1 : -1;
            for (int i = 0; i <= 90; i++) {
                double t = i / 90.0, r = rayon + Math.sin(t * 3) * 6 - Math.max(0, t - .6) * 14, e = a + tour * t * t * .5, l = 3.6 * (1 - t) + .8;
                int x = (int) Math.round(Math.cos(e) * r), y = (int) Math.round(SOL - 15 + Math.sin(Math.min(1, t * 1.15) * Math.PI / 2) * h - Math.max(0, t - .85) * 40), z = (int) Math.round(Math.sin(e) * r);
                c.boule(x, y, z, l, l, l, peau, 0);
                // Le côté tourné vers le ring : plus clair, avec ses ventouses.
                int q = i;
                c.boule((int) Math.round(Math.cos(e) * (r - l * .6)), y, (int) Math.round(Math.sin(e) * (r - l * .6)), l * .6, l * .6, l * .6, q % 6 < 2 ? ventouse : dessous, 0);
            }
        }
    }
}
