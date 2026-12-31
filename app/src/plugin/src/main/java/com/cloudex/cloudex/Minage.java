package com.cloudex.cloudex;

import com.destroystokyo.paper.event.player.PlayerPickupExperienceEvent;
import java.util.HashMap;
import java.util.Map;
import java.util.UUID;
import org.bukkit.enchantments.Enchantment;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.block.BlockBreakEvent;
import org.bukkit.event.block.BlockDamageAbortEvent;
import org.bukkit.event.block.BlockDamageEvent;
import org.bukkit.event.entity.PlayerDeathEvent;
import org.bukkit.event.player.PlayerQuitEvent;
import org.bukkit.event.player.PlayerTeleportEvent;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.Damageable;

// Avec Raccommodage, l'XP ramassée change l'usure de l'outil et le client Java recommence le bloc en cours :
// les orbes attendent pendant qu'on mine (rien n'est perdu, une orbe vit 5 min).
final class Minage implements Listener {
    // Couvre la pause de 5 ticks du client entre deux blocs et l'aller-retour réseau : sinon la réparation tombe
    // au début du bloc suivant.
    static final int REPIT = 10;
    // Un client peut ne pas envoyer l'abandon d'un bloc : l'XP n'attend pas plus d'une minute.
    static final int MAX_BLOC = 1200;
    static final int VIEILLE = 4800;

    final Cloudex plugin;
    // Par joueur : tick du début du bloc en cours (-1 : aucun) et tick du dernier geste de minage.
    final Map<UUID, int[]> etats = new HashMap<>();

    Minage(Cloudex plugin) { this.plugin = plugin; }

    int maintenant() { return plugin.getServer().getCurrentTick(); }

    int[] etat(Player j) { return etats.computeIfAbsent(j.getUniqueId(), u -> new int[] { -1, Integer.MIN_VALUE / 2 }); }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void commence(BlockDamageEvent e) {
        int[] s = etat(e.getPlayer());
        // Cassé d'un coup, aucune progression à perdre : retenir l'XP d'un long tunnel la ferait disparaître.
        if (e.getInstaBreak()) { s[0] = -1; return; }
        s[0] = s[1] = maintenant();
    }

    @EventHandler(priority = EventPriority.MONITOR)
    public void lache(BlockDamageAbortEvent e) { fini(e.getPlayer()); }

    @EventHandler(priority = EventPriority.MONITOR)
    public void casse(BlockBreakEvent e) { fini(e.getPlayer()); }

    void fini(Player j) {
        int[] s = etats.get(j.getUniqueId());
        if (s == null || s[0] < 0) return;
        s[0] = -1;
        s[1] = maintenant();
    }

    // Mort, téléporté, autre dimension : le serveur ne reçoit pas d'abandon.
    void oublie(Player j) { int[] s = etats.get(j.getUniqueId()); if (s != null) s[0] = -1; }

    @EventHandler(priority = EventPriority.MONITOR)
    public void mort(PlayerDeathEvent e) { oublie(e.getPlayer()); }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void teleporte(PlayerTeleportEvent e) { oublie(e.getPlayer()); }

    @EventHandler
    public void depart(PlayerQuitEvent e) { etats.remove(e.getPlayer().getUniqueId()); }

    @EventHandler(ignoreCancelled = true)
    public void orbe(PlayerPickupExperienceEvent e) {
        // Une orbe vit 5 min : passé 4 min, elle est ramassée quoi qu'il arrive.
        if (e.getExperienceOrb().getTicksLived() < VIEILLE && mine(e.getPlayer()) && outilARaccommoder(e.getPlayer().getInventory().getItemInMainHand())) e.setCancelled(true);
    }

    boolean mine(Player j) {
        int[] s = etats.get(j.getUniqueId());
        if (s == null) return false;
        int t = maintenant();
        return (s[0] >= 0 && t - s[0] < MAX_BLOC) || t - s[1] < REPIT;
    }

    static boolean outilARaccommoder(ItemStack p) {
        return p != null && !p.getType().isAir() && p.containsEnchantment(Enchantment.MENDING)
            && p.getItemMeta() instanceof Damageable d && d.getDamage() > 0;
    }
}
