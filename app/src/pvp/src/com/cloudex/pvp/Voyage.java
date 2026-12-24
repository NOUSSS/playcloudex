package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Comparator;
import java.util.EnumSet;
import java.util.List;
import net.minecraft.server.v1_8_R3.Chunk;
import net.minecraft.server.v1_8_R3.ChunkCoordIntPair;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.Packet;
import net.minecraft.server.v1_8_R3.PacketPlayOutAbilities;
import net.minecraft.server.v1_8_R3.PacketPlayOutMapChunk;
import net.minecraft.server.v1_8_R3.PacketPlayOutMapChunkBulk;
import net.minecraft.server.v1_8_R3.PacketPlayOutPosition;
import net.minecraft.server.v1_8_R3.TileEntity;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerChangedWorldEvent;
import org.bukkit.event.player.PlayerTeleportEvent;

// Téléporter sans chargement. La 1.8 n'envoie le décor qu'une fois la réponse du joueur reçue, dix tronçons par tic : il
// s'enfonce dans le vide et le serveur le remonte sans arrêt. Ici il plane sur place deux tics, et tout arrive d'un coup.
final class Voyage implements Listener {
    static final int PRES = 2;   // tronçons autour de l'arrivée
    final Pvp pvp;
    // Au-delà, le décor arrive au rythme de la 1.8.
    private final Cadence arrivees = new Cadence(1000, 5);

    Voyage(Pvp pvp) { this.pvp = pvp; }

    @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
    public void teleporter(PlayerTeleportEvent ev) {
        EntityPlayer e = ((CraftPlayer) ev.getPlayer()).getHandle();
        if (ev.getTo().getWorld() == ev.getPlayer().getWorld() && e.world.players.contains(e) && !recu(e, ev.getTo())) arriver(ev.getPlayer());
    }

    @EventHandler public void changer(PlayerChangedWorldEvent ev) { arriver(ev.getPlayer()); }

    // Deux tics après la position, jamais avant ni avec : tant que sa caméra glisse vers l'arrivée, le client 1.8 dessine ce qu'il
    // reçoit au mauvais endroit, ou le met en file derrière tout le reste.
    private void arriver(Player j) {
        if (!arrivees.passe(j.getUniqueId())) return;
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        boolean vole = e.abilities.isFlying;
        e.abilities.isFlying = true;
        e.playerConnection.sendPacket(new PacketPlayOutAbilities(e.abilities));
        e.abilities.isFlying = vole;
        Bukkit.getScheduler().runTaskLater(pvp, () -> {
            if (e.playerConnection.isDisconnected()) return;
            e.u().getPlayerChunkMap().movePlayer(e);
            tourner(e, .01f);
            envoyer(e);
            e.updateAbilities();
            Bukkit.getScheduler().runTaskLater(pvp, () -> { if (!e.playerConnection.isDisconnected()) tourner(e, -.01f); }, 4);
        }, 2);
    }

    // Un centième de degré, tout en relatif : sans mouvement, le client ne recalcule pas ce qui est visible.
    private static void tourner(EntityPlayer e, float lacet) { e.playerConnection.sendPacket(new PacketPlayOutPosition(0, 0, 0, lacet, 0, EnumSet.allOf(PacketPlayOutPosition.EnumPlayerTeleportFlags.class))); }

    // Le décor d'arrivée est-il déjà chez le joueur ? (téléporté dans la même arène)
    private static boolean recu(EntityPlayer e, Location l) {
        int cx = l.getBlockX() >> 4, cz = l.getBlockZ() >> 4;
        for (int x = cx - PRES; x <= cx + PRES; x++) for (int z = cz - PRES; z <= cz + PRES; z++) if (!e.u().getPlayerChunkMap().a(e, x, z)) return false;
        return true;
    }

    // Tous les tronçons qui attendent, du plus près au plus loin.
    private static void envoyer(EntityPlayer e) {
        int cx = (int) Math.floor(e.locX) >> 4, cz = (int) Math.floor(e.locZ) >> 4;
        List<ChunkCoordIntPair> l = new ArrayList<>(e.chunkCoordIntPairQueue);
        e.chunkCoordIntPairQueue.clear();
        l.sort(Comparator.comparingInt(p -> (p.x - cx) * (p.x - cx) + (p.z - cz) * (p.z - cz)));
        for (int i = 0; i < l.size(); i += 10) {
            List<Chunk> lot = new ArrayList<>();
            for (ChunkCoordIntPair p : l.subList(i, Math.min(l.size(), i + 10))) lot.add(e.world.getChunkAt(p.x, p.z));
            e.playerConnection.sendPacket(lot.size() == 1 ? new PacketPlayOutMapChunk(lot.get(0), true, 65535) : new PacketPlayOutMapChunkBulk(lot));
            for (Chunk c : lot) {
                for (TileEntity t : c.tileEntities.values()) { Packet<?> p = t.getUpdatePacket(); if (p != null) e.playerConnection.sendPacket(p); }
                e.u().getTracker().a(e, c);
            }
        }
    }
}
