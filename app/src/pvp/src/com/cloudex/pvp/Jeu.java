package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.List;
import org.bukkit.ChatColor;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockPlaceEvent;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.event.player.PlayerPickupItemEvent;

// Une instance par combat (Mode.jeu) ; règles communes : Combat et Regles.
class Jeu {
    final Combat c;

    Jeu(Combat c) { this.c = c; }

    void commencer() { }
    void tic() { }                                                  // avant les chutes ; peut finir le combat
    void equiper(Combat.Combattant m, Player j) { }                 // après le kit du mode, à chaque apparition
    // Avant que l'inventaire soit gardé puis vidé. tueur : null si personne ; definitif : il ne reviendra pas.
    void mort(Combat.Combattant m, Player j, Combat.Combattant tueur, boolean definitif) { }
    // Vrai : le mode s'occupe de la suite (l'annonce, le corps, la fin de la partie).
    boolean eliminer(Combat.Combattant m, Player j) { return false; }
    boolean partir(Combat.Combattant m, Player j) { return false; }   // un joueur s'en va ; vrai de même
    // Un coup franc de a sur v, les deux en vie. Compté avant ; le recul suit.
    void coup(Combat.Combattant a, Combat.Combattant v, Player ja, Player jv) { }
    String recit(Combat.Combattant m, Combat.Combattant tueur) { return null; }   // la mort de m, après son nom ; null : la phrase commune
    void eclat(Location l) { c.terrain.monde.strikeLightningEffect(l); }
    void finir() { }
    void fini() { }
    void fete() { }
    void fermer() { }                                               // aussi après une erreur
    void tempsEcoule() { c.finir(null); }
    boolean frappe(Combat.Combattant a, Combat.Combattant v) { return true; }
    void bras(Combat.Combattant m, Player j) { }
    boolean rendrePerle(Combat.Combattant m, Player j) { return false; }           // vrai : le mode l'a rendue lui-même
    boolean revient(Combat.Combattant m) { return c.revient(m); }
    Combat.Equipe gagnante(Combat.Equipe e) { return e; }
    // En cours de manche, encore deux équipes présentes au moins.
    void parti(Combat.Combattant m) { List<Combat.Equipe> v = c.equipes.stream().filter(Combat.Equipe::enVie).toList(); if (v.size() <= 1) c.manche(v.isEmpty() ? null : v.get(0), null); }
    String chute(Combat.Combattant m) { return " §7est tombé"; }
    Location depart(Combat.Combattant m) { return c.depart(m); }

    // Vrai : le mode s'en est occupé (à lui de refuser l'événement), les règles communes ne s'appliquent pas.
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) { return false; }
    boolean degats(EntityDamageEvent e, Combat.Combattant m, Combat.Combattant auteur) { return false; }   // auteur : null si ce n'est pas un joueur en vie
    void ramasser(PlayerPickupItemEvent e, Combat.Combattant m) { }

    List<Combat.Combattant> vivants() {
        List<Combat.Combattant> l = new ArrayList<>();
        for (Combat.Combattant m : c.combattants.values()) if (m.present && m.vivant && m.joueur() != null) l.add(m);
        return l;
    }

    boolean clic(PlayerInteractEntityEvent e, Combat.Combattant m) { return false; }
    boolean casser(BlockBreakEvent e, Combat.Combattant m) { return false; }
    boolean poser(BlockPlaceEvent e, Combat.Combattant m) { return false; }

    boolean fragile(Block b, boolean tnt) { return b.getType() == Material.WOOL || b.getType() == Material.LADDER || b.getType() == Material.WOOD; }

    String fin() { return null; }                                   // null : qui l'emporte
    ChatColor couleur(Combat.Combattant m) { return null; }         // null : selon l'équipe
    boolean fantomes() { return false; }
    String bilan(Combat.Combattant m) { return !c.mode.frapper ? null : "Tes coups §f" + m.coups + " §8· §7meilleure série §f" + m.meilleureSerie + (m.soins > 0 ? " §8· §7potions réussies §f" + Math.round(100.0 * (m.soins - m.soinsRates) / m.soins) + " %" : ""); }
    String place(Combat.Combattant m) { return !c.mode.partie() || m.equipe.rang == 0 ? null : "Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + (m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : ""); }

    // m : null pour un spectateur. Rend null : le tableau commun.
    List<String> lignes(Combat.Combattant m) { return null; }

    boolean suivable(Combat.Combattant m) { return true; }

    // null : rien.
    String sousNom() { return null; }
    int sousNom(Combat.Combattant m) { return 0; }
}
