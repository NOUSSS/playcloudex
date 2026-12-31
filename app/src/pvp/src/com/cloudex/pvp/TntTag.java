package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import org.bukkit.ChatColor;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;

final class TntTag extends Jeu {
    // Relevé sur Hypixel ; les durées intermédiaires sont estimées.
    static final int DUREE = 55, MOINS = 5, FINALE = 6;
    static final int[] DUREES_FINALE = { 20, 25, 30, 35, 40 };      // par joueurs en vie, à partir de deux
    static final int PAUSE = 100, RETOUR = 60;
    static final double SOUFFLE = 2;
    static final int REPRISE = 200;

    private final Set<Combat.Combattant> porteurs = new HashSet<>();
    private final Map<Combat.Combattant, Combat.Combattant> donneurs = new HashMap<>();
    private int manche, pause, reste, total;

    TntTag(Combat c) { super(c); }

    static int duree(int manche, int vivants) { return vivants <= FINALE ? DUREES_FINALE[Math.max(0, vivants - 2)] : Math.max(DUREES_FINALE[FINALE - 2], DUREE - MOINS * (manche - 1)); }

    static int porteurs(int vivants) { return vivants <= FINALE ? 1 : (vivants + 2) / 3; }

    @Override void commencer() { manche = 0; distribuer(); }

    void distribuer() {
        List<Combat.Combattant> l = vivants();
        manche++;
        pause = 0;
        total = reste = duree(manche, l.size()) * 20;
        porteurs.clear(); donneurs.clear();
        Collections.shuffle(l, c.pvp.hasard);
        porteurs.addAll(l.subList(0, Math.min(l.size(), porteurs(l.size()))));
        for (Combat.Combattant m : l) {
            habiller(m, m.joueur());
            if (porteurs.contains(m)) prevenir(m.joueur()); else Texte.titre(m.joueur(), "§aFuis !", "§7" + noms() + " §7" + (porteurs.size() > 1 ? "ont" : "a") + " la TNT", 0, 30, 8);
        }
        c.annoncer(Texte.PREFIXE + "§7Manche §f" + manche + " §8· " + noms() + " §7" + (porteurs.size() > 1 ? "ont" : "a") + " la TNT");
    }

    String noms() { return String.join("§7, ", porteurs.stream().map(m -> "§c" + m.nom).toList()); }

    void prevenir(Player j) { Texte.titre(j, "§c§lTu as la TNT !", "§7Frappe quelqu'un pour la refiler", 0, 30, 8); Texte.son(j, Sound.FUSE, 1, 1); }

    @Override void tic() {
        if (pause > 0) { attendre(); return; }
        porteurs.removeIf(m -> !m.present || !m.vivant);
        List<Combat.Combattant> l = vivants();
        if (porteurs.isEmpty()) {
            Combat.Combattant m = l.get(c.pvp.hasard.nextInt(l.size()));
            porteurs.add(m);
            reste = Math.max(reste, REPRISE); total = Math.max(total, reste);
            habiller(m, m.joueur()); prevenir(m.joueur());
        } else if (porteurs.size() >= l.size() && l.size() > 1) {
            // Sans fuyard, personne ne pourrait plus refiler la TNT.
            Collections.shuffle(l, c.pvp.hasard);
            for (Combat.Combattant m : l.subList(porteurs(l.size()), l.size())) { porteurs.remove(m); donneurs.remove(m); habiller(m, m.joueur()); }
            reste = Math.max(reste, REPRISE); total = Math.max(total, reste);
        }
        if (--reste <= 0) { exploser(l); return; }
        for (Combat.Combattant m : l) {
            Player j = m.joueur();
            j.setExp(reste / (float) total);
            if (j.getLevel() != (reste + 19) / 20) j.setLevel((reste + 19) / 20);
            if (porteurs.contains(m) && reste % 3 == 0) c.terrain.monde.spigot().playEffect(j.getLocation().add(0, 2.5, 0), Effect.PARTICLE_SMOKE, 0, 0, 0, 0, 0, 0, 1, 64);
        }
        if (reste % 5 == 0) boussoles(l);
        if (reste % 20 == 0 && reste <= 100) c.son(Sound.CLICK, reste <= 60 ? 1.8f : 1.2f);
    }

    void attendre() {
        pause--;
        List<Combat.Combattant> l = vivants();
        if (pause == RETOUR && l.size() <= FINALE) {
            Collections.shuffle(l, c.pvp.hasard);
            for (int i = 0; i < l.size(); i++) l.get(i).joueur().teleport(c.terrain.carte.cercle(c.terrain.monde, c.terrain.ox, c.terrain.oz, i, l.size()));
            c.montrer();
        }
        if (pause == 0) { distribuer(); return; }
        if (pause % 20 == 0 && pause <= RETOUR) for (Player j : c.presents()) { Texte.titre(j, (pause > 40 ? "§e" : pause > 20 ? "§6" : "§c") + pause / 20, "", 0, 18, 4); Texte.son(j, Sound.NOTE_PLING, .7f, 1); }
    }

    void exploser(List<Combat.Combattant> l) {
        List<Combat.Combattant> morts = new ArrayList<>(porteurs), souffles = new ArrayList<>();
        for (Combat.Combattant m : l) if (!porteurs.contains(m) && porteurs.stream().anyMatch(p -> p.joueur().getLocation().distance(m.joueur().getLocation()) <= SOUFFLE)) souffles.add(m);
        // Il doit rester quelqu'un pour gagner.
        if (morts.size() + souffles.size() < l.size()) morts.addAll(souffles); else souffles.clear();
        for (Combat.Combattant m : morts) {
            m.equipe.rang = l.size() - morts.size() + 1;
            Combat.Combattant d = donneurs.get(m);
            m.dernier = d == null ? null : d.id;
            m.dernierCoup = System.currentTimeMillis();
        }
        pause = PAUSE;
        for (Combat.Combattant m : morts) { Player j = m.joueur(); if (j != null) c.mourir(m, j, false); }
        porteurs.clear(); donneurs.clear();
        if (c.etat != Combat.Etat.COURS) return;
        for (Combat.Combattant m : vivants()) { Player j = m.joueur(); habiller(m, j); j.setExp(0); j.setLevel(0); Texte.barre(j, "§aTu as survécu §7à la manche " + manche); }
    }

    @Override void coup(Combat.Combattant a, Combat.Combattant v, Player ja, Player jv) {
        if (pause > 0 || !porteurs.contains(a) || porteurs.contains(v)) return;
        porteurs.remove(a); porteurs.add(v);
        donneurs.remove(a); donneurs.put(v, a);
        a.buts++;
        habiller(a, ja); habiller(v, jv);
        prevenir(jv);
        Texte.titre(ja, "", "§aTNT refilée à §f" + v.nom, 0, 20, 5);
        Texte.son(ja, Sound.ORB_PICKUP, 1, 1.2f);
        for (Player j : c.presents()) if (j != ja && j != jv) Texte.barre(j, "§c" + v.nom + " §7a la TNT");
    }

    void habiller(Combat.Combattant m, Player j) {
        boolean porte = porteurs.contains(m);
        j.getInventory().clear();
        j.getInventory().setHelmet(porte ? tnt() : null);
        if (porte) { j.getInventory().setItem(0, tnt()); j.getInventory().setItem(1, Texte.nomme(new ItemStack(Material.COMPASS), "§bJoueur le plus proche")); }
        j.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, Integer.MAX_VALUE, porte ? 3 : 1, true, false), true);
        j.updateInventory();
    }

    static ItemStack tnt() { return Texte.nomme(new ItemStack(Material.TNT), "§c§lTNT"); }

    void boussoles(List<Combat.Combattant> l) {
        for (Combat.Combattant p : porteurs) {
            Player j = p.joueur(), proche = null;
            for (Combat.Combattant m : l) if (!porteurs.contains(m) && (proche == null || m.joueur().getLocation().distanceSquared(j.getLocation()) < proche.getLocation().distanceSquared(j.getLocation()))) proche = m.joueur();
            if (proche == null) continue;
            j.setCompassTarget(proche.getLocation());
            if (j.getItemInHand() != null && j.getItemInHand().getType() == Material.COMPASS) Texte.barre(j, "§f" + proche.getName() + " §7à §f" + Math.round(proche.getLocation().distance(j.getLocation())) + " m");
        }
    }

    @Override void eclat(Location l) {
        c.terrain.monde.spigot().playEffect(l.add(0, 1, 0), Effect.EXPLOSION_HUGE);
        c.terrain.monde.playSound(l, Sound.EXPLODE, 2, 1);
    }

    @Override String recit(Combat.Combattant m, Combat.Combattant tueur) {
        if (pause != PAUSE) return null;
        return porteurs.contains(m) ? " §7a explosé" + (tueur == null ? "" : " §8(§7TNT de " + tueur.equipe.couleur + tueur.nom + "§8)") : " §7était trop près de la TNT";
    }

    @Override ChatColor couleur(Combat.Combattant m) { return c.etat == Combat.Etat.COURS && porteurs.contains(m) ? ChatColor.RED : m.vivant ? ChatColor.GREEN : ChatColor.GRAY; }

    @Override String bilan(Combat.Combattant m) { return "TNT refilées §f" + m.buts; }

    @Override List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add("§7En vie §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
        boolean cours = manche > 0 && c.etat == Combat.Etat.COURS;
        if (cours) l.add("§7Manche §f" + manche);
        if (cours) l.add(pause > 0 ? "§7Prochaine TNT §f" + (pause + 19) / 20 + " s" : "§7Explosion " + (reste <= 200 ? "§c" : "§f") + (reste + 19) / 20 + " s");
        if (m != null && m.vivant && cours && pause == 0) l.add(porteurs.contains(m) ? "§c§lRefile la TNT" : "§a§lFuis");
        if (c.points > 1 && m != null) l.add("§7Gagnées §f" + m.equipe.points + "§7/" + c.points);
        return l;
    }
}
