package com.cloudex.cloudex;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.net.URI;
import java.net.http.WebSocket;
import java.net.http.WebSocketHandshakeException;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.ArrayList;
import java.util.Base64;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CompletionStage;
import java.util.concurrent.TimeUnit;
import java.util.zip.GZIPInputStream;
import java.util.zip.GZIPOutputStream;
import net.kyori.adventure.text.Component;
import net.kyori.adventure.text.TranslatableComponent;
import net.kyori.adventure.text.serializer.plain.PlainTextComponentSerializer;
import org.bukkit.Bukkit;
import org.bukkit.Chunk;
import org.bukkit.ChunkSnapshot;
import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.block.Block;
import org.bukkit.block.BlockState;
import org.bukkit.block.data.BlockData;
import org.bukkit.command.CommandSender;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Player;

// L'agent d'un joueur (MCP) voit le monde en direct et y construit. Un lien permanent avec le Worker (/ia/lien, LienJeu dans
// canal.js), que seul l'hôte peut ouvrir (jeton de sa place) ; le Worker vérifie les permissions avant d'envoyer un ordre.
// Reçu : { n, quoi, … } ; rendu : { n, ok, … } ou { n, ok: false, texte }.
final class Ia {
    static final int REPONSE_MAX = 900_000, ORDRE_MAX = 1_000_000;
    static final long BLOCS_LUS = 4_000_000;
    static final int CHUNKS_MAX = 144, LISTE_MAX = 400;
    static final long PING = 45, MUET = 100_000;

    final Cloudex plugin;
    final Construction construction;
    final String jeton = System.getenv("CLOUDEX_JETON");
    volatile WebSocket lien;
    volatile long vu;
    volatile boolean arrete;
    int essais;

    Ia(Cloudex plugin) { this.plugin = plugin; this.construction = new Construction(plugin); }

    void demarrer() {
        construction.demarrer();
        if (jeton == null || jeton.isBlank()) return;
        ouvrir();
        plugin.getServer().getAsyncScheduler().runAtFixedRate(plugin, t -> battre(), PING, PING, TimeUnit.SECONDS);
    }

    void arreter() {
        arrete = true;
        WebSocket l = lien;
        if (l != null) l.abort();
    }

    // ---------- le lien ----------

    void ouvrir() {
        String code = plugin.code;
        plugin.http.newWebSocketBuilder().header("X-Code", code).header("X-Jeton", jeton).connectTimeout(java.time.Duration.ofSeconds(15))
            .buildAsync(URI.create(plugin.worker.replaceAll("/+$", "").replaceFirst("^http", "ws") + "/ia/lien"), new Ecoute())
            .whenComplete((l, erreur) -> {
                if (erreur == null) { if (essais > 0 || lien == null) plugin.getLogger().info("Lien des agents ouvert (MCP)."); essais = 0; lien = l; return; }
                Throwable e = erreur.getCause() == null ? erreur : erreur.getCause();
                int statut = e instanceof WebSocketHandshakeException h ? h.getResponse().statusCode() : 0;
                if (statut == 401) plugin.reprendreCode(code);
                if (++essais == 3) plugin.getLogger().info("Lien des agents (MCP) pas ouvert, nouvel essai plus tard : " + (statut > 0 ? "réponse " + statut : e.getMessage()));
                // 404 : le Worker est plus ancien que ce plugin.
                rouvrir(statut == 404 ? 1800 : Math.min(300, 5L << Math.min(6, essais)));
            });
    }

    void rouvrir(long secondes) {
        lien = null;
        if (!arrete && plugin.isEnabled()) plugin.getServer().getAsyncScheduler().runDelayed(plugin, t -> ouvrir(), secondes + (long) (Math.random() * 5), TimeUnit.SECONDS);
    }

    void battre() {
        WebSocket l = lien;
        if (l == null) return;
        if (System.currentTimeMillis() - vu > MUET) { l.abort(); rouvrir(2); return; }
        envoyer(l, "ping");
    }

    // Un envoi à la fois : WebSocket refuse le deuxième.
    CompletableFuture<?> dernierEnvoi = CompletableFuture.completedFuture(null);
    synchronized void envoyer(WebSocket l, String texte) {
        dernierEnvoi = dernierEnvoi.handle((x, e) -> null).thenCompose(x -> l.sendText(texte, true)).exceptionally(e -> null);
    }

    final class Ecoute implements WebSocket.Listener {
        final StringBuilder morceaux = new StringBuilder();

        @Override public void onOpen(WebSocket l) { vu = System.currentTimeMillis(); l.request(1); }

        @Override public CompletionStage<?> onText(WebSocket l, CharSequence texte, boolean fin) {
            vu = System.currentTimeMillis();
            morceaux.append(texte);
            if (morceaux.length() > ORDRE_MAX) { l.abort(); perdu(l); return null; }
            if (fin) {
                String m = morceaux.toString();
                morceaux.setLength(0);
                if (!m.equals("pong")) recu(l, m);
            }
            l.request(1);
            return null;
        }

        @Override public CompletionStage<?> onClose(WebSocket l, int code, String raison) { perdu(l); return null; }
        @Override public void onError(WebSocket l, Throwable e) { perdu(l); }
        void perdu(WebSocket l) { if (lien == l) rouvrir(3); }
    }

    void recu(WebSocket l, String texte) {
        JsonObject m;
        try { m = JsonParser.parseString(texte).getAsJsonObject(); } catch (RuntimeException e) { return; }
        if (arrete || !plugin.isEnabled()) return;
        plugin.getServer().getScheduler().runTask(plugin, () -> {
            CompletableFuture<JsonObject> r;
            try { r = faire(m); } catch (Exception e) { r = CompletableFuture.failedFuture(e); }
            r.whenComplete((rendu, erreur) -> {
                JsonObject o = rendu;
                if (erreur != null) {
                    Throwable e = erreur instanceof java.util.concurrent.CompletionException && erreur.getCause() != null ? erreur.getCause() : erreur;
                    if (!(e instanceof Refus)) plugin.getLogger().log(java.util.logging.Level.WARNING, "Demande d'un agent ratée (" + Cloudex.texte(m, "quoi") + ")", e);
                    o = non(e instanceof Refus ? e.getMessage() : "Le serveur n'a pas pu le faire (" + e + ").");
                }
                if (!o.has("ok")) o.addProperty("ok", true);
                o.addProperty("n", Cloudex.texte(m, "n"));
                String t = o.toString();
                if (t.length() > REPONSE_MAX) { o = non("Trop de choses d'un coup dans cette zone : resserre-la."); o.addProperty("n", Cloudex.texte(m, "n")); t = o.toString(); }
                envoyer(l, t);
            });
        });
    }

    static final class Refus extends RuntimeException { Refus(String texte) { super(texte); } }

    static JsonObject non(String texte) {
        JsonObject o = new JsonObject();
        o.addProperty("ok", false);
        o.addProperty("texte", texte);
        return o;
    }

    CompletableFuture<JsonObject> faire(JsonObject m) throws Exception {
        return switch (Cloudex.texte(m, "quoi")) {
            case "blocs" -> blocs(m);
            case "entites" -> entites(m);
            case "joueurs" -> CompletableFuture.completedFuture(joueurs());
            case "construire" -> construction.construire(m);
            case "constructions" -> CompletableFuture.completedFuture(construction.liste());
            case "annuler" -> construction.annuler(Cloudex.texte(m, "id"), Cloudex.texte(m, "pour"), Cloudex.vrai(m, "admin"));
            default -> throw new Refus("Le Cloudex de l'hôte ne connaît pas encore cette demande.");
        };
    }

    // ---------- lire ----------

    World monde(JsonObject m) {
        World w = plugin.fermes.monde(Cloudex.texte(m, "dim"));
        if (w == null) throw new Refus("Cette dimension n'existe pas sur ce serveur.");
        return w;
    }

    record Zone(int x1, int y1, int z1, int x2, int y2, int z2) {
        static Zone de(JsonObject m, World w) {
            int bas = w.getMinHeight(), haut = w.getMaxHeight() - 1;
            Zone z = new Zone(m.get("x1").getAsInt(), Math.max(bas, m.has("y1") ? m.get("y1").getAsInt() : bas), m.get("z1").getAsInt(),
                m.get("x2").getAsInt(), Math.min(haut, m.has("y2") ? m.get("y2").getAsInt() : haut), m.get("z2").getAsInt());
            if (z.x2 < z.x1 || z.z2 < z.z1) throw new Refus("Zone illisible.");
            if (z.y2 < z.y1) throw new Refus("Rien à cette hauteur : ce monde va de y " + bas + " à " + haut + ".");
            if ((long) ((z.x2 >> 4) - (z.x1 >> 4) + 1) * ((z.z2 >> 4) - (z.z1 >> 4) + 1) > CHUNKS_MAX) throw new Refus("Zone trop grande pour le direct.");
            return z;
        }
        boolean a(int x, int y, int z) { return x >= x1 && x <= x2 && y >= y1 && y <= y2 && z >= z1 && z <= z2; }
    }

    // Les tronçons de la zone, chargés sans bloquer le jeu ; ceux qui n'existent pas encore restent absents. Rendu sur le fil du serveur.
    CompletableFuture<Map<Long, Chunk>> troncons(World w, Zone z) { return troncons(plugin, w, z.x1, z.z1, z.x2, z.z2); }

    static CompletableFuture<Map<Long, Chunk>> troncons(Cloudex plugin, World w, int x1, int z1, int x2, int z2) {
        Map<Long, Chunk> lus = new HashMap<>();
        List<CompletableFuture<?>> attendus = new ArrayList<>();
        for (int cx = x1 >> 4; cx <= x2 >> 4; cx++) for (int cz = z1 >> 4; cz <= z2 >> 4; cz++) {
            long cle = Chunk.getChunkKey(cx, cz);
            attendus.add(w.getChunkAtAsync(cx, cz, false).thenAccept(c -> { if (c != null) synchronized (lus) { lus.put(cle, c); } }));
        }
        CompletableFuture<Map<Long, Chunk>> fini = new CompletableFuture<>();
        CompletableFuture.allOf(attendus.toArray(CompletableFuture[]::new)).whenComplete((x, e) -> {
            if (!plugin.isEnabled()) return;
            plugin.getServer().getScheduler().runTask(plugin, () -> { if (e != null) fini.completeExceptionally(e); else fini.complete(lus); });
        });
        return fini;
    }

    // Numéro de palette de chaque bloc (y, puis z, puis x), deux octets chacun, compressé.
    CompletableFuture<JsonObject> blocs(JsonObject m) {
        World w = monde(m);
        Zone z = Zone.de(m, w);
        if ((long) (z.x2 - z.x1 + 1) * (z.y2 - z.y1 + 1) * (z.z2 - z.z1 + 1) > BLOCS_LUS) throw new Refus("Zone trop grande pour le direct.");
        return troncons(w, z).thenCompose(lus -> {
            JsonObject o = new JsonObject();
            JsonArray absents = new JsonArray(), contenus = new JsonArray();
            Map<Long, ChunkSnapshot> photos = new HashMap<>();
            for (int cx = z.x1 >> 4; cx <= z.x2 >> 4; cx++) for (int cz = z.z1 >> 4; cz <= z.z2 >> 4; cz++)
                if (!lus.containsKey(Chunk.getChunkKey(cx, cz))) absents.add(cx + "," + cz);
            int restants = LISTE_MAX;
            for (Map.Entry<Long, Chunk> e : lus.entrySet()) {
                photos.put(e.getKey(), e.getValue().getChunkSnapshot(false, false, false));
                for (BlockState s : e.getValue().getTileEntities(false)) {
                    if (!z.a(s.getX(), s.getY(), s.getZ()) || restants-- <= 0) continue;
                    String t = donnees("execute in " + w.getKey() + " run data get block " + s.getX() + " " + s.getY() + " " + s.getZ());
                    if (t != null) contenus.add(t);
                }
            }
            o.addProperty("y1", z.y1);
            o.addProperty("y2", z.y2);
            o.add("absents", absents);
            o.add("contenus", contenus);
            return CompletableFuture.supplyAsync(() -> { photographier(o, z, photos, w.getMinHeight() >> 4); return o; });
        });
    }

    static void photographier(JsonObject o, Zone z, Map<Long, ChunkSnapshot> photos, int bas) {
        Map<BlockData, Integer> numeros = new HashMap<>();
        JsonArray palette = new JsonArray();
        palette.add("air");   // 0 : aussi ce qui n'est pas généré
        int l = z.x2 - z.x1 + 1, p = z.z2 - z.z1 + 1;
        ByteBuffer b = ByteBuffer.allocate(l * p * (z.y2 - z.y1 + 1) * 2).order(ByteOrder.LITTLE_ENDIAN);
        for (int y = z.y1; y <= z.y2; y++) for (int zz = z.z1; zz <= z.z2; zz++) for (int x = z.x1; x <= z.x2; ) {
            ChunkSnapshot c = photos.get(Chunk.getChunkKey(x >> 4, zz >> 4));
            int fin = Math.min(z.x2, x | 15);
            boolean vide = c == null || c.isSectionEmpty((y >> 4) - bas);
            for (; x <= fin; x++) {
                if (vide) { b.putShort((short) 0); continue; }
                BlockData d = c.getBlockData(x & 15, y, zz & 15);
                Integer n = numeros.get(d);
                if (n == null) {
                    String t = d.getAsString();
                    if (t.equals("minecraft:air")) n = 0;
                    else { n = palette.size(); palette.add(t); }
                    numeros.put(d, n);
                }
                b.putShort((short) (int) n);
            }
        }
        o.add("palette", palette);
        o.addProperty("blocs", compresser(b.array()));
    }

    // Les joueurs n'y sont pas : leur coffre de l'Ender serait dedans.
    CompletableFuture<JsonObject> entites(JsonObject m) {
        World w = monde(m);
        Zone z = Zone.de(m, w);
        // « *zombie* » : l'étoile vaut n'importe quoi.
        String type = Cloudex.texte(m, "type").isEmpty() ? ".*" : java.util.regex.Pattern.quote(Cloudex.texte(m, "type")).replace("*", "\\E.*\\Q");
        int max = m.has("max") ? Math.min(LISTE_MAX, m.get("max").getAsInt()) : LISTE_MAX;
        return troncons(w, z).thenApply(lus -> {
            JsonArray liste = new JsonArray();
            JsonObject compte = new JsonObject();
            for (Chunk c : lus.values()) for (Entity e : c.getEntities()) {
                Location p = e.getLocation();
                String id = e.getType().getKey().getKey();
                if (e instanceof Player || !z.a(p.getBlockX(), p.getBlockY(), p.getBlockZ()) || !id.matches(type)) continue;
                compte.addProperty(id, (compte.has(id) ? compte.get(id).getAsInt() : 0) + 1);
                String t = liste.size() < max ? donnees("data get entity " + e.getUniqueId()) : null;
                if (t == null) continue;
                JsonObject x = new JsonObject();   // « data get » ne dit pas le type
                x.addProperty("id", id);
                x.addProperty("nbt", t);
                liste.add(x);
            }
            JsonObject o = new JsonObject();
            o.addProperty("troncons", lus.size());
            o.add("compte", compte);
            o.add("entites", liste);
            return o;
        });
    }

    // Le NBT en texte que rend une commande « data get ».
    static String donnees(String commande) {
        String[] lu = { null };
        CommandSender qui = Bukkit.createCommandSender(c -> {
            if (c instanceof TranslatableComponent t && t.key().startsWith("commands.data.") && t.key().endsWith(".query") && !t.arguments().isEmpty())
                lu[0] = PlainTextComponentSerializer.plainText().serialize(t.arguments().getLast().asComponent());
        });
        Bukkit.dispatchCommand(qui, commande);
        return lu[0];
    }

    JsonObject joueurs() {
        JsonObject o = new JsonObject();
        JsonArray liste = new JsonArray();
        for (Player j : plugin.getServer().getOnlinePlayers()) {
            JsonObject x = new JsonObject();
            Location p = j.getLocation();
            x.addProperty("uuid", j.getUniqueId().toString());
            x.addProperty("nom", j.getName());
            x.addProperty("dim", Cloudex.dimension(j.getWorld()));
            x.addProperty("x", p.getBlockX());
            x.addProperty("y", p.getBlockY());
            x.addProperty("z", p.getBlockZ());
            x.addProperty("face", j.getFacing().name().toLowerCase(java.util.Locale.ROOT));
            x.addProperty("vie", Math.round(j.getHealth() * 10) / 10.0);
            x.addProperty("faim", j.getFoodLevel());
            x.addProperty("mode", j.getGameMode().ordinal() == 0 ? 1 : j.getGameMode() == org.bukkit.GameMode.SURVIVAL ? 0 : j.getGameMode() == org.bukkit.GameMode.ADVENTURE ? 2 : 3);
            if (!j.getInventory().getItemInMainHand().isEmpty()) x.addProperty("main", j.getInventory().getItemInMainHand().getType().getKey().getKey());
            Block vise = j.getTargetBlockExact(80);
            if (vise != null) {
                JsonObject v = new JsonObject();
                v.addProperty("bloc", vise.getBlockData().getAsString());
                v.addProperty("x", vise.getX());
                v.addProperty("y", vise.getY());
                v.addProperty("z", vise.getZ());
                x.add("vise", v);
            }
            liste.add(x);
        }
        World w = plugin.getServer().getWorlds().get(0);
        o.add("joueurs", liste);
        o.addProperty("heure", w.getTime());
        o.addProperty("pluie", w.hasStorm());
        o.addProperty("orage", w.isThundering());
        o.addProperty("tps", Math.round(Math.min(20, plugin.getServer().getTPS()[0]) * 10) / 10.0);
        return o;
    }

    // ---------- octets ----------

    static String compresser(byte[] b) {
        ByteArrayOutputStream s = new ByteArrayOutputStream();
        try (GZIPOutputStream g = new GZIPOutputStream(s)) { g.write(b); } catch (java.io.IOException e) { throw new java.io.UncheckedIOException(e); }
        return Base64.getEncoder().encodeToString(s.toByteArray());
    }

    static byte[] decompresser(String t, int max) {
        try (GZIPInputStream g = new GZIPInputStream(new ByteArrayInputStream(Base64.getDecoder().decode(t)))) {
            byte[] b = g.readNBytes(max + 1);
            if (b.length > max) throw new Refus("Trop de blocs d'un coup.");
            return b;
        } catch (java.io.IOException | IllegalArgumentException e) { throw new Refus("Blocs illisibles."); }
    }
}
