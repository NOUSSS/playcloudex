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

// Ce qu'un mode a de particulier, dans son propre fichier : une classe qui hérite de celle-ci, donnée par
// Mode.jeu, une par combat. Tout est vide par défaut : les règles communes sont dans Combat et Regles.
class Jeu {
    final Combat c;

    Jeu(Combat c) { this.c = c; }

    void commencer() { }                                            // la manche est lancée, le terrain est neuf
    void tic() { }                                                  // à chaque tic de jeu, avant les chutes ; peut finir le combat
    void equiper(Combat.Combattant m, Player j) { }                 // après le kit du mode, à chaque apparition
    // Avant que l'inventaire soit gardé puis vidé. tueur : null si personne ; definitif : il ne reviendra pas.
    void mort(Combat.Combattant m, Player j, Combat.Combattant tueur, boolean definitif) { }
    // Il ne reviendra pas : vrai si le mode s'occupe de la suite (l'annonce, le corps, la fin de la partie).
    boolean eliminer(Combat.Combattant m, Player j) { return false; }
    boolean partir(Combat.Combattant m, Player j) { return false; }   // un joueur s'en va ; vrai de même
    // Un coup franc de a sur v, les deux en vie. Compté avant ; le recul suit.
    void coup(Combat.Combattant a, Combat.Combattant v, Player ja, Player jv) { }
    String recit(Combat.Combattant m, Combat.Combattant tueur) { return null; }   // la mort de m, après son nom ; null : la phrase commune
    void eclat(Location l) { c.terrain.monde.strikeLightningEffect(l); }   // là où un joueur vient de mourir, sauf d'une chute
    void finir() { }                                                // le combat est joué, gagnante et rangs connus
    void fini() { }                                                 // tout est annoncé, juste avant le retour au lobby (Combat.reste)
    void fete() { }                                                 // à chaque tic d'ici là
    void fermer() { }                                               // terrain rendu, aussi après une erreur
    void tempsEcoule() { c.finir(null); }                           // Mode.limite atteinte
    boolean frappe(Combat.Combattant a, Combat.Combattant v) { return true; }       // peut-il toucher cet adversaire ?
    void bras(Combat.Combattant m, Player j) { }                    // il donne un coup, dans le vide ou non
    boolean rendrePerle(Combat.Combattant m, Player j) { return false; }           // la perle refusée ; vrai : le mode l'a rendue lui-même
    boolean revient(Combat.Combattant m) { return c.revient(m); }   // après cette mort (une vie en moins si le mode en compte)
    Combat.Equipe gagnante(Combat.Equipe e) { return e; }           // celle qui gagne vraiment, à la fin
    // Quelqu'un vient de partir en cours de manche, et ils restent au moins deux.
    void parti(Combat.Combattant m) { List<Combat.Equipe> v = c.equipes.stream().filter(Combat.Equipe::enVie).toList(); if (v.size() <= 1) c.manche(v.isEmpty() ? null : v.get(0), null); }
    String chute(Combat.Combattant m) { return " §7est tombé"; }     // annoncé après son nom, quand personne ne l'a poussé
    Location depart(Combat.Combattant m) { return c.depart(m); }

    // Vrai : le mode s'en est occupé (à lui de refuser l'événement ou non), les règles communes ne
    // s'appliquent pas. Seulement pour un joueur en vie dans un combat lancé.
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) { return false; }
    boolean degats(EntityDamageEvent e, Combat.Combattant m, Combat.Combattant auteur) { return false; }   // auteur : null si ce n'est pas un joueur en vie
    void ramasser(PlayerPickupItemEvent e, Combat.Combattant m) { }

    // Ceux qui jouent encore.
    List<Combat.Combattant> vivants() {
        List<Combat.Combattant> l = new ArrayList<>();
        for (Combat.Combattant m : c.combattants.values()) if (m.present && m.vivant && m.joueur() != null) l.add(m);
        return l;
    }

    boolean clic(PlayerInteractEntityEvent e, Combat.Combattant m) { return false; }
    boolean casser(BlockBreakEvent e, Combat.Combattant m) { return false; }
    boolean poser(BlockPlaceEvent e, Combat.Combattant m) { return false; }

    // Un bloc posé (ou de Mode.cassables) que cette explosion casse.
    boolean fragile(Block b, boolean tnt) { return b.getType() == Material.WOOL || b.getType() == Material.LADDER || b.getType() == Material.WOOD; }

    String fin() { return null; }                                   // sous « Victoire » ; null : qui l'emporte
    ChatColor couleur(Combat.Combattant m) { return null; }         // de son pseudo, pour tous ; null : selon l'équipe
    boolean fantomes() { return false; }                            // il y en a en jeu (Fantomes) : chacun se met de leur équipe, grise, pour les voir
    String bilan(Combat.Combattant m) { return !c.mode.frapper ? null : "Tes coups §f" + m.coups + " §8· §7meilleure série §f" + m.meilleureSerie + (m.soins > 0 ? " §8· §7potions réussies §f" + Math.round(100.0 * (m.soins - m.soinsRates) / m.soins) + " %" : ""); }   // dans le résumé, sous sa place
    // Sa place dans le résumé.
    String place(Combat.Combattant m) { return !c.mode.partie() || m.equipe.rang == 0 ? null : "Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + (m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : ""); }

    // Le milieu du tableau de droite ; m : null pour un spectateur. null : le tableau commun.
    List<String> lignes(Combat.Combattant m) { return null; }

    boolean suivable(Combat.Combattant m) { return true; }          // un spectateur peut-il voir par ses yeux (Camera) ?

    // Sous les pseudos, un nombre par joueur suivi de ce texte. null : rien.
    String sousNom() { return null; }
    int sousNom(Combat.Combattant m) { return 0; }
}
