package com.cloudex.pvp;

import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.block.Block;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Player;

// Un exemplaire d'une carte dans le monde. Un combat l'occupe, puis il est remis à neuf.
final class Terrain {
    final Carte carte;
    final World monde;
    final int ox, oz;
    boolean occupe;
    Monde.Copie copie;

    Terrain(Carte carte, World monde, int ox, int oz) { this.carte = carte; this.monde = monde; this.ox = ox; this.oz = oz; }

    double x(Location l) { return l.getX() - ox; }

    double z(Location l) { return l.getZ() - oz; }

    boolean dedans(Location l) { return Math.abs(x(l)) <= carte.borneX && Math.abs(z(l)) <= carte.borneZ && carte.dedans.test(x(l), z(l)); }

    // Ce qui est remis à neuf après un combat : rien d'autre ne doit pouvoir se casser.
    boolean remis(Location l) { return Math.abs(l.getBlockX() - ox) <= carte.zoneX && Math.abs(l.getBlockZ() - oz) <= carte.zoneZ; }

    // Un bloc de la carte que le jeu laisse casser.
    boolean fragile(Block b) { return carte.fragile.test(b.getX() - ox, b.getY(), b.getZ() - oz); }

    boolean proche(Location l) { return l.getWorld() == monde && l.getY() < 512 && Math.abs(x(l)) <= carte.borneX + 64 && Math.abs(z(l)) <= carte.borneZ + 64; }

    Location centre(double dy) { return new Location(monde, ox + .5, Chantier.SOL + dy, oz + .5); }

    void copier() { copie = new Monde.Copie(monde, ox - carte.zoneX, oz - carte.zoneZ, ox + carte.zoneX, oz + carte.zoneZ); }

    void prendre() { occupe = true; }

    void nettoyer() {
        for (int cx = ox - carte.borneX >> 4; cx <= ox + carte.borneX >> 4; cx++) for (int cz = oz - carte.borneZ >> 4; cz <= oz + carte.borneZ >> 4; cz++)
            if (monde.isChunkLoaded(cx, cz)) for (Entity e : monde.getChunkAt(cx, cz).getEntities()) if (!(e instanceof Player)) e.remove();
        copie.remettre(monde);
    }

    void rendre() { nettoyer(); occupe = false; }
}
