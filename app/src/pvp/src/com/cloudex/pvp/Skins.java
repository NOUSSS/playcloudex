package com.cloudex.pvp;

import com.destroystokyo.paper.profile.PlayerProfile;
import com.destroystokyo.paper.profile.ProfileProperty;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Duration;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.AsyncPlayerPreLoginEvent;

// Le serveur accepte les comptes crackés, donc Mojang ne donne pas les skins : on va chercher celui du
// compte qui porte ce pseudo. Gardé d'une fois sur l'autre ; un pseudo sans compte garde Steve.
final class Skins implements Listener {
    // Pas un record : le Gson de la 1.8 ne sait pas en relire un.
    static final class Skin {
        String valeur, signature; long date;
        Skin(String v, String s, long d) { valeur = v; signature = s; date = d; }
    }

    final Path fichier;
    final Map<String, Skin> connus = new ConcurrentHashMap<>();
    final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(2)).build();
    final ExecutorService fil = Executors.newSingleThreadExecutor(r -> { Thread t = new Thread(r, "skins"); t.setDaemon(true); return t; });

    Skins(Path dossier) {
        fichier = dossier.resolve("skins.json");
        try {
            if (Files.exists(fichier)) for (var e : new JsonParser().parse(Files.readString(fichier)).getAsJsonObject().entrySet()) connus.put(e.getKey(), Fiche.GSON.fromJson(e.getValue(), Skin.class));
        } catch (IOException | RuntimeException e) { /* refait au fil des connexions */ }
    }

    @EventHandler(priority = EventPriority.MONITOR)
    public void entree(AsyncPlayerPreLoginEvent e) {
        if (e.getLoginResult() != AsyncPlayerPreLoginEvent.Result.ALLOWED) return;
        String nom = e.getName().toLowerCase();
        Skin s = connus.get(nom);
        if (s == null) s = chercher(nom, 2);
        else if (System.currentTimeMillis() - s.date > 6 * 3600_000L) fil.execute(() -> chercher(nom, 6));   // le nouveau sert à la prochaine entrée
        if (s == null || s.valeur == null) return;
        PlayerProfile p = e.getPlayerProfile();
        p.setProperty(new ProfileProperty("textures", s.valeur, s.signature));
        e.setPlayerProfile(p);
    }

    Skin chercher(String nom, int secondes) {
        try {
            JsonObject compte = lire("https://api.mojang.com/users/profiles/minecraft/" + nom, secondes);
            Skin s = new Skin(null, null, System.currentTimeMillis());
            if (compte != null && compte.has("id")) {
                JsonObject profil = lire("https://sessionserver.mojang.com/session/minecraft/profile/" + compte.get("id").getAsString() + "?unsigned=false", secondes);
                if (profil == null) return null;
                for (JsonElement p : profil.getAsJsonArray("properties")) { JsonObject o = p.getAsJsonObject(); if (o.get("name").getAsString().equals("textures")) s = new Skin(o.get("value").getAsString(), o.get("signature").getAsString(), s.date); }
            }
            connus.put(nom, s);
            synchronized (this) { Files.writeString(fichier, Fiche.GSON.toJson(connus)); }
            return s;
        } catch (IOException | RuntimeException e) { return null; }
        catch (InterruptedException e) { Thread.currentThread().interrupt(); return null; }
    }

    // null : pas de compte à ce nom (204 ou 404). Une autre réponse est une panne : on réessaiera.
    JsonObject lire(String url, int secondes) throws IOException, InterruptedException {
        HttpResponse<String> r = http.send(HttpRequest.newBuilder(URI.create(url)).timeout(Duration.ofSeconds(secondes)).build(), HttpResponse.BodyHandlers.ofString());
        if (r.statusCode() == 204 || r.statusCode() == 404) return null;
        if (r.statusCode() != 200) throw new IOException("réponse " + r.statusCode());
        return new JsonParser().parse(r.body()).getAsJsonObject();
    }
}
