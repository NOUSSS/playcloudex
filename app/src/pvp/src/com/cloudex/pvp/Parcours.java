package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Location;
import org.bukkit.Material;

// Un parkour : ses marches, comment on les bâtit, où il finit. Celui du lobby (PORT) va des récifs à l'épave,
// puis en spirale jusqu'en haut du phare ; les courts, dans les salles d'attente, montent le long de la crique.
//
// Les marches sont la seule source : la construction, les chutes et les plaques en sortent. Après en avoir
// bougé une, vérifier que tous les sauts passent encore. Le dessus est jaune, vert aux points de passage :
// c'est ce qui dessine le parcours de loin, au milieu d'un décor brun.
final class Parcours {
    enum Sorte { PONT, CAISSE, TONNEAU, ROC, PIEU, POUTRE, POTEAU, BALCON, ECHELLE, NENUPHAR, RAMBARDE, BAS, GELEE, ARRIVEE }

    // Coin des x et z les plus petits, taille l × p ; y : le bloc du dessus, on marche à y + 1. (dx, dz) :
    // pour une échelle, le côté par où l'on arrive. BAS : sous un plafond de deux blocs. GELEE : on rebondit
    // dessus, sans s'y poser.
    record Marche(Sorte s, int x, int y, int z, int l, int p, int dx, int dz) {
        double haut() { return y + (s == Sorte.POTEAU || s == Sorte.RAMBARDE ? 1.5 : s == Sorte.NENUPHAR ? 1 / 64.0 : 1); }
        double cx() { return x + l / 2.0; }
        double cz() { return z + p / 2.0; }
        // La case de la plaque.
        int px() { return x + l / 2; }
        int pz() { return z + p / 2; }
    }

    static final int PHARE_X = -24, PHARE_Z = -26, BALCON = SOL + 34;
    private static final B JAUNE = laine(4), VERT = laine(5);

    final String id, but;    // id : son record dans la fiche ; vide pour celui du lobby
    final int ox, oz;        // où est (0, 0) dans le monde ; les marches comptent depuis là
    final List<Marche> marches = new ArrayList<>();
    final List<Integer> points = new ArrayList<>();   // rang des marches à plaque : départ, points, arrivée

    Parcours(String id, String but, int ox, int oz) { this.id = id; this.but = but; this.ox = ox; this.oz = oz; }

    boolean salle() { return !id.isEmpty(); }

    void m(Sorte s, int x, int y, int z, int l, int p) { marches.add(new Marche(s, x, y, z, l, p, 0, 0)); }

    void echelle(int x, int y, int z, int dx, int dz) { marches.add(new Marche(Sorte.ECHELLE, x, y, z, 1, 1, dx, dz)); }

    void point(Sorte s, int x, int y, int z, int l, int p) { points.add(marches.size()); marches.add(new Marche(s, x, y, z, l, p, 0, 0)); }

    static final Parcours PORT = port();

    private static Parcours port() {
        Parcours p = new Parcours("", "du port au sommet du phare", 0, 0);
        p.point(Sorte.PONT, -12, 64, 20, 4, 4);
        // Les récifs.
        p.m(Sorte.CAISSE, -15, 65, 22, 2, 2);
        p.m(Sorte.TONNEAU, -18, 66, 24, 2, 2);
        p.m(Sorte.CAISSE, -22, 66, 25, 2, 2);
        p.m(Sorte.CAISSE, -26, 66, 26, 2, 2);
        p.m(Sorte.ROC, -30, 66, 27, 3, 3);
        p.m(Sorte.NENUPHAR, -33, 62, 25, 1, 1);
        p.m(Sorte.NENUPHAR, -35, 62, 22, 1, 1);
        p.m(Sorte.NENUPHAR, -38, 62, 20, 1, 1);
        p.echelle(-38, 67, 17, 0, 1);
        p.m(Sorte.PIEU, -38, 68, 14, 1, 1);
        p.point(Sorte.ROC, -39, 68, 9, 3, 3);
        // L'épave.
        p.m(Sorte.PIEU, -39, 69, 6, 1, 1);
        p.m(Sorte.TONNEAU, -38, 69, 2, 1, 1);
        p.m(Sorte.PIEU, -40, 70, -1, 1, 1);
        p.m(Sorte.POUTRE, -41, 70, -5, 2, 2);
        p.m(Sorte.RAMBARDE, -47, 70, -7, 5, 1);
        p.m(Sorte.PIEU, -50, 71, -8, 1, 1);
        p.point(Sorte.CAISSE, -52, 71, -13, 3, 3);
        p.m(Sorte.BAS, -48, 71, -13, 1, 1);
        p.m(Sorte.BAS, -46, 71, -14, 1, 1);
        p.m(Sorte.PIEU, -44, 71, -14, 1, 1);
        p.m(Sorte.POUTRE, -43, 72, -17, 1, 1);
        p.m(Sorte.GELEE, -41, 71, -21, 3, 3);
        p.m(Sorte.CAISSE, -37, 72, -23, 2, 2);
        p.point(Sorte.BALCON, -34, 73, -27, 3, 3);
        // Le phare, en spirale : un tour et demi, trois échelles.
        p.m(Sorte.BALCON, -30, 74, -30, 1, 1);
        p.m(Sorte.BALCON, -27, 75, -32, 1, 1);
        p.m(Sorte.PIEU, -24, 76, -32, 1, 1);
        p.echelle(-21, 81, -32, -1, 0);
        p.echelle(-17, 86, -29, -1, 0);
        p.m(Sorte.POTEAU, -17, 86, -26, 1, 1);
        p.m(Sorte.POTEAU, -17, 86, -23, 1, 1);
        p.m(Sorte.BALCON, -19, 87, -20, 1, 1);
        p.point(Sorte.BALCON, -24, 86, -20, 2, 2);
        p.m(Sorte.BALCON, -27, 87, -21, 1, 1);
        p.m(Sorte.PIEU, -29, 88, -24, 1, 1);
        p.echelle(-30, 93, -28, 0, 1);
        p.m(Sorte.BALCON, -28, 94, -31, 1, 1);
        p.m(Sorte.POTEAU, -25, 94, -32, 1, 1);
        p.m(Sorte.BALCON, -22, 95, -32, 1, 1);
        p.m(Sorte.BALCON, -19, 96, -30, 1, 1);
        p.m(Sorte.BALCON, -17, 97, -27, 1, 1);
        // L'arrivée : n'importe où sur le balcon.
        p.point(Sorte.ARRIVEE, -20, BALCON, -26, 1, 1);
        return p;
    }

    // ---------- salles d'attente ----------

    static final int COURTS = 3;

    // Le même départ sur le ponton, puis trois tracés différents d'une douzaine de marches, en montant.
    static Parcours court(int n, int ox, int oz) {
        Parcours p = new Parcours("salle" + (n + 1), "jusqu'en haut de la crique", ox, oz);
        p.point(Sorte.PONT, -12, 64, 4, 4, 4);
        switch (n) {
            case 0 -> {
                p.m(Sorte.CAISSE, -14, 65, 0, 2, 2);
                p.m(Sorte.TONNEAU, -13, 66, -3, 1, 1);
                p.m(Sorte.PIEU, -12, 66, -6, 1, 1);
                p.echelle(-9, 71, -9, 0, 1);
                p.point(Sorte.BALCON, -7, 71, -13, 3, 3);
                p.m(Sorte.POTEAU, -2, 71, -13, 1, 1);
                p.m(Sorte.RAMBARDE, 1, 71, -13, 4, 1);
                p.m(Sorte.BALCON, 7, 72, -12, 1, 1);
                p.m(Sorte.PIEU, 10, 73, -9, 1, 1);
                p.echelle(13, 78, -6, 0, -1);
                p.m(Sorte.POTEAU, 12, 78, -3, 1, 1);
                p.point(Sorte.BALCON, 11, 79, 0, 3, 3);
            }
            case 1 -> {
                p.m(Sorte.NENUPHAR, -14, 62, 1, 1, 1);
                p.m(Sorte.NENUPHAR, -13, 62, -2, 1, 1);
                p.m(Sorte.NENUPHAR, -11, 62, -5, 1, 1);
                p.echelle(-9, 67, -8, 0, 1);
                p.m(Sorte.PIEU, -6, 68, -10, 1, 1);
                p.point(Sorte.ROC, -3, 68, -13, 3, 3);
                p.m(Sorte.BAS, 1, 68, -12, 1, 1);
                p.m(Sorte.BAS, 3, 68, -13, 1, 1);
                p.m(Sorte.PIEU, 5, 68, -12, 1, 1);
                p.m(Sorte.GELEE, 7, 67, -12, 3, 3);
                p.m(Sorte.CAISSE, 11, 68, -9, 2, 2);
                p.echelle(13, 73, -5, 0, -1);
                p.m(Sorte.POTEAU, 13, 73, -2, 1, 1);
                p.m(Sorte.BALCON, 12, 74, 1, 1, 1);
                p.point(Sorte.BALCON, 10, 75, 4, 3, 3);
            }
            default -> {
                p.m(Sorte.PIEU, -13, 65, 1, 1, 1);
                p.m(Sorte.RAMBARDE, -14, 65, -6, 1, 5);
                p.m(Sorte.POTEAU, -13, 65, -9, 1, 1);
                p.m(Sorte.PIEU, -10, 66, -12, 1, 1);
                p.m(Sorte.GELEE, -8, 65, -14, 3, 3);
                p.point(Sorte.CAISSE, -4, 66, -14, 3, 3);
                p.echelle(1, 71, -13, -1, 0);
                p.echelle(4, 76, -11, -1, 0);
                p.m(Sorte.BALCON, 7, 76, -9, 1, 1);
                p.m(Sorte.POTEAU, 10, 76, -7, 1, 1);
                p.m(Sorte.POTEAU, 12, 76, -4, 1, 1);
                p.m(Sorte.BALCON, 12, 77, -1, 1, 1);
                p.point(Sorte.BALCON, 10, 78, 2, 3, 3);
            }
        }
        return p;
    }

    // ---------- construction ----------

    void construire(Chantier c) {
        // Rien du décor sur le passage : au-dessus des marches et le long des sauts.
        for (int i = 0; i < marches.size(); i++) {
            Marche m = marches.get(i);
            for (int x = m.x; x < m.x + m.l; x++) for (int z = m.z; z < m.z + m.p; z++) c.boite(x, m.y + 1, z, x, m.y + 3, z, Chantier.AIR);
            if (i + 1 == marches.size()) break;
            Marche s = marches.get(i + 1);
            for (double t = 0; t <= 1; t += .02) {
                double x = m.cx() + (s.cx() - m.cx()) * t, z = m.cz() + (s.cz() - m.cz()) * t, bas = Math.min(m.haut(), s.haut()) + (t < .15 || t > .85 ? 1 : 0);
                for (double u = -.4; u <= .4; u += .4) for (double v = -.4; v <= .4; v += .4) c.boite((int) Math.floor(x + u), (int) Math.floor(bas), (int) Math.floor(z + v), (int) Math.floor(x + u), (int) Math.floor(Math.max(m.haut(), s.haut()) + 3), (int) Math.floor(z + v), Chantier.AIR);
            }
        }
        for (int i = 0; i < marches.size(); i++) poser(c, marches.get(i), points.contains(i) ? VERT : JAUNE);
        plafond(c);
        for (int i = 0; i < points.size(); i++) {
            Marche m = marches.get(points.get(i));
            c.bloc(m.px(), m.y + 1, m.pz(), i == 0 ? Material.GOLD_PLATE : Material.IRON_PLATE);
        }
    }

    // Le plafond des marches BAS, sur quatre poteaux.
    private void plafond(Chantier c) {
        int x0 = 999, x1 = -999, z0 = 999, z1 = -999, y = 0;
        for (Marche m : marches) if (m.s == Sorte.BAS) { x0 = Math.min(x0, m.x - 1); x1 = Math.max(x1, m.x); z0 = Math.min(z0, m.z - 2); z1 = Math.max(z1, m.z + 2); y = m.y + 3; }
        if (y == 0) return;
        c.boite(x0, y, z0, x1, y, z1, SAPIN);
        for (int x : new int[] { x0, x1 }) for (int z : new int[] { z0, z1 }) c.boite(x, Lobby.MER_Y - 3, z, x, y, z, Port.NOIR_BOIS);
    }

    private void poser(Chantier c, Marche m, B dessus) {
        for (int x = m.x; x < m.x + m.l; x++) for (int z = m.z; z < m.z + m.p; z++) {
            boolean bord = x == m.x || x == m.x + m.l - 1 || z == m.z || z == m.z + m.p - 1;
            int fond = Port.sol(c, x, z);
            switch (m.s) {
                case PONT -> c.bloc(x, m.y, z, bord ? CHENE_NOIR : dessus);
                case CAISSE -> { for (int y = m.y; y > m.y - 2; y--) c.bloc(x, y, z, y == m.y ? dessus : SAPIN); for (int y = m.y - 2; y >= Math.max(fond, Lobby.MER_Y - 3); y--) if (c.vide(x, y, z) || y < Lobby.MER_Y + 1) c.bloc(x, y, z, Port.TONNEAU); }
                case TONNEAU -> { for (int y = m.y; y >= Lobby.MER_Y - 1; y--) c.bloc(x, y, z, y == m.y ? dessus : (m.y - y) % 3 == 2 ? PAILLE : Port.TONNEAU); }
                case POUTRE -> { c.bloc(x, m.y, z, dessus); c.bloc(x, m.y - 1, z, Port.couche(Port.NOIR_BOIS, true)); }
                case POTEAU -> c.bloc(x, m.y, z, Port.BARRIERE);
                case RAMBARDE -> { c.bloc(x, m.y, z, Port.BARRIERE); c.bloc(x, m.y - 1, z, dessus); if ((x == m.x || x == m.x + m.l - 1) && (z == m.z || z == m.z + m.p - 1)) c.boite(x, Lobby.MER_Y - 3, z, x, m.y - 2, z, Port.NOIR_BOIS); }
                case NENUPHAR -> { c.bloc(x, m.y - 1, z, EAU); c.bloc(x, m.y, z, Material.WATER_LILY); }
                case GELEE -> { c.bloc(x, m.y, z, Material.SLIME_BLOCK); if (x != m.x + 1 && z != m.z + 1) c.boite(x, Lobby.MER_Y - 3, z, x, m.y - 1, z, Port.TONNEAU); }
                case BALCON -> c.bloc(x, m.y, z, dessus);
                // La rambarde du balcon s'ouvre là où l'on arrive.
                case ARRIVEE -> { c.boite(x, m.y + 1, z - 2, x + 2, m.y + 2, z + 2, Chantier.AIR); c.boite(x, m.y, z - 1, x + 1, m.y, z + 1, dessus); }
                default -> { }
            }
        }
        switch (m.s) {
            case ROC -> { Port.rocher(c, m.x, m.y, m.z, m.l, m.p, Lobby.MER_Y - 3); c.boite(m.x, m.y, m.z, m.x + m.l - 1, m.y, m.z + m.p - 1, dessus); }
            case PIEU, POTEAU, BAS -> { if (haute(m)) potence(c, m); else for (int y = m.y - (m.s == Sorte.POTEAU ? 1 : 0); y >= Lobby.MER_Y - 3; y--) if (y == m.y || y < Lobby.MER_Y + 1 || c.vide(m.x, y, m.z)) c.bloc(m.x, y, m.z, Port.NOIR_BOIS); if (m.s != Sorte.POTEAU) c.bloc(m.x, m.y, m.z, dessus); else c.bloc(m.x, m.y - 1, m.z, dessus); }
            case BALCON -> potence(c, m);
            case ECHELLE -> {
                for (int y = m.y; y > m.y - 5; y--) { c.bloc(m.x, y, m.z, Port.NOIR_BOIS); c.bloc(m.x + m.dx, y, m.z + m.dz, Port.echelle(m.dx, m.dz)); }
                c.bloc(m.x, m.y, m.z, dessus);
                if (haute(m)) potence(c, new Marche(m.s, m.x, m.y - 4, m.z, 1, 1, 0, 0)); else c.boite(m.x, Lobby.MER_Y - 3, m.z, m.x, m.y - 5, m.z, Port.NOIR_BOIS);
            }
            default -> { }
        }
    }

    // Tenue par une poutre plutôt que par un pieu planté au fond.
    private boolean haute(Marche m) { return salle() ? m.y > SOL + 6 : m.x > PHARE_X - 8 && m.z < -15; }

    // Une poutre dessous, jusqu'au mur : celui de la tour, ou la roche tout autour de la salle.
    private void potence(Chantier c, Marche m) {
        double cx = m.cx() - .5, cz = m.cz() - .5, vx = salle() ? cx : PHARE_X - cx, vz = salle() ? cz : PHARE_Z - cz, d = Math.hypot(vx, vz), fin = salle() ? Salle.MUR + 3 - d : d - 2;
        for (double t = 0; t < fin; t += .4) {
            int x = (int) Math.round(cx + vx / d * t), z = (int) Math.round(cz + vz / d * t);
            if (c.vide(x, m.y - 1, z)) c.bloc(x, m.y - 1, z, CHENE_NOIR);
        }
    }

    // ---------- en jeu ----------

    Marche plaque(int i) { return marches.get(points.get(i)); }

    // Sur la plaque, tourné vers la marche suivante.
    Location lieu(org.bukkit.World w, int i) {
        Marche m = plaque(i), s = marches.get(Math.min(points.get(i) + 1, marches.size() - 1));
        double x = m.px() + .5, z = m.pz() + .5;
        return new Location(w, ox + x, m.haut(), oz + z, (float) Math.toDegrees(Math.atan2(x - s.cx(), s.cz() - z)), 10);
    }

    boolean dessus(Marche m, Location l, double marge) {
        double x = l.getX() - ox, z = l.getZ() - oz;
        return x > m.x - marge && x < m.x + m.l + marge && z > m.z - marge && z < m.z + m.p + marge && Math.abs(l.getY() - m.haut()) < .1;
    }

    // Celui du lobby finit n'importe où sur le balcon du phare.
    boolean fini(Location l, int rang) { return salle() ? rang == marches.size() - 1 : Math.abs(l.getY() - BALCON - 1) < .1 && Math.hypot(l.getX() - PHARE_X - .5, l.getZ() - PHARE_Z - .5) < 6; }

    // Plus bas que ça, on est tombé : sous la plus basse marche entre ce point et le suivant.
    double chute(int point) {
        double y = 999;
        for (int i = points.get(point) + (point == 0 ? 1 : 0); i <= points.get(point + 1); i++) y = Math.min(y, marches.get(i).haut());
        return y - 1.4;
    }
}
