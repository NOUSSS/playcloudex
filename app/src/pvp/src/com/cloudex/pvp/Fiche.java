package com.cloudex.pvp;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.inventory.ItemStack;

// Dans le dossier du plugin : les fiches voyagent avec le monde, d'un hébergeur à l'autre.
final class Fiche {
    static final class Bilan {
        int victoires, defaites, tues, morts, serie, meilleureSerie, elo = Elo.DEPART, classes;
    }

    String nom = "";
    Map<String, Bilan> modes = new HashMap<>();
    Map<String, int[]> kits = new HashMap<>();   // case du sac -> case du kit d'origine
    int global = Elo.DEPART;
    int regle;        // 0 : fiche écrite par un plugin d'avant (Elo.refaire)
    int classes;
    long parkour;
    Map<String, Long> parcours = new HashMap<>();
    boolean demandes = true, tableau = true;
    transient UUID id;

    Bilan bilan(Mode m) { return bilan(m.id); }

    Bilan bilan(String m) { return modes.computeIfAbsent(m, k -> new Bilan()); }

    void classer(String m, int elo, int tous) { Bilan b = bilan(m); b.elo = elo; b.classes++; global = tous; classes++; }

    int total(java.util.function.ToIntFunction<Bilan> f) { return modes.values().stream().mapToInt(f).sum(); }

    boolean vide() { return modes.isEmpty() && kits.isEmpty() && parkour == 0 && parcours.isEmpty() && demandes && tableau; }

    boolean nommee() { return nom != null && !nom.isEmpty(); }

    long record(Parcours p) { return p.salle() ? parcours.getOrDefault(p.id, 0L) : parkour; }

    void record(Parcours p, long t) { if (p.salle()) parcours.put(p.id, t); else parkour = t; }

    // La disposition d'un ancien kit ne doit rien perdre.
    ItemStack[] disposer(Mode m, ItemStack[] k) {
        int[] d = kits.get(m.id);
        if (d == null || d.length != 36) return k;
        ItemStack[] r = new ItemStack[40];
        boolean[] pris = new boolean[36];
        for (int i = 0; i < 36; i++) if (d[i] >= 0 && d[i] < 36 && !pris[d[i]]) { r[i] = k[d[i]]; pris[d[i]] = true; }
        for (int i = 0; i < 36; i++) if (!pris[i] && k[i] != null) for (int s = 0; s < 36; s++) if (r[s] == null) { r[s] = k[i]; break; }
        System.arraycopy(k, 36, r, 36, 4);
        return r;
    }

    static final Gson GSON = new GsonBuilder().setPrettyPrinting().create();

    static Fiche neuve(UUID id) { Fiche f = new Fiche(); f.id = id; f.regle = Elo.REGLE; return f; }

    static List<Fiche> toutes(Path dossier) {
        List<Fiche> l = new ArrayList<>();
        try (var s = Files.newDirectoryStream(dossier, "*.json")) {
            for (Path f : s) try {
                Fiche x = GSON.fromJson(Files.readString(f), Fiche.class);
                x.id = UUID.fromString(f.getFileName().toString().replace(".json", ""));
                l.add(x);
            } catch (IOException | RuntimeException e) {
                // Mise de côté : une fiche neuve va prendre son nom.
                System.err.println("Fiche illisible : " + f + " (" + e.getMessage() + ")");
                try { Files.move(f, f.resolveSibling(f.getFileName() + ".illisible"), StandardCopyOption.REPLACE_EXISTING); } catch (IOException x) { }
            }
        } catch (IOException e) { /* pas encore de fiche */ }
        return l;
    }
}
