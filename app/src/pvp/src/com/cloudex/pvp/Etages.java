package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ThreadLocalRandom;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Player;
import org.bukkit.util.Vector;

// Sol Fragile : de grandes plateformes l'une sur l'autre. Un bloc change de couleur dès qu'on y marche, puis tant
// qu'on y reste ; rouge, il cède sous le premier qui y marche, qui tombe à l'étage du dessous. Le dernier debout gagne.
// Une couleur à la fois, et chacune reste au moins DELAI, du début à la fin : pour presser la partie, ne pas
// accélérer l'usure (jaune et rouge se suivaient sans qu'on voie l'orange).
final class Etages extends Jeu {
    // Les réglages du mode. Durées en millisecondes, pas en tics : après une saccade, le serveur en rattrape plusieurs d'un coup.
    static final int RAYON = 20, ETAGES = 4, HAUTEUR = 6;   // plateformes, et blocs de l'une à l'autre
    static final int[] COULEURS = { 4, 1, 14 };             // jaune, orange, rouge
    static final int DELAI = 590;                           // d'une couleur à la suivante, et du rouge au trou
    static final int SEUL = 60000, ECART = 8000;            // ensuite, un bloc entamé rougit seul, d'une couleur par écart (tiré autour, pour qu'ils ne changent pas tous d'un coup) : sans ça, à trois, plus de six minutes

    private static final class Usure { final Block bloc; int teinte = -1, depuis, seul; Usure(Block b) { bloc = b; } }

    private final Map<Long, Usure> usures = new HashMap<>();
    private final Map<UUID, Location> avant = new HashMap<>();
    private long debut;
    private int temps;                                      // depuis le début de la manche

    Etages(Combat c) { super(c); }

    static int sol(int etage) { return Chantier.SOL + etage * HAUTEUR; }

    @Override void commencer() { usures.clear(); avant.clear(); debut = System.nanoTime(); temps = 0; }

    @Override
    void tic() {
        temps = (int) ((System.nanoTime() - debut) / 1000000);
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (j == null || c.actif(j) == null) continue;
            Location l = j.getLocation(), a = avant.put(m.id, l);
            Block b = appui(l);
            if (b == null) continue;
            Usure u = usures.computeIfAbsent(Regles.cle(b), k -> new Usure(b));
            if (u.teinte >= 0 && temps - u.depuis < DELAI) continue;
            if (u.teinte == COULEURS.length - 1) { ceder(j, l, a == null ? new Vector() : l.toVector().subtract(a.toVector())); continue; }
            user(u);
            if (u.teinte == COULEURS.length - 1) c.terrain.monde.playSound(l, Sound.DIG_STONE, .6f, .6f);
        }
        if (temps > SEUL) for (Usure u : usures.values())
            if (u.teinte < COULEURS.length - 1 && temps >= u.seul && u.bloc.getType() != Material.AIR) user(u);
    }

    private void user(Usure u) {
        u.teinte++; u.depuis = temps;
        u.seul = Math.max(temps, SEUL) + ECART / 2 + ThreadLocalRandom.current().nextInt(ECART);
        u.bloc.setTypeIdAndData(Material.WOOL.getId(), (byte) COULEURS[u.teinte], false);
    }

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
        avant.remove(j.getUniqueId());
    }

    @Override
    List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add("§7Restants §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
        Player j = m == null ? null : m.joueur();
        if (j != null && m.vivant) l.add("§7Étage §f" + Math.max(1, Math.min(ETAGES, (int) Math.floor((j.getLocation().getY() - Chantier.SOL) / HAUTEUR) + 1)) + "§7/" + ETAGES);
        l.add(temps < SEUL ? "§7Sol stable §f" + (SEUL - temps + 999) / 1000 + " s" : "§cLe sol s'use seul");
        if (c.points > 1 && m != null) l.add("§7Manches §f" + m.equipe.points + "§7/" + c.points);
        return l;
    }
}
