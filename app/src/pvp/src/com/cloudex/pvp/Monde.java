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
import org.bukkit.World;
import org.bukkit.craftbukkit.v1_8_R3.CraftWorld;
import org.bukkit.generator.ChunkGenerator;

// Le monde du serveur : du vide, où le plugin construit le lobby et les arènes. Les blocs s'écrivent
// droit dans les tronçons (sans physique ni lumière bloc par bloc) : une arène en une fraction de seconde.
final class Monde {
    static final class Vide extends ChunkGenerator {
        @Override public byte[][] generateBlockSections(World w, Random r, int x, int z, BiomeGrid b) {
            for (int i = 0; i < 16; i++) for (int j = 0; j < 16; j++) b.setBiome(i, j, org.bukkit.block.Biome.PLAINS);
            return new byte[16][];
        }
        @Override public boolean canSpawn(World w, int x, int z) { return true; }
    }

    // Toujours par chunkProviderServer.getChunkAt : World.getChunkAt rend un tronçon vide, sans rien dire,
    // quand il n'est pas chargé.
    static WorldServer nms(World w) { return ((CraftWorld) w).getHandle(); }

    // Écrit une série de blocs, puis la lumière de tous les tronçons touchés (finir).
    static final class Pinceau {
        final WorldServer w;
        final Map<Long, Chunk> touches = new HashMap<>();
        Chunk dernier;
        int dx = Integer.MIN_VALUE, dz;
        long poses;
        final Map<BlockPosition, Integer> pots = new HashMap<>();

        Pinceau(World w) { this.w = nms(w); }

        Chunk troncon(int cx, int cz) {
            if (dernier != null && cx == dx && cz == dz) return dernier;
            dx = cx; dz = cz;
            return dernier = touches.computeIfAbsent(((long) cx << 32) ^ (cz & 0xffffffffL), k -> w.chunkProviderServer.getChunkAt(cx, cz));
        }

        void poser(int x, int y, int z, int id, int data) {
            if (y < 0 || y > 255) return;
            Chunk c = troncon(x >> 4, z >> 4);
            ChunkSection[] s = c.getSections();
            ChunkSection t = s[y >> 4];
            if (t == null) { if (id == 0) return; t = s[y >> 4] = new ChunkSection(y >> 4 << 4, true); }
            Block b = Block.getById(id);
            t.setType(x & 15, y & 15, z & 15, b.fromLegacyData(data));
            poses++;
            if (id == 140) pots.put(new BlockPosition(x, y, z), data);
        }

        int id(int x, int y, int z) {
            if (y < 0 || y > 255) return 0;
            ChunkSection t = troncon(x >> 4, z >> 4).getSections()[y >> 4];
            return t == null ? 0 : Block.getId(t.b(x & 15, y & 15, z & 15));
        }

        // La fleur d'un pot (sa variante, d'avant la 1.8) n'est pas dans le bloc : elle se pose à part. Dans le fil du jeu.
        void fleurir() { pots.forEach((p, d) -> { if (Block.getId(w.getType(p).getBlock()) == 140) w.setTileEntity(p, ((net.minecraft.server.v1_8_R3.BlockFlowerPot) net.minecraft.server.v1_8_R3.Blocks.FLOWER_POT).a(w, d)); }); }

        void finir() { Lumiere.eclairer(touches.values()); }
    }

    // Copie d'une zone neuve, pour la remettre à l'identique après un combat, quoi qu'il s'y soit passé
    // (blocs posés, cassés, explosions, liquides).
    static final class Copie {
        final Map<Long, char[][]> troncons = new HashMap<>();
        final int x0, z0, x1, z1;

        Copie(World monde, int x0, int z0, int x1, int z1) {
            this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1;
            WorldServer w = nms(monde);
            for (int cx = x0 >> 4; cx <= x1 >> 4; cx++) for (int cz = z0 >> 4; cz <= z1 >> 4; cz++) {
                ChunkSection[] s = w.chunkProviderServer.getChunkAt(cx, cz).getSections();
                char[][] t = new char[16][];
                for (int i = 0; i < 16; i++) if (s[i] != null) t[i] = s[i].getIdArray().clone();
                troncons.put(((long) cx << 32) ^ (cz & 0xffffffffL), t);
            }
        }

        int remettre(World monde) {
            WorldServer w = nms(monde);
            int n = 0;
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
                        n++;
                    }
                }
            }
            return n;
        }
    }
}
