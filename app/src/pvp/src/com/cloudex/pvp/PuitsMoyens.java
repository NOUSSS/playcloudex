package com.cloudex.pvp;

import static com.cloudex.pvp.Chantier.B.de;
import static com.cloudex.pvp.Decors.*;
import static com.cloudex.pvp.Puits.barre;
import static com.cloudex.pvp.Puits.bille;
import static com.cloudex.pvp.Puits.pendre;
import static com.cloudex.pvp.PuitsFaciles.CHAINE;
import static com.cloudex.pvp.PuitsFaciles.NOIR;

import com.cloudex.pvp.Chantier.B;
import com.cloudex.pvp.Puits.Niveau;
import org.bukkit.Material;

// Les puits moyens du Dropper : le mécanisme d'une horloge, les abysses et la grande bibliothèque.
final class PuitsMoyens {
    static final B ACIER = de(Material.IRON_BLOCK), CUIVRE = argile(1), BRONZE = argile(12), BRIQUES = de(Material.BRICK), VERT = de(Material.PRISMARINE, 1), ABYSSE = de(Material.PRISMARINE, 2), ECUME = de(Material.PRISMARINE),
        LIVRES = de(Material.BOOKSHELF), OS = de(Material.QUARTZ_BLOCK), CLAIE = de(Material.DARK_OAK_FENCE);

    static void creer() {
        Puits h = new Puits("rouages", Niveau.MOYEN, 215, 13, Puits.CARRE, new double[][] { { 221, 0, -4, 3.6 }, { 189, 5, -1, 3.2 }, { 158, 5, 2, 3.2 }, { 126, 4, 4.5, 3.2 }, { 92, 1.5, 5, 3.2 }, { 54, -1, 4, 3.2 }, { Puits.EAU, -1, 3, 6 } }, PuitsMoyens::cage, PuitsMoyens::rouages);
        h.rive = CUIVRE; h.balcon = CHENE_NOIR; h.garde = CLAIE;
        Puits a = new Puits("abysses", Niveau.MOYEN, 215, 15, Puits.ROND, new double[][] { { 221, 0, -6, 3.6 }, { 186, -5, -3, 3.2 }, { 154, -5, 0, 3.2 }, { 122, -4.5, 2.5, 3.2 }, { 88, -2, 3.5, 3.2 }, { 50, .5, 3, 3.2 }, { Puits.EAU, 0, 3, 6 } }, PuitsMoyens::faille, PuitsMoyens::abysses);
        a.rive = SABLE; a.balcon = VERT; a.garde = CLAIE; a.lampe = MER;
        Puits b = new Puits("bibliotheque", Niveau.MOYEN, 210, 14, Puits.ROND, new double[][] { { 216, 0, -5, 3.6 }, { 182, 5, -2.5, 3.2 }, { 150, 5.5, .5, 3.2 }, { 118, 4.5, 3, 3.2 }, { 84, 2.5, 3.5, 3.2 }, { 48, 0, 3.5, 3.2 }, { Puits.EAU, 0, 2, 6 } }, PuitsMoyens::rayons, PuitsMoyens::bibliotheque);
        b.rive = CHENE_NOIR; b.balcon = CHENE_NOIR; b.garde = CLAIE;
    }

    // ---------- le mécanisme d'une horloge ----------

    static B cage(int x, int y, int z, double a) {
        int u = Math.abs(x) > Math.abs(z) ? z : x;
        if (Math.abs(u) == 13 || Math.abs(u) == 4 || Math.abs(u) == 5) return NOIR;
        if (Math.floorMod(y, 16) == 0) return NOIR;
        if (Math.floorMod(y, 16) == 1) return CUIVRE;
        // De hautes fenêtres laiteuses au milieu des murs, entre les poteaux.
        int h = Math.floorMod(y, 16);
        if (Math.abs(u) < 4 && h > 4 && h < 14 - Math.abs(u) / 2) return Math.abs(u) == 0 || h == 9 ? CHENE_NOIR : MER;
        return Chantier.alea(4, u + 50, y) < .14 ? argile(14) : BRIQUES;
    }

    // Une roue dentée couchée : jante, dents, rayons et moyeu ; le vide entre les rayons laisse passer.
    static void roue(Puits p, Chantier c, int y, double cx, double cz, double r, int dents, int rayons, double tourne, B jante, B rayon) {
        int n = (int) r + 3;
        for (int e = 0; e < 2; e++) for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            int bx = (int) Math.round(cx) + x, bz = (int) Math.round(cz) + z;
            double dx = bx - cx, dz = bz - cz, d = Math.hypot(dx, dz), a = Math.atan2(dz, dx) + tourne;
            if (p.forme.en(bx, bz) > p.r) continue;
            boolean dent = Math.sin(a * dents) > 0;
            double k = Math.PI * 2 / rayons, ecart = Math.abs(a - Math.round(a / k) * k) * d;
            if (d <= 2.4) c.bloc(bx, y + e, bz, d < 1.2 ? OR : CHARBON);
            else if (d <= r && d > r - 2 || d > r && d <= r + 1.9 && dent) c.bloc(bx, y + e, bz, d > r - 1 && d <= r ? BRONZE : jante);
            else if (d <= r && ecart < 1) c.bloc(bx, y + e, bz, rayon);
        }
        barre(c, cx, y + 7, cz, cx, y - 6, cz, .5, .5, ACIER);
    }

    static void rouages(Puits p, Chantier c) {
        // La grande roue de chaque étage : on passe entre deux de ses rayons. Une autre s'engrène dans le coin.
        double v = 4.35;
        roue(p, c, 189, 5 - v, -1 + v, 12, 22, 4, 0, OR, CHENE_NOIR);
        roue(p, c, 158, 5 - v, 2 - v, 12, 22, 4, 0, CUIVRE, ACIER);
        roue(p, c, 92, 1.5 - v, 5 - v, 12, 22, 4, 0, ACIER, CUIVRE);
        roue(p, c, 54, -1 + v, 4 - v, 12, 22, 4, 0, OR, CHENE_NOIR);
        roue(p, c, 174, -6, -5, 6, 12, 3, .4, ACIER, CUIVRE); roue(p, c, 172, -5, 8, 5, 10, 3, 0, CUIVRE, OR);
        roue(p, c, 143, -5, 6, 7, 14, 5, .2, OR, CHENE_NOIR); roue(p, c, 141, -7, -7, 5, 10, 3, .3, ACIER, CUIVRE);
        roue(p, c, 108, -7, -2, 6, 12, 3, .2, CUIVRE, ACIER); roue(p, c, 109, 6, -8, 5, 10, 3, 0, OR, CHENE_NOIR);
        roue(p, c, 73, 8, -5, 6, 12, 3, .1, CUIVRE, ACIER); roue(p, c, 75, -8, -7, 5, 10, 3, .5, OR, CHENE_NOIR);
        roue(p, c, 34, 8, -4, 6, 12, 3, .2, ACIER, CUIVRE);
        // Le cadran, à plat : douze heures, deux aiguilles, et le trou de la clé.
        p.etage(c, 126, (x, z, b) -> {
            double d = Math.hypot(x, z), a = Math.toDegrees(Math.atan2(z, x));
            if (b < 1) return OR;
            if (d > 12.3) return p.forme.en(x, z) > 12 ? NOIR : CUIVRE;
            if (d > 11.2) return OR;
            double h = Math.abs(a / 30 - Math.round(a / 30)) * 30 * Math.toRadians(1) * d;
            return d > 7.6 && d < 10.5 && h < .8 ? CHARBON : QUARTZ;
        });
        for (int i = 0; i < 9; i++) { if (p.ecart(-i, 127, -i / 2) > 0) c.bloc(-i, 127, -i / 2, CHARBON); if (i < 7) c.bloc(i / 3, 127, -i, CHARBON); }
        c.boite(-1, 127, -1, 0, 128, 0, OR);
        // Le balancier.
        barre(c, -9, p.haut + 6, 9, -9, 88, 9, .5, .5, ACIER);
        for (int x = -4; x <= 4; x++) for (int h = -4; h <= 4; h++) if (x * x + h * h < 18) { B b = x * x + h * h > 10 ? CUIVRE : OR; if (x - 9 > -13) { c.bloc(-9 + x, 84 + h, 9, b); c.bloc(-9 + x, 84 + h, 10, b); } }
        for (int y : new int[] { 180, 148, 116, 82, 44 }) for (int[] s : new int[][] { { -11, -11 }, { 11, -11 }, { -11, 11 }, { 11, 11 } }) { c.bloc(s[0], y, s[1], LUEUR); c.bloc(s[0], y + 1, s[1], CHARBON); c.bloc(s[0], y - 1, s[1], CHARBON); }
    }

    // ---------- les abysses ----------

    static B faille(int x, int y, int z, double a) {
        double v = Math.sin(a * 5 + y * .06) + Math.sin(a * 9 - y * .11) * .6 + Chantier.alea(7, (int) Math.round(a * 16), y) * .7;
        if (Chantier.alea(12, (int) Math.round(a * 16), y) < .016) return MER;
        double fond = 1 - y / 215.0;
        return v > 1.1 ? VERT : v > .3 ? ECUME : v > -.4 ? (fond > .5 ? ABYSSE : argile(9)) : fond > .6 ? de(Material.LAPIS_BLOCK) : ABYSSE;
    }

    static void abysses(Puits p, Chantier c) {
        // Deux krakens sortis de la paroi : leurs bras se referment sur le passage.
        for (double[] q : new double[][] { { 192, 30, 5 }, { 186, 340, -4 }, { 189, 80, 6 }, { 184, 130, 4 }, { 188, 270, -5 },   { 94, 330, 5 }, { 88, 20, -4 }, { 91, 210, 5 }, { 86, 285, -5 }, { 90, 150, -4 } }) bras(p, c, (int) q[0], q[1], q[2], 13);
        oeil(p, c, 199, 60); oeil(p, c, 101, 0);
        // Un squelette de baleine, debout : on descend dans sa cage.
        for (int y = 164; y >= 112; y--) {
            double[] q = p.passage(y); double k = 1 - Math.abs(y - 138) / 90.0;
            c.disque((int) Math.round(q[0] + 8.6 * k), y, (int) Math.round(q[1]), 1.6, y % 4 == 0 ? QUARTZ_TAILLE : OS);
            if (y % 6 != 0) continue;
            for (int i = -34; i <= 34; i++) { double a = i * .085; double r = 8.2 * k * (1 - Math.abs(i) / 170.0); bille(c, q[0] + Math.cos(a) * r, y - Math.abs(i) * .09, q[1] + Math.sin(a) * r, Math.abs(i) < 24 ? .8 : .5, OS); }
        }
        // Entre les côtes et la roche, rien ne passe : du sable et du corail.
        for (int y : new int[] { 154, 122 }) p.etage(c, y, (x, z, b) -> b < 3 + c.bruit(x * .4, z * .4 + y) * 2 ? null : b < 5.5 ? corail(x, z, y) : c.palette(x, z, .3, SABLE, ECUME, SABLE, argile(9)));
        // Un plancher de corail troué, puis la gueule grande ouverte au-dessus de l'eau.
        for (int e = 0; e < 3; e++) { int h = e; p.etage(c, 50 + e, (x, z, b) -> { double m = c.bruit(x * .5 + h, z * .5) * 3; return b < h * 1.3 ? null : h == 0 ? (b < 1.2 ? laine(6) : corail(x, z, 50)) : m > 1 + h * .5 && b > 1.5 ? corail(x + h, z, 9) : null; }); }
        double[] g = p.passage(31);
        for (int i = 0; i < 60; i++) {
            double a = i * Math.PI / 30, x = g[0] + Math.cos(a) * 6.6, z = g[1] + Math.sin(a) * 6.6;
            for (double r = 6.6; r < 22; r += .6) for (int h = 0; h < 2; h++) { int bx = (int) Math.round(g[0] + Math.cos(a) * r), bz = (int) Math.round(g[1] + Math.sin(a) * r); if (p.forme.en(bx, bz) <= p.r) c.bloc(bx, 29 - h, bz, r < 8 ? argile(6) : r < 9.4 ? argile(14) : ABYSSE); }
            if (i % 5 == 0) for (int h = 0; h < 4; h++) bille(c, x - Math.cos(a) * h * .35, 30 + h, z - Math.sin(a) * h * .35, h < 2 ? .9 : .4, OS);
        }
        // Des bouquets de corail et des lampes sur la roche.
        for (int y = 26; y < p.haut - 8; y += 5) { double a = y * 2.1; int x = (int) Math.round(Math.cos(a) * 14), z = (int) Math.round(Math.sin(a) * 14); if (p.ecart(x, y, z) > 4) { c.boule(x, y, z, 2.6, 2.2, 2.6, corail(y, 0, 1), .45); if (y % 2 == 0) c.bloc((int) Math.round(Math.cos(a) * 11.6), y + 1, (int) Math.round(Math.sin(a) * 11.6), MER); } }
    }

    static B corail(int x, int z, int g) { return laine(new int[] { 6, 1, 2, 4, 14, 3 }[(int) (Chantier.alea(g, x / 4 + 30, z / 4 + 30) * 6)]); }

    // Un bras qui part de la paroi, s'avance en tournant et se recourbe ; il s'arrête au bord du passage.
    static void bras(Puits p, Chantier c, int y, double angle, double tourne, int long_) {
        double a = Math.toRadians(angle), x = Math.cos(a) * 15.5, z = Math.sin(a) * 15.5, h = y, cap = a + Math.PI;
        for (int i = 0; i < long_ * 3; i++) {
            double t = i / (long_ * 3.0), r = 2.3 * (1 - t) + .6;
            int bx = (int) Math.round(x), by = (int) Math.round(h), bz = (int) Math.round(z);
            if (p.ecart(bx, by, bz) < r) cap += tourne > 0 ? .25 : -.25;
            bille(c, x, h, z, r, i % 7 < 5 ? argile(10) : argile(2));
            if (i % 3 == 0 && r > 1) c.bloc(bx, (int) Math.round(h + r + .3), bz, laine(6));
            cap += tourne * .012; x += Math.cos(cap) * .45; z += Math.sin(cap) * .45; h += Math.sin(t * 7) * .22;
        }
    }

    static void oeil(Puits p, Chantier c, int y, double angle) {
        double a = Math.toRadians(angle); double x = Math.cos(a) * 15.5, z = Math.sin(a) * 15.5;
        bille(c, x, y, z, 4.6, argile(10)); bille(c, x - Math.cos(a) * 2.6, y, z - Math.sin(a) * 2.6, 2.7, laine(4)); bille(c, x - Math.cos(a) * 4.4, y, z - Math.sin(a) * 4.4, 1.2, laine(15));
    }

    // ---------- la grande bibliothèque ----------

    static B rayons(int x, int y, int z, double a) {
        double t = Math.toDegrees(a) / 30, d = Math.abs(t - Math.round(t)) * 30;
        int h = Math.floorMod(y, 12);
        if (d < 4.5) return NOIR;
        if (h == 0) return CHENE_NOIR;
        if (h == 11) return SAPIN;
        if (h == 5 && d > 12) return LUEUR;
        return h == 6 && d > 10 || h == 4 && d > 10 ? CHENE_NOIR : LIVRES;
    }

    static void bibliotheque(Puits p, Chantier c) {
        // Trois salles de lecture : parquet, tapis, garde-corps autour du trou, tables et étagères.
        for (int y : new int[] { 150, 84, 48 }) {
            int tapis = y == 150 ? 14 : y == 84 ? 11 : 13;
            p.etage(c, y, (x, z, b) -> b < 1.1 ? OR : b < 4.6 ? (Math.abs(b - 3) < .6 ? laine(4) : laine(tapis)) : Math.floorMod(x + z, 6) == 0 ? CHENE_NOIR : (x & 1) == 0 ? PLANCHE : SAPIN);
            p.etage(c, y - 1, (x, z, b) -> Math.floorMod(x, 5) == 0 || b < 1 ? CHENE_NOIR : null);
            for (int k = 0; k < 16; k++) { int[] s = p.place(c, y, 5.2, 1); if (s == null || !c.vide(s[0], y + 1, s[1])) continue; if (k % 3 == 0) { c.boite(s[0], y + 1, s[1], s[0] + 1, y + 3 + k % 2, s[1], LIVRES); c.bloc(s[0], y + 4 + k % 2, s[1], LUEUR); } else if (k % 3 == 1) { c.bloc(s[0], y + 1, s[1], CLAIE); c.bloc(s[0], y + 2, s[1], de(Material.WOOD_STEP, 5)); } else c.bloc(s[0], y + 1, s[1], LIVRES); }
        }
        // Des livres géants qui flottent, ouverts : à chaque fois le passage est au ras d'une page.
        livre(p, c, -3.6, 182, 3, 20, 9, 11, 14); livre(p, c, 8, 178, 10, -60, 5, 7, 11);
        livre(p, c, -5, 166, -6, 70, 5, 8, 13); livre(p, c, -6, 132, 5, -20, 6, 8, 10); livre(p, c, 3, 136, -9, 80, 4, 7, 14);
        livre(p, c, -4.6, 118, -3, -35, 9, 11, 11); livre(p, c, -6, 100, 8, 40, 5, 7, 14); livre(p, c, 8, 102, -6, 10, 5, 8, 13);
        livre(p, c, -7, 66, -4, 30, 6, 8, 10); livre(p, c, 9, 68, -3, -70, 5, 7, 11); livre(p, c, -8, 33, 2, 0, 5, 7, 14); livre(p, c, 8, 31, -4, 50, 5, 7, 13);
        // Les lustres.
        lustre(p, c, -4, 200, 5); lustre(p, c, -2, 142, -4); lustre(p, c, -6, 74, 2); lustre(p, c, 5, 40, -7); lustre(p, c, -3, 110, -7);
        // Une galerie étroite à chaque étage d'étagères.
        for (int y = 24; y < p.haut - 8; y += 24) { int h = y; for (int x = -14; x <= 14; x++) for (int z = -14; z <= 14; z++) { double d = Math.hypot(x, z); if (d > 12.2 && d <= 14.2 && p.ecart(x, y, z) > .5) { c.bloc(x, h, z, CHENE_NOIR); if (d < 13.1) c.bloc(x, h + 1, z, CLAIE); } } }
    }

    // Un livre ouvert, les pages vers le haut : « angle » tourne le dos du livre, une page fait larg × long.
    static void livre(Puits p, Chantier c, double cx, int y, double cz, double angle, int larg, int long_, int cuir) {
        double a = Math.toRadians(angle), ux = Math.cos(a), uz = Math.sin(a);
        int n = larg + long_;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) {
            double u = x * ux + z * uz, v = -x * uz + z * ux;
            if (Math.abs(u) > larg + 1 || Math.abs(v) > long_ / 2.0 + 1) continue;
            int bx = (int) Math.round(cx) + x, bz = (int) Math.round(cz) + z, h = y + (int) Math.round(Math.min(2.2, Math.abs(u) * .8) - Math.max(0, Math.abs(u) - 4) * .12);
            if (p.forme.en(bx, bz) > p.r || p.ecart(bx, y, bz) <= 0) continue;
            boolean page = Math.abs(u) <= larg && Math.abs(v) <= long_ / 2.0;
            c.bloc(bx, h - 1, bz, laine(cuir));
            if (page) c.bloc(bx, h, bz, Math.abs(u) > 1.6 && Math.abs(u) < larg - 1 && Math.floorMod((int) Math.round(v), 2) == 0 && Math.abs(v) < long_ / 2.0 - 1 ? laine(8) : Math.abs(u) < .6 ? laine(4) : QUARTZ);
        }
    }

    static void lustre(Puits p, Chantier c, int x, int y, int z) {
        for (int i = 0; i < 8; i++) if (p.ecart(x, y + i, z) > .5) c.bloc(x, y + i, z, CHAINE);
        for (int k = 0; k < 40; k++) { double a = k * Math.PI / 20; int bx = x + (int) Math.round(Math.cos(a) * 3.4), bz = z + (int) Math.round(Math.sin(a) * 3.4); if (p.forme.en(bx, bz) > p.r || p.ecart(bx, y, bz) <= .3) continue; c.bloc(bx, y, bz, OR); if (k % 5 == 0) c.bloc(bx, y + 1, bz, LUEUR); }
        for (int i = -3; i <= 3; i++) for (int q = 0; q < 2; q++) { int bx = x + (q == 0 ? i : 0), bz = z + (q == 0 ? 0 : i); if (p.forme.en(bx, bz) <= p.r && p.ecart(bx, y, bz) > .3) c.bloc(bx, y, bz, CHENE_NOIR); }
    }
}
