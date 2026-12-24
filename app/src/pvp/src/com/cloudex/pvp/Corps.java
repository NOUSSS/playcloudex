package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.ChunkCoordIntPair;
import net.minecraft.server.v1_8_R3.DataWatcher;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.Packet;
import net.minecraft.server.v1_8_R3.PacketPlayOutBed;
import net.minecraft.server.v1_8_R3.PacketPlayOutBlockChange;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityDestroy;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityTeleport;
import net.minecraft.server.v1_8_R3.PacketPlayOutNamedEntitySpawn;
import net.minecraft.server.v1_8_R3.PacketPlayOutPlayerInfo;
import net.minecraft.server.v1_8_R3.WorldSettings;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.Material;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;

// Les corps qui restent par terre, jusqu'à la fin de la partie : des copies des joueurs, qui n'existent que chez
// les autres. En 1.8, on n'est couché que dans un lit : chaque corps a le sien, tout en bas du monde. Un vrai bloc :
// un jeu 1.8 qui dessine un dormeur sans trouver son lit plante (tronçon renvoyé, spectateur qui arrive).
final class Corps {
    private static final class Mort { int id; Location ou; BlockPosition lit; boolean pose; List<Packet<?>> paquets = new ArrayList<>(); final Set<UUID> vus = new HashSet<>(); }

    private static final int ATTENTE = 40;                // tics avant de montrer les corps à qui arrive
    private final Map<UUID, Integer> depuis = new HashMap<>();   // ceux qui regardent, et depuis combien de tics

    final List<Mort> morts = new ArrayList<>();

    void poser(Player j, List<Player> temoins) {
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        Location l = j.getLocation();
        // Au sol, même tué en plein saut.
        double y = l.getY();
        while (y > 1 && !Cachette.plein(l.getWorld().getBlockAt(l.getBlockX(), (int) Math.ceil(y) - 1, l.getBlockZ()).getTypeId())) y = Math.ceil(y) - 1;
        Mort m = new Mort();
        m.id = Cadavre.numero++; m.ou = new Location(l.getWorld(), l.getBlockX(), 1, l.getBlockZ()); m.lit = new BlockPosition(l.getBlockX(), 1, l.getBlockZ());
        // Mort au même endroit qu'un autre : le même lit.
        m.pose = m.ou.getBlock().getType() != Material.BED_BLOCK;
        if (m.pose) m.ou.getBlock().setTypeIdAndData(Material.BED_BLOCK.getId(), (byte) Math.floorMod(Math.round(l.getYaw() / 90), 4), false);
        morts.add(m);
        try {
            var p = new PacketPlayOutNamedEntitySpawn(e);
            Cadavre.champ(p, "a").setInt(p, m.id);
            // Seulement l'apparence : ni la course, ni l'invisibilité du spectateur qu'il devient.
            DataWatcher w = new DataWatcher(null);
            w.a(0, (byte) 0); w.a(6, 20f); w.a(10, e.getDataWatcher().getByte(10));
            Cadavre.champ(p, "i").set(p, w);
            var lit = new PacketPlayOutBlockChange(e.world, m.lit);
            var dort = new PacketPlayOutBed();
            Cadavre.champ(dort, "a").setInt(dort, m.id);
            Cadavre.champ(dort, "b").set(dort, m.lit);
            m.paquets = List.of(p, lit, dort, new PacketPlayOutEntityTeleport(m.id, (int) Math.floor(l.getX() * 32), (int) Math.floor(y * 32), (int) Math.floor(l.getZ() * 32), (byte) 0, (byte) 0, true));
        } catch (ReflectiveOperationException x) { return; }
        montrer(temoins);
    }

    // Ceux qui arrivent après (spectateurs) les voient aussi, une fois le lit reçu : sans lui, le corps reste debout.
    // Ce qui part vers eux n'est mis en file qu'après leur premier mouvement, d'où l'attente.
    void tic(List<Player> presents) {
        depuis.keySet().removeIf(u -> {
            if (presents.stream().anyMatch(t -> t.getUniqueId().equals(u))) return false;
            for (Mort m : morts) if (m.vus.remove(u) && Bukkit.getPlayer(u) != null) envoyer(Bukkit.getPlayer(u), new PacketPlayOutEntityDestroy(m.id));
            return true;
        });
        for (Player t : presents) depuis.merge(t.getUniqueId(), 1, Integer::sum);
        montrer(presents);
    }

    private void montrer(List<Player> presents) {
        for (Mort m : morts) for (Player t : presents) {
            if (depuis.getOrDefault(t.getUniqueId(), 0) < ATTENTE || ((CraftPlayer) t).getHandle().chunkCoordIntPairQueue.contains(new ChunkCoordIntPair(m.lit.getX() >> 4, m.lit.getZ() >> 4)) || !m.vus.add(t.getUniqueId())) continue;
            for (Packet<?> p : m.paquets) envoyer(t, p);
        }
    }

    // Un spectateur est en italique dans la liste des joueurs : pour les vivants, il y reste comme avant.
    void taire(Player j, List<Player> vivants) {
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        var p = new PacketPlayOutPlayerInfo(PacketPlayOutPlayerInfo.EnumPlayerInfoAction.UPDATE_GAME_MODE, List.of());
        try { Cadavre.champ(p, "b").set(p, List.of(p.new PlayerInfoData(e.getProfile(), e.ping, WorldSettings.EnumGamemode.ADVENTURE, null))); } catch (ReflectiveOperationException x) { return; }
        for (Player t : vivants) envoyer(t, p);
    }

    void retirer() {
        for (Mort m : morts) for (UUID u : m.vus) {
            Player t = Bukkit.getPlayer(u);
            if (t == null) continue;
            envoyer(t, new PacketPlayOutEntityDestroy(m.id));
        }
        for (Mort m : morts) if (m.pose) m.ou.getBlock().setTypeIdAndData(0, (byte) 0, false);
        morts.clear();
    }

    private static void envoyer(Player j, Packet<?> p) { ((CraftPlayer) j).getHandle().playerConnection.sendPacket(p); }
}
