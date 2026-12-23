package com.cloudex.pvp;

import java.util.List;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockPlaceEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;
import org.bukkit.event.player.PlayerInteractEvent;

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
    void finir() { }                                                // le combat est joué, gagnante et rangs connus
    void fermer() { }                                               // terrain rendu, aussi après une erreur
    void tempsEcoule() { c.finir(null); }                           // Mode.limite atteinte
    boolean revient(Combat.Combattant m) { return c.revient(m); }   // après cette mort (une vie en moins si le mode en compte)
    Combat.Equipe gagnante(Combat.Equipe e) { return e; }           // celle qui gagne vraiment, à la fin
    // Quelqu'un vient de partir en cours de manche, et ils restent au moins deux.
    void parti(Combat.Combattant m) { List<Combat.Equipe> v = c.equipes.stream().filter(Combat.Equipe::enVie).toList(); if (v.size() <= 1) c.manche(v.isEmpty() ? null : v.get(0), null); }
    // Dans le résumé, après sa place.
    String tenu(Combat.Combattant m) { return m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : ""; }
    Location depart(Combat.Combattant m) { return c.depart(m); }

    // Vrai : le mode s'en est occupé (à lui de refuser l'événement ou non), les règles communes ne
    // s'appliquent pas. Seulement pour un joueur en vie dans un combat lancé.
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) { return false; }
    boolean clic(PlayerInteractEntityEvent e, Combat.Combattant m) { return false; }
    boolean casser(BlockBreakEvent e, Combat.Combattant m) { return false; }
    boolean poser(BlockPlaceEvent e, Combat.Combattant m) { return false; }

    // Un bloc posé (ou de Mode.cassables) que cette explosion casse.
    boolean fragile(Block b, boolean tnt) { return b.getType() == Material.WOOL || b.getType() == Material.LADDER || b.getType() == Material.WOOD; }

    // Le milieu du tableau de droite ; m : null pour un spectateur. null : le tableau commun.
    List<String> lignes(Combat.Combattant m) { return null; }
}
