package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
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
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.util.Vector;

// Dropper, aux règles d'Hypixel : cinq puits à la suite, deux faciles, deux moyens, un difficile, où l'on tombe en
// évitant tout jusqu'à l'eau, puis au portail qu'elle cache. Le premier au bout des cinq gagne. Une chute mortelle
// ramène en haut du puits ; une petite chute ne fait que blesser.
final class Dropper extends Jeu {
    static final int[] TIRAGE = { 2, 2, 1 };        // puits de chaque niveau, dans l'ordre de Puits.Niveau
    static final long APRES_UN = 120_000, APRES_CINQ = 30_000;   // ms qui restent, au plus, après la première puis la cinquième arrivée
    static final int RATES = 15;                    // ratés dans un puits avant de pouvoir le passer (jamais le difficile)
    static final long ATTENTE = 120_000;            // ou ms passées dedans
    static final int REPOS = 40;                    // tics entre la dernière arrivée et la fin

    static final class Sauteur {
        int puits, rates;                           // où il en est ; ratés dans ce puits
        long entree;                                // temps de la partie à son entrée dans ce puits, ms
        long arrive = -1;                           // temps de la partie, ms
        boolean mort, passer;                       // il vient de s'écraser ; il a de quoi passer ce puits
        double haut = 1;                            // ce qui lui reste à tomber, de 1 à 0
    }

    final List<Puits> puits = new ArrayList<>();    // les cinq de cette partie
    private final Map<UUID, Sauteur> sauteurs = new HashMap<>();
    private final List<Combat.Equipe> arrives = new ArrayList<>();
    private long depart, fin;                       // nanosecondes ; temps de la partie où elle s'arrête, ms
    private int repos = -1;

    Dropper(Combat c) {
        super(c);
        for (Puits.Niveau n : Puits.Niveau.values()) {
            List<Puits> l = new ArrayList<>(Puits.TOUS.stream().filter(p -> p.niveau == n).toList());
            Collections.shuffle(l, c.pvp.hasard);
            l.sort(Comparator.comparingInt(p -> p.sorties));   // les moins joués d'abord : deux parties de suite ne se ressemblent pas
            puits.addAll(l.subList(0, TIRAGE[n.ordinal()]));
        }
        for (Puits p : puits) p.sorties++;
        for (UUID u : c.combattants.keySet()) sauteurs.put(u, new Sauteur());
        fin = c.mode.limite * 60_000L;
    }

    Sauteur de(Combat.Combattant m) { return sauteurs.get(m.id); }

    private long temps() { return depart == 0 ? 0 : (System.nanoTime() - depart) / 1_000_000; }

    @Override void commencer() { depart = System.nanoTime(); }

    @Override Location depart(Combat.Combattant m) { return puits.get(de(m).puits).depart(c.terrain, m.equipe.n); }

    @Override
    void equiper(Combat.Combattant m, Player j) {
        j.getInventory().setItem(8, Texte.nomme(Texte.objet(Material.INK_SACK, 1, 1), "§c§lRecommencer", "§7Clic droit : revenir en haut, compte un raté"));
    }

    // ---------- la chute ----------

    @Override
    void tic() {
        long t = temps();
        for (Combat.Combattant m : c.combattants.values()) { Player j = m.joueur(); if (j != null && c.actif(j) == m) tomber(m, de(m), j, t); }
        if (repos < 0 && c.combattants.values().stream().noneMatch(m -> m.present && m.vivant)) repos = REPOS;
        if (repos > 0) { repos--; return; }
        if (repos == 0 || t >= fin) tempsEcoule();
    }

    private void tomber(Combat.Combattant m, Sauteur k, Player j, long t) {
        Puits p = puits.get(k.puits);
        Location l = j.getLocation();
        if (k.mort || l.getBlock().getType() == Material.STATIONARY_LAVA) { rater(m, k, j); return; }
        if (p.portail(c.terrain, l)) { suivant(m, k, j, t); return; }
        k.haut = p.reste(l.getY());
        j.setExp((float) k.haut);
        if (!k.passer && p.niveau != Puits.Niveau.DIFFICILE && (k.rates >= RATES || t - k.entree >= ATTENTE)) {
            k.passer = true;
            j.getInventory().setItem(4, Texte.nomme(Texte.objet(Material.GOLD_INGOT), "§6§lPasser cette map", "§7Clic droit : aller à la suivante"));
            Texte.barre(j, "§6Tu peux passer cette map avec le lingot");
            Texte.son(j, Sound.ORB_PICKUP, 1, .8f);
        }
    }

    // Seule une chute blesse. Le retour en haut attend le tic : pas de téléportation au milieu du mouvement qui tue.
    @Override
    boolean degats(EntityDamageEvent e, Combat.Combattant m, Combat.Combattant auteur) {
        if (e.getCause() != EntityDamageEvent.DamageCause.FALL) { e.setCancelled(true); return true; }   // la lave : tomber() la voit
        Player j = (Player) e.getEntity();
        boolean eau = puits.get(de(m).puits).eau(c.terrain, j.getLocation());
        if (!eau && e.getFinalDamage() < j.getHealth()) return true;
        e.setCancelled(true);
        if (!eau) de(m).mort = true;
        return true;
    }

    private void rater(Combat.Combattant m, Sauteur k, Player j) {
        m.morts++; k.rates++;
        Location l = j.getLocation();
        l.getWorld().playSound(l, Sound.HURT_FLESH, 1, .8f);
        l.getWorld().spigot().playEffect(l.add(0, 1, 0), Effect.LARGE_SMOKE, 0, 0, .3f, .5f, .3f, .02f, 16, 40);
        enHaut(m, k, j);
        Texte.barre(j, "§c" + k.rates + " raté" + Texte.s(k.rates) + " §7sur cette map");
    }

    // Pas Combat.placer : vider puis rendre l'inventaire à chaque raté ferait clignoter la main.
    private void enHaut(Combat.Combattant m, Sauteur k, Player j) {
        k.mort = false; k.haut = 1;
        j.setFireTicks(0); j.setFallDistance(0); j.setVelocity(new Vector()); j.setHealth(j.getMaxHealth()); j.setExp(1);
        j.teleport(depart(m));
    }

    private void suivant(Combat.Combattant m, Sauteur k, Player j, long t) {
        if (k.puits + 1 == puits.size()) { arriver(m, k, j, t); return; }
        k.puits++; k.rates = 0; k.entree = t; k.passer = false;
        j.getInventory().setItem(4, null);
        enHaut(m, k, j);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.4f);
        annoncerPuits(j, k);
    }

    private void annoncerPuits(Player j, Sauteur k) { Puits.Niveau n = puits.get(k.puits).niveau; Texte.titre(j, "", "§fMap " + (k.puits + 1) + "§7/" + puits.size() + " §8· " + n.couleur + n.nom, 0, 25, 10); }

    // ---------- l'arrivée ----------

    private void arriver(Combat.Combattant m, Sauteur k, Player j, long t) {
        k.arrive = t;
        arrives.add(m.equipe);
        int rang = m.equipe.rang = arrives.size();
        Location l = j.getLocation();
        l.getWorld().playSound(l, Sound.FIREWORK_LARGE_BLAST, 2, 1);
        c.annoncer(m.equipe.couleur + m.nom + " §7a fini les " + puits.size() + " maps en §6" + Parkour.temps(t) + " §8· §7" + m.morts + " raté" + Texte.s(m.morts));
        m.tenu = t / 1000;
        c.garder(m, j);
        m.vivant = false;
        c.fantome(j, false);
        j.teleport(puits.get(k.puits).depart(c.terrain, 0));   // là où les autres finiront
        boolean reste = c.combattants.values().stream().anyMatch(x -> x.present && x.vivant);
        if (reste && rang == 1) ecourter(t, APRES_UN, "2 minutes");
        if (reste && rang == 5) ecourter(t, APRES_CINQ, "30 secondes");
        if (reste) Texte.ligne(j, Texte.PREFIXE + "§7Tu peux regarder les autres finir. ", Texte.bouton("§c[Quitter]", "/spawn", "§7Revenir au lobby"));
        Texte.titre(j, (rang == 1 ? "§6§l1er" : "§f§l" + rang + "e"), "§7en §f" + Parkour.temps(t), 0, 50, 10);
        Texte.son(j, Sound.LEVEL_UP, 1, 1.2f);
    }

    private void ecourter(long t, long reste, String dit) {
        if (fin - t <= reste) return;
        fin = t + reste;
        c.annoncer("§eIl reste " + dit + ".");
        c.son(Sound.NOTE_PLING, 1.4f);
    }

    private List<Combat.Combattant> tries() {
        List<Combat.Combattant> l = new ArrayList<>(c.combattants.values());
        l.sort((a, b) -> {
            Sauteur x = de(a), y = de(b);
            if (x.arrive >= 0 || y.arrive >= 0) return Long.compare(x.arrive < 0 ? Long.MAX_VALUE : x.arrive, y.arrive < 0 ? Long.MAX_VALUE : y.arrive);
            if (a.present != b.present) return a.present ? -1 : 1;
            return x.puits != y.puits ? y.puits - x.puits : Double.compare(x.haut, y.haut);
        });
        return l;
    }

    // Le premier arrivé, même si c'est un autre qui reste seul.
    @Override Combat.Equipe gagnante(Combat.Equipe e) { return arrives.isEmpty() ? e : arrives.get(0); }

    // Après une arrivée, un départ ne coupe pas la partie des autres : tic() la finit.
    @Override boolean partir(Combat.Combattant m, Player j) { return !arrives.isEmpty(); }

    // Personne au bout à temps : pas de gagnant.
    @Override void tempsEcoule() { c.finir(arrives.isEmpty() ? null : arrives.get(0)); }

    // « tenu » est ici le temps d'arrivée : parti ou encore en chute, on n'en a pas.
    @Override void finir() { int n = 0; for (Combat.Combattant m : tries()) { n++; if (de(m).arrive < 0) { m.equipe.rang = n; m.tenu = -1; } } }

    @Override
    String place(Combat.Combattant m) {
        Sauteur k = de(m);
        return m.equipe.rang == 0 ? null : "Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + " §8· " + (k.arrive >= 0 ? "§f" + Parkour.temps(k.arrive) : "§7map §f" + (k.puits + 1) + "§7/" + puits.size()) + " §8· §f" + m.morts + " §7raté" + Texte.s(m.morts);
    }

    @Override String bilan(Combat.Combattant m) { return null; }

    // ---------- objets, tableau ----------

    @Override
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        if (e.getAction() != Action.RIGHT_CLICK_AIR && e.getAction() != Action.RIGHT_CLICK_BLOCK || e.getItem() == null) return false;
        e.setCancelled(true);
        Sauteur k = de(m);
        if (e.getItem().getType() == Material.INK_SACK && e.getPlayer().getLocation().getY() < puits.get(k.puits).haut) rater(m, k, e.getPlayer());
        else if (e.getItem().getType() == Material.GOLD_INGOT && k.passer) suivant(m, k, e.getPlayer(), temps());
        return true;
    }

    @Override
    List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>(), noms = new ArrayList<>();
        l.add("§7Reste §f" + Texte.temps(Math.max(0, fin - temps() + 999) / 1000));
        l.add("");
        int n = 0;
        for (Combat.Combattant x : tries()) noms.add((x == m ? "§a" : "§f") + ++n + " " + (x.present ? "" : "§8") + (x.nom.length() > 12 ? x.nom.substring(0, 12) : x.nom) + " " + (de(x).arrive >= 0 ? "§6" + Parkour.temps(de(x).arrive).split(",")[0] : "§e" + (de(x).puits + 1) + "§7/" + puits.size()));
        l.addAll(noms);
        return l;
    }

    // Sous chaque pseudo, tous ses ratés de la partie.
    @Override String sousNom() { return "§7ratés"; }
    @Override int sousNom(Combat.Combattant m) { return m == null ? 0 : m.morts; }
}
