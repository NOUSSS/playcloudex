package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.function.Consumer;
import org.bukkit.Bukkit;
import org.bukkit.GameMode;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.entity.ArmorStand;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;

// Le lobby : où l'on arrive, ce qu'on a en main, les classements.
final class Accueil {
    final Pvp pvp;
    final Map<UUID, Map<Integer, Consumer<Player>>> actions = new HashMap<>();
    final List<ArmorStand> textes = new ArrayList<>();
    final Map<UUID, Long> clics = new HashMap<>();

    Accueil(Pvp pvp) { this.pvp = pvp; }

    Location lieu() { return new Location(pvp.monde, Lobby.X + .5, Lobby.Y, Lobby.Z + .5, Lobby.YAW, 0); }

    void accueillir(Player j, boolean teleporter) {
        pvp.parkour.oublier(j.getUniqueId());
        pvp.neuf(j);
        j.setGameMode(GameMode.ADVENTURE);
        j.setAllowFlight(false);
        if (teleporter) j.teleport(lieu());
        clics.put(j.getUniqueId(), System.currentTimeMillis() + 300);
        barre(j);
        if (pvp.rejouer.de(j) != null) j.getInventory().setHeldItemSlot(Rejouer.CASE);
        pvp.suivi(j);
        montrer(j);
    }

    // Même oubli de la 1.8 qu'au début d'un combat (Combat.montrer).
    void montrer(Player j) {
        Bukkit.getScheduler().runTaskLater(pvp, () -> { if (pvp.libre(j)) for (Player x : Bukkit.getOnlinePlayers()) if (x != j && pvp.libre(x)) { j.hidePlayer(x); j.showPlayer(x); x.hidePlayer(j); x.showPlayer(j); } }, 6);
    }

    void barre(Player j) {
        if (!pvp.libre(j)) return;
        Map<Integer, Consumer<Player>> a = new HashMap<>();
        j.getInventory().clear();
        boolean attente = pvp.attente.de(j) != null;
        if (pvp.parkour.de(j) != null) {
            pvp.parkour.barre(j, a, attente);
            actions.put(j.getUniqueId(), a);
            j.updateInventory();
            return;
        }
        Groupes.Groupe g = pvp.groupes.de(j);
        if (attente && pvp.attente.de(j).taille == 0) {
            objetPret(j, a, 0);
            objet(j, a, 2, Material.LEATHER_BOOTS, 0, "§e§lParkour", x -> pvp.parkour.aller(x));
            if (g == null || pvp.groupes.chef(j)) objet(j, a, 5, Material.NETHER_STAR, 0, "§e§lJouer à plusieurs", x -> pvp.menus.parties(x));
            objet(j, a, 7, Material.BOOK, 0, "§e§lDisposer mes kits", x -> pvp.menus.kits(x));
            objet(j, a, 8, Material.INK_SACK, 1, "§c§lQuitter la salle", x -> pvp.attente.quitter(x, true));
            actions.put(j.getUniqueId(), a);
            j.updateInventory();
            return;
        }
        if (g == null) {
            objet(j, a, 0, Material.DIAMOND_SWORD, 0, "§b§lCombat 1v1", x -> pvp.menus.file(x, 1));
            objet(j, a, 1, Material.IRON_SWORD, 0, "§b§lCombat 2v2", x -> pvp.menus.file(x, 2));
            objet(j, a, 2, Material.GOLD_AXE, 0, "§6§lCombat libre", x -> pvp.menus.libre(x));
        } else if (pvp.groupes.chef(j)) {
            objet(j, a, 0, Material.GOLD_SWORD, 0, "§6§lCombat en équipes" + (g.membres.size() == 3 ? " §7· §f2v1" : ""), x -> pvp.menus.combatGroupe(x, false));
            objet(j, a, 1, Material.GOLD_AXE, 0, "§6§lChacun pour soi", x -> pvp.menus.combatGroupe(x, true));
            if (g.membres.size() <= 2) objet(j, a, 2, Material.IRON_SWORD, 0, "§b§lCombat 2v2", x -> pvp.menus.file(x, 2));
        }
        objet(j, a, 3, Material.BLAZE_POWDER, 0, "§c§lDéfier", x -> pvp.menus.joueurs(x, "§8Défier", y -> pvp.libre(y) && (pvp.groupes.de(y) == null || pvp.groupes.de(y) != pvp.groupes.de(x)), "§aClic : choisir le mode", (p, y) -> pvp.menus.defi(p, y)));
        objet(j, a, 4, Material.CAKE, 0, g == null ? "§d§lJouer en équipe" : "§d§lGroupe", x -> pvp.menus.groupe(x));
        if ((g == null || pvp.groupes.chef(j)) && Mode.TOUS.stream().anyMatch(Mode::partie)) objet(j, a, 5, Material.NETHER_STAR, 0, "§e§lJouer à plusieurs", x -> pvp.menus.parties(x));
        Rejouer.Offre o = pvp.rejouer.de(j);
        if (o != null) {
            boolean pret = o.prets.contains(j.getUniqueId());
            objet(j, a, Rejouer.CASE, Material.PAPER, 0, pret ? "§a§lPrêt à rejouer §7" + o.compte() : "§e§lRejouer §7· §f" + o.mode.nom, x -> pvp.rejouer.pret(x));
            if (pret) j.getInventory().setItem(Rejouer.CASE, Texte.brillant(j.getInventory().getItem(Rejouer.CASE)));
        } else objet(j, a, Rejouer.CASE, Material.EYE_OF_ENDER, 0, "§a§lRegarder un combat", x -> pvp.menus.regarder(x));
        objet(j, a, 7, Material.BOOK, 0, "§e§lDisposer mes kits", x -> pvp.menus.kits(x));
        if (attente) objet(j, a, 8, Material.INK_SACK, 1, "§c§lArrêter la recherche", x -> pvp.attente.quitter(x, true));
        else { j.getInventory().setItem(8, Texte.nomme(Menus.tete(j), "§f§lProfil")); a.put(8, x -> pvp.menus.profil(x, pvp.fiche(x), x.getName())); }
        actions.put(j.getUniqueId(), a);
        j.updateInventory();
    }

    // Gris tant qu'on n'est pas prêt, vert ensuite ; un second clic annule. Sans éclat : il le rendrait violet.
    void objetPret(Player j, Map<Integer, Consumer<Player>> a, int s) {
        boolean pret = pvp.attente.pret(j);
        objet(j, a, s, Material.INK_SACK, pret ? 10 : 8, pret ? "§a§lPrêt §7· clic pour annuler" : "§e§lMettre prêt", pvp.attente::basculerPret);
    }

    // Emmène dans une salle d'attente, « Prêt » en main, ou ramène au lobby (null). Un clic déjà parti vers
    // l'objet d'avant n'agit pas sur le nouveau.
    void placer(Player j, Salle s) {
        pvp.parkour.oublier(j.getUniqueId());
        j.setFallDistance(0);
        j.setVelocity(new org.bukkit.util.Vector());
        j.teleport(s == null ? lieu() : s.lieu(pvp.monde));
        clics.put(j.getUniqueId(), System.currentTimeMillis() + 300);
        barre(j);
        if (s != null) j.getInventory().setHeldItemSlot(0);
        montrer(j);
    }

    static void objet(Player j, Map<Integer, Consumer<Player>> a, int s, Material m, int data, String nom, Consumer<Player> f) {
        j.getInventory().setItem(s, Texte.nomme(new ItemStack(m, 1, (short) data), nom));
        a.put(s, f);
    }

    void clic(Player j) {
        // Un même clic arrive parfois deux fois (sur un bloc, puis dans l'air), et un bouton tenu, tous les
        // 4 tics : une fois suffit. Tenu depuis le combat (épée levée), il ne déclenche rien.
        long ici = System.currentTimeMillis();
        Long avant = clics.put(j.getUniqueId(), ici);
        if (avant != null && ici - avant < 300) return;
        Map<Integer, Consumer<Player>> a = actions.get(j.getUniqueId());
        Consumer<Player> f = a == null ? null : a.get(j.getInventory().getHeldItemSlot());
        if (f != null) f.accept(j);
    }

    void oublier(UUID u) { actions.remove(u); clics.remove(u); }

    // ---------- classements ----------

    void classements() {
        if (pvp.monde == null) return;
        for (ArmorStand s : textes) s.remove();
        textes.clear();
        List<Fiche> l = new ArrayList<>(pvp.fiches.values());
        l.removeIf(f -> f.nom == null || f.nom.isEmpty());
        List<Fiche> v = new ArrayList<>(l);
        v.sort((a, b) -> b.total(x -> x.victoires) - a.total(x -> x.victoires));
        List<String> t = new ArrayList<>(List.of("§b§lVICTOIRES"));
        for (int i = 0; i < 5; i++) t.add(ligne(i, i < v.size() && v.get(i).total(x -> x.victoires) > 0 ? v.get(i).nom : null, i < v.size() ? v.get(i).total(x -> x.victoires) + "" : ""));
        texte(Lobby.classement(0), t);
        record Elo(String nom, Mode mode, int elo) { }
        List<Elo> e = new ArrayList<>();
        for (Fiche f : l) for (Mode m : Mode.TOUS) { Fiche.Bilan b = f.modes.get(m.id); if (b != null && b.classes > 0) e.add(new Elo(f.nom, m, b.elo)); }
        e.sort((a, b) -> b.elo - a.elo);
        t = new ArrayList<>(List.of("§b§lELO"));
        for (int i = 0; i < 5; i++) t.add(ligne(i, i < e.size() ? e.get(i).nom : null, i < e.size() ? e.get(i).elo + " §7" + e.get(i).mode.nom : ""));
        texte(Lobby.classement(1), t);
        texte(Lobby.classement(2), temps(l, Parcours.PORT, 5));
        texte(Lobby.enseigne(), List.of("§e§lPARKOUR", "§fDu port au sommet du phare"));
        for (Salle a : pvp.salles.values()) {
            texte(a.nom(pvp.monde), List.of("§f§l" + a.mode.nom.toUpperCase(), "§7" + a.mode.resume));
            List<String> r = temps(l, a.parcours, 3);
            r.removeIf(x -> x.endsWith("§8-"));
            texte(a.enseigne(pvp.monde).add(0, r.size() * .3, 0), r);
        }
    }

    // Les meilleurs temps d'un parkour.
    static List<String> temps(List<Fiche> tous, Parcours p, int n) {
        List<Fiche> l = tous.stream().filter(f -> f.record(p) > 0).sorted(java.util.Comparator.comparingLong(f -> f.record(p))).toList();
        List<String> t = new ArrayList<>(List.of("§b§lPARKOUR"));
        for (int i = 0; i < n; i++) t.add(ligne(i, i < l.size() ? l.get(i).nom : null, i < l.size() ? Parkour.temps(l.get(i).record(p)) : ""));
        return t;
    }

    static String ligne(int i, String nom, String valeur) { return (i == 0 ? "§6" : i == 1 ? "§f" : i == 2 ? "§c" : "§7") + (i + 1) + ". " + (nom == null ? "§8-" : "§f" + nom + " §8· §e" + valeur); }

    void texte(Location l, List<String> lignes) {
        l = l.clone();
        for (String t : lignes) {
            ArmorStand s = pvp.monde.spawn(l, ArmorStand.class);
            s.setVisible(false); s.setGravity(false); s.setSmall(true); s.setMarker(true);
            s.setCustomName(t); s.setCustomNameVisible(true);
            textes.add(s);
            l.subtract(0, .3, 0);
        }
    }
}
