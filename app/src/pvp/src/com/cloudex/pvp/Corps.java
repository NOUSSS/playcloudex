package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.Blocks;
import net.minecraft.server.v1_8_R3.DataWatcher;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.Packet;
import net.minecraft.server.v1_8_R3.PacketPlayOutBed;
import net.minecraft.server.v1_8_R3.PacketPlayOutBlockChange;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityDestroy;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityTeleport;
import net.minecraft.server.v1_8_R3.PacketPlayOutNamedEntitySpawn;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;

// Les corps qui restent par terre, jusqu'à la fin de la partie : des copies des joueurs, qui n'existent que chez
// les autres. En 1.8, on n'est couché que dans un lit : chaque corps a le sien, faux, tout en bas du monde.
final class Corps {
    private static final class Mort { int id; UUID joueur; BlockPosition lit; List<Packet<?>> paquets = new ArrayList<>(); final Set<UUID> vus = new HashSet<>(); }

    final List<Mort> morts = new ArrayList<>();

    void poser(Player j, List<Player> temoins) {
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        Location l = j.getLocation();
        // Au sol, même tué en plein saut.
        double y = l.getY();
        while (y > 1 && !Manoir.plein(l.getWorld().getBlockAt(l.getBlockX(), (int) Math.ceil(y) - 1, l.getBlockZ()).getTypeId())) y = Math.ceil(y) - 1;
        Mort m = new Mort();
        m.id = Cadavre.numero++; m.joueur = j.getUniqueId(); m.lit = new BlockPosition(l.getBlockX(), 1, l.getBlockZ());
        try {
            var p = new PacketPlayOutNamedEntitySpawn(e);
            Cadavre.champ(p, "a").setInt(p, m.id);
            // Seulement l'apparence : ni la course, ni l'invisibilité du spectateur qu'il devient.
            DataWatcher w = new DataWatcher(null);
            w.a(0, (byte) 0); w.a(6, 20f); w.a(10, e.getDataWatcher().getByte(10));
            Cadavre.champ(p, "i").set(p, w);
            var lit = new PacketPlayOutBlockChange(e.world, m.lit);
            lit.block = Blocks.BED.fromLegacyData(Math.floorMod(Math.round(l.getYaw() / 90), 4));
            var dort = new PacketPlayOutBed();
            Cadavre.champ(dort, "a").setInt(dort, m.id);
            Cadavre.champ(dort, "b").set(dort, m.lit);
            m.paquets = List.of(p, lit, dort, new PacketPlayOutEntityTeleport(m.id, (int) Math.floor(l.getX() * 32), (int) Math.floor(y * 32), (int) Math.floor(l.getZ() * 32), (byte) 0, (byte) 0, true));
        } catch (ReflectiveOperationException x) { return; }
        morts.add(m);
        tic(temoins);
    }

    // Ceux qui arrivent après (spectateurs) les voient aussi.
    void tic(List<Player> presents) { for (Mort m : morts) for (Player t : presents) if (m.vus.add(t.getUniqueId())) for (Packet<?> p : m.paquets) envoyer(t, p); }

    void retirer() {
        for (Mort m : morts) for (UUID u : m.vus) {
            Player t = Bukkit.getPlayer(u);
            if (t == null) continue;
            envoyer(t, new PacketPlayOutEntityDestroy(m.id));
            envoyer(t, new PacketPlayOutBlockChange(((CraftPlayer) t).getHandle().world, m.lit));
        }
        morts.clear();
    }

    private static void envoyer(Player j, Packet<?> p) { ((CraftPlayer) j).getHandle().playerConnection.sendPacket(p); }
}
