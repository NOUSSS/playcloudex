package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Chantier.SOL;
import static com.cloudex.pvp.Decors.*;

import com.cloudex.pvp.Chantier.B;
import org.bukkit.Material;

// Les pièces du port, posées par Lobby : maisons, étals, fontaine, grue, épave, rochers. Rien que des
// blocs, aucune entité : le lobby reste léger à afficher.
final class Port {
    static final B BARRIERE = de(Material.FENCE), BARRIERE_SAPIN = de(Material.SPRUCE_FENCE), MURET = de(Material.COBBLE_WALL), ANDESITE = de(Material.STONE, 6), DIORITE = de(Material.STONE, 4),
        TONNEAU = de(Material.LOG, 1), NOIR_BOIS = de(Material.LOG_2, 1), FEUILLES = de(Material.LEAVES, 4), OS = de(Material.QUARTZ_BLOCK), PRISME = de(Material.PRISMARINE, 1), SOMBRE = de(Material.PRISMARINE, 2);

    // ---------- blocs orientés ----------

    // Marche qui monte vers (dx, dz).
    static B marche(Material m, int dx, int dz, boolean envers) { return de(m, (dx > 0 ? 0 : dx < 0 ? 1 : dz > 0 ? 2 : 3) + (envers ? 4 : 0)); }

    // Trappe ouverte, plaquée contre le bloc situé vers (dx, dz).
    static B volet(int dx, int dz) { return de(Material.TRAP_DOOR, 4 | (dz > 0 ? 0 : dz < 0 ? 1 : dx > 0 ? 2 : 3)); }

    // Tronc couché le long de x ou de z.
    static B couche(B tronc, boolean x) { return new B(tronc.id(), tronc.data() | (x ? 4 : 8)); }

    static B torche(int dx, int dz) { return de(Material.TORCH, dx > 0 ? 1 : dx < 0 ? 2 : dz > 0 ? 3 : 4); }

    static B echelle(int dx, int dz) { return de(Material.LADDER, dz < 0 ? 2 : dz > 0 ? 3 : dx < 0 ? 4 : 5); }

    // Un repère tourné : u le long de la façade, h depuis le sol, v vers le fond. (fx, fz) : où regarde la façade.
    record Repere(Chantier c, int x, int y, int z, int fx, int fz) {
        int dx(int u, int v) { return -fz * u - fx * v; }
        int dz(int u, int v) { return fx * u - fz * v; }
        void bloc(int u, int h, int v, B b) { c.bloc(x + dx(u, v), y + h, z + dz(u, v), b); }
        B marche(Material m, int u, int v, boolean envers) { return Port.marche(m, dx(u, v), dz(u, v), envers); }
        B volet(int u, int v) { return Port.volet(dx(u, v), dz(u, v)); }
        B torche(int u, int v) { return Port.torche(dx(u, v), dz(u, v)); }
        B couche(B t, boolean u) { return Port.couche(t, u == (fz != 0)); }
        // Porte fermée, sur le bord de la façade.
        int porte() { return fx > 0 ? 2 : fx < 0 ? 0 : fz > 0 ? 3 : 1; }
    }

    // ---------- maisons ----------

    // Maison de port : rez-de-chaussée de pierre, étages à colombages en encorbellement, pignon sur la rue.
    // (x, z) : le milieu de la façade ; l : demi-largeur ; p : profondeur.
    static void maison(Chantier c, int x, int z, int fx, int fz, int l, int p, int etages, B mur, Material toit, B faite, B enseigne) {
        Repere r = new Repere(c, x, SOL + 1, z, fx, fz);
        for (int u = -l; u <= l; u++) for (int v = 0; v <= p; v++) for (int h = -4; h < 0; h++) r.bloc(u, h, v, h == -1 ? BRIQUE : PAVE);
        for (int e = 0; e < etages; e++) {
            int h0 = e * 5, v0 = e == 0 ? 0 : -1;
            for (int u = -l; u <= l; u++) for (int v = v0; v <= p; v++) {
                boolean face = v == v0 || v == p, cote = Math.abs(u) == l;
                if (!face && !cote) { r.bloc(u, h0 + 4, v, SAPIN); continue; }
                boolean coin = face && cote, fenetre = face ? Math.abs(u) == l - 2 : !coin && Math.floorMod(v, 3) == 1 && v > 1 && v < p - 1, poteau = !face && Math.floorMod(v, 3) == 0;
                for (int h = 0; h < 4; h++) {
                    B b = coin ? NOIR_BOIS : fenetre && (h == 1 || h == 2) ? de(Material.STAINED_GLASS_PANE, 4) : e == 0 ? (h == 0 ? PAVE : c.palette(x + u * 3 + h, z + v * 3 - h, .5, BRIQUE, de(Material.STONE, 5), BRIQUE)) : poteau || face && u == 0 ? NOIR_BOIS : mur;
                    r.bloc(u, h0 + h, v, b);
                }
                r.bloc(u, h0 + 4, v, coin ? NOIR_BOIS : r.couche(NOIR_BOIS, face));
            }
            // Volets et jardinières de la façade ; les étages ont des fleurs.
            for (int s = -1; s <= 1; s += 2) {
                for (int h = 1; h < 3; h++) { r.bloc(s * (l - 1), h0 + h, v0 - 1, r.volet(0, 1)); if (l > 3 || s > 0 && e > 0) r.bloc(s * (l - 3), h0 + h, v0 - 1, r.volet(0, 1)); }
                r.bloc(s * (l - 2), h0, v0 - 1, r.marche(Material.SPRUCE_WOOD_STAIRS, 0, 1, true));
                if (e > 0) r.bloc(s * (l - 2), h0 + 1, v0 - 1, de(Material.RED_ROSE, e % 2 == 0 ? 4 : 5 + Math.floorMod(s, 3)));
            }
            if (e == 1) for (int u = -l; u <= l; u += 2 * l) r.bloc(u, 3, -1, r.marche(Material.DARK_OAK_STAIRS, 0, 1, true));
        }
        // La porte, sa lanterne, son enseigne.
        r.bloc(0, 0, 0, de(Material.SPRUCE_DOOR, r.porte())); r.bloc(0, 1, 0, de(Material.SPRUCE_DOOR, 8)); r.bloc(0, 2, 0, r.couche(NOIR_BOIS, true));
        r.bloc(0, -1, -1, BRIQUE);
        r.bloc(1, 2, -1, r.torche(0, -1)); r.bloc(-1, 2, -1, r.torche(0, -1));
        if (enseigne != null) { r.bloc(l, 3, -2, BARRIERE_SAPIN); r.bloc(l, 3, -3, BARRIERE_SAPIN); r.bloc(l, 2, -3, enseigne); r.bloc(l, 3, -1, NOIR_BOIS); }
        toit(r, l, etages == 1 ? 0 : -1, p, etages * 5, mur, toit, faite);
        // Cheminée.
        for (int h = etages * 5 - 1; h < etages * 5 + l + 3; h++) r.bloc(l - 1, h, p - 2, de(Material.BRICK));
        r.bloc(l - 1, etages * 5 + l + 3, p - 2, MURET);
    }

    // Toit à deux pans, qui déborde d'un bloc tout autour ; les pignons sont fermés.
    static void toit(Repere r, int l, int v0, int p, int h, B mur, Material m, B faite) {
        for (int k = 0; k <= l; k++) for (int v = v0 - 1; v <= p + 1; v++) for (int s = -1; s <= 1; s += 2) {
            int u = s * (l + 1 - k);
            r.bloc(u, h - 1 + k, v, r.marche(m, -s, 0, false));
            if (v == v0 - 1 || v == p + 1) { if (k > 0) r.bloc(u, h - 2 + k, v, r.marche(m, s, 0, true)); }
            else if (k > 0) r.bloc(u, h - 2 + k, v, SAPIN);
        }
        for (int v = v0 - 1; v <= p + 1; v++) r.bloc(0, h + l, v, faite);
        for (int v : new int[] { v0, p }) for (int k = 0; k < l; k++) for (int u = -(l - 1 - k); u <= l - 1 - k; u++) r.bloc(u, h + k, v, u == 0 ? k == 1 ? verre(4) : NOIR_BOIS : mur);
    }

    // ---------- petites choses ----------

    static void lampadaire(Chantier c, int x, int y, int z) {
        c.bloc(x, y, z, MURET);
        for (int h = 1; h < 4; h++) c.bloc(x, y + h, z, BARRIERE_SAPIN);
        c.bloc(x, y + 4, z, LUEUR);
        c.bloc(x + 1, y + 4, z, volet(-1, 0)); c.bloc(x - 1, y + 4, z, volet(1, 0)); c.bloc(x, y + 4, z + 1, volet(0, -1)); c.bloc(x, y + 4, z - 1, volet(0, 1));
        c.bloc(x, y + 5, z, Material.WOOD_STEP, 5);
    }

    static void tonneaux(Chantier c, int x, int y, int z, int n) {
        int[][] t = { { 0, 0, 0 }, { 1, 0, 0 }, { 0, 0, 1 }, { 0, 1, 0 }, { 1, 0, 1 }, { -1, 0, 0 } };
        for (int i = 0; i < Math.min(n, t.length); i++) c.bloc(x + t[i][0], y + t[i][1], z + t[i][2], i % 3 == 2 ? PAILLE : TONNEAU);
    }

    static void caisses(Chantier c, int x, int y, int z) {
        c.boite(x, y, z, x + 1, y + 1, z + 1, SAPIN); c.bloc(x + 2, y, z, PLANCHE); c.bloc(x, y + 2, z + 1, PLANCHE); c.bloc(x + 2, y, z + 1, Material.WOOD_STEP, 1);
    }

    static void banc(Chantier c, int x, int z, int dx, int dz) { for (int i = -1; i <= 1; i++) c.bloc(x + (dz != 0 ? i : 0), SOL + 1, z + (dx != 0 ? i : 0), marche(Material.SPRUCE_WOOD_STAIRS, dx, dz, false)); }

    // Étal couvert d'une toile rayée ; le comptoir du côté de la place, une marchandise par étal.
    static void etal(Chantier c, int x, int z, int couleur, B... marchandises) {
        int d = x > 0 ? -1 : 1;
        for (int i = -3; i <= 3; i++) {
            for (int j = -2; j <= 2; j++) { c.bloc(x + j, SOL, z + i, c.alea(x + j, z + i) < .5 ? PAVE : de(Material.GRAVEL)); if (Math.abs(i) < 3 || Math.abs(j) < 2) c.bloc(x + j * d, SOL + (j == 2 ? 3 : j == -2 ? 5 : 4), z + i, laine(Math.floorMod(i, 2) == 0 ? couleur : 0)); }
            if (Math.abs(i) == 3) { for (int h = 1; h < 4; h++) { c.bloc(x + d, SOL + h, z + i, BARRIERE_SAPIN); c.bloc(x - d, SOL + h, z + i, BARRIERE_SAPIN); } continue; }
            c.bloc(x + d, SOL + 1, z + i, marche(Material.SPRUCE_WOOD_STAIRS, -d, 0, true));
            c.bloc(x + d, SOL + 2, z + i, i % 2 == 0 ? marchandises[Math.floorMod(i / 2 + 1, marchandises.length)] : Chantier.AIR);
            if (i != 0) c.bloc(x - d, SOL + 1, z + i, marchandises[Math.floorMod(i, marchandises.length)]);
            if (Math.abs(i) == 2) c.bloc(x - d, SOL + 2, z + i, marchandises[Math.floorMod(i + 1, marchandises.length)]);
        }
        c.bloc(x, SOL + 3, z, BARRIERE_SAPIN); c.bloc(x, SOL + 2, z, LUEUR);
    }

    // Fontaine : un bassin, et une ancre dressée au milieu.
    static void fontaine(Chantier c, int x, int z) {
        c.disque(x, SOL, z, 4.6, BRIQUE);
        c.disque(x, SOL + 1, z, 4.6, (a, b, d) -> d > 3.6 ? ANDESITE : EAU);
        for (int s = -1; s <= 1; s += 2) { c.bloc(x + s * 3, SOL, z, MER); c.bloc(x, SOL, z + s * 3, MER); }
        c.disque(x, SOL + 1, z, 1.5, BRIQUE); c.disque(x, SOL + 2, z, 1, ANDESITE);
        B fer = de(Material.IRON_BLOCK), gris = argile(9);
        for (int h = 3; h < 8; h++) c.bloc(x, SOL + h, z, gris);
        for (int s = -1; s <= 1; s += 2) { c.bloc(x + s, SOL + 3, z, gris); c.bloc(x + 2 * s, SOL + 4, z, gris); c.bloc(x + 2 * s, SOL + 5, z, fer); c.bloc(x + s, SOL + 7, z, couche(NOIR_BOIS, true)); }
        c.bloc(x, SOL + 8, z, OR);
    }

    // Grue de quai : un mât, une flèche vers (0, dz), une caisse au bout de la corde.
    static void grue(Chantier c, int x, int y, int z, int dx) {
        c.boite(x - 1, y, z - 1, x + 1, y, z + 1, SAPIN);
        for (int h = 1; h < 12; h++) c.bloc(x, y + h, z, NOIR_BOIS);
        for (int i = -3; i <= 8; i++) c.bloc(x + dx * i, y + 11, z, couche(NOIR_BOIS, true));
        for (int i = 1; i <= 4; i++) c.bloc(x + dx * i, y + 6 + i, z, marche(Material.DARK_OAK_STAIRS, dx, 0, true));
        for (int i = -3; i < -1; i++) c.bloc(x + dx * i, y + 10, z, PAVE);
        for (int h = 6; h < 11; h++) c.bloc(x + dx * 8, y + h, z, BARRIERE);
        c.boite(x + dx * 7, y + 4, z - 1, x + dx * 8, y + 5, z, PLANCHE);
        c.bloc(x + dx * 5, y + 10, z, LUEUR);
    }

    static void canon(Chantier c, int x, int y, int z, int dx, int dz) {
        c.bloc(x, y, z, couche(NOIR_BOIS, dx != 0)); c.bloc(x - dx, y, z - dz, marche(Material.DARK_OAK_STAIRS, dx, dz, false));
        for (int i = 0; i < 3; i++) c.bloc(x + dx * i, y + 1, z + dz * i, i == 0 ? CHARBON : argile(15));
        c.bloc(x + dx * 3, y + 1, z + dz * 3, CHARBON);
    }

    static void feuDeCamp(Chantier c, int x, int y, int z) {
        c.bloc(x, y - 1, z, NETHER); c.bloc(x, y, z, Material.FIRE);
        for (int[] d : new int[][] { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } }) { c.bloc(x + d[0], y, z + d[1], volet(-d[0], -d[1])); c.bloc(x + d[0], y - 1, z + d[1], PAVE); }
        for (int i = -1; i <= 1; i++) { c.bloc(x + 3, y, z + i, couche(TONNEAU, false)); c.bloc(x - 3, y, z + i, couche(TONNEAU, false)); c.bloc(x + i, y, z + 3, couche(TONNEAU, true)); }
    }

    // Hauteur du sol à cet endroit (premier bloc libre), en partant de la place.
    static int sol(Chantier c, int x, int z) { int y = SOL + 1; while (y > SOL - 8 && c.vide(x, y - 1, z)) y--; return y; }

    // Rien de bâti autour ni au-dessus : on peut planter.
    static boolean libre(Chantier c, int x, int y, int z, int r, int h) {
        for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) for (int k = r == 0 ? 0 : 1; k < h; k++) if (!c.vide(x + i, y + k, z + j)) return false;
        return true;
    }

    // Un rocher posé au fond de l'eau, qui s'élargit vers le bas ; le dessus : l × p blocs depuis (x, z).
    static void rocher(Chantier c, int x, int y, int z, int l, int p, int fond) {
        for (int h = 0; y - h >= fond; h++) {
            double e = h == 0 ? 0 : h * .45;
            int k = y - h, m = (int) Math.ceil(e);
            for (int i = -m; i < l + m; i++) for (int j = -m; j < p + m; j++) {
                double d = Math.hypot(Math.max(0, Math.max(-i, i - l + 1)), Math.max(0, Math.max(-j, j - p + 1)));
                if (d > e || d > 0 && c.alea(x + i + k * 7, z + j) < .25) continue;
                c.bloc(x + i, k, z + j, h == 0 ? (c.alea(x + i, z + j) < .5 ? de(Material.MOSSY_COBBLESTONE) : ANDESITE) : c.palette(x + i + k, z + j - k, .4, PIERRE, de(Material.STONE, 5), PAVE));
            }
        }
    }

    // ---------- au large ----------

    // L'îlot du crâne, face à la place.
    static void crane(Chantier c, int x, int y, int z) {
        c.boule(x, y - 2, z - 2, 20, 5, 15, PIERRE, .1); c.boule(x, y - 1, z - 2, 21, 4, 16, SABLE, .2);
        for (int i = -14; i <= 14; i++) for (int h = 0; h <= 28; h++) for (int k = -13; k <= 13; k++) {
            double haut = Math.pow(i / 12.5, 2) + Math.pow((h - 16) / 11.5, 2) + Math.pow(k / 12.0, 2), bas = Math.pow(i / 8.0, 2) + Math.pow((h - 6) / 7.5, 2) + Math.pow((k - 3) / 8.5, 2);
            if (haut > 1 && bas > 1) continue;
            c.bloc(x + i, y + h, z + k, c.palette(x + i + h, z + k + h, .3, QUARTZ, laine(0), QUARTZ, DIORITE));
        }
        // Orbites, nez, dents : creusés depuis la façade.
        for (int i = -14; i <= 14; i++) for (int h = 0; h <= 28; h++) for (int k = 2; k <= 14; k++) {
            boolean oeil = Math.hypot((Math.abs(i) - 5) / 3.2, (h - 14.5) / 3.4) < 1, nez = h >= 8 && h <= 11 && Math.abs(i) <= (11 - h) / 2 + .5, bouche = h >= 3 && h <= 5 && Math.abs(i) <= 5;
            if (!oeil && !nez && !bouche) continue;
            if (bouche && !oeil && h == 5 - Math.floorMod(i, 2) && k > 9) continue;
            c.bloc(x + i, y + h, z + k, k < 5 ? (oeil && Math.hypot(Math.abs(i) - 5, h - 14.5) < 1.6 ? LUEUR : CHARBON) : Chantier.AIR);
        }
        for (int[] p : new int[][] { { -15, 4 }, { 16, 2 }, { 13, 9 } }) { int s = y + 8; while (c.vide(x + p[0], s - 1, z + p[1])) s--; c.palmier(x + p[0], s, z + p[1], 7, p[0]); }
    }

    // Un squelette de baleine échoué, la tête vers les z positifs.
    static void baleine(Chantier c, int x, int z) {
        int n = 17;
        for (int i = 0; i < n; i++) {
            double t = i / (double) (n - 1), r = 1 + Math.sin(Math.min(1, t * 1.25) * Math.PI / 2) * 3.6;
            int haut = SOL - 2 + (int) Math.round(r * 1.6);
            c.bloc(x, haut, z + i, OS); if (i % 2 == 0) c.bloc(x, haut + 1, z + i, Material.QUARTZ_BLOCK, 1);
            if (i % 2 == 0 && i > 2) for (int k = 0; k <= 16; k++) { double a = k * Math.PI / 16 * .95; int dx = (int) Math.round(Math.sin(a) * r), y = (int) Math.round(SOL - 2 + r * .8 + Math.cos(a) * r * .8); c.bloc(x + dx, y, z + i, OS); c.bloc(x - dx, y, z + i, OS); }
        }
        for (int s = -1; s <= 1; s += 2) for (int i = 0; i < 4; i++) c.bloc(x + s * (1 + i), SOL - 1 + i / 2, z - 2 - i / 2, OS);
        // Le crâne : deux longues mâchoires et une orbite.
        for (int i = 0; i < 9; i++) for (int s = -1; s <= 1; s += 2) { int l = i < 4 ? 3 : i < 7 ? 2 : 1; c.bloc(x + s * l, SOL - 2, z + n + i, OS); c.bloc(x + s * l, SOL + 2 - i / 3, z + n + i, OS); if (i < 4) for (int h = -1; h < 3; h++) if (i != 1 || h != 1) c.bloc(x + s * l, SOL + h, z + n + i, OS); if (i % 2 == 0) for (int w = -l; w <= l; w++) c.bloc(x + w, SOL + 3 - i / 3, z + n + i, OS); }
        for (int w = -3; w <= 3; w++) for (int i = 0; i < 4; i++) c.bloc(x + w, SOL + 3, z + n + i, OS);
    }

    // L'épave : une demi-coque penchée, la proue vers les x positifs, prise dans les bras d'une bête.
    static void epave(Chantier c, int x0, int x1, int z) {
        int fond = Lobby.MER_Y - 3;
        for (int x = x0; x <= x1; x++) {
            double t = (x - x0) / (double) (x1 - x0), l = 5.4 * Math.sqrt(Math.max(.05, 1 - Math.pow(Math.max(0, t - .55) / .5, 2))), leve = t * 2.5;
            boolean cote = Math.floorMod(x - x0, 3) == 0;
            for (int s = -1; s <= 1; s += 2) for (int k = 0; k <= 26; k++) {
                double a = k / 26.0 * Math.PI / 2, w = Math.sin(a) * l, h = (1 - Math.cos(a)) * 8;
                // Penchée : un bord est plus haut que l'autre.
                int bz = (int) Math.round(z + s * w), by = (int) Math.round(fond + leve + h + s * w * .22);
                if (cote) { c.bloc(x, by, bz, NOIR_BOIS); if (k == 26) c.bloc(x, by + 1, bz, NOIR_BOIS); }
                else if (c.bruit(x * .45 + 50, k * .3 + s * 9) > .36) c.bloc(x, by, bz, k > 20 ? CHENE_NOIR : k % 9 == 5 ? ACACIA : c.alea(x, k + s * 40) < .2 ? de(Material.MOSSY_COBBLESTONE) : SAPIN);
            }
            // Un reste de pont.
            if (t > .1 && t < .8) for (int j = (int) -l + 1; j < l; j++) if (c.bruit(x * .5, j * .5 + 20) > .5) c.bloc(x, (int) Math.round(fond + leve + 6 + j * .22), z + j, PLANCHE);
        }
    }

    // Un bras de la bête : il sort de l'eau et se recourbe vers (cx, cz).
    static void tentacule(Chantier c, int x, int z, int cx, int cz, double h, double gros) {
        B peau = argile(10), clair = argile(2);
        double dx = cx - x, dz = cz - z, n = Math.hypot(dx, dz); dx /= n; dz /= n;
        for (int i = 0; i <= 70; i++) {
            double t = i / 70.0, recul = Math.sin(t * Math.PI) * -2.5 + Math.max(0, t - .55) * 15, y = Lobby.MER_Y - 4 + Math.sin(Math.min(1, t * 1.2) * Math.PI / 2) * h - Math.max(0, t - .82) * h * .9, r = gros * (1 - t) + .6;
            int bx = (int) Math.round(x + dx * recul), by = (int) Math.round(y), bz = (int) Math.round(z + dz * recul);
            c.boule(bx, by, bz, r, r, r, peau, 0);
            if (r > .9) c.bloc((int) Math.round(bx + dx * r), by, (int) Math.round(bz + dz * r), i % 6 < 2 ? QUARTZ : clair);
        }
    }

    // Un aileron qui dépasse de l'eau.
    static void aileron(Chantier c, int x, int z, int dx, int dz) {
        for (int i = 0; i < 3; i++) for (int h = 0; h <= i; h++) c.bloc(x + dx * i, Lobby.MER_Y + h + 1, z + dz * i, argile(9));
        for (int i = -4; i < 5; i++) c.bloc(x + dx * i, Lobby.MER_Y, z + dz * i, argile(9));
        for (int h = 0; h < 2; h++) c.bloc(x - dx * 5, Lobby.MER_Y + h, z - dz * 5, argile(9));
    }
}
