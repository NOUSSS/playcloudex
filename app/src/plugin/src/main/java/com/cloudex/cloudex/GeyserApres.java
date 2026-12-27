package com.cloudex.cloudex;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Arrays;
import java.util.List;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.logging.Handler;
import java.util.logging.Level;
import java.util.logging.LogRecord;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.server.ServerLoadEvent;
import org.bukkit.plugin.IllegalPluginAccessException;
import org.bukkit.plugin.Plugin;
import org.bukkit.plugin.RegisteredListener;
import org.geysermc.geyser.api.GeyserApi;
import org.geysermc.geyser.api.event.EventRegistrar;
import org.geysermc.geyser.api.event.lifecycle.GeyserPostInitializeEvent;
import org.geysermc.geyser.api.event.lifecycle.GeyserRegisterPermissionsEvent;

// Geyser démarre dans ServerLoadEvent, sur le fil du jeu : personne n'entre avant qu'il ait fini. Son écouteur est
// pris ici et joué sur un autre fil, serveur prêt. Un Geyser fait autrement garde son démarrage habituel, comme celui
// dont le dernier démarrage à part a planté ou n'a pas fini : « essai », posé avant et retiré après, porte sa taille.
final class GeyserApres implements Listener, EventRegistrar {
    final Cloudex plugin;
    final RegisteredListener demarrage;
    final Path essai;
    final String version;
    final CountDownLatch jeuRetenu = new CountDownLatch(1), fini = new CountDownLatch(1);
    volatile boolean lance, reussi, abime, bloque;

    // null : rien à reporter.
    static GeyserApres reporter(Cloudex plugin, Plugin geyser) throws Exception {
        List<RegisteredListener> siens = Arrays.stream(ServerLoadEvent.getHandlerList().getRegisteredListeners()).filter(l -> l.getPlugin() == geyser).toList();
        // À moins de quatre processeurs, Geyser et le jeu se gêneraient : bien plus long pour les Bedrock, saccadé pour les autres.
        if (siens.size() != 1 || Runtime.getRuntime().availableProcessors() < 4) return null;
        Path essai = plugin.getDataFolder().toPath().resolve("geyser-essai.txt");
        String version = "" + new File(geyser.getClass().getProtectionDomain().getCodeSource().getLocation().toURI()).length();
        if (!Files.exists(essai) || !Files.readString(essai).equals(version)) return new GeyserApres(plugin, siens.get(0), essai, version);
        plugin.getLogger().info("Geyser démarre avec le serveur : démarré à part, cette version n'a pas fini la dernière fois.");
        return null;
    }

    private GeyserApres(Cloudex plugin, RegisteredListener demarrage, Path essai, String version) {
        this.plugin = plugin;
        this.demarrage = demarrage;
        this.essai = essai;
        this.version = version;
        GeyserApi.api().eventBus().subscribe(this, GeyserPostInitializeEvent.class, e -> reussi = true);
        GeyserApi.api().eventBus().subscribe(this, GeyserRegisterPermissionsEvent.class, e -> retenirLeJeu());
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
            fil.setPriority(Thread.NORM_PRIORITY - 2);   // sinon celle du fil du jeu : sous Windows, il passerait avant le joueur qui entre
            fil.start();
        });
    }

    void demarrer(ServerLoadEvent e) {
        long debut = System.nanoTime();
        Throwable erreur = null;
        Handler ecoute = ecoute(Thread.currentThread());
        noter(version);
        demarrage.getPlugin().getLogger().addHandler(ecoute);
        try { demarrage.callEvent(e); }
        catch (Throwable t) { erreur = t; }
        demarrage.getPlugin().getLogger().removeHandler(ecoute);
        if (erreur == null && !bloque) noter(null);
        fini.countDown();
        // Sans Internet, il renonce sans lever d'erreur.
        if (erreur != null || !reussi) plugin.getLogger().log(Level.SEVERE, "Geyser n'a pas démarré : les joueurs Bedrock ne peuvent pas entrer.", erreur);
        else if (abime) plugin.getLogger().warning("Geyser a démarré avec une erreur, écrite plus haut : les joueurs Bedrock ne peuvent peut-être pas entrer.");
        else plugin.getLogger().info("Geyser a fini de démarrer (" + (System.nanoTime() - debut) / 100_000_000 / 10.0 + " s).");
    }

    void noter(String quoi) {
        try {
            if (quoi == null) Files.deleteIfExists(essai);
            else { Files.createDirectories(essai.getParent()); Files.writeString(essai, quoi); }
        }
        catch (IOException e) { plugin.getLogger().warning("Démarrage de Geyser pas noté : " + e); }
    }

    // Port déjà pris, clé illisible : Geyser l'écrit et continue. Ses simples avertissements ne comptent pas.
    Handler ecoute(Thread fil) {
        return new Handler() {
            @Override
            public void publish(LogRecord r) { if (r.getLevel() == Level.SEVERE || r.getThrown() != null && Thread.currentThread() == fil) abime = true; }
            @Override
            public void flush() { }
            @Override
            public void close() { }
        };
    }

    // Geyser finit en touchant aux permissions et aux écouteurs du serveur : le fil du jeu l'attend, comme s'il était
    // dessus. Un instant : au-delà de 10 s, Paper se croirait planté.
    void retenirLeJeu() {
        if (!lance) return;
        Thread.currentThread().setPriority(Thread.NORM_PRIORITY);
        try { plugin.getServer().getScheduler().runTask(plugin, () -> { jeuRetenu.countDown(); bloque = !attendre(fini, 8); }); }
        catch (IllegalPluginAccessException arret) { return; }   // arrêt en cours : finir() retient déjà le jeu
        attendre(jeuRetenu, 30);
    }

    // Arrêt du serveur pendant que Geyser démarre : il finit d'abord, sinon son port s'ouvrirait après sa fermeture. Pas
    // longtemps : le monde n'est enregistré qu'ensuite, et l'appli n'attend pas toujours.
    void finir() {
        jeuRetenu.countDown();
        if (lance) attendre(fini, 15);
    }

    static boolean attendre(CountDownLatch quoi, int secondes) {
        try { return quoi.await(secondes, TimeUnit.SECONDS); }
        catch (InterruptedException e) { Thread.currentThread().interrupt(); return false; }
    }
}
