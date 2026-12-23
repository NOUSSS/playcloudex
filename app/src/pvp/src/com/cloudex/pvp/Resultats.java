package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import net.md_5.bungee.api.chat.BaseComponent;
import org.bukkit.Bukkit;
import org.bukkit.Material;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.potion.PotionEffect;

// La fin d'un combat : bilans, ELO, résumé dans le chat, inventaires à regarder et de quoi rejouer.
final class Resultats {
    final Pvp pvp;
    final Map<Integer, Combat> gardes = new LinkedHashMap<>() {
        @Override protected boolean removeEldestEntry(Map.Entry<Integer, Combat> e) { return size() > 30; }
    };

    Resultats(Pvp pvp) { this.pvp = pvp; }

    void terminer(Combat c) {
        gardes.put(c.id, c);
        Combat.Equipe g = c.gagnante;
        if (g != null) {
            if (c.classe) classer(c, g);
            for (Combat.Combattant m : c.combattants.values()) {
                Fiche f = pvp.fiche(m.id, m.nom);
                Fiche.Bilan b = f.bilan(c.mode);
                b.tues += m.tues; b.morts += m.morts;
                if (m.equipe == g) { b.victoires++; b.serie++; b.meilleureSerie = Math.max(b.meilleureSerie, b.serie); } else { b.defaites++; b.serie = 0; }
                pvp.garder(f);
            }
            pvp.accueil.classements();
        }
        pvp.rejouer.proposer(c);
        String trait = "§8§m                                                    ";
        for (Player j : c.presents()) {
            j.sendMessage(trait);
            if (g == null) j.sendMessage("  §eÉgalité §8· §7" + c.mode.nom);
            else {
                List<Object> l = new ArrayList<>(List.of("  §aGagnant §8» "));
                lister(l, c, g);
                Texte.ligne(j, l.toArray());
                l = new ArrayList<>(List.of("  §cPerdant §8» "));
                boolean premier = true;
                List<Combat.Equipe> perdants = new ArrayList<>(c.equipes);
                perdants.sort(java.util.Comparator.comparingInt(e -> e.rang));
                for (Combat.Equipe e : perdants) if (e != g) { if (!premier) l.add("§7, "); lister(l, c, e); premier = false; }
                Texte.ligne(j, l.toArray());
            }
            Combat.Combattant m = c.membre(j);
            if (c.classe && g != null) {
                // À deux, les deux ELO ; à plus, le sien.
                if (c.combattants.size() == 2) { Combat.Combattant x = g.membres.get(0), y = c.equipes.get(1 - g.n).membres.get(0); j.sendMessage("  §7ELO §8» §a" + x.nom + " " + elo(x) + " §8· §c" + y.nom + " " + elo(y)); }
                else if (m != null) j.sendMessage("  §7Ton ELO §8» " + (m.equipe == g ? "§a" : "§c") + elo(m));
                if (m != null) j.sendMessage("  §7Ton ELO global §8» " + (m.equipe == g ? "§a" : "§c") + ecart(m.globalAvant, m.globalApres));
            }
            j.sendMessage("  §7" + c.mode.nom + " §8· §7" + c.terrain.carte.nom + " §8· §7" + Texte.temps(c.duree()) + (c.equipes.size() == 2 && c.points > 1 ? " §8· " + c.score() : ""));
            if (m != null && c.jeu.bilan(m) != null) j.sendMessage(c.jeu.bilan(m));
            else if (m != null && c.mode.partie() && m.equipe.rang > 0) j.sendMessage("  §7Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + (m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : ""));
            if (m != null && c.mode.frapper) j.sendMessage("  §7Tes coups §f" + m.coups + " §8· §7meilleure série §f" + m.meilleureSerie + (m.soins > 0 ? " §8· §7potions réussies §f" + Math.round(100.0 * (m.soins - m.soinsRates) / m.soins) + " %" : ""));
            if (!c.spectateurs.isEmpty() && m != null) {
                StringBuilder s = new StringBuilder();
                for (UUID u : c.spectateurs) if (Bukkit.getPlayer(u) != null) s.append(s.length() == 0 ? "" : ", ").append(Bukkit.getPlayer(u).getName());
                j.sendMessage("  §7Spectateurs §8» §f" + s);
            }
            boolean rejouer = pvp.rejouer.de(j) != null, seul = c.equipes.size() == 2 && c.combattants.size() == 2 && !c.mode.partie();
            if (m != null && (rejouer || seul)) {
                List<Object> l = new ArrayList<>(List.of("  "));
                if (rejouer) l.addAll(List.of(Rejouer.bouton(c.mode), "  "));
                if (seul) l.add(Texte.bouton("§e[Autre adversaire]", "/file " + c.mode.id, "§7Chercher un autre " + c.mode.nom));
                Texte.ligne(j, l.toArray());
            }
            j.sendMessage(trait);
        }
    }

    // Combat libre : tués et morts comptent, pas de victoire.
    void quitterLibre(Combat c, Combat.Combattant m, String fin) {
        if (m.tues == 0 && m.morts == 0 && m.coups == 0) return;
        Fiche f = pvp.fiche(m.id, m.nom);
        f.bilan(c.mode).tues += m.tues; f.bilan(c.mode).morts += m.morts;
        pvp.garder(f);
        pvp.journal.passage(c, m, fin);
    }

    static void lister(List<Object> l, Combat c, Combat.Equipe e) {
        boolean premier = true;
        for (Combat.Combattant m : e.membres) {
            if (!premier) l.add("§7, ");
            BaseComponent b = Texte.bouton(e.couleur + m.nom, "/inv " + c.id + " " + m.nom, "§7Voir son inventaire\n§f" + m.coups + " §7coups, §f" + Texte.dixieme(m.sante / 2) + " §c❤");
            l.add(b);
            premier = false;
        }
    }

    void classer(Combat c, Combat.Equipe g) {
        List<List<Combat.Combattant>> camps = c.equipes.stream().map(e -> e.membres).toList();
        for (Combat.Combattant m : c.combattants.values()) { m.eloAvant = fiche(m).bilan(c.mode).elo; m.globalAvant = fiche(m).global; }
        int[][] mode = Elo.apres(Elo.scores(camps, m -> m.eloAvant), g.n), global = Elo.apres(Elo.scores(camps, m -> m.globalAvant), g.n);
        for (int e = 0; e < camps.size(); e++) for (int i = 0; i < camps.get(e).size(); i++) {
            Combat.Combattant m = camps.get(e).get(i);
            m.eloApres = mode[e][i]; m.globalApres = global[e][i];
            fiche(m).classer(c.mode.id, m.eloApres, m.globalApres);
        }
    }

    Fiche fiche(Combat.Combattant m) { return pvp.fiche(m.id, m.nom); }

    static String elo(Combat.Combattant m) { return ecart(m.eloAvant, m.eloApres); }

    static String ecart(int avant, int apres) { return apres + " (" + (apres < avant ? "" : "+") + (apres - avant) + ")"; }

    // L'inventaire d'un combattant à la fin du combat, dans un coffre.
    void montrer(Player j, int id, String nom) {
        Combat c = gardes.get(id);
        Combat.Combattant m = c == null ? null : c.combattants.values().stream().filter(x -> x.nom.equalsIgnoreCase(nom)).findFirst().orElse(null);
        if (m == null || m.sac == null) { Texte.dire(j, "§cCet inventaire n'est plus là."); return; }
        Menus.Menu f = new Menus.Menu("§8" + m.nom + " · " + c.mode.nom, 6);
        for (int i = 9; i < 36; i++) f.inv.setItem(i - 9, m.sac[i]);
        for (int i = 0; i < 9; i++) f.inv.setItem(27 + i, m.sac[i]);
        for (int i = 0; i < 4; i++) f.inv.setItem(36 + i, m.armure[3 - i]);
        f.inv.setItem(45, Texte.nomme(new ItemStack(Material.SPECKLED_MELON, Math.max(1, (int) Math.ceil(m.sante / 2))), m.sante <= 0 ? "§cMort" : "§c" + Texte.dixieme(m.sante / 2) + " ❤"));
        List<String> effets = new ArrayList<>();
        for (PotionEffect e : m.effets) effets.add("§7" + nomEffet(e) + " §f" + (e.getDuration() > 100000 ? "∞" : Texte.temps(e.getDuration() / 20)));
        f.inv.setItem(46, Texte.nomme(new ItemStack(Material.BREWING_STAND_ITEM), "§dEffets", effets.isEmpty() ? "§7Aucun" : String.join("\n", effets)));
        int reste = 0;
        for (ItemStack i : m.sac) if (i != null && i.getType() == Material.POTION && (i.getDurability() & 15) == 5) reste += i.getAmount();
        if (m.soins > 0 || reste > 0) f.inv.setItem(47, Texte.nomme(new ItemStack(Material.POTION, Math.max(1, reste), (short) Mode.SOIN2), "§dPotions de soin", "§7Restantes §f" + reste + "\n§7Lancées §f" + m.soins + "\n§7Ratées §f" + m.soinsRates));
        f.inv.setItem(48, Texte.nomme(new ItemStack(Material.DIAMOND_SWORD), "§bCombat", "§7Coups §f" + m.coups + "\n§7Meilleure série §f" + m.meilleureSerie + "\n§7Critiques §f" + m.critiques + "\n§7Tués §f" + m.tues));
        List<Combat.Combattant> tous = new ArrayList<>(c.combattants.values());
        Combat.Combattant suivant = tous.get((tous.indexOf(m) + 1) % tous.size());
        if (suivant != m) f.bouton(53, Texte.nomme(new ItemStack(Material.ARROW), "§f" + suivant.nom), (x, k) -> montrer(x, id, suivant.nom));
        j.openInventory(f.inv);
    }

    static String nomEffet(PotionEffect e) {
        String n = switch (e.getType().getName()) {
            case "SPEED" -> "Vitesse"; case "FIRE_RESISTANCE" -> "Résistance au feu"; case "REGENERATION" -> "Régénération"; case "ABSORPTION" -> "Absorption";
            case "INCREASE_DAMAGE" -> "Force"; case "DAMAGE_RESISTANCE" -> "Résistance"; case "POISON" -> "Poison"; case "SLOW" -> "Lenteur"; case "JUMP" -> "Saut"; default -> e.getType().getName().toLowerCase();
        };
        return n + " " + switch (e.getAmplifier()) { case 0 -> "I"; case 1 -> "II"; case 2 -> "III"; case 3 -> "IV"; default -> "V"; };
    }
}
