package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import net.md_5.bungee.api.chat.TextComponent;
import org.bukkit.Bukkit;
import org.bukkit.ChatColor;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;
import org.bukkit.scoreboard.DisplaySlot;
import org.bukkit.scoreboard.Objective;
import org.bukkit.scoreboard.Scoreboard;
import org.bukkit.scoreboard.Team;

// Le tableau de droite, la couleur des pseudos, la vie sous les pseudos et la liste des joueurs. Un
// tableau par joueur ; seules les lignes qui changent partent, donc rien ne clignote.
final class Affichage {
    static final class Tableau {
        final Scoreboard s = Bukkit.getScoreboardManager().getNewScoreboard();
        final Objective cote = s.registerNewObjective("cote", "dummy");
        Objective vie;
        List<String> avant = new ArrayList<>();
        final Map<String, String> noms = new HashMap<>();   // pseudo -> son équipe
        String pied = "";

        Tableau() { cote.setDisplayName(Texte.TITRE); cote.setDisplaySlot(DisplaySlot.SIDEBAR); }

        static String cle(int i) { return ChatColor.values()[i] + "§r"; }

        void ecrire(List<String> l) {
            if (l.equals(avant)) return;
            for (int i = 0; i < l.size(); i++) {
                if (i < avant.size() && l.size() == avant.size() && l.get(i).equals(avant.get(i))) continue;
                Team t = s.getTeam("l" + i);
                if (t == null) { t = s.registerNewTeam("l" + i); t.addEntry(cle(i)); }
                String[] m = couper(l.get(i));
                if (!t.getPrefix().equals(m[0])) t.setPrefix(m[0]);
                if (!t.getSuffix().equals(m[1])) t.setSuffix(m[1]);
                if (l.size() != avant.size()) cote.getScore(cle(i)).setScore(l.size() - i);
            }
            for (int i = l.size(); i < avant.size(); i++) s.resetScores(cle(i));
            avant = l;
        }

        // 16 caractères devant, 16 derrière : la limite de la 1.8.
        static String[] couper(String t) {
            if (t.length() <= 16) return new String[] { t, "" };
            int k = t.charAt(15) == ChatColor.COLOR_CHAR ? 15 : 16;
            String a = t.substring(0, k), b = ChatColor.getLastColors(a) + t.substring(k);
            return new String[] { a, b.length() > 16 ? b.substring(0, 16) : b };
        }

        void nom(String pseudo, String couleur, boolean cache) {
            String n = "c" + couleur.replace("§", "") + (cache ? "x" : "");
            if (n.equals(noms.put(pseudo, n))) return;
            Team t = s.getTeam(n);
            if (t == null) { t = s.registerNewTeam(n); t.setPrefix(couleur); if (cache) { t.setNameTagVisibility(org.bukkit.scoreboard.NameTagVisibility.NEVER); t.setCanSeeFriendlyInvisibles(false); } }
            t.addEntry(pseudo);
        }
    }

    final Pvp pvp;
    final Map<UUID, Tableau> tableaux = new HashMap<>();

    Affichage(Pvp pvp) { this.pvp = pvp; }

    void arrivee(Player j) { Tableau t = new Tableau(); tableaux.put(j.getUniqueId(), t); j.setScoreboard(t.s); rafraichir(j); }

    void depart(Player j) { tableaux.remove(j.getUniqueId()); for (Tableau t : tableaux.values()) t.noms.remove(j.getName()); }

    static int ping(Player j) { return ((CraftPlayer) j).getHandle().ping; }

    static String couleurPing(int p) { return (p < 50 ? "§a" : p < 100 ? "§e" : "§c") + p + " ms"; }

    void tic() { if (pvp.tic % 3 == 0) for (Player j : Bukkit.getOnlinePlayers()) rafraichir(j); }

    void rafraichir(Player j) {
        Tableau t = tableaux.get(j.getUniqueId());
        if (t == null) return;
        Combat c = pvp.combat(j);
        boolean montre = pvp.fiche(j).tableau;
        t.ecrire(!montre ? List.of() : c == null ? lobby(j) : c.membre(j) != null ? combat(j, c, c.membre(j)) : spectateur(c));
        for (Player x : Bukkit.getOnlinePlayers()) t.nom(x.getName(), couleur(j, c, x), c != null && c.mode.secret && c.etat != Combat.Etat.FINI && (pvp.combat(x) == c || c.membre(x) != null));
        // Sous les pseudos : la vie, ou ce que le jeu y compte (l'étape au Deathrun).
        String sous = c == null ? null : c.mode.voirSante ? "§c❤" : c.jeu.sousNom();
        if (t.vie != null && !t.vie.getDisplayName().equals(sous)) { t.vie.unregister(); t.vie = null; }
        if (sous != null && t.vie == null) { t.vie = t.s.registerNewObjective("vie", "dummy"); t.vie.setDisplayName(sous); t.vie.setDisplaySlot(DisplaySlot.BELOW_NAME); }
        if (sous != null) for (Player x : c.presents()) { int v = c.mode.voirSante ? (int) Math.ceil(x.getHealth() + ((CraftPlayer) x).getHandle().getAbsorptionHearts()) : c.jeu.sousNom(c.membre(x)); if (t.vie.getScore(x.getName()).getScore() != v) t.vie.getScore(x.getName()).setScore(v); }
        String pied = "\n§7" + Bukkit.getOnlinePlayers().size() + " en ligne §8· §7ping " + couleurPing(ping(j)) + (pvp.adresse.isEmpty() ? "" : "\n§b" + pvp.adresse);
        if (pvp.tic % 60 == 0 && !pied.equals(t.pied) || t.pied.isEmpty()) { t.pied = pied; j.setPlayerListHeaderFooter(TextComponent.fromLegacyText("\n" + Texte.TITRE + "\n"), TextComponent.fromLegacyText(pied)); }
    }

    String couleur(Player j, Combat c, Player x) {
        Combat d = pvp.combat(x);
        if (c == null) return d == null ? (pvp.groupes.de(j) != null && pvp.groupes.de(j) == pvp.groupes.de(x) ? "§d" : "§f") : "§7";
        Combat.Combattant m = c.membre(j), y = d == c ? c.membre(x) : null;
        if (y == null || c.mode.secret && c.etat != Combat.Etat.FINI) return "§7";
        if (y == m && c.jeu.fantomes()) return "§7";
        ChatColor propre = c.jeu.couleur(y);
        if (propre != null) return propre.toString();
        if (m == null || c.mode.respawn()) return y.equipe.couleur.toString();
        return y.equipe == m.equipe ? "§a" : "§c";
    }

    List<String> lobby(Player j) {
        List<String> l = new ArrayList<>();
        l.add("§8" + "§m                    ");
        l.add("§7En ligne §f" + Bukkit.getOnlinePlayers().size());
        l.add("§7En combat §f" + pvp.combats.size());
        Attente.Place p = pvp.attente.de(j);
        if (p != null) {
            l.add("");
            boolean salle = p.taille == 0;
            l.add((salle ? "§bSalle d'attente §7" : "§bRecherche §7") + Texte.temps((System.currentTimeMillis() - p.depuis) / 1000));
            l.add(" §f" + (p.modes == null ? "Tous les modes" : p.modes.size() == 1 ? p.modes.get(0).nom : p.modes.size() + " modes") + (p.taille > 0 ? " §7" + p.taille + "v" + p.taille : ""));
            if (salle) {
                // En vert ceux qui sont prêts, les autres d'abord : ce sont eux qu'on attend.
                List<Player> tous = new ArrayList<>(Attente.joueurs(pvp.attente.salle(p.modes.get(0))));
                tous.sort(java.util.Comparator.comparing(pvp.attente::pret));
                l.add(" §7Prêts §f" + tous.stream().filter(pvp.attente::pret).count() + "§7/" + tous.size());
                int max = tous.size() > 5 ? 4 : 5;    // 15 lignes au plus en 1.8
                for (Player x : tous.subList(0, Math.min(max, tous.size()))) l.add((pvp.attente.pret(x) ? " §a" : " §7") + x.getName());
                if (tous.size() > max) l.add(" §7+" + (tous.size() - max));
                fin(l);
                return l;
            }
        }
        Rejouer.Offre o = pvp.rejouer.de(j);
        if (o != null && !o.salle && !o.prets.isEmpty()) {
            l.add("    ");
            l.add("§aRejouer §7" + Texte.temps(Math.max(0, Math.min(o.prevenus ? Long.MAX_VALUE : Rejouer.DUREE, o.jusqua - System.currentTimeMillis())) / 1000));
            l.add(" §f" + o.mode.nom + " §7" + o.compte());
        }
        Groupes.Groupe g = pvp.groupes.de(j);
        if (g != null) {
            l.add(" ");
            l.add("§dGroupe §7(" + g.membres.size() + ")");
            // 15 lignes au plus en 1.8.
            int n = 0, max = o != null && !o.salle && !o.prets.isEmpty() ? 3 : 5;
            for (Player x : g.joueurs()) if (n++ < max) l.add(" §f" + x.getName() + (g.chef.equals(x.getUniqueId()) ? " §6★" : ""));
            if (g.membres.size() > max) l.add(" §7+" + (g.membres.size() - max));
        }
        fin(l);
        return l;
    }

    // Quinze lignes au plus : une longue liste de joueurs passe avant les filets, les blancs et l'adresse.
    static List<String> serrer(List<String> l) {
        if (l.size() > 15) l.removeIf(x -> x.contains("§m") || x.isBlank());
        while (l.size() > 15) l.remove(l.size() - 1);
        return l;
    }

    void fin(List<String> l) { if (!pvp.adresse.isEmpty()) { l.add("  "); l.add("§b" + pvp.adresse); } l.add("§8§r" + "§8§m                    "); }

    static String pastilles(Combat c, Combat.Equipe e) {
        int n = Math.min(c.points, 7);
        return e.couleur + "⬤".repeat(Math.min(n, e.points)) + "§7" + "⬤".repeat(Math.max(0, n - e.points));
    }

    static String vies(Combat.Equipe e) { int n = Math.max(0, e.membres.stream().mapToInt(x -> x.present ? x.vies : 0).sum()); return n > 8 ? "❤ " + n : "❤".repeat(n); }

    List<String> combat(Player j, Combat c, Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        l.add("§8" + "§m                    ");
        if (c.libre) {
            l.add("§b" + c.mode.nom); l.add("§7Joueurs §f" + c.combattants.size()); l.add(""); l.add("§7Tués §f" + m.tues); l.add("§7Morts §f" + m.morts); l.add("§7Ping " + couleurPing(ping(j)));
            fin(l);
            return l;
        }
        List<String> propres = c.jeu.lignes(m);
        if (propres != null) { l.add("§b" + c.mode.nom + " §7" + Texte.temps(c.duree())); l.addAll(propres); fin(l); return serrer(l); }
        if (!c.chacun && c.equipes.size() > 2) {
            l.add("§b" + c.mode.nom + " §7" + Texte.temps(c.duree()));
            for (Combat.Equipe e : c.equipes) { long n = e.membres.stream().filter(x -> x.present && (x.vivant || x.retour >= 0)).count(); l.add(e.couleur + e.nom + " §8» " + (n > 0 ? "§f" + n : "§7éliminé") + (e == m.equipe ? " §7(toi)" : "")); }
            l.add("§7Tués §f" + m.tues);
            fin(l);
            return l;
        }
        if (c.chacun) {
            l.add("§b" + c.mode.nom + " §7" + Texte.temps(c.duree()));
            l.add("§7Restants §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
            if (c.mode.frapper) l.add("§7Tués §f" + m.tues);
            if (c.points > 1) l.add("§7Manches §f" + m.equipe.points + "§7/" + c.points);
            if (c.mode.but == Mode.But.COUPS) l.add("§7Coups §f" + m.coups + "§7/" + c.mode.coups);
            if (c.mode.vies > 0) l.add("§7Vies §f" + m.vies);
            fin(l);
            return l;
        }
        Combat.Equipe moi = m.equipe, lui = c.equipes.get(1 - moi.n);
        boolean seul = lui.membres.size() == 1;
        l.add("§7Contre §f" + (seul ? lui.membres.get(0).nom : lui.membres.size() + " joueurs"));
        l.add("§b" + c.mode.nom + " §7" + Texte.temps(c.duree()));
        l.add("");
        switch (c.mode.but) {
            case COUPS -> {
                int a = moi.membres.stream().mapToInt(x -> x.coups).sum(), b = lui.membres.stream().mapToInt(x -> x.coups).sum(), but = c.mode.coups * moi.membres.size(), sien = c.mode.coups * lui.membres.size();
                l.add("§7Coups " + (a >= b ? "§a(+" : "§c(-") + Math.abs(a - b) + ")");
                l.add(" §aToi §f" + a + "§7/" + but);
                l.add(" §cLui §f" + b + "§7/" + sien);
                l.add(m.serie > 1 ? " §e" + m.serie + " à la suite" : " ");
            }
            case PONT, LIT_SAUT -> { l.add(moi.couleur + "[" + moi.nom.charAt(0) + "] " + pastilles(c, moi)); l.add(lui.couleur + "[" + lui.nom.charAt(0) + "] " + pastilles(c, lui)); l.add("§7Tués §f" + m.tues); }
            case LITS -> { for (Combat.Equipe e : List.of(moi, lui)) l.add(e.couleur + e.nom + " §8» " + (e.lit ? "§a✔" : "§f" + e.membres.stream().filter(x -> x.present && (x.vivant || x.retour >= 0)).count()) + (e == moi ? " §7(toi)" : "")); l.add("§7Tués §f" + m.tues); }
            case VIES -> { for (Combat.Equipe e : List.of(moi, lui)) l.add(e.couleur + e.nom + " §c" + vies(e) + (e == moi ? " §7(toi)" : "")); }
            default -> {
                if (c.points > 1) l.add("§7Manches §a" + moi.points + " §7- §c" + lui.points);
                if (moi.membres.size() > 1 || !seul) l.add("§7En vie §a" + moi.membres.stream().filter(x -> x.vivant).count() + " §7- §c" + lui.membres.stream().filter(x -> x.vivant).count());
            }
        }
        if (!l.get(l.size() - 1).isEmpty()) l.add("   ");
        l.add("§7Ton ping " + couleurPing(ping(j)));
        Player a = seul ? lui.membres.get(0).joueur() : null;
        if (a != null) l.add("§7Son ping " + couleurPing(ping(a)));
        fin(l);
        return l;
    }

    List<String> spectateur(Combat c) {
        List<String> l = new ArrayList<>();
        l.add("§8" + "§m                    ");
        l.add("§b" + c.mode.nom + " §7" + Texte.temps(c.duree()));
        l.add("§7" + c.terrain.carte.nom);
        l.add("");
        List<String> propres = c.jeu.lignes(null);
        if (propres != null) { l.addAll(propres); fin(l); return serrer(l); }
        if (!c.libre && c.equipes.size() == 2) for (Combat.Equipe e : c.equipes) {
            l.add(e.couleur + (e.membres.size() == 1 ? e.noms() : e.nom));
            int coups = e.membres.stream().mapToInt(x -> x.coups).sum();
            Player p = e.membres.size() == 1 ? e.membres.get(0).joueur() : null;
            l.add(" §f" + (c.mode.but == Mode.But.COUPS ? coups + " coups" : c.points > 1 ? e.points + " / " + c.points : p == null ? coups + " coups" : Texte.dixieme(p.getHealth() / 2) + " §c❤") + (p == null ? "" : " §7" + ping(p) + " ms") + (e.n == 0 ? "" : " "));
        }
        else l.add("§7Joueurs §f" + c.combattants.size());
        fin(l);
        return l;
    }
}
