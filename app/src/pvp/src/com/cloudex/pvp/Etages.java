package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;
import org.bukkit.util.Vector;

// Sol Fragile : de grandes plateformes l'une sur l'autre. Un bloc s'use tant qu'on est dessus et change de
// couleur ; rouge, il cède sous le premier qui y marche, qui tombe à l'étage du dessous. Le dernier debout gagne.
final class Etages extends Jeu {
    // Les réglages du mode. Usures et patience en tics (20 par seconde).
    static final int RAYON = 20, ETAGES = 4, HAUTEUR = 6;   // plateformes, et blocs de l'une à l'autre
    static final int[] USURE = { 10, 20, 30 };              // jaune, orange, rouge
    static final int[] COULEURS = { 4, 1, 14 };
    static final int PAS = 4;                               // usure d'un pas, en plus du temps passé
    static final int PATIENCE = 10;                         // resté sur un bloc devenu rouge : il cède quand même
    static final double DOUBLE = 45;                        // l'usure va deux fois plus vite au bout de tant de secondes, trois fois au bout du double…

    private static final class Pied { long bloc; int rouge; Location avant; }

    private final Map<Long, Double> usures = new HashMap<>();
    private final Map<UUID, Pied> pieds = new HashMap<>();

    Etages(Combat c) { super(c); }

    static int sol(int etage) { return Chantier.SOL + etage * HAUTEUR; }

    @Override void commencer() { usures.clear(); pieds.clear(); }

    double vitesse() { return 1 + c.dureeManche() / DOUBLE; }

    @Override
    void tic() {
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (j == null || c.actif(j) == null) continue;
            Location l = j.getLocation();
            Pied p = pieds.computeIfAbsent(m.id, k -> new Pied());
            Vector pas = p.avant == null ? new Vector() : l.toVector().subtract(p.avant.toVector());
            p.avant = l;
            Block b = appui(l);
            if (b == null) { p.bloc = 0; continue; }
            long k = Regles.cle(b);
            boolean arrive = k != p.bloc;
            double avant = usures.getOrDefault(k, 0.0), u = avant + (arrive ? PAS + 1 : 1) * vitesse();
            int rouge = USURE[USURE.length - 1];
            if (arrive) { p.bloc = k; p.rouge = 0; if (avant >= rouge) { ceder(j, l, pas); continue; } }
            usures.put(k, u);
            int teinte = teinte(u);
            if (teinte != teinte(avant)) {
                b.setTypeIdAndData(Material.WOOL.getId(), (byte) COULEURS[teinte], false);
                if (u >= rouge) c.terrain.monde.playSound(l, Sound.DIG_STONE, .6f, .6f);
            }
            if (u >= rouge && ++p.rouge > PATIENCE) ceder(j, l, pas);
        }
    }

    static int teinte(double u) { int t = -1; while (t + 1 < USURE.length && u >= USURE[t + 1]) t++; return t; }

    // Le bloc qui porte le joueur : sous son centre, sinon sous un de ses coins. null : il est en l'air. On ne
    // se fie pas à ce que dit son jeu (isOnGround), qu'un client modifié peut taire.
    private Block appui(Location l) {
        int y = (int) Math.floor(l.getY() - .01);
        if (l.getY() - (y + 1) > .02) return null;
        Block b = c.terrain.monde.getBlockAt(l.getBlockX(), y, l.getBlockZ());
        if (b.getType() != Material.AIR) return b;
        for (Block x : dessous(l, y, 0, 0)) if (x.getType() != Material.AIR) return x;
        return null;
    }

    private Set<Block> dessous(Location l, int y, double dx, double dz) {
        Set<Block> s = new LinkedHashSet<>();
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2)
            s.add(c.terrain.monde.getBlockAt((int) Math.floor(l.getX() + dx + a * .3), y, (int) Math.floor(l.getZ() + dz + b * .3)));
        return s;
    }

    // Tout ce qui le porte part, et là où sa course le mène le temps que son jeu l'apprenne : sinon un joueur
    // lancé passe par-dessus le trou. Tiré vers le bas pour la même raison.
    private void ceder(Player j, Location l, Vector pas) {
        int y = (int) Math.floor(l.getY() - .01);
        if (pas.lengthSquared() > 1) pas = new Vector();
        Set<Block> partent = new LinkedHashSet<>();
        for (double t = 0; t <= 3; t += 1) partent.addAll(dessous(l, y, pas.getX() * t, pas.getZ() * t));
        for (Block b : partent) if (b.getType() != Material.AIR) {
            b.getWorld().playEffect(b.getLocation(), Effect.STEP_SOUND, b.getTypeId() | b.getData() << 12);
            b.setTypeIdAndData(0, (byte) 0, false);
        }
        j.setVelocity(new Vector(0, -.5, 0));
        pieds.remove(j.getUniqueId());
    }

    @Override
    List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add("§7Restants §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
        Player j = m == null ? null : m.joueur();
        if (j != null && m.vivant) l.add("§7Étage §f" + Math.max(1, Math.min(ETAGES, (int) Math.floor((j.getLocation().getY() - Chantier.SOL) / HAUTEUR) + 1)) + "§7/" + ETAGES);
        l.add("§7Usure §f×" + Texte.dixieme(vitesse()));
        if (c.points > 1 && m != null) l.add("§7Manches §f" + m.equipe.points + "§7/" + c.points);
        return l;
    }
}
