package com.cloudex.cloudex;

import com.google.gson.Gson;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Duration;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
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
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.PlayerInventory;
import org.bukkit.inventory.meta.Damageable;
import org.bukkit.inventory.meta.EnchantmentStorageMeta;
import org.bukkit.inventory.meta.ItemMeta;
import org.bukkit.inventory.meta.Repairable;
import org.bukkit.plugin.java.JavaPlugin;

// Les repères du serveur (notés dans l'appli ou sur le site) dans le jeu : /reperes les liste dans
// le chat, /repere ajouter <nom> note l'endroit où l'on est. Pas de guidage (choix de nouss,
// 14/12/2026 : les coordonnées suffisent). Le plugin ne parle qu'au Worker survie-gifi (route
// /reperes), avec le code du serveur que l'appli lui passe au lancement (variables CLOUDEX_*) :
// rien n'est écrit dans le monde, qui voyage chez chacun.
//
// Qui peut entrer, en connexion directe (15/12/2026) : un joueur Java qui arrive chez l'hôte sans
// passer par le relais (SRV vers la box de l'hôte) n'a pas croisé l'aiguilleur. Le plugin pose donc
// au Worker la même question (/direct/entree : ce pseudo, depuis cette IP ?) et refuse avec les
// mêmes messages. Les connexions de ce PC, de la maison ou par le relais (rathole : 127.0.0.1) ont
// déjà été vérifiées ou viennent de chez l'hôte : elles passent.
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
    String worker, code, serveur, nom, site;
    Fermes fermes;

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
        // Inventaires en direct : aussi toutes les minutes (objets ramassés sans ouvrir d'inventaire).
        if (pret()) getServer().getScheduler().runTaskTimer(this, () -> { for (Player j : getServer().getOnlinePlayers()) inventaireBientot(j); }, 1200L, 1200L);
        if (pret()) getLogger().info("Repères de « " + nom + " » disponibles en jeu (/reperes).");
        if (pret()) { fermes = new Fermes(this); fermes.demarrer(); }
        // L'appli attend cette ligne avant d'ouvrir le serveur à Internet (connexion directe).
        if (pret()) getLogger().info("Garde de la connexion directe active.");
        else getLogger().info("Lancé sans l'appli Cloudex : /reperes ne sait pas où lire les repères.");
    }

    @Override
    public void onDisable() {
        if (fermes != null) fermes.arreter();
    }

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
        demander("GET", null).whenComplete((r, erreur) -> {
            if (erreur != null || r == null || r.has("erreur") || !r.has("reperes")) {
                if (erreur != null) getLogger().warning("Repères pas lus : " + erreur);
                else getLogger().warning("Repères pas lus : " + r);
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
            qui.sendMessage(m.build());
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
        return l.build().clickEvent(ClickEvent.copyToClipboard(coords)).hoverEvent(HoverEvent.showText(survol.build()));
    }

    // ---------- ajout ----------

    void ajouter(Player joueur, String n) {
        if (tropTot(joueur)) return;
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
        demander("POST", corps).whenComplete((r, erreur) -> {
            if (erreur != null) getLogger().warning("Repère pas noté : " + erreur);
            if (erreur != null || r == null || !vrai(r, "ok")) { refus(joueur, r); return; }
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
            joueur.sendMessage(m.build());
        });
    }

    void changerType(Player joueur, String id, String type) {
        if (!ICONES.containsKey(type) || tropTot(joueur)) return;
        demander("GET", null).thenCompose(r -> {
            JsonObject trouve = null;
            for (JsonElement e : tableau(r, "reperes")) if (e.isJsonObject() && texte(e.getAsJsonObject(), "id").equals(id)) trouve = e.getAsJsonObject();
            if (trouve == null) return CompletableFuture.completedFuture((JsonObject) null);
            JsonObject repere = trouve;
            repere.addProperty("type", type);
            JsonObject corps = corps("modifier", joueur);
            if (!texte(repere, "par").isEmpty()) corps.addProperty("par", texte(repere, "par"));   // « Noté par » reste l'auteur
            corps.add("repere", repere);
            return demander("POST", corps).thenApply(x -> { x.add("_repere", repere); return x; });
        }).whenComplete((r, erreur) -> {
            if (erreur != null) getLogger().warning("Icône pas changée : " + erreur);
            if (erreur != null || r == null || !vrai(r, "ok")) { refus(joueur, r); return; }
            reperesChanges(r);
            JsonObject o = r.getAsJsonObject("_repere");
            joueur.sendMessage(Component.text().append(cloudex()).append(sansIcones(joueur) ? Component.empty() : icone(type).append(Component.text(" "))).append(Component.text(texte(o, "nom"), NamedTextColor.YELLOW))
                .append(Component.text(" : " + NOMS_TYPES.get(type).toLowerCase() + ".")).build());
        });
    }

    void refus(CommandSender qui, JsonObject r) {
        String e = r == null ? "" : texte(r, "erreur");
        getLogger().warning("Repère pas noté : " + (r == null ? "pas de réponse du Worker" : r));
        qui.sendMessage(cloudex().append(gris(e.equals("trop") ? "Déjà 200 repères : efface-en un sur le site d'abord."
            : "Repère pas noté pour l'instant, réessaie dans un moment.")));
    }

    // ---------- plus de bascule vers la connexion directe (20/12/2026) ----------
    //
    // Du 18 au 20/12, le plugin transférait vers la connexion directe (transfert de Minecraft) les joueurs
    // arrivés par le relais. Choix de nouss : l'écran « Transfert » ne doit jamais apparaître. Un joueur
    // arrivé par le relais y reste ; ceux dont le jeu suit le SRV arrivent en direct d'eux-mêmes.
    // L'appli tape encore « cloudex-direct … » dans la console : la commande reste, sans effet.

    void commandeDirect(CommandSender qui, String[] args) { }

    // ---------- qui peut entrer (connexion directe) ----------

    @EventHandler(priority = EventPriority.LOWEST)
    public void avantConnexion(AsyncPlayerPreLoginEvent e) {
        if (!pret() || e.getLoginResult() != AsyncPlayerPreLoginEvent.Result.ALLOWED) return;
        InetAddress a = e.getAddress();
        if (a == null || a.isLoopbackAddress() || a.isSiteLocalAddress() || a.isLinkLocalAddress() || a.isAnyLocalAddress()) return;
        if (a instanceof Inet6Address && (a.getAddress()[0] & 0xfe) == 0xfc) return;   // IPv6 privée (fc00::/7)
        String ip = a.getHostAddress().replaceAll("%.*$", "");
        String pseudo = e.getName();
        // Joueurs Bedrock (Floodgate, pseudo en « . ») : l'appli qui héberge les vérifie déjà.
        if (pseudo.startsWith(".")) return;
        String cle = pseudo.toLowerCase() + "|" + ip;
        String raison;
        try {
            JsonObject c = new JsonObject();
            c.addProperty("pseudo", pseudo);
            c.addProperty("ip", ip);
            HttpRequest req = HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + "/direct/entree"))
                .timeout(Duration.ofSeconds(8)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur)
                .header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(new Gson().toJson(c))).build();
            HttpResponse<String> r = http.send(req, HttpResponse.BodyHandlers.ofString());
            JsonElement j = JsonParser.parseString(r.body());
            if (r.statusCode() >= 500 || !j.isJsonObject()) throw new IllegalStateException("réponse " + r.statusCode());
            JsonObject o = j.getAsJsonObject();
            if (vrai(o, "entre")) { entres.put(cle, System.currentTimeMillis()); return; }
            raison = texte(o, "raison");
            if (raison.isEmpty()) throw new IllegalStateException("réponse " + o);
        } catch (Exception ex) {
            Long avant = entres.get(cle);
            if (avant != null && System.currentTimeMillis() - avant < MEMOIRE_ENTREES) return;
            getLogger().warning("Connexion de " + pseudo + " pas vérifiée : " + ex.getMessage());
            raison = "erreur";
        }
        getLogger().info(pseudo + " refusé en connexion directe (" + raison + ").");
        e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, messageGarde(raison));
    }

    // Les messages de l'aiguilleur du relais (relais/aiguilleur.mjs, messageGarde), mot pour mot.
    Component messageGarde(String raison) {
        String n = nom == null ? serveur : nom;
        Component appli = gris("\n\nTu as l'appli ? Ouvre-la avec le code du serveur, puis reconnecte-toi.");
        Component accepter = Component.text("Accepter", NamedTextColor.GREEN);
        return switch (raison) {
            case "attente" -> Component.text().append(Component.text("Ta demande attend toujours (" + n + ")", NamedTextColor.YELLOW))
                .append(Component.text("\n\nPersonne ne l'a encore acceptée.\nDemande à un pote qui a l'appli Cloudex d'appuyer sur "))
                .append(accepter).append(Component.text(",\npuis reconnecte-toi.")).append(appli).build();
            case "refuse" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nTa demande pour rejoindre ce serveur a été refusée.")).build();
            case "erreur" -> Component.text().append(Component.text(n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nImpossible de vérifier ta connexion pour le moment.\nRéessaie dans une minute.")).build();
            default -> Component.text().append(Component.text("Demande envoyée à " + n, NamedTextColor.YELLOW))
                .append(Component.text("\n\nTu n'es pas encore sur la liste de ce serveur.\nDemande à un pote qui a l'appli Cloudex d'appuyer sur "))
                .append(accepter).append(Component.text(",\npuis reconnecte-toi.")).append(appli).build();
        };
    }

    // ---------- inventaire en direct ----------
    // La fiche d'un joueur sur le site et l'enclume de l'Utilitaire montrent son inventaire et son
    // équipement tels qu'ils sont maintenant, pas à la dernière sauvegarde du monde : envoyés au Worker
    // (/inventaire) 2 s après la fermeture d'un inventaire, à l'arrivée, au départ et chaque minute,
    // seulement s'ils ont changé. Rien n'est écrit dans le monde.
    final Map<UUID, String> dernierInventaire = new ConcurrentHashMap<>();
    final Map<UUID, Integer> inventairePrevu = new ConcurrentHashMap<>();

    @EventHandler
    public void fermeture(InventoryCloseEvent e) { if (e.getPlayer() instanceof Player j) inventaireBientot(j); }

    @EventHandler
    public void arriveeInventaire(PlayerJoinEvent e) { inventaireBientot(e.getPlayer()); }

    @EventHandler
    public void depart(PlayerQuitEvent e) { envoyerInventaire(e.getPlayer()); dernierInventaire.remove(e.getPlayer().getUniqueId()); }

    void inventaireBientot(Player j) {
        if (!pret() || inventairePrevu.containsKey(j.getUniqueId())) return;
        int t = getServer().getScheduler().runTaskLater(this, () -> {
            inventairePrevu.remove(j.getUniqueId());
            if (j.isOnline()) envoyerInventaire(j);
        }, 40L).getTaskId();
        inventairePrevu.put(j.getUniqueId(), t);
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
        texte = new Gson().toJson(c);
        HttpRequest req = HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + "/inventaire"))
            .timeout(Duration.ofSeconds(15)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur)
            .header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(texte)).build();
        http.sendAsync(req, HttpResponse.BodyHandlers.ofString()).whenComplete((r, erreur) -> {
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

    CompletableFuture<JsonObject> demander(String methode, JsonObject corps) {
        HttpRequest.Builder b = HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + "/reperes"))
            .timeout(Duration.ofSeconds(15)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur);
        if (corps == null) b.GET();
        else b.header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(new Gson().toJson(corps)));
        return http.sendAsync(b.build(), HttpResponse.BodyHandlers.ofString()).thenApply(r -> {
            JsonElement e = JsonParser.parseString(r.body());
            if (!e.isJsonObject()) throw new IllegalStateException("réponse " + r.statusCode());
            if (r.statusCode() >= 500) throw new IllegalStateException("réponse " + r.statusCode());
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

    // Joueur Bedrock (par Geyser) : il ne sait pas montrer les icônes du chat, la ligne garde
    // seulement le texte. La console non plus. Floodgate le dit s'il est là ; sinon ses UUID
    // de Bedrock commencent par 64 bits à zéro.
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

    static Component cloudex() {
        return Component.text().append(Component.text("[Cloudex] ", NamedTextColor.GOLD)).build();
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
