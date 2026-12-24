package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.function.BiConsumer;
import org.bukkit.Bukkit;
import org.bukkit.DyeColor;
import org.bukkit.GameMode;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.inventory.ClickType;
import org.bukkit.event.inventory.InventoryClickEvent;
import org.bukkit.event.inventory.InventoryDragEvent;
import org.bukkit.inventory.Inventory;
import org.bukkit.inventory.InventoryHolder;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.ItemMeta;

// Les menus, dans des coffres.
final class Menus implements Listener {
    static final class Menu implements InventoryHolder {
        final Inventory inv;
        final Map<Integer, BiConsumer<Player, ClickType>> actions = new HashMap<>();
        Edition edition;
        Menu(String titre, int lignes) { inv = Bukkit.createInventory(this, lignes * 9, titre.length() > 32 ? titre.substring(0, 32) : titre); }
        @Override public Inventory getInventory() { return inv; }
        Menu bouton(int s, ItemStack i, BiConsumer<Player, ClickType> a) { inv.setItem(s, i); actions.put(s, a); return this; }
    }

    final Pvp pvp;
    private final Cadence clics = new Cadence(100, 10);

    Menus(Pvp pvp) { this.pvp = pvp; }

    @EventHandler(priority = EventPriority.LOW)
    public void clic(InventoryClickEvent e) {
        Player j = (Player) e.getWhoClicked();
        if (e.getInventory().getHolder() instanceof Menu m) {
            e.setCancelled(true);
            if (!clics.passe(j.getUniqueId())) return;
            if (m.edition != null) { m.edition.clic(j, e); return; }
            var a = e.getRawSlot() >= 0 && e.getRawSlot() < m.inv.getSize() ? m.actions.get(e.getRawSlot()) : null;
            // Deux clics rapides en envoient trois : le « double clic » en plus ne compte pas.
            if (a != null && e.getClick() != ClickType.DOUBLE_CLICK) { Texte.son(j, Sound.CLICK, .5f, 1.4f); a.accept(j, e.getClick()); }
            return;
        }
        if (fixe(j)) e.setCancelled(true);
    }

    boolean fixe(Player j) { Combat c = pvp.combat(j); return (c == null || c.mode.fixe) && j.getGameMode() != GameMode.CREATIVE; }

    @EventHandler
    public void glisser(InventoryDragEvent e) {
        Player j = (Player) e.getWhoClicked();
        if (e.getInventory().getHolder() instanceof Menu || fixe(j)) e.setCancelled(true);
    }

    // Icônes centrées, 7 par ligne, avec une marge.
    static int place(int n) { return 10 + n / 7 * 9 + n % 7; }
    static int lignes(int n) { return Math.min(6, (n + 6) / 7 + 2); }

    static ItemStack icone(Mode m, String... lignes) {
        ItemStack i = m.icone.clone();
        List<String> l = new ArrayList<>(List.of("§7" + m.resume, ""));
        for (String s : lignes) if (s != null) l.add(s);
        return Texte.nomme(i, "§b§l" + m.nom, l.toArray(new String[0]));
    }

    interface Choix { void fait(Player j, Mode m, ClickType c); }

    // Une case de menu : un jeu, une façon d'y jouer.
    record Case(ItemStack objet, BiConsumer<Player, ClickType> faire) { }

    void modes(Player j, String titre, java.util.function.Predicate<Mode> filtre, java.util.function.Function<Mode, ItemStack> icone, Choix choix) { rayons(j, titre, filtre, icone, choix, Map.of()); }

    // Un rayon par famille, qui commence à la ligne : sa vitre, puis huit cases par ligne, les jeux et ce qu'on ajoute au bout.
    void rayons(Player j, String titre, java.util.function.Predicate<Mode> filtre, java.util.function.Function<Mode, ItemStack> icone, Choix choix, Map<Mode.Famille, Case> plus) {
        Map<Mode.Famille, List<Case>> rayons = new java.util.EnumMap<>(Mode.Famille.class);
        for (Mode x : Mode.TOUS) if (filtre.test(x)) rayons.computeIfAbsent(x.famille(), f -> new ArrayList<>()).add(new Case(icone.apply(x), (p, c) -> choix.fait(p, x, c)));
        plus.forEach((f, c) -> rayons.computeIfAbsent(f, k -> new ArrayList<>()).add(c));
        int lignes = rayons.values().stream().mapToInt(l -> (l.size() + 7) / 8).sum(), s = 0;
        if (lignes > 6) pvp.getLogger().warning("Trop de jeux pour le menu « " + titre + " » : les derniers n'y sont pas.");
        Menu m = new Menu(titre, Math.max(1, Math.min(6, lignes)));
        for (var r : rayons.entrySet()) {
            for (int i = 0; i < r.getValue().size(); i++, s++) {
                if (s % 9 == 0 && s < m.inv.getSize()) m.inv.setItem(s, Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) r.getKey().vitre), r.getKey().couleur + "§l" + r.getKey().nom));
                if (s % 9 == 0) s++;
                if (s < m.inv.getSize()) m.bouton(s, r.getValue().get(i).objet, r.getValue().get(i).faire);
            }
            s = (s + 8) / 9 * 9;
        }
        j.openInventory(m.inv);
    }

    // ---------- jouer ----------

    // Tous les jeux au même endroit : on choisit le jeu, puis comment y jouer s'il y a le choix.
    void jouer(Player j) {
        Attente.Place p = pvp.attente.de(j);
        boolean hasard = p != null && p.modes == null;
        ItemStack tous = Texte.nomme(new ItemStack(Material.NETHER_STAR), "§f§lN'importe quel duel", "§7Le premier adversaire venu", "", "§aClic : jouer");
        String but = pvp.parkour.ici(j).but;
        Map<Mode.Famille, Case> plus = new java.util.EnumMap<>(Mode.Famille.class);
        // La file ne prend pas un groupe de plus de deux.
        if (pvp.groupes.equipe(j).size() <= 2) plus.put(Mode.Famille.COMBAT, new Case(hasard ? Texte.brillant(tous) : tous, (q, c) -> feuille(q, "N'importe quel duel", files(q, null))));
        plus.put(Mode.Famille.FUN, new Case(Texte.nomme(new ItemStack(Material.LEATHER_BOOTS), "§b§lParkour", "§7" + Character.toUpperCase(but.charAt(0)) + but.substring(1), "", "§aClic : aller au départ"), (q, c) -> { q.closeInventory(); pvp.parkour.aller(q); }));
        rayons(j, "§8Jouer", x -> Mode.TOUS.stream().noneMatch(y -> y.duo == x), x -> {
            int attend = x.partie() ? pvp.attente.joueurs(x) + (x.duo == null ? 0 : pvp.attente.joueurs(x.duo)) : (int) (pvp.attente.enAttente(x, 1) + pvp.attente.enAttente(x, 2));
            int joue = pvp.enCours.stream().filter(c -> (c.mode == x || c.mode == x.duo) && c.etat != Combat.Etat.FINI).mapToInt(c -> c.combattants.size()).sum();
            boolean pris = p != null && p.modes != null && (p.modes.contains(x) || p.modes.contains(x.duo));
            ItemStack i = icone(x, attend > 0 ? "§7En attente §f" + attend : null, joue > 0 ? "§7En jeu §f" + joue : null, x.partie() ? "§7De " + x.min + " à " + (x.duo == null ? x : x.duo).max + " joueurs" : null, attend > 0 || joue > 0 || x.partie() ? "" : null, "§aClic : jouer");
            i.setAmount(Math.max(1, Math.min(64, attend)));
            return pris ? Texte.brillant(i) : i;
        }, (q, x, c) -> choisir(q, x), plus);
    }

    void choisir(Player j, Mode x) {
        List<Case> l = facons(j, x);
        if (x.duo != null) l.addAll(facons(j, x.duo));
        if (l.isEmpty()) { Texte.dire(j, "§c" + x.nom + " : ton groupe n'a pas le bon nombre de joueurs."); return; }
        feuille(j, x.nom, l);
    }

    void feuille(Player j, String titre, List<Case> l) {
        // Un seul choix : pas d'étape de plus.
        if (l.size() == 1) { l.get(0).faire.accept(j, ClickType.LEFT); return; }
        Menu m = new Menu("§8" + titre, 3);
        // Centrées, une case vide entre deux.
        for (int i = 0; i < l.size(); i++) m.bouton(14 - l.size() + 2 * i, l.get(i).objet, l.get(i).faire);
        m.bouton(18, Texte.nomme(new ItemStack(Material.ARROW), "§7Retour"), (q, c) -> jouer(q));
        j.openInventory(m.inv);
    }

    List<Case> facons(Player j, Mode x) {
        List<Case> l = new ArrayList<>();
        Groupes.Groupe g = pvp.groupes.de(j);
        int n = g == null ? 1 : g.joueurs().size();
        if (x.partie()) {
            if (n <= x.max) l.add(salle(j, x));
        } else l.addAll(files(j, x));
        if (g == null) {
            if (x.libre()) {
                Combat c = pvp.combatLibre(x);
                l.add(new Case(Texte.nomme(new ItemStack(Material.GOLD_AXE), "§6§lCombat libre", "§7On entre et on sort quand on veut", c == null ? null : "§7Dans l'arène §f" + c.combattants.size(), "", "§aClic : entrer"), (q, k) -> { q.closeInventory(); pvp.entrerLibre(q, x); }));
            }
        }
        if (n == 1 && x.camps()) l.add(new Case(Texte.nomme(new ItemStack(Material.CAKE), "§d§lEn équipes", "§72v1, 5v4, 5v5… le nombre que vous voulez", "", g == null ? "§aClic : ouvrir un groupe" : "§aClic : voir ton groupe"), (q, k) -> {
            if (pvp.groupes.de(q) != null) { groupe(q); return; }
            q.closeInventory();
            pvp.groupes.ouvrir(q);
            Texte.dire(q, "Quand tout le monde est là, choisis §b" + x.nom + "§f, puis §dEntre nous§f.");
        }));
        if (n > 1) {
            int a = pvp.groupes.camps(g).get(0).size();
            boolean camps = x.camps() ? !x.partie() || n <= Mode.GROUPE : x.parEquipe > 1 && n <= 2 * x.parEquipe;
            if (camps) {
                l.add(new Case(Texte.nomme(new ItemStack(Material.CAKE), "§d§lEntre nous" + (x.roles == null ? " §7· §f" + Math.max(a, n - a) + "v" + Math.min(a, n - a) : ""), "§7Ton groupe en deux camps", "", "§aClic : lancer"), (q, k) -> { q.closeInventory(); pvp.groupes.equipes(q, x); }));
            }
            // À deux, un contre un est déjà proposé.
            if (x.seul() && !(camps && n == 2 && a == 1) && (!x.partie() || n <= x.max && (!x.secret || n >= x.min))) l.add(new Case(Texte.nomme(new ItemStack(Material.GOLD_SWORD), "§d§lEntre nous §7· §fchacun pour soi", "§7Ton groupe, à " + n, "", "§aClic : lancer"), (q, k) -> { q.closeInventory(); pvp.groupes.chacunPourSoi(q, x); }));
        }
        return l;
    }

    List<Case> files(Player j, Mode x) {
        List<Case> l = new ArrayList<>();
        for (int t = 1; t <= 2; t++) if (pvp.groupes.equipe(j).size() <= t) l.add(file(j, x, t));
        return l;
    }

    // x à null : n'importe quel jeu. La file, qui accepte plusieurs jeux à la fois : un second clic l'en retire.
    Case file(Player j, Mode x, int taille) {
        Attente.Place p = pvp.attente.de(j);
        boolean pris = p != null && p.taille == taille && (x == null ? p.modes == null : p.modes != null && p.modes.contains(x));
        long attente = x == null ? pvp.attente.places.values().stream().filter(y -> y.taille == taille).count() : pvp.attente.enAttente(x, taille);
        Fiche.Bilan b = x == null ? null : pvp.fiche(j).modes.get(x.id);
        ItemStack i = Texte.nomme(new ItemStack(taille == 1 ? Material.DIAMOND_SWORD : Material.IRON_SWORD, (int) Math.max(1, Math.min(64, attente))), "§b§l" + taille + "v" + taille, "§7En file §f" + attente, x == null ? null : "§7Ton ELO §f" + (b == null ? 1000 : b.elo), "", pris ? "§cClic : ne plus chercher" : "§aClic : chercher un adversaire");
        return new Case(pris ? Texte.brillant(i) : i, (q, k) -> {
            q.closeInventory();
            if (x != null) pvp.attente.basculer(q, x, taille);
            else if (pris && pvp.attente.de(q) == p) pvp.attente.quitter(q, true);
            else pvp.attente.entrer(q, null, taille);
        });
    }

    // Un clic entre dans la salle d'attente, un second en sort.
    Case salle(Player j, Mode x) {
        Attente.Place p = pvp.attente.de(j);
        boolean pris = p != null && p.salle(x);
        ItemStack i = Texte.nomme(new ItemStack(Material.NETHER_STAR), "§e§lSalle d'attente" + (Mode.TOUS.stream().anyMatch(y -> y.duo == x) ? " §7· §fduo" : x.duo != null ? " §7· §fsolo" : ""), "§7Ouverte à tout le monde", "", pris ? "§cClic : ne plus attendre" : "§aClic : y aller");
        return new Case(pris ? Texte.brillant(i) : i, (q, k) -> { q.closeInventory(); if (pris && pvp.attente.de(q) == p) pvp.attente.quitter(q, true); else pvp.attente.entrer(q, x, 0); });
    }

    void libre(Player j) {
        modes(j, "§8Combat libre", Mode::libre, x -> {
            Combat c = pvp.combatLibre(x);
            int n = c == null ? 0 : c.combattants.size();
            ItemStack i = icone(x, "§7Dans l'arène §f" + n, "", "§aClic : entrer");
            i.setAmount(Math.max(1, n));
            return i;
        }, (p, x, c) -> { p.closeInventory(); pvp.entrerLibre(p, x); });
    }

    void regarder(Player j) {
        List<Combat> l = pvp.enCours.stream().filter(c -> c.etat != Combat.Etat.FINI).toList();
        Menu m = new Menu("§8Combats en cours", Math.max(3, lignes(l.size())));
        if (l.isEmpty()) m.inv.setItem(13, Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) 7), "§7Aucun combat en cours"));
        for (int i = 0; i < l.size() && i < 28; i++) {
            Combat c = l.get(i);
            String qui = c.libre ? "§7Combat libre §8· §f" + c.combattants.size() : c.chacun ? "§f" + c.equipes.size() + " §7joueurs" : c.equipes.size() > 2 ? "§f" + c.equipes.size() + " §7équipes" : c.equipes.get(0).couleur + c.equipes.get(0).court() + " §7contre " + c.equipes.get(1).couleur + c.equipes.get(1).court();
            m.bouton(place(i), icone(c.mode, qui, "§7" + c.terrain.carte.nom + " §8· §7" + Texte.temps(c.duree()), "", "§aClic : regarder"), (p, k) -> { p.closeInventory(); pvp.regarder(p, c); });
        }
        j.openInventory(m.inv);
    }

    // ---------- défi ----------

    void defi(Player j, Player a) {
        if (a == null) return;
        String nom = a.getName();
        modes(j, "§8Défier " + nom, x -> !x.secret, x -> icone(x, !x.manches() ? null : "§7Clic droit : choisir les manches", "§aClic : défier"), (p, x, c) -> {
            Player b = Bukkit.getPlayerExact(nom);
            if (b == null) { p.closeInventory(); Texte.dire(p, "§c" + nom + " n'est plus là."); return; }
            if (c.isRightClick() && x.manches()) manches(p, b, x); else { p.closeInventory(); pvp.duels.proposer(p, b, x, 0); }
        });
    }

    void manches(Player j, Player a, Mode x) {
        Menu m = new Menu("§8" + x.nom + " : manches", 3);
        int[] n = { 1, 2, 3, 5 };
        for (int i = 0; i < n.length; i++) {
            int k = n[i];
            m.bouton(10 + i * 2, Texte.nomme(new ItemStack(Material.PAPER, k), "§b" + k + " manche" + Texte.s(k) + " à gagner"), (p, c) -> { p.closeInventory(); if (a.isOnline()) pvp.duels.proposer(p, a, x, k); });
        }
        j.openInventory(m.inv);
    }

    // ---------- groupe ----------

    void groupe(Player j) {
        Groupes.Groupe g = pvp.groupes.de(j);
        if (g == null) {
            Menu m = new Menu("§8Jouer en équipe", 3);
            m.bouton(11, Texte.nomme(new ItemStack(Material.CAKE), "§d§lOuvrir un groupe", "§7Tout le monde peut le rejoindre"), (p, c) -> { p.closeInventory(); pvp.groupes.ouvrir(p); });
            m.bouton(13, Texte.nomme(new ItemStack(Material.NAME_TAG), "§b§lGroupe privé", "§7Sur invitation"), (p, c) -> { pvp.groupes.creer(p); inviter(p); });
            List<Groupes.Groupe> o = pvp.groupes.tous.values().stream().distinct().filter(x -> x.ouvert).toList();
            if (o.isEmpty()) m.inv.setItem(15, Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) 7), "§7Aucun groupe ouvert"));
            else {
                Player chef = Bukkit.getPlayer(o.get(0).chef);
                if (chef != null) m.bouton(15, Texte.nomme(tete(chef), "§a§lRejoindre " + chef.getName(), "§7" + o.get(0).membres.size() + " joueur" + Texte.s(o.get(0).membres.size())), (p, c) -> { p.closeInventory(); if (chef.isOnline()) pvp.groupes.rejoindre(p, chef); });
            }
            j.openInventory(m.inv);
            return;
        }
        boolean chef = pvp.groupes.chef(j);
        Menu m = new Menu("§8Groupe (" + g.membres.size() + ")", 5);
        int i = 0;
        for (Player x : g.joueurs()) {
            if (i >= 21) break;
            int camp = g.membres.get(x.getUniqueId());
            String equipe = camp == 0 ? "§cÉquipe rouge" : camp == 1 ? "§9Équipe bleue" : "§7Équipe au hasard";
            m.bouton(place(i++), Texte.nomme(tete(x), (camp == 0 ? "§c" : camp == 1 ? "§9" : "§f") + x.getName(), equipe, g.chef.equals(x.getUniqueId()) ? "§6Chef" : null, chef ? "\n§aClic : changer d'équipe" : null, chef && x != j ? "§cClic droit : exclure" : null), (p, c) -> {
                if (!pvp.groupes.chef(p) || !g.membres.containsKey(x.getUniqueId())) return;
                if (c.isRightClick() && x != p) pvp.groupes.exclure(p, x);
                else g.membres.put(x.getUniqueId(), camp == -1 ? 0 : camp == 0 ? 1 : -1);
                groupe(p);
            });
        }
        if (chef) {
            m.bouton(37, Texte.nomme(new ItemStack(Material.NAME_TAG), "§bInviter"), (p, c) -> inviter(p));
            m.bouton(38, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) (g.ouvert ? 10 : 8)), g.ouvert ? "§aOuvert à tous" : "§7Sur invitation", "§7Clic : changer"), (p, c) -> { pvp.groupes.ouvrir(p); groupe(p); });
        }
        m.bouton(43, Texte.nomme(new ItemStack(Material.BARRIER), chef ? "§cDissoudre" : "§cQuitter"), (p, c) -> { p.closeInventory(); if (pvp.groupes.chef(p)) pvp.groupes.dissoudre(p); else pvp.groupes.quitter(p); });
        j.openInventory(m.inv);
    }

    void inviter(Player j) {
        joueurs(j, "§8Inviter", x -> pvp.groupes.de(x) == null || pvp.groupes.de(x) != pvp.groupes.de(j), "§aClic : inviter", (p, x) -> { pvp.groupes.inviter(p, x); });
    }

    void joueurs(Player j, String titre, java.util.function.Predicate<Player> filtre, String aide, BiConsumer<Player, Player> action) {
        List<Player> l = new ArrayList<>();
        for (Player x : Bukkit.getOnlinePlayers()) if (x != j && filtre.test(x)) l.add(x);
        Menu m = new Menu(titre, Math.max(3, lignes(l.size())));
        if (l.isEmpty()) m.inv.setItem(13, Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) 7), "§7Personne d'autre en ligne"));
        for (int i = 0; i < l.size() && i < 28; i++) { Player x = l.get(i); m.bouton(place(i), Texte.nomme(tete(x), "§f" + x.getName(), aide), (p, c) -> { if (x.isOnline()) action.accept(p, x); }); }
        j.openInventory(m.inv);
    }

    // ---------- profil ----------

    void profil(Player j, Fiche f, String nom) {
        Menu m = new Menu("§8" + nom, 6);
        int v = f.total(b -> b.victoires), d = f.total(b -> b.defaites), t = f.total(b -> b.tues), x = f.total(b -> b.morts);
        Player q = Bukkit.getPlayerExact(nom);
        m.inv.setItem(4, Texte.nomme(q == null ? new ItemStack(Material.SKULL_ITEM, 1, (short) 3) : tete(q), "§b§l" + nom, "§7Victoires §f" + v + " §8· §7Défaites §f" + d, "§7Tués §f" + t + " §8· §7Morts §f" + x, "§7ELO global §f" + f.global));
        int i = 9;
        for (Mode k : Mode.TOUS.stream().sorted(java.util.Comparator.comparing(Mode::famille)).limit(36).toList()) {
            Fiche.Bilan b = f.modes.get(k.id);
            m.inv.setItem(i++, b == null ? Texte.nomme(k.icone.clone(), "§7" + k.nom, "§8Jamais joué") : Texte.nomme(k.icone.clone(), "§b§l" + k.nom, k.partie() ? "§7Parties §f" + (b.victoires + b.defaites) : "§7ELO §f" + b.elo, "§7Victoires §f" + b.victoires + " §8· §7Défaites §f" + b.defaites, "§7Série §f" + b.serie + " §8· §7Meilleure §f" + b.meilleureSerie));
        }
        if (f.id.equals(j.getUniqueId())) {
            m.bouton(47, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) (f.demandes ? 10 : 8)), f.demandes ? "§aDéfis acceptés" : "§7Défis refusés", "§7Clic : changer"), (p, c) -> { f.demandes = !f.demandes; pvp.garder(f); profil(p, f, nom); });
            m.bouton(51, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) (f.tableau ? 10 : 8)), f.tableau ? "§aTableau affiché" : "§7Tableau masqué", "§7Clic : changer"), (p, c) -> { f.tableau = !f.tableau; pvp.garder(f); profil(p, f, nom); });
        }
        j.openInventory(m.inv);
    }

    static ItemStack tete(Player j) {
        ItemStack i = new ItemStack(Material.SKULL_ITEM, 1, (short) 3);
        ItemMeta m = i.getItemMeta();
        try {
            var f = m.getClass().getDeclaredField("profile");
            f.setAccessible(true);
            f.set(m, ((org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer) j).getProfile());
            i.setItemMeta(m);
        } catch (ReflectiveOperationException e) { return Texte.tete(j.getName()); }
        return i;
    }

    // ---------- disposition d'un kit ----------

    // Un clic prend une case, un second l'échange avec une autre ; les touches 1 à 9 envoient dans la barre.
    static final class Edition {
        final Pvp pvp; final Mode mode; final Menu menu; final ItemStack[] kit; int[] ordre; int prise = -1;
        Edition(Pvp pvp, Mode mode, Menu menu, int[] ordre) { this.pvp = pvp; this.mode = mode; this.menu = menu; kit = mode.kit.pour(DyeColor.RED); this.ordre = ordre; }

        static int caseDe(int raw) { return raw < 0 ? -1 : raw < 27 ? raw + 9 : raw >= 36 && raw < 45 ? raw - 36 : -1; }
        static int brute(int s) { return s < 9 ? s + 36 : s - 9; }

        void dessiner() {
            for (int s = 0; s < 36; s++) {
                ItemStack i = ordre[s] < 0 ? null : kit[ordre[s]];
                i = i == null ? null : i.clone();
                if (s == prise) i = i == null ? Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) 5), "§aCase choisie") : Texte.brillant(i);
                menu.inv.setItem(brute(s), i);
            }
            for (int s = 27; s < 36; s++) menu.inv.setItem(s, Texte.nomme(new ItemStack(Material.STAINED_GLASS_PANE, 1, (short) 15), "§8Barre rapide en dessous"));
            menu.inv.setItem(48, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) 10), "§a§lEnregistrer"));
            menu.inv.setItem(50, Texte.nomme(new ItemStack(Material.INK_SACK, 1, (short) 1), "§cDisposition d'origine"));
        }

        void clic(Player j, InventoryClickEvent e) {
            int r = e.getRawSlot(), s = caseDe(r);
            if (r == 48) {
                pvp.fiche(j).kits.put(mode.id, ordre.clone());
                pvp.garder(pvp.fiche(j));
                j.closeInventory();
                Texte.dire(j, "Kit §b" + mode.nom + " §fenregistré.");
                Texte.son(j, Sound.LEVEL_UP, .6f, 1.6f);
                return;
            }
            if (r == 50) { ordre = neuf(kit); prise = -1; dessiner(); return; }
            if (s < 0) return;
            if (e.getClick() == ClickType.NUMBER_KEY) { echanger(s, e.getHotbarButton()); prise = -1; }
            else if (prise < 0) { if (ordre[s] < 0) return; prise = s; }
            else { echanger(prise, s); prise = -1; }
            Texte.son(j, Sound.CLICK, .4f, 1.6f);
            dessiner();
        }

        void echanger(int a, int b) { int t = ordre[a]; ordre[a] = ordre[b]; ordre[b] = t; }

        static int[] neuf(ItemStack[] kit) { int[] o = new int[36]; for (int i = 0; i < 36; i++) o[i] = kit[i] == null ? -1 : i; return o; }
    }

    void kits(Player j) {
        modes(j, "§8Disposer un kit", x -> java.util.Arrays.stream(x.kit.pour(DyeColor.RED), 0, 36).filter(java.util.Objects::nonNull).count() > 1, x -> icone(x, pvp.fiche(j).kits.containsKey(x.id) ? "§7Disposition à toi" : null, "§aClic : modifier"), (p, x, c) -> editer(p, x));
    }

    void editer(Player j, Mode x) {
        Menu m = new Menu("§8Kit " + x.nom, 6);
        ItemStack[] kit = x.kit.pour(DyeColor.RED);
        int[] garde = pvp.fiche(j).kits.get(x.id);
        m.edition = new Edition(pvp, x, m, garde != null && garde.length == 36 ? garde.clone() : Edition.neuf(kit));
        m.edition.dessiner();
        j.openInventory(m.inv);
    }
}
