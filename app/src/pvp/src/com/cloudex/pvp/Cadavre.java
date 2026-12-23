package com.cloudex.pvp;

import java.lang.reflect.Field;
import java.util.List;
import net.minecraft.server.v1_8_R3.DataWatcher;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityDestroy;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityEquipment;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityStatus;
import net.minecraft.server.v1_8_R3.PacketPlayOutNamedEntitySpawn;
import net.minecraft.server.v1_8_R3.PlayerConnection;
import org.bukkit.Bukkit;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;

// Le corps d'un joueur tué : une copie qui n'existe que chez les autres joueurs et tombe sur place. Le vrai
// joueur, lui, devient spectateur tout de suite, sans l'écran de mort.
final class Cadavre {
    static int numero = 1_900_000_000;

    static Field champ(Object o, String nom) throws ReflectiveOperationException { Field f = o.getClass().getDeclaredField(nom); f.setAccessible(true); return f; }

    static void poser(Player j, List<Player> temoins) {
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        int id = numero++;
        try {
            var p = new PacketPlayOutNamedEntitySpawn(e);
            champ(p, "a").setInt(p, id);
            // Copie de l'apparence : le paquet part plus tard, quand le joueur est déjà un spectateur invisible.
            DataWatcher w = new DataWatcher(null);
            for (var o : e.getDataWatcher().c()) w.a(o.a(), o.b());
            champ(p, "i").set(p, w);
            var mort = new PacketPlayOutEntityStatus(e, (byte) 3);
            champ(mort, "a").setInt(mort, id);
            for (Player t : temoins) {
                if (t == j) continue;
                PlayerConnection c = ((CraftPlayer) t).getHandle().playerConnection;
                c.sendPacket(new PacketPlayOutEntityDestroy(e.getId()));
                c.sendPacket(p);
                for (int s = 1; s < 5; s++) c.sendPacket(new PacketPlayOutEntityEquipment(id, s, e.getEquipment(s)));
                c.sendPacket(mort);
            }
        } catch (ReflectiveOperationException x) { return; }
        Bukkit.getScheduler().runTaskLater(org.bukkit.plugin.java.JavaPlugin.getPlugin(Pvp.class), () -> {
            for (Player t : temoins) if (t.isOnline()) ((CraftPlayer) t).getHandle().playerConnection.sendPacket(new PacketPlayOutEntityDestroy(id));
        }, 25);
    }
}
