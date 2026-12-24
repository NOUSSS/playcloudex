package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.entity.Cow;
import org.bukkit.entity.Egg;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Player;
import org.bukkit.entity.Villager;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;
import org.bukkit.util.Vector;

// Les bonus du Pixel Party : une balise apparaît parfois sur le sol, la frapper en donne un au hasard, bon ou mauvais.
// Les quatorze d'Hypixel, sans en ajouter ; les durées qu'il ne donne pas (pluie, taille des taches) sont estimées.
final class BonusPixel {
    static final double CHANCE = .5;      // d'une balise, à chaque manche dès la deuxième
    static final int EFFET = 30 * 20;     // tics de vitesse ou de saut
    static final int MECHE = 60;          // tics avant qu'une vache éclate
    static final int PLUIE = 80, GOUTTES = 3;
    static final double TACHE = 3.3;      // rayon de ce que repeint une vache ou un œuf
    static final int CAGES = 6, FOULE = 8;

    enum Bonus {
        PLUIE("§aPluie acide"), VACHE("§6Vache colorée"), TRAINEE("§dTraînée de couleur"), FOULE("§eFoule"), CITROUILLE("§6Citrouille maudite"), PERLE("§3Perle de l'Ender"), SAUT("§aSaut"), PLUME("§fPlume bondissante"),
        TAPIS("§bTapis volant"), FAIM("§cPlus de nourriture"), OEUF("§eŒuf de peinture"), CAGES("§fCages de verre"), AILLEURS("§5Téléportation"), VITESSE("§bVitesse");
        final String nom;
        Bonus(String nom) { this.nom = nom; }
    }

    private final PixelParty jeu;
    private final Combat c;
    private final Random r;
    private final Map<Combat.Combattant, List<Material>> objets = new HashMap<>();
    private final Map<Combat.Combattant, int[]> trainees = new HashMap<>();   // la dernière case peinte
    private final Set<Combat.Combattant> tapis = new HashSet<>(), entraves = new HashSet<>();   // jusqu'au sol suivant ; entraves : citrouille ou faim
    private final Set<Long> verre = new HashSet<>();        // cases tenues par un tapis volant
    private final Set<Block> poses = new HashSet<>();       // balise et cages, au-dessus du sol
    private final Map<Entity, Integer> vaches = new HashMap<>();
    private final List<Entity> foule = new ArrayList<>();
    private final Map<Egg, Location> oeufs = new HashMap<>();
    private int pluie;

    BonusPixel(PixelParty jeu) { this.jeu = jeu; c = jeu.c; r = c.pvp.hasard; }

    // ---------- la balise ----------

    void semer(int manche) {
        if (manche < 2 || r.nextDouble() >= CHANCE) return;
        int[] p = place(4);
        if (p == null) return;
        Block b = sur(p[0], 1, p[1]);
        b.setTypeIdAndData(Material.BEACON.getId(), (byte) 0, false);
        poses.add(b);
        c.son(Sound.ORB_PICKUP, .7f);
    }

    private Block sur(int x, int h, int z) { return c.terrain.monde.getBlockAt(c.terrain.ox + x, Chantier.SOL + h, c.terrain.oz + z); }

    // Une case du sol à cette distance au moins de tout joueur, et de ce qui est déjà posé.
    private int[] place(double loin) {
        for (int e = 0; e < 30; e++) {
            int x = r.nextInt(jeu.cote - 4) - jeu.demi + 2, z = r.nextInt(jeu.cote - 4) - jeu.demi + 2;
            Location l = sur(x, 1, z).getLocation().add(.5, 0, .5);
            if (c.combattants.values().stream().noneMatch(m -> m.joueur() != null && c.actif(m.joueur()) == m && m.joueur().getLocation().distance(l) < loin) && poses.stream().noneMatch(b -> b.getLocation().distance(l) < 4)) return new int[] { x, z };
        }
        return null;
    }

    void prendre(Combat.Combattant m, Player j, Block b) {
        if (jeu.etape == PixelParty.Etape.CHUTE || !poses.remove(b)) return;
        b.setTypeIdAndData(0, (byte) 0, false);
        Bonus q = Bonus.values()[r.nextInt(Bonus.values().length)];
        c.annoncer(Texte.PREFIXE + "§f" + m.nom + " §8· " + q.nom);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.4f);
        donner(q, m, j);
    }

    void donner(Bonus q, Combat.Combattant m, Player j) {
        switch (q) {
            case PLUIE -> pluie = PLUIE;
            case VACHE -> { Cow v = c.terrain.monde.spawn(j.getLocation().add(j.getLocation().getDirection().setY(0).multiply(1.5)), Cow.class); v.setCustomName("§6§lVache colorée"); v.setCustomNameVisible(true); vaches.put(v, c.pvp.tic + MECHE); }
            case TRAINEE -> trainees.put(m, new int[] { 99, 99 });
            case FOULE -> { for (int k = 0; k < FOULE; k++) { int[] p = place(2); if (p == null) continue; Villager v = c.terrain.monde.spawn(sur(p[0], 1, p[1]).getLocation().add(.5, 0, .5), Villager.class); v.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, 1200, 2)); foule.add(v); } }
            case CITROUILLE -> { j.getInventory().setHelmet(new ItemStack(Material.PUMPKIN)); entraves.add(m); }
            case FAIM -> { j.setFoodLevel(0); entraves.add(m); }
            case SAUT -> j.addPotionEffect(new PotionEffect(PotionEffectType.JUMP, EFFET, 1), true);
            case VITESSE -> j.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, EFFET, 1), true);
            case TAPIS -> { tapis.add(m); Texte.barre(j, "§bTapis volant : §ftu ne tomberas pas cette fois"); }
            case CAGES -> { for (int k = 0; k < CAGES; k++) cage(); }
            case AILLEURS -> { int[] p = place(3); if (p != null) { Location l = sur(p[0], 1, p[1]).getLocation().add(.5, 0, .5); l.setYaw(j.getLocation().getYaw()); l.setPitch(j.getLocation().getPitch()); j.teleport(l); c.terrain.monde.playSound(l, Sound.ENDERMAN_TELEPORT, 1, 1); } }
            case PERLE -> objet(m, j, Material.ENDER_PEARL);
            case PLUME -> objet(m, j, Material.FEATHER);
            case OEUF -> objet(m, j, Material.EGG);
        }
    }

    private void objet(Combat.Combattant m, Player j, Material t) { objets.computeIfAbsent(m, k -> new ArrayList<>()).add(0, t); jeu.habiller(m, j); }

    // Une boîte de trois sur trois, creuse.
    private void cage() {
        int[] p = place(3.5);
        if (p == null) return;
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int h = 1; h <= 3; h++) {
            if (x == 0 && z == 0 && h < 3) continue;
            Block b = sur(p[0] + x, h, p[1] + z);
            if (b.getType() != Material.AIR) continue;
            b.setTypeIdAndData(Material.GLASS.getId(), (byte) 0, false);
            poses.add(b);
        }
    }

    // ---------- objets en main ----------

    List<ItemStack> objets(Combat.Combattant m) {
        List<ItemStack> l = new ArrayList<>();
        for (Material t : objets.getOrDefault(m, List.of())) if (l.size() < 7) l.add(Texte.nomme(new ItemStack(t), t == Material.FEATHER ? Bonus.PLUME.nom : t == Material.EGG ? Bonus.OEUF.nom : Bonus.PERLE.nom, "§7Clic droit"));
        return l;
    }

    // Vrai : la plume, jouée ici. L'œuf et la perle partent comme dans le jeu.
    boolean clic(PlayerInteractEvent e, Combat.Combattant m, Player j) {
        Material t = e.getItem().getType();
        List<Material> l = objets.get(m);
        if (l == null || !l.contains(t)) return false;
        if (t == Material.ENDER_PEARL && m.perle > System.currentTimeMillis()) return false;
        l.remove(t);
        if (t != Material.FEATHER) {
            org.bukkit.Bukkit.getScheduler().runTask(c.pvp, () -> {
                if (c.actif(j) != m || c.etat != Combat.Etat.COURS) return;
                jeu.habiller(m, j);
                if (t == Material.EGG) for (Egg o : c.terrain.monde.getEntitiesByClass(Egg.class)) if (o.getShooter() == j) oeufs.putIfAbsent(o, o.getLocation());
            });
            return false;
        }
        e.setCancelled(true);
        Vector v = j.getLocation().getDirection().multiply(1.6);
        j.setVelocity(v.setY(Math.max(.45, Math.min(.9, v.getY()))));
        c.terrain.monde.playSound(j.getLocation(), Sound.BAT_TAKEOFF, 1, 1.2f);
        jeu.habiller(m, j);
        return true;
    }

    // ---------- à chaque tic ----------

    void tic(List<Combat.Combattant> vivants) {
        boolean chute = jeu.etape == PixelParty.Etape.CHUTE;
        for (Map.Entry<Egg, Location> o : List.copyOf(oeufs.entrySet())) {
            if (o.getKey().isValid()) { o.setValue(o.getKey().getLocation()); oeufs.put(o.getKey(), o.getKey().getLocation()); continue; }
            oeufs.remove(o.getKey());
            if (!chute) tache(o.getValue());
        }
        if (chute) { porter(vivants); return; }
        for (Block b : poses) if (b.getType() == Material.BEACON && c.pvp.tic % 4 == 0) c.terrain.monde.spigot().playEffect(b.getLocation().add(.5, 1.2, .5), Effect.FIREWORKS_SPARK, 0, 0, .3f, .4f, .3f, .02f, 3, 64);
        if (pluie > 0) {
            pluie--;
            for (int k = 0; k < GOUTTES; k++) {
                int x = r.nextInt(jeu.cote) - jeu.demi, z = r.nextInt(jeu.cote) - jeu.demi;
                Location l = sur(x, 1, z).getLocation().add(.5, 0, .5);
                for (int h = 0; h < 5; h++) c.terrain.monde.spigot().playEffect(l.clone().add(0, h * 1.2, 0), Effect.SLIME, 0, 0, .05f, .4f, .05f, 0, 2, 64);
                jeu.peindre(x, z, jeu.auHasard());
            }
            if (pluie % 8 == 0) c.son(Sound.FIZZ, 1.8f);
        }
        for (Map.Entry<Entity, Integer> v : List.copyOf(vaches.entrySet())) {
            if (v.getKey().isValid() && c.pvp.tic < v.getValue()) continue;
            vaches.remove(v.getKey());
            Location l = v.getKey().getLocation();
            v.getKey().remove();
            c.terrain.monde.spigot().playEffect(l.clone().add(0, .8, 0), Effect.EXPLOSION_LARGE, 0, 0, .5f, .5f, .5f, 0, 4, 64);
            c.terrain.monde.playSound(l, Sound.EXPLODE, 1, 1.4f);
            tache(l);
        }
        for (Map.Entry<Combat.Combattant, int[]> t : trainees.entrySet()) {
            Player j = t.getKey().joueur();
            if (j == null || c.actif(j) != t.getKey() || j.getLocation().getY() > Chantier.SOL + 1.1) continue;
            int x = j.getLocation().getBlockX() - c.terrain.ox, z = j.getLocation().getBlockZ() - c.terrain.oz;
            if (x == t.getValue()[0] && z == t.getValue()[1]) continue;
            t.setValue(new int[] { x, z });
            jeu.peindre(x, z, jeu.auHasard());
        }
    }

    // De la couleur annoncée, ou d'une autre si elle ne l'est pas encore.
    private void tache(Location l) {
        int x0 = l.getBlockX() - c.terrain.ox, z0 = l.getBlockZ() - c.terrain.oz, t = jeu.couleur == Motifs.VIDE ? jeu.auHasard() : jeu.couleur, n = (int) TACHE;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) if (x * x + z * z <= TACHE * TACHE) jeu.peindre(x0 + x, z0 + z, t);
        c.terrain.monde.playSound(l, Sound.SLIME_WALK2, 1, 1);
    }

    // Les tapis volants : du verre sous leurs pas, là où il n'y a plus de sol. Posé au tic même où il part, sinon on passe au travers.
    void porter(List<Combat.Combattant> vivants) {
        Set<Long> ici = new HashSet<>();
        for (Combat.Combattant m : vivants) {
            if (!tapis.contains(m)) continue;
            Location l = m.joueur().getLocation();
            if (l.getY() < Chantier.SOL + .5) continue;
            int x0 = l.getBlockX() - c.terrain.ox, z0 = l.getBlockZ() - c.terrain.oz;
            for (int x = x0 - 1; x <= x0 + 1; x++) for (int z = z0 - 1; z <= z0 + 1; z++) if (jeu.dansLeSol(x, z) && jeu.en(x, z) == Motifs.VIDE) ici.add((long) x << 32 | z & 0xffffffffL);
        }
        for (long k : verre) if (!ici.contains(k)) jeu.bloc((int) (k >> 32), Chantier.SOL, (int) k, Material.AIR, 0);
        for (long k : ici) if (!verre.contains(k)) jeu.bloc((int) (k >> 32), Chantier.SOL, (int) k, Material.STAINED_GLASS, 3);
        verre.clear(); verre.addAll(ici);
    }

    // ---------- fins ----------

    // Le sol tombe : plus rien au-dessus, on ne se sauve pas sur une cage.
    void degager() {
        for (Block b : poses) b.setTypeIdAndData(0, (byte) 0, false);
        poses.clear();
        for (Entity e : vaches.keySet()) e.remove();
        for (Entity e : foule) e.remove();
        vaches.clear(); foule.clear(); trainees.clear(); pluie = 0;
    }

    // Un nouveau sol, ou la fin : ce qui ne durait qu'une manche s'arrête.
    void vider() {
        degager();
        for (Combat.Combattant m : entraves) { Player j = m.joueur(); if (j != null && c.actif(j) == m) { j.getInventory().setHelmet(null); j.setFoodLevel(20); } }
        for (Egg e : oeufs.keySet()) e.remove();
        entraves.clear(); tapis.clear(); oeufs.clear();
        for (long k : verre) jeu.bloc((int) (k >> 32), Chantier.SOL, (int) k, Material.AIR, 0);
        verre.clear();
    }

    // Une nouvelle manche d'un défi : personne ne garde ce qu'il avait en main.
    void reprendre() { objets.clear(); }

    void rendrePerle(Combat.Combattant m, Player j) { objet(m, j, Material.ENDER_PEARL); }

    void oublier(Combat.Combattant m) { objets.remove(m); trainees.remove(m); tapis.remove(m); entraves.remove(m); }
}
