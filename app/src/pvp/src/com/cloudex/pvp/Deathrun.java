package com.cloudex.pvp;

import com.cloudex.pvp.Chantier.B;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Effect;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;
import org.bukkit.event.block.Action;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.util.Vector;

// Deathrun, d'après celui de The Hive (étapes en portails, plume pour bondir), mais sans personne pour déclencher les
// pièges : ils partent tout seuls, au même moment pour tous. Tout le monde court ; un mort repart de sa dernière étape.
// Qui arrive vole en fantôme jusqu'à ce que tous soient arrivés ou partis, puis vient le podium.
final class Deathrun extends Jeu {
    static final int REPOS = 40;                    // tics entre la dernière arrivée et le podium
    static final int CEDE = 9, REVIENT = 70;        // tics : une dalle tient sous les pas, puis manque
    static final int BOND = 15 * 20;                // tics entre deux bonds
    static final double SOUFFLE = 2.6;              // rayon d'une mine
    static final int PRES = 60;                     // au-delà, un piège que personne ne voit ne bouge pas

    static final class Coureur {
        int etape; double avance;                   // étape en cours, distance faite depuis son portail
        long arrive = -1;                           // temps de course, en ms
        int bond, message;                          // tics de la course : prochain bond, fin du mot affiché
        String mot;
        ItemStack tete;                             // pour le podium, s'il est parti
    }

    final Piste p;
    final Map<UUID, Coureur> coureurs = new HashMap<>();
    private final Piege.Image[] images;
    private final Map<Long, B> dessous = new HashMap<>();   // la carte sous les blocs des pièges
    private final Map<Long, Integer> pris = new HashMap<>();   // combien de pièges occupent un bloc
    private final int[] cedees;                             // tic où chaque dalle cède, puis revient (négatif) ; 0 : intacte
    private final Map<Long, Integer> sautees = new HashMap<>();   // mines à remettre
    private final Monde.Pinceau pinceau;
    private final List<Combat.Equipe> arrives = new ArrayList<>();
    int t;                                          // tics depuis le départ
    private long depart;
    private int fin = -1;                           // tic où l'on passe au podium
    private final Fantomes fantomes = new Fantomes();
    private Podium podium;

    Deathrun(Combat c) {
        super(c);
        p = c.terrain.carte.piste;
        images = new Piege.Image[p.pieges.size()];
        cedees = new int[p.dalles.size()];
        pinceau = new Monde.Pinceau(c.terrain.monde);
        for (Combat.Combattant m : c.combattants.values()) { Coureur k = new Coureur(); coureurs.put(m.id, k); if (m.joueur() != null) k.tete = Menus.tete(m.joueur()); }
        for (int i = 0; i < images.length; i++) montrer(i, p.pieges.get(i).en(0), false);
    }

    Coureur de(Combat.Combattant m) { return coureurs.get(m.id); }

    // ---------- blocs ----------

    // Sans physique ni lumière à recalculer : les joueurs refont la lumière chez eux.
    @SuppressWarnings("deprecation")
    private void poser(long k, B b) {
        int x = c.terrain.ox + Piege.x(k), y = Piege.y(k), z = c.terrain.oz + Piege.z(k);
        pinceau.poser(x, y, z, b.id(), b.data());
        pinceau.w.notify(new net.minecraft.server.v1_8_R3.BlockPosition(x, y, z));
    }

    @SuppressWarnings("deprecation")
    private B ici(long k) { org.bukkit.block.Block b = c.terrain.monde.getBlockAt(c.terrain.ox + Piege.x(k), Piege.y(k), c.terrain.oz + Piege.z(k)); return new B(b.getTypeId(), b.getData()); }

    private void montrer(int n, Piege.Image i, boolean effets) {
        Piege.Image avant = images[n];
        if (i == avant) return;
        images[n] = i;
        if (avant != null) for (long k : avant.blocs.keySet()) if (!i.blocs.containsKey(k)) {
            boolean seul = pris.merge(k, -1, Integer::sum) <= 0;
            if (seul) pris.remove(k);
            poser(k, seul ? dessous.get(k) : autre(k));
        }
        for (Map.Entry<Long, B> e : i.blocs.entrySet()) {
            if (avant != null && e.getValue().equals(avant.blocs.get(e.getKey()))) continue;
            if (avant == null || !avant.blocs.containsKey(e.getKey())) pris.merge(e.getKey(), 1, Integer::sum);
            dessous.computeIfAbsent(e.getKey(), this::ici);
            poser(e.getKey(), e.getValue());
        }
        if (effets) for (Piege.Effet x : i.effets) x.jouer(c.terrain.monde, c.terrain.ox, c.terrain.oz);
    }

    // Le bloc d'un piège qui en croisait un autre : il reste visible quand l'autre s'en va.
    private B autre(long k) { for (Piege.Image i : images) if (i != null && i.blocs.containsKey(k)) return i.blocs.get(k); return dessous.get(k); }

    // ---------- course ----------

    @Override
    void commencer() {
        depart = System.nanoTime();
        for (long k : p.porte) poser(k, Chantier.AIR);
        for (Player j : c.presents()) Texte.son(j, Sound.GLASS, 1, .8f);
    }

    // Le terrain ne remet à neuf que l'île du départ (Carte.zoneX) : les autres se rangent ici.
    @Override void fermer() { fantomes.fermer(); if (podium != null) podium.fermer(); for (Map.Entry<Long, B> e : dessous.entrySet()) poser(e.getKey(), e.getValue()); }

    @Override Location depart(Combat.Combattant m) {
        int e = de(m).etape;
        if (e > 0) return p.lieu(c.terrain.monde, c.terrain.ox, c.terrain.oz, e, 0, 0);
        int n = m.equipe.n, rangee = 5;
        return p.lieu(c.terrain.monde, c.terrain.ox, c.terrain.oz, 0, n % rangee - Math.min(rangee, c.equipes.size() - n / rangee * rangee) / 2, -(n / rangee) * 1.4);
    }

    @Override boolean revient(Combat.Combattant m) { return true; }

    @Override
    void equiper(Combat.Combattant m, Player j) {
        j.getInventory().setItem(0, Texte.nomme(new ItemStack(Material.FEATHER), "§b§lBond", "§7Clic droit : un grand saut en avant"));
        j.getInventory().setItem(8, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) 1), "§c§lDernière étape", "§7Clic droit : repartir de l'étape"));
        j.setLevel(de(m).etape);
    }

    @Override
    void tic() {
        t++;
        List<Location> vus = new ArrayList<>();
        for (Player j : c.presents()) vus.add(j.getLocation());
        for (int i = 0; i < images.length; i++) {
            Piege q = p.pieges.get(i);
            double x = c.terrain.ox + q.r.x + q.r.vx * 20, z = c.terrain.oz + q.r.z + q.r.vz * 20;
            boolean pres = false;
            for (Location l : vus) if (Math.abs(l.getX() - x) < PRES && Math.abs(l.getZ() - z) < PRES) { pres = true; break; }
            if (pres) montrer(i, q.en(t), true);
        }
        dalles();
        for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && c.actif(j) != null) courir(m, de(m), j); }
        voler();
        if (fin < 0 && fantomes() && c.combattants.values().stream().noneMatch(m -> m.present && m.vivant)) fin = t + REPOS;
        if (fin >= 0 && t >= fin) c.finir(arrives.get(0));
    }

    // Ceux qui sont arrivés, vus par ceux qui courent encore.
    private void voler() {
        if (!fantomes()) return;
        for (Combat.Combattant f : c.combattants.values()) {
            Player j = f.present && de(f).arrive >= 0 ? f.joueur() : null;
            if (j == null) continue;
            if (t % 20 == 0 && fin < 0) Texte.barre(j, "§7Vole où tu veux §8· §f/spawn §7pour quitter");
            if (t % 2 == 0) for (Combat.Combattant m : c.combattants.values()) { Player o = m.present && m.vivant ? m.joueur() : null; if (o != null) fantomes.suivre(o, j); }
        }
    }

    private void courir(Combat.Combattant m, Coureur k, Player j) {
        Location l = j.getLocation();
        double x = c.terrain.x(l), y = l.getY(), z = c.terrain.z(l);
        Piste.Etape e = p.etapes.get(k.etape);
        if (e.dehors(x, y, z)) { mourir(m, k, j, e.ecarte(x, z) ? "Hors du chemin" : "Dans le vide"); return; }
        Material pieds = l.getBlock().getType();
        boolean piege = dessous.containsKey(Piege.cle((int) Math.floor(x), (int) Math.floor(y), (int) Math.floor(z)));   // l'eau et la lave d'un piège : jugées plus bas, avec le retard
        if (!piege && (pieds == Material.STATIONARY_WATER || pieds == Material.WATER)) { mourir(m, k, j, "L'eau est empoisonnée"); return; }
        if (!piege && (pieds == Material.STATIONARY_LAVA || pieds == Material.LAVA) && y - Math.floor(y) < .85) { mourir(m, k, j, "Dans la lave"); return; }
        // Il voit les pièges avec un aller de retard et sa position en met un autre à venir : il est jugé sur
        // ce qu'il avait à l'écran.
        int retard = 1 + Math.min(8, (Affichage.ping(j) + 25) / 50);
        for (Piege q : p.pieges) if (q.en(t - retard).tue(x, y, z)) { mourir(m, k, j, q.nom); return; }
        if (marcher(j, x, y, z)) return;
        if (p.arches.get(k.etape).passe(x, y, z)) { if (k.etape + 1 == p.arches.size()) { arriver(m, k, j); return; } etape(m, k, j); }
        k.avance = p.etapes.get(k.etape).avance(x, y, z);
        j.setExp(k.bond <= t ? 1 : 1 - (k.bond - t) / (float) BOND);
        if (t % 2 == 0) Texte.barre(j, k.message > t ? k.mot : "§f" + Parkour.temps(temps()) + " §8· §7étape §f" + (k.etape + 1) + "§7/" + p.etapes.size() + (k.bond <= t ? " §8· §bbond prêt" : ""));
    }

    private long temps() { return (System.nanoTime() - depart) / 1_000_000; }

    // Ce qu'il a sous les pieds : une dalle qui va céder, ou une mine. Vrai s'il en est mort.
    private boolean marcher(Player j, double x, double y, double z) {
        boolean sol = y - Math.floor(y) < .1;
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) {
            int bx = (int) Math.floor(x + a * .3), bz = (int) Math.floor(z + b * .3), by = (int) Math.floor(y + .01);
            Integer d = sol ? p.dalle.get(Piege.cle(bx, by - 1, bz)) : null;
            if (d != null && cedees[d] == 0) { cedees[d] = t + CEDE; for (long k : p.dalles.get(d)) c.terrain.monde.playEffect(lieu(k), Effect.STEP_SOUND, ici(k).id()); }
            long k = Piege.cle((int) Math.floor(x + a * .2), by, (int) Math.floor(z + b * .2));
            if (y - by < .25 && p.mines.contains(k) && !sautees.containsKey(k)) { sauter(k); return true; }
        }
        return false;
    }

    private Location lieu(long k) { return new Location(c.terrain.monde, c.terrain.ox + Piege.x(k), Piege.y(k), c.terrain.oz + Piege.z(k)); }

    private void dalles() {
        for (int i = 0; i < cedees.length; i++) {
            if (cedees[i] > 0 && t >= cedees[i]) {
                for (long k : p.dalles.get(i)) { dessous.computeIfAbsent(k, this::ici); poser(k, Chantier.AIR); }
                c.terrain.monde.playSound(lieu(p.dalles.get(i)[0]), Sound.DIG_STONE, 1, .6f);
                cedees[i] = -(t + REVIENT);
            } else if (cedees[i] < 0 && t >= -cedees[i]) { for (long k : p.dalles.get(i)) poser(k, dessous.get(k)); cedees[i] = 0; }
        }
        sautees.entrySet().removeIf(e -> { if (t < e.getValue()) return false; poser(e.getKey(), dessous.get(e.getKey())); return true; });
    }

    private void sauter(long k) {
        dessous.computeIfAbsent(k, this::ici);
        poser(k, Chantier.AIR);
        sautees.put(k, t + REVIENT);
        Location l = lieu(k).add(.5, .3, .5);
        l.getWorld().playSound(l, Sound.EXPLODE, 1.5f, 1.1f);
        l.getWorld().spigot().playEffect(l, Effect.EXPLOSION_LARGE, 0, 0, .8f, .5f, .8f, 0, 6, 64);
        for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && c.actif(j) != null && j.getLocation().distance(l) < SOUFFLE) mourir(m, de(m), j, "Une mine"); }
    }

    // ---------- morts, étapes, arrivée ----------

    void mourir(Combat.Combattant m, Coureur k, Player j, String quoi) {
        m.morts++;
        Location l = j.getLocation();
        l.getWorld().playSound(l, Sound.HURT_FLESH, 1, .8f);
        l.getWorld().spigot().playEffect(l.add(0, 1, 0), Effect.LARGE_SMOKE, 0, 0, .3f, .5f, .3f, .02f, 16, 40);
        placer(m, k, j);
        k.mot = "§c" + quoi; k.message = t + 40;
    }

    // Pas Combat.placer : vider puis rendre l'inventaire à chaque mort ferait clignoter la main.
    private void placer(Combat.Combattant m, Coureur k, Player j) {
        j.setFireTicks(0); j.setFallDistance(0); j.setVelocity(new Vector());
        j.teleport(depart(m));
        Texte.son(j, Sound.ENDERMAN_TELEPORT, .5f, 1.4f);
        k.avance = 0;
    }

    private void etape(Combat.Combattant m, Coureur k, Player j) {
        boolean loin = p.loin(k.etape);
        k.etape++;
        k.avance = 0;
        if (loin) { Location l = depart(m); j.teleport(l); Texte.son(j, Sound.PORTAL_TRAVEL, .3f, 1.6f); }
        j.setLevel(k.etape);
        Texte.son(j, Sound.ORB_PICKUP, 1, 1.2f);
        Texte.titre(j, "", "§aÉtape " + (k.etape + 1) + " §7sur " + p.etapes.size() + " §8· §f" + Parkour.temps(temps()), 0, 25, 10);
    }

    private void arriver(Combat.Combattant m, Coureur k, Player j) {
        k.arrive = temps();
        arrives.add(m.equipe);
        m.equipe.rang = arrives.size();
        boolean premier = arrives.size() == 1;
        Location l = j.getLocation();
        l.getWorld().playSound(l, Sound.FIREWORK_LARGE_BLAST, 2, 1);
        l.getWorld().spigot().playEffect(l.add(0, 1.5, 0), Effect.FIREWORKS_SPARK, 0, 0, .5f, .8f, .5f, .15f, 60, 64);
        c.annoncer(m.equipe.couleur + m.nom + " §7est arrivé " + (premier ? "§6premier" : "§f" + arrives.size() + "e") + " §7en §f" + Parkour.temps(k.arrive) + " §8· §7" + m.morts + " mort" + Texte.s(m.morts));
        m.tenu = k.arrive / 1000;
        c.garder(m, j);
        m.vivant = false;
        boolean reste = c.combattants.values().stream().anyMatch(x -> x.present && x.vivant);
        c.fantome(j, false);
        fantomes.devenir(j, c.presents());
        if (reste) Texte.ligne(j, Texte.PREFIXE + "§7Tu peux voler et regarder les autres finir. ", Texte.bouton("§c[Quitter]", "/spawn", "§7Revenir au lobby"));
        Texte.titre(j, (premier ? "§6§l1er" : "§f§l" + arrives.size() + "e"), "§7en §f" + Parkour.temps(k.arrive), 0, 50, 10);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.2f);
    }

    private List<Combat.Combattant> tries() {
        List<Combat.Combattant> l = new ArrayList<>(c.combattants.values());
        l.sort((a, b) -> {
            Coureur x = de(a), y = de(b);
            if (x.arrive >= 0 || y.arrive >= 0) return Long.compare(x.arrive < 0 ? Long.MAX_VALUE : x.arrive, y.arrive < 0 ? Long.MAX_VALUE : y.arrive);
            if (a.present != b.present) return a.present ? -1 : 1;
            return x.etape != y.etape ? y.etape - x.etape : Double.compare(y.avance, x.avance);
        });
        return l;
    }

    // Le premier arrivé, même si c'est un autre qui reste seul en course.
    @Override Combat.Equipe gagnante(Combat.Equipe e) { return arrives.isEmpty() ? e : arrives.get(0); }

    // Un arrivé peut s'en aller sans couper la course des autres : tic() la finit.
    @Override boolean partir(Combat.Combattant m, Player j) { fantomes.cacher(j); fantomes.partir(m.id); return fantomes(); }

    // Quelqu'un s'en va : les autres courent encore.
    @Override void parti(Combat.Combattant m) { if (arrives.isEmpty()) super.parti(m); }

    // Personne n'est arrivé à temps : pas de gagnant.
    @Override void tempsEcoule() { c.finir(arrives.isEmpty() ? null : arrives.get(0)); }

    // « tenu » est ici le temps d'arrivée : parti ou encore en course, on n'en a pas.
    @Override void finir() { int n = 0; for (Combat.Combattant m : tries()) { n++; if (de(m).arrive < 0) { m.equipe.rang = n; m.tenu = -1; } } }

    @Override
    void fini() {
        fantomes.fermer();
        if (arrives.isEmpty() || c.presents().isEmpty()) return;
        List<Podium.Place> l = new ArrayList<>();
        for (Combat.Combattant m : tries()) if (de(m).arrive >= 0) l.add(new Podium.Place(m, Parkour.temps(de(m).arrive), de(m).tete));
        podium = new Podium(c, p.podium, p.scene, l);
        c.reste = podium.duree();
    }

    @Override void fete() { if (podium != null) podium.tic(); }

    // Un fantôme et celui qui le voit sont de la même équipe, sinon son jeu le garde invisible.
    @Override boolean fantomes() { return !arrives.isEmpty(); }
    @Override org.bukkit.ChatColor couleur(Combat.Combattant m) { return de(m).arrive >= 0 && c.etat != Combat.Etat.FINI ? org.bukkit.ChatColor.GRAY : null; }

    @Override String place(Combat.Combattant m) { Coureur k = de(m); return m.equipe.rang == 0 ? null : "Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + " §8· " + (k.arrive >= 0 ? "§f" + Parkour.temps(k.arrive) : "§7étape §f" + (k.etape + 1) + "§7/" + p.etapes.size()) + " §8· §f" + m.morts + " §7mort" + Texte.s(m.morts); }

    // ---------- objets, tableau ----------

    @Override
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        if (e.getAction() != Action.RIGHT_CLICK_AIR && e.getAction() != Action.RIGHT_CLICK_BLOCK || e.getItem() == null) return false;
        e.setCancelled(true);
        Player j = e.getPlayer();
        Coureur k = de(m);
        if (e.getItem().getType() == Material.INK_SACK) { placer(m, k, j); return true; }
        if (e.getItem().getType() != Material.FEATHER || k.bond > t) return true;
        k.bond = t + BOND;
        Vector v = j.getLocation().getDirection().setY(0);
        if (v.lengthSquared() < 1e-4) return true;
        j.setVelocity(v.normalize().multiply(.95).setY(.5));
        j.getWorld().playSound(j.getLocation(), Sound.ENDERDRAGON_WINGS, .7f, 1.4f);
        return true;
    }

    // Tout le monde, dans l'ordre de la course, avec l'étape où il en est.
    @Override
    List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        List<Combat.Combattant> tri = tries();
        int n = 0;
        for (Combat.Combattant x : tri) l.add((x == m ? "§a" : "§f") + ++n + " " + (x.present ? "" : "§8") + (x.nom.length() > 12 ? x.nom.substring(0, 12) : x.nom) + " " + (de(x).arrive >= 0 ? "§6" + Parkour.temps(de(x).arrive).split(",")[0] : "§e" + (de(x).etape + 1) + "§7/" + p.etapes.size()));
        if (m != null && tri.size() < 9) l.add("§7Morts §f" + m.morts);
        return l;
    }

    // Et au-dessus de chaque coureur : « 12 /34 ».
    @Override String sousNom() { return "§7/" + p.etapes.size(); }
    @Override int sousNom(Combat.Combattant m) { return m == null ? 0 : de(m).etape + 1; }
}
