package com.cloudex.pvp;

import java.util.HashMap;
import java.util.Map;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.DataWatcher;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.EntityTracker;
import net.minecraft.server.v1_8_R3.EntityTrackerEntry;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityDestroy;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityHeadRotation;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityTeleport;
import net.minecraft.server.v1_8_R3.PacketPlayOutNamedEntitySpawn;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.Player;

// Ceux qui sont arrivés volent en spectateurs. Le serveur ne montre jamais un spectateur à qui joue encore : on leur en
// envoie une copie. Leur jeu sait par la liste des joueurs que c'est un spectateur, et n'en dessine que la tête,
// à demi transparente, si les deux sont de la même équipe (Affichage.couleur).
final class Fantomes {
    static final double LOIN = 48;

    private static final class Copie {
        final int id = Cadavre.numero++;
        double x, y, z; float yaw, pitch;
    }

    private final Map<UUID, Map<UUID, Copie>> vus = new HashMap<>();   // coureur -> fantôme -> sa copie

    static EntityPlayer nms(Player j) { return ((CraftPlayer) j).getHandle(); }

    private static EntityTrackerEntry suivi(EntityPlayer e) { EntityTracker t = e.u().getTracker(); return t.trackedEntities.get(e.getId()); }

    // Il vient de passer spectateur : les coureurs oublient son vrai corps, les autres fantômes et lui se voient tout de suite.
    void devenir(Player j, Iterable<Player> autres) {
        cacher(j);
        EntityPlayer e = nms(j);
        for (Player o : autres) {
            if (o == j) continue;
            EntityPlayer x = nms(o);
            EntityTrackerEntry a = suivi(e), b = suivi(x);
            if (a != null) { if (x.isSpectator()) a.updatePlayer(x); else a.clear(x); }
            if (b != null && x.isSpectator()) b.updatePlayer(e);
        }
    }

    void suivre(Player coureur, Player fantome) {
        Map<UUID, Copie> l = vus.computeIfAbsent(coureur.getUniqueId(), k -> new HashMap<>());
        Copie q = l.get(fantome.getUniqueId());
        EntityPlayer v = nms(coureur), e = nms(fantome);
        // Trop loin, ou dans les yeux de quelqu'un (clic d'un spectateur) : sa tête y boucherait la vue.
        if (fantome.getSpectatorTarget() != null || e.world != v.world || Math.abs(e.locX - v.locX) > LOIN || Math.abs(e.locY - v.locY) > LOIN || Math.abs(e.locZ - v.locZ) > LOIN) { if (q != null) oublier(coureur, fantome.getUniqueId()); return; }
        try {
            if (q == null) {
                l.put(fantome.getUniqueId(), q = new Copie());
                var p = new PacketPlayOutNamedEntitySpawn(e);
                Cadavre.champ(p, "a").setInt(p, q.id);
                DataWatcher w = new DataWatcher(null);
                for (var o : e.getDataWatcher().c()) w.a(o.a(), o.a() == 0 ? (Object) (byte) 0x20 : o.b());   // 0x20 : invisible, et rien d'autre
                Cadavre.champ(p, "i").set(p, w);
                v.playerConnection.sendPacket(p);
            } else if (q.x == e.locX && q.y == e.locY && q.z == e.locZ && q.yaw == e.yaw && q.pitch == e.pitch) return;
            q.x = e.locX; q.y = e.locY; q.z = e.locZ; q.yaw = e.yaw; q.pitch = e.pitch;
            byte yaw = (byte) (int) (e.yaw * 256 / 360), pitch = (byte) (int) (e.pitch * 256 / 360);
            v.playerConnection.sendPacket(new PacketPlayOutEntityTeleport(q.id, (int) Math.floor(e.locX * 32), (int) Math.floor(e.locY * 32), (int) Math.floor(e.locZ * 32), yaw, pitch, false));
            var t = new PacketPlayOutEntityHeadRotation(e, yaw);
            Cadavre.champ(t, "a").setInt(t, q.id);
            v.playerConnection.sendPacket(t);
        } catch (ReflectiveOperationException x) { throw new IllegalStateException(x); }
    }

    private void oublier(Player coureur, UUID fantome) {
        Map<UUID, Copie> l = vus.get(coureur.getUniqueId());
        Copie q = l == null ? null : l.remove(fantome);
        if (q != null) nms(coureur).playerConnection.sendPacket(new PacketPlayOutEntityDestroy(q.id));
    }

    // Ce fantôme s'en va : plus personne n'en voit la copie.
    void partir(UUID fantome) { for (UUID u : vus.keySet()) { Player j = org.bukkit.Bukkit.getPlayer(u); if (j != null) oublier(j, fantome); } }

    // Ce joueur ne voit plus aucune copie.
    void cacher(Player j) { Map<UUID, Copie> l = vus.get(j.getUniqueId()); if (l != null) for (UUID u : new java.util.ArrayList<>(l.keySet())) oublier(j, u); vus.remove(j.getUniqueId()); }

    void fermer() { for (UUID u : new java.util.ArrayList<>(vus.keySet())) { Player j = org.bukkit.Bukkit.getPlayer(u); if (j != null) cacher(j); } vus.clear(); }
}
