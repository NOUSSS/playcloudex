package com.cloudex.cloudex;

import java.util.Arrays;
import java.util.List;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.logging.Level;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.server.ServerLoadEvent;
import org.bukkit.plugin.IllegalPluginAccessException;
import org.bukkit.plugin.Plugin;
import org.bukkit.plugin.RegisteredListener;
import org.geysermc.geyser.api.GeyserApi;
import org.geysermc.geyser.api.event.EventRegistrar;
import org.geysermc.geyser.api.event.lifecycle.GeyserPostInitializeEvent;

// Geyser démarre dans ServerLoadEvent, sur le fil du jeu : personne n'entre avant qu'il ait fini. Son écouteur est
// pris ici et joué sur un autre fil, serveur prêt. Un Geyser fait autrement garde son démarrage habituel.
final class GeyserApres implements Listener, EventRegistrar {
    final Cloudex plugin;
    final RegisteredListener demarrage;
    final CountDownLatch jeuRetenu = new CountDownLatch(1), fini = new CountDownLatch(1);
    volatile boolean lance, reussi;

    // null : rien à reporter.
    static GeyserApres reporter(Cloudex plugin, Plugin geyser) {
        List<RegisteredListener> siens = Arrays.stream(ServerLoadEvent.getHandlerList().getRegisteredListeners()).filter(l -> l.getPlugin() == geyser).toList();
        return siens.size() == 1 ? new GeyserApres(plugin, siens.get(0)) : null;
    }

    private GeyserApres(Cloudex plugin, RegisteredListener demarrage) {
        this.plugin = plugin;
        this.demarrage = demarrage;
        GeyserApi.api().eventBus().subscribe(this, GeyserPostInitializeEvent.class, e -> retenirLeJeu());
        plugin.getServer().getPluginManager().registerEvents(this, plugin);
        ServerLoadEvent.getHandlerList().unregister(demarrage);
        // L'appli attend la ligne de fin avant de recharger Geyser ou de faire essayer son port.
        plugin.getLogger().info("Geyser démarrera une fois le serveur prêt.");
    }

    @EventHandler
    public void charge(ServerLoadEvent e) {
        plugin.getServer().getScheduler().runTask(plugin, () -> {
            lance = true;
            Thread fil = new Thread(() -> demarrer(e), "Démarrage de Geyser");
            fil.setDaemon(true);
            fil.start();
        });
    }

    void demarrer(ServerLoadEvent e) {
        long debut = System.nanoTime();
        Throwable erreur = null;
        try { demarrage.callEvent(e); }
        catch (Throwable t) { erreur = t; }
        fini.countDown();
        // Sans Internet, il renonce sans lever d'erreur.
        if (erreur == null && reussi)
            plugin.getLogger().info("Geyser a fini de démarrer (" + (System.nanoTime() - debut) / 100_000_000 / 10.0 + " s).");
        else plugin.getLogger().log(Level.SEVERE, "Geyser n'a pas démarré : les joueurs Bedrock ne peuvent pas entrer.", erreur);
    }

    // Geyser finit en touchant aux permissions et aux écouteurs du serveur : le fil du jeu l'attend, comme s'il était dessus.
    void retenirLeJeu() {
        reussi = true;
        if (!lance) return;
        try { plugin.getServer().getScheduler().runTask(plugin, () -> { jeuRetenu.countDown(); attendre(fini, 30); }); }
        catch (IllegalPluginAccessException arret) { return; }   // arrêt en cours : finir() retient déjà le jeu
        attendre(jeuRetenu, 30);
    }

    // Arrêt du serveur pendant que Geyser démarre : il finit d'abord, sinon son port s'ouvrirait après sa fermeture.
    void finir() {
        jeuRetenu.countDown();
        if (lance) attendre(fini, 90);
    }

    static void attendre(CountDownLatch quoi, int secondes) {
        try { quoi.await(secondes, TimeUnit.SECONDS); }
        catch (InterruptedException e) { Thread.currentThread().interrupt(); }
    }
}
