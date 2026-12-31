package com.cloudex.pvp;

import java.util.function.Consumer;
import org.bukkit.Location;
import org.bukkit.World;

// Coordonnées autour de (0, 0), équipe A (rouge) côté z négatif, équipe B (bleue) en miroir.
final class Carte {
    enum Type { ARENE, BUILD, BOXE, SUMO, PONT, LITS, SPLEEF, BATON, PERLES, HIKA, BEDWARS, ETAGES, SKYWARS, BASSIN, TAG, MANOIR, DEATHRUN, DROPPER, BAL }

    record Zone(double x0, double y0, double z0, double x1, double y1, double z1) {
        boolean contient(double x, double y, double z) { return x >= x0 && x <= x1 && y >= y0 && y <= y1 && z >= z0 && z <= z1; }
        Zone miroir() { return new Zone(-x1, y0, -z1, -x0, y1, -z0); }
    }

    interface Dedans { boolean test(double x, double z); }

    interface Fragile { boolean test(int x, int y, int z); }

    interface Departs { Location en(World w, int ox, int oz, int equipe, int equipes, int rang, int combien); }

    final String id, nom;
    final Type type;
    final Consumer<Chantier> construire;
    double departZ = 10, departY = Chantier.SOL + 1;
    double ecart = 2;
    int parRang = 99;
    int places = 99;
    double cercleX = 6, cercleZ = 6;
    Departs departs;                                   // null : face à face à deux camps, sinon en cercle
    double vue = 12;
    int yMort = Chantier.SOL - 6, yMax = Chantier.SOL + 12, yMin = Chantier.SOL - 6;
    boolean fin;                                       // les nuages passent à 128 de haut, à travers tout
    int yVue = Chantier.SOL;
    int zoneX = 40, zoneZ = 60;                        // demi-taille de ce qui peut changer (remis à neuf)
    int exemplaires = 2;
    int borneX = 60, borneZ = 75;
    Dedans dedans = (x, z) -> true;
    Fragile fragile = (x, y, z) -> true;
    Zone but;                                          // but de A (B y marque)
    int litZ;                                          // tête du lit de A en -litZ, pied devant
    Cachette cachette;
    Piste piste;
    boolean grande;

    Carte(String id, String nom, Type type, Consumer<Chantier> construire) {
        this.id = id; this.nom = nom; this.type = type; this.construire = construire;
    }

    Zone but(int equipe) { return but == null ? null : equipe == 0 ? but : but.miroir(); }

    boolean surLit(int camp, double x, double y, double z) {
        double z0 = camp == 0 ? -litZ : litZ - 1;
        return y > Chantier.SOL + 1.5 && y < Chantier.SOL + 1.7 && x > -.3 && x < 1.3 && z > z0 - .3 && z < z0 + 2.3;
    }

    Location depart(World w, int ox, int oz, int camp, int rang, int combien) {
        rang %= places; combien = Math.min(combien, places);
        int r = rang / parRang, rangs = (combien - 1) / parRang + 1, ici = Math.min(parRang, combien - r * parRang);
        double x = (rang % parRang - (ici - 1) / 2.0) * ecart, z = -departZ + (r - (rangs - 1) / 2.0) * ecart;
        if (camp == 1) { x = -x; z = -z; }
        return new Location(w, ox + x + .5, departY, oz + z + .5, camp == 1 ? 180 : 0, 0);
    }

    double demiRang(java.util.List<Combat.Equipe> l) { return (Math.min(parRang, l.stream().mapToInt(e -> e.membres.size()).max().orElse(1)) - 1) / 2.0 * ecart; }

    Location cercle(World w, int ox, int oz, int equipe, int equipes, int rang, int combien) {
        Location l = cercle(w, ox, oz, equipe, equipes);
        double a = Math.toRadians(l.getYaw()), e = (rang - (combien - 1) / 2.0) * ecart;
        return l.add(Math.cos(a) * e, 0, Math.sin(a) * e);
    }

    Location cercle(World w, int ox, int oz, int rang, int combien) {
        double a = -Math.PI / 2 + rang * 2 * Math.PI / combien;
        double x = Math.cos(a) * cercleX, z = Math.sin(a) * cercleZ;
        return new Location(w, ox + x + .5, departY, oz + z + .5, (float) Math.toDegrees(Math.atan2(x, -z)), 0);
    }
}
