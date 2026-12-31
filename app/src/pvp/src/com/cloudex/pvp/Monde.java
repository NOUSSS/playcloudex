package com.cloudex.pvp;

import java.util.HashMap;
import java.util.Map;
import java.util.Random;
import net.minecraft.server.v1_8_R3.Block;
import net.minecraft.server.v1_8_R3.BlockPosition;
import net.minecraft.server.v1_8_R3.Chunk;
import net.minecraft.server.v1_8_R3.ChunkSection;
import net.minecraft.server.v1_8_R3.IBlockData;
import net.minecraft.server.v1_8_R3.WorldServer;
import org.bukkit.Bukkit;
import org.bukkit.World;
import org.bukkit.craftbukkit.v1_8_R3.CraftWorld;
import org.bukkit.generator.ChunkGenerator;

final class Monde {
    static final class Vide extends ChunkGenerator {
        @Override public byte[][] generateBlockSections(World w, Random r, int x, int z, BiomeGrid b) {
            for (int i = 0; i < 16; i++) for (int j = 0; j < 16; j++) b.setBiome(i, j, org.bukkit.block.Biome.PLAINS);
            return new byte[16][];
        }
        @Override public boolean canSpawn(World w, int x, int z) { return true; }
    }

    // Pas World.getChunkAt : il rend un tronçon vide, sans rien dire, quand il n'est pas chargé.
    static WorldServer nms(World w) { return ((CraftWorld) w).getHandle(); }

    static long cle(int cx, int cz) { return ((long) cx << 32) ^ (cz & 0xffffffffL); }

    // Calculer le biome de chaque tronçon est le plus long de sa création en 1.8.
    static void plaines(World w) throws ReflectiveOperationException {
        var f = net.minecraft.server.v1_8_R3.WorldProvider.class.getDeclaredField("c");
        f.setAccessible(true);
        f.set(nms(w).worldProvider, new net.minecraft.server.v1_8_R3.WorldChunkManagerHell(net.minecraft.server.v1_8_R3.BiomeBase.PLAINS, .5f));
    }

    // finir() est dû : il refait la lumière des tronçons touchés.
    static final class Pinceau {
        final WorldServer w;
        final Map<Long, Chunk> touches = new HashMap<>();
        Chunk dernier;
        int dx = Integer.MIN_VALUE, dz;
        final Map<BlockPosition, Integer> pots = new HashMap<>();
        final Map<Long, Chunk> pris;    // hors du fil du jeu, les seuls tronçons permis
        volatile boolean arret;         // un autre fil refait ce lieu, ou le serveur s'arrête

        Pinceau(World w) { this(w, new HashMap<>()); }

        Pinceau(World w, Map<Long, Chunk> pris) { this.w = nms(w); this.pris = pris; }

        Chunk troncon(int cx, int cz) {
            if (dernier != null && cx == dx && cz == dz) return dernier;
            dx = cx; dz = cz;
            return dernier = touches.computeIfAbsent(cle(cx, cz), k -> {
                Chunk c = pris.get(k);
                if (c != null) return c;
                if (!Bukkit.isPrimaryThread()) throw new IllegalStateException("bloc hors du terrain, vers " + (cx << 4) + " " + (cz << 4));
                return w.chunkProviderServer.getChunkAt(cx, cz);
            });
        }

        void poser(int x, int y, int z, int id, int data) {
            if (y < 0 || y > 255) return;
            if (arret) throw new IllegalStateException("construction arrêtée");
            Chunk c = troncon(x >> 4, z >> 4);
            ChunkSection[] s = c.getSections();
            ChunkSection t = s[y >> 4];
            if (t == null) { if (id == 0) return; t = s[y >> 4] = new ChunkSection(y >> 4 << 4, true); }
            Block b = Block.getById(id);
            t.setType(x & 15, y & 15, z & 15, b.fromLegacyData(data));
            if (id == 140) pots.put(new BlockPosition(x, y, z), data);
        }

        int id(int x, int y, int z) {
            if (y < 0 || y > 255) return 0;
            ChunkSection t = troncon(x >> 4, z >> 4).getSections()[y >> 4];
            return t == null ? 0 : Block.getId(t.b(x & 15, y & 15, z & 15));
        }

        // La fleur d'un pot n'est pas dans le bloc : posée à part, dans le fil du jeu.
        void fleurir() { pots.forEach((p, d) -> { if (Block.getId(w.getType(p).getBlock()) == 140) w.setTileEntity(p, ((net.minecraft.server.v1_8_R3.BlockFlowerPot) net.minecraft.server.v1_8_R3.Blocks.FLOWER_POT).a(w, d)); }); }

        void finir() { Lumiere.eclairer(touches.values()); }
    }

    static final class Copie {
        final Map<Long, char[][]> troncons = new HashMap<>();

        Copie(Map<Long, Chunk> pris, int x0, int z0, int x1, int z1) {
            for (int cx = x0 >> 4; cx <= x1 >> 4; cx++) for (int cz = z0 >> 4; cz <= z1 >> 4; cz++) {
                ChunkSection[] s = pris.get(cle(cx, cz)).getSections();
                char[][] t = new char[16][];
                for (int i = 0; i < 16; i++) if (s[i] != null) t[i] = s[i].getIdArray().clone();
                troncons.put(cle(cx, cz), t);
            }
        }

        void remettre(World monde) {
            WorldServer w = nms(monde);
            for (var e : troncons.entrySet()) {
                int cx = (int) (e.getKey() >> 32), cz = (int) (long) e.getKey();
                ChunkSection[] s = w.chunkProviderServer.getChunkAt(cx, cz).getSections();
                for (int i = 0; i < 16; i++) {
                    char[] avant = e.getValue()[i];
                    if (s[i] == null && avant == null) continue;
                    char[] ici = s[i] == null ? null : s[i].getIdArray();
                    if (avant != null && ici != null && java.util.Arrays.equals(avant, ici)) continue;
                    // De haut en bas : un bloc posé contre un autre (échelle, torche) part avant son appui.
                    for (int k = 4095; k >= 0; k--) {
                        char a = avant == null ? 0 : avant[k], b = ici == null ? 0 : ici[k];
                        if (a == b) continue;
                        IBlockData d = Block.d.a(a);
                        w.setTypeAndData(new BlockPosition((cx << 4) + (k & 15), (i << 4) + (k >> 8), (cz << 4) + (k >> 4 & 15)),
                            d == null ? net.minecraft.server.v1_8_R3.Blocks.AIR.getBlockData() : d, 2);
                    }
                }
            }
        }
    }
}
