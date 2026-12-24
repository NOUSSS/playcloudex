package com.cloudex.pvp;

import com.cloudex.pvp.Chantier.B;
import com.cloudex.pvp.Personnages.Dessin;
import org.bukkit.Material;

// Où se dressent les géants : derrière chaque camp dans les grandes arènes, de chaque côté dans les petites.
// Toujours hors de l'espace de jeu.
final class Statues {
    static final int SOL = Chantier.SOL;

    static void dresser(Chantier c, Dessin d, int x, int y, int z, int fx, int fz) { d.faire(new Statue(c, x, y, z, fx, fz, 2)); }

    // Derrière les deux camps, face à face.
    static void deux(Chantier c, int z, int y, Dessin a, Dessin b) { dresser(c, a, 0, y, -z, 0, 1); dresser(c, b, 0, y, z, 0, -1); }

    // De chaque côté.
    static void cotes(Chantier c, int x, int y, Dessin a, Dessin b) {
        for (int s = -1; s <= 1; s += 2) c.racine(s * x, y - 1, 0, 15, 16, Decors.PIERRE, B.de(Material.STONE, 5));
        dresser(c, a, -x, y, 0, 1, 0); dresser(c, b, x, y, 0, -1, 0);
    }

    static void arene(Chantier c, String id) {
        if (id.equals("cendre")) { dragonDuVolcan(c); return; }
        int z = Cartes.AZ + 34, y = SOL + 2;
        for (int s = -1; s <= 1; s += 2) c.racine(0, y - 1, s * z, 17, 22, Decors.mur(c, id, 0, y - 1, s * z, 0), Decors.mur(c, id, 9, y - 9, s * z, 9));
        switch (id) {
            case "ocre" -> deux(c, z, y, Personnages::corsaire, Personnages::automate);
            case "givre" -> deux(c, z, y, Personnages::ours, Personnages::fanal);
            case "nuage" -> deux(c, z, y, Personnages::ara, Personnages::heron);
            case "bastion" -> deux(c, z, y, Personnages::vigie, Personnages::boulet);
            case "futaie" -> deux(c, z, y, Personnages::sylve, Personnages::vigie);
            default -> deux(c, z, y, Personnages::ara, Personnages::sylve);
        }
    }

    // Il sort du cratère, fait le tour de l'arène et la regarde depuis le bout sud.
    private static void dragonDuVolcan(Chantier c) {
        new Dragon(c, Dragon.BRAISE, 5.6, new double[] { 70, SOL + 22, 0 }, new double[] { 71, SOL + 42, 3 }, new double[] { 82, SOL + 56, -16 }, new double[] { 72, SOL + 58, -56 }, new double[] { 44, SOL + 46, -98 }, new double[] { 4, SOL + 40, -112 },
            new double[] { -40, SOL + 48, -102 }, new double[] { -74, SOL + 62, -60 }, new double[] { -84, SOL + 64, -8 }, new double[] { -78, SOL + 56, 48 }, new double[] { -54, SOL + 50, 94 }, new double[] { -22, SOL + 46, 114 }, new double[] { -2, SOL + 34, 101 }).construire();
    }

    static void boxe(Chantier c, String id) {
        if (id.equals("dojo")) deux(c, Cartes.RING + 32, SOL - 12, Personnages::heron, Personnages::ours);
        else deux(c, Cartes.RING + 37, SOL - 2, Personnages::corail, Personnages::crabe);
    }

    static void sumo(Chantier c, String id) {
        int y = SOL - 28;
        switch (id) {
            case "ponton" -> cotes(c, 54, y, Personnages::scaphandrier, Personnages::vigie);
            case "fosse" -> cotes(c, 60, y, Personnages::braise, Personnages::automate);
            case "mangrove" -> cotes(c, 56, y, Personnages::sylve, Personnages::fanal);
            default -> tentacules(c, 27);
        }
    }

    static void pont(Chantier c, String id) {
        if (id.equals("albatre")) cotes(c, 63, SOL - 26, Personnages::corail, Personnages::automate);
        else if (id.equals("marches")) cotes(c, 66, SOL - 26, Personnages::ara, Personnages::sylve);
        else cotes(c, 63, SOL - 26, Personnages::boulet, Personnages::fanal);
    }

    static void lits(Chantier c, String id) {
        if (id.equals("hameau")) cotes(c, 70, SOL - 24, Personnages::sylve, Personnages::boulet);
        else cotes(c, 70, SOL - 24, Personnages::corsaire, Personnages::ara);
    }

    static void spleef(Chantier c) { cotes(c, 62, SOL - 12, Personnages::ours, Personnages::fanal); }
    static void baton(Chantier c) { cotes(c, 48, SOL - 30, Personnages::fanal, Personnages::heron); }
    static void perles(Chantier c) { cotes(c, 68, SOL - 24, Personnages::corsaire, Personnages::braise); }
    static void hika(Chantier c, String id) {
        if (id.equals("detroit")) cotes(c, 56, SOL - 22, Personnages::crabe, Personnages::scaphandrier);
        else cotes(c, 56, SOL - 26, Personnages::corsaire, Personnages::automate);
    }

    static void maelstrom(Chantier c) { cotes(c, 66, SOL - 24, Personnages::scaphandrier, Personnages::corail); tentacules(c, 45); }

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
