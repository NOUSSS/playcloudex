package com.cloudex.pvp;

import java.util.ArrayDeque;
import java.util.Collection;
import java.util.Deque;
import java.util.HashSet;
import java.util.Set;
import java.util.UUID;
import net.minecraft.server.v1_8_R3.AxisAlignedBB;
import net.minecraft.server.v1_8_R3.Block;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.ChunkSection;
import net.minecraft.server.v1_8_R3.EntityArmorStand;
import net.minecraft.server.v1_8_R3.EntityFallingBlock;
import net.minecraft.server.v1_8_R3.EntityPlayer;
import net.minecraft.server.v1_8_R3.IBlockData;
import net.minecraft.server.v1_8_R3.MathHelper;
import net.minecraft.server.v1_8_R3.PacketPlayOutAttachEntity;
import net.minecraft.server.v1_8_R3.PacketPlayOutBlockChange;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityDestroy;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityMetadata;
import net.minecraft.server.v1_8_R3.PacketPlayOutEntityTeleport;
import net.minecraft.server.v1_8_R3.PacketPlayOutPlayerInfo;
import net.minecraft.server.v1_8_R3.PacketPlayOutSpawnEntity;
import net.minecraft.server.v1_8_R3.WorldServer;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.craftbukkit.v1_8_R3.entity.CraftPlayer;
import org.bukkit.entity.ArmorStand;
import org.bukkit.entity.Player;
import org.bukkit.potion.PotionEffect;
import org.bukkit.potion.PotionEffectType;

// En mouvement : un bloc qui tombe, porté par un support d'armure invisible (seul, la gravité le ferait sauter sur le meuble
// d'à côté). Immobile : un vrai bloc que lui seul ne reçoit pas, sinon il serait poussé dehors.
final class Deguisement {
    static final int SOLIDE = 100;        // tics immobile
    static final int MONTRE = 6;          // tics immobile : en marche, son propre bloc traînerait derrière

    final Player j;
    final WorldServer w;
    IBlockData bloc;
    BlockPosition pose;
    private IBlockData avant;
    int immobile;
    boolean dit;
    boolean gene;
    private Location place;
    private final Deque<Location> traces = new ArrayDeque<>();
    private final EntityArmorStand support;
    private EntityFallingBlock corps;
    private final Set<UUID> voient = new HashSet<>(), masque = new HashSet<>();   // à qui le bloc mobile est montré ; à qui le joueur est caché

    Deguisement(Player j, IBlockData bloc) {
        this.j = j; this.bloc = bloc; w = Monde.nms(j.getWorld()); place = j.getLocation();
        support = new EntityArmorStand(w);
        support.setInvisible(true);
        ((ArmorStand) support.getBukkitEntity()).setMarker(true);
        corps = new EntityFallingBlock(w, 0, 0, 0, bloc);
        j.addPotionEffect(new PotionEffect(PotionEffectType.INVISIBILITY, Integer.MAX_VALUE, 0, true, false), true);
    }

    static void envoyer(Player v, net.minecraft.server.v1_8_R3.Packet<?> p) { ((CraftPlayer) v).getHandle().playerConnection.sendPacket(p); }

    void tic(Collection<Player> presents) {
        Location l = j.getLocation();
        boolean bouge = l.distanceSquared(place) > (pose == null ? 1e-6 : 4e-4);
        if (bouge) { immobile = 0; gene = false; lever(presents); place = l; } else immobile++;
        traces.addLast(l); if (traces.size() > 6) traces.removeFirst();
        if (pose == null && immobile >= SOLIDE) poser(presents);
        for (Player v : presents) {
            if (v != j && (masque.add(v.getUniqueId()) || v.canSee(j))) cacher(v);
            boolean veut = v == j ? immobile >= MONTRE : pose == null;
            if (veut && voient.add(v.getUniqueId())) apparaitre(v); else if (!veut && voient.remove(v.getUniqueId())) disparaitre(v);
        }
        if (bouge) placer();
        masque.removeIf(u -> { Player v = Bukkit.getPlayer(u); if (v != null && presents.contains(v)) return false; oublier(v, u); return true; });
    }

    // Caché, il quitterait aussi la liste des joueurs : on l'y remet.
    private void cacher(Player v) {
        EntityPlayer e = ((CraftPlayer) j).getHandle();
        v.hidePlayer(j);
        envoyer(v, new PacketPlayOutPlayerInfo(PacketPlayOutPlayerInfo.EnumPlayerInfoAction.ADD_PLAYER, e));
    }

    private void oublier(Player v, UUID u) {
        boolean vu = voient.remove(u);
        if (v == null) return;
        if (vu) disparaitre(v);
        v.showPlayer(j);
    }

    private Location ici() { return pose == null ? place : new Location(place.getWorld(), pose.getX() + .5, pose.getY(), pose.getZ() + .5); }

    private void apparaitre(Player v) {
        Location l = ici();
        support.setPosition(l.getX(), l.getY(), l.getZ());
        // Un bloc qui tombe efface en apparaissant la case de même bloc : montré au-dessus, son support le ramène au tic suivant.
        double y = l.getY();
        while (y < 255 && w.getType(new BlockPosition(l.getX(), y, l.getZ())).getBlock() == bloc.getBlock()) y++;
        corps.setPosition(l.getX(), y, l.getZ());
        envoyer(v, new PacketPlayOutSpawnEntity(support, 78));
        envoyer(v, new PacketPlayOutEntityMetadata(support.getId(), support.getDataWatcher(), true));
        envoyer(v, new PacketPlayOutSpawnEntity(corps, 70, Block.getCombinedId(bloc)));
        envoyer(v, new PacketPlayOutAttachEntity(0, corps, support));
    }

    private void disparaitre(Player v) { envoyer(v, new PacketPlayOutEntityDestroy(corps.getId(), support.getId())); }

    private void placer() {
        Location l = ici();
        PacketPlayOutEntityTeleport p = new PacketPlayOutEntityTeleport(support.getId(), MathHelper.floor(l.getX() * 32), MathHelper.floor(l.getY() * 32), MathHelper.floor(l.getZ() * 32), (byte) 0, (byte) 0, true);
        for (UUID u : voient) { Player v = Bukkit.getPlayer(u); if (v != null) envoyer(v, p); }
    }

    // Passer par le monde enverrait aussi le bloc au joueur qui est dedans.
    private void ecrire(BlockPosition p, IBlockData d) {
        ChunkSection[] s = w.getChunkAtWorldCoords(p).getSections();
        if (s[p.getY() >> 4] == null) s[p.getY() >> 4] = new ChunkSection(p.getY() >> 4 << 4, true);
        s[p.getY() >> 4].setType(p.getX() & 15, p.getY() & 15, p.getZ() & 15, d);
    }

    private void dire(Collection<Player> presents, BlockPosition p) { for (Player v : presents) if (v != j) envoyer(v, new PacketPlayOutBlockChange(w, p)); }

    private void poser(Collection<Player> presents) {
        BlockPosition p = new BlockPosition(MathHelper.floor(place.getX()), MathHelper.floor(place.getY() + .001), MathHelper.floor(place.getZ()));
        IBlockData ici = w.getType(p);
        int id = Block.getId(ici.getBlock());
        // Tapis, herbe et fleurs comptent comme une case vide.
        gene = id != 0 && id != 171 && id != 31 && id != 37 && id != 38 || place.getY() - p.getY() > .1 || w.getType(p.down()).getBlock() == net.minecraft.server.v1_8_R3.Blocks.AIR;
        if (gene) return;
        AxisAlignedBB boite = new AxisAlignedBB(p.getX(), p.getY(), p.getZ(), p.getX() + 1, p.getY() + 1, p.getZ() + 1);
        for (Player v : presents) if (v != j && v.getGameMode() != org.bukkit.GameMode.SPECTATOR && ((CraftPlayer) v).getHandle().getBoundingBox().b(boite)) return;
        avant = ici;
        pose = p;
        ecrire(p, bloc);
        dire(presents, p);
        if (voient.contains(j.getUniqueId())) { voient.remove(j.getUniqueId()); disparaitre(j); }
    }

    void lever(Collection<Player> presents) {
        if (pose == null) return;
        BlockPosition p = pose;
        ecrire(p, avant);
        pose = null;
        dire(presents, p);
        if (voient.remove(j.getUniqueId())) disparaitre(j);
    }

    void reveiller(Collection<Player> presents, int reste) { lever(presents); immobile = Math.min(immobile, SOLIDE - reste); }

    void changer(IBlockData b, Collection<Player> presents) {
        reveiller(presents, SOLIDE);
        bloc = b;
        for (UUID u : voient) { Player v = Bukkit.getPlayer(u); if (v != null) disparaitre(v); }
        voient.clear();
        corps = new EntityFallingBlock(w, 0, 0, 0, b);
    }

    // Là où il est, ou était il y a un instant : ce que les autres voient.
    boolean touche(net.minecraft.server.v1_8_R3.Vec3D a, net.minecraft.server.v1_8_R3.Vec3D b) {
        for (Location l : traces) if (coupe(l, a, b)) return true;
        return false;
    }

    private static boolean coupe(Location l, net.minecraft.server.v1_8_R3.Vec3D a, net.minecraft.server.v1_8_R3.Vec3D b) {
        AxisAlignedBB t = new AxisAlignedBB(l.getX() - .6, l.getY() - .1, l.getZ() - .6, l.getX() + .6, l.getY() + 1.1, l.getZ() + .6);
        return a.a >= t.a && a.a <= t.d && a.b >= t.b && a.b <= t.e && a.c >= t.c && a.c <= t.f || t.a(a, b) != null;
    }

    void retirer(Collection<Player> presents) {
        lever(presents);
        for (UUID u : Set.copyOf(masque)) oublier(Bukkit.getPlayer(u), u);
        masque.clear();
        if (voient.remove(j.getUniqueId())) disparaitre(j);
        j.removePotionEffect(PotionEffectType.INVISIBILITY);
    }
}
