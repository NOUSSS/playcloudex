package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import org.bukkit.Bukkit;
import org.bukkit.Color;
import org.bukkit.DyeColor;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.World;
import org.bukkit.block.Block;
import org.bukkit.block.BlockFace;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftVillager;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.ArmorStand;
import org.bukkit.entity.Egg;
import org.bukkit.entity.Entity;
import org.bukkit.entity.Item;
import org.bukkit.entity.Player;
import org.bukkit.entity.Villager;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.HandlerList;
import org.bukkit.event.Listener;
import org.bukkit.event.block.Action;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockFromToEvent;
import org.bukkit.event.block.BlockPlaceEvent;
import org.bukkit.event.entity.ItemMergeEvent;
import org.bukkit.event.inventory.InventoryClickEvent;
import org.bukkit.event.inventory.InventoryDragEvent;
import org.bukkit.event.inventory.InventoryType;
import org.bukkit.event.player.PlayerBucketEmptyEvent;
import org.bukkit.event.player.PlayerDropItemEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.event.player.PlayerPickupItemEvent;
import org.bukkit.inventory.Inventory;
import org.bukkit.inventory.InventoryHolder;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.PlayerInventory;
import org.bukkit.metadata.FixedMetadataValue;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;
import org.bukkit.util.Vector;

// Bedwars : chaque équipe a son île, son lit et sa forge. Tant que le lit tient, on revient ; le fer et l'or
// tombent chez soi, les diamants sur les épaves, les émeraudes au fort. Les prix et les achats sont dans
// Boutique.java, l'île dans BaieKraken.java. Les temps sont courts : à deux ou quatre, une partie doit tenir
// en un quart d'heure.
final class Bedwars extends Jeu implements Listener {
    enum Monnaie {
        FER(Material.IRON_INGOT, "fer", "§f"), OR(Material.GOLD_INGOT, "or", "§6"), DIAMANT(Material.DIAMOND, "diamant", "§b"), EMERAUDE(Material.EMERALD, "émeraude", "§a");
        final Material objet; final String nom, couleur;
        Monnaie(Material o, String n, String c) { objet = o; nom = n; couleur = c; }
        String compte(int n) { return couleur + n + " " + nom + (this == DIAMANT || this == EMERAUDE ? Texte.s(n) : ""); }
    }

    enum Piege {
        EMBUSCADE("Embuscade", Material.TRIPWIRE_HOOK, "Aveugle et ralentit l'intrus 8 s"), CONTRE("Contre-attaque", Material.FEATHER, "Vitesse et saut 10 s pour l'équipe"),
        ALARME("Alarme", Material.REDSTONE_TORCH_ON, "Rend visible un intrus invisible"), FATIGUE("Fatigue", Material.IRON_PICKAXE, "L'intrus casse très lentement 10 s");
        final String nom, resume; final Material icone;
        Piege(String n, Material m, String r) { nom = n; icone = m; resume = r; }
    }

    // Ce que l'équipe a : son île, sa réserve, ses améliorations.
    static final class Camp {
        final Combat.Equipe e; final int q;
        final Inventory coffre;
        final List<Piege> pieges = new ArrayList<>();
        boolean tranchant, soin; int protection, hate, forge, alerte;     // alerte : tic où un piège peut resservir
        double fer, or, emeraude;
        Camp(Combat.Equipe e, int q) { this.e = e; this.q = q; coffre = new Stock("§8Coffre de l'équipe").inv; }
    }

    // Ce que le joueur garde en mourant.
    static final class Fourbi { int armure, pioche, hache; boolean cisailles; long invisible; final Inventory ender = new Stock("§8Ton coffre").inv; }

    static final class Stock implements InventoryHolder {
        final Inventory inv;
        Stock(String nom) { inv = Bukkit.createInventory(this, 27, nom); }
        @Override public Inventory getInventory() { return inv; }
    }

    // Diamants ou émeraudes : un tas qui grossit, avec son compte à rebours au-dessus.
    static final class Source { final Monnaie m; final Location l; int reste; ArmorStand niveau, temps; Source(Monnaie m, Location l) { this.m = m; this.l = l; } }

    record Etape(int seconde, String nom) { }

    static final List<Etape> ETAPES = List.of(new Etape(180, "Diamants II"), new Etape(360, "Émeraudes II"), new Etape(540, "Diamants III"), new Etape(720, "Émeraudes III"), new Etape(900, "Lits détruits"), new Etape(1200, "Fin"));
    // Secondes entre deux, par niveau.
    static final int[] DIAMANTS = { 28, 20, 12 }, EMERAUDES = { 50, 36, 24 };
    static final double FER = 20, OR = 110;                 // tics entre deux, à la forge de départ
    static final double[] FORGE = { 1, 1.5, 2, 2, 3 };
    static final int EMERAUDE_FORGE = 55 * 20;
    static final int[] ILES = { 0, 2, 1, 3 };               // équipe -> quart de la carte : à deux, face à face

    final Pvp pvp;
    final World w;
    final List<Camp> camps = new ArrayList<>();
    final Map<Combat.Combattant, Fourbi> fourbis = new HashMap<>();
    final List<Source> sources = new ArrayList<>();
    final Map<Entity, Boolean> marchands = new HashMap<>();  // vrai : la boutique, faux : les améliorations
    record Oeuf(Egg oeuf, Location depart, byte couleur) { }
    final List<Oeuf> oeufs = new ArrayList<>();
    int etape;

    Bedwars(Combat c) {
        super(c);
        pvp = c.pvp; w = c.terrain.monde;
        c.points = 1;                                   // une seule manche, même défié en plusieurs
        for (Combat.Equipe e : c.equipes) camps.add(new Camp(e, ILES[e.n]));
        for (Combat.Combattant m : c.combattants.values()) fourbis.put(m, new Fourbi());
        for (int q = 0; q < 4; q++) {
            int ile = q;
            sources.add(new Source(Monnaie.DIAMANT, lieu(q, BaieKraken.EPAVE, 1, -BaieKraken.EPAVE)));
            // Pas d'équipe ici : l'île reste, sans lit ni marchands.
            if (camps.stream().noneMatch(k -> k.q == ile)) { oterLit(q); continue; }
            marchand(q, -1, true); marchand(q, 1, false);
        }
        for (int s = -1; s <= 1; s += 2) sources.add(new Source(Monnaie.EMERAUDE, lieu(0, s * BaieKraken.EMERAUDE, 1, -s * BaieKraken.EMERAUDE)));
        for (Source s : sources) {
            boolean d = s.m == Monnaie.DIAMANT;
            s.reste = (d ? DIAMANTS : EMERAUDES)[0];
            ArmorStand b = texte(s.l.clone().add(0, 1.2, 0), null);
            b.setHelmet(new ItemStack(d ? Material.DIAMOND_BLOCK : Material.EMERALD_BLOCK));
            texte(s.l.clone().add(0, 3.5, 0), d ? "§b§lDiamants" : "§a§lÉmeraudes");
            s.niveau = texte(s.l.clone().add(0, 3.2, 0), "§7Niveau §fI");
            s.temps = texte(s.l.clone().add(0, 2.9, 0), "§7Dans §f" + s.reste + " s");
        }
        Bukkit.getPluginManager().registerEvents(this, pvp);
    }

    // ---------- lieux ----------

    // Coordonnées de l'île rouge, tournées vers le quart q ; h : hauteur au-dessus du sol.
    Location lieu(int q, double x, double h, double z) { return lieu(c.terrain, q, x, h, z); }

    static Location lieu(Terrain t, int q, double x, double h, double z) { return lieu(t.monde, t.ox, t.oz, q, x, h, z); }

    static Location lieu(World w, int ox, int oz, int q, double x, double h, double z) {
        double a = switch (q) { case 0 -> x; case 1 -> -z; case 2 -> -x; default -> z; }, b = switch (q) { case 0 -> z; case 1 -> x; case 2 -> -z; default -> -x; };
        return new Location(w, ox + a + .5, Chantier.SOL + h, oz + b + .5, q * 90, 0);
    }

    static Location apparition(World w, int ox, int oz, int equipe, int equipes, int rang, int combien) {
        rang %= 8; combien = Math.min(combien, 8);
        return lieu(w, ox, oz, ILES[equipe], (rang - (combien - 1) / 2.0) * 1.5, 1, -BaieKraken.DEPART);
    }

    Location forge(Camp k) { return lieu(k.q, 0, 1, -BaieKraken.FORGE); }

    // Le centre de l'île.
    Location coeur(Camp k) { return lieu(k.q, 0, 1, -BaieKraken.ILE); }

    static double plat(Location a, Location b) { return Math.hypot(a.getX() - b.getX(), a.getZ() - b.getZ()); }

    Camp camp(Combat.Combattant m) { return camps.get(m.equipe.n); }

    Fourbi fourbi(Combat.Combattant m) { return fourbis.get(m); }

    // Ni forge, ni apparition, ni marchand, ni tas de diamants bouchés.
    boolean reserve(Block b) {
        Location l = b.getLocation().add(.5, 0, .5);
        for (Source s : sources) if (plat(l, s.l) < 2.2 && l.getY() < s.l.getY() + 4) return true;
        for (Camp k : camps) {
            if (plat(l, forge(k)) < 2.6 && l.getY() < Chantier.SOL + 5 || plat(l, lieu(k.q, 0, 1, -BaieKraken.DEPART)) < 2.2 && l.getY() < Chantier.SOL + 4) return true;
            for (int s = -1; s <= 1; s += 2) if (plat(l, lieu(k.q, s * BaieKraken.ETAL, 1, -BaieKraken.ETAL_Z)) < 2.2 && l.getY() < Chantier.SOL + 4) return true;
        }
        return false;
    }

    // ---------- décor vivant ----------

    ArmorStand texte(Location l, String t) {
        ArmorStand s = w.spawn(l, ArmorStand.class);
        s.setVisible(false); s.setGravity(false); s.setSmall(t != null); s.setMarker(true); s.setBasePlate(false);
        if (t != null) { s.setCustomName(t); s.setCustomNameVisible(true); }
        else s.teleport(l.clone().subtract(0, 1, 0));
        return s;
    }

    void marchand(int q, int cote, boolean boutique) {
        Location l = lieu(q, cote * BaieKraken.ETAL, 1, -BaieKraken.ETAL_Z);
        l.setYaw(q * 90 + cote * 90);
        Villager v = w.spawn(l, Villager.class);
        v.setProfession(boutique ? Villager.Profession.BLACKSMITH : Villager.Profession.LIBRARIAN);
        v.setAdult(); v.setRemoveWhenFarAway(false);
        var e = ((CraftVillager) v).getHandle();
        var n = new net.minecraft.server.v1_8_R3.NBTTagCompound();
        e.c(n); n.setInt("NoAI", 1); n.setInt("Silent", 1); e.f(n); e.b(true);
        e.setPositionRotation(l.getX(), l.getY(), l.getZ(), l.getYaw(), 0); e.f(l.getYaw()); e.g(l.getYaw());
        texte(l.clone().add(0, 2.2, 0), boutique ? "§e§lBoutique" : "§b§lAméliorations");
        marchands.put(v, boutique);
    }

    void oterLit(int q) {
        for (int d = 0; d <= 1; d++) lieu(q, 0, 1, -BaieKraken.LIT + d).getBlock().setTypeIdAndData(0, (byte) 0, false);
    }

    // ---------- déroulement ----------

    @Override
    void commencer() {
        for (Player j : c.presents()) Texte.dire(j, "Protège ton lit : tant qu'il tient, tu reviens. §7Casse celui des autres.");
    }

    @Override
    void tic() {
        etapes();
        for (Camp k : camps) if (k.e.enVie()) { produire(k); garder(k); }
        if (pvp.tic % 20 == 0) for (Source s : sources) tomber(s);
        pondre();
        if (pvp.tic % 5 == 0) for (var f : fourbis.entrySet()) cacher(f.getKey(), f.getValue());
    }

    void etapes() {
        Etape e = ETAPES.get(etape);
        if (e.nom.equals("Fin") || c.duree() < e.seconde) return;
        etape++;
        if (etape == 5) {
            for (Camp k : camps) if (k.e.lit) { k.e.lit = false; oterLit(k.q); }
            for (Player p : c.presents()) { Texte.titre(p, "§cLits détruits", "§fPlus personne ne revient", 0, 50, 10); Texte.son(p, Sound.ENDERDRAGON_GROWL, .7f, 1); }
            return;
        }
        boolean d = e.nom.startsWith("D");
        for (Source s : sources) if ((s.m == Monnaie.DIAMANT) == d) s.niveau.setCustomName("§7Niveau §f" + "I".repeat(niveau(s.m) + 1));
        c.annoncer((d ? "§bDiamants" : "§aÉmeraudes") + " §7plus rapides §8(§fniveau " + "I".repeat(niveau(d ? Monnaie.DIAMANT : Monnaie.EMERAUDE) + 1) + "§8)");
    }

    int niveau(Monnaie m) { return m == Monnaie.DIAMANT ? etape >= 3 ? 2 : etape >= 1 ? 1 : 0 : etape >= 4 ? 2 : etape >= 2 ? 1 : 0; }

    // Le fer et l'or de la forge, jusqu'à un tas plein.
    void produire(Camp k) {
        double v = FORGE[k.forge];
        k.fer += v / FER; k.or += v / OR;
        if (k.fer >= 1) { k.fer--; poserTas(forge(k), Monnaie.FER, 48, true); }
        if (k.or >= 1) { k.or--; poserTas(forge(k), Monnaie.OR, 12, true); }
        if (k.forge >= 3 && ++k.emeraude >= EMERAUDE_FORGE) { k.emeraude = 0; poserTas(forge(k), Monnaie.EMERAUDE, 2, true); }
    }

    void tomber(Source s) {
        if (--s.reste <= 0) { poserTas(s.l, s.m, s.m == Monnaie.DIAMANT ? 4 : 2, false); s.reste = (s.m == Monnaie.DIAMANT ? DIAMANTS : EMERAUDES)[niveau(s.m)]; }
        s.temps.setCustomName("§7Dans §f" + s.reste + " s");
    }

    void poserTas(Location l, Monnaie m, int plein, boolean partage) {
        int n = 0;
        for (Entity e : w.getNearbyEntities(l, 2, 2, 2)) if (e instanceof Item i && i.getItemStack().getType() == m.objet) n += i.getItemStack().getAmount();
        if (n >= plein) return;
        Item i = w.dropItem(l.clone().add(0, .3, 0), new ItemStack(m.objet));
        i.setVelocity(new Vector()); i.setPickupDelay(5);
        if (partage) i.setMetadata("forge", new FixedMetadataValue(pvp, true));
    }

    // Ce qu'un joueur jette ne se mêle pas au tas de la forge : ce serait partagé, donc doublé.
    @EventHandler(ignoreCancelled = true)
    public void fondre(ItemMergeEvent e) { if (e.getEntity().hasMetadata("forge") != e.getTarget().hasMetadata("forge")) e.setCancelled(true); }

    // Ce que ramasse un joueur à sa forge, ses coéquipiers à côté l'ont aussi : personne ne se vole.
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = true)
    public void ramasser(PlayerPickupItemEvent e) {
        Combat.Combattant m = ici(e.getPlayer());
        if (m == null || !e.getItem().hasMetadata("forge")) return;
        ItemStack i = e.getItem().getItemStack().clone();      // déjà réduit à ce qui tient dans son sac
        for (Combat.Combattant x : m.equipe.membres) {
            Player p = x.joueur();
            if (x != m && x.present && x.vivant && p != null && p.getLocation().distance(e.getItem().getLocation()) < 3) { p.getInventory().addItem(i.clone()); Texte.son(p, Sound.ITEM_PICKUP, .2f, 1.8f); }
        }
    }

    // Le combattant, si c'est l'un des nôtres.
    Combat.Combattant ici(Player j) { return pvp.combat(j) == c && c.etat == Combat.Etat.COURS ? c.actif(j) : null; }

    // Soin et pièges de l'île.
    void garder(Camp k) {
        if (pvp.tic % 10 != 0) return;
        Location l = coeur(k);
        if (k.soin) for (Combat.Combattant m : k.e.membres) { Player j = m.joueur(); if (m.present && m.vivant && j != null && plat(j.getLocation(), l) < 17 && !j.hasPotionEffect(PotionEffectType.REGENERATION)) j.addPotionEffect(new PotionEffect(PotionEffectType.REGENERATION, 120, 0, true, true)); }
        if (k.pieges.isEmpty() || pvp.tic < k.alerte) return;
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur();
            if (m.equipe == k.e || !m.present || !m.vivant || j == null || plat(j.getLocation(), l) > 14) continue;
            k.alerte = pvp.tic + 20 * 20;
            declencher(k, k.pieges.remove(0), m, j);
            return;
        }
    }

    void declencher(Camp k, Piege p, Combat.Combattant m, Player j) {
        switch (p) {
            case EMBUSCADE -> { j.addPotionEffect(new PotionEffect(PotionEffectType.BLINDNESS, 160, 0)); j.addPotionEffect(new PotionEffect(PotionEffectType.SLOW, 160, 0)); }
            case FATIGUE -> j.addPotionEffect(new PotionEffect(PotionEffectType.SLOW_DIGGING, 200, 0));
            case ALARME -> montrer(m, j);
            case CONTRE -> { for (Combat.Combattant x : k.e.membres) { Player y = x.joueur(); if (x.present && x.vivant && y != null && plat(y.getLocation(), coeur(k)) < 30) { y.addPotionEffect(new PotionEffect(PotionEffectType.SPEED, 200, 0)); y.addPotionEffect(new PotionEffect(PotionEffectType.JUMP, 200, 1)); } } }
        }
        Texte.barre(j, "§cPiège : §f" + p.nom);
        for (Combat.Combattant x : k.e.membres) { Player y = x.joueur(); if (x.present && y != null) { Texte.titre(y, "§cIntrus", m.equipe.couleur + m.nom + " §fest chez toi §8· §7" + p.nom, 0, 40, 10); Texte.son(y, Sound.ENDERMAN_TELEPORT, 1, .6f); } }
    }

    // ---------- équipement ----------

    static final String[] ARMURES = { "LEATHER", "CHAINMAIL", "IRON", "DIAMOND" };

    @Override
    void equiper(Combat.Combattant m, Player j) {
        PlayerInventory i = j.getInventory();
        i.clear();
        i.setItem(0, epee(camp(m), Material.WOOD_SWORD));
        Fourbi f = fourbi(m);
        if (f.cisailles) i.addItem(Mode.inc(new ItemStack(Material.SHEARS)));
        if (f.pioche > 0) i.addItem(Boutique.PIOCHES.get(f.pioche - 1).objet());
        if (f.hache > 0) i.addItem(Boutique.HACHES.get(f.hache - 1).objet());
        armure(m, j);
        effets(m, j);
    }

    static ItemStack epee(Camp k, Material t) { ItemStack i = Mode.inc(new ItemStack(t)); if (k.tranchant) i.addUnsafeEnchantment(Enchantment.DAMAGE_ALL, 1); return i; }

    // Casque et plastron à la couleur de l'équipe, jambières et bottes de la matière achetée.
    void armure(Combat.Combattant m, Player j) {
        Color cuir = m.equipe.teinture.getColor();
        String t = ARMURES[fourbi(m).armure];
        ItemStack[] a = { bas(t + "_BOOTS", cuir), bas(t + "_LEGGINGS", cuir), Texte.cuir(Material.LEATHER_CHESTPLATE, cuir), Texte.cuir(Material.LEATHER_HELMET, cuir) };
        int p = camp(m).protection;
        if (p > 0) for (ItemStack i : a) i.addUnsafeEnchantment(Enchantment.PROTECTION_ENVIRONMENTAL, p);
        j.getInventory().setArmorContents(a);
    }

    static ItemStack bas(String t, Color cuir) { Material m = Material.valueOf(t); return t.startsWith("LEATHER") ? Texte.cuir(m, cuir) : Mode.inc(new ItemStack(m)); }

    void effets(Combat.Combattant m, Player j) { int h = camp(m).hate; if (h > 0) j.addPotionEffect(new PotionEffect(PotionEffectType.FAST_DIGGING, Integer.MAX_VALUE, h - 1, true, false), true); }

    // Une amélioration vient d'être achetée : elle vaut tout de suite pour ceux qui sont en vie.
    void appliquer(Camp k) {
        for (Combat.Combattant m : k.e.membres) {
            Player j = m.joueur();
            if (!m.present || !m.vivant || j == null) continue;
            armure(m, j); effets(m, j);
            if (k.tranchant) aiguiser(j.getInventory());
            j.updateInventory();
        }
        if (k.tranchant) { aiguiser(k.coffre); for (Combat.Combattant m : k.e.membres) aiguiser(fourbi(m).ender); }
    }

    static void aiguiser(Inventory v) { for (ItemStack i : v.getContents()) if (i != null && i.getType().name().endsWith("_SWORD")) i.addUnsafeEnchantment(Enchantment.DAMAGE_ALL, 1); }

    // ---------- invisibilité ----------

    // La potion ne cache pas l'armure : aux adversaires, on dit qu'il n'en porte pas. Un coup reçu et c'est fini.
    void cacher(Combat.Combattant m, Fourbi f) {
        Player j = m.joueur();
        if (j == null || !m.vivant) { f.invisible = 0; return; }
        boolean bu = j.hasPotionEffect(PotionEffectType.INVISIBILITY);
        if (f.invisible == 0) { if (!bu) return; f.invisible = System.currentTimeMillis(); }
        if (!bu || m.dernierCoup > f.invisible) montrer(m, j); else equipement(m, j, false);
    }

    void montrer(Combat.Combattant m, Player j) {
        if (fourbi(m).invisible == 0) return;
        fourbi(m).invisible = 0;
        j.removePotionEffect(PotionEffectType.INVISIBILITY);
        equipement(m, j, true);
    }

    void equipement(Combat.Combattant m, Player j, boolean visible) {
        var e = ((CraftPlayer) j).getHandle();
        for (Combat.Combattant x : c.combattants.values()) {
            Player y = x.joueur();
            if (x.equipe == m.equipe || !x.present || y == null) continue;
            for (int s = 1; s <= 4; s++) ((CraftPlayer) y).getHandle().playerConnection.sendPacket(new net.minecraft.server.v1_8_R3.PacketPlayOutEntityEquipment(e.getId(), s, visible ? e.getEquipment(s) : null));
        }
    }

    // ---------- morts et lits ----------

    @Override
    void mort(Combat.Combattant m, Player j, Combat.Combattant tueur, boolean definitif) {
        Fourbi f = fourbi(m);
        // L'outil perd un cran, jamais le premier.
        f.pioche = Math.max(Math.min(1, f.pioche), f.pioche - 1); f.hache = Math.max(Math.min(1, f.hache), f.hache - 1);
        if (f.invisible > 0) montrer(m, j);
        Player t = tueur == null ? null : tueur.joueur();
        StringBuilder b = new StringBuilder();
        for (Monnaie x : Monnaie.values()) {
            int n = compte(j, x);
            if (n == 0) continue;
            // Le butin va au tueur ; sans tueur, il reste par terre, sauf dans l'eau.
            if (t != null && c.actif(t) != null) { t.getInventory().addItem(new ItemStack(x.objet, n)).values().forEach(r -> w.dropItem(t.getLocation(), r)); b.append(b.length() == 0 ? "" : "§7, ").append(x.compte(n)); }
            else if (j.getLocation().getY() > c.terrain.carte.yMort) w.dropItem(j.getLocation(), new ItemStack(x.objet, n));
        }
        if (b.length() > 0) Texte.barre(t, "§7Butin : " + b);
    }

    static int compte(Player j, Monnaie x) { int n = 0; for (ItemStack i : j.getInventory().getContents()) if (i != null && i.getType() == x.objet) n += i.getAmount(); return n; }

    static void payer(Player j, Monnaie x, int n) {
        ItemStack[] t = j.getInventory().getContents();
        for (int s = 0; s < t.length && n > 0; s++) if (t[s] != null && t[s].getType() == x.objet) {
            int p = Math.min(n, t[s].getAmount());
            n -= p;
            if (p == t[s].getAmount()) j.getInventory().setItem(s, null); else { t[s].setAmount(t[s].getAmount() - p); j.getInventory().setItem(s, t[s]); }
        }
    }

    @Override
    boolean casser(BlockBreakEvent e, Combat.Combattant m) {
        Block b = e.getBlock();
        if (b.getType() != Material.BED_BLOCK) return false;
        e.setCancelled(true);
        Camp k = null;
        for (Camp x : camps) if (plat(b.getLocation().add(.5, 0, .5), lieu(x.q, 0, 1, -BaieKraken.LIT + .5)) < 1) k = x;
        if (k == null || !k.e.lit) return true;
        Player j = e.getPlayer();
        if (k.e == m.equipe) { Texte.barre(j, "§cC'est ton lit"); return true; }
        k.e.lit = false;
        oterLit(k.q);
        m.buts++;
        c.annoncer("§f§lLIT DÉTRUIT §8» " + m.equipe.couleur + m.nom + " §7a cassé le lit de " + k.e.couleur + k.e.nom);
        for (Player p : c.presents()) {
            boolean victime = c.membre(p) != null && c.membre(p).equipe == k.e;
            Texte.titre(p, victime ? "§cLit détruit" : "", victime ? "§fTu ne reviendras plus" : k.e.couleur + "Lit de " + k.e.nom + " détruit", 0, 40, 10);
            Texte.son(p, victime ? Sound.WITHER_DEATH : Sound.ENDERDRAGON_GROWL, .7f, 1);
        }
        return true;
    }

    @Override
    boolean poser(BlockPlaceEvent e, Combat.Combattant m) {
        if (!reserve(e.getBlock())) return false;
        e.setCancelled(true);
        Texte.barre(e.getPlayer(), "§cOn ne bâtit pas ici");
        return true;
    }

    // Ce qu'une explosion casse parmi les blocs posés : la boule de feu la laine et le bois, la TNT aussi
    // l'argile et la pierre de l'End. Le verre et l'obsidienne tiennent.
    @Override
    boolean fragile(Block b, boolean tnt) {
        return switch (b.getType()) { case WOOL, LADDER, WOOD -> true; case STAINED_CLAY, ENDER_STONE -> tnt; default -> false; };
    }

    // ---------- clics ----------

    @Override
    boolean clic(PlayerInteractEntityEvent e, Combat.Combattant m) {
        Boolean b = marchands.get(e.getRightClicked());
        if (b == null) return false;
        e.setCancelled(true);
        if (b) pvp.boutique.ouvrir(this, m, e.getPlayer()); else pvp.boutique.ameliorations(this, m, e.getPlayer());
        return true;
    }

    @Override
    boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        Player j = e.getPlayer();
        Block b = e.getClickedBlock();
        if (e.getAction() == Action.RIGHT_CLICK_BLOCK && !(j.isSneaking() && e.getItem() != null)) {
            if (b.getType() == Material.ENDER_CHEST) { e.setCancelled(true); j.openInventory(fourbi(m).ender); Texte.son(j, Sound.CHEST_OPEN, .5f, 1); return true; }
            if (b.getType() == Material.CHEST) { e.setCancelled(true); coffre(j, m, b); return true; }
        }
        if (e.getAction() != Action.RIGHT_CLICK_BLOCK && e.getAction() != Action.RIGHT_CLICK_AIR || e.getItem() == null) return false;
        Material t = e.getItem().getType();
        if (t != Material.EGG) return false;
        e.setCancelled(true);
        Regles.retirer(j);
        oeufs.add(new Oeuf(j.launchProjectile(Egg.class), j.getLocation(), m.equipe.teinture.getWoolData()));
        return true;
    }

    // Ni seau vidé ni eau qui coule sur la forge et les marchands : elle emporterait le fer.
    @EventHandler(ignoreCancelled = true)
    public void vider(PlayerBucketEmptyEvent e) {
        if (pvp.combat(e.getPlayer()) != c || !reserve(e.getBlockClicked().getRelative(e.getBlockFace()))) return;
        e.setCancelled(true);
        e.getPlayer().updateInventory();
        Texte.barre(e.getPlayer(), "§cPas d'eau ici");
    }

    @EventHandler(ignoreCancelled = true)
    public void couler(BlockFromToEvent e) { if (c.terrain.remis(e.getToBlock().getLocation()) && e.getBlock().getWorld() == w && reserve(e.getToBlock())) e.setCancelled(true); }

    // Le coffre d'une équipe encore en jeu n'est qu'à elle.
    void coffre(Player j, Combat.Combattant m, Block b) {
        for (Camp k : camps) if (plat(b.getLocation().add(.5, 0, .5), coeur(k)) < 17) {
            if (k.e != m.equipe && k.e.enVie()) { Texte.barre(j, "§cCoffre de l'équipe " + k.e.couleur + k.e.nom); return; }
            j.openInventory(k.coffre);
            Texte.son(j, Sound.CHEST_OPEN, .5f, 1);
            return;
        }
    }

    // L'œuf-pont laisse de la laine derrière lui.
    void pondre() {
        for (Oeuf o : List.copyOf(oeufs)) {
            Location l = o.oeuf.getLocation();
            if (o.oeuf.isDead() || l.distance(o.depart) > 36 || l.getY() < c.terrain.carte.yMin) { o.oeuf.remove(); oeufs.remove(o); continue; }
            if (l.distance(o.depart) < 3) continue;
            Block b = l.clone().subtract(0, 2, 0).getBlock();
            boolean pose = false;
            for (Block x : new Block[] { b, b.getRelative(BlockFace.EAST), b.getRelative(BlockFace.SOUTH) }) {
                double dx = x.getX() + .5 - c.terrain.ox, dz = x.getZ() + .5 - c.terrain.oz;
                if (x.getType() != Material.AIR || x.getY() > c.terrain.carte.yMax || !c.terrain.carte.dedans.test(dx, dz) || !c.terrain.remis(x.getLocation()) || reserve(x)) continue;
                x.setTypeIdAndData(Material.WOOL.getId(), o.couleur, false);
                c.poses.add(Regles.cle(x));
                pose = true;
            }
            if (pose) w.playSound(b.getLocation(), Sound.CHICKEN_EGG_POP, .8f, 1.2f);
        }
    }

    // ---------- inventaires ----------

    // L'armure, l'épée en bois et les outils se gardent sur soi : on les a pour toujours.
    static boolean attache(ItemStack i) {
        if (i == null) return false;
        String n = i.getType().name();
        return n.equals("WOOD_SWORD") || n.equals("SHEARS") || n.endsWith("_PICKAXE") || n.endsWith("_AXE") || n.endsWith("_HELMET") || n.endsWith("_CHESTPLATE") || n.endsWith("_LEGGINGS") || n.endsWith("_BOOTS");
    }

    @EventHandler(ignoreCancelled = true)
    public void ranger(InventoryClickEvent e) {
        Player j = (Player) e.getWhoClicked();
        if (pvp.combat(j) != c || e.getInventory().getHolder() instanceof Menus.Menu) return;
        if (e.getSlotType() == InventoryType.SlotType.ARMOR) { e.setCancelled(true); return; }
        if (!(e.getInventory().getHolder() instanceof Stock)) return;
        ItemStack touche = e.getHotbarButton() >= 0 ? j.getInventory().getItem(e.getHotbarButton()) : null;
        if (attache(e.getCursor()) || attache(e.getCurrentItem()) || attache(touche)) e.setCancelled(true);
    }

    @EventHandler(ignoreCancelled = true)
    public void jeter(PlayerDropItemEvent e) { if (pvp.combat(e.getPlayer()) == c && attache(e.getItemDrop().getItemStack())) e.setCancelled(true); }

    @EventHandler(ignoreCancelled = true)
    public void glisser(InventoryDragEvent e) { if (e.getInventory().getHolder() instanceof Stock && pvp.combat((Player) e.getWhoClicked()) == c && attache(e.getOldCursor())) e.setCancelled(true); }

    @Override
    void fermer() { HandlerList.unregisterAll(this); }

    // ---------- tableau ----------

    @Override
    List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        Etape e = ETAPES.get(etape);
        l.add("§7" + e.nom + " §f" + Texte.temps(Math.max(0, e.seconde - c.duree())));
        l.add("");
        for (Camp k : camps) {
            long n = k.e.membres.stream().filter(x -> x.present && (x.vivant || x.retour >= 0)).count();
            l.add(k.e.couleur + k.e.nom + " §8» " + (n == 0 ? "§c✘" : k.e.lit ? "§a✔" : "§f" + n) + (m != null && k.e == m.equipe ? " §7(toi)" : ""));
        }
        if (m != null) { l.add(" "); l.add("§7Tués §f" + m.tues + " §7Lits §f" + m.buts); }
        return l;
    }
}
