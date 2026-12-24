package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Collection;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.Blocks;
import net.minecraft.server.v1_8_R3.Packet;
import net.minecraft.server.v1_8_R3.PacketPlayOutBlockAction;
import net.minecraft.server.v1_8_R3.PacketPlayOutWorldBorder;
import net.minecraft.server.v1_8_R3.WorldBorder;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.Sound;
import org.bukkit.block.Block;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;
import org.bukkit.event.block.Action;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.player.PlayerInteractEvent;
import org.bukkit.inventory.Inventory;
import org.bukkit.inventory.ItemStack;

// Le Skywars : une cage au-dessus de son îlot, des coffres à piller, tout se casse, le dernier debout gagne.
// À peu de joueurs, rien ne traîne : une boussole montre le plus proche, les coffres se remplissent deux
// fois, puis une tempête ramène tout le monde au galion.
final class Skywars extends Jeu {
    static final int[] COFFRES = { 150, 300 };                      // secondes de jeu où les coffres se remplissent
    static final int TEMPETE = 390, FERMETURE = 150;                // début de la tempête, et ce qu'elle met à se refermer
    static final double LARGE = 100, SERRE = 2;                     // côté du carré épargné, au début et à la fin

    static final class Ouvert { final Inventory inv = Bukkit.createInventory(null, 27, "Coffre"); int vus; }

    final Map<Naufrage.Coffre, Ouvert> coffres = new LinkedHashMap<>();
    final List<Block> cages = new ArrayList<>();
    final Set<UUID> bordes = new HashSet<>();                       // ceux à qui le bord de la tempête est montré
    final Set<Integer> habites = new HashSet<>();
    final Butin butin = new Butin(c.pvp.hasard);
    final int tour = c.pvp.hasard.nextInt(4) * 2;                   // l'îlot du premier joueur change à chaque partie
    int tics;

    Skywars(Combat c) { super(c); for (Naufrage.Coffre k : Naufrage.COFFRES) coffres.put(k, new Ouvert()); }

    int seconde() { return tics / 20; }

    // ---------- départ ----------

    // À deux camps, chacun son îlot, les coéquipiers côte à côte ; un camp a la moitié de la carte, et partage au-delà.
    int ilot(Combat.Combattant m) {
        if (!c.chacun) return (tour + m.equipe.n * Naufrage.ILES / 2 + m.equipe.membres.indexOf(m) % (Naufrage.ILES / 2)) % Naufrage.ILES;
        return (tour + Math.round(m.equipe.n * (float) Naufrage.ILES / c.equipes.size())) % Naufrage.ILES;
    }

    @Override Location depart(Combat.Combattant m) {
        int n = ilot(m), x = c.terrain.ox + Naufrage.cx(n), z = c.terrain.oz + Naufrage.cz(n);
        habites.add(n);
        for (int i = -2; i <= 2; i++) for (int k = -2; k <= 2; k++) for (int y = 0; y <= 4; y++) {
            boolean bord = Math.abs(i) == 2 || Math.abs(k) == 2;
            if (Math.abs(i) == 2 && Math.abs(k) == 2 || !bord && y > 0 && y < 4) continue;
            Block b = c.terrain.monde.getBlockAt(x + i, Naufrage.CAGE + y, z + k);
            b.setTypeIdAndData(Material.STAINED_GLASS.getId(), m.equipe.teinture.getWoolData(), false);
            cages.add(b);
        }
        return new Location(c.terrain.monde, x + .5, Naufrage.CAGE + 1, z + .5, (float) Math.toDegrees(Math.atan2(Naufrage.cx(n), -Naufrage.cz(n))), 20);
    }

    @Override void equiper(Combat.Combattant m, Player j) { j.getInventory().setItem(8, Texte.nomme(new ItemStack(Material.COMPASS), "§bJoueur le plus proche")); }

    @Override void commencer() {
        for (Block b : cages) b.setTypeIdAndData(0, (byte) 0, false);
        cages.clear();
        for (int n = 0; n < Naufrage.ILES; n++) butin.repartir(butin.ilot(!habites.contains(n)), de(n));
        butin.repartir(butin.galion(), de(-1));
        // Un défi peut avoir plusieurs manches : tout repart de zéro.
        tics = 0;
        habites.clear();
        fermer();
    }

    List<Inventory> de(int ilot) { return coffres.entrySet().stream().filter(e -> e.getKey().ile() == ilot).map(e -> e.getValue().inv).toList(); }

    // ---------- pendant la partie ----------

    @Override void tic() {
        tics++;
        // La chute depuis la cage ne blesse pas. Pas d'avance négative : elle resterait, et priverait de critiques.
        if (tics < 60) for (Combat.Combattant m : c.combattants.values()) if (m.vivant && m.joueur() != null) m.joueur().setFallDistance(0);
        if (tics % 4 == 0) couvercles();
        if (tics % 10 == 0) boussoles();
        if (tics % 20 != 0) return;
        int s = seconde();
        for (int r : COFFRES) if (s == r) {
            for (int n = 0; n < Naufrage.ILES; n++) butin.repartir(butin.regarni(), de(n));
            butin.repartir(butin.galion(), de(-1));
            c.annoncer(Texte.PREFIXE + "§eLes coffres sont à nouveau pleins.");
            c.son(Sound.CHEST_OPEN, 1);
        }
        if (s == TEMPETE - 30) c.annoncer(Texte.PREFIXE + "§cLa tempête arrive dans 30 s : §frejoins le galion.");
        if (s == TEMPETE) { for (Player j : c.presents()) Texte.titre(j, "§cTempête", "§fRejoins le galion", 0, 40, 10); c.son(Sound.AMBIENCE_THUNDER, 1); }
        if (s >= TEMPETE) tempete();
    }

    // Le couvercle se lève chez tout le monde quand quelqu'un fouille.
    void couvercles() {
        for (var e : coffres.entrySet()) {
            int n = e.getValue().inv.getViewers().size(), avant = e.getValue().vus;
            if (n == avant) continue;
            e.getValue().vus = n;
            Location l = new Location(c.terrain.monde, c.terrain.ox + e.getKey().x() + .5, e.getKey().y() + .5, c.terrain.oz + e.getKey().z() + .5);
            for (Player j : c.presents()) envoyer(j, new PacketPlayOutBlockAction(new BlockPosition(l.getBlockX(), l.getBlockY(), l.getBlockZ()), Blocks.CHEST, 1, n));
            if (n == 0 || avant == 0) c.terrain.monde.playSound(l, n == 0 ? Sound.CHEST_CLOSE : Sound.CHEST_OPEN, .6f, 1);
        }
    }

    void boussoles() {
        for (Combat.Combattant m : c.combattants.values()) {
            Player j = m.joueur(), proche = null;
            if (j == null || !m.present || !m.vivant) continue;
            for (Combat.Combattant x : c.combattants.values()) {
                Player k = x.joueur();
                if (k != null && x.present && x.vivant && x.equipe != m.equipe && (proche == null || k.getLocation().distanceSquared(j.getLocation()) < proche.getLocation().distanceSquared(j.getLocation()))) proche = k;
            }
            if (proche == null) continue;
            j.setCompassTarget(proche.getLocation());
            if (j.getItemInHand() != null && j.getItemInHand().getType() == Material.COMPASS) Texte.barre(j, "§f" + proche.getName() + " §7à §f" + Math.round(proche.getLocation().distance(j.getLocation())) + " m");
        }
    }

    @Override boolean clic(PlayerInteractEvent e, Combat.Combattant m) {
        if (e.getAction() != Action.RIGHT_CLICK_BLOCK || e.getClickedBlock().getType() != Material.CHEST) return false;
        Player j = e.getPlayer();
        // Accroupi, on pose contre le coffre, comme dans le jeu.
        if (j.isSneaking() && e.getItem() != null) return false;
        Block b = e.getClickedBlock();
        for (var k : coffres.entrySet()) if (k.getKey().x() == b.getX() - c.terrain.ox && k.getKey().y() == b.getY() && k.getKey().z() == b.getZ() - c.terrain.oz) { e.setCancelled(true); j.openInventory(k.getValue().inv); return true; }
        return false;
    }

    // Tout se casse, sauf les coffres ; ce qui tombe va droit dans l'inventaire, comme dans les autres modes.
    @Override boolean casser(BlockBreakEvent e, Combat.Combattant m) {
        Block b = e.getBlock();
        if (b.getType() == Material.CHEST || !c.terrain.remis(b.getLocation())) { e.setCancelled(true); return true; }
        Player j = e.getPlayer();
        Collection<ItemStack> rendus = b.getDrops(j.getItemInHand());
        c.poses.remove(Regles.cle(b));
        b.setTypeIdAndData(0, (byte) 0, true);
        for (ItemStack i : rendus) for (ItemStack trop : j.getInventory().addItem(i).values()) j.getWorld().dropItemNaturally(b.getLocation(), trop);
        return true;
    }

    // Tué, on laisse tout sur place ; tombé, tout est perdu.
    @Override void mort(Combat.Combattant m, Player j, Combat.Combattant tueur, boolean definitif) {
        if (j.getLocation().getY() < c.terrain.carte.yMort) return;
        List<ItemStack> l = new ArrayList<>();
        for (ItemStack[] t : new ItemStack[][] { j.getInventory().getContents(), j.getInventory().getArmorContents() }) for (ItemStack i : t) if (i != null && i.getType() != Material.AIR && i.getType() != Material.COMPASS) l.add(i.clone());
        if (j.getItemOnCursor() != null && j.getItemOnCursor().getType() != Material.AIR) l.add(j.getItemOnCursor().clone());
        for (ItemStack i : l) j.getWorld().dropItemNaturally(j.getLocation().add(0, .5, 0), i);
    }

    // ---------- tempête ----------

    double cote() { return LARGE + (SERRE - LARGE) * Math.max(0, Math.min(1, (tics / 20.0 - TEMPETE) / FERMETURE)); }

    // Le bord du monde de Minecraft, montré à chacun par paquets : il n'existe que pour cette partie.
    void tempete() {
        for (Player j : c.presents()) if (bordes.add(j.getUniqueId())) {
            WorldBorder b = new WorldBorder();
            b.world = Monde.nms(c.terrain.monde);
            b.setCenter(c.terrain.ox + .5, c.terrain.oz + .5);
            long reste = Math.max(0, (TEMPETE + FERMETURE) * 1000L - tics * 50L);
            if (reste > 0) b.transitionSizeBetween(cote(), SERRE, reste); else b.setSize(SERRE);
            b.setWarningDistance(3);
            envoyer(j, new PacketPlayOutWorldBorder(b, PacketPlayOutWorldBorder.EnumWorldBorderAction.INITIALIZE));
        }
        bordes.removeIf(u -> { Player j = Bukkit.getPlayer(u); if (j != null && c.pvp.combat(j) == c) return false; sansBord(j); return true; });
        double r = cote() / 2;
        for (Combat.Combattant m : List.copyOf(c.combattants.values())) {
            Player j = m.joueur();
            if (j == null || !m.present || !m.vivant || Math.max(Math.abs(c.terrain.x(j.getLocation()) - .5), Math.abs(c.terrain.z(j.getLocation()) - .5)) <= r) continue;
            j.setNoDamageTicks(0);
            c.blesser(m, j, seconde() > TEMPETE + FERMETURE ? 5 : 3);
            if (c.etat != Combat.Etat.COURS) return;
            // Sinon le prochain coup d'un adversaire ne compterait pas.
            j.setNoDamageTicks(0);
        }
    }

    void sansBord(Player j) { if (j != null) envoyer(j, new PacketPlayOutWorldBorder(Monde.nms(c.terrain.monde).getWorldBorder(), PacketPlayOutWorldBorder.EnumWorldBorderAction.INITIALIZE)); }

    static void envoyer(Player j, Packet<?> p) { ((CraftPlayer) j).getHandle().playerConnection.sendPacket(p); }

    @Override void fermer() { for (UUID u : bordes) sansBord(Bukkit.getPlayer(u)); bordes.clear(); }

    // ---------- tableau ----------

    @Override List<String> lignes(Combat.Combattant m) {
        List<String> l = new ArrayList<>();
        if (c.chacun) l.add("§7Restants §f" + c.equipes.stream().filter(Combat.Equipe::enVie).count() + "§7/" + c.equipes.size());
        else for (Combat.Equipe e : c.equipes) l.add(e.couleur + e.nom + " §8» §f" + e.membres.stream().filter(x -> x.present && x.vivant).count() + (m != null && m.equipe == e ? " §7(toi)" : ""));
        if (m != null) l.add("§7Tués §f" + m.tues);
        int s = seconde();
        for (int r : COFFRES) if (s < r) { l.add("§7Coffres pleins §f" + Texte.temps(r - s)); return l; }
        l.add(s < TEMPETE ? "§7Tempête §f" + Texte.temps(TEMPETE - s) : "§cTempête");
        return l;
    }
}
