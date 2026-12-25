package com.cloudex.pvp;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Queue;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.function.Consumer;
import java.util.logging.Level;
import net.minecraft.server.v1_8_R3.Chunk;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerTeleportEvent;

// Les salles d'attente et les arènes, bâties une fois le serveur ouvert. Le fil du jeu crée les tronçons, quelques millisecondes
// par tic ; d'autres fils y posent blocs et lumière, sans jamais appeler le monde. Un lieu pas fini n'est donné à personne.
final class Travaux implements Listener {
    static final int VUE = 9 * 16;    // d'où un joueur reçoit un tronçon (view-distance de spigot.yml), un de plus
    // Bâtisseurs : tous les cœurs tant que personne n'est là, puis deux au moins pour le jeu et Java s'il y en a.
    static final int COEURS = Runtime.getRuntime().availableProcessors(), SEUL = Math.min(8, COEURS), AVEC = Math.max(1, Math.min(4, COEURS - 2));

    // Une salle ou une arène. « pour » : ce qui l'attend, le mode d'une salle ou le genre d'une arène.
    static final class Lot {
        final String nom;
        final World monde;
        final Set<Object> pour;
        final List<int[]> zones = new ArrayList<>();    // centre et demi-tailles
        final ArrayDeque<int[]> aCreer = new ArrayDeque<>();
        final Map<Long, Chunk> troncons = new HashMap<>();
        final Consumer<Monde.Pinceau> batir;    // hors du fil du jeu
        final Runnable fini;                    // dans le fil du jeu
        int rang = Integer.MAX_VALUE;           // premier demandé, premier bâti
        Monde.Pinceau p;
        Throwable erreur;

        Lot(String nom, World monde, Set<Object> pour, Consumer<Monde.Pinceau> batir, Runnable fini) { this.nom = nom; this.monde = monde; this.pour = pour; this.batir = batir; this.fini = fini; }

        Lot zone(int x, int z, int bx, int bz) {
            zones.add(new int[] { x, z, bx, bz });
            for (int cx = x - bx >> 4; cx <= x + bx >> 4; cx++) for (int cz = z - bz >> 4; cz <= z + bz >> 4; cz++) aCreer.add(new int[] { cx, cz });
            return this;
        }

        boolean vu(Location l) { return l.getWorld() == monde && zones.stream().anyMatch(z -> Math.abs(l.getX() - z[0]) <= z[2] + VUE && Math.abs(l.getZ() - z[1]) <= z[3] + VUE); }
    }

    private record Suite(Object pour, Runnable action) { }

    final Pvp pvp;
    final List<Lot> lots = new ArrayList<>(), aCreer = new ArrayList<>();    // pas finis, et parmi eux pas encore chez un bâtisseur
    private final Queue<Lot> rendus = new ConcurrentLinkedQueue<>();
    private final Map<UUID, Suite> suites = new HashMap<>();
    private ExecutorService fils;
    private int partis, demandes;
    private long debut;
    private volatile boolean arret;

    Travaux(Pvp pvp) { this.pvp = pvp; }

    void commencer(List<Lot> l) {
        debut = System.nanoTime();
        lots.addAll(l); aCreer.addAll(l);
        fils = Executors.newFixedThreadPool(SEUL, r -> { Thread t = new Thread(r, "PVP travaux"); t.setPriority(Thread.MIN_PRIORITY); t.setDaemon(true); return t; });
    }

    void arreter() { arret = true; if (fils != null) fils.shutdownNow(); }

    boolean enCours(Object pour) { for (Lot l : lots) if (l.pour.contains(pour)) return true; return false; }

    // Attendu par quelqu'un : passe devant ceux que personne ne demande. Faux : c'est déjà bâti.
    boolean presser(Object pour) {
        if (!enCours(pour)) return false;
        demandes++;
        for (Lot l : aCreer) if (l.pour.contains(pour)) l.rang = Math.min(l.rang, demandes);
        aCreer.sort(Comparator.comparingInt(l -> l.rang));
        return true;
    }

    // Vrai : l'arène n'est pas prête, « action » sera refaite dès qu'elle l'est, si le joueur n'a rien choisi d'autre entre-temps.
    boolean attendre(Carte.Type genre, Player j, Runnable action) {
        if (!presser(genre)) return false;
        suites.put(j.getUniqueId(), new Suite(genre, action));
        Texte.dire(j, "§7L'arène se construit encore, ça commence dans quelques secondes.");
        return true;
    }

    void oublier(Player j) { suites.remove(j.getUniqueId()); }

    void tic() {
        if (lots.isEmpty()) return;
        boolean fini = false;
        for (Lot l; (l = rendus.poll()) != null; fini = true) finir(l);
        if (fini) reprendre();
        boolean seul = Bukkit.getOnlinePlayers().isEmpty();
        long fin = System.nanoTime() + (seul ? 40 : 10) * 1_000_000L;
        // Le suivant a ses tronçons d'avance, et part dès qu'un bâtisseur est libre.
        while (!aCreer.isEmpty() && System.nanoTime() < fin && (partis < (seul ? SEUL + 1 : AVEC) || !aCreer.get(0).aCreer.isEmpty())) creer(aCreer.get(0));
    }

    private void creer(Lot l) {
        try {
            int[] c = l.aCreer.poll();
            if (c != null) { l.troncons.put(Monde.cle(c[0], c[1]), pvp.vider(l.monde, c[0], c[1])); return; }
            l.p = new Monde.Pinceau(l.monde, l.troncons);
        } catch (RuntimeException e) { l.erreur = e; }
        aCreer.remove(l);
        partis++;
        if (l.erreur != null) rendus.add(l); else fils.execute(() -> batir(l));
    }

    private void batir(Lot l) {
        try { l.batir.accept(l.p); l.p.finir(); } catch (Throwable e) { l.erreur = e; }
        if (!arret) rendus.add(l);
    }

    private void finir(Lot l) {
        lots.remove(l);
        partis--;
        if (l.erreur == null) try { l.p.fleurir(); l.fini.run(); } catch (RuntimeException e) { l.erreur = e; }
        if (l.erreur != null) pvp.getLogger().log(Level.SEVERE, l.nom + " pas construit, personne n'y jouera avant le prochain démarrage", l.erreur);
        if (!lots.isEmpty()) return;
        fils.shutdown();
        pvp.getLogger().info(pvp.terrains.size() + " terrains construits en " + (System.nanoTime() - debut) / 1_000_000 / 1000.0 + " s.");
    }

    // Ce qui attendait un lieu maintenant prêt.
    private void reprendre() {
        for (var e : List.copyOf(suites.entrySet())) if (!enCours(e.getValue().pour) && suites.remove(e.getKey(), e.getValue())) e.getValue().action.run();
        pvp.attente.renoncer();
        for (int n = -1; n != pvp.enCours.size(); ) { n = pvp.enCours.size(); pvp.attente.apparier(); }
    }

    // Rien n'y mène avant la fin, sauf un /tp.
    @EventHandler(priority = EventPriority.LOWEST, ignoreCancelled = true)
    public void teleporter(PlayerTeleportEvent e) {
        for (Lot l : lots) if (l.vu(e.getTo())) { e.setCancelled(true); Texte.dire(e.getPlayer(), "§cCet endroit se construit encore, réessaie dans quelques secondes."); return; }
    }
}
