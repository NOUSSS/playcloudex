package com.cloudex.pvp;

import com.cloudex.pvp.Parcours.Marche;
import com.cloudex.pvp.Parcours.Sorte;
import java.util.HashMap;
import java.util.Map;
import java.util.UUID;
import java.util.function.Consumer;
import org.bukkit.Bukkit;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// Courir un parkour, celui du lobby ou celui de sa salle d'attente : chrono, points de passage dans l'ordre,
// record gardé dans la fiche. On peut chercher un combat ou attendre une partie en même temps.
final class Parkour {
    static final class Course {
        final Parcours p;
        int point, rang;       // dernier point de passage, marche la plus loin où l'on s'est posé
        long debut;
        int gelee;             // tics passés posé sur la gelée
        Course(Parcours p) { this.p = p; }
    }

    final Pvp pvp;
    final Map<UUID, Course> courses = new HashMap<>();

    Parkour(Pvp pvp) { this.pvp = pvp; }

    Course de(Player j) { return courses.get(j.getUniqueId()); }

    void oublier(UUID u) { courses.remove(u); }

    // Celui qu'on a sous les yeux.
    Parcours ici(Player j) { Salle s = pvp.attente.lieu(j); return s == null ? Parcours.PORT : s.parcours; }

    @SuppressWarnings("deprecation")
    void tic() {
        for (Player j : Bukkit.getOnlinePlayers()) {
            Course c = de(j);
            Parcours p = ici(j);
            // Il vient de changer d'endroit : on l'y emmène (Pvp.placer).
            if (c != null && c.p != p) { oublier(j.getUniqueId()); continue; }
            if (!pvp.libre(j) || j.getGameMode() != GameMode.ADVENTURE) { if (c != null) oublier(j.getUniqueId()); continue; }
            Location l = j.getLocation();
            Marche depart = p.plaque(0);
            if (l.getBlockX() == p.ox + depart.px() && l.getBlockZ() == p.oz + depart.pz() && l.getY() > depart.haut() - .3 && l.getY() < depart.haut() + 1.4) {
                // Le chrono part quand on quitte la plaque, même franchie en sautant.
                boolean neuf = c == null;
                if (neuf) courses.put(j.getUniqueId(), c = new Course(p));
                if (neuf || c.rang > 0) Texte.son(j, Sound.CLICK, 1, 1.4f);
                c.point = 0; c.rang = 0; c.debut = maintenant();
                if (neuf) { pvp.accueil.barre(j); Texte.barre(j, "§bParkour §8· §7" + p.but); }
                continue;
            }
            if (c == null) continue;
            if (j.isOnGround()) avancer(j, c, l);
            if (de(j) != c) continue;
            Material ici = l.getBlock().getType();
            // Au bord, en pleine course, le client se dit encore au sol jusqu'à 0,3 bloc plus loin.
            boolean eau = ici == Material.STATIONARY_WATER || ici == Material.WATER, sol = c.point == 0 && j.isOnGround() && l.getY() < depart.haut() + .9 && p.marches.stream().noneMatch(m -> p.dessus(m, l, .65));
            // Descendu du ponton sans avoir sauté : il s'en va, on lui rend ses objets.
            if (sol && c.rang == 0) { oublier(j.getUniqueId()); pvp.accueil.barre(j); continue; }
            // Le rebond manqué, on ne peut plus repartir de la gelée : retour au point.
            c.gelee = j.isOnGround() && p.marches.stream().anyMatch(m -> m.s() == Sorte.GELEE && p.dessus(m, l, .3)) ? c.gelee + 1 : 0;
            if (eau || sol || c.gelee > 15 || l.getY() < p.chute(c.point)) { revenir(j); continue; }
            if (pvp.tic % 2 == 0) {
                long r = pvp.fiche(j).record(p);
                Texte.barre(j, "§f" + temps(maintenant() - c.debut) + " §8· §7point §f" + c.point + "§7/" + (p.points.size() - 2) + (r > 0 ? " §8· §7record §f" + temps(r) : "") + (p.salle() && !pvp.attente.pret(j) ? " §8· §eMets-toi prêt" : ""));
            }
        }
    }

    private void avancer(Player j, Course c, Location l) {
        Parcours p = c.p;
        int suivant = p.points.get(c.point + 1);
        for (int i = c.rang + 1; i <= suivant; i++) if (p.dessus(p.marches.get(i), l, .3)) c.rang = i;
        boolean fin = c.point + 2 == p.points.size();
        if (fin ? !p.fini(l, c.rang) : c.rang < suivant) return;
        long t = maintenant() - c.debut;
        if (fin) { arriver(j, p, t); return; }
        c.point++;
        Texte.son(j, Sound.ORB_PICKUP, 1, 1.2f);
        Texte.titre(j, "", "§aPoint " + c.point + " §7sur " + (p.points.size() - 2) + " §8· §f" + temps(t), 0, 25, 10);
    }

    private void arriver(Player j, Parcours p, long t) {
        oublier(j.getUniqueId());
        Fiche f = pvp.fiche(j);
        long avant = f.record(p);
        boolean mieux = avant <= 0 || t < avant, premier = mieux && pvp.fiches.values().stream().allMatch(x -> x.record(p) <= 0 || x.record(p) > t);
        Texte.titre(j, "§b" + temps(t), premier ? "§6Meilleur temps du serveur" : mieux ? "§aTon meilleur temps" : "§7Ton record : §f" + temps(avant), 5, 60, 15);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.2f);
        if (mieux) {
            f.record(p, t);
            pvp.garder(f);
            pvp.accueil.classements();
            for (Player x : Bukkit.getOnlinePlayers()) if (pvp.libre(x) && (!p.salle() || ici(x) == p)) Texte.dire(x, "§b" + j.getName() + " §7finit le parkour en §f" + temps(t) + (premier ? " §8· §6meilleur temps du serveur" : ""));
        }
        pvp.accueil.barre(j);
    }

    void revenir(Player j) {
        Course c = de(j);
        if (c == null) return;
        c.gelee = 0;
        j.setFallDistance(0);
        j.setVelocity(new org.bukkit.util.Vector());
        j.teleport(c.p.lieu(pvp.monde, c.point));
        Texte.son(j, Sound.ITEM_PICKUP, .5f, .8f);
    }

    void aller(Player j) {
        if (!pvp.libre(j)) { Texte.dire(j, "§cRetourne d'abord au lobby."); return; }
        oublier(j.getUniqueId());
        j.teleport(ici(j).lieu(pvp.monde, 0));
    }

    // Ce qu'on a en main pendant le parkour. En salle d'attente, « Prêt » ne bouge pas de place.
    void barre(Player j, Map<Integer, Consumer<Player>> a, boolean attente) {
        Salle s = pvp.attente.lieu(j);
        int n = s == null ? 0 : 1;
        if (s != null) pvp.accueil.objetPret(j, a, 0);
        Accueil.objet(j, a, n, Material.SLIME_BALL, 0, "§a§lDernier point de passage", this::revenir);
        Accueil.objet(j, a, n + 1, Material.WATCH, 0, "§e§lRecommencer", this::aller);
        if (s != null) {
            Accueil.objet(j, a, 7, Material.WOOD_DOOR, 0, "§c§lQuitter le parkour", x -> pvp.accueil.placer(x, s));
            Accueil.objet(j, a, 8, Material.INK_SACK, 1, "§c§lQuitter la salle", x -> pvp.attente.quitter(x, true));
            return;
        }
        if (attente) Accueil.objet(j, a, 7, Material.INK_SACK, 1, "§c§lArrêter la recherche", x -> pvp.attente.quitter(x, true));
        Accueil.objet(j, a, 8, Material.WOOD_DOOR, 0, "§c§lQuitter le parkour", x -> pvp.accueil.accueillir(x, true));
    }

    // Pas l'heure du PC : elle peut reculer pendant une course.
    static long maintenant() { return System.nanoTime() / 1_000_000; }

    // 1:23,45
    static String temps(long ms) { return String.format("%d:%02d,%02d", ms / 60000, ms / 1000 % 60, ms / 10 % 100); }
}
