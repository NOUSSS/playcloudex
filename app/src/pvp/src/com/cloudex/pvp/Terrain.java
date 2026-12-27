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
    Monde.Copie copie;    // null : pas encore bâti (Travaux)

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

    // Décor posé, et sa copie pour le remettre à neuf. Hors du fil du jeu (Travaux).
    Monde.Copie construire(Monde.Pinceau p, java.io.File dossier, java.util.logging.Logger journal) {
        Chantier ch = new Chantier(p, ox, oz, carte.id.hashCode());
        ch.jeuX = carte.zoneX; ch.jeuZ = carte.zoneZ; ch.jeuY = carte.yMax + 8;
        carte.construire.accept(ch);
        Ajouts.poser(ch, carte.borneX, carte.borneZ, dossier, carte.id, journal);
        return new Monde.Copie(p.pris, ox - carte.zoneX, oz - carte.zoneZ, ox + carte.zoneX, oz + carte.zoneZ);
    }

    void prendre() { occupe = true; }

    void nettoyer() {
        for (int cx = ox - carte.borneX >> 4; cx <= ox + carte.borneX >> 4; cx++) for (int cz = oz - carte.borneZ >> 4; cz <= oz + carte.borneZ >> 4; cz++)
            if (monde.isChunkLoaded(cx, cz)) for (Entity e : monde.getChunkAt(cx, cz).getEntities()) if (!(e instanceof Player)) e.remove();
        copie.remettre(monde);
    }

    void rendre() { nettoyer(); occupe = false; }
}
