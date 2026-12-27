package com.cloudex.pvp;

import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// Défis entre joueurs, ou entre groupes quand les deux sont chefs d'un groupe.
final class Duels {
    record Defi(Mode mode, int points, boolean groupes, long jusqua) { }

    final Pvp pvp;
    final Map<UUID, Map<UUID, Defi>> recus = new HashMap<>();   // receveur -> (auteur -> défi)

    private final Cadence envois = new Cadence(10_000, 2);   // d'un même joueur à un même autre

    Duels(Pvp pvp) { this.pvp = pvp; }

    void proposer(Player de, Player a, Mode mode, int points) {
        if (de == a) { Texte.dire(de, "§cTu ne peux pas te défier toi-même."); return; }
        if (!pvp.libre(de)) { Texte.dire(de, "§cRetourne d'abord au lobby."); return; }
        if (!pvp.fiche(a).demandes) { Texte.dire(de, "§c" + a.getName() + " n'accepte pas les défis."); return; }
        Groupes.Groupe ga = pvp.groupes.de(de), gb = pvp.groupes.de(a);
        if (ga != null && gb == ga) { Texte.dire(de, "§cVous êtes dans le même groupe : lance le combat depuis le groupe."); return; }
        boolean groupes = ga != null || gb != null;
        if (groupes) {
            if (ga != null && !ga.chef.equals(de.getUniqueId())) { Texte.dire(de, "§cSeul le chef du groupe peut défier."); return; }
            if (gb != null && !gb.chef.equals(a.getUniqueId())) { a = Bukkit.getPlayer(gb.chef); if (a == null) return; }
            if (!pvp.fiche(a).demandes) { Texte.dire(de, "§c" + a.getName() + " n'accepte pas les défis."); return; }
        }
        // Les deux se défient au même mode : c'est déjà un accord.
        Defi croise = recu(de, a);
        if (croise != null && croise.mode == mode) { accepter(de, a); return; }
        if (!envois.passe(List.of(de.getUniqueId(), a.getUniqueId()))) { Texte.dire(de, "§7" + a.getName() + " a déjà ton défi, attends un peu."); return; }
        recus.computeIfAbsent(a.getUniqueId(), k -> new HashMap<>()).put(de.getUniqueId(), new Defi(mode, points, groupes, System.currentTimeMillis() + 60_000));
        String manches = points > 1 ? " §7(" + points + " à gagner)" : "", qui = groupes ? de.getName() + " §7(groupe de " + (ga == null ? 1 : ga.membres.size()) + ")" : de.getName();
        Texte.dire(de, "Défi envoyé à §b" + a.getName() + " §8· §f" + mode.nom + manches);
        Texte.ligne(a, Texte.PREFIXE + "§b" + qui + " §fte défie en §e" + mode.nom + manches + " ", Texte.bouton("§a§l[Accepter]", "/accepter " + de.getName(), "§7Lancer le combat"), " ", Texte.bouton("§c[Refuser]", "/refuser " + de.getName(), null));
        Texte.son(a, Sound.NOTE_PLING, 1, 1.5f);
    }

    Defi recu(Player receveur, Player auteur) {
        Map<UUID, Defi> m = recus.get(receveur.getUniqueId());
        Defi d = m == null ? null : m.get(auteur.getUniqueId());
        if (d != null && System.currentTimeMillis() > d.jusqua) { m.remove(auteur.getUniqueId()); return null; }
        return d;
    }

    void accepter(Player j, Player auteur) {
        Defi d = recu(j, auteur);
        if (d == null) { Texte.dire(j, "§cCe défi n'est plus valable."); return; }
        if (pvp.travaux.enCours(d.mode.carte)) Texte.dire(auteur, "§b" + j.getName() + " §7accepte ton défi, l'arène se construit encore.");
        commencer(j, auteur, d);
    }

    // Accepté à temps : le délai ne compte plus pendant que l'arène se construit. Refusé, remplacé ou son auteur parti : il ne vaut plus.
    private void commencer(Player j, Player auteur, Defi d) {
        if (recus.get(j.getUniqueId()).get(auteur.getUniqueId()) != d) { Texte.dire(j, "§cCe défi n'est plus valable."); return; }
        if (pvp.travaux.attendre(d.mode.carte, j, () -> commencer(j, auteur, d))) return;
        recus.get(j.getUniqueId()).remove(auteur.getUniqueId());
        // Rejoint depuis le défi : les mêmes joueurs seraient dans les deux camps.
        if (d.groupes && pvp.groupes.de(j) != null && pvp.groupes.de(j) == pvp.groupes.de(auteur)) { Texte.dire(j, "§cVous êtes dans le même groupe : lance le combat depuis le groupe."); return; }
        List<Player> a = d.groupes ? pvp.groupes.equipe(auteur) : List.of(auteur), b = d.groupes ? pvp.groupes.equipe(j) : List.of(j);
        for (List<Player> l : List.of(a, b)) for (Player p : l) if (!pvp.libre(p)) { Texte.dire(j, "§c" + p.getName() + " n'est pas au lobby."); Texte.dire(auteur, "§c" + p.getName() + " n'est pas au lobby."); return; }
        List<List<Player>> camps = d.mode.partie() && d.mode.parEquipe == 1 && !d.mode.camarades ? Groupes.separer(List.of(a, b)) : List.of(a, b);
        Combat c = pvp.lancer(d.mode, camps, false, d.points);
        if (c != null) c.groupe = true; else { String r = pvp.refus(d.mode, camps); Texte.dire(j, r); Texte.dire(auteur, r); }
    }

    void refuser(Player j, Player auteur) {
        Defi d = recu(j, auteur);
        if (d == null) return;
        recus.get(j.getUniqueId()).remove(auteur.getUniqueId());
        Texte.dire(j, "Défi refusé.");
        Texte.dire(auteur, "§c" + j.getName() + " a refusé ton défi.");
    }

    void oublier(UUID u) { recus.remove(u); for (var m : recus.values()) m.remove(u); }
}
