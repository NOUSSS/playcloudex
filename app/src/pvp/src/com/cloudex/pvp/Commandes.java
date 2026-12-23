package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.List;
import java.util.stream.Stream;
import org.bukkit.Bukkit;
import org.bukkit.command.Command;
import org.bukkit.command.CommandSender;
import org.bukkit.command.TabExecutor;
import org.bukkit.entity.Player;

// Les commandes. Tout se fait aussi depuis les menus du lobby, sauf les réglages du recul.
final class Commandes implements TabExecutor {
    final Pvp pvp;

    Commandes(Pvp pvp) { this.pvp = pvp; }

    @Override
    public boolean onCommand(CommandSender s, Command k, String nom, String[] a) {
        if (k.getName().equals("cloudex-direct")) { if (!(s instanceof Player)) pvp.garde.commande(a); return true; }
        if (k.getName().equals("recul")) { recul(s, a); return true; }
        if (!(s instanceof Player j)) { s.sendMessage("Commande réservée aux joueurs."); return true; }
        Player autre = a.length > 0 ? Bukkit.getPlayer(a[0]) : null;
        switch (k.getName()) {
            case "spawn" -> { pvp.attente.quitter(j, true); pvp.auLobby(j); }
            case "parkour" -> pvp.parkour.aller(j);
            case "duel" -> {
                if (a.length == 0) pvp.menus.joueurs(j, "§8Défier", pvp::libre, "§aClic : choisir le mode", (p, x) -> pvp.menus.defi(p, x));
                else if (autre == null) absent(j, a[0]);
                else {
                    Mode m = a.length > 1 ? Mode.par(a[1]) : null;
                    if (m == null) pvp.menus.defi(j, autre); else pvp.duels.proposer(j, autre, m, a.length > 2 ? entier(a[2], 1, 10) : 0);
                }
            }
            case "accepter" -> { if (autre == null) absent(j, a.length > 0 ? a[0] : "Ce joueur"); else pvp.duels.accepter(j, autre); }
            case "refuser" -> { if (autre != null) pvp.duels.refuser(j, autre); }
            case "pret" -> pvp.attente.mettrePret(j, true);
            case "rejouer" -> pvp.rejouer.pret(j);
            case "inv" -> { if (a.length == 2) pvp.resultats.montrer(j, entier(a[0], 0, Integer.MAX_VALUE), a[1]); }
            case "file" -> {
                if (a.length > 0 && a[0].equals("parties")) { pvp.menus.parties(j); return true; }
                int taille = a.length > 1 ? entier(a[1], 1, 2) : 1;
                // Bouton du résumé, cliqué avant le retour au lobby.
                Combat c = pvp.combat(j);
                if (c != null && c.etat == Combat.Etat.FINI) pvp.auLobby(j);
                if (a.length == 0) pvp.menus.file(j, 1);
                else if (a[0].equals("quitter")) pvp.attente.quitter(j, true);
                else if (a[0].equals("tous")) pvp.attente.entrer(j, null, taille);
                else { Mode m = Mode.par(a[0]); if (m == null) Texte.dire(j, "§cMode inconnu."); else pvp.attente.entrer(j, m, taille); }
            }
            case "ffa" -> { Mode m = a.length > 0 ? Mode.par(a[0]) : null; if (m == null) pvp.menus.libre(j); else if (!pvp.libre(j)) Texte.dire(j, "§cRetourne d'abord au lobby."); else pvp.entrerLibre(j, m); }
            case "regarder" -> {
                if (a.length == 0) pvp.menus.regarder(j);
                else if (autre == null) absent(j, a[0]);
                else if (pvp.combat(autre) == null) Texte.dire(j, "§c" + autre.getName() + " n'est pas en combat.");
                else pvp.regarder(j, pvp.combat(autre));
            }
            case "groupe" -> groupe(j, a);
            case "stats" -> { Player q = autre == null ? j : autre; if (a.length > 0 && autre == null) absent(j, a[0]); else pvp.menus.profil(j, pvp.fiche(q), q.getName()); }
            case "kit" -> { Mode m = a.length > 0 ? Mode.par(a[0]) : null; if (m == null) pvp.menus.kits(j); else pvp.menus.editer(j, m); }
            case "ping" -> { Player q = autre == null ? j : autre; Texte.dire(j, q.getName() + " §8» " + Affichage.couleurPing(Affichage.ping(q))); }
            default -> { return false; }
        }
        return true;
    }

    static void absent(Player j, String nom) { Texte.dire(j, "§c" + nom + " n'est pas en ligne."); }

    static int entier(String t, int min, int max) { try { return Math.max(min, Math.min(max, Integer.parseInt(t))); } catch (NumberFormatException e) { return min; } }

    void groupe(Player j, String[] a) {
        Player x = a.length > 1 ? Bukkit.getPlayer(a[1]) : null;
        if (a.length > 1 && x == null) { absent(j, a[1]); return; }
        switch (a.length == 0 ? "" : a[0].toLowerCase()) {
            case "creer", "créer" -> pvp.groupes.creer(j);
            case "ouvrir" -> pvp.groupes.ouvrir(j);
            case "inviter" -> { if (x == null) pvp.menus.inviter(j); else pvp.groupes.inviter(j, x); }
            case "rejoindre" -> { if (x != null) pvp.groupes.rejoindre(j, x); }
            case "quitter" -> pvp.groupes.quitter(j);
            case "exclure" -> { if (x != null) pvp.groupes.exclure(j, x); }
            case "dissoudre" -> pvp.groupes.dissoudre(j);
            default -> { if (pvp.libre(j)) pvp.menus.groupe(j); else Texte.dire(j, "§f/groupe §7inviter, rejoindre, quitter, exclure, ouvrir, dissoudre"); }
        }
    }

    // /recul : les profils ; /recul <profil> <valeur> <nombre> : régler en jeu, gardé.
    void recul(CommandSender s, String[] a) {
        if (a.length < 3) {
            for (var e : pvp.recul.profils.entrySet()) if (a.length == 0 || e.getKey().equals(a[0])) {
                StringBuilder b = new StringBuilder("§b" + e.getKey());
                for (var v : e.getValue().valeurs().entrySet()) b.append(" §7").append(v.getKey()).append(" §f").append(v.getValue());
                s.sendMessage(b.toString());
            }
            s.sendMessage("§7/recul <profil> <valeur> <nombre>");
            return;
        }
        Recul.Profil p = pvp.recul.profils.get(a[0]);
        try {
            if (p == null || !p.regler(a[1], Double.parseDouble(a[2].replace(',', '.')))) { s.sendMessage("§cProfil ou valeur inconnus."); return; }
        } catch (NumberFormatException e) { s.sendMessage("§cNombre attendu."); return; }
        pvp.recul.ecrire(a[0], pvp.getConfig());
        pvp.saveConfig();
        s.sendMessage(Texte.PREFIXE + a[0] + " §7" + a[1] + " §f" + a[2]);
    }

    @Override
    public List<String> onTabComplete(CommandSender s, Command k, String nom, String[] a) {
        Stream<String> joueurs = Bukkit.getOnlinePlayers().stream().map(Player::getName), modes = Mode.TOUS.stream().map(m -> m.id);
        Stream<String> c = switch (k.getName()) {
            case "duel" -> a.length == 1 ? joueurs : a.length == 2 ? modes : Stream.empty();
            case "file", "ffa", "kit" -> a.length == 1 ? modes : Stream.empty();
            case "groupe" -> a.length == 1 ? Stream.of("inviter", "rejoindre", "quitter", "exclure", "ouvrir", "dissoudre") : joueurs;
            case "recul" -> a.length == 1 ? pvp.recul.profils.keySet().stream() : a.length == 2 && pvp.recul.profils.containsKey(a[0]) ? pvp.recul.profils.get(a[0]).valeurs().keySet().stream() : Stream.empty();
            case "accepter", "refuser", "regarder", "stats", "ping" -> joueurs;
            default -> Stream.empty();
        };
        String debut = a[a.length - 1].toLowerCase();
        return new ArrayList<>(c.filter(x -> x.toLowerCase().startsWith(debut)).toList());
    }
}
