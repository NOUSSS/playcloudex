package com.cloudex.cloudex;

import com.google.gson.Gson;
import io.papermc.paper.event.player.AsyncChatEvent;
import io.papermc.paper.event.player.PlayerNameEntityEvent;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.UUID;
import java.util.stream.Stream;
import net.kyori.adventure.text.serializer.plain.PlainTextComponentSerializer;
import org.bukkit.Location;
import org.bukkit.block.Block;
import org.bukkit.entity.Entity;
import org.bukkit.entity.LivingEntity;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockPlaceEvent;
import org.bukkit.event.entity.PlayerDeathEvent;
import org.bukkit.event.player.PlayerQuitEvent;

// Ce que ni les statistiques du jeu ni le monde ne disent : qui pose et casse où, qui joue près de qui, dans quels biomes, les morts, les
// noms donnés, combien de messages (jamais leur texte). Un fichier par lancement et par jour dans plugins/Cloudex/journal : il part avec le
// monde, et le Worker le range pour de bon (rangerJournal) : un champ s'ajoute, ne se renomme pas.
final class Journal implements Listener {
    static final class Fiche {
        String nom;
        int minutes, immobile, messages;
        final Map<String, Integer> biomes = new TreeMap<>(), pres = new TreeMap<>();
        final Map<String, int[]> blocs = new HashMap<>();   // "dimension x y z" d'une section de 16 blocs -> posés, cassés
    }
    static final class Feuille {
        final int v = 1;
        long debut = System.currentTimeMillis(), fin = debut;
        final Map<UUID, Fiche> joueurs = new LinkedHashMap<>();
        final List<Map<String, Object>> morts = new ArrayList<>(), noms = new ArrayList<>();
    }

    static final int PRES = 64, SECTIONS_MAX = 5000, LISTE_MAX = 2000, JOURS_GARDES = 60;
    static final DateTimeFormatter NOM = DateTimeFormatter.ofPattern("yyyy-MM-dd-HHmmss").withZone(ZoneOffset.UTC);

    final Cloudex plugin;
    final Path dossier;
    final Map<UUID, Location> places = new HashMap<>();
    Feuille feuille = new Feuille();
    boolean change;

    Journal(Cloudex plugin) { this.plugin = plugin; dossier = plugin.getDataFolder().toPath().resolve("journal"); }

    void demarrer() {
        plugin.getServer().getPluginManager().registerEvents(this, plugin);
        plugin.getServer().getScheduler().runTaskTimer(plugin, this::minute, 1200L, 1200L);
        plugin.getServer().getScheduler().runTaskTimer(plugin, () -> ecrire(false), 6000L, 6000L);
        plugin.getServer().getScheduler().runTaskAsynchronously(plugin, this::menage);
    }

    void arreter() { ecrire(true); }

    // Le même jour de jeu que le Worker (HEURE_DU_JOUR) : une soirée qui passe minuit n'est pas coupée.
    static LocalDate jour(long t) { return LocalDate.ofInstant(Instant.ofEpochMilli(t - 4 * 3600_000L), ZoneOffset.UTC); }

    Fiche fiche(Player j) {
        change = true;
        Fiche f = feuille.joueurs.computeIfAbsent(j.getUniqueId(), u -> new Fiche());
        f.nom = j.getName();
        return f;
    }

    void minute() {
        List<Player> ici = new ArrayList<>(plugin.getServer().getOnlinePlayers());
        for (Player j : ici) {
            Fiche f = fiche(j);
            Location l = j.getLocation(), avant = places.put(j.getUniqueId(), l);
            f.minutes++;
            if (l.equals(avant)) f.immobile++;   // ni bougé ni tourné la tête
            f.biomes.merge(court(l.getBlock().getBiome().getKey().toString()), 1, Integer::sum);
            for (Player k : ici)
                if (k != j && k.getWorld() == j.getWorld() && k.getLocation().distanceSquared(l) < PRES * PRES) f.pres.merge(k.getUniqueId().toString(), 1, Integer::sum);
        }
    }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void pose(BlockPlaceEvent e) { compter(e.getPlayer(), e.getBlock(), 0); }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void casse(BlockBreakEvent e) { compter(e.getPlayer(), e.getBlock(), 1); }

    void compter(Player j, Block b, int quoi) {
        Fiche f = fiche(j);
        String cle = dimension(b.getLocation()) + " " + (b.getX() >> 4) + " " + (b.getY() >> 4) + " " + (b.getZ() >> 4);
        int[] n = f.blocs.get(cle);
        if (n == null) {
            if (f.blocs.size() >= SECTIONS_MAX) return;
            f.blocs.put(cle, n = new int[2]);
        }
        n[quoi]++;
    }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void message(AsyncChatEvent e) {
        Player j = e.getPlayer();
        plugin.getServer().getScheduler().runTask(plugin, () -> fiche(j).messages++);
    }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void mort(PlayerDeathEvent e) {
        Player j = e.getEntity();
        Map<String, Object> m = note(j, feuille.morts);
        if (m == null) return;
        m.put("cause", court(e.getDamageSource().getDamageType().getKey().toString()));
        Entity par = e.getDamageSource().getCausingEntity();
        if (par != null && par != j) {
            m.put("par", court(par.getType().getKey().toString()));
            if (par instanceof Player k) m.put("tueur", k.getUniqueId().toString());
            if (par instanceof LivingEntity v && v.getEquipment() != null && !v.getEquipment().getItemInMainHand().isEmpty())
                m.put("arme", court(v.getEquipment().getItemInMainHand().getType().getKey().toString()));
        }
    }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void nomme(PlayerNameEntityEvent e) {
        if (e.getName() == null) return;
        Map<String, Object> m = note(e.getPlayer(), feuille.noms);
        if (m == null) return;
        String nom = PlainTextComponentSerializer.plainText().serialize(e.getName());
        m.put("nom", nom.length() > 50 ? nom.substring(0, 50) : nom);
        m.put("espece", court(e.getEntity().getType().getKey().toString()));
    }

    @EventHandler
    public void part(PlayerQuitEvent e) { places.remove(e.getPlayer().getUniqueId()); }

    Map<String, Object> note(Player j, List<Map<String, Object>> liste) {
        fiche(j);
        if (liste.size() >= LISTE_MAX) return null;
        Location l = j.getLocation();
        Map<String, Object> m = new LinkedHashMap<>();
        m.put("quand", System.currentTimeMillis());
        m.put("qui", j.getUniqueId().toString());
        m.put("ou", dimension(l) + " " + l.getBlockX() + " " + l.getBlockY() + " " + l.getBlockZ());
        liste.add(m);
        return m;
    }

    static String court(String cle) { return cle.startsWith("minecraft:") ? cle.substring(10) : cle; }
    static String dimension(Location l) { return court(l.getWorld().getKey().toString()); }

    void ecrire(boolean toutDeSuite) {
        long t = System.currentTimeMillis();
        boolean demain = !jour(t).equals(jour(feuille.debut));
        if (change) {
            feuille.fin = t;
            change = false;
            String texte = new Gson().toJson(feuille), nom = NOM.format(Instant.ofEpochMilli(feuille.debut)) + ".json";
            if (toutDeSuite) poser(nom, texte);
            else plugin.getServer().getScheduler().runTaskAsynchronously(plugin, () -> poser(nom, texte));
        }
        if (demain) feuille = new Feuille();
    }

    // L'appli peut lire le fichier au même moment : le suivant, ou l'arrêt, le réécrit en entier.
    synchronized void poser(String nom, String texte) {
        try {
            Files.createDirectories(dossier);
            Path neuf = dossier.resolve(nom + ".neuf");
            Files.writeString(neuf, texte);
            Files.move(neuf, dossier.resolve(nom), StandardCopyOption.REPLACE_EXISTING);
        } catch (IOException e) { plugin.getLogger().warning("Journal des joueurs pas écrit : " + e.getMessage()); }
    }

    // Déjà rangés par le Worker depuis longtemps.
    void menage() {
        String limite = jour(System.currentTimeMillis()).minusDays(JOURS_GARDES).toString();
        try (Stream<Path> l = Files.isDirectory(dossier) ? Files.list(dossier) : Stream.empty()) {
            for (Path f : l.toList()) if (f.getFileName().toString().compareTo(limite) < 0) Files.delete(f);
        } catch (IOException e) { plugin.getLogger().warning("Vieux journaux pas effacés : " + e.getMessage()); }
    }
}
