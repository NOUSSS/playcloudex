package com.cloudex.pvp;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Random;

// Les sols du Pixel Party : un carré de laines de couleur, tiré au sort à chaque manche. Rien du serveur ici : on peut
// en tirer des milliers à part, pour régler le rythme (outils d'essai).
final class Motifs {
    static final int VIDE = -1;

    // Une seule couleur par famille dans un même sol : on n'y confond jamais cyan et bleu, ni noir et gris.
    private static final int[][] FAMILLES = { { 0 }, { 1 }, { 4 }, { 14 }, { 12 }, { 6 }, { 10 }, { 11, 3, 9 }, { 5, 13 }, { 15, 7 } };
    static final double PART = .035;    // une couleur plus rare que ça n'est pas annoncée

    // ---------- images : . laisse voir le motif du dessous ----------

    private static final String[][] IMAGES = {
        { "................", "....nnnnnnnn....", "...nbbbbbbbbn...", "..nbbbbbbbbbbn..", "..nbbbbbbbbbbn..", "..nbnnnbbnnnbn..", "..nbnnnbbnnnbn..", "..nbnnbnnbnnbn..",
          "...nbbbnnbbbn...", "....nbbbbbbn....", ".nn.nbnbbnbn.nn.", "nbbnnnnnnnnnnbbn", ".nnbbnbbbbnbbnn.", "...nnbbnnbbnn...", ".nnbbnn..nnbbnn.", ".nbnn......nnbn." },
        { "......nnnn......", ".....njjjjn.....", ".....njnnjn.....", ".....njjjjn.....", "......njjn......", "...nnnnjjnnnn...", "...njjjjjjjjn...", "...nnnnjjnnnn...",
          "......njjn......", ".nn...njjn...nn.", "njjn..njjn..njjn", "njjjn.njjn.njjjn", ".njjn.njjn.njjn.", ".njjjnnjjnnjjjn.", "..nnjjjjjjjjnn..", "....nnnnnnnn...." },
        { "................", ".rr..........rr.", "rrrr........rrrr", "rr.r........r.rr", "rr............rr", ".rr..n....n..rr.", "..rr.n....n.rr..", "...rrrrrrrrrr...",
          ".rrrrrrrrrrrrrr.", "r.rrrbbrrbbrrr.r", "..rrrbnrrnbrrr..", ".rrrrrrrrrrrrrr.", "r..rrrnnnnrrr..r", "..r.rrrrrrrr.r..", ".r..r..rr..r..r.", "................" },
        { ".......n........", ".......nbb......", "..bbbb.nbbbb....", "..bbbbbnbbbbb...", "..brrbbnbbrrbb..", "..brrbbnbbrrbb..", "..bbbbbnbbbbbb..", "..bbbbbnbbbbbb..",
          "...bbb.nbbbbb...", ".......n........", "mmm....n.....mmm", "mjmmmmmmmmmmmmjm", ".mmmmmmmmmmmmmm.", "..mjmmjmmjmmjm..", "...mmmmmmmmmm...", "................" },
        { "................", "..nnnnnnnnnnnn..", ".nmmmmmmmmmmmmn.", "nmmmmmmmmmmmmmmn", "nmjjjjjjjjjjjjmn", "nmmmmmmmmmmmmmmn", "nmmmmmjjjjmmmmmn", "nnnnnnjnnjnnnnnn",
          "nmmmmmjnnjmmmmmn", "nmmmmmjjjjmmmmmn", "nmmmmmmmmmmmmmmn", "nmjjjjjjjjjjjjmn", "nmmmmmmmmmmmmmmn", "nmmmmmmmmmmmmmmn", "nnnnnnnnnnnnnnnn", "................" },
        { "................", "......oo........", ".....oooo....o..", "...ooooooo..oo..", "..oobbooooooooo.", ".oonnbooooobooo.", ".oonnboobooboo..", "oooobboobooboo..",
          "ooooooooboobooo.", ".nnooooobooboo..", "..oooooobooboo..", "...oooooooo.oo..", ".....oooo....oo.", "......oo........", "................", "................" } };

    private static final String[] FIN = {
        "jjjj.jjjj.j...j.jjjj", "j....j..j.jj.jj.j...", "j.jj.jjjj.j.j.j.jjj.", "o..o.o..o.o...o.o...", "oooo.o..o.o...o.oooo", "....................",
        "jjjj.j...j.jjjj.jjj.", "j..j.j...j.j....j..j", "j..j.j...j.jjj..jjj.", "o..o..o.o..o....o..o", "oooo...o...oooo.o..o" };

    // Le nuage de Cloudex et ses trois lettres.
    private static final String[] ENTREE = {
        "........bbbbb.......", ".....bbbbbbbbbb.....", "...bbbbbbbbbbbbbbb..", "..bbbbbbbbbbbbbbbbb.", ".bbbbbbbbbbbbbbbbbbb", ".bbbbbbbbbbbbbbbbbbb", "..ccccccccccccccccc.", "....................",
        "..jjjj..j..j..jjjj..", "..j..j..j..j..j..j..", "..jjjj..j..j..jjjj..", "..o.....o..o..o.....", "..o......oo...o....." };

    private static int teinte(char c) { return switch (c) { case 'n' -> 15; case 'b' -> 0; case 'j' -> 4; case 'r' -> 14; case 'm' -> 12; case 'o' -> 1; case 'c' -> 3; default -> VIDE; }; }

    private static void coller(int[][] s, String[] image, int k, int dx, int dz) {
        int n = s.length;
        for (int l = 0; l < image.length; l++) for (int x = 0; x < image[l].length(); x++) {
            int t = teinte(image[l].charAt(x));
            if (t == VIDE) continue;
            for (int a = 0; a < k; a++) for (int b = 0; b < k; b++) { int i = dx + x * k + a, j = dz + l * k + b; if (i >= 0 && j >= 0 && i < n && j < n) s[i][j] = t; }
        }
    }

    // ---------- le premier et le dernier sol ----------

    static int[][] entree(int n) {
        int[][] s = new int[n][n];
        for (int x = 0; x < n; x++) for (int z = 0; z < n; z++) { int b = bord(n, x, z); s[x][z] = b == 0 ? 15 : b == 1 ? (x + z) / 2 % 2 == 0 ? 4 : 15 : b == 2 ? 15 : (z + (int) Math.round(Math.sin(x * .5))) * 3 / n % 2 == 0 ? 11 : 10; }
        int e = n >= 46 ? 2 : 1;
        coller(s, ENTREE, e, (n - 20 * e) / 2, (n - 13 * e) / 2);
        return s;
    }

    static int[][] fin(int n) {
        int[][] s = new int[n][n];
        for (int x = 0; x < n; x++) for (int z = 0; z < n; z++) { int b = bord(n, x, z); s[x][z] = b == 0 || b == 3 ? 15 : b < 3 ? (x + z) % 2 == 0 ? 0 : 15 : 12; }
        int e = n >= 46 ? 2 : 1;
        for (int x = n / 2 - 10 * e - 1; x <= n / 2 + 10 * e; x++) for (int z = (n - 11 * e) / 2 - 2; z < (n + 11 * e) / 2 + 2; z++) s[x][z] = 15;
        coller(s, FIN, e, (n - 20 * e) / 2, (n - 11 * e) / 2);
        return s;
    }

    private static int bord(int n, int x, int z) { return Math.min(Math.min(x, z), Math.min(n - 1 - x, n - 1 - z)); }

    // ---------- les autres ----------

    private interface Trace { int en(double x, double z); }    // le numéro de la forme en ce point, autour du centre

    final Random r;
    private int dernier = -1;

    Motifs(Random r) { this.r = r; }

    // Un sol de n blocs de côté. grain : la taille d'une tache, en blocs ; plus elle est grande, plus on court.
    int[][] tirer(int n, double grain) {
        for (;;) {
            int f; do f = r.nextInt(grain >= 3 ? 14 : 12); while (f == dernier);
            int[][] s = dessiner(f, n, grain);
            if (couleurs(s).size() < 4) continue;
            dernier = f;
            return s;
        }
    }

    // Les couleurs qu'on peut annoncer.
    static List<Integer> couleurs(int[][] s) {
        int[] c = new int[16];
        for (int[] l : s) for (int t : l) if (t != VIDE) c[t]++;
        List<Integer> l = new ArrayList<>();
        for (int t = 0; t < 16; t++) if (c[t] >= s.length * s.length * PART) l.add(t);
        return l;
    }

    // k couleurs au hasard, d'autant de familles.
    private int[] palette(int k) {
        List<int[]> l = new ArrayList<>(Arrays.asList(FAMILLES));
        Collections.shuffle(l, r);
        int[] p = new int[k];
        for (int i = 0; i < k; i++) p[i] = l.get(i)[r.nextInt(l.get(i).length)];
        return p;
    }

    private int[][] dessiner(int f, int n, double grain) {
        double g = Math.max(1.5, grain * (.85 + r.nextDouble() * .3)), dx = r.nextDouble() * 50, dz = r.nextDouble() * 50, sens = r.nextBoolean() ? 1 : -1;
        int gi = Math.max(2, (int) Math.round(g)), k = 6 + r.nextInt(4);
        boolean couche = r.nextBoolean();
        long h = r.nextLong();
        Trace t = switch (f) {
            case 0 -> (x, z) -> cellule(h, x + 100, z + 100, gi, gi);                                                             // carreaux
            case 1 -> (x, z) -> (int) Math.floor((x + 100) / Math.max(2, gi * .6));                                              // rayures
            case 2 -> (x, z) -> (int) Math.floor((x + sens * z + 200) / Math.max(2, gi * .8));                                 // en biais
            case 3 -> (x, z) -> (int) (Math.max(Math.abs(x), Math.abs(z)) / Math.max(1.5, gi * .55));                           // cadres
            case 4 -> (x, z) -> (int) (Math.hypot(x, z) / Math.max(1.5, gi * .55));                                            // ronds
            case 5 -> (x, z) -> cellule(h, x + 100 + (int) Math.floor((z + 100) / gi) * gi * .75, z + 100, gi * 1.5, gi);           // briques
            case 6 -> (x, z) -> (int) Math.floor((x + 100 + Math.sin(z / g * 1.1 + dx) * g * .5) / Math.max(2, g * .65));       // vagues
            case 7 -> (x, z) -> tesselle(h, x + dx, z + dz, g * 1.15);                                                               // vitrail
            case 8 -> (x, z) -> cellule(h, (x + z + 200) * .7, (x - z + 200) * .7, g, g);                                        // losanges
            case 9 -> (x, z) -> hasard(h, (int) Math.floor((Math.atan2(z, x) / Math.PI / 2 + .5) * 12), (int) (Math.hypot(x, z) / (g * 1.3)));                  // roue
            case 10 -> (x, z) -> { boolean trame = Math.floorMod((int) x + 100, gi + 1) == 0 || Math.floorMod((int) z + 100, gi + 1) == 0; return trame ? cellule(h ^ 7, x + 100, z + 100, (gi + 1) * 2, (gi + 1) * 2) : cellule(h, x + 100, z + 100, gi + 1, gi + 1); };   // grillage
            case 11 -> (x, z) -> (int) Math.floor((Math.atan2(z, x) / Math.PI / 2 + .5) * k + sens * Math.hypot(x, z) / (g * 2.2) + 50);   // spirale
            default -> (x, z) -> cellule(h, x + 100, z + 100, gi, gi);                                                            // image, sur des carreaux
        };
        boolean suite = f >= 1 && f <= 4 || f == 6 || f == 11;    // formes à la file : la palette dans l'ordre, sinon deux voisines se confondent
        int[] p = palette(k);
        int[][] s = new int[n][n];
        for (int x = 0; x < n; x++) for (int z = 0; z < n; z++) { double a = x - (n - 1) / 2.0, b = z - (n - 1) / 2.0; int v = couche ? t.en(b, a) : t.en(a, b); s[x][z] = p[Math.floorMod(suite && f != 11 ? melange(v, k) : v, k)]; }
        if (f >= 12) coller(s, IMAGES[r.nextInt(IMAGES.length)], 2, (n - 32) / 2, (n - 32) / 2);
        return s;
    }

    // Dans une suite, pas deux fois le même cycle : le second passe par un autre ordre.
    private static int melange(int v, int k) { int tour = Math.floorDiv(v, k), i = Math.floorMod(v, k); return i + (tour % 2 == 0 ? 0 : 2); }

    private static int cellule(long h, double x, double z, double a, double b) { return hasard(h, (int) Math.floor(x / a), (int) Math.floor(z / b)); }

    private static int hasard(long h, int x, int z) { return (int) (Chantier.alea(h, x, z) * 5040); }

    // Le point le plus proche parmi un par case : des éclats irréguliers.
    private static int tesselle(long h, double x, double z, double g) {
        int cx = (int) Math.floor(x / g), cz = (int) Math.floor(z / g), v = 0; double m = 1e9;
        for (int a = cx - 1; a <= cx + 1; a++) for (int b = cz - 1; b <= cz + 1; b++) {
            double d = Math.hypot((a + Chantier.alea(h, a, b)) * g - x, (b + Chantier.alea(h ^ 99, a, b)) * g - z);
            if (d < m) { m = d; v = hasard(h ^ 5, a, b); }
        }
        return v;
    }
}
