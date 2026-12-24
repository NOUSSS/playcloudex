package com.cloudex.pvp;

import com.cloudex.pvp.Carte.Type;
import com.cloudex.pvp.Carte.Zone;
import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.World;

// Les cartes, avec leurs mesures de jeu. Le décor (Decors.java) reçoit un chantier et construit autour :
// il ne doit rien poser dans l'espace de jeu au-dessus du sol.
final class Cartes {
    static final int SOL = Chantier.SOL;
    // Demi-taille des grandes arènes : 100 blocs sur 140, celle des arènes vendues aux vrais serveurs (nouss les voulait
    // bien plus grandes que 64 sur 92) ; RING, celle des rings de boxe.
    static final int AX = 50, AZ = 70, RING = 24;
    static final List<Carte> TOUTES = new ArrayList<>();

    static {
        for (String[] c : new String[][] { { "ocre", "Dunes d’Ocre" }, { "givre", "Cap Givre" }, { "nuage", "Haut-Nuage" }, { "bastion", "Bastion Cobalt" }, { "cendre", "Île Cendre" } })
            arene(c[0], c[1], Type.ARENE, ch -> Decors.arene(ch, c[0]));
        for (String[] c : new String[][] { { "futaie", "Grande Futaie" }, { "moussu", "Val Moussu" } })
            arene(c[0], c[1], Type.BUILD, ch -> Decors.arene(ch, c[0]));
        for (String[] c : new String[][] { { "colisee", "Colisée du Corail" }, { "dojo", "Dojo des Cerisiers" } }) {
            Carte k = carte(c[0], c[1], Type.BOXE, ch -> Decors.boxe(ch, c[0]));
            k.departZ = 10; k.cercleX = k.cercleZ = RING - 7; k.zoneX = k.zoneZ = RING; k.borneX = RING + 46; k.borneZ = RING + 67; k.dedans = (x, z) -> Math.abs(x) < RING && Math.abs(z) < RING;
        }
        // Deux tailles de ring (choix de nouss) : 15 blocs de large, et 11, qui ne sort qu'à un contre un (Pvp.chercher).
        for (String[] c : new String[][] { { "ponton", "Le Ponton", "7" }, { "fosse", "Fosse Ardente", "7" }, { "mangrove", "La Mangrove", "5" }, { "aiguilles", "Les Aiguilles", "5" } }) {
            int r = Integer.parseInt(c[2]);
            Carte k = carte(c[0], c[1], Type.SUMO, ch -> Decors.sumo(ch, c[0], r));
            k.departZ = r > 5 ? 4 : 3; k.ecart = 1.6; k.parRang = r > 5 ? 7 : 5; k.cercleX = k.cercleZ = r - 2.5; k.zoneX = k.zoneZ = r + 1; k.borneX = 84; k.borneZ = 80; k.yMort = SOL - 3; k.grande = r > 5;
        }
        for (String[] c : new String[][] { { "albatre", "Pont d’Albâtre" }, { "canaux", "Les Canaux" }, { "marches", "Les Cent Marches" } }) {
            Carte k = carte(c[0], c[1], Type.PONT, ch -> Decors.pont(ch, c[0]));
            k.departZ = 37; k.parRang = 9; k.departY = SOL + 1 + DecorsPont.TERRASSE; k.zoneX = 20; k.zoneZ = 42; k.borneX = 96; k.borneZ = 80; k.yMort = SOL - 8; k.yMin = SOL - 8; k.yMax = SOL + 8;
            // Un bloc de plus que le trou, d'un côté comme de l'autre : le miroir se fait autour de 0, les blocs autour de 0,5.
            k.but = new Zone(-3, SOL - 12, -31, 3, SOL - .2, -25);
            k.dedans = (x, z) -> Math.abs(x) <= 19 && Math.abs(z) <= 40;
            k.fragile = (x, y, z) -> x == 0 && Math.abs(z) <= DecorsPont.PONT_DEMI;
            if (c[0].equals("marches")) {
                // Le but en haut de la pyramide, loin derrière ; on part devant lui, face à l'escalier.
                int h = DecorsPont.SOMMET, r = DecorsPont.RECUL_BUT;
                k.but = new Zone(-3, SOL + h - 12, -31 - r, 3, SOL + h - .2, -25 - r);
                k.departZ = 40; k.departY = SOL + 1 + h; k.zoneZ = 56; k.yMax = SOL + h + 6;
                k.dedans = (x, z) -> Math.abs(x) <= 19 && Math.abs(z) <= 53;
            }
        }
        for (String[] c : new String[][] { { "hameau", "Le Hameau" }, { "safran", "Port Safran" } }) {
            Carte k = carte(c[0], c[1], Type.LITS, ch -> Decors.lits(ch, c[0]));
            k.departZ = 26; k.parRang = 9; k.zoneX = 26; k.zoneZ = 46; k.borneX = 96; k.borneZ = 80; k.yMort = SOL - 8; k.yMin = SOL - 8; k.yMax = SOL + 14; k.litZ = 34;
            k.dedans = (x, z) -> Math.abs(x) <= 25 && Math.abs(z) <= 45;
            // Le lit et sa protection, et l'allée de bois.
            k.fragile = (x, y, z) -> Math.abs(x) <= 2 && (y > SOL ? Math.abs(z) >= 31 && Math.abs(z) <= 36 : Math.abs(z) <= 18);
        }
        Carte s = carte("lacgele", "Lac Gelé", Type.SPLEEF, Decors::spleef);
        s.departZ = 18; s.cercleX = s.cercleZ = 21; s.zoneX = s.zoneZ = 28; s.borneX = 88; s.borneZ = 88; s.yMort = SOL - 5;
        Carte b = carte("boismort", "Bois Mort", Type.BATON, Decors::baton);
        // Un pont d'un bloc de large, profond de sept : on tombe à côté, on pose contre le flanc et on remonte.
        b.departZ = 12; b.ecart = 1.2; b.parRang = 3; b.cercleX = .1; b.cercleZ = 9; b.zoneX = 14; b.zoneZ = 20; b.borneX = 80; b.borneZ = 80; b.yMort = SOL - 12; b.yMin = SOL - 11; b.yMax = SOL + 6;
        b.dedans = (x, z) -> Math.abs(x) <= 13 && Math.abs(z) <= 19;
        b.departs = (w, ox, oz, equipe, equipes, rang, combien) -> equipes == 2 ? b.depart(w, ox, oz, equipe, rang, combien) : enLigne(w, ox, oz, equipe * combien + rang, equipes * combien, 12);
        Carte e = carte("falaise", "Falaise Rouge", Type.PERLES, Decors::perles);
        e.departZ = 14; e.parRang = 9; e.cercleX = e.cercleZ = 14; e.zoneX = e.zoneZ = 28; e.borneX = 88; e.borneZ = 88; e.yMort = SOL - 12; e.yMax = SOL + 8;
        e.dedans = (x, z) -> Math.abs(x) <= 27 && Math.abs(z) <= 27;
        // Hikabrain, aux mesures de Funcraft : 39 blocs entre les lits à deux, 47 à quatre ; pont à 64, rien au-delà
        // de 69, mort à 52. On pose jusque contre les murs, à quatre aussi : Funcraft l'y refusait, nouss non.
        for (String[] c : new String[][] { { "detroit", "Le Détroit Noir", "21" }, { "fort", "Fort Obsidienne", "25" } }) {
            int lit = Integer.parseInt(c[2]);
            Carte k = carte(c[0], c[1], Type.HIKA, ch -> Decors.hika(ch, c[0], lit));
            k.litZ = lit; k.departZ = lit - 1; k.departY = SOL + 6; k.ecart = 1; k.parRang = 3; k.places = 9; k.grande = lit > 21;
            k.zoneX = 8; k.zoneZ = lit + 2; k.borneX = 80; k.borneZ = 62; k.yMort = SOL - 12; k.yMin = SOL - 11; k.yMax = SOL + 5;
            k.dedans = (x, z) -> Math.abs(x - .5) <= 5.5 && Math.abs(z - .5) <= lit + .5;
        }
        Carte w = carte("kraken", "Baie du Kraken", Type.BEDWARS, BaieKraken::construire);
        w.departZ = BaieKraken.DEPART; w.cercleX = w.cercleZ = BaieKraken.DEPART; w.zoneX = w.zoneZ = 64; w.borneX = w.borneZ = 112; w.yMort = SOL - 18; w.yMin = SOL - 12; w.yMax = SOL + 18; w.grande = true; w.vue = 30; w.departs = Bedwars::apparition;
        w.dedans = (x, z) -> Math.abs(x) <= 62 && Math.abs(z) <= 62;
        Carte t = carte("maelstrom", "Le Maelström", Type.ETAGES, Decors::maelstrom);
        t.departY = Etages.sol(Etages.ETAGES - 1) + 1; t.departZ = 12; t.cercleX = t.cercleZ = Etages.RAYON * .7; t.zoneX = t.zoneZ = Etages.RAYON + 2; t.borneX = 86; t.borneZ = 78;
        t.yMort = SOL - 6; t.yMax = Etages.sol(Etages.ETAGES); t.vue = t.yMax - SOL + 4;
        Carte n = carte("naufrage", "Le Naufrage", Type.SKYWARS, Naufrage::construire);
        n.zoneX = n.zoneZ = 47; n.borneX = 104; n.borneZ = 94; n.yMort = SOL - 24; n.yMin = SOL - 16; n.yMax = SOL + 30; n.vue = 26;
        n.dedans = (x, z) -> Math.abs(x) <= 46.5 && Math.abs(z) <= 46.5;
        Carte h = carte("manoir", "Le Manoir", Type.MANOIR, Manoir::construire);
        h.zoneX = Manoir.JX + 1; h.zoneZ = Manoir.JZ + 1; h.borneX = h.borneZ = 66; h.yMort = Manoir.CAVE - 6; h.yMax = Manoir.TOIT + 12; h.vue = 9; h.grande = true; h.cachette = Manoir.CACHETTE;
        // Trois petites, pour jouer à quelques-uns sans se perdre ; le manoir ne sort qu'à neuf (Pvp.chercher).
        h.exemplaires = 1;
        cachette("galion", "Le Galion Fantôme", Galion.CACHETTE, Galion::construire).vue = 11;
        cachette("rio", "Rio Perdu", Rio.CACHETTE, Rio::construire);
        cachette("bibliotheque", "La Grande Bibliothèque", Bibliotheque.CACHETTE, Bibliotheque::construire).vue = 14;
        Carte d = carte("thermes", "Les Thermes du Large", Type.BASSIN, DecorsBassin::construire);
        d.zoneX = d.zoneZ = 6; d.borneX = 88; d.borneZ = 80; d.yMort = SOL - 8; d.yMax = DeACoudre.planche(DeACoudre.ETAGES - 1) + 4; d.vue = 14;
        Carte p = carte("poudriere", "La Poudrière", Type.TAG, Poudriere::construire);
        p.cercleX = p.cercleZ = 5.5; p.departZ = 5.5; p.zoneX = p.zoneZ = 34; p.borneX = p.borneZ = 78; p.yMort = SOL - 3; p.yMax = SOL + 14; p.vue = 26;
        // Dropper : les neuf puits sur la même carte, chaque partie en tire cinq.
        Carte g = carte("gouffres", "Les Neuf Gouffres", Type.DROPPER, Puits::construire);
        g.exemplaires = 1; g.zoneX = g.zoneZ = 1; g.borneX = g.borneZ = Puits.ECART + 30; g.yMort = g.yVue = 2; g.yMax = 250; g.vue = 100; g.grande = true; g.fin = true;
        Carte x = carte("bal", "Le Bal des Corsaires", Type.BAL, DecorsBal::construire);
        x.cercleX = x.cercleZ = 9; x.zoneX = x.zoneZ = 41; x.borneX = 92; x.borneZ = 92; x.yMort = SOL - 9; x.yMax = SOL + 16; x.vue = 15;
        x.dedans = (dx, dz) -> Math.max(Math.abs(dx - .5), Math.abs(dz - .5)) < PixelParty.GALERIE;   // une perle ne mène pas sur la galerie
        // Deathrun : la carte garde son parcours, que lisent la construction et la partie.
        deathrun("idole", "Temple de l’Idole", Idole.piste(), Idole::construire);
        deathrun("cimes", "Les Cimes Gelées", Cimes.piste(), Cimes::construire);
        par("cimes").zoneZ = 72;   // les boules de neige partent de haut
        deathrun("horloge", "La Tour de l’Horloge", Horloge.piste(), Horloge::construire);
        par("horloge").yMax = 175;
    }

    static Carte cachette(String id, String nom, Cachette l, Consumer<Chantier> c) {
        Carte k = carte(id, nom, Type.MANOIR, c);
        k.cachette = l; k.exemplaires = 1; k.zoneX = k.zoneZ = 30; k.borneX = k.borneZ = 56; k.yMort = SOL - 14; k.yMax = SOL + 20;
        return k;
    }

    static void deathrun(String id, String nom, Piste p, java.util.function.BiConsumer<Chantier, Piste> construire) {
        Carte k = carte(id, nom, Type.DEATHRUN, c -> construire.accept(c, p));
        k.piste = p; k.exemplaires = 1; k.zoneX = k.zoneZ = 90; k.borneZ = 94; k.borneX = Acte.ECART + 94; k.yMort = 40; k.yMax = 130; k.vue = 50; k.grande = true;
    }

    // À plus de deux camps sur un pont : répartis d'un bout à l'autre, tournés vers le milieu.
    static Location enLigne(World w, int ox, int oz, int n, int total, double bout) {
        double z = -bout + 2 * bout * n / (total - 1);
        return new Location(w, ox + .5, SOL + 1, oz + z + .5, z > 0 ? 180 : 0, 0);
    }

    static Carte carte(String id, String nom, Type t, Consumer<Chantier> c) { Carte k = new Carte(id, nom, t, c); TOUTES.add(k); return k; }

    static void arene(String id, String nom, Type t, Consumer<Chantier> c) {
        Carte k = carte(id, nom, t, c);
        k.departZ = 38; k.ecart = 2.5; k.cercleX = 34; k.cercleZ = 46; k.zoneX = AX + 4; k.zoneZ = AZ + 4; k.borneX = AX + 48; k.borneZ = AZ + 62;
        k.yMort = SOL - 12; k.yMin = SOL - 5; k.yMax = SOL + 16; k.grande = true;
        k.dedans = (x, z) -> Decors.forme(x, z) < 1.0;
    }

    static Carte par(String id) { for (Carte c : TOUTES) if (c.id.equals(id)) return c; return null; }

    // Lits et leur protection : du jeu, pas du décor. Tête au fond, deux couches (planches, laine).
    static void lit(Chantier c, int camp, int litZ, boolean protege) {
        int s = camp == 0 ? -1 : 1, y = SOL + 1, laine = camp == 0 ? 14 : 11;
        if (protege) for (int x = -2; x <= 2; x++) for (int h = 0; h <= 2; h++) for (int z = litZ - 3; z <= litZ + 2; z++) {
            int d = Math.abs(x) + h + (z > litZ ? z - litZ : z < litZ - 1 ? litZ - 1 - z : 0);
            if (d == 1) c.bloc(x, y + h, s * z, Material.WOOD, 1); else if (d == 2) c.bloc(x, y + h, s * z, Material.WOOL, laine);
        }
        int sens = camp == 0 ? 2 : 0;
        c.bloc(0, y, s * litZ, B.de(Material.BED_BLOCK, sens | 8));
        c.bloc(0, y, s * (litZ - 1), B.de(Material.BED_BLOCK, sens));
    }
}
