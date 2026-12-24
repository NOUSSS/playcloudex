package com.cloudex.pvp;

import com.google.gson.Gson;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.lang.reflect.Field;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Duration;
import java.util.HexFormat;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import net.minecraft.server.v1_8_R3.LoginListener;
import net.minecraft.server.v1_8_R3.MinecraftServer;
import net.minecraft.server.v1_8_R3.NetworkManager;
import net.minecraft.server.v1_8_R3.ServerConnection;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.AsyncPlayerPreLoginEvent;
import org.bukkit.event.player.PlayerLoginEvent;
import org.bukkit.event.server.ServerCommandEvent;

// Qui peut entrer : même question au Worker (/direct/entree) que le plugin Cloudex
// (app/src/plugin), pour l'API de la 1.8. Garder les deux d'accord. L'appli n'ouvre la box qu'après la ligne
// « Garde de la connexion directe active. », lue une seule fois, à « Done ».
final class Garde implements Listener {
    final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(8)).build();
    final Map<String, Long> entres = new ConcurrentHashMap<>();
    static final long MEMOIRE_ENTREES = 7L * 24 * 3600 * 1000;
    final Cadence essais = new Cadence(5000, 20);   // questions au Worker, par box
    final Pvp pvp;
    final String worker = System.getenv("CLOUDEX_WORKER"),
        serveur = System.getenv("CLOUDEX_SERVEUR"), nom = System.getenv("CLOUDEX_NOM");
    volatile String code = System.getenv("CLOUDEX_CODE");
    // Joueurs arrivés par le relais (rathole : 127.0.0.1, avec un vrai nom tapé) : prévenus quand le direct s'ouvre.
    final Map<String, Boolean> relais = new ConcurrentHashMap<>();
    volatile boolean direct;

    Garde(Pvp pvp) { this.pvp = pvp; }

    boolean pret() { return plein(worker) && plein(code) && plein(serveur); }

    static boolean plein(String s) { return s != null && !s.isBlank(); }

    void annoncer() {
        if (pret()) pvp.getLogger().info("Garde de la connexion directe active.");
        else pvp.getLogger().info("Lancé sans l'appli Cloudex : pas de garde à l'entrée.");
    }

    // « cloudex-direct <ip> <port> » ou « cloudex-direct fin », tapé par l'appli dans la console. Pas de
    // transfert avant la 1.20.5 : on dit au joueur de se reconnecter, son jeu prendra le chemin direct.
    void commande(String[] args) {
        direct = args.length == 2;
        if (direct) for (Player j : pvp.getServer().getOnlinePlayers()) prevenir(j);
    }

    void prevenir(Player j) {
        if (direct && Boolean.TRUE.equals(relais.get(j.getName().toLowerCase())))
            j.sendMessage(Texte.PREFIXE + "§eTu passes par le relais. §fReconnecte-toi pour un meilleur ping.");
    }

    @EventHandler
    public void connexion(PlayerLoginEvent e) {
        String h = e.getHostname() == null ? "" : e.getHostname().replaceAll("[\\u0000].*$", "").replaceAll(":\\d+$", "").replaceAll("\\.$", "").toLowerCase();
        boolean local = h.isEmpty() || h.equals("localhost") || h.equals("::1") || h.matches("[0-9.]+");
        relais.put(e.getPlayer().getName().toLowerCase(), e.getAddress() != null && e.getAddress().isLoopbackAddress() && !local);
    }

    @EventHandler(priority = EventPriority.LOWEST)
    public void avantConnexion(AsyncPlayerPreLoginEvent e) {
        if (!pret() || e.getLoginResult() != AsyncPlayerPreLoginEvent.Result.ALLOWED) return;
        InetAddress a = e.getAddress();
        if (a == null || a.isLoopbackAddress() || a.isSiteLocalAddress() || a.isLinkLocalAddress() || a.isAnyLocalAddress()) return;
        if (a instanceof Inet6Address && (a.getAddress()[0] & 0xfe) == 0xfc) return;
        String ip = a.getHostAddress().replaceAll("%.*$", ""), pseudo = e.getName(), cle = pseudo.toLowerCase(Locale.ROOT) + "|" + ip, raison, dit = null;
        // Un pseudo que Minecraft n'accepte pas : rien à demander, ni à écrire dans la console.
        if (!pseudo.matches("[A-Za-z0-9_]{1,16}")) { e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, message("refuse")); return; }
        if (!essais.passe(box(a))) { e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, message("erreur")); return; }
        try {
            JsonObject c = new JsonObject();
            c.addProperty("pseudo", pseudo);
            c.addProperty("ip", ip);
            c.addProperty("nom", nomTape(pseudo));
            c.addProperty("verifie", pvp.getServer().getOnlineMode());
            HttpResponse<String> r = demanderEntree(c);
            if (r.statusCode() == 401 && reprendreCode()) r = demanderEntree(c);
            // Un refus, ou un code qui n'a plus cours, n'est pas une panne : l'entrée d'avant ne compte plus.
            if (r.statusCode() == 401) entres.clear();
            JsonElement j = new JsonParser().parse(r.body());
            if (r.statusCode() >= 500 || !j.isJsonObject()) throw new IllegalStateException("réponse " + r.statusCode());
            JsonObject o = j.getAsJsonObject();
            // « provisoire » : le Worker n'avait pas encore la liste.
            if (o.has("entre") && o.get("entre").getAsBoolean()) { if (!o.has("provisoire")) entres.put(cle, System.currentTimeMillis()); return; }
            raison = o.has("raison") && !o.get("raison").isJsonNull() ? o.get("raison").getAsString() : "";
            if (raison.isEmpty()) throw new IllegalStateException("réponse " + o);
            entres.remove(cle);
            if (o.has("message") && o.get("message").isJsonObject()) {
                JsonObject m = o.getAsJsonObject("message");
                dit = "§e" + m.get("titre").getAsString() + "\n\n§f" + m.get("texte").getAsString().replace("\n", "\n§f") + "\n\n§a" + m.get("faire").getAsString().replace("\n", "\n§a");
            }
        } catch (Exception ex) {
            Long avant = entres.get(cle);
            if (avant != null && System.currentTimeMillis() - avant < MEMOIRE_ENTREES) return;
            pvp.getLogger().warning("Connexion de " + pseudo + " pas vérifiée : " + ex.getMessage());
            raison = "erreur";
        }
        pvp.getLogger().info(pseudo + " n'est pas entré : " + (dit == null ? raison : dit.substring(2).split("\n", 2)[0]) + ".");
        e.disallow(AsyncPlayerPreLoginEvent.Result.KICK_WHITELIST, dit == null ? message(raison) : dit);
    }

    // Expulsé ou banni (l'appli le tape dans la console) : son entrée d'avant ne compte plus.
    @EventHandler
    public void console(ServerCommandEvent e) {
        String[] c = e.getCommand().trim().toLowerCase(Locale.ROOT).split("\\s+");
        if (c.length > 1 && c[0].matches("/?(minecraft:)?(kick|ban)")) entres.keySet().removeIf(x -> x.startsWith(c[1] + "|"));
    }

    // Une box : son adresse, ou son /64 en IPv6 (comme prefixeIp du Worker).
    static String box(InetAddress a) { return a instanceof Inet6Address ? HexFormat.of().formatHex(a.getAddress(), 0, 8) : a.getHostAddress(); }

    HttpResponse<String> demanderEntree(JsonObject c) throws IOException, InterruptedException {
        return http.send(HttpRequest.newBuilder(URI.create(worker.replaceAll("/+$", "") + "/direct/entree"))
            .timeout(Duration.ofSeconds(8)).header("User-Agent", "cloudex-plugin/1").header("X-Code", code).header("X-Salon", serveur)
            .header("content-type", "application/json").POST(HttpRequest.BodyPublishers.ofString(new Gson().toJson(c))).build(), HttpResponse.BodyHandlers.ofString());
    }

    // Le code change pendant que le serveur tourne : l'appli range le nouveau dans ce fichier, hors du monde. Vrai : code repris.
    boolean reprendreCode() {
        String f = System.getenv("CLOUDEX_CODE_FICHIER");
        if (f == null || f.isBlank()) return false;
        try {
            String neuf = java.nio.file.Files.readString(java.nio.file.Path.of(f)).trim();
            if (neuf.isEmpty() || neuf.equals(code)) return false;
            code = neuf;
            return true;
        } catch (IOException e) { return false; }
    }

    // Le Worker rédige les refus (messageEntree) ; ceux-ci servent quand il ne répond pas, ou s'il est plus ancien.

    String message(String raison) {
        String n = "§e" + (nom == null ? serveur : nom);
        return switch (raison) {
            case "refuse" -> n + "\n\n§fTu ne peux pas rejoindre ce serveur.";
            case "erreur" -> n + "\n\n§fImpossible de vérifier ta connexion pour le moment.\nRéessaie dans une minute.";
            case "plein" -> n + "\n\n§fTrop de nouveaux joueurs depuis ta connexion aujourd'hui.\nRéessaie demain.";
            case "adresse" -> n + "\n\n§fConnecte-toi avec l'adresse du serveur\n(celle que tes potes t'ont donnée).";
            default -> "§eCe pseudo est déjà pris sur " + (nom == null ? serveur : nom)
                + "\n\n§fUn joueur de ce serveur joue déjà avec ce pseudo, depuis une autre connexion.\n\n§7C'est toi ? Ouvre l'appli Cloudex sur cette connexion,\navec le code du serveur, puis reconnecte-toi.";
        };
    }

    // La 1.8 ne donne pas l'adresse tapée à cet évènement : elle est dans la connexion en cours, qui n'entre
    // dans la liste du serveur qu'au tic suivant. On l'attend (1 s au plus) sur le fil User Authenticator,
    // jamais sur celui du serveur, et sans garder la liste, dont il a besoin.
    static String nomTape(String pseudo) {
        for (int i = 0; i < 50; i++) {
            String n = nomEnCours(pseudo);
            if (n != null) return n;
            try { Thread.sleep(20); } catch (InterruptedException e) { Thread.currentThread().interrupt(); break; }
        }
        return "";
    }

    // null : connexion pas (encore) dans la liste.
    static String nomEnCours(String pseudo) {
        try {
            Field liste = ServerConnection.class.getDeclaredField("h"), profil = LoginListener.class.getDeclaredField("i");
            liste.setAccessible(true);
            profil.setAccessible(true);
            @SuppressWarnings("unchecked")
            List<NetworkManager> l = (List<NetworkManager>) liste.get(MinecraftServer.getServer().getServerConnection());
            synchronized (l) {
                for (int i = l.size() - 1; i >= 0; i--) {
                    if (!(l.get(i).getPacketListener() instanceof LoginListener x)) continue;
                    var p = (com.mojang.authlib.GameProfile) profil.get(x);
                    if (p != null && pseudo.equals(p.getName()) && x.hostname != null) return x.hostname.replaceAll("[\\u0000].*$", "");
                }
            }
        } catch (ReflectiveOperationException e) { return ""; /* nom vide : le Worker décide */ }
        return null;
    }
}
