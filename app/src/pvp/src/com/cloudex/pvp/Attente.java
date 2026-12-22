package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// La file : 1v1 et 2v2, un mode ou plusieurs à la fois (null : n'importe lequel). Entre potes on est peu :
// chaque recherche s'annonce au lobby, un clic suffit pour jouer.
final class Attente {
    static final class Place {
        final List<UUID> joueurs; final int taille; final List<Mode> modes; final long depuis = System.currentTimeMillis();
        Place(List<UUID> j, int t, List<Mode> m) { joueurs = j; taille = t; modes = m; }
        boolean veut(Mode m) { return modes == null || modes.contains(m); }
    }

    final Pvp pvp;
    final Map<UUID, Place> places = new LinkedHashMap<>();    // par joueur, une même place pour un duo

    Attente(Pvp pvp) { this.pvp = pvp; }

    Place de(Player j) { return places.get(j.getUniqueId()); }

    long enAttente(Mode m, int taille) { return places.values().stream().filter(p -> p.taille == taille && p.modes != null && p.veut(m)).count(); }

    // Clic sur un mode : on l'ajoute à sa recherche, ou on l'en retire.
    void basculer(Player j, Mode mode, int taille) {
        Place p = de(j);
        if (p != null && p.taille == taille && p.modes != null && p.modes.contains(mode)) {
            p.modes.remove(mode);
            if (p.modes.isEmpty()) quitter(j, true); else Texte.dire(j, "§7Tu ne cherches plus de " + mode.nom + ".");
            return;
        }
        if (p != null && p.taille == taille && p.modes != null) { p.modes.add(mode); annoncer(j, p, mode); apparier(); return; }
        entrer(j, mode, taille);
    }

    void entrer(Player j, Mode mode, int taille) {
        if (!pvp.libre(j)) { Texte.dire(j, "§cRetourne d'abord au lobby."); return; }
        quitter(j, false);
        List<Player> l = pvp.groupes.equipe(j);
        if (l.size() > 1 && taille == 1) { Texte.dire(j, "§cTu es dans un groupe : 2v2, ou combat de groupe."); return; }
        if (l.size() > taille) { Texte.dire(j, "§cTon groupe est trop grand pour du " + taille + "v" + taille + "."); return; }
        for (Player x : l) if (!pvp.libre(x)) { Texte.dire(j, "§c" + x.getName() + " n'est pas au lobby."); return; }
        List<UUID> ids = new ArrayList<>();
        for (Player x : l) { ids.add(x.getUniqueId()); places.remove(x.getUniqueId()); }
        pvp.rejouer.quitter(l);
        Place p = new Place(ids, taille, mode == null ? null : new ArrayList<>(List.of(mode)));
        for (UUID u : ids) places.put(u, p);
        for (Player x : l) { Texte.son(x, Sound.CLICK, 1, 1.2f); pvp.accueil.barre(x); }
        annoncer(j, p, mode);
        apparier();
    }

    void annoncer(Player j, Place p, Mode mode) {
        String quoi = (mode == null ? "n'importe quel mode" : mode.nom) + (p.taille > 1 ? " §f" + p.taille + "v" + p.taille : "");
        Texte.dire(j, "Recherche : §b" + quoi);
        for (Player x : Bukkit.getOnlinePlayers()) if (x != j && pvp.libre(x) && !p.joueurs.contains(x.getUniqueId()))
            Texte.ligne(x, Texte.PREFIXE + "§b" + j.getName() + " §7cherche §f" + quoi + " ", Texte.bouton("§a[Rejoindre]", "/file " + (mode == null ? "tous" : mode.id) + (p.taille > 1 ? " " + p.taille : ""), "§7Jouer tout de suite"));
    }

    void quitter(Player j, boolean dire) {
        Place p = places.get(j.getUniqueId());
        if (p == null) return;
        for (UUID u : p.joueurs) { places.remove(u); Player x = Bukkit.getPlayer(u); if (x != null) { if (dire) Texte.dire(x, "§7Recherche arrêtée."); pvp.accueil.barre(x); } }
    }

    // Les premiers arrivés d'abord ; à égalité, un mode au hasard parmi ceux que tous veulent.
    void apparier() {
        for (int taille : new int[] { 1, 2 }) {
            List<Place> l = places.values().stream().distinct().filter(p -> p.taille == taille).toList();
            for (int i = 0; i < l.size(); i++) for (int k = i + 1; k < l.size(); k++) {
                Mode m = commun(l.get(i), l.get(k));
                if (m == null) continue;
                List<Place> choisis = new ArrayList<>(List.of(l.get(i), l.get(k)));
                List<List<UUID>> camps = repartir(choisis, taille);
                for (int n = k + 1; camps == null && n < l.size(); n++) if (l.get(n).veut(m)) { choisis.add(l.get(n)); camps = repartir(choisis, taille); }
                if (camps == null) continue;
                List<List<Player>> joueurs = new ArrayList<>();
                for (List<UUID> c : camps) { List<Player> x = new ArrayList<>(); for (UUID u : c) x.add(Bukkit.getPlayer(u)); joueurs.add(x); }
                Combat c = pvp.lancer(m, joueurs, taille == 1, 0);
                if (c == null) continue;
                c.file = true;
                return;
            }
        }
    }

    Mode commun(Place a, Place b) {
        List<Mode> l = new ArrayList<>();
        for (Mode m : Mode.TOUS) if (a.veut(m) && b.veut(m)) l.add(m);
        return l.isEmpty() ? null : l.get(pvp.hasard.nextInt(l.size()));
    }

    // Deux camps complets avec ces places, dont on ne sépare jamais les joueurs. null : pas encore assez.
    static List<List<UUID>> repartir(List<Place> places, int taille) {
        List<UUID> a = new ArrayList<>(), b = new ArrayList<>();
        List<Place> tri = new ArrayList<>(places);
        tri.sort((x, y) -> y.joueurs.size() - x.joueurs.size());
        for (Place p : tri) if (a.size() + p.joueurs.size() <= taille) a.addAll(p.joueurs); else if (b.size() + p.joueurs.size() <= taille) b.addAll(p.joueurs);
        return a.size() == taille && b.size() == taille ? List.of(a, b) : null;
    }
}
