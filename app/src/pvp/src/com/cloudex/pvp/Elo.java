package com.cloudex.pvp;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

// Deux scores par joueur, avec le même calcul : un par mode, et le global, qui bouge à chaque combat classé.
// Classé : trouvé par la file, et sa revanche (choix de nouss). Défis et combats de groupe ne comptent pas.
final class Elo {
    static final int DEPART = 1000;
    static final int REGLE = 2;   // à monter quand le calcul ou ce qui compte change : tout est refait au démarrage
    // Jusque-là, le journal notait « duel » les 2v2 de la file, et personne n'avait fait de duel : tout compte.
    static final java.time.Instant GENRE_SUR = java.time.Instant.parse("2026-12-23T00:00:00Z");

    // L'équipe gagnante contre chacune des autres, à la moyenne de ses joueurs. À plusieurs équipes, la mise se
    // partage : gagner à 5 rapporte autant qu'un 1v1, y perdre coûte moins. Rend les scores d'après.
    static int[][] apres(int[][] avant, int gagnante) {
        int[][] r = new int[avant.length][];
        double mise = 32.0 / (avant.length - 1), g = moyenne(avant[gagnante]);
        int gagne = 0;
        for (int e = 0; e < avant.length; e++) if (e != gagnante) {
            int d = Math.max(1, (int) Math.round(mise * (1 - 1 / (1 + Math.pow(10, (moyenne(avant[e]) - g) / 400)))));
            gagne += d;
            r[e] = ajouter(avant[e], -d);
        }
        r[gagnante] = ajouter(avant[gagnante], gagne);
        return r;
    }

    static int[] ajouter(int[] t, int d) { return java.util.Arrays.stream(t).map(x -> Math.max(0, x + d)).toArray(); }

    static double moyenne(int[] t) { return java.util.Arrays.stream(t).average().orElse(DEPART); }

    // Une fiche d'une autre règle vient d'un plugin d'avant (qui efface ce qu'il ne connaît pas en l'écrivant) :
    // tous les scores sont refaits depuis le journal, qui a chaque combat. Rend les fiches changées.
    static List<Fiche> refaire(Path combats, Map<UUID, Fiche> fiches) throws IOException {
        List<Fiche> changees = new ArrayList<>();
        if (fiches.values().stream().allMatch(f -> f.regle == REGLE)) return changees;
        List<Path> mois = new ArrayList<>();
        if (Files.isDirectory(combats)) try (var s = Files.newDirectoryStream(combats, "*.jsonl")) { s.forEach(mois::add); }
        mois.sort(null);
        Map<UUID, Fiche> calcul = new HashMap<>();
        // Une ligne abîmée (coupure pendant l'écriture) est sautée, même si ce n'est plus du texte.
        for (Path f : mois) for (String l : new String(Files.readAllBytes(f), StandardCharsets.UTF_8).split("\n")) try { rejouer(l, calcul); } catch (RuntimeException e) { /* sautée */ }
        for (Fiche f : fiches.values()) {
            Fiche c = calcul.getOrDefault(f.id, Fiche.neuve(f.id));
            f.global = c.global; f.classes = c.classes; f.regle = REGLE;
            c.modes.keySet().forEach(f::bilan);
            f.modes.forEach((m, b) -> { Fiche.Bilan x = c.bilan(m); b.elo = x.elo; b.classes = x.classes; });
            changees.add(f);
        }
        return changees;
    }

    static void rejouer(String ligne, Map<UUID, Fiche> calcul) {
        if (ligne.isBlank()) return;
        JsonObject l = new JsonParser().parse(ligne).getAsJsonObject();
        if (!l.has("equipes") || l.get("issue").getAsString().equals("arret")) return;
        if (!l.get("genre").getAsString().equals("file") && !java.time.Instant.parse(l.get("fin").getAsString()).isBefore(GENRE_SUR)) return;
        JsonArray equipes = l.getAsJsonArray("equipes");
        List<List<Fiche>> camps = new ArrayList<>();
        int gagnante = -1;
        for (JsonElement e : equipes) {
            if (e.getAsJsonObject().get("gagne").getAsBoolean()) gagnante = camps.size();
            List<Fiche> camp = new ArrayList<>();
            for (JsonElement j : e.getAsJsonObject().getAsJsonArray("joueurs")) camp.add(calcul.computeIfAbsent(UUID.fromString(j.getAsJsonObject().get("uuid").getAsString()), Fiche::neuve));
            camps.add(camp);
        }
        if (gagnante < 0 || camps.size() < 2) return;
        String m = l.get("mode").getAsString();
        int[][] mode = apres(scores(camps, f -> f.bilan(m).elo), gagnante), global = apres(scores(camps, f -> f.global), gagnante);
        for (int e = 0; e < camps.size(); e++) for (int i = 0; i < camps.get(e).size(); i++) camps.get(e).get(i).classer(m, mode[e][i], global[e][i]);
    }

    static <T> int[][] scores(List<List<T>> camps, java.util.function.ToIntFunction<T> f) { return camps.stream().map(c -> c.stream().mapToInt(f).toArray()).toArray(int[][]::new); }
}
