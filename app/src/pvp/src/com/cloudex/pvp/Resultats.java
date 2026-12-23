package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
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

// La fin d'un combat : bilans, ELO, résumé dans le chat, inventaires à regarder et revanche.
final class Resultats {
    record Revanche(UUID adversaire, String nom, Mode mode, int points, long jusqua) { }

    final Pvp pvp;
    final Map<Integer, Combat> gardes = new LinkedHashMap<>() {
        @Override protected boolean removeEldestEntry(Map.Entry<Integer, Combat> e) { return size() > 30; }
    };
    final Map<UUID, Revanche> revanches = new HashMap<>();

    Resultats(Pvp pvp) { this.pvp = pvp; }

    void terminer(Combat c) {
        gardes.put(c.id, c);
        Combat.Equipe g = c.gagnante;
        String elo = null;
        if (g != null) {
            if (c.classe && c.equipes.size() == 2) elo = classer(c, g);
            for (Combat.Combattant m : c.combattants.values()) {
                Fiche f = pvp.fiche(m.id, m.nom);
                Fiche.Bilan b = f.bilan(c.mode);
                b.tues += m.tues; b.morts += m.morts;
                if (m.equipe == g) { b.victoires++; b.serie++; b.meilleureSerie = Math.max(b.meilleureSerie, b.serie); } else { b.defaites++; b.serie = 0; }
                pvp.garder(f);
            }
            pvp.accueil.classements();
        }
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
            if (elo != null) j.sendMessage("  " + elo);
            j.sendMessage("  §7" + c.mode.nom + " §8· §7" + c.terrain.carte.nom + " §8· §7" + Texte.temps(c.duree()) + (c.equipes.size() == 2 && c.points > 1 ? " §8· " + c.score() : ""));
            Combat.Combattant m = c.membre(j);
            if (m != null && c.mode.partie() && m.equipe.rang > 0) j.sendMessage("  §7Ta place §f" + m.equipe.rang + (m.equipe.rang == 1 ? "re" : "e") + " §7sur " + c.equipes.size() + (m.tenu >= 0 ? " §8· §7tenu §f" + Texte.temps(m.tenu) : ""));
            if (m != null && c.mode.frapper) j.sendMessage("  §7Tes coups §f" + m.coups + " §8· §7meilleure série §f" + m.meilleureSerie + (m.soins > 0 ? " §8· §7potions réussies §f" + Math.round(100.0 * (m.soins - m.soinsRates) / m.soins) + " %" : ""));
            if (!c.spectateurs.isEmpty() && m != null) {
                StringBuilder s = new StringBuilder();
                for (UUID u : c.spectateurs) if (Bukkit.getPlayer(u) != null) s.append(s.length() == 0 ? "" : ", ").append(Bukkit.getPlayer(u).getName());
                j.sendMessage("  §7Spectateurs §8» §f" + s);
            }
            if (m != null && c.equipes.size() == 2 && m.equipe.membres.size() == 1) {
                Combat.Equipe autre = c.equipes.get(1 - m.equipe.n);
                if (autre.membres.size() == 1) {
                    Combat.Combattant a = autre.membres.get(0);
                    revanches.put(j.getUniqueId(), new Revanche(a.id, a.nom, c.mode, c.points, System.currentTimeMillis() + 60_000));
                    Texte.ligne(j, "  ", Texte.bouton("§b§l[Revanche]", "/revanche", "§7Rejouer contre §f" + a.nom), "  ", Texte.bouton("§e[Rejouer]", "/file " + c.mode.id, "§7Rechercher un autre " + c.mode.nom));
                }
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

    String classer(Combat c, Combat.Equipe g) {
        Combat.Combattant a = g.membres.get(0), b = c.equipes.get(1 - g.n).membres.get(0);
        Fiche.Bilan x = pvp.fiche(a.id, a.nom).bilan(c.mode), y = pvp.fiche(b.id, b.nom).bilan(c.mode);
        double attendu = 1 / (1 + Math.pow(10, (y.elo - x.elo) / 400.0));
        int d = Math.max(1, (int) Math.round(32 * (1 - attendu)));
        a.eloAvant = x.elo; b.eloAvant = y.elo;
        x.elo += d; y.elo = Math.max(0, y.elo - d);
        a.eloApres = x.elo; b.eloApres = y.elo; x.classes++; y.classes++;
        return "§7ELO §8» §a" + a.nom + " " + x.elo + " (+" + d + ") §8· §c" + b.nom + " " + y.elo + " (-" + d + ")";
    }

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

    void revanche(Player j) {
        Revanche r = revanches.get(j.getUniqueId());
        if (r == null || System.currentTimeMillis() > r.jusqua) { Texte.dire(j, "§cPas de revanche possible."); return; }
        Player a = Bukkit.getPlayer(r.adversaire);
        if (a == null) { Texte.dire(j, "§c" + r.nom + " n'est plus là."); return; }
        pvp.duels.proposer(j, a, r.mode, r.points);
    }
}
