package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collection;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// Rejouer la partie qui vient de finir : mêmes joueurs, mêmes camps, même mode. Un bouton dans le résumé et
// un papier en main au lobby ; elle repart dès que tous l'ont dit. Une partie à plusieurs (Mode.partie) n'attend
// personne : chacun retourne dans sa salle d'attente.
final class Rejouer {
    static final int CASE = 5;
    static final long DUREE = 30_000;

    static final class Offre {
        final Mode mode; final int points; final boolean classe, file, chacun;
        final List<List<UUID>> camps = new ArrayList<>();
        final Set<UUID> prets = new LinkedHashSet<>();
        long jusqua = Long.MAX_VALUE;    // compté depuis le retour au lobby
        boolean prevenus;                // plus d'arène : dit une seule fois
        Offre(Combat c) { mode = c.mode; points = c.points; classe = c.classe; file = c.file; chacun = c.chacun; }
        List<UUID> tous() { return camps.stream().flatMap(List::stream).toList(); }
        String compte() { return prets.size() + "/" + tous().size(); }
    }

    final Pvp pvp;
    final List<Offre> offres = new ArrayList<>();

    Rejouer(Pvp pvp) { this.pvp = pvp; }

    Offre de(Player j) { for (Offre o : offres) if (o.tous().contains(j.getUniqueId())) return o; return null; }

    static List<Player> joueurs(Collection<UUID> l) { return l.stream().map(Bukkit::getPlayer).filter(j -> j != null).toList(); }

    static net.md_5.bungee.api.chat.BaseComponent bouton(Mode m) { return Texte.bouton("§a§l[Rejouer]", "/rejouer", m.partie() ? "§7Attendre une autre partie de §f" + m.nom : "§7Refaire un §f" + m.nom + " §7avec les mêmes joueurs"); }

    // À la fin d'un combat. Qui est rentré au lobby avant la fin, ou est revenu regarder, peut rejouer aussi.
    // En équipes, il faut tout le monde ; à chacun pour soi, deux suffisent.
    void proposer(Combat c) {
        Offre o = new Offre(c);
        List<Player> rentres = new ArrayList<>();
        for (Combat.Equipe e : c.equipes) {
            List<UUID> l = new ArrayList<>();
            for (Combat.Combattant m : e.membres) {
                Player j = m.joueur();
                boolean rentre = m.rentre && pvp.libre(j) && pvp.attente.de(j) == null && de(j) == null, regarde = m.rentre && j != null && pvp.combat(j) == c;
                if (j != null && (m.present || rentre || regarde)) { l.add(m.id); if (rentre) rentres.add(j); }
                else if (!c.chacun && !c.mode.partie()) return;
            }
            if (!l.isEmpty()) o.camps.add(l);
        }
        if (o.camps.size() < (c.mode.partie() ? 1 : 2)) return;
        offres.add(o);
        for (Player j : rentres) { pvp.accueil.barre(j); Texte.ligne(j, Texte.PREFIXE + "§b" + c.mode.nom + " §7est fini ", bouton(c.mode)); }
    }

    void pret(Player j) {
        Offre o = de(j);
        if (o == null) { Texte.dire(j, "§cPas de partie à rejouer."); return; }
        if (o.mode.partie()) {
            o.prets.add(j.getUniqueId());
            if (!rentres(o)) { Texte.son(j, Sound.CLICK, 1, 1.2f); Texte.barre(j, "§aTu rejoues dès que la partie est finie"); }
            return;
        }
        if (!o.prets.add(j.getUniqueId())) { Texte.barre(j, o.prevenus ? "§7En attente d'une arène" : "§7En attente des autres §f" + o.compte()); return; }
        Texte.son(j, Sound.CLICK, 1, 1.2f);
        if (o.prets.size() == o.tous().size()) { for (Player x : joueurs(o.prets)) { pvp.accueil.barre(x); Texte.barre(x, "§aTout le monde est prêt"); } return; }
        Texte.dire(j, "§aPrêt à rejouer §7" + o.compte());
        for (Player x : joueurs(o.tous())) {
            pvp.accueil.barre(x);
            if (o.prets.contains(x.getUniqueId())) continue;
            Texte.ligne(x, Texte.PREFIXE + "§b" + j.getName() + " §7veut rejouer §f" + o.compte() + " ", bouton(o.mode));
            Texte.son(x, Sound.NOTE_PLING, 1, 1.5f);
        }
    }

    // Ces joueurs font autre chose (file, autre combat, déconnexion). Ne lance rien d'ici : on peut être au
    // milieu d'un autre lancement, qui a déjà choisi son arène.
    void quitter(Collection<Player> partis) {
        for (Offre o : List.copyOf(offres)) {
            List<Player> l = partis.stream().filter(j -> o.tous().contains(j.getUniqueId())).toList();
            if (l.isEmpty()) continue;
            for (Player j : l) { o.prets.remove(j.getUniqueId()); for (List<UUID> c : o.camps) c.remove(j.getUniqueId()); }
            boolean fini = o.mode.partie() ? o.tous().isEmpty() : !o.chacun || o.camps.stream().filter(c -> !c.isEmpty()).count() < 2;
            if (fini) for (Player x : joueurs(o.prets)) Texte.dire(x, "§c" + l.get(0).getName() + " ne rejoue pas.");
            if (fini) fermer(o); else for (Player x : joueurs(o.tous())) pvp.accueil.barre(x);
            for (Player j : l) pvp.accueil.barre(j);
        }
    }

    // Tous sont rentrés du combat.
    boolean rentres(Offre o) { return joueurs(o.tous()).stream().allMatch(pvp::libre); }

    void fermer(Offre o) { offres.remove(o); for (Player x : joueurs(o.tous())) pvp.accueil.barre(x); }

    void tic() {
        for (Offre o : List.copyOf(offres)) {
            if (!offres.contains(o)) continue;
            if (!rentres(o)) continue;
            if (o.jusqua == Long.MAX_VALUE) o.jusqua = System.currentTimeMillis() + DUREE;
            boolean fin = System.currentTimeMillis() > o.jusqua;
            if (o.mode.partie()) {
                // Un groupe y va d'un bloc : le premier qui clique emmène les autres. Refusé (groupe trop grand,
                // un membre occupé), il garde son papier.
                for (UUID u : List.copyOf(o.prets)) if (o.prets.remove(u)) pvp.attente.entrer(Bukkit.getPlayer(u), o.mode, 0);
                if (fin) fermer(o);
                continue;
            }
            if (o.prets.size() == o.tous().size() || (fin || o.prevenus) && o.chacun && o.prets.size() > 1) {
                if (lancer(o)) { fermer(o); continue; }
                if (!o.prevenus) {
                    for (Player j : joueurs(o.prets)) Texte.dire(j, "§cToutes les arènes sont prises§7, la partie part dès qu'une se libère.");
                    o.prevenus = true; o.jusqua = System.currentTimeMillis() + 4 * DUREE; fin = false;
                }
            }
            if (!fin) continue;
            String absents = String.join("§7, §f", joueurs(o.tous()).stream().filter(x -> !o.prets.contains(x.getUniqueId())).map(Player::getName).toList());
            for (Player j : joueurs(o.prets)) Texte.dire(j, absents.isEmpty() ? "§cToujours pas d'arène libre." : "§7Pas de réponse de §f" + absents + "§7.");
            fermer(o);
        }
    }

    boolean lancer(Offre o) {
        List<List<Player>> camps = new ArrayList<>();
        for (List<UUID> e : o.camps) { List<Player> l = joueurs(e.stream().filter(o.prets::contains).toList()); if (!l.isEmpty()) camps.add(l); }
        Combat c = pvp.lancer(o.mode, camps, o.classe, o.points);
        if (c == null) return false;
        c.file = o.file;
        // Le papier était en main : on repart avec la première case, comme depuis la file.
        for (List<Player> l : camps) for (Player j : l) j.getInventory().setHeldItemSlot(0);
        return true;
    }
}
