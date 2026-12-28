package com.cloudex.cloudex;

import com.google.gson.Gson;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Duration;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.HexFormat;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ConcurrentHashMap;
import net.kyori.adventure.key.Key;
import net.kyori.adventure.text.Component;
import net.kyori.adventure.text.TextComponent;
import net.kyori.adventure.text.event.ClickEvent;
import net.kyori.adventure.text.event.HoverEvent;
import net.kyori.adventure.text.format.NamedTextColor;
import net.kyori.adventure.text.format.TextDecoration;
import net.kyori.adventure.text.object.ObjectContents;
import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.command.Command;
import org.bukkit.command.CommandSender;
import org.bukkit.command.ConsoleCommandSender;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.AsyncPlayerPreLoginEvent;
import org.bukkit.event.inventory.InventoryCloseEvent;
import org.bukkit.event.player.PlayerJoinEvent;
import org.bukkit.event.player.PlayerQuitEvent;
import org.bukkit.event.server.ServerCommandEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.PlayerInventory;
import org.bukkit.inventory.meta.Damageable;
import org.bukkit.inventory.meta.EnchantmentStorageMeta;
import org.bukkit.inventory.meta.ItemMeta;
import org.bukkit.inventory.meta.Repairable;
import org.bukkit.plugin.java.JavaPlugin;

// Les repères du serveur dans le jeu : /reperes les liste, /repere ajouter <nom> note l'endroit où l'on est.
// Pas de guidage. Le code du serveur arrive par les variables CLOUDEX_*, jamais écrit dans
// le monde, qui voyage.
//
// Qui peut entrer : pour chaque joueur Java, le plugin demande au Worker (/direct/entree) si ce pseudo peut
// entrer depuis cette IP. Les connexions de ce PC et de la maison passent : elles viennent de chez l'hôte.
public final class Cloudex extends JavaPlugin implements Listener {
    // Ordre et icônes des types du Worker (TYPES_REPERE), comme les groupes du site.
    static final String[] TYPES = { "maison", "base", "portail", "hub", "ferme", "mine", "village", "autre" };
    static final Map<String, String> ICONES = Map.of(
        "maison", "item/oak_door", "base", "block/oak_planks", "portail", "block/obsidian", "hub", "block/crimson_nylium",
        "ferme", "item/wheat", "mine", "item/iron_pickaxe", "village", "item/emerald", "autre", "item/name_tag");
    static final Map<String, String> NOMS_TYPES = Map.of(
        "maison", "Maison", "base", "Base", "portail", "Portail", "hub", "Hub", "ferme", "Ferme", "mine", "Mine",
        "village", "Village", "autre", "Autre");
    static final Map<String, String> NOMS_DIMS = Map.of("the_nether", "Nether", "the_end", "End");

    final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(8)).build();
    final Map<UUID, Long> derniereDemande = new HashMap<>();
    // Pseudo + IP déjà entrés : si le Worker ne répond pas, ils passent quand même (7 jours, comme l'aiguilleur).
    final Map<String, Long> entres = new ConcurrentHashMap<>();
    static final long MEMOIRE_ENTREES = 7L * 24 * 3600 * 1000;
    // Entrent même si toutes les places sont prises : des robots ne laissent pas les joueurs du serveur dehors.
    final Set<String> habitues = ConcurrentHashMap.newKeySet();
    String worker, serveur, nom, site;
    volatile String code;
    Fermes fermes;
    Ia ia;
    Journal journal;

    @Override
    public void onEnable() {
        worker = System.getenv("CLOUDEX_WORKER");
        code = System.getenv("CLOUDEX_CODE");
        serveur = System.getenv("CLOUDEX_SERVEUR");
        nom = System.getenv("CLOUDEX_NOM");
        site = System.getenv("CLOUDEX_SITE");
        getServer().getPluginManager().registerEvents(this, this);
        // Minage fluide avec une pioche à Raccommodage : sans le Worker, sur tous les serveurs.
        getServer().getPluginManager().registerEvents(new Minage(this), this);
        // Réglages changés dans l'appli pendant que le serveur tourne.
        new Reglages(this).demarrer();
        // Inventaires en direct : aussi toutes les minutes (objets ramassés sans ouvrir d'inventaire).
        if (pret()) getServer().getScheduler().runTaskTimer(this, () -> { for (Player j : getServer().getOnlinePlayers()) inventaireBientot(j); }, 1200L, 1200L);
        if (pret()) getLogger().info("Repères de « " + nom + " » disponibles en jeu (/reperes).");
        if (pret()) { fermes = new Fermes(this); fermes.demarrer(); ia = new Ia(this); ia.demarrer(); journal = new Journal(this); journal.demarrer(); }
        // L'appli attend cette ligne avant d'ouvrir le serveur à Internet (connexion directe).
        if (pret()) getLogger().info("Garde de la connexion directe active.");
        else getLogger().info("Lancé sans l'appli Cloudex : /reperes ne sait pas où lire les repères.");
    }

    @Override
    public void onDisable() { if (ia != null) ia.arreter(); if (journal != null) journal.arreter(); }

    // Une liste de repères à jour (réponse du Worker) : les fermes la suivent.
    void reperesChanges(JsonObject r) {
        if (fermes != null && r != null && r.has("reperes")) getServer().getScheduler().runTask(this, () -> fermes.lire(r));
    }

    boolean pret() {
        return worker != null && code != null && serveur != null && !worker.isBlank() && !code.isBlank() && !serveur.isBlank();
    }

    @Override
    public boolean onCommand(CommandSender qui, Command commande, String alias, String[] args) {
        if (commande.getName().equals("cloudex-direct")) { commandeDirect(qui, args); return true; }
        if (!pret()) { qui.sendMessage(cloudex().append(gris("Repères indisponibles : le serveur n'a pas été lancé par l'appli."))); return true; }
        if (commande.getName().equals("reperes") || args.length == 0) { lister(qui); return true; }
        if (!(qui instanceof Player joueur)) { qui.sendMessage(gris("Seul un joueur peut noter un repère.")); return true; }
        if (args[0].equalsIgnoreCase("ajouter")) {
            String n = String.join(" ", java.util.Arrays.copyOfRange(args, 1, args.length)).trim();
            if (n.isEmpty()) { joueur.sendMessage(cloudex().append(gris("Donne un nom : /repere ajouter Ma base"))); return true; }
            ajouter(joueur, n.length() > 40 ? n.substring(0, 40) : n);
            return true;
        }
        // « /repere type <id> <type> » : les icônes cliquables qui suivent un ajout.
        if (args[0].equalsIgnoreCase("type") && args.length == 3) { changerType(joueur, args[1], args[2]); return true; }
        return false;
    }

    @Override
    public List<String> onTabComplete(CommandSender qui, Command commande, String alias, String[] args) {
        if (commande.getName().equals("repere") && args.length == 1 && "ajouter".startsWith(args[0].toLowerCase())) return List.of("ajouter");
        return List.of();
    }

    // ---------- liste ----------

    void lister(CommandSender qui) {
        if (tropTot(qui)) return;
        demander(null).whenComplete((r, erreur) -> {
            if (erreur != null || r == null || r.has("erreur") || !r.has("reperes")) {
                getLogger().warning("Repères pas lus : " + (erreur != null ? erreur : r));
                qui.sendMessage(cloudex().append(gris("Repères pas lus pour l'instant, réessaie dans un moment.")));
                return;
            }
            boolean icones = !sansIcones(qui);
            List<JsonObject> reperes = new ArrayList<>();
            for (JsonElement e : tableau(r, "reperes")) if (e.isJsonObject()) reperes.add(e.getAsJsonObject());
            reperes.sort(Comparator.comparingInt((JsonObject o) -> rangType(texte(o, "type"))).thenComparing(o -> texte(o, "nom").toLowerCase()));
            TextComponent.Builder m = Component.text();
            m.append(cloudex()).append(Component.text("Repères de ")).append(Component.text(nom == null ? serveur : nom, NamedTextColor.YELLOW));
            if (reperes.isEmpty()) m.append(Component.newline()).append(gris(" Aucun pour l'instant."));
            for (JsonObject o : reperes) m.append(Component.newline()).append(ligne(o, icones));
            m.append(Component.newline()).append(Component.text(" "))
                .append(Component.text("+ Noter ma position", NamedTextColor.AQUA, TextDecoration.UNDERLINED)
                    .clickEvent(ClickEvent.suggestCommand("/repere ajouter "))
                    .hoverEvent(HoverEvent.showText(gris("/repere ajouter <nom>"))));
            if (site != null && !site.isBlank())
                m.append(Component.text("   ")).append(Component.text("Voir la carte", NamedTextColor.GRAY, TextDecoration.UNDERLINED)
                    .clickEvent(ClickEvent.openUrl(site + "#carte")));
            qui.sendMessage(m.asComponent());
        });
    }

    Component ligne(JsonObject o, boolean icones) {
        String coords = texte(o, "x") + " " + (o.has("y") && !o.get("y").isJsonNull() ? texte(o, "y") + " " : "") + texte(o, "z");
        String dim = NOMS_DIMS.get(texte(o, "dim"));
        TextComponent.Builder survol = Component.text();
        String par = texte(o, "par");
        survol.append(par.isEmpty() ? Component.text(texte(o, "nom")) : Component.text("Noté par ").append(Component.text(par, NamedTextColor.YELLOW)));
        if (!texte(o, "note").isEmpty()) survol.append(Component.newline()).append(Component.text(texte(o, "note"), NamedTextColor.WHITE));
        survol.append(Component.newline()).append(gris("Clic : copier les coordonnées"));
        TextComponent.Builder l = Component.text().content(" ");
        if (icones) l.append(icone(texte(o, "type"))).append(Component.text(" "));
        l.append(Component.text(texte(o, "nom"), NamedTextColor.WHITE)).append(Component.text("  "))
            .append(gris((dim == null ? "" : dim + " ") + coords));
        return l.asComponent().clickEvent(ClickEvent.copyToClipboard(coords)).hoverEvent(HoverEvent.showText(survol.asComponent()));
    }

    // ---------- ajout ----------

    void ajouter(Player joueur, String n) {
        if (tropTot(joueur)) return;
        // Quinze repères d'affilée par connexion, puis un par minute : changer de pseudo n'en donne pas quinze de plus.
        if (tropDe("repères " + box(joueur.getAddress().getAddress()), 60_000, 15)) { joueur.sendMessage(cloudex().append(gris("Beaucoup de repères d'un coup : réessaie dans une minute."))); return; }
        Location p = joueur.getLocation();
        JsonObject repere = new JsonObject();
        repere.addProperty("nom", n);
        repere.addProperty("type", "autre");
        repere.addProperty("dim", dimension(p.getWorld()));
        repere.addProperty("x", p.getBlockX());
        repere.addProperty("y", p.getBlockY());
        repere.addProperty("z", p.getBlockZ());
        JsonObject corps = corps("ajouter", joueur);
        corps.add("repere", repere);
        demander(corps).whenComplete((r, erreur) -> {
            if (erreur != null || r == null || !vrai(r, "ok")) { refus(joueur, "Repère pas noté", r, erreur); return; }
            reperesChanges(r);
            // Le Worker ajoute à la fin : le dernier de ce nom et de cette place est le nôtre.
            JsonObject note = null;
            for (JsonElement e : tableau(r, "reperes"))
                if (e.isJsonObject() && texte(e.getAsJsonObject(), "nom").equals(n) && texte(e.getAsJsonObject(), "x").equals(String.valueOf(p.getBlockX()))
                    && texte(e.getAsJsonObject(), "z").equals(String.valueOf(p.getBlockZ()))) note = e.getAsJsonObject();
            TextComponent.Builder m = Component.text().append(cloudex());
            if (!sansIcones(joueur)) m.append(icone("autre")).append(Component.text(" "));
            m.append(Component.text(n, NamedTextColor.YELLOW)).append(Component.text(" noté ici."));
            m.append(Component.newline()).append(gris(" Il apparaît dans l'appli et sur le site."));
            if (note != null && !sansIcones(joueur)) {
                m.append(Component.newline()).append(gris(" Icône : "));
                for (String t : TYPES)
                    m.append(icone(t).clickEvent(ClickEvent.runCommand("/repere type " + texte(note, "id") + " " + t))
                        .hoverEvent(HoverEvent.showText(Component.text(NOMS_TYPES.get(t))))).append(Component.text(" "));
            }
            joueur.sendMessage(m.asComponent());
        });
    }

    void changerType(Player joueur, String id, String type) {
        if (!ICONES.containsKey(type) || tropTot(joueur)) return;
        demander(null).thenCompose(r -> {
            JsonObject trouve = null;
            for (JsonElement e : tableau(r, "reperes")) if (e.isJsonObject() && texte(e.getAsJsonObject(), "id").equals(id)) trouve = e.getAsJsonObject();
            if (trouve == null) return CompletableFuture.completedFuture((JsonObject) null);
            // Le repère d'un autre se change sur le site.
            if (!texte(trouve, "par").equalsIgnoreCase(joueur.getName()) && !joueur.isOp()) {
                JsonObject non = new JsonObject();
                non.addProperty("erreur", "auteur");
                return CompletableFuture.completedFuture(non);
            }
            JsonObject repere = trouve;
            repere.addProperty("type", type);
            JsonObject corps = corps("modifier", joueur);
            if (!texte(repere, "par").isEmpty()) corps.addProperty("par", texte(repere, "par"));   // « Noté par » reste l'auteur
            corps.add("repere", repere);
            return demander(corps).thenApply(x -> { x.add("_repere", repere); return x; });
        }).whenComplete((r, erreur) -> {
            if (erreur != null || r == null || !vrai(r, "ok")) { refus(joueur, "Icône pas changée", r, erreur); return; }
            reperesChanges(r);
            JsonObject o = r.getAsJsonObject("_repere");
            joueur.sendMessage(Component.text().append(cloudex()).append(sansIcones(joueur) ? Component.empty() : icone(type).append(Component.text(" "))).append(Component.text(texte(o, "nom"), NamedTextColor.YELLOW))
                .append(Component.text(" : " + NOMS_TYPES.get(type).toLowerCase() + ".")).asComponent());
        });
    }

    void refus(CommandSender qui, String quoi, JsonObject r, Throwable erreur) {
        String e = r == null ? "" : texte(r, "erreur");
        getLogger().warning(quoi + " : " + (erreur != null ? erreur : r == null ? "repère introuvable" : r));
        qui.sendMessage(cloudex().append(gris(e.equals("auteur") ? "Ce repère est à un autre joueur : change-le sur le site." : e.equals("trop") ? "Déjà 200 repères : efface-en un sur le site d'abord."
            : "Repère pas noté pour l'instant, réessaie dans un moment.")));
    }

    // ---------- bascule vers la connexion directe ----------
    //
    // L'appli tape « cloudex-direct <ip> <port> » dans la console quand le Worker a vu le serveur joignable à
    // cette adresse (« cloudex-direct fin » quand il ne l'est plus). Le plugin y transfère (Minecraft
    // 1.20.5+) les joueurs Java arrivés par le relais : adresse 127.0.0.1 et nom tapé qui n'est pas
    // localhost. Un joueur qui arrive l'est pendant la configuration, sinon il chargerait le monde deux fois.
    // Prudence : ce PC doit joindre lui-même l'adresse de la box, sinon l'hôte serait coupé ; un joueur qui
    // revient par le relais sans être arrivé en direct n'est plus transféré pendant 10 minutes.

    volatile String directIp;
    volatile int directPort;
    // Une commande plus récente (ou « fin ») l'emporte sur un test de route encore en cours.
    final java.util.concurrent.atomic.AtomicInteger generationDirect = new java.util.concurrent.atomic.AtomicInteger();
    // Pseudo -> heure du dernier transfert pas encore suivi d'une arrivée en direct.
    final Map<String, Long> transferes = new ConcurrentHashMap<>();
    static final long ATTENTE_RETRANSFERT = 10L * 60 * 1000;

    void commandeDirect(CommandSender qui, String[] args) {
        if (!(qui instanceof ConsoleCommandSender)) return;
        int generation = generationDirect.incrementAndGet();
        if (args.length == 1 && args[0].equals("fin")) { directIp = null; getLogger().info("Connexion directe finie : plus de bascule."); return; }
        if (args.length != 2 || !args[0].matches("[0-9.]{7,15}") || !args[1].matches("\\d{1,5}")) return;
        String ip = args[0];
        int port = Integer.parseInt(args[1]);
        directIp = null;
        getServer().getScheduler().runTaskAsynchronously(this, () -> {
            try (Socket s = new Socket()) {
                s.connect(new InetSocketAddress(ip, port), 3000);
            } catch (Exception e) {
                getLogger().info("Pas de bascule vers la connexion directe : ce PC ne joint pas " + ip + ":" + port + " (" + e.getMessage() + ").");
                return;
            }
            getServer().getScheduler().runTask(this, () -> {
                if (generation != generationDirect.get()) return;
                // Le port d'abord : la configuration (autre fil) lit l'IP puis le port.
                directPort = port;
                directIp = ip;
                int n = 0;
                for (Player j : getServer().getOnlinePlayers()) {
                    if (!parLeRelais(j.getAddress(), j.getVirtualHost()) || sansIcones(j) || !aTransferer(j.getName())) continue;
                    getLogger().info(j.getName() + " passe sur la connexion directe.");
                    j.transfer(ip, port);
                    n++;
                }
                getLogger().info("Connexion directe : " + n + " joueur(s) basculé(s) depuis le relais.");
            });
        });
    }

    // Avant le chargement du monde : un seul écran « Transfert », puis le monde, chargé une fois.
    @EventHandler
    public void configuration(io.papermc.paper.event.connection.configuration.AsyncPlayerConnectionConfigureEvent e) {
        var c = e.getConnection();
        var profil = c.getProfile();
        String pseudo = profil.getName();
        if (pseudo == null) return;
        InetSocketAddress adresse = c.getClientAddress();
        if (!parLeRelais(adresse, c.getVirtualHost())) {
            // Arrivé en direct (ou de chez l'hôte) : sa route vers la box passe, le prochain passage par
            // le relais sera de nouveau transféré.
            if (adresse != null && adresse.getAddress() != null && !adresse.getAddress().isLoopbackAddress()) transferes.remove(pseudo.toLowerCase());
            return;
        }
        String ip = directIp;
        int port = directPort;
        // Joueurs Bedrock (Floodgate : pseudo en « . », UUID sans partie haute) : pas de transfert.
        if (ip == null || !getServer().isAcceptingTransfers() || pseudo.startsWith(".")
            || (profil.getId() != null && profil.getId().getMostSignificantBits() == 0) || !aTransferer(pseudo)) return;
        getLogger().info(pseudo + " passe sur la connexion directe.");
        c.transfer(ip, port);
    }

    // Note le transfert ; faux si le dernier n'a pas abouti il y a moins de 10 minutes.
    boolean aTransferer(String pseudo) {
        String cle = pseudo.toLowerCase();
        long maintenant = System.currentTimeMillis();
        Long avant = transferes.get(cle);
        if (avant != null && maintenant - avant < ATTENTE_RETRANSFERT) return false;
        transferes.put(cle, maintenant);
        return true;
    }

    static boolean parLeRelais(InetSocketAddress a, InetSocketAddress h) {
        if (a == null || a.getAddress() == null || !a.getAddress().isLoopbackAddress()) return false;
        if (h == null) return false;
        String nom = h.getHostString().toLowerCase().replaceAll("\\.$", "");
        return !(nom.isEmpty() || nom.equals("localhost") || nom.startsWith("127.") || nom.equals("::1") || nom.matches("[0-9.]+"));
    }

    // ---------- qui peut entrer (connexion directe) ----------

    @EventHandler(priority = EventPriority.LOWEST)
    public void avantConnexion(AsyncPlayerPreLoginEvent e) {
        if (!pret() || e.getLoginResult() != AsyncPlayerPreLoginEvent.Result.ALLOWED) return;
        InetAddress a = e.getAddress();
        habitues.add(e.getName());
        if (a == null || a.isLoopbackAddress() || a.isSiteLocalAddress() || a.isLinkLocalAddress() || a.isAnyLocalAddress()) return;
        if (a instanceof Inet6Address && (a.getAddress()[0] & 0xfe) == 0xfc) return;   // IPv6 privée (fc00::/7)
        String ip = a.getHostAddress().replaceAll("%.*$", "");
        String pseudo = e.getName();
        boolean habitue = habitues.remove(pseudo);
        if (tropDe(box(a), 5000, 20)) { e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, messageGarde("erreur")); return; }
        // Joueurs Bedrock (Floodgate) : reconnus à l'identifiant tiré du compte Xbox (00000000-0000-0000-…), pas au seul
        // « . », qu'un client Java peut prendre. Refusés si le Worker le dit, sinon l'appli les vérifie à leur arrivée.
        boolean bedrock = pseudo.startsWith(".") && e.getUniqueId().getMostSignificantBits() == 0;
        String cle = pseudo.toLowerCase(Locale.ROOT) + "|" + ip;
        String raison;
        JsonObject dit = null;
        try {
            JsonObject c = new JsonObject();
            c.addProperty("pseudo", pseudo);
            c.addProperty("ip", ip);
            // L'adresse tapée par le joueur : un robot vise l'IP nue de la box, le Worker le refuse.
            c.addProperty("nom", e.getHostname() == null ? "" : e.getHostname());
            c.addProperty("verifie", getServer().getOnlineMode());
            if (bedrock) c.addProperty("bedrock", true);
            HttpResponse<String> r = appeler("/direct/entree", c, 8).get();
            // Un refus, ou un code qui n'a plus cours, n'est pas une panne : l'entrée d'avant ne compte plus.
            if (r.statusCode() == 401) entres.clear();
            JsonElement j = JsonParser.parseString(r.body());
            if (r.statusCode() >= 500 || !j.isJsonObject()) throw new IllegalStateException("réponse " + r.statusCode());
            JsonObject o = j.getAsJsonObject();
            // « provisoire » : le Worker n'avait pas encore la liste.
            if (vrai(o, "entre")) { if (vrai(o, "habitue")) habitues.add(pseudo); if (!vrai(o, "provisoire")) entres.put(cle, System.currentTimeMillis()); return; }
            raison = texte(o, "raison");
            if (raison.isEmpty()) throw new IllegalStateException("réponse " + o);
            entres.remove(cle);
            if (o.has("message") && o.get("message").isJsonObject()) dit = o.getAsJsonObject("message");
        } catch (Exception ex) {
            if (bedrock) return;
            Long avant = entres.get(cle);
            if (avant != null && System.currentTimeMillis() - avant < MEMOIRE_ENTREES) { if (habitue) habitues.add(pseudo); return; }
            getLogger().warning("Connexion de " + pseudo + " pas vérifiée : " + ex.getMessage());
            raison = "erreur";
        }
        getLogger().info(pseudo + " n'est pas entré : " + (dit == null ? raison : texte(dit, "titre")) + ".");
        e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, dit == null ? messageGarde(raison) : Component.text()
            .append(Component.text(texte(dit, "titre"), NamedTextColor.YELLOW)).append(Component.text("\n\n" + texte(dit, "texte"), NamedTextColor.WHITE))
            .append(Component.text("\n\n" + texte(dit, "faire"), NamedTextColor.GREEN)).asComponent());
    }

    // Au double des places, plus personne : ce PC doit tenir.
    @EventHandler
    public void plein(io.papermc.paper.event.player.PlayerServerFullCheckEvent e) {
        if (!e.isAllowed() && habitues.contains(e.getPlayerProfile().getName()) && getServer().getOnlinePlayers().size() < 2 * getServer().getMaxPlayers()) e.allow(true);
    }

    // Expulsé ou banni (l'appli le tape dans la console) : son entrée d'avant ne compte plus.
    @EventHandler
    public void console(ServerCommandEvent e) {
        String[] c = e.getCommand().trim().toLowerCase(Locale.ROOT).split("\\s+");
        if (c.length > 1 && c[0].matches("/?(minecraft:)?(kick|ban)")) entres.keySet().removeIf(x -> x.startsWith(c[1] + "|"));
    }

    // Une box : son adresse, ou son /64 en IPv6 (comme prefixeIp du Worker).
    static String box(InetAddress a) { return a instanceof Inet6Address ? HexFormat.of().formatHex(a.getAddress(), 0, 8) : a.getHostAddress(); }

    // « nombre » fois d'affilée, puis une fois toutes les « ecart » millisecondes.
    final Map<Object, Long> cadences = new HashMap<>();
    boolean tropDe(Object qui, long ecart, int nombre) {
        long t = System.nanoTime() / 1_000_000;
        synchronized (cadences) {
            cadences.values().removeIf(x -> x <= t);
            long j = cadences.getOrDefault(qui, t) + ecart;
            if (j - t > ecart * nombre) return true;
            cadences.put(qui, j);
            return false;
        }
    }

    // Le code change pendant que le serveur tourne : l'appli range le nouveau dans ce fichier, hors du monde. Vrai : le code
    // n'est plus celui que le Worker vient de refuser.
    boolean reprendreCode(String refuse) {
        String f = System.getenv("CLOUDEX_CODE_FICHIER");
        if (f == null || f.isBlank()) return false;
        try {
            String neuf = java.nio.file.Files.readString(java.nio.file.Path.of(f)).trim();
            if (neuf.isEmpty() || neuf.equals(refuse)) return false;
            code = neuf;
            return true;
        } catch (IOException e) { return false; }
    }

    // Le Worker rédige les refus (messageEntree) ; ceux-ci servent quand il ne répond pas, ou s'il est plus ancien.
    Component messageGarde(String raison) {
        String n = nom == null ? serveur : nom;
        return switch (raison) {
            case "refuse" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nTu ne peux pas rejoindre ce serveur.")).asComponent();
            case "erreur" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nImpossible de vérifier ta connexion pour le moment.\nRéessaie dans une minute.")).asComponent();
            case "plein" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nTrop de nouveaux joueurs depuis ta connexion aujourd'hui.\nRéessaie demain.")).asComponent();
            case "adresse" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nConnecte-toi avec l'adresse du serveur\n(celle que tes potes t'ont donnée).")).asComponent();
            default -> Component.text().append(Component.text("Ce pseudo est déjà pris sur " + n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nUn joueur de ce serveur joue déjà avec ce pseudo, depuis une autre connexion."))
                .append(gris("\n\nC'est toi ? Ouvre l'appli Cloudex sur cette connexion,\navec le code du serveur, puis reconnecte-toi.")).asComponent();
        };
    }

    // ---------- inventaire en direct ----------
    // Pour la fiche d'un joueur et l'enclume de l'Utilitaire : envoyé au Worker (/inventaire) 2 s après la
    // fermeture d'un inventaire, à l'arrivée, au départ et chaque minute, seulement s'il a changé.
    final Map<UUID, String> dernierInventaire = new ConcurrentHashMap<>();
    final Set<UUID> inventairePrevu = new HashSet<>();

    @EventHandler
    public void fermeture(InventoryCloseEvent e) { if (e.getPlayer() instanceof Player j) inventaireBientot(j); }

    @EventHandler
    public void arriveeInventaire(PlayerJoinEvent e) { inventaireBientot(e.getPlayer()); }

    @EventHandler
    public void depart(PlayerQuitEvent e) { envoyerInventaire(e.getPlayer()); dernierInventaire.remove(e.getPlayer().getUniqueId()); }

    void inventaireBientot(Player j) {
        if (!pret() || !inventairePrevu.add(j.getUniqueId())) return;
        getServer().getScheduler().runTaskLater(this, () -> {
            inventairePrevu.remove(j.getUniqueId());
            if (j.isOnline()) envoyerInventaire(j);
        }, 40L);
    }

    void envoyerInventaire(Player j) {
        if (!pret()) return;
        JsonObject c = new JsonObject();
        c.addProperty("uuid", j.getUniqueId().toString());
        c.addProperty("nom", j.getName());
        PlayerInventory inv = j.getInventory();
        JsonArray liste = new JsonArray();
        for (int i = 0; i < 36; i++) { JsonObject o = objet(inv.getItem(i)); if (o != null) { o.addProperty("slot", i); liste.add(o); } }
        c.add("inventaire", liste);
        JsonObject equipement = new JsonObject();
        ajouter(equipement, "head", inv.getHelmet()); ajouter(equipement, "chest", inv.getChestplate());
        ajouter(equipement, "legs", inv.getLeggings()); ajouter(equipement, "feet", inv.getBoots());
        ajouter(equipement, "offhand", inv.getItemInOffHand());
        c.add("equipement", equipement);
        // Le coffre de l'Ender reste privé (comme sur la page du serveur) : jamais envoyé.
        String texte = new Gson().toJson(c);
        if (texte.equals(dernierInventaire.get(j.getUniqueId()))) return;
        dernierInventaire.put(j.getUniqueId(), texte);
        // L'heure d'envoi : le Worker garde le plus récent si deux envois se croisent.
        c.addProperty("envoi", System.currentTimeMillis());
        appeler("/inventaire", c, 15).whenComplete((r, erreur) -> {
            // Perdu ou Worker en panne : renvoyé au prochain changement (ou dans la minute). Refusé (4xx) : pas
            // renvoyé tant que l'inventaire ne change pas.
            if (erreur != null || r.statusCode() >= 500) dernierInventaire.remove(j.getUniqueId());
        });
    }

    static void ajouter(JsonObject equipement, String place, ItemStack p) { JsonObject o = objet(p); if (o != null) equipement.add(place, o); }

    // Une pile comme objetPublic du Worker : id, nombre, nom donné, enchantements, usure, pénalité d'enclume.
    static JsonObject objet(ItemStack p) {
        if (p == null || p.getType().isAir()) return null;
        JsonObject o = new JsonObject();
        o.addProperty("id", p.getType().getKey().getKey());
        o.addProperty("n", p.getAmount());
        ItemMeta m = p.getItemMeta();
        if (m == null) return o;
        if (m.hasDisplayName()) o.addProperty("nom", net.kyori.adventure.text.serializer.plain.PlainTextComponentSerializer.plainText().serialize(m.displayName()));
        JsonArray ench = new JsonArray();
        var niveaux = m instanceof EnchantmentStorageMeta l ? l.getStoredEnchants() : m.getEnchants();
        niveaux.forEach((e, n) -> { JsonArray x = new JsonArray(); x.add(e.getKey().getKey()); x.add(n); ench.add(x); });
        if (!ench.isEmpty()) o.add("ench", ench);
        if (m instanceof Damageable d && d.hasDamage() && d.getDamage() > 0) {
            o.addProperty("degats", d.getDamage());
            if (d.hasMaxDamage()) o.addProperty("max", d.getMaxDamage()); else o.addProperty("max", p.getType().getMaxDurability());
        }
        if (m instanceof Repairable r && r.hasRepairCost() && r.getRepairCost() > 0) o.addProperty("repare", r.getRepairCost());
        return o;
    }

    // ---------- Worker ----------

    JsonObject corps(String action, Player joueur) {
        JsonObject c = new JsonObject();
        c.addProperty("action", action);
        c.addProperty("id", serveur);
        c.addProperty("par", joueur.getName());
        return c;
    }

    // Tout appel au Worker passe par ici : un code qui vient de changer est repris, et la demande refaite une fois. corps null : GET.
    CompletableFuture<HttpResponse<String>> appeler(String chemin, JsonObject corps, int secondes) {
        String envoye = code;
        return envoyer(chemin, corps, secondes, envoye).thenCompose(r ->
            r.statusCode() == 401 && reprendreCode(envoye) ? envoyer(chemin, corps, secondes, code) : CompletableFuture.completedFuture(r));
    }

    private CompletableFuture<HttpResponse<String>> envoyer(String chemin, JsonObject corps, int secondes, String code) {
        HttpRequest.Builder b = HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + chemin))
            .timeout(Duration.ofSeconds(secondes)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur);
        if (corps == null) b.GET();
        else b.header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(new Gson().toJson(corps)));
        return http.sendAsync(b.build(), HttpResponse.BodyHandlers.ofString());
    }

    CompletableFuture<JsonObject> demander(JsonObject corps) {
        return appeler("/reperes", corps, 15).thenApply(r -> {
            JsonElement e = JsonParser.parseString(r.body());
            if (!e.isJsonObject() || r.statusCode() >= 500) throw new IllegalStateException("réponse " + r.statusCode());
            return e.getAsJsonObject();
        });
    }

    // Une demande par seconde et par joueur au plus : le Worker n'est pas un chat.
    boolean tropTot(CommandSender qui) {
        if (!(qui instanceof Player j)) return false;
        long maintenant = System.currentTimeMillis();
        Long avant = derniereDemande.get(j.getUniqueId());
        if (avant != null && maintenant - avant < 1000) { j.sendMessage(cloudex().append(gris("Une seconde…"))); return true; }
        derniereDemande.put(j.getUniqueId(), maintenant);
        return false;
    }

    // ---------- outils ----------

    // Joueur Bedrock ou console : les icônes du chat ne s'affichent pas. Sans Floodgate, un UUID de Bedrock
    // commence par 64 bits à zéro.
    static boolean sansIcones(CommandSender qui) {
        if (!(qui instanceof Player j)) return true;
        try {
            Class<?> api = Class.forName("org.geysermc.floodgate.api.FloodgateApi");
            Object instance = api.getMethod("getInstance").invoke(null);
            return (Boolean) api.getMethod("isFloodgatePlayer", UUID.class).invoke(instance, j.getUniqueId());
        } catch (ReflectiveOperationException | LinkageError e) {
            return j.getUniqueId().getMostSignificantBits() == 0;
        }
    }

    static String dimension(World w) {
        return switch (w.getEnvironment()) { case NETHER -> "the_nether"; case THE_END -> "the_end"; default -> "overworld"; };
    }

    static int rangType(String t) {
        for (int i = 0; i < TYPES.length; i++) if (TYPES[i].equals(t)) return i;
        return TYPES.length;
    }

    // Les textures d'objets sont dans l'atlas « items », celles de blocs dans « blocks ».
    static Component icone(String type) {
        String sprite = ICONES.getOrDefault(type, ICONES.get("autre"));
        Key atlas = Key.key(sprite.startsWith("item/") ? "items" : "blocks");
        return Component.object(ObjectContents.sprite(atlas, Key.key(sprite)));
    }

    // « asComponent() », jamais « build() », dont la signature change entre Paper 26.1 et 26.2 : la garde ne refuserait plus personne.
    static Component cloudex() {
        return Component.text().append(Component.text("[Cloudex] ", NamedTextColor.GOLD)).asComponent();
    }

    static Component gris(String t) {
        return Component.text(t, NamedTextColor.GRAY);
    }

    static JsonArray tableau(JsonObject o, String cle) {
        return o != null && o.has(cle) && o.get(cle).isJsonArray() ? o.getAsJsonArray(cle) : new JsonArray();
    }

    static String texte(JsonObject o, String cle) {
        return o != null && o.has(cle) && !o.get(cle).isJsonNull() ? o.get(cle).getAsString() : "";
    }

    static boolean vrai(JsonObject o, String cle) {
        return o != null && o.has(cle) && o.get(cle).isJsonPrimitive() && o.get(cle).getAsBoolean();
    }
}
