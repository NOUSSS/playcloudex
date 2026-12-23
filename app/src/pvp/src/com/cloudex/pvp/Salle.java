package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.World;
import org.bukkit.inventory.ItemStack;

// La salle d'attente d'un jeu à plusieurs : une crique fermée par la roche, à ciel ouvert, avec son parkour.
// Chaque Mode.partie a la sienne, bâtie d'après sa place dans Mode.TOUS : un nouveau jeu n'a rien à faire.
// Qui y est se lit dans Attente ; Pvp.placer y amène et en ramène.
final class Salle {
    static final int RAYON = 28, MUR = 19;    // ce qu'on garde en mémoire ; le pied de la roche
    static final double Y = SOL + 1;
    static final int JAMAIS = Short.MAX_VALUE;    // délai de ramassage d'un objet de décor
    private static final int MER_Y = Lobby.MER_Y, HAUT = SOL + 25;
    // Ni jaune ni vert : ce sont les couleurs du parkour.
    private static final int[] COULEURS = { 14, 11, 1, 10, 9, 6, 3, 12, 2 };

    private static final String[] ANCRE = {
        "...###...",
        "...#.#...",
        "...###...",
        "..#####..",
        "....#....",
        "#...#...#",
        "##..#..##",
        ".#######.",
        "...###...",
    };

    final Mode mode;
    final int ox, oz, couleur;
    final Parcours parcours;

    Salle(Mode mode, int n, int ox, int oz) {
        this.mode = mode; this.ox = ox; this.oz = oz;
        couleur = COULEURS[n % COULEURS.length];
        parcours = Parcours.court(n % Parcours.COURTS, ox, oz);
    }

    static List<Salle> toutes(int ox, int ecart) {
        List<Salle> l = new ArrayList<>();
        for (Mode m : Mode.TOUS) if (m.partie()) l.add(new Salle(m, l.size(), ox, l.size() * ecart));
        return l;
    }

    // Sur le ponton, face à la voile et au nom du jeu ; pas tous au même endroit, on se verrait de l'intérieur.
    Location lieu(World w) { return new Location(w, ox + .5 + (Math.random() - .5) * 5, Y, oz - 2.5 - Math.random() * 2, 0, -8); }

    Location nom(World w) { return new Location(w, ox + .5, Y + 3.3, oz + 3.5); }

    // Au-dessus de l'arche du parkour, avec les meilleurs temps.
    Location enseigne(World w) { return new Location(w, ox - 7.5, Y + 6.9, oz + 6); }

    boolean dedans(Location l) { return Math.hypot(l.getX() - ox, l.getZ() - oz) < MUR + 5 && l.getY() > MER_Y - 5 && l.getY() < HAUT + 3; }

    // ---------- construction ----------

    void construire(Chantier c) {
        roche(c);
        Port.epave(c, 3, 17, -11);
        cascade(c, 9, 16);
        plage(c);
        ponton(c);
        voile(c);
        parcours.construire(c);
        arche(c);
        arrivee(c);
        lanternes(c);
        verdure(c);
    }

    // Où commence la roche, à cette hauteur et dans cette direction : bosselée, et refermée vers le haut.
    private static double mur(Chantier c, int x, int y, int z) {
        double a = Math.atan2(z, x), h = y - SOL;
        return MUR + (c.bruit(Math.cos(a) * 3 + 20, Math.sin(a) * 3 + y * .16) - .5) * 4 - Math.max(0, h - 17) * .55;
    }

    private static void roche(Chantier c) {
        for (int x = -RAYON; x <= RAYON; x++) for (int z = -RAYON; z <= RAYON; z++) {
            double d = Math.hypot(x, z);
            if (d > RAYON - 1) continue;
            c.bloc(x, MER_Y - 3, z, c.palette(x, z, .15, SABLE, de(Material.GRAVEL), SABLE));
            for (int y = MER_Y - 2; y <= HAUT; y++) {
                if (d < mur(c, x, y, z)) { if (y <= MER_Y) c.bloc(x, y, z, EAU); continue; }
                c.bloc(x, y, z, c.palette(x + y, z - y, .22, PIERRE, Port.ANDESITE, PIERRE, de(Material.STONE, 5), PAVE, de(Material.MOSSY_COBBLESTONE)));
            }
        }
        // Des coraux et de la lumière au fond.
        for (int k = 0; k < 26; k++) {
            double a = k * 2.4, r = 8 + k * 5 % 10; int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
            if (k % 3 == 0) c.bloc(x, MER_Y - 3, z, MER); else c.boule(x, MER_Y - 3, z, 1.5, 1.3, 1.5, new B[] { laine(6), argile(1), laine(2), laine(10) }[k % 4], .4);
        }
    }

    private static void cascade(Chantier c, int x, int z) {
        double n = Math.hypot(x, z);
        for (int y = HAUT; y > MER_Y; y--) {
            double r = mur(c, x, y, z) - .6;
            for (int i = -1; i <= 1; i++) {
                int a = (int) Math.round(x / n * r - z / n * i), b = (int) Math.round(z / n * r + x / n * i);
                c.bloc(a, y, b, Material.WATER, 8);
            }
        }
    }

    // Une plage à gauche du ponton : un palmier, un feu, des caisses.
    private static void plage(Chantier c) {
        for (int x = 4; x <= 20; x++) for (int z = -5; z <= 14; z++) {
            double d = Math.hypot((x - 15.5) / 8.5, (z - 4) / 8.0) + c.bruit(x * .3, z * .3) * .25;
            if (d > 1.12) continue;
            int haut = d < .85 ? SOL : d < 1 ? SOL - 1 : SOL - 2;
            for (int y = MER_Y - 2; y <= haut; y++) if (c.vide(x, y, z) || y <= MER_Y) c.bloc(x, y, z, SABLE);
        }
        for (int x = 5; x <= 9; x++) for (int z = 0; z <= 2; z++) c.bloc(x, SOL, z, z == 1 ? SAPIN : CHENE_NOIR);
        Port.feuDeCamp(c, 13, SOL + 1, 3);
        c.palmier(16, SOL + 1, 7, 7, 2.4);
        Port.tonneaux(c, 15, SOL + 1, -2, 5);
        Port.caisses(c, 11, SOL + 1, 8);
    }

    private static void ponton(Chantier c) {
        c.disque(0, SOL, 0, 6.6, (x, z, d) -> d > 5.7 ? CHENE_NOIR : (x + 40) % 4 == 0 ? CHENE_NOIR : SAPIN);
        for (int k = 0; k < 8; k++) {
            int x = (int) Math.round(Math.cos(k * Math.PI / 4 + .39) * 6), z = (int) Math.round(Math.sin(k * Math.PI / 4 + .39) * 6);
            for (int y = MER_Y - 2; y < SOL; y++) c.bloc(x, y, z, Material.LOG, 1);
        }
        // Le chemin jaune, jusqu'au départ du parkour.
        for (int x = -8; x <= -3; x++) for (int z = 5; z <= 6; z++) c.bloc(x, SOL, z, laine(4));
        for (int x = -8; x <= -5; x++) for (int z : new int[] { 4, 7 }) c.bloc(x, SOL, z, CHENE_NOIR);
        Port.lampadaire(c, -2, SOL + 1, -6); Port.lampadaire(c, 5, SOL + 1, -4); Port.lampadaire(c, 5, SOL + 1, 4);
        // Des échelles pour remonter de l'eau.
        for (int s = -1; s <= 1; s += 2) for (int y = MER_Y - 1; y <= SOL; y++) c.bloc(s * 2, y, s < 0 ? -7 : 7, Port.echelle(0, s));
        for (int y = MER_Y - 1; y < SOL; y++) { c.bloc(-2, y, -6, CHENE_NOIR); c.bloc(2, y, 6, CHENE_NOIR); }
        // Le socle où tourne l'objet du jeu.
        c.bloc(0, SOL + 1, 3, BRIQUE); c.bloc(0, SOL + 2, 3, Material.STEP, 5);
    }

    // Une grande voile à la couleur du jeu, tendue entre deux mâts devant la roche.
    private void voile(Chantier c) {
        int z = 14;
        for (int s = -1; s <= 1; s += 2) { for (int y = MER_Y - 2; y < SOL + 15; y++) c.bloc(s * 7, y, z, Material.LOG, 1); c.bloc(s * 7, SOL + 15, z, LUEUR); }
        for (int x = -8; x <= 8; x++) { c.bloc(x, SOL + 14, z, Port.couche(Port.NOIR_BOIS, true)); if (Math.abs(x) < 7) c.bloc(x, SOL + 2, z, Port.couche(Port.NOIR_BOIS, true)); }
        for (int x = -6; x <= 6; x++) for (int h = 3; h < 14; h++) {
            int creux = (int) Math.round(Math.sin((h - 3) / 10.0 * Math.PI) * 1.3 * (1 - x * x / 60.0));
            boolean bord = Math.abs(x) == 6 || h == 3 || h == 13;
            boolean ancre = !bord && Math.abs(x) < 5 && h > 3 && h < 13 && ANCRE[12 - h].charAt(x + 4) == '#';
            c.bloc(x, SOL + h, z + creux, ancre || bord ? laine(0) : laine(couleur));
        }
    }

    private static void arche(Chantier c) {
        for (int z : new int[] { 3, 8 }) { for (int y = MER_Y - 2; y <= SOL + 1; y++) c.bloc(-8, y, z, BRIQUE); for (int h = 2; h < 6; h++) c.bloc(-8, SOL + h, z, laine(h % 2 == 0 ? 4 : 11)); c.bloc(-8, SOL + 7, z, LUEUR); }
        for (int z = 3; z <= 8; z++) c.bloc(-8, SOL + 6, z, laine(z % 2 == 0 ? 11 : 4));
    }

    // Une corniche dans la roche, où finit le parkour : un coffre, de l'or, une lanterne.
    private void arrivee(Chantier c) {
        Parcours.Marche m = parcours.marches.get(parcours.marches.size() - 1);
        for (int x = m.x() + 1; x <= MUR + 3; x++) for (int z = m.z() - 2; z <= m.z() + m.p() + 1; z++) {
            boolean marche = x < m.x() + m.l() && z >= m.z() && z < m.z() + m.p(), bout = x >= m.x() + m.l();
            if (marche || !bout) continue;
            c.bloc(x, m.y(), z, SAPIN);
            for (int h = 1; h < 5; h++) if (Math.hypot(x, z) < MUR + .5) c.bloc(x, m.y() + h, z, Chantier.AIR);
        }
        int fx = m.x() + m.l() + 2, fz = m.pz();
        while (!c.vide(fx, m.y() + 1, fz)) fx--;
        c.bloc(fx, m.y() + 1, fz, Material.CHEST, 4); c.bloc(fx, m.y() + 1, fz + 1, OR); c.bloc(fx, m.y() + 1, fz - 1, OR); c.bloc(fx, m.y() + 2, fz + 1, LUEUR);
    }

    // Des lanternes contre la roche, tout autour, sur deux rangs.
    private static void lanternes(Chantier c) {
        for (int k = 0; k < 22; k++) {
            double a = (k + .5) * Math.PI / 11; int y = SOL + (k % 2 == 0 ? 6 : 13);
            for (double r = MUR - 4; r < MUR + 6; r += .5) {
                int x = (int) Math.round(Math.cos(a) * r), z = (int) Math.round(Math.sin(a) * r);
                if (c.vide(x, y, z)) continue;
                if (pierre(c, x, y, z)) c.bloc(x, y, z, LUEUR);
                break;
            }
        }
    }

    private static boolean pierre(Chantier c, int x, int y, int z) { int id = c.id(x, y, z); return id == Material.STONE.getId() || id == Material.COBBLESTONE.getId() || id == Material.MOSSY_COBBLESTONE.getId(); }

    // En haut l'herbe et des palmiers penchés sur le vide, des lianes le long de la roche.
    private static void verdure(Chantier c) {
        for (int x = -RAYON; x <= RAYON; x++) for (int z = -RAYON; z <= RAYON; z++) {
            if (c.id(x, HAUT, z) == 0 || c.id(x, HAUT, z) == Material.WATER.getId() || !c.vide(x, HAUT + 1, z)) continue;
            c.bloc(x, HAUT, z, HERBE);
            double v = c.alea(x, z);
            if (v < .3) c.bloc(x, HAUT + 1, z, Material.LONG_GRASS, 1); else if (v < .4) c.bloc(x, HAUT + 1, z, Port.FEUILLES);
        }
        // De l'herbe sur les replats de la roche, au-dessus de l'eau.
        for (int x = -RAYON; x <= RAYON; x++) for (int z = -RAYON; z <= RAYON; z++) for (int y = MER_Y + 1; y < HAUT; y++) {
            if (!pierre(c, x, y, z) || !c.vide(x, y + 1, z) || c.alea(x + y, z) > .8) continue;
            c.bloc(x, y, z, HERBE);
            double v = c.alea(x, z + y);
            if (v < .35) c.bloc(x, y + 1, z, Material.LONG_GRASS, v < .1 ? 2 : 1); else if (v < .5) c.bloc(x, y + 1, z, Port.FEUILLES); else if (v < .56) c.bloc(x, y + 1, z, Material.RED_ROSE, (int) (v * 1000) % 9);
        }
        for (int k = 0; k < 5; k++) { double a = k * 1.26 + 1.9; int x = (int) Math.round(Math.cos(a) * 18), z = (int) Math.round(Math.sin(a) * 18); c.palmier(x, HAUT + 1, z, 6 + k % 3, a + Math.PI); }
        // 1.8 : la liane s'accroche au bloc situé au sud (1), à l'ouest (2), au nord (4) ou à l'est (8).
        int[][] cotes = { { 0, 1, 1 }, { -1, 0, 2 }, { 0, -1, 4 }, { 1, 0, 8 } };
        for (int x = -MUR - 3; x <= MUR + 3; x++) for (int z = -MUR - 3; z <= MUR + 3; z++) for (int[] d : cotes) {
            if (c.alea(x * 5 + d[2], z * 7) > .3) continue;
            int y = HAUT - 1 - (int) (c.alea(x, z * 3 + d[2]) * 12), long_ = 3 + (int) (c.alea(z, x) * 7);
            for (int i = 0; i < long_ && c.vide(x, y - i, z) && pierre(c, x + d[0], y - i, z + d[1]); i++) c.bloc(x, y - i, z, Material.VINE, d[2]);
        }
    }

    // L'objet du jeu, qui tourne au-dessus de son socle : ni ramassé, ni effacé (Regles.effacer).
    void finir(World w) {
        ItemStack i = mode.icone.clone();
        i.setAmount(1);
        org.bukkit.entity.Item o = w.dropItem(new Location(w, ox + .5, SOL + 3.2, oz + 3.5), i);
        o.setVelocity(new org.bukkit.util.Vector());
        o.setPickupDelay(JAMAIS);
    }
}
