package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import org.bukkit.Bukkit;
import org.bukkit.Sound;
import org.bukkit.entity.Player;

// Les groupes : jouer en équipe, à autant qu'on veut. Le chef lance des équipes (au hasard ou choisies),
// un chacun pour soi, un 2v2, ou défie un autre groupe.
final class Groupes {
    static final class Groupe {
        UUID chef; boolean ouvert;
        final Map<UUID, Integer> membres = new LinkedHashMap<>();   // camp choisi : 0 rouge, 1 bleu, -1 au hasard
        final Set<UUID> invites = new HashSet<>();
        List<Player> joueurs() { List<Player> l = new ArrayList<>(); for (UUID u : membres.keySet()) if (Bukkit.getPlayer(u) != null) l.add(Bukkit.getPlayer(u)); return l; }
        void dire(String t) { for (Player j : joueurs()) j.sendMessage("§d§lGROUPE §8» §f" + t); }
    }

    final Pvp pvp;
    final Map<UUID, Groupe> tous = new HashMap<>();
    private final Cadence annonces = new Cadence(30_000, 1), invitations = new Cadence(10_000, 1);

    Groupes(Pvp pvp) { this.pvp = pvp; }

    Groupe de(Player j) { return tous.get(j.getUniqueId()); }

    boolean chef(Player j) { Groupe g = de(j); return g != null && g.chef.equals(j.getUniqueId()); }

    // Le chef choisit le jeu pour tous ; sans groupe, chacun pour soi.
    boolean choisit(Player j) {
        if (de(j) == null || chef(j)) return true;
        Texte.dire(j, "§cSeul le chef du groupe choisit le jeu.");
        return false;
    }

    List<Player> equipe(Player j) { Groupe g = de(j); return g == null ? List.of(j) : g.joueurs(); }

    Groupe creer(Player j) {
        Groupe g = de(j);
        if (g != null) return g;
        g = new Groupe();
        g.chef = j.getUniqueId();
        g.membres.put(j.getUniqueId(), -1);
        tous.put(j.getUniqueId(), g);
        pvp.attente.quitter(j, false);
        pvp.accueil.barre(j);
        Texte.dire(j, "Groupe créé. §7Invite avec §f/groupe inviter <pseudo> §7ou ouvre-le à tous.");
        return g;
    }

    void ouvrir(Player j) {
        Groupe g = creer(j);
        if (!chef(j)) { Texte.dire(j, "§cSeul le chef peut ouvrir le groupe."); return; }
        g.ouvert = !g.ouvert;
        g.dire(g.ouvert ? "Le groupe est ouvert à tous." : "Le groupe est fermé.");
        if (g.ouvert && annonces.passe(j.getUniqueId())) for (Player x : Bukkit.getOnlinePlayers()) if (de(x) != g)
            Texte.ligne(x, Texte.PREFIXE + "§b" + j.getName() + " §7ouvre un groupe ", Texte.bouton("§a[Rejoindre]", "/groupe rejoindre " + j.getName(), "§7Entrer dans le groupe"));
    }

    void inviter(Player j, Player a) {
        if (a == j) return;
        Groupe g = creer(j);
        if (!chef(j)) { Texte.dire(j, "§cSeul le chef peut inviter."); return; }
        if (de(a) == g) { Texte.dire(j, "§c" + a.getName() + " est déjà dans le groupe."); return; }
        g.invites.add(a.getUniqueId());
        if (!invitations.passe(List.of(j.getUniqueId(), a.getUniqueId()))) { Texte.dire(j, "§7" + a.getName() + " vient d'être invité."); return; }
        g.dire("§b" + a.getName() + " §7est invité.");
        Texte.ligne(a, Texte.PREFIXE + "§b" + j.getName() + " §ft'invite dans son groupe ", Texte.bouton("§a§l[Rejoindre]", "/groupe rejoindre " + j.getName(), "§7Entrer dans le groupe"));
        Texte.son(a, Sound.NOTE_PLING, 1, 1.5f);
    }

    void rejoindre(Player j, Player hote) {
        Groupe g = de(hote);
        if (g == null) { Texte.dire(j, "§cCe groupe n'existe plus."); return; }
        if (de(j) == g) return;
        if (!g.ouvert && !g.invites.contains(j.getUniqueId())) { Texte.dire(j, "§cTu n'es pas invité dans ce groupe."); return; }
        if (de(j) != null) quitter(j);
        pvp.attente.quitter(j, false);
        for (Player x : g.joueurs()) pvp.attente.quitter(x, true);
        g.invites.remove(j.getUniqueId());
        g.membres.put(j.getUniqueId(), -1);
        tous.put(j.getUniqueId(), g);
        g.dire("§b" + j.getName() + " §7a rejoint le groupe §8(" + g.membres.size() + ")");
        for (Player x : g.joueurs()) if (pvp.libre(x)) pvp.accueil.barre(x);
    }

    void quitter(Player j) {
        Groupe g = de(j);
        if (g == null) return;
        pvp.attente.quitter(j, true);
        g.dire("§b" + j.getName() + " §7a quitté le groupe.");
        g.membres.remove(j.getUniqueId());
        tous.remove(j.getUniqueId());
        if (g.membres.isEmpty()) return;
        if (g.chef.equals(j.getUniqueId())) { g.chef = g.membres.keySet().iterator().next(); Player c = Bukkit.getPlayer(g.chef); if (c != null) g.dire("§b" + c.getName() + " §7devient le chef."); }
        // Sa barre dépend du nombre de membres.
        Player chef = Bukkit.getPlayer(g.chef);
        if (chef != null && pvp.libre(chef)) pvp.accueil.barre(chef);
        if (j.isOnline() && pvp.libre(j)) pvp.accueil.barre(j);
    }

    void exclure(Player j, Player a) {
        if (!chef(j) || a == j || de(a) != de(j)) { Texte.dire(j, "§cImpossible."); return; }
        Texte.dire(a, "§cTu as été retiré du groupe.");
        quitter(a);
    }

    void dissoudre(Player j) {
        if (!chef(j)) { quitter(j); return; }
        Groupe g = de(j);
        pvp.attente.quitter(j, true);
        g.dire("Le groupe est dissous.");
        List<Player> l = g.joueurs();
        for (UUID u : new ArrayList<>(g.membres.keySet())) tous.remove(u);
        for (Player x : l) if (pvp.libre(x)) pvp.accueil.barre(x);
    }

    // ---------- combats du groupe ----------

    boolean pret(Player j) {
        if (!chef(j)) { Texte.dire(j, "§cSeul le chef du groupe peut lancer."); return false; }
        for (Player x : de(j).joueurs()) if (!pvp.libre(x)) { Texte.dire(j, "§c" + x.getName() + " n'est pas au lobby."); return false; }
        if (de(j).joueurs().size() < 2) { Texte.dire(j, "§cIl faut être au moins deux."); return false; }
        return true;
    }

    // Deux camps : ceux que le chef a choisis, puis les autres au hasard du côté le moins nombreux.
    List<List<Player>> camps(Groupe g) {
        List<Player> a = new ArrayList<>(), b = new ArrayList<>(), reste = new ArrayList<>();
        for (Player j : g.joueurs()) { int c = g.membres.get(j.getUniqueId()); (c == 0 ? a : c == 1 ? b : reste).add(j); }
        Collections.shuffle(reste, pvp.hasard);
        for (Player j : reste) (a.size() < b.size() || a.size() == b.size() && pvp.hasard.nextBoolean() ? a : b).add(j);
        return List.of(a, b);
    }

    void equipes(Player j, Mode m) {
        if (!pret(j) || pvp.travaux.attendre(m.carte, j, () -> equipes(j, m))) return;
        List<List<Player>> c = camps(de(j));
        if (c.get(0).isEmpty() || c.get(1).isEmpty()) { Texte.dire(j, "§cIl faut quelqu'un dans chaque équipe."); return; }
        Combat k = pvp.lancer(m, c, false, 0);
        if (k != null) k.groupe = true; else Texte.dire(j, pvp.refus(m, c));
    }

    void chacunPourSoi(Player j, Mode m) {
        if (!pret(j) || pvp.travaux.attendre(m.carte, j, () -> chacunPourSoi(j, m))) return;
        List<Player> l = new ArrayList<>(de(j).joueurs());
        Collections.shuffle(l, pvp.hasard);
        List<List<Player>> c = separer(List.of(l));
        if (pvp.lancer(m, c, false, 0) == null) Texte.dire(j, pvp.refus(m, c));
    }

    static List<List<Player>> separer(List<List<Player>> camps) { List<List<Player>> c = new ArrayList<>(); for (List<Player> l : camps) for (Player j : l) c.add(List.of(j)); return c; }
}
