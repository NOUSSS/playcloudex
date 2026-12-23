package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.function.Consumer;
import org.bukkit.Bukkit;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// Le parkour du lobby : des récifs à l'épave, puis en spirale jusqu'en haut du phare. Chrono, points de
// passage dans l'ordre, record gardé dans la fiche. On peut chercher un combat en même temps.
//
// Les marches sont la seule source : la construction, les chutes et les plaques en sortent. Après en avoir
// bougé une, vérifier que tous les sauts passent encore. Le dessus est jaune, vert aux points de passage :
// c'est ce qui dessine le parcours de loin, au milieu d'un décor brun.
final class Parkour {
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
    static final List<Marche> MARCHES = new ArrayList<>();
    static final List<Integer> POINTS = new ArrayList<>();   // rang des marches à plaque : départ, points, arrivée

    static void m(Sorte s, int x, int y, int z, int l, int p) { MARCHES.add(new Marche(s, x, y, z, l, p, 0, 0)); }

    static void echelle(int x, int y, int z, int dx, int dz) { MARCHES.add(new Marche(Sorte.ECHELLE, x, y, z, 1, 1, dx, dz)); }

    static void point(Sorte s, int x, int y, int z, int l, int p) { POINTS.add(MARCHES.size()); MARCHES.add(new Marche(s, x, y, z, l, p, 0, 0)); }

    static {
        point(Sorte.PONT, -12, 64, 20, 4, 4);
        // Les récifs.
        m(Sorte.CAISSE, -15, 65, 22, 2, 2);
        m(Sorte.TONNEAU, -18, 66, 24, 2, 2);
        m(Sorte.CAISSE, -22, 66, 25, 2, 2);
        m(Sorte.CAISSE, -26, 66, 26, 2, 2);
        m(Sorte.ROC, -30, 66, 27, 3, 3);
        m(Sorte.NENUPHAR, -33, 62, 25, 1, 1);
        m(Sorte.NENUPHAR, -35, 62, 22, 1, 1);
        m(Sorte.NENUPHAR, -38, 62, 20, 1, 1);
        echelle(-38, 67, 17, 0, 1);
        m(Sorte.PIEU, -38, 68, 14, 1, 1);
        point(Sorte.ROC, -39, 68, 9, 3, 3);
        // L'épave.
        m(Sorte.PIEU, -39, 69, 6, 1, 1);
        m(Sorte.TONNEAU, -38, 69, 2, 1, 1);
        m(Sorte.PIEU, -40, 70, -1, 1, 1);
        m(Sorte.POUTRE, -41, 70, -5, 2, 2);
        m(Sorte.RAMBARDE, -47, 70, -7, 5, 1);
        m(Sorte.PIEU, -50, 71, -8, 1, 1);
        point(Sorte.CAISSE, -52, 71, -13, 3, 3);
        m(Sorte.BAS, -48, 71, -13, 1, 1);
        m(Sorte.BAS, -46, 71, -14, 1, 1);
        m(Sorte.PIEU, -44, 71, -14, 1, 1);
        m(Sorte.POUTRE, -43, 72, -17, 1, 1);
        m(Sorte.GELEE, -41, 71, -21, 3, 3);
        m(Sorte.CAISSE, -37, 72, -23, 2, 2);
        point(Sorte.BALCON, -34, 73, -27, 3, 3);
        // Le phare, en spirale : un tour et demi, trois échelles.
        m(Sorte.BALCON, -30, 74, -30, 1, 1);
        m(Sorte.BALCON, -27, 75, -32, 1, 1);
        m(Sorte.PIEU, -24, 76, -32, 1, 1);
        echelle(-21, 81, -32, -1, 0);
        echelle(-17, 86, -29, -1, 0);
        m(Sorte.POTEAU, -17, 86, -26, 1, 1);
        m(Sorte.POTEAU, -17, 86, -23, 1, 1);
        m(Sorte.BALCON, -19, 87, -20, 1, 1);
        point(Sorte.BALCON, -24, 86, -20, 2, 2);
        m(Sorte.BALCON, -27, 87, -21, 1, 1);
        m(Sorte.PIEU, -29, 88, -24, 1, 1);
        echelle(-30, 93, -28, 0, 1);
        m(Sorte.BALCON, -28, 94, -31, 1, 1);
        m(Sorte.POTEAU, -25, 94, -32, 1, 1);
        m(Sorte.BALCON, -22, 95, -32, 1, 1);
        m(Sorte.BALCON, -19, 96, -30, 1, 1);
        m(Sorte.BALCON, -17, 97, -27, 1, 1);
        // L'arrivée : n'importe où sur le balcon.
        point(Sorte.ARRIVEE, -20, BALCON, -26, 1, 1);
    }

    // ---------- construction ----------

    static void construire(Chantier c) {
        // Rien du décor sur le passage : au-dessus des marches et le long des sauts.
        for (int i = 0; i < MARCHES.size(); i++) {
            Marche m = MARCHES.get(i);
            for (int x = m.x; x < m.x + m.l; x++) for (int z = m.z; z < m.z + m.p; z++) c.boite(x, m.y + 1, z, x, m.y + 3, z, Chantier.AIR);
            if (i + 1 == MARCHES.size()) break;
            Marche s = MARCHES.get(i + 1);
            for (double t = 0; t <= 1; t += .02) {
                double x = m.cx() + (s.cx() - m.cx()) * t, z = m.cz() + (s.cz() - m.cz()) * t, bas = Math.min(m.haut(), s.haut()) + (t < .15 || t > .85 ? 1 : 0);
                for (double u = -.4; u <= .4; u += .4) for (double v = -.4; v <= .4; v += .4) c.boite((int) Math.floor(x + u), (int) Math.floor(bas), (int) Math.floor(z + v), (int) Math.floor(x + u), (int) Math.floor(Math.max(m.haut(), s.haut()) + 3), (int) Math.floor(z + v), Chantier.AIR);
            }
        }
        for (int i = 0; i < MARCHES.size(); i++) poser(c, MARCHES.get(i), POINTS.contains(i) ? VERT : JAUNE);
        plafond(c);
        for (int i = 0; i < POINTS.size(); i++) {
            Marche m = MARCHES.get(POINTS.get(i));
            c.bloc(m.px(), m.y + 1, m.pz(), i == 0 ? Material.GOLD_PLATE : Material.IRON_PLATE);
        }
    }

    // Le plafond des marches BAS, sur quatre poteaux.
    private static void plafond(Chantier c) {
        int x0 = 999, x1 = -999, z0 = 999, z1 = -999, y = 0;
        for (Marche m : MARCHES) if (m.s == Sorte.BAS) { x0 = Math.min(x0, m.x - 1); x1 = Math.max(x1, m.x); z0 = Math.min(z0, m.z - 2); z1 = Math.max(z1, m.z + 2); y = m.y + 3; }
        c.boite(x0, y, z0, x1, y, z1, SAPIN);
        for (int x : new int[] { x0, x1 }) for (int z : new int[] { z0, z1 }) c.boite(x, Lobby.MER_Y - 3, z, x, y, z, Port.NOIR_BOIS);
    }

    private static void poser(Chantier c, Marche m, B dessus) {
        for (int x = m.x; x < m.x + m.l; x++) for (int z = m.z; z < m.z + m.p; z++) {
            boolean bord = x == m.x || x == m.x + m.l - 1 || z == m.z || z == m.z + m.p - 1;
            int fond = Port.sol(c, x, z);
            switch (m.s) {
                case PONT -> c.bloc(x, m.y, z, bord ? CHENE_NOIR : dessus);
                case CAISSE -> { for (int y = m.y; y > m.y - 2; y--) c.bloc(x, y, z, y == m.y ? dessus : SAPIN); for (int y = m.y - 2; y >= Math.max(fond, Lobby.MER_Y - 3); y--) if (c.vide(x, y, z) || y < Lobby.MER_Y + 1) c.bloc(x, y, z, Port.TONNEAU); }
                case TONNEAU -> { for (int y = m.y; y >= Lobby.MER_Y - 1; y--) c.bloc(x, y, z, y == m.y ? dessus : (m.y - y) % 3 == 2 ? PAILLE : Port.TONNEAU); }
                case POUTRE -> { c.bloc(x, m.y, z, dessus); c.bloc(x, m.y - 1, z, Port.couche(Port.NOIR_BOIS, true)); }
                case POTEAU -> c.bloc(x, m.y, z, Port.BARRIERE);
                case RAMBARDE -> { c.bloc(x, m.y, z, Port.BARRIERE); c.bloc(x, m.y - 1, z, dessus); if (bord && (x == m.x || x == m.x + m.l - 1)) c.boite(x, Lobby.MER_Y - 3, z, x, m.y - 2, z, Port.NOIR_BOIS); }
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
            case PIEU, POTEAU, BAS -> { if (m.x > PHARE_X - 8 && m.z < -15) potence(c, m); else for (int y = m.y - (m.s == Sorte.POTEAU ? 1 : 0); y >= Lobby.MER_Y - 3; y--) if (y == m.y || y < Lobby.MER_Y + 1 || c.vide(m.x, y, m.z)) c.bloc(m.x, y, m.z, Port.NOIR_BOIS); if (m.s != Sorte.POTEAU) c.bloc(m.x, m.y, m.z, dessus); else c.bloc(m.x, m.y - 1, m.z, dessus); }
            case BALCON -> potence(c, m);
            case ECHELLE -> {
                for (int y = m.y; y > m.y - 5; y--) { c.bloc(m.x, y, m.z, Port.NOIR_BOIS); c.bloc(m.x + m.dx, y, m.z + m.dz, Port.echelle(m.dx, m.dz)); }
                c.bloc(m.x, m.y, m.z, dessus);
                if (m.x > PHARE_X - 8 && m.z < -15) potence(c, new Marche(m.s, m.x, m.y - 4, m.z, 1, 1, 0, 0)); else c.boite(m.x, Lobby.MER_Y - 3, m.z, m.x, m.y - 5, m.z, Port.NOIR_BOIS);
            }
            default -> { }
        }
    }

    // Ce qui tient une marche contre la tour : une poutre dessous, jusqu'au mur.
    private static void potence(Chantier c, Marche m) {
        double cx = m.cx() - .5, cz = m.cz() - .5, d = Math.hypot(PHARE_X - cx, PHARE_Z - cz);
        for (double t = 0; t < d - 2; t += .4) {
            int x = (int) Math.round(cx + (PHARE_X - cx) / d * t), z = (int) Math.round(cz + (PHARE_Z - cz) / d * t);
            if (c.vide(x, m.y - 1, z)) c.bloc(x, m.y - 1, z, CHENE_NOIR);
        }
    }

    // ---------- en jeu ----------

    static final class Course {
        int point, rang;       // dernier point de passage, marche la plus loin où l'on s'est posé
        long debut;
        int gelee;             // tics passés posé sur la gelée
    }

    final Pvp pvp;
    final Map<UUID, Course> courses = new HashMap<>();

    Parkour(Pvp pvp) { this.pvp = pvp; }

    Course de(Player j) { return courses.get(j.getUniqueId()); }

    void oublier(UUID u) { courses.remove(u); }

    static Marche plaque(int i) { return MARCHES.get(POINTS.get(i)); }

    // Sur la plaque, tourné vers la marche suivante.
    Location lieu(int i) {
        Marche m = plaque(i), s = MARCHES.get(Math.min(POINTS.get(i) + 1, MARCHES.size() - 1));
        double x = m.px() + .5, z = m.pz() + .5;
        return new Location(pvp.monde, x, m.haut(), z, (float) Math.toDegrees(Math.atan2(x - s.cx(), s.cz() - z)), 10);
    }

    static boolean dessus(Marche m, Location l) { return dessus(m, l, .3); }

    static boolean dessus(Marche m, Location l, double marge) {
        return l.getX() > m.x - marge && l.getX() < m.x + m.l + marge && l.getZ() > m.z - marge && l.getZ() < m.z + m.p + marge && Math.abs(l.getY() - m.haut()) < .1;
    }

    // Plus bas que ça, on est tombé : sous la plus basse marche entre ce point et le suivant.
    static double chute(int point) {
        double y = 999;
        for (int i = POINTS.get(point) + (point == 0 ? 1 : 0); i <= POINTS.get(point + 1); i++) y = Math.min(y, MARCHES.get(i).haut());
        return y - 1.4;
    }

    @SuppressWarnings("deprecation")
    void tic() {
        for (Player j : Bukkit.getOnlinePlayers()) {
            Course c = de(j);
            if (!pvp.libre(j) || j.getGameMode() != GameMode.ADVENTURE) { if (c != null) oublier(j.getUniqueId()); continue; }
            Location l = j.getLocation();
            Marche depart = plaque(0);
            if (l.getBlockX() == depart.px() && l.getBlockZ() == depart.pz() && l.getY() > depart.haut() - .3 && l.getY() < depart.haut() + 1.4) {
                // Le chrono part quand on quitte la plaque, même franchie en sautant.
                boolean neuf = c == null;
                if (neuf) courses.put(j.getUniqueId(), c = new Course());
                if (neuf || c.rang > 0) Texte.son(j, Sound.CLICK, 1, 1.4f);
                c.point = 0; c.rang = 0; c.debut = maintenant();
                if (neuf) { pvp.accueil.barre(j); Texte.barre(j, "§bParkour §8· §7du port au sommet du phare"); }
                continue;
            }
            if (c == null) continue;
            if (j.isOnGround()) avancer(j, c, l);
            if (de(j) != c) continue;
            Material ici = l.getBlock().getType();
            // Au bord, en pleine course, le client se dit encore au sol jusqu'à 0,3 bloc plus loin.
            boolean eau = ici == Material.STATIONARY_WATER || ici == Material.WATER, sol = c.point == 0 && j.isOnGround() && l.getY() < depart.haut() + .9 && MARCHES.stream().noneMatch(m -> dessus(m, l, .65));
            // Descendu du ponton sans avoir sauté : il s'en va, on lui rend ses objets.
            if (sol && c.rang == 0) { oublier(j.getUniqueId()); pvp.accueil.barre(j); continue; }
            // Le rebond manqué, on ne peut plus repartir de la gelée : retour au point.
            c.gelee = j.isOnGround() && MARCHES.stream().anyMatch(m -> m.s == Sorte.GELEE && dessus(m, l)) ? c.gelee + 1 : 0;
            if (eau || sol || c.gelee > 15 || l.getY() < chute(c.point)) { revenir(j); continue; }
            if (pvp.tic % 2 == 0) {
                long r = pvp.fiche(j).parkour;
                Texte.barre(j, "§f" + temps(maintenant() - c.debut) + " §8· §7point §f" + c.point + "§7/" + (POINTS.size() - 2) + (r > 0 ? " §8· §7record §f" + temps(r) : ""));
            }
        }
    }

    private void avancer(Player j, Course c, Location l) {
        int suivant = POINTS.get(c.point + 1);
        for (int i = c.rang + 1; i <= suivant; i++) if (dessus(MARCHES.get(i), l)) c.rang = i;
        boolean fin = c.point + 2 == POINTS.size();
        if (fin ? Math.abs(l.getY() - BALCON - 1) > .1 || Math.hypot(l.getX() - PHARE_X - .5, l.getZ() - PHARE_Z - .5) > 6 : c.rang < suivant) return;
        long t = maintenant() - c.debut;
        if (fin) { arriver(j, t); return; }
        c.point++;
        Texte.son(j, Sound.ORB_PICKUP, 1, 1.2f);
        Texte.titre(j, "", "§aPoint " + c.point + " §7sur " + (POINTS.size() - 2) + " §8· §f" + temps(t), 0, 25, 10);
    }

    private void arriver(Player j, long t) {
        oublier(j.getUniqueId());
        Fiche f = pvp.fiche(j);
        boolean mieux = f.parkour <= 0 || t < f.parkour, premier = mieux && pvp.fiches.values().stream().allMatch(x -> x.parkour <= 0 || x.parkour > t);
        Texte.titre(j, "§b" + temps(t), premier ? "§6Meilleur temps du serveur" : mieux ? "§aTon meilleur temps" : "§7Ton record : §f" + temps(f.parkour), 5, 60, 15);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.2f);
        if (mieux) {
            f.parkour = t;
            pvp.garder(f);
            pvp.accueil.classements();
            for (Player x : Bukkit.getOnlinePlayers()) if (pvp.libre(x)) Texte.dire(x, "§b" + j.getName() + " §7finit le parkour en §f" + temps(t) + (premier ? " §8· §6meilleur temps du serveur" : ""));
        }
        pvp.accueil.barre(j);
    }

    void revenir(Player j) {
        Course c = de(j);
        if (c == null) return;
        c.gelee = 0;
        j.setFallDistance(0);
        j.setVelocity(new org.bukkit.util.Vector());
        j.teleport(lieu(c.point));
        Texte.son(j, Sound.ITEM_PICKUP, .5f, .8f);
    }

    void aller(Player j) {
        if (!pvp.libre(j)) { Texte.dire(j, "§cRetourne d'abord au lobby."); return; }
        oublier(j.getUniqueId());
        j.teleport(lieu(0));
    }

    // Ce qu'on a en main pendant le parkour.
    void barre(Player j, Map<Integer, Consumer<Player>> a, boolean attente) {
        Accueil.objet(j, a, 0, Material.SLIME_BALL, 0, "§a§lDernier point de passage", this::revenir);
        Accueil.objet(j, a, 1, Material.WATCH, 0, "§e§lRecommencer", this::aller);
        if (attente && pvp.attente.de(j).taille == 0) pvp.accueil.objetPret(j, a, 4);
        if (attente) Accueil.objet(j, a, 7, Material.INK_SACK, 1, "§c§lArrêter la recherche", x -> pvp.attente.quitter(x, true));
        Accueil.objet(j, a, 8, Material.WOOD_DOOR, 0, "§c§lQuitter le parkour", x -> pvp.accueil.accueillir(x, true));
    }

    // Pas l'heure du PC : elle peut reculer pendant une course.
    static long maintenant() { return System.nanoTime() / 1_000_000; }

    // 1:23,45
    static String temps(long ms) { return String.format("%d:%02d,%02d", ms / 60000, ms / 1000 % 60, ms / 10 % 100); }
}
