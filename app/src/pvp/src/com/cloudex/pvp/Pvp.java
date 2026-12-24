package com.cloudex.pvp;

import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.EntityTrackerEntry;
import net.minecraft.server.v1_8_R3.WorldServer;
import org.bukkit.Bukkit;
import org.bukkit.Chunk;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.WorldCreator;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.AsyncPlayerChatEvent;
import org.bukkit.event.player.PlayerJoinEvent;
import org.bukkit.event.player.PlayerQuitEvent;
import org.bukkit.event.player.PlayerRespawnEvent;
import org.bukkit.event.server.ServerCommandEvent;
import org.bukkit.event.world.ChunkUnloadEvent;
import org.bukkit.event.world.WorldInitEvent;
import org.bukkit.event.world.WorldLoadEvent;
import org.bukkit.generator.ChunkGenerator;
import org.bukkit.inventory.ItemStack;
import org.bukkit.plugin.java.JavaPlugin;
import org.bukkit.potion.PotionEffect;
import org.bukkit.util.Vector;

// Le serveur PVP de Cloudex : combats à la façon de Minemen (1v1, équipes, chacun pour soi, combat libre)
// sur un vrai combat 1.8. Chaque partie du jeu a son fichier ; ici, le démarrage et ce qu'elles partagent.
public final class Pvp extends JavaPlugin implements Listener {
    static final int ECART = 320, DEBUT = 640;

    int tic;
    final Random hasard = new Random();
    World monde, fin;                       // fin : le ciel de l'End, pour les cartes où les nuages gêneraient (Carte.fin)
    String adresse = "";   // celle du serveur, donnée par l'appli ; vide : rien d'affiché
    final Map<UUID, Combat> combats = new HashMap<>();   // combattants et spectateurs
    final List<Combat> enCours = new ArrayList<>();
    final Map<UUID, Fiche> fiches = new HashMap<>();   // de tous ceux qui sont déjà venus
    final List<Terrain> terrains = new ArrayList<>();
    final Map<Mode, Salle> salles = new java.util.LinkedHashMap<>();   // d'attente, une par jeu à plusieurs
    final Set<Long> gardes = new HashSet<>();            // tronçons construits, qui restent en mémoire
    final Recul recul = new Recul(this);
    final Regles regles = new Regles(this);
    final Accueil accueil = new Accueil(this);
    final Parkour parkour = new Parkour(this);
    final Cadence annonces = new Cadence(10_000, 3);     // « cherche », « est en combat libre » : dits à tout le lobby
    final Attente attente = new Attente(this);
    final Groupes groupes = new Groupes(this);
    final Duels duels = new Duels(this);
    final Rejouer rejouer = new Rejouer(this);
    final Menus menus = new Menus(this);
    final Boutique boutique = new Boutique();
    final Affichage affichage = new Affichage(this);
    final Resultats resultats = new Resultats(this);
    final Camera camera = new Camera(this);
    final Garde garde = new Garde(this);
    final Journal journal = new Journal(this);

    @Override public ChunkGenerator getDefaultWorldGenerator(String nom, String id) { return new Monde.Vide(); }

    Path dossierJoueurs() { return getDataFolder().toPath().resolve("joueurs"); }

    @Override
    public void onEnable() {
        saveDefaultConfig();
        String env = System.getenv("CLOUDEX_ADRESSE");
        adresse = Garde.plein(env) ? env : getConfig().getString("adresse", "");
        recul.lire(getConfig());
        for (Fiche f : Fiche.toutes(dossierJoueurs())) fiches.put(f.id, f);
        try { for (Fiche f : Elo.refaire(journal.dossier(), fiches)) garder(f); }
        catch (java.io.IOException e) { getLogger().warning("ELO pas refait : " + e.getMessage()); }
        for (Listener l : List.of(this, garde, recul, regles, menus, camera, new Voyage(this), new Skins(getDataFolder().toPath()))) getServer().getPluginManager().registerEvents(l, this);
        Commandes c = new Commandes(this);
        for (String n : getDescription().getCommands().keySet()) { getCommand(n).setExecutor(c); getCommand(n).setTabCompleter(c); }
        getServer().getScheduler().runTaskTimer(this, this::chaqueTic, 1, 1);
        // Tout de suite, donc avant « Done » : l'appli ne regarde qu'à ce moment-là si la garde est en place.
        garde.annoncer();
    }

    @Override
    public void onDisable() {
        journal.fermer();
    }

    void chaqueTic() {
        tic++;
        for (Combat c : List.copyOf(enCours)) {
            try { c.tic(); } catch (RuntimeException e) {
                getLogger().log(java.util.logging.Level.SEVERE, "Combat " + c.id + " (" + c.mode.id + ") arrêté", e);
                c.fermer();
            }
        }
        camera.tic();
        attente.tic();
        rejouer.tic();
        affichage.tic();
        parkour.tic();
        for (Player j : Bukkit.getOnlinePlayers()) if (j.getGameMode() == org.bukkit.GameMode.ADVENTURE && libre(j)) placer(j);
    }

    // Chacun où il doit être : dans la salle du jeu qu'il attend, sinon au lobby. C'est ici qu'on ramène qui
    // quitte sa salle, quelle que soit la façon, et qui est tombé ou parti trop loin.
    void placer(Player j) {
        if (dehors(j)) accueil.placer(j, attente.lieu(j));
    }

    boolean dehors(Player j) { Salle s = attente.lieu(j); Location l = j.getLocation(); return s == null ? Lobby.dehors(l) : !s.dedans(l); }

    // ---------- monde ----------

    @EventHandler public void creation(WorldInitEvent e) { e.getWorld().setKeepSpawnInMemory(false); }

    @EventHandler
    public void charge(WorldLoadEvent e) {
        regler(e.getWorld());
        if (monde != null) return;
        monde = e.getWorld();
        fin = Bukkit.createWorld(new WorldCreator("world_the_end").environment(World.Environment.THE_END).generator(new Monde.Vide()).generateStructures(false));
        fin.setAutoSave(false);
        // Le serveur est en train de parcourir ses mondes : en ajouter un là l'arrête net. Il le retrouve au premier tic.
        var mondes = net.minecraft.server.v1_8_R3.MinecraftServer.getServer().worlds;
        mondes.remove(Monde.nms(fin));
        Bukkit.getScheduler().runTask(this, () -> mondes.add(Monde.nms(fin)));
        monde.setSpawnLocation(Lobby.X, (int) Lobby.Y, Lobby.Z);
        terrains();
        accueil.classements();
    }

    private void regler(World monde) {
        for (String[] r : new String[][] { { "doFireTick", "false" }, { "doMobSpawning", "false" }, { "doDaylightCycle", "false" }, { "keepInventory", "true" }, { "randomTickSpeed", "0" }, { "showDeathMessages", "false" }, { "doMobLoot", "false" } }) monde.setGameRuleValue(r[0], r[1]);
        monde.setTime(6000); monde.setStorm(false); monde.setThundering(false); monde.setWeatherDuration(Integer.MAX_VALUE);
        monde.setDifficulty(org.bukkit.Difficulty.NORMAL); monde.setPVP(true);
    }

    // Lobby à l'origine, les salles d'attente d'un côté ; de l'autre une ligne par carte, une colonne par
    // exemplaire. Tout est refait à chaque démarrage et rien n'est écrit : pas d'arène abîmée, presque rien à
    // envoyer au cloud.
    void terrains() {
        long t0 = System.currentTimeMillis();
        for (int i = 0; i < Cartes.TOUTES.size(); i++) for (int k = 0; k < Cartes.TOUTES.get(i).exemplaires; k++) terrains.add(new Terrain(Cartes.TOUTES.get(i), Cartes.TOUTES.get(i).fin ? fin : monde, DEBUT + k * ECART, i * ECART));
        Monde.Pinceau p = new Monde.Pinceau(monde);
        garder(monde, 0, 0, Lobby.RAYON, Lobby.RAYON);
        Chantier port = new Chantier(p, 0, 0, 7);
        Lobby.construire(port);
        Ajouts.poser(port, Lobby.RAYON, Lobby.RAYON, getDataFolder(), "lobby", getLogger());
        List<Monde.Pinceau> pinceaux = new ArrayList<>(List.of(p));
        for (Salle s : Salle.toutes(-DEBUT, ECART)) {
            salles.put(s.mode, s);
            p = new Monde.Pinceau(monde);
            garder(monde, s.ox, s.oz, Salle.RAYON, Salle.RAYON);
            s.construire(new Chantier(p, s.ox, s.oz, 11 + s.oz));
            pinceaux.add(p);
        }
        for (Terrain t : terrains) {
            p = new Monde.Pinceau(t.monde);
            garder(t.monde, t.ox, t.oz, t.carte.borneX, t.carte.borneZ);
            if (t.carte.piste != null) garder(t.monde, t.ox + t.carte.piste.podium.x, t.oz + t.carte.piste.podium.z, Podium.RAYON, Podium.RAYON);
            Chantier ch = new Chantier(p, t.ox, t.oz, t.carte.id.hashCode());
            ch.jeuX = t.carte.zoneX; ch.jeuZ = t.carte.zoneZ; ch.jeuY = t.carte.yMax + 8;
            t.carte.construire.accept(ch);
            Ajouts.poser(ch, t.carte.borneX, t.carte.borneZ, getDataFolder(), t.carte.id, getLogger());
            pinceaux.add(p);
            t.copier();
        }
        // La lumière, le plus long, se calcule sur tous les cœurs : les terrains ne se touchent pas.
        pinceaux.parallelStream().forEach(Monde.Pinceau::finir);
        pinceaux.forEach(Monde.Pinceau::fleurir);
        Lobby.finir(monde);
        for (Salle s : salles.values()) s.finir(monde);
        getLogger().info(terrains.size() + " terrains construits en " + (System.currentTimeMillis() - t0) / 1000.0 + " s.");
    }

    // Vidés d'abord : un démarrage sans le plugin a pu écrire un monde ordinaire au même endroit.
    void garder(World monde, int ox, int oz, int bx, int bz) {
        for (int cx = ox - bx >> 4; cx <= ox + bx >> 4; cx++) for (int cz = oz - bz >> 4; cz <= oz + bz >> 4; cz++) {
            gardes.add(((long) cx << 32) ^ (cz & 0xffffffffL));
            java.util.Arrays.fill(Monde.nms(monde).chunkProviderServer.getChunkAt(cx, cz).getSections(), null);
        }
    }

    @EventHandler public void decharger(ChunkUnloadEvent e) { Chunk c = e.getChunk(); if (gardes.contains(((long) c.getX() << 32) ^ (c.getZ() & 0xffffffffL))) e.setCancelled(true); }

    Terrain terrain(Location l) { for (Terrain t : terrains) if (Math.abs(t.x(l)) <= Math.max(ECART / 2, t.carte.borneX) && Math.abs(t.z(l)) <= ECART / 2) return t; return null; }

    Combat surTerrain(Terrain t) { for (Combat c : enCours) if (c.terrain == t) return c; return null; }

    // ---------- joueurs ----------

    Combat combat(Player j) { return combats.get(j.getUniqueId()); }

    boolean libre(Player j) { return j != null && j.isOnline() && !combats.containsKey(j.getUniqueId()); }

    Fiche fiche(Player j) { return fiche(j.getUniqueId(), j.getName()); }

    Fiche fiche(UUID id, String nom) { Fiche f = fiches.computeIfAbsent(id, Fiche::neuve); if (!nom.equals(f.nom)) f.nom = nom; return f; }

    void garder(Fiche f) { journal.ecrire(dossierJoueurs().resolve(f.id + ".json"), Fiche.GSON.toJson(f)); }

    // Remet un joueur à neuf : rien en main, aucun effet, toute sa vie, immobile.
    void neuf(Player j) {
        j.closeInventory();
        if (j.getGameMode() == GameMode.SPECTATOR) j.setGameMode(GameMode.ADVENTURE);
        for (PotionEffect e : j.getActivePotionEffects()) j.removePotionEffect(e.getType());
        j.getInventory().clear(); j.getInventory().setArmorContents(new ItemStack[4]); j.setItemOnCursor(null);
        j.setMaxHealth(20); j.setHealth(20); j.setFoodLevel(20); j.setSaturation(10); j.setExhaustion(0);
        j.setExp(0); j.setLevel(0); j.setFireTicks(0); j.setFallDistance(0); j.setWalkSpeed(.2f); j.setFlySpeed(.1f);
        j.setAllowFlight(false); j.setMaximumNoDamageTicks(20); j.setNoDamageTicks(0);
        j.setVelocity(new Vector()); j.resetPlayerTime();
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        e.setAbsorptionHearts(0);
        e.getDataWatcher().watch(9, (byte) 0);   // flèches plantées
        if (j.getVehicle() != null) j.leaveVehicle();
    }

    // La 1.8 n'envoie la position d'un joueur aux autres qu'un tic sur deux. À chaque tic, l'adversaire est
    // vu là où il est : on touche ce qu'on vise.
    void suivi(org.bukkit.entity.Entity j) {
        for (int d : new int[] { 0, 2 }) getServer().getScheduler().runTaskLater(this, () -> {
            if (!j.isValid()) return;
            var e = ((org.bukkit.craftbukkit.v1_8_R3.entity.CraftEntity) j).getHandle();
            EntityTrackerEntry t = ((WorldServer) e.world).tracker.trackedEntities.get(e.getId());
            if (t != null) t.c = 1;
        }, d);
    }

    // ---------- combats ----------

    Terrain chercher(Mode m, int joueurs) {
        List<Terrain> l = new ArrayList<>();
        for (Terrain t : terrains) if (!t.occupe && t.carte.type == m.carte) l.add(t);
        // À plusieurs, une grande carte : obligée en sumo (le petit ring n'est que pour deux), sinon s'il en
        // reste. Au Murder et au Prop Hunt, le manoir ne sort qu'à neuf.
        boolean sumo = m.carte == Carte.Type.SUMO, hika = m.carte == Carte.Type.HIKA, cache = m.carte == Carte.Type.MANOIR;
        if (joueurs > (sumo || hika ? 2 : cache ? 8 : 4) && (sumo || l.stream().anyMatch(t -> t.carte.grande))) l.removeIf(t -> !t.carte.grande);
        else if ((joueurs <= 2 && hika || joueurs <= 8 && cache) && l.stream().anyMatch(t -> !t.carte.grande)) l.removeIf(t -> t.carte.grande);
        Collections.shuffle(l, hasard);
        return l.isEmpty() ? null : l.get(0);
    }

    Combat lancer(Mode m, List<List<Player>> camps, boolean classe, int points) {
        if (!m.accepte(camps)) return null;
        Terrain t = chercher(m, camps.stream().mapToInt(List::size).sum());
        if (t == null) return null;
        if (m.roles != null) camps = m.roles.apply(camps, hasard);
        for (List<Player> c : camps) for (Player j : c) { attente.quitter(j, false); premiereCase(j); }
        rejouer.quitter(camps.stream().flatMap(List::stream).toList());
        Combat c = new Combat(this, m, t, camps, classe, points, false);
        enCours.add(c);
        c.commencer();
        return c;
    }

    // Pourquoi lancer() n'a rien lancé.
    String refus(Mode m, List<List<Player>> camps) { return m.accepte(camps) ? "§cToutes les arènes sont prises." : m.camarades ? "§c" + m.nom + " : " + Mode.GROUPE + " joueurs au plus." : "§c" + m.nom + " : " + (m.secret ? "de " + m.min + " à " + m.max + " joueurs" : m.max + " joueurs au plus") + (m.parEquipe > 1 ? ", par équipes de " + m.parEquipe : "") + "."; }

    Combat combatLibre(Mode m) { for (Combat c : enCours) if (c.libre && c.mode == m && c.etat != Combat.Etat.FINI) return c; return null; }

    void entrerLibre(Player j, Mode m) {
        if (!libre(j)) return;
        if (m.partie()) { attente.entrer(j, m, 0); return; }
        if (!m.libre()) { Texte.dire(j, "§c" + m.nom + " ne se joue pas en combat libre."); return; }
        attente.quitter(j, false);
        Combat c = combatLibre(m);
        if (c == null) {
            Terrain t = chercher(m, 8);
            if (t == null) { Texte.dire(j, "§cToutes les arènes sont prises."); return; }
            c = new Combat(this, m, t, List.of(), false, 0, true);
            enCours.add(c);
            c.commencer();
        }
        rejouer.quitter(List.of(j));
        premiereCase(j);
        c.entrerLibre(j);
        Texte.ligne(j, Texte.PREFIXE + "Combat libre : §b" + m.nom + " ", Texte.bouton("§c[Quitter]", "/spawn", "§7Revenir au lobby"));
        if (annonces.passe(j.getUniqueId())) for (Player x : Bukkit.getOnlinePlayers()) if (x != j && libre(x)) Texte.ligne(x, Texte.PREFIXE + "§b" + j.getName() + " §7est en combat libre §f" + m.nom + " ", Texte.bouton("§a[Rejoindre]", "/ffa " + m.id, "§7Entrer dans l'arène"));
    }

    // Au lobby, le papier « Rejouer » a pu être mis en main : un combat commence l'épée en main.
    static void premiereCase(Player j) { j.closeInventory(); j.getInventory().setHeldItemSlot(0); }

    void regarder(Player j, Combat c) {
        if (!libre(j) || c.etat == Combat.Etat.FINI) { Texte.dire(j, "§cCe combat est fini."); return; }
        attente.quitter(j, false);
        rejouer.quitter(List.of(j));
        c.regarder(j);
    }

    void auLobby(Player j) {
        Combat c = combats.remove(j.getUniqueId());
        if (c != null) c.partir(j, false);
        accueil.accueillir(j, true);
    }

    // ---------- entrées et sorties ----------

    // L'appli Cloudex suit les joueurs dans la console, à ces mots exacts.
    @EventHandler
    public void lieuArrivee(org.spigotmc.event.player.PlayerSpawnLocationEvent e) { e.setSpawnLocation(accueil.lieu()); }

    @EventHandler
    public void arrivee(PlayerJoinEvent e) {
        Player j = e.getPlayer();
        e.setJoinMessage(null);
        Bukkit.getLogger().info(j.getName() + " joined the game");
        for (Player x : Bukkit.getOnlinePlayers()) x.sendMessage("§a+ §f" + j.getName());
        fiche(j);
        accueil.accueillir(j, false);
        affichage.arrivee(j);
        Texte.titre(j, Texte.TITRE, "§7Clique avec la boussole pour jouer", 10, 50, 20);
        garde.prevenir(j);
        if (!fiche(j).vide()) garder(fiche(j));   // son pseudo a pu changer
    }

    @EventHandler(priority = EventPriority.LOWEST)
    public void sortie(PlayerQuitEvent e) {
        Player j = e.getPlayer();
        e.setQuitMessage(null);
        Bukkit.getLogger().info(j.getName() + " left the game");
        for (Player x : Bukkit.getOnlinePlayers()) if (x != j) x.sendMessage("§c- §f" + j.getName());
        Combat c = combats.remove(j.getUniqueId());
        if (c != null) c.partir(j, true);
        attente.quitter(j, true);    // son groupe perd sa place : le lui dire
        groupes.quitter(j);
        duels.oublier(j.getUniqueId());
        rejouer.quitter(List.of(j));
        accueil.oublier(j.getUniqueId());
        parkour.oublier(j.getUniqueId());
        affichage.depart(j);
        neuf(j);
    }

    // Ne devrait jamais servir (la mort est jouée sans mourir), sauf /kill.
    @EventHandler public void retour(PlayerRespawnEvent e) { e.setRespawnLocation(accueil.lieu()); Bukkit.getScheduler().runTask(this, () -> { if (e.getPlayer().isOnline()) auLobby(e.getPlayer()); }); }

    @EventHandler
    public void chat(AsyncPlayerChatEvent e) {
        String t = e.getMessage();
        Groupes.Groupe g = groupes.de(e.getPlayer());
        if (g != null && t.startsWith("@") && t.length() > 1) {
            e.setCancelled(true);
            String m = "§d" + e.getPlayer().getName() + " §8» §f" + t.substring(1).trim();
            Bukkit.getScheduler().runTask(this, () -> { for (Player x : g.joueurs()) if (!tait(e.getPlayer(), x)) x.sendMessage("§d§lGROUPE §8» §f" + m); });
            return;
        }
        e.setFormat("§b%1$s §8» §f%2$s");
        e.getRecipients().removeIf(x -> tait(e.getPlayer(), x));
    }

    // Rôles cachés : un mort (même revenu au lobby) ou un spectateur ne souffle rien à ceux qui jouent encore.
    boolean tait(Player de, Player a) {
        Combat c = combat(a);
        return c != null && c.mode.secret && c.etat == Combat.Etat.COURS && c.actif(a) != null && c.actif(de) == null && (c.membre(de) != null || combat(de) == c);
    }

    @EventHandler
    public void commande(org.bukkit.event.player.PlayerCommandPreprocessEvent e) {
        if (!e.getMessage().toLowerCase().matches("/(minecraft:|bukkit:)?(tell|msg|w|me)( .*)?") || Bukkit.getOnlinePlayers().stream().noneMatch(x -> tait(e.getPlayer(), x))) return;
        e.setCancelled(true);
        Texte.dire(e.getPlayer(), "§cPas de message privé tant que la partie n'est pas finie.");
    }

    // « save-all » de la 1.8 répond autrement que ce que l'appli attend pour envoyer le monde. Rien
    // d'autre à écrire : les arènes le sont à leur construction, les fiches au fil des combats.
    @EventHandler
    public void console(ServerCommandEvent e) {
        String c = e.getCommand().trim().toLowerCase();
        if (!c.startsWith("save-all")) return;
        e.setCancelled(true);
        journal.attendre();
        Bukkit.getLogger().info("Saved the game");
    }
}
