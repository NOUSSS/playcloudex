package com.cloudex.pvp;

import java.util.Collection;
import net.minecraft.server.v1_8_R3.Block;
import net.minecraft.server.v1_8_R3.Chunk;
import net.minecraft.server.v1_8_R3.ChunkSection;
import net.minecraft.server.v1_8_R3.NibbleArray;

// La lumière d'un terrain d'un seul coup. Chunk.initLighting ne fait que descendre du ciel tout droit : tout
// ce qui est à l'ombre sort noir.
final class Lumiere {
    static final byte[] OPACITE = new byte[4096], ECLAT = new byte[4096];
    static { for (int i = 0; i < 4096; i++) { Block b = Block.getById(i); if (b != null) { OPACITE[i] = (byte) Math.min(15, b.p()); ECLAT[i] = (byte) b.r(); } } }

    final int x0, z0, y0, lx, lz, ly;
    final byte[] opacite, lumiere;
    final int[][] files = new int[16][1024];
    final int[] tailles = new int[16];

    static void eclairer(Collection<Chunk> l) {
        int ax = Integer.MAX_VALUE, az = ax, bx = Integer.MIN_VALUE, bz = bx, bas = 16, haut = -1;
        for (Chunk c : l) {
            ax = Math.min(ax, c.locX); bx = Math.max(bx, c.locX); az = Math.min(az, c.locZ); bz = Math.max(bz, c.locZ);
            ChunkSection[] s = c.getSections();
            for (int i = 0; i < 16; i++) if (s[i] != null) { bas = Math.min(bas, i); haut = Math.max(haut, i); }
        }
        if (haut < 0) return;
        for (Chunk c : l) c.initLighting();
        new Lumiere(ax, az, Math.max(0, bas - 1), bx - ax + 1, bz - az + 1, Math.min(15, haut + 1) - Math.max(0, bas - 1) + 1).faire(l);
    }

    private Lumiere(int cx, int cz, int cy, int nx, int nz, int ny) {
        x0 = cx; z0 = cz; y0 = cy; lx = nx * 16; lz = nz * 16; ly = ny * 16;
        opacite = new byte[lx * lz * ly]; lumiere = new byte[lx * lz * ly];
    }

    private void faire(Collection<Chunk> l) {
        java.util.Arrays.fill(opacite, (byte) 15);   // hors du terrain : rien ne passe
        for (Chunk c : l) parcourir(c, (s, k, i) -> opacite[i] = s == null ? 0 : OPACITE[s.getIdArray()[k] >> 4]);
        // Le ciel : droit vers le bas à 15 jusqu'au premier bloc qui l'arrête, puis de proche en proche.
        for (Chunk c : l) for (int x = 0; x < 16; x++) for (int z = 0; z < 16; z++) {
            int n = 15;
            for (int y = ly - 1; y >= 0 && n > 0; y--) {
                int i = (y * lz + (c.locZ - z0) * 16 + z) * lx + (c.locX - x0) * 16 + x;
                int o = opacite[i];
                n = Math.max(0, n - (o == 0 && n != 15 ? 1 : o));
                lumiere[i] = (byte) n;
            }
        }
        // Le ciel est déjà descendu dans chaque colonne : seule une case bien plus claire que sa voisine de côté a de quoi répandre.
        for (int i = 0; i < lumiere.length; i++) { int n = lumiere[i] - 1; if (n > 0 && (sombre(i - 1, n) || sombre(i + 1, n) || sombre(i - lx, n) || sombre(i + lx, n))) ajouter(i, n + 1); }
        repandre();
        for (Chunk c : l) for (ChunkSection s : c.getSections()) if (s != null) ecrire(c, s, s.getSkyLightArray());
        // Les lampes.
        java.util.Arrays.fill(lumiere, (byte) 0);
        for (Chunk c : l) parcourir(c, (s, k, i) -> { int e = s == null ? 0 : ECLAT[s.getIdArray()[k] >> 4]; if (e > 0) { lumiere[i] = (byte) e; ajouter(i, e); } });
        repandre();
        for (Chunk c : l) for (ChunkSection s : c.getSections()) if (s != null) ecrire(c, s, s.getEmittedLightArray());
    }

    private boolean sombre(int i, int n) { return i >= 0 && i < lumiere.length && lumiere[i] < n; }

    private interface Case { void voir(ChunkSection s, int k, int i); }

    private void parcourir(Chunk c, Case f) {
        ChunkSection[] t = c.getSections();
        for (int y = 0; y < ly; y++) for (int k = 0; k < 256; k++)
            f.voir(t[y0 + (y >> 4)], (y & 15) << 8 | k, (y * lz + (c.locZ - z0) * 16 + (k >> 4)) * lx + (c.locX - x0) * 16 + (k & 15));
    }

    private void ecrire(Chunk c, ChunkSection s, NibbleArray n) {
        int y = s.getYPosition() - y0 * 16;
        for (int k = 0; k < 4096; k++) n.a(k & 15, k >> 8, k >> 4 & 15, lumiere[((y + (k >> 8)) * lz + (c.locZ - z0) * 16 + (k >> 4 & 15)) * lx + (c.locX - x0) * 16 + (k & 15)]);
    }

    private void ajouter(int i, int n) {
        if (tailles[n] == files[n].length) files[n] = java.util.Arrays.copyOf(files[n], tailles[n] * 2);
        files[n][tailles[n]++] = i;
    }

    // Du plus clair au plus sombre : chaque case n'est réglée qu'une fois.
    private void repandre() {
        for (int n = 15; n > 1; n--) {
            for (int q = 0; q < tailles[n]; q++) {
                int i = files[n][q];
                if (lumiere[i] != n) continue;
                int x = i % lx, r = i / lx, z = r % lz, y = r / lz;
                if (x > 0) vers(i - 1, n); if (x < lx - 1) vers(i + 1, n);
                if (z > 0) vers(i - lx, n); if (z < lz - 1) vers(i + lx, n);
                if (y > 0) vers(i - lx * lz, n); if (y < ly - 1) vers(i + lx * lz, n);
            }
            tailles[n] = 0;
        }
        tailles[1] = 0;
    }

    private void vers(int i, int n) {
        int m = n - Math.max(1, opacite[i]);
        if (m > lumiere[i]) { lumiere[i] = (byte) m; ajouter(i, m); }
    }
}
