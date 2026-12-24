package com.cloudex.cloudex;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.File;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.Base64;
import java.util.Locale;
import java.util.Map;
import org.bukkit.Difficulty;
import org.bukkit.GameMode;
import org.bukkit.GameRule;
import org.bukkit.GameRules;
import org.bukkit.NamespacedKey;
import org.bukkit.Server;
import org.bukkit.World;
import org.bukkit.command.Command;
import org.bukkit.command.CommandExecutor;
import org.bukkit.command.CommandSender;
import org.bukkit.command.ConsoleCommandSender;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerJoinEvent;
import org.bukkit.persistence.PersistentDataType;
import org.bukkit.util.CachedServerIcon;

// Réglages du serveur changés dans l'appli pendant qu'il tourne (feuille « Gérer »). L'appli tape
// « cloudex-reglages <numéro> <JSON en base64> » dans la console ; le plugin applique, et dit où en
// sont les réglages dans plugins/Cloudex/reglages.json : { numero, refuses, valeurs }. Ce fichier est
// réécrit dès qu'un réglage change, aussi quand il l'est en jeu (/difficulty, /gamerule) : l'appli
// montre les vraies valeurs sans rien demander.
//
// Paper garde des règles de jeu par dimension, et sa commande /gamerule ne change que celle d'où elle
// est tapée (depuis la console : l'Overworld seulement, vérifié sur Paper 26.3 le 22/12/2026). Un
// réglage de l'appli vaut pour tout le serveur : il est mis dans les trois.
//
// Mode de jeu : celui du serveur ne vaut que pour les nouveaux, Minecraft laisse le sien à qui est déjà venu. Ici il
// suit tout le monde : chacun garde la marque du mode du serveur vu la dernière fois, et passe au nouveau s'il y était
// encore. Un mode donné à la main (/gamemode) reste.
final class Reglages implements CommandExecutor, Listener {
    static final Map<String, GameRule<Boolean>> REGLES = Map.of(
        "pvp", GameRules.PVP, "garderInventaire", GameRules.KEEP_INVENTORY, "monstres", GameRules.SPAWN_MONSTERS,
        "phantoms", GameRules.SPAWN_PHANTOMS, "nether", GameRules.ALLOW_ENTERING_NETHER_USING_PORTALS,
        "blocsCommande", GameRules.COMMAND_BLOCKS_WORK);

    final Cloudex plugin;
    final Server serveur;
    long numero;
    JsonArray refuses = new JsonArray();
    String ecrit;
    CachedServerIcon logo;      // logo changé depuis le démarrage ; Paper ne relit pas server-icon.png
    boolean logoChange;
    final NamespacedKey modeVu;

    Reglages(Cloudex plugin) {
        this.plugin = plugin;
        serveur = plugin.getServer();
        modeVu = new NamespacedKey(plugin, "mode-vu");
    }

    void demarrer() {
        plugin.getCommand("cloudex-reglages").setExecutor(this);
        serveur.getPluginManager().registerEvents(this, plugin);
        fichier().toFile().delete();   // celui de la partie d'avant
        var monde = serveur.getWorlds().get(0).getPersistentDataContainer();
        if (!monde.has(modeVu)) monde.set(modeVu, PersistentDataType.STRING, serveur.getDefaultGameMode().name());
        serveur.getScheduler().runTaskTimer(plugin, this::ecrire, 1L, 100L);
    }

    Path fichier() { return plugin.getDataFolder().toPath().resolve("reglages.json"); }

    @Override
    public boolean onCommand(CommandSender qui, Command commande, String alias, String[] args) {
        if (!(qui instanceof ConsoleCommandSender) || args.length != 2 || !args[0].matches("\\d{1,15}")) return true;
        JsonArray pasPris = new JsonArray();
        try {
            JsonObject o = JsonParser.parseString(new String(Base64.getDecoder().decode(args[1]), StandardCharsets.UTF_8)).getAsJsonObject();
            for (Map.Entry<String, JsonElement> e : o.entrySet()) {
                try { appliquer(e.getKey(), e.getValue()); }
                catch (Exception x) {
                    pasPris.add(e.getKey());
                    plugin.getLogger().warning("Réglage « " + e.getKey() + " » pas appliqué : " + x);
                }
            }
        } catch (Exception x) {
            plugin.getLogger().warning("Réglages illisibles : " + x);
            return true;
        }
        refuses = pasPris;
        numero = Long.parseLong(args[0]);
        ecrire();
        return true;
    }

    void appliquer(String cle, JsonElement v) throws Exception {
        GameRule<Boolean> regle = REGLES.get(cle);
        if (regle != null) { boolean oui = v.getAsBoolean(); for (World m : serveur.getWorlds()) m.setGameRule(regle, oui); return; }
        switch (cle) {
            case "description" -> serveur.setMotd(v.getAsString());
            case "joueursMax" -> serveur.setMaxPlayers(v.getAsInt());
            case "mode" -> serveur.setDefaultGameMode(GameMode.valueOf(v.getAsString().toUpperCase(Locale.ROOT)));
            case "difficulte" -> { Difficulty d = Difficulty.valueOf(v.getAsString().toUpperCase(Locale.ROOT)); for (World m : serveur.getWorlds()) m.setDifficulty(d); }
            case "distanceVue" -> { for (World m : serveur.getWorlds()) m.setViewDistance(v.getAsInt()); }
            case "distanceSimulation" -> { for (World m : serveur.getWorlds()) m.setSimulationDistance(v.getAsInt()); }
            case "sommeil" -> { for (World m : serveur.getWorlds()) m.setGameRule(GameRules.PLAYERS_SLEEPING_PERCENTAGE, v.getAsInt()); }
            // L'appli vient d'écrire (ou de retirer) server-icon.png dans le dossier du serveur.
            case "logo" -> {
                File f = new File("server-icon.png");
                logo = f.exists() ? serveur.loadServerIcon(f) : null;
                logoChange = true;
            }
            default -> throw new IllegalArgumentException("inconnu");
        }
    }

    @EventHandler
    public void liste(com.destroystokyo.paper.event.server.PaperServerListPingEvent e) {
        if (logoChange) e.setServerIcon(logo);
    }

    @EventHandler
    public void arrivee(PlayerJoinEvent e) { suivreMode(e.getPlayer()); }

    void suivreMode(Player j) {
        GameMode voulu = serveur.getDefaultGameMode();
        String vu = j.getPersistentDataContainer().get(modeVu, PersistentDataType.STRING);
        if (voulu.name().equals(vu)) return;
        // Venu avant cette marque : le mode qu'avait le serveur quand elle est arrivée.
        if (vu == null && j.hasPlayedBefore()) vu = serveur.getWorlds().get(0).getPersistentDataContainer().get(modeVu, PersistentDataType.STRING);
        if (j.getGameMode().name().equals(vu)) j.setGameMode(voulu);
        j.getPersistentDataContainer().set(modeVu, PersistentDataType.STRING, voulu.name());
    }

    void ecrire() {
        World m = serveur.getWorlds().get(0);
        serveur.getOnlinePlayers().forEach(this::suivreMode);   // changé dans l'appli ou par /defaultgamemode
        JsonObject v = new JsonObject();
        v.addProperty("description", serveur.getMotd());
        v.addProperty("difficulte", m.getDifficulty().name().toLowerCase(Locale.ROOT));
        v.addProperty("hardcore", m.isHardcore());
        v.addProperty("mode", serveur.getDefaultGameMode().name().toLowerCase(Locale.ROOT));
        v.addProperty("joueursMax", serveur.getMaxPlayers());
        v.addProperty("distanceVue", m.getViewDistance());
        v.addProperty("distanceSimulation", m.getSimulationDistance());
        v.addProperty("sommeil", m.getGameRuleValue(GameRules.PLAYERS_SLEEPING_PERCENTAGE));
        REGLES.forEach((cle, regle) -> v.addProperty(cle, m.getGameRuleValue(regle)));
        JsonObject o = new JsonObject();
        o.addProperty("numero", numero);
        o.add("refuses", refuses);
        o.add("valeurs", v);
        String texte = o.toString();
        if (texte.equals(ecrit)) return;
        Path f = fichier(), temp = f.resolveSibling("reglages.json.tmp");
        try {
            Files.createDirectories(f.getParent());
            Files.writeString(temp, texte);
            Files.move(temp, f, StandardCopyOption.REPLACE_EXISTING);
            ecrit = texte;
        } catch (Exception x) {   // l'appli est en train de le lire : au prochain passage
            if (ecrit == null) plugin.getLogger().warning("Réglages pas écrits : " + x);
        }
    }
}
